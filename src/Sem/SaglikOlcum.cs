// Yavaşlık tespiti (1.9.32): günlük özet, "şu an" ölçümü, açılışı geciktirenler, yeni kurulanlar, kurulamayan güncellemeler.
// Sürekli çalışan bir test yoktur: günlük özet 5 dakikalık ölçümden hesaplanır; "şu an" ölçümü yalnız istenince 1 dakika sürer.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using Sem.Mantik;
using Sem.Ortak;

namespace Sem.Ajan
{
    static partial class Performans
    {
        static string OzetDosya => Path.Combine(AjanAyar.Klasor, "gunluk_ozet.txt");
        static readonly object ozk = new object();
        const int OzetGun = 30;

        static List<GunOzeti> OzetOku()
        {
            foreach (var y in new[] { OzetDosya, OzetDosya + ".yedek" })
                if (File.Exists(y)) return File.ReadAllLines(y).Select(GunOzeti.Oku).Where(x => x != null).ToList(); // okunamazsa hata: geçmişin üzerine yazılmasın
            return new List<GunOzeti>();
        }

        /// <summary>5 dakikalık ölçüm günün özetine eklenir (ek ölçüm yapılmaz).</summary>
        static void OzeteEkle(int cpu, int ram, int disk, int diskMs)
        {
            lock (ozk)
                try
                {
                    var l = OzetOku();
                    var g = l.FirstOrDefault(x => x.Gun == DateTime.Today);
                    if (g == null) l.Add(g = new GunOzeti { Gun = DateTime.Today });
                    g.Ekle(cpu, ram, disk, diskMs);
                    Directory.CreateDirectory(AjanAyar.Klasor);
                    File.WriteAllLines(OzetDosya + ".tmp", l.Where(x => (DateTime.Today - x.Gun).TotalDays <= OzetGun).OrderBy(x => x.Gun).Select(x => x.Yaz()));
                    if (File.Exists(OzetDosya)) File.Replace(OzetDosya + ".tmp", OzetDosya, OzetDosya + ".yedek", true); else File.Move(OzetDosya + ".tmp", OzetDosya);
                }
                catch { }
        }

        static void OzetVeriyeEkle(Mesaj r)
        {
            lock (ozk) try { r["gunluk"] = string.Join(";", OzetOku().Select(x => x.Yaz())); } catch { }
        }

        // ------------------------------------------------------------ Yavaş bilgiler (30 dakikada bir, önbellekten)
        static void YavaslikBilgileri(Mesaj r)
        {
            void Dene(Action a) { try { a(); } catch { } }
            // Windows'un açılış izleme günlüğü: 101 program, 102 sürücü, 103 hizmet açılışı geciktirdi (son 30 gün)
            Dene(() =>
            {
                var top = new Dictionary<string, (int ms, int n)>(StringComparer.OrdinalIgnoreCase);
                foreach (var e in Olaylar("Microsoft-Windows-Diagnostics-Performance/Operational", "*[System[(EventID=101 or EventID=102 or EventID=103)" + Zaman(30) + "]]", 200))
                    using (e)
                    {
                        var ad = XmlVeri(e, "FriendlyName"); if (ad == "") ad = XmlVeri(e, "Name");
                        int ms; if (ad == "" || !int.TryParse(XmlVeri(e, "DegradationTime"), out ms) || ms <= 0) continue;
                        ad = ad.Replace(";", " ").Replace(":", " ");
                        top.TryGetValue(ad, out var v); top[ad] = (v.ms + ms, v.n + 1);
                    }
                // Biçim: ad:ortalama gecikme (sn):kaç açılışta
                r["acilis_geciken"] = string.Join(";", top.Where(x => x.Value.n >= 2 && x.Value.ms / x.Value.n >= 2000).OrderByDescending(x => x.Value.ms).Take(5)
                    .Select(x => x.Key + ":" + x.Value.ms / x.Value.n / 1000 + ":" + x.Value.n));
            });
            // Son 30 günde kurulan programlar (yavaşlığın başladığı tarihle karşılaştırmak için)
            Dene(() =>
            {
                var l = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
                foreach (var yol in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" })
                    using (var k = Registry.LocalMachine.OpenSubKey(yol))
                    {
                        if (k == null) continue;
                        foreach (var n in k.GetSubKeyNames())
                            using (var a = k.OpenSubKey(n))
                            {
                                var ad = Convert.ToString(a?.GetValue("DisplayName")) ?? "";
                                DateTime d;
                                if (ad == "" || Convert.ToString(a.GetValue("SystemComponent")) == "1") continue;
                                if (!DateTime.TryParseExact(Convert.ToString(a.GetValue("InstallDate")), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) continue;
                                if ((DateTime.Today - d).TotalDays <= OzetGun) l[ad.Replace(";", " ").Replace(",", " ")] = d;
                            }
                    }
                r["yeni_kurulan"] = string.Join(";", l.OrderByDescending(x => x.Value).Take(15).Select(x => x.Value.ToString("yyyy-MM-dd") + "," + x.Key));
            });
            // Kurulamayan güncellemeler: sonradan kurulanlar sayılmaz
            Dene(() =>
            {
                var l = new List<GuncellemeOlayi>();
                foreach (var e in Olaylar("System", "*[System[Provider[@Name='Microsoft-Windows-WindowsUpdateClient'] and (EventID=19 or EventID=20)" + Zaman(30) + "]]", 1000))
                    using (e) l.Add(new GuncellemeOlayi { Zaman = e.TimeCreated ?? DateTime.Now, Basarili = e.Id == 19, Baslik = XmlVeri(e, "updateTitle"), Kimlik = XmlVeri(e, "updateGuid"), Kod = XmlVeri(e, "errorCode") });
                r["wu_liste"] = string.Join(";", GuncellemeHatalari.Coz(l).Take(5).Select(x => x.Ad.Replace(";", " ").Replace("|", " ") + "|" + x.Kod + "|" + x.Adet + "|" + x.Son.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)));
                r["wu_v"] = "2";
            });
        }

        // ------------------------------------------------------------ "Şu an" ölçümü
        [StructLayout(LayoutKind.Sequential)]
        struct IoSayac { public ulong OkumaAdet, YazmaAdet, DigerAdet, OkumaBayt, YazmaBayt, DigerBayt; }
        [DllImport("kernel32.dll")] static extern bool GetProcessIoCounters(IntPtr islem, out IoSayac sayac);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint erisim, bool devral, int id);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        /// <summary>Sınırlı erişimle okunur (korumalı süreçlerde tam erişim reddedilir); okunamazsa 0.</summary>
        static ulong Io(int id)
        {
            var h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, id);
            if (h == IntPtr.Zero) return 0;
            try { return GetProcessIoCounters(h, out var io) ? io.OkumaBayt + io.YazmaBayt : 0; }
            finally { CloseHandle(h); }
        }

