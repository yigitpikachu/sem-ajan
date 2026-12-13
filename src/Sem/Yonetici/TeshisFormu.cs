// Teşhis ve hızlandır: bilgisayarın son 2 günlük performans kaydını ve Windows hata günlüklerini inceleyip
// yavaşlığın muhtemel nedenlerini düz Türkçe yazar; yazılımdan kaynaklananlar tek tıkla çözülür.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Text;
using Interlocked = System.Threading.Interlocked;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.Ortak;
using MK = Sem.Arayuz.MesajKutusu;

namespace Sem.Yonetici
{
    class PerfOlcum
    {
        public DateTime Zaman; public int Cpu, Hiz, Mhz, Sicaklik, Ram, RamMb, Disk; public string UstCpu = "", UstRam = ""; public int UstCpuY, UstRamMb;

        public static List<PerfOlcum> Coz(byte[] veri)
        {
            var l = new List<PerfOlcum>();
            foreach (var p in Izleme.Satirlar(veri))
            {
                if (p.Length < 10) continue;
                DateTime z; if (!Izleme.Zaman(p[0], out z)) continue;
                int I(string s) { int n; return int.TryParse(s, out n) ? n : -1; }
                var o = new PerfOlcum { Zaman = z, Cpu = I(p[1]), Hiz = I(p[2]), Mhz = I(p[3]), Sicaklik = I(p[4]), Ram = I(p[5]), RamMb = I(p[6]), Disk = I(p[7]) };
                int i = p[8].LastIndexOf(':'); if (i > 0) { o.UstCpu = p[8].Substring(0, i); o.UstCpuY = I(p[8].Substring(i + 1)); }
                i = p[9].LastIndexOf(':'); if (i > 0) { o.UstRam = p[9].Substring(0, i); o.UstRamMb = I(p[9].Substring(i + 1)); }
                l.Add(o);
            }
            return l.Where(x => x.Zaman >= DateTime.Now.AddDays(-2)).OrderBy(x => x.Zaman).ToList();
        }
    }

    /// <summary>Çöz ile başlatılmış bir işlemin kaydı (ajanın islemler.txt'si).</summary>
    class IslemKaydi
    {
        public string Id, Islem, Ad, Durum, Asama, Sonuc, Ek; public int Ilerleme = -1; public DateTime Bas, Bit;
        public bool Suruyor => Durum == "s";
        static bool Z(string s, out DateTime d) => DateTime.TryParseExact(s, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out d);
        public static List<IslemKaydi> Coz(byte[] veri)
        {
            var l = new List<IslemKaydi>();
            foreach (var p in Izleme.Satirlar(veri))
            {
                if (p.Length < 10) continue;
                var k = new IslemKaydi { Id = p[0], Islem = p[3], Ad = p[4], Durum = p[5], Asama = p[7], Sonuc = p[8], Ek = p[9].Trim() };
                if (!Z(p[1], out k.Bas)) continue; Z(p[2], out k.Bit);
                int n; if (int.TryParse(p[6], out n)) k.Ilerleme = n;
                l.Add(k);
            }
            return l.OrderByDescending(x => x.Bas).ToList();
        }
        public static string Adi(string islem, string ad)
        {
            switch (islem)
            {
                case "guc": return "Güç ayarı: Yüksek performans";
                case "hizlibaslat": return "Hızlı başlatmayı kapat";
                case "program": return "Programı kapat: " + ad;
                case "temp": return "Geçici dosya temizliği";
                case "disk": return "Disk taraması";
                case "diskonar": return "Açılışta disk onarımı";
                case "sfc": return "Sistem dosyası onarımı";
                case "dism": return "Windows onarımı (DISM)";
                case "defender": return "Virüs tanımı güncelleme ve tarama";
                case "wuonar": return "Windows Update onarımı";
                case "aghafif": return "Ağ onarımı (hafif)";
                case "agtam": return "Ağ ayarlarını sıfırlama";
                case "saat": return "Saat eşitleme";
                case "aygit": return "Aygıtları yeniden tarama";
                case "bellek": return "Bellek testi (sonraki açılış)";
                case "sysmain": return "SysMain'i kapat";
                case "acilis": return "Açılıştan çıkar: " + ad;
                case "checkup": return "Tam check-up";
                case "tamvirus": return "Tam virüs taraması";
                case "kurulum": return ad == "" ? "Program kurulumu" : "Program kurulumu: " + ad;
                case "sicaklik": return "Sıcaklık ölçümünü aç";
                case "yazici": return "Yazıcı kuyruğunu temizle";
                case "geri": return "Geri al";
                default: return islem;
            }
        }
        public static string Sure(TimeSpan t) => t.TotalMinutes < 1 ? (int)t.TotalSeconds + " sn" : t.TotalHours < 1 ? (int)t.TotalMinutes + " dk" : (int)t.TotalHours + " sa " + t.Minutes + " dk";
    }

    /// <summary>Bir kuralın bulgusu. Olasilik: 2 Sorun, 1 Dikkat, 0 Bilgi (rozeti etkilemez), -1 bakım önerisi.</summary>
    class Bulgu
    {
        /// <summary>Kararlı kural kimliği (bildirim tekrarını ve iki taramada doğrulamayı bu belirler).</summary>
        public string Id = "";
        /// <summary>Baslik kısa başlık, Kanit tek satırlık ayrıntı, Oneri somut öneri, Coz tek tıkla çözüm işlemi (yoksa boş).</summary>
        public string Baslik, Kanit, Oneri, Coz = "", CozAd = "", CozMetin = "Çöz";
        public int Olasilik;
        public bool Donanim;
        /// <summary>Panelde: önceki taramada görülmemiş (henüz doğrulanmadı; rozeti değiştirmez).</summary>
        public bool Yeni;
        public static string SeviyeAdi(int o) => o >= 2 ? "Sorun" : o == 1 ? "Dikkat" : o == 0 ? "Bilgi" : "Bakım";
    }

    static class Teshis
    {
        static readonly CultureInfo Tr = new CultureInfo("tr-TR");
        static double Ciftle(Mesaj m, string k) => Izleme.Ciftle(m[k]);
        internal static int Tam(Mesaj m, string k) { int n; return int.TryParse(m[k], out n) ? n : 0; }
        static int Tam2(string s) { int n; return int.TryParse(s, out n) ? n : 0; }
        static bool Var(Mesaj m, string k) => m.Alan.ContainsKey(k) && m[k] != "";
        static string Ghz(int mhz) => (mhz / 1000.0).ToString("0.0", Tr) + " GHz";
        static int Medyan(IEnumerable<int> l) { var a = l.OrderBy(x => x).ToList(); return a.Count == 0 ? -1 : a[a.Count / 2]; }
        static readonly string[] Windows = { "msmpeng", "tiworker", "trustedinstaller", "wuauserv", "searchindexer", "system", "svchost", "compattelrunner", "mrt", "msiexec" };
        static List<string[]> Parca(string s) => s.Split(';').Where(x => x.Trim() != "").Select(x => x.Split(':')).ToList();
        static string Tarih(DateTime d) => d.ToString("d MMMM yyyy", Tr);

        static void Ekle(List<Bulgu> b, string id, int seviye, string baslik, string detay, string oneri, string coz = "", string cozMetin = "Çöz", bool donanim = false, string cozAd = "")
            => b.Add(new Bulgu { Id = id, Olasilik = seviye, Baslik = baslik, Kanit = detay, Oneri = oneri, Coz = coz ?? "", CozMetin = cozMetin, Donanim = donanim, CozAd = cozAd });

        static string OlayAdi(string kod)
        {
            switch (kod)
            {
                case "7": return "bozuk kesim";
                case "51": return "yazma hatası";
                case "153": return "okuma/yazma yeniden denendi";
                case "ntfs55": return "dosya sistemi bozuk";
                case "129": return "disk yanıt vermedi";
                default: return "olay " + kod;
            }
        }

