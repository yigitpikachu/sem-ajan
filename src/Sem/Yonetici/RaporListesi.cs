// Raporlar listesi: sütunlar, başlık, satırlar, üstteki süzgeç sekmeleri ve alttaki durum satırı.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Sem.Arayuz;
using Timer = System.Windows.Forms.Timer;

namespace Sem.Yonetici
{
    /// <summary>Listenin sütun düzeni: raporlar, raporu eksik öğrenciler, veli bilgisi eksik öğrenciler.</summary>
    enum RaporDuzeni { Rapor, Eksik, Veli }

    /// <summary>Sütun yerleri (başlık ve satırlar aynı hesabı kullanır). Kod sıralamada kullanılır, düzen değişse de aynı kalır.</summary>
    static class RaporSutun
    {
        public const int Ad = 0, Tur = 1, Bitis = 2, No = 3, Durum = 4, Eksik = 5, Egitim = 6, Benzer = 7, Veli = 8;

        static readonly (int kod, string ad, float oran)[] rapor = { (Ad, "Öğrenci", .335f), (Tur, "Tür", .13f), (Bitis, "Bitiş", .155f), (Durum, "Durum", .24f), (No, "Rapor no", .14f) };
        static readonly (int kod, string ad, float oran)[] eksik = { (Ad, "Öğrenci", .30f), (Eksik, "Eksik olan", .25f), (Egitim, "Eğitim", .19f), (Benzer, "Arşivdeki benzeri", .26f) };
        static readonly (int kod, string ad, float oran)[] veli = { (Ad, "Öğrenci", .36f), (Veli, "Eksik olan", .34f), (Tur, "Tür", .14f), (No, "Rapor no", .16f) };

        public static (int kod, string ad, float oran)[] Sec(RaporDuzeni d) => d == RaporDuzeni.Eksik ? eksik : d == RaporDuzeni.Veli ? veli : rapor;

        public static List<(int kod, string ad, RectangleF alan)> Bul(RaporDuzeni d, int genislik)
        {
            float x = Tema.S(12), w = genislik - Tema.S(24);
            var r = new List<(int, string, RectangleF)>();
            foreach (var (kod, ad, oran) in Sec(d)) { r.Add((kod, ad, new RectangleF(x, 0, w * oran - Tema.S(8), 0))); x += w * oran; }
            return r;
        }
    }

    /// <summary>Sütun başlıkları: tıklayınca ya da ok tuşları + Enter ile sıralar. Sıralanan sütun vurgu renginde, yanında yön oku.</summary>
    class TabloBaslik : OdakliDenetim
    {
        /// <summary>Sıralanan sütunun kodu (-1: görünümün kendi sırası) ve yön.</summary>
        public int SiraSutun = -1; public bool SiraTers;
        /// <summary>Kendi sırasında hangi sütuna göre dizili (oku soluk gösterilir); -1: tarihe göre, ok yok.</summary>
        public int KendiSirasi = -1;
        RaporDuzeni duzen;
        public RaporDuzeni Duzen { get => duzen; set { if (duzen != value) { duzen = value; odak = 0; Invalidate(); } } }
        /// <summary>Başka bir listenin sütunları (genişlikten yerleri verir); boşsa Raporlar'ın düzeni.</summary>
        public Func<int, List<(int kod, string ad, RectangleF alan)>> Sutunlar;
        List<(int kod, string ad, RectangleF alan)> Yerler() => Sutunlar != null ? Sutunlar(Width) : RaporSutun.Bul(duzen, Width);
        /// <summary>Başlığa tıklanınca sütunun kodu.</summary>
        public event Action<int> Tikla;
        int uzerinde = -1, odak;

        public TabloBaslik() : base(AccessibleRole.ColumnHeader) { BackColor = Renk.Zemin; Height = Tema.S(30); AccessibleName = "Sütun başlıkları"; }

