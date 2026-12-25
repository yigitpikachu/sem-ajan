// Performans izleme (her bilgisayar, 5 dakikada bir, son 2 gün) ve "Çöz" işlemleri.
// Ölçümler performans sayaçlarının 5 dakikalık ortalamasıdır; anlık sıçramalar yanıltmaz.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Linq;
using System.Management;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using Sem.Ortak;

namespace Sem.Ajan
{
    static partial class Performans
    {
        static string Dosya => Path.Combine(AjanAyar.Klasor, "performans.txt");
        static readonly object k = new object();
        static DateTime son = DateTime.MinValue;
        static int calisiyor;
        static PerformanceCounter cpu, hiz, disk, gecikme;
        static Dictionary<int, (string ad, TimeSpan t)> oncekiSure = new Dictionary<int, (string, TimeSpan)>();
        static DateTime oncekiZaman = DateTime.MinValue;
        static readonly Queue<(int c, int h, int ram, int sic)> sonOlcumler = new Queue<(int, int, int, int)>();
        static bool sayacKuruldu;
        public static string Uyari = "";

        static int maxMhz = -1;
        static int MaxMhz()
        {
            if (maxMhz > 0) return maxMhz;
            try { using (var s = new ManagementObjectSearcher("SELECT MaxClockSpeed FROM Win32_Processor")) foreach (ManagementObject o in s.Get()) maxMhz = Convert.ToInt32(o["MaxClockSpeed"]); } catch { }
            return maxMhz;
        }

        static void Sayaclar()
        {
            if (cpu != null) return;
            try { cpu = new PerformanceCounter("Processor Information", "% Processor Utility", "_Total"); cpu.NextValue(); }
            catch { try { cpu = new PerformanceCounter("Processor", "% Processor Time", "_Total"); cpu.NextValue(); } catch { cpu = null; } }
            try { hiz = new PerformanceCounter("Processor Information", "% Processor Performance", "_Total"); hiz.NextValue(); } catch { hiz = null; }
            try { disk = new PerformanceCounter("PhysicalDisk", "% Idle Time", "_Total"); disk.NextValue(); } catch { disk = null; }
            try { gecikme = new PerformanceCounter("PhysicalDisk", "Avg. Disk sec/Transfer", "_Total"); gecikme.NextValue(); } catch { gecikme = null; }
        }

        /// <summary>Ajanın zamanlayıcısından çağrılır; 5 dakikada bir ölçer.</summary>
        public static void Tik()
        {
            // İlk çağrıda sayaçlar kurulur; ilk ölçüm 30 sn sonra (sayaç ortalaması o aralıktan)
            if (!sayacKuruldu)
            {
                sayacKuruldu = true; son = DateTime.Now.AddMinutes(-4.5);
                // Servis yeni başladı: önceki çalışmadan "sürüyor" kalan işlemler yarıda kalmıştır
                try { YaridaKalanlariIsaretle(); } catch { }
                // Yavaş bilgiler (ping, güncelleme geçmişi, SMART...) açılıştan 2 dakika sonra toplanır
                yavasZaman = DateTime.Now.AddMinutes(-YavasDk + 2);
                ThreadPool.QueueUserWorkItem(_ => { try { Sayaclar(); } catch { } });
                return;
            }
            if ((DateTime.Now - yavasZaman).TotalMinutes >= YavasDk) YavasTazele();
            if ((DateTime.Now - son).TotalMinutes < 5 || Interlocked.Exchange(ref calisiyor, 1) == 1) return;
            son = DateTime.Now;
            new Thread(() => { try { Olc(); } catch (Exception e) { Gunluk.Yaz("Performans: " + e.Message); } finally { calisiyor = 0; } }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
        }

        static float Oku(PerformanceCounter c) { try { return c == null ? -1 : c.NextValue(); } catch { return -1; } }

        static int Sicaklik()
        {
            // Sıcaklık sürücüsü kuruluysa gerçek işlemci sıcaklığı (LibreHardwareMonitor)
            try { int t; if (Sensor.SurucuVar() && int.TryParse(Sensor.Oku().TryGetValue("cpu_sicaklik", out var v) ? v : "", out t) && t > 5 && t < 120) return t; } catch { }
            // Yoksa ACPI bölgesi (çoğu masaüstü anakart bildirmez)
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature"))
                    foreach (ManagementObject o in s.Get())
                    {
                        double c = Convert.ToDouble(o["CurrentTemperature"]) / 10.0 - 273.15;
                        if (c > 5 && c < 120) return (int)Math.Round(c);
                    }
            }
            catch { }
            return -1;
        }

