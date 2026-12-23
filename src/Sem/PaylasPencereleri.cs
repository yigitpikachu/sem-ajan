using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Media;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.Ortak;

namespace Sem.Ajan
{
    /// <summary>
    /// Sağ altta beliren kartların taban sınıfı: 360 px, 16 px iç boşluk; solda simge, yanında başlık, sağda kısa bilgi (saat)
    /// ve kapat; içerik başlıkla aynı hizada (30 px girinti). Üst üste gelen kartlar yukarı doğru dizilir; ekrana sığmazsa
    /// en eski bilgi kartı kapanır (soru kartı kapanmaz, yanıt bekler).
    /// </summary>
    class KoseKarti : ModernForm
    {
        static readonly List<KoseKarti> acik = new List<KoseKarti>();
        protected override bool ShowWithoutActivation => true;
        /// <summary>Başlık hizası: içerik bu x'ten başlar.</summary>
        protected static int Girinti => Tema.S(30);
        /// <summary>Kartın iç boşluğu (96 DPI piksel).</summary>
        protected int Pay = 16;
        protected string UstIkon = "", UstBaslik = "", UstSag = "";
        protected Color UstTon = Renk.Mavi;
        protected Buton KapatX;

        public KoseKarti(int w = 340) : base(null, w, 120, false)
        {
            TopMost = true; StartPosition = FormStartPosition.Manual; ShowInTaskbar = false;
            BackColor = Renk.Yuzey; Icerik.BackColor = Renk.Yuzey;
            SabitBoyut = true;
            Icerik.Paint += (s, e) => UstCiz(e.Graphics);
            Load += (s, e) => { acik.Add(this); Diz(); };
            FormClosed += (s, e) => { acik.Remove(this); Diz(); };
        }

        /// <summary>İçerik yüksekliğine göre kartı boyutlar (iç boşluk 16 px).</summary>
        protected void Boyutla(int icerik)
        {
            int p = Tema.S(Pay);
            ClientSize = new Size(ClientSize.Width, icerik + 2 * p);
            Icerik.SetBounds(p, p, ClientSize.Width - 2 * p, icerik); CamAyarla();
            if (KapatX != null) KapatX.Location = new Point(Icerik.Width - KapatX.Width + Tema.S(6), -Tema.S(6));
        }

        /// <summary>Sağ üstte küçük kapat düğmesi (saatin sağında).</summary>
        protected void KapatEkle()
        {
            KapatX = new Buton("", Ik.Kapat, ButonTuru.Sade) { Size = Tema.S(28, 28), TabStop = false };
            KapatX.Click += (s, e) => Close();
            Icerik.Controls.Add(KapatX);
            KapatX.Location = new Point(Icerik.Width - KapatX.Width + Tema.S(6), -Tema.S(6));
        }

        protected void SagYaz(string m) { if (UstSag == m) return; UstSag = m; Icerik.Invalidate(new Rectangle(0, 0, Icerik.Width, Tema.S(24))); }

        void UstCiz(Graphics g)
        {
            if (UstBaslik == "") return;
            Tema.Kaliteli(g);
            Tema.Ikon(g, UstIkon, new RectangleF(0, 0, Tema.S(18), Tema.S(18)), 18, Renk.Metin(UstTon));
            float sag = Icerik.Width - (KapatX != null && Tema.KendiGorunur(KapatX) ? Tema.S(26) : 0), mw = 0;
            var fs = Tema.Yazi(Tema.Pt.Ikincil);
            if (UstSag != "")
            {
                mw = Tema.Olc(g, UstSag, fs) + Tema.S(10);
                Tema.YaziCiz(g, UstSag, fs, Renk.Yazi2, new RectangleF(sag - mw, 0, mw, Tema.S(18)), StringAlignment.Far);
            }
            float w = sag - mw - Girinti; var f = Tema.YaziKalin(Tema.Pt.Govde);
            if (baslikH <= Tema.S(18)) Tema.YaziCiz(g, UstBaslik, f, Renk.Yazi, new RectangleF(Girinti, 0, w, Tema.S(18)));
            else Tema.YaziCiz(g, UstBaslik, f, Renk.Yazi, new RectangleF(Girinti, 0, w, baslikH), StringAlignment.Near, StringAlignment.Near, false);
        }

        int baslikH;
        /// <summary>Başlığın altı (açıklamanın başladığı y). Uzun başlık kesilmez, ikinci satıra iner. UstBaslik ve KapatEkle'den sonra çağrılır.</summary>
        protected int BaslikAlti()
        {
            var f = Tema.YaziKalin(Tema.Pt.Govde); int w = Icerik.Width - Girinti - (KapatX != null ? Tema.S(26) : 0);
            using (var g = CreateGraphics())
                baslikH = Tema.Olc(g, UstBaslik, f) <= w ? Tema.S(18) : Math.Min(Tema.OlcYukseklik(g, UstBaslik, f, w), (int)Math.Ceiling(f.GetHeight(g)) * 2) + Tema.S(1);
            return baslikH + Tema.S(4);
        }

