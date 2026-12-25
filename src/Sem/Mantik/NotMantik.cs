// "Notlar": not kaydı, dosya biçimi, arama ve nottaki kopyalanabilir bilgiler (telefon, IBAN, e-posta, şifre).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Sem.Ortak;

namespace Sem.Mantik
{
    public class NotKaydi
    {
        public string Id = "", Metin = "";
        /// <summary>Metnin son değiştiği an (UTC). Masaüstü seçimi ve gönderme bunu değiştirmez.</summary>
        public DateTime Degisme;
        /// <summary>Masaüstündeki kartta görünür ve listenin üstünde durur.</summary>
        public bool Masaustu = true;
        /// <summary>Silindiyse ne zaman (UTC); 30 gün saklanır.</summary>
        public DateTime? Silinme;
        /// <summary>Nottan yapılan işin son günü.</summary>
        public DateTime? IsGunu;
        /// <summary>Notun gönderildiği bilgisayarlar (yalnız yönetim bilgisayarında).</summary>
        public List<string> Pcler = new List<string>();
        /// <summary>Her yazışta artar: yarım kalan bir yazıştan sonra en yeni sağlam kopya bununla bulunur.</summary>
        public int Surum;
        /// <summary>Bu bilgisayara yönetimden gönderildi: okunur, değiştirilemez. Dosyaya yazılmaz.</summary>
        public bool Gonderilen;

        public NotKaydi Kopya() { var k = (NotKaydi)MemberwiseClone(); k.Pcler = Pcler.ToList(); return k; }
    }

    /// <summary>Nottaki tek tıkla kopyalanacak bilgi.</summary>
    public class NotBilgisi
    {
        /// <summary>"telefon", "iban", "eposta" ya da "sifre".</summary>
        public string Tur, Goster, Kopya;
    }

