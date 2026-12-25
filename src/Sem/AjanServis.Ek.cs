using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using Sem.Ortak;

namespace Sem.Ajan
{
    /// <summary>
    /// 2.x ek özellikleri (ajan tarafı): sürüm tablosu bilgileri, toplantı modu, akşam bakımı, gece yedeği listesi, yazıcı kâğıt durumu.
    /// Eski paneller bu komutları göndermez; eski ajanlar "Bilinmeyen komut" der, panel "Sem güncellenmeli" gösterir.
    /// </summary>
    public partial class AjanServis
    {
        /// <summary>Komut sürümü: panel hangi ek komutların bu bilgisayarda olduğunu buradan anlar.</summary>
        const string EkSurum = "1";

        Mesaj EkKomut(Mesaj m)
        {
            switch (m.Komut)
            {
                case "TOPLANTI": return Toplanti(m);
                case "BAKIM": return Bakim(m);
                case "YEDEK_LISTE": return YedekListe(m);
                case "IS_KART": return IsKart(m);
                case "NOT_KART": return NotKart(m);
                case "PV_YEDEK_LISTE": return PvYedekListe();
                case "PV_YEDEK_YAZ": return PvYedekYaz(m);
                case "PV_YEDEK_AL": return PvYedekAl(m);
            }
            return null;
        }

        // ---------------------------------------------------------------- DURUM ekleri (sürüm tablosu)
        DateTime ekDurumZaman = DateTime.MinValue;
        string bosGb = "", yenidenBekliyor = "", semTarih = "";

        void EkDurum(Mesaj r)
        {
            if ((DateTime.Now - ekDurumZaman).TotalMinutes >= 5)
            {
                ekDurumZaman = DateTime.Now;
                try { bosGb = (new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)).AvailableFreeSpace / 1073741824.0).ToString("0.#", CultureInfo.InvariantCulture); } catch { bosGb = ""; }
                try
                {
                    bool b = false;
                    using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending")) b |= k != null;
                    using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired")) b |= k != null;
                    yenidenBekliyor = b ? "1" : "0";
                }
                catch { yenidenBekliyor = ""; }
                try { semTarih = File.Exists(AjanAyar.KurulumExe) ? File.GetLastWriteTime(AjanAyar.KurulumExe).ToString("yyyy-MM-dd") : ""; } catch { semTarih = ""; }
            }
            try { IsKartDurum(r); r["not_kart"] = NotKartDamgasi(); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            r["ek"] = EkSurum;
            r["bos_gb"] = bosGb; r["yeniden_bekliyor"] = yenidenBekliyor; r["sem_tarih"] = semTarih;
            r["toplanti"] = ToplantiAktif ? ayar.ToplantiBitis : "";
            r["bakim_sonuc"] = ayar.BakimSonuc;
            if (ayar.Yonetici) r["yazici_durum"] = yaziciDurum;
        }

        void EkTik()
        {
            ToplantiKontrol();
            if (ayar.Yonetici) YaziciDurumDenetle();
        }

        // ---------------------------------------------------------------- Toplantı / etkinlik modu
        /// <summary>Toplantı modu açık mı: otomatik kapanma bekler, duyurular ve gelen dosya kartları ertelenir.</summary>
        bool ToplantiAktif => ToplantiBitisi() is DateTime b && b > DateTime.Now;

        DateTime? ToplantiBitisi()
        {
            var a = ayar; DateTime b;
            if (a == null || a.ToplantiBitis == "" || !DateTime.TryParse(a.ToplantiBitis, null, DateTimeStyles.RoundtripKind, out b)) return null;
            return b;
        }

        /// <summary>Toplantı kapanma saatinden sonra bittiyse bilgisayar hemen kapanmaz: uyarı süresi kadar zaman tanınır.</summary>
        DateTime ToplantiSonrasi(DateTime hedef)
        {
            var b = ToplantiBitisi();
            if (b == null || b.Value.Date != hedef.Date) return hedef;
            var enErken = b.Value.AddMinutes(ayar.UyariDk + 1);
            return hedef < enErken ? enErken : hedef;
        }

