using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using Sem.Ajan;
using Sem.Ortak;
using UglyToad.PdfPig;

namespace Sem.Rapor
{
    /// <summary>
    /// Öğrenci fotoğrafı (1.9.17): ÇÖZGER / RAM raporlarının ilk sayfasının sağ üstünde gömülü duran vesikalık.
    /// Rapor bilgisayarı fotoğrafı ilk istendiğinde PDF'ten bir kez çıkarır ve veri klasöründe saklar (foto\id.jpg);
    /// bulunamayan raporlar için "id.yok" işareti bırakır, bir daha denemez. Fotoğraf dışarı gönderilmez,
    /// yalnız Raporlar penceresine (rapor izniyle) verilir.
    /// </summary>
    public static partial class RaporArsivi
    {
        static string FotoKlasor => Path.Combine(Veri, "foto");
        static readonly object fotoKilit = new object();

        /// <summary>RAPOR_FOTO: verilen raporlardan (öğrencinin raporları, en yenisi önce) fotoğrafı olan ilkinin fotoğrafı.</summary>
        static Mesaj FotoVer(string idler)
        {
            var r = Mesaj.Basari();
            foreach (var id in (idler ?? "").Split(',').Select(x => x.Trim()).Where(x => x != "").Take(8))
            {
                RaporKayit k; lock (kilit) k = dizin.FirstOrDefault(x => x.Id == id);
                if (k == null || (k.Durum != "guncel" && k.Durum != "eski")) continue;
                var f = Foto(k);
                if (f != null) { r.Veri = f; r["id"] = k.Id; return r; }
            }
            return r;
        }

        static byte[] Foto(RaporKayit k)
        {
            if (string.IsNullOrEmpty(k.Id) || k.Id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
            var jpg = Path.Combine(FotoKlasor, k.Id + ".jpg");
            var yok = Path.Combine(FotoKlasor, k.Id + ".yok");
            lock (fotoKilit)
            {
                try
                {
                    if (File.Exists(jpg)) return File.ReadAllBytes(jpg);
                    if (File.Exists(yok)) return null;
                    var (ad, veri) = DosyaOku(k);
                    if (veri == null) return null; // dosya şu an yok: işaret bırakılmaz, sonra yeniden denenir
                    byte[] foto = null;
                    if (veri.Length > 4 && veri[0] == '%' && veri[1] == 'P' && veri[2] == 'D' && veri[3] == 'F')
                        try { foto = RaporMetin.FotoCikar(veri); } catch (Exception e) { Gunluk("Fotoğraf çıkarılamadı (" + k.Id + "): " + e.Message); }
                    Directory.CreateDirectory(FotoKlasor);
                    if (foto == null) { File.WriteAllText(yok, ""); return null; }
                    File.WriteAllBytes(jpg + ".tmp", foto);
                    if (File.Exists(jpg)) File.Delete(jpg);
                    File.Move(jpg + ".tmp", jpg);
                    return foto;
                }
                catch (Exception e) { Gunluk("Fotoğraf: " + e.Message); return null; }
            }
        }
    }

