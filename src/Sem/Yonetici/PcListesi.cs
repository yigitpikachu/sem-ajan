using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Sem.Arayuz;

namespace Sem.Yonetici
{
    /// <summary>
    /// Bilgisayarlar listesi: sabit sütun başlığı (Ad, Durum, Kapanış, Açık kalma, geniş pencerede IP), grup başlıkları, 34 px satırlar.
    /// Seçili satır açık mavi zeminli ve solda çubukludur. Tık: yalnız bu; Ctrl: ekle/çıkar; Shift: aralık; çift tık ya da Enter: düzenle; sağ tık: menü.
    /// Klavye: oklar, Home/End, PageUp/PageDown (Shift ile aralık), boşluk ekle/çıkar, Ctrl+A tümü, menü tuşu.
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

        /// <summary>Klavyeden: menü tuşu (Shift+F10) ve Ctrl+A.</summary>
        public event Action<Pc> MenuIstendi;
        public event Action TumuIstendi;
        Pc odakPc; // klavyenin üstünde durduğu satır
        bool OdakGorunur => Focused && ShowFocusCues;

        int Ust => Tema.S(6) + Tema.S(30);  // sütun başlığı altı
        int Sol => Tema.S(16);
        int Sag => Tema.S(16);
        int SatirH => Tema.S(Olcu.ListeSatiri);

