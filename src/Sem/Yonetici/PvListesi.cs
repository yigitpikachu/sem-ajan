// Polis Vakfı ve Evde Destek: öğrenci satırı, liste ve sağdaki ayrıntı paneli. Durumların kuralı PolisVakfi/ altındadır (testli).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.PolisVakfi;
using Timer = System.Windows.Forms.Timer;

namespace Sem.Yonetici
{
    /// <summary>Belge türlerinin ekrandaki yazılışı (dosya adları büyük harfle kalır).</summary>
    static class PvYazi
    {
        public static string Tur(PvTur t)
        {
            switch (t)
            {
                case PvTur.Bordro: return "Bordro";
                case PvTur.BepVakif: return "BEP Vakıf";
                case PvTur.BepMeb: return "BEP MEB";
                case PvTur.Ram: return "RAM";
                case PvTur.FaturaMeb: return "Fatura MEB";
                default: return "Fatura Vakıf";
            }
        }
        public static string Para(decimal d) => d.ToString("N2", System.Globalization.CultureInfo.GetCultureInfo("tr-TR"));
        public static bool AyniAd(string a, string b) => PvMantik.AdAnahtari(a) == PvMantik.AdAnahtari(b);
    }

    /// <summary>Listedeki bir öğrenci: bilgileri, klasöründen çıkan evrak durumu ve arşivdeki RAM raporları.</summary>
    class PvSatir
    {
        public PvKisi Kisi;
        /// <summary>Klasörü var ama bilgileri henüz girilmemiş.</summary>
        public bool Profilsiz;
        public bool Evde;
        public PvGrup Grup;
        public PvOgrenci Klasor;
        public List<PvRapor> Raporlar = new List<PvRapor>();
        public List<PvAy> EksikAylar = new List<PvAy>();
        public int EksikBordro;
        public string Evrak = "", Ram = "";
        public Color EvrakRengi = Renk.Yazi2, RamRengi = Renk.Yazi2;
        public bool EvrakDikkat, RamDikkat;
        public int EvrakSirasi; public long RamSirasi = long.MaxValue;
        public bool Ayrilan => Grup == PvGrup.Ayrilan;

        public static PvSatir Kur(PvKisi k, bool profilsiz, PvSonuc tarama, bool taramaVar, IList<PvRapor> raporlar)
        {
            var bugun = DateTime.Today;
            var s = new PvSatir { Kisi = k, Profilsiz = profilsiz, Klasor = tarama.Ogrenciler.FirstOrDefault(x => PvYazi.AyniAd(x.Ad, k.Ad)) };
            var o = s.Klasor;
            s.Evde = !profilsiz && PvEk.EvdeMi(k, o, bugun);
            // Klasör taraması bitmeden kimse "ayrılan" gösterilmez
            s.Grup = profilsiz || !taramaVar || s.Evde ? (k.Pasif ? PvGrup.Ayrilan : PvGrup.Aktif) : PvMantik.Grup(k, o, bugun);
            s.Raporlar = PvEk.Raporlari(raporlar, k);
            s.RamKur(bugun);
            if (s.Ayrilan) { s.Evrak = k.Pasif ? "Pasife alındı" : "Güncel evrak yok"; s.RamDikkat = false; s.RamRengi = Renk.Yazi2; return s; }
            if (s.Evde) return s;
            if (!taramaVar) { s.Evrak = "Okunuyor…"; return s; }
            if (o == null) { s.Evrak = "Klasör yok"; s.EvrakRengi = Renk.TuruncuKoyu; s.EvrakDikkat = true; s.EvrakSirasi = 1; return s; }
            int ay = 0;
            foreach (var a in o.Aylar.Values.Where(a => string.CompareOrdinal(a.Kod, PvMantik.RamBaslangic) >= 0 && a.Durum != PvAyDurum.Gerekmiyor))
            {
                a.ArsivRam = s.Raporlar.Where(r => r.Kapsar(a.Kod)).ToList(); // arşivdeki RAM de sayılır
                ay++; if (a.Durum == PvAyDurum.Eksik) s.EksikAylar.Add(a); if (!a.Var(PvTur.Bordro)) s.EksikBordro++;
            }
            s.EvrakSirasi = s.EksikAylar.Count > 0 ? 1 + s.EksikAylar.Count : 0;
            if (ay == 0) s.Evrak = "Evrak yok";
            else if (s.EksikAylar.Count == 0) { s.Evrak = "Tam"; s.EvrakRengi = Renk.YesilKoyu; }
            else { s.Evrak = s.EksikAylar.Count + " ay eksik"; s.EvrakRengi = Renk.TuruncuKoyu; s.EvrakDikkat = true; }
            return s;
        }