        int SutunBul(Point p) => Yerler().FindIndex(s => p.X >= s.alan.X - Tema.S(6) && p.X < s.alan.Right + Tema.S(4));
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = SutunBul(e.Location);
            if (i != uzerinde) { uzerinde = i; Cursor = i >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { uzerinde = -1; Cursor = Cursors.Default; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            int i = SutunBul(e.Location);
            if (e.Button == MouseButtons.Left && i >= 0) { odak = i; Tikla?.Invoke(Yerler()[i].kod); }
            base.OnMouseUp(e);
        }
        protected override bool IsInputKey(Keys k) => k == Keys.Left || k == Keys.Right || base.IsInputKey(k);
        protected override void OnKeyDown(KeyEventArgs e)
        {
            var yer = Yerler(); int n = yer.Count; odak = Math.Min(odak, n - 1);
            if (e.KeyCode == Keys.Left && odak > 0) { odak--; Invalidate(); e.Handled = true; }
            else if (e.KeyCode == Keys.Right && odak < n - 1) { odak++; Invalidate(); e.Handled = true; }
            else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; Tikla?.Invoke(yer[odak].kod); }
            base.OnKeyDown(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            var s = Yerler();
            var f = Tema.Yazi(Tema.Pt.Ikincil);
            for (int i = 0; i < s.Count; i++)
            {
                var (kod, ad, a) = s[i];
                bool aktif = kod == SiraSutun, kendi = SiraSutun < 0 && kod == KendiSirasi;
                var renk = aktif || kendi ? Renk.Vurgu : i == uzerinde ? Renk.Yazi : Renk.Yazi2;
                Tema.YaziCiz(g, ad, f, renk, new RectangleF(a.X, 0, a.Width, Height));
                if (OdakGorunur && i == odak) Tema.OdakCiz(g, new RectangleF(a.X - Tema.S(6), Tema.S(3), a.Width + Tema.S(6), Height - Tema.S(6)), Tema.S(4));
                if (!aktif && !kendi) continue;
                // Küçük ok: yukarı = artan, aşağı = azalan
                float ax = a.X + Math.Min(a.Width - Tema.S(12), Tema.Olc(g, ad, f) + Tema.S(6)), ay = Height / 2f, d = Tema.S(3);
                using (var p = new Pen(renk, Math.Max(1.5f, Tema.S(1.5f))) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round, LineJoin = System.Drawing.Drawing2D.LineJoin.Round })
                {
                    float u = aktif && SiraTers ? -d / 2 : d / 2;
                    g.DrawLines(p, new[] { new PointF(ax, ay + u), new PointF(ax + d, ay - u), new PointF(ax + d * 2, ay + u) });
                }
            }
            Tema.Ayrac(g, 0, Width, Height - 1);
        }
    }

    /// <summary>
    /// Bir satır bir rapor (34 px, tek satır). Seçili satır açık mavi, solunda vurgu çubuğu. Tek tık seçer, çift tık ya da Enter açar,
    /// sağ tık / menü tuşu işlemler. Rapor numarasına tıklanınca numara kopyalanır.
    /// </summary>
    class RaporTablosu : CizimListesi
    {
        public string BosBaslik = "Rapor yok", BosAlt = "";
        /// <summary>Rapor no hücresine tıklanınca: (kayıt, "no").</summary>
        public event Action<RKayit, string> Kopya;
        /// <summary>Öğrencinin adına tıklandı: profili (bütün raporları) açılır.</summary>
        public event Action<RKayit> Ogrenci;
        /// <summary>Zaten profildeyken ad tıklanabilir görünmez.</summary>
        public bool ProfilAcik;
        bool adUstunde; int adSatir = -1, adTik = int.MinValue;
        RaporDuzeni duzen;
        public RaporDuzeni Duzen { get => duzen; set { if (duzen != value) { duzen = value; Invalidate(); } } }
        string kopyalandi = "";              // kısa süre "Kopyalandı" yazan satırın kimliği
        int kopyaSatir = -1; bool noUstunde;
        readonly Timer kopyaZaman = new Timer { Interval = 1400 };
        /// <summary>Son tıklama kopyalama hücresindeydi: çift tıklanınca rapor açılmasın.</summary>
        public bool SonTikKopya;

