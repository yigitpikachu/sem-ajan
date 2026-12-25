// Önizleme: bilgisayarlardan gelecek cevapların sahtesi (ağa çıkılmaz). Pencereler kendi yükleme kodlarıyla dolar.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Sem.Ortak;
using Sem.Yonetici;

namespace Sem.Arayuz
{
    static partial class Onizleme
    {
        static Mesaj Tamam(Action<Mesaj> doldur, string veri = null, byte[] bayt = null)
        {
            var m = Mesaj.Basari(); doldur?.Invoke(m);
            if (veri != null) m.Veri = Encoding.UTF8.GetBytes(veri);
            if (bayt != null) m.Veri = bayt;
            return m;
        }

        static string Z(DateTime d, bool sn = false) => d.ToString(sn ? "yyyy-MM-dd HH:mm:ss" : "yyyy-MM-dd HH:mm");

        /// <summary>Sahte cevap verilmeyen sahnelerde: ağa çıkmadan "ulaşılamadı".</summary>
        internal static Mesaj KapaliCevap(string ip, Mesaj m) => throw new TimeoutException("Bilgisayara ulaşılamadı");

        /// <summary>Sahnenin durumu: "" sorunsuz, "bulgu", "suruyor", "hata" (ağ), "eski" (komutu tanımıyor), "gecmis", "bos".</summary>
        internal static string Senaryo = "";
        /// <summary>Gönderilen komutlar (davranış denetimi sayar).</summary>
        internal static readonly List<Mesaj> Gonderilen = new List<Mesaj>();

