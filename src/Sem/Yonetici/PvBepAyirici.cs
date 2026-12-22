// Polis Vakfı: tek PDF'teki BEP sayfalarını öğrenciye ve türe göre ayırır (Windows yerel OCR ile).
// Okuma ve yazma ayrıdır: önce Oku (hiçbir şey yazmaz), kullanıcı sonucu görüp onaylar, sonra Yaz.
// Var olan dosyanın üzerine yazılmaz; asıl PDF yalnız bütün sayfaları yerleştiyse İŞLENENLER'e taşınır.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Sem.PolisVakfi;
using Sem.Rapor;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Sem.Rapor
{
    // RaporMetin'in özel yardımcılarına bu dosyadan erişim (davranışı değişmez)
    public static partial class RaporMetin
    {
        internal static byte[] DondurAc(byte[] resim, RotateFlipType aci) => Dondur(resim, aci);
        internal static byte[] CcittAc(IPdfImage r, byte[] ham) => Ccitt(r, ham);
    }
}

namespace Sem.Yonetici
{
    class PvSayfaSonuc
    {
        public int No;
        public PvSayfaTani Tani = new PvSayfaTani();
        /// <summary>Dik duracak şekilde döndürülmüş sayfa resmi (JPEG ya da PNG).</summary>
        public byte[] Resim;
        public string Hata = "";
        public bool Onayli;           // zayıf eşleşme kullanıcı onayıyla yazılabilir
        public bool Yazilabilir => Hata == "" && Resim != null && Tani.Tam && (!Tani.Zayif || Onayli);
        public string Etiket => Tani.Ogrenci == null ? "?" : Tani.Ogrenci.Ad + " · " + (Tani.Ay != "" ? PvMantik.AyAdi(Tani.Ay) : "ay ?") + " · " + (Tani.Tur == null ? "tür ?" : PvMantik.TurAdi(Tani.Tur.Value));
    }

    static class PvBepAyirici
    {
        public static string ListeDosyasi(string kok)
        {
            try { return Directory.GetFiles(kok, "EVDE DESTEK*.xlsx").Where(f => !Path.GetFileName(f).StartsWith("~$")).OrderBy(f => f).FirstOrDefault(); }
            catch { return null; }
        }

        static byte[] EnBuyukResim(Page sayfa)
        {
            IPdfImage en = null; long enAlan = 0;
            foreach (var r in sayfa.GetImages())
            {
                long alan = (long)r.WidthInSamples * r.HeightInSamples;
                if (r.WidthInSamples < 600 || r.HeightInSamples < 600 || alan <= enAlan) continue;
                en = r; enAlan = alan;
            }
            if (en == null) return null;
            var ham = en.RawBytes.ToArray();
            var sozluk = en.ImageDictionary?.ToString() ?? "";
            if (ham.Length > 3 && ham[0] == 0xFF && ham[1] == 0xD8) return ham;
            if (sozluk.Contains("CCITTFaxDecode")) { var tif = RaporMetin.CcittAc(en, ham); if (tif != null) return tif; }
            byte[] png; if (en.TryGetPng(out png)) return png;
            return null;
        }

        static int Puan(PvSayfaTani t) => (t.Tur != null ? 2 : 0) + (t.Ogrenci != null ? 3 : 0) + (t.Ay != "" ? 1 : 0) + (t.Ogrenci != null && !t.Zayif ? 1 : 0) + (t.Sorun == "" ? 1 : 0);

        /// <summary>
        /// Her sayfa: en büyük resim (tarama) 4 yönde okunur, en anlamlı sonucu veren yön alınır (yan yatık sayfalar dikleşir).
        /// Hiçbir dosya yazılmaz. Okunamayan sayfa Hata ile işaretlenir, tahmin edilmez.
        /// </summary>
        public static async Task<List<PvSayfaSonuc>> Oku(string pdfYolu, IList<PvKisi> kisiler, Action<int, int> ilerleme)
        {
            var liste = new List<PvSayfaSonuc>();
            if (!RaporMetin.OcrVar) throw new Exception("Bu bilgisayarda Windows metin tanıma (OCR) bulunamadı. Ayarlar > Zaman ve dil > Dil bölümünden Türkçe'yi ekleyin.");
            var pdf = File.ReadAllBytes(pdfYolu);
            var resimler = new List<byte[]>();
            using (var d = PdfDocument.Open(pdf, new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true }))
                foreach (var p in d.GetPages()) resimler.Add(EnBuyukResim(p));
            for (int i = 0; i < resimler.Count; i++)
            {
                ilerleme?.Invoke(i + 1, resimler.Count);
                var s = new PvSayfaSonuc { No = i + 1 };
                liste.Add(s);
                var ham = resimler[i];
                if (ham == null) { s.Hata = "sayfada okunacak resim yok"; continue; }
                int enPuan = -1;
                foreach (var aci in new[] { RotateFlipType.RotateNoneFlipNone, RotateFlipType.Rotate90FlipNone, RotateFlipType.Rotate270FlipNone, RotateFlipType.Rotate180FlipNone })
                {
                    byte[] aday = aci == RotateFlipType.RotateNoneFlipNone ? ham : RaporMetin.DondurAc(ham, aci);
                    if (aday == null) continue;
                    PvSayfaTani t;
                    try { t = PvBepTani.Tani(await RaporMetin.Ocr(aday, 3000), kisiler); }
                    catch (Exception e) { s.Hata = "metin tanıma: " + e.Message; break; }
                    int puan = Puan(t);
                    if (puan > enPuan) { enPuan = puan; s.Tani = t; s.Resim = aday; s.Hata = ""; }
                    if (t.Otomatik) break; // net okundu, diğer yönler denenmez
                }
                if (s.Resim == null && s.Hata == "") s.Hata = "sayfa okunamadı";
            }
            return liste;
        }

