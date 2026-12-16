using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Sem.Arayuz;

namespace Sem.Yonetici
{
    /// <summary>Bilgisayarın durum bilgileri (kart, liste satırı ve denetçi paneli aynı yazıları kullanır).</summary>
    static class PcBilgi
    {
        public static bool SifreHata(Pc p) => !p.Acik && p.Hata != "";
        public static bool BuBilgisayar(Pc p) => p.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase);

        /// <summary>Sağlık uyarısı varsa ilkinin metni (disk dolu, disk arızası); yoksa boş.</summary>
        public static string Saglik(Pc p)
        {
            var s = p.SonDurum?["saglik"] ?? "";
            if (s == "" || !p.Acik) return "";
            var ilk = s.Split(';')[0]; var i = ilk.IndexOf('|');
            return i >= 0 ? ilk.Substring(i + 1) : ilk;
        }

        /// <summary>Durum noktası: açık yeşil, uyarı/şifre turuncu, kapalı gri.</summary>
        public static Color Nokta(Pc p) => SifreHata(p) || Saglik(p) != "" ? Renk.Turuncu : p.Acik ? Renk.Yesil : Renk.Yazi3;

        public static string KapaliYazi(Pc p) => SifreHata(p) ? "Şifre uyuşmuyor" :
            p.SonGorulme > DateTime.MinValue ? (p.SonGorulme.Date == DateTime.Today ? "Bugün " + p.SonGorulme.ToString("HH:mm") : p.SonGorulme.ToString("dd.MM HH:mm")) : "Kapalı";

        public static string Kapanis(Pc p)
        {
            var k = p.Acik ? p.SonDurum?["kapanma"] ?? "" : "";
            return k == "" ? "—" : k;
        }

        /// <summary>Açık kalma süresi kısa ("3 sa", "25 dk"); kapalıysa "Kapalı".</summary>
        public static string AcikSure(Pc p, bool kisa = true)
        {
            if (!p.Acik) return "Kapalı";
            long sn; if (!long.TryParse(p.SonDurum?["acik_sure"] ?? "", out sn)) return "—";
            var t = TimeSpan.FromSeconds(sn);
            if (!kisa) return PcKart.Sure(sn.ToString());
            return t.TotalDays >= 1 ? (int)t.TotalDays + " gün" : t.TotalHours >= 1 ? (int)t.TotalHours + " sa" : t.Minutes + " dk";
        }

