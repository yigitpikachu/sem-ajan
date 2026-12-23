// Ölçülü cam görünümü: pencere başlığında ve yan menüde yumuşak ışık, düğmelerde ince parlama, açılır menüde arkadaki
// görüntünün bulanık hâli. Yazı her zaman neredeyse beyaz bir yüzeyde durur; renkler ve okunurluk değişmez.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace Sem.Arayuz
{
    static class Cam
    {
        static readonly Color Isik = Color.FromArgb(0xE3, 0xEF, 0xF8), YanUst = Color.FromArgb(0xE4, 0xEF, 0xF8), YanOrta = Color.FromArgb(0xF2, 0xF6, 0xFA), YanAlt = Color.FromArgb(0xF3, 0xF1, 0xF8);

        /// <summary>Üstten gelen açık mavi ışık; boy piksel aşağıda zemine karışır. kaydir: bu yüzeyin pencere içindeki üst kenarı.</summary>
        public static void Baslik(Graphics g, int genislik, int boy, int kaydir = 0)
        {
            if (genislik <= 0 || boy - kaydir <= 0) return;
            using (var b = new LinearGradientBrush(new Rectangle(0, -kaydir - 1, genislik, boy + 2), Isik, Renk.Zemin, LinearGradientMode.Vertical))
                g.FillRectangle(b, 0, 0, genislik, boy - kaydir);
        }

        /// <summary>Yan menünün zemini: üstte açık mavi, altta çok hafif eflatun.</summary>
        public static void Yan(Graphics g, Rectangle r)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (var b = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2), YanUst, YanAlt, LinearGradientMode.Vertical))
            {
                b.InterpolationColors = new ColorBlend { Colors = new[] { YanUst, YanOrta, YanAlt }, Positions = new[] { 0f, 0.45f, 1f } };
                g.FillRectangle(b, r);
            }
        }

        /// <summary>Renkli dolgu (ana düğme): üstte biraz açık, altta biraz koyu; içeride ince ışık çizgisi.</summary>
        public static void Renkli(Graphics g, RectangleF r, float yaricap, Color c)
        {
            using (var p = Tema.Yuvarlak(r, yaricap))
            {
                using (var b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), Renk.Karistir(c, Color.White, 0.13), Renk.Karistir(c, Color.Black, 0.05), LinearGradientMode.Vertical)) g.FillPath(b, p);
                using (var pen = new Pen(Color.FromArgb(120, Renk.Karistir(c, Color.Black, 0.28)))) g.DrawPath(pen, p);
            }
            IcIsik(g, r, yaricap, 105);
        }

        /// <summary>Beyaz cam yüzey (ikincil düğme, seçili bölme): çok hafif geçiş ve ince kenar.</summary>
        public static void Beyaz(Graphics g, RectangleF r, float yaricap, Color ust, Color kenar, bool golge = false)
        {
            if (golge) using (var p = Tema.Yuvarlak(new RectangleF(r.X, r.Y + 1, r.Width, r.Height), yaricap)) using (var b = new SolidBrush(Color.FromArgb(20, 16, 40, 64))) g.FillPath(b, p);
            using (var p = Tema.Yuvarlak(r, yaricap))
            {
                using (var b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), ust, Renk.Karistir(ust, Color.FromArgb(0xD6, 0xE4, 0xF0), 0.22), LinearGradientMode.Vertical)) g.FillPath(b, p);
                using (var pen = new Pen(kenar)) g.DrawPath(pen, p);
            }
            IcIsik(g, r, yaricap, 200);
        }

        /// <summary>Üst kenarın hemen içinde, aşağı doğru kaybolan ışık çizgisi.</summary>
        static void IcIsik(Graphics g, RectangleF r, float yaricap, int alfa)
        {
            var ic = RectangleF.Inflate(r, -1, -1); if (ic.Width < 4 || ic.Height < 6) return;
            using (var p = Tema.Yuvarlak(ic, Math.Max(1, yaricap - 1)))
            using (var b = new LinearGradientBrush(new RectangleF(ic.X - 1, ic.Y - 1, ic.Width + 2, ic.Height + 2), Color.FromArgb(alfa, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Vertical))
            {
                b.InterpolationColors = new ColorBlend { Colors = new[] { Color.FromArgb(alfa, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255) }, Positions = new[] { 0f, 0.5f, 1f } };
                using (var pen = new Pen(b)) g.DrawPath(pen, p);
            }
        }

        // ---------------------------------------------------------------- Buzlu arka plan (yalnız kısa süre açık kalan menüler)
        /// <summary>Önizlemede gerçek ekran okunmaz; menünün arkasındaki görüntüyü sahne verir.</summary>
        internal static Func<Rectangle, Bitmap> OnizlemeArka;
        static readonly bool onizleme = Environment.GetEnvironmentVariable("SEM_ONIZLEME") == "1";

        /// <summary>Menünün altında kalan ekran parçasının bulanık, beyaza çekilmiş kopyası. Alınamazsa null: menü düz beyaz kalır.
        /// Görüntü yalnız bellekte durur, menü kapanınca silinir.</summary>
        public static Bitmap Arka(Rectangle ekran)
        {
            if (ekran.Width < 8 || ekran.Height < 8) return null;
            try
            {
                using (var ham = onizleme ? OnizlemeArka?.Invoke(ekran) : EkranParcasi(ekran)) return ham == null ? null : Bulanik(ham, ekran.Size);
            }
            catch { return null; } // kilit ekranı, uzak oturum
        }
        static Bitmap EkranParcasi(Rectangle r)
        {
            var b = new Bitmap(r.Width, r.Height, PixelFormat.Format24bppRgb);
            try { using (var g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, r.Size); return b; } catch { b.Dispose(); throw; }
        }
        static Bitmap Bulanik(Bitmap ham, Size boyut)
        {
            // Çok küçültüp geri büyütmek yumuşak bir bulanıklık verir (GDI+'ta bulanıklaştırma yok)
            int kw = Math.Max(3, boyut.Width / Tema.S(22)), kh = Math.Max(3, boyut.Height / Tema.S(22));
            var son = new Bitmap(boyut.Width, boyut.Height, PixelFormat.Format24bppRgb);
            using (var ara = new Bitmap(kw * 4, kh * 4, PixelFormat.Format24bppRgb)) using (var kucuk = new Bitmap(kw, kh, PixelFormat.Format24bppRgb))
            using (var ia = new ImageAttributes())
            {
                ia.SetWrapMode(WrapMode.TileFlipXY);
                void Ciz(Image k, Bitmap h) { using (var g = Graphics.FromImage(h)) { g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = PixelOffsetMode.Half; g.DrawImage(k, new Rectangle(Point.Empty, h.Size), 0, 0, k.Width, k.Height, GraphicsUnit.Pixel, ia); } }
                Ciz(ham, ara); Ciz(ara, kucuk); Ciz(kucuk, son);
                using (var g = Graphics.FromImage(son)) using (var b = new LinearGradientBrush(new Rectangle(0, -1, boyut.Width, boyut.Height + 2), Color.FromArgb(226, 255, 255, 255), Color.FromArgb(206, 250, 252, 255), LinearGradientMode.Vertical))
                    g.FillRectangle(b, 0, 0, boyut.Width, boyut.Height);
            }
            return son;
        }
    }

    /// <summary>Yuvarlak köşeli beyaz kart; <see cref="BasH"/> piksellik başlık şeridi hafif mavi cam. İçindeki denetimler beyaz zeminde durur.</summary>
    class CamKart : Panel
    {
        public int BasH;
        public CamKart() { BackColor = Renk.Yuzey; SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics; using (var b = new SolidBrush(Parent?.BackColor ?? Renk.Zemin)) g.FillRectangle(b, ClientRectangle);
            Tema.Kaliteli(g); var r = new RectangleF(.5f, .5f, Width - 1, Height - 1);
            using (var p = Tema.Yuvarlak(r, Tema.S(Olcu.KartYaricap)))
            {
                using (var b = new SolidBrush(Renk.Yuzey)) g.FillPath(b, p);
                if (BasH > 0)
                {
                    var eski = g.Clip; g.SetClip(new RectangleF(0, 0, Width, BasH), CombineMode.Intersect);
                    using (var b = new LinearGradientBrush(new Rectangle(0, -1, Width, BasH + 2), Color.FromArgb(0xE9, 0xF2, 0xF9), Color.FromArgb(0xF5, 0xF9, 0xFC), LinearGradientMode.Vertical)) g.FillPath(b, p);
                    g.Clip = eski; Tema.Ayrac(g, 1, Width - 1, BasH);
                }
                using (var pen = new Pen(Color.FromArgb(0xD6, 0xDE, 0xE6))) g.DrawPath(pen, p);
            }
        }
    }

    /// <summary>Çift tamponlu panel; zemini cam ışığıyla boyanır (yan menü, araç çubuğu, başlıksız pencerelerin içeriği).</summary>
    class CamPanel : Panel
    {
        /// <summary>true: yan menü geçişi. Değilse <see cref="Boy"/> piksele kadar üst ışık.</summary>
        public bool YanMenu; public int Boy, Kaydir;
        public CamPanel() { SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            if (YanMenu) Cam.Yan(e.Graphics, ClientRectangle); else if (Boy > 0) Cam.Baslik(e.Graphics, Width, Boy, Kaydir);
        }
    }
}
