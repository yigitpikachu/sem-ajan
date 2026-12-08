using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Sem.Arayuz;

namespace Sem.Yonetici
{
    /// <summary>
    /// Bir bilgisayarı gösteren kart (ya da liste satırı): ekran önizlemesi, ad, durum, IP, kapanma saati.
    /// Önizlemeye tıklayınca büyük görüntü açılır, kartın geri kalanına tıklayınca seçilir; çift tık adı/grubu düzenler.
    /// </summary>
    class PcKart : Control
    {
        public Pc Pc;
        bool secili, uzerinde, onizlemeUzerinde, liste, onizleme;
        float kalkma, kalkmaHedef;
        readonly Timer anim = new Timer { Interval = 15 };
        RectangleF onizlemeAlan, secimAlan;
        public event EventHandler SecimDegisti, BuyutIstendi, DuzenleIstendi;

        public bool Secili { get => secili; set { if (secili != value) { secili = value; Invalidate(); SecimDegisti?.Invoke(this, EventArgs.Empty); } } }
        public bool ListeModu { get => liste; set { liste = value; Boyutla(); Invalidate(); } }
        public bool OnizlemeGoster { get => onizleme; set { onizleme = value; Boyutla(); Invalidate(); } }

        public PcKart(Pc pc, bool liste, bool onizleme)
        {
            Pc = pc; this.liste = liste; this.onizleme = onizleme;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Cursor = Cursors.Hand;
            anim.Tick += (s, e) =>
            {
                kalkma += (kalkmaHedef - kalkma) * 0.3f;
                if (Math.Abs(kalkmaHedef - kalkma) < 0.02f) { kalkma = kalkmaHedef; anim.Stop(); }
                Invalidate();
            };
            Disposed += (s, e) => { anim.Dispose(); onbellek?.Dispose(); };
            Boyutla();
        }

        void Boyutla()
        {
            if (liste) { Height = Tema.S(60); Margin = Tema.Pd(0, 0, 0, 2); }
            else { Size = onizleme ? Tema.S(236, 216) : Tema.S(236, 98); Margin = Tema.Pd(0, 0, 8, 8); }
        }

        void Kalk(bool k) { kalkmaHedef = k ? 1 : 0; anim.Start(); }
        protected override void OnMouseEnter(EventArgs e) { uzerinde = true; Kalk(true); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { uzerinde = onizlemeUzerinde = false; Kalk(false); base.OnMouseLeave(e); }

        bool OnizlemeVar => onizleme && !liste && Pc.Acik && Pc.Onizleme != null;

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool o = OnizlemeVar && onizlemeAlan.Contains(e.Location) && !secimAlan.Contains(e.Location);
            if (o != onizlemeUzerinde) { onizlemeUzerinde = o; Invalidate(); }
            SurukleDenetle(e);
            base.OnMouseMove(e);
        }

        // Sürükleyip başka bir grubun üstüne bırakınca grubu değişir.
        Point basNokta; bool basili, surukledi;
        public bool Suruklenen;

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { basNokta = e.Location; basili = true; surukledi = false; }
            base.OnMouseDown(e);
        }

        void SurukleDenetle(MouseEventArgs e)
        {
            if (!basili || surukledi || (e.Button & MouseButtons.Left) == 0) return;
            var d = SystemInformation.DragSize;
            if (Math.Abs(e.X - basNokta.X) <= d.Width * 2 && Math.Abs(e.Y - basNokta.Y) <= d.Height * 2) return;
            surukledi = true; basili = false;
            Suruklenen = true; Invalidate();
            try { DoDragDrop(new DataObject(typeof(PcKart).FullName, this), DragDropEffects.Move); }
            finally { Suruklenen = false; if (!IsDisposed) Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            basili = false;
            if (surukledi) { surukledi = false; base.OnMouseUp(e); return; }
            if (e.Button == MouseButtons.Left)
            {
                if (onizlemeUzerinde) BuyutIstendi?.Invoke(this, EventArgs.Empty);
                else Secili = !Secili;
            }
            base.OnMouseUp(e);
        }

        protected override void OnDoubleClick(EventArgs e) { if (!onizlemeUzerinde) DuzenleIstendi?.Invoke(this, EventArgs.Empty); base.OnDoubleClick(e); }

        public static string Sure(string sn)
        {
            long s; if (!long.TryParse(sn, out s)) return "";
            var t = TimeSpan.FromSeconds(s);
            return t.TotalDays >= 1 ? $"{(int)t.TotalDays} gün {t.Hours} sa" : t.TotalHours >= 1 ? $"{t.Hours} sa {t.Minutes} dk" : $"{t.Minutes} dk";
        }

        public static string Yazici(string y)
        {
            var l = (y ?? "").Split(';').Where(x => x != "" && !x.Contains("PDF") && !x.Contains("XPS") && !x.Contains("OneNote") && !x.StartsWith("Fax") && !x.Contains("Faks")).ToList();
            return l.Count == 0 ? "Yazıcı yok" : l.Count == 1 ? l[0] : l[0] + " +" + (l.Count - 1);
        }

        bool SifreHata => !Pc.Acik && Pc.Hata != "";
        Color DurumRenk => Pc.Acik ? Renk.Yesil : SifreHata ? Renk.Turuncu : Renk.CizgiKoyu;
        bool BuBilgisayar => Pc.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase);

