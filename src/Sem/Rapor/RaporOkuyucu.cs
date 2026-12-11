using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Sem.Rapor
{
    /// <summary>Bir raporun metninden çıkarılanlar.</summary>
    public class RaporBilgi
    {
        public string Tur = "";         // "ÇÖZGER", "RAM" ya da "" (rapor değil / anlaşılamadı)
        public string AltTur = "";      // RAM: "Destek Eğitim" gibi
        public string Ad = "";          // "Zehra Özsoy"
        public string Tc = "";
        public string RaporNo = "";
        public bool TcGecerli;
        public DateTime? RaporTarihi;
        public DateTime? Bitis;
        public bool Surekli;
        public string SureMetni = "";   // "Bir Yıl"
        public bool RaporaBenziyor;     // tür çıkmasa da "rapor + T.C. kimlik" gibi izler var

        /// <summary>Kendiliğinden arşive konabilir mi: tür, isim ve geçerli TC bulundu.</summary>
        public bool Emin => Tur != "" && Ad != "" && TcGecerli;

        /// <summary>Emin değilse nedeni (panelde gösterilir).</summary>
        public string Eksik
        {
            get
            {
                var l = new List<string>();
                if (Tur == "") l.Add("türü anlaşılamadı");
                if (Ad == "") l.Add("ad soyad okunamadı");
                if (!TcGecerli) l.Add("TC kimlik numarası okunamadı");
                return string.Join(", ", l);
            }
        }
    }

    /// <summary>
    /// ÇÖZGER ve RAM (Özel Eğitim Değerlendirme Kurulu) raporlarının metninden tür, ad soyad, TC ve tarihleri çıkarır.
    /// Metin PDF'ten ya da OCR'dan gelebilir: OCR Türkçe harfleri düşürebildiği için desenler harf sınıflarıyla yazılır.
    /// </summary>
    public static class RaporOkuyucu
    {
        static readonly CultureInfo Tr = new CultureInfo("tr-TR");

        public static RaporBilgi Coz(string metin)
        {
            var r = new RaporBilgi();
            metin = (metin ?? "").Replace(' ', ' ').Replace('­', '-');
            var b = metin.ToUpper(Tr);
            var sik = Katla(b);

            // ------------------------------------------------ Tür: başlıkta önce geçen kazanır
            int cz = IlkIndeks(sik, "OZELGEREKSINIMRAPORU", "COZGER", "OZELGEREKSINIMLIRAPORU");
            int rm = IlkIndeks(sik, "REHBERLIKVEARASTIRMA", "DEGERLENDIRMEKURULURAPORU", "OZELEGITIMDEGERLENDIRMEKURULU", "EGITSELDEGERLENDIRME");
            if (cz >= 0 && (rm < 0 || cz <= rm)) r.Tur = "ÇÖZGER";
            else if (rm >= 0) r.Tur = "RAM";
            r.RaporaBenziyor = r.Tur != "" || (sik.Contains("RAPOR") && (sik.Contains("KIMLIK") || sik.Contains("TC")));

            // ------------------------------------------------ TC kimlik
            r.Tc = TcBul(b);
            r.TcGecerli = r.Tc != "";

            // ------------------------------------------------ Ad soyad
            r.Ad = AdBul(b);

            // ------------------------------------------------ Rapor numarası
            r.RaporNo = NoBul(b, r.Tur);

            // ------------------------------------------------ Tarihler
            if (r.Tur == "RAM")
            {
                var alt = Regex.Match(b, D("KURULU RAPORU") + @"\s*\(([^)\n]{3,40})\)");
                if (alt.Success) r.AltTur = Baslik(alt.Groups[1].Value.Trim());
                r.RaporTarihi = TarihBul(b, "BAŞLANGIÇ TARİHİ") ?? TarihBul(b, "KARAR TARİHİ") ?? TarihBul(b, "RAPOR TARİHİ");
                r.Bitis = TarihBul(b, "BİTİŞ TARİHİ");
                if (r.Bitis == null && sik.Contains("SUREKLI")) r.Surekli = SureBul(b, r) && r.Surekli;
            }
            else if (r.Tur == "ÇÖZGER")
            {
                r.RaporTarihi = TarihBul(b, "RAPOR TARİHİ") ?? TarihBul(b, "MÜRACAAT TARİHİ");
                SureBul(b, r);
                if (!r.Surekli && r.RaporTarihi != null && r.SureMetni != "")
                {
                    var (yil, ay) = SureCoz(r.SureMetni);
                    if (yil + ay > 0) r.Bitis = r.RaporTarihi.Value.AddYears(yil).AddMonths(ay).AddDays(-1);
                }
            }
            return r;
        }

        // ------------------------------------------------------------------ Ad soyad
        static string AdBul(string b)
        {
            // Her sayfanın üstündeki "Hasta T.C: ..., Ad-Soyad: ZEHRA ÖZSOY, Başvuru..." satırı en temizi
            var desenler = new[]
            {
                D("AD-SOYAD") + @"\s*:\s*([^,\n:]+)",
                D("ADI VE SOYADI") + @"\s*:?\s*([^\n:]+)",
                D("ADI SOYADI") + @"\s*:?\s*([^\n:]+?)\s*(?:" + D("ANNE ADI") + "|" + D("BABA ADI") + "|" + D("DOĞUM") + "|" + D("CİNSİYET") + @"|$)",
                D("AD SOYAD") + @"\s*:?\s*([^\n:]+?)\s*(?:" + D("ANNE ADI") + "|" + D("BABA ADI") + "|" + D("DOĞUM") + @"|$)",
                D("ADI") + @"\s*:\s*([^\n:]+)",
            };
            foreach (var d in desenler)
                foreach (Match m in Regex.Matches(b, d, RegexOptions.Multiline))
                {
                    var ad = AdTemizle(m.Groups[1].Value);
                    if (ad != "") return ad;
                }
            return "";
        }

        static string AdTemizle(string s)
        {
            s = new string(s.Select(c => char.IsLetter(c) || c == ' ' ? c : ' ').ToArray());
            s = Regex.Replace(s, @"\s+", " ").Trim();
            // Kalın yazı PDF'te iki kez basılmış olabilir: "ZEHRA ÖZSOYZEHRA ÖZSOY"
            if (s.Length >= 6 && s.Length % 2 == 0 && s.Substring(0, s.Length / 2) == s.Substring(s.Length / 2)) s = s.Substring(0, s.Length / 2);
            var k = s.Split(' ');
            if (k.Length >= 4 && k.Length % 2 == 0 && k.Take(k.Length / 2).SequenceEqual(k.Skip(k.Length / 2))) s = string.Join(" ", k.Take(k.Length / 2));
            k = s.Split(' ');
            if (k.Length < 2 || k.Length > 5 || k.Any(x => x.Length < 2)) return "";
            if (k.Any(x => YasakKelime.Contains(Katla(x)))) return "";
            return Baslik(s);
        }

        static readonly HashSet<string> YasakKelime = new HashSet<string> { "BABA", "ANNE", "DOGUM", "TARIHI", "YERI", "ADRES", "ADRESI", "TC", "KIMLIK", "NUMARASI", "RAPOR", "OKULU", "SINIFI" };

        /// <summary>"YUNUS EMRE KILIÇ" → "Yunus Emre Kılıç"</summary>
        public static string Baslik(string s) =>
            string.Join(" ", (s ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(w => w.Substring(0, 1).ToUpper(Tr) + w.Substring(1).ToLower(Tr)));

        // ------------------------------------------------------------------ Rapor no
        /// <summary>ÇÖZGER: "Rapor Tarihi ve Rapor Numarası : 02.06.2026 / 202662145812368a6737"; RAM: "Rapor Kayıt No 9117904".</summary>
        static string NoBul(string b, string tur)
        {
            Match m;
            if (tur != "RAM")
            {
                m = Regex.Match(b, D("RAPOR NUMARASI") + @"\s*:?\s*(?:\d{1,2}[./-]\d{1,2}[./-]\d{4}\s*/\s*)?([0-9A-Z]{4,40}?)(?=\d{1,2}[./-]\d{1,2}[./-]\d{4}|[^0-9A-Z]|$)");
                if (m.Success) return m.Groups[1].Value;
            }
            m = Regex.Match(b, "(?:" + D("RAPOR KAYIT NO") + "|" + D("RAPOR NO") + @")\s*[:.]?\s*([0-9A-Z/-]{3,40})");
            return m.Success ? m.Groups[1].Value.Trim('-', '/') : "";
        }

        // ------------------------------------------------------------------ TC
        static string TcBul(string b)
        {
            var adaylar = new List<(int yer, string tc)>();
            foreach (Match m in Regex.Matches(b, @"\d+"))
            {
                var v = m.Value;
                if (v.Length == 22 && v.Substring(0, 11) == v.Substring(11)) v = v.Substring(0, 11); // iki kez basılmış
                if (v.Length == 11 && TcDogru(v)) adaylar.Add((m.Index, v));
            }
            if (adaylar.Count == 0) return "";
            // "T.C" / "KİMLİK" etiketine en yakın olan
            var etiket = Regex.Matches(b, @"T\s*\.?\s*C\s*\.?|K[İI]ML[İI]K").Cast<Match>().Select(m => m.Index).ToList();
            if (etiket.Count == 0) return adaylar[0].tc;
            return adaylar.OrderBy(a => etiket.Where(e => e <= a.yer).Select(e => a.yer - e).DefaultIfEmpty(100000).Min()).First().tc;
        }

        /// <summary>T.C. kimlik numarası sağlama kontrolü.</summary>
        public static bool TcDogru(string t)
        {
            if (t == null || t.Length != 11 || t[0] == '0' || !t.All(char.IsDigit)) return false;
            var d = t.Select(c => c - '0').ToArray();
            int tek = d[0] + d[2] + d[4] + d[6] + d[8], cift = d[1] + d[3] + d[5] + d[7];
            if (((tek * 7 - cift) % 10 + 10) % 10 != d[9]) return false;
            return d.Take(10).Sum() % 10 == d[10];
        }

        // ------------------------------------------------------------------ Tarih ve süre
        static DateTime? TarihBul(string b, string etiket)
        {
            var m = Regex.Match(b, D(etiket) + @"[^\d\n]{0,40}?(\d{1,2})\s*[./-]\s*(\d{1,2})\s*[./-]\s*(\d{4})");
            if (!m.Success) return null;
            try { return new DateTime(int.Parse(m.Groups[3].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[1].Value)); }
            catch { return null; }
        }

        static bool SureBul(string b, RaporBilgi r)
        {
            var m = Regex.Match(b, D("RAPORUN SÜRESİ") + @"\s*:?\s*([^\n(]{2,40})");
            if (!m.Success) return false;
            var s = m.Groups[1].Value.Trim();
            r.SureMetni = Baslik(s);
            r.Surekli = Katla(s).StartsWith("SUREKLI");
            return true;
        }

        static readonly Dictionary<string, int> Sayilar = new Dictionary<string, int>
        { { "BIR", 1 }, { "IKI", 2 }, { "UC", 3 }, { "DORT", 4 }, { "BES", 5 }, { "ALTI", 6 }, { "YEDI", 7 }, { "SEKIZ", 8 }, { "DOKUZ", 9 }, { "ON", 10 }, { "ONIKI", 12 }, { "ONSEKIZ", 18 } };

        /// <summary>"Bir Yıl", "2 YIL", "6 Ay", "İki Yıl Altı Ay" → (yıl, ay)</summary>
        public static (int yil, int ay) SureCoz(string s)
        {
            int yil = 0, ay = 0, son = 0;
            foreach (var k in s.ToUpper(Tr).Split(new[] { ' ', ',', '.', '/' }, StringSplitOptions.RemoveEmptyEntries).Select(Katla))
            {
                int n;
                if (int.TryParse(k, out n) || Sayilar.TryGetValue(k, out n)) son = n;
                else if (k.StartsWith("YIL")) { yil += son > 0 ? son : 1; son = 0; }
                else if (k == "AY" || k.StartsWith("AYL")) { ay += son > 0 ? son : 1; son = 0; }
            }
            return (yil, ay);
        }

        // ------------------------------------------------------------------ Yardımcılar
        /// <summary>Türkçe harfleri sadeleştirir, boşluk ve noktalamayı atar: "ÇÖZGER RAPORU" → "COZGERRAPORU".</summary>
        public static string Katla(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (var c in s)
            {
                switch (c)
                {
                    case 'Ç': case 'ç': sb.Append('C'); break;
                    case 'Ğ': case 'ğ': sb.Append('G'); break;
                    case 'İ': case 'ı': case 'i': sb.Append('I'); break;
                    case 'Ö': case 'ö': sb.Append('O'); break;
                    case 'Ş': case 'ş': sb.Append('S'); break;
                    case 'Ü': case 'ü': sb.Append('U'); break;
                    default: if (char.IsLetterOrDigit(c)) sb.Append(char.ToUpperInvariant(c)); break;
                }
            }
            return sb.ToString();
        }

        static int IlkIndeks(string s, params string[] l) => l.Select(x => s.IndexOf(x, StringComparison.Ordinal)).Where(i => i >= 0).DefaultIfEmpty(-1).Min();

        /// <summary>Büyük harf Türkçe etiketi OCR'a dayanıklı desene çevirir: harf sınıfları, esnek boşluk.</summary>
        static string D(string etiket)
        {
            var sb = new StringBuilder();
            foreach (var c in etiket)
            {
                switch (c)
                {
                    case 'İ': case 'I': sb.Append("[İI]"); break;
                    case 'Ş': case 'S': sb.Append("[ŞS]"); break;
                    case 'Ç': case 'C': sb.Append("[ÇC]"); break;
                    case 'Ğ': case 'G': sb.Append("[ĞG]"); break;
                    case 'Ö': case 'O': sb.Append("[ÖO0]"); break;
                    case 'Ü': case 'U': sb.Append("[ÜU]"); break;
                    case ' ': sb.Append(@"\s*"); break;
                    case '-': sb.Append(@"\s*[-–]?\s*"); break;
                    default: sb.Append(Regex.Escape(c.ToString())); break;
                }
            }
            return sb.ToString();
        }
    }
}