        public RaporTablosu()
        {
            ItemHeight = Tema.S(Olcu.ListeSatiri); AccessibleName = "Raporlar";
            kopyaZaman.Tick += (s, e) => { kopyaZaman.Stop(); kopyalandi = ""; SatirYenile(kopyaSatir); };
        }
        protected override void Dispose(bool d) { if (d) { kopyaZaman.Dispose(); ipucu.Dispose(); } base.Dispose(d); }
        public RKayit Secili => SelectedIndex >= 0 && SelectedIndex < Items.Count ? (RKayit)Items[SelectedIndex] : null;

        /// <summary>Kaydırma çubuğunun (12 px) solunda biten görünür genişlik; başlık da aynı genişliği kullanır.</summary>
        int Gen => Math.Min(Width, Parent?.Width ?? Width) - Tema.S(12);

        bool NoHucresi(int i, Point p)
        {
            if (i < 0 || i >= Items.Count) return false;
            var k = (RKayit)Items[i];
            if (k.Tur != "RAM" || string.IsNullOrEmpty(k.No)) return false;
            var s = RaporSutun.Bul(duzen, Gen).FirstOrDefault(x => x.kod == RaporSutun.No).alan;
            if (s.Width <= 0) return false;
            float w = TextRenderer.MeasureText(k.No, Tema.Yazi(Tema.Pt.Govde), new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
            return p.X >= s.X - Tema.S(4) && p.X <= s.X + w + Tema.S(24);
        }

        bool AdHucresi(int i, Point p)
        {
            if (ProfilAcik || i < 0 || i >= Items.Count) return false;
            var k = (RKayit)Items[i];
            if (k.ListeSatiri || k.Durum == "kontrol" || k.Ad == "") return false;
            var s = RaporSutun.Bul(duzen, Gen).FirstOrDefault(x => x.kod == RaporSutun.Ad).alan;
            if (s.Width <= 0) return false;
            float w = Math.Min(s.Width, TextRenderer.MeasureText(k.Ad, Tema.Yazi(Tema.Pt.Govde), new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width);
            return p.X >= s.X && p.X <= s.X + w;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = IndexFromPoint(e.Location);
            bool no = NoHucresi(i, e.Location), ad = AdHucresi(i, e.Location);
            if (no != noUstunde) { noUstunde = no; SatirYenile(i); }
            if (ad != adUstunde || ad && i != adSatir) { int once = adSatir; adUstunde = ad; adSatir = i; SatirYenile(once); SatirYenile(i); }
            var imlec = no || ad ? Cursors.Hand : Cursors.Default; if (Cursor != imlec) Cursor = imlec;
            IpucuGoster(SigmayanYazi(i, e.Location));
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { noUstunde = false; if (adUstunde) { adUstunde = false; SatirYenile(adSatir); } IpucuGoster(""); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            int i = IndexFromPoint(e.Location);
            if (e.Button == MouseButtons.Right && i >= 0 && i < Items.Count) SelectedIndex = i;
            // Ada çift tıklamanın ikinci basışı profildeki satıra düşer: rapor açılmasın
            SonTikKopya = e.Clicks > 1 && unchecked(Environment.TickCount - adTik) <= SystemInformation.DoubleClickTime;
            if (e.Button == MouseButtons.Left && NoHucresi(i, e.Location))
            {
                var k = (RKayit)Items[i];
                SonTikKopya = true; kopyalandi = k.Id; kopyaSatir = i; kopyaZaman.Stop(); kopyaZaman.Start(); SatirYenile(i);
                Kopya?.Invoke(k, "no");
            }
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && AdHucresi(i, e.Location))
            {
                SonTikKopya = true; adUstunde = false; adTik = Environment.TickCount; // çift tıklanırsa rapor açılmasın
                Ogrenci?.Invoke((RKayit)Items[i]);
            }
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); SatirYenile(SelectedIndex); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); SatirYenile(SelectedIndex); }