        /// <summary>Başlığın altındaki gri açıklama (çok satır); alt kenarını döndürür.</summary>
        protected int Aciklama(string metin, int y, int enCokSatir = 6)
        {
            if (string.IsNullOrEmpty(metin)) return y;
            var f = Tema.Yazi(Tema.Pt.Govde);
            int w = Icerik.Width - Girinti, h;
            using (var g = CreateGraphics()) h = Math.Min(Tema.OlcYukseklik(g, metin, f, w), (int)Math.Ceiling(f.GetHeight(g)) * enCokSatir) + Tema.S(2);
            var l = new DuzEtiket { Text = metin, AutoSize = false, Font = f, ForeColor = Renk.Yazi2, BackColor = Color.Transparent, UseMnemonic = false, AutoEllipsis = true };
            l.SetBounds(Girinti, y, w, h);
            Icerik.Controls.Add(l);
            return y + h;
        }

        /// <summary>Sağa yaslı düğmeler (soldan sağa sırayla verilir; sonuncusu en sağda). y: düğmelerin üstü.</summary>
        protected void Dugmeler(int y, params Buton[] l)
        {
            int x = Icerik.Width;
            for (int i = l.Length - 1; i >= 0; i--)
            {
                var b = l[i]; if (!Tema.KendiGorunur(b)) continue;
                b.Height = Tema.S(Olcu.Buton); b.BoyutAyarla(); b.Width = Math.Max(b.Width, Tema.S(72));
                b.Location = new Point(x - b.Width, y); x = b.Left - Tema.S(8);
                if (b.Parent == null) Icerik.Controls.Add(b);
            }
        }

        /// <summary>Kartları alttan yukarı dizer. Kartın boyu değişince de çağrılır.</summary>
        protected static void Diz()
        {
            var alan = Screen.PrimaryScreen.WorkingArea;
            // Sığmıyorsa en eski bilgi kartları yer açar
            while (acik.Count > 1 && acik.Sum(k => k.Height + Tema.S(10)) + Tema.S(16) > alan.Height)
            {
                var eski = acik.FirstOrDefault(k => k is BildirimForm && k.IsHandleCreated);
                if (eski == null || eski == acik[acik.Count - 1]) break;
                acik.Remove(eski); eski.BeginInvoke((Action)eski.Close);
            }
            var l = acik.ToList(); var yer = Yerler(alan, l.Select(k => k.Size).ToList());
            for (int i = 0; i < l.Count; i++) l[i].Location = yer[i];
        }

        /// <summary>Kartların yerleri: ilk açılan en altta (önizleme de bunu kullanır).</summary>
        internal static List<Point> Yerler(Rectangle alan, List<Size> kartlar)
        {
            var yer = new List<Point>(); int y = alan.Bottom - Tema.S(16);
            foreach (var k in kartlar) { y -= k.Height; yer.Add(new Point(alan.Right - k.Width - Tema.S(16), y)); y -= Tema.S(10); }
            return yer;
        }
    }

    /// <summary>
    /// "X size dosya gönderiyor": dosyalar, tam genişlikte "Kabul et ve aç", altında yalnız kaydet ve reddet, en altta kalan süre.
    /// Müdür bilgisayarında ayrıca Yazdır ve "Bu telefona her zaman izin ver" vardır.
    /// </summary>
    class SoruKarti : KoseKarti
    {
        readonly Action<int> cevap;
        bool bitti;
        readonly DateTime son;
        readonly Label kalan;
        /// <summary>"Kabul et ve aç" seçildi: dosyalar gelince klasör açılır.</summary>
        public bool AcIstendi { get; private set; }
        /// <summary>Gönderenin adı (başlıktan).</summary>
        public readonly string Kimden;
        public const string BaslikSonu = " dosya gönderiyor";

