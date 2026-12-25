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
        static Color Sec(int acik, int koyu) { int c = Renk.KoyuMu ? koyu : acik; return Color.FromArgb(c >> 16 & 255, c >> 8 & 255, c & 255); }
        static Color Isik(Color zemin) => Renk.KoyuMu ? Renk.Karistir(zemin, Color.FromArgb(0x3F, 0x55, 0x68), 0.22) : Color.FromArgb(0xE3, 0xEF, 0xF8);
        static Color YanUst => Sec(0xE4EFF8, 0x1C2126);
        static Color YanOrta => Sec(0xF2F6FA, 0x191B1D);
        static Color YanAlt => Sec(0xF3F1F8, 0x1A1A1E);
        /// <summary>Yan menüde seçili satırın kenarı.</summary>
        public static Color SeciliKenar => Sec(0xD3DDE7, 0x3D4248);

        /// <summary>Başlıklı kartın şeridi ve kenarı.</summary>
        public static Color KartUst => Sec(0xE9F2F9, 0x2E343A);
        public static Color KartAlt => Sec(0xF5F9FC, 0x2A2D32);
        public static Color KartKenar => Sec(0xD6DEE6, 0x3B3F45);

        /// <summary>Üstten gelen açık mavi ışık; boy piksel aşağıda yüzeyin kendi rengine (zemin) karışır. kaydir: bu yüzeyin pencere içindeki üst kenarı.</summary>
        public static void Baslik(Graphics g, int genislik, int boy, Color zemin, int kaydir = 0)
        {
            if (genislik <= 0 || boy - kaydir <= 0) return;
            using (var b = new LinearGradientBrush(new Rectangle(0, -kaydir - 1, genislik, boy + 2), Isik(zemin), zemin, LinearGradientMode.Vertical))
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
            IcIsik(g, r, yaricap, Renk.KoyuMu ? 34 : 105);
        }

        /// <summary>Beyaz cam yüzey (ikincil düğme, seçili bölme): çok hafif geçiş ve ince kenar.</summary>
        public static void Beyaz(Graphics g, RectangleF r, float yaricap, Color ust, Color kenar, bool golge = false)
        {
            if (golge) using (var p = Tema.Yuvarlak(new RectangleF(r.X, r.Y + 1, r.Width, r.Height), yaricap)) using (var b = new SolidBrush(Renk.KoyuMu ? Renk.Golge(24) : Color.FromArgb(20, 16, 40, 64))) g.FillPath(b, p);
            using (var p = Tema.Yuvarlak(r, yaricap))
            {
                using (var b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), ust, Renk.KoyuMu ? Renk.Karistir(ust, Color.Black, 0.08) : Renk.Karistir(ust, Color.FromArgb(0xD6, 0xE4, 0xF0), 0.22), LinearGradientMode.Vertical)) g.FillPath(b, p);
                using (var pen = new Pen(kenar)) g.DrawPath(pen, p);
            }
            IcIsik(g, r, yaricap, Renk.KoyuMu ? 16 : 200);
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

        /// <summary>Menünün altında kalan ekran parçasının bulanık, yüzey rengine çekilmiş kopyası. Alınamazsa null: menü düz kalır.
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
                using (var g = Graphics.FromImage(son)) using (var b = new LinearGradientBrush(new Rectangle(0, -1, boyut.Width, boyut.Height + 2), Renk.KoyuMu ? Color.FromArgb(236, Renk.Yuzey) : Color.FromArgb(226, 255, 255, 255), Renk.KoyuMu ? Color.FromArgb(224, Renk.Yuzey) : Color.FromArgb(206, 250, 252, 255), LinearGradientMode.Vertical))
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
                    using (var b = new LinearGradientBrush(new Rectangle(0, -1, Width, BasH + 2), Cam.KartUst, Cam.KartAlt, LinearGradientMode.Vertical)) g.FillPath(b, p);
                    g.Clip = eski; Tema.Ayrac(g, 1, Width - 1, BasH);
                }
                using (var pen = new Pen(Cam.KartKenar)) g.DrawPath(pen, p);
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
            if (YanMenu) Cam.Yan(e.Graphics, ClientRectangle); else if (Boy > 0) Cam.Baslik(e.Graphics, Width, Boy, BackColor, Kaydir);
        }
    }
}