        /// <summary>Durum sütunu: sağlık uyarısı, "Sağlıklı", kapalıysa son görülme.</summary>
        public static (string metin, Color renk) Durum(Pc p)
        {
            if (SifreHata(p)) return ("Şifre uyuşmuyor", Renk.Turuncu);
            if (!p.Acik) return (KapaliYazi(p), Renk.Yazi2);
            var s = Saglik(p);
            return s != "" ? (s, Renk.Turuncu) : ("Sağlıklı", Renk.Yazi2);
        }
    }

    /// <summary>
    /// Izgara görünümünde bir bilgisayar kartı (A tarzı ince kenarlı kart): ekran önizlemesi, durum noktası, ad, kısa bilgi.
    /// Önizlemeye tıklayınca büyük görüntü açılır, kartın geri kalanına tıklayınca seçilir; çift tık adı/grubu düzenler.
    /// </summary>
    class PcKart : Control
    {
        public Pc Pc;
        bool secili, uzerinde, onizlemeUzerinde, onizleme;
        RectangleF onizlemeAlan, secimAlan;
        public event EventHandler SecimDegisti, BuyutIstendi, DuzenleIstendi;

        public bool Secili { get => secili; set { if (secili != value) { secili = value; Invalidate(); SecimDegisti?.Invoke(this, EventArgs.Empty); } } }
        /// <summary>Eski ad; liste görünümü artık PcListesi'nde.</summary>
        public bool ListeModu { get => false; set { } }
        public bool OnizlemeGoster { get => onizleme; set { onizleme = value; Boyutla(); Invalidate(); } }

        public PcKart(Pc pc, bool liste, bool onizleme)
        {
            Pc = pc; this.onizleme = onizleme;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Cursor = Cursors.Hand;
            Boyutla();
        }

        void Boyutla()
        {
            Size = new Size(Width > 0 ? Width : Tema.S(212), Tema.S(onizleme ? 172 : 66) + Tema.S(6));
            Margin = Tema.Pd(0, 0, 12, 12);
        }

        protected override void OnMouseEnter(EventArgs e) { uzerinde = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { uzerinde = onizlemeUzerinde = false; Invalidate(); base.OnMouseLeave(e); }

        bool OnizlemeVar => onizleme && Pc.Acik && Pc.Onizleme != null;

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

        /// <summary>Kartın ikinci satırı: açıkken kapanış ve süre, uyarı varsa uyarı, kapalıyken son görülme.</summary>
        string Ikinci()
        {
            var p = Pc;
            if (PcBilgi.SifreHata(p)) return "Şifre uyuşmuyor";
            var s = PcBilgi.Saglik(p); if (s != "") return s;
            if (!p.Acik) return PcBilgi.KapaliYazi(p) == "Kapalı" ? "Kapalı" : "Kapalı · " + PcBilgi.KapaliYazi(p);
            var l = new List<string>();
            var k = p.SonDurum?["kapanma"] ?? ""; if (k != "") l.Add("Kapanış " + k);
            var su = PcBilgi.AcikSure(p); if (su != "—") l.Add(su + " açık");
            return l.Count == 0 ? p.Ip : string.Join(" · ", l);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            var p = Pc;
            float pay = Tema.S(3);
            var r = new RectangleF(pay, pay, Width - pay * 2 - 1, Height - pay * 2 - 1);
            if (secili) Tema.Doldur(g, RectangleF.Inflate(r, pay, pay), Tema.S(Olcu.KartYaricap) + pay, Renk.VurguZemin);
            Tema.Doldur(g, r, Tema.S(Olcu.KartYaricap), Renk.Yuzey, secili ? Renk.Mavi : uzerinde ? Renk.CizgiKoyu : Renk.Cizgi);

            float y0;
            if (onizleme)
            {
                var pr = new RectangleF(r.X + Tema.S(8), r.Y + Tema.S(8), r.Width - Tema.S(16), Tema.S(104));
                onizlemeAlan = pr;
                using (var yol = Tema.Yuvarlak(pr, Tema.S(6)))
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
                            var cip = new RectangleF(pr.Right - Tema.S(34), pr.Bottom - Tema.S(34), Tema.S(26), Tema.S(26));
                            Tema.Doldur(g, cip, Tema.S(7), Color.FromArgb(170, 20, 22, 26));
                            Tema.Ikon(g, Ik.Buyut, cip, 14, Color.White);
                        }
                    }
                    else
                    {
                        using (var b = new SolidBrush(Renk.Alan)) g.FillRectangle(b, pr);
                        string m = p.Acik ? (p.OnizlemeHata != "" ? p.OnizlemeHata : "Görüntü bekleniyor…") : PcBilgi.SifreHata(p) ? "Şifre uyuşmuyor" : "Kapalı";
                        Tema.Ikon(g, p.Acik ? Ik.Kamera : PcBilgi.SifreHata(p) ? Ik.Uyari : Ik.Guc, new RectangleF(pr.X, pr.Y + pr.Height / 2 - Tema.S(22), pr.Width, Tema.S(20)), 18, p.Acik ? Renk.Yazi3 : PcBilgi.SifreHata(p) ? Renk.Turuncu : Renk.Yazi3);
                        Tema.YaziCiz(g, m, Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi3, new RectangleF(pr.X + Tema.S(8), pr.Y + pr.Height / 2 + Tema.S(4), pr.Width - Tema.S(16), Tema.S(18)), StringAlignment.Center);
                    }
                    g.Clip = eski;
                }
                SecimDairesi(g, new RectangleF(pr.Right - Tema.S(27), pr.Y + Tema.S(7), Tema.S(20), Tema.S(20)), true);
                y0 = pr.Bottom + Tema.S(8);
            }
            else
            {
                onizlemeAlan = RectangleF.Empty;
                SecimDairesi(g, new RectangleF(r.Right - Tema.S(30), r.Y + Tema.S(10), Tema.S(20), Tema.S(20)), false);
                y0 = r.Y + Tema.S(10);
            }

            float x = r.X + Tema.S(12);
            if (!onizleme) { Tema.Ikon(g, p.Ikon, new RectangleF(x, y0, Tema.S(16), Tema.S(20)), 16, Renk.Yazi2); x += Tema.S(24); }
            // Ad satırı: durum noktası + yarı kalın ad
            Tema.Nokta(g, x + Tema.S(3.5f), y0 + Tema.S(10), PcBilgi.Nokta(p));
            var fAd = Tema.YaziKalin(Tema.Pt.Govde);
            float sagPay = onizleme ? Tema.S(12) : Tema.S(40);
            Tema.YaziCiz(g, p.Baslik, fAd, Renk.Yazi, new RectangleF(x + Tema.S(14), y0, r.Right - x - Tema.S(14) - sagPay, Tema.S(20)));
            bool uyari = PcBilgi.SifreHata(p) || PcBilgi.Saglik(p) != "";
            Tema.YaziCiz(g, Ikinci(), Tema.Yazi(Tema.Pt.Ikincil), uyari ? Renk.Turuncu : Renk.Yazi2, new RectangleF(r.X + Tema.S(12), y0 + Tema.S(22), r.Right - r.X - Tema.S(24), Tema.S(18)));
            if (Suruklenen) using (var b = new SolidBrush(Color.FromArgb(150, Renk.Zemin))) g.FillRectangle(b, ClientRectangle);
        }

        void SecimDairesi(Graphics g, RectangleF sd, bool zeminli)
        {
            secimAlan = RectangleF.Inflate(sd, Tema.S(6), Tema.S(6));
            if (secili)
            {
                using (var b = new SolidBrush(Renk.Mavi)) g.FillEllipse(b, sd);
                Tema.Ikon(g, Ik.Tik, sd, 12, Color.White, 2.4f);
            }
            else if (uzerinde)
            {
                if (zeminli) using (var b = new SolidBrush(Color.FromArgb(220, 255, 255, 255))) g.FillEllipse(b, sd);
                using (var pen = new Pen(Renk.Yazi3, Tema.S(1.5f))) g.DrawEllipse(pen, sd);
            }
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
            BackColor = Color.Transparent; Height = Tema.S(34); Margin = Tema.Pd(0, 4, 0, 4);
        }

        /// <summary>Başlık tutulup sürüklenince (grup sırası değiştirilecek).</summary>
        public event Action<GrupBaslik> SurukleBasladi;
        Point basNokta; bool basildi, suruklendi;
        protected override void OnMouseDown(MouseEventArgs e)
        {
            basildi = e.Button == MouseButtons.Left && !link.Contains(e.Location) && kutu == null && Kod != Gruplar.Varsayilan;
            basNokta = e.Location; suruklendi = false;
            base.OnMouseDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (basildi && (e.Button & MouseButtons.Left) != 0)
            {
                var d = SystemInformation.DragSize;
                if (Math.Abs(e.X - basNokta.X) > d.Width * 2 || Math.Abs(e.Y - basNokta.Y) > d.Height * 2)
                { basildi = false; suruklendi = true; SurukleBasladi?.Invoke(this); return; }
            }
            bool l = link.Contains(e.Location), a = kutu == null && adAlan.Contains(e.Location);
            if (l != linkUzerinde || a != adUzerinde) { linkUzerinde = l; adUzerinde = a; Cursor = l || a ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }
        protected override void OnMouseLeave(EventArgs e) { linkUzerinde = adUzerinde = ustunde = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            basildi = false;
            if (e.Button != MouseButtons.Left || suruklendi) { suruklendi = false; return; }
            if (link.Contains(e.Location)) SecTiklandi?.Invoke(this, EventArgs.Empty);
            else if (adAlan.Contains(e.Location)) AdiDuzenle();
        }

        /// <summary>Grup adının yerinde küçük bir yazı kutusu açar. Enter veya başka yere tıklama kaydeder, Esc vazgeçer.</summary>
        public void AdiDuzenle()
        {
            if (kutu != null) return;
            var f = Tema.YaziKalin(Tema.Pt.Govde);
            kutu = new TextBox { BorderStyle = BorderStyle.None, Font = f, Text = Gruplar.Ad(Kod), BackColor = Renk.Yuzey, ForeColor = Renk.Yazi, MaxLength = 24 };
            int h = kutu.PreferredHeight;
            kutu.SetBounds(Tema.S(8), (Height - h) / 2, Tema.S(220), h);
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
            var satir = new RectangleF(0, 0, Width, Height);
            if (hedef) Tema.Doldur(g, new RectangleF(0.5f, 1, Width - 1.5f, Height - 2), Tema.S(Olcu.Yaricap), Renk.VurguZemin, Renk.Mavi);
            float x0 = Tema.S(hedef ? 10 : 2);
            var f = Tema.YaziKalin(Tema.Pt.Govde);
            var ad = Gruplar.Ad(Kod);
            float w = Tema.Olc(g, ad, f);
            adAlan = new RectangleF(x0 - Tema.S(6), Tema.S(4), w + Tema.S(12), Height - Tema.S(8));
            if (kutu != null)
            {
                var r = new RectangleF(kutu.Left - Tema.S(6), kutu.Top - Tema.S(5), kutu.Width + Tema.S(12), kutu.Height + Tema.S(10));
                Tema.Doldur(g, r, Tema.S(Olcu.Yaricap), Renk.Yuzey, Renk.Mavi);
                return;
            }
            if (adUzerinde && !hedef) Tema.Doldur(g, adAlan, Tema.S(6), Renk.Hover);
            Tema.YaziCiz(g, ad, f, Renk.Yazi, new RectangleF(x0, 0, w + Tema.S(4), Height));
            float x = x0 + w + Tema.S(8);
            if (adUzerinde && !hedef) { Tema.Ikon(g, Ik.Duzenle, new RectangleF(x - Tema.S(2), 0, Tema.S(14), Height), 13, Renk.Yazi3); x += Tema.S(18); }
            var bilgi = hedef ? "Buraya bırakın" : Bilgi;
            var fb = Tema.Yazi(Tema.Pt.Ikincil);
            Tema.YaziCiz(g, bilgi, fb, hedef ? Renk.MaviKoyu : Renk.Yazi3, new RectangleF(x, 0, Width - x - Tema.S(120), Height));
            link = RectangleF.Empty;
            if (!hedef)
            {
                // Sağda vurgu renkli "Seç" bağlantısı
                var t = TumuSecili ? "Seçimi kaldır" : "Seç";
                float lw = Tema.Olc(g, t, fb) + Tema.S(16);
                link = new RectangleF(Width - lw - Tema.S(14), Tema.S(5), lw, Height - Tema.S(10));
                if (linkUzerinde) Tema.Doldur(g, link, Tema.S(6), Renk.VurguZemin);
                Tema.YaziCiz(g, t, fb, Renk.Mavi, link, StringAlignment.Center);
            }
        }
    }

    /// <summary>
    /// Sahip çizimli satır listesi tabanı. Windows ListBox'ta çift tampon (OptimizedDoubleBuffer) satırları siliyor,
    /// fareyle gezerken bütün listeyi yeniden çizmek yanıp sönme yapıyordu: burada arka plan silinmez,
    /// fare değişince yalnız eski ve yeni satır yeniden çizilir.
    /// </summary>
    class CizimListesi : ListBox
    {
        protected int Uzerinde = -1;
        public CizimListesi()
        {
            DrawMode = DrawMode.OwnerDrawFixed; BorderStyle = BorderStyle.None; IntegralHeight = false; BackColor = Renk.Zemin;
            SetStyle(ControlStyles.ResizeRedraw, true);
        }
        /// <summary>Yalnız bu satırı yeniden çizer.</summary>
        public void SatirYenile(int i) { if (i >= 0 && i < Items.Count && IsHandleCreated) Invalidate(GetItemRectangle(i)); }
        protected void UzerindeAyarla(int i)
        {
            if (i == Uzerinde) return;
            int eski = Uzerinde; Uzerinde = i; SatirYenile(eski); SatirYenile(i);
        }
        protected override void OnMouseMove(MouseEventArgs e) { UzerindeAyarla(IndexFromPoint(e.Location)); base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { UzerindeAyarla(-1); base.OnMouseLeave(e); }
        /// <summary>Liste boşken ortadaki yazı.</summary>
        protected virtual void BosCiz(Graphics g) { }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0014) // WM_ERASEBKGND: satırlar kendi zeminini boyar; yalnız satırların altındaki boşluk boyanır
            {
                using (var g = Graphics.FromHdc(m.WParam))
                {
                    int alt = Items.Count == 0 ? 0 : Math.Max(0, (Items.Count - TopIndex) * ItemHeight);
                    if (alt < ClientSize.Height) using (var b = new SolidBrush(BackColor)) g.FillRectangle(b, 0, alt, ClientSize.Width, ClientSize.Height - alt);
                    if (Items.Count == 0) BosCiz(g);
                }
                m.Result = (IntPtr)1; return;
            }
            base.WndProc(ref m);
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }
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
            var b0 = e.Bounds; b0.Width = Math.Min(b0.Width, Parent?.Width ?? b0.Width); // gizli kaydırma çubuğunun altına taşmasın
            using (var b = new SolidBrush(Renk.Yuzey)) g.FillRectangle(b, b0);
            if ((e.State & DrawItemState.Selected) != 0)
                Tema.Doldur(g, new RectangleF(b0.X, b0.Y + Tema.S(2), b0.Width - Tema.S(12), b0.Height - Tema.S(4)), Tema.S(Olcu.Yaricap), Renk.Secili);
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

    /// <summary>Kenarlıksız ana pencerenin sağ üstündeki küçült / büyüt / kapat düğmeleri (araç çubuğunda, 34×28).</summary>
    class PencereDugmeleri : Control
    {
        readonly Form f;
        int uzerinde = -1, basili = -1;
        public PencereDugmeleri(Form f)
        {
            this.f = f;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Size = Tema.S(36 * 3, 28);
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
            var g = e.Graphics; Tema.Kaliteli(g);
            int w = Width / 3;
            for (int i = 0; i < 3; i++)
            {
                var r = new RectangleF(i * w + Tema.S(1), 0, w - Tema.S(2), Height);
                if (uzerinde == i)
                    Tema.Doldur(g, r, Tema.S(6), i == 2 ? (basili == i ? Color.FromArgb(0xC4, 0x2B, 0x1C) : Color.FromArgb(0xE8, 0x11, 0x23)) : basili == i ? Renk.SeciliSaydam : Renk.HoverSaydam);
                var renk = uzerinde == 2 && i == 2 ? Color.White : Renk.Yazi2;
                var ik = i == 0 ? Ik.Kucult : i == 1 ? (f.WindowState == FormWindowState.Maximized ? Ik.PencereGeri : Ik.Buyult) : Ik.Kapat;
                Tema.Ikon(g, ik, r, 14, renk, 1.4f);
            }
        }
    }

    /// <summary>Yan menü satırı: 30 px, 7 px köşe; 16 px ikon (seçiliyken vurgu rengi), 13 px yazı, sağda sayı.</summary>
    class MenuOgesi : Control
    {
        readonly string ikon;
        bool uzerinde, aktif;
        public string Rozet = "";
        /// <summary>Rozet uyarı rengiyle (ör. sağlık sorunu) yazılsın.</summary>
        public bool RozetUyari;
        public bool Aktif { get => aktif; set { aktif = value; Invalidate(); } }

        public MenuOgesi(string metin, string ikon)
        {
            Text = metin; this.ikon = ikon;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Cursor = Cursors.Hand; Height = Tema.S(Olcu.Satir);
        }

        protected override void OnMouseEnter(EventArgs e) { uzerinde = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { uzerinde = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            if (aktif || uzerinde) Tema.Doldur(g, new RectangleF(0, 0, Width, Height), Tema.S(Olcu.Yaricap), aktif ? Renk.SeciliSaydam : Renk.HoverSaydam);
            Tema.Ikon(g, ikon, new RectangleF(Tema.S(10), 0, Tema.S(16), Height), 16, aktif ? Renk.Mavi : Renk.Yazi2);
            float rw = 0;
            if (Rozet != "")
            {
                var f = Tema.Yazi(Tema.Pt.Ikincil);
                rw = Tema.Olc(g, Rozet, f) + Tema.S(4);
                Tema.YaziCiz(g, Rozet, f, RozetUyari ? Renk.Turuncu : Renk.Yazi2, new RectangleF(Width - rw - Tema.S(10), 0, rw + Tema.S(2), Height), StringAlignment.Far);
            }
            Tema.YaziCiz(g, Text, aktif ? Tema.YaziKalin(Tema.Pt.Govde) : Tema.Yazi(Tema.Pt.Govde), Renk.Yazi, new RectangleF(Tema.S(35), 0, Width - Tema.S(40) - rw, Height));
        }
    }

    /// <summary>Etkinlik kaydı satırları.</summary>
    class KayitListesi : ListBox
    {
        public class Oge { public DateTime Zaman; public string Metin, Detay = ""; public int Tur; /* 0 bilgi, 1 başarılı, 2 hata */ }
        /// <summary>Satıra tıklanınca (ayrıntı penceresi).</summary>
        public event Action<Oge> Ac;
        int uzerinde = -1;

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
            BackColor = Renk.Yuzey; IntegralHeight = false; SelectionMode = SelectionMode.None; Cursor = Cursors.Hand;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = IndexFromPoint(e.Location);
            if (i != uzerinde) { int eski = uzerinde; uzerinde = i; foreach (var x in new[] { eski, i }) if (x >= 0 && x < Items.Count) Invalidate(GetItemRectangle(x)); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { int eski = uzerinde; uzerinde = -1; if (eski >= 0 && eski < Items.Count) Invalidate(GetItemRectangle(eski)); base.OnMouseLeave(e); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            int i = IndexFromPoint(e.Location);
            if (e.Button == MouseButtons.Left && i >= 0 && i < Items.Count) Ac?.Invoke((Oge)Items[i]);
            base.OnMouseUp(e);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            var o = (Oge)Items[e.Index];
            var g = e.Graphics; Tema.Kaliteli(g);
            using (var b = new SolidBrush(Renk.Yuzey)) g.FillRectangle(b, e.Bounds);
            var b0 = e.Bounds; b0.Width = Math.Min(b0.Width, Parent?.Width ?? b0.Width); // gizli kaydırma çubuğunun altına taşmasın
            if (e.Index == uzerinde) Tema.Doldur(g, new RectangleF(b0.X + Tema.S(6), b0.Y + Tema.S(2), b0.Width - Tema.S(12) - Tema.S(12), b0.Height - Tema.S(4)), Tema.S(Olcu.Yaricap), Renk.Hover);
            Color c = o.Tur == 1 ? Renk.Yesil : o.Tur == 2 ? Renk.Hata : Renk.Mavi;
            string ik = o.Tur == 1 ? Ik.TikDaire : o.Tur == 2 ? Ik.HataDaire : Ik.Bilgi;
            Tema.IkonCiz(g, ik, 12f, c, new RectangleF(b0.X + Tema.S(16), b0.Y, Tema.S(28), b0.Height));
            Tema.YaziCiz(g, o.Zaman.ToString("HH:mm:ss"), Tema.Yazi(9f), Renk.Yazi3, new RectangleF(b0.X + Tema.S(52), b0.Y, Tema.S(70), b0.Height));
            Tema.YaziCiz(g, o.Metin, o.Tur == 0 ? Tema.YaziKalin(10f) : Tema.Yazi(10f), Renk.Yazi, new RectangleF(b0.X + Tema.S(124), b0.Y, b0.Width - Tema.S(176), b0.Height));
            // Sağda: ayrıntı var işareti (tıklayınca açılır)
            Tema.Ikon(g, Ik.Sag, new RectangleF(b0.Right - Tema.S(48), b0.Y, Tema.S(22), b0.Height), 13, e.Index == uzerinde ? Renk.Yazi : (o.Detay != "" ? Renk.Yazi2 : Renk.Yazi3));
            using (var pen = new Pen(Renk.Cizgi)) g.DrawLine(pen, b0.X + Tema.S(16), b0.Bottom - 1, b0.Right - Tema.S(28), b0.Bottom - 1);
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

    /// <summary>Zamanlayıcılar için: denetim ekranda görünmüyorsa (pencere gizli, simge durumunda ya da sayfa kapalı) iş yapılmaz.</summary>
    static class Gorunurluk
    {
        public static bool Gizli(Control c)
        {
            if (c == null || c.IsDisposed || !c.Visible) return true;
            var f = c.TopLevelControl as Form;
            return f == null || !f.Visible || f.WindowState == FormWindowState.Minimized;
        }
    }
}