        public SoruKarti(string tur, string baslik, string metin, int sn, Action<int> cevap) : base(340)
        {
            this.cevap = cevap; son = DateTime.Now.AddSeconds(Math.Max(10, sn)); Pay = 18;
            Kimden = baslik.EndsWith(BaslikSonu) ? baslik.Substring(0, baslik.Length - BaslikSonu.Length) : "";
            Text = baslik; AccessibleName = baslik;
            bool mudur = tur == "mudur"; int g = ClientSize.Width - 2 * Tema.S(Pay);

            // Özet: "- ad  (boyut)" satırları dosya listesi olur; "… ve N dosya daha" ve "Toplam" ayrıca okunur
            var dosyalar = new List<(string ad, string boyut)>(); string toplam = ""; int fazla = 0; var diger = new List<string>();
            foreach (var satir in (metin ?? "").Replace("\r", "").Split('\n'))
            {
                if (satir.Trim() == "") continue;
                if (satir.StartsWith("- "))
                {
                    var s = satir.Substring(2); int a = s.LastIndexOf("  (");
                    if (a > 0 && s.EndsWith(")")) dosyalar.Add((s.Substring(0, a), s.Substring(a + 3, s.Length - a - 4))); else dosyalar.Add((s, ""));
                }
                else if (satir.StartsWith("Toplam ")) toplam = satir.Substring(7).Trim();
                else if (satir.StartsWith("… ve ") && int.TryParse(satir.Substring(5).Split(' ')[0], out fazla)) { }
                else diger.Add(satir.Trim());
            }

            int y = 0;
            int Yazi_(string m, Font f, Color renk, int satir, int ust)
            {
                int h; using (var gr = CreateGraphics()) h = Math.Min(Tema.OlcYukseklik(gr, m, f, g), (int)Math.Ceiling(f.GetHeight(gr)) * satir) + Tema.S(2);
                var l = new DuzEtiket { Text = m, Font = f, ForeColor = renk, AutoSize = false, UseMnemonic = false, AutoEllipsis = true, BackColor = Color.Transparent, Bounds = new Rectangle(0, ust, g, h) };
                Icerik.Controls.Add(l); return ust + h;
            }
            y = Yazi_(Kimden != "" ? Kimden + " size dosya gönderiyor" : baslik, Tema.YaziKalin(Tema.Pt.Baslik), Renk.Yazi, 2, y);
            int adet = dosyalar.Count + fazla;
            if (adet > 0) y = Yazi_(adet + " dosya" + (toplam != "" ? ", " + toplam : ""), Tema.Yazi(Tema.Pt.Govde), Renk.Yazi2, 1, y);
            foreach (var d in diger) y = Yazi_(d, Tema.Yazi(Tema.Pt.Govde), Renk.Yazi2, 3, y);
            if (dosyalar.Count > 0)
            {
                var liste = new DosyaListesi(dosyalar, fazla) { Location = new Point(0, y + Tema.S(8)), Width = g };
                Icerik.Controls.Add(liste); y = liste.Bottom;
            }
            y += Tema.S(12);

            Buton Dugme(string m, ButonTuru t, int c, bool ac, int x, int ust, int w, int h)
            {
                var b = new Buton(m, "", t); b.SetBounds(x, ust, w, h);
                b.Click += (s, e) => { AcIstendi = ac; Bitir(c); };
                Icerik.Controls.Add(b); return b;
            }
            Dugme("Kabul et ve aç", ButonTuru.Birincil, 1, true, 0, y, g, Tema.S(32)); y += Tema.S(39);
            var yan = mudur ? new[] { ("Yalnız kaydet", 1), ("Yazdır", 3), ("Reddet", 0) } : new[] { ("Yalnız kaydet", 1), ("Reddet", 0) };
            int ara = Tema.S(7), bw = (g - ara * (yan.Length - 1)) / yan.Length;
            int bx = 0;
            for (int i = 0; i < yan.Length; i++)
            {
                // Yazısı eşit paya sığmayan ilk düğme kendi genişliğini alır, kalan yer diğerlerine eşit bölünür
                var b = Dugme(yan[i].Item1, ButonTuru.Ikincil, yan[i].Item2, false, bx, y, bw, Tema.S(Olcu.Buton)); b.BoyutAyarla();
                int w = Math.Max(bw, b.Width); if (i == 0 && w > bw) bw = (g - w - ara * (yan.Length - 1)) / (yan.Length - 1);
                b.SetBounds(bx, y, i == yan.Length - 1 ? g - bx : i == 0 ? w : bw, Tema.S(Olcu.Buton)); bx = b.Right + ara;
            }
            y += Tema.S(Olcu.Buton);
            if (mudur)
            {
                y += Tema.S(4); var her = Dugme("Bu telefona her zaman izin ver", ButonTuru.Sade, 2, false, 0, y, g, Tema.S(Olcu.Buton)); her.ForeColorOzel = Renk.Vurgu; y += Tema.S(Olcu.Buton);
            }
            y += Tema.S(8);
            kalan = new DuzEtiket { AutoSize = false, Font = Tema.Yazi(Tema.Pt.Ikincil), ForeColor = Renk.Yazi2, BackColor = Renk.Yuzey, TextAlign = ContentAlignment.MiddleCenter, Bounds = new Rectangle(0, y, g, Tema.S(20)) };
            Icerik.Controls.Add(kalan);
            Boyutla(y + Tema.S(16));
            KalanYaz();

            var t2 = new System.Windows.Forms.Timer { Interval = 250 };
            t2.Tick += (s, e) =>
            {
                KalanYaz();
                if ((son - DateTime.Now).TotalSeconds <= 0) Bitir(-1); // süre doldu: gönderene "Cevap verilmedi" gider, "Reddedildi" değil
            };
            t2.Start();
            FormClosed += (s, e) => { t2.Dispose(); Bitir(-1); };
            Shown += (s, e) => SystemSounds.Asterisk.Play();
        }

