// Masaüstü kartından açılan panel: notu yazma, bütün notlar ve arama. Dışına tıklayınca kaydedip kapanır.
// Hızlı not aynı panelin elle kapatılan hâlidir: başka programdan bakarak yazarken açık kalır.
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
    class NotPaneli : Form
    {
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        static NotPaneli acik;

        readonly NotRenk r; readonly bool kalici; readonly Action kapandi;
        readonly NotDuzenleyici yaz; readonly Panel liste; readonly NotArama ara; readonly NotListesi notlar; readonly NotGeriAl geriAl; readonly Panel sar; readonly Label baslik; readonly NotDugme ekle, pencere, kapat;
        readonly ToolTip ipucu = new ToolTip { InitialDelay = 400 }; readonly Timer araZaman = new Timer { Interval = 120 };
        bool listeden;

        /// <summary>Kartın yerinde açar. id null: liste ve arama; "": yeni not.</summary>
        public static void Goster(Rectangle kart, string id, bool koyu, Action kapandi) => Ac(new NotPaneli(koyu, false, kapandi), id, kart);

        /// <summary>Saatin yanında boş not. Zaten boş bir hızlı not açıksa o öne gelir.</summary>
        public static void HizliNot(bool koyu, Action kapandi)
        {
            if (acik != null && !acik.IsDisposed && acik.kalici && acik.yaz.Visible && acik.yaz.Kutu.TextLength == 0) { acik.One(); return; }
            Ac(new NotPaneli(koyu, true, kapandi), "", TepsiYani());
        }

        public static Rectangle TepsiYani() { var a = Screen.PrimaryScreen.WorkingArea; return new Rectangle(a.Right - Tema.S(312), a.Bottom - Tema.S(332), Tema.S(300), Tema.S(320)); }

        static void Ac(NotPaneli p, string id, Rectangle kart)
        {
            // Önceki not kaydedilemediyse açık kalır: yazı kaybolmasın
            if (acik != null && !acik.IsDisposed) { acik.Close(); if (!acik.IsDisposed && acik.Visible) { p.Dispose(); acik.One(); return; } }
            acik = p; p.Yerlestir(kart); p.Yukle(id); p.Show(); p.One();
        }

        public static void HepsiniKaydet() { if (acik != null && !acik.IsDisposed) acik.yaz.Bitir(); }

        internal NotPaneli(bool koyu, bool kalici, Action kapandi)
        {
            this.kalici = kalici; this.kapandi = kapandi; r = koyu ? NotRenk.Koyu : NotRenk.Acik;
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None; KeyPreview = true; DoubleBuffered = true; BackColor = r.Zemin; Text = kalici ? "Yeni not" : "Notlar";
            ShowInTaskbar = kalici; TopMost = kalici; if (ModernForm.UygulamaIkonu != null) Icon = ModernForm.UygulamaIkonu; Tema.AcilirCerceveKur(this); ClientSize = Tema.S(340, kalici ? 320 : 420);

            yaz = new NotDuzenleyici(r, true) { Visible = false }; liste = new Panel { BackColor = r.Zemin };
            baslik = Yazi.Etiket("Notlar", Tema.Pt.Baslik, true, r.Yazi); ara = new NotArama(r); notlar = new NotListesi(r, true); geriAl = new NotGeriAl(r);
            ekle = new NotDugme(r, Ik.Ekle, "Yeni not"); pencere = new NotDugme(r, Ik.Buyut, "Notlar penceresini aç"); kapat = new NotDugme(r, Ik.Kapat, "Kapat");
            foreach (var b in new[] { ekle, pencere, kapat }) ipucu.SetToolTip(b, b.AccessibleName);
            sar = InceKaydirma.Sar(notlar); liste.Controls.AddRange(new Control[] { geriAl, baslik, ara, sar, ekle, pencere, kapat }); Controls.AddRange(new Control[] { yaz, liste });
            // Yalnız yönetim bilgisayarında dolu olan liste: gönderme düğmesi başka yerde görünmez
            yaz.Gonder.Visible = NotlarForm.Pcler().Count > 0; yaz.EkBilgi = NotlarForm.GonderimBilgisi;

            yaz.Geri.Click += (s, e) => { if (yaz.Bitir()) ListeGoster(); };
            yaz.Kapat.Click += (s, e) => Close(); kapat.Click += (s, e) => Close();
            yaz.Silindi += (id, gonderilen) => { ListeGoster(); geriAl.Goster(id, gonderilen); };
            yaz.Is.Click += (s, e) => Pencerede("/is:"); yaz.Gonder.Click += (s, e) => Pencerede("/gonder:");
            ekle.Click += (s, e) => YazGoster(null, true); pencere.Click += (s, e) => { Close(); NotlarForm.Baslat(""); };
            geriAl.GeriAlindi += Doldur; notlar.Ac += n => YazGoster(n, true);
            notlar.Igne += n => { try { NotDeposu.MasaustuYaz(n.Id, !n.Masaustu); } catch (IOException) { } catch (UnauthorizedAccessException) { } Doldur(); };
            araZaman.Tick += (s, e) => { araZaman.Stop(); Doldur(); }; ara.Kutu.TextChanged += (s, e) => { araZaman.Stop(); araZaman.Start(); };
            ara.Kutu.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Down && notlar.Items.Count > 0) { e.Handled = true; notlar.Focus(); notlar.SelectedIndex = 0; }
                else if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; if (araZaman.Enabled) { araZaman.Stop(); Doldur(); } if (notlar.Items.Count > 0) YazGoster((NotKaydi)notlar.Items[0], true); }
            };
            MouseEventHandler tasi = (s, e) => { if (kalici && e.Button == MouseButtons.Left && e.Y < Tema.S(44)) { ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); } };
            yaz.MouseDown += tasi; yaz.Baslik.MouseDown += tasi; liste.MouseDown += tasi;
            Deactivate += (s, e) => { if (!kalici && !IsDisposed && IsHandleCreated) BeginInvoke((Action)(() => { if (!IsDisposed && ActiveForm != this) Close(); })); };
            Resize += (s, e) => Diz(); Diz();
        }

        protected override CreateParams CreateParams { get { var p = base.CreateParams; if (!kalici) p.ExStyle |= 0x80; return p; } } // Alt+Tab'da yalnız hızlı not

        void One() { if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; Activate(); try { SetForegroundWindow(Handle); } catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { } if (yaz.Visible) yaz.Kutu.Focus(); else ara.Kutu.Focus(); }

        void Yerlestir(Rectangle kart)
        {
            var a = Screen.FromRectangle(kart).WorkingArea; int w = Tema.S(340), h = kalici ? Tema.S(320) : Math.Min(a.Height - Tema.S(16), Math.Max(Tema.S(420), kart.Height)), k = Tema.S(8);
            int x = kart.X + kart.Width / 2 > a.X + a.Width / 2 ? kart.Right - w : kart.X;
            ClientSize = new Size(w, h); Location = new Point(Math.Max(a.Left + k, Math.Min(x, a.Right - w - k)), Math.Max(a.Top + k, Math.Min(kart.Y, a.Bottom - h - k)));
        }

        void Diz()
        {
            if (liste == null) return; var ic = new Rectangle(1, 1, ClientSize.Width - 2, ClientSize.Height - 2); yaz.Bounds = liste.Bounds = ic; int k = Tema.S(16), g = ic.Width - 2 * k;
            kapat.Location = new Point(ic.Width - Tema.S(36), Tema.S(8)); pencere.Location = new Point(kapat.Left - Tema.S(30), Tema.S(8)); ekle.Location = new Point(pencere.Left - Tema.S(30), Tema.S(8));
            baslik.Location = new Point(k - Tema.S(2), Tema.S(11)); ara.SetBounds(k, Tema.S(46), g, Tema.S(32));
            sar.SetBounds(Tema.S(8), ara.Bottom + Tema.S(8), ic.Width - Tema.S(12), ic.Height - ara.Bottom - Tema.S(16)); geriAl.SetBounds(k, ic.Height - Tema.S(44), g, Tema.S(32));
        }

        internal void Yukle(string id)
        {
            if (id == null) { ListeGoster(); return; } NotKaydi n = null; if (id != "") try { n = NotDeposu.Getir(id); } catch (IOException) { }
            if (id != "" && (n == null || n.Silinme != null)) ListeGoster(); else YazGoster(n, false);
        }

        void YazGoster(NotKaydi n, bool listeden)
        {
            this.listeden = listeden; yaz.Yukle(n); bool geri = !kalici || listeden; yaz.Geri.Visible = geri; yaz.Baslik.Visible = !geri; yaz.Visible = true; liste.Visible = false; yaz.PerformLayout(); yaz.Kutu.Focus();
        }
        void ListeGoster() { listeden = false; Doldur(); liste.Visible = true; yaz.Visible = false; ara.Kutu.Focus(); }
        void Doldur() { try { notlar.Aranan = ara.Kutu.Text.Trim(); notlar.Doldur(NotMantik.Ara(NotDeposu.Liste(), notlar.Aranan), null); } catch (IOException) { } }

        /// <summary>Tarih verme ve gönderme ayrı süreçteki pencerede sorulur: burada açılan soru, kapanma uyarısı gibi pencereleri kilitlerdi.</summary>
        void Pencerede(string komut) { if (!yaz.Kaydet()) return; var id = yaz.NotId; Close(); NotlarForm.Baslat(komut + id); }

        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            if (k == Keys.Escape) { if (yaz.Visible && listeden) { if (yaz.Bitir()) ListeGoster(); } else Close(); return true; }
            if (k == (Keys.Control | Keys.F) && !yaz.Visible) { ara.Kutu.Focus(); return true; }
            if (k == (Keys.Control | Keys.N)) { if (!yaz.Visible || yaz.Bitir()) YazGoster(null, listeden || !yaz.Visible); return true; }
            return base.ProcessCmdKey(ref m, k);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!yaz.Bitir() && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            base.OnFormClosing(e);
        }
        protected override void OnFormClosed(FormClosedEventArgs e) { base.OnFormClosed(e); if (acik == this) acik = null; kapandi?.Invoke(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); if (!r.Koyu_) { Tema.PencereKenari(e.Graphics, ClientSize); return; }
            Tema.Kaliteli(e.Graphics); using (var y = Tema.Yuvarlak(new RectangleF(.5f, .5f, ClientSize.Width - 1, ClientSize.Height - 1), Tema.S(Olcu.Yaricap))) using (var k = new Pen(Color.FromArgb(70, 74, 80))) e.Graphics.DrawPath(k, y);
        }
        protected override void Dispose(bool d) { if (d) { if (!IsDisposed) yaz?.Bitir(); araZaman.Dispose(); ipucu.Dispose(); } base.Dispose(d); }

        internal void OnizlemeAra(string s) { ara.Kutu.Text = s; araZaman.Stop(); Doldur(); }
        internal NotDuzenleyici OnizlemeYaz => yaz;
    }
}