        // Sığmayan yazının tamamı üzerine gelince görünür (Osman 1.9.16)
        readonly ToolTip ipucu = new ToolTip { ShowAlways = true, InitialDelay = 300, AutoPopDelay = 30000 };
        string sonIpucu = "";
        void IpucuGoster(string t) { if (t == sonIpucu) return; sonIpucu = t; ipucu.SetToolTip(this, t); }
        string SigmayanYazi(int i, Point p)
        {
            if (i < 0 || i >= Items.Count) return "";
            var k = (RKayit)Items[i];
            var s = RaporSutun.Bul(duzen, Gen).FirstOrDefault(x => p.X >= x.alan.X && p.X < x.alan.Right);
            if (s.ad == null) return "";
            var (metin, _, kalin) = Hucre(k, s.kod);
            if (metin == "") return "";
            var f = kalin ? Tema.YaziKalin(Tema.Pt.Govde) : Tema.Yazi(Tema.Pt.Govde);
            return TextRenderer.MeasureText(metin, f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width > s.alan.Width ? metin : "";
        }

        protected override void BosCiz(Graphics g) { Tema.Kaliteli(g); Tema.BosCiz(g, new Rectangle(0, 0, Gen, ClientSize.Height), Ik.Belge, BosBaslik, BosAlt); }

        /// <summary>
        /// Raporun durumu tek kısa cümle ve rengi: kontrol nedeni, "23 gün kaldı", "13 gün önce doldu", "Geçerli"… Dikkat isteyenler yarı kalın.
        /// </summary>
        public static (string metin, Color renk, bool dikkat) Durum(RKayit k)
        {
            if (k.Durum == "kontrol") return (k.Neden != "" ? k.Neden : "Bilgiler okunamadı", Renk.TuruncuKoyu, true);
            if (k.YenisiGelmedi) return (-k.GunKaldi + " gün önce doldu", Renk.HataKoyu, true);
            if (k.Durum == "eski") return (!k.Surekli && k.SonGun != null && k.GunKaldi < 0 ? "Süresi doldu, eski" : "Yenisi var, eski", Renk.Yazi3, false);
            if (k.Isaret != "") return (k.Isaret == "Süre bilinmiyor" ? "Süre okunamadı" : k.Isaret, Renk.TuruncuKoyu, true);
            if (k.Surekli) return ("Süresiz", Renk.Yazi2, false);
            if (k.SureBilinmiyor) return ("Süre okunamadı", Renk.TuruncuKoyu, true);
            int gun = k.GunKaldi;
            if (gun < 0) return (-gun + " gün önce doldu", Renk.HataKoyu, true);
            if (gun == 0) return ("Bugün doluyor", Renk.HataKoyu, true);
            if (gun <= 30) return (gun + " gün kaldı", Renk.TuruncuKoyu, true);
            return (gun <= 90 ? gun + " gün kaldı" : "Geçerli", Renk.Yazi2, false);
        }

        /// <summary>Durum sütununa göre sıra: önce ilgilenilecekler, sonra en yakın biten.</summary>
        public static long DurumSirasi(RKayit k) => k.Durum == "kontrol" ? -3000000 : k.YenisiGelmedi ? k.GunKaldi : k.Durum == "eski" ? 3000000L : k.Isaret != "" ? -2000000 : k.SureBilinmiyor ? -1000000 : k.Surekli ? 2000000 : k.GunKaldi;

        public static string BitisTarihi(RKayit k) => k.Surekli ? "Süresiz" : k.SonGun is DateTime b ? b.ToString("dd.MM.yyyy") : "";

        /// <summary>Hücrenin yazısı, rengi ve yarı kalın olup olmadığı.</summary>
        static (string metin, Color renk, bool kalin) Hucre(RKayit k, int kod)
        {
            bool eski = k.Durum == "eski" && !k.YenisiGelmedi;
            switch (kod)
            {
                case RaporSutun.Ad: return (k.Ad != "" ? k.Ad : "Adı okunamadı", eski || k.Ad == "" ? Renk.Yazi2 : Renk.Yazi, false);
                case RaporSutun.Tur: return (k.Tur != "" ? k.Tur : "?", Renk.Yazi2, false);
                case RaporSutun.Bitis: return (BitisTarihi(k), eski ? Renk.Yazi2 : Renk.Yazi, false);
                case RaporSutun.Durum: return Durum(k);
                case RaporSutun.No: return (k.Tur == "RAM" ? k.No ?? "" : "", Renk.Yazi2, false);
                case RaporSutun.Eksik: return ((k.Eksik == "ikisi" ? "RAM ve ÇÖZGER" : k.Eksik) + (k.Neden != "" ? ", süresi doldu" : ""), Renk.TuruncuKoyu, true);
                case RaporSutun.Egitim: return (k.Egitim ?? "", Renk.Yazi2, false);
                case RaporSutun.Benzer: return (k.Benzer != null ? k.Benzer.Ad + ", " + k.Benzer.Tur : "", Renk.Yazi, false);
                case RaporSutun.Veli: return (k.VeliNeden != "" ? char.ToUpper(k.VeliNeden[0], new System.Globalization.CultureInfo("tr-TR")) + k.VeliNeden.Substring(1) : "", Renk.TuruncuKoyu, true);
            }
            return ("", Renk.Yazi, false);
        }

        // Satır önce belleğe çizilip tek seferde basılır: fare gezindikçe "dalgalanmasın" (Osman 1.9.8).
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            if (Tema.Mono) { SatirCiz(e); return; }
            using (var bg = BufferedGraphicsManager.Current.Allocate(e.Graphics, e.Bounds))
            {
                SatirCiz(new DrawItemEventArgs(bg.Graphics, e.Font, e.Bounds, e.Index, e.State, e.ForeColor, e.BackColor));
                bg.Render(e.Graphics);
            }
        }

