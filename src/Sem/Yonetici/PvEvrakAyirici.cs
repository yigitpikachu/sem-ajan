// Polis Vakfı "Evrak ekle": seçilen klasördeki (ya da dosyalardaki) BEP, bordro ve faturaları tanıyıp
// ÖĞRENCİ\YIL\YIL-AA klasörüne yerleştirir. Metni olmayan sayfalar Windows yerel OCR ile okunur.
// Okuma ve yazma ayrıdır: önce Oku (hiçbir şey yazmaz), kullanıcı sonucu görüp onaylar, sonra Yaz.
// Var olan dosyanın üzerine yazılmaz; asıl dosya yalnız CLAUDE klasöründeyse ve bütün sayfaları yerleştiyse İŞLENENLER'e taşınır.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Sem.PolisVakfi;
using Sem.Rapor;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using UglyToad.PdfPig.Writer;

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
        public string Kaynak = "";    // dosya yolu
        public int No = 1, Toplam = 1; // dosyadaki sayfa ve sayfa sayısı
        public PvSayfaTani Tani = new PvSayfaTani();
        /// <summary>Taranmış sayfa ya da fotoğraf: dik duracak şekilde döndürülmüş resim. Metinli PDF sayfasında boş.</summary>
        public byte[] Resim;
        /// <summary>true ise kaynak dosyadaki hali dik değil, resimden yeniden yapılmalı.</summary>
        public bool Donduruldu;
        /// <summary>.xls bordronun Excel ile çevrilmiş PDF'i; klasöre bu yazılır.</summary>
        public byte[] Cevrilmis;
        public string Hata = "";
        public bool Onayli;           // zayıf eşleşme kullanıcı onayıyla yazılabilir
        public bool Yazilabilir => Hata == "" && Tani.Tam && (!Tani.Zayif || Onayli);
        public string Yer => Path.GetFileName(Kaynak) + (Toplam > 1 ? " s." + No : "");
        public string Etiket => Tani.Ogrenci == null ? "?" : Tani.Ogrenci.Ad + " · " + (Tani.Ay != "" ? PvMantik.AyAdi(Tani.Ay) : "ay ?") + " · " + (Tani.Tur == null ? "tür ?" : PvMantik.TurAdi(Tani.Tur.Value));
    }

    static class PvEvrakAyirici
    {
        public const int EnCokDosya = 200;
        static readonly string[] uzantilar = { ".pdf", ".jpg", ".jpeg", ".png", ".xls" };

        /// <summary>
        /// Klasördeki (alt klasörler dahil) evrak adayları. Zaten yerleşmiş olanlar (öğrenci yıl klasörleri), İŞLENENLER ve
        /// EVRAKLAR atlanır.
        /// </summary>
        public static List<string> Dosyalar(string kok, string klasor)
        {
            var sonuc = new List<string>();
            var yigin = new Stack<string>(); yigin.Push(klasor);
            while (yigin.Count > 0 && sonuc.Count <= EnCokDosya)
            {
                var d = yigin.Pop();
                try
                {
                    sonuc.AddRange(Directory.GetFiles(d).Where(f => uzantilar.Contains(Path.GetExtension(f).ToLowerInvariant()) && !Path.GetFileName(f).StartsWith("~$")));
                    foreach (var alt in Directory.GetDirectories(d))
                    {
                        var ad = PvMantik.Sadelestir(Path.GetFileName(alt));
                        bool kokIcinde = alt.StartsWith(kok, StringComparison.OrdinalIgnoreCase);
                        if (ad == "ISLENENLER" || ad == "KONTROL" || (kokIcinde && (ad == "EVRAKLAR" || Regex.IsMatch(ad, @"^20\d\d$")))) continue;
                        yigin.Push(alt);
                    }
                }
                catch { } // okunamayan alt klasör atlanır
            }
            return sonuc.OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        static byte[] EnBuyukResim(Page sayfa)
        {
            IPdfImage en = null; long enAlan = 0;
            foreach (var r in sayfa.GetImages())
            {
                long alan = (long)r.WidthInSamples * r.HeightInSamples;
                if (r.WidthInSamples < 500 || r.HeightInSamples < 500 || alan <= enAlan) continue;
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

        /// <summary>Resim 4 yönde okunur, en anlamlı sonucu veren yön alınır (yan yatık sayfalar dikleşir).</summary>
        static async Task ResimOku(PvSayfaSonuc s, byte[] ham, IList<PvKisi> kisiler)
        {
            int enPuan = -1;
            foreach (var aci in new[] { RotateFlipType.RotateNoneFlipNone, RotateFlipType.Rotate90FlipNone, RotateFlipType.Rotate270FlipNone, RotateFlipType.Rotate180FlipNone })
            {
                bool don = aci != RotateFlipType.RotateNoneFlipNone;
                byte[] aday = don ? RaporMetin.DondurAc(ham, aci) : ham;
                if (aday == null) continue;
                var t = PvEvrakTani.Tani(await RaporMetin.Ocr(aday, 3000), kisiler);
                int puan = Puan(t);
                if (puan > enPuan) { enPuan = puan; s.Tani = t; s.Resim = aday; s.Donduruldu = don; }
                if (t.Otomatik) break; // net okundu, diğer yönler denenmez
            }
            if (s.Resim == null) s.Hata = "okunamadı";
        }

        /// <summary>Bütün dosyaları okur; hiçbir şey yazmaz. Okunamayan sayfa Hata ile işaretlenir, tahmin edilmez.</summary>
        public static async Task<List<PvSayfaSonuc>> Oku(IList<string> dosyalar, IList<PvKisi> kisiler, Action<int, int, string> ilerleme)
        {
            var liste = new List<PvSayfaSonuc>();
            var gorulen = new HashSet<string>();
            for (int n = 0; n < dosyalar.Count; n++)
            {
                var yol = dosyalar[n];
                ilerleme?.Invoke(n + 1, dosyalar.Count, Path.GetFileName(yol));
                try
                {
                    var veri = File.ReadAllBytes(yol);
                    string ozet; using (var md5 = MD5.Create()) ozet = Convert.ToBase64String(md5.ComputeHash(veri));
                    if (!gorulen.Add(ozet)) continue; // aynı dosyanın ikinci kopyası
                    if (Path.GetExtension(yol).Equals(".xls", StringComparison.OrdinalIgnoreCase))
                    {
                        var s = new PvSayfaSonuc { Kaynak = yol }; liste.Add(s);
                        var excel = PvExcel.Cevir(yol);
                        s.Cevrilmis = excel.pdf; s.Tani = PvEvrakTani.Tani(excel.metin, kisiler);
                        continue;
                    }
                    if (!Path.GetExtension(yol).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
                    {
                        var s = new PvSayfaSonuc { Kaynak = yol }; liste.Add(s);
                        OcrGerekli();
                        await ResimOku(s, veri, kisiler);
                        s.Donduruldu = true; // fotoğraf her durumda PDF'e çevrilir
                        continue;
                    }
                    var sayfalar = new List<(string metin, byte[] resim, int aci)>();
                    using (var d = PdfDocument.Open(veri, new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true }))
                        foreach (var p in d.GetPages())
                        {
                            string metin = ""; try { metin = ContentOrderTextExtractor.GetText(p) ?? ""; } catch { }
                            bool metinli = metin.Count(char.IsLetter) >= 80;
                            sayfalar.Add((metinli ? metin : null, metinli ? null : EnBuyukResim(p), p.Rotation.Value));
                        }
                    for (int i = 0; i < sayfalar.Count; i++)
                    {
                        var s = new PvSayfaSonuc { Kaynak = yol, No = i + 1, Toplam = sayfalar.Count }; liste.Add(s);
                        if (sayfalar[i].metin != null) { s.Tani = PvEvrakTani.Tani(sayfalar[i].metin, kisiler); continue; }
                        if (sayfalar[i].resim == null) { s.Hata = "sayfada okunacak yazı ya da resim yok"; continue; }
                        OcrGerekli();
                        await ResimOku(s, sayfalar[i].resim, kisiler);
                        if (sayfalar[i].aci != 0) s.Donduruldu = true;
                    }
                }
                catch (Exception e) { liste.Add(new PvSayfaSonuc { Kaynak = yol, Hata = e.Message }); }
            }
            return liste;
        }

        static void OcrGerekli()
        {
            if (!RaporMetin.OcrVar) throw new Exception("Bu bilgisayarda Windows metin tanıma (OCR) yok. Ayarlar > Zaman ve dil > Dil bölümünden Türkçe'yi ekleyin.");
        }

        public class AdlandirmaSonucu
        {
            public int Adlanan, Ayrilan;
            public List<string> Sorun = new List<string>(), Klasorler = new List<string>();
        }

        /// <summary>
        /// Okunan dosyalara kime ait ve ne olduğuna göre ad verir; kullanıcı gözle kontrol edebilsin diye.
        /// İçinde tek belge olan dosyanın adı değişir (eski ad ADLANDIRMA.txt'ye yazılır). Birden fazla belge olan PDF'e
        /// dokunulmaz: her belge yanındaki KONTROL klasörüne ayrı adlı kopya olarak çıkar. Öğrenci klasörlerine dokunulmaz.
        /// </summary>
        public static AdlandirmaSonucu Adlandir(string kok, List<PvSayfaSonuc> sayfalar)
        {
            var r = new AdlandirmaSonucu();
            foreach (var g in sayfalar.GroupBy(s => s.Kaynak).ToList())
            {
                var yol = g.Key;
                if (PvEk.Yerlesmis(kok, yol)) continue;
                try
                {
                    var klasor = Path.GetDirectoryName(yol); var eski = Path.GetFileName(yol);
                    var adlar = g.Select(s => s.Hata == "" ? PvEk.DosyaAdi(s.Tani) : "").ToList();
                    if (adlar.Distinct().Count() == 1)
                    {
                        var govde = adlar[0];
                        var simdiki = Path.GetFileNameWithoutExtension(yol);
                        if (govde == "") govde = simdiki.StartsWith("TANINAMADI - ") ? simdiki : "TANINAMADI - " + simdiki;
                        if (simdiki == govde || Regex.IsMatch(simdiki, "^" + Regex.Escape(govde) + @" \(\d+\)$")) continue;
                        var hedef = BosAd(klasor, govde, Path.GetExtension(yol).ToLowerInvariant());
                        File.Move(yol, hedef);
                        foreach (var s in g) s.Kaynak = hedef;
                        r.Adlanan++;
                        try { File.AppendAllText(Path.Combine(klasor, "ADLANDIRMA.txt"), eski + "  ->  " + Path.GetFileName(hedef) + Environment.NewLine); } catch { }
                    }
                    else
                    {
                        var kontrol = Path.Combine(klasor, "KONTROL"); Directory.CreateDirectory(kontrol);
                        var parcalar = g.GroupBy(s => { var a = s.Hata == "" ? PvEk.DosyaAdi(s.Tani) : ""; return a != "" ? a : "TANINAMADI - " + Path.GetFileNameWithoutExtension(yol) + " s." + s.No; });
                        foreach (var p in parcalar)
                        {
                            try
                            {
                                var pdf = PdfYap(p.OrderBy(x => x.No).ToList());
                                // Aynı kopya varsa (ikinci kez çalıştırma) yeniden yazılmaz
                                if (Directory.GetFiles(kontrol, p.Key + "*.pdf").Any(f => new FileInfo(f).Length == pdf.Length)) continue;
                                File.WriteAllBytes(BosAd(kontrol, p.Key, ".pdf"), pdf); r.Ayrilan++;
                            }
                            catch (Exception e) { r.Sorun.Add(eski + " s." + p.First().No + ": kopya çıkarılamadı (" + e.Message + ")"); }
                        }
                    }
                    if (!r.Klasorler.Contains(klasor)) r.Klasorler.Add(klasor);
                }
                catch (Exception e) { r.Sorun.Add(Path.GetFileName(yol) + ": adlandırılamadı (" + e.Message + ")"); }
            }
            return r;
        }

        static string BosAd(string klasor, string govde, string uzanti)
        {
            var hedef = Path.Combine(klasor, govde + uzanti);
            for (int i = 2; File.Exists(hedef); i++) hedef = Path.Combine(klasor, govde + " (" + i + ")" + uzanti);
            return hedef;
        }

        public class YazimSonucu
        {
            public List<string> Yazilan = new List<string>(), Atlanan = new List<string>();
            public int Tasinan;
        }

        static string Ad(string s) => string.Join(" ", PvMantik.Sadelestir(s ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));

        static byte[] PdfYap(List<PvSayfaSonuc> g)
        {
            var ilk = g[0];
            if (ilk.Cevrilmis != null) return ilk.Cevrilmis;
            bool tekKaynak = g.All(x => x.Kaynak == ilk.Kaynak);
            // Dosyanın tamamı tek belgeyse ve dik duruyorsa olduğu gibi kopyalanır (kalite ve metin korunur)
            if (tekKaynak && g.Count == ilk.Toplam && !g.Any(x => x.Donduruldu))
            {
                var veri = File.ReadAllBytes(ilk.Kaynak);
                if (veri.Length <= PvMantik.EnCokBayt || g.Any(x => x.Resim == null)) return veri;
            }
            if (g.All(x => x.Resim != null)) return RaporMetin.ResimlerdenPdf(g.Select(x => x.Resim));
            if (!tekKaynak || g.Any(x => x.Donduruldu)) throw new Exception("metinli ve taranmış sayfalar karışık, elle ayırın");
            using (var d = PdfDocument.Open(File.ReadAllBytes(ilk.Kaynak), new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true }))
            {
                var b = new PdfDocumentBuilder();
                foreach (var s in g) b.AddPage(d, s.No);
                return b.Build();
            }
        }

        public static YazimSonucu Yaz(string kok, List<PvSayfaSonuc> sayfalar)
        {
            var r = new YazimSonucu();
            var tarama = PvMantik.Tara(kok);
            var yerlesen = new HashSet<PvSayfaSonuc>();
            var gruplar = sayfalar.Where(s => s.Yazilabilir).GroupBy(s => new { tc = s.Tani.Ogrenci.Tc, ay = s.Tani.Ay, tur = s.Tani.Tur.Value });
            foreach (var g in gruplar)
            {
                var kisi = g.First().Tani.Ogrenci; var tur = g.Key.tur;
                string etiket = kisi.Ad + " · " + PvMantik.AyAdi(g.Key.ay) + " · " + PvMantik.TurAdi(tur);
                var o = tarama.Ogrenciler.FirstOrDefault(x => Ad(x.Ad) == Ad(kisi.Ad));
                if (o == null) { r.Atlanan.Add(etiket + ": öğrenci klasörü bulunamadı"); continue; }
                string ayKlasoru = Path.Combine(o.Klasor, g.Key.ay.Substring(0, 4), g.Key.ay);
                string dosya = Path.Combine(ayKlasoru, (int)tur + " " + PvMantik.TurAdi(tur) + ".pdf");
                var ay = o.Ay(g.Key.ay);
                // Elle konmuş .xls ya da fotoğraf varken PDF'i yine yazılır (siteye PDF gerekir)
                List<PvDosya> onceki;
                if (File.Exists(dosya) || (ay != null && ay.Dosyalar.TryGetValue(tur, out onceki) && onceki.Any(x => x.Pdf))) { r.Atlanan.Add(etiket + ": bu ay için zaten var"); continue; }
                bool bep = tur == PvTur.BepVakif || tur == PvTur.BepMeb;
                if (!bep && g.Select(x => x.Kaynak).Distinct().Count() > 1)
                { r.Atlanan.Add(etiket + ": birden fazla farklı dosya var (" + string.Join(", ", g.Select(x => x.Yer)) + "), doğru olanı seçip tek ekleyin"); continue; }
                try
                {
                    var pdf = PdfYap(g.OrderBy(x => x.Kaynak).ThenBy(x => x.No).ToList());
                    Directory.CreateDirectory(ayKlasoru);
                    var gecici = dosya + ".tmp"; File.WriteAllBytes(gecici, pdf); File.Move(gecici, dosya);
                    r.Yazilan.Add(etiket + (pdf.Length > PvMantik.EnCokBayt ? " (2 MB ÜSTÜ)" : ""));
                    foreach (var s in g) yerlesen.Add(s);
                }
                catch (Exception e) { r.Atlanan.Add(etiket + ": yazılamadı (" + e.Message + ")"); }
            }
            var gelen = Path.Combine(kok, "CLAUDE") + Path.DirectorySeparatorChar;
            foreach (var k in sayfalar.GroupBy(s => s.Kaynak))
            {
                if (!k.Key.StartsWith(gelen, StringComparison.OrdinalIgnoreCase) || !k.All(yerlesen.Contains)) continue;
                try
                {
                    var hedefKlasor = Path.Combine(gelen, "İŞLENENLER"); Directory.CreateDirectory(hedefKlasor);
                    var hedef = Path.Combine(hedefKlasor, Path.GetFileName(k.Key));
                    if (File.Exists(hedef)) hedef = Path.Combine(hedefKlasor, Path.GetFileNameWithoutExtension(k.Key) + " " + DateTime.Now.ToString("yyyyMMdd-HHmmss") + Path.GetExtension(k.Key));
                    File.Move(k.Key, hedef); r.Tasinan++;
                }
                catch (Exception e) { r.Atlanan.Add(Path.GetFileName(k.Key) + ": İŞLENENLER'e taşınamadı (" + e.Message + ")"); }
            }
            return r;
        }
    }
}
