using System;
using System.Drawing;
using System.Windows.Forms;

namespace Sem.Arayuz
{
    /// <summary>Windows'un eski MessageBox'ı yerine sade mesaj kutusu: solda renkli zeminli ikon, başlık, açıklama, sağ altta düğmeler.</summary>
    public static class MesajKutusu
    {
        public static void Bilgi(IWin32Window sahip, string baslik, string metin, bool uyari = false)
        {
            using (var f = BilgiFormu(baslik, metin, uyari)) Goster(f, sahip);
        }

        /// <summary>Bilgi kutusunu kurar (gösterilmeden; önizleme de kullanır).</summary>
        public static ModernForm BilgiFormu(string baslik, string metin, bool uyari = false)
        {
            var f = Olustur(baslik, metin, uyari ? Ik.Uyari : Ik.TikDaire, uyari ? Renk.Turuncu : Renk.Yesil);
            var ok = new Buton("Tamam", "", ButonTuru.Birincil) { Width = Tema.S(96) };
            ok.Location = new Point(f.Icerik.Width - ok.Width, f.Icerik.Height - ok.Height);
            ok.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            ok.Click += (s, e) => f.Close();
            f.Icerik.Controls.Add(ok); ok.BringToFront();
            f.Shown += (s, e) => ok.Focus();
            return f;
        }

        public static bool? Sor(IWin32Window sahip, string baslik, string metin, string evet = "Evet", bool tehlike = false)
        {
            bool? sonuc = null;
            using (var f = SorFormu(baslik, metin, evet, tehlike, v => sonuc = v)) Goster(f, sahip);
            return sonuc;
        }