        string AltYazi()
        {
            if (Pc.Acik && Saglik != "") return Saglik;
            var l = new List<string>();
            if (Pc.GorunenAd != "") l.Add(Pc.Ad);
            l.Add(Pc.Ip);
            if (BuBilgisayar) l.Add("bu bilgisayar");
            return string.Join("  ·  ", l);
        }

        string KapaliYazi() => SifreHata ? "Farklı bir şifreyle kurulmuş" :
            Pc.SonGorulme > DateTime.MinValue ? "Son görülme " + Pc.SonGorulme.ToString("dd.MM HH:mm") : "Kapalı";

        // Kart bir kez çizilip saklanır; pencere boyutlanırken kartlar yalnız yer değiştirir, yeniden çizilmez (zayıf bilgisayarda akıcılık).
        Bitmap onbellek; string onbellekAnahtar = "";

        string Anahtar()
        {
            var d = Pc.SonDurum;
            return Width + "x" + Height + "|" + liste + onizleme + secili + uzerinde + onizlemeUzerinde + Suruklenen + "|" + kalkma.ToString("F2") + "|" + Pc.Acik + Pc.Baslik + "|" +
                (Pc.Onizleme?.GetHashCode() ?? 0) + Pc.OnizlemeHata + "|" + AltYazi() + KapaliYazi() + "|" + d?["kapanma"] + d?["acik_sure"] + d?["yazicilar"] + d?["saglik"];
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width <= 0 || Height <= 0) return;
            var k = Anahtar();
            if (onbellek == null || k != onbellekAnahtar || onbellek.Width != Width || onbellek.Height != Height)
            {
                if (onbellek == null || onbellek.Width != Width || onbellek.Height != Height) { onbellek?.Dispose(); onbellek = new Bitmap(Width, Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); }
                using (var g = Graphics.FromImage(onbellek))
                {
                    // Opak zemin: ClearType yazı ve gölge doğru karışsın (kartlar hep zemin renginin üstünde)
                    g.Clear(Parent?.BackColor.A == 255 ? Parent.BackColor : Renk.Zemin);
                    Tema.Kaliteli(g);
                    if (liste) SatirCiz(g); else KartCiz(g);
                    if (Suruklenen) using (var b = new SolidBrush(Color.FromArgb(150, Renk.Zemin))) g.FillRectangle(b, ClientRectangle);
                }
                onbellekAnahtar = k;
            }
            e.Graphics.DrawImageUnscaled(onbellek, 0, 0);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { if (onbellek == null) base.OnPaintBackground(e); }

        void SecimDairesi(Graphics g, RectangleF sd, bool zeminli)
        {
            secimAlan = RectangleF.Inflate(sd, Tema.S(6), Tema.S(6));
            if (secili)
            {
                using (var b = new SolidBrush(Renk.Mavi)) g.FillEllipse(b, sd);
                Tema.IkonCiz(g, Ik.Tik, 8.5f, Color.White, sd);
            }
            else if (uzerinde || liste)
            {
                if (zeminli) using (var b = new SolidBrush(Color.FromArgb(220, 255, 255, 255))) g.FillEllipse(b, sd);
                using (var pen = new Pen(uzerinde ? Renk.Yazi3 : Renk.CizgiKoyu, Tema.S(1.5f))) g.DrawEllipse(pen, sd);
            }
        }

        void AdCiz(Graphics g, Font f, float x, float y, float w, float h)
        {
            var ad = Pc.Baslik;
            float aw = Math.Min(w - Tema.S(14), Tema.Olc(g, ad, f));
            Tema.YaziCiz(g, ad, f, Pc.Acik ? Renk.Yazi : Renk.Yazi2, new RectangleF(x, y, aw + Tema.S(4), h));
            using (var b = new SolidBrush(DurumRenk)) g.FillEllipse(b, x + aw + Tema.S(6), y + h / 2 - Tema.S(3.5f), Tema.S(7), Tema.S(7));
            if (Pc.Acik && Saglik != "") Tema.IkonCiz(g, Ik.Uyari, 9.5f, Renk.Turuncu, new RectangleF(x + aw + Tema.S(15), y, Tema.S(18), h));
        }

        /// <summary>Sağlık uyarısı varsa ilkinin metni (disk dolu, disk arızası).</summary>
        string Saglik
        {
            get
            {
                var s = Pc.SonDurum?["saglik"] ?? "";
                if (s == "") return "";
                var ilk = s.Split(';')[0]; var i = ilk.IndexOf('|');
                return i >= 0 ? ilk.Substring(i + 1) : ilk;
            }
        }

