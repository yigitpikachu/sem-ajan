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
    /// Duyuru (B14): ekranın tamamı bulanıklaşıp kararır, ortada logolu bir kart çıkar (başlık, metin, ekrana geldiği saat, Tamam).
    /// Uzun metin kart içinde kayar (ok, Page Down); devamı olduğu yazar. "Tamam"a ya da Enter'a basılınca kapanır.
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
            var metinFont = Tema.Yazi(Tema.Pt.Baslik);
            var baslikFont = Tema.YaziKalin(Tema.Pt.Iri);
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
                    using (var p = Tema.Yuvarlak(new RectangleF(kart.X - i * 2, kart.Y - i * 2 + Tema.S(10), kart.Width + i * 4, kart.Height + i * 4), Tema.S(Olcu.BuyukYaricap) + i * 2))
                    using (var b = new SolidBrush(Color.FromArgb(5, 0, 0, 0))) g.FillPath(b, p);
                Tema.Doldur(g, kart, Tema.S(Olcu.BuyukYaricap), Renk.Yuzey, Renk.KoyuMu ? Renk.CizgiKoyu : (Color?)null);
            }
            // Yazılar ekran belleğinde çizilip aktarılır: düz Bitmap üstüne yazılan ClearType yazı kaba ve siyah kenarlı çıkıyor
            var icKart = Rectangle.Inflate(kart, -Tema.S(12), -Tema.S(12));
            using (var zg = Graphics.FromImage(zemin))
            using (var tampon = BufferedGraphicsManager.Current.Allocate(zg, icKart))
            {
                // Mono (önizleme) belleği yanlış yere aktarır, yazılar kayboluyordu: orada doğrudan çizilir
                var g = Tema.Mono ? zg : tampon.Graphics; Tema.Kaliteli(g);
                using (var b = new SolidBrush(Renk.Yuzey)) g.FillRectangle(b, icKart);

                int x = kart.X + pay, y = kart.Y + pay;
                using (var logo = Tema.Logo()) if (logo != null) g.DrawImage(logo, new Rectangle(x, y, ustY, ustY));
                Tema.YaziCiz(g, "Yönetim duyurusu", Tema.YaziKalin(Tema.Pt.Govde), Renk.Vurgu, new RectangleF(x + ustY + Tema.S(12), y + Tema.S(1), ic - ustY - Tema.S(12), Tema.S(18)));
                Tema.YaziCiz(g, "Ekrana geldi: " + DateTime.Now.ToString("d MMMM dddd, HH:mm", new System.Globalization.CultureInfo("tr-TR")), Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(x + ustY + Tema.S(12), y + Tema.S(20), ic - ustY - Tema.S(12), Tema.S(18)));
                y += ustY + Tema.S(20);
                Tema.YaziCiz(g, baslik, baslikFont, Renk.Yazi, new RectangleF(x, y, ic, baslikY), StringAlignment.Near, StringAlignment.Near, false);
                y += baslikY + Tema.S(8);
                if (!kaydir) Tema.YaziCiz(g, metin, metinFont, Renk.Yazi, new RectangleF(x, y, ic, metinY), StringAlignment.Near, StringAlignment.Near, false);
                if (!Tema.Mono) tampon.Render(zg);
            }
            BackgroundImage = zemin; BackgroundImageLayout = ImageLayout.None;
            Panel metinPanel = null; Label devam = null;
            if (kaydir)
            {
                var panel = metinPanel = new Panel { AutoScroll = true, BackColor = Renk.Yuzey };
                var yazi = new DuzEtiket { Text = metin, AutoSize = true, MaximumSize = new Size(ic - Tema.S(16), 0), Font = metinFont, ForeColor = Renk.Yazi, BackColor = Renk.Yuzey, UseMnemonic = false };
                panel.Controls.Add(yazi);
                var kutu = InceKaydirma.Sar(panel);
                kutu.SetBounds(kart.X + pay, kart.Y + pay + ustY + Tema.S(20) + baslikY + Tema.S(8), ic, metinY);
                Controls.Add(kutu);
                devam = Yazi.Etiket("Devamı var, aşağı kaydırın", Tema.Pt.Govde, false, Renk.Yazi2, false); devam.BackColor = Renk.Yuzey; devam.TextAlign = ContentAlignment.MiddleLeft;
                devam.SetBounds(kart.X + pay, kart.Bottom - pay - dugmeH, ic - Tema.S(130), dugmeH); Controls.Add(devam);
                var bak = new Timer { Interval = 200 }; bak.Tick += (s, e) => devam.Visible = -panel.AutoScrollPosition.Y + panel.ClientSize.Height < panel.DisplayRectangle.Height - Tema.S(8);
                bak.Start(); FormClosed += (s, e) => bak.Dispose();
            }

            var tamam = new Buton("Tamam", "", ButonTuru.Birincil) { Height = dugmeH, Width = Tema.S(120) };
            tamam.Location = new Point(kart.Right - pay - tamam.Width, kart.Bottom - pay - tamam.Height);
            bool bitti = false;
            Action kapat = () => { if (bitti) return; bitti = true; try { okundu?.Invoke(); } catch { } Close(); };
            tamam.Click += (s, e) => kapat();
            Controls.Add(tamam);
            AcceptButton = null;
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { kapat(); return; }
                int adim = metinPanel == null ? 0 : e.KeyCode == Keys.Down ? Tema.S(48) : e.KeyCode == Keys.Up ? -Tema.S(48) : e.KeyCode == Keys.PageDown ? metinY - Tema.S(40) : e.KeyCode == Keys.PageUp ? Tema.S(40) - metinY : e.KeyCode == Keys.End ? 100000 : e.KeyCode == Keys.Home ? -100000 : 0;
                if (adim != 0) { metinPanel.AutoScrollPosition = new Point(0, Math.Max(0, -metinPanel.AutoScrollPosition.Y + adim)); e.Handled = true; }
            };
            Shown += (s, e) => { koruma.Basla(); Activate(); tamam.Focus(); SystemSounds.Asterisk.Play(); };
            FormClosed += (s, e) => zemin.Dispose();
        }

        // Yazı yazarken gelen duyuru görülmeden "okundu" sayılmasın
        readonly TusKoruma koruma = new TusKoruma();
        protected override bool ProcessCmdKey(ref Message msg, Keys k) => koruma.Yut() || base.ProcessCmdKey(ref msg, k);
    }

    /// <summary>
    /// Ekrana kendiliğinden gelen pencerede ilk anda basılan tuşlar sayılmaz: o sırada yazı yazan kişi görmeden bir düğmeye basmış
    /// ya da duyuruyu "okundu" yapmış olmasın. Yazmayı sürdürüyorsa tuşlar arasında kısa bir ara verene kadar beklenir.
    /// </summary>
    class TusKoruma
    {
        DateTime ilk = DateTime.MaxValue, son; bool yutuyor = true;
        public void Basla() { ilk = son = DateTime.Now; }
        public bool Yut()
        {
            var n = DateTime.Now; if (ilk == DateTime.MaxValue || !yutuyor) { son = n; return ilk == DateTime.MaxValue; }
            double gecen = (n - ilk).TotalMilliseconds;
            yutuyor = gecen < 1200 || (n - son).TotalMilliseconds < 500 && gecen < 8000;
            son = n; return yutuyor;
        }
    }

    /// <summary>
    /// Kapanma uyarısı: ne olacağı, büyük geri sayım ve kapanma saati; altta "N dakika ertele" ile kalan hak,
    /// sağda yöneticiye "Bugün kapanmasın" (şifre satırı açılır). Süre uzunsa köşeye küçülür, son dakikada yeniden ortaya gelir.
    /// </summary>
    class UyariForm : ModernForm
    {
        readonly Ekran ekran;
        readonly DateTime hedef;
        readonly bool yeniden;
        double toplamSn;
        readonly Sayac sayac;
        readonly Timer t;
        readonly Panel sifrePanel;
        readonly Giris sifre;
        readonly Buton onay;
        readonly Label hata, hak;
        readonly TusKoruma koruma = new TusKoruma();
        DateTime? soruldu;
        KapanmaKarti kose;
        const int KoseSn = 120;

        public UyariForm(Ekran ekran, int kalanSn, int erteleHak, int erteleDk, string neden, bool elle = false) : base(null, 432, 280, false)
        {
            this.ekran = ekran;
            hedef = DateTime.Now.AddSeconds(kalanSn); toplamSn = Math.Max(1, kalanSn);
            yeniden = (neden ?? "").IndexOf("yeniden başlat", StringComparison.OrdinalIgnoreCase) >= 0;
            string baslik = "Bilgisayar " + (yeniden ? "yeniden başlayacak" : "kapanacak");
            Text = "Sem - " + baslik; TopMost = true; ShowInTaskbar = true; StartPosition = FormStartPosition.CenterScreen;
            SabitBoyut = true;
            int p = Tema.S(24);
            Icerik.SetBounds(p, p, ClientSize.Width - 2 * p, ClientSize.Height - 2 * p);
            Icerik.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            int g = Icerik.Width;

            var bas = Yazi.Etiket(baslik, Tema.Pt.Buyuk, true, Renk.Yazi, false); bas.SetBounds(0, 0, kalanSn > KoseSn ? g - Tema.S(104) : g, Tema.S(28));
            var aciklama = Yazi.Etiket((neden ?? "").Trim() + " Açık çalışmalarınızı kaydedin.", Tema.Pt.Govde, false, Renk.Yazi2, false);
            int ah; using (var gr = CreateGraphics()) ah = Tema.OlcYukseklik(gr, aciklama.Text, aciklama.Font, g) + Tema.S(2);
            aciklama.SetBounds(0, Tema.S(30), g, ah);
            sayac = new Sayac { Location = new Point(0, aciklama.Bottom + Tema.S(12)), Size = new Size(g, Tema.S(64)), Saat = (yeniden ? "Yeniden başlama " : "Kapanma ") + "saati " + hedef.ToString("HH:mm") };
            Icerik.Controls.AddRange(new Control[] { sayac, bas, aciklama });
            if (kalanSn > KoseSn)
            {
                var kucult = new Buton("Köşeye al", Ik.Kucult, ButonTuru.Sade) { TabIndex = 9 };
                kucult.Location = new Point(g - kucult.Width + Tema.S(8), -Tema.S(4)); kucult.Click += (s, e) => KoseyeAl();
                Icerik.Controls.Add(kucult);
            }
            int y = sayac.Bottom + Tema.S(18);

            bool satir = false;
            hak = Yazi.Etiket("", Tema.Pt.Ikincil, false, Renk.Yazi2, false); hak.TextAlign = ContentAlignment.MiddleLeft; hak.AutoEllipsis = true;
            if (erteleHak > 0)
            {
                var ertele = new Buton(erteleDk + " dakika ertele", "", ButonTuru.Birincil) { Location = new Point(0, y), TabIndex = 1 };
                hak.Text = erteleHak == 1 ? "Son hak" : erteleHak + " hak kaldı"; hak.AccessibleName = erteleHak == 1 ? "Son erteleme hakkı" : erteleHak + " erteleme hakkı kaldı";
                ertele.Click += (s, e) =>
                {
                    if (ekran != null && !ekran.Gonder("ERTELE")) { hak.Text = "Ertelenemedi"; hak.AccessibleName = "Ertelenemedi, yeniden deneyin"; hak.ForeColor = Renk.HataKoyu; return; }
                    Close();
                    new BildirimForm("Kapanma " + erteleDk + " dakika ertelendi", "Yeni kapanma saati " + hedef.AddMinutes(erteleDk).ToString("HH:mm") + ". " + (erteleHak == 1 ? "Başka erteleme hakkı yok." : erteleHak - 1 + " erteleme hakkı kaldı."), Ik.Saat).Show();
                };
                Icerik.Controls.Add(ertele); Icerik.Controls.Add(hak);
                hak.SetBounds(ertele.Right + Tema.S(12), y, Tema.S(150), ertele.Height);
                satir = true;
            }

            // Yöneticinin elle verdiği kapatma/yeniden başlatmada gösterilmez (yalnız otomatik kapanma için)
            var yonetici = new Buton("Bugün kapanmasın", Ik.Kilit, ButonTuru.Sade) { ForeColorOzel = Renk.Vurgu, Visible = !elle, TabIndex = 2, AccessibleName = "Bugün kapanmasın, yönetici şifresi ister" };
            yonetici.Location = new Point(g - yonetici.Width + Tema.S(8), y);
            new Ipucu().SetToolTip(yonetici, "Yönetici şifresi ister");
            Icerik.Controls.Add(yonetici);
            hak.Width = (elle ? g : yonetici.Left) - hak.Left - Tema.S(4); // düğmenin üstüne binmesin
            if (!elle) satir = true;
            if (satir) y += Tema.S(Olcu.Buton); else y -= Tema.S(8);

            sifrePanel = new Panel { Location = new Point(0, y + Tema.S(14)), Size = new Size(g, Tema.S(Olcu.Buton + 24)), Visible = false, BackColor = Renk.Zemin, TabIndex = 3 };
            onay = new Buton("Kapanmayı iptal et", "", ButonTuru.Ikincil) { TabIndex = 1 }; onay.Location = new Point(g - onay.Width, 0);
            sifre = new Giris(true) { Width = onay.Left - Tema.S(8), Location = new Point(0, 0), Ipucu = "Yönetici şifresi", GozVar = true, Bicim = GirisBicimi.Yok, TabIndex = 0 };
            sifre.Kutu.AccessibleName = "Yönetici şifresi";
            hata = Yazi.Etiket("", Tema.Pt.Ikincil, false, Renk.HataKoyu, false); hata.TextAlign = ContentAlignment.MiddleLeft;
            hata.SetBounds(0, Tema.S(Olcu.Buton + 2), g, Tema.S(20));
            sifrePanel.Controls.AddRange(new Control[] { sifre, onay, hata });
            Icerik.Controls.Add(sifrePanel);
            Icerik.Height = y; ClientSize = new Size(ClientSize.Width, y + 2 * p);

            yonetici.Click += (s, e) =>
            {
                if (sifrePanel.Visible) { sifre.Focus(); return; }
                SifreyiAc(); sifre.Focus();
            };
            EventHandler gonder = (s, e) =>
            {
                if (soruldu != null) return;
                if (sifre.Text == "") { SifreHatasi("Şifreyi yazın."); return; }
                if (ekran != null && !ekran.Gonder("IPTAL", sifre.Text)) { SifreHatasi("Sem Ajan hizmetine ulaşılamadı."); return; }
                soruldu = DateTime.Now; onay.Enabled = false; hata.Text = "Kontrol ediliyor…"; hata.ForeColor = Renk.Yazi2;
            };
            sifre.TextChanged += (s, e) => { if (soruldu == null && sifre.Text != "") hata.Text = ""; };
            onay.Click += gonder;
            sifre.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; gonder(s, e); } };

            t = new Timer { Interval = 250 };
            t.Tick += (s, e) => Guncelle();
            t.Start();
            Guncelle();
            Shown += (s, e) => { koruma.Basla(); Activate(); sayac.Focus(); SystemSounds.Exclamation.Play(); }; // odak düğmede değil: yanlışlıkla ertelenmesin
            FormClosed += (s, e) => { t.Dispose(); kose?.Close(); };
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys k) => !sifrePanel.Visible && koruma.Yut() || base.ProcessCmdKey(ref msg, k);

        void SifreyiAc()
        {
            sifrePanel.Visible = true;
            int ek = sifrePanel.Height + Tema.S(14);
            Icerik.Height += ek; Height += ek; Top -= ek / 2;
        }
        void SifreHatasi(string m) { soruldu = null; onay.Enabled = true; hata.Text = m; hata.ForeColor = Renk.HataKoyu; sifre.Hatali = true; sifre.Focus(); }

        /// <summary>Uzun sürede ekranın ortasını kapatmasın: köşede geri sayım kartı kalır, son dakikada pencere geri gelir.</summary>
        void KoseyeAl()
        {
            if (kose != null) return;
            Hide();
            kose = new KapanmaKarti(Text.Replace("Sem - ", ""), hedef);
            kose.FormClosed += (s, e) => { kose = null; if (!IsDisposed && !Disposing && !Visible && !kapaniyor) { Show(); TopMost = true; Activate(); koruma.Basla(); sayac.Focus(); } };
            kose.Show();
        }
        bool kapaniyor;
        protected override void OnFormClosing(FormClosingEventArgs e) { kapaniyor = true; base.OnFormClosing(e); }

        /// <summary>Önizleme: şifre satırını açık gösterir.</summary>
        internal void OnizlemeSifre(string hataMetni) { SifreyiAc(); hata.Text = hataMetni; sifre.Hatali = hataMetni != ""; }

        /// <summary>Önizleme: uyarının toplam süresi (çubuğun dolu kısmı için).</summary>
        internal void OnizlemeToplam(int sn) { toplamSn = sn; Guncelle(); }

        void Guncelle()
        {
            var k = hedef - DateTime.Now;
            if (k < TimeSpan.Zero) k = TimeSpan.Zero;
            sayac.Oran = (float)(1 - k.TotalSeconds / toplamSn); // geçen süre: çubuk kapanmaya doğru dolar
            sayac.Acil = k.TotalSeconds <= 60;
            sayac.Metin = k.TotalSeconds <= 0 ? (yeniden ? "Yeniden başlıyor…" : "Kapanıyor…") : string.Format("{0}:{1:00}", (int)k.TotalMinutes, k.Seconds);
            sayac.Invalidate();
            if (soruldu != null && (DateTime.Now - soruldu.Value).TotalSeconds > 10) SifreHatasi("Yanıt gelmedi, yeniden deneyin.");
            if (!TopMost) TopMost = true;
        }

        /// <summary>sonuc: "1" doğru, "0" yanlış, "2" çok fazla yanlış deneme (dk: kalan kilit süresi)</summary>
        public void IptalSonucu(string sonuc, string dk = "")
        {
            if (sonuc == "1") { Close(); new BildirimForm("Kapanma iptal edildi", "Bu bilgisayar bugün otomatik kapanmayacak.", Ik.TikDaire, Renk.Yesil).Show(); return; }
            sifre.Text = "";
            SifreHatasi(sonuc == "2" ? "Çok fazla yanlış deneme. " + (dk != "" ? dk : "5") + " dakika bekleyin." : "Şifre yanlış, tekrar deneyin.");
        }

        /// <summary>Büyük geri sayım, sağında saat, altında ince çubuk (geçen süre; son dakikada kırmızı).</summary>
        class Sayac : Control
        {
            public float Oran = 1; public string Metin = "", Saat = ""; public bool Acil;
            public Sayac() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true); BackColor = Renk.Zemin; TabStop = false; TabIndex = 0; }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; Tema.Kaliteli(g); g.Clear(BackColor);
                Tema.YaziCiz(g, Metin, Tema.YaziKalin(28f), Acil ? Renk.HataKoyu : Renk.Yazi, new RectangleF(-Tema.S(2), 0, Width, Height - Tema.S(14)));
                Tema.YaziCiz(g, Saat, Tema.Yazi(Tema.Pt.Govde), Renk.Yazi2, new RectangleF(0, Tema.S(10), Width, Height - Tema.S(24)), StringAlignment.Far);
                Tema.Ilerleme(g, new RectangleF(0, Height - Tema.S(4), Width, Tema.S(4)), Math.Max(0, Math.Min(1, Oran)), Acil ? Renk.Hata : Renk.Turuncu);
            }
        }
    }

    /// <summary>Köşeye alınmış kapanma uyarısı: geri sayım ve "Göster". Son dakikada kendiliğinden kapanıp ortadaki pencereyi geri getirir.</summary>
    class KapanmaKarti : KoseKarti
    {
        public KapanmaKarti(string baslik, DateTime hedef)
        {
            UstIkon = Ik.Saat; UstTon = Renk.Turuncu; UstBaslik = baslik; int y = Aciklama("Saat " + hedef.ToString("HH:mm") + " olmadan çalışmalarınızı kaydedin.", BaslikAlti());
            var goster = new Buton("Göster", "", ButonTuru.Ikincil); goster.Click += (s, e) => Close();
            Dugmeler(y + Tema.S(10), goster); Boyutla(y + Tema.S(10) + goster.Height);
            var t = new Timer { Interval = 500 };
            Action yaz = () => { var k = hedef - DateTime.Now; if (k.TotalSeconds <= 60) { t.Stop(); if (IsHandleCreated) Close(); return; } SagYaz((int)k.TotalMinutes + ":" + k.Seconds.ToString("00")); };
            t.Tick += (s, e) => yaz(); t.Start(); FormClosed += (s, e) => t.Dispose(); yaz();
        }
    }

    /// <summary>
    /// Sağ altta kısa bilgi kartı. 9 saniye sonra kaybolur; fare üstündeyken bekler. İşi olan kartta düğme vardır (ör. "Klasörü aç");
    /// kalici kart kapatılana ya da düğmesine basılana kadar durur (gelen dosya, yapılamayan iş).
    /// </summary>
    class BildirimForm : KoseKarti
    {
        public BildirimForm(string baslik, string metin, string ikon = Ik.Zil, Color? renk = null, Action tikla = null, string eylem = "Aç", bool kalici = false)
        {
            UstIkon = ikon; UstTon = renk ?? Renk.Mavi; UstBaslik = baslik; AccessibleName = baslik + ". " + metin; AccessibleRole = AccessibleRole.Alert;
            KapatEkle();
            int y = Aciklama(metin, BaslikAlti(), 5);
            Action yap = () => { try { tikla?.Invoke(); } catch { } Close(); };
            if (tikla != null)
            {
                var b = new Buton(eylem, "", ButonTuru.Ikincil); b.Click += (s, e) => yap();
                Dugmeler(y + Tema.S(10), b); y = b.Bottom;
            }
            Boyutla(Math.Max(BaslikAlti(), y));
            foreach (Control c in new List<Control> { this, Icerik }.Concat(Icerik.Controls.Cast<Control>().Where(c => !(c is Buton))))
            { c.Click += (s, e) => yap(); if (tikla != null) c.Cursor = Cursors.Hand; }
            if (kalici) return;
            int kalan = 18; var t = new Timer { Interval = 500 };
            t.Tick += (s, e) => { if (Bounds.Contains(Cursor.Position)) kalan = Math.Max(kalan, 4); else if (--kalan <= 0) { t.Stop(); Close(); } };
            t.Start(); FormClosed += (s, e) => t.Dispose();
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
        /// <summary>Önizleme ve davranış denetimi: hizmete gidecek ileti buraya düşer.</summary>
        internal Func<string[], bool> OnizlemeKanali;
        internal string OnizlemeDurum => durum.Text;
        internal void OnizlemeNot(string m) => not.Text = m;
        bool Yolla(params string[] a) => OnizlemeKanali != null ? OnizlemeKanali(a) : ekran.Gonder(a);

        public SorunForm(Ekran ekran, string resim) : base("Sorun bildir", 400, 384)
        {
            this.ekran = ekran; this.resim = resim ?? "";
            TopMost = true; ShowInTaskbar = true; StartPosition = FormStartPosition.CenterScreen;
            int g = Icerik.Width;
            var ne = Yazi.Etiket("Ne oldu?", Tema.Pt.Govde, true, Renk.Yazi, false); ne.SetBounds(0, 0, g, Tema.S(20));
            var ornek = Yazi.Etiket("Kısaca yazın, örneğin: Yazıcı kâğıt sıkıştı diyor.", Tema.Pt.Ikincil, false, Renk.Yazi2, false); ornek.SetBounds(0, Tema.S(20), g, Tema.S(18));
            not = new Giris(false, true) { Location = Tema.P(0, 44), Size = new Size(g, Tema.S(104)) }; not.Kutu.AccessibleName = "Ne oldu?";
            Icerik.Controls.Add(ne); Icerik.Controls.Add(ornek);
            try { if (this.resim != "") using (var ms = new MemoryStream(Convert.FromBase64String(this.resim))) using (var r = Image.FromStream(ms)) kucukResim = new Bitmap(r, Tema.S(320), Math.Max(1, Tema.S(320) * r.Height / Math.Max(1, r.Width))); } catch { }
            var onizleme = new Panel { Location = Tema.P(0, 164), Size = Tema.S(128, 74), BackColor = Renk.Zemin, Visible = kucukResim != null, Cursor = Cursors.Hand, AccessibleName = "Ekran görüntüsünü büyüt" };
            onizleme.Click += (s, e) => ResmiAc();
            onizleme.Paint += (s, e) =>
            {
                var gr = e.Graphics; Tema.Kaliteli(gr);
                var r = new RectangleF(0, 0, onizleme.Width - 1, onizleme.Height - 1);
                using (var p = Tema.Yuvarlak(r, Tema.S(6)))
                {
                    var eski = gr.Clip; gr.SetClip(p, CombineMode.Intersect);
                    if (kucukResim != null) gr.DrawImage(kucukResim, new RectangleF(0, 0, onizleme.Width, onizleme.Width * kucukResim.Height / (float)kucukResim.Width));
                    gr.Clip = eski;
                    if (ekle != null && !ekle.Acik) using (var b = new SolidBrush(Color.FromArgb(190, Renk.Yuzey))) gr.FillPath(b, p); // gönderilmeyecek
                    using (var pen = new Pen(Renk.CizgiKoyu)) gr.DrawPath(pen, p);
                }
            };
            int ax = kucukResim != null ? Tema.S(140) : 0;
            ekle = new Anahtar("Ekran görüntüsünü ekle", kucukResim == null ? "Görüntü alınamadı, yalnız not gönderilir." : "Büyütmek için görüntüye tıklayın.") { Location = new Point(ax, Tema.S(164)), Width = g - ax, Acik = this.resim != "" };
            ekle.Degisti += (s, e) => onizleme.Invalidate();
            durum = new DuzEtiket { AutoSize = false, Font = Tema.Yazi(Tema.Pt.Ikincil), ForeColor = Renk.Yazi2, BackColor = Renk.Zemin, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
            Icerik.Controls.AddRange(new Control[] { not, onizleme, ekle });
            if (this.resim == "") ekle.Enabled = false;
            if (kucukResim == null) ClientSize = new Size(ClientSize.Width, ClientSize.Height - Tema.S(36)); // küçük resim yokken boş yer kalmasın
            gonder = AltDugmeler("Gönder");
            durum.SetBounds(0, gonder.Top - Tema.S(26), g, Tema.S(20)); // düğmelerin üstünde tam satır: hata yazısı kesilmez
            Icerik.Controls.Add(durum);
            gonder.Click += (s, e) => Gonder();
            Shown += (s, e) => not.Focus();
            FormClosing += (s, e) =>
            {
                if (gonderildi || e.CloseReason != CloseReason.UserClosing || not.Text.Trim() == "") return;
                if (MesajKutusu.Sor(this, "Not silinsin mi?", "Yazdığınız not henüz gönderilmedi.", "Sil ve kapat") != true) { e.Cancel = true; DialogResult = DialogResult.None; }
            };
            FormClosed += (s, e) => { if (Acik == this) Acik = null; kucukResim?.Dispose(); };
            Acik = this;
        }

        bool gonderildi;

        /// <summary>Gönderilecek görüntüyü büyük gösterir: öğretmen neyi paylaştığını görsün.</summary>
        void ResmiAc()
        {
            if (kucukResim == null) return;
            try
            {
                using (var ms = new MemoryStream(Convert.FromBase64String(resim))) using (var r = Image.FromStream(ms))
                {
                    using (var f = ResimPenceresi(r, Screen.FromControl(this).WorkingArea.Size)) f.ShowDialog(this);
                }
            }
            catch { }
        }

        internal static ModernForm ResimPenceresi(Image r, Size alan)
        {
            double o = Math.Min(1, Math.Min(alan.Width * 0.8 / r.Width, alan.Height * 0.75 / r.Height));
            int w = (int)(r.Width * o), h = (int)(r.Height * o);
            var f = new ModernForm("Gönderilecek ekran görüntüsü", (int)(w / Tema.Olcek) + 48, (int)(h / Tema.Olcek) + 90) { TopMost = true };
            f.Icerik.Controls.Add(new PictureBox { Image = r, SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(f.Icerik.Width, h), Dock = DockStyle.Fill });
            return f;
        }

        void Gonder()
        {
            var metin = not.Text.Trim();
            if (metin == "" && !ekle.Acik) { durum.Text = "Ne olduğunu kısaca yazın."; durum.ForeColor = Renk.HataKoyu; not.Hatali = true; not.Focus(); return; }
            gonder.Enabled = false; durum.Text = "Gönderiliyor…"; durum.ForeColor = Renk.Yazi2;
            if (!Yolla("SORUN", metin, ekle.Acik ? resim : "", Environment.UserName, kimlik))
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
            if (ok) { gonderildi = true; Close(); new BildirimForm("Sorun bildirildi", "Yönetime iletildi. En kısa sürede bakılacak.", Ik.TikDaire, Renk.Yesil).Show(); return; }
            gonder.Enabled = true; durum.Text = "Kaydedilemedi. Biraz sonra tekrar deneyin."; durum.ForeColor = Renk.HataKoyu;
        }
    }
}