        static void Olc()
        {
            Sayaclar();
            float c = Oku(cpu), h = Oku(hiz), d = Oku(disk), g = Oku(gecikme);
            int mx = MaxMhz();
            int mhz = h >= 0 && mx > 0 ? (int)(mx * h / 100) : -1;
            int ramYuzde = -1; long ramMb = 0, toplamMb = 0;
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT FreePhysicalMemory, TotalVisibleMemorySize FROM Win32_OperatingSystem"))
                    foreach (ManagementObject o in s.Get())
                    {
                        long bos = Convert.ToInt64(o["FreePhysicalMemory"]), top = Convert.ToInt64(o["TotalVisibleMemorySize"]);
                        toplamMb = top / 1024; ramMb = (top - bos) / 1024; ramYuzde = (int)Math.Round((top - bos) * 100.0 / Math.Max(1, top));
                    }
            }
            catch { }
            // En çok işlemci ve RAM kullanan program (son 5 dakika)
            string ustCpu = "", ustRam = ""; double ustCpuY = 0; long ustRamMb = 0;
            var simdi = new Dictionary<int, (string, TimeSpan)>();
            var gecen = (DateTime.Now - oncekiZaman).TotalSeconds;
            var cekirdek = Environment.ProcessorCount;
            var toplamlar = new Dictionary<string, (double cpu, long ram)>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in Process.GetProcesses())
                using (p)
                {
                    try
                    {
                        if (p.Id == 0 || p.Id == 4) continue;
                        var ad = p.ProcessName; long ws = p.WorkingSet64 / 1048576;
                        double y = 0;
                        try
                        {
                            var t = p.TotalProcessorTime; simdi[p.Id] = (ad, t);
                            if (oncekiSure.TryGetValue(p.Id, out var o) && o.ad == ad && gecen > 30) y = (t - o.t).TotalSeconds / gecen / cekirdek * 100;
                        }
                        catch { }
                        toplamlar.TryGetValue(ad, out var v); toplamlar[ad] = (v.cpu + y, v.ram + ws);
                    }
                    catch { }
                }
            foreach (var kv in toplamlar)
            {
                if (kv.Key.Equals("Idle", StringComparison.OrdinalIgnoreCase) || kv.Key.Equals("Memory Compression", StringComparison.OrdinalIgnoreCase)) continue;
                if (kv.Value.cpu > ustCpuY) { ustCpuY = kv.Value.cpu; ustCpu = kv.Key; }
                if (kv.Value.ram > ustRamMb) { ustRamMb = kv.Value.ram; ustRam = kv.Key; }
            }
            bool ilkOlcum = oncekiZaman == DateTime.MinValue;
            oncekiSure = simdi; oncekiZaman = DateTime.Now;
            int sic = Sicaklik();
            var satir = string.Join("|", Satir.Zaman(DateTime.Now), (int)Math.Round(c), h < 0 ? -1 : (int)Math.Round(h), mhz, sic, ramYuzde, ramMb,
                d < 0 ? -1 : (int)Math.Round(100 - Math.Min(100, d)), Satir.T(ustCpu) + ":" + (int)Math.Round(ustCpuY), Satir.T(ustRam) + ":" + ustRamMb);
            if (ilkOlcum && c <= 0) return; // sayaçların ilk değeri anlamsız
            OzeteEkle((int)Math.Round(c), ramYuzde, d < 0 ? -1 : (int)Math.Round(100 - Math.Min(100, d)), g < 0 ? -1 : (int)Math.Round(g * 1000));
            lock (k)
            {
                Directory.CreateDirectory(AjanAyar.Klasor);
                File.AppendAllText(Dosya, satir + "\n");
                var l = File.ReadAllLines(Dosya);
                if (l.Length > 700) File.WriteAllLines(Dosya, l.Skip(l.Length - 576));
            }
            // Yavaşlama uyarısı (son 1 saat): işlemci gerçekten çalışırken (yük ≥ %50, en az 5 ölçüm) hızının ortancası
            // %55'in altındaysa; ya da art arda 3 ölçüm 95° ve üstü ya da RAM %95 ve üstü. Boşta düşük hız sayılmaz.
            int ci = (int)Math.Round(c), hi = h < 0 ? -1 : (int)Math.Round(h);
            List<int> yuk; List<(int c, int h, int ram, int sic)> son3;
            lock (sonOlcumler)
            {
                sonOlcumler.Enqueue((ci, hi, ramYuzde, sic));
                while (sonOlcumler.Count > 12) sonOlcumler.Dequeue();
                yuk = sonOlcumler.Where(x => x.c >= 50 && x.h >= 0).Select(x => x.h).OrderBy(x => x).ToList();
                son3 = sonOlcumler.Reverse().Take(3).ToList();
            }
            bool hizDusuk = yuk.Count >= 5 && yuk[yuk.Count / 2] < 55;
            bool sicak = son3.Count == 3 && son3.All(x => x.sic >= 95);
            bool ramDolu = son3.Count == 3 && son3.All(x => x.ram >= 95);
            if (hizDusuk || sicak || ramDolu)
            {
                var neden = new List<string>();
                if (hizDusuk) neden.Add("işlemci yük altında " + (mx > 0 ? (mx * yuk[yuk.Count / 2] / 100 / 1000.0).ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("tr-TR")) + " GHz'de" : "%" + yuk[yuk.Count / 2] + " hızda") + " kalıyor");
                if (sicak) neden.Add("işlemci 15 dakikadır " + sic + "°");
                if (ramDolu) neden.Add("RAM %" + ramYuzde + " dolu (en çok: " + ustRam + ")");
                Uyari = Satir.Zaman(DateTime.Now) + "|" + string.Join(", ", neden);
            }
            else Uyari = "";
        }

        // ------------------------------------------------------------ Teşhis için bilgiler
        static int OlayAdet(string kayit, string sorgu)
        {
            int n = 0;
            try
            {
                using (var r = new EventLogReader(new EventLogQuery(kayit, PathType.LogName, sorgu)))
                    for (var e = r.ReadEvent(); e != null && n < 999; e = r.ReadEvent()) using (e) n++;
            }
            catch { }
            return n;
        }

        public static string GucPlani() { try { return Calistir("powercfg.exe", "/getactivescheme", 10000); } catch { return ""; } }

        public static bool HizliBaslatma()
        {
            try { using (var r = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Power")) return (r?.GetValue("HiberbootEnabled") as int? ?? 0) == 1; }
            catch { return false; }
        }

        /// <summary>Sistem diskinin (C:) hata olayları, yalnızca disk sürücüsünün kendisinden (başka kaynakların aynı
        /// numaralı olayları ve USB diskler sayılmaz). Gerçek hata (7, 51, Ntfs 55) kaç farklı günde görüldüğüyle,
        /// 153 (yeniden denendi, çoğunlukla zararsız) ayrı sayılır.</summary>
        static void DiskOlaylari(Mesaj r, int sistemDisk, string zaman)
        {
            string sistemHarf = Path.GetPathRoot(Environment.SystemDirectory).Substring(0, 1).ToUpperInvariant();
            var sorgu = "*[System[((Provider[@Name='disk'] and (EventID=7 or EventID=51 or EventID=153)) or (Provider[@Name='Ntfs' or @Name='Microsoft-Windows-Ntfs'] and EventID=55) or " +
                        "(Provider[@Name='storahci' or @Name='stornvme' or @Name='iaStorA' or @Name='iaStorAC' or @Name='iaStorAVC' or @Name='iaStorV' or @Name='amdsata' or @Name='amd_sata'] and EventID=129))" + zaman + "]]";
            int hata = 0, y153 = 0, sifirlama = 0; var gunler = new HashSet<DateTime>(); var detay = new List<string>();
            try
            {
                using (var rd = new EventLogReader(new EventLogQuery("System", PathType.LogName, sorgu) { ReverseDirection = true }))
                    for (var e = rd.ReadEvent(); e != null && hata + y153 + sifirlama < 1000; e = rd.ReadEvent())
                        using (e)
                        {
                            string kaynak = e.ProviderName ?? "";
                            if (kaynak == "disk")
                            {
                                // Olay hangi diske ait: \Device\Harddisk1\DR1 gibi; sistem diski değilse (USB bellek) sayılmaz
                                string aygit = ""; try { aygit = Convert.ToString(e.Properties[0].Value); } catch { }
                                var m = System.Text.RegularExpressions.Regex.Match(aygit, @"Harddisk(\d+)");
                                if (sistemDisk >= 0 && m.Success && m.Groups[1].Value != sistemDisk.ToString()) continue;
                            }
                            else if (kaynak.Contains("tfs"))
                            {
                                // Ntfs 55: başka sürücü harfi (USB bellek) ise sayılmaz
                                string metin = ""; try { metin = string.Join(" ", e.Properties.Select(p => Convert.ToString(p.Value))); } catch { }
                                var m = System.Text.RegularExpressions.Regex.Match(metin, @"\b([A-Za-z]):");
                                if (m.Success && m.Groups[1].Value.ToUpperInvariant() != sistemHarf) continue;
                            }
                            var z = e.TimeCreated ?? DateTime.Now;
                            string kod = e.Id == 129 ? "129" : kaynak.Contains("tfs") ? "ntfs55" : e.Id.ToString();
                            if (kod == "129") sifirlama++;
                            else if (kod == "153") y153++;
                            else { hata++; gunler.Add(z.Date); }
                            if (detay.Count < 5 && kod != "153") detay.Add(z.ToString("yyyy-MM-dd HH:mm") + "," + kod);
                        }
            }
            catch { }
            r["olay_disk"] = hata.ToString(); r["olay_disk_gun"] = gunler.Count.ToString(); r["olay_disk153"] = y153.ToString();
            r["olay_disk_sifir"] = sifirlama.ToString(); r["olay_disk_detay"] = string.Join(";", detay);
        }

        /// <summary>WHEA: düzeltilemeyen (seviye 1-2) sayısı ve düzeltilmiş (seviye 3) hataların en kalabalık günü.</summary>
        static void Whea(Mesaj r, string zaman)
        {
            r["olay_whea"] = OlayAdet("System", "*[System[Provider[@Name='Microsoft-Windows-WHEA-Logger'] and (Level=1 or Level=2)" + zaman + "]]").ToString();
            var gun = new Dictionary<DateTime, int>();
            foreach (var e in Olaylar("System", "*[System[Provider[@Name='Microsoft-Windows-WHEA-Logger'] and (Level=3 or Level=4)" + zaman + "]]", 1500))
                using (e) { var d = (e.TimeCreated ?? DateTime.Now).Date; gun.TryGetValue(d, out var n); gun[d] = n + 1; }
            r["olay_whea_duz"] = gun.Values.Sum().ToString(); r["olay_whea_duz_gun"] = (gun.Count > 0 ? gun.Values.Max() : 0).ToString();
        }

        public static Mesaj Veri(bool tam = true)
        {
            var sure = Stopwatch.StartNew();
            var r = Mesaj.Basari();
            string zaman = Zaman(7);
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name, MaxClockSpeed, NumberOfCores FROM Win32_Processor"))
                    foreach (ManagementObject o in s.Get()) { r["islemci"] = Convert.ToString(o["Name"]).Trim(); r["max_mhz"] = Convert.ToString(o["MaxClockSpeed"]); r["cekirdek"] = Convert.ToString(o["NumberOfCores"]); }
            }
            catch { }
            if (tam)
            {
                try
                {
                    var taraklar = new List<string>(); long toplam = 0;
                    using (var s = new ManagementObjectSearcher("SELECT Capacity, Speed, ConfiguredClockSpeed FROM Win32_PhysicalMemory"))
                        foreach (ManagementObject o in s.Get())
                        {
                            long cap = Convert.ToInt64(o["Capacity"]); toplam += cap;
                            var hz = Convert.ToString(o["ConfiguredClockSpeed"] ?? o["Speed"]);
                            taraklar.Add(cap / 1073741824 + " GB" + (hz != "" && hz != "0" ? " " + hz + " MHz" : ""));
                        }
                    r["ram_tarak"] = taraklar.Count.ToString(); r["ram_detay"] = string.Join(" + ", taraklar); r["ram_gb"] = (toplam / 1073741824.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
                    using (var s = new ManagementObjectSearcher("SELECT TotalVisibleMemorySize, LastBootUpTime FROM Win32_OperatingSystem"))
                        foreach (ManagementObject o in s.Get())
                        {
                            r["ram_gorunen_gb"] = (Convert.ToInt64(o["TotalVisibleMemorySize"]) / 1048576.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
                            var b = ManagementDateTimeConverter.ToDateTime(Convert.ToString(o["LastBootUpTime"]));
                            r["acilis"] = Satir.Zaman(b);
                        }
                }
                catch { }
                r["guc"] = GucPlani();
                r["hizli_baslatma"] = HizliBaslatma() ? "1" : "0";
                try
                {
                    var c = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));
                    r["disk_bos_gb"] = (c.AvailableFreeSpace / 1073741824.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
                    r["disk_yuzde"] = ((int)(c.AvailableFreeSpace * 100.0 / Math.Max(1, c.TotalSize))).ToString();
                }
                catch { }
                // Son 7 günün olayları
                r["olay_kisma"] = OlayAdet("System", "*[System[Provider[@Name='Microsoft-Windows-Kernel-Processor-Power'] and (EventID=37)" + zaman + "]]").ToString();
                try { Whea(r, zaman); } catch { }
                r["olay_guc41"] = OlayAdet("System", "*[System[Provider[@Name='Microsoft-Windows-Kernel-Power'] and (EventID=41)" + zaman + "]]").ToString();
                r["olay_sicaklik"] = OlayAdet("System", "*[System[Provider[@Name='Microsoft-Windows-Kernel-Power'] and (EventID=86 or EventID=88)" + zaman + "]]").ToString();
                // Yavaş bilgiler (disk SMART, ping, güncelleme, lisans...) arka planda 30 dakikada bir toplanır; burada hazır değer kullanılır
                try { YavasEkle(r); } catch { }
                try { OzetVeriyeEkle(r); } catch { }
                int sistemDisk = Envanter.SistemDiskNo(); r["sistem_disk"] = sistemDisk.ToString();
                try { DiskOlaylari(r, sistemDisk, zaman); } catch { }
                try { Kontrol(r); } catch { }
                try
                {
                    // Sıcaklık: 5 dakikalık ölçümün son değeri (okuma ayrı süreçte yapıldığı için burada beklenmez)
                    r["sicaklik_surucu"] = Sensor.SurucuVar() ? "1" : "0";
                    foreach (var kv in Sensor.SonDeger()) r["sn_" + kv.Key] = kv.Value;
                }
                catch { }
            }
            lock (k) r.Veri = File.Exists(Dosya) ? File.ReadAllBytes(Dosya) : new byte[0];
            // Saat en son yazılır: panel gecikmeyi (gidiş-dönüş - işlem süresi) düşerek karşılaştırır
            r["islem_ms"] = sure.ElapsedMilliseconds.ToString();
            r["saat_utc"] = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture);
            return r;
        }

        // ------------------------------------------------------------ Çöz
        const string YuksekPerformans = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
        static readonly string[] Korunan = { "system", "smss", "csrss", "wininit", "winlogon", "services", "lsass", "svchost", "explorer", "dwm", "sem", "msmpeng", "spoolsv", "fontdrvhost", "registry", "memory compression", "audiodg", "searchindexer", "taskhostw", "sihost", "ctfmon" };

        static string Calistir(string exe, string arg, int ms = 60000) => Komut(exe, arg, ms).metin;

        /// <summary>Komutu çalıştırır; çıktı arka planda okunur, süre dolarsa işlem (alt işlemleriyle) sonlandırılır.</summary>
        static (int kod, string metin, bool asim) Komut(string exe, string arg, int ms, Encoding enc = null)
        {
            var p = new ProcessStartInfo(exe, arg) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, StandardOutputEncoding = enc ?? Encoding.Default };
            using (var x = Process.Start(p))
            {
                var o = x.StandardOutput.ReadToEndAsync(); var e = x.StandardError.ReadToEndAsync();
                string Al(System.Threading.Tasks.Task<string> t, int bekle) { try { return t.Wait(bekle) ? t.Result : ""; } catch { return ""; } }
                if (!x.WaitForExit(ms))
                {
                    AgacOldur(x);
                    return (-1, (Al(o, 2000) + Al(e, 500)).Trim(), true);
                }
                return (x.ExitCode, (Al(o, 10000) + Al(e, 2000)).Trim(), false);
            }
        }

        /// <summary>İşlemi ve başlattığı alt işlemleri sonlandırır.</summary>
        static void AgacOldur(Process x)
        {
            try { using (var k = Process.Start(new ProcessStartInfo("taskkill.exe", "/T /F /PID " + x.Id) { UseShellExecute = false, CreateNoWindow = true })) k.WaitForExit(15000); } catch { }
            try { if (!x.HasExited) x.Kill(); } catch { }
        }

        // ------------------------------------------------------------ İşlem kaydı
        // Çöz ile başlatılan her işlem islemler.txt'ye yazılır; panel sonradan açıldığında da
        // durumu (sürüyor / bitti / hata), ilerlemesi ve sonucu görülür.
        // Satır: id|baslangic|bitis|islem|ad|durum(s,t,h,y)|ilerleme(%)|asama|sonuc|ek
        class Kayit { public string Id, Bas, Bit = "", Islem, Ad = "", Durum = "s", Ilerleme = "", Asama = "", Sonuc = "", Ek = ""; public int Taban, Agirlik = 100, EnCok = -1; public string AsamaAd = ""; }
        static string IslemDosya => Path.Combine(AjanAyar.Klasor, "islemler.txt");
        static readonly object ik = new object();
        static readonly HashSet<string> suren = new HashSet<string>();
        /// <summary>Şu an süren uzun iş sayısı (kapanma ve güncelleme bunu bekler).</summary>
        public static int SurenIsSayisi { get { lock (ik) return suren.Count; } }
        static string Simdi() => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

        static List<Kayit> KayitlariOku()
        {
            var l = new List<Kayit>();
            try
            {
                if (File.Exists(IslemDosya))
                    foreach (var x in File.ReadAllLines(IslemDosya, Encoding.UTF8))
                    {
                        var p = x.Split('|'); if (p.Length < 10) continue;
                        l.Add(new Kayit { Id = p[0], Bas = p[1], Bit = p[2], Islem = p[3], Ad = p[4], Durum = p[5], Ilerleme = p[6], Asama = p[7], Sonuc = p[8], Ek = p[9] });
                    }
            }
            catch { }
            return l;
        }

        static void Yaz(Kayit r)
        {
            lock (ik)
            {
                var l = KayitlariOku();
                int i = l.FindIndex(x => x.Id == r.Id);
                if (i >= 0) l[i] = r; else l.Add(r);
                if (l.Count > 40) l = l.Skip(l.Count - 40).ToList();
                try
                {
                    Directory.CreateDirectory(AjanAyar.Klasor);
                    File.WriteAllLines(IslemDosya, l.Select(x => string.Join("|", new[] { x.Id, x.Bas, x.Bit, x.Islem, x.Ad, x.Durum, x.Ilerleme, x.Asama, x.Sonuc, x.Ek }.Select(Satir.T))), Encoding.UTF8);
                }
                catch { }
            }
        }

        static void Bitir(Kayit r, bool ok, string sonuc, string ek = "")
        {
            r.Bit = Simdi(); r.Durum = ok ? "t" : "h"; r.Sonuc = sonuc; r.Ek = ek; if (ok) r.Ilerleme = "100";
            Yaz(r); lock (ik) suren.Remove(r.Id);
            Gunluk.Yaz("İşlem " + r.Islem + ": " + sonuc);
            // Onarım sonrası taramada eski (önbellekteki) değerler görünmesin
            if (r.Islem != "anlik") YavasGecersiz(); // ölçüm salt okur
        }

        /// <summary>Servis başlarken çağrılır: önceki çalışmadan "sürüyor" kalan kayıtlar yarıda kalmıştır.</summary>
        static void YaridaKalanlariIsaretle()
        {
            lock (ik)
                foreach (var x in KayitlariOku().Where(x => x.Durum == "s" && !suren.Contains(x.Id)))
                { x.Durum = "y"; x.Bit = Simdi(); x.Sonuc = "Yarıda kaldı (bilgisayar kapandı ya da Sem yeniden başladı)"; Yaz(x); }
        }

        /// <summary>İşlem listesi (panel Teşhis'te gösterir). Servis yeniden başladıysa yarıda kalanlar işaretlenir.</summary>
        public static Mesaj Islemler()
        {
            var r = Mesaj.Basari("");
            lock (ik)
            {
                foreach (var x in KayitlariOku().Where(x => x.Durum == "s" && !suren.Contains(x.Id)))
                { x.Durum = "y"; x.Bit = Simdi(); x.Sonuc = "Yarıda kaldı (bilgisayar kapandı ya da Sem yeniden başladı)"; Yaz(x); }
                try { r.Veri = File.Exists(IslemDosya) ? File.ReadAllBytes(IslemDosya) : new byte[0]; } catch { }
            }
            return r;
        }

        /// <summary>DURUM için: son biten işlem (panel Etkinlik'e yazar).</summary>
        public static string SonBiten()
        {
            try
            {
                var x = KayitlariOku().Where(k => k.Durum != "s" && k.Bit != "").OrderBy(k => k.Bit).LastOrDefault();
                return x == null ? "" : x.Id + "|" + x.Bit + "|" + x.Islem + "|" + x.Durum + "|" + Satir.T(x.Sonuc);
            }
            catch { return ""; }
        }

        public static Mesaj Coz(string islem, string ad)
        {
            lock (ik)
                if ((Uzun.Contains(islem) || islem == "diskonar") && KayitlariOku().Any(x => (x.Islem == islem || x.Islem == "checkup" || islem == "checkup") && Uzun.Contains(x.Islem) && x.Durum == "s" && suren.Contains(x.Id)))
                    return Mesaj.Hata("Bu işlem (ya da check-up) zaten sürüyor");
            var r = new Kayit { Id = YeniId(), Bas = Simdi(), Islem = islem, Ad = ad ?? "" };
            lock (ik) suren.Add(r.Id);
            Yaz(r);
            // Uzun işler arka planda; kısa olanlar hemen sonuçlanır
            if (Uzun.Contains(islem))
            {
                new Thread(() =>
                {
                    try { UzunCalistir(r); }
                    catch (Exception e) { Bitir(r, false, e.Message); }
                }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
                var m = Mesaj.Basari("Başladı"); m["id"] = r.Id; return m;
            }
            Mesaj sonuc;
            try { sonuc = Kisa(islem, ad, r); } catch (Exception e) { sonuc = Mesaj.Hata(e.Message); }
            Bitir(r, sonuc.Tamam, sonuc["aciklama"], sonuc["ek"]);
            sonuc["id"] = r.Id;
            return sonuc;
        }

        static Mesaj Kisa(string islem, string ad, Kayit kayit)
        {
            switch (islem)
            {
                case "guc":
                {
                    var eski = System.Text.RegularExpressions.Regex.Match(GucPlani(), "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}").Value;
                    if (eski != "") GeriYaz(kayit.Id, new Dictionary<string, string> { ["tur"] = "guc", ["guid"] = eski });
                    Calistir("powercfg.exe", "/setactive " + YuksekPerformans);
                    if (!GucPlani().Contains(YuksekPerformans))
                    {
                        // Bazı Windows'larda plan gizlidir: kopyası oluşturulup etkinleştirilir
                        var cikti = Calistir("powercfg.exe", "-duplicatescheme " + YuksekPerformans);
                        var m = System.Text.RegularExpressions.Regex.Match(cikti, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
                        if (m.Success) Calistir("powercfg.exe", "/setactive " + m.Value);
                    }
                    // Prizdeyken uykuya geçmesin (uykudan dönüşte yavaş kalma sorunlarını da önler)
                    Calistir("powercfg.exe", "/change standby-timeout-ac 0");
                    var g = GucPlani();
                    return g.Contains("8c5e7fda") || g.IndexOf("performans", StringComparison.OrdinalIgnoreCase) >= 0 || g.IndexOf("performance", StringComparison.OrdinalIgnoreCase) >= 0
                        ? GeriliBasari("Güç ayarı Yüksek performans yapıldı, uyku kapatıldı. Hemen geçerli.", eski != "") : Mesaj.Hata("Güç ayarı değiştirilemedi: " + g);
                }
                case "hizlibaslat":
                {
                    using (var r = Registry.LocalMachine.CreateSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Power")) r.SetValue("HiberbootEnabled", 0, RegistryValueKind.DWord);
                    bool ok = !HizliBaslatma();
                    if (ok) GeriYaz(kayit.Id, new Dictionary<string, string> { ["tur"] = "hizlibaslat" });
                    return ok ? GeriliBasari("Hızlı başlatma kapatıldı. Bir sonraki kapatıp açışta bilgisayar tam sıfırlanarak açılacak.", true) : Mesaj.Hata("Ayar yazılamadı");
                }
                case "program":
                {
                    if (string.IsNullOrWhiteSpace(ad) || Korunan.Contains(ad.ToLowerInvariant())) return Mesaj.Hata("Bu program kapatılamaz (Windows'un parçası)");
                    int n = 0;
                    foreach (var p in Process.GetProcessesByName(ad)) using (p) try { p.Kill(); n++; } catch { }
                    // Açılışta çalışıyorsa açılıştan çıkar (yalnızca Run anahtarları; kaldırmaz)
                    int c = 0;
                    var anahtarlar = new List<RegistryKey>();
                    try { anahtarlar.Add(Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true)); } catch { }
                    try { anahtarlar.Add(Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", true)); } catch { }
                    try { foreach (var sid in Registry.Users.GetSubKeyNames().Where(x => x.StartsWith("S-1-5-21-") && !x.EndsWith("_Classes"))) anahtarlar.Add(Registry.Users.OpenSubKey(sid + @"\Software\Microsoft\Windows\CurrentVersion\Run", true)); } catch { }
                    foreach (var a in anahtarlar.Where(x => x != null))
                        using (a)
                            foreach (var v in a.GetValueNames())
                                if ((Convert.ToString(a.GetValue(v)) ?? "").IndexOf(ad + ".exe", StringComparison.OrdinalIgnoreCase) >= 0) { try { a.DeleteValue(v); c++; } catch { } }
                    bool kaldi = Process.GetProcessesByName(ad).Length > 0;
                    if (n == 0 && c == 0) return Mesaj.Basari(ad + " zaten çalışmıyordu");
                    return kaldi ? Mesaj.Hata(ad + " kapatılamadı, hâlâ çalışıyor") : Mesaj.Basari(ad + " kapatıldı" + (c > 0 ? " ve açılışta kendiliğinden başlaması engellendi" : " (açılışta tekrar başlayabilir)"));
                }
                case "diskonar":
                {
                    // Sorunlu kesimleri bir sonraki açılışta onarır (Windows kilitli diski açılışta düzeltir)
                    var o = Calistir("cmd.exe", "/c echo Y| chkdsk C: /spotfix", 120000);
                    return Mesaj.Basari("Onarım bir sonraki açılışa ayarlandı. Bilgisayar yeniden başlayınca birkaç dakika onarım ekranı görünür.");
                }
            }
            return KisaYeni(islem, ad, kayit);
        }

        static bool BaglantiMi(string yol) { try { return (File.GetAttributes(yol) & FileAttributes.ReparsePoint) != 0; } catch { return true; } }

        static void TempTemizle(Kayit r)
        {
            long silinen = 0; int adet = 0;
            var klasorler = new List<string> { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp") };
            try { foreach (var u in Directory.GetDirectories(@"C:\Users")) if (!BaglantiMi(u)) klasorler.Add(Path.Combine(u, @"AppData\Local\Temp")); } catch { }
            var dosyalar = new List<string>();
            r.Asama = "Dosyalar listeleniyor"; Yaz(r);
            foreach (var kl in klasorler.Where(Directory.Exists))
            {
                if (BaglantiMi(kl)) continue;
                var yigin = new Stack<string>();
                yigin.Push(kl);
                while (yigin.Count > 0)
                {
                    var cur = yigin.Pop();
                    try { foreach (var f in Directory.GetFiles(cur)) if (!BaglantiMi(f)) dosyalar.Add(f); } catch { }
                    try { foreach (var alt in Directory.GetDirectories(cur)) if (!BaglantiMi(alt)) yigin.Push(alt); } catch { }
                }
            }
            r.Asama = dosyalar.Count + " dosya inceleniyor"; Yaz(r);
            var sonYaz = DateTime.Now;
            for (int i = 0; i < dosyalar.Count; i++)
            {
                try { var fi = new FileInfo(dosyalar[i]); if ((fi.Attributes & FileAttributes.ReparsePoint) == 0 && fi.LastWriteTime < DateTime.Now.AddDays(-2)) { long b = fi.Length; fi.Delete(); silinen += b; adet++; } } catch { }
                if ((DateTime.Now - sonYaz).TotalSeconds > 2) { sonYaz = DateTime.Now; r.Ilerleme = (i * 100 / Math.Max(1, dosyalar.Count)).ToString(); r.Asama = adet + " dosya silindi (" + silinen / 1048576 + " MB)"; Yaz(r); }
            }
            r.Asama = "";
            Bitir(r, true, adet + " dosya silindi, " + (silinen / 1048576) + " MB yer açıldı" + (adet == 0 ? " (temizlenecek eski dosya yoktu)" : ""));
        }

        static void DiskTara(Kayit r) { var x = DiskTaraIc(r, ""); r.Asama = ""; Bitir(r, x.ok, x.sonuc, x.ek); }

        static (bool ok, string sonuc, string ek) DiskTaraIc(Kayit r, string onek)
        {
            // chkdsk /scan: disk kullanılırken salt tarama yapar. İlerlemeyi satır satır okuyup kaydeder; 3 saatte bitmezse durdurulur.
            Encoding oem; try { oem = Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage); } catch { oem = Encoding.Default; }
            var asamaRx = new System.Text.RegularExpressions.Regex(@"^\s*(Stage|Aşama|A.ama)\s*(\d)\s*:\s*(.+)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var topRx = new System.Text.RegularExpressions.Regex(@"(Total|Toplam)\s*:\s*%?\s*(\d{1,3})", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var sonYaz = DateTime.MinValue;
            r.AsamaAd = onek + "Disk taraması başlıyor"; r.Asama = r.AsamaAd; Ilerle(r, "0"); Yaz(r);
            var x = Izle("chkdsk.exe", "C: /scan", oem, s =>
            {
                var a = asamaRx.Match(s);
                if (a.Success) { r.AsamaAd = onek + "Disk · bölüm " + a.Groups[2].Value + "/3: " + a.Groups[3].Value.Trim().TrimEnd('.', ' '); r.Asama = r.AsamaAd; }
                var t = topRx.Match(s);
                if (t.Success) Ilerle(r, t.Groups[2].Value);
                if (a.Success || (DateTime.Now - sonYaz).TotalSeconds > 3) { sonYaz = DateTime.Now; Yaz(r); }
            }, 180);
            // chkdsk çıkış kodu: 0 temiz, 1 hata bulunup düzeltildi, 2 temizlik yapıldı, 3 hata var (onarım gerekli)
            int kod = x.kod;
            var son = x.metin.Split('\n').Select(y => y.Trim()).Where(y => y != "" && !topRx.IsMatch(y)).ToList();
            var ozet = string.Join(" ", son.Skip(Math.Max(0, son.Count - 2)));
            DetayEkle(r, "Disk taraması (chkdsk C: /scan)", new[] { "Sonuç kodu " + kod + (kod == 0 ? " (temiz)" : kod == 1 ? " (hata bulunup düzeltildi)" : kod == 3 ? " (hata var, onarım gerekli)" : "") }
                .Concat(son.Where(y => !asamaRx.IsMatch(y) && YuzdeVarMi(y) == false).Skip(Math.Max(0, son.Count - 25)).Select(y => "- " + y)));
            if (kod == 0 || kod == 2) return (true, "Disk temiz, sorun bulunmadı.", "");
            if (kod == 1) return (true, "Hatalar bulundu ve düzeltildi.", "");
            if (kod == 3) return (false, "Diskte hata bulundu, onarım gerekiyor. " + ozet, "diskonar");
            return (false, "Tarama tamamlanamadı. " + ozet, "");
        }
    }
}
