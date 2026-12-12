using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Media;
using System.Windows.Forms;
using Sem.Arayuz;

namespace Sem.Ajan
{
    /// <summary>
    /// Duyuru (B14): ekranın tamamı bulanıklaşıp kararır, ortada logolu bir kart çıkar ("DUYURU", saat, başlık, metin, Tamam).
    /// Uzun metin kart içinde ince çubukla kaydırılır. "Tamam"a ya da Enter'a basılınca kapanır.
    /// </summary>
    class DuyuruForm : Form
    {
        public DuyuruForm(string metin, string baslik, Action okundu = null) : this(metin, baslik, okundu, Screen.PrimaryScreen.Bounds, null) { }

        /// <summary>arka: bulanıklaştırılacak ekran görüntüsü (önizleme); null ise ekrandan alınır.</summary>
        internal DuyuruForm(string metin, string baslik, Action okundu, Rectangle ekran, Bitmap arka)
        {
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; TopMost = true; ShowInTaskbar = true;
            Text = "Sem Duyuru"; KeyPreview = true; DoubleBuffered = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            Bounds = ekran;
            metin = metin ?? "";
            if (string.IsNullOrWhiteSpace(baslik)) baslik = "Duyuru";

            // Kart ölçüleri: 600 px genişlik, 32 px iç boşluk
            int kg = Math.Min(Tema.S(600), ekran.Width - Tema.S(40)), pay = Tema.S(32), ic = kg - 2 * pay;
            var metinFont = Tema.Yazi(11.25f);
            var baslikFont = Tema.YaziKalin(16.5f);
            int metinY, baslikY;
            using (var g = CreateGraphics()) { metinY = Tema.OlcYukseklik(g, metin, metinFont, ic) + Tema.S(4); baslikY = Tema.OlcYukseklik(g, baslik, baslikFont, ic) + Tema.S(2); }
            int maksMetin = (int)(ekran.Height * 0.5);
            // Uzun metin kesilmez: kart en fazla ekranın yarısı kadar metin alanı kaplar, kalanı kaydırılarak okunur
            bool kaydir = metinY > maksMetin;
            metinY = Math.Min(metinY, maksMetin);
            int ustY = Tema.S(40), dugmeH = Tema.S(36);
            int ky = pay + ustY + Tema.S(20) + baslikY + Tema.S(8) + metinY + Tema.S(24) + dugmeH + pay;
            var kart = new Rectangle((ekran.Width - kg) / 2, (ekran.Height - ky) / 2, kg, ky);

            var zemin = new Bitmap(ekran.Width, ekran.Height);
            using (var g = Graphics.FromImage(zemin))
            {
                Tema.Kaliteli(g);
                try
                {
                    var ham = arka ?? new Bitmap(ekran.Width, ekran.Height);
                    try
                    {
                        if (arka == null) using (var hg = Graphics.FromImage(ham)) hg.CopyFromScreen(ekran.Location, Point.Empty, ekran.Size);
                        // Kademeli küçült-büyüt: yumuşak bir bulanıklık verir
                        Bitmap kaynak = ham;
                        foreach (int bol in new[] { 4, 12, 24, 12, 4 })
                        {
                            var hedef = new Bitmap(Math.Max(1, ekran.Width / bol), Math.Max(1, ekran.Height / bol));
                            using (var hg2 = Graphics.FromImage(hedef))
                            {
                                hg2.InterpolationMode = InterpolationMode.HighQualityBilinear;
                                hg2.PixelOffsetMode = PixelOffsetMode.HighQuality;
                                hg2.DrawImage(kaynak, new Rectangle(0, 0, hedef.Width, hedef.Height));
                            }
                            if (kaynak != ham) kaynak.Dispose();
                            kaynak = hedef;
                        }
                        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        g.DrawImage(kaynak, new Rectangle(-Tema.S(4), -Tema.S(4), ekran.Width + Tema.S(8), ekran.Height + Tema.S(8)));
                        kaynak.Dispose();
                    }
                    finally { if (arka == null) ham.Dispose(); }
                }
                catch { g.Clear(Color.FromArgb(60, 64, 70)); }
                using (var b = new SolidBrush(Color.FromArgb(110, 20, 20, 24))) g.FillRectangle(b, 0, 0, ekran.Width, ekran.Height);

                // Tek yumuşak gölge ve kart
                for (int i = 8; i >= 1; i--)
                    using (var p = Tema.Yuvarlak(new RectangleF(kart.X - i * 2, kart.Y - i * 2 + Tema.S(10), kart.Width + i * 4, kart.Height + i * 4), Tema.S(14) + i * 2))
                    using (var b = new SolidBrush(Color.FromArgb(5, 0, 0, 0))) g.FillPath(b, p);
                Tema.Doldur(g, kart, Tema.S(14), Renk.Yuzey);

                int x = kart.X + pay, y = kart.Y + pay;
                using (var logo = Tema.Logo()) if (logo != null) g.DrawImage(logo, new Rectangle(x, y, ustY, ustY));
                Tema.YaziCiz(g, "DUYURU", Tema.YaziKalin(Tema.Pt.Etiket), Renk.Mavi, new RectangleF(x + ustY + Tema.S(12), y + Tema.S(1), ic, Tema.S(18)));
                Tema.YaziCiz(g, "Yönetim  ·  " + DateTime.Now.ToString("dd.MM.yyyy HH:mm"), Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(x + ustY + Tema.S(12), y + Tema.S(20), ic, Tema.S(18)));
                y += ustY + Tema.S(20);
                Tema.YaziCiz(g, baslik, baslikFont, Renk.Yazi, new RectangleF(x, y, ic, baslikY), StringAlignment.Near, StringAlignment.Near, false);
                y += baslikY + Tema.S(8);
                if (!kaydir) Tema.YaziCiz(g, metin, metinFont, Renk.Yazi, new RectangleF(x, y, ic, metinY), StringAlignment.Near, StringAlignment.Near, false);
            }
            BackgroundImage = zemin; BackgroundImageLayout = ImageLayout.None;
            if (kaydir)
            {
                var panel = new Panel { AutoScroll = true, BackColor = Renk.Yuzey };
                var yazi = new Label { Text = metin, AutoSize = true, MaximumSize = new Size(ic - Tema.S(16), 0), Font = metinFont, ForeColor = Renk.Yazi, BackColor = Renk.Yuzey, UseMnemonic = false };
                panel.Controls.Add(yazi);
                var kutu = InceKaydirma.Sar(panel);
                kutu.SetBounds(kart.X + pay, kart.Y + pay + ustY + Tema.S(20) + baslikY + Tema.S(8), ic, metinY);
                Controls.Add(kutu);
            }

            var tamam = new Buton("Tamam", "", ButonTuru.Birincil) { Height = dugmeH, Width = Tema.S(120) };
            tamam.Location = new Point(kart.Right - pay - tamam.Width, kart.Bottom - pay - tamam.Height);
            bool bitti = false;
            Action kapat = () => { if (bitti) return; bitti = true; try { okundu?.Invoke(); } catch { } Close(); };
            tamam.Click += (s, e) => kapat();
            Controls.Add(tamam);
            AcceptButton = null;
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) kapat(); };
            Shown += (s, e) => { Activate(); tamam.Focus(); SystemSounds.Asterisk.Play(); };
            FormClosed += (s, e) => zemin.Dispose();
        }
    }

    /// <summary>
    /// Kapanma uyarısı (B12): kırmızı güç simgesi, başlık, büyük geri sayım, ince ilerleme çubuğu; altta "N dk ertele" ve kalan hak,
    /// sağda "Bugün kapanmasın (yönetici)" bağlantısı (tıklanınca şifre satırı açılır).
    /// </summary>
    class UyariForm : ModernForm
    {
        readonly Ekran ekran;
        readonly DateTime hedef;
        double toplamSn;
        readonly Sayac sayac;
        readonly Timer t;
        readonly Panel sifrePanel;
        readonly Giris sifre;
        readonly Label hata;

        public UyariForm(Ekran ekran, int kalanSn, int erteleHak, int erteleDk, string neden, bool elle = false) : base(null, 520, 300, false)
        {
            this.ekran = ekran;
            hedef = DateTime.Now.AddSeconds(kalanSn); toplamSn = Math.Max(1, kalanSn);
            bool yeniden = (neden ?? "").IndexOf("yeniden başlat", StringComparison.OrdinalIgnoreCase) >= 0;
            Text = "Sem - Bilgisayar " + (yeniden ? "yeniden başlıyor" : "kapanıyor"); TopMost = true; ShowInTaskbar = true; StartPosition = FormStartPosition.CenterScreen;
            SabitBoyut = true;
            int p = Tema.S(28);
            Icerik.SetBounds(p, p, ClientSize.Width - 2 * p, ClientSize.Height - 2 * p);
            Icerik.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            int g = Icerik.Width;

            var ust = new UstBilgi(yeniden ? Ik.Yenile : Ik.Guc, "Bilgisayar " + (yeniden ? "yeniden başlıyor" : "kapanıyor"),
                (neden ?? "").Trim() + " Açık çalışmalarınızı kaydedin.") { Width = g };
            ust.Boyutla();
            sayac = new Sayac { Location = new Point(0, ust.Bottom + Tema.S(16)), Size = new Size(g, Tema.S(64)) };
            Icerik.Controls.Add(ust); Icerik.Controls.Add(sayac);
            int y = sayac.Bottom + Tema.S(20);

            bool satir = false;
            if (erteleHak > 0)
            {
                var ertele = new Buton(erteleDk + " dk ertele", "", ButonTuru.Birincil) { Location = new Point(0, y) };
                ertele.Width = Math.Max(ertele.Width, Tema.S(110));
                ertele.Click += (s, e) => { ekran.Gonder("ERTELE"); Close(); };
                var hak = new Label { Text = erteleHak == 1 ? "Son erteleme hakkı" : erteleHak + " erteleme hakkı kaldı", AutoSize = false, Font = Tema.Yazi(Tema.Pt.Ikincil), ForeColor = Renk.Yazi2, BackColor = Renk.Zemin, TextAlign = ContentAlignment.MiddleLeft };
                using (var gr = CreateGraphics()) hak.SetBounds(ertele.Right + Tema.S(12), y, (int)Math.Ceiling(Tema.Olc(gr, hak.Text, hak.Font)) + Tema.S(6), ertele.Height);
                Icerik.Controls.Add(ertele); Icerik.Controls.Add(hak);
                satir = true;
            }

            // Yöneticinin elle verdiği kapatma/yeniden başlatmada gösterilmez (yalnız otomatik kapanma için)
            var yonetici = new Buton("Bugün kapanmasın (yönetici)", "", ButonTuru.Sade) { Font = Tema.Yazi(Tema.Pt.Ikincil), ForeColorOzel = Renk.Mavi, Visible = !elle };
            yonetici.BoyutAyarla(); yonetici.Location = new Point(g - yonetici.Width, y);
            Icerik.Controls.Add(yonetici);
            if (!elle) satir = true;
            if (satir) y += Tema.S(Olcu.Buton);

            sifrePanel = new Panel { Location = new Point(0, y + Tema.S(16)), Size = new Size(g, Tema.S(Olcu.Buton + 26)), Visible = false, BackColor = Renk.Zemin };
            sifre = new Giris(true) { Width = g - Tema.S(108), Location = new Point(0, 0), Ipucu = "Yönetici şifresi" };
            var onay = new Buton("Onayla", "", ButonTuru.Birincil) { Location = new Point(g - Tema.S(100), 0), Width = Tema.S(100) };
            hata = new Label { AutoSize = false, Font = Tema.Yazi(Tema.Pt.Ikincil), ForeColor = Renk.HataKoyu, BackColor = Renk.Zemin, TextAlign = ContentAlignment.MiddleLeft };
            hata.SetBounds(0, Tema.S(Olcu.Buton + 4), g, Tema.S(20));
            sifrePanel.Controls.AddRange(new Control[] { sifre, onay, hata });
            Icerik.Controls.Add(sifrePanel);
            Icerik.Height = y; ClientSize = new Size(ClientSize.Width, y + 2 * p);

            yonetici.Click += (s, e) =>
            {
                if (sifrePanel.Visible) { sifre.Focus(); return; }
                sifrePanel.Visible = true;
                int ek = sifrePanel.Height + Tema.S(16);
                Icerik.Height += ek; Height += ek; Top -= ek / 2;
                sifre.Focus();
            };
            EventHandler gonder = (s, e) => { if (sifre.Text != "") { hata.Text = "Kontrol ediliyor…"; hata.ForeColor = Renk.Yazi2; ekran.Gonder("IPTAL", sifre.Text); } };
            onay.Click += gonder;
            sifre.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; gonder(s, e); } };

            t = new Timer { Interval = 250 };
            t.Tick += (s, e) => Guncelle();
            t.Start();
            Guncelle();
            Shown += (s, e) => { Activate(); SystemSounds.Exclamation.Play(); };
            FormClosed += (s, e) => t.Dispose();
        }

        /// <summary>Önizleme: şifre satırını açık gösterir.</summary>
        internal void OnizlemeSifre(string hataMetni)
        {
            sifrePanel.Visible = true; int ek = sifrePanel.Height + Tema.S(16);
            Icerik.Height += ek; Height += ek; hata.Text = hataMetni;
        }

        /// <summary>Önizleme: uyarının toplam süresi (çubuğun dolu kısmı için).</summary>
        internal void OnizlemeToplam(int sn) { toplamSn = sn; Guncelle(); }

        void Guncelle()
        {
            var k = hedef - DateTime.Now;
            if (k < TimeSpan.Zero) k = TimeSpan.Zero;
            sayac.Oran = (float)(1 - k.TotalSeconds / toplamSn); // geçen süre: çubuk kapanmaya doğru dolar
            sayac.Metin = k.TotalSeconds <= 0 ? "Kapanıyor…" : string.Format("{0}:{1:00}", (int)k.TotalMinutes, k.Seconds);
            sayac.Invalidate();
            if (!TopMost) TopMost = true;
        }

        /// <summary>sonuc: "1" doğru, "0" yanlış, "2" çok fazla yanlış deneme (dk: kalan kilit süresi)</summary>
        public void IptalSonucu(string sonuc, string dk = "")
        {
            hata.ForeColor = Renk.HataKoyu;
            if (sonuc == "1") { Close(); new BildirimForm("Kapanma iptal edildi", "Bu bilgisayar bugün otomatik kapanmayacak.", Ik.TikDaire, Renk.Yesil).Show(); }
            else if (sonuc == "2") { hata.Text = "Çok fazla yanlış deneme. " + (dk != "" ? dk : "5") + " dakika bekleyin."; sifre.Text = ""; }
            else { hata.Text = "Şifre yanlış, tekrar deneyin."; sifre.Text = ""; sifre.Focus(); }
        }

        /// <summary>Büyük geri sayım ve altında kırmızı ince çubuk (geçen süre).</summary>
        class Sayac : Control
        {
            public float Oran = 1; public string Metin = "";
            public Sayac() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true); BackColor = Renk.Zemin; }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; Tema.Kaliteli(g); g.Clear(BackColor);
                Tema.YaziCiz(g, Metin, Tema.YaziKalin(30f), Renk.Yazi, new RectangleF(-Tema.S(2), 0, Width, Height - Tema.S(12)));
                Tema.Ilerleme(g, new RectangleF(0, Height - Tema.S(4), Width, Tema.S(4)), Math.Max(0, Math.Min(1, Oran)), Renk.Hata);
            }
        }
    }

    /// <summary>Pencere üstü: renkli ikon karesi (40 px), yanında başlık ve gri açıklama (en çok 2 satır).</summary>
    class UstBilgi : Control
    {
        readonly string ikon, baslik, aciklama; readonly Color ton;
        public UstBilgi(string ikon, string baslik, string aciklama, Color? ton = null)
        {
            this.ikon = ikon; this.baslik = baslik; this.aciklama = aciklama ?? ""; this.ton = ton ?? Renk.Hata;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Renk.Zemin; Height = Tema.S(44);
        }
        int AciklamaH(Graphics g) => Math.Min(Tema.OlcYukseklik(g, aciklama, Tema.Yazi(Tema.Pt.Govde), Width - Tema.S(56)), (int)Math.Ceiling(Tema.Yazi(Tema.Pt.Govde).GetHeight(g) * 2)) + Tema.S(2);
        public void Boyutla() { using (var g = CreateGraphics()) Height = Math.Max(Tema.S(44), Tema.S(24) + AciklamaH(g)); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g); g.Clear(BackColor);
            var r = new RectangleF(0, 0, Tema.S(44), Tema.S(44));
            Tema.Doldur(g, r, Tema.S(10), Renk.Ton(ton, 0.12));
            Tema.Ikon(g, ikon, r, 20, ton, 1.8f);
            Tema.YaziCiz(g, baslik, Tema.YaziKalin(Tema.Pt.Baslik), Renk.Yazi, new RectangleF(Tema.S(58), 0, Width - Tema.S(58), Tema.S(22)));
            Tema.YaziCiz(g, aciklama, Tema.Yazi(Tema.Pt.Govde), Renk.Yazi2, new RectangleF(Tema.S(58), Tema.S(24), Width - Tema.S(58), AciklamaH(g)), StringAlignment.Near, StringAlignment.Near, false);
        }
    }

    /// <summary>Sağ altta birkaç saniye görünüp kaybolan bildirim kartı (köşe kartlarıyla aynı görünüm; tıklanınca işlem yapar).</summary>
    class BildirimForm : KoseKarti
    {
        public BildirimForm(string baslik, string metin, string ikon = Ik.Zil, Color? renk = null, Action tikla = null)
        {
            UstIkon = ikon; UstTon = renk ?? Renk.Mavi; UstBaslik = baslik;
            int y = Aciklama(metin, Tema.S(20), 5);
            Boyutla(Math.Max(Tema.S(32), y));
            foreach (Control c in new List<Control> { this, Icerik }.Concat(Icerik.Controls.Cast<Control>()))
            { c.Click += (s, e) => { try { tikla?.Invoke(); } catch { } Close(); }; if (tikla != null) c.Cursor = Cursors.Hand; }
            var t = new Timer { Interval = 9000 };
            t.Tick += (s, e) => { t.Dispose(); Close(); };
            t.Start();
        }
    }

    /// <summary>Öğretmenin "Sorun bildir" penceresi (B13): kısa not + isteğe bağlı ekran görüntüsü yönetim paneline gider.</summary>
    class SorunForm : ModernForm
    {
        public static SorunForm Acik;
        readonly Ekran ekran;
        readonly string resim;
        readonly Giris not;
        readonly Anahtar ekle;
        readonly Buton gonder;
        readonly Label durum;
        readonly Image kucukResim;
        readonly string kimlik = Guid.NewGuid().ToString("N"); // tekrar denemede aynı bildirim ikinci kez kaydedilmesin
        Timer bekle;

        public SorunForm(Ekran ekran, string resim) : base("Sorun bildir", 440, 330)
        {
            this.ekran = ekran; this.resim = resim ?? "";
            TopMost = true; ShowInTaskbar = true; StartPosition = FormStartPosition.CenterScreen;
            int g = Icerik.Width;
            not = new Giris(false, true) { Location = new Point(0, 0), Size = new Size(g, Tema.S(110)), Ipucu = "Örn: Yazıcı kâğıt sıkıştı diyor" };
            try { if (this.resim != "") using (var ms = new MemoryStream(Convert.FromBase64String(this.resim))) using (var r = Image.FromStream(ms)) kucukResim = new Bitmap(r, Tema.S(128), Math.Max(1, Tema.S(128) * r.Height / Math.Max(1, r.Width))); } catch { }
            var onizleme = new Panel { Location = new Point(0, Tema.S(124)), Size = Tema.S(64, 40), BackColor = Renk.Zemin, Visible = kucukResim != null };
            onizleme.Paint += (s, e) =>
            {
                var gr = e.Graphics; Tema.Kaliteli(gr);
                var r = new RectangleF(0, 0, onizleme.Width - 1, onizleme.Height - 1);
                using (var p = Tema.Yuvarlak(r, Tema.S(6)))
                {
                    var eski = gr.Clip; gr.SetClip(p, CombineMode.Intersect);
                    if (kucukResim != null) gr.DrawImage(kucukResim, new RectangleF(0, 0, onizleme.Width, onizleme.Width * kucukResim.Height / (float)kucukResim.Width));
                    gr.Clip = eski;
                    using (var pen = new Pen(Renk.Cizgi)) gr.DrawPath(pen, p);
                }
            };
            int ax = kucukResim != null ? Tema.S(78) : 0;
            ekle = new Anahtar("Ekran görüntüsünü ekle") { Location = new Point(ax, Tema.S(124)), Width = g - ax, Acik = this.resim != "" };
            ekle.Top = onizleme.Top + (onizleme.Height - ekle.Height) / 2;
            durum = new Label { AutoSize = false, Font = Tema.Yazi(Tema.Pt.Ikincil), ForeColor = Renk.Yazi2, BackColor = Renk.Zemin, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
            Icerik.Controls.AddRange(new Control[] { not, onizleme, ekle });
            if (this.resim == "") ekle.Enabled = false;
            gonder = AltDugmeler("Gönder");
            durum.SetBounds(0, gonder.Top, Math.Max(0, gonder.Left - Tema.S(100)), gonder.Height);
            Icerik.Controls.Add(durum);
            gonder.Click += (s, e) => Gonder();
            Shown += (s, e) => not.Focus();
            FormClosed += (s, e) => { if (Acik == this) Acik = null; kucukResim?.Dispose(); };
            Acik = this;
        }

        void Gonder()
        {
            var metin = not.Text.Trim();
            if (metin == "" && !ekle.Acik) { durum.Text = "Lütfen kısaca ne olduğunu yazın."; durum.ForeColor = Renk.HataKoyu; return; }
            gonder.Enabled = false; durum.Text = "Gönderiliyor…"; durum.ForeColor = Renk.Yazi2;
            if (!ekran.Gonder("SORUN", metin, ekle.Acik ? resim : "", Environment.UserName, kimlik))
            {
                gonder.Enabled = true; durum.Text = "Sem Ajan hizmetine ulaşılamadı. Biraz sonra tekrar deneyin."; durum.ForeColor = Renk.HataKoyu;
                return;
            }
            // Kayıt anında yapılır; cevap gecikirse vazgeçilmez, yalnız bilgi verilir
            int gecen = 0;
            bekle?.Dispose();
            bekle = new Timer { Interval = 1000 };
            bekle.Tick += (s, e) =>
            {
                gecen++;
                if (IsDisposed || gonder.Enabled) { bekle.Dispose(); return; }
                if (gecen == 8) durum.Text = "Gönderiliyor… (biraz uzun sürdü, bekleyin)";
                if (gecen >= 45) { bekle.Dispose(); gonder.Enabled = true; durum.Text = "Cevap gelmedi. Tekrar deneyin (iki kez kaydedilmez)."; durum.ForeColor = Renk.HataKoyu; }
            };
            bekle.Start();
            FormClosed += (s, e) => bekle?.Dispose();
        }

        /// <summary>Hizmetten sonuç: yalnız kayıt diske yazıldıysa ok=true gelir.</summary>
        public void Sonuc(bool ok, string id = "")
        {
            if (IsDisposed) return;
            if (id != "" && id != kimlik) return; // başka bir pencerenin cevabı
            bekle?.Dispose();
            if (ok) { Close(); new BildirimForm("Sorun bildirildi", "Yönetime iletildi. En kısa sürede bakılacak.", Ik.TikDaire, Renk.Yesil).Show(); return; }
            gonder.Enabled = true; durum.Text = "Kaydedilemedi. Biraz sonra tekrar deneyin."; durum.ForeColor = Renk.HataKoyu;
        }
    }
}
