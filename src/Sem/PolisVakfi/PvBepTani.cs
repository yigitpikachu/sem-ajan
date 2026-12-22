// BEP sayfası tanıma: OCR metninden belge türü (MEB / Vakıf), öğrenci ve ay bulunur. Emin olunamayan sayfa tahmin edilmez.
// Arayüzsüz ve OCR'dan bağımsız (metin alır), bu yüzden birim testleriyle denenebilir.
//   MEB BEP başlığı : "AYLIK BİREYSELLEŞTİRİLMİŞ EĞİTİM, ÇALIŞMA VE REHABİLİTASYON PLANI"
//   Vakıf BEP başlığı: "BİREYSEL ÇALIŞMA PLANI" ve tabloda "Vakıf"
//   Öğrenci: TC kimlik no (sağlaması geçerli ve listede olan); olmazsa ad soyad (zayıf, onay ister)
//   Ay: "Haziran-2026" ya da "Haz.26"; okunamazsa ders tablosundaki tarihlerden (gg.aa.yyyy)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Sem.PolisVakfi
{
    public class PvSayfaTani
    {
        public PvTur? Tur;
        public PvKisi Ogrenci;
        /// <summary>true ise öğrenci yalnız ad soyaddan bulundu (TC okunamadı): yazmadan önce Osman'a gösterilir.</summary>
        public bool Zayif;
        public string Ay = "";   // yyyy-MM
        public string Sorun = "";
        /// <summary>Aynı veli/sicil birden fazla öğrenciye uyuyorsa (kardeş) seçilecek adaylar.</summary>
        public List<PvKisi> Adaylar = new List<PvKisi>();
        /// <summary>Faturadan okunan ders sayısı ve tutar (gösterim için).</summary>
        public string Bilgi = "";
        /// <summary>Hiçbir şey tahmin edilmeden hepsi bulundu ve çelişki yok.</summary>
        public bool Tam => Tur != null && Ogrenci != null && Ay != "" && Sorun == "";
        public bool Otomatik => Tam && !Zayif;
    }

    public static class PvBepTani
    {
        public static PvSayfaTani Tani(string metin, IList<PvKisi> kisiler)
        {
            var t = new PvSayfaTani();
            var duz = PvMantik.Sadelestir(metin ?? "");
            var tek = Regex.Replace(duz, @"[^A-Z0-9]+", " ").Trim();
            if (tek.Count(char.IsLetter) < 30) { t.Sorun = "sayfada okunabilir yazı yok"; return t; }

            // ---- tür
            bool meb = tek.Contains("REHABILITASYON PLANI") || tek.Contains("AYLIK BIREYSELLESTIRILMIS");
            bool vakif = tek.Contains("BIREYSEL CALISMA PLANI") || (tek.Contains("CALISMA PLANI") && !meb && Regex.IsMatch(tek, @"\bVAKIF\b"));
            if (meb && vakif) t.Sorun = "hem MEB hem Vakıf başlığı görünüyor";
            else if (meb) t.Tur = PvTur.BepMeb;
            else if (vakif) t.Tur = PvTur.BepVakif;
            else t.Sorun = "BEP başlığı okunamadı";

            // ---- öğrenci
            var tcAday = TcGecen(tek, kisiler, x => x.Tc);
            var adAday = kisiler.Where(k => AdVar(tek, k.Ad)).ToList();
            if (tcAday.Count == 1)
            {
                t.Ogrenci = tcAday[0];
                if (adAday.Count > 0 && !adAday.Contains(tcAday[0]) && t.Sorun == "") { t.Sorun = "TC ile ad farklı öğrencileri gösteriyor"; t.Ogrenci = null; }
            }
            else if (tcAday.Count > 1) { if (t.Sorun == "") t.Sorun = "birden fazla öğrencinin TC'si görünüyor"; }
            else if (adAday.Count == 1) { t.Ogrenci = adAday[0]; t.Zayif = true; }
            else if (t.Sorun == "") t.Sorun = adAday.Count > 1 ? "ad birden fazla öğrenciye uyuyor" : "öğrenci bulunamadı (TC ve ad okunamadı)";

            // ---- ay
            var baslikAy = AyBul(tek);
            var tarihAy = AyTarihlerden(tek);
            // Başlıktaki ay esastır. Ders tablosu yalnız Vakıf BEP'te denetlenir (MEB sayfasındaki imza tarihleri sonraki aya ait olabilir).
            if (t.Tur == PvTur.BepVakif && baslikAy != null && tarihAy != null && baslikAy != tarihAy)
            { if (t.Sorun == "") t.Sorun = "başlıktaki ay (" + baslikAy + ") ile ders tarihleri (" + tarihAy + ") uyuşmuyor"; }
            else t.Ay = baslikAy ?? tarihAy ?? "";
            if (t.Ay == "" && t.Sorun == "") t.Sorun = "ay okunamadı";
            return t;
        }

        /// <summary>
        /// Metinde TC'si geçen öğrenciler. Her başlangıç noktasından, rakamlar arasında en çok birer boşlukla 11 rakam
        /// (OCR "123 456 789 01" yazabilir); örtüşen pencereler de denenir, yan yana duran başka sayılar TC'yi bozmaz.
        /// </summary>
        internal static List<PvKisi> TcGecen(string tek, IList<PvKisi> kisiler, Func<PvKisi, string> tc)
        {
            var bulunan = new List<PvKisi>();
            foreach (Match m in Regex.Matches(tek, @"(?=(\d(?:\s?\d){10}))"))
            {
                var aday = m.Groups[1].Value.Replace(" ", "");
                if (aday.Length != 11) continue;
                foreach (var k in kisiler.Where(x => tc(x) == aday))
                    if (!bulunan.Contains(k)) bulunan.Add(k);
            }
            return bulunan;
        }

        internal static readonly string[] aylar = { "OCAK", "SUBAT", "MART", "NISAN", "MAYIS", "HAZIRAN", "TEMMUZ", "AGUSTOS", "EYLUL", "EKIM", "KASIM", "ARALIK" };

        /// <summary>"HAZIRAN 2026" ya da "HAZ 26" (noktalar boşluğa çevrilmiş metinde). İlk bulunan ay-yıl çifti.</summary>
        public static string AyBul(string tekMetin)
        {
            for (int i = 0; i < aylar.Length; i++)
            {
                var m = Regex.Match(tekMetin, @"\b(?:" + aylar[i] + "|" + aylar[i].Substring(0, 3) + @")\s?(20\d{2}|\d{2})\b");
                if (!m.Success) continue;
                int y = int.Parse(m.Groups[1].Value); if (y < 100) y += 2000;
                if (y < 2024 || y > 2035) continue;
                return y.ToString("0000") + "-" + (i + 1).ToString("00");
            }
            return null;
        }

        /// <summary>
        /// Ders tablosundaki tarihlerden (gg.aa.yyyy; noktalar boşluğa çevrilmiş) ay bulur. Başlıktaki "Ağu.26" küçük yazıldığı için
        /// OCR'da kaybolabiliyor. Aynı tarih bir kez sayılır (imza tarihi tekrar tekrar yazılır); ayda en az 2 farklı gün olmalı ve diğer aylardan açıkça fazla olmalı.
        /// </summary>
        public static string AyTarihlerden(string tekMetin)
        {
            var gunler = new HashSet<string>();
            foreach (Match m in Regex.Matches(tekMetin, @"(?<!\d)(0?[1-9]|[12]\d|3[01]) ?(0[1-9]|1[0-2]) ?(20(?:2[4-9]|3[0-5]))(?!\d)"))
            {
                var kod = m.Groups[3].Value + "-" + m.Groups[2].Value;
                gunler.Add(kod + "-" + int.Parse(m.Groups[1].Value));
            }
            var say = gunler.GroupBy(g => g.Substring(0, 7)).ToDictionary(g => g.Key, g => g.Count());
            var sirali = say.OrderByDescending(x => x.Value).ToList();
            if (sirali.Count == 0 || sirali[0].Value < 2) return null;
            if (sirali.Count > 1 && sirali[0].Value < 2 * sirali[1].Value) return null;
            return sirali[0].Key;
        }

        /// <summary>Adın bütün sözcükleri metinde var mı (5+ harfli sözcüklerde 1 harf OCR hatası kabul edilir).</summary>
        static bool AdVar(string tek, string ad)
        {
            var sozcukler = PvMantik.Sadelestir(ad ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(x => Regex.Replace(x, "[^A-Z0-9]", "")).Where(x => x.Length >= 2).ToList();
            if (sozcukler.Count < 2) return false; // tek sözcükle eşleştirme güvenilmez
            var metinSozcukleri = tek.Split(' ');
            return sozcukler.All(s => metinSozcukleri.Any(w => w == s || (s.Length >= 5 && w.Length >= 4 && Uzaklik(s, w) <= 1)));
        }

        static int Uzaklik(string a, string b)
        {
            if (Math.Abs(a.Length - b.Length) > 1) return 2;
            var d = new int[a.Length + 1, b.Length + 1];
            for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
            for (int j = 0; j <= b.Length; j++) d[0, j] = j;
            for (int i = 1; i <= a.Length; i++)
                for (int j = 1; j <= b.Length; j++)
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            return d[a.Length, b.Length];
        }
    }
}
