using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using UglyToad.PdfPig.Tokens;
using UglyToad.PdfPig.Writer;

namespace Sem.Rapor
{
    /// <summary>PDF'ten metin, fotoğraftan OCR (Windows'un kendi metin tanıması) ve fotoğrafları tek PDF'te birleştirme.</summary>
    public static partial class RaporMetin
    {
        /// <summary>PDF okuma sonucu: metin, OCR kullanıldı mı, okunamayan sayfa resmi varsa açıklaması.</summary>
        public class PdfSonuc { public string Metin = ""; public bool Ocr; public string Sorun = ""; }

        /// <summary>
        /// PDF'in metni. Metni az olan sayfalar (taranmış ya da kapağı yazılı, içi taranmış PDF) ilk 6 sayfaya kadar OCR ile okunur.
        /// CCITT (faks) sıkıştırmalı taramalar TIFF'e sarılıp okunur; JBIG2 / JPEG2000 okunamazsa Sorun dolar (sessizce atlanmaz).
        /// </summary>
        public static async Task<PdfSonuc> PdfOku(byte[] pdf)
        {
            var sonuc = new PdfSonuc();
            var sb = new StringBuilder();
            var okunamayan = new List<string>();
            var sayfalar = new List<(string metin, List<byte[]> resimler)>();
            using (var d = PdfDocument.Open(pdf, new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true }))
            {
                foreach (var p in d.GetPages())
                {
                    string t = "";
                    try { t = ContentOrderTextExtractor.GetText(p) ?? ""; } catch { }
                    var resimler = new List<byte[]>();
                    if (p.Number <= 6 && t.Count(char.IsLetter) < 80)
                        try
                        {
                            foreach (var r in p.GetImages())
                            {
                                if (r.WidthInSamples < 600 || r.HeightInSamples < 600) continue; // logo, imza gibi küçükler
                                var ham = r.RawBytes.ToArray();
                                var sozluk = r.ImageDictionary?.ToString() ?? "";
                                if (ham.Length > 3 && ham[0] == 0xFF && ham[1] == 0xD8) resimler.Add(ham); // JPEG olduğu gibi
                                else if (sozluk.Contains("CCITTFaxDecode") && Ccitt(r, ham) is byte[] tif) resimler.Add(tif);
                                else if (r.TryGetPng(out var png)) resimler.Add(png);
                                else okunamayan.Add(sozluk.Contains("JBIG2") ? "JBIG2" : sozluk.Contains("JPX") ? "JPEG2000" : sozluk.Contains("CCITT") ? "CCITT" : "bilinmeyen");
                            }
                        }
                        catch (Exception e) { okunamayan.Add(e.Message); }
                    sayfalar.Add((t, resimler));
                }
            }
            bool ocrHatasi = false;
            foreach (var (t, resimler) in sayfalar)
            {
                sb.AppendLine(t);
                foreach (var r in resimler)
                {
                    try { sb.AppendLine(await Ocr(r, 3000)); sonuc.Ocr = true; }
                    catch (Exception e) { if (!ocrHatasi) okunamayan.Add("metin tanıma: " + e.Message); ocrHatasi = true; }
                }
            }
            sonuc.Metin = sb.ToString();
            if (okunamayan.Count > 0 && sonuc.Metin.Count(char.IsLetter) < 120)
                sonuc.Sorun = "taranmış sayfa okunamadı (" + string.Join(", ", okunamayan.Distinct().Take(3)) + ")";
            return sonuc;
        }

