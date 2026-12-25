// Öğrenci profilleri: kök klasördeki "OGRENCI-BILGI.xml" dosyasında tutulur (Excel'in yerine). Kök klasörle birlikte yedeklenir.
// Öğrenci ekleme ve pasife alma: klasör açılır ya da "ESKİ ÖĞRENCİLER"e taşınır; hiçbir şey silinmez.
// Arayüzsüz, birim testli. Dosya yazımı yarım kalmaz (önce geçici dosya, sonra yer değiştirme).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Sem.PolisVakfi
{
    public static class PvDepo
    {
        public const string DosyaAdi = "OGRENCI-BILGI.xml";
        public const string EskiKlasor = "ESKİ ÖĞRENCİLER";

        static string Yol(string kok) => Path.Combine(kok, DosyaAdi);

        public static List<PvKisi> Yukle(string kok)
        {
            var l = new List<PvKisi>();
            var yol = Yol(kok);
            if (!File.Exists(yol)) return l;
            var doc = XDocument.Load(yol);
            foreach (var e in doc.Root.Elements("ogrenci"))
                l.Add(new PvKisi
                {
                    Ad = PvMantik.AdBicimi((string)e.Attribute("ad")), Tc = (string)e.Attribute("tc") ?? "", Veli = PvMantik.AdBicimi((string)e.Attribute("veli")),
                    VeliTc = (string)e.Attribute("veliTc") ?? "", Sicil = (string)e.Attribute("sicil") ?? "", Telefon = (string)e.Attribute("telefon") ?? "",
                    Not = (string)e.Attribute("not") ?? "", Pasif = ((string)e.Attribute("pasif") ?? "") == "1", Eklenme = (string)e.Attribute("eklenme") ?? "", Adres = (string)e.Attribute("adres") ?? ""
                });
            return l;
        }

        public static void Kaydet(string kok, List<PvKisi> liste)
        {
            var doc = new XDocument(new XElement("polisvakfi", liste.Select(k => new XElement("ogrenci",
                new XAttribute("ad", k.Ad), new XAttribute("tc", k.Tc), new XAttribute("veli", k.Veli), new XAttribute("veliTc", k.VeliTc),
                new XAttribute("sicil", k.Sicil), new XAttribute("telefon", k.Telefon), new XAttribute("not", k.Not), new XAttribute("pasif", k.Pasif ? "1" : "0"), new XAttribute("eklenme", k.Eklenme), new XAttribute("adres", k.Adres)))));
            Directory.CreateDirectory(kok);
            var yol = Yol(kok); var gecici = yol + ".tmp";
            using (var w = new StreamWriter(gecici, false, new UTF8Encoding(false))) doc.Save(w);
            if (File.Exists(yol)) File.Replace(gecici, yol, yol + ".onceki", true); else File.Move(gecici, yol);
        }

        /// <summary>Excel listesindeki, profillerde olmayan öğrencileri (TC'ye göre) ekler. Eklenen sayısını verir.</summary>
        public static int ExceldenAktar(string kok, string xlsx)
        {
            var mevcut = Yukle(kok); int n = 0;
            foreach (var k in PvBilgi.Oku(xlsx))
                if (!mevcut.Any(x => x.Tc == k.Tc)) { k.Telefon = Mantik.Bicim.Telefon(k.Telefon); k.Adres = Mantik.Bicim.Adres(k.Adres); mevcut.Add(k); n++; }
            if (n > 0) Kaydet(kok, mevcut);
            return n;
        }

        /// <summary>Rapordaki öğrencinin profillerdeki adı. TC eşleşmesi önceliklidir; iki TC de dolu ve farklıysa ad aynı olsa da eşleşmez ("").
        /// Profillerde hiç yoksa null (klasör adlarına bakılabilir).</summary>
        public static string AdiBul(IEnumerable<PvKisi> liste, string tc, string ad)
        {
            tc = (tc ?? "").StartsWith("AD:") ? "" : (tc ?? "").Trim();
            var k = liste.FirstOrDefault(x => tc != "" && x.Tc == tc);
            if (k != null) return k.Ad;
            var adaslar = liste.Where(x => Normal(x.Ad) == Normal(ad)).ToList();
            if (adaslar.Count == 0) return null;
            return adaslar.FirstOrDefault(x => tc == "" || x.Tc == "")?.Ad ?? "";
        }

        static string Normal(string s) => string.Join(" ", PvMantik.Sadelestir(s ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));

        /// <summary>Klasör adı: büyük harf, Windows'un sevmediği karakterler atılır.</summary>
        public static string KlasorAdi(string ad)
        {
            var t = Regex.Replace((ad ?? "").Trim(), @"[\\/:*?""<>|]", " ");
            t = Regex.Replace(t, @"\s+", " ").Trim().TrimEnd('.');
            return t.ToUpper(new System.Globalization.CultureInfo("tr-TR"));
        }

        /// <summary>Öğrencinin klasörünü kök altında (ya da pasifse ESKİ ÖĞRENCİLER altında) ad eşleşmesiyle bulur.</summary>
        public static string KlasorBul(string kok, PvKisi k)
        {
            foreach (var ust in new[] { kok, Path.Combine(kok, EskiKlasor) })
            {
                if (!Directory.Exists(ust)) continue;
                foreach (var d in Directory.GetDirectories(ust))
                    if (Normal(Path.GetFileName(d)) == Normal(k.Ad)) return d;
            }
            return null;
        }

        /// <summary>Hata varsa metnini, yoksa null verir.</summary>
        public static string Dogrula(PvKisi k, List<PvKisi> liste, PvKisi duzenlenen = null)
        {
            if (string.IsNullOrWhiteSpace(k.Ad) || Normal(k.Ad).Split(' ').Length < 2) return "Ad ve soyadı birlikte yazın.";
            if (KlasorAdi(k.Ad) == "" || KlasorAdi(k.Ad).Equals(EskiKlasor, StringComparison.OrdinalIgnoreCase) || KlasorAdi(k.Ad) == "CLAUDE" || KlasorAdi(k.Ad) == "EVRAKLAR" || KlasorAdi(k.Ad) == PvDenetim.Klasor) return "Bu ad klasör adı olarak kullanılamaz.";
            if (!PvBilgi.TcGecerli(k.Tc)) return "TC kimlik numarası geçerli değil (11 hane ve sağlama kontrolü).";
            if (!string.IsNullOrEmpty(k.VeliTc) && !PvBilgi.TcGecerli(k.VeliTc)) return "Veli TC kimlik numarası geçerli değil.";
            if (!string.IsNullOrEmpty(k.Sicil) && !Regex.IsMatch(k.Sicil, @"^\d{6}$")) return "Sicil numarası 6 haneli olmalı.";
            if (liste.Any(x => !ReferenceEquals(x, duzenlenen) && x.Tc == k.Tc)) return "Bu TC ile kayıtlı başka bir öğrenci var.";
            if (liste.Any(x => !ReferenceEquals(x, duzenlenen) && Normal(x.Ad) == Normal(k.Ad))) return "Bu adla kayıtlı başka bir öğrenci var.";
            return null;
        }

        /// <summary>Yeni öğrenci: doğrular, klasörünü (ve bu yılın klasörünü) açar, profile ekler. Hata metni ya da null.</summary>
        public static string Ekle(string kok, PvKisi k, DateTime bugun)
        {
            var liste = Yukle(kok);
            k.Ad = PvMantik.AdBicimi(k.Ad); k.Veli = PvMantik.AdBicimi(k.Veli);
            var hata = Dogrula(k, liste); if (hata != null) return hata;
            try
            {
                var klasor = KlasorBul(kok, k) ?? Path.Combine(kok, KlasorAdi(k.Ad));
                Directory.CreateDirectory(Path.Combine(klasor, bugun.Year.ToString("0000")));
                k.Pasif = false; k.Eklenme = bugun.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                liste.Add(k); Kaydet(kok, liste);
                return null;
            }
            catch (Exception e) { return "Eklenemedi: " + e.Message; }
        }

        /// <summary>Pasife alma: klasör ESKİ ÖĞRENCİLER altına taşınır (silinmez). Geri alma tersini yapar.</summary>
        public static string PasifYap(string kok, string tc, bool pasif)
        {
            try
            {
                var liste = Yukle(kok);
                var k = liste.FirstOrDefault(x => x.Tc == tc);
                if (k == null) return "Öğrenci bulunamadı.";
                if (k.Pasif == pasif) return null;
                var klasor = KlasorBul(kok, k);
                if (klasor != null)
                {
                    var hedefUst = pasif ? Path.Combine(kok, EskiKlasor) : kok;
                    Directory.CreateDirectory(hedefUst);
                    var hedef = Path.Combine(hedefUst, Path.GetFileName(klasor));
                    if (Directory.Exists(hedef)) return "Hedefte aynı adlı klasör var: " + hedef;
                    Directory.Move(klasor, hedef);
                }
                k.Pasif = pasif; Kaydet(kok, liste);
                return null;
            }
            catch (Exception e) { return "İşlem yapılamadı: " + e.Message; }
        }

        /// <summary>
        /// RAM raporundan gelen veli adı, telefon ve adresi yalnız BOŞ alanlara yazar (elle yazılanın üzerine yazılmaz).
        /// Bir şey değiştiyse true.
        /// </summary>
        public static bool Doldur(string kok, string tc, string veli, string telefon, string adres)
        {
            var liste = Yukle(kok);
            var k = liste.FirstOrDefault(x => x.Tc == tc);
            if (k == null) return false;
            bool degisti = false;
            if (k.Veli == "" && !string.IsNullOrWhiteSpace(veli)) { k.Veli = PvMantik.AdBicimi(veli); degisti = true; }
            if (k.Telefon == "" && !string.IsNullOrWhiteSpace(telefon)) { k.Telefon = Mantik.Bicim.Telefon(telefon); degisti = true; }
            if (k.Adres == "" && !string.IsNullOrWhiteSpace(adres)) { k.Adres = Mantik.Bicim.Adres(adres); degisti = true; }
            if (degisti) Kaydet(kok, liste);
            return degisti;
        }

        /// <summary>Profil bilgilerini değiştirir (ad değişirse klasör adı da değişir). Hata metni ya da null.</summary>
        public static string Guncelle(string kok, string eskiTc, PvKisi yeni)
        {
            try
            {
                var liste = Yukle(kok);
                var k = liste.FirstOrDefault(x => x.Tc == eskiTc);
                if (k == null) return "Öğrenci bulunamadı.";
                var hata = Dogrula(yeni, liste, k); if (hata != null) return hata;
                if (Normal(k.Ad) != Normal(yeni.Ad))
                {
                    var klasor = KlasorBul(kok, k);
                    if (klasor != null)
                    {
                        var hedef = Path.Combine(Path.GetDirectoryName(klasor), KlasorAdi(yeni.Ad));
                        if (Directory.Exists(hedef)) return "Bu adla bir klasör zaten var: " + hedef;
                        Directory.Move(klasor, hedef);
                    }
                }
                k.Ad = PvMantik.AdBicimi(yeni.Ad); k.Tc = yeni.Tc; k.Veli = PvMantik.AdBicimi(yeni.Veli); k.VeliTc = yeni.VeliTc; k.Sicil = yeni.Sicil; k.Telefon = Mantik.Bicim.Telefon(yeni.Telefon); k.Not = yeni.Not; k.Adres = Mantik.Bicim.Adres(yeni.Adres);
                Kaydet(kok, liste);
                return null;
            }
            catch (Exception e) { return "Kaydedilemedi: " + e.Message; }
        }
    }
}
