// Sağlık kurallarının arayüzsüz, testli kısmı (1.9.32).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Sem.Mantik
{
    /// <summary>Güvenlik güncellemesi: tarihe göre değil, güncellemenin gerçekten gelip gelmediğine göre uyarılır.</summary>
    public static class WindowsGuncellik
    {
        public const int EskiGun = 60;
        /// <returns>Son başarılı güncelleme çok eskiyse gün sayısı; güncelse ya da tarih bilinmiyorsa -1.</returns>
        public static int GecikmeGun(string sonGuncelleme, DateTime bugun)
        {
            DateTime d;
            if (!DateTime.TryParseExact(sonGuncelleme ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return -1;
            int gun = (int)(bugun.Date - d).TotalDays;
            return gun > EskiGun ? gun : -1;
        }
    }

    public class GuncellemeOlayi
    {
        public DateTime Zaman; public bool Basarili; public string Baslik = "", Kimlik = "", Kod = "";
    }

    public class KurulamayanGuncelleme { public string Ad = "", Kod = ""; public int Adet; public DateTime Son; }

    public static class GuncellemeHatalari
    {
        static readonly Regex Kb = new Regex(@"KB\d{6,8}", RegexOptions.IgnoreCase);
        /// <summary>Aynı güncellemenin sürümleri (ör. Defender tanımları, KB2267602) tek sayılır.</summary>
        static string Anahtar(GuncellemeOlayi o)
        {
            var m = Kb.Match(o.Baslik ?? "");
            return m.Success ? m.Value.ToUpperInvariant() : o.Kimlik != "" ? o.Kimlik : o.Baslik;
        }
        static readonly Regex Magaza = new Regex(@"^[0-9A-Z]{12}-");
        static readonly Regex AyBasli = new Regex(@"^\s*20\d\d-\d\d\b");
        static readonly Regex Derleme = new Regex(@"\(KB\d{6,8}\)\s*\(\d{5}\.\d+\)", RegexOptions.IgnoreCase);
        /// <summary>Aylık toplu güncellemenin türü ("win" / "net", önizlemede "-on" ekli); toplu değilse "". Ekim 2025'ten beri
        /// başlıklarda "Cumulative Update" yazmıyor: ay + .NET ya da (KB) (derleme) yapısından tanınır.</summary>
        static string Toplu(string baslik)
        {
            var b = baslik ?? "";
            bool Var(string x) => b.IndexOf(x, StringComparison.OrdinalIgnoreCase) >= 0;
            if (Var("Security Intelligence") || Var("Güvenlik Zekası") || !Kb.IsMatch(b)) return ""; // Defender tanımları
            bool eski = Var("Cumulative Update") || Var("Toplu Güncelleştirme"), net = Var(".NET");
            if (!eski && !(net && AyBasli.IsMatch(b)) && !Derleme.IsMatch(b)) return "";
            return (net ? "net" : "win") + (Var("Preview") || Var("Önizleme") ? "-on" : "");
        }

        /// <summary>Başarısız olup sonradan kurulamamış güncellemeler; sonradan kurulanlar sayılmaz.</summary>
        public static List<KurulamayanGuncelleme> Coz(IEnumerable<GuncellemeOlayi> olaylar)
        {
            var l = new List<KurulamayanGuncelleme>();
            var hepsi = olaylar.Where(o => !Magaza.IsMatch(o.Baslik ?? "")).ToList(); // Mağaza uygulaması güncellemeleri Windows güncellemesi değil
            // Toplu güncellemede sonraki ayın kurulması öncekinin yerine geçer
            var topluBasari = hepsi.Where(o => o.Basarili && Toplu(o.Baslik) != "").GroupBy(o => Toplu(o.Baslik)).ToDictionary(x => x.Key, x => x.Max(o => o.Zaman));
            foreach (var g in hepsi.GroupBy(Anahtar))
            {
                var sonBasari = g.Where(x => x.Basarili).Select(x => x.Zaman).DefaultIfEmpty(DateTime.MinValue).Max();
                DateTime t; var tur = g.Select(x => Toplu(x.Baslik)).FirstOrDefault(x => x != "");
                if (tur != null)
                {
                    if (topluBasari.TryGetValue(tur, out t) && t > sonBasari) sonBasari = t;
                    // Asıl aylık güncelleme önizlemenin de yerine geçer (tersi değil)
                    if (tur.EndsWith("-on") && topluBasari.TryGetValue(tur.Substring(0, tur.Length - 3), out t) && t > sonBasari) sonBasari = t;
                }
                var hata = g.Where(x => !x.Basarili && x.Zaman > sonBasari).OrderByDescending(x => x.Zaman).ToList();
                if (hata.Count == 0) continue;
                var kb = Kb.Match(hata[0].Baslik ?? "");
                l.Add(new KurulamayanGuncelleme { Ad = kb.Success ? kb.Value.ToUpperInvariant() : hata[0].Baslik, Kod = hata[0].Kod, Adet = hata.Count, Son = hata[0].Zaman });
            }
            return l.OrderByDescending(x => x.Adet).ToList();
        }

        /// <summary>Hata kodunun anlamı ve önerilen ilk onarım ("temp", "dism" ya da "wuonar").</summary>
        public static (string anlam, string coz) Kod(string kod)
        {
            switch ((kod ?? "").ToLowerInvariant())
            {
                case "0x80070070": case "0x80070008": return ("diskte yer yetmiyor", "temp");
                case "0x80073712": case "0x800f081f": case "0x80073701": case "0x800f0831": case "0x80070002": return ("Windows bileşen dosyaları bozuk ya da eksik", "dism");
                case "0x80072ee2": case "0x80072efd": case "0x80072efe": case "0x80240438": return ("güncelleme sunucusuna bağlanılamadı", "aghafif");
                case "0x800f0922": return ("ayrılmış disk bölümü yetersiz ya da bağlantı kesildi", "wuonar");
                default: return ("", "wuonar");
            }
        }
    }

    public enum Uygunluk { Bilinmiyor, Uygun, UygunDegil }

    /// <summary>
    /// İşlemci adından Windows 11 uygunluğu. Yalnız kesin bilinen aileler karara bağlanır (Intel Core 8. nesil ve üstü,
    /// masaüstü Ryzen 2000 (G'siz) ve üstü); diğerleri "bilinmiyor" kalır.
    /// </summary>
    public static class Win11Islemci
    {
        public static Uygunluk Bak(string ad)
        {
            ad = ad ?? "";
            if (Regex.IsMatch(ad, @"Core(\(TM\))?\s*Ultra", RegexOptions.IgnoreCase)) return Uygunluk.Uygun;
            var i = Regex.Match(ad, @"Core(\(TM\))?\s*i[3579]-?\s*(\d{4,5})", RegexOptions.IgnoreCase);
            if (i.Success)
            {
                var n = i.Groups[2].Value;
                // 4 haneli: ilk hane nesil (i5-8400 = 8); 5 haneli ya da 10xx (mobil G serisi): ilk iki hane
                int nesil = n.Length == 5 || n[0] == '1' ? int.Parse(n.Substring(0, 2)) : n[0] - '0';
                if (nesil >= 8) return Uygunluk.Uygun;
                return nesil == 7 ? Uygunluk.Bilinmiyor : Uygunluk.UygunDegil; // 7. nesilde birkaç istisna var
            }
            var r = Regex.Match(ad, @"Ryzen\s*(?:Threadripper\s*)?[3579]\s*(?:PRO\s*)?(\d{4})([A-Z0-9]*)", RegexOptions.IgnoreCase);
            if (r.Success)
            {
                int seri = r.Groups[1].Value[0] - '0'; var ek = r.Groups[2].Value.ToUpperInvariant();
                bool mobil = ek.StartsWith("U") || ek.StartsWith("H"), grafikli = ek.StartsWith("G") || ek.StartsWith("GE");
                if (seri == 1) return Uygunluk.UygunDegil;
                if (seri == 2) return mobil || grafikli ? Uygunluk.UygunDegil : Uygunluk.Uygun;
                if (seri == 3 && mobil) return Uygunluk.Bilinmiyor;
                return Uygunluk.Uygun;
            }
            return Uygunluk.Bilinmiyor;
        }
    }

    /// <summary>Günlük performans özeti: 30 gün saklanır (5 dakikalık ham ölçümler yalnız 2 gün).</summary>
    public class GunOzeti
    {
        public DateTime Gun;
        public int Olcum, CpuDolu, RamDolu, DiskDolu, DiskYavas; // o günkü ölçüm sayısı ve eşiği aşanlar
        public long MsToplam; public int MsAdet; // ortalama tamsayıya yuvarlanarak takılmasın diye toplam saklanır
        public int DiskMs => MsAdet == 0 ? 0 : (int)Math.Round((double)MsToplam / MsAdet);

        public const int CpuEsik = 85, RamEsik = 90, DiskEsik = 80, DiskMsEsik = 25;

        public void Ekle(int cpu, int ram, int disk, int diskMs)
        {
            if (diskMs >= 0) { MsToplam += diskMs; MsAdet++; }
            Olcum++;
            if (cpu >= CpuEsik) CpuDolu++;
            if (ram >= RamEsik) RamDolu++;
            if (disk >= DiskEsik) DiskDolu++;
            if (diskMs >= DiskMsEsik) DiskYavas++;
        }

        public string Yaz() => string.Join("|", Gun.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Olcum, CpuDolu, RamDolu, DiskDolu, DiskYavas, MsToplam, MsAdet);

        public static GunOzeti Oku(string satir)
        {
            var p = (satir ?? "").Split('|'); var g = new GunOzeti(); int[] n = new int[5]; long ms; int adet;
            if (p.Length < 8 || !DateTime.TryParseExact(p[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out g.Gun)) return null;
            for (int i = 0; i < 5; i++) if (!int.TryParse(p[i + 1], out n[i])) return null;
            if (!long.TryParse(p[6], out ms) || !int.TryParse(p[7], out adet)) return null;
            g.Olcum = n[0]; g.CpuDolu = n[1]; g.RamDolu = n[2]; g.DiskDolu = n[3]; g.DiskYavas = n[4]; g.MsToplam = ms; g.MsAdet = adet;
            return g;
        }

        /// <summary>Günün "yavaş" sayılması: ölçümlerin en az beşte biri işlemci, bellek ya da diskte eşiği aşmış.</summary>
        public bool Yavas => Olcum >= 12 && Math.Max(Math.Max(CpuDolu, RamDolu), Math.Max(DiskDolu, DiskYavas)) * 5 >= Olcum;

        /// <summary>Yavaşlık ne zaman başladı: son günlerden geriye giden kesintisiz "yavaş" dizisinin ilk günü (en az 3 gün).
        /// Kayıtların en eski gününe kadar gidiyorsa başlangıç bilinmez.</summary>
        public static DateTime? Baslangic(IEnumerable<GunOzeti> gunler)
        {
            var l = gunler.Where(g => g.Olcum >= 12).OrderByDescending(g => g.Gun).ToList();
            int n = l.TakeWhile(g => g.Yavas).Count();
            return n >= 3 && n < l.Count ? l[n - 1].Gun : (DateTime?)null;
        }
    }

    /// <summary>Bir ölçüm penceresinin (son günler ya da "şu an" 1 dakikası) oranları; -1 bilinmiyor.</summary>
    public class YavaslikGirdisi
    {
        public int Olcum;
        public double CpuOran, RamOran, DiskOran; // eşiği aşan ölçümlerin oranı (0-1)
        public int DiskMs = -1, HizYuzde = -1, Sicaklik = -1;
        public bool Hdd, DiskAriza, BosYerKritik;
        public double RamGb;
        public string CpuProgram = "", RamProgram = "", DiskProgram = "";
    }

    public class YavaslikNedeni
    {
        public string Baslik = "", Kanit = "", Oneri = "";
        public bool Donanim;
        /// <summary>0-100: ne kadar güçlü kanıt var.</summary>
        public int Puan;
        public string Guven => Puan >= 70 ? "Büyük olasılık" : "Olası";
    }

    public static class Yavaslik
    {
        /// <summary>En olası nedenler (en güçlüsü önce, en çok 3). Kanıt yoksa boş liste: uydurma neden söylenmez.</summary>
        public static List<YavaslikNedeni> Nedenler(YavaslikGirdisi g)
        {
            var l = new List<YavaslikNedeni>();
            void Ekle(int puan, string baslik, string kanit, string oneri, bool donanim)
                => l.Add(new YavaslikNedeni { Puan = Math.Min(100, puan), Baslik = baslik, Kanit = kanit, Oneri = oneri, Donanim = donanim });
            string Yuzde(double o) => "ölçümlerin %" + (int)Math.Round(o * 100) + "'inde";

            if (g.DiskAriza) Ekle(100, "Disk arızalanıyor", "Disk hata bildiriyor.", "Yedek alın ve diski değiştirin.", true);
            bool diskGec = g.DiskMs >= GunOzeti.DiskMsEsik;
            if (g.Olcum > 0 && (g.DiskOran >= 0.2 || diskGec && g.DiskOran >= 0.05)) // boşta duran diskin tek tük geç yanıtı yetmez
            {
                var kanit = (g.DiskOran >= 0.2 ? "Disk " + Yuzde(g.DiskOran) + " tam meşgul" : "Disk geç yanıt veriyor") + (g.DiskMs >= 0 ? ", yanıt süresi " + g.DiskMs + " ms" : "") + ".";
                if (g.Hdd) Ekle(60 + (int)(g.DiskOran * 40), "Klasik disk (HDD) yetişemiyor", kanit, "SSD takılmalı; en büyük hız farkını bu yapar.", true);
                else Ekle(40 + (int)(g.DiskOran * 50) + (diskGec ? 10 : 0), "Disk zorlanıyor", kanit, g.DiskProgram != "" ? g.DiskProgram + " diski en çok kullanan program; gerekmiyorsa kapatın." : "Geçici dosyaları temizleyin; sürerse diski kontrol ettirin.", false);
            }
            if (g.Olcum > 0 && g.RamOran >= 0.2)
            {
                bool az = g.RamGb > 0 && g.RamGb < 7.5;
                Ekle(45 + (int)(g.RamOran * 50) + (az ? 15 : 0), az ? "Bellek (RAM) yetersiz" : "Bellek (RAM) doluyor",
                    "Bellek " + Yuzde(g.RamOran) + " %90'ın üstünde" + (g.RamProgram != "" ? "; en çok " + g.RamProgram + " kullanıyor" : "") + ".",
                    az ? "RAM yükseltin (en az 8, tercihen 16 GB)." : g.RamProgram != "" ? g.RamProgram + " kapatılınca rahatlar; sürekliyse RAM ekleyin." : "Açık programları azaltın; sürekliyse RAM ekleyin.", az);
            }
            if (g.Sicaklik >= 90 && g.HizYuzde >= 0 && g.HizYuzde < 60)
                Ekle(90, "İşlemci ısınıp yavaşlıyor", "Sıcaklık " + g.Sicaklik + "°, işlemci hızının %" + g.HizYuzde + "'inde.", "Fan ve soğutucunun tozunu alın, termal macunu yenileyin.", true);
            else if (g.HizYuzde >= 0 && g.HizYuzde < 55 && g.CpuOran >= 0.2)
                Ekle(65, "İşlemci tam hıza çıkamıyor", "Yük altında hızının %" + g.HizYuzde + "'inde kalıyor.", "Güç ayarını Yüksek performans yapın; sürerse BIOS güç ayarlarına bakın.", false);
            if (g.Olcum > 0 && g.CpuOran >= 0.2)
                Ekle(35 + (int)(g.CpuOran * 55), g.CpuProgram != "" ? g.CpuProgram + " işlemciyi yoruyor" : "İşlemci sürekli dolu",
                    "İşlemci " + Yuzde(g.CpuOran) + " %85'in üstünde.", g.CpuProgram != "" ? g.CpuProgram + " gerekmiyorsa kapatın ya da açılıştan çıkarın." : "Hangi programın çalıştığına bakın.", false);
            if (g.BosYerKritik) Ekle(75, "C: diskinde yer kalmadı", "Boş alan çok az.", "Geçici dosyaları temizleyin, büyük dosyaları taşıyın.", false);
            return l.OrderByDescending(x => x.Puan).Take(3).ToList();
        }
    }

    /// <summary>Onarım bitip bilgisayar yeniden taranınca: sorun hâlâ duruyorsa sıradaki adım.</summary>
    public static class OnarimSirasi
    {
        public static (string islem, string metin) Sonraki(string islem)
        {
            switch (islem)
            {
                case "temp": return ("", "Büyük dosyaları ve kullanılmayan programları kaldırın.");
                case "wuonar": return ("dism", "Sıradaki adım: Windows onarımı.");
                case "dism": return ("sfc", "Sıradaki adım: sistem dosyası onarımı.");
                case "sfc": return ("dism", "Sıradaki adım: Windows onarımı; sürerse bellek testi yapın.");
                case "aghafif": return ("agtam", "Sıradaki adım: ağ ayarlarını sıfırlamak; sürerse kablo ve modeme bakın.");
                case "defender": return ("tamvirus", "Sıradaki adım: tam virüs taraması.");
                case "aygit": return ("", "Sürücüyü üreticinin sitesinden kurun.");
                case "yazici": return ("", "Yazıcının ekranına ve kablosuna bakın; sürücüyü yeniden kurun.");
                default: return ("", "Sürerse teknik servise gösterin.");
            }
        }
    }
}
