// Gelen her evrağın (BEP, bordro, MEB faturası, Vakıf faturası) türünü, öğrencisini ve ayını metninden bulur.
// Emin olunamayan hiçbir şey tahmin edilmez. Arayüzsüz, birim testli. BEP sayfaları PvBepTani'ye bırakılır.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Sem.PolisVakfi
{
    public static class PvEvrakTani
    {
        public const string AyOkunamadi = "ay okunamadı";

        public static PvSayfaTani Tani(string metin, IList<PvKisi> kisiler)
        {
            var duz = PvMantik.Sadelestir(metin ?? "");
            var tek = Regex.Replace(duz, @"[^A-Z0-9]+", " ").Trim();

            var no = Regex.Match(tek, @"(PVA|SEA) ?20\d{11}");
            if (no.Success && tek.Contains("FATURA")) return Fatura(duz, tek, no.Groups[1].Value == "PVA", kisiler);
            // Excel bordrosunda "bordro" sözcüğü hiç yazmayabiliyor: üç alan birlikteyse de bordrodur
            if ((tek.Contains("BORDRO") && (tek.Contains("KURUM SICIL") || tek.Contains("AIT OLDUGU AY") || tek.Contains("BUTCE YILI")))
                || (tek.Contains("KURUM SICIL") && tek.Contains("AIT OLDUGU AY") && tek.Contains("BUTCE YILI")))
                return Bordro(duz, tek, kisiler);
            if (tek.Contains("DEGERLENDIRME KURUL")) return new PvSayfaTani { Tur = PvTur.Ram, Sorun = "RAM raporu: bu düğme RAM yerleştirmiyor" };
            return PvBepTani.Tani(metin, kisiler);
        }

        static PvSayfaTani Fatura(string duz, string tek, bool vakif, IList<PvKisi> kisiler)
        {
            var t = new PvSayfaTani { Tur = vakif ? PvTur.FaturaVakif : PvTur.FaturaMeb };
            // Öğrencinin TC'si iki faturada da yazar (Vakıf faturasında veli TC'si de vardır, öğrenci TC'leriyle karışmaz)
            var aday = PvBepTani.TcGecen(tek, kisiler, k => k.Tc);
            if (aday.Count == 1) t.Ogrenci = aday[0];
            else t.Sorun = aday.Count > 1 ? "birden fazla öğrencinin TC'si görünüyor" : "öğrenci bulunamadı (TC listede yok)";

            var ay = Regex.Match(tek, @"(?<!\d)(20\d\d) ?(" + string.Join("|", PvBepTani.aylar) + @") ?AYI");
            if (ay.Success) t.Ay = ay.Groups[1].Value + "-" + (Array.IndexOf(PvBepTani.aylar, ay.Groups[2].Value) + 1).ToString("00");
            else if (t.Sorun == "") t.Sorun = AyOkunamadi;

            int ders = Regex.Matches(duz, @"BIREYSEL EGITIM\w*(?:\s*\([^)]*\))?\s+(\d{1,3})\s*(?:ADET|SAAT)").Cast<Match>().Sum(m => int.Parse(m.Groups[1].Value));
            var tutar = Regex.Match(duz, @"ODENECEK TUTAR\s*([\d.]+,\d\d)");
            t.Bilgi = string.Join(", ", new[] { ders > 0 ? ders + " ders" : "", tutar.Success ? tutar.Groups[1].Value + " TL" : "" }.Where(x => x != ""));
            return t;
        }

        static PvSayfaTani Bordro(string duz, string tek, IList<PvKisi> kisiler)
        {
            var t = new PvSayfaTani { Tur = PvTur.Bordro };
            // Bordroda öğrenci yazmaz: veli TC'si, o yoksa sicil numarası
            var aday = PvBepTani.TcGecen(tek, kisiler.Where(k => k.VeliTc != "").ToList(), k => k.VeliTc);
            if (aday.Count == 0)
                aday = kisiler.Where(k => k.Sicil.Length == 6 && Regex.IsMatch(tek, @"(?<!\d)" + Regex.Escape(k.Sicil) + @"(?!\d)")).ToList();
            var aktif = aday.Where(k => !k.Pasif).ToList();
            if (aktif.Count > 0) aday = aktif;
            if (aday.Count == 1) t.Ogrenci = aday[0];
            else if (aday.Count > 1) { t.Adaylar = aday; t.Sorun = "bu velinin birden fazla öğrencisi var"; }
            else t.Sorun = "öğrenci bulunamadı (veli TC ya da sicil listede yok)";

            string yil = null; int ay = 0;
            var a = Regex.Match(tek, @"AIT OLDUGU AY ?(\d{1,2})(?!\d)");
            var y = Regex.Match(tek, @"BUTCE YILI ?(20\d\d)");
            if (a.Success && y.Success) { ay = int.Parse(a.Groups[1].Value); yil = y.Groups[1].Value; }
            if (yil == null)
            {   // e-Devlet bordrosunun üst numarası: "HMB01-...-2026-6"
                var h = Regex.Match(tek, @"HMB\d\d [0-9A-Z]+ \d+ (20\d\d) (\d{1,2})(?!\d)");
                if (h.Success) { yil = h.Groups[1].Value; ay = int.Parse(h.Groups[2].Value); }
            }
            if (yil == null)
            {   // ekran görüntüsünde OCR etiketleri ayrı, değerleri alt alta okuyabiliyor
                var s = Regex.Match(duz, @"^\s*(\d{1,2})\s*\n\s*(20\d\d)\s*$", RegexOptions.Multiline);
                if (s.Success) { ay = int.Parse(s.Groups[1].Value); yil = s.Groups[2].Value; }
            }
            if (yil != null && ay >= 1 && ay <= 12) t.Ay = yil + "-" + ay.ToString("00");
            else if (t.Sorun == "") t.Sorun = AyOkunamadi;
            return t;
        }
    }
}