        void RamKur(DateTime bugun)
        {
            if (Raporlar.Count == 0) return;
            if (Raporlar.Any(r => r.Surekli)) { Ram = "Süresiz"; RamSirasi = long.MaxValue - 1; return; }
            var sonlar = Raporlar.Where(r => r.SonGun != null).Select(r => r.SonGun.Value).ToList();
            if (sonlar.Count == 0) return;
            var son = sonlar.Max(); int gun = (int)(son - bugun).TotalDays;
            RamSirasi = son.Ticks;
            if (gun > 30) { Ram = son.ToString("dd.MM.yyyy"); return; }
            RamDikkat = true; RamRengi = gun < 0 ? Renk.HataKoyu : Renk.TuruncuKoyu;
            Ram = gun < 0 ? "Doldu" : gun == 0 ? "Bugün bitiyor" : gun + " gün kaldı";
        }

        /// <summary>Aramanın her sözcüğü öğrencinin bir bilgisinde geçmeli.</summary>
        public bool Uyar(string ara)
        {
            var k = Kisi; if (string.IsNullOrWhiteSpace(ara)) return true;
            var metin = PvMantik.Sadelestir(string.Join(" ", k.Ad, k.Veli, k.Adres, k.Not));
            string rakam(string x) => new string((x ?? "").Where(char.IsDigit).ToArray());
            var no = string.Join(" ", rakam(k.Tc), rakam(k.VeliTc), rakam(k.Sicil), rakam(k.Telefon));
            var t = ara.Trim();
            // "0555 000 00" gibi boşluklu yazılan numara tek parça aranır
            if (t.All(c => char.IsDigit(c) || c == ' ' || c == '+' || c == '-' || c == '(' || c == ')') && t.Any(char.IsDigit)) return no.Contains(rakam(t));
            return PvMantik.Sadelestir(t).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).All(p => metin.Contains(p) || p.All(char.IsDigit) && no.Contains(p));
        }
    }

    static class PvSutun
    {
        public const int Ad = 0, Veli = 1, Sicil = 2, Telefon = 3, Evrak = 4, Ram = 5, Adres = 6;
        static readonly (int kod, string ad, float oran)[] vakif = { (Ad, "Öğrenci", .215f), (Veli, "Veli", .18f), (Sicil, "Sicil no", .1f), (Telefon, "Telefon", .2f), (Evrak, "Evrak", .145f), (Ram, "RAM bitişi", .16f) };
        static readonly (int kod, string ad, float oran)[] vakifAyrilan = { (Ad, "Öğrenci", .26f), (Veli, "Veli", .21f), (Sicil, "Sicil no", .11f), (Telefon, "Telefon", .19f), (Evrak, "Neden", .23f) };
        static readonly (int kod, string ad, float oran)[] evde = { (Ad, "Öğrenci", .23f), (Veli, "Veli", .17f), (Telefon, "Telefon", .2f), (Adres, "Adres", .235f), (Ram, "RAM bitişi", .165f) };

        public static List<(int kod, string ad, RectangleF alan)> Bul(bool evdeMi, bool ayrilan, int genislik)
        {
            float x = Tema.S(12), w = genislik - Tema.S(24);
            var r = new List<(int, string, RectangleF)>();
            foreach (var (kod, ad, oran) in evdeMi ? evde : ayrilan ? vakifAyrilan : vakif) { r.Add((kod, ad, new RectangleF(x, 0, w * oran - Tema.S(8), 0))); x += w * oran; }
            return r;
        }
    }

    /// <summary>
    /// Öğrenci listesi. Tek tık seçer, çift tık ya da Enter öğrencinin asıl işini açar, sağ tık / menü tuşu işlemler.
    /// Sicil no, telefon ve adrese tıklanınca kopyalanır.
    /// </summary>
    class PvTablosu : CizimListesi
    {
        public bool Evde, Ayrilan;
        public Func<(string ikon, string baslik, string alt)> Bos;
        /// <summary>(alanın adı, değer)</summary>
        public event Action<string, string> Kopya;
        public bool SonTikKopya;
        string kopyalandi = ""; int kopyaSatir = -1, ustSutun = -1;
        readonly Timer kopyaZaman = new Timer { Interval = 1400 };
        readonly ToolTip ipucu = new ToolTip { ShowAlways = true, InitialDelay = 300, AutoPopDelay = 30000 };
        string sonIpucu = "";

        public PvTablosu()
        {
            ItemHeight = Tema.S(Olcu.ListeSatiri); AccessibleName = "Öğrenciler";
            kopyaZaman.Tick += (s, e) => { kopyaZaman.Stop(); kopyalandi = ""; SatirYenile(kopyaSatir); };
        }
        protected override void Dispose(bool d) { if (d) { kopyaZaman.Dispose(); ipucu.Dispose(); } base.Dispose(d); }
        public PvSatir Secili => SelectedIndex >= 0 && SelectedIndex < Items.Count ? (PvSatir)Items[SelectedIndex] : null;
        int Gen => Math.Min(Width, Parent?.Width ?? Width) - Tema.S(12);

        /// <summary>Hücrenin yazısı, rengi, yarı kalın olup olmadığı; kopyalanabilirse alanın adı.</summary>
        static (string metin, Color renk, bool kalin, string kopya) Hucre(PvSatir s, int kod)
        {
            var k = s.Kisi; var ana = s.Ayrilan ? Renk.Yazi2 : Renk.Yazi;
            switch (kod)
            {
                case PvSutun.Ad: return (k.Ad, ana, false, "");
                case PvSutun.Veli: return s.Profilsiz ? ("Bilgisi girilmemiş", Renk.TuruncuKoyu, true, "") : (k.Veli, Renk.Yazi2, false, "");
                case PvSutun.Sicil: return k.Sicil != "" ? (k.Sicil, ana, false, "Sicil no") : s.Profilsiz || s.Ayrilan ? ("", ana, false, "") : ("Eksik", Renk.TuruncuKoyu, true, "");
                case PvSutun.Telefon: return (k.TelefonYazi, ana, false, k.Telefon != "" ? "Telefon" : "");
                case PvSutun.Adres: return (k.AdresYazi, ana, false, k.Adres != "" ? "Adres" : "");
                case PvSutun.Evrak: return (s.Evrak, s.EvrakRengi, s.EvrakDikkat, "");
                default: return (s.Ram, s.RamRengi, s.RamDikkat, "");
            }
        }

        static int YaziGen(string s, bool kalin) => TextRenderer.MeasureText(s, kalin ? Tema.YaziKalin(Tema.Pt.Govde) : Tema.Yazi(Tema.Pt.Govde), new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;

        int SutunBul(int i, Point p) => i < 0 || i >= Items.Count || !GetItemRectangle(i).Contains(p) ? -1
            : PvSutun.Bul(Evde, Ayrilan, Gen).Where(s => p.X >= s.alan.X - Tema.S(4) && p.X < s.alan.Right).Select(s => s.kod).DefaultIfEmpty(-1).First();
        bool KopyaYeri(int i, int kod, Point p)
        {
            if (kod < 0) return false;
            var h = Hucre((PvSatir)Items[i], kod); if (h.kopya == "") return false;
            var a = PvSutun.Bul(Evde, Ayrilan, Gen).First(s => s.kod == kod).alan;
            return p.X <= a.X + Math.Min(a.Width, YaziGen(h.metin, false) + Tema.S(24));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = IndexFromPoint(e.Location), kod = SutunBul(i, e.Location), k = KopyaYeri(i, kod, e.Location) ? kod : -1;
            if (k != ustSutun) { ustSutun = k; SatirYenile(i); }
            var imlec = k >= 0 ? Cursors.Hand : Cursors.Default; if (Cursor != imlec) Cursor = imlec;
            var ip = "";
            if (kod >= 0)
            {
                var h = Hucre((PvSatir)Items[i], kod); var a = PvSutun.Bul(Evde, Ayrilan, Gen).First(s => s.kod == kod).alan;
                if (YaziGen(h.metin, h.kalin) > a.Width) ip = h.metin;
            }
            if (ip != sonIpucu) { sonIpucu = ip; ipucu.SetToolTip(this, ip); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { ustSutun = -1; base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            int i = IndexFromPoint(e.Location), kod = SutunBul(i, e.Location);
            if (e.Button == MouseButtons.Right && kod >= 0) SelectedIndex = i;
            SonTikKopya = false;
            if (e.Button == MouseButtons.Left && KopyaYeri(i, kod, e.Location))
            {
                var s = (PvSatir)Items[i]; var h = Hucre(s, kod);
                SonTikKopya = true; kopyalandi = s.Kisi.Ad + "|" + kod; kopyaSatir = i; kopyaZaman.Stop(); kopyaZaman.Start(); SatirYenile(i);
                Kopya?.Invoke(h.kopya, h.metin);
            }
            base.OnMouseDown(e);
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); SatirYenile(SelectedIndex); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); SatirYenile(SelectedIndex); }

        protected override void BosCiz(Graphics g)
        {
            if (Bos == null) return;
            var (ikon, b, a) = Bos(); Tema.Kaliteli(g); Tema.BosCiz(g, new Rectangle(0, 0, Gen, ClientSize.Height), ikon, b, a);
        }

        // Satır önce belleğe çizilip tek seferde basılır: fare gezindikçe titremesin
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            if (Tema.Mono) { SatirCiz(e.Graphics, e); return; }
            using (var bg = BufferedGraphicsManager.Current.Allocate(e.Graphics, e.Bounds)) { SatirCiz(bg.Graphics, e); bg.Render(e.Graphics); }
        }

        void SatirCiz(Graphics g, DrawItemEventArgs e)
        {
            var s = (PvSatir)Items[e.Index]; var b = e.Bounds; Tema.Kaliteli(g);
            using (var z = new SolidBrush(BackColor)) g.FillRectangle(z, b);
            bool sec = (e.State & DrawItemState.Selected) != 0, ust = e.Index == Uzerinde;
            var r = new RectangleF(b.X, b.Y, Gen, b.Height);
            if (sec) Tema.SeciliSatir(g, r);
            else if (ust) Tema.Doldur(g, r, Tema.S(4), Renk.Hover);
            else if (e.Index + 1 != SelectedIndex) Tema.Ayrac(g, r.X + Tema.S(12), r.Right - Tema.S(12), b.Bottom - 1);
            if (sec && Focused && ShowFocusCues) Tema.OdakCiz(g, r, Tema.S(4));
            foreach (var (kod, _, a) in PvSutun.Bul(Evde, Ayrilan, Gen))
            {
                var (metin, renk, kalin, kopya) = Hucre(s, kod);
                var h = new RectangleF(b.X + a.X, b.Y, a.Width, b.Height);
                if (kopya != "" && kopyalandi == s.Kisi.Ad + "|" + kod)
                {
                    Tema.Ikon(g, Ik.Tik, new RectangleF(h.X, h.Y, Tema.S(14), h.Height), 13, Renk.YesilKoyu);
                    Tema.YaziCiz(g, "Kopyalandı", Tema.Yazi(Tema.Pt.Ikincil), Renk.YesilKoyu, new RectangleF(h.X + Tema.S(18), h.Y, h.Width, h.Height));
                    continue;
                }
                if (metin == "") { Tema.YaziCiz(g, "—", Tema.Yazi(Tema.Pt.Govde), Renk.Yazi3, h); continue; }
                bool kopyaUst = ust && ustSutun == kod && kopya != "";
                var f = kalin || sec && kod == PvSutun.Ad ? Tema.YaziKalin(Tema.Pt.Govde) : Tema.Yazi(Tema.Pt.Govde);
                Tema.YaziCiz(g, metin, f, kopyaUst ? Renk.Vurgu : renk, h);
                if (!kopyaUst) continue;
                float w = Tema.Olc(g, metin, f);
                if (w + Tema.S(20) <= h.Width + Tema.S(8)) Tema.Ikon(g, Ik.Kopyala, new RectangleF(h.X + w + Tema.S(5), h.Y, Tema.S(14), h.Height), 13, Renk.Vurgu);
            }
        }
    }

    /// <summary>
    /// Seçili öğrencinin ayrıntısı: eksik evrak, öğrenci ve veli bilgileri, RAM raporları. Düğmeler gerçek düğmedir; çizilen satırlar
    /// Tab ile panele gelip oklarla gezilir, Enter ile çalışır.
    /// </summary>
    class PvDenetci : OdakliDenetim
    {
        readonly Panel kaydirma = new Panel { AutoScroll = true, BackColor = Renk.Zemin };
        public readonly Panel Kutu;
        PvSatir s;
        readonly Buton anaBtn, duzenleBtn, klasorBtn, pasifBtn;
        public event Action<PvSatir> Evraklar, Duzenle, KlasorAc, Pasif;
        public event Action<PvSatir, string> AyAc;
        public event Action<PvRapor> RaporAc;
        public event Action<string, string> Kopya;
        readonly List<(RectangleF alan, Action tik)> tiklar = new List<(RectangleF, Action)>();
        int uzerinde = -1, odak; string kopyalandi = "";
        readonly Timer kopyaZaman = new Timer { Interval = 1400 };

        public PvDenetci() : base(AccessibleRole.Pane)
        {
            BackColor = Renk.Zemin; AccessibleName = "Öğrenci ayrıntısı";
            anaBtn = new Buton("Evrakları gör", Ik.Belge, ButonTuru.Birincil);
            duzenleBtn = new Buton("Düzenle", Ik.Duzenle, ButonTuru.Ikincil);
            klasorBtn = new Buton("Klasör", Ik.KlasorAc, ButonTuru.Ikincil);
            pasifBtn = new Buton("Pasife al…", Ik.Eksi, ButonTuru.Sade);
            anaBtn.Click += (o, e) => { if (s == null) return; if (s.Profilsiz || s.Evde) Duzenle?.Invoke(s); else Evraklar?.Invoke(s); };
            duzenleBtn.Click += (o, e) => { if (s != null) Duzenle?.Invoke(s); };
            klasorBtn.Click += (o, e) => { if (s != null) KlasorAc?.Invoke(s); };
            pasifBtn.Click += (o, e) => { if (s != null) Pasif?.Invoke(s); };
            Controls.AddRange(new Control[] { anaBtn, duzenleBtn, klasorBtn, pasifBtn });
            kaydirma.Controls.Add(this);
            Kutu = InceKaydirma.Sar(kaydirma);
            Kutu.Resize += (o, e) => Yerlestir();
            kopyaZaman.Tick += (o, e) => { kopyaZaman.Stop(); kopyalandi = ""; Invalidate(); };
        }
        protected override void Dispose(bool d) { if (d) kopyaZaman.Dispose(); base.Dispose(d); }

        public void Goster(PvSatir satir)
        {
            if (s?.Kisi.Ad != satir?.Kisi.Ad) { odak = 0; if (kaydirma.IsHandleCreated) kaydirma.AutoScrollPosition = Point.Empty; }
            s = satir;
            if (s != null)
            {
                Yaz(anaBtn, s.Profilsiz ? "Bilgilerini gir" : s.Evde ? "Bilgileri düzenle" : "Evrakları gör", s.Profilsiz || s.Evde ? Ik.Duzenle : Ik.Belge);
                anaBtn.Enabled = s.Profilsiz || s.Evde || s.Klasor != null;
                Yaz(klasorBtn, s.Profilsiz || s.Evde ? "Klasörü aç" : "Klasör", Ik.KlasorAc);
                Yaz(pasifBtn, s.Kisi.Pasif ? "Yeniden etkinleştir…" : "Pasife al…", s.Kisi.Pasif ? Ik.Geri : Ik.Eksi);
            }
            Yerlestir();
        }
        static void Yaz(Buton b, string metin, string ikon) { if (b.Text != metin) b.Text = metin; b.Ikon = ikon; }

        void Yerlestir()
        {
            Width = Kutu.ClientSize.Width;
            Height = Math.Max(Kutu.ClientSize.Height, Duzen(null));
            tiklar.Clear(); uzerinde = -1; Kutu.Invalidate(true);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = tiklar.FindIndex(t => t.alan.Contains(e.Location));
            if (i != uzerinde) { uzerinde = i; Cursor = i >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { uzerinde = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            int i = tiklar.FindIndex(t => t.alan.Contains(e.Location));
            if (e.Button == MouseButtons.Left && i >= 0) { odak = i; tiklar[i].tik(); }
            base.OnMouseUp(e);
        }
        protected override bool IsInputKey(Keys tus) => tus == Keys.Up || tus == Keys.Down || base.IsInputKey(tus);
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (tiklar.Count > 0)
            {
                odak = Math.Min(odak, tiklar.Count - 1);
                if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up)
                {
                    odak = Math.Max(0, Math.Min(tiklar.Count - 1, odak + (e.KeyCode == Keys.Down ? 1 : -1))); e.Handled = true;
                    var a = tiklar[odak].alan; int gy = -kaydirma.AutoScrollPosition.Y, gh = Kutu.ClientSize.Height;
                    if (a.Top < gy) kaydirma.AutoScrollPosition = new Point(0, (int)a.Top - Tema.S(8));
                    else if (a.Bottom > gy + gh) kaydirma.AutoScrollPosition = new Point(0, (int)a.Bottom - gh + Tema.S(8));
                    Invalidate();
                }
                else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; tiklar[odak].tik(); }
            }
            base.OnKeyDown(e);
        }

        bool listeBos;
        public bool ListeBos { get => listeBos; set { if (listeBos != value) { listeBos = value; Invalidate(); } } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            using (var p = new Pen(Renk.Cizgi)) g.DrawLine(p, 0, 0, 0, Height);
            if (s == null && ListeBos) return; // solda neden boş olduğu yazıyor
            if (s == null) { Tema.BosCiz(g, ClientRectangle, Ik.Kisiler, "Öğrenci seçin", "Eksik evrakı, veli bilgisi ve RAM raporları burada görünür."); return; }
            Duzen(g);
            if (OdakGorunur && odak >= 0 && odak < tiklar.Count) Tema.OdakCiz(g, tiklar[odak].alan, Tema.S(4));
        }

        /// <summary>Adın altındaki tek cümle.</summary>
        (string metin, Color renk, string aciklama) Ozet()
        {
            if (s.Profilsiz) return ("Bilgisi girilmemiş", Renk.TuruncuKoyu, "Klasörü var. TC ve sicil no girilince evrakı ve RAM raporu eşleşir.");
            if (s.Kisi.Pasif) return ("Pasife alındı", Renk.Yazi2, "Klasörü \"" + PvDepo.EskiKlasor + "\" içinde duruyor.");
            if (s.Ayrilan) return ("Son 6 ayda evrak gelmedi", Renk.Yazi2, "Yeni evrakı gelince listeye kendiliğinden döner.");
            var ram = s.RamDikkat ? "RAM raporu: " + (s.Ram == "Doldu" ? "süresi doldu" : char.ToLower(s.Ram[0]) + s.Ram.Substring(1)) + "." : "";
            if (s.Evde) return s.RamDikkat ? (ram.TrimEnd('.'), s.RamRengi, "") : ("Evde destek öğrencisi", Renk.Yazi2, "");
            if (s.Evrak == "Tam") return ("Evrakları tam", Renk.YesilKoyu, ram);
            if (s.EksikAylar.Count > 0) return (s.EksikAylar.Count + " ayda eksik evrak var", Renk.TuruncuKoyu, ram);
            return (s.Evrak, s.EvrakRengi, ram);
        }

        int Duzen(Graphics g)
        {
            bool ciz = g != null; var k = s?.Kisi;
            if (s == null) { foreach (var b in new[] { anaBtn, duzenleBtn, klasorBtn, pasifBtn }) b.Visible = false; return 0; }
            Graphics olc = g ?? CreateGraphics();
            try
            {
                if (ciz) tiklar.Clear();
                float x = Tema.S(18), w = Width - x * 2, y = Tema.S(14);
                var fg = Tema.Yazi(Tema.Pt.Govde); var fi = Tema.Yazi(Tema.Pt.Ikincil);
                float Metin(string m, Font f, Color renk, float ek)
                {
                    float h = RaporDenetci.YaziYuk(olc, m, f, w) + ek;
                    if (ciz) RaporDenetci.YaziSar(g, m, f, renk, new RectangleF(x, y, w, h));
                    return h;
                }
                var (durum, durumRenk, aciklama) = Ozet();
                y += Metin(k.Ad, Tema.YaziKalin(Tema.Pt.Baslik), Renk.Yazi, Tema.S(4));
                y += Metin(durum, fg, durumRenk, Tema.S(2));
                if (aciklama != "") { y += Tema.S(4); y += Metin(aciklama, fi, s.RamDikkat && !s.Profilsiz && !s.Ayrilan ? s.RamRengi : Renk.Yazi2, Tema.S(2)); }
                y += Tema.S(12);

                bool ikili = !s.Profilsiz && !s.Evde; int bx = (int)x, bw = (int)w, bh = Tema.S(Olcu.Buton);
                if (!ciz)
                {
                    anaBtn.Visible = klasorBtn.Visible = true; duzenleBtn.Visible = ikili; pasifBtn.Visible = !s.Profilsiz;
                    anaBtn.SetBounds(bx, (int)y, bw, Tema.S(34)); int y2 = (int)y + Tema.S(42), yarim = (bw - Tema.S(8)) / 2;
                    if (ikili) { duzenleBtn.SetBounds(bx, y2, yarim, bh); klasorBtn.SetBounds(bx + bw - yarim, y2, yarim, bh); } else klasorBtn.SetBounds(bx, y2, bw, bh);
                }
                y += Tema.S(42) + bh + Tema.S(16);

                float rh = Tema.S(26);
                void Bolum(string metin)
                {
                    if (ciz) { Tema.Ayrac(g, x, x + w, y); Tema.YaziCiz(g, metin, Tema.YaziKalin(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(x, y + Tema.S(10), w, Tema.S(20))); }
                    y += Tema.S(34);
                }
                // Tıklanan satır: solda ad, sağda kısa bilgi
                void Tikli(string sol, string sag, Color sagRenk, Action tik)
                {
                    if (ciz)
                    {
                        var a = new RectangleF(x - Tema.S(6), y, w + Tema.S(12), rh); int i = tiklar.Count; tiklar.Add((a, tik));
                        if (i == uzerinde) Tema.Doldur(g, a, Tema.S(4), Renk.Hover);
                        float sw = Math.Min(w * .62f, Tema.Olc(g, sol, fg) + Tema.S(6));
                        Tema.YaziCiz(g, sol, fg, Renk.Yazi, new RectangleF(x, y, sw, rh));
                        Tema.YaziCiz(g, sag, fi, sagRenk, new RectangleF(x + sw + Tema.S(6), y, w - sw - Tema.S(6), rh), StringAlignment.Far);
                    }
                    y += rh;
                }
                float aw = Tema.S(74);
                void Satir(string anahtar, string deger, string kopya, string bos)
                {
                    bool yok = string.IsNullOrWhiteSpace(deger); if (yok && bos == null) return;
                    var m = yok ? bos : deger; float vw = w - aw - (yok ? 0 : Tema.S(26)), th = RaporDenetci.YaziYuk(olc, m, fg, vw), h = Math.Max(rh, th + Tema.S(8));
                    if (ciz)
                    {
                        Tema.YaziCiz(g, anahtar, fg, Renk.Yazi2, new RectangleF(x, y, aw, rh));
                        if (!yok)
                        {
                            var a = new RectangleF(x + aw - Tema.S(6), y, w - aw + Tema.S(12), h); int i = tiklar.Count; var ky = k.Ad + "|" + kopya;
                            tiklar.Add((a, () => { kopyalandi = ky; kopyaZaman.Stop(); kopyaZaman.Start(); Invalidate(); Kopya?.Invoke(kopya, m); }));
                            bool tamam = kopyalandi == ky;
                            if (i == uzerinde) Tema.Doldur(g, a, Tema.S(4), Renk.Hover);
                            if (i == uzerinde || tamam || OdakGorunur && i == odak) Tema.Ikon(g, tamam ? Ik.Tik : Ik.Kopyala, new RectangleF(a.Right - Tema.S(26), y, Tema.S(22), rh), 14, tamam ? Renk.YesilKoyu : Renk.Yazi2);
                        }
                        if (th < fg.GetHeight(g) * 1.6f) Tema.YaziCiz(g, m, fg, yok ? Renk.Yazi2 : Renk.Yazi, new RectangleF(x + aw, y, vw + Tema.S(2), rh));
                        else RaporDenetci.YaziSar(g, m, fg, Renk.Yazi, new RectangleF(x + aw, y + (rh - fg.GetHeight(g)) / 2f, vw, th + Tema.S(2)));
                    }
                    y += h;
                }

                if (s.EksikAylar.Count > 0)
                {
                    Bolum("Eksik evrak");
                    foreach (var a in s.EksikAylar.OrderByDescending(a => a.Kod, StringComparer.Ordinal).Take(6))
                    {
                        var kod = a.Kod; var e = a.Eksikler;
                        Tikli(PvMantik.AyAdi(kod), e.Count <= 2 ? string.Join(", ", e.Select(PvYazi.Tur)) : e.Count + " belge", Renk.TuruncuKoyu, () => AyAc?.Invoke(s, kod));
                    }
                    if (s.EksikAylar.Count > 6) { if (ciz) Tema.YaziCiz(g, "ve " + (s.EksikAylar.Count - 6) + " ay daha", fi, Renk.Yazi2, new RectangleF(x, y, w, rh)); y += rh; }
                    y += Tema.S(8);
                }
                if (!s.Profilsiz)
                {
                    Bolum("Öğrenci");
                    Satir("TC", k.Tc, "TC", "Girilmemiş");
                    if (!s.Evde) Satir("Sicil no", k.Sicil, "Sicil no", "Girilmemiş");
                    Satir("Not", k.Not, "Not", null);
                    y += Tema.S(8);
                    Bolum("Veli");
                    Satir("Ad", k.Veli, "Veli adı", "Girilmemiş");
                    Satir("Telefon", k.TelefonYazi, "Telefon", "Girilmemiş");
                    Satir("Adres", k.AdresYazi, "Adres", s.Evde ? "Girilmemiş" : null);
                    Satir("TC", k.VeliTc, "Veli TC", null);
                    y += Tema.S(8);
                    if (s.Raporlar.Count > 0)
                    {
                        Bolum("RAM raporları");
                        foreach (var r in s.Raporlar.Take(4))
                        {
                            var rr = r; string bas = r.Baslangic?.ToString("dd.MM.yyyy") ?? "?", son = r.Surekli ? "süresiz" : r.SonGun?.ToString("dd.MM.yyyy") ?? "?";
                            bool dolmus = !r.Surekli && r.SonGun < DateTime.Today;
                            Tikli(bas + " – " + son, dolmus ? "Doldu" : "Geçerli", dolmus ? Renk.Yazi2 : Renk.YesilKoyu, () => RaporAc?.Invoke(rr));
                        }
                        y += Tema.S(8);
                    }
                    if (ciz) Tema.Ayrac(g, x, x + w, y);
                    y += Tema.S(8);
                    if (!ciz) { pasifBtn.BoyutAyarla(); pasifBtn.Height = bh; pasifBtn.Location = new Point(bx - Tema.S(8), (int)y); }
                    y += bh;
                }
                return (int)Math.Ceiling(y + Tema.S(12));
            }
            finally { if (g == null) olc.Dispose(); }
        }
    }
}
