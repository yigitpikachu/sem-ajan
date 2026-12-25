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
using Sem.Mantik;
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
                case "dism": return "Windows onarımı";
                case "defender": return "Virüs taraması";
                case "wuonar": return "Windows Update onarımı";
                case "aghafif": return "Ağ onarımı (hafif)";
                case "agtam": return "Ağ ayarlarını sıfırlama";
                case "saat": return "Saat eşitleme";
                case "aygit": return "Aygıtları yeniden tarama";
                case "bellek": return "Bellek testi, sonraki açılışta";
                case "sysmain": return "Disk ön yüklemesini kapatma (SysMain)";
                case "acilis": return "Açılıştan çıkar: " + ad;
                case "anlik": return "Şu an ölçümü";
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
        /// <summary>Kanıtın en yeni zamanı (bilinmiyorsa null).</summary>
        public DateTime? SonKanit;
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
        internal static readonly string[] Windows = { "msmpeng", "tiworker", "trustedinstaller", "wuauserv", "searchindexer", "system", "svchost", "compattelrunner", "mrt", "msiexec" };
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
            // 1.9.32: yalnız "Windows 10" ya da takvim tarihi yüzünden kırmızı uyarı yok; güncelleme gerçekten gelmiyorsa Dikkat
            int gecikme = WindowsGuncellik.GecikmeGun(m["son_guncelleme"], DateTime.Today);
            DateTime sonGun; string sonMetin = DateTime.TryParseExact(m["son_guncelleme"], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out sonGun) ? Tarih(sonGun) : "";
            string esu = win10 ? " Windows 10'da güncellemenin sürmesi için ek güvenlik güncellemesi (ESU) kaydı gerekir; kurum kullanımında ücretli lisans ister." : "";
            // Windows 10'da güncellemenin kesilmesi desteğin bitmesindendir: yalnız bilgi (renge ve sayıya girmez).
            // Sarı uyarı, alması gerektiği halde alamayana kalır (desteklenen sürüm, LTSC ya da kurulum hatası kuralı).
            if (win10 && destek.bitis.HasValue)
                Ekle(b, "windows_destek", 0, "Windows 10 kullanılıyor", "Microsoft'un genel desteği 14 Ekim 2025'te bitti." + (sonMetin != "" ? " Son güncelleme " + sonMetin + " tarihinde kurulmuş" + (gecikme > 0 ? " (" + gecikme + " gün önce)" : "") + "." : "") + esu,
                    build < 19045 ? "Bilgisayar yenilenirken Windows 11 tercih edin; şimdilik 22H2 sürümüne yükseltilebilir." : "Şimdilik bir şey yapmak gerekmiyor; bilgisayar yenilenirken Windows 11 tercih edin.");
            else if (gecikme > 0)
                Ekle(b, "windows_destek", 1, "Güvenlik güncellemesi gelmiyor", "En son güncelleme " + sonMetin + " tarihinde kurulmuş (" + gecikme + " gün önce)." + esu, "Ayarlar > Windows Update'ten güncellemeleri denetleyin; hata veriyorsa Windows Update'i onarın.", "wuonar", "Windows Update'i onar");
            else if (destek.bitis.HasValue)
            {
                int kalan = (int)(destek.bitis.Value - DateTime.Today).TotalDays;
                if (kalan < 0)
                    Ekle(b, "windows_destek", 1, "Windows sürümü eski", destek.ad + " (" + m["isletim_edition"] + ") " + Tarih(destek.bitis.Value) + " itibarıyla güvenlik güncellemesi almıyor.", yukselt);
                else if (kalan <= 60)
                    Ekle(b, "windows_destek", 0, "Windows sürümü yakında eskiyecek", destek.ad + " desteği " + Tarih(destek.bitis.Value) + "'de bitiyor (" + kalan + " gün).", yukselt);
            }
            if (win10 && (m["secureboot"] != "" || m["tpm"] != ""))
            {
                bool tpm2 = m["tpm"].StartsWith("2"), sb = m["secureboot"] == "1";
                var cpu = Win11Islemci.Bak(m["islemci"]);
                bool uygun = tpm2 && sb && cpu == Uygunluk.Uygun;
                Ekle(b, "win11_uygunluk", 0, cpu == Uygunluk.UygunDegil ? "Windows 11'e uygun değil" : uygun ? "Windows 11'e uygun görünüyor" : !tpm2 || !sb ? "Windows 11 için eksik var" : "Windows 11 uygunluğu belirsiz",
                    "İşlemci: " + (cpu == Uygunluk.Uygun ? "uygun" : cpu == Uygunluk.UygunDegil ? "desteklenmiyor" : "listeden kontrol edilmeli") + " · TPM: " + (m["tpm"] == "yok" || m["tpm"] == "" ? "yok" : m["tpm"]) + " · Secure Boot: " + (sb ? "açık" : m["secureboot"] == "0" ? "kapalı" : "bilinmiyor") + ".",
                    cpu == Uygunluk.UygunDegil ? "Windows 11 için bilgisayar yenilenmeli." : uygun ? "Windows Update'ten yükseltilebilir." : (!tpm2 ? "BIOS'ta fTPM/PTT açılabilir. " : "") + (!sb ? "BIOS'ta Secure Boot açılabilir. " : "") + (cpu == Uygunluk.Bilinmiyor ? "İşlemciyi Microsoft'un listesinden kontrol edin." : ""));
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
            if (m["wu_v"] == "2")
            {
                var kalanlar = m["wu_liste"].Split(';').Select(x => x.Split('|')).Where(x => x.Length >= 3 && Tam2(x[2]) >= 2).ToList();
                if (kalanlar.Count > 0)
                {
                    var (anlam, coz) = GuncellemeHatalari.Kod(kalanlar[0][1]);
                    Ekle(b, "windows_guncelleme", 1, "Windows güncellemesi kurulamıyor",
                        string.Join(", ", kalanlar.Take(3).Select(x => x[0] + " (" + x[2] + " kez)")) + (kalanlar[0][1] != "" ? ". Hata " + kalanlar[0][1] + (anlam != "" ? ": " + anlam : "") : "") + ".",
                        coz == "temp" ? "Önce diskte yer açılır." : coz == "dism" ? "Önce Windows bileşenleri onarılır." : coz == "aghafif" ? "Önce ağ onarılır." : "Önce Windows Update onarılır.",
                        coz, coz == "temp" ? "Geçici dosyaları temizle" : coz == "dism" ? "Windows'u onar" : coz == "aghafif" ? "Ağı onar" : "Windows Update'i onar");
                    DateTime z;
                    var son = kalanlar.Where(x => x.Length > 3).Select(x => DateTime.TryParseExact(x[3], "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out z) ? z : DateTime.MinValue).DefaultIfEmpty().Max();
                    if (son > DateTime.MinValue) b[b.Count - 1].SonKanit = son;
                }
            }
            else if (Tam(m, "wu_hata") >= 3) // eski sürümlü bilgisayar: yalnız sayı bilinir
                Ekle(b, "windows_guncelleme", 0, "Güncelleme hatası kaydı var", "Son 14 günde " + Tam(m, "wu_hata") + " hata kaydı. Sonradan kurulup kurulmadığı için bu bilgisayardaki Sem güncellenmeli.", "Sem'i güncelleyin.");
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

            var geciken = Parca(m["acilis_geciken"]).Where(x => x.Length >= 3).ToList();
            if (geciken.Count > 0)
                Ekle(b, "acilis_geciken", 0, "Açılışı geciktirenler", string.Join(", ", geciken.Select(x => x[0] + " (" + x[1] + " sn)")) + ". Son 30 günde Windows'un kaydettiği ortalama gecikmeler.",
                    "Gerekmeyen programı Açılış programları sekmesinden çıkarın; sürücüyse güncelleyin.");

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

        static List<GunOzeti> Gunler(Mesaj m) => m["gunluk"].Split(';').Select(GunOzeti.Oku).Where(x => x != null).ToList();

        /// <summary>Son 2 günün ölçümlerinden en olası yavaşlık nedenleri.</summary>
        public static List<YavaslikNedeni> YavaslikNedenleri(Mesaj m, List<PerfOlcum> l, List<Bulgu> b)
        {
            if (l.Count < 12) return new List<YavaslikNedeni>();
            double Oran(Func<PerfOlcum, bool> f) => (double)l.Count(f) / l.Count;
            string EnCok(IEnumerable<string> adlar) => adlar.Where(x => x != "" && !Windows.Contains(x.ToLowerInvariant())).GroupBy(x => x).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault() ?? "";
            var yuk = l.Where(x => x.Cpu >= 50 && x.Hiz >= 0).Select(x => x.Hiz).ToList();
            var bugun = Gunler(m).OrderByDescending(x => x.Gun).FirstOrDefault();
            return Yavaslik.Nedenler(new YavaslikGirdisi
            {
                Olcum = l.Count, CpuOran = Oran(x => x.Cpu >= GunOzeti.CpuEsik), RamOran = Oran(x => x.Ram >= GunOzeti.RamEsik), DiskOran = Oran(x => x.Disk >= GunOzeti.DiskEsik),
                DiskMs = bugun != null && bugun.Olcum >= 6 ? bugun.DiskMs : -1, HizYuzde = yuk.Count >= 5 ? Medyan(yuk) : -1, Sicaklik = l.Max(x => x.Sicaklik),
                Hdd = m["sistem_disk_tur"] == "HDD", DiskAriza = b.Any(x => x.Id == "disk_ariza"), BosYerKritik = b.Any(x => x.Id == "disk_bos" && x.Olasilik == 2),
                RamGb = Ciftle(m, "ram_gb"), CpuProgram = EnCok(l.Where(x => x.UstCpuY >= 25).Select(x => x.UstCpu)), RamProgram = EnCok(l.Where(x => x.Ram >= GunOzeti.RamEsik).Select(x => x.UstRam))
            });
        }

        /// <summary>Yavaşlık sürüyorsa hangi gün başladığı ve o günlerde kurulan programlar; bilinmiyorsa boş.</summary>
        public static string YavaslikBaslangici(Mesaj m)
        {
            var bas = GunOzeti.Baslangic(Gunler(m));
            if (!bas.HasValue) return "";
            var kurulan = m["yeni_kurulan"].Split(';').Select(x => x.Split(new[] { ',' }, 2)).Where(x => x.Length == 2)
                .Where(x => DateTime.TryParseExact(x[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && Math.Abs((d - bas.Value).TotalDays) <= 2).Select(x => x[1]).Take(4).ToList();
            return "Yoğunluk " + Tarih(bas.Value) + " gününden beri sürüyor." + (kurulan.Count > 0 ? " O günlerde kurulanlar: " + string.Join(", ", kurulan) + "." : "");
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

    /// <summary>Son 2 günün çizgi grafiği: işlemci yükü, bellek, işlemci hızı; solda yüzde ölçeği.</summary>
    class PerfGrafik : Control
    {
        public List<PerfOlcum> Veri = new List<PerfOlcum>();
        public PerfGrafik() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); BackColor = Renk.Zemin; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            g.Clear(BackColor);
            var tr = new CultureInfo("tr-TR"); var f = Tema.Yazi(Tema.Pt.Ikincil);
            var seriler = new (string ad, Color renk, float kalin, Func<PerfOlcum, int> d)[] { ("İşlemci hızı", Renk.AlanKenar, 1.4f, x => x.Hiz), ("Bellek", Renk.GrafikMor, 1.8f, x => x.Ram), ("İşlemci yükü", Renk.Mavi, 1.8f, x => x.Cpu) };
            float ox = Tema.S(40);
            var r = new RectangleF(ox, Tema.S(30), Width - ox - Tema.S(4), Height - Tema.S(54));
            foreach (var y in new[] { 0, 50, 100 })
            {
                float yy = r.Bottom - r.Height * y / 100f;
                using (var pen = new Pen(Renk.Cizgi)) g.DrawLine(pen, r.Left, yy, r.Right, yy);
                Tema.YaziCiz(g, "%" + y, f, Renk.Yazi2, new RectangleF(0, yy - Tema.S(9), ox - Tema.S(8), Tema.S(18)), StringAlignment.Far);
            }
            float lx = ox;
            foreach (var s in Enumerable.Reverse(seriler))
            {
                using (var pen = new Pen(s.renk, Tema.S(2.5f))) g.DrawLine(pen, lx, Tema.S(12), lx + Tema.S(12), Tema.S(12));
                Tema.YaziCiz(g, s.ad, f, Renk.Yazi2, new RectangleF(lx + Tema.S(18), Tema.S(2), Tema.S(200), Tema.S(20)));
                lx += Tema.Olc(g, s.ad, f) + Tema.S(38);
            }
            if (Veri.Count < 2) { Tema.YaziCiz(g, "Ölçümler birikiyor, her 5 dakikada bir eklenir.", Tema.Yazi(Tema.Pt.Govde), Renk.Yazi2, r, StringAlignment.Center); return; }
            DateTime t0 = Veri.First().Zaman, t1 = Veri.Last().Zaman; double toplam = Math.Max(1, (t1 - t0).TotalMinutes);
            foreach (var s in seriler)
            {
                var noktalar = new List<PointF>();
                using (var pen = new Pen(s.renk, Tema.S(s.kalin)) { LineJoin = LineJoin.Round })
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
            var alt = new RectangleF(r.Left, r.Bottom + Tema.S(4), r.Width, Tema.S(18));
            Tema.YaziCiz(g, t0.ToString("d MMM HH:mm", tr), f, Renk.Yazi2, alt);
            Tema.YaziCiz(g, t1.ToString("d MMM HH:mm", tr), f, Renk.Yazi2, alt, StringAlignment.Far);
        }
    }

    /// <summary>Teşhisin bir bulgusu: seviye noktası ve başlık, kanıt, ne yapılacağı; varsa çözüm düğmesi ve son sonucu.</summary>
    class BulguSatiri : Panel
    {
        readonly Bulgu b; readonly string not; readonly Color notRenk; readonly Buton dugme;
        int kanitH, oneriH, notH, notY;
        readonly Buton gizle;
        public BulguSatiri(Bulgu b, int genislik, Buton dugme, string not, Color notRenk, Buton gizle = null)
        {
            this.gizle = gizle; if (gizle != null) { gizle.Height = Tema.S(Olcu.ButonKucuk); Controls.Add(gizle); }
            this.b = b; this.dugme = dugme; this.not = not; this.notRenk = notRenk;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Renk.Zemin; Width = genislik; if (dugme != null) { dugme.Height = Tema.S(Olcu.ButonKucuk); Controls.Add(dugme); }
            Olcul();
        }
        int MetinW => Width - Tema.S(28);
        string Oneri => "Ne yapmalı: " + b.Oneri;
        void Olcul()
        {
            using (var g = CreateGraphics())
            {
                int H(string s) => Tema.OlcYukseklik(g, s, Tema.Yazi(Tema.Pt.Govde), MetinW) + Tema.S(3);
                kanitH = H(b.Kanit); oneriH = H(Oneri);
            }
            int y = Tema.S(34) + kanitH + oneriH;
            if (dugme != null) { dugme.Location = new Point(Tema.S(20), y + Tema.S(6)); y += Tema.S(6) + dugme.Height; }
            // Onarım notu uzun olabildiği için düğmenin altına, kendi satırlarına yazılır
            if (dugme != null && not != "") { using (var g = CreateGraphics()) notH = Tema.OlcYukseklik(g, not, Tema.Yazi(Tema.Pt.Ikincil), MetinW) + Tema.S(3); notY = y + Tema.S(4); y += Tema.S(4) + notH; }
            if (gizle != null) { gizle.Location = new Point(Tema.S(12), y + Tema.S(4)); y += Tema.S(4) + gizle.Height; }
            Height = y + Tema.S(12);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g); g.Clear(BackColor);
            float x = Tema.S(20);
            var renk = b.Olasilik >= 2 ? Renk.Hata : b.Olasilik == 1 ? Renk.Turuncu : Renk.Yazi3;
            Tema.Nokta(g, Tema.S(8), Tema.S(20), renk, 8);
            var sev = Bulgu.SeviyeAdi(b.Olasilik) + (b.Donanim ? ", donanım" : "") + (b.Yeni ? ", ilk kez görüldü" : "");
            var fs = b.Olasilik >= 1 ? Tema.YaziKalin(Tema.Pt.Ikincil) : Tema.Yazi(Tema.Pt.Ikincil);
            float sw = Tema.Olc(g, sev, fs) + Tema.S(4);
            Tema.YaziCiz(g, sev, fs, b.Olasilik >= 1 ? Renk.Metin(renk) : Renk.Yazi2, new RectangleF(Width - sw - Tema.S(4), Tema.S(10), sw, Tema.S(20)), StringAlignment.Far);
            Tema.YaziCiz(g, b.Baslik, Tema.YaziKalin(Tema.Pt.Govde), Renk.Yazi, new RectangleF(x, Tema.S(10), Width - x - sw - Tema.S(16), Tema.S(20)));
            var f = Tema.Yazi(Tema.Pt.Govde);
            Tema.YaziCiz(g, b.Kanit, f, Renk.Yazi2, new RectangleF(x, Tema.S(32), MetinW, kanitH), StringAlignment.Near, StringAlignment.Near, false);
            Tema.YaziCiz(g, Oneri, f, Renk.Yazi, new RectangleF(x, Tema.S(32) + kanitH, MetinW, oneriH), StringAlignment.Near, StringAlignment.Near, false);
            if (dugme != null && not != "") Tema.YaziCiz(g, not, Tema.Yazi(Tema.Pt.Ikincil), notRenk, new RectangleF(x, notY, MetinW, notH), StringAlignment.Near, StringAlignment.Near, false);
            Tema.Ayrac(g, x, Width, Height - 1);
        }
    }

    /// <summary>İkon, ad ve tek satır açıklama; sağda düğme (bakım araçları, açılış programları).</summary>
    class AracSatiri : Panel
    {
        readonly string ad, aciklama, ikon; readonly Buton dugme;
        public AracSatiri(string ad, string aciklama, string ikon, int genislik, Buton dugme)
        {
            this.ad = ad; this.aciklama = aciklama; this.ikon = ikon; this.dugme = dugme;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Renk.Zemin; Size = new Size(genislik, Tema.S(aciklama == "" ? 38 : 50));
            dugme.Height = Tema.S(Olcu.ButonKucuk); dugme.AccessibleName = dugme.Text + ": " + ad; Controls.Add(dugme); Yerles();
        }
        void Yerles() => dugme.Location = new Point(Width - dugme.Width - Tema.S(4), (Height - dugme.Height) / 2);
        protected override void OnResize(EventArgs e) { base.OnResize(e); if (dugme != null) Yerles(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g); g.Clear(BackColor);
            Tema.Ikon(g, ikon, new RectangleF(Tema.S(2), 0, Tema.S(20), Height), 16, Renk.Yazi2);
            float x = Tema.S(32), w = dugme.Left - x - Tema.S(12);
            if (aciklama == "") Tema.YaziCiz(g, ad, Tema.Yazi(Tema.Pt.Govde), Renk.Yazi, new RectangleF(x, 0, w, Height));
            else
            {
                Tema.YaziCiz(g, ad, Tema.Yazi(Tema.Pt.Govde), Renk.Yazi, new RectangleF(x, Tema.S(6), w, Tema.S(20)));
                Tema.YaziCiz(g, aciklama, Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(x, Tema.S(25), w, Tema.S(18)));
            }
            Tema.Ayrac(g, x, Width, Height - 1);
        }
    }

    /// <summary>Süren işler: her biri bir satır (ad, aşama, geçen süre, yüzde) ve altında ilerleme çubuğu. Hangi sekme açık olursa olsun görünür.</summary>
    class SurenIsler : Control
    {
        public List<IslemKaydi> Isler = new List<IslemKaydi>(); public bool Ulasilamiyor;
        public SurenIsler() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); BackColor = Renk.Zemin; }
        public int Gerekli => Isler.Count == 0 ? 0 : Tema.S(8) + Isler.Count * Tema.S(52);
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g); g.Clear(BackColor);
            Tema.Doldur(g, new RectangleF(0, 0, Width, Height), Tema.S(Olcu.Yaricap), Ulasilamiyor ? Renk.TuruncuZemin : Renk.VurguZemin);
            var f = Tema.Yazi(Tema.Pt.Ikincil); float y = Tema.S(4), x = Tema.S(12), w = Width - Tema.S(24);
            foreach (var i in Isler)
            {
                var sag = Ulasilamiyor ? "Ulaşılamıyor" : i.Ilerleme >= 0 ? "%" + i.Ilerleme : "Sürüyor";
                Tema.YaziCiz(g, IslemKaydi.Adi(i.Islem, i.Ad), Tema.YaziKalin(Tema.Pt.Govde), Renk.Yazi, new RectangleF(x, y + Tema.S(4), w - Tema.S(110), Tema.S(20)));
                Tema.YaziCiz(g, sag, Tema.YaziKalin(Tema.Pt.Govde), Ulasilamiyor ? Renk.TuruncuKoyu : Renk.Vurgu, new RectangleF(x + w - Tema.S(110), y + Tema.S(4), Tema.S(110), Tema.S(20)), StringAlignment.Far);
                var alt = Ulasilamiyor ? "Bilgisayar kapanmış ya da ağdan kopmuş olabilir. Açılınca iş \"yarıda kaldı\" olarak görünür."
                    : (i.Asama != "" ? i.Asama.Replace(" · ", ": ") + ", " : "") + IslemKaydi.Sure(DateTime.Now - i.Bas) + " geçti" + (i.Sonuc != "" ? ". Biten: " + i.Sonuc : ". Pencereyi kapatabilirsiniz, iş sürer.");
                Tema.YaziCiz(g, alt, f, Renk.Yazi2, new RectangleF(x, y + Tema.S(23), w, Tema.S(17)));
                var c = new RectangleF(x, y + Tema.S(44), w, Tema.S(3));
                Tema.Doldur(g, c, Tema.S(1.5f), Renk.Basili);
                if (!Ulasilamiyor && i.Ilerleme > 0) Tema.Doldur(g, new RectangleF(c.X, c.Y, Math.Max(c.Height, c.Width * Math.Min(100, i.Ilerleme) / 100f), c.Height), Tema.S(1.5f), Renk.Mavi);
                y += Tema.S(52);
            }
        }
    }

    /// <summary>
    /// Bir bilgisayarın teşhisi: üstte sonuç cümlesi ve donanım özeti, varsa süren işler; altta dört sekme (Durum, Yapılan işlemler,
    /// Açılış programları, Bakım araçları). Durum sekmesinde önce bulgular, sonra ölçüm grafiği vardır.
    /// </summary>
    class TeshisForm : ModernForm
    {
        readonly Pc pc; readonly List<Pc> digerleri;
        readonly SatirListesi liste = new SatirListesi();
        readonly PerfGrafik grafik = new PerfGrafik();
        readonly SonucBasligi sonuc = new SonucBasligi();
        readonly SurenIsler surenler = new SurenIsler();
        readonly RaporAlt alt = new RaporAlt { Yan = 0 };
        readonly Hap[] sekmeler;
        readonly BosDurum bos = new BosDurum();
        readonly Buton checkup;
        readonly Action<string, int> kaydet;
        Mesaj sonM; List<PerfOlcum> sonL; List<Bulgu> sonB; string sonIkiz = "";
        List<IslemKaydi> islemler = new List<IslemKaydi>();
        readonly HashSet<string> baslatilan = new HashSet<string>(); // cevap gelene kadar düğmesi edilgin
        readonly Timer canli = new Timer { Interval = 3000 };
        bool soruluyor; int sekme;

        public TeshisForm(Pc pc, List<Pc> digerleri, Action<string, int> kaydet) : base("Teşhis, " + pc.Baslik, 700, 580)
        {
            SabitBoyut = true; this.pc = pc; this.digerleri = digerleri; this.kaydet = kaydet;
            checkup = new Buton("Tam check-up", Ik.Kalp, ButonTuru.Birincil);
            checkup.Click += (s, e) => Baslat("checkup", "");
            sekmeler = new[] { "Durum", "Yapılan işlemler", "Açılış programları", "Bakım araçları" }.Select(t => new Hap(t)).ToArray();
            for (int i = 0; i < sekmeler.Length; i++) { int k = i; sekmeler[i].Click += (s, e) => SekmeAc(k); }
            sekmeler[0].Secili = true;
            bos.Dugme.Click += (s, e) => { Yukleniyor(); Task.Run(Yukle); };
            Icerik.Controls.AddRange(new Control[] { sonuc, checkup, surenler });
            Icerik.Controls.AddRange(sekmeler);
            Icerik.Controls.AddRange(new Control[] { liste.Kutu, alt, bos });
            Icerik.Resize += (s, e) => Diz();
            Yukleniyor(); Diz();
            Shown += (s, e) => { if (!OnizlemeBekle) Task.Run(Yukle); };
            // Süren işlem varken 3 sn'de bir durum sorulur; pencere kapanınca işlem bilgisayarda sürer
            canli.Tick += (s, e) => { if (!Gorunurluk.Gizli(this) && !soruluyor && islemler.Any(x => x.Suruyor)) { soruluyor = true; Task.Run(() => { try { IslemleriAl(); } finally { soruluyor = false; } }); } };
            canli.Start(); FormClosed += (s, e) => canli.Dispose();
        }

        /// <summary>Önizleme: "Bilgiler alınıyor" hâlinde kalır.</summary>
        internal bool OnizlemeBekle;

        void Diz()
        {
            int w = Icerik.ClientSize.Width, h = Icerik.ClientSize.Height, y = 0;
            checkup.Location = new Point(w - checkup.Width, Tema.S(4));
            sonuc.SetBounds(0, 0, checkup.Left - Tema.S(16), Tema.S(44)); y = Tema.S(56);
            int sh = surenler.Gerekli; surenler.Visible = sh > 0; if (sh > 0) { surenler.SetBounds(0, y, w, sh); y += sh + Tema.S(10); }
            int x = 0; foreach (var s in sekmeler) { s.Location = new Point(x, y); x += s.Width + Tema.S(4); }
            y += sekmeler[0].Height + Tema.S(10);
            int ah = Tema.S(32);
            alt.SetBounds(0, h - ah, w, ah);
            liste.Kutu.SetBounds(0, y, w, Math.Max(Tema.S(40), h - ah - y));
            bos.SetBounds(0, 0, w, h);
        }

        void SekmeAc(int i)
        {
            if (sekme == i || sonM == null) return;
            sekme = i; for (int k = 0; k < sekmeler.Length; k++) sekmeler[k].Secili = k == i;
            liste.Govde.AutoScrollPosition = Point.Empty; Doldur(false);
        }
        internal void OnizlemeSekme(int i) => SekmeAc(i);

        void BosGoster(bool goster)
        {
            bos.Visible = goster; if (goster) bos.BringToFront();
            foreach (var c in new Control[] { sonuc, checkup, liste.Kutu, alt }.Concat(sekmeler)) c.Visible = !goster;
            surenler.Visible = !goster && surenler.Isler.Count > 0;
        }
        void Yukleniyor() { bos.Kur(Ik.Kalp, "Bilgiler alınıyor…", "Bilgisayar yeni açıldıysa 40 saniyeyi bulabilir.", "", true); BosGoster(true); }
        void HataGoster(string baslik, string metin, string ikon = Ik.Kopuk)
        {
            // Daha önce okunan bilgiler varsa ekranda kalır; yalnız alt satırda söylenir
            if (sonM != null) { alt.Mesaj(baslik + ". " + metin, true); return; }
            bos.Kur(ikon, baslik, metin, "Yeniden dene", false); BosGoster(true);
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
                if (!pc.Acik) { Ui(() => HataGoster(pc.Baslik + " kapalı", "Teşhis için bilgisayar açık olmalı.", Ik.Guc)); return; }
                var sw = System.Diagnostics.Stopwatch.StartNew();
                // Ajan yavaş bilgileri önbellekten verir; servis yeni başladıysa ilk toplama 40 sn'yi bulabilir
                try { m = Baglanti.Gonder(pc.Ip, new Mesaj("PERF_VERI"), 60000); }
                catch (Exception ex) { Ui(() => HataGoster("Bilgisayara ulaşılamadı", ex.Message == "Bilgisayara ulaşılamadı" ? "Kapalı olabilir ya da ağ bağlantısı kesilmiştir." : ex.Message)); return; }
                sw.Stop();
                if (!m.Tamam) { Ui(() => { bool eski = SaglikTarama.HataMetni(m["aciklama"]) == "Sem güncellenmeli"; HataGoster(eski ? "Bu bilgisayardaki Sem eski" : "Bilgiler okunamadı", eski ? "Güncellemeler sayfasından güncelledikten sonra yeniden deneyin." : m["aciklama"], eski ? Ik.Indir : Ik.Uyari); }); return; }
                SaglikTarama.SaatIsle(pc, m, sw.ElapsedMilliseconds);
                var l = PerfOlcum.Coz(m.Veri);
                var bulgular = SaglikYoksay.Suz(pc.Ad, Teshis.Incele(m, l, sonIkiz, ikizM, ikizL));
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
                    Ui(() => alt.Durum("Aynı işlemcili bilgisayarlarla karşılaştırılıyor…", Renk.Mavi, Renk.Yazi2, ""));
                    var sonuclar = new System.Collections.Concurrent.ConcurrentBag<(Pc p, Mesaj m)>();
                    Parallel.ForEach(adaylar, new ParallelOptions { MaxDegreeOfParallelism = 4 }, p => { try { var c = Baglanti.Gonder(p.Ip, new Mesaj("PERF_VERI") { ["hafif"] = "1" }, 30000); if (c.Tamam && c["islemci"] == m["islemci"] && m["islemci"] != "") sonuclar.Add((p, c)); } catch { } });
                    var en = sonuclar.Select(x => (x.p, x.m, l: PerfOlcum.Coz(x.m.Veri))).OrderByDescending(x => x.l.Count).FirstOrDefault();
                    if (en.p != null)
                    {
                        sonIkiz = en.p.Baslik; ikizM = en.m; ikizL = en.l;
                        var b2 = SaglikYoksay.Suz(pc.Ad, Teshis.Incele(m, l, sonIkiz, ikizM, ikizL));
                        SaglikTarama.Isaretle(pc, b2);
                        var ikiz = sonIkiz;
                        Ui(() => Ciz(m, l, b2, ikiz));
                    }
                    else Ui(() => AltYaz());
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
                if (++ulasilamadi >= 2) Ui(() => { surenler.Ulasilamiyor = true; surenler.Invalidate(); });
                return;
            }
            Ui(() =>
            {
                // Durumu değişen (bitti/yeni başladı) varsa liste yeniden çizilir; yoksa yalnızca ilerleme güncellenir
                bool yapi = il.Count != islemler.Count || il.Any(x => !islemler.Any(y => y.Id == x.Id && y.Durum == x.Durum && y.Sonuc == x.Sonuc));
                // Yeni biten iş varsa (onarım tamamlandı) bilgiler yeniden okunur: bulgular güncel hali gösterir
                bool bitti = il.Any(x => !x.Suruyor && !islemler.Any(y => y.Id == x.Id && !y.Suruyor));
                islemler = il; surenler.Ulasilamiyor = false;
                if (bitti && sonM != null) { alt.Mesaj("İşlem bitti, bilgiler yeniden okunuyor…"); Task.Run(Yukle); }
                if (sonM == null) return;
                if (yapi) Doldur(true); else SurenleriYaz();
            });
        }

        void SurenleriYaz()
        {
            var l = islemler.Where(x => x.Suruyor).Take(3).ToList(); int once = surenler.Isler.Count;
            surenler.Isler = l; if (l.Count != once) Diz(); surenler.Invalidate();
            bool cs = islemler.Any(x => x.Suruyor && x.Islem == "checkup") || baslatilan.Contains("checkup|");
            checkup.Enabled = !cs;
        }

        void AltYaz()
        {
            if (sonL == null) return;
            alt.Durum(sonL.Count + " ölçüm, son 2 gün" + (sonIkiz != "" ? ". Aynı işlemcili " + sonIkiz + " ile karşılaştırıldı" : ""), Color.Empty, Renk.Yazi2, "");
        }

        void Ciz(Mesaj m, List<PerfOlcum> l, List<Bulgu> bulgular, string ikizAd)
        {
            sonM = m; sonL = l; sonB = bulgular; sonIkiz = ikizAd;
            var tr = new CultureInfo("tr-TR");
            DateTime acilis; var ac = Izleme.Zaman(m["acilis"], out acilis) ? (DateTime.Now - acilis).TotalDays < 1 ? "bugün açıldı" : (int)(DateTime.Now - acilis).TotalDays + " gündür açık" : "";
            int sorun = bulgular.Count(b => b.Olasilik == 2), dikkat = bulgular.Count(b => b.Olasilik == 1);
            sonuc.Kur(sorun > 0 ? sorun + " sorun bulundu" + (dikkat > 0 ? ", " + dikkat + " konu dikkat istiyor" : "") : dikkat > 0 ? dikkat + " konu dikkat istiyor" : "Belirgin bir sorun görünmüyor",
                string.Join(", ", new[]
                {
                    m["islemci"], m["ram_detay"] != "" ? "RAM " + m["ram_detay"] : "", m["disk_tur"] + (Teshis.Tam(m, "disk_saat") > 0 ? " (" + Teshis.Tam(m, "disk_saat").ToString("N0", tr) + " saat çalışmış)" : ""), ac,
                    Teshis.Tam(m, "sn_cpu_sicaklik") > 0 ? "işlemci " + m["sn_cpu_sicaklik"] + " °C" : "",
                    m["sn_fanlar"] != "" ? "fan " + string.Join("/", m["sn_fanlar"].Split(';').Where(x => x.Contains(":")).Select(x => x.Split(':')[1])) + " devir" : ""
                }.Where(x => x.Trim() != "")),
                sorun > 0 ? 2 : dikkat > 0 ? 1 : 0);
            grafik.Veri = l; grafik.Invalidate();
            alt.Mesaj(""); AltYaz();
            BosGoster(false); Doldur(true);
        }

        List<string> AcilisListesi => sonM["acilis_liste"].Split(';').Where(x => x.Trim() != "").Select(x => x.Trim()).ToList();

        /// <summary>Açık sekmeyi yeniden kurar; yeri koru: kaydırma yeri değişmez.</summary>
        void Doldur(bool yeriKoru)
        {
            int kaydir = yeriKoru ? -liste.Govde.AutoScrollPosition.Y : 0;
            var gecmis = islemler.Where(x => !x.Suruyor && (DateTime.Now - x.Bas).TotalDays < 7).Take(12).ToList();
            var acilis = AcilisListesi;
            sekmeler[0].Sayi = sonB.Count(b => b.Olasilik >= 1) is var n && n > 0 ? n.ToString() : "";
            sekmeler[1].Sayi = gecmis.Count > 0 ? gecmis.Count.ToString() : ""; sekmeler[2].Sayi = acilis.Count > 0 ? acilis.Count.ToString() : "";
            foreach (var s in sekmeler) { s.Boyutla(); s.Invalidate(); }
            SurenleriYaz(); Diz();
            if (grafik.Parent != null) grafik.Parent.Controls.Remove(grafik); // liste temizlenirken grafik yok edilmesin
            liste.Temizle();
            if (sekme == 0) DurumSekmesi();
            else if (sekme == 1) GecmisSekmesi(gecmis);
            else if (sekme == 2) AcilisSekmesi(acilis);
            else BakimSekmesi();
            liste.Bosluk(8); liste.Bitir();
            if (kaydir > 0) liste.Govde.AutoScrollPosition = new Point(0, kaydir);
        }

        void DurumSekmesi()
        {
            if (sonL.Count < 6) liste.EklePx(new UyariYazisi("Kayıt yeni başladı (" + sonL.Count + " ölçüm). Kesin sonuç için bilgisayar birkaç saat açık kalsın, özellikle kasmaya başladıktan sonra tekrar bakın.", liste.Genislik));
            var nedenler = Teshis.YavaslikNedenleri(sonM, sonL, sonB);
            if (nedenler.Count > 0)
            {
                liste.Baslik("Yavaşlığın olası nedeni");
                foreach (var n in nedenler) liste.EklePx(new UyariYazisi(n.Guven + ": " + n.Baslik + (n.Donanim ? " (donanım)" : "") + ". " + n.Kanit + " " + n.Oneri, liste.Genislik, false));
                var baslangic = Teshis.YavaslikBaslangici(sonM);
                if (baslangic != "") liste.EklePx(new UyariYazisi(baslangic, liste.Genislik, false));
            }
            liste.EklePx(new AracSatiri("Şu an ölç", "Takılma anında basın: 1 dakika izlenir, en olası neden yazılır.", Ik.Aktivite, liste.Genislik, Dugme("anlik", "", "Başlat", ButonTuru.Ikincil)));
            var asil = sonB.Where(x => x.Olasilik >= 1).ToList(); var bilgi = sonB.Where(x => x.Olasilik < 1).ToList();
            foreach (var b in asil) liste.EklePx(Kart(b, b == asil[0]));
            liste.Baslik("Son 2 gün");
            grafik.Size = new Size(liste.Genislik, Tema.S(178)); liste.EklePx(grafik);
            if (bilgi.Count > 0) { liste.Baslik("Bilgi ve bakım önerileri"); foreach (var b in bilgi) liste.EklePx(Kart(b, false)); }
            var gizli = SaglikYoksay.Liste(pc.Ad);
            if (gizli.Count > 0)
            {
                liste.Baslik("Gizlediğiniz uyarılar");
                foreach (var (id, baslik) in gizli)
                {
                    var geri = new Buton("Geri aç", "", ButonTuru.Ikincil); var k = id;
                    geri.Click += (s, e) => { SaglikYoksay.Kaldir(pc.Ad, k); Task.Run(Yukle); };
                    liste.EklePx(new AracSatiri(baslik, "", Ik.Uyari, liste.Genislik, geri));
                }
            }
        }

        void GecmisSekmesi(List<IslemKaydi> l)
        {
            if (l.Count == 0) { liste.EklePx(new BosDurum { Size = new Size(liste.Genislik, Tema.S(240)) }.Kur(Ik.Gecmis, "Son 7 günde işlem yapılmadı", "Başlattığınız onarım ve taramaların sonucu burada görünür.", "", false)); return; }
            foreach (var x in l) liste.EklePx(IslemSatiri(x));
        }

        void AcilisSekmesi(List<string> l)
        {
            if (l.Count == 0) { liste.EklePx(new BosDurum { Size = new Size(liste.Genislik, Tema.S(240)) }.Kur(Ik.Pencere, "Açılışta başlayan program yok", "Windows açılınca kendiliğinden başlayan programlar burada görünür.", "", false)); return; }
            liste.EklePx(new UyariYazisi("Bunlar Windows açılınca kendiliğinden başlar. Çıkarılan program silinmez, istenince yine açılır; Yapılan işlemler'den geri alınabilir.", liste.Genislik, false));
            foreach (var ad in l)
            {
                bool cikti = islemler.Any(k => k.Islem == "acilis" && k.Ad == ad && k.Durum == "t" && k.Ek != "gerialindi");
                var c = Dugme("acilis", ad, cikti ? "Çıkarıldı" : "Açılıştan çıkar", ButonTuru.Ikincil); if (cikti) c.Enabled = false;
                liste.EklePx(new AracSatiri(ad, "", Ik.Pencere, liste.Genislik, c));
            }
        }

        static readonly (string grup, string islem, string ad, string aciklama, string ikon)[] araclar =
        {
            ("Genel", "anlik", "Şu an ölç", "1 dakika boyunca işlemci, bellek ve disk izlenir, en olası yavaşlık nedeni yazılır. Bir şey değiştirmez.", Ik.Aktivite),
            ("Genel", "checkup", "Tam check-up", "Virüs, disk ve sistem dosyaları sırayla denetlenir. 1 saati bulabilir.", Ik.Kalp),
            ("Genel", "temp", "Geçici dosyaları temizle", "2 günden eski geçici dosyalar silinir.", Ik.Sil),
            ("Genel", "saat", "Saati eşitle", "Bilgisayarın saati internetten düzeltilir.", Ik.Saat),
            ("Virüs", "defender", "Virüs taraması", "Virüs tanımları güncellenir, sık bulaşan yerler taranır. Birkaç dakika.", Ik.Kalkan),
            ("Virüs", "tamvirus", "Tam virüs taraması", "Bütün diskler taranır. 1-3 saat.", Ik.Kalkan),
            ("Disk ve Windows", "disk", "Diski tara", "Diskte hata var mı bakılır, bir şey değiştirilmez.", Ik.Ara),
            ("Disk ve Windows", "sfc", "Sistem dosyalarını onar", "Bozuk Windows dosyaları özgün kopyasıyla değiştirilir. 10-20 dakika.", Ik.Anahtar_),
            ("Disk ve Windows", "dism", "Windows'u onar", "Windows bileşenleri internetten onarılır. 10-30 dakika.", Ik.Anahtar_),
            ("Disk ve Windows", "wuonar", "Windows Update'i onar", "Güncelleme inmiyor ya da kurulmuyorsa önbelleği yenilenir.", Ik.Yenile),
            ("Ağ ve donanım", "aghafif", "Ağı onar", "Adres önbelleği temizlenir, IP yenilenir. Bağlantı birkaç saniye kopar.", Ik.Wifi),
            ("Ağ ve donanım", "agtam", "Ağ ayarlarını sıfırla", "Ağı onarmak yetmezse. Yeniden başlatınca geçerli olur.", Ik.Kopuk),
            ("Ağ ve donanım", "aygit", "Aygıtları yeniden tara", "Yeni takılan ya da görünmeyen aygıtlar aranır.", Ik.Masaustu),
            ("Ağ ve donanım", "bellek", "Bellek testi", "Sonraki açılışta 15-20 dakika bellek denenir, o sırada kullanılamaz.", Ik.Aktivite),
        };

        void BakimSekmesi()
        {
            string grup = "";
            foreach (var a in araclar)
            {
                if (a.grup != grup) { grup = a.grup; liste.Baslik(grup); }
                liste.EklePx(new AracSatiri(a.ad, a.aciklama, a.ikon, liste.Genislik, Dugme(a.islem, "", "Başlat", ButonTuru.Ikincil)));
            }
            liste.Bosluk(8);
            liste.EklePx(new UyariYazisi("Hiçbiri kendiliğinden çalışmaz ve kişisel dosyalara dokunmaz. Sistem dosyalarına dokunanlardan önce geri yükleme noktası alınır.", liste.Genislik, false));
        }

        /// <summary>İşi başlatan düğme: iş sürüyorsa "Sürüyor", başlatma cevabı bekleniyorsa "Başlatılıyor…" yazar ve edilgindir.</summary>
        Buton Dugme(string islem, string ad, string yazi, ButonTuru tur)
        {
            bool sur = islemler.Any(x => x.Suruyor && x.Islem == islem && (ad == "" || x.Ad == ad)), bekle = baslatilan.Contains(islem + "|" + ad);
            var c = new Buton(sur ? "Sürüyor" : bekle ? "Başlatılıyor…" : yazi, "", tur) { Enabled = !sur && !bekle };
            c.Click += (s, e) => Baslat(islem, ad);
            return c;
        }

        /// <summary>O anki durumdan okunan uyarılar: taze taramada duruyorsa sorun gerçekten sürüyor.</summary>
        static readonly HashSet<string> AnlikDurum = new HashSet<string> { "disk_bos", "aygit", "antivirus_imza", "dns", "ag_kayip", "yazici" };

        Control Kart(Bulgu b, bool ana)
        {
            Buton gizle = null;
            if (SaglikYoksay.Gizlenebilir(b))
            {
                gizle = new Buton("Bu uyarıyı gösterme", "", ButonTuru.Sade);
                gizle.Click += (s, e) => { SaglikYoksay.Ekle(pc.Ad, b.Id, b.Baslik, b.Olasilik); sonB = sonB.Where(x => x.Id != b.Id).ToList(); Doldur(true); };
            }
            if (b.Coz == "") return new BulguSatiri(b, liste.Genislik, null, "", Renk.Yazi2, gizle);
            var son = islemler.FirstOrDefault(x => x.Islem == b.Coz && !x.Suruyor && (b.Coz != "program" || x.Ad == b.CozAd));
            var c = Dugme(b.Coz, b.CozAd, son != null ? "Yeniden: " + b.CozMetin : b.CozMetin, ana && son == null ? ButonTuru.Birincil : ButonTuru.Ikincil);
            // Onarım bitti ama uyarı duruyor: sıradaki adım söylenir
            string not = son == null ? "" : "Son: " + SaglikForm.Zaman(son.Bit) + ", " + son.Sonuc;
            // Geçmiş kayda dayanan uyarı onarım biter bitmez silinmez: yalnız yeni kanıt varsa sıradaki adıma geçilir
            if (son != null && son.Durum == "t" && (DateTime.Now - son.Bit).TotalDays < 7)
                not = "Denendi (" + SaglikForm.Zaman(son.Bit) + "), " + (AnlikDurum.Contains(b.Id) || b.SonKanit > son.Bit ? "uyarı hâlâ görünüyor. " + OnarimSirasi.Sonraki(b.Coz).metin : "sonuç bekleniyor.");
            return new BulguSatiri(b, liste.Genislik, c, not, son != null && son.Durum != "t" ? Renk.HataKoyu : Renk.Yazi2, gizle);
        }

        void Baslat(string islem, string ad)
        {
            if (!Onayla(islem, ad)) return;
            Coz(islem, ad);
        }

        void Coz(string islem, string ad)
        {
            var anahtar = islem + "|" + ad; if (!baslatilan.Add(anahtar)) return;
            var ne = islem == "geri" ? "Geri alma" : IslemKaydi.Adi(islem, ad);
            alt.Mesaj(ne + " başlatılıyor…"); Doldur(true);
            Task.Run(() =>
            {
                string hata = null;
                try { var r = Baglanti.Gonder(pc.Ip, new Mesaj("PERF_COZ") { ["islem"] = islem, ["ad"] = ad }, 120000); if (r["id"] == "" && !r.Tamam) hata = SaglikTarama.HataMetni(r["aciklama"]); }
                catch (Exception ex) { hata = ex.Message; }
                // Sonuç "Yapılan işlemler"de görünür; bittiğinde Etkinlik'e de düşer
                if (hata == null) IslemleriAl();
                Ui(() => { baslatilan.Remove(anahtar); if (hata != null) alt.Mesaj(ne + " başlatılamadı: " + hata, true); else if (alt.Yazan.EndsWith("başlatılıyor…")) alt.Mesaj(ne + " başladı."); Doldur(true); });
            });
        }

        // Uzun süren, yeniden başlatma gerektiren ya da açık işi kapatabilen işlerde önce onay istenir
        internal static readonly Dictionary<string, string> Onayli = new Dictionary<string, string>
        {
            ["checkup"] = "Virüs taraması, disk taraması ve sistem dosyası denetimi sırayla yapılır. Klasik diskte 1 saati bulabilir; bu sırada bilgisayar kullanılabilir ama yavaşlar. Önce geri yükleme noktası alınır.",
            ["dism"] = "Windows bileşenleri internetten onarılır; 10-30 dakika sürer. Önce geri yükleme noktası alınır.",
            ["sfc"] = "Sistem dosyaları denetlenip bozuklar Windows'un orijinal kopyasıyla değiştirilir; 10-20 dakika sürer. Önce geri yükleme noktası alınır.",
            ["wuonar"] = "Güncelleme servisleri durdurulup önbellek yenilenir; o sırada iniyorsa güncelleme baştan iner. Önce geri yükleme noktası alınır.",
            ["agtam"] = "Ağ ayarları fabrika haline döner; bilgisayar yeniden başlatılana kadar geçerli olmaz. Elle girilmiş IP varsa yapılmaz. Önce geri yükleme noktası alınır.",
            ["bellek"] = "Bilgisayar bir sonraki yeniden başlatmada 15-20 dakika bellek testi yapar; o sırada kullanılamaz. Şimdi yeniden başlatılmaz. Geri alınabilir.",
            ["tamvirus"] = "Bütün diskler taranır; 1-3 saat sürebilir ve bu sırada bilgisayar biraz yavaşlar. Bulunan tehditler Windows Defender tarafından karantinaya alınır, başka dosyaya dokunulmaz.",
            ["aghafif"] = "Adres önbelleği temizlenir ve IP yenilenir; bağlantı birkaç saniye kopabilir.",
            ["sicaklik"] = "Açık kaynaklı LibreHardwareMonitor'un imzalı sürücüsü (PawnIO) kurulur; işlemci sıcaklığı ve fan devri ölçülmeye başlar. Geri al ile kaldırılabilir.",
            ["program"] = "{0} o bilgisayarda hemen kapatılır; içinde kaydedilmemiş iş varsa kaybolur. Windows açılışında da kendiliğinden başlamaz.",
            ["diskonar"] = "Bilgisayar yeniden başlayınca disk onarılır; birkaç dakika onarım ekranı görünür ve o sırada kullanılamaz. Şimdi yeniden başlatılmaz.",
            ["yazici"] = "Yazdırma kuyruğundaki takılı işler silinir ve yazdırma hizmeti yeniden başlatılır. Basılmayı bekleyen belgeler de silinir.",
        };

        /// <summary>İşin ne yapacağını anlatan onay metni (Sağlık sayfası ve Teşhis aynı metni kullanır).</summary>
        internal static string OnayMetni(string islem, string ad)
        {
            if (Onayli.TryGetValue(islem, out var m)) return m.Replace("{0}", ad == "" ? "Program" : ad);
            var a = araclar.FirstOrDefault(x => x.islem == islem);
            return a.aciklama ?? "İşlem seçilen bilgisayarda başlatılır.";
        }

        bool Onayla(string islem, string ad) => !Onayli.ContainsKey(islem) || MK.Sor(this, IslemKaydi.Adi(islem, ad), OnayMetni(islem, ad), "Başlat") == true;

        /// <summary>Biten bir iş: ad ve sonuç sözcüğü, zaman ve süre, aşama sonuçları; varsa ayrıntı, geri alma ve sonraki adım düğmeleri.</summary>
        Control IslemSatiri(IslemKaydi x)
        {
            int w = liste.Genislik, sol = Tema.S(20);
            var renk = x.Durum == "t" ? Renk.Yesil : x.Durum == "y" ? Renk.Turuncu : Renk.Hata;
            var asil = x.Islem == "geri" ? islemler.FirstOrDefault(k => k.Id == x.Ad) : null;
            var baslik = x.Islem == "geri" ? "Geri alındı: " + (asil != null ? IslemKaydi.Adi(asil.Islem, asil.Ad) : "eski işlem") : IslemKaydi.Adi(x.Islem, x.Ad);
            var durum = x.Durum == "t" ? (x.Ek == "gerialindi" ? "Geri alındı" : "Tamamlandı") : x.Durum == "y" ? "Yarıda kaldı" : "Olmadı";
            var zaman = SaglikForm.Zaman(x.Bas) + (x.Bit > x.Bas ? ", " + IslemKaydi.Sure(x.Bit - x.Bas) + " sürdü" : "");
            var p = new CizPaneli { Width = w, BackColor = Renk.Zemin };
            int y = Tema.S(34);
            var asama = AsamaSatirlari(x.Sonuc, w - sol - Tema.S(8));
            asama.Location = new Point(sol, y); p.Controls.Add(asama); y += asama.Height;
            var dugmeler = new List<Buton>();
            // Sonraki adım: tarama hata bulduysa açılışta onarım
            var (sIslem, sMetin) = x.Ek == "diskonar" ? ("diskonar", "Açılışta onar") : x.Ek == "dism" ? ("dism", "Windows'u onar") : x.Ek == "sfc" && x.Islem == "dism" ? ("sfc", "Sistem dosyalarını onar") : x.Ek == "tamvirus" ? ("tamvirus", "Tam virüs taraması yap") : (null, null);
            if (sIslem != null && !islemler.Any(k => k.Islem == sIslem && k.Bas > x.Bas)) dugmeler.Add(Dugme(sIslem, "", sMetin, ButonTuru.Birincil));
            if (DetayliIslem(x.Islem)) { var c = new Buton("Ayrıntılar", "", ButonTuru.Ikincil); c.Click += (s, e) => { using (var f = new IslemDetayForm(pc, x, baslik)) f.ShowDialog(Sahip); }; dugmeler.Add(c); }
            if (x.Ek == "geri" && x.Durum == "t")
            {
                bool bekle = baslatilan.Contains("geri|" + x.Id); var c = new Buton(bekle ? "Geri alınıyor…" : "Geri al", Ik.Geri, ButonTuru.Ikincil) { Enabled = !bekle };
                c.Click += (s, e) => { if (MK.Sor(this, "Geri al", IslemKaydi.Adi(x.Islem, x.Ad) + " işlemi geri alınsın mı? Ayar eski haline döner.", "Geri al") == true) Coz("geri", x.Id); };
                dugmeler.Add(c);
            }
            if (dugmeler.Count > 0)
            {
                y += Tema.S(6); int bx = sol;
                foreach (var c in dugmeler) { c.Height = Tema.S(Olcu.ButonKucuk); c.Location = new Point(bx, y); p.Controls.Add(c); bx += c.Width + Tema.S(8); }
                y += Tema.S(Olcu.ButonKucuk);
            }
            p.Height = y + Tema.S(12);
            p.Ciz = g =>
            {
                Tema.Nokta(g, Tema.S(8), Tema.S(20), renk, 8);
                var fk = Tema.YaziKalin(Tema.Pt.Govde); var f = Tema.Yazi(Tema.Pt.Ikincil);
                var sag = durum + ", " + zaman; float sw = Math.Min(p.Width * .6f, Tema.Olc(g, sag, f) + Tema.S(4));
                Tema.YaziCiz(g, sag, f, x.Durum == "t" ? Renk.Yazi2 : Renk.Metin(renk), new RectangleF(p.Width - sw - Tema.S(4), Tema.S(10), sw, Tema.S(20)), StringAlignment.Far);
                Tema.YaziCiz(g, baslik, fk, Renk.Yazi, new RectangleF(sol, Tema.S(10), p.Width - sol - sw - Tema.S(16), Tema.S(20)));
                Tema.Ayrac(g, sol, p.Width, p.Height - 1);
            };
            return p;
        }

        /// <summary>Aşama sonucunun türü: 0 bilgi, 1 iyi, 2 bulundu ve giderildi, 3 sorun duruyor, 4 yapılamadı. "Tehdit bulunmadı" gibi olumlu cümleler önce ayrılır.</summary>
        internal static int AsamaTuru(string metin)
        {
            var k = (metin ?? "").ToLower(new CultureInfo("tr-TR"));
            bool V(params string[] l) => l.Any(k.Contains);
            if (V("onarılamad", "onaramad", "başarısız", "yapılamadı", "alınamadı", "tamamlanamadı", "temizlenemedi", "düzeltilemedi")) return 4;
            if (V("karantina") || V("bozuk") && V("onarıldı") || V("tehdit") && V("temizlendi", "silindi")) return 2;
            if (V("bulunmadı", "bulunamadı", "bozuk dosya yok", "hata yok", "sorun yok", "sağlam") || V("temiz") && !V("tehdit bulundu", "temizlenmedi")) return 1;
            if (V("tehdit", "bozuk", "hata", "sorun")) return 3;
            return V("alındı", "güncellendi", "tamam", "onarıldı", "eşitlendi", "yenilendi") ? 1 : 0;
        }

        /// <summary>"Virüs: temiz / Disk: temiz / ..." sonucunu aşama aşama satırlara böler; her satırın başında durum simgesi olur.</summary>
        static Control AsamaSatirlari(string sonuc, int w)
        {
            var parcalar = (sonuc ?? "").Split(new[] { " / ", " | " }, StringSplitOptions.RemoveEmptyEntries).Select(z => z.Trim()).Where(z => z != "").ToList();
            var kap = new CizPaneli { Width = w, BackColor = Renk.Zemin };
            var satirlar = new List<(string bas, string metin, int tur, int y, int h)>(); int y = 0; bool tek = parcalar.Count <= 1;
            var f = Tema.Yazi(Tema.Pt.Govde); int bw = Tema.S(120), ik = tek ? 0 : Tema.S(24);
            using (var g = kap.CreateGraphics())
                foreach (var parca in parcalar)
                {
                    string bas = "", metin = parca; int iki = parca.IndexOf(':');
                    if (!tek && iki > 0 && iki < 28) { bas = parca.Substring(0, iki).Trim(); metin = parca.Substring(iki + 1).Trim(); }
                    int mw = w - ik - (bas != "" ? bw : 0);
                    int h = Math.Max(Tema.S(20), Tema.OlcYukseklik(g, metin, f, mw) + Tema.S(3));
                    satirlar.Add((bas, metin, AsamaTuru(parca), y, h)); y += h + (tek ? 0 : Tema.S(2));
                }
            kap.Height = y;
            kap.Ciz = g =>
            {
                foreach (var s in satirlar)
                {
                    var (ikon, renk) = s.tur == 4 ? (Ik.HataDaire, Renk.HataKoyu) : s.tur == 3 ? (Ik.Uyari, Renk.TuruncuKoyu) : s.tur == 2 ? (Ik.TikDaire, Renk.TuruncuKoyu) : s.tur == 1 ? (Ik.TikDaire, Renk.YesilKoyu) : (Ik.Bilgi, Renk.Yazi2);
                    if (!tek) Tema.Ikon(g, ikon, new RectangleF(0, s.y, Tema.S(16), Tema.S(20)), 15, renk);
                    if (s.bas != "") Tema.YaziCiz(g, s.bas, f, Renk.Yazi, new RectangleF(ik, s.y, bw - Tema.S(8), Tema.S(20)));
                    float mx = ik + (s.bas != "" ? bw : 0);
                    Tema.YaziCiz(g, s.metin, f, s.tur >= 3 ? renk : Renk.Yazi2, new RectangleF(mx, s.y + Tema.S(1), kap.Width - mx, s.h), StringAlignment.Near, StringAlignment.Near, false);
                }
            };
            return kap;
        }

        static bool DetayliIslem(string islem) => new[] { "checkup", "sfc", "dism", "defender", "tamvirus", "disk" }.Contains(islem);
    }

    /// <summary>Kendi çizimini dışarıdan alan çift tamponlu panel.</summary>
    class CizPaneli : Panel
    {
        public Action<Graphics> Ciz;
        public CizPaneli() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); }
        protected override void OnPaint(PaintEventArgs e) { Tema.Kaliteli(e.Graphics); e.Graphics.Clear(BackColor); Ciz?.Invoke(e.Graphics); }
    }

    /// <summary>Pencerenin üstündeki sonuç: durum simgesi, tek cümle ve altında gri özet (sığmazsa üzerine gelince tamamı).</summary>
    class SonucBasligi : CizPaneli
    {
        string baslik = "", ozet = ""; int tur; readonly ToolTip ipucu = new ToolTip { ShowAlways = true, InitialDelay = 300, AutoPopDelay = 30000 };
        public SonucBasligi()
        {
            BackColor = Renk.Zemin; AccessibleRole = AccessibleRole.StaticText;
            Ciz = g =>
            {
                if (baslik == "") return;
                var (ikon, renk) = tur == 2 ? (Ik.HataDaire, Renk.HataKoyu) : tur == 1 ? (Ik.Uyari, Renk.TuruncuKoyu) : tur == 0 ? (Ik.TikDaire, Renk.YesilKoyu) : (Ik.Bilgi, Renk.Yazi2);
                Tema.Ikon(g, ikon, new RectangleF(0, 0, Tema.S(22), Tema.S(24)), 20, renk);
                Tema.YaziCiz(g, baslik, Tema.YaziKalin(Tema.Pt.Baslik), Renk.Yazi, new RectangleF(Tema.S(30), 0, Width - Tema.S(30), Tema.S(24)));
                Tema.YaziCiz(g, ozet, Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(Tema.S(30), Tema.S(24), Width - Tema.S(30), Tema.S(18)));
            };
        }
        /// <summary>tur: 0 iyi, 1 dikkat, 2 sorun, 3 bilgi.</summary>
        public void Kur(string baslik, string ozet, int tur) { this.baslik = baslik; this.ozet = ozet; this.tur = tur; AccessibleName = baslik + ". " + ozet; ipucu.SetToolTip(this, ozet); Invalidate(); }
        protected override void Dispose(bool d) { if (d) ipucu.Dispose(); base.Dispose(d); }
    }

    /// <summary>Listenin içinde tam genişlikte açıklama; dikkat isteyen açıklama turuncu zeminlidir.</summary>
    class UyariYazisi : CizPaneli
    {
        public UyariYazisi(string metin, int genislik, bool uyari = true)
        {
            Width = genislik; BackColor = Renk.Zemin; int ic = uyari ? Tema.S(12) : 0, mh;
            var f = Tema.Yazi(uyari ? Tema.Pt.Govde : Tema.Pt.Ikincil); AccessibleName = metin;
            using (var g = CreateGraphics()) mh = Tema.OlcYukseklik(g, metin, f, genislik - ic * 2) + Tema.S(4);
            Height = mh + (uyari ? Tema.S(28) : Tema.S(10));
            Ciz = g =>
            {
                if (uyari) Tema.Doldur(g, new RectangleF(0, Tema.S(4), Width, mh + Tema.S(16)), Tema.S(Olcu.Yaricap), Renk.TuruncuZemin);
                Tema.YaziCiz(g, metin, f, uyari ? Renk.Yazi : Renk.Yazi2, new RectangleF(ic, uyari ? Tema.S(12) : Tema.S(2), Width - ic * 2, mh), StringAlignment.Near, StringAlignment.Near, false);
            };
        }
    }

    /// <summary>Boş, yükleniyor ya da hata durumu: ortada simge, başlık, açıklama ve istenirse düğme; yüklenirken ince belirsiz çubuk.</summary>
    class BosDurum : CizPaneli
    {
        string ikon = "", baslik = "", metin = ""; readonly InceCubuk cubuk = new InceCubuk { Oran = -1 };
        public readonly Buton Dugme = new Buton("Yeniden dene", Ik.Yenile, ButonTuru.Ikincil);
        public BosDurum()
        {
            BackColor = Renk.Zemin; Controls.Add(cubuk); Controls.Add(Dugme);
            Ciz = g =>
            {
                float y = Ust;
                // Tema.BosCiz ile aynı görünüm: gri karo içinde simge
                var karo = new RectangleF((Width - Tema.S(44)) / 2f, y - Tema.S(12), Tema.S(44), Tema.S(44));
                Tema.Doldur(g, karo, Tema.S(Olcu.KartYaricap), Renk.Alan); Tema.Ikon(g, ikon, karo, 20, Renk.Yazi3);
                Tema.YaziCiz(g, baslik, Tema.YaziKalin(Tema.Pt.Govde), Renk.Yazi, new RectangleF(Tema.S(16), y + Tema.S(40), Width - Tema.S(32), Tema.S(24)), StringAlignment.Center);
                float mw = Math.Min(Width - Tema.S(32), Tema.S(460));
                Tema.YaziCiz(g, metin, Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF((Width - mw) / 2, y + Tema.S(66), mw, Tema.S(40)), StringAlignment.Center, StringAlignment.Near, false);
            };
        }
        float Ust => Math.Max(Tema.S(20), (Height - Tema.S(150)) / 2f);
        public BosDurum Kur(string ikon, string baslik, string metin, string dugme, bool yukleniyor)
        {
            this.ikon = ikon; this.baslik = baslik; this.metin = metin; AccessibleName = baslik + ". " + metin;
            Dugme.Visible = dugme != ""; if (dugme != "") { Dugme.Text = dugme; Dugme.BoyutAyarla(); }
            cubuk.Visible = yukleniyor; Yerles(); Invalidate(); return this;
        }
        void Yerles()
        {
            int y = (int)Ust + Tema.S(112);
            Dugme.Location = new Point((Width - Dugme.Width) / 2, y); cubuk.SetBounds((Width - Tema.S(160)) / 2, y, Tema.S(160), Tema.S(3));
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); Yerles(); }
    }
}