        readonly Dictionary<string, int> toplantiDosya = new Dictionary<string, int>();

        void ToplantiDosyaSay(string kimden, string adet)
        {
            int n; if (!int.TryParse(adet, out n) || n < 1) n = 1;
            lock (toplantiDosya) { int v; toplantiDosya.TryGetValue(kimden ?? "", out v); toplantiDosya[kimden ?? ""] = v + n; }
        }

        void ToplantiKontrol()
        {
            var b = ToplantiBitisi();
            if (b == null || b.Value > DateTime.Now) return;
            // Bitti: ayar temizlenir (ToplantiSonrasi aynı gün için bitiş anını kullanmaya devam etsin diye o gün boyunca tutulur)
            if (b.Value.Date != DateTime.Today) { AyarDegistir(a => a.ToplantiBitis = ""); return; }
            if (toplantiBitti == b.Value) return;
            toplantiBitti = b.Value;
            Gunluk.Yaz("Toplantı modu bitti");
            EkranaGonder("UYARI_KAPAT");
            try { BekleyenDuyurular(); } catch { }
            List<KeyValuePair<string, int>> l;
            lock (toplantiDosya) { l = toplantiDosya.ToList(); toplantiDosya.Clear(); }
            if (l.Count > 0)
                EkranaGonder("GELDI", string.Join(", ", l.Select(x => x.Key).Take(3)) + (l.Count > 3 ? " ve diğerleri" : ""), l.Sum(x => x.Value).ToString(), Klasorler.Kok, "");
        }
        DateTime toplantiBitti = DateTime.MinValue;

        Mesaj Toplanti(Mesaj m)
        {
            // bitis: "o" biçiminde zaman; boş = kapat
            DateTime b = DateTime.MinValue;
            if (m["bitis"] != "" && (!DateTime.TryParse(m["bitis"], null, DateTimeStyles.RoundtripKind, out b) || b <= DateTime.Now || b > DateTime.Now.AddHours(16)))
                return Mesaj.Hata("Geçersiz bitiş saati");
            bool acik = m["bitis"] != "";
            AyarDegistir(a => a.ToplantiBitis = acik ? b.ToString("o") : (ToplantiBitisi() is DateTime eski && eski > DateTime.Now ? DateTime.Now.ToString("o") : ""));
            lock (kilit) uyariGosterildi = false;
            if (acik)
            {
                EkranaGonder("UYARI_KAPAT"); // açık kapanma uyarısı kalkar
                Gunluk.Yaz("Toplantı modu: " + b.ToString("HH:mm") + "'e kadar");
                return Mesaj.Basari("Toplantı modu " + b.ToString("HH:mm") + "'e kadar açık");
            }
            Gunluk.Yaz("Toplantı modu kapatıldı");
            ToplantiKontrol();
            return Mesaj.Basari("Toplantı modu kapatıldı");
        }

        // ---------------------------------------------------------------- Akşam bakımı
        Mesaj Bakim(Mesaj m)
        {
            bool wu = m["wu"] != "0", temp = m["temp"] != "0", virus = m["virus"] != "0", kapat = m["kapat"] == "1";
            lock (isler) if (isler.Any(k => k.Ad == "Akşam bakımı" && (k.Durum == "sürüyor" || k.Durum == "sırada" || k.Durum == "başladı"))) return Mesaj.Hata("Akşam bakımı zaten sürüyor");
            var isId = Arkaplan("Akşam bakımı", () =>
            {
                var sonuc = new List<string>(); bool hata = false;
                if (temp) { var x = Performans.Bekle("temp"); sonuc.Add("Temizlik: " + x.sonuc); hata |= !x.ok; }
                if (virus) { var x = Performans.Bekle("defender"); sonuc.Add("Virüs taraması: " + x.sonuc); hata |= !x.ok; }
                if (wu) { var x = WindowsGuncelle(); sonuc.Add("Windows Update: " + x.sonuc); hata |= !x.ok; }
                var metin = string.Join("; ", sonuc.Select(s => s.TrimEnd('.', ' ')));
                if (kapat)
                {
                    if (OturumVar()) metin += "; oturum açık olduğu için kapatılmadı";
                    else
                    {
                        lock (kilit) { elleHedef = DateTime.Now.AddMinutes(2); elleYenidenBaslat = false; uyariGosterildi = false; KapanmaDurumunuKaydet(); }
                        metin += "; 2 dk sonra kapanacak";
                    }
                }
                AyarDegistir(a => a.BakimSonuc = DateTime.Now.ToString("s") + "|" + (hata ? "h" : "t") + "|" + metin);
                return (hata ? "HATA: " : "") + metin;
            });
            return Basladi("Akşam bakımı başladı" + (kapat ? ", bitince bilgisayar kapanacak" : ""), isId);
        }

