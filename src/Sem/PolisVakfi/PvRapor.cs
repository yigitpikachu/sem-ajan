// Raporlar arşivinden RAM eşleştirme, rapor bitiş uyarısı, bölüm ayrımı, bordro hatırlatma ve fatura tutarı.
// Arayüzsüz ve ağsız (veriyi parametre olarak alır), birim testli. RAM dosyaları ay klasörlerine kopyalanmaz: tek kopya arşivde kalır.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Sem.PolisVakfi
{
    /// <summary>Raporlar arşivindeki bir RAM raporu (yalnız eşleştirmeye yetecek alanlar).</summary>
    public class PvRapor
    {
        public string Id = "", Tc = "", Ad = "";
        public string Tarih = "", Bitis = "";   // yyyy-MM-dd
        public bool Surekli;

        static DateTime? Gun(string s)
        {
            DateTime d;
            return DateTime.TryParseExact(s ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d : (DateTime?)null;
        }

        public DateTime? Baslangic => Gun(Tarih);
        /// <summary>Son geçerli gün; bitiş yazmıyorsa rapor tarihinden bir yıl. Süreklide null.</summary>
        public DateTime? SonGun => Surekli ? (DateTime?)null : Gun(Bitis) ?? Baslangic?.AddYears(1).AddDays(-1);

        /// <summary>Rapor o ayın en az bir gününde geçerli mi.</summary>
        public bool Kapsar(string ayKodu)
        {
            var ilk = Gun(ayKodu + "-01"); var bas = Baslangic;
            if (ilk == null || bas == null) return false;
            var son = ilk.Value.AddMonths(1).AddDays(-1);
            return bas.Value <= son && (Surekli || (SonGun != null && SonGun.Value >= ilk.Value));
        }
    }

    public class PvFaturaBilgi
    {
        public decimal? Tutar, SeansBedeli;
        public int? Seans, SeansHesap;
        public bool Dogrulandi => Seans != null && SeansHesap == Seans;
    }

    public static class PvEk
    {
        /// <summary>Öğrencinin raporları: TC eşleşmesi; raporda TC yoksa ad soyad. Yeniden eskiye.</summary>
        public static List<PvRapor> Raporlari(IEnumerable<PvRapor> raporlar, PvKisi k)
        {
            var ad = PvMantik.AdAnahtari(k.Ad);
            return raporlar.Where(r => r.Tc != "" && k.Tc != "" ? r.Tc == k.Tc : PvMantik.AdAnahtari(r.Ad) == ad)
                           .OrderByDescending(r => r.Tarih, StringComparer.Ordinal).ToList();
        }

        /// <summary>Raporu bitmek üzere (30 gün) ya da bitmiş öğrenci için kısa uyarı; yoksa boş.</summary>
        public static string RamUyarisi(IList<PvRapor> ogrencininki, DateTime bugun)
        {
            if (ogrencininki.Count == 0 || ogrencininki.Any(r => r.Surekli)) return "";
            var sonlar = ogrencininki.Where(r => r.SonGun != null).Select(r => r.SonGun.Value).ToList();
            if (sonlar.Count == 0) return "";
            int gun = (int)(sonlar.Max() - bugun.Date).TotalDays;
            return gun < 0 ? "RAM süresi doldu" : gun == 0 ? "RAM bugün bitiyor" : gun <= 30 ? "RAM " + gun + " gün sonra bitiyor" : "";
        }

        /// <summary>Takip edilen her ayda, o aya uyan arşiv raporlarını işaretler (RAM o ay için var sayılır).</summary>
        public static void RamEsle(PvSonuc s, IList<PvKisi> kisiler, IList<PvRapor> raporlar)
        {
            foreach (var o in s.Ogrenciler)
            {
                var k = kisiler.FirstOrDefault(x => PvMantik.AdAnahtari(x.Ad) == PvMantik.AdAnahtari(o.Ad)) ?? new PvKisi { Ad = o.Ad };
                var onun = Raporlari(raporlar, k);
                foreach (var a in o.Aylar.Values) a.ArsivRam = onun.Where(r => r.Kapsar(a.Kod)).ToList();
            }
        }

        public class AyToplami
        {
            public decimal Tutar;
            public int Adet, Okunamayan;
            /// <summary>Faturalardaki ders satırlarının toplamı.</summary>
            public int Seans;
            /// <summary>Tutar ÷ KDV'li seans bedeli ile bulunan toplam.</summary>
            public int SeansHesap;
            /// <summary>İki yöntemle doğrulanamayan fatura sayısı.</summary>
            public int Supheli;
            public decimal SeansBedeli;
        }

        /// <summary>Ay ay Vakıf faturalarının toplamı. Öğrenci ve ay başına tek fatura sayılır (çift dosya iki kez toplanmaz).</summary>
        public static Dictionary<string, AyToplami> FaturaToplamlari(PvSonuc s, Func<string, PvFaturaBilgi> oku)
        {
            var r = new Dictionary<string, AyToplami>();
            foreach (var o in s.Ogrenciler)
                foreach (var a in o.Aylar.Values)
                {
                    List<PvDosya> d;
                    if (!a.Dosyalar.TryGetValue(PvTur.FaturaVakif, out d) || d.Count == 0) continue;
                    AyToplami t;
                    if (!r.TryGetValue(a.Kod, out t)) r[a.Kod] = t = new AyToplami();
                    var f = d.Select(x => oku(x.Yol)).FirstOrDefault(x => x != null && x.Tutar != null);
                    if (f == null) { t.Okunamayan++; continue; }
                    t.Tutar += f.Tutar.Value; t.Adet++;
                    t.Seans += f.Seans ?? f.SeansHesap ?? 0;
                    t.SeansHesap += f.SeansHesap ?? f.Seans ?? 0;
                    if (!f.Dogrulandi) t.Supheli++;
                    if (f.SeansBedeli != null) t.SeansBedeli = f.SeansBedeli.Value;
                }
            return r;
        }

        /// <summary>
        /// Faturadaki ödenecek tutar ve seans sayısı. Seans iki yoldan bulunur: ders satırlarındaki miktarların toplamı ve
        /// tutarın, satırdaki birim fiyata KDV eklenmiş seans bedeline bölümü.
        /// </summary>
        public static PvFaturaBilgi FaturaOku(string metin)
        {
            var duz = PvMantik.Sadelestir(metin ?? "");
            var f = new PvFaturaBilgi { Tutar = TutarOku(metin) };
            var satirlar = Regex.Matches(duz, @"BIREYSEL EGITIM\w*(?:\s*\([^)]*\))?\s+(\d{1,3})\s*(?:ADET|SAAT)").Cast<Match>().ToList();
            if (satirlar.Count > 0) f.Seans = satirlar.Sum(m => int.Parse(m.Groups[1].Value));
            var fiyat = Regex.Match(duz, @"(?:ADET|SAAT)\s+(\d{1,3}(?:\.\d{3})*(?:,\d+)?)\s*TL\s*%\s*(\d{1,2}(?:,\d+)?)");
            if (fiyat.Success)
            {
                var bedel = Math.Round(Sayi(fiyat.Groups[1].Value) * (1 + Sayi(fiyat.Groups[2].Value) / 100m), 2, MidpointRounding.AwayFromZero);
                if (bedel > 0)
                {
                    f.SeansBedeli = bedel;
                    if (f.Tutar != null)
                    {
                        var n = (int)Math.Round(f.Tutar.Value / bedel);
                        // Kuruş yuvarlaması dışında tam bölünmüyorsa hesap tutmuyor demektir
                        if (n > 0 && Math.Abs(f.Tutar.Value - n * bedel) <= 0.05m * n) f.SeansHesap = n;
                    }
                }
            }
            return f;
        }

        static decimal Sayi(string s) => decimal.Parse(s.Replace(".", "").Replace(",", "."), CultureInfo.InvariantCulture);

        /// <summary>Evde destek bölümü: sicil numarası yok ve son 6 ayda Vakıf evrağı yok.</summary>
        public static bool EvdeMi(PvKisi k, PvOgrenci klasor, DateTime bugun)
        {
            if (!string.IsNullOrEmpty(k.Sicil)) return false;
            var sinir = bugun.AddMonths(-6).ToString("yyyy-MM", CultureInfo.InvariantCulture);
            return klasor == null || !klasor.Aylar.Values.Any(a => string.CompareOrdinal(a.Kod, sinir) >= 0 && (a.Var(PvTur.BepVakif) || a.Var(PvTur.FaturaVakif)));
        }

        /// <summary>WhatsApp için 90 ile başlayan cep numarası; anlaşılamıyorsa boş.</summary>
        public static string WaNumarasi(string telefon)
        {
            var d = Regex.Replace(telefon ?? "", @"\D", "");
            if (d.StartsWith("00")) d = d.Substring(2);
            if (d.Length == 11 && d.StartsWith("05")) d = "9" + d;
            else if (d.Length == 10 && d.StartsWith("5")) d = "90" + d;
            return d.Length == 12 && d.StartsWith("905") ? d : "";
        }

        public static string BordroMesaji(string ogrenci, IEnumerable<string> aylar) =>
            "Merhaba, " + ogrenci + " için " + string.Join(", ", aylar.Select(PvMantik.AyAdi)) + " maaş bordrosunu gönderebilir misiniz? Teşekkürler. Sem Özel Eğitim";

        /// <summary>
        /// Kontrol için dosya adı (uzantısız): "AD SOYAD - HAZİRAN 2026 - BORDRO". Bilinmeyen parça "BELİRSİZ" yazılır;
        /// ne öğrencisi ne türü biliniyorsa "".
        /// </summary>
        public static string DosyaAdi(PvSayfaTani t)
        {
            if (t.Ogrenci == null && t.Tur == null) return "";
            var tr = CultureInfo.GetCultureInfo("tr-TR");
            return (t.Ogrenci != null ? PvDepo.KlasorAdi(t.Ogrenci.Ad) : "ÖĞRENCİ BELİRSİZ") + " - "
                 + (t.Ay != "" ? PvMantik.AyAdi(t.Ay).ToUpper(tr) : "AY BELİRSİZ") + " - "
                 + (t.Tur != null ? PvMantik.TurAdi(t.Tur.Value) : "TÜR BELİRSİZ")
                 + (t.Ogrenci != null && t.Zayif ? " (ADDAN EŞLEŞTİ)" : "");
        }

        /// <summary>Dosya zaten bir öğrencinin yıl klasöründe mi (oradaki adlar değiştirilmez).</summary>
        public static bool Yerlesmis(string kok, string yol)
        {
            var on = (kok ?? "").TrimEnd('\\', '/');
            if (on == "" || !yol.StartsWith(on, StringComparison.OrdinalIgnoreCase)) return false;
            var parca = yol.Substring(on.Length).Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            return parca.Take(parca.Length - 1).Any(x => Regex.IsMatch(x, @"^20\d\d$"));
        }

        /// <summary>Faturadaki "Ödenecek Tutar 8.522,80TL"; bulunamazsa null.</summary>
        public static decimal? TutarOku(string metin)
        {
            var m = Regex.Match(PvMantik.Sadelestir(metin ?? ""), @"ODENECEK TUTAR\s*:?\s*(\d{1,3}(?:\.\d{3})*,\d\d)");
            if (!m.Success) return null;
            return decimal.Parse(m.Groups[1].Value.Replace(".", "").Replace(",", "."), CultureInfo.InvariantCulture);
        }
    }
}