    public static class NotMantik
    {
        public const int EnCokUzunluk = 20000, SaklamaGunu = 30;
        const string Ilk = "# sem-not";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static string Duzelt(string s) => (s ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Replace("\0", "");
        static string Zaman(DateTime? t) => t == null ? "" : t.Value.ToUniversalTime().ToString("o", Inv);
        static DateTime? ZamanOku(string s) => DateTime.TryParse(s, Inv, DateTimeStyles.RoundtripKind, out var t) ? t.ToUniversalTime() : (DateTime?)null;

        // ------------------------------------------------------------------ Dosya: başlık satırları, boş satır, metin
        public static string Yaz(NotKaydi n)
        {
            var m = Duzelt(n.Metin);
            // Uzunluk en sonda okunan metinle karşılaştırılır: yarım kalmış dosya sağlam sayılmaz
            return string.Join("\n", Ilk, "surum=" + n.Surum.ToString(Inv), "degisme=" + Zaman(n.Degisme), "masaustu=" + (n.Masaustu ? 1 : 0), "silinme=" + Zaman(n.Silinme),
                "is=" + (n.IsGunu?.ToString("yyyy-MM-dd", Inv) ?? ""), "pcler=" + string.Join(";", n.Pcler.Select(p => p.Replace(";", "").Replace("\n", ""))), "uzunluk=" + m.Length.ToString(Inv), "") + "\n" + m;
        }

        /// <summary>Dosya eksik ya da bozuksa null.</summary>
        public static NotKaydi Oku(string id, string icerik)
        {
            if (icerik == null || !icerik.StartsWith(Ilk + "\n", StringComparison.Ordinal)) return null;
            int son = icerik.IndexOf("\n\n", StringComparison.Ordinal); if (son < 0) return null;
            var n = new NotKaydi { Id = id, Metin = icerik.Substring(son + 2), Degisme = DateTime.MinValue }; int uzunluk = -1;
            foreach (var s in icerik.Substring(0, son).Split('\n').Skip(1))
            {
                int e = s.IndexOf('='); if (e < 0) continue;
                string a = s.Substring(0, e), d = s.Substring(e + 1);
                if (a == "surum") int.TryParse(d, NumberStyles.Integer, Inv, out n.Surum);
                else if (a == "degisme") n.Degisme = ZamanOku(d) ?? DateTime.MinValue;
                else if (a == "masaustu") n.Masaustu = d == "1";
                else if (a == "silinme") n.Silinme = ZamanOku(d);
                else if (a == "is") n.IsGunu = DateTime.TryParseExact(d, "yyyy-MM-dd", Inv, DateTimeStyles.None, out var g) ? g : (DateTime?)null;
                else if (a == "pcler") n.Pcler = d.Split(';').Where(x => x != "").ToList();
                else if (a == "uzunluk" && !int.TryParse(d, NumberStyles.Integer, Inv, out uzunluk)) uzunluk = -1;
            }
            return uzunluk == n.Metin.Length ? n : null;
        }

        // ------------------------------------------------------------------ Bilgisayara gönderme: her satır bir not
        public static List<string> GonderSatirlari(IEnumerable<NotKaydi> l, string pc) =>
            l.Where(n => n.Silinme == null && n.Metin.Trim() != "" && n.Pcler.Contains(pc, StringComparer.OrdinalIgnoreCase)).OrderBy(n => n.Id, StringComparer.Ordinal)
             .Select(n => n.Id + "\t" + Zaman(n.Degisme) + "\t" + Convert.ToBase64String(Encoding.UTF8.GetBytes(Duzelt(n.Metin)))).ToList();

        /// <summary>
        /// Bilgisayardaki gönderilen not dosyası: ilk satır her panelin damgası ("# MUDUR:özet|ELA:özet"), sonra o panelin adıyla biten not satırları.
        /// Yalnız gönderen panelin notları değişir. Hiç not kalmadıysa boş liste.
        /// </summary>
        public static List<string> GelenBirlestir(IEnumerable<string> dosya, string gonderen, string ozet, IEnumerable<string> satirlar)
        {
            var d = dosya.Select(s => s.TrimEnd('\r')).ToList(); var yeni = satirlar.ToList();
            var damga = Damgalar(d.FirstOrDefault()).Where(x => !x.StartsWith(gonderen + ":", StringComparison.OrdinalIgnoreCase)).ToList(); if (yeni.Count > 0) damga.Add(gonderen + ":" + ozet);
            var l = d.Skip(1).Where(s => { var a = s.Split('\t'); return a.Length == 4 && !a[3].Equals(gonderen, StringComparison.OrdinalIgnoreCase); }).Concat(yeni.Select(s => s + "\t" + gonderen)).ToList();
            if (l.Count > 0) l.Insert(0, "# " + string.Join("|", damga)); return l;
        }
        static IEnumerable<string> Damgalar(string ilk) => (ilk ?? "").TrimStart('#', ' ').Split('|').Where(x => x.Contains(":"));

        /// <summary>O panelin damgasındaki özet; hiç notu yoksa boş.</summary>
        public static string GelenOzeti(string damga, string gonderen) => Damgalar(damga).Where(x => x.StartsWith(gonderen + ":", StringComparison.OrdinalIgnoreCase)).Select(x => x.Substring(gonderen.Length + 1)).FirstOrDefault() ?? "";

        public static List<NotKaydi> GonderilenOku(IEnumerable<string> satirlar)
        {
            var l = new List<NotKaydi>();
            foreach (var s in satirlar)
            {
                var a = s.TrimEnd('\r').Split('\t'); if (a.Length < 3 || !IdUygun(a[0])) continue;
                try { l.Add(new NotKaydi { Id = a[0], Degisme = ZamanOku(a[1]) ?? DateTime.MinValue, Metin = Encoding.UTF8.GetString(Convert.FromBase64String(a[2])), Gonderilen = true }); } catch (FormatException) { }
            }
            return l;
        }

        /// <summary>Kimlik dosya adı olarak da kullanılır: yalnız harf ve rakam.</summary>
        public static bool IdUygun(string id) => !string.IsNullOrEmpty(id) && id.Length <= 40 && id.All(c => c < 128 && char.IsLetterOrDigit(c));

        // ------------------------------------------------------------------ Liste
        /// <summary>Masaüstündekiler üstte, sonra en son değişen.</summary>
        public static List<NotKaydi> Sirala(IEnumerable<NotKaydi> l) => l.OrderByDescending(n => n.Masaustu).ThenByDescending(n => n.Degisme).ThenBy(n => n.Id, StringComparer.Ordinal).ToList();

        static string[] Satirlar(string m) => Duzelt(m).Split('\n').Select(x => Regex.Replace(x, @"\s+", " ").Trim()).Where(x => x != "").ToArray();
        /// <summary>İlk dolu satır.</summary>
        public static string Baslik(string metin) => Satirlar(metin).FirstOrDefault() ?? "Boş not";
        /// <summary>Başlığın altındaki yazı, tek satırda.</summary>
        public static string Devam(string metin) => string.Join(" ", Satirlar(metin).Skip(1));

        static string Rakamlar(string s) => new string(s.Where(char.IsDigit).ToArray());

        /// <summary>Bütün kelimeler notta geçmeli; büyük-küçük harf ve Türkçe harf farkı aranmaz. Yalnız rakam yazıldıysa boşluklar önemsizdir ("0532123" → "0532 123 45 67").</summary>
        public static List<NotKaydi> Ara(IEnumerable<NotKaydi> l, string aranan)
        {
            var k = DosyaAramaMantik.Kelimeler(aranan ?? ""); if (k.Length == 0) return l.ToList();
            bool rakam = aranan.All(c => char.IsDigit(c) || char.IsWhiteSpace(c)); var r = Rakamlar(aranan);
            return l.Where(n => { var m = DosyaAramaMantik.Sade(n.Metin); return k.All(x => m.Contains(x)) || rakam && r.Length >= 3 && Regex.Matches(n.Metin, @"\d[\d \t().\-/]*").Cast<Match>().Any(x => Rakamlar(x.Value).Contains(r)); }).ToList();
        }

        /// <summary>Listede ikinci satır: aranan kelime başlıkta değilse geçtiği yer, yoksa notun devamı.</summary>
        public static string Ozet(string metin, string aranan)
        {
            var devam = Devam(metin); var k = DosyaAramaMantik.Kelimeler(aranan ?? "").FirstOrDefault();
            if (k == null || DosyaAramaMantik.Sade(Baslik(metin)).Contains(k)) return devam;
            int i = DosyaAramaMantik.Sade(devam).IndexOf(k, StringComparison.Ordinal);
            if (i <= 18 || i >= devam.Length) return devam;
            int bas = devam.LastIndexOf(' ', Math.Min(i, devam.Length - 1), Math.Min(i, 12)); return "…" + devam.Substring(bas < 0 ? i : bas + 1);
        }

        /// <summary>Listede tarih: "14:05", "Dün", "12 Kas", "12 Kas 2025".</summary>
        public static string Tarih(DateTime utc, DateTime simdi)
        {
            if (utc == DateTime.MinValue) return ""; var t = utc.ToLocalTime(); var tr = new CultureInfo("tr-TR");
            return t.Date == simdi.Date ? t.ToString("HH:mm", tr) : t.Date == simdi.Date.AddDays(-1) ? "Dün" : t.ToString(t.Year == simdi.Year ? "d MMM" : "d MMM yyyy", tr);
        }

        /// <summary>Silinen notun tamamen kalkmasına kaç gün var.</summary>
        public static int KalanGun(DateTime silinme, DateTime simdiUtc) => Math.Max(0, (int)Math.Ceiling(SaklamaGunu - (simdiUtc - silinme).TotalDays));

        // ------------------------------------------------------------------ Kopyalanacak bilgiler
        static readonly Regex Iban = new Regex(@"(?<![A-Za-z0-9])TR[ \t]?(?:\d[ \t]?){23}\d(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex Eposta = new Regex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9\-]+(?:\.[A-Za-z0-9\-]+)*\.[A-Za-z]{2,}", RegexOptions.CultureInvariant);
        static readonly Regex Telefon = new Regex(@"(?<![\d+])(?:\+?90[ \t\-]?|0)?\(?[2-58]\d{2}\)?[ \t.\-]?\d{3}[ \t.\-]?\d{2}[ \t.\-]?\d{2}(?!\d)", RegexOptions.CultureInvariant);
        static readonly Regex Sifre = new Regex(@"^.*?(?:şifre|sifre|parola|password|pin|kullanıcı adı)\p{L}*[ \t]*[:=][ \t]*(\S.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline);

        /// <summary>Nottaki telefon, IBAN, e-posta ve "şifre: …" değerleri, nottaki sırayla; en çok 8.</summary>
        public static List<NotBilgisi> Bilgiler(string metin)
        {
            var m = Duzelt(metin); var bulunan = new List<(int Yer, int Son, NotBilgisi B)>();
            void Ekle(int yer, int uzunluk, string tur, string goster, string kopya)
            {
                if (bulunan.Any(x => yer < x.Son && x.Yer < yer + uzunluk) || bulunan.Any(x => x.B.Kopya == kopya)) return;
                bulunan.Add((yer, yer + uzunluk, new NotBilgisi { Tur = tur, Goster = goster, Kopya = kopya }));
            }
            foreach (Match x in Sifre.Matches(m)) { var d = x.Groups[1].Value.Trim(); if (d != "" && d.Length <= 64) Ekle(x.Groups[1].Index, x.Groups[1].Length, "sifre", d, d); }
            foreach (Match x in Iban.Matches(m)) { var d = Regex.Replace(x.Value, @"\s", "").ToUpperInvariant(); Ekle(x.Index, x.Length, "iban", Regex.Replace(d, "(.{4})(?=.)", "$1 "), d); }
            foreach (Match x in Eposta.Matches(m)) Ekle(x.Index, x.Length, "eposta", x.Value, x.Value);
            foreach (Match x in Telefon.Matches(m)) { var d = Rakamlar(x.Value); d = "0" + d.Substring(d.Length - 10); Ekle(x.Index, x.Length, "telefon", Bicim.Telefon(d), d); }
            return bulunan.OrderBy(x => x.Yer).Take(8).Select(x => x.B).ToList();
        }

        /// <summary>Nottaki ilk tarih ("12.01.2027", "12.01", "12 Ocak"); yılsız tarih geçtiyse gelecek yıl. Yoksa null.</summary>
        public static DateTime? TarihBul(string metin, DateTime bugun)
        {
            var aylar = new[] { "ocak", "subat", "mart", "nisan", "mayis", "haziran", "temmuz", "agustos", "eylul", "ekim", "kasim", "aralik" };
            var m = DosyaAramaMantik.Sade(Duzelt(metin));
            foreach (Match x in Regex.Matches(m, @"(?<![\d.])(\d{1,2})(?:[./](\d{1,2})(?:[./](\d{4}))?(?![\d.]*\d)| (" + string.Join("|", aylar) + @")(?: (\d{4}))?)"))
            {
                int g = int.Parse(x.Groups[1].Value), a = x.Groups[2].Success ? int.Parse(x.Groups[2].Value) : Array.IndexOf(aylar, x.Groups[4].Value) + 1;
                var ys = x.Groups[3].Success ? x.Groups[3].Value : x.Groups[5].Value; int y = ys == "" ? bugun.Year : int.Parse(ys);
                if (a < 1 || a > 12 || g < 1 || y < 2000 || y > 2200 || g > DateTime.DaysInMonth(y, a)) continue;
                var t = new DateTime(y, a, g); if (ys == "" && t < bugun.Date) t = t.AddYears(1);
                if (t >= bugun.Date) return t;
            }
            return null;
        }
    }
}