    public static partial class RaporMetin
    {
        /// <summary>
        /// İlk sayfanın sağ üst bölgesindeki vesikalık fotoğraf (JPEG). Logo, karekod, barkod ve taranmış sayfa resmi
        /// boyut, oran ve renk dağılımına bakılarak elenir; emin olunamazsa null (yanlış resim gösterilmez).
        /// </summary>
        public static byte[] FotoCikar(byte[] pdf)
        {
            using (var d = PdfDocument.Open(pdf, new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true }))
            {
                if (d.NumberOfPages < 1) return null;
                var p = d.GetPage(1);
                double W = p.Width, H = p.Height;
                Bitmap enIyi = null; double enAlan = 0;
                try
                {
                    foreach (var r in p.GetImages())
                    {
                        var b = r.BoundingBox;
                        double bw = b.Width, bh = b.Height, cx = b.Left + bw / 2, cy = b.Bottom + bh / 2;
                        if (b.Left < -2 || b.Right > W + 2 || b.Bottom < -2 || b.Top > H + 2) continue;  // sayfa dışında
                        if (cx < W * 0.55 || cy < H * 0.62) continue;                                     // sağ üst değil
                        if (bw < 28 || bh < 28 || bw > W * 0.35 || bh > H * 0.3) continue;                // çok küçük / sayfa resmi
                        double oran = bw / bh;
                        if (oran < 0.55 || oran > 1.6) continue;                                          // barkod, şerit
                        if (r.WidthInSamples < 48 || r.HeightInSamples < 48) continue;
                        if (bw * bh <= enAlan) continue;
                        var bmp = Ac(r);
                        if (bmp == null || !FotografMi(bmp)) { bmp?.Dispose(); continue; }
                        enIyi?.Dispose(); enIyi = bmp; enAlan = bw * bh;
                    }
                    if (enIyi == null) return null;
                    return Jpeg(enIyi);
                }
                finally { enIyi?.Dispose(); }
            }
        }

        static Bitmap Ac(UglyToad.PdfPig.Content.IPdfImage r)
        {
            try
            {
                var ham = r.RawBytes.ToArray();
                byte[] veri = ham.Length > 3 && ham[0] == 0xFF && ham[1] == 0xD8 ? ham : r.TryGetPng(out var png) ? png : null;
                if (veri == null) return null;
                using (var ms = new MemoryStream(veri))
                using (var img = Image.FromStream(ms))
                {
                    // 24 bit'e çizilir: CMYK / gri / paletli resimler de düzgün görünür
                    var bmp = new Bitmap(img.Width, img.Height, PixelFormat.Format24bppRgb);
                    using (var g = Graphics.FromImage(bmp)) { g.Clear(Color.White); g.DrawImage(img, 0, 0, img.Width, img.Height); }
                    return bmp;
                }
            }
            catch { return null; }
        }

        /// <summary>Logo / karekod / düz renk değil: ton çeşitliliği yeterli, beyaz zemin baskın değil.</summary>
        static bool FotografMi(Bitmap b)
        {
            using (var k = new Bitmap(24, 24, PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(k)) { g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.DrawImage(b, 0, 0, 24, 24); }
                var l = new List<double>(); int beyaz = 0, siyah = 0;
                for (int y = 0; y < 24; y++)
                    for (int x = 0; x < 24; x++)
                    {
                        var c = k.GetPixel(x, y);
                        double v = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B; l.Add(v);
                        if (v > 240) beyaz++; else if (v < 15) siyah++;
                    }
                double ort = l.Average(), sapma = Math.Sqrt(l.Average(v => (v - ort) * (v - ort)));
                var farkli = l.Select(v => (int)(v / 16)).Distinct().Count();
                return sapma > 30 && farkli >= 6 && beyaz < 576 * 0.55 && beyaz + siyah < 576 * 0.7;
            }
        }

        static byte[] Jpeg(Bitmap b)
        {
            // Çok büyükse 480 piksele küçültülür (rapor fotoğrafları zaten küçüktür, büyütülmez)
            double o = Math.Min(1.0, 480.0 / Math.Max(b.Width, b.Height));
            int w = Math.Max(1, (int)Math.Round(b.Width * o)), h = Math.Max(1, (int)Math.Round(b.Height * o));
            using (var s = o < 1 ? new Bitmap(w, h, PixelFormat.Format24bppRgb) : null)
            {
                if (s != null) using (var g = Graphics.FromImage(s)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.DrawImage(b, 0, 0, w, h); }
                var kod = ImageCodecInfo.GetImageEncoders().First(e => e.FormatID == ImageFormat.Jpeg.Guid);
                var p = new EncoderParameters(1); p.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 94L);
                using (var ms = new MemoryStream()) { (s ?? b).Save(ms, kod, p); return ms.ToArray(); }
            }
        }
    }
}