        Color AltRenk => Pc.Acik && Saglik != "" ? Renk.Turuncu : Renk.Yazi3;

        void KartCiz(Graphics g)
        {
            var p = Pc; var d = p.SonDurum;
            float lift = kalkma * Tema.S(3);
            var r = new RectangleF(Tema.S(4), Tema.S(4) - lift, Width - Tema.S(8), Height - Tema.S(12));
            Tema.YuzenKart(g, r, Tema.S(12), secili ? Color.FromArgb(245, 250, 254) : Renk.Yuzey, kalkma);
            if (secili) using (var pen = new Pen(Renk.Mavi, Tema.S(1.5f))) using (var yol = Tema.Yuvarlak(RectangleF.Inflate(r, -0.75f, -0.75f), Tema.S(11.5f))) g.DrawPath(pen, yol);

            float y0;
            if (onizleme)
            {
                var pr = new RectangleF(r.X + Tema.S(8), r.Y + Tema.S(8), r.Width - Tema.S(16), (r.Width - Tema.S(16)) * 9f / 16f);
                onizlemeAlan = pr;
                using (var yol = Tema.Yuvarlak(pr, Tema.S(8)))
                {
                    var eski = g.Clip; g.SetClip(yol, System.Drawing.Drawing2D.CombineMode.Intersect);
                    if (OnizlemeVar)
                    {
                        var img = p.Onizleme;
                        float oran = Math.Max(pr.Width / img.Width, pr.Height / img.Height);
                        float iw = img.Width * oran, ih = img.Height * oran;
                        g.DrawImage(img, pr.X + (pr.Width - iw) / 2, pr.Y + (pr.Height - ih) / 2, iw, ih);
                        if (onizlemeUzerinde)
                        {
                            using (var b = new SolidBrush(Color.FromArgb(40, 0, 0, 0))) g.FillRectangle(b, pr);
                            var cip = new RectangleF(pr.Right - Tema.S(40), pr.Bottom - Tema.S(40), Tema.S(30), Tema.S(30));
                            using (var cy = Tema.Yuvarlak(cip, Tema.S(8))) using (var b = new SolidBrush(Color.FromArgb(170, 20, 22, 26))) g.FillPath(b, cy);
                            Tema.IkonCiz(g, Ik.Buyut, 10f, Color.White, cip);
                        }
                    }
                    else
                    {
                        // Açıkken görüntü beklenirken hafif zemin; kapalıyken gri kutu yok, kart sade kalır (ekran kapalı gibi koyu, ince bir çerçeve)
                        if (p.Acik) using (var b = new SolidBrush(Color.FromArgb(244, 244, 241))) g.FillRectangle(b, pr);
                        else
                        {
                            using (var b = new SolidBrush(Color.FromArgb(250, 250, 248))) g.FillRectangle(b, pr);
                            using (var pen = new Pen(Renk.Cizgi)) using (var cy = Tema.Yuvarlak(RectangleF.Inflate(pr, -0.5f, -0.5f), Tema.S(8))) g.DrawPath(pen, cy);
                        }
                        Tema.IkonCiz(g, p.Acik ? Ik.Kamera : SifreHata ? Ik.Uyari : Ik.Guc, 16f, p.Acik ? Renk.Acik(Renk.Yazi3, 150) : SifreHata ? Renk.Turuncu : Renk.CizgiKoyu, new RectangleF(pr.X, pr.Y - Tema.S(10), pr.Width, pr.Height));
                        string m = p.Acik ? (p.OnizlemeHata != "" ? p.OnizlemeHata : "Görüntü bekleniyor…") : KapaliYazi();
                        Tema.YaziCiz(g, m, Tema.Yazi(8.5f), Renk.Yazi3, new RectangleF(pr.X + Tema.S(10), pr.Y + pr.Height / 2 + Tema.S(10), pr.Width - Tema.S(20), Tema.S(18)), StringAlignment.Center);
                    }
                    g.Clip = eski;
                }
                SecimDairesi(g, new RectangleF(pr.Right - Tema.S(30), pr.Y + Tema.S(8), Tema.S(22), Tema.S(22)), true);
                y0 = pr.Bottom + Tema.S(10);
            }
            else
            {
                onizlemeAlan = RectangleF.Empty;
                SecimDairesi(g, new RectangleF(r.Right - Tema.S(34), r.Y + Tema.S(14), Tema.S(22), Tema.S(22)), false);
                y0 = r.Y + Tema.S(14);
            }

            float x = r.X + Tema.S(12);
            Tema.IkonCiz(g, p.Ikon, 11f, p.Acik ? Renk.Yazi2 : Renk.Yazi3, new RectangleF(x - Tema.S(3), y0, Tema.S(22), Tema.S(22)));
            AdCiz(g, Tema.YaziKalin(10f), x + Tema.S(22), y0, r.Right - x - Tema.S(22) - Tema.S(onizleme ? 12 : 44), Tema.S(22));
            Tema.YaziCiz(g, AltYazi(), Tema.Yazi(8.25f), AltRenk, new RectangleF(x + Tema.S(22), y0 + Tema.S(20), r.Right - x - Tema.S(36), Tema.S(17)));

            float y2 = y0 + Tema.S(42), yarim = (r.Width - Tema.S(28)) / 2f;
            var kucuk = Tema.Yazi(8.25f);
            if (p.Acik && d != null)
            {
                Bilgi(g, Ik.Guc, d["kapanma"], x, y2, yarim, kucuk);
                Bilgi(g, Ik.Saat, Sure(d["acik_sure"]), x + yarim, y2, yarim, kucuk);
            }
            else if (!onizleme) Bilgi(g, SifreHata ? Ik.Uyari : Ik.Kopuk, KapaliYazi(), x, y2, r.Width - Tema.S(28), kucuk);
            else if (SifreHata) Bilgi(g, Ik.Uyari, "Şifre uyuşmuyor", x, y2, r.Width - Tema.S(28), kucuk);
        }

