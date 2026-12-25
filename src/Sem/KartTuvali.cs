// Masaüstü kartının çizim yüzeyi. Yazılar öteki pencerelerdeki gibi Windows'un kendi yazı motoruyla (ClearType) çizilir.
// Bu motor saydam resimde yazdığı yerin saydamlığını sıfırlar; kartın içi opak olduğundan yazıdan sonra o noktalar yeniden opak yapılır.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Sem.Arayuz;

namespace Sem.Ajan
{
    sealed class KartTuvali : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct BASLIK { public int Boy, En, Yuk; public short Duzlem, Bit; public int Sikistirma, ResimBoy, X, Y, Renk, Onemli; }
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BASLIK b, uint kullanim, out IntPtr bitler, IntPtr bolum, uint yer);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] static extern bool GdiFlush();

        /// <summary>O an çizilen kart (yazı çizen işlevler yalnız Graphics alır).</summary>
        [ThreadStatic] static KartTuvali su;

        readonly Bitmap resim; readonly IntPtr dc, bolum, eski, bitler; readonly Graphics yazi;
        public readonly Graphics G;

        public KartTuvali(int en, int boy)
        {
            if (Tema.Mono) { resim = new Bitmap(en, boy, PixelFormat.Format32bppArgb); G = Graphics.FromImage(resim); return; }
            dc = CreateCompatibleDC(IntPtr.Zero); var b = new BASLIK { Boy = 40, En = en, Yuk = -boy, Duzlem = 1, Bit = 32 };
            bolum = CreateDIBSection(dc, ref b, 0, out bitler, IntPtr.Zero, 0);
            if (bolum == IntPtr.Zero) { DeleteDC(dc); throw new OutOfMemoryException("Kart çizilemedi"); }
            eski = SelectObject(dc, bolum);
            try { resim = new Bitmap(en, boy, en * 4, PixelFormat.Format32bppPArgb, bitler); G = Graphics.FromImage(resim); yazi = Graphics.FromHdc(dc); su = this; }
            catch { Dispose(); throw; }
        }

        /// <summary>Yazı çizer; altındaki zemin opak olmalı.</summary>
        public static void Yaz(Graphics g, string s, Font f, Color c, RectangleF r, StringAlignment yatay = StringAlignment.Near, StringAlignment dikey = StringAlignment.Center, bool tekSatir = true, bool uzunuBol = false)
        {
            var t = su; if (t == null || t.G != g) { Tema.YaziCiz(g, s, f, c, r, yatay, dikey, tekSatir, uzunuBol); return; }
            var kirp = g.VisibleClipBounds; if (string.IsNullOrEmpty(s) || kirp.IsEmpty) return;
            g.Flush(FlushIntention.Sync);
            t.yazi.ResetClip(); using (var m = g.Transform) t.yazi.Transform = m; t.yazi.SetClip(kirp);
            Tema.YaziCiz(t.yazi, s, f, c, r, yatay, dikey, tekSatir, uzunuBol); t.yazi.Flush(FlushIntention.Sync); GdiFlush();
            float pay = Tema.S(8); var a = RectangleF.Intersect(RectangleF.Inflate(r, pay, pay), kirp); a.Offset(t.yazi.Transform.OffsetX, t.yazi.Transform.OffsetY); t.Opaklastir(Rectangle.Round(a));
        }

        void Opaklastir(Rectangle a)
        {
            a.Intersect(new Rectangle(0, 0, resim.Width, resim.Height)); if (a.Width <= 0 || a.Height <= 0) return; var s = new int[a.Width];
            for (int y = a.Top; y < a.Bottom; y++)
            {
                var p = IntPtr.Add(bitler, (y * resim.Width + a.Left) * 4); Marshal.Copy(p, s, 0, s.Length); bool degisti = false;
                for (int i = 0; i < s.Length; i++) if ((s[i] & unchecked((int)0xFF000000)) == 0) { s[i] |= unchecked((int)0xFF000000); degisti = true; }
                if (degisti) Marshal.Copy(s, 0, p, s.Length);
            }
        }

        /// <summary>Çizilen kartın kopyası; yüzey bundan sonra bırakılabilir.</summary>
        public Bitmap Resim() { G.Flush(FlushIntention.Sync); return resim.Clone(new Rectangle(0, 0, resim.Width, resim.Height), PixelFormat.Format32bppArgb); }

        public void Dispose()
        {
            if (su == this) su = null; G?.Dispose(); yazi?.Dispose(); resim?.Dispose();
            if (dc != IntPtr.Zero) { SelectObject(dc, eski); DeleteObject(bolum); DeleteDC(dc); }
        }
    }
}
