// Masaüstündeki hatırlatıcı kart: yaklaşan işler ve süresi dolan rapor sayısı. Üstte durmaz; sürüklenir, kapatılır.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.Mantik;
using Sem.Yonetici;

namespace Sem.Ajan
{
    class IsKarti : Form
    {
        const int EnCok = 5;
        readonly ToolTip ipucu = new ToolTip();
        List<(IsKaydi Is, DateTime Gun)> isler = new List<(IsKaydi, DateTime)>();
        (int Gecen, int Yaklasan) rapor;
        string gosterilen;
        Point? tutulan;

        public IsKarti()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; DoubleBuffered = true;
            BackColor = Renk.Zemin; Width = Tema.S(300); AccessibleName = "Yapılacaklar kartı";
            MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) tutulan = e.Location; };
            MouseMove += (s, e) => { if (tutulan != null) Location = new Point(Left + e.X - tutulan.Value.X, Top + e.Y - tutulan.Value.Y); };
            MouseUp += (s, e) => { if (tutulan == null) return; tutulan = null; IslerDeposu.KartYaz(true, Left, Top); };
        }

        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x80; return p; } } // Alt+Tab'da görünmez

        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr sonra, int x, int y, int cx, int cy, uint bayrak);

        /// <summary>Kaydedilen yere (ekranda değilse sağ üste) öbür pencerelerin altında açılır.</summary>
        public void Ac()
        {
            Yukle();
            var k = IslerDeposu.Kart(); var alan = Screen.PrimaryScreen.WorkingArea;
            var yer = new Point(k.X ?? alan.Right - Width - Tema.S(20), k.Y ?? alan.Top + Tema.S(20));
            if (!Screen.AllScreens.Any(e => e.WorkingArea.IntersectsWith(new Rectangle(yer, new Size(Width, Tema.S(40)))))) yer = new Point(alan.Right - Width - Tema.S(20), alan.Top + Tema.S(20));
            Location = yer; Show();
            try { SetWindowPos(Handle, new IntPtr(1), 0, 0, 0, 0, 0x1 | 0x2 | 0x10); } catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
        }

        /// <summary>Dosyalar ya da gün değiştiyse kartı yeniden kurar.</summary>
        public void Yukle()
        {
            var yeni = IslerDeposu.Oku(); var r = IslerDeposu.Rapor();
            var ozet = DateTime.Today.Ticks + "|" + r.Gecen + "|" + r.Yaklasan + "|" + string.Join("|", yeni.Select(IsMantik.Satir));
            if (ozet == gosterilen) return;
            gosterilen = ozet; rapor = r; isler = IsMantik.Yaklasanlar(yeni, DateTime.Today);
            Kur();
        }

        void Kur()
        {
            SuspendLayout();
            foreach (var c in Controls.Cast<Control>().ToList()) { Controls.Remove(c); c.Dispose(); }
            var kapat = new Buton("", Ik.Kapat, ButonTuru.Sade) { Size = Tema.S(26, 26), Location = new Point(Width - Tema.S(34), Tema.S(8)), AccessibleName = "Kartı kapat" };
            ipucu.SetToolTip(kapat, "Kapat (panelde Yapılacaklar'dan yeniden açılır)");
            kapat.Click += (s, e) => { IslerDeposu.KartYaz(false, Left, Top); Close(); };
            Controls.Add(kapat);
            int y = Tema.S(44) + Math.Min(isler.Count, EnCok) * Tema.S(44);
            for (int i = 0; i < Math.Min(isler.Count, EnCok); i++)
            {
                var k = isler[i].Is;
                var b = new Buton("", Ik.Tik, ButonTuru.Ikincil) { Size = Tema.S(30, 30), Location = new Point(Width - Tema.S(42), Tema.S(44) + i * Tema.S(44) + Tema.S(6)), AccessibleName = k.Ad + " yapıldı" };
                ipucu.SetToolTip(b, "Yapıldı olarak işaretle");
                b.Click += (s, e) => BeginInvoke((Action)(() => Isaretle(k.Id)));
                Controls.Add(b);
            }
            if (isler.Count == 0 || isler.Count > EnCok) y += Tema.S(26);
            if (rapor.Gecen + rapor.Yaklasan > 0) y += Tema.S(12) + Tema.S(20) * RaporSatirlari().Count;
            Height = y + Tema.S(10);
            ResumeLayout(); Invalidate();
        }

        List<(string Metin, Color Renk)> RaporSatirlari()
        {
            var l = new List<(string, Color)>();
            if (rapor.Gecen > 0) l.Add((rapor.Gecen + " raporun süresi doldu", Renk.HataKoyu));
            if (rapor.Yaklasan > 0) l.Add((rapor.Yaklasan + " raporun süresi 30 gün içinde doluyor", Renk.TuruncuKoyu));
            return l;
        }

        void Isaretle(string id)
        {
            try
            {
                var l = IslerDeposu.Oku(); var k = l.FirstOrDefault(x => x.Id == id); if (k == null) return;
                if (MesajKutusu.Sor(this, "Yapıldı olarak işaretlensin mi?", k.Ad, "Yapıldı") != true) return;
                l = IslerDeposu.Oku(); k = l.FirstOrDefault(x => x.Id == id); if (k == null) return;
                IsMantik.Yapildi(k, DateTime.Today); IslerDeposu.Yaz(l); Yukle();
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            using (var p = new Pen(Renk.Cizgi)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            int x = Tema.S(14), gen = Width - x * 2;
            Tema.YaziCiz(g, "Yapılacaklar", Tema.YaziKalin(Tema.Pt.Baslik), Renk.Yazi, new RectangleF(x, Tema.S(8), gen - Tema.S(30), Tema.S(28)));
            int y = Tema.S(44);
            foreach (var i in isler.Take(EnCok))
            {
                using (var p = new Pen(Renk.Cizgi)) g.DrawLine(p, x, y, Width - x, y);
                Tema.YaziCiz(g, i.Is.Ad, Tema.Yazi(Tema.Pt.Govde), Renk.Yazi, new RectangleF(x, y + Tema.S(3), gen - Tema.S(34), Tema.S(20)));
                Tema.YaziCiz(g, IsMantik.Kalan(i.Gun, DateTime.Today), Tema.Yazi(Tema.Pt.Ikincil), i.Gun < DateTime.Today ? Renk.HataKoyu : Renk.TuruncuKoyu, new RectangleF(x, y + Tema.S(22), gen - Tema.S(34), Tema.S(18)));
                y += Tema.S(44);
            }
            if (isler.Count == 0 || isler.Count > EnCok)
            {
                Tema.YaziCiz(g, isler.Count == 0 ? "Yaklaşan iş yok." : (isler.Count - EnCok) + " iş daha var (panelde Yapılacaklar).", Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(x, y, gen, Tema.S(24)));
                y += Tema.S(26);
            }
            if (rapor.Gecen + rapor.Yaklasan > 0)
            {
                using (var p = new Pen(Renk.Cizgi)) g.DrawLine(p, x, y + Tema.S(4), Width - x, y + Tema.S(4));
                int sy = y + Tema.S(9);
                foreach (var m in RaporSatirlari()) { Tema.YaziCiz(g, m.Metin, Tema.Yazi(Tema.Pt.Ikincil), m.Renk, new RectangleF(x, sy, gen, Tema.S(20))); sy += Tema.S(20); }
            }
        }

        protected override void Dispose(bool disposing) { if (disposing) ipucu.Dispose(); base.Dispose(disposing); }
    }
}
