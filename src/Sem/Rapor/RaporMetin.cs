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
using UglyToad.PdfPig.Writer;

namespace Sem.Rapor
{
    /// <summary>PDF'ten metin, fotoğraftan OCR (Windows'un kendi metin tanıması) ve fotoğrafları tek PDF'te birleştirme.</summary>
    public static class RaporMetin
    {
        /// <summary>PDF'in metni; metin yoksa (taranmış PDF) sayfa resimleri OCR ile okunur.</summary>
        public static async Task<(string metin, bool ocr)> PdfOku(byte[] pdf)
        {
            var sb = new StringBuilder();
            var resimler = new List<byte[]>();
            using (var d = PdfDocument.Open(pdf, new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true }))
            {
                foreach (var p in d.GetPages())
                {
                    try { sb.AppendLine(ContentOrderTextExtractor.GetText(p)); } catch { }
                    if (p.Number <= 4)
                        try
                        {
                            foreach (var r in p.GetImages())
                            {
                                if (r.WidthInSamples < 600 || r.HeightInSamples < 600) continue; // logo, imza gibi küçükler
                                var ham = r.RawBytes.ToArray();
                                if (ham.Length > 3 && ham[0] == 0xFF && ham[1] == 0xD8) resimler.Add(ham); // JPEG olduğu gibi
                                else if (r.TryGetPng(out var png)) resimler.Add(png);
                            }
                        }
                        catch { }
                }
            }
            var metin = sb.ToString();
            if (metin.Count(char.IsLetter) >= 80 || resimler.Count == 0) return (metin, false);
            var ocr = new StringBuilder();
            foreach (var r in resimler) ocr.AppendLine(await Ocr(r));
            return (ocr.ToString(), true);
        }

        // ------------------------------------------------------------------ OCR
        static readonly object ocrKilit = new object();

        /// <summary>Resmi düzeltip (boyut, gri ton) Windows OCR ile okur. Önce Türkçe, yoksa kullanıcı dili.</summary>
        public static Task<string> Ocr(byte[] resim) => Task.Run(() => RaporOcr.Oku(Hazirla(resim)));

        /// <summary>
        /// Fotoğrafı okur; tür, ad ve geçerli TC birlikte çıkmadıysa yan/ters çekilmiş olabilir diye 90°, 270° ve 180° döndürüp
        /// yeniden dener, en çok bilgi veren okumayı seçer. (TC sağlama kontrolü yanlış okunan rakamı yakalar.)
        /// </summary>
        public static async Task<string> EnIyiOcr(byte[] resim)
        {
            string enIyi = await Ocr(resim); int puan = Puan(enIyi);
            if (puan >= 7) return enIyi;
            foreach (var aci in new[] { RotateFlipType.Rotate90FlipNone, RotateFlipType.Rotate270FlipNone, RotateFlipType.Rotate180FlipNone })
            {
                byte[] d = Dondur(resim, aci); if (d == null) continue;
                var m = await Ocr(d); int p = Puan(m);
                if (p > puan) { enIyi = m; puan = p; }
                if (puan >= 7) break;
            }
            return enIyi;
        }

        static int Puan(string metin)
        {
            var b = RaporOkuyucu.Coz(metin);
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
        static byte[] Hazirla(byte[] resim)
        {
            try
            {
                using (var ms = new MemoryStream(resim))
                using (var src = Image.FromStream(ms))
                {
                    Yonelt(src);
                    int en = src.Width, boy = src.Height;
                    double olcek = Math.Min(1.0, 3800.0 / Math.Max(en, boy));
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
                            var p = new EncoderParameters(1); p.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 82L);
                            bmp.Save(o, kod, p); jpg = o.ToArray();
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
        public static string Oku(byte[] hazir)
        {
            var motor = Windows.Media.Ocr.OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("tr"))
                        ?? Windows.Media.Ocr.OcrEngine.TryCreateFromUserProfileLanguages()
                        ?? Windows.Media.Ocr.OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("en-US"));
            if (motor == null) throw new Exception("Bu bilgisayarda Windows metin tanıma (OCR) dili yüklü değil.");
            var akis = new Windows.Storage.Streams.InMemoryRandomAccessStream();
            var w = new Windows.Storage.Streams.DataWriter(akis);
            w.WriteBytes(hazir);
            Bekle(w.StoreAsync());
            w.DetachStream();
            akis.Seek(0);
            var coz = Bekle(Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(akis));
            var bmp = Bekle(coz.GetSoftwareBitmapAsync(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied));
            try
            {
                var r = Bekle(motor.RecognizeAsync(bmp));
                return string.Join("\n", r.Lines.Select(l => l.Text));
            }
            finally { try { bmp.Dispose(); } catch { } try { akis.Dispose(); } catch { } }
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