        /// <summary>
        /// PDF'teki CCITT G3/G4 faks resmini GDI+'ın açabildiği tek şeritli TIFF'e sarar (Windows tarayıcılarının çoğu böyle kaydeder).
        /// </summary>
        static byte[] Ccitt(IPdfImage r, byte[] veri)
        {
            try
            {
                int k = 0, sutun = 1728, satir = 0;
                if (r.ImageDictionary.TryGet(NameToken.Create("DecodeParms"), out IToken dp) || r.ImageDictionary.TryGet(NameToken.Create("DP"), out dp))
                {
                    if (dp is ArrayToken at) dp = at.Data.OfType<DictionaryToken>().FirstOrDefault();
                    if (dp is DictionaryToken pd)
                    {
                        if (pd.TryGet(NameToken.Create("K"), out NumericToken nk)) k = nk.Int;
                        if (pd.TryGet(NameToken.Create("Columns"), out NumericToken nc)) sutun = nc.Int;
                        if (pd.TryGet(NameToken.Create("Rows"), out NumericToken nr)) satir = nr.Int;
                    }
                }
                if (satir <= 0) satir = r.HeightInSamples;
                if (sutun <= 0) sutun = r.WidthInSamples;
                var girdiler = new List<(ushort etiket, ushort tur, uint deger)>
                {
                    (256, 4, (uint)sutun), (257, 4, (uint)satir), (258, 3, 1), (259, 3, (uint)(k < 0 ? 4 : 3)), (262, 3, 0),
                    (273, 4, 0), (277, 3, 1), (278, 4, (uint)satir), (279, 4, (uint)veri.Length),
                };
                if (k >= 0) girdiler.Add((292, 4, (uint)(k > 0 ? 1 : 0)));
                int ifd = 8, veriYeri = ifd + 2 + girdiler.Count * 12 + 4;
                using (var ms = new MemoryStream())
                using (var w = new BinaryWriter(ms))
                {
                    w.Write((byte)'I'); w.Write((byte)'I'); w.Write((ushort)42); w.Write((uint)ifd);
                    w.Write((ushort)girdiler.Count);
                    foreach (var (e, t, v) in girdiler)
                    {
                        w.Write(e); w.Write(t); w.Write((uint)1);
                        var deger = e == 273 ? (uint)veriYeri : v;
                        if (t == 3) { w.Write((ushort)deger); w.Write((ushort)0); } else w.Write(deger);
                    }
                    w.Write((uint)0);
                    w.Write(veri);
                    var tif = ms.ToArray();
                    using (var dene = new MemoryStream(tif)) using (var img = Image.FromStream(dene)) { } // açılmıyorsa null
                    return tif;
                }
            }
            catch { return null; }
        }

        // ------------------------------------------------------------------ OCR
        static int ocrDurum; // 0 bilinmiyor, 1 var, -1 yok

        /// <summary>Bu bilgisayarda Windows metin tanıma (OCR) kullanılabilir mi (bir kez denenir).</summary>
        public static bool OcrVar
        {
            get
            {
                if (ocrDurum == 0)
                {
                    try { ocrDurum = RaporOcr.Hazir() ? 1 : -1; } catch { ocrDurum = -1; }
                }
                return ocrDurum == 1;
            }
        }

        /// <summary>Resmi düzeltip (boyut, gri ton) Windows OCR ile okur. Önce Türkçe, yoksa kullanıcı dili.</summary>
        public static Task<string> Ocr(byte[] resim, int enBuyuk = 2400) => Task.Run(() => RaporOcr.Oku(Hazirla(resim, enBuyuk)));

        /// <summary>
        /// Fotoğrafı okur. Önce orta çözünürlükte bir kez (sohbet fotoğraflarının çoğu burada elenir). Rapora benziyorsa ya da sonuç sınırdaysa
        /// tam çözünürlükte yeniden; yazı çok azsa ya da rapor izleri olup bilgiler eksikse yan/ters çekilmiş olabilir diye döndürerek denenir.
        /// (TC sağlama kontrolü yanlış okunan rakamı yakalar.) raporMu: metinde rapor izi var mı.
        /// </summary>
        public static async Task<(string metin, bool raporMu)> EnIyiOcr(byte[] resim)
        {
            string enIyi = await Ocr(resim, 2200); int puan = Puan(enIyi);
            bool iz = Iz(enIyi);
            if (puan >= 7) return (enIyi, true);
            if (iz || puan >= 2)
            {
                var m = await Ocr(resim, 3800); int p = Puan(m);
                if (p > puan) { enIyi = m; puan = p; }
                iz |= Iz(m);
                if (puan >= 7) return (enIyi, true);
            }
            // Döndürme: yazı çok az (yan çekilmiş belge) ya da rapor izi var ama bilgiler eksik
            if (enIyi.Count(char.IsLetter) < 60 || iz)
            {
                bool ilk = true;
                foreach (var aci in new[] { RotateFlipType.Rotate90FlipNone, RotateFlipType.Rotate270FlipNone, RotateFlipType.Rotate180FlipNone })
                {
                    byte[] d = Dondur(resim, aci); if (d == null) continue;
                    var m = await Ocr(d, 2600); int p = Puan(m);
                    bool bu = Iz(m);
                    if (p > puan) { enIyi = m; puan = p; }
                    iz |= bu;
                    if (puan >= 7) break;
                    // İlk döndürmede de hiçbir rapor izi yoksa kişisel fotoğraftır: diğer açılar denenmez
                    if (ilk && !iz) break;
                    ilk = false;
                }
            }
            return (enIyi, iz || puan >= 3);
        }