        void SatirCiz(DrawItemEventArgs e)
        {
            var k = (RKayit)Items[e.Index];
            var g = e.Graphics; Tema.Kaliteli(g);
            var b = e.Bounds;
            using (var z = new SolidBrush(BackColor)) g.FillRectangle(z, b);
            bool sec = (e.State & DrawItemState.Selected) != 0, ust = e.Index == Uzerinde;
            var r = new RectangleF(b.X, b.Y, Gen, b.Height);
            if (sec) Tema.SeciliSatir(g, r);
            else if (ust) Tema.Doldur(g, r, Tema.S(4), Renk.Hover);
            else if (e.Index + 1 != SelectedIndex) Tema.Ayrac(g, r.X + Tema.S(12), r.Right - Tema.S(12), b.Bottom - 1);
            if (sec && Focused && ShowFocusCues) Tema.OdakCiz(g, r, Tema.S(4));
            foreach (var (kod, _, a) in RaporSutun.Bul(duzen, Gen))
            {
                var (metin, renk, kalin) = Hucre(k, kod);
                var h = new RectangleF(b.X + a.X, b.Y, a.Width, b.Height);
                if (kod == RaporSutun.No && kopyalandi == k.Id)
                {
                    Tema.Ikon(g, Ik.Tik, new RectangleF(h.X, h.Y, Tema.S(14), h.Height), 13, Renk.YesilKoyu);
                    Tema.YaziCiz(g, "Kopyalandı", Tema.Yazi(Tema.Pt.Ikincil), Renk.YesilKoyu, new RectangleF(h.X + Tema.S(18), h.Y, h.Width, h.Height));
                    continue;
                }
                if (metin == "") { if (kod != RaporSutun.Egitim) Tema.YaziCiz(g, "—", Tema.Yazi(Tema.Pt.Govde), Renk.Yazi3, h); continue; }
                bool kopyaUst = kod == RaporSutun.No && ust && noUstunde;
                var f = kalin || sec && kod == RaporSutun.Ad ? Tema.YaziKalin(Tema.Pt.Govde) : Tema.Yazi(Tema.Pt.Govde);
                Tema.YaziCiz(g, metin, f, kopyaUst || kod == RaporSutun.Ad && adUstunde && e.Index == adSatir ? Renk.Vurgu : renk, h);
                if (kod == RaporSutun.No && ust)
                {
                    float w = Tema.Olc(g, metin, f);
                    if (h.X + w + Tema.S(22) < r.Right) Tema.Ikon(g, Ik.Kopyala, new RectangleF(h.X + w + Tema.S(6), h.Y, Tema.S(14), h.Height), 13, kopyaUst ? Renk.Vurgu : Renk.Yazi3);
                }
            }
        }
    }