        /// <summary>Evet/Vazgeç kutusunu kurar (gösterilmeden).</summary>
        public static ModernForm SorFormu(string baslik, string metin, string evet, bool tehlike, Action<bool> sonuc)
        {
            var f = Olustur(baslik, metin, tehlike ? Ik.Uyari : Ik.Bilgi, tehlike ? Renk.Hata : Renk.Mavi);
            var ok = new Buton(evet, "", tehlike ? ButonTuru.Tehlike : ButonTuru.Birincil) { Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            ok.Width = Math.Max(ok.Width, Tema.S(96));
            ok.Location = new Point(f.Icerik.Width - ok.Width, f.Icerik.Height - ok.Height);
            var hayir = new Buton("Vazgeç", "", ButonTuru.Ikincil) { Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            hayir.Width = Math.Max(hayir.Width, Tema.S(84));
            hayir.Location = new Point(ok.Left - hayir.Width - Tema.S(8), ok.Top);
            ok.Click += (s, e) => { sonuc(true); f.Close(); };
            hayir.Click += (s, e) => { sonuc(false); f.Close(); };
            f.Icerik.Controls.Add(ok); f.Icerik.Controls.Add(hayir); ok.BringToFront(); hayir.BringToFront();
            f.Shown += (s, e) => { if (tehlike) hayir.Focus(); else ok.Focus(); }; // geri dönüşü olmayan işte Enter yanlışlıkla onaylamasın
            return f;
        }

        /// <summary>Alt alta seçenek kartları; seçilenin sırasını döndürür, kapatılırsa -1.</summary>
        public static int Secim(IWin32Window sahip, string baslik, string metin, params (string metin, string aciklama, string ikon)[] secenekler)
        {
            int secilen = -1;
            using (var f = SecimFormu(baslik, metin, n => secilen = n, secenekler)) Goster(f, sahip);
            return secilen;
        }

        public static ModernForm SecimFormu(string baslik, string metin, Action<int> secildi, params (string metin, string aciklama, string ikon)[] secenekler)
        {
            var f = new ModernForm(baslik, 432, 200);
            var m = Yazi.Etiket(metin, Tema.Pt.Govde, false, Renk.Yazi2, false);
            // Açıklama ölçülür: uzun metin kesilmez, seçenekler altından başlar
            int mh; using (var g = f.CreateGraphics()) mh = string.IsNullOrEmpty(metin) ? 0 : Tema.OlcYukseklik(g, metin, m.Font, f.Icerik.Width) + Tema.S(4);
            m.SetBounds(0, 0, f.Icerik.Width, mh);
            f.Icerik.Controls.Add(m);
            int y = mh > 0 ? mh + Tema.S(10) : 0;
            f.ClientSize = new Size(f.ClientSize.Width, f.Icerik.Top + y + secenekler.Length * Tema.S(56) + Tema.S(14));
            for (int i = 0; i < secenekler.Length; i++)
            {
                int n = i;
                var k = new SecenekKarti(secenekler[i].metin, secenekler[i].aciklama, secenekler[i].ikon) { Location = new Point(0, y), Width = f.Icerik.Width };
                k.Click += (s, e) => { secildi(n); f.Close(); };
                f.Icerik.Controls.Add(k);
                y += Tema.S(56);
            }
            return f;
        }

        static ModernForm Olustur(string baslik, string metin, string ikon, Color renk)
        {
            var f = new ModernForm(null, 388, 148);
            f.StartPosition = FormStartPosition.CenterParent;
            // Metin gerçek etiket genişliğiyle ölçülür; pencere metne göre uzar (düğmeler metnin altında kalır, kesilmez)
            int x = Tema.S(48), mw = f.Icerik.Width - x, satir;
            var yf = Tema.Yazi(Tema.Pt.Govde);
            using (var bmp = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(bmp))
                satir = TextRenderer.MeasureText(g, metin ?? "", yf, new Size(mw, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + Tema.S(4);
            int gerek = Tema.S(30) + satir + Tema.S(22) + Tema.S(Olcu.Buton);
            if (f.Icerik.Height < gerek) f.Height += gerek - f.Icerik.Height;
            var ik = new Panel { Size = Tema.S(32, 32), Location = new Point(0, 0), BackColor = Color.Transparent, ForeColor = renk };
            ik.Paint += (s, e) => { Tema.Kaliteli(e.Graphics); Tema.IkonKare(e.Graphics, new RectangleF(0, 0, ik.Width, ik.Height), ikon, ik.ForeColor); };
            var b1 = new DuzEtiket { Text = baslik, Font = Tema.YaziKalin(Tema.Pt.Baslik), ForeColor = Renk.Yazi, BackColor = Color.Transparent, UseMnemonic = false, AutoEllipsis = true };
            b1.SetBounds(x, Tema.S(4), mw - Tema.S(24), Tema.S(26)); b1.TextAlign = ContentAlignment.MiddleLeft;
            var m = Yazi.Etiket(metin, Tema.Pt.Govde, false, Renk.Yazi2, false);
            m.SetBounds(x, Tema.S(32), mw, satir);
            f.Icerik.Controls.AddRange(new Control[] { ik, b1, m });
            return f;
        }

        /// <summary>Yalnız davranış denetiminde (Onizleme.Davranis.cs): kutu gösterilmez, bu işlev düğmesine basar.</summary>
        internal static Action<Form> OnizlemeYanit;

        static void Goster(Form f, IWin32Window sahip)
        {
            if (OnizlemeYanit != null) { OnizlemeYanit(f); return; }
            if (sahip == null) { f.StartPosition = FormStartPosition.CenterScreen; f.TopMost = true; f.ShowInTaskbar = true; f.ShowDialog(); }
            else f.ShowDialog(ModernForm.UstPencere(sahip));
        }
    }

    /// <summary>İkonlu, başlıklı ve açıklamalı tıklanabilir seçenek kartı (ince kenarlı, üzerine gelince vurgu kenarı).</summary>
    public class SecenekKarti : OdakliDenetim
    {
        readonly string aciklama, ikon;
        bool uzerinde;

        public SecenekKarti(string metin, string aciklama, string ikon) : base(AccessibleRole.PushButton)
        {
            Text = metin; this.aciklama = aciklama ?? ""; this.ikon = ikon;
            AccessibleDescription = this.aciklama;
            Cursor = Cursors.Hand; Height = Tema.S(48);
        }

        protected override bool IsInputKey(Keys k) => k == Keys.Up || k == Keys.Down || base.IsInputKey(k);
        bool tus;
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if ((e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) && !tus) { tus = true; e.Handled = true; OnClick(EventArgs.Empty); }
            else if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up) { Parent?.SelectNextControl(this, e.KeyCode == Keys.Down, true, false, true); e.Handled = true; }
            base.OnKeyDown(e);
        }
        protected override void OnKeyUp(KeyEventArgs e) { tus = false; base.OnKeyUp(e); }

        protected override void OnMouseEnter(EventArgs e) { uzerinde = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { uzerinde = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            Tema.Doldur(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Tema.S(Olcu.KartYaricap), uzerinde ? Renk.Hover : Renk.Yuzey, Renk.CizgiKoyu);
            if (OdakGorunur) Tema.OdakCiz(g, new RectangleF(0, 0, Width, Height), Tema.S(Olcu.KartYaricap));
            var d = new RectangleF(Tema.S(12), (Height - Tema.S(32)) / 2f, Tema.S(32), Tema.S(32));
            Tema.IkonKare(g, d, ikon, Renk.Mavi);
            float x = Tema.S(56);
            if (aciklama == "") Tema.YaziCiz(g, Text, Tema.YaziKalin(Tema.Pt.Govde), Renk.Yazi, new RectangleF(x, 0, Width - x - Tema.S(36), Height));
            else
            {
                float ort = Height / 2f;
                Tema.YaziCiz(g, Text, Tema.YaziKalin(Tema.Pt.Govde), Renk.Yazi, new RectangleF(x, ort - Tema.S(19), Width - x - Tema.S(36), Tema.S(20)));
                Tema.YaziCiz(g, aciklama, Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(x, ort + Tema.S(1), Width - x - Tema.S(36), Tema.S(18)));
            }
            Tema.Ikon(g, Ik.Sag, new RectangleF(Width - Tema.S(34), 0, Tema.S(20), Height), 14, Renk.Yazi3);
        }
    }
}