        /// <summary>Metinde rapor izi: tür başlıkları, "rapor", "kimlik", "kurul".</summary>
        static bool Iz(string metin)
        {
            var k = RaporOkuyucu.Katla(metin ?? "");
            return k.Contains("RAPOR") || k.Contains("KIMLIK") || k.Contains("KURUL") || k.Contains("COZGER") || k.Contains("GEREKSINIM") || k.Contains("REHBERLIK");
        }

        static int Puan(string metin)
        {
            var b = RaporOkuyucu.Coz(metin, true);
            return (b.TcGecerli ? 3 : 0) + (b.Tur != "" ? 2 : 0) + (b.Ad != "" ? 2 : 0) + (b.RaporTarihi != null ? 1 : 0);
        }

        static byte[] Dondur(byte[] resim, RotateFlipType aci)
        {
            try
            {
                using (var ms = new MemoryStream(resim))
                using (var img = Image.FromStream(ms))
                {
                    Yonelt(img); img.RotateFlip(aci);
                    using (var o = new MemoryStream()) { img.Save(o, ImageFormat.Png); return o.ToArray(); }
                }
            }
            catch { return null; }
        }

        /// <summary>
        /// OCR için: EXIF yönüne göre döndürür, en fazla OCR sınırına (≈4000 px) küçültür, gri tona çevirip kontrastı artırır.
        /// </summary>
        static byte[] Hazirla(byte[] resim, int enBuyuk = 3800)
        {
            try
            {
                using (var ms = new MemoryStream(resim))
                using (var src = Image.FromStream(ms))
                {
                    Yonelt(src);
                    int en = src.Width, boy = src.Height;
                    double olcek = Math.Min(1.0, (double)enBuyuk / Math.Max(en, boy));
                    if (Math.Max(en, boy) < 1400) olcek = 1400.0 / Math.Max(en, boy); // küçük fotoğrafı büyüt
                    int w = Math.Max(1, (int)(en * olcek)), h = Math.Max(1, (int)(boy * olcek));
                    using (var hedef = new Bitmap(w, h, PixelFormat.Format24bppRgb))
                    {
                        using (var g = Graphics.FromImage(hedef))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            // Gri ton + biraz kontrast
                            float k = 1.35f, t = -0.12f;
                            var cm = new ColorMatrix(new[]
                            {
                                new[] { 0.299f * k, 0.299f * k, 0.299f * k, 0, 0 },
                                new[] { 0.587f * k, 0.587f * k, 0.587f * k, 0, 0 },
                                new[] { 0.114f * k, 0.114f * k, 0.114f * k, 0, 0 },
                                new float[] { 0, 0, 0, 1, 0 },
                                new[] { t, t, t, 0, 1 },
                            });
                            using (var ia = new ImageAttributes())
                            {
                                ia.SetColorMatrix(cm);
                                g.DrawImage(src, new Rectangle(0, 0, w, h), 0, 0, en, boy, GraphicsUnit.Pixel, ia);
                            }
                        }
                        using (var o = new MemoryStream()) { hedef.Save(o, ImageFormat.Png); return o.ToArray(); }
                    }
                }
            }
            catch { return resim; }
        }

        /// <summary>Telefon fotoğrafının EXIF yönünü uygular.</summary>
        static void Yonelt(Image img)
        {
            const int YonId = 0x0112;
            if (!img.PropertyIdList.Contains(YonId)) return;
            int yon = img.GetPropertyItem(YonId).Value[0];
            var r = yon == 3 ? RotateFlipType.Rotate180FlipNone : yon == 6 ? RotateFlipType.Rotate90FlipNone : yon == 8 ? RotateFlipType.Rotate270FlipNone : RotateFlipType.RotateNoneFlipNone;
            if (r != RotateFlipType.RotateNoneFlipNone) img.RotateFlip(r);
            try { img.RemovePropertyItem(YonId); } catch { }
        }

        // ------------------------------------------------------------------ Fotoğraflardan PDF
        /// <summary>Fotoğrafları (sırayla) A4 sayfalara yerleştirip tek PDF yapar.</summary>
        public static byte[] ResimlerdenPdf(IEnumerable<byte[]> resimler)
        {
            var b = new PdfDocumentBuilder();
            foreach (var r0 in resimler)
            {
                byte[] jpg; int en, boy;
                using (var ms = new MemoryStream(r0))
                using (var img = Image.FromStream(ms))
                {
                    Yonelt(img);
                    double olcek = Math.Min(1.0, 2400.0 / Math.Max(img.Width, img.Height));
                    en = (int)(img.Width * olcek); boy = (int)(img.Height * olcek);
                    using (var bmp = new Bitmap(en, boy, PixelFormat.Format24bppRgb))
                    {
                        using (var g = Graphics.FromImage(bmp)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.Clear(Color.White); g.DrawImage(img, 0, 0, en, boy); }
                        using (var o = new MemoryStream())
                        {
                            var kod = ImageCodecInfo.GetImageEncoders().First(x => x.FormatID == ImageFormat.Jpeg.Guid);
                            using (var ep = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 82L))
                            using (var p = new EncoderParameters(1))
                            {
                                p.Param[0] = ep;
                                bmp.Save(o, kod, p); jpg = o.ToArray();
                            }
                        }
                    }
                }
                // A4: 595 x 842 pt; yatay fotoğraf yatay sayfaya
                bool yatay = en > boy;
                double sw = yatay ? 842 : 595, sh = yatay ? 595 : 842, kenar = 18;
                double s = Math.Min((sw - 2 * kenar) / en, (sh - 2 * kenar) / boy);
                double w = en * s, h = boy * s;
                var sayfa = b.AddPage(sw, sh);
                sayfa.AddJpeg(jpg, new UglyToad.PdfPig.Core.PdfRectangle((sw - w) / 2, (sh - h) / 2, (sw + w) / 2, (sh + h) / 2));
            }
            return b.Build();
        }
    }

    /// <summary>Windows OCR (WinRT) ayrı sınıfta: WinRT türleri yalnız fotoğraf okunurken yüklenir.</summary>
    static class RaporOcr
    {
        /// <summary>OCR motoru kurulabiliyor mu (dil paketi var mı).</summary>
        public static bool Hazir() =>
            (Windows.Media.Ocr.OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("tr"))
             ?? Windows.Media.Ocr.OcrEngine.TryCreateFromUserProfileLanguages()
             ?? Windows.Media.Ocr.OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("en-US"))) != null;

        public static string Oku(byte[] hazir)
        {
            var motor = Windows.Media.Ocr.OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("tr"))
                        ?? Windows.Media.Ocr.OcrEngine.TryCreateFromUserProfileLanguages()
                        ?? Windows.Media.Ocr.OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("en-US"));
            if (motor == null) throw new Exception("Bu bilgisayarda Windows metin tanıma (OCR) dili yüklü değil.");
            using (var akis = new Windows.Storage.Streams.InMemoryRandomAccessStream())
            {
                using (var w = new Windows.Storage.Streams.DataWriter(akis))
                {
                    w.WriteBytes(hazir);
                    Bekle(w.StoreAsync());
                    w.DetachStream();
                }
                akis.Seek(0);
                var coz = Bekle(Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(akis));
                using (var bmp = Bekle(coz.GetSoftwareBitmapAsync(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied)))
                {
                    var r = Bekle(motor.RecognizeAsync(bmp));
                    return string.Join("\n", r.Lines.Select(l => l.Text));
                }
            }
        }

        /// <summary>WinRT işlemini bekler (System.Runtime.WindowsRuntime olmadan).</summary>
        static T Bekle<T>(Windows.Foundation.IAsyncOperation<T> op)
        {
            var son = DateTime.Now.AddSeconds(60);
            while (op.Status == Windows.Foundation.AsyncStatus.Started)
            {
                if (DateTime.Now > son) { op.Cancel(); throw new TimeoutException("Metin tanıma zaman aşımına uğradı"); }
                System.Threading.Thread.Sleep(15);
            }
            if (op.Status == Windows.Foundation.AsyncStatus.Error) throw op.ErrorCode;
            if (op.Status == Windows.Foundation.AsyncStatus.Canceled) throw new OperationCanceledException();
            return op.GetResults();
        }
    }
}