    /// <summary>Süzgeç sekmesi ("Bakılacak 6"): seçili olan açık mavi zeminli ve vurgu renginde. Tab ile gezilir, boşluk ya da Enter seçer.</summary>
    class Hap : OdakliDenetim
    {
        bool secili, uzerinde, basili;
        public bool Secili { get => secili; set { if (secili != value) { secili = value; Invalidate(); } } }
        public string Sayi = "", Ikon = "";
        /// <summary>Sağda aşağı ok: tıklayınca menü açılır.</summary>
        public bool Ok;
        public Color Vurgu = Color.Empty;
        public Hap(string metin) : base(AccessibleRole.PageTab)
        {
            Text = metin; Cursor = Cursors.Hand; Height = Tema.S(Olcu.ButonKucuk + 2); Boyutla();
        }
        // Çizimle aynı yoldan ölçülür: Graphics'siz ölçüm yazıyı ~8 px geniş sayıyor, sekmenin sağı boş kalıyordu
        float Olc(string s, Font f) { using (var g = CreateGraphics()) return Tema.Olc(g, s, f); }
        /// <summary>Genişlik yarı kalın yazıya göredir: seçilince komşular kaymaz.</summary>
        public void Boyutla()
        {
            Width = (int)Math.Ceiling(Olc(Text, Tema.YaziKalin(Tema.Pt.Govde)) + (Sayi != "" ? Olc(Sayi, Tema.Yazi(Tema.Pt.Ikincil)) + Tema.S(6) : 0) + (Ikon != "" ? Tema.S(22) : 0) + (Ok ? Tema.S(18) : 0)) + Tema.S(22);
            AccessibleName = (Text + " " + Sayi).Trim();
        }
        protected override void OnMouseEnter(EventArgs e) { uzerinde = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { uzerinde = basili = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { basili = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { basili = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; OnClick(EventArgs.Empty); }
            base.OnKeyDown(e);
        }
        public void Tikla() => OnClick(EventArgs.Empty);
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            var r = new RectangleF(0, 0, Width, Height);
            if (Secili) Tema.Doldur(g, r, Tema.S(Olcu.Yaricap), Renk.VurguZemin);
            else if (basili) Tema.Doldur(g, r, Tema.S(Olcu.Yaricap), Renk.Basili);
            else if (uzerinde) Tema.Doldur(g, r, Tema.S(Olcu.Yaricap), Renk.Hover);
            if (OdakGorunur) Tema.OdakCiz(g, r, Tema.S(Olcu.Yaricap));
            var renk = Secili ? Renk.Vurgu : Vurgu != Color.Empty ? Renk.Metin(Vurgu) : Renk.Yazi;
            var f = Secili ? Tema.YaziKalin(Tema.Pt.Govde) : Tema.Yazi(Tema.Pt.Govde);
            float x = Tema.S(11);
            if (Ikon != "") { Tema.Ikon(g, Ikon, new RectangleF(x, 0, Tema.S(16), Height), 16, renk); x += Tema.S(22); }
            float w = Olc(Text, f);
            Tema.YaziCiz(g, Text, f, renk, new RectangleF(x, 0, w + Tema.S(4), Height)); x += w + Tema.S(6);
            if (Sayi != "") Tema.YaziCiz(g, Sayi, Tema.Yazi(Tema.Pt.Ikincil), Secili ? Renk.Vurgu : Vurgu != Color.Empty ? renk : Renk.Yazi2, new RectangleF(x, Tema.S(1), Width - x, Height));
            if (Ok) Tema.Ikon(g, Ik.AsagiOk, new RectangleF(Width - Tema.S(24), 0, Tema.S(14), Height), 12, Renk.Yazi2);
        }
    }