        void KalanYaz()
        {
            var k = Math.Max(0, (int)Math.Ceiling((son - DateTime.Now).TotalSeconds));
            var m = "Yanıt vermek için " + k / 60 + ":" + (k % 60).ToString("00") + " kaldı";
            if (kalan.Text != m) kalan.Text = m;
            var renk = k <= 15 ? Renk.TuruncuKoyu : Renk.Yazi2; if (kalan.ForeColor != renk) kalan.ForeColor = renk;
        }

        void Bitir(int c)
        {
            if (bitti) return; bitti = true;
            try { cevap(c); } catch { }
            if (!IsDisposed && IsHandleCreated) BeginInvoke((Action)Close);
        }

        /// <summary>Açık gri kutuda dosya satırları: simge, ortadan kısalan ad, boyut; altta kaç dosya daha olduğu.</summary>
        class DosyaListesi : Control
        {
            readonly List<(string ad, string boyut)> d; readonly int fazla;
            static int SatirH => Tema.S(28);
            public DosyaListesi(List<(string, string)> d, int fazla)
            {
                this.d = d; this.fazla = fazla;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
                BackColor = Renk.Yuzey; Height = SatirH * d.Count + (fazla > 0 ? Tema.S(24) : 0) + Tema.S(8);
                AccessibleName = string.Join(", ", d.Select(x => x.Item1)) + (fazla > 0 ? " ve " + fazla + " dosya daha" : "");
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; Tema.Kaliteli(g); g.Clear(BackColor);
                Tema.Doldur(g, new RectangleF(0, 0, Width - 1, Height - 1), Tema.S(Olcu.KartYaricap), Renk.YanMenu);
                int y = Tema.S(4); var f = Tema.Yazi(Tema.Pt.Govde); var fs = Tema.Yazi(Tema.Pt.Ikincil); float x = Tema.S(38);
                foreach (var (ad, boyut) in d)
                {
                    float bw = boyut == "" ? 0 : Tema.Olc(g, boyut, fs) + Tema.S(2), sag = Width - Tema.S(12) - bw;
                    Tema.Ikon(g, Ik.Dosya, new RectangleF(Tema.S(12), y, Tema.S(16), SatirH), 16, Renk.Vurgu);
                    Tema.YaziCiz(g, Tema.OrtadanKisalt(g, ad, f, sag - x - Tema.S(10), 14), f, Renk.Yazi, new RectangleF(x, y, sag - x, SatirH));
                    if (boyut != "") Tema.YaziCiz(g, boyut, fs, Renk.Yazi2, new RectangleF(sag, y, bw, SatirH));
                    y += SatirH;
                }
                if (fazla > 0) Tema.YaziCiz(g, "ve " + fazla + " dosya daha", fs, Renk.Yazi2, new RectangleF(x, y, Width - x, Tema.S(22)));
            }
        }
    }

    /// <summary>
    /// "X size mesaj gönderdi" (B11): dosya kabul kartıyla aynı düzen. Açık gri kutuda mesaj, tam genişlikte "Yanıtla", altında kopyala ve kapat.
    /// Yanıtlanamayan mesajda ana düğme "Kopyala" olur.
    /// </summary>
    class MetinKarti : KoseKarti
    {
        PaylasKanali kanal;
        readonly string hedef;
        readonly bool yanitVar;
        bool yanitAcik, gidiyor, gitti;
        readonly int govdeAlt;
        readonly Giris giris; readonly Buton ana, kopyala, kapat; readonly DuzEtiket durum;
        /// <summary>Davranış denetimi: hizmete gidecek ileti buraya düşer.</summary>
        internal Func<string[], bool> OnizlemeKanali;

