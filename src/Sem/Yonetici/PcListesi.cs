using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Sem.Arayuz;

namespace Sem.Yonetici
{
    /// <summary>
    /// Bilgisayarlar listesi (B00): sabit sütun başlığı (Ad, IP, Kapanış, Açık, Durum), grup başlıkları, 40 px satırlar.
    /// Seçili satır vurgu renginde, beyaz yazı. Tık: yalnız bu; Ctrl: ekle/çıkar; Shift: aralık; çift tık: düzenle; sağ tık: menü.
    /// Seçim durumu dışarıda tutulur (AnaForm'daki PcKart.Secili); liste yalnız çizer ve bildirir.
    /// </summary>
    class PcListesi : Panel
    {
        public class Grup { public string Kod, Ad, Bilgi; public List<Pc> Uyeler = new List<Pc>(); }

        List<Grup> gruplar = new List<Grup>();
        bool gruplu;
        readonly List<(RectangleF alan, Pc pc, Grup grup, int sira)> ogeler = new List<(RectangleF, Pc, Grup, int)>();
        public Func<Pc, bool> SeciliMi = p => false;
        public event Action<Pc, Keys> Tiklandi;
        public event Action<Pc> CiftTiklandi, SagTiklandi;
        public event Action<Grup> GrupTiklandi;
        public event Action<Pc> SurukleBasladi;
        public event Action<string> GrupSurukleBasladi;
        Pc uzerinde; Grup grupUzerinde;
        string hedefKod;
        public string BosBaslik = "Bilgisayarlar aranıyor", BosAlt = "Diğer bilgisayarlarda Sem Ajan kurulu ve açık olmalı. Birkaç saniye içinde burada görünürler.";

        int Ust => Tema.S(12) + Tema.S(30);  // sütun başlığı altı
        int Sol => Tema.S(16);
        int Sag => Tema.S(16);
        int SatirH => Tema.S(Olcu.ListeSatiri);

        public PcListesi()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Renk.Zemin; AutoScroll = true; DoubleBuffered = true;
        }

        /// <summary>Görünür genişlik (InceKaydirma gizli çubuk payını dışarıda bırakır).</summary>
        int Genislik => Parent != null && Parent.ClientSize.Width > 0 && Parent.ClientSize.Width < ClientSize.Width + SystemInformation.VerticalScrollBarWidth + 2 ? Math.Min(ClientSize.Width, Parent.ClientSize.Width) : ClientSize.Width;

        public void Ayarla(List<Grup> g, bool gruplu)
        {
            gruplar = g; this.gruplu = gruplu;
            Diz(); Invalidate();
        }

        public string Hedef { get => hedefKod; set { if (hedefKod != value) { hedefKod = value; Invalidate(); } } }

        void Diz()
        {
            ogeler.Clear();
            float y = Ust;
            foreach (var gr in gruplar)
            {
                if (gruplu) { ogeler.Add((new RectangleF(Sol, y, 0, Tema.S(36)), null, gr, -1)); y += Tema.S(36); }
                int i = 0;
                foreach (var p in gr.Uyeler) { ogeler.Add((new RectangleF(Sol, y, 0, SatirH), p, gr, i++)); y += SatirH; }
                if (!gruplu) y += 0;
            }
            AutoScrollMinSize = new Size(0, (int)y + Tema.S(16));
        }

        public List<Pc> Sirali => gruplar.SelectMany(g => g.Uyeler).ToList();

        (RectangleF alan, Pc pc, Grup grup, int sira) Bul(Point p)
        {
            int dy = -AutoScrollPosition.Y;
            if (p.Y < Ust) return (RectangleF.Empty, null, null, -1);
            foreach (var o in ogeler)
                if (p.Y + dy >= o.alan.Y && p.Y + dy < o.alan.Bottom && p.X >= Sol && p.X < Genislik - Sag) return o;
            return (RectangleF.Empty, null, null, -1);
        }

        /// <summary>Ekran noktasındaki grup (sürükle-bırak): üstündeki en yakın grup.</summary>
        public string GrupNoktada(Point ekran)
        {
            var p = PointToClient(ekran); int dy = -AutoScrollPosition.Y;
            Grup son = gruplar.FirstOrDefault();
            foreach (var o in ogeler) { if (o.alan.Y > p.Y + dy) break; son = o.grup; }
            return son?.Kod;
        }

        protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Invalidate(); }

        Point basNokta; Pc basPc; Grup basGrup; bool grupSuruklendi;
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var o = Bul(e.Location);
            if (o.pc != uzerinde || (o.pc == null ? o.grup : null) != grupUzerinde)
            {
                uzerinde = o.pc; grupUzerinde = o.pc == null ? o.grup : null;
                Cursor = o.pc != null || o.grup != null ? Cursors.Hand : Cursors.Default; Invalidate();
            }
            if (basPc != null && (e.Button & MouseButtons.Left) != 0)
            {
                var d = SystemInformation.DragSize;
                if (Math.Abs(e.X - basNokta.X) > d.Width * 2 || Math.Abs(e.Y - basNokta.Y) > d.Height * 2) { var p = basPc; basPc = null; SurukleBasladi?.Invoke(p); }
            }
            if (basGrup != null && (e.Button & MouseButtons.Left) != 0)
            {
                var d = SystemInformation.DragSize;
                if (Math.Abs(e.X - basNokta.X) > d.Width * 2 || Math.Abs(e.Y - basNokta.Y) > d.Height * 2) { var g = basGrup; basGrup = null; grupSuruklendi = true; GrupSurukleBasladi?.Invoke(g.Kod); }
            }
        }
        protected override void OnMouseLeave(EventArgs e) { uzerinde = null; grupUzerinde = null; Invalidate(); base.OnMouseLeave(e); }
        Pc bekleyen; // seçili satıra düz tık: sürükleme olmazsa bırakınca tek seçime iner
        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            var o = Bul(e.Location);
            basPc = e.Button == MouseButtons.Left ? o.pc : null; basNokta = e.Location; bekleyen = null;
            basGrup = e.Button == MouseButtons.Left && o.pc == null && o.grup != null && o.grup.Kod != Gruplar.Varsayilan ? o.grup : null; grupSuruklendi = false;
            if (o.pc != null && e.Button == MouseButtons.Left)
            {
                if (ModifierKeys == Keys.None && SeciliMi(o.pc)) bekleyen = o.pc;
                else Tiklandi?.Invoke(o.pc, ModifierKeys);
            }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            var o = Bul(e.Location);
            bool surukledi = basPc == null && bekleyen != null;
            basPc = null; basGrup = null;
            if (grupSuruklendi) { grupSuruklendi = false; bekleyen = null; base.OnMouseUp(e); return; }
            if (e.Button == MouseButtons.Left && o.pc == null && o.grup != null) GrupTiklandi?.Invoke(o.grup);
            else if (e.Button == MouseButtons.Left && bekleyen != null && bekleyen == o.pc && !surukledi) Tiklandi?.Invoke(o.pc, Keys.None);
            else if (e.Button == MouseButtons.Right && o.pc != null) SagTiklandi?.Invoke(o.pc);
            bekleyen = null;
            base.OnMouseUp(e);
        }
        protected override void OnDoubleClick(EventArgs e) { var o = Bul(PointToClient(Cursor.Position)); if (o.pc != null) CiftTiklandi?.Invoke(o.pc); base.OnDoubleClick(e); }

        protected override bool IsInputKey(Keys k) => k == Keys.Up || k == Keys.Down || base.IsInputKey(k);
        protected override void OnKeyDown(KeyEventArgs e)
        {
            var l = Sirali; if (l.Count == 0) return;
            if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up)
            {
                int i = l.FindLastIndex(p => SeciliMi(p));
                i = e.KeyCode == Keys.Down ? Math.Min(l.Count - 1, i + 1) : Math.Max(0, i < 0 ? 0 : i - 1);
                Tiklandi?.Invoke(l[i], e.Shift ? Keys.Shift : Keys.None);
                Gorunur(l[i]); e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        /// <summary>Satır görünmüyorsa kaydırır.</summary>
        public void Gorunur(Pc p)
        {
            var o = ogeler.FirstOrDefault(x => x.pc == p); if (o.pc == null) return;
            int dy = -AutoScrollPosition.Y, h = ClientSize.Height;
            if (o.alan.Y - dy < Ust) AutoScrollPosition = new Point(0, (int)o.alan.Y - Ust);
            else if (o.alan.Bottom - dy > h) AutoScrollPosition = new Point(0, (int)o.alan.Bottom - h);
            Invalidate();
        }

        /// <summary>Sütunlar: ikon 28, ardından 1.75 / 1.2 / .8 / .64 / 1.1 oranında, aralarda 8 px.</summary>
        float[] Sutunlar(float w)
        {
            float bosluk = Tema.S(8), ikon = Tema.S(28);
            // Dar listede süre ve kapanış zaten denetçide var. Ad, IP ve durum okunur kalsın.
            var oran = new[] { 1.75f, 1.2f, .8f, .64f, 1.1f };
            if (w < Tema.S(532)) oran[3] = 0;
            if (w < Tema.S(452)) oran[2] = 0;
            if (w < Tema.S(340)) oran[1] = 0;
            float kalan = w - ikon - bosluk * oran.Count(v => v > 0);
            float t = oran.Sum();
            var x = new float[6]; x[0] = ikon + bosluk;
            for (int i = 1; i < 6; i++) x[i] = x[i - 1] + (oran[i - 1] == 0 ? 0 : kalan * oran[i - 1] / t + bosluk);
            return x; // her sütunun sola göre başlangıcı (x[5] = sonu)
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            g.Clear(BackColor);
            float w = Genislik - Sol - Sag;
            var sx = Sutunlar(w);
            int dy = AutoScrollPosition.Y;
            if (ogeler.Count == 0) { Tema.BosCiz(g, new Rectangle(0, Ust, Genislik, ClientSize.Height - Ust), Ik.Masaustu, BosBaslik, BosAlt); }
            var fAd = Tema.Yazi(Tema.Pt.Govde); var fM = Tema.Yazi(Tema.Pt.Govde);
            var durum = g.Save();
            g.SetClip(new Rectangle(0, Ust, Genislik, ClientSize.Height - Ust));
            foreach (var o in ogeler)
            {
                var r = new RectangleF(Sol, o.alan.Y + dy, w, o.alan.Height);
                if (r.Bottom < Ust || r.Y > ClientSize.Height) continue;
                if (o.pc == null)
                {
                    // Grup başlığı: 12 px yarı kalın gri ad, yanında sayı
                    bool hedef = hedefKod == o.grup.Kod;
                    if (hedef) Tema.Doldur(g, new RectangleF(r.X, r.Y + Tema.S(4), r.Width, r.Height - Tema.S(6)), Tema.S(Olcu.Yaricap), Renk.VurguZemin, Renk.Mavi);
                    var fg = Tema.YaziKalin(Tema.Pt.Ikincil);
                    var yr = new RectangleF(r.X + (hedef ? Tema.S(10) : 0), r.Y + Tema.S(12), r.Width, Tema.S(20));
                    float gw = Tema.Olc(g, o.grup.Ad, fg);
                    Tema.YaziCiz(g, o.grup.Ad, fg, grupUzerinde == o.grup ? Renk.Yazi : Renk.Yazi2, yr);
                    Tema.YaziCiz(g, hedef ? "Buraya bırakın" : o.grup.Bilgi, Tema.Yazi(Tema.Pt.Etiket), hedef ? Renk.MaviKoyu : Renk.Yazi3, new RectangleF(yr.X + gw + Tema.S(8), yr.Y, r.Width - gw - Tema.S(8), yr.Height));
                    continue;
                }
                var p = o.pc;
                bool sec = SeciliMi(p);
                if (sec) Tema.Doldur(g, r, Tema.S(Olcu.Yaricap), Renk.Mavi);
                else if (p == uzerinde) Tema.Doldur(g, r, Tema.S(Olcu.Yaricap), Renk.SeciliSaydam);
                else if (o.sira % 2 == 1) Tema.Doldur(g, r, Tema.S(Olcu.Yaricap), Renk.HoverSaydam);
                var ana = sec ? Color.White : Renk.Yazi; var ikinci = sec ? Renk.Karistir(Color.White, Renk.Mavi, 0.14) : Renk.Yazi2;
                Tema.Ikon(g, p.Ikon, new RectangleF(r.X, r.Y, sx[0] - Tema.S(8), r.Height), 16, sec ? Color.White : Renk.Yazi2);
                // Ad: durum noktası + ad (+ "bu bilgisayar")
                float ax = r.X + sx[0];
                Tema.Nokta(g, ax + Tema.S(4), r.Y + r.Height / 2f, PcBilgi.Nokta(p), 7, sec ? Color.White : (Color?)null);
                float adW = sx[1] - sx[0] - Tema.S(8) - Tema.S(16);
                float olc = Math.Min(adW, Tema.Olc(g, p.Baslik, fAd));
                Tema.YaziCiz(g, p.Baslik, fAd, ana, new RectangleF(ax + Tema.S(16), r.Y, adW, r.Height));
                if (PcBilgi.BuBilgisayar(p) && olc + Tema.S(90) < adW)
                    Tema.YaziCiz(g, "bu bilgisayar", Tema.Yazi(Tema.Pt.Etiket), sec ? ikinci : Renk.Yazi3, new RectangleF(ax + Tema.S(24) + olc, r.Y, adW - olc, r.Height));
                if (sx[2] > sx[1]) Hucre(g, p.Ip, fM, ikinci, r, sx, 1);
                if (sx[3] > sx[2]) Hucre(g, PcBilgi.Kapanis(p), fM, ikinci, r, sx, 2);
                if (sx[4] > sx[3]) Hucre(g, PcBilgi.AcikSure(p), fM, ikinci, r, sx, 3);
                var (dm, dr) = PcBilgi.Durum(p);
                Hucre(g, dm, fM, sec ? Color.White : dr == Renk.Turuncu ? Renk.Turuncu : Renk.Yazi2, r, sx, 4);
            }
            g.Restore(durum);
            // Sabit sütun başlığı
            var hb = new RectangleF(Sol, Tema.S(12), w, Tema.S(30));
            using (var b = new SolidBrush(BackColor)) g.FillRectangle(b, 0, 0, Genislik, Ust);
            var fh = Tema.Yazi(Tema.Pt.Etiket + 0.4f);
            string[] ad = { "Ad", "IP", "Kapanış", "Açık", "Durum" };
            for (int i = 0; i < 5; i++) if (sx[i + 1] > sx[i]) Tema.YaziCiz(g, ad[i], fh, Renk.Yazi3, new RectangleF(hb.X + sx[i], hb.Y, sx[i + 1] - sx[i] - Tema.S(8), hb.Height));
            Tema.Ayrac(g, hb.X, hb.Right, hb.Bottom - 1);
        }

        static void Hucre(Graphics g, string metin, Font f, Color renk, RectangleF r, float[] sx, int i) =>
            Tema.YaziCiz(g, metin, f, renk, new RectangleF(r.X + sx[i], r.Y, sx[i + 1] - sx[i] - Tema.S(8), r.Height));
    }

    /// <summary>Denetçi panelinin içeriği (AnaForm seçime göre kurar).</summary>
    class DenetciIcerik
    {
        public string Imza = "";            // değişmedikçe düğmeler yeniden kurulmaz
        public Pc Tek;                       // tek bilgisayar seçiliyse
        public bool OnizlemeAlani;           // ekran önizlemesi kutusu gösterilsin
        public string Baslik = "", Aciklama = "";
        public Color? Nokta;
        public List<(string anahtar, string deger, Color? renk)> Bilgiler = new List<(string, string, Color?)>();
        public List<Pc> Liste = new List<Pc>();  // çoklu seçimde adlar
        public (string metin, string ikon, Action tik)? Birincil, Ikincil;
        public List<(string metin, string ikon, Action tik, string ipucu, bool tehlike, bool tut)> Islemler = new List<(string, string, Action, string, bool, bool)>();
        public Action<string> TutUyarisi;
    }

    /// <summary>
    /// Sağdaki denetçi paneli (B00): önizleme, ad ve durum noktası, anahtar-değer bilgileri, iki düğme,
    /// "İşlemler" etiketi ve gri kutuda işlem satırları. Genişlik Olcu.Denetci, solunda ince çizgi.
    /// </summary>
    class Denetci : Panel
    {
        DenetciIcerik ic = new DenetciIcerik();
        Buton b1, b2;
        KutuListesi islemler;
        int bilgiAlt;

        public Denetci()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Renk.Zemin; Width = Tema.S(Olcu.Denetci); Padding = Tema.Pd(16, 12, 16, 12);
        }

        int Gen => Width - Padding.Horizontal;

        public void Kur(DenetciIcerik yeni)
        {
            bool yeniden = yeni.Imza != ic.Imza || b1 == null && yeni.Birincil != null;
            ic = yeni;
            if (yeniden)
            {
                SuspendLayout();
                foreach (Control c in Controls.Cast<Control>().ToList()) { Controls.Remove(c); c.Dispose(); }
                b1 = b2 = null; islemler = null;
                if (ic.Birincil is var x1 && x1 != null) { b1 = new Buton(x1.Value.metin, x1.Value.ikon, ButonTuru.Birincil); var t = x1.Value.tik; b1.Click += (s, e) => t(); Controls.Add(b1); }
                if (ic.Ikincil is var x2 && x2 != null) { b2 = new Buton(x2.Value.metin, x2.Value.ikon, ButonTuru.Ikincil); var t = x2.Value.tik; b2.Click += (s, e) => t(); Controls.Add(b2); }
                if (ic.Islemler.Count > 0)
                {
                    islemler = new KutuListesi { SatirYuksekligi = 30 };
                    foreach (var o in ic.Islemler) islemler.Ekle(o.metin, o.ikon, o.tik, o.ipucu, o.tehlike, o.tut);
                    if (ic.TutUyarisi != null) islemler.KisaBasildi += ic.TutUyarisi;
                    Controls.Add(islemler);
                }
                ResumeLayout();
            }
            Diz(); Invalidate();
        }

        float OnizlemeY => Padding.Top;
        float OnizlemeH => Math.Min(Tema.S(128), Math.Max(Tema.S(56), Height - Tema.S(476)));

        void Diz()
        {
            using (var g = CreateGraphics()) bilgiAlt = (int)Math.Ceiling(Yukseklik(g));
            int y = bilgiAlt + Tema.S(12);
            int bw = (Gen - Tema.S(8)) / 2;
            if (b1 != null && b2 != null) { b1.SetBounds(Padding.Left, y, bw, Tema.S(Olcu.Buton)); b2.SetBounds(Padding.Left + bw + Tema.S(8), y, Gen - bw - Tema.S(8), Tema.S(Olcu.Buton)); }
            else if (b1 != null) b1.SetBounds(Padding.Left, y, Gen, Tema.S(Olcu.Buton));
            else if (b2 != null) b2.SetBounds(Padding.Left, y, Gen, Tema.S(Olcu.Buton));
            if (b1 != null || b2 != null) y += Tema.S(Olcu.Buton) + Tema.S(12);
            if (islemler != null) islemler.SetBounds(Padding.Left, y + Tema.S(22), Gen, islemler.Height);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); if (b1 != null || islemler != null) Diz(); }

        /// <summary>Çizilen bölümün (önizleme, başlık, bilgiler) alt kenarı.</summary>
        float Yukseklik(Graphics g)
        {
            float y = Padding.Top;
            if (ic.OnizlemeAlani) y += OnizlemeH + Tema.S(12);
            y += Tema.S(24);                                 // başlık
            if (ic.Aciklama != "") y += Tema.S(4) + Olc(g, ic.Aciklama);
            if (ic.Bilgiler.Count > 0) y += Tema.S(10) + ic.Bilgiler.Count * Tema.S(22);
            if (ic.Liste.Count > 0) y += Tema.S(8) + Math.Min(8, ic.Liste.Count) * Tema.S(24);
            return y;
        }

        float Olc(Graphics g, string s) =>
            TextRenderer.MeasureText(g, s, Tema.Yazi(Tema.Pt.Ikincil), new Size(Gen, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            g.Clear(BackColor);
            using (var pen = new Pen(Renk.Cizgi)) g.DrawLine(pen, 0, 0, 0, Height);
            float x = Padding.Left, y = Padding.Top;
            var p = ic.Tek;
            if (ic.OnizlemeAlani)
            {
                var pr = new RectangleF(x, y, Gen, OnizlemeH);
                using (var yol = Tema.Yuvarlak(pr, Tema.S(8)))
                {
                    var eski = g.Clip; g.SetClip(yol, System.Drawing.Drawing2D.CombineMode.Intersect);
                    using (var b = new SolidBrush(Renk.Alan)) g.FillRectangle(b, pr);
                    if (p != null && p.Acik && p.Onizleme != null)
                    {
                        var img = p.Onizleme;
                        float oran = Math.Max(pr.Width / img.Width, pr.Height / img.Height);
                        g.DrawImage(img, pr.X + (pr.Width - img.Width * oran) / 2, pr.Y + (pr.Height - img.Height * oran) / 2, img.Width * oran, img.Height * oran);
                    }
                    else
                    {
                        string m = p == null ? "" : p.Acik ? (p.OnizlemeHata != "" ? p.OnizlemeHata : "Görüntü bekleniyor…") : PcBilgi.KapaliYazi(p) == "Kapalı" ? "Kapalı" : "Kapalı · son görülme " + PcBilgi.KapaliYazi(p);
                        Tema.Ikon(g, p != null && p.Acik ? Ik.Kamera : Ik.Guc, new RectangleF(pr.X, pr.Y + pr.Height / 2 - Tema.S(24), pr.Width, Tema.S(22)), 20, Renk.Yazi3);
                        Tema.YaziCiz(g, m, Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi3, new RectangleF(pr.X + Tema.S(10), pr.Y + pr.Height / 2 + Tema.S(4), pr.Width - Tema.S(20), Tema.S(18)), StringAlignment.Center);
                    }
                    g.Clip = eski;
                }
                y += OnizlemeH + Tema.S(12);
            }
            var fb = Tema.YaziKalin(Tema.Pt.Baslik);
            float bw = Math.Min(Tema.Olc(g, ic.Baslik, fb), Gen - Tema.S(20));
            Tema.YaziCiz(g, ic.Baslik, fb, Renk.Yazi, new RectangleF(x, y, bw + Tema.S(2), Tema.S(24)));
            if (ic.Nokta != null) Tema.Nokta(g, x + bw + Tema.S(12), y + Tema.S(12), ic.Nokta.Value, 8);
            y += Tema.S(24);
            if (ic.Aciklama != "")
            {
                float h = Olc(g, ic.Aciklama);
                Tema.YaziCiz(g, ic.Aciklama, Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(x, y + Tema.S(4), Gen, h + Tema.S(4)), StringAlignment.Near, StringAlignment.Near, false);
                y += Tema.S(4) + h;
            }
            if (ic.Bilgiler.Count > 0)
            {
                y += Tema.S(10);
                var f = Tema.Yazi(Tema.Pt.Govde);
                float aw = ic.Bilgiler.Max(b => Tema.Olc(g, b.anahtar, f)) + Tema.S(14);
                foreach (var b in ic.Bilgiler)
                {
                    Tema.YaziCiz(g, b.anahtar, f, Renk.Yazi2, new RectangleF(x, y, aw, Tema.S(22)));
                    Tema.YaziCiz(g, b.deger, f, b.renk ?? Renk.Yazi, new RectangleF(x + aw, y, Gen - aw, Tema.S(22)));
                    y += Tema.S(22);
                }
            }
            if (ic.Liste.Count > 0)
            {
                y += Tema.S(8);
                var f = Tema.Yazi(Tema.Pt.Govde);
                foreach (var q in ic.Liste.Take(8))
                {
                    bool son = ic.Liste.Count > 8 && q == ic.Liste[7];
                    if (son) { Tema.YaziCiz(g, "ve " + (ic.Liste.Count - 7) + " bilgisayar daha", f, Renk.Yazi2, new RectangleF(x, y, Gen, Tema.S(24))); y += Tema.S(24); break; }
                    Tema.Ikon(g, q.Ikon, new RectangleF(x, y, Tema.S(16), Tema.S(24)), 16, Renk.Yazi2);
                    Tema.Nokta(g, x + Tema.S(28), y + Tema.S(12), PcBilgi.Nokta(q));
                    Tema.YaziCiz(g, q.Baslik, f, Renk.Yazi, new RectangleF(x + Tema.S(38), y, Gen - Tema.S(38), Tema.S(24)));
                    y += Tema.S(24);
                }
            }
            if (islemler != null) Tema.YaziCiz(g, "İşlemler", Tema.YaziKalin(Tema.Pt.Etiket), Renk.Yazi3, new RectangleF(x, islemler.Top - Tema.S(22), Gen, Tema.S(18)));
        }
    }
}