        /// <summary>Komuta göre sahte cevap.</summary>
        static Mesaj SahteCevap(string ip, Mesaj m)
        {
            Thread.Sleep(5);
            var bugun = DateTime.Today;
            lock (Gonderilen) Gonderilen.Add(m);
            if (Senaryo == "hata") throw new TimeoutException("Bilgisayar yanıt vermedi");
            if (Senaryo == "eski") return Mesaj.Hata("Bilinmeyen komut");
            switch (m.Komut)
            {
                case "ENVANTER":
                    return Tamam(c =>
                    {
                        c["windows"] = "Windows 11 Pro 23H2 (22631)"; c["lisans"] = ip.EndsWith(".104") ? "Etkin değil (deneme süresi)" : "Etkin"; c["office"] = "Etkin (Office 2021 Standart)";
                        c["model"] = "Lenovo ThinkCentre M70q"; c["seri"] = "PC2XK4A1"; c["islemci"] = "Intel Core i5-10400T"; c["ram"] = "16 GB (2 × 8 GB DDR4 2666)";
                        c["diskler"] = "C:|Samsung SSD 980 500 GB|%58 dolu\nD:|WD Blue 1 TB|%22 dolu"; c["c_bos"] = "198 GB boş";
                        c["programlar"] = "Google Chrome|131.0.6778\nMicrosoft 365 (Office)|16.0.18129\nAdobe Acrobat Reader|24.005\nVLC media player|3.0.21\n7-Zip|24.08\nZoom Workplace|6.2.11\nCanon LBP6030 sürücüsü|2.71";
                    });
                case "PERF_VERI":
                {
                    var sb = new StringBuilder(); var r = new Random(4);
                    for (int i = 96; i >= 0; i--)
                    {
                        var t = DateTime.Now.AddMinutes(-5 * i);
                        int cpu = 8 + r.Next(14) + (i > 30 && i < 40 ? 55 : 0), ram = 52 + r.Next(10);
                        sb.Append(Z(t)).Append('|').Append(cpu).Append('|').Append(70 + r.Next(25)).Append('|').Append(2000 + r.Next(800)).Append('|').Append(46 + r.Next(8)).Append('|')
                          .Append(ram).Append('|').Append(ram * 160).Append('|').Append(Senaryo == "yavas" && i % 3 != 0 ? 90 + r.Next(9) : 3 + r.Next(12)).Append("|chrome:").Append(cpu / 2).Append("|chrome:").Append(1400 + r.Next(300)).Append('\n');
                    }
                    return Tamam(c =>
                    {
                        c["islemci"] = "Intel Core i5-10400T"; c["disk_tur"] = "SSD"; c["ram_detay"] = "16 GB (2 tarak)"; c["acilis"] = "38";
                        c["acilis_liste"] = Senaryo == "bos" ? "" : "OneDrive;Microsoft Teams;Zoom"; c["sn_cpu_sicaklik"] = "51"; c["sn_fanlar"] = "CPU:1240";
                        if (Senaryo == "yavas")
                        {
                            c["disk_tur"] = "HDD"; c["sistem_disk_tur"] = "HDD"; c["ram_gb"] = "8"; c["islemci"] = "AMD Ryzen 3 2200G with Radeon Vega Graphics";
                            c["isletim_build"] = "19045"; c["isletim_edition"] = "Professional"; c["tpm"] = "2.0"; c["secureboot"] = "1"; c["son_guncelleme"] = bugun.AddDays(-20).ToString("yyyy-MM-dd");
                            c["wu_v"] = "2"; c["wu_liste"] = "KB5046613|0x80073712|4|" + bugun.AddDays(-2).ToString("yyyy-MM-dd") + " 09:10";
                            c["acilis_geciken"] = "OneDrive:14:5;Adobe Updater:8:3";
                            c["gunluk"] = string.Join(";", Enumerable.Range(0, 20).Select(i => bugun.AddDays(-i).ToString("yyyy-MM-dd") + "|100|5|" + (i < 6 ? "35" : "2") + "|" + (i < 6 ? "55" : "4") + "|" + (i < 6 ? "40" : "1") + "|" + (i < 6 ? "4800" : "900") + "|100"));
                            c["yeni_kurulan"] = bugun.AddDays(-5).ToString("yyyy-MM-dd") + ",Avast Free Antivirus";
                        }
                        if (Senaryo == "bulgu")
                        {
                            c["smart_uyari"] = "1"; c["disk_saat"] = "38120"; c["disk_yeniden_atanan"] = "24"; c["disk_bos_gb"] = "18.2"; c["disk_yuzde"] = "8"; c["guc"] = "381b4222 (Dengeli)";
                            c["olay_disk"] = "6"; c["olay_disk_gun"] = "3"; c["olay_disk_detay"] = bugun.AddDays(-1).ToString("yyyy-MM-dd") + " 10:12,7;" + bugun.AddDays(-2).ToString("yyyy-MM-dd") + " 15:40,51";
                        }
                    }, sb.ToString());
                }
                case "PERF_COZ": return Tamam(c => c["id"] = "y1");
                case "ISLEM_DETAY":
                    return Tamam(null, "# Sonuç\nVirüs: Hızlı tarama temiz, tehdit bulunmadı.\nDisk: Diskte hata bulunmadı.\nSistem dosyaları: Bozuk sistem dosyaları bulundu ve onarıldı. Yeniden başlatınca tam geçerli olur.\n\n# Onarılan dosyalar\n- C:\\Windows\\System32\\DriverStore\\FileRepository\\prnms003.inf_amd64_4f8c2a1be03cd1aa\\Amd64\\PrintConfig.dll\n- C:\\Windows\\System32\\opencl.dll\n\n# Disk\nDosya sistemi NTFS, 476 GB, 198 GB boş.\n");
                case "ISLEMLER":
                    if (Senaryo == "bos") return Tamam(null, "");
                    if (Senaryo == "suruyor") return Tamam(null, "s1|" + Z(DateTime.Now.AddMinutes(-12), true) + "|" + Z(DateTime.Now.AddMinutes(-12), true) + "|checkup||s|40|2/3 · Disk taranıyor|Virüs: temiz|\n" + "a1|" + Z(bugun.AddDays(-1).AddHours(16), true) + "|" + Z(bugun.AddDays(-1).AddHours(16).AddMinutes(4), true) + "|temp||t|100||6,1 GB temizlendi|\n");
                    if (Senaryo == "gecmis") return Tamam(null,
                        "g1|" + Z(bugun.AddHours(9), true) + "|" + Z(bugun.AddHours(9).AddMinutes(48), true) + "|checkup||t|100||Virüs: Hızlı tarama temiz, tehdit bulunmadı / Disk: Diskte hatalı kayıtlar var, açılışta onarım gerekiyor / Sistem dosyaları: Bozuk sistem dosyaları bulundu ve onarıldı. Yeniden başlatınca tam geçerli olur.|diskonar\n" +
                        "g2|" + Z(bugun.AddDays(-1).AddHours(15), true) + "|" + Z(bugun.AddDays(-1).AddHours(15).AddMinutes(1), true) + "|guc||t|100||Güç ayarı Yüksek performans yapıldı|geri\n" +
                        "g3|" + Z(bugun.AddDays(-2).AddHours(11), true) + "|" + Z(bugun.AddDays(-2).AddHours(11).AddMinutes(9), true) + "|dism||h|100||Windows bileşenleri onarılamadı, internet bağlantısı kesildi|\n" +
                        "g4|" + Z(bugun.AddDays(-3).AddHours(17), true) + "|" + Z(bugun.AddDays(-3).AddHours(17).AddMinutes(20), true) + "|tamvirus||y|60||Bilgisayar kapandı, tarama yarıda kaldı|\n" +
                        "g5|" + Z(bugun.AddDays(-4).AddHours(10), true) + "|" + Z(bugun.AddDays(-4).AddHours(10).AddMinutes(1), true) + "|acilis|Spotify|t|100||Spotify açılıştan çıkarıldı|gerialindi\n");
                    return Tamam(null, "a1|" + Z(bugun.AddDays(-1).AddHours(16), true) + "|" + Z(bugun.AddDays(-1).AddHours(16).AddMinutes(4), true) + "|temp||t|100||6,1 GB temizlendi|\n" +
                                       "a2|" + Z(bugun.AddDays(-3).AddHours(10), true) + "|" + Z(bugun.AddDays(-3).AddHours(10).AddMinutes(1), true) + "|saat||t|100||Saat eşitlendi|\n");
                case "PROGRAM_DURUM":
                {
                    var k = ProgramForm.Katalog;
                    return Tamam(c =>
                    {
                        c["winget"] = "1";
                        c["kurulu"] = string.Join("\n", k.Take(4).Select((x, i) => x.Id + "|" + (100 + i) + ".0|" + (i == 0 ? "101.0" : "")));
                        c["tum"] = string.Join("\n", new[] { "Google Chrome|131.0", "Microsoft 365|16.0", "Adobe Acrobat Reader|24.005", "VLC media player|3.0.21", "7-Zip|24.08", "Zoom Workplace|6.2.11" });
                    });
                }
                case "MASAUSTU_TARA":
                    if (Senaryo == "duzenli") return Tamam(c => c["plan"] = @"K|C:\Users\Ogretmen\Desktop\Google Chrome.lnk|2000|Kısayol|");
                    if (ip.EndsWith(".103")) throw new TimeoutException("Bilgisayar yanıt vermedi");
                    return Tamam(c => c["plan"] = string.Join("\n", new[]
                    {
                        @"T|C:\Users\Ogretmen\Desktop\fotograf-1.jpg|2400000|Resim|Materyaller\Resimler",
                        @"T|C:\Users\Ogretmen\Desktop\veli-izin.pdf|240000|Belge|Materyaller\Belgeler",
                        @"T|C:\Users\Ogretmen\Desktop\2026-2027 bireysel eğitim planı taslağı, düzeltilmiş son hâli (2).docx|88000|Belge|Materyaller\Belgeler",
                        @"T|C:\Users\Ogretmen\Desktop\ses-kaydi.mp3|5400000|Ses|Materyaller\Ses ve video",
                        @"S|C:\Users\Ogretmen\Desktop\Yeni Kısayol.lnk|1200|Bozuk kısayol|",
                        @"S|C:\Users\Ogretmen\Desktop\ZoomInstaller (1).exe|62400000|Kurulum dosyası|",
                        @"K|C:\Users\Ogretmen\Desktop\Google Chrome.lnk|2000|Kısayol|",
                        @"K|C:\Users\Ogretmen\Desktop\Sınıf listeleri|0|Klasör|",
                        @"K|C:\Users\Ogretmen\Desktop\bugünkü etkinlik.docx|46000|Yeni açıldı|",
                    }));
                case "MASAUSTU_DUZENLE":
                {
                    int t = m["plan"].Split('\n').Count(x => x.StartsWith("T")), s = m["plan"].Split('\n').Length - t; bool eksik = Senaryo == "eksik";
                    return Tamam(c => { c["aciklama"] = t + " dosya toplandı, " + s + " dosya silindi" + (eksik ? ", 1 dosya taşınamadı" : ""); c["hata"] = eksik ? "1" : "0"; c["hatalar"] = eksik ? "veli-izin.pdf: Dosya başka bir programda açık" : ""; });
                }
                case "DOSYA_AL": if (m["yol"].Contains("ders-plani")) return Mesaj.Hata("Dosya başka bir programda açık"); return Tamam(c => c["ad"] = Path.GetFileName(m["yol"]), null, new byte[] { 1, 2, 3 });
                case "DOSYA_GONDER": return Mesaj.Basari("kondu");
                case "UZAK_BITTI": case "UZAK_GIRDI": return Mesaj.Basari();
                case "DOSYA_LISTE":
                    if (Senaryo == "bos" && m["yol"] != "") return Tamam(c => c["liste"] = "");
                    return Tamam(c => c["liste"] = m["yol"] == ""
                        ? @"D|C:\Users\Ogretmen\Desktop" + "\n" + @"D|C:\Users\Ogretmen\Documents" + "\n" + @"D|C:\Users\Ogretmen\Downloads" + "\n" + @"D|C:\Users\Public\Desktop" + "\n" + @"D|C:\"
                        : string.Join("\n", new[] { @"D|C:\x\Sınıf listeleri||" + Z(bugun.AddDays(-2)), @"F|C:\x\veli-izin.pdf|245760|" + Z(bugun.AddHours(9)), @"F|C:\x\ders-plani.docx|90112|" + Z(bugun.AddDays(-1)), @"F|C:\x\fotograf-1.jpg|2400000|" + Z(bugun.AddDays(-5)) }));
                case "UZAK_KARE": case "EKRAN_RESMI":
                    using (var b = SahteMasaustu(1280, 720)) using (var ms = new MemoryStream()) { b.Save(ms, ImageFormat.Jpeg); return Tamam(null, null, ms.ToArray()); }
                case "TONER_DURUM":
                    return Tamam(c => { c["model"] = "Canon LBP6030 / LBP6030w"; c["sayac"] = "18432"; c["gunluk"] = "42.5"; c["ulasti"] = "1"; c["yuzde"] = "38"; c["degisim"] = Z(bugun.AddDays(-41)); c["basilan"] = "1720"; c["kalan_sayfa"] = "980"; c["kalan_gun"] = "23"; c["verim_ogrenildi"] = "1"; c["verim"] = "2700"; });
                case "BASKI_DEFTERI":
                {
                    var sb = new StringBuilder(); var r = new Random(ip.GetHashCode());
                    for (int i = 0; i < 40; i++) sb.Append(Z(bugun.AddDays(-r.Next(55)).AddHours(9 + r.Next(7)))).Append("|ogretmen|belge-").Append(i).Append(".pdf|").Append(i % 5 == 0 ? "Microsoft Print to PDF" : "Canon LBP6030").Append('|').Append(1 + r.Next(9)).Append('\n');
                    return Tamam(null, sb.ToString());
                }
                case "INTERNET_KARNE":
                {
                    var sb = new StringBuilder();
                    for (int i = 0; i < 10; i++) { var d = bugun.AddDays(-i); sb.Append("G|").Append(d.ToString("yyyy-MM-dd")).Append("|288|").Append(i == 3 ? 270 : 288).Append('\n'); }
                    sb.Append("K|").Append(Z(bugun.AddDays(-3).AddHours(11))).Append('|').Append(Z(bugun.AddDays(-3).AddHours(12).AddMinutes(20))).Append("|\n");
                    for (int i = 0; i < 6; i++) sb.Append("H|").Append(Z(bugun.AddDays(-i).AddHours(9).AddMinutes(5))).Append('|').Append(46.2 + i).Append('|').Append(9.4 + i * 0.2).Append('|').Append(14 + i).Append('\n');
                    return Tamam(null, sb.ToString().Replace(',', '.'));
                }
                case "RADAR_LISTE":
                    return Tamam(null, string.Join("\n", new[]
                    {
                        "aa:bb:cc:00:00:01|192.168.1.1|Modem|TP-Link||" + Z(DateTime.Now) + "|n",
                        "aa:bb:cc:00:00:02|192.168.1.30|Canon yazıcı|Canon||" + Z(DateTime.Now) + "|n",
                        "aa:bb:cc:00:00:03|192.168.1.77||Samsung||" + Z(DateTime.Now.AddMinutes(-3)) + "|y",
                        "aa:bb:cc:00:00:04|192.168.1.52|Müdür telefonu|Apple||" + Z(bugun.AddDays(-1).AddHours(15)) + "|n",
                    }));
                default:
                    return Mesaj.Hata("Önizlemede yok: " + m.Komut);
            }
        }