        public MetinKarti(string kimden, string metin, string hedef = "", bool yanitIzni = false, DateTime? zaman = null) : base(340)
        {
            this.hedef = hedef; Pay = 18; metin = metin ?? "";
            yanitVar = yanitIzni && hedef != "";
            var baslik = kimden + " size mesaj gönderdi"; Text = baslik; AccessibleName = baslik;
            int g = ClientSize.Width - 2 * Tema.S(Pay), y = 0;
            void Yazi_(string m, Font f, Color renk, int satir)
            {
                int h; using (var gr = CreateGraphics()) h = Math.Min(Tema.OlcYukseklik(gr, m, f, g), (int)Math.Ceiling(f.GetHeight(gr)) * satir) + Tema.S(2);
                Icerik.Controls.Add(new DuzEtiket { Text = m, Font = f, ForeColor = renk, AutoSize = false, UseMnemonic = false, AutoEllipsis = true, BackColor = Color.Transparent, Bounds = new Rectangle(0, y, g, h) });
                y += h;
            }
            Yazi_(baslik, Tema.YaziKalin(Tema.Pt.Baslik), Renk.Yazi, 2);
            var za = zaman ?? DateTime.Now; Yazi_((za.Date == DateTime.Today ? "Bugün" : za.ToString("d MMMM", Yonetici.Merkez.Tr)) + " " + za.ToString("HH:mm"), Tema.Yazi(Tema.Pt.Govde), Renk.Yazi2, 1);

            var mesaj = new MesajKutucugu(metin, g) { Location = new Point(0, y + Tema.S(8)) };
            Icerik.Controls.Add(mesaj); govdeAlt = mesaj.Bottom + Tema.S(12);

            giris = new Giris(false) { Ipucu = "Yanıtınızı yazın", Visible = false };
            Buton Dugme(string m, ButonTuru t) => new Buton(m, "", t);
            ana = Dugme(yanitVar ? "Yanıtla" : "Kopyala", ButonTuru.Birincil);
            kopyala = Dugme("Kopyala", ButonTuru.Ikincil); kopyala.Visible = yanitVar;
            kapat = Dugme("Kapat", ButonTuru.Ikincil);
            durum = new DuzEtiket { AutoSize = false, AutoEllipsis = true, UseMnemonic = false, Font = Tema.Yazi(Tema.Pt.Ikincil), ForeColor = Renk.Yazi2, BackColor = Renk.Yuzey, TextAlign = ContentAlignment.MiddleCenter, Visible = false };
            Icerik.Controls.AddRange(new Control[] { giris, ana, kopyala, kapat, durum });
            Yerles();

            Action<Buton> kopyalaIs = b => { try { Clipboard.SetText(metin); b.Text = "Kopyalandı"; b.Ikon = Ik.Tik; } catch { } };
            kopyala.Click += (s, e) => kopyalaIs(kopyala);
            kapat.Click += (s, e) => Close();
            ana.Click += (s, e) => { if (!yanitVar) kopyalaIs(ana); else if (yanitAcik) YanitGonder(); else YanitAc(); };
            giris.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; YanitGonder(); } };
            Shown += (s, e) => { ana.Focus(); SystemSounds.Asterisk.Play(); };
            FormClosed += (s, e) => { try { kanal?.Dispose(); } catch { } };
        }

        /// <summary>Mesajın altını yukarıdan aşağı dizer ve kartı içeriğe göre boyutlar.</summary>
        void Yerles()
        {
            int g = ClientSize.Width - 2 * Tema.S(Pay), y = govdeAlt, ara = Tema.S(7);
            if (gitti) { durum.SetBounds(0, y, g, Tema.S(20)); y += Tema.S(20); }
            else
            {
                if (yanitAcik) { giris.SetBounds(0, y, g, Tema.S(30)); y += Tema.S(30) + ara; }
                ana.SetBounds(0, y, g, Tema.S(32)); y += Tema.S(32) + ara;
                int bw = yanitVar ? (g - ara) / 2 : g;
                kopyala.SetBounds(0, y, bw, Tema.S(Olcu.Buton)); kapat.SetBounds(g - bw, y, bw, Tema.S(Olcu.Buton)); y += Tema.S(Olcu.Buton);
                if (Tema.KendiGorunur(durum)) { y += ara; durum.SetBounds(0, y, g, Tema.S(20)); y += Tema.S(20); }
            }
            Boyutla(y); Diz();
        }

        void Durum(string m, Color renk) { durum.Text = m; durum.ForeColor = renk; durum.Visible = m != ""; }

        void YanitAc()
        {
            yanitAcik = true; giris.Visible = true; ana.Text = "Gönder"; ana.Ikon = Ik.GonderOk;
            Yerles(); Activate(); giris.Focus();
        }

        void YanitGonder()
        {
            var t = giris.Text.Trim();
            if (gidiyor || gitti) return;
            if (t == "") { giris.Focus(); return; }
            gidiyor = true; giris.Enabled = false; ana.Enabled = false; ana.Text = "Gönderiliyor…"; Durum("", Renk.Yazi2); Yerles();
            if (OnizlemeKanali == null && kanal == null)
            {
                kanal = new PaylasKanali();
                kanal.Geldi += a => { try { BeginInvoke((Action)(() => KanalGeldi(a))); } catch { } };
                if (!kanal.Baglan()) { kanal = null; Hata("Sem Ajan hizmetine ulaşılamadı"); return; }
            }
            var ileti = new[] { "GONDER", hedef, "", t };
            if (!(OnizlemeKanali != null ? OnizlemeKanali(ileti) : kanal.Gonder(ileti))) { kanal?.Dispose(); kanal = null; Hata("Sem Ajan hizmetine ulaşılamadı"); }
        }

        internal void KanalGeldi(params string[] a)
        {
            if (a[0] == "KOPTU" && gidiyor) { kanal = null; Hata("Bağlantı koptu"); }
            if (a[0] != "BITTI" || a.Length < 3) return;
            if (a[2] != "1") { Hata(a.Length > 3 ? a[3] : "Gönderilemedi"); return; }
            gidiyor = false; gitti = true;
            foreach (var c in new Control[] { giris, ana, kopyala, kapat }) c.Visible = false;
            Durum("Yanıt gönderildi", Renk.YesilKoyu); Yerles();
            var z = new System.Windows.Forms.Timer { Interval = 2500 }; z.Tick += (s, e) => { z.Dispose(); Close(); }; z.Start();
        }

        void Hata(string m) { gidiyor = false; giris.Enabled = true; ana.Enabled = true; ana.Text = "Gönder"; Durum(m, Renk.HataKoyu); Yerles(); giris.Focus(); }

        /// <summary>Açık gri kutuda seçilip kopyalanabilen mesaj; 8 satırdan uzunsa kutunun içinde kayar.</summary>
        class MesajKutucugu : Panel
        {
            public MesajKutucugu(string metin, int w)
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
                BackColor = Renk.Yuzey; int px = Tema.S(12), py = Tema.S(10); var f = Tema.Yazi(Tema.Pt.Okuma);
                var kutu = new TextBox
                {
                    Text = metin.Replace("\r\n", "\n").Replace("\n", "\r\n"), ReadOnly = true, Multiline = true, BorderStyle = BorderStyle.None, AccessibleName = "Mesaj",
                    BackColor = Renk.YanMenu, ForeColor = Renk.Yazi, Font = f, ScrollBars = ScrollBars.None, TabStop = false,
                };
                // Satır sayısını metin kutusunun kendisi söyler: ayrı ölçü %125 ve %150'de bir satır eksik ya da fazla sayıyordu
                int satirH = TextRenderer.MeasureText("Ağy", f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Height;
                kutu.SetBounds(px, py, w - 2 * px, satirH * 9); kutu.CreateControl(); var _ = kutu.Handle;
                int satir = kutu.GetLineFromCharIndex(kutu.TextLength) + 1; if (satir > 8) kutu.ScrollBars = ScrollBars.Vertical;
                kutu.Height = Math.Min(8, satir) * satirH + Tema.S(2);
                Size = new Size(w, kutu.Height + 2 * py);
                if (satir <= 8) { Controls.Add(kutu); return; }
                var sar = InceKaydirma.Sar(kutu, Tema.S(14)); sar.TabStop = false; sar.SetBounds(px, py, w - px - Tema.S(4), kutu.Height); Controls.Add(sar);
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                Tema.Kaliteli(e.Graphics); e.Graphics.Clear(BackColor);
                Tema.Doldur(e.Graphics, new RectangleF(0, 0, Width - 1, Height - 1), Tema.S(Olcu.KartYaricap), Renk.YanMenu);
            }
        }
    }

    /// <summary>Telefondan gelen dosyaları yazıcıya gönderir (fotoğraf ve PDF; diğerleri Windows'un "yazdır" komutuyla).</summary>
    static class Yazdirici
    {
        public static string YaziciBul()
        {
            var l = PrinterSettings.InstalledPrinters.Cast<string>().ToList();
            return l.FirstOrDefault(x => x.Contains("1643")) ?? l.FirstOrDefault(x => x.IndexOf("Canon", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? new PrinterSettings().PrinterName;
        }

        static readonly string[] Resim = { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff" };

        /// <summary>Dosyayı yazdırır; olmazsa hata mesajı döndürür.</summary>
        public static string Yazdir(string yol)
        {
            var uz = Path.GetExtension(yol).ToLowerInvariant();
            var sayfalar = new List<Image>();
            try
            {
                if (Resim.Contains(uz)) sayfalar.Add(Image.FromFile(yol));
                else if (uz == ".pdf")
                {
                    try { sayfalar.AddRange(PdfSayfalari(yol)); }
                    catch (Exception e) { Gunluk.Yaz("PDF çizilemedi: " + e.Message); return KabukYazdir(yol); }
                }
                else return KabukYazdir(yol);
                if (sayfalar.Count == 0) return "Dosyada sayfa yok";
                int i = 0;
                using (var pd = new PrintDocument())
                {
                    pd.PrinterSettings.PrinterName = YaziciBul();
                    pd.DocumentName = "Sem - " + Path.GetFileName(yol);
                    pd.PrintController = new StandardPrintController(); // "yazdırılıyor" penceresi çıkmasın
                    pd.OriginAtMargins = false;
                    pd.DefaultPageSettings.Margins = new Margins(0, 0, 0, 0);
                    pd.QueryPageSettings += (s, e) => { var im = sayfalar[i]; e.PageSettings.Landscape = im.Width > im.Height * 1.05; };
                    pd.PrintPage += (s, e) =>
                    {
                        var im = sayfalar[i];
                        // Kenar boşluğu (MarginBounds = 2,5 cm) yerine yazıcının basabildiği alanın tamamı: sayfa tam dolar
                        // (PDF'in kendi kenar boşluğu zaten var). Çizim başlangıcı yazıcının basılabilir alanının köşesidir.
                        var pa = e.PageSettings.PrintableArea;
                        float aw = e.PageSettings.Landscape ? pa.Height : pa.Width, ah = e.PageSettings.Landscape ? pa.Width : pa.Height;
                        if (aw < 100 || ah < 100) { aw = e.PageBounds.Width - 30; ah = e.PageBounds.Height - 30; }
                        float pay = 6; aw -= pay * 2; ah -= pay * 2; // ~1,5 mm: yazıcı kenarı kesmesin
                        float o = Math.Min(aw / im.Width, ah / im.Height);
                        float w = im.Width * o, h = im.Height * o;
                        e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        e.Graphics.DrawImage(im, pay + (aw - w) / 2, pay + (ah - h) / 2, w, h);
                        i++;
                        e.HasMorePages = i < sayfalar.Count;
                    };
                    pd.Print();
                }
                return null;
            }
            catch (Exception e) { return e.Message; }
            finally { foreach (var s in sayfalar) s.Dispose(); }
        }

        static string KabukYazdir(string yol)
        {
            try
            {
                var p = Process.Start(new ProcessStartInfo(yol) { Verb = "print", UseShellExecute = true, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden });
                return null;
            }
            catch { return "Bu dosya türü yazdırılamıyor (" + Path.GetExtension(yol) + "). PDF ya da fotoğraf gönderin."; }
        }

        // ---------------------------------------------------------------- PDF: Windows'un yerleşik PDF çizicisi (Windows.Data.Pdf)
        const string WinRT = ", ContentType=WindowsRuntime";
        static Type T(string ad, string derleme) => Type.GetType(ad + ", " + derleme + WinRT, true);
        static readonly Type Uzanti = Type.GetType("System.WindowsRuntimeSystemExtensions, System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089", true);
        static readonly Type AkisUzanti = Type.GetType("System.IO.WindowsRuntimeStreamExtensions, System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089", true);

        static object Bekle(object islem, Type donus)
        {
            if (donus.IsGenericType)
            {
                var sonucTur = donus.GetGenericArguments()[0];
                var m = Uzanti.GetMethods().First(x => x.Name == "AsTask" && x.IsGenericMethod && x.GetParameters().Length == 1
                    && x.GetParameters()[0].ParameterType.Name.StartsWith("IAsyncOperation`")).MakeGenericMethod(sonucTur);
                var t = (Task)m.Invoke(null, new[] { islem });
                t.Wait(60000);
                return t.GetType().GetProperty("Result").GetValue(t);
            }
            var ma = Uzanti.GetMethods().First(x => x.Name == "AsTask" && !x.IsGenericMethod && x.GetParameters().Length == 1 && x.GetParameters()[0].ParameterType.Name == "IAsyncAction");
            ((Task)ma.Invoke(null, new[] { islem })).Wait(60000);
            return null;
        }

        static object Cagir(Type tur, object nesne, string ad, params object[] arg)
        {
            var m = tur.GetMethods().First(x => x.Name == ad && x.GetParameters().Length == arg.Length);
            var r = m.Invoke(nesne, arg);
            return m.ReturnType.Name.StartsWith("IAsync") ? Bekle(r, m.ReturnType) : r;
        }

        // Süreç bir sayfa çizilirken kapanırsa sistemde asılı kalıyor: çıkışta o anki sayfa beklenir (en çok 2 sn), kalan sayfalar çizilmez
        // PDF çizilince süreç ekran sürücüsünü yükler; sürücü (AMD Vega'da görüldü) olağan kapanışta kilitleniyor ve süreç bilgisayar kapanana dek kalıyordu.
        // Pencereler kapanıp kayıtlar yazıldıktan sonra, en son adımda süreç doğrudan sonlandırılır.
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr surec, uint kod);
        static volatile bool cizildi;
        static int cizen; static volatile bool kapaniyor;
        static Yazdirici()
        {
            AppDomain.CurrentDomain.ProcessExit += (s, e) => { kapaniyor = true; for (int i = 0; i < 100 && Volatile.Read(ref cizen) > 0; i++) Thread.Sleep(20); if (cizildi) TerminateProcess(new IntPtr(-1), (uint)Environment.ExitCode); };
        }

        internal static List<Image> PdfSayfalari(string yol, int uzunKenar = 2480, int enCok = 50)
        {
            Interlocked.Increment(ref cizen);
            try { return PdfCiz(yol, uzunKenar, enCok); } finally { Interlocked.Decrement(ref cizen); }
        }

        static List<Image> PdfCiz(string yol, int uzunKenar, int enCok)
        {
            var tDosya = T("Windows.Storage.StorageFile", "Windows.Storage");
            var tPdf = T("Windows.Data.Pdf.PdfDocument", "Windows.Data.Pdf");
            var tSecenek = T("Windows.Data.Pdf.PdfPageRenderOptions", "Windows.Data.Pdf");
            var tBellek = T("Windows.Storage.Streams.InMemoryRandomAccessStream", "Windows.Storage.Streams");
            var dosya = Cagir(tDosya, null, "GetFileFromPathAsync", Path.GetFullPath(yol));
            var belge = Cagir(tPdf, null, "LoadFromFileAsync", dosya);
            uint adet = (uint)tPdf.GetProperty("PageCount").GetValue(belge);
            var sonuc = new List<Image>();
            for (uint i = 0; i < Math.Min(adet, (uint)enCok) && !kapaniyor; i++)
            {
                var sayfa = tPdf.GetMethod("GetPage").Invoke(belge, new object[] { i });
                var tSayfa = sayfa.GetType();
                var boyut = tSayfa.GetProperty("Size").GetValue(sayfa); // Windows.Foundation.Size (DIP)
                double gen = Convert.ToDouble(boyut.GetType().GetProperty("Width").GetValue(boyut));
                double yuk = Convert.ToDouble(boyut.GetType().GetProperty("Height").GetValue(boyut));
                var sec = Activator.CreateInstance(tSecenek);
                double olcek = uzunKenar / Math.Max(gen, yuk); // varsayılan: uzun kenar ~300 dpi A4
                tSecenek.GetProperty("DestinationWidth").SetValue(sec, (uint)Math.Round(gen * olcek));
                tSecenek.GetProperty("DestinationHeight").SetValue(sec, (uint)Math.Round(yuk * olcek));
                var akis = Activator.CreateInstance(tBellek);
                var render = tSayfa.GetMethods().First(x => x.Name == "RenderToStreamAsync" && x.GetParameters().Length == 2);
                cizildi = true; Bekle(render.Invoke(sayfa, new[] { akis, sec }), render.ReturnType);
                var asStream = AkisUzanti.GetMethods().First(x => x.Name == "AsStream" && x.GetParameters().Length == 1 && x.GetParameters()[0].ParameterType.Name == "IRandomAccessStream");
                using (var s = (Stream)asStream.Invoke(null, new[] { akis }))
                {
                    s.Position = 0;
                    var ms = new MemoryStream(); s.CopyTo(ms); ms.Position = 0;
                    sonuc.Add(Image.FromStream(ms));
                }
                Birak(sayfa); Birak(sec); Birak(akis);
            }
            Birak(belge); Birak(dosya);
            // WinRT nesneleri çöp toplayıcıya kalırsa süreç kapanırken çöküyor ya da sistemde asılı kalıyordu
            GC.Collect(); GC.WaitForPendingFinalizers();
            return sonuc;
        }
        static void Birak(object o)
        {
            try { (o as IDisposable)?.Dispose(); } catch { }
            try { if (o != null && System.Runtime.InteropServices.Marshal.IsComObject(o)) System.Runtime.InteropServices.Marshal.FinalReleaseComObject(o); } catch { }
        }
    }

    // ==================================================================== Sem Paylaş penceresi (/paylas)

    /// <summary>Hizmetle konuşan yerel kanal (SemAjanPaylas).</summary>
    class PaylasKanali : IDisposable
    {
        NamedPipeClientStream p; StreamWriter yaz;
        public event Action<string[]> Geldi;

        public bool Baglan()
        {
            if (Yalitim.Etkin) return false;
            try
            {
                // Hizmet dosyaları bu kullanıcının kimliğiyle açar (bürünme izni gerekir)
                p = new NamedPipeClientStream(".", Sabitler.PaylasPipe, PipeDirection.InOut, PipeOptions.Asynchronous, System.Security.Principal.TokenImpersonationLevel.Impersonation);
                p.Connect(3000);
                // Kimliğimize bürünebilecek sunucu yalnız Sem hizmeti olabilir (hizmet dururken açılan sahte boruya bağlanılmaz)
                if (!Yerel.BoruSunucusuHizmetMi(p)) { p.Dispose(); p = null; return false; }
                yaz = new StreamWriter(p, new UTF8Encoding(false)) { AutoFlush = true };
                var oku = new StreamReader(p, new UTF8Encoding(false));
                new Thread(() =>
                {
                    try { string s; while ((s = oku.ReadLine()) != null) Geldi?.Invoke(EkranHatti.Coz(s)); } catch { }
                    Geldi?.Invoke(new[] { "KOPTU" });
                }) { IsBackground = true }.Start();
                return true;
            }
            catch { return false; }
        }

        /// <summary>İletiyi hizmete yazar; bağlantı yoksa false.</summary>
        public bool Gonder(params string[] a) { try { lock (this) { if (yaz == null) return false; yaz.WriteLine(EkranHatti.Paketle(a)); return true; } } catch { return false; } }
        public void Dispose() { try { p?.Dispose(); } catch { } }
    }
}
