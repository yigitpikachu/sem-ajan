// Polis Vakfı girişindeki iki bölüm kartı: küçük ikon, ad, kısa açıklama ve öğrenci sayısı.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Sem.Arayuz;

namespace Sem.Yonetici
{
    class PvSecimKarti : Control
    {
        readonly string ikon, ad, aciklama;
        public string Sayi = "";
        bool uzerinde;

        public PvSecimKarti(string ikon, string ad, string aciklama)
        {
            this.ikon = ikon; this.ad = ad; this.aciklama = aciklama; Cursor = Cursors.Hand; TabStop = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        }

        protected override void OnMouseEnter(EventArgs e) { uzerinde = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { uzerinde = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) OnClick(EventArgs.Empty); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Renk.Zemin);
            int r = Tema.S(10) * 2; var k = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var yol = new GraphicsPath())
            {
                yol.AddArc(k.X, k.Y, r, r, 180, 90); yol.AddArc(k.Right - r, k.Y, r, r, 270, 90);
                yol.AddArc(k.Right - r, k.Bottom - r, r, r, 0, 90); yol.AddArc(k.X, k.Bottom - r, r, r, 90, 90); yol.CloseFigure();
                if (uzerinde || Focused) using (var b = new SolidBrush(Renk.Alan)) g.FillPath(b, yol);
                using (var p = new Pen(uzerinde || Focused ? Renk.Yazi3 : Renk.Cizgi)) g.DrawPath(p, yol);
            }
            float x = Tema.S(18), w = Width - 2 * x;
            Vektor.Ciz(g, ikon, new RectangleF(x, Tema.S(16), Tema.S(20), Tema.S(20)), Tema.S(20), Renk.Yazi2);
            Tema.YaziCiz(g, ad, Tema.YaziKalin(Tema.Pt.Govde), Renk.Yazi, new RectangleF(x, Tema.S(44), w, Tema.S(20)));
            Tema.YaziCiz(g, aciklama, Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(x, Tema.S(66), w, Tema.S(18)));
            Tema.YaziCiz(g, Sayi, Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi3, new RectangleF(x, Tema.S(88), w, Tema.S(18)));
        }
    }
}