    /// <summary>Listenin altındaki satır: solda bağlantı durumu ya da son işlemin sonucu, sağda görünümün kısa özeti.</summary>
    class RaporAlt : Control
    {
        string metin = "", sag = "", tam = "", mesaj = ""; Color nokta = Color.Empty, renk = Renk.Yazi2, mesajRenk;
        /// <summary>Sağda yazının önünde bırakılacak yer ("Geri al" düğmesi).</summary>
        public int SagPay;
        /// <summary>Yanlardan boşluk; pencere içinde 0 (pencerenin kendi boşluğu vardır).</summary>
        public int Yan = 12;
        readonly ToolTip ipucu = new ToolTip { ShowAlways = true, InitialDelay = 250, AutoPopDelay = 30000 };
        public RaporAlt()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Renk.Zemin; AccessibleRole = AccessibleRole.StatusBar;
        }
        protected override void Dispose(bool d) { if (d) ipucu.Dispose(); base.Dispose(d); }
        /// <summary>Kalıcı durum (nokta + yazı); üzerine gelince ayrıntının tamamı.</summary>
        public void Durum(string metin, Color nokta, Color renk, string tam)
        {
            if (this.metin == metin && this.nokta == nokta && this.renk == renk && this.tam == tam) return;
            this.metin = metin; this.nokta = nokta; this.renk = renk; this.tam = tam; ipucu.SetToolTip(this, tam); Invalidate();
        }
        public string Sag { get => sag; set { value = value ?? ""; if (sag != value) { sag = value; Invalidate(); } } }
        /// <summary>Kısa süreli işlem sonucu; boş verilince kalıcı durum geri gelir.</summary>
        public void Mesaj(string s, bool hata = false) { mesaj = s ?? ""; mesajRenk = hata ? Renk.HataKoyu : Renk.YesilKoyu; ipucu.SetToolTip(this, mesaj != "" ? mesaj : tam); AccessibleName = Yazan; Invalidate(); }
        internal string Yazan => mesaj != "" ? mesaj : metin;
        /// <summary>Soldaki yazının genişliği (yanına düğme konur).</summary>
        public int SolGenislik => TextRenderer.MeasureText(Yazan, Tema.Yazi(Tema.Pt.Ikincil)).Width + Tema.S(20);

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            Tema.Ayrac(g, 0, Width, 0);
            var f = Tema.Yazi(Tema.Pt.Ikincil);
            float x = Tema.S(Yan), son = Width - Tema.S(Yan);
            float solW = Tema.Olc(g, Yazan, f) + Tema.S(20) + SagPay;
            // Önce soldaki yazı; sağdaki özet kalan yere sığarsa yazılır
            float sw = Tema.Olc(g, sag, f);
            if (sag != "" && x + solW + Tema.S(16) + sw <= son) { Tema.YaziCiz(g, sag, f, Renk.Yazi2, new RectangleF(son - sw - 2, 0, sw + 4, Height), StringAlignment.Far); son -= sw + Tema.S(16); }
            if (mesaj != "") { Tema.YaziCiz(g, mesaj, f, mesajRenk, new RectangleF(x, 0, son - x - SagPay, Height)); return; }
            if (metin == "") return;
            if (nokta != Color.Empty) { Tema.Nokta(g, x + Tema.S(4), Height / 2f, nokta); x += Tema.S(16); }
            Tema.YaziCiz(g, metin, f, renk, new RectangleF(x, 0, son - x, Height));
        }
    }
}