        void SatirCiz(Graphics g)
        {
            var p = Pc; var d = p.SonDurum;
            var r = new RectangleF(0, Tema.S(2), Width - 1, Height - Tema.S(6));
            if (secili || uzerinde)
                using (var yol = Tema.Yuvarlak(r, Tema.S(12)))
                using (var b = new SolidBrush(secili ? Color.FromArgb(236, 246, 252) : Renk.Hover)) g.FillPath(b, yol);
            SecimDairesi(g, new RectangleF(Tema.S(14), r.Y + (r.Height - Tema.S(20)) / 2, Tema.S(20), Tema.S(20)), false);
            Tema.IkonCiz(g, p.Ikon, 12f, p.Acik ? Renk.Yazi2 : Renk.Yazi3, new RectangleF(Tema.S(44), r.Y, Tema.S(26), r.Height));
            float adG = Math.Min(Tema.S(250), Width * 0.28f);
            AdCiz(g, Tema.YaziKalin(10.5f), Tema.S(78), r.Y + Tema.S(7), adG, Tema.S(22));
            Tema.YaziCiz(g, AltYazi(), Tema.Yazi(8.5f), AltRenk, new RectangleF(Tema.S(78), r.Y + Tema.S(28), adG, Tema.S(18)));

            float x = Tema.S(78) + adG + Tema.S(20), kalan = Width - x - Tema.S(16);
            var f = Tema.Yazi(9f);
            if (p.Acik && d != null)
            {
                float k1 = kalan * 0.26f, k2 = kalan * 0.22f;
                Bilgi(g, Ik.Guc, d["kapanma"], x, r.Y + (r.Height - Tema.S(20)) / 2, k1, f);
                Bilgi(g, Ik.Saat, Sure(d["acik_sure"]), x + k1, r.Y + (r.Height - Tema.S(20)) / 2, k2, f);
                Bilgi(g, Ik.Yazici, Yazici(d["yazicilar"]), x + k1 + k2, r.Y + (r.Height - Tema.S(20)) / 2, kalan - k1 - k2, f);
            }
            else Bilgi(g, SifreHata ? Ik.Uyari : Ik.Kopuk, KapaliYazi(), x, r.Y + (r.Height - Tema.S(20)) / 2, kalan, f);
        }