        class Izlenen { public string Ad; public TimeSpan Cpu; public ulong Io; }

        static Dictionary<int, Izlenen> Programlar(Dictionary<string, long> ram)
        {
            var d = new Dictionary<int, Izlenen>();
            foreach (var p in Process.GetProcesses())
                using (p)
                {
                    try
                    {
                        if (p.Id == 0 || p.Id == 4 || p.ProcessName == "Memory Compression") continue;
                        if (ram != null) { ram.TryGetValue(p.ProcessName, out var m); ram[p.ProcessName] = m + p.WorkingSet64 / 1048576; }
                        var x = new Izlenen { Ad = p.ProcessName };
                        x.Cpu = p.TotalProcessorTime;
                        d[p.Id] = x;
                        try { x.Io = Io(p.Id); } catch { }
                    }
                    catch { }
                }
            return d;
        }

        /// <summary>sure saniye boyunca 2 saniyede bir ölçer; en olası nedeni yazar. Yalnız istenince çalışır.</summary>
        public static string SuAnOlc(int sure, Action<int> ilerleme = null)
        {
            var mhz = MaxMhz();
            PerformanceCounter Sayac(string k, string ad, string ornek) { try { var c = new PerformanceCounter(k, ad, ornek); c.NextValue(); return c; } catch { return null; } }
            using (var cpuS = Sayac("Processor Information", "% Processor Utility", "_Total") ?? Sayac("Processor", "% Processor Time", "_Total"))
            using (var hizS = Sayac("Processor Information", "% Processor Performance", "_Total"))
            using (var bosS = Sayac("PhysicalDisk", "% Idle Time", "_Total"))
            using (var gecS = Sayac("PhysicalDisk", "Avg. Disk sec/Transfer", "_Total"))
            {
                var ozet = new GunOzeti { Gun = DateTime.Today };
                var hizlar = new List<int>(); int ramSon = -1; long toplamMb = 0;
                var ilk = Programlar(null); var bas = Stopwatch.StartNew();
                while (bas.Elapsed.TotalSeconds < sure)
                {
                    Thread.Sleep(2000);
                    float c = Oku(cpuS), h = Oku(hizS), b = Oku(bosS), g = Oku(gecS);
                    try
                    {
                        using (var s = new System.Management.ManagementObjectSearcher("SELECT FreePhysicalMemory, TotalVisibleMemorySize FROM Win32_OperatingSystem"))
                            foreach (System.Management.ManagementObject o in s.Get())
                            {
                                long bosKb = Convert.ToInt64(o["FreePhysicalMemory"]), top = Convert.ToInt64(o["TotalVisibleMemorySize"]);
                                toplamMb = top / 1024; ramSon = (int)((top - bosKb) * 100 / Math.Max(1, top));
                            }
                    }
                    catch { }
                    ozet.Ekle((int)c, ramSon, b < 0 ? -1 : (int)(100 - Math.Min(100, b)), g < 0 ? -1 : (int)(g * 1000));
                    if (h >= 0 && c >= 50) hizlar.Add((int)h);
                    ilerleme?.Invoke((int)Math.Min(95, bas.Elapsed.TotalSeconds * 100 / sure));
                }
                var ram = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                var son = Programlar(ram); double gecen = Math.Max(1, bas.Elapsed.TotalSeconds);
                var cpuP = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase); var ioP = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in son)
                {
                    if (!ilk.TryGetValue(kv.Key, out var o) || o.Ad != kv.Value.Ad) continue;
                    cpuP.TryGetValue(o.Ad, out var a); cpuP[o.Ad] = a + (kv.Value.Cpu - o.Cpu).TotalSeconds / gecen / Environment.ProcessorCount * 100;
                    ioP.TryGetValue(o.Ad, out var i); ioP[o.Ad] = i + (kv.Value.Io >= o.Io ? (kv.Value.Io - o.Io) / gecen / 1048576 : 0);
                }
                // Windows'un kendi süreçleri "kapatın" diye önerilmez
                bool Sistem(string ad) => Sem.Yonetici.Teshis.Windows.Contains(ad.ToLowerInvariant()) || Korunan.Contains(ad.ToLowerInvariant());
                string Ust(Dictionary<string, double> d, double enAz) { var x = d.Where(v => !Sistem(v.Key)).OrderByDescending(v => v.Value).FirstOrDefault(); return x.Key != null && x.Value >= enAz ? x.Key : ""; }
                var bilgi = new Mesaj(); try { YavasEkle(bilgi); } catch { }
                hizlar.Sort();
                var girdi = new YavaslikGirdisi
                {
                    Olcum = ozet.Olcum, CpuOran = ozet.Olcum == 0 ? 0 : (double)ozet.CpuDolu / ozet.Olcum, RamOran = ozet.Olcum == 0 ? 0 : (double)ozet.RamDolu / ozet.Olcum,
                    DiskOran = ozet.Olcum == 0 ? 0 : (double)ozet.DiskDolu / ozet.Olcum, DiskMs = gecS == null ? -1 : ozet.DiskMs,
                    HizYuzde = hizlar.Count >= 3 ? hizlar[hizlar.Count / 2] : -1, Sicaklik = Sicaklik(), RamGb = toplamMb / 1024.0,
                    CpuProgram = Ust(cpuP, 15), DiskProgram = Ust(ioP, 2), RamProgram = ram.Where(x => !Sistem(x.Key)).OrderByDescending(x => x.Value).Select(x => x.Key).FirstOrDefault() ?? "",
                    Hdd = bilgi["sistem_disk_tur"] == "HDD",
                    DiskAriza = bilgi["smart_uyari"] == "1" || bilgi["sistem_disk_saglik"] == "Arızalı" || bilgi["sistem_disk_saglik"] == "Arızalanıyor"
                };
                try { var d = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)); girdi.BosYerKritik = d.AvailableFreeSpace < Saglik.KritikBosGb * 1073741824.0; } catch { }
                var tr = CultureInfo.GetCultureInfo("tr-TR");
                var sb = new StringBuilder();
                var nedenler = Yavaslik.Nedenler(girdi);
                if (nedenler.Count == 0) sb.Append("Ölçüm sırasında belirgin bir zorlanma görülmedi.");
                else foreach (var n in nedenler) sb.Append(n.Guven + ": " + n.Baslik + ". " + n.Kanit + " " + n.Oneri + " ");
                sb.Append(" (" + (int)gecen + " sn ölçüm; bellek %" + ramSon + " dolu");
                if (girdi.DiskMs >= 0) sb.Append(", disk yanıtı " + girdi.DiskMs.ToString(tr) + " ms");
                if (girdi.CpuProgram != "") sb.Append(", en çok işlemci: " + girdi.CpuProgram);
                if (girdi.DiskProgram != "") sb.Append(", en çok disk: " + girdi.DiskProgram);
                sb.Append(")");
                return sb.ToString().Trim();
            }
        }
    }
}