        public class YazimSonucu
        {
            public List<string> Yazilan = new List<string>(), Atlanan = new List<string>();
            public bool Hepsi;   // PDF'teki her sayfa yerleşti
        }

        static string Ad(string s) => string.Join(" ", PvMantik.Sadelestir(s ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));

        /// <summary>
        /// Yazılabilir sayfaları (öğrenci, ay, tür) gruplarına ayırıp ÖĞRENCİ\YIL\YIL-AA\"2 BEP VAKIF.pdf" / "3 BEP MEB.pdf" olarak yazar.
        /// Var olan dosyaya dokunulmaz. Hepsi yazıldıysa asıl PDF kok\CLAUDE\İŞLENENLER klasörüne taşınır.
        /// </summary>
        public static YazimSonucu Yaz(string kok, string kaynakPdf, List<PvSayfaSonuc> sayfalar)
        {
            var r = new YazimSonucu();
            var tarama = PvMantik.Tara(kok);
            var gruplar = sayfalar.Where(s => s.Yazilabilir).GroupBy(s => new { tc = s.Tani.Ogrenci.Tc, ay = s.Tani.Ay, tur = s.Tani.Tur.Value });
            int yerlesen = 0;
            foreach (var g in gruplar)
            {
                var ilk = g.First(); var kisi = ilk.Tani.Ogrenci;
                var o = tarama.Ogrenciler.FirstOrDefault(x => Ad(x.Ad) == Ad(kisi.Ad));
                if (o == null) { r.Atlanan.Add(kisi.Ad + ": öğrenci klasörü bulunamadı"); continue; }
                string ayKlasoru = Path.Combine(o.Klasor, g.Key.ay.Substring(0, 4), g.Key.ay);
                string dosya = Path.Combine(ayKlasoru, g.Key.tur == PvTur.BepVakif ? "2 BEP VAKIF.pdf" : "3 BEP MEB.pdf");
                string etiket = o.Ad + " · " + PvMantik.AyAdi(g.Key.ay) + " · " + PvMantik.TurAdi(g.Key.tur);
                if (File.Exists(dosya)) { r.Atlanan.Add(etiket + ": dosya zaten var, üzerine yazılmadı"); continue; }
                try
                {
                    Directory.CreateDirectory(ayKlasoru);
                    var pdf = RaporMetin.ResimlerdenPdf(g.OrderBy(x => x.No).Select(x => x.Resim));
                    var gecici = dosya + ".tmp"; File.WriteAllBytes(gecici, pdf); File.Move(gecici, dosya);
                    r.Yazilan.Add(etiket + " (" + g.Count() + " sayfa, " + (pdf.Length / 1024) + " KB" + (pdf.Length > PvMantik.EnCokBayt ? ", 2 MB ÜSTÜ" : "") + ")");
                    yerlesen += g.Count();
                }
                catch (Exception e) { r.Atlanan.Add(etiket + ": yazılamadı (" + e.Message + ")"); }
            }
            r.Hepsi = yerlesen == sayfalar.Count && r.Atlanan.Count == 0;
            if (r.Hepsi)
            {
                try
                {
                    var hedefKlasor = Path.Combine(kok, "CLAUDE", "İŞLENENLER"); Directory.CreateDirectory(hedefKlasor);
                    var hedef = Path.Combine(hedefKlasor, Path.GetFileName(kaynakPdf));
                    if (File.Exists(hedef)) hedef = Path.Combine(hedefKlasor, Path.GetFileNameWithoutExtension(kaynakPdf) + " " + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".pdf");
                    File.Move(kaynakPdf, hedef);
                }
                catch (Exception e) { r.Atlanan.Add("Asıl PDF İŞLENENLER'e taşınamadı: " + e.Message); }
            }
            return r;
        }
    }
}