        static void Bilgi(Graphics g, string ikon, string metin, float x, float y, float w, Font f)
        {
            Tema.IkonCiz(g, ikon, 9f, Renk.Yazi3, new RectangleF(x - Tema.S(2), y, Tema.S(20), Tema.S(20)));
            Tema.YaziCiz(g, metin, f, Renk.Yazi2, new RectangleF(x + Tema.S(20), y, w - Tema.S(24), Tema.S(20)));
        }
    }

    /// <summary>Izgarada grup başlığı: renkli nokta, grup adı (tıklayınca yerinde düzenlenir), sayı ve "Seç" bağlantısı.
    /// Bilgisayar sürüklenirken hedef grup vurgulanır.</summary>
    class GrupBaslik : Control
    {
        public readonly string Kod;
        public string Bilgi = "";
        public bool TumuSecili;
        bool hedef;
        bool linkUzerinde, adUzerinde;
        RectangleF link, adAlan;
        TextBox kutu;
        public event EventHandler SecTiklandi;
        public event Action<GrupBaslik, string> AdDegisti;

        public bool Hedef { get => hedef; set { if (hedef != value) { hedef = value; Invalidate(); } } }

        public GrupBaslik(string kod)
        {
            Kod = kod;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Height = Tema.S(40); Margin = Tema.Pd(0, 10, 0, 4);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool l = link.Contains(e.Location), a = kutu == null && adAlan.Contains(e.Location);
            if (l != linkUzerinde || a != adUzerinde) { linkUzerinde = l; adUzerinde = a; Cursor = l || a ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }
        protected override void OnMouseLeave(EventArgs e) { linkUzerinde = adUzerinde = ustunde = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (link.Contains(e.Location)) SecTiklandi?.Invoke(this, EventArgs.Empty);
            else if (adAlan.Contains(e.Location)) AdiDuzenle();
        }

        /// <summary>Grup adının yerinde küçük bir yazı kutusu açar. Enter veya başka yere tıklama kaydeder, Esc vazgeçer.</summary>
        public void AdiDuzenle()
        {
            if (kutu != null) return;
            var f = Tema.YaziKalin(12f);
            kutu = new TextBox { BorderStyle = BorderStyle.None, Font = f, Text = Gruplar.Ad(Kod), BackColor = Renk.Yuzey, ForeColor = Renk.Yazi, MaxLength = 24 };
            int h = kutu.PreferredHeight;
            kutu.SetBounds(Tema.S(4), Tema.S(8) + (Tema.S(26) - h) / 2, Tema.S(220), h);
            bool bitti = false;
            Action bitir = null;
            bitir = () =>
            {
                if (bitti) return; bitti = true;
                var yeni = kutu.Text.Trim(); var k = kutu; kutu = null;
                Controls.Remove(k); k.Dispose(); Invalidate();
                if (yeni != "" && yeni != Gruplar.Ad(Kod)) AdDegisti?.Invoke(this, yeni);
            };
            kutu.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; bitir(); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; kutu.Text = Gruplar.Ad(Kod); bitir(); }
            };
            kutu.LostFocus += (s, e) => { if (!bitti) BeginInvoke(bitir); };
            Controls.Add(kutu); Invalidate();
            kutu.Focus(); kutu.SelectAll();
        }

        bool ustunde;
        protected override void OnMouseEnter(EventArgs e) { ustunde = true; Invalidate(); base.OnMouseEnter(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            var renk = Renk.Mavi;
            // Yazılar alt çizgiye yakın, ortak bir taban çizgisinde durur
            var satir = new RectangleF(0, Tema.S(8), Width, Tema.S(26));
            float ort = satir.Y + satir.Height / 2f;
            if (hedef)
                using (var yol = Tema.Yuvarlak(new RectangleF(0, Tema.S(2), Width - 1, Height - Tema.S(3)), Tema.S(8)))
                using (var b = new SolidBrush(Renk.Acik(renk, 24))) using (var pen = new Pen(Renk.Acik(renk, 160), Tema.S(1.5f)))
                { g.FillPath(b, yol); g.DrawPath(pen, yol); }
            float x0 = Tema.S(hedef ? 12 : 2);
            var f = Tema.YaziKalin(12f);
            var ad = Gruplar.Ad(Kod);
            float w = Tema.Olc(g, ad, f);
            adAlan = new RectangleF(x0 - Tema.S(6), satir.Y, w + Tema.S(12), satir.Height);
            if (kutu != null)
            {
                var r = new RectangleF(kutu.Left - Tema.S(8), kutu.Top - Tema.S(6), kutu.Width + Tema.S(16), kutu.Height + Tema.S(12));
                using (var yol = Tema.Yuvarlak(r, Tema.S(8))) using (var b = new SolidBrush(Renk.Yuzey)) using (var pen = new Pen(Renk.Mavi, Tema.S(1.5f)))
                { g.FillPath(b, yol); g.DrawPath(pen, yol); }
                return;
            }
            if (adUzerinde && !hedef) using (var yol = Tema.Yuvarlak(adAlan, Tema.S(6))) using (var b = new SolidBrush(Renk.Hover)) g.FillPath(b, yol);
            Tema.YaziCiz(g, ad, f, Renk.Yazi, new RectangleF(x0, satir.Y, w + Tema.S(4), satir.Height));
            float x = x0 + w + Tema.S(10);
            if (adUzerinde && !hedef) { Tema.IkonCiz(g, Ik.Duzenle, 9f, Renk.Yazi3, new RectangleF(x - Tema.S(4), satir.Y, Tema.S(20), satir.Height)); x += Tema.S(18); }
            var bilgi = hedef ? "Buraya bırakın" : Bilgi;
            var fb = Tema.Yazi(9f);
            float bw = Tema.Olc(g, bilgi, fb);
            Tema.YaziCiz(g, bilgi, fb, hedef ? Renk.MaviKoyu : Renk.Yazi3, new RectangleF(x, satir.Y + Tema.S(1), bw + Tema.S(4), satir.Height));
            x += bw + Tema.S(12);
            link = RectangleF.Empty;
            if (!hedef)
            {
                // Sessiz "Seç" düğmesi: normalde yalnız gri yazı, üzerine gelince zeminli
                var fl = Tema.YaziKalin(9f);
                var t = TumuSecili ? "Seçimi kaldır" : "Seç";
                float lw = Tema.Olc(g, t, fl) + Tema.S(20);
                link = new RectangleF(x - Tema.S(4), ort - Tema.S(12), lw, Tema.S(24));
                if (linkUzerinde || TumuSecili)
                    using (var yol = Tema.Yuvarlak(link, Tema.S(6))) using (var b = new SolidBrush(TumuSecili && !linkUzerinde ? Renk.Acik(Renk.Mavi, 30) : Renk.Hover)) g.FillPath(b, yol);
                Tema.YaziCiz(g, t, fl, TumuSecili ? Renk.MaviKoyu : linkUzerinde || ustunde ? Renk.Yazi : Renk.Yazi3, link, StringAlignment.Center);
                x = link.Right + Tema.S(12);
            }
            // İnce ayırıcı çizgi: başlığın kalanını doldurur, grupları birbirinden ayırır
            if (!hedef) using (var pen = new Pen(Renk.Cizgi)) g.DrawLine(pen, x, ort + 0.5f, Width - Tema.S(16), ort + 0.5f);
        }
    }

    class DuyuruListesi : ListBox
    {
        public string BosBaslik = "", BosAlt = "", BosIkon = Ik.Megafon;
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x000F && Items.Count == 0 && BosBaslik != "")
                using (var g = CreateGraphics()) { g.Clear(BackColor); Tema.BosCiz(g, ClientRectangle, BosIkon, BosBaslik, BosAlt); }
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); if (Items.Count == 0) Invalidate(); }


        public DuyuruListesi()
        {
            DrawMode = DrawMode.OwnerDrawFixed; ItemHeight = Tema.S(72); BorderStyle = BorderStyle.None;
            BackColor = Renk.Yuzey; IntegralHeight = false; Cursor = Cursors.Hand;
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            var k = (DuyuruKaydi)Items[e.Index];
            var g = e.Graphics; Tema.Kaliteli(g);
            var b0 = e.Bounds;
            using (var b = new SolidBrush(Renk.Yuzey)) g.FillRectangle(b, b0);
            if ((e.State & DrawItemState.Selected) != 0)
                using (var yol = Tema.Yuvarlak(new RectangleF(b0.X + Tema.S(6), b0.Y + Tema.S(3), b0.Width - Tema.S(12), b0.Height - Tema.S(6)), Tema.S(10)))
                using (var b = new SolidBrush(Renk.Hover)) g.FillPath(b, yol);
            Tema.IkonCiz(g, Ik.Megafon, 13f, Renk.Yazi2, new RectangleF(b0.X + Tema.S(14), b0.Y, Tema.S(32), b0.Height));
            float x = b0.X + Tema.S(56), sag = Tema.S(220);
            Tema.YaziCiz(g, k.Baslik == "" ? "Duyuru" : k.Baslik, Tema.YaziKalin(10.5f), Renk.Yazi, new RectangleF(x, b0.Y + Tema.S(12), b0.Width - x - sag, Tema.S(24)));
            Tema.YaziCiz(g, k.Metin.Replace("\r", " ").Replace("\n", " "), Tema.Yazi(9.5f), Renk.Yazi2, new RectangleF(x, b0.Y + Tema.S(36), b0.Width - x - sag, Tema.S(22)));

            int ulasan = k.Ulasan.Count, okuyan = k.Okuyan.Count(o => k.Ulasan.Contains(o.Key, StringComparer.OrdinalIgnoreCase));
            bool hepsi = ulasan > 0 && okuyan >= ulasan;
            var hap = ulasan == 0 ? "Ulaşmadı" : okuyan + " / " + ulasan + " okudu";
            var f = Tema.YaziKalin(8.5f);
            {
                float w = Tema.Olc(g, hap, f) + Tema.S(30);
                var hr = new RectangleF(b0.Right - w - Tema.S(18), b0.Y + Tema.S(12), w, Tema.S(24));
                var c = hepsi ? Renk.Yesil : ulasan == 0 ? Renk.Hata : Renk.Turuncu;
                using (var yol = Tema.Yuvarlak(hr, hr.Height / 2)) using (var b = new SolidBrush(Renk.Acik(c, 30))) g.FillPath(b, yol);
                Tema.IkonCiz(g, hepsi ? Ik.Okundu : Ik.Saat, 8.5f, hepsi ? Renk.YesilKoyu : c, new RectangleF(hr.X + Tema.S(4), hr.Y, Tema.S(22), hr.Height));
                Tema.YaziCiz(g, hap, f, hepsi ? Renk.YesilKoyu : Renk.Karistir(c, Color.Black, 0.25), new RectangleF(hr.X + Tema.S(24), hr.Y, w - Tema.S(26), hr.Height));
            }
            Tema.YaziCiz(g, k.Zaman.Date == DateTime.Today ? "Bugün " + k.Zaman.ToString("HH:mm") : k.Zaman.ToString("dd.MM.yyyy HH:mm"), Tema.Yazi(8.75f), Renk.Yazi3,
                new RectangleF(b0.Right - Tema.S(200), b0.Y + Tema.S(38), Tema.S(182), Tema.S(20)), StringAlignment.Far);
            using (var pen = new Pen(Renk.Cizgi)) g.DrawLine(pen, b0.X + Tema.S(56), b0.Bottom - 1, b0.Right - Tema.S(18), b0.Bottom - 1);
        }
    }

    /// <summary>Üstteki özet kartı (ör. "5 Açık").</summary>
    class OzetKart : Control
    {
        public string Deger = "", Etiket = "", Ikon = "";
        public Color Ton = Renk.Mavi;

        public OzetKart(string etiket, string ikon, Color ton)
        {
            Etiket = etiket; Ikon = ikon; Ton = ton;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Size = Tema.S(200, 72); Margin = Tema.Pd(0, 0, 12, 0);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            Tema.YuzenKart(g, new RectangleF(Tema.S(2), Tema.S(1), Width - Tema.S(4), Height - Tema.S(8)), Tema.S(12), Renk.Yuzey, 0);
            var d = new RectangleF(Tema.S(16), (Height - Tema.S(6) - Tema.S(36)) / 2f, Tema.S(36), Tema.S(36));
            using (var b = new SolidBrush(Renk.Acik(Ton, 26))) g.FillEllipse(b, d);
            Tema.IkonCiz(g, Ikon, 13f, Ton, d);
            Tema.YaziCiz(g, Deger, Tema.YaziKalin(14f), Renk.Yazi, new RectangleF(Tema.S(64), Tema.S(9), Width - Tema.S(72), Tema.S(28)));
            Tema.YaziCiz(g, Etiket, Tema.Yazi(8.5f), Renk.Yazi2, new RectangleF(Tema.S(65), Tema.S(36), Width - Tema.S(72), Tema.S(20)));
        }
    }

    /// <summary>Yan menü öğesi.</summary>
    /// <summary>Kenarlıksız ana pencerenin sağ üstündeki Windows tarzı küçült / büyüt / kapat düğmeleri.</summary>
    class PencereDugmeleri : Control
    {
        readonly Form f;
        int uzerinde = -1, basili = -1;
        public PencereDugmeleri(Form f)
        {
            this.f = f;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Size = Tema.S(46 * 3, 32);
        }
        int Hangi(Point p) => p.X < 0 || p.Y < 0 || p.Y >= Height ? -1 : Math.Min(2, p.X / (Width / 3));
        protected override void OnMouseMove(MouseEventArgs e) { int h = Hangi(e.Location); if (h != uzerinde) { uzerinde = h; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { uzerinde = -1; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { basili = Hangi(e.Location); Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            int h = Hangi(e.Location), b = basili; basili = -1; Invalidate();
            if (e.Button != MouseButtons.Left || h != b) return;
            if (h == 0) f.WindowState = FormWindowState.Minimized;
            else if (h == 1) BuyutKucult(f);
            else if (h == 2) f.Close();
        }

        public static void BuyutKucult(Form f)
        {
            if (f.WindowState == FormWindowState.Maximized) f.WindowState = FormWindowState.Normal;
            else f.WindowState = FormWindowState.Maximized;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int w = Width / 3;
            for (int i = 0; i < 3; i++)
            {
                var r = new Rectangle(i * w, 0, w, Height);
                if (uzerinde == i)
                {
                    var c = i == 2 ? Color.FromArgb(basili == i ? 241 : 232, basili == i ? 112 : 17, basili == i ? 122 : 35) : Color.FromArgb(basili == i ? 34 : 18, 0, 0, 0);
                    using (var b = new SolidBrush(c)) g.FillRectangle(b, r);
                }
                var renk = uzerinde == 2 && i == 2 ? Color.White : Renk.Yazi;
                float cx = r.X + w / 2f, cy = Height / 2f, k = Tema.S(5);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
                using (var pen = new Pen(renk, 1f))
                {
                    if (i == 0) g.DrawLine(pen, cx - k, cy, cx + k, cy);
                    else if (i == 1)
                    {
                        if (f.WindowState == FormWindowState.Maximized)
                        {
                            g.DrawRectangle(pen, cx - k, cy - k + Tema.S(2), k * 2 - Tema.S(2), k * 2 - Tema.S(2));
                            g.DrawLine(pen, cx - k + Tema.S(2), cy - k, cx + k, cy - k); g.DrawLine(pen, cx + k, cy - k, cx + k, cy + k - Tema.S(2));
                        }
                        else g.DrawRectangle(pen, cx - k, cy - k, k * 2, k * 2);
                    }
                    else
                    {
                        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                        g.DrawLine(pen, cx - k, cy - k, cx + k, cy + k); g.DrawLine(pen, cx + k, cy - k, cx - k, cy + k);
                    }
                }
            }
        }
    }

    class MenuOgesi : Control
    {
        readonly string ikon;
        bool uzerinde, aktif;
        public string Rozet = "";
        public bool Aktif { get => aktif; set { aktif = value; Invalidate(); } }

        public MenuOgesi(string metin, string ikon)
        {
            Text = metin; this.ikon = ikon;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Cursor = Cursors.Hand; Height = Tema.S(38);
        }

        protected override void OnMouseEnter(EventArgs e) { uzerinde = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { uzerinde = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            if (aktif || uzerinde)
                using (var p = Tema.Yuvarlak(new RectangleF(0, 0, Width - 1, Height - 1), Tema.S(8)))
                using (var b = new SolidBrush(aktif ? Renk.Yuzey : Renk.Hover)) g.FillPath(b, p);
            Tema.IkonCiz(g, ikon, 12f, aktif ? Renk.Mavi : Renk.Yazi2, new RectangleF(Tema.S(8), 0, Tema.S(30), Height));
            Tema.YaziCiz(g, Text, Tema.Yazi(10f), aktif ? Renk.Yazi : Renk.Yazi2, new RectangleF(Tema.S(42), 0, Width - Tema.S(Rozet != "" ? 80 : 46), Height));
            if (Rozet != "")
            {
                var f = Tema.YaziKalin(8f);
                {
                    var w = Math.Max(Tema.S(22), Tema.Olc(g, Rozet, f) + Tema.S(10));
                    var r = new RectangleF(Width - w - Tema.S(10), (Height - Tema.S(20)) / 2f, w, Tema.S(20));
                    using (var p = Tema.Yuvarlak(r, r.Height / 2)) using (var b = new SolidBrush(Renk.Acik(Renk.Mavi, 36))) g.FillPath(b, p);
                    Tema.YaziCiz(g, Rozet, f, Renk.MaviKoyu, r, StringAlignment.Center);
                }
            }
        }
    }

    /// <summary>Etkinlik kaydı satırları.</summary>
    class KayitListesi : ListBox
    {
        public class Oge { public DateTime Zaman; public string Metin; public int Tur; /* 0 bilgi, 1 başarılı, 2 hata */ }

        public string BosBaslik = "", BosAlt = "", BosIkon = Ik.Gecmis;
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x000F && Items.Count == 0 && BosBaslik != "")
                using (var g = CreateGraphics()) { g.Clear(BackColor); Tema.BosCiz(g, ClientRectangle, BosIkon, BosBaslik, BosAlt); }
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); if (Items.Count == 0) Invalidate(); }

        public KayitListesi()
        {
            DrawMode = DrawMode.OwnerDrawFixed; ItemHeight = Tema.S(46); BorderStyle = BorderStyle.None;
            BackColor = Renk.Yuzey; IntegralHeight = false; SelectionMode = SelectionMode.None;
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            var o = (Oge)Items[e.Index];
            var g = e.Graphics; Tema.Kaliteli(g);
            using (var b = new SolidBrush(Renk.Yuzey)) g.FillRectangle(b, e.Bounds);
            var b0 = e.Bounds;
            Color c = o.Tur == 1 ? Renk.Yesil : o.Tur == 2 ? Renk.Hata : Renk.Mavi;
            string ik = o.Tur == 1 ? Ik.TikDaire : o.Tur == 2 ? Ik.HataDaire : Ik.Bilgi;
            Tema.IkonCiz(g, ik, 12f, c, new RectangleF(b0.X + Tema.S(16), b0.Y, Tema.S(28), b0.Height));
            Tema.YaziCiz(g, o.Zaman.ToString("HH:mm:ss"), Tema.Yazi(9f), Renk.Yazi3, new RectangleF(b0.X + Tema.S(52), b0.Y, Tema.S(70), b0.Height));
            Tema.YaziCiz(g, o.Metin, o.Tur == 0 ? Tema.YaziKalin(10f) : Tema.Yazi(10f), Renk.Yazi, new RectangleF(b0.X + Tema.S(124), b0.Y, b0.Width - Tema.S(140), b0.Height));
            using (var pen = new Pen(Renk.Cizgi)) g.DrawLine(pen, b0.X + Tema.S(16), b0.Bottom - 1, b0.Right - Tema.S(16), b0.Bottom - 1);
        }
    }

    /// <summary>Kartların dizildiği, yalnızca dikey kaydırılan alan.</summary>
    class Izgara : FlowLayoutPanel
    {
        public Izgara()
        {
            AutoScroll = false; HorizontalScroll.Maximum = 0; HorizontalScroll.Visible = false; VerticalScroll.Visible = false; AutoScroll = true; // yalnızca dikey kaydırma
            BackColor = Renk.Zemin; WrapContents = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        }
    }
}