        public PcListesi()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Renk.Zemin; AutoScroll = true; DoubleBuffered = true; TabStop = true;
            AccessibleName = "Bilgisayarlar"; AccessibleRole = AccessibleRole.List;
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnChangeUICues(UICuesEventArgs e) { base.OnChangeUICues(e); Invalidate(); }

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
                if (gruplu) { ogeler.Add((new RectangleF(Sol, y, 0, Tema.S(32)), null, gr, -1)); y += Tema.S(32); }
                int i = 0;
                foreach (var p in gr.Uyeler) { ogeler.Add((new RectangleF(Sol, y, 0, SatirH), p, gr, i++)); y += SatirH; }
                if (!gruplu) y += 0;
            }
            AutoScrollMinSize = new Size(0, (int)y + Tema.S(16));
        }

        List<Pc> dosyaHedefi;
        /// <summary>Üzerine dosya sürüklenen, bırakılınca dosyayı alacak bilgisayarlar.</summary>
        public List<Pc> DosyaHedefi
        {
            get => dosyaHedefi;
            set { if (dosyaHedefi == value || dosyaHedefi != null && value != null && dosyaHedefi.SequenceEqual(value)) return; dosyaHedefi = value; Invalidate(); }
        }

        /// <summary>Ekran noktasındaki bilgisayar satırı; satır yoksa null.</summary>
        public Pc PcNoktada(Point ekran) => Bul(PointToClient(ekran)).pc;

        /// <summary>Bilgisayar satırının ortası (ekran noktası); davranış denetimi kullanır.</summary>
        internal Point SatirYeri(Pc p) { var o = ogeler.First(x => x.pc == p); return PointToScreen(new Point(Genislik / 2, (int)(o.alan.Y + o.alan.Height / 2) + AutoScrollPosition.Y)); }

        /// <summary>Satırın hemen altındaki ekran noktası (klavyeyle açılan menünün yeri).</summary>
        public Point SatirAlti(Pc p) { var o = ogeler.FirstOrDefault(x => x.pc == p); return PointToScreen(new Point(Sol + Tema.S(28), (int)o.alan.Bottom + AutoScrollPosition.Y)); }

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
            if (o.pc != null) odakPc = o.pc;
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

        protected override bool IsInputKey(Keys k)
        {
            switch (k & Keys.KeyCode) { case Keys.Up: case Keys.Down: case Keys.Home: case Keys.End: case Keys.PageUp: case Keys.PageDown: case Keys.Enter: return true; }
            return base.IsInputKey(k);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            var l = Sirali; if (l.Count == 0) { base.OnKeyDown(e); return; }
            int i = l.IndexOf(odakPc); if (i < 0) i = l.FindLastIndex(p => SeciliMi(p));
            int sayfa = Math.Max(1, (ClientSize.Height - Ust) / SatirH - 1), yeni = -1;
            switch (e.KeyCode)
            {
                case Keys.Down: yeni = Math.Min(l.Count - 1, i + 1); break;
                case Keys.Up: yeni = Math.Max(0, i - 1); break;
                case Keys.PageDown: yeni = Math.Min(l.Count - 1, Math.Max(0, i) + sayfa); break;
                case Keys.PageUp: yeni = Math.Max(0, i - sayfa); break;
                case Keys.Home: yeni = 0; break;
                case Keys.End: yeni = l.Count - 1; break;
                case Keys.Space: if (i >= 0) Tiklandi?.Invoke(l[i], Keys.Control); e.Handled = true; break;
                case Keys.Enter: if (i >= 0) CiftTiklandi?.Invoke(l[i]); e.Handled = true; break;
                case Keys.A: if (e.Control) { TumuIstendi?.Invoke(); e.Handled = true; } break;
                case Keys.Apps: case Keys.F10:
                    if (i >= 0 && (e.KeyCode == Keys.Apps || e.Shift)) { Gorunur(l[i]); MenuIstendi?.Invoke(l[i]); e.Handled = true; }
                    break;
            }
            if (yeni >= 0)
            {
                odakPc = l[yeni];
                if (e.Control) Invalidate(); // Ctrl+ok: seçimi bozmadan gez, boşlukla ekle
                else Tiklandi?.Invoke(l[yeni], e.Shift ? Keys.Shift : Keys.None);
                Gorunur(l[yeni]); e.Handled = true;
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

        static readonly string[] SutunAdi = { "Ad", "Durum", "Kapanış", "Açık kalma", "IP adresi" };
        /// <summary>Sütunlar: durum noktası 26, ardından Ad / Durum / Kapanış / Açık kalma / IP. Yer daraldıkça sağdakiler düşer; hepsi ayrıntı panelinde de vardır.</summary>
        float[] Sutunlar(float w)
        {
            float bosluk = Tema.S(8), ikon = Tema.S(18);
            var oran = new[] { 2.3f, 1.25f, .75f, 1.1f, 1.05f };
            if (w < Tema.S(700)) oran[4] = 0;
            if (w < Tema.S(440)) oran[2] = 0;
            if (w < Tema.S(340)) oran[3] = 0;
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
            var fM = Tema.Yazi(Tema.Pt.Govde); var fK = Tema.YaziKalin(Tema.Pt.Govde);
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
                    if (hedef) Tema.Doldur(g, new RectangleF(r.X, r.Y + Tema.S(4), r.Width, r.Height - Tema.S(6)), Tema.S(Olcu.Yaricap), Renk.VurguZemin, Renk.Vurgu);
                    var fg = Tema.YaziKalin(Tema.Pt.Ikincil);
                    var yr = new RectangleF(r.X + Tema.S(8), r.Y + Tema.S(9), r.Width - Tema.S(8), Tema.S(20));
                    float gw = Tema.Olc(g, o.grup.Ad, fg);
                    Tema.YaziCiz(g, o.grup.Ad, fg, grupUzerinde == o.grup ? Renk.Yazi : Renk.Yazi2, yr);
                    Tema.YaziCiz(g, hedef ? "Buraya bırakın" : o.grup.Bilgi, Tema.Yazi(Tema.Pt.Ikincil), hedef ? Renk.MaviKoyu : Renk.Yazi3, new RectangleF(yr.X + gw + Tema.S(8), yr.Y, r.Width - gw - Tema.S(8), yr.Height));
                    continue;
                }
                var p = o.pc;
                bool sec = SeciliMi(p);
                if (sec) Tema.SeciliSatir(g, r);
                else if (p == uzerinde) Tema.Doldur(g, r, Tema.S(4), Renk.Hover);
                if (OdakGorunur && (p == odakPc || odakPc == null && sec)) Tema.OdakCiz(g, r, Tema.S(4));
                if (dosyaHedefi != null && dosyaHedefi.Contains(p))
                    Tema.Doldur(g, new RectangleF(r.X + .5f, r.Y + .5f, r.Width - 1, r.Height - 1), Tema.S(4), Renk.VurguZemin, Renk.Vurgu);
                var ikinci = Renk.Yazi2; var fAd = sec ? fK : fM;
                // Ad: durum noktası + ad (+ "bu bilgisayar")
                float ax = r.X + sx[0];
                PcBilgi.NoktaCiz(g, r.X + Tema.S(14), r.Y + r.Height / 2f, p);
                float adW = sx[1] - sx[0] - Tema.S(8);
                float olc = Math.Min(adW, Tema.Olc(g, p.Baslik, fAd));
                Tema.YaziCiz(g, p.Baslik, fAd, p.Acik || sec ? Renk.Yazi : Renk.Yazi2, new RectangleF(ax, r.Y, adW, r.Height));
                if (PcBilgi.BuBilgisayar(p) && olc + Tema.S(90) < adW)
                    Tema.YaziCiz(g, "bu bilgisayar", Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi3, new RectangleF(ax + Tema.S(8) + olc, r.Y, adW - olc, r.Height));
                var (dm, dr) = PcBilgi.Durum(p);
                if (p.Acik) Hucre(g, dm, dr == Renk.Turuncu ? fK : fM, dr, r, sx, 1);
                else
                {
                    // Kapalıysa kapanış ve süre yoktur: son görülme zamanı durumun yanında, boş sütunlara doğru yazılır
                    var sg = PcBilgi.SifreHata(p) || PcBilgi.IlkTarama ? "" : PcBilgi.SonGorulme(p);
                    Tema.YaziCiz(g, sg == "" ? dm : dm + ", " + sg, PcBilgi.SifreHata(p) ? fK : fM, dr, new RectangleF(r.X + sx[1], r.Y, sx[4] - sx[1] - Tema.S(8), r.Height));
                }
                if (p.Acik && sx[3] > sx[2]) Hucre(g, PcBilgi.Kapanis(p), fM, ikinci, r, sx, 2);
                if (p.Acik && sx[4] > sx[3]) Hucre(g, PcBilgi.AcikSure(p, false), fM, ikinci, r, sx, 3);
                if (sx[5] > sx[4]) Hucre(g, p.Ip, fM, ikinci, r, sx, 4);
            }
            g.Restore(durum);
            // Sabit sütun başlığı
            var hb = new RectangleF(Sol, Tema.S(6), w, Tema.S(30));
            using (var b = new SolidBrush(BackColor)) g.FillRectangle(b, 0, 0, Genislik, Ust);
            var fh = Tema.Yazi(Tema.Pt.Ikincil);
            for (int i = 0; i < 5; i++) if (sx[i + 1] > sx[i]) Tema.YaziCiz(g, SutunAdi[i], fh, Renk.Yazi2, new RectangleF(hb.X + sx[i], hb.Y, sx[i + 1] - sx[i] - Tema.S(8), hb.Height));
            Tema.Ayrac(g, hb.X, hb.Right, hb.Bottom - 1);
        }

        static void Hucre(Graphics g, string metin, Font f, Color renk, RectangleF r, float[] sx, int i) =>
            Tema.YaziCiz(g, metin, f, renk, new RectangleF(r.X + sx[i], r.Y, sx[i + 1] - sx[i] - Tema.S(8), r.Height));
    }

    /// <summary>Ayrıntı panelindeki renkli kutu: başlık, açıklama, süren işte ilerleme çubuğu.</summary>
    class DenetciNotu { public string Baslik = "", Metin = "", Ikon = ""; public Color Renk = Sem.Arayuz.Renk.TuruncuKoyu, Zemin = Sem.Arayuz.Renk.TuruncuZemin; public int Ilerleme = -1; }

    /// <summary>Denetçi panelinin içeriği (AnaForm seçime göre kurar).</summary>
    class DenetciIcerik
    {
        public string Imza = "";            // değişmedikçe düğmeler yeniden kurulmaz
        public Pc Tek;                       // tek bilgisayar seçiliyse
        public bool OnizlemeAlani;           // ekran önizlemesi kutusu gösterilsin
        public string Baslik = "", Aciklama = "";
        public string Durum = ""; public Color DurumRenk = Renk.Yazi2;  // adın altındaki durum satırı
        public DenetciNotu Not;                  // renkli kutu: bulgu, uyarı, süren iş
        public List<(string anahtar, string deger, Color? renk)> Bilgiler = new List<(string, string, Color?)>();
        public List<Pc> Liste = new List<Pc>();  // çoklu seçimde adlar
        public (string metin, string ikon, Action tik)? Birincil, Ikincil, Ucuncul;
        public List<(string metin, string ikon, Action tik, string ipucu, bool tehlike, bool tut)> Islemler = new List<(string, string, Action, string, bool, bool)>();
        public Action<string> TutUyarisi;
    }

    /// <summary>
    /// Sağdaki ayrıntı paneli: ad ve durum, ekran önizlemesi, tam genişlikte ana düğme, altında iki ikincil düğme,
    /// anahtar-değer bilgileri ve işlem satırları. Yer daralınca önizleme küçülür, sonra kalkar; düğme ve işlemler hep görünür.
    /// </summary>
    class Denetci : Panel
    {
        DenetciIcerik ic = new DenetciIcerik();
        Buton b1, b2, b3;
        KutuListesi islemler;

        public Denetci()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Renk.Zemin; Width = Tema.S(Olcu.Denetci); Padding = Tema.Pd(18, 14, 18, 12);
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
                b1 = b2 = b3 = null; islemler = null;
                if (ic.Birincil is var x1 && x1 != null) { b1 = new Buton(x1.Value.metin, x1.Value.ikon, ButonTuru.Birincil); var t = x1.Value.tik; b1.Click += (s, e) => t(); Controls.Add(b1); }
                if (ic.Ikincil is var x2 && x2 != null) { b2 = new Buton(x2.Value.metin, x2.Value.ikon, ButonTuru.Ikincil); var t = x2.Value.tik; b2.Click += (s, e) => t(); Controls.Add(b2); }
                if (ic.Ucuncul is var x3 && x3 != null) { b3 = new Buton(x3.Value.metin, x3.Value.ikon, ButonTuru.Ikincil); var t = x3.Value.tik; b3.Click += (s, e) => t(); Controls.Add(b3); }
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

        // Yükseklikler: ad 24, durum 20, önizleme (yer varsa 56-140), düğmeler, bilgiler, çizgi, işlemler
        int BasH => Tema.S(24) + (ic.Durum != "" ? Tema.S(20) : 0);
        int bilgiSayi; // sığmayan sondaki bilgiler yazılmaz; düğme ve işlemler önceliklidir
        int BilgiH => bilgiSayi * Tema.S(25);
        int ListeH => Math.Min(8, ic.Liste.Count) * Tema.S(24);
        int DugmeH => (b1 != null ? Tema.S(34) : 0) + (b2 != null || b3 != null ? Tema.S(8) + Tema.S(Olcu.Buton) : 0);
        int onizlemeH, aciklamaH, notH, notMetinH, listeY, bilgiY, cizgiY;

        void Diz()
        {
            using (var g = CreateGraphics()) aciklamaH = ic.Aciklama == "" ? 0 : (int)Math.Ceiling(Olc(g, ic.Aciklama)) + Tema.S(4);
            notH = notMetinH = 0;
            if (ic.Not != null)
            {
                using (var g = CreateGraphics()) notMetinH = ic.Not.Metin == "" ? 0 : Math.Min(Tema.S(102), Tema.OlcYukseklik(g, ic.Not.Metin, Tema.Yazi(Tema.Pt.Ikincil), Gen - Tema.S(24)) + Tema.S(4));
                notH = Tema.S(10 + 20 + 10) + notMetinH + (ic.Not.Ilerleme >= 0 ? Tema.S(10) : 0) + Tema.S(12);
            }
            int ara = Tema.S(12);
            bilgiSayi = 0;
            int kalan = Height - (Padding.Vertical + BasH + aciklamaH + ara + notH + DugmeH + (ListeH > 0 ? ListeH + ara : 0) + (islemler != null ? islemler.Height + Tema.S(17) : 0)) - ara;
            bilgiSayi = Math.Max(0, Math.Min(ic.Bilgiler.Count, kalan / Tema.S(25)));
            int diger = Padding.Vertical + BasH + aciklamaH + ara + notH + DugmeH + (ListeH > 0 ? ListeH + ara : 0) + (BilgiH > 0 ? BilgiH + ara : 0) + (islemler != null ? islemler.Height + Tema.S(17) : 0);
            onizlemeH = 0;
            if (ic.OnizlemeAlani) { int bos = Height - diger - ara; onizlemeH = bos < Tema.S(56) ? 0 : Math.Min(bos, Math.Min(Tema.S(146), Gen * 9 / 16)); }
            int y = Padding.Top + BasH + aciklamaH + ara + notH;
            if (onizlemeH > 0) y += onizlemeH + ara;
            listeY = y; if (ListeH > 0) y += ListeH + ara;
            if (b1 != null) { b1.SetBounds(Padding.Left, y, Gen, Tema.S(34)); y += Tema.S(34); }
            if (b2 != null || b3 != null)
            {
                y += Tema.S(8); int bw = b2 != null && b3 != null ? (Gen - Tema.S(8)) / 2 : Gen;
                // Yazısı uzun olan düğme kendi genişliğini korur, diğeri kalanı alır; ikisi de panelin kenarlarına oturur
                if (b3 != null) { b3.Width = bw; b3.SetBounds(Padding.Left + Gen - b3.Width, y, b3.Width, Tema.S(Olcu.Buton)); if (b2 != null) bw = Gen - Tema.S(8) - b3.Width; }
                b2?.SetBounds(Padding.Left, y, bw, Tema.S(Olcu.Buton));
                if (b2 != null && b3 != null && b2.Right + Tema.S(4) > b3.Left) b3.SetBounds(b2.Right + Tema.S(4), y, Padding.Left + Gen - b2.Right - Tema.S(4), Tema.S(Olcu.Buton));
                y += Tema.S(Olcu.Buton);
            }
            if (DugmeH > 0) y += ara;
            bilgiY = y; if (BilgiH > 0) y += BilgiH + ara;
            cizgiY = y - Tema.S(4);
            islemler?.SetBounds(Padding.Left - Tema.S(6), y + Tema.S(5), Gen + Tema.S(12), islemler.Height);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); if (b1 != null || islemler != null) Diz(); }

        float Olc(Graphics g, string s) =>
            Tema.OlcYukseklik(g, s, Tema.Yazi(Tema.Pt.Ikincil), Gen);

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            g.Clear(BackColor);
            using (var pen = new Pen(Renk.Cizgi)) g.DrawLine(pen, 0, 0, 0, Height);
            float x = Padding.Left, y = Padding.Top;
            var p = ic.Tek;
            // Ad (simge verilmişse yanında) ve durum satırı
            float ix = x;
            if (p != null && p.Simge != "") { Tema.Ikon(g, p.Ikon, new RectangleF(x, y, Tema.S(18), Tema.S(24)), 18, Renk.Yazi2); ix += Tema.S(26); }
            Tema.YaziCiz(g, ic.Baslik, Tema.YaziKalin(Tema.Pt.Baslik), Renk.Yazi, new RectangleF(ix, y, x + Gen - ix, Tema.S(24)));
            y += Tema.S(24);
            if (ic.Durum != "") { Tema.YaziCiz(g, ic.Durum, Tema.Yazi(Tema.Pt.Govde), ic.DurumRenk, new RectangleF(x, y, Gen, Tema.S(20))); y += Tema.S(20); }
            if (ic.Aciklama != "") Tema.YaziCiz(g, ic.Aciklama, Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(x, y + Tema.S(4), Gen, aciklamaH + Tema.S(4)), StringAlignment.Near, StringAlignment.Near, false);
            y += aciklamaH + Tema.S(12);
            if (ic.Not != null)
            {
                var n = ic.Not; var nr = new RectangleF(x, y, Gen, notH - Tema.S(12));
                Tema.Doldur(g, nr, Tema.S(Olcu.Yaricap), n.Zemin);
                float nx = nr.X + Tema.S(12), ny = nr.Y + Tema.S(10);
                if (n.Ikon != "") Tema.Ikon(g, n.Ikon, new RectangleF(nx, ny, Tema.S(16), Tema.S(20)), 16, n.Renk);
                float bx = nx + (n.Ikon != "" ? Tema.S(24) : 0);
                Tema.YaziCiz(g, n.Baslik, Tema.YaziKalin(Tema.Pt.Govde), n.Renk, new RectangleF(bx, ny, nr.Right - Tema.S(10) - bx, Tema.S(20)));
                if (notMetinH > 0) Tema.YaziCiz(g, n.Metin, Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi, new RectangleF(nx, ny + Tema.S(24), Gen - Tema.S(24), notMetinH), StringAlignment.Near, StringAlignment.Near, false);
                if (n.Ilerleme >= 0)
                {
                    var cr = new RectangleF(nx, nr.Bottom - Tema.S(14), Gen - Tema.S(24), Tema.S(4));
                    Tema.Doldur(g, cr, Tema.S(2), Renk.Basili);
                    if (n.Ilerleme > 0) Tema.Doldur(g, new RectangleF(cr.X, cr.Y, Math.Max(cr.Height, cr.Width * Math.Min(100, n.Ilerleme) / 100f), cr.Height), Tema.S(2), Renk.Mavi);
                }
                y += notH;
            }
            if (onizlemeH > 0)
            {
                var pr = new RectangleF(x, y, Gen, onizlemeH);
                using (var yol = Tema.Yuvarlak(pr, Tema.S(4)))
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
                        string m = p == null ? "" : p.Acik ? (p.OnizlemeHata != "" ? p.OnizlemeHata : "Görüntü bekleniyor…") : PcBilgi.IlkTarama ? "Kontrol ediliyor…" : "Kapalıyken görüntü yok";
                        Tema.Ikon(g, p != null && p.Acik ? Ik.Kamera : Ik.Guc, new RectangleF(pr.X, pr.Y + pr.Height / 2 - Tema.S(24), pr.Width, Tema.S(22)), 20, Renk.Yazi3);
                        Tema.YaziCiz(g, m, Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(pr.X + Tema.S(10), pr.Y + pr.Height / 2 + Tema.S(4), pr.Width - Tema.S(20), Tema.S(18)), StringAlignment.Center);
                    }
                    g.Clip = eski;
                }
            }
            var f = Tema.Yazi(Tema.Pt.Govde);
            y = listeY;
            foreach (var q in ic.Liste.Take(8))
            {
                bool son = ic.Liste.Count > 8 && q == ic.Liste[7];
                if (son) { Tema.YaziCiz(g, "ve " + (ic.Liste.Count - 7) + " bilgisayar daha", f, Renk.Yazi2, new RectangleF(x, y, Gen, Tema.S(24))); break; }
                PcBilgi.NoktaCiz(g, x + Tema.S(4), y + Tema.S(12), q);
                Tema.YaziCiz(g, q.Baslik, f, Renk.Yazi, new RectangleF(x + Tema.S(16), y, Gen - Tema.S(16), Tema.S(24)));
                y += Tema.S(24);
            }
            y = bilgiY;
            float aw = ic.Bilgiler.Count == 0 ? 0 : Math.Max(Tema.S(86), ic.Bilgiler.Max(b => Tema.Olc(g, b.anahtar, f)) + Tema.S(14));
            foreach (var b in ic.Bilgiler.Take(bilgiSayi))
            {
                Tema.YaziCiz(g, b.anahtar, f, Renk.Yazi2, new RectangleF(x, y, aw, Tema.S(25)));
                Tema.YaziCiz(g, b.deger, f, b.renk ?? Renk.Yazi, new RectangleF(x + aw, y, Gen - aw, Tema.S(25)));
                y += Tema.S(25);
            }
            if (islemler != null) Tema.Ayrac(g, x, x + Gen, cizgiY);
        }
    }
}