        /// <summary>Bekleyen Windows güncellemelerini (kullanıcıya soru sormayanları) indirip kurar. En çok 2 saat.</summary>
        static (bool ok, string sonuc) WindowsGuncelle()
        {
            const string ps =
                "$ErrorActionPreference='Stop'\r\n" +
                "try {\r\n" +
                " $s=New-Object -ComObject Microsoft.Update.Session\r\n" +
                " $r=$s.CreateUpdateSearcher().Search(\"IsInstalled=0 and Type='Software' and IsHidden=0\")\r\n" +
                " $u=New-Object -ComObject Microsoft.Update.UpdateColl\r\n" +
                " foreach($x in $r.Updates){ if($x.InstallationBehavior.CanRequestUserInput){continue}; if(-not $x.EulaAccepted){$x.AcceptEula()}; [void]$u.Add($x) }\r\n" +
                " if($u.Count -eq 0){ 'SONUC|0|2|False'; exit }\r\n" +
                " $d=$s.CreateUpdateDownloader(); $d.Updates=$u; [void]$d.Download()\r\n" +
                " $i=$s.CreateUpdateInstaller(); $i.Updates=$u; $o=$i.Install()\r\n" +
                " 'SONUC|'+$u.Count+'|'+$o.ResultCode+'|'+$o.RebootRequired\r\n" +
                "} catch { 'HATA|'+$_.Exception.Message }\r\n";
            var klasor = Path.Combine(AjanAyar.Klasor, "wu");
            try
            {
                try { if (Directory.Exists(klasor)) Directory.Delete(klasor, true); } catch { }
                Directory.CreateDirectory(klasor);
                var dosya = Path.Combine(klasor, "wu.ps1");
                File.WriteAllText(dosya, ps, new UTF8Encoding(true));
                var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + dosya + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 };
                using (var p = Process.Start(psi))
                {
                    var cikti = p.StandardOutput.ReadToEndAsync();
                    if (!p.WaitForExit(2 * 60 * 60 * 1000)) { try { p.Kill(); } catch { } return (false, "2 saatte bitmedi, durduruldu"); }
                    var satir = cikti.Result.Split('\n').Select(x => x.Trim()).LastOrDefault(x => x.StartsWith("SONUC|") || x.StartsWith("HATA|")) ?? "";
                    if (satir.StartsWith("HATA|")) return (false, Kisalt(satir.Substring(5), 160));
                    var a = satir.Split('|');
                    if (a.Length < 4) return (false, "sonuç okunamadı");
                    if (a[1] == "0") return (true, "bekleyen güncelleme yok");
                    bool ok = a[2] == "2" || a[2] == "3";
                    return (ok, a[1] + " güncelleme " + (a[2] == "2" ? "kuruldu" : a[2] == "3" ? "kısmen kuruldu" : "kurulamadı (kod " + a[2] + ")") + (a[3].Equals("True", StringComparison.OrdinalIgnoreCase) ? ", yeniden başlatınca tamamlanacak" : ""));
                }
            }
            catch (Exception e) { return (false, e.Message); }
            finally { try { Directory.Delete(klasor, true); } catch { } }
        }

        // ---------------------------------------------------------------- Gece yedeği: değişen dosyaların listesi
        /// <summary>Sem Dosyalar (Ortak hariç) ve istenirse ek bir klasördeki dosyaları listeler. Satır: tam yol \t göreli yol \t boyut \t değişme (UTC ticks).
        /// Panel kendi listesiyle karşılaştırıp yalnız değişenleri DOSYA_AL ile çeker.</summary>
        Mesaj YedekListe(Mesaj m)
        {
            long sinir; if (!long.TryParse(m["sinir_mb"], out sinir) || sinir <= 0) sinir = 200;
            sinir *= 1024L * 1024;
            var sb = new StringBuilder(); int adet = 0, buyuk = 0;
            void Tara(string kok, string onek, string haric)
            {
                if (kok == "" || !Directory.Exists(kok)) return;
                IEnumerable<string> dosyalar;
                try { dosyalar = Directory.EnumerateFiles(kok, "*", SearchOption.AllDirectories); } catch { return; }
                try
                {
                    foreach (var f in dosyalar)
                    {
                        if (adet >= 20000) return;
                        if (haric != null && f.StartsWith(haric + "\\", StringComparison.OrdinalIgnoreCase)) continue;
                        try
                        {
                            var fi = new FileInfo(f);
                            if ((fi.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0 || fi.Name.StartsWith("~$")) continue;
                            if (fi.Length > sinir) { buyuk++; continue; }
                            var rel = onek + "\\" + f.Substring(kok.TrimEnd('\\').Length).TrimStart('\\');
                            sb.Append(f).Append('\t').Append(rel).Append('\t').Append(fi.Length).Append('\t').Append(fi.LastWriteTimeUtc.Ticks).Append('\n');
                            adet++;
                        }
                        catch { }
                    }
                }
                catch { }
            }
            Tara(Klasorler.Kok, "Sem Dosyalar", Klasorler.Ortak);
            var ek = (m["ek"] ?? "").Trim();
            if (ek != "") Tara(ek, Klasorler.TemizAd(Path.GetFileName(ek.TrimEnd('\\'))), null);
            var r = Mesaj.Basari(adet + " dosya"); r["buyuk"] = buyuk.ToString(); r.Veri = Encoding.UTF8.GetBytes(sb.ToString());
            return r;
        }

        // ---------------------------------------------------------------- Yazıcı kâğıt / toner / sıkışma (yalnız yönetici bilgisayarı, 5 dk'da bir)
        const string HataDurumu = "1.3.6.1.2.1.25.3.5.1.2.1";
        DateTime yaziciDurumZaman = DateTime.MinValue;
        string yaziciDurum = "";
        int yaziciDurumCalisiyor;

        void YaziciDurumDenetle()
        {
            if ((DateTime.Now - yaziciDurumZaman).TotalMinutes < 5 || Interlocked.Exchange(ref yaziciDurumCalisiyor, 1) == 1) return;
            yaziciDurumZaman = DateTime.Now;
            var ip = ayar.YaziciIp;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var d = Snmp.Al(ip, "public", 2500, HataDurumu);
                    string hex;
                    if (!d.TryGetValue(HataDurumu + "#", out hex)) { yaziciDurum = d.Count == 0 ? "ulasilamadi" : ""; return; }
                    var b = hex.Split('-').Select(x => { int v; return int.TryParse(x, NumberStyles.HexNumber, null, out v) ? v : 0; }).ToArray();
                    int b0 = b.Length > 0 ? b[0] : 0;
                    var l = new List<string>();
                    if ((b0 & 0x40) != 0) l.Add("kağıt yok"); else if ((b0 & 0x80) != 0) l.Add("kâğıt azaldı");
                    if ((b0 & 0x10) != 0) l.Add("toner bitti"); else if ((b0 & 0x20) != 0) l.Add("toner azaldı");
                    if ((b0 & 0x04) != 0) l.Add("kâğıt sıkıştı");
                    if ((b0 & 0x08) != 0) l.Add("kapak açık");
                    yaziciDurum = string.Join(", ", l).Replace("kağıt", "kâğıt");
                }
                catch { }
                finally { yaziciDurumCalisiyor = 0; }
            });
        }
    }
}