        static readonly MethodInfo gosterildi = typeof(Form).GetMethod("OnShown", BindingFlags.Instance | BindingFlags.NonPublic);

        /// <summary>Pencereyi sahte cevaplarla "açar": Shown çalışır, arka plan işleri bitene kadar ileti döngüsü döner.</summary>
        static Bitmap Canli(Form f, int ms = 1500, Action sonra = null)
        {
            Baglanti.OnizlemeCevap = SahteCevap;
            try
            {
                if (f is ModernForm mf) mf.OnizlemeHazirla();
                if (!f.IsHandleCreated) { var h = f.Handle; }
                gosterildi.Invoke(f, new object[] { EventArgs.Empty });
                // Çizim sırasında ikinci kez "gösterildi" gelmesin: pencere yeniden yüklenmeye başlıyordu
                var anahtar = (typeof(Form).GetField("EVENT_SHOWN", BindingFlags.Static | BindingFlags.NonPublic) ?? typeof(Form).GetField("ShownEvent", BindingFlags.Static | BindingFlags.NonPublic)).GetValue(null); // Mono alan adı farklı
                var olaylar = (System.ComponentModel.EventHandlerList)typeof(System.ComponentModel.Component).GetProperty("Events", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(f);
                if (olaylar[anahtar] != null) olaylar.RemoveHandler(anahtar, olaylar[anahtar]);
                Pompala(ms); sonra?.Invoke();
                return Pencere(f);
            }
            finally { Baglanti.OnizlemeCevap = KapaliCevap; Senaryo = ""; }
        }

        static void Pompala(int ms)
        {
            var bit = DateTime.Now.AddMilliseconds(ms);
            while (DateTime.Now < bit) { Application.DoEvents(); Thread.Sleep(15); }
        }

        /// <summary>Ana pencerede sayfa, sahte cevaplarla dolmuş hâliyle.</summary>
        static Bitmap CanliSayfa(int sayfa, string senaryo = "", Action<List<Pc>> once = null, Action<AnaForm> sonra = null, int en = Olcu.AnaGenislik, int boy = Olcu.AnaYukseklik)
        {
            Baglanti.OnizlemeCevap = SahteCevap;
            try
            {
                Senaryo = senaryo; var pl = SahtePcler();
                var mudur = pl.First(p => p.Ad == "MUDUR");
                mudur.SonDurum["yonetici"] = "1"; mudur.SonDurum["internet_olcum"] = Z(DateTime.Now.AddMinutes(-2)); once?.Invoke(pl);
                var f = AnaForm.OnizlemeKur(pl, true, new string[0], en, boy, null);
                f.CreateControl(); { var h = f.Handle; }
                f.OnizlemeSayfa(sayfa);
                void Kollar(Control c) { foreach (Control k in c.Controls) { if (!k.IsHandleCreated) { var h2 = k.Handle; } Kollar(k); } }
                Kollar(f);
                Pompala(1500); sonra?.Invoke(f);
                return Pencere(f);
            }
            finally { Baglanti.OnizlemeCevap = KapaliCevap; Senaryo = ""; }
        }
    }
}