        // ================================================================ Disk
        static void DiskKurallari(Mesaj m, List<PerfOlcum> l, List<Bulgu> b)
        {
            int hata = Tam(m, "olay_disk"), hataGun = Tam(m, "olay_disk_gun"), y153 = Tam(m, "olay_disk153"), sifir = Tam(m, "olay_disk_sifir"), saat = Tam(m, "disk_saat");
            var olaylar = m["olay_disk_detay"].Split(';').Where(x => x.Contains(",")).Select(x =>
            {
                var p = x.Split(','); DateTime z; var zs = DateTime.TryParseExact(p[0], "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out z) ? z.ToString("d MMM HH:mm", Tr) : p[0];
                return zs + " " + OlayAdi(p[1]);
            }).ToList();
            var sayac = new List<string>();
            if (saat > 0) sayac.Add(saat.ToString("N0", Tr) + " saat çalışmış");
            if (Tam(m, "disk_isi") > 0) sayac.Add("sıcaklık " + m["disk_isi"] + "°");
            if (Tam(m, "disk_asinma") > 0) sayac.Add("aşınma %" + m["disk_asinma"]);
            if (Tam(m, "disk_yeniden_atanan") > 0) sayac.Add("yeniden atanan kesim " + m["disk_yeniden_atanan"]);
            string sayacMetin = sayac.Count > 0 ? " Disk: " + string.Join(", ", sayac) + "." : "";
            string olayMetin = olaylar.Count > 0 ? " Son kayıtlar: " + string.Join(" · ", olaylar) + "." : "";
            string sistemSaglik = m["sistem_disk_saglik"];

            // Sorun: sistem diski kendi arızasını bildiriyor ya da hata sayaçları önceki taramaya göre arttı
            var neden = new List<string>();
            if (m["smart_uyari"] == "1") neden.Add("disk kendi arıza uyarısını (SMART) veriyor");
            if (sistemSaglik == "Arızalı" || sistemSaglik == "Arızalanıyor") neden.Add("Windows sistem diskini \"arızalı\" gösteriyor");
            if (m["disk_artis"] != "") neden.Add("hata sayaçları arttı: " + m["disk_artis"]);
            if (neden.Count > 0)
                Ekle(b, "disk_ariza", 2, "Sistem diski arızalanıyor", char.ToUpper(neden[0][0], Tr) + string.Join("; ", neden).Substring(1) + "." + olayMetin + sayacMetin,
                    "Önemli dosyaların yedeğini hemen alın ve diski değiştirin.", donanim: true);
            else if (sistemSaglik == "Uyarı")
                Ekle(b, "disk_uyari", 1, "Sistem diski uyarı veriyor", "Windows sistem diskinin sağlığını \"uyarı\" gösteriyor." + sayacMetin + olayMetin,
                    "Yedek alın; disk birkaç ay içinde değiştirilmeli.", donanim: true);

            // Dikkat: gerçek hata en az 2 ayrı günde, ya da çok sayıda yeniden deneme
            if (hataGun >= 2 || y153 >= 20)
                Ekle(b, "disk_olay", 1, "Disk hata kaydediyor",
                    (hata > 0 ? "Son 7 günde " + hataGun + " ayrı günde " + hata + " disk hatası" : "") + (hata > 0 && y153 >= 20 ? "; " : "") + (y153 >= 20 ? y153 + " kez okuma/yazma yeniden denendi" : "") + "." + olayMetin + sayacMetin,
                    "Yedek alın; Bakım araçlarından disk taraması yapın. Sürerse disk değişmeli.", donanim: true);
            else if (hata > 0 || y153 > 0)
                Ekle(b, "disk_olay", 0, "Diskte tek tük hata kaydı", "Son 7 günde " + (hata > 0 ? hata + " hata" : "") + (hata > 0 && y153 > 0 ? ", " : "") + (y153 > 0 ? y153 + " yeniden deneme" : "") + "; sağlık durumu normal." + olayMetin,
                    "Tek tük kayıt genelde elektrik kesintisinden olur; tekrarlarsa disk taraması yapın.");
            if (sifir >= 5)
                Ekle(b, "disk_sifirlama", 1, "Disk zaman zaman yanıt vermiyor", "Son 7 günde disk denetleyicisi " + sifir + " kez diski sıfırladı; bu anlarda bilgisayar birkaç saniye donar." + sayacMetin,
                    "SATA veri ve güç kablosunu değiştirin; sürerse disk değişmeli.", donanim: true);
            else if (sifir > 0)
                Ekle(b, "disk_sifirlama", 0, "Disk " + sifir + " kez yanıt vermedi", "Son 7 günde denetleyici diski " + sifir + " kez sıfırladı.", "Tekrarlarsa SATA kablosunu kontrol edin.");

            // Boş alan (eşikler ajanın bildirimiyle aynı)
            if (Var(m, "disk_bos_gb"))
            {
                double bos = Ciftle(m, "disk_bos_gb"); int bosY = Tam(m, "disk_yuzde"), dolma = Var(m, "disk_dolma_gun") ? Tam(m, "disk_dolma_gun") : -1;
                if (bos < Sem.Ajan.Saglik.KritikBosGb)
                    Ekle(b, "disk_bos", 2, "C: diskinde yer kalmadı", "Yalnızca " + bos.ToString("0.#", Tr) + " GB boş; Windows güncellenemez, programlar hata verir.",
                        "Geçici dosyaları temizleyin; masaüstündeki büyük dosyaları ve kullanılmayan programları kaldırın.", "temp", "Geçici dosyaları temizle");
                else if (bosY < Sem.Ajan.Saglik.DikkatBosYuzde || (dolma >= 0 && dolma <= 30))
                    Ekle(b, "disk_bos", 1, "C: diskinde yer azalıyor", bos.ToString("0.#", Tr) + " GB (%" + bosY + ") boş" + (dolma >= 0 && dolma <= 30 ? "; bu hızla yaklaşık " + dolma + " günde dolacak" : "") + ".",
                        "Geçici dosyaları temizleyin; büyük dosyaları başka diske ya da ortak klasöre taşıyın.", "temp", "Geçici dosyaları temizle");
            }

            // Disk meşguliyeti (5 dakikalık ölçümler)
            var mesgul = l.Where(x => x.Disk >= 80).ToList();
            if (l.Count >= 12 && mesgul.Count >= l.Count * 0.25)
            {
                bool hdd = m["sistem_disk_tur"] == "HDD";
                Ekle(b, "disk_mesgul", 0, "Disk sürekli meşgul", l.Count + " ölçümün " + mesgul.Count + "'inde disk %80'in üstünde çalışıyor" + (hdd ? " (klasik disk, HDD)." : "."),
                    hdd ? "Klasik disk en büyük yavaşlık nedenidir; SSD'ye geçmek en büyük farkı yapar." : "Hangi programın diski kullandığına bakın; geçici dosyalar temizlenebilir.", hdd ? "" : "temp", "Geçici dosyaları temizle", hdd);
            }
            if (m["sistem_disk_tur"] == "HDD" && (m["sysmain"] == "2" || m["sysmain"] == "3"))
                Ekle(b, "sysmain_hdd", 0, "SysMain klasik diski meşgul ediyor", "Windows klasik diskte (HDD); SysMain açılıştan sonra diski uzun süre meşgul eder.",
                    "SysMain kapatılabilir (Geri al ile açılır); kalıcı çözüm SSD.", "sysmain", "SysMain'i kapat");
        }

        // ================================================================ Windows sürüm desteği
        /// <summary>Kurulu Windows sürümünün destek bitiş tarihi (Enterprise/Education bir yıl daha uzun). Bilinmiyorsa null.</summary>
        internal static (DateTime? bitis, string ad) WindowsDestek(int build, string edition)
        {
            var e = (edition ?? "").ToLowerInvariant();
            if (build < 10240 || e.Contains("server") || e.EndsWith("s") || e.EndsWith("sn") || e.Contains("ltsc")) return (null, ""); // LTSC ve sunucu ayrı takvimde
            bool kurumsal = e.StartsWith("enterprise") || e.StartsWith("education") || e.StartsWith("iotenterprise");
            DateTime T(int y, int a, int g) => new DateTime(y, a, g);
            DateTime? Sec(DateTime ev, DateTime kurum) => kurumsal ? kurum : ev;
            if (build < 19045) return (Sec(T(2023, 6, 13), T(2024, 6, 11)), "Windows 10 (eski sürüm)");
            if (build < 22000) return (Sec(T(2026, 10, 13), T(2027, 10, 12)), "Windows 10 22H2");
            if (build < 22621) return (Sec(T(2023, 10, 10), T(2024, 10, 8)), "Windows 11 21H2");
            if (build == 22621) return (Sec(T(2024, 10, 8), T(2025, 10, 14)), "Windows 11 22H2");
            if (build < 26100) return (Sec(T(2025, 11, 11), T(2026, 11, 10)), "Windows 11 23H2");
            if (build == 26100) return (Sec(T(2026, 10, 13), T(2027, 10, 12)), "Windows 11 24H2");
            if (build == 26200) return (Sec(T(2027, 10, 12), T(2028, 10, 10)), "Windows 11 25H2");
            return (null, "");
        }

        static void WindowsKurallari(Mesaj m, List<Bulgu> b)
        {
            int build = Tam(m, "isletim_build");
            var destek = WindowsDestek(build, m["isletim_edition"]);
            bool win10 = build >= 10240 && build < 22000;
            string yukselt = win10 ? "Donanım uygunsa Windows 11 25H2'ye yükseltin; uygun değilse bilgisayar yenilenmeli." : "Windows Update'ten Windows 11 25H2'ye yükseltin (ücretsiz).";
            if (destek.bitis.HasValue)
            {
                int kalan = (int)(destek.bitis.Value - DateTime.Today).TotalDays;
                if (kalan < 0)
                    Ekle(b, "windows_destek", 2, "Windows sürümünün desteği bitti", destek.ad + " (" + m["isletim_edition"] + ") " + Tarih(destek.bitis.Value) + " itibarıyla güvenlik güncellemesi almıyor" + (build >= 19045 && build < 22000 && !m["isletim_edition"].StartsWith("Enterprise") && !m["isletim_edition"].StartsWith("Education") ? " (ek güvenlik güncellemeleri, ESU, dahil)" : "") + ".", yukselt);
                else if (kalan <= 60)
                    Ekle(b, "windows_destek", 1, "Windows desteği yakında bitiyor", destek.ad + " desteği " + Tarih(destek.bitis.Value) + "'de bitiyor (" + kalan + " gün).", yukselt);
            }
            if (win10 && (m["secureboot"] != "" || m["tpm"] != ""))
            {
                bool tpm2 = m["tpm"].StartsWith("2"), sb = m["secureboot"] == "1";
                Ekle(b, "win11_uygunluk", 0, tpm2 && sb ? "Windows 11'e uygun görünüyor" : "Windows 11 için eksik var",
                    "TPM: " + (m["tpm"] == "yok" || m["tpm"] == "" ? "yok" : m["tpm"]) + " · Secure Boot: " + (sb ? "açık" : m["secureboot"] == "0" ? "kapalı" : "bilinmiyor") + ".",
                    tpm2 && sb ? "İşlemci listede ise Windows Update'ten yükseltilebilir." : (!tpm2 ? "BIOS'ta fTPM/PTT açılabilir; " : "") + (!sb ? "BIOS'ta Secure Boot açılabilir." : ""));
            }
            if (m["etkinlestirme"] != "" && m["etkinlestirme"] != "1")
                Ekle(b, "windows_etkin", 1, "Windows etkinleştirilmemiş", "Lisans durumu " + LisansDurumu(m["etkinlestirme"]) + ". Etkin olmayan Windows bazı ayarları kısıtlar ve uyarı gösterir.",
                    "Ayarlar > Sistem > Etkinleştirme'den ürün anahtarını girin ya da lisansı kontrol edin.");
            // Pending reboot: 3 günü geçince
            if (m["yeniden_bekliyor"] == "1")
            {
                int gun = Tam(m, "yeniden_gun");
                Ekle(b, "yeniden_bekliyor", Var(m, "yeniden_gun") && gun >= 3 ? 1 : 0, "Yeniden başlatma bekliyor", "Bir Windows güncellemesi yeniden başlatılmayı bekliyor" + (gun >= 1 ? " (" + gun + " gündür)" : "") + ".",
                    "Bilgisayarı Başlat > Yeniden başlat ile yeniden başlatın (kapatıp açmak hızlı başlatma açıkken yetmez).");
            }
            // Güncelleme yalnızca gerçekten kurulamıyorsa
            int wu = Tam(m, "wu_hata");
            if (wu >= 3)
                Ekle(b, "windows_guncelleme", 1, "Windows güncellemeleri kurulamıyor", "Son 14 günde " + wu + " güncelleme kurulamadı" + (m["son_guncelleme"] != "" && DateTime.TryParseExact(m["son_guncelleme"], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var sg) ? "; son başarılı kurulum " + Tarih(sg) : "") + ".",
                    "Windows Update onarılır (önbellek yenilenir, önce geri yükleme noktası alınır).", "wuonar", "Windows Update'i onar");
            if (m["sayfa_dosyasi"] == "0")
                Ekle(b, "sanal_bellek", 1, "Sanal bellek kapalı", "Sayfa dosyası yok; RAM dolunca programlar uyarısız kapanır.", "Sistem > Gelişmiş > Performans > Sanal bellek: \"Otomatik yönet\" seçilmeli.");
            // Sürücü sorunları: kod 28 olan Bluetooth/yazılım aygıtları/Wi-Fi Direct/SMBus zararsız
            var aygit = Parca(m["aygit_sorun"]);
            bool Zararsiz(string[] x)
            {
                if (x.Length < 2 || x[1] != "28") return false;
                var ad = x[0].ToLowerInvariant(); var sinif = x.Length > 2 ? x[2].ToLowerInvariant() : "";
                return sinif == "bluetooth" || sinif == "softwaredevice" || ad.Contains("wi-fi direct") || ad.Contains("wifi direct") || ad.Contains("smbus") || ad.Contains("bluetooth");
            }
            var gercek = aygit.Where(x => !Zararsiz(x)).ToList(); var zararsiz = aygit.Where(Zararsiz).ToList();
            if (gercek.Count > 0)
                Ekle(b, "aygit", 1, "Sürücüsü sorunlu aygıt var", string.Join(", ", gercek.Select(x => x[0] + (x.Length > 1 ? " (" + AygitKod(x[1]) + ")" : ""))) + ".",
                    "Aygıtlar yeniden taranır; düzelmezse sürücüsü üreticinin sitesinden kurulmalı.", "aygit", "Aygıtları yeniden tara");
            if (zararsiz.Count > 0)
                Ekle(b, "aygit_zararsiz", 0, "Sürücüsüz yardımcı aygıt", string.Join(", ", zararsiz.Select(x => x[0])) + " için sürücü kurulu değil; çoğunlukla kullanılmayan aygıtlardır.", "Kullanılmıyorsa bir şey yapmaya gerek yok.");
            // Saat: tüm bilgisayarların ortancasına göre (panel hesaplar, ağ gecikmesi düşülür)
            if (Var(m, "_saat_fark_sn"))
            {
                double fark = Math.Abs(Ciftle(m, "_saat_fark_sn"));
                if (fark > 300)
                    Ekle(b, "saat", 1, "Saat kaymış", "Bu bilgisayarın saati diğerlerinden " + (fark >= 3600 ? (int)(fark / 3600) + " saat " + (int)(fark % 3600 / 60) + " dakika" : (int)(fark / 60) + " dakika") + " farklı. Yanlış saat güvenli sitelerde ve e-devlette hata verir.",
                        "Saat internetten eşitlenir.", "saat", "Saati eşitle");
            }
            var gv = Ciftle(m, "guvenilirlik");
            if (Var(m, "guvenilirlik") && gv < 5)
                Ekle(b, "guvenilirlik", 0, "Güvenilirlik endeksi düşük (" + gv.ToString("0.0", Tr) + "/10)", "Windows son günlerde sık hata ve çökme kaydetmiş.", "Güvenilirlik Geçmişi'nden (perfmon /rel) ayrıntıya bakılabilir.");
        }

        static string LisansDurumu(string k)
        {
            switch (k) { case "0": return "lisanssız"; case "2": case "3": return "ek süre içinde"; case "4": return "orijinal değil"; case "5": return "bildirim modunda"; case "6": return "uzatılmış ek süre"; default: return "kod " + k; }
        }

        // ================================================================ Çökmeler ve donanım olayları
        static void CokmeKurallari(Mesaj m, List<Bulgu> b)
        {
            int mavi = Tam(m, "mavi_ekran"), mavi14 = Var(m, "mavi_ekran14") ? Tam(m, "mavi_ekran14") : mavi;
            if (mavi > 0)
            {
                var kod = m["mavi_ekran_kod"]; var anlam = MaviEkran(kod);
                Ekle(b, "mavi_ekran", mavi14 >= 2 ? 2 : 0, "Mavi ekran", "Son 14 günde " + mavi14 + ", 30 günde " + mavi + " kez çöktü. Son kod " + (kod == "" ? "okunamadı" : kod) + (anlam.metin != "" ? ": " + anlam.metin : "") + ".",
                    anlam.donanim ? "Kod donanımı gösteriyor: bellek testi yapın; sürerse servise gösterin." : "Sistem dosyası onarımı yapın; sürerse son kurulan program ya da sürücü kaldırılmalı.",
                    anlam.donanim ? "bellek" : "sfc", anlam.donanim ? "Bellek testini ayarla" : "Sistem dosyalarını onar", anlam.donanim);
            }
            int g41 = Tam(m, "olay_guc41"), bek = Tam(m, "beklenmedik"), kapanma = Math.Max(g41, bek);
            if (kapanma > 0)
                Ekle(b, "beklenmedik_kapanma", 0, "Beklenmedik kapanma", "Son 7 günde " + kapanma + " kez düzgün kapanmadan kapanmış.",
                    "Elektrik kesintisi ya da fişten çekme ise sorun değil; kendiliğinden kapanıyorsa güç kaynağı kontrol edilmeli.", donanim: g41 >= 3);
            // Program çökmesi: aynı program ve sürüm 7 günde en az 5 kez (Sem ve Windows yardımcıları ajanda elenir)
            var cokme = Parca(m["program_cokme"]).Where(x => x.Length >= 3).Select(x => x.Length >= 4 ? (ad: x[0], surum: x[1], c: Tam2(x[2]), h: Tam2(x[3])) : (ad: x[0], surum: "", c: Tam2(x[1]), h: Tam2(x[2])))
                .Where(x => !x.ad.Equals("Sem.exe", StringComparison.OrdinalIgnoreCase)).ToList();
            string Metin((string ad, string surum, int c, int h) x) => ProgramAdi(x.ad) + (x.surum != "" ? " " + x.surum : "") + " " + (x.c > 0 ? x.c + " kez çöktü" : "") + (x.c > 0 && x.h > 0 ? ", " : "") + (x.h > 0 ? x.h + " kez yanıt vermedi" : "");
            var sik = cokme.Where(x => x.c >= 5).ToList();
            foreach (var x in sik)
                Ekle(b, "program_cokme:" + x.ad.ToLowerInvariant(), 1, ProgramAdi(x.ad) + " sık çöküyor", "Son 7 günde " + Metin(x) + ".",
                    sik.Count >= 3 ? "Birçok program çöküyor: sistem dosyası onarımı ve bellek testi yapın." : ProgramAdi(x.ad) + " onarılmalı ya da güncellenmeli (Program ekle/kaldır > Değiştir/Onar).",
                    sik.Count >= 3 ? "sfc" : "", "Sistem dosyalarını onar");
            if (sik.Count == 0 && cokme.Sum(x => x.c + x.h) >= 3)
                Ekle(b, "program_cokme", 0, "Programlar ara sıra çöküyor", "Son 7 günde: " + string.Join(", ", cokme.Select(Metin)) + ".", "Tekrarlarsa ilgili program güncellenmeli ya da onarılmalı.");
            int ekran = Tam(m, "ekran_surucu");
            if (ekran > 0)
                Ekle(b, "ekran_surucu", ekran >= 3 ? 1 : 0, "Ekran sürücüsü yanıt vermedi", "Son 7 günde ekran sürücüsü " + ekran + " kez yeniden başlatıldı; bu anlarda ekran kararır ya da donar.",
                    "Ekran kartı sürücüsünü üreticinin sitesinden güncelleyin.");
            // WHEA: düzeltilemeyen hata ya da günde 50'den çok düzeltilmiş hata
            int whea = Tam(m, "olay_whea"), wheaDuz = Tam(m, "olay_whea_duz"), wheaGun = Tam(m, "olay_whea_duz_gun");
            if (whea > 0 || wheaGun >= 50)
                Ekle(b, "whea", 1, "Donanım hata bildiriyor", (whea > 0 ? "Son 7 günde " + whea + " düzeltilemeyen donanım hatası (WHEA)" : "Bir günde " + wheaGun + " düzeltilmiş donanım hatası (WHEA)") + ". Genelde RAM, işlemci, PCIe ya da anakarttan gelir.",
                    "RAM'leri çıkarıp yeniden takın, bellek testi yapın; sürerse servise gösterin.", "bellek", "Bellek testini ayarla", true);
            else if (wheaDuz > 0)
                Ekle(b, "whea", 0, "Düzeltilmiş donanım hataları", "Son 7 günde " + wheaDuz + " kez donanım hatası oluşup otomatik düzeltildi.", "Artarsa bellek testi yapın.");
            // Bellek testi: hata son 90 gündeyse
            var bt = m["bellek_test"].Split(',');
            DateTime btz;
            if (bt.Length == 2 && bt[1] == "hata" && DateTime.TryParseExact(bt[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out btz))
                Ekle(b, "bellek_test", (DateTime.Today - btz).TotalDays <= 90 ? 2 : 0, "Bellek testi hata buldu", Tarih(btz) + " tarihli Windows bellek testi RAM'de hata buldu.",
                    "RAM tarağı değişmeli; birden fazla tarak varsa tek tek takıp test ederek bozuğu bulun.", donanim: true);
            else if (m["bellek_bekliyor"] == "1")
                Ekle(b, "bellek_bekliyor", -1, "Bellek testi sonraki açılışta", "Bilgisayar yeniden başlatılınca 15-20 dakikalık bellek testi yapılacak.", "Sonuç burada görünür.");
        }

        // ================================================================ Güvenlik
        static void GuvenlikKurallari(Mesaj m, List<Bulgu> b)
        {
            var av = Parca(m["antivirus"]).Where(x => x.Length >= 2).ToList();
            var baskaAv = av.Where(x => x[1] == "1" && x[0].IndexOf("Defender", StringComparison.OrdinalIgnoreCase) < 0).ToList();
            bool defVar = m.Alan.ContainsKey("def_etkin");
            bool defAcik = m["def_etkin"] == "1" && m["def_anlik"] == "1";
            if (baskaAv.Count >= 2)
                Ekle(b, "iki_antivirus", 1, "İki antivirüs birlikte çalışıyor", string.Join(" ve ", baskaAv.Select(x => x[0])) + " aynı anda açık; birbirini tarayıp bilgisayarı yavaşlatır.", "Birini Program ekle/kaldır'dan kaldırın.");
            if (baskaAv.Count == 0 && (defVar || av.Count > 0) && !defAcik)
                Ekle(b, "antivirus_kapali", 2, "Virüs koruması kapalı", (m["def_etkin"] == "1" ? "Windows Defender'ın anlık koruması kapalı" : "Windows Defender kapalı") + " ve başka etkin antivirüs yok.",
                    "Windows Güvenliği > Virüs ve tehdit koruması'ndan gerçek zamanlı korumayı açın.");
            else if (baskaAv.Count == 0 && defAcik && Tam(m, "def_imza_gun") > 14)
                Ekle(b, "antivirus_imza", 1, "Virüs tanımları eski", "Defender tanımları " + Tam(m, "def_imza_gun") + " günlük; yeni virüsleri tanımaz.", "Tanımlar güncellenir ve hızlı tarama yapılır.", "defender", "Güncelle ve tara");
            else if (baskaAv.Count > 0 && baskaAv.All(x => x.Length >= 3 && x[2] == "0"))
                Ekle(b, "antivirus_imza", 1, "Virüs tanımları eski", baskaAv[0][0] + " tanımlarının güncel olmadığını bildiriyor.", baskaAv[0][0] + " programını açıp güncelleyin; lisans süresi dolmuş olabilir.");
            int aktif = Tam(m, "tehdit_aktif"), tehdit = Tam(m, "tehdit");
            if (aktif > 0)
                Ekle(b, "tehdit_aktif", 2, "Temizlenmemiş virüs var", "Defender " + aktif + " tehdidi temizleyemedi ya da hâlâ etkin" + (m["tehdit_aktif_ad"] != "" ? ": " + m["tehdit_aktif_ad"] : "") + ".",
                    "Tarama yapılır ve Defender'ın önerdiği işlem uygulanır; sonra tam tarama önerilir. USB belleklere dikkat.", "defender", "Güncelle ve tara");
            else if (tehdit > 0)
                Ekle(b, "tehdit_bulundu", 0, "Virüs yakalandı ve temizlendi", "Son 7 günde Defender " + tehdit + " kez tehdit yakaladı" + (m["tehdit_ad"] != "" ? " (" + m["tehdit_ad"] + ")" : "") + "; etkin tehdit kalmadı.", "Kaynağı genelde USB bellek ya da indirilen dosyadır; kullanıcıyı uyarın.");
        }

        // ================================================================ Ağ
        static void AgKurallari(Mesaj m, List<Bulgu> b)
        {
            if (m["ag_ad"] == "") return;
            int hiz = Tam(m, "ag_hiz"), once = Tam(m, "ag_hiz_once"), kayip = Tam(m, "ag_kayip"), ms = Tam(m, "ag_ms"), sinyal = Tam(m, "wifi_sinyal");
            bool kablosuz = m["ag_kablosuz"] == "1";
            if (!kablosuz && hiz > 0 && hiz <= 10)
                Ekle(b, "ag_hiz", 1, "Ağ kablosu " + hiz + " Mbps'de", "Kablolu bağlantı 10 Mbps'de çalışıyor; dosya paylaşımı ve ekran izleme çok yavaşlar.", "Ağ kablosunu ve duvardaki prizi değiştirin.", donanim: true);
            else if (!kablosuz && hiz == 100 && once >= 1000)
                Ekle(b, "ag_hiz", 1, "Ağ kablosu 100 Mbps'e düştü", "Bu kart daha önce " + once + " Mbps'de çalışıyordu; kablo ya da fişteki 8 telden 4'ü çalışmıyor olabilir.", "Ağ kablosunu ve duvardaki prizi değiştirin.", donanim: true);
            else if (!kablosuz && hiz > 10 && hiz < 1000)
                Ekle(b, "ag_hiz", 0, "Ağ kablosu " + hiz + " Mbps'de", "Switch ya da kart 1000 Mbps desteklemiyor olabilir.", "Switch gigabit ise kablo değişimi hızlandırır.");
            // Modem: 20 pingte %30 kayıp; yalnızca bu modem daha önce ping'e yanıt verdiyse (bazı modemler hiç vermez)
            if (Var(m, "ag_ping_adet") && m["ag_icmp_hic"] == "1" && kayip >= 30)
                Ekle(b, "ag_kayip", 1, "Modeme bağlantı kopuk kopuk", "Modeme (" + m["ag_gecit"] + ") 20 ping: kayıp %" + kayip + (ms >= 0 ? ", ortalama " + ms + " ms" : "") + "." + (kablosuz && sinyal > 0 ? " Wi-Fi sinyali %" + sinyal + "." : ""),
                    kablosuz ? "Erişim noktasına yakın olun ya da kablo kullanın; hafif ağ onarımı denenebilir." : "Kablo ve switch bağlantısını kontrol edin; hafif ağ onarımı denenebilir.", "aghafif", "Ağı onar (hafif)", !kablosuz);
            if (kablosuz && sinyal > 0 && sinyal < 50)
                Ekle(b, "wifi_sinyal", 0, "Wi-Fi sinyali zayıf (%" + sinyal + ")", "Zayıf sinyal internetin kesilip yavaşlamasına yol açar.", "Erişim noktasına yakın olun ya da kablo kullanın.", donanim: true);
            if (Var(m, "dns_ms"))
            {
                int dns = Tam(m, "dns_ms");
                if (dns < 0 && kayip < 100)
                    Ekle(b, "dns", 1, "İsim çözümleme (DNS) çalışmıyor", "3 site adının hiçbiri çözülemedi; siteler açılmaz ama ağ bağlı görünür.", "DNS önbelleği temizlenir ve IP yenilenir; düzelmezse modemin DNS ayarına bakın.", "aghafif", "Ağı onar (hafif)");
                else if (dns > 1500)
                    Ekle(b, "dns", 0, "İsim çözümleme (DNS) yavaş", "Site adları ortalama " + dns + " ms'de çözülüyor; siteler geç açılır.", "Modemin DNS ayarı değiştirilebilir (ör. 1.1.1.1).");
            }
            int cakisma = Tam(m, "ip_cakisma");
            if (cakisma > 0)
                Ekle(b, "ip_cakisma", cakisma >= 2 ? 2 : 0, "IP adresi çakışması", "Son 7 günde başka bir cihaz bu bilgisayarla aynı IP'yi " + cakisma + " kez kullandı; bağlantı kopar.",
                    "IP yenilenir. Elle IP verilmiş cihaz varsa modemin dağıttığı aralığın dışına alınmalı.", "aghafif", "IP'yi yenile");
        }

        // ================================================================ Sıcaklık, açılış, yazıcı
        static void DigerKurallar(Mesaj m, List<PerfOlcum> l, List<Bulgu> b)
        {
            int acilisAdet = Tam(m, "acilis_adet"), acilisSn = Tam(m, "acilis_sn");
            if (acilisAdet >= 8 || acilisSn >= 120)
                Ekle(b, "acilis", 0, "Açılış kalabalık", acilisAdet + " program Windows'la başlıyor" + (acilisSn > 0 ? "; son 7 günde açılış ortanca " + acilisSn + " saniye" : "") + ".",
                    "Aşağıdaki Açılış programları bölümünden gereksizleri çıkarın (program kaldırılmaz).");
            DateTime acilis; bool acilisVar = Izleme.Zaman(m["acilis"], out acilis);
            double gun = acilisVar ? (DateTime.Now - acilis).TotalDays : 0;
            if (m["hizli_baslatma"] == "1" && gun >= 7)
                Ekle(b, "hizli_baslatma", 0, "Hızlı başlatma açık", "Kapatıp açınca Windows tam sıfırlanmıyor; bu bilgisayar " + (int)gun + " gündür gerçekte yeniden başlamadı.",
                    "Hızlı başlatma kapatılabilir; her kapanışta sistem tam sıfırlanır.", "hizlibaslat", "Hızlı başlatmayı kapat");
            else if (gun >= 14)
                Ekle(b, "uzun_acik", 0, (int)gun + " gündür yeniden başlamadı", "Uzun süre açık kalan Windows'ta bellek ve sürücü sorunları birikir.", "Bilgisayarı yeniden başlatın.");

            // Sıcaklık: art arda 3 ölçüm (15 dk) 95° ve üstü
            int ardisik = 0, enCok = 0; PerfOlcum onceki = null;
            foreach (var o in l)
            {
                ardisik = o.Sicaklik >= 95 && onceki != null && onceki.Sicaklik >= 95 && (o.Zaman - onceki.Zaman).TotalMinutes <= 15 ? ardisik + 1 : o.Sicaklik >= 95 ? 1 : 0;
                enCok = Math.Max(enCok, ardisik); onceki = o;
            }
            var fanlar = Parca(m["sn_fanlar"]).Where(x => x.Length >= 2).Select(x => (ad: x[0], rpm: Tam2(x[1]))).ToList();
            string fanMetin = fanlar.Count > 0 ? " Fanlar: " + string.Join(", ", fanlar.Select(f => f.ad + " " + f.rpm + " rpm")) + "." : "";
            int cpuT = Tam(m, "sn_cpu_sicaklik");
            if (enCok >= 3)
                Ekle(b, "islemci_sicak", 2, "İşlemci aşırı ısınıyor", "Son 2 günde işlemci art arda " + enCok * 5 + " dakika 95° ve üstünde kaldı (en çok " + l.Max(x => x.Sicaklik) + "°)." + fanMetin,
                    "Fan ve soğutucunun tozunu alın, termal macunu yenileyin; kasanın hava akışını açın.", donanim: true);
            else if (cpuT >= 85)
                Ekle(b, "islemci_sicaklik", 0, "İşlemci şu an " + cpuT + "°", "Tek ölçüm; yük altında kısa süreli yükselme normal olabilir." + fanMetin, "Sürekli yüksekse fan ve soğutucu temizlenmeli.", donanim: true);
            if (fanlar.Count > 0 && fanlar.All(f => f.rpm == 0))
                Ekle(b, "fan", cpuT >= 75 ? 1 : 0, "Fan dönmüyor görünüyor", "Anakart " + fanlar.Count + " fan başlığı bildiriyor, hepsi 0 devir" + (cpuT > 0 ? "; işlemci " + cpuT + "°" : "") + ". (Bazı anakartlar fan devrini hiç bildirmez.)",
                    "Kasayı açıp işlemci fanının döndüğüne bakın; dönmüyorsa değiştirin.", donanim: true);
            if (m["sicaklik_surucu"] == "0")
                Ekle(b, "sicaklik_olcum", -1, "İşlemci sıcaklığı ölçülmüyor", "Windows bu bilgisayarın işlemci sıcaklığını ve fan devrini vermiyor.",
                    "Açık kaynaklı LibreHardwareMonitor'un imzalı sürücüsü (PawnIO) kurulur; Geri al ile kaldırılır.", "sicaklik", "Sıcaklık ölçümünü aç");
            if (m["sn_hata"] != "" && m["sicaklik_surucu"] == "1")
                Ekle(b, "sicaklik_hata", -1, "Sıcaklık okunamadı", "Sürücü kurulu ama okuma hata verdi: " + m["sn_hata"], "Bilgisayarı yeniden başlatıp tekrar bakın; düzelmezse Geri al ile kaldırın.");

            // Yazıcı: takılı iş ya da biriktirici çökmesi
            int takili = Tam(m, "yazici_takili"), spooler = Tam(m, "spooler_cokme");
            if (takili > 0 || spooler >= 2)
                Ekle(b, "yazici", 1, "Yazıcı kuyruğu takılı", (takili > 0 ? takili + " iş hata veriyor ya da 1 saatten uzun bekliyor" + (m["yazici_takili_ad"] != "" ? " (" + m["yazici_takili_ad"] + ")" : "") : "") + (takili > 0 && spooler >= 2 ? "; " : "") + (spooler >= 2 ? "yazdırma biriktiricisi 7 günde " + spooler + " kez çöktü" : "") + ".",
                    "Kuyruk temizlenir ve biriktirici yeniden başlatılır; bekleyen belgeler yeniden yazdırılmalı.", "yazici", "Yazıcı kuyruğunu temizle");
        }

        static string ProgramAdi(string exe)
        {
            var e = exe.ToLowerInvariant().Replace(".exe", "");
            switch (e)
            {
                case "winword": return "Word"; case "excel": return "Excel"; case "powerpnt": return "PowerPoint"; case "outlook": return "Outlook";
                case "chrome": return "Chrome"; case "msedge": return "Edge"; case "firefox": return "Firefox"; case "explorer": return "Dosya Gezgini";
                case "acrord32": case "acrobat": return "Adobe Reader"; case "wps": case "et": case "wpp": return "WPS Office";
                default: return exe;
            }
        }

        static string AygitKod(string k)
        {
            switch (k) { case "28": return "sürücü yok"; case "10": return "başlatılamıyor"; case "43": return "aygıt hata bildirdi"; case "31": return "sürücü yüklenemedi"; case "1": return "yapılandırılmamış"; default: return "kod " + k; }
        }

        static (string metin, bool donanim) MaviEkran(string kod)
        {
            var k = kod.ToLowerInvariant().Replace("0x", "").TrimStart('0');
            switch (k)
            {
                case "1a": return ("bellek yönetimi (çoğunlukla RAM arızası)", true);
                case "50": return ("geçersiz bellek erişimi (RAM ya da sürücü)", true);
                case "124": return ("donanım hatası (işlemci, ısı ya da güç)", true);
                case "9f": return ("sürücü güç durumu hatası (uykuda takılma)", false);
                case "a": case "d1": return ("sürücü hatası", false);
                case "7e": case "1e": case "3b": return ("sistem ya da sürücü hatası", false);
                case "ef": return ("kritik Windows işlemi kapandı (bozuk sistem dosyası ya da disk)", false);
                case "7a": case "77": return ("disk okunamadı", true);
                case "133": return ("işlem zaman aşımı (çoğunlukla sürücü ya da disk)", false);
                case "116": case "117": return ("ekran sürücüsü yanıt vermedi", false);
                default: return ("", false);
            }
        }

        public static List<Bulgu> Incele(Mesaj m, List<PerfOlcum> l, string ikizAd, Mesaj ikiz, List<PerfOlcum> ikizL)
        {
            var b = new List<Bulgu>();
            int maxMhz = Tam(m, "max_mhz");
            // ---- İşlemci hızı: yalnızca gerçekten çalışırken (yük ≥ %50) alınan en az 5 ölçümün ortancası.
            // Boştayken düşük hız normaldir; Kernel-Processor-Power 37 tek başına ısınma kanıtı sayılmaz.
            var yuk = l.Where(x => x.Cpu >= 50 && x.Hiz >= 0).ToList();
            int maxSic = l.Count > 0 ? l.Max(x => x.Sicaklik) : -1;
            if (yuk.Count >= 5)
            {
                int med = Medyan(yuk.Select(x => x.Hiz));
                if (med < 55)
                {
                    string hizMetin = maxMhz > 0 ? Ghz(maxMhz * med / 100) + " (olması gereken " + Ghz(maxMhz) + ")" : "%" + med;
                    bool isi = maxSic >= 90;
                    var kanit = new StringBuilder("İş yaparken " + yuk.Count + " ölçümün ortancası " + hizMetin + ".");
                    if (maxSic > 0) kanit.Append(" En yüksek sıcaklık " + maxSic + "°.");
                    int kisma = Tam(m, "olay_kisma");
                    if (isi && kisma > 0) kanit.Append(" Windows " + kisma + " kez \"işlemci hızı donanım tarafından sınırlandı\" kaydetti.");
                    if (ikiz != null && ikizL != null)
                    {
                        var iy = ikizL.Where(x => x.Cpu >= 50 && x.Hiz >= 0).ToList();
                        if (iy.Count >= 5) kanit.Append(" Aynı işlemcili " + ikizAd + " yük altında " + (Tam(ikiz, "max_mhz") > 0 ? Ghz(Tam(ikiz, "max_mhz") * Medyan(iy.Select(x => x.Hiz)) / 100) : "%" + Medyan(iy.Select(x => x.Hiz))) + " hızda çalışıyor.");
                    }
                    var guc0 = m["guc"];
                    bool yuksek0 = guc0.Contains("8c5e7fda") || guc0.IndexOf("performans", StringComparison.OrdinalIgnoreCase) >= 0 || guc0.IndexOf("performance", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (isi)
                        Ekle(b, "islemci_yavas", 1, "İşlemci ısınıp yavaşlıyor", kanit.ToString(), "Fan ve soğutucunun tozunu alın, termal macunu yenileyin; yazılımla çözülmez.", donanim: true);
                    else
                        Ekle(b, "islemci_yavas", 1, "İşlemci yük altında yavaş", kanit.ToString(),
                            yuksek0 ? "BIOS'taki güç tasarrufu ayarlarına ve güç kaynağına bakılmalı." : "Güç ayarı Yüksek performans yapılır; sürerse BIOS güç ayarlarına bakılmalı.", yuksek0 ? "" : "guc", "Yüksek performans yap");
                }
            }
            // ---- Güç ayarı (yalnızca bilgi; Dengeli Windows'un varsayılanıdır)
            var guc = m["guc"];
            bool yuksek = guc.Contains("8c5e7fda") || guc.IndexOf("performans", StringComparison.OrdinalIgnoreCase) >= 0 || guc.IndexOf("performance", StringComparison.OrdinalIgnoreCase) >= 0;
            if (guc != "" && !yuksek && !b.Any(x => x.Coz == "guc"))
            {
                var ad = guc.Contains("(") ? guc.Substring(guc.LastIndexOf('(') + 1).TrimEnd(')', ' ') : guc;
                Ekle(b, "guc_plani", 0, "Güç ayarı \"" + ad + "\"", "Windows'un varsayılanı; işlemci boştayken yavaşlar, iş gelince hızlanır.", "Gerekmedikçe değiştirmeyin; ağır işlerde Yüksek performans seçilebilir.", "guc", "Yüksek performans yap");
            }
            // ---- RAM
            int tarak = Tam(m, "ram_tarak"); double ramGb = Ciftle(m, "ram_gb"), gorunen = Ciftle(m, "ram_gorunen_gb");
            if (tarak == 1)
                Ekle(b, "ram_tek_kanal", 0, "RAM tek tarak (tek kanal)", "Takılı: " + m["ram_detay"] + ". Tek kanal bellek hızını yarıya düşürür" + (m["islemci"].Contains("Radeon") || m["islemci"].Contains("Vega") ? "; bu işlemcide ekran kartı da RAM'i kullanır." : "."),
                    "Yükseltmede aynı hızda ikinci tarak takın (ör. 2 × 8 GB).", donanim: true);
            if (ramGb > 0 && ramGb < 7.5)
                Ekle(b, "ram_az", 0, "RAM az: " + ramGb.ToString("0.#", Tr) + " GB", "Windows 10/11 ve tarayıcı için 8 GB altı yetersiz kalır.", "Yükseltmede en az 8, tercihen 16 GB.", donanim: true);
            if (ramGb > 0 && gorunen > 0 && ramGb - gorunen >= 0.9)
                Ekle(b, "ram_igpu", 0, (ramGb - gorunen).ToString("0.#", Tr) + " GB RAM ekran kartına ayrılmış", ramGb.ToString("0.#", Tr) + " GB'ın " + gorunen.ToString("0.#", Tr) + " GB'ı Windows'a kalıyor.", "BIOS'ta 'UMA Frame Buffer' 512 MB yapılabilir.");
            var dolu = l.Where(x => x.Ram >= 90).ToList();
            if (l.Count >= 12 && dolu.Count >= l.Count * 0.2)
            {
                var ust = dolu.GroupBy(x => x.UstRam).OrderByDescending(g => g.Count()).First();
                bool win = Windows.Contains(ust.Key.ToLowerInvariant());
                bool ciddi = dolu.Count >= l.Count * 0.4 && dolu.Select(x => x.Zaman.Date).Distinct().Count() >= 2;
                Ekle(b, "ram_dolu", ciddi ? 1 : 0, "RAM sık sık doluyor", l.Count + " ölçümün " + dolu.Count + "'inde RAM %90'ın üstünde. En çok kullanan: " + ust.Key + " (" + Izleme.Sayi(ust.Max(x => x.UstRamMb)) + " MB).",
                    win ? "Windows'un kendi işlemi; yeniden başlatmak geçici çözer. Sürekliyse RAM eklenmeli." : ust.Key + " kapatılır ve açılışta kendiliğinden başlamaz; sürekliyse RAM eklenmeli.", win ? "" : "program", ust.Key + "'i kapat", cozAd: win ? "" : ust.Key);
            }
            // ---- Zamanla şişen program
            foreach (var g in l.Where(x => x.UstRam != "").GroupBy(x => x.UstRam))
            {
                var s = g.OrderBy(x => x.Zaman).ToList();
                if (s.Count < 4) continue;
                int ilk = s.Take(2).Min(x => x.UstRamMb), en = s.Max(x => x.UstRamMb);
                if (en - ilk >= 800 && en >= ilk * 2 && !b.Any(x => x.CozAd == g.Key) && !Windows.Contains(g.Key.ToLowerInvariant()))
                    Ekle(b, "program_sisme:" + g.Key.ToLowerInvariant(), 0, g.Key + " zamanla şişiyor", "Bellek kullanımı " + Izleme.Sayi(ilk) + " MB'tan " + Izleme.Sayi(en) + " MB'a çıkmış (bellek sızıntısı).", g.Key + " kapatılır; sık oluyorsa güncellenmeli.", "program", g.Key + "'i kapat", cozAd: g.Key);
            }
            // ---- Sürekli işlemci yiyen program
            if (l.Count >= 12)
                foreach (var g in l.Where(x => x.UstCpuY >= 40 && x.UstCpu != "").GroupBy(x => x.UstCpu).Where(g => g.Count() >= l.Count * 0.3))
                {
                    var ad = g.Key; bool win = Windows.Contains(ad.ToLowerInvariant());
                    Ekle(b, "program_cpu:" + ad.ToLowerInvariant(), 0, ad + " sürekli işlemci kullanıyor", l.Count + " ölçümün " + g.Count() + "'inde en çok işlemciyi o kullanmış (ortalama %" + (int)g.Average(x => x.UstCpuY) + ").",
                        win ? (ad.ToLowerInvariant() == "msmpeng" ? "Windows Defender taraması; genelde kendiliğinden biter." : "Windows güncellemesi ya da arama dizini; bitmesini bekleyin, sürerse yeniden başlatın.") : ad + " kapatılır ve açılışta kendiliğinden başlamaz.",
                        win ? "" : "program", ad + "'i kapat", cozAd: win ? "" : ad);
                }
            DiskKurallari(m, l, b);
            CokmeKurallari(m, b);
            WindowsKurallari(m, b);
            GuvenlikKurallari(m, b);
            AgKurallari(m, b);
            DigerKurallar(m, l, b);
            if (!b.Any(x => x.Coz == "temp"))
                Ekle(b, "genel_bakim", -1, "Genel bakım", "Windows'un ve programların biriktirdiği geçici dosyalar.", "2 günden eski geçici dosyalar silinir.", "temp", "Geçici dosyaları temizle");
            return b.OrderByDescending(x => x.Olasilik).ToList();
        }
    }

    /// <summary>Son 2 günün çizgi grafiği: işlemci hızı, işlemci yükü, RAM.</summary>
    class PerfGrafik : Control
    {
        public List<PerfOlcum> Veri = new List<PerfOlcum>();
        public PerfGrafik() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); BackColor = Renk.Yuzey; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            g.Clear(Renk.Yuzey);
            using (var pen = new Pen(Renk.Cizgi)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            var seriler = new (string ad, Color renk, Func<PerfOlcum, int> d)[] { ("İşlemci hızı", Renk.Mavi, x => x.Hiz), ("İşlemci yükü", Renk.Yazi3, x => x.Cpu), ("RAM", Renk.Hata, x => x.Ram) };
            float lx = Tema.S(12);
            var f = Tema.Yazi(8.5f);
                foreach (var s in seriler)
                {
                    using (var b = new SolidBrush(s.renk)) g.FillEllipse(b, lx, Tema.S(10), Tema.S(8), Tema.S(8));
                    Tema.YaziCiz(g, s.ad, f, Renk.Yazi2, new RectangleF(lx + Tema.S(11), Tema.S(5), Tema.S(200), Tema.S(18)), StringAlignment.Near, StringAlignment.Near);
                    lx += Tema.Olc(g, s.ad, f) + Tema.S(26);
                }
            var r = new RectangleF(Tema.S(12), Tema.S(28), Width - Tema.S(24), Height - Tema.S(46));
            using (var pen = new Pen(Renk.Cizgi) { DashStyle = DashStyle.Dot }) foreach (var y in new[] { 0, 50, 100 }) g.DrawLine(pen, r.Left, r.Bottom - r.Height * y / 100f, r.Right, r.Bottom - r.Height * y / 100f);
            if (Veri.Count < 2)
            {
                Tema.YaziCiz(g, "Ölçümler birikiyor: her 5 dakikada bir eklenir.", Tema.Yazi(9f), Renk.Yazi3, r);
                return;
            }
            DateTime t0 = Veri.First().Zaman, t1 = Veri.Last().Zaman; double toplam = Math.Max(1, (t1 - t0).TotalMinutes);
            foreach (var s in seriler)
            {
                var noktalar = new List<PointF>();
                using (var pen = new Pen(s.renk, Tema.S(1.6f)))
                {
                    PerfOlcum onceki = null;
                    foreach (var o in Veri)
                    {
                        int v = s.d(o); if (v < 0) continue;
                        // 20 dakikadan uzun boşluk (bilgisayar kapalı) çizgiyi böler
                        if (onceki != null && (o.Zaman - onceki.Zaman).TotalMinutes > 20 && noktalar.Count > 0) { if (noktalar.Count > 1) g.DrawLines(pen, noktalar.ToArray()); noktalar.Clear(); }
                        noktalar.Add(new PointF(r.Left + (float)((o.Zaman - t0).TotalMinutes / toplam) * r.Width, r.Bottom - r.Height * Math.Min(100, v) / 100f));
                        onceki = o;
                    }
                    if (noktalar.Count > 1) g.DrawLines(pen, noktalar.ToArray());
                }
            }
            var fz = Tema.Yazi(8f); using (var b = new SolidBrush(Renk.Yazi3))
            {
                var alt = new RectangleF(r.Left, r.Bottom + Tema.S(2), r.Width, Tema.S(18));
                Tema.YaziCiz(g, t0.ToString("d MMM HH:mm", new CultureInfo("tr-TR")), fz, Renk.Yazi3, alt, StringAlignment.Near, StringAlignment.Near);
                Tema.YaziCiz(g, t1.ToString("d MMM HH:mm", new CultureInfo("tr-TR")), fz, Renk.Yazi3, alt, StringAlignment.Far, StringAlignment.Near);
            }
        }
    }

    class TeshisForm : ModernForm
    {
        readonly Pc pc; readonly List<Pc> digerleri;
        readonly SatirListesi liste = new SatirListesi();
        readonly PerfGrafik grafik = new PerfGrafik();
        readonly Label ozet, durum;
        readonly Action<string, int> kaydet;
        Mesaj sonM; List<PerfOlcum> sonL; List<Bulgu> sonB; string sonIkiz = "";
        List<IslemKaydi> islemler = new List<IslemKaydi>();
        readonly Timer canli = new Timer { Interval = 3000 };
        readonly Dictionary<string, (Label durum, Label detay, Panel cubuk)> canliKart = new Dictionary<string, (Label, Label, Panel)>();
        bool soruluyor;

        public TeshisForm(Pc pc, List<Pc> digerleri, Action<string, int> kaydet) : base(pc.Baslik + " · teşhis ve hızlandır", 780, 700)
        {
            SabitBoyut = true; this.pc = pc; this.digerleri = digerleri; this.kaydet = kaydet;
            int g = Icerik.Width;
            ozet = Yazi.Etiket("Bilgiler alınıyor…", 9.5f, false, Renk.Yazi2, false); ozet.SetBounds(0, 0, g, Tema.S(40));
            grafik.SetBounds(0, Tema.S(44), g, Tema.S(150));
            liste.Kutu.SetBounds(0, Tema.S(206), g, Icerik.Height - Tema.S(206) - Tema.S(36));
            durum = Yazi.Etiket("", 9.5f, false, Renk.Yazi2, false); durum.SetBounds(0, Icerik.Height - Tema.S(30), g, Tema.S(28));
            ozet.Anchor = grafik.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            liste.Kutu.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right; durum.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Icerik.Controls.AddRange(new Control[] { ozet, grafik, liste.Kutu, durum });
            Shown += (s, e) => Task.Run(Yukle);
            // Süren işlem varken 3 sn'de bir durum sorulur; pencere kapanınca işlem bilgisayarda sürer
            canli.Tick += (s, e) => { if (!Gorunurluk.Gizli(this) && !soruluyor && islemler.Any(x => x.Suruyor)) { soruluyor = true; Task.Run(() => { try { IslemleriAl(); } finally { soruluyor = false; } }); } };
            canli.Start(); FormClosed += (s, e) => canli.Dispose();
        }

        void Ui(Action a) { try { if (!IsDisposed) BeginInvoke(a); } catch { } }

        Mesaj ikizM; List<PerfOlcum> ikizL; bool ikizBakildi; int yukleniyor;

        /// <summary>Bilgileri alır ve kuralları işletir. Onarım bitince yeniden çağrılır (aynı işlemcili bilgisayar karşılaştırması bir kez yapılır).</summary>
        void Yukle()
        {
            if (Interlocked.Exchange(ref yukleniyor, 1) == 1) return;
            try
            {
                Mesaj m;
                if (!pc.Acik) { Ui(() => ozet.Text = pc.Baslik + " kapalı. Teşhis için bilgisayar açık olmalı."); return; }
                var sw = System.Diagnostics.Stopwatch.StartNew();
                // Ajan yavaş bilgileri önbellekten verir; servis yeni başladıysa ilk toplama 40 sn'yi bulabilir
                try { m = Baglanti.Gonder(pc.Ip, new Mesaj("PERF_VERI"), 60000); }
                catch (Exception ex) { Ui(() => ozet.Text = "Bilgisayara ulaşılamadı: " + ex.Message); return; }
                sw.Stop();
                if (!m.Tamam) { Ui(() => ozet.Text = SaglikTarama.HataMetni(m["aciklama"]) == "Sem güncellenmeli" ? "Bu bilgisayardaki Sem güncellenmeli." : m["aciklama"]); return; }
                SaglikTarama.SaatIsle(pc, m, sw.ElapsedMilliseconds);
                var l = PerfOlcum.Coz(m.Veri);
                var bulgular = Teshis.Incele(m, l, sonIkiz, ikizM, ikizL);
                SaglikTarama.Isaretle(pc, bulgular);
                List<IslemKaydi> il = null;
                try { var r = Baglanti.Gonder(pc.Ip, new Mesaj("ISLEMLER"), 15000); if (r.Tamam) il = IslemKaydi.Coz(r.Veri); } catch { }
                // Önce bu bilgisayarın bilgileri çizilir; karşılaştırma arkadan gelir (diğer bilgisayarları beklemeden)
                Ui(() => { if (il != null) islemler = il; Ciz(m, l, bulgular, sonIkiz); });
                // Aynı işlemcili başka bir açık bilgisayarla karşılaştır (pencere başına bir kez)
                if (!ikizBakildi)
                {
                    ikizBakildi = true;
                    var adaylar = digerleri.Where(p => p.Acik && p.Ad != pc.Ad).ToList();
                    if (adaylar.Count == 0) return;
                    Ui(() => durum.Text = "Aynı işlemcili bilgisayarlarla karşılaştırılıyor (" + adaylar.Count + " bilgisayar)…");
                    var sonuclar = new System.Collections.Concurrent.ConcurrentBag<(Pc p, Mesaj m)>();
                    Parallel.ForEach(adaylar, new ParallelOptions { MaxDegreeOfParallelism = 4 }, p => { try { var c = Baglanti.Gonder(p.Ip, new Mesaj("PERF_VERI") { ["hafif"] = "1" }, 30000); if (c.Tamam && c["islemci"] == m["islemci"] && m["islemci"] != "") sonuclar.Add((p, c)); } catch { } });
                    var en = sonuclar.Select(x => (x.p, x.m, l: PerfOlcum.Coz(x.m.Veri))).OrderByDescending(x => x.l.Count).FirstOrDefault();
                    if (en.p != null)
                    {
                        sonIkiz = en.p.Baslik; ikizM = en.m; ikizL = en.l;
                        var b2 = Teshis.Incele(m, l, sonIkiz, ikizM, ikizL);
                        SaglikTarama.Isaretle(pc, b2);
                        var ikiz = sonIkiz;
                        Ui(() => Ciz(m, l, b2, ikiz));
                    }
                    else Ui(() => durum.Text = "Aynı işlemcili açık bilgisayar yok; karşılaştırma yapılmadı.");
                }
            }
            finally { yukleniyor = 0; }
        }

        int ulasilamadi;
        void IslemleriAl()
        {
            List<IslemKaydi> il;
            try
            {
                var r = Baglanti.Gonder(pc.Ip, new Mesaj("ISLEMLER"), 15000); if (!r.Tamam) return; il = IslemKaydi.Coz(r.Veri);
                ulasilamadi = 0;
            }
            catch
            {
                // Bilgisayar kapandıysa süren iş "sürüyor" diye takılı kalmaz
                if (++ulasilamadi >= 2)
                    Ui(() => { foreach (var k in canliKart.Values) { k.durum.Text = "Ulaşılamıyor"; k.durum.ForeColor = Renk.Turuncu; k.detay.Text = "Bilgisayar kapanmış ya da ağdan kopmuş olabilir; açılınca iş \"yarıda kaldı\" olarak görünür."; } });
                return;
            }
            Ui(() =>
            {
                // Durumu değişen (bitti/yeni başladı) varsa liste yeniden çizilir; yoksa yalnızca ilerleme güncellenir
                bool yapi = il.Count != islemler.Count || il.Any(x => !islemler.Any(y => y.Id == x.Id && y.Durum == x.Durum && y.Sonuc == x.Sonuc));
                // Yeni biten iş varsa (onarım tamamlandı) bilgiler yeniden okunur: bulgular güncel hali gösterir
                bool bitti = il.Any(x => !x.Suruyor && !islemler.Any(y => y.Id == x.Id && !y.Suruyor));
                islemler = il;
                foreach (var k in canliKart.Values) k.durum.ForeColor = Renk.Mavi;
                if (bitti && sonM != null) { durum.Text = "İşlem bitti; bilgiler yeniden okunuyor…"; Task.Run(Yukle); }
                if (yapi || canliKart.Count == 0) { if (sonM != null) Ciz(sonM, sonL, sonB, sonIkiz); return; }
                foreach (var x in il.Where(k => k.Suruyor && canliKart.ContainsKey(k.Id))) CanliYaz(x, canliKart[x.Id]);
            });
        }

        void Ciz(Mesaj m, List<PerfOlcum> l, List<Bulgu> bulgular, string ikizAd)
        {
            sonM = m; sonL = l; sonB = bulgular; sonIkiz = ikizAd;
            int kaydir = -liste.Govde.AutoScrollPosition.Y;
            var tr = new CultureInfo("tr-TR");
            DateTime acilis; var ac = Izleme.Zaman(m["acilis"], out acilis) ? (DateTime.Now - acilis).TotalDays < 1 ? "bugün açıldı" : (int)(DateTime.Now - acilis).TotalDays + " gündür açık" : "";
            ozet.Text = m["islemci"] + " · RAM " + m["ram_detay"] + " · " + m["disk_tur"] + (Teshis.Tam(m, "disk_saat") > 0 ? " (" + Teshis.Tam(m, "disk_saat").ToString("N0", tr) + " saat)" : "") + (ac != "" ? " · " + ac : "") +
                        (Teshis.Tam(m, "sn_cpu_sicaklik") > 0 ? " · işlemci " + m["sn_cpu_sicaklik"] + "°" : "") +
                        (m["sn_fanlar"] != "" ? " · fan " + string.Join("/", m["sn_fanlar"].Split(';').Where(x => x.Contains(":")).Select(x => x.Split(':')[1])) + " rpm" : "") +
                        "\n" + l.Count + " ölçüm (son 2 gün)" + (ikizAd != "" ? " · " + ikizAd + " ile karşılaştırıldı" : "");
            grafik.Veri = l; grafik.Invalidate();
            liste.Temizle(); canliKart.Clear();
            // Yapılan işlemler (son 7 gün): sürenler canlı, bitenler sonucuyla
            var gorunen = islemler.Where(x => x.Suruyor || (DateTime.Now - x.Bas).TotalDays < 7).Take(6).ToList();
            if (gorunen.Count > 0)
            {
                liste.Baslik("Yapılan işlemler");
                foreach (var x in gorunen) liste.EklePx(IslemKart(x));
                liste.Baslik("Olası nedenler");
            }
            if (l.Count < 6) liste.Metin("Kayıt yeni başladı (" + l.Count + " ölçüm). Kesin sonuç için bilgisayar birkaç saat açık kalsın, özellikle kasmaya başladıktan sonra tekrar bakın.", Renk.Turuncu, 9.5f, false, 40);
            var asil = bulgular.Where(x => x.Olasilik >= 0).ToList();
            if (asil.Count == 0) liste.Metin("Belirgin bir sorun görünmüyor.", Renk.YesilKoyu, 11f, true, 28);
            foreach (var b in bulgular) liste.EklePx(Kart(b));
            // Açılış programları
            var acilisL = m["acilis_liste"].Split(';').Where(x => x.Trim() != "").ToList();
            if (acilisL.Count > 0)
            {
                liste.Baslik("Açılışta başlayan programlar (" + acilisL.Count + ")");
                foreach (var a in acilisL) liste.EklePx(AcilisSatiri(a));
            }
            liste.Baslik("Bakım araçları");
            liste.EklePx(BakimAraclari());
            liste.Bitir();
            if (kaydir > 0) liste.Govde.AutoScrollPosition = new Point(0, kaydir);
            durum.Text = "Isı ve RAM gibi donanım nedenleri yazılımla çözülemez; yapılacak iş kartta yazar.";
        }

        Control Kart(Bulgu b)
        {
            int w = liste.Genislik;
            var renk = b.Olasilik == 2 ? Renk.HataKoyu : b.Olasilik == 1 ? Renk.Turuncu : Renk.Yazi2;
            var olas = b.Olasilik == 2 ? "Yüksek ihtimal" : b.Olasilik == 1 ? "Orta" : b.Olasilik == 0 ? "Düşük" : "Bakım";
            var p = new Panel { Width = w, BackColor = Renk.Yuzey, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            var t = Yazi.Etiket(b.Baslik, 10.5f, true, renk, false); t.SetBounds(Tema.S(14), Tema.S(10), w - Tema.S(200), Tema.S(24)); t.AutoEllipsis = true;
            var o = Yazi.Etiket(olas + (b.Donanim ? " · donanım" : "") + (b.Yeni ? " · yeni" : ""), 8.5f, true, renk, false); o.SetBounds(w - Tema.S(180), Tema.S(13), Tema.S(166), Tema.S(20)); o.TextAlign = ContentAlignment.TopRight; o.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            var k = Yazi.Etiket(b.Kanit, 9.25f, false, Renk.Yazi, false);
            var n = Yazi.Etiket("Ne yapmalı: " + b.Oneri, 9.25f, false, Renk.Yazi2, false);
            int metinW = w - Tema.S(28);
            int kh, nh;
            using (var g = CreateGraphics()) { kh = (int)Math.Ceiling(g.MeasureString(b.Kanit, k.Font, metinW).Height) + Tema.S(2); nh = (int)Math.Ceiling(g.MeasureString(n.Text, n.Font, metinW).Height) + Tema.S(2); }
            k.SetBounds(Tema.S(14), Tema.S(36), metinW, kh); n.SetBounds(Tema.S(14), Tema.S(40) + kh, metinW, nh);
            k.Anchor = n.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            int y = Tema.S(46) + kh + nh;
            p.Controls.AddRange(new Control[] { t, o, k, n });
            if (b.Coz != "")
            {
                var son = islemler.FirstOrDefault(x => x.Islem == b.Coz && (b.Coz != "program" || x.Ad == b.CozAd));
                bool suruyor = son != null && son.Suruyor;
                var c = new Buton(suruyor ? "Sürüyor…" : son != null ? "Tekrar: " + b.CozMetin : b.CozMetin, Ik.Tik, son != null ? ButonTuru.Ikincil : ButonTuru.Birincil) { Location = new Point(Tema.S(14), y), Enabled = !suruyor };
                c.Click += (s, e) => { if (Onayla(b.Coz)) Coz(b.Coz, b.CozAd, c); };
                p.Controls.Add(c);
                if (son != null && !suruyor)
                {
                    var sn = Yazi.Etiket("Son: " + son.Bit.ToString("d MMM HH:mm", new CultureInfo("tr-TR")) + " · " + son.Sonuc, 8.75f, false, son.Durum == "t" ? Renk.YesilKoyu : Renk.HataKoyu, false);
                    sn.SetBounds(c.Right + Tema.S(12), y + (c.Height - Tema.S(20)) / 2, w - c.Right - Tema.S(26), Tema.S(20)); sn.AutoEllipsis = true; sn.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                    p.Controls.Add(sn);
                }
                y += c.Height + Tema.S(6);
            }
            p.Height = y + Tema.S(10);
            p.Paint += (s, e) => { using (var pen = new Pen(Renk.Cizgi)) e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1); };
            var kap = new Panel { Width = w, Height = p.Height + Tema.S(10), BackColor = Renk.Zemin, Anchor = p.Anchor };
            kap.Controls.Add(p); p.Location = Point.Empty;
            return Sar(kap);
        }

        // SatirListesi.Ekle yüksekliği sabit istediği için kartın kendi yüksekliğini ileten küçük sarmalayıcı
        Control Sar(Panel kap) { kap.Tag = kap.Height; return kap; }

        void Coz(string islem, string ad, Buton c)
        {
            c.Enabled = false; c.Text = "Başlatılıyor…"; c.BoyutAyarla();
            Task.Run(() =>
            {
                string hata = null;
                try { var r = Baglanti.Gonder(pc.Ip, new Mesaj("PERF_COZ") { ["islem"] = islem, ["ad"] = ad }, 120000); if (r["id"] == "" && !r.Tamam) hata = SaglikTarama.HataMetni(r["aciklama"]); }
                catch (Exception ex) { hata = ex.Message; }
                if (hata != null) { Ui(() => { c.Text = "Olmadı: " + hata; c.BoyutAyarla(); c.Enabled = true; }); return; }
                // Sonuç "Yapılan işlemler"de görünür; bittiğinde Etkinlik'e de düşer
                IslemleriAl();
            });
        }

        // Uzun süren ya da yeniden başlatma gerektirenler için önce onay istenir
        internal static readonly Dictionary<string, string> Onayli = new Dictionary<string, string>
        {
            ["checkup"] = "Virüs taraması, disk taraması ve sistem dosyası denetimi sırayla yapılır. Klasik diskte 1 saati bulabilir; bu sırada bilgisayar kullanılabilir ama yavaşlar. Önce geri yükleme noktası alınır.",
            ["dism"] = "Windows bileşenleri internetten onarılır; 10-30 dakika sürer. Önce geri yükleme noktası alınır.",
            ["sfc"] = "Sistem dosyaları denetlenip bozuklar Windows'un orijinal kopyasıyla değiştirilir; 10-20 dakika sürer. Önce geri yükleme noktası alınır.",
            ["wuonar"] = "Güncelleme servisleri durdurulup önbellek yenilenir; o sırada iniyorsa güncelleme baştan iner. Önce geri yükleme noktası alınır.",
            ["agtam"] = "Ağ ayarları fabrika haline döner; bilgisayar yeniden başlatılana kadar geçerli olmaz. Elle girilmiş IP varsa yapılmaz. Önce geri yükleme noktası alınır.",
            ["bellek"] = "Bilgisayar bir sonraki yeniden başlatmada 15-20 dakika bellek testi yapar; o sırada kullanılamaz. Şimdi yeniden başlatılmaz. Geri alınabilir.",
            ["tamvirus"] = "Bütün diskler taranır; 1-3 saat sürebilir ve bu sırada bilgisayar biraz yavaşlar. Bulunan tehditler Windows Defender tarafından karantinaya alınır, başka dosyaya dokunulmaz.",
            ["aghafif"] = "DNS önbelleği temizlenir ve IP yenilenir; bağlantı birkaç saniye kopabilir.",
        };

        bool Onayla(string islem)
        {
            string metin; if (!Onayli.TryGetValue(islem, out metin)) return true;
            return MK.Sor(this, IslemKaydi.Adi(islem, ""), metin, "Başlat") == true;
        }

        Control BakimAraclari()
        {
            int w = liste.Genislik;
            var p = new Panel { Width = w, BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            var araclar = new (string islem, string metin, string ikon, bool ana)[]
            {
                ("checkup", "Tam check-up", Ik.Kalp, true), ("defender", "Virüs taraması", Ik.Kalkan, false), ("tamvirus", "Tam virüs taraması", Ik.Kalkan, false), ("disk", "Disk tara", Ik.Anahtar_, false),
                ("sfc", "Sistem dosyalarını onar", Ik.Anahtar_, false), ("dism", "Windows onarımı", Ik.Anahtar_, false), ("wuonar", "Windows Update onar", Ik.Esitle, false),
                ("temp", "Geçici dosyalar", Ik.Sil, false), ("aghafif", "Ağı onar (hafif)", Ik.Kopuk, false), ("agtam", "Ağı sıfırla (tam)", Ik.Kopuk, false),
                ("saat", "Saati eşitle", Ik.Takvim, false), ("aygit", "Aygıtları tara", Ik.Masaustu, false), ("bellek", "Bellek testi", Ik.Kalp, false),
            };
            int x = 0, y = 0, satirH = 0;
            foreach (var a in araclar)
            {
                var sur = islemler.FirstOrDefault(k => k.Islem == a.islem);
                bool suruyor = sur != null && sur.Suruyor;
                var c = new Buton(suruyor ? a.metin + " · sürüyor" : a.metin, a.ikon, a.ana ? ButonTuru.Birincil : ButonTuru.Ikincil) { Enabled = !suruyor };
                var isl = a.islem;
                c.Click += (s, e) => { if (Onayla(isl)) Coz(isl, "", c); };
                if (x > 0 && x + c.Width > w) { x = 0; y += satirH + Tema.S(8); satirH = 0; }
                c.Location = new Point(x, y); p.Controls.Add(c);
                x += c.Width + Tema.S(8); satirH = Math.Max(satirH, c.Height);
            }
            var not = Yazi.Etiket("Hiçbiri kendiliğinden çalışmaz. Ayar değiştirenler \"Geri al\" ile eski haline döner; sistem dosyalarına dokunanlardan önce geri yükleme noktası alınır; kişisel dosyalar silinmez.", 8.75f, false, Renk.Yazi3, false);
            y += satirH + Tema.S(8);
            not.SetBounds(0, y, w, Tema.S(36)); not.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            p.Controls.Add(not);
            p.Height = y + Tema.S(44);
            return p;
        }

        Control AcilisSatiri(string ad)
        {
            int w = liste.Genislik;
            var p = new Panel { Width = w, Height = Tema.S(36), BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            var son = islemler.FirstOrDefault(k => k.Islem == "acilis" && k.Ad == ad && k.Durum == "t" && k.Ek != "gerialindi");
            var t = Yazi.Etiket(ad, 9.75f, false, son != null ? Renk.Yazi3 : Renk.Yazi, false); t.SetBounds(0, Tema.S(8), w - Tema.S(200), Tema.S(22)); t.AutoEllipsis = true; t.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            p.Controls.Add(t);
            var c = new Buton(son != null ? "Çıkarıldı" : "Açılıştan çıkar", Ik.Sil, ButonTuru.Sade) { Enabled = son == null };
            c.Location = new Point(w - c.Width, (p.Height - c.Height) / 2); c.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            c.Click += (s, e) => Coz("acilis", ad, c);
            p.Controls.Add(c);
            p.Paint += (s, e) => { using (var pen = new Pen(Renk.Cizgi)) e.Graphics.DrawLine(pen, 0, p.Height - 1, p.Width, p.Height - 1); };
            return p;
        }

        Control IslemKart(IslemKaydi x)
        {
            int w = liste.Genislik;
            var tr = new CultureInfo("tr-TR");
            var renk = x.Suruyor ? Renk.Mavi : x.Durum == "t" ? Renk.YesilKoyu : x.Durum == "y" ? Renk.Turuncu : Renk.HataKoyu;
            var p = new Panel { Width = w, BackColor = Renk.Yuzey, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            var baslik = x.Islem == "geri" ? "Geri al: " + IslemKaydi.Adi(islemler.FirstOrDefault(k => k.Id == x.Ad)?.Islem ?? "", islemler.FirstOrDefault(k => k.Id == x.Ad)?.Ad ?? "").TrimEnd(' ', ':') : IslemKaydi.Adi(x.Islem, x.Ad);
            var t = Yazi.Etiket(baslik, 10f, true, Renk.Yazi, false); t.SetBounds(Tema.S(14), Tema.S(9), w - Tema.S(220), Tema.S(22)); t.AutoEllipsis = true;
            var d = Yazi.Etiket("", 9f, true, renk, false); d.SetBounds(w - Tema.S(200), Tema.S(11), Tema.S(186), Tema.S(20)); d.TextAlign = ContentAlignment.TopRight; d.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            var a = Yazi.Etiket("", 9f, false, Renk.Yazi2, false); a.SetBounds(Tema.S(14), Tema.S(32), w - Tema.S(28), Tema.S(20)); a.AutoEllipsis = true; a.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            p.Controls.AddRange(new Control[] { t, d, a });
            int y = Tema.S(56);
            Panel cubuk = null;
            if (x.Suruyor)
            {
                cubuk = new Panel { BackColor = Renk.Cizgi, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Tag = x.Ilerleme };
                cubuk.SetBounds(Tema.S(14), y, w - Tema.S(28), Tema.S(6));
                var cb = cubuk;
                cubuk.Paint += (s, e) => { int yz = cb.Tag is int n ? n : -1; if (yz < 0) return; using (var br = new SolidBrush(Renk.Mavi)) e.Graphics.FillRectangle(br, 0, 0, cb.Width * Math.Min(100, yz) / 100, cb.Height); };
                p.Controls.Add(cubuk); y += Tema.S(14);
                if (x.Sonuc != "")
                {
                    var ks = "Biten aşamalar: " + x.Sonuc;
                    var sn = Yazi.Etiket(ks, 9.25f, false, Renk.Yazi, false);
                    int sh; using (var g = CreateGraphics()) sh = (int)Math.Ceiling(g.MeasureString(ks, sn.Font, w - Tema.S(28)).Height) + Tema.S(2);
                    sn.SetBounds(Tema.S(14), y - Tema.S(2), w - Tema.S(28), sh); sn.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                    p.Controls.Add(sn); y += sh + Tema.S(4);
                }
                canliKart[x.Id] = (d, a, cubuk);
                CanliYaz(x, (d, a, cubuk));
            }
            else
            {
                d.Text = x.Durum == "t" ? "Tamamlandı" : x.Durum == "y" ? "Yarıda kaldı" : "Sorun var";
                a.Text = x.Bas.ToString("d MMM HH:mm", tr) + (x.Bit > x.Bas ? " · " + IslemKaydi.Sure(x.Bit - x.Bas) + " sürdü" : "");
                var sn = AsamaSatirlari(x.Sonuc, w - Tema.S(28), x.Durum == "t" ? Renk.Yazi : renk);
                sn.Location = new Point(Tema.S(14), y - Tema.S(2));
                p.Controls.Add(sn); y += sn.Height + Tema.S(6);
                // Sonraki adım: tarama hata bulduysa açılışta onarım
                var sonraki = x.Ek == "diskonar" ? ("diskonar", "Açılışta onar") : x.Ek == "dism" ? ("dism", "Windows onarımını başlat") : x.Ek == "sfc" && x.Islem == "dism" ? ("sfc", "Sistem dosyalarını onar") : x.Ek == "tamvirus" ? ("tamvirus", "Tam virüs taraması yap") : (null, null);
                if (sonraki.Item1 != null && !islemler.Any(k => k.Islem == sonraki.Item1 && k.Bas > x.Bas))
                {
                    var c = new Buton(sonraki.Item2, Ik.Anahtar_, ButonTuru.Birincil) { Location = new Point(Tema.S(14), y) };
                    var isl = sonraki.Item1;
                    c.Click += (s, e) => { if (Onayla(isl)) Coz(isl, "", c); };
                    p.Controls.Add(c); y += c.Height + Tema.S(6);
                }
                if (DetayliIslem(x.Islem))
                {
                    // Sonraki adım düğmesi varsa onun yanına, yoksa kendi satırına
                    var once = p.Controls.OfType<Buton>().LastOrDefault();
                    var c = new Buton("Ayrıntılar", Ik.Belge, ButonTuru.Ikincil);
                    if (once != null) c.Location = new Point(once.Right + Tema.S(8), once.Top);
                    else { c.Location = new Point(Tema.S(14), y); y += c.Height + Tema.S(6); }
                    c.Click += (s, e) => { using (var f = new IslemDetayForm(pc, x, baslik)) f.ShowDialog(Sahip); };
                    p.Controls.Add(c);
                }
                if (x.Ek == "geri" && x.Durum == "t")
                {
                    var c = new Buton("Geri al", Ik.Esitle, ButonTuru.Ikincil) { Location = new Point(Tema.S(14), y) };
                    c.Click += (s, e) => { if (MK.Sor(this, "Geri al", IslemKaydi.Adi(x.Islem, x.Ad) + " işlemi geri alınsın mı? Ayar eski haline döner.", "Geri al") == true) Coz("geri", x.Id, c); };
                    p.Controls.Add(c); y += c.Height + Tema.S(6);
                }
                else if (x.Ek == "gerialindi")
                {
                    var g = Yazi.Etiket("Geri alındı", 9f, true, Renk.Yazi3, false); g.SetBounds(Tema.S(14), y, Tema.S(200), Tema.S(20));
                    p.Controls.Add(g); y += Tema.S(24);
                }
            }
            p.Height = y + Tema.S(6);
            p.Paint += (s, e) => { using (var pen = new Pen(Renk.Cizgi)) e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1); };
            var kap = new Panel { Width = w, Height = p.Height + Tema.S(8), BackColor = Renk.Zemin, Anchor = p.Anchor };
            kap.Controls.Add(p); p.Location = Point.Empty;
            return kap;
        }

        /// <summary>"Virüs: temiz / Disk: temiz / ..." sonucunu aşama aşama satırlara böler; her satırın başında durum simgesi olur.</summary>
        Control AsamaSatirlari(string sonuc, int w, Color tekRenk)
        {
            var kap = new Panel { Width = w, BackColor = Renk.Yuzey, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            var parcalar = (sonuc ?? "").Split(new[] { " / ", " | " }, StringSplitOptions.RemoveEmptyEntries).Select(z => z.Trim()).Where(z => z != "").ToList();
            int y = 0;
            if (parcalar.Count <= 1)
            {
                var l = Yazi.Etiket(sonuc ?? "", 9f, false, tekRenk, false);
                int h; using (var g = CreateGraphics()) h = (int)Math.Ceiling(g.MeasureString(sonuc ?? "", l.Font, w).Height) + Tema.S(2);
                l.SetBounds(0, 0, w, h); l.Anchor = kap.Anchor; kap.Controls.Add(l); kap.Height = h; return kap;
            }
            var tr = new CultureInfo("tr-TR");
            int baslikG = Tema.S(130);
            foreach (var parca in parcalar)
            {
                string bas = "", metin = parca;
                int iki = parca.IndexOf(':');
                if (iki > 0 && iki < 28) { bas = parca.Substring(0, iki).Trim(); metin = parca.Substring(iki + 1).Trim(); }
                var k = parca.ToLower(tr);
                string ik; Color rk;
                if (k.Contains("onarılamadı") || k.Contains("başarısız") || k.Contains("yapılamadı") || k.Contains("alınamadı")) { ik = Ik.HataDaire; rk = Renk.Hata; }
                else if (k.Contains("onarıldı") || k.Contains("karantina")) { ik = Ik.TikDaire; rk = Renk.Turuncu; }
                else if (k.Contains("tehdit") || k.Contains("bozuk") || k.Contains("hata")) { ik = Ik.Uyari; rk = Renk.Turuncu; }
                else if (k.Contains("temiz") || k.Contains("sorun bulunmadı") || k.Contains("alındı") || k.Contains("güncellendi") || k.Contains("tamam")) { ik = Ik.TikDaire; rk = Renk.YesilKoyu; }
                else { ik = Ik.Bilgi; rk = Renk.Yazi3; }
                var tf = Tema.Yazi(9f);
                int mx = bas != "" ? baslikG : Tema.S(24), mw = w - mx;
                int h; using (var g = CreateGraphics()) h = Math.Max(Tema.S(22), (int)Math.Ceiling(g.MeasureString(metin, tf, mw).Height) + Tema.S(4));
                var simge = new Panel { BackColor = Renk.Yuzey }; simge.SetBounds(0, y, Tema.S(20), Tema.S(22));
                var ik2 = ik; var rk2 = rk;
                simge.Paint += (s, e) => { Tema.Kaliteli(e.Graphics); Tema.IkonCiz(e.Graphics, ik2, 10f, rk2, new RectangleF(0, 0, simge.Width, simge.Height)); };
                kap.Controls.Add(simge);
                if (bas != "")
                {
                    var bl = Yazi.Etiket(bas, 9f, true, Renk.Yazi, false); bl.SetBounds(Tema.S(24), y + Tema.S(2), baslikG - Tema.S(28), Tema.S(20)); bl.AutoEllipsis = true;
                    kap.Controls.Add(bl);
                }
                var ml = Yazi.Etiket(metin, 9f, false, Renk.Yazi2, false); ml.SetBounds(mx, y + Tema.S(2), mw, h - Tema.S(2)); ml.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                kap.Controls.Add(ml);
                y += h + Tema.S(2);
            }
            kap.Height = y;
            return kap;
        }

        static bool DetayliIslem(string islem) => new[] { "checkup", "sfc", "dism", "defender", "tamvirus", "disk" }.Contains(islem);

        void CanliYaz(IslemKaydi x, (Label durum, Label detay, Panel cubuk) k)
        {
            k.durum.Text = "Sürüyor" + (x.Ilerleme >= 0 ? " · %" + x.Ilerleme : "");
            k.detay.Text = x.Bas.ToString("HH:mm") + "'de başladı · " + IslemKaydi.Sure(DateTime.Now - x.Bas) + " geçti" + (x.Asama != "" ? " · " + x.Asama : "");
            k.cubuk.Tag = x.Ilerleme; k.cubuk.Invalidate();
        }
    }
}
