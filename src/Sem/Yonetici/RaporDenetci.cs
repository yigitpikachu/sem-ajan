// Raporlar: sağdaki ayrıntı paneli. Ad ve durum, düğmeler, rapor bilgileri, veli bilgisi, öğrencinin diğer raporları.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Sem.Arayuz;
using Timer = System.Windows.Forms.Timer;

namespace Sem.Yonetici
{
    /// <summary>
    /// Seçili raporun ayrıntısı. Düğmeler gerçek düğmedir; çizilen satırlar (kopyala, veli bilgisi, diğer raporlar) Tab ile panele gelip
    /// yukarı / aşağı oklarla gezilir, Enter ile çalışır.
    /// </summary>
    class RaporDenetci : OdakliDenetim
    {
        readonly Panel kaydirma = new Panel { AutoScroll = true, BackColor = Renk.Zemin };
        public readonly Panel Kutu;
        RKayit k; List<RKayit> gecmis = new List<RKayit>();
        bool yonetir, veliDuzeni, profil;
        public readonly Buton AcBtn, YazdirBtn, KaydetBtn, IsaretBtn, VeliBtn;
        public event Action<RKayit, string> Kopya;     // (kayıt, "tc" / "no")
        public event Action<RKayit> Sec, Ac, Yazdir, Kaydet, Kontrol, Eslestir, Incelendi, Gecmis;
        // Veli bilgisi (kapalı gelir; yalnız "Yönet" izniyle): açılınca form arşiv bilgisayarından ister
        public event Action<RKayit> VeliIste, VeliDuzenle;
        public event Action<string, string> VeliKopya;   // (alan adı, değer)
        bool veliAcik, veliVar, veliElle; string veliAnahtar = "", veliAd = "", veliTel = "", veliAdres = "", veliHata = "";
        bool VeliGorunur => yonetir && k != null && !k.ListeSatiri && k.Durum != "kontrol" && k.Ad != "";
        static readonly CultureInfo Tr = new CultureInfo("tr-TR");

        /// <summary>Formun getirdiği veli bilgisi (anahtar o an seçili öğrenciye ait değilse yok sayılır).</summary>
        public void VeliAyarla(string anahtar, string ad, string tel, string adres, bool elle, string hata)
        {
            if (anahtar != veliAnahtar) return;
            veliVar = hata == ""; veliAd = ad; veliTel = tel; veliAdres = adres; veliElle = elle; veliHata = hata;
            Yerlestir();
        }

        readonly List<(RectangleF alan, Action tik)> tiklar = new List<(RectangleF, Action)>();
        int uzerinde = -1, odak; string kopyalandi = "";
        readonly Timer kopyaZaman = new Timer { Interval = 1400 };

        // Öğrenci fotoğrafı (rapordan; RaporlarForm yükler). Bulanık kopya kutunun zemini olur.
        Image foto; Bitmap fotoZemin; string fotoAnahtar = "";
        /// <summary>Bu kaydın fotoğraf anahtarı (öğrencinin raporlarının kimlikleri, en yenisi önce); fotoğraf istenecek raporlar.</summary>
        public string FotoAnahtar => fotoAnahtar;

        /// <summary>Fotoğrafı gösterir (null: belge çizimi). Anahtar o an seçili öğrenciye ait değilse yok sayılır.</summary>
        public void FotoAyarla(string anahtar, Image img)
        {
            if (anahtar != fotoAnahtar || ReferenceEquals(img, foto)) return;
            foto = img; fotoZemin?.Dispose(); fotoZemin = null;
            if (img != null)
                try
                {
                    // Çok küçültüp geri büyütmek yumuşak bir bulanıklık verir (GDI+'ta bulanıklaştırma yok)
                    fotoZemin = new Bitmap(6, 6);
                    using (var g = Graphics.FromImage(fotoZemin)) { g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.DrawImage(img, new Rectangle(0, 0, 6, 6)); }
                }
                catch { fotoZemin = null; }
            Invalidate();
        }

        public RaporDenetci() : base(AccessibleRole.Pane)
        {
            BackColor = Renk.Zemin; AccessibleName = "Rapor ayrıntısı";
            AcBtn = new Buton("Raporu aç", Ik.Goz, ButonTuru.Birincil);
            YazdirBtn = new Buton("Yazdır", Ik.Yazdir, ButonTuru.Ikincil);
            KaydetBtn = new Buton("Kaydet", Ik.Indir, ButonTuru.Ikincil);
            IsaretBtn = new Buton("İncelendi olarak işaretle", Ik.Tik, ButonTuru.Ikincil);
            VeliBtn = new Buton("Eksikleri tamamla", Ik.Duzenle, ButonTuru.Ikincil);
            AcBtn.Click += (s, e) =>
            {
                if (k == null) return;
                if (k.ListeSatiri) { if (k.Benzer == null) return; if (yonetir) Eslestir?.Invoke(k); else Ac?.Invoke(k.Benzer); }
                else if (k.Durum == "kontrol" && yonetir) Kontrol?.Invoke(k);
                else if (veliDuzeni) VeliDuzenle?.Invoke(k);
                else Ac?.Invoke(k);
            };
            YazdirBtn.Click += (s, e) =>
            {
                if (k == null) return;
                if (k.ListeSatiri) { if (k.Benzer != null) Ac?.Invoke(k.Benzer); }
                else if (k.Durum == "kontrol" || veliDuzeni) Ac?.Invoke(k);
                else Yazdir?.Invoke(k);
            };
            KaydetBtn.Click += (s, e) => { if (k != null) Kaydet?.Invoke(k); };
            IsaretBtn.Click += (s, e) => { if (k != null) Incelendi?.Invoke(k); };
            VeliBtn.Click += (s, e) => { if (k != null) VeliDuzenle?.Invoke(k); };
            Controls.AddRange(new Control[] { AcBtn, YazdirBtn, KaydetBtn, IsaretBtn, VeliBtn });
            // Çizim ve düğmeler birlikte kayar. Tekerlek iletisi düğmelerden de üst panele ulaşır.
            kaydirma.Controls.Add(this);
            Kutu = InceKaydirma.Sar(kaydirma);
            Kutu.Resize += (s, e) => Yerlestir();
            kopyaZaman.Tick += (s, e) => { kopyaZaman.Stop(); kopyalandi = ""; Invalidate(); };
            Goster(null, null, false, false);
        }
        protected override void Dispose(bool d) { if (d) kopyaZaman.Dispose(); base.Dispose(d); }

        public RKayit Kayit => k;
        /// <summary>Veli bilgisi bölümünü açar (yoksa arşiv bilgisayarından ister).</summary>
        public void VeliAc() { veliAcik = true; if (VeliGorunur && !veliVar) VeliIste?.Invoke(k); Yerlestir(); }
        /// <summary>Bölüm açık kaldıysa yeni seçilen öğrencinin bilgisini ister (form, seçim durulunca çağırır).</summary>
        public void VeliSor() { if (VeliGorunur && veliAcik && !veliVar && veliHata == "") VeliIste?.Invoke(k); }

        public void Goster(RKayit kayit, IEnumerable<RKayit> ogrenciRaporlari, bool yonetir, bool veliDuzeni, bool profil = false)
        {
            this.profil = profil;
            bool ayni = k?.Id == kayit?.Id;
            k = kayit; this.yonetir = yonetir; this.veliDuzeni = veliDuzeni && k != null && !k.ListeSatiri && k.Durum != "kontrol";
            gecmis = ogrenciRaporlari?.ToList() ?? new List<RKayit>();
            var fa = string.Join(",", gecmis.Where(x => x.Durum == "guncel" || x.Durum == "eski").Select(x => x.Id).Take(8));
            if (fa != fotoAnahtar) { fotoAnahtar = fa; foto = null; fotoZemin?.Dispose(); fotoZemin = null; }
            var va = k?.VeliAnahtari ?? "";
            if (va != veliAnahtar)
            {
                kaydirma.AutoScrollPosition = Point.Empty;
                veliAnahtar = va; veliVar = false; veliHata = ""; veliAd = veliTel = veliAdres = "";
            }
            if (!ayni) odak = 0;
            bool kontrol = k?.Durum == "kontrol", liste = k != null && k.ListeSatiri;
            void Dugme(Buton b, string metin, string ikon) { if (b.Text != metin) b.Text = metin; b.Ikon = ikon; }
            if (liste) { Dugme(AcBtn, yonetir ? "Eşleştir" : "Benzer raporu aç", yonetir ? Ik.Tik : Ik.Goz); Dugme(YazdirBtn, "Benzer raporu aç", Ik.Goz); }
            else if (kontrol) { Dugme(AcBtn, yonetir ? "Kontrol et" : "Dosyayı aç", yonetir ? Ik.Duzenle : Ik.Goz); Dugme(YazdirBtn, "Dosyayı aç", Ik.Goz); }
            else if (this.veliDuzeni) { Dugme(AcBtn, "Bilgileri tamamla", Ik.Duzenle); Dugme(YazdirBtn, "Raporu aç", Ik.Goz); }
            else { Dugme(AcBtn, "Raporu aç", Ik.Goz); Dugme(YazdirBtn, "Yazdır", Ik.Yazdir); }
            Yerlestir();
        }

        void Yerlestir()
        {
            // Sar, yerel çubuğu gizlemek için iç paneli genişletir. Görünen genişliği kullan.
            Width = Kutu.ClientSize.Width;
            Height = Math.Max(Kutu.ClientSize.Height, Duzen(null));
            tiklar.Clear(); uzerinde = -1;
            Kutu.Invalidate(true);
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

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            using (var p = new Pen(Renk.Cizgi)) g.DrawLine(p, 0, 0, 0, Height);
            if (k == null) { Tema.BosCiz(g, ClientRectangle, Ik.Belge, "Rapor seçin", "Tarihleri, veli bilgisi ve öğrencinin diğer raporları burada görünür."); return; }
            Duzen(g);
            if (OdakGorunur && odak >= 0 && odak < tiklar.Count) Tema.OdakCiz(g, tiklar[odak].alan, Tema.S(4));
        }

        /// <summary>
        /// Vesikalık: 4:5 oranında kırpılır (yatay fotoğrafta ortadan, dikeyde yüz üstte olduğu için üstten), kaynaktan en çok
        /// %25 büyütülür (bulanıklaşmasın; daha küçükse küçük gösterilir). Beyaz ince çerçeve, yumuşak gölge; zemin aynı
        /// fotoğrafın soluk, bulanık hâli.
        /// </summary>
        void FotoCiz(Graphics g, RectangleF kutu)
        {
            float r = Tema.S(Olcu.KartYaricap);
            using (var yol = Tema.Yuvarlak(kutu, r))
            {
                var eski = g.Clip; g.SetClip(yol, CombineMode.Intersect);
                if (fotoZemin != null)
                {
                    var im = g.InterpolationMode; var po = g.PixelOffsetMode;
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = PixelOffsetMode.Half;
                    using (var ia = new ImageAttributes()) { ia.SetWrapMode(WrapMode.TileFlipXY); g.DrawImage(fotoZemin, Rectangle.Round(RectangleF.Inflate(kutu, kutu.Width * 0.1f, kutu.Height * 0.1f)), 0, 0, fotoZemin.Width, fotoZemin.Height, GraphicsUnit.Pixel, ia); }
                    g.InterpolationMode = im; g.PixelOffsetMode = po;
                    using (var b = new SolidBrush(Color.FromArgb(150, Renk.Alan))) g.FillRectangle(b, kutu);
                }
                else using (var b = new SolidBrush(Renk.Alan)) g.FillRectangle(b, kutu);
                g.Clip = eski;
            }
            // Kırpma (4:5)
            float sw = foto.Width, sh = foto.Height, kx = 0, ky = 0, kw = sw, kh = sh;
            if (sw / sh > 0.8f) { kw = sh * 0.8f; kx = (sw - kw) / 2f; } else { kh = sw / 0.8f; ky = (sh - kh) * 0.3f; }
            float hh = Math.Min(kutu.Height - Tema.S(44), kh * 1.25f), ww = hh * 0.8f;
            var alan = new RectangleF((float)Math.Round(kutu.X + (kutu.Width - ww) / 2f), (float)Math.Round(kutu.Y + (kutu.Height - hh) / 2f), (float)Math.Round(ww), (float)Math.Round(hh));
            float fr = Tema.S(10);
            for (int i = 3; i >= 1; i--) // yumuşak gölge
                using (var gy = Tema.Yuvarlak(new RectangleF(alan.X - i, alan.Y - i + Tema.S(3), alan.Width + i * 2, alan.Height + i * 2), fr + i))
                using (var b = new SolidBrush(Renk.KoyuMu ? Renk.Golge(12) : Color.FromArgb(10, 20, 30, 50))) g.FillPath(b, gy);
            Tema.Doldur(g, RectangleF.Inflate(alan, Tema.S(2), Tema.S(2)), fr + Tema.S(2), Renk.KoyuMu ? Renk.CizgiKoyu : Color.White);
            using (var yol = Tema.Yuvarlak(alan, fr))
            {
                var eski = g.Clip; g.SetClip(yol, CombineMode.Intersect);
                var im = g.InterpolationMode; var po = g.PixelOffsetMode;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (var ia = new ImageAttributes()) { ia.SetWrapMode(WrapMode.TileFlipXY); g.DrawImage(foto, Rectangle.Round(alan), kx, ky, kw, kh, GraphicsUnit.Pixel, ia); }
                g.InterpolationMode = im; g.PixelOffsetMode = po;
                g.Clip = eski;
                using (var p = new Pen(Color.FromArgb(36, 0, 0, 0))) g.DrawPath(p, yol);
            }
        }

        internal static float YaziYuk(Graphics g, string s, Font f, float w) =>
            TextRenderer.MeasureText(g, s, f, new Size((int)w, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.TextBoxControl).Height;
        internal static void YaziSar(Graphics g, string s, Font f, Color renk, RectangleF r) =>
            TextRenderer.DrawText(g, s, f, Rectangle.Round(r), renk, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.TextBoxControl);

        /// <summary>Adın altındaki tek cümle ve gerekirse açıklaması.</summary>
        (string durum, Color renk, string aciklama) Ozet()
        {
            if (k.ListeSatiri)
            {
                var a = k.Eksik == "ikisi" ? "Arşivde geçerli RAM ve ÇÖZGER raporu yok." : "Arşivde geçerli " + k.Eksik + " raporu yok.";
                if (k.Neden != "") a += " " + char.ToUpper(k.Neden[0], Tr) + k.Neden.Substring(1) + ".";
                if (k.Benzer != null)
                {
                    var tc = k.Benzer.Tc != "" && !k.Benzer.Tc.StartsWith("AD:") ? k.Benzer.Tc : "okunamadı";
                    a += "\n\nBenzer bir " + k.Benzer.Tur + " raporu var: " + k.Benzer.Ad + ", TC " + tc + ". Ad ya da TC yanlış okunmuş olabilir. Aynı öğrenciyse eşleştirin.";
                }
                return (k.Eksik == "ikisi" ? "RAM ve ÇÖZGER eksik" : k.Eksik + " raporu eksik", Renk.TuruncuKoyu, a);
            }
            var (d, renk, _) = RaporTablosu.Durum(k);
            string tur = k.Tur != "" ? k.Tur + " raporu" : "Rapor", kucuk = d.Length > 1 && char.IsUpper(d[1]) ? d : char.ToLower(d[0], Tr) + d.Substring(1);
            if (k.Durum == "kontrol") return ("Kontrol bekliyor", Renk.TuruncuKoyu, d + ". " + (yonetir ? "Bilgileri tamamlayınca arşive girer." : "Yönetim izni olan bir bilgisayardan kontrol edilir."));
            if (k.Durum == "guncel" && k.Isaret == "" && !k.Surekli && k.GunKaldi < 0) return (tur + ", " + kucuk, renk, "Birkaç dakika içinde Eskiler'e alınır. Yenisi gruba atılınca arşive girer.");
            if (k.YenisiGelmedi) return (tur + ", " + kucuk, renk, "Eskiler'de duruyor, yenisi gelmedi. Yenisi gruba atılınca bu listeden çıkar.");
            if (k.Durum == "guncel" && k.Isaret != "") return (tur + ", incelenecek", renk, d + ".");
            return (tur + ", " + kucuk, renk, "");
        }

        /// <summary>İçerik yüksekliğini döndürür. Düğmeler yalnız ölçüm sırasında yerleşir (çizerken taşımak yeniden çizim tetikliyordu).</summary>
        int Duzen(Graphics g)
        {
            bool ciz = g != null;
            if (k == null) { foreach (var b in new[] { AcBtn, YazdirBtn, KaydetBtn, IsaretBtn, VeliBtn }) b.Visible = false; return 0; }
            Graphics olc = g ?? CreateGraphics();
            try
            {
                if (ciz) tiklar.Clear();
                float x = Tema.S(18), w = Width - x * 2, y = Tema.S(14);
                bool kontrol = k.Durum == "kontrol";
                var fg = Tema.Yazi(Tema.Pt.Govde); var fi = Tema.Yazi(Tema.Pt.Ikincil);

                // Öğrencinin fotoğrafı (rapordan), yoksa sayfa çizimi
                float oh = Tema.S(176);
                if (ciz && foto != null) FotoCiz(g, new RectangleF(x, y, w, oh));
                else if (ciz)
                {
                    var kutu = new RectangleF(x, y, w, oh);
                    Tema.Doldur(g, kutu, Tema.S(Olcu.KartYaricap), Renk.Alan);
                    float sh = oh - Tema.S(24), sw = sh * 0.74f;
                    var sayfa = new RectangleF(kutu.X + (kutu.Width - sw) / 2f, kutu.Y + Tema.S(12), sw, sh);
                    using (var gb = new SolidBrush(Color.FromArgb(14, 0, 0, 0))) g.FillRectangle(gb, sayfa.X + 1, sayfa.Y + 2, sayfa.Width, sayfa.Height);
                    Tema.Doldur(g, sayfa, Tema.S(2), Renk.KoyuMu ? Renk.Basili : Color.White, Renk.KoyuMu ? Renk.CizgiKoyu : Renk.Cizgi);
                    float ly = sayfa.Y + Tema.S(14), lx = sayfa.X + Tema.S(12), lw = sayfa.Width - Tema.S(24);
                    Tema.Doldur(g, new RectangleF(lx, ly, lw * 0.45f, Tema.S(6)), Tema.S(2), Renk.KoyuMu ? Renk.AlanKenar : Color.FromArgb(0xDA, 0xDA, 0xDE)); ly += Tema.S(18);
                    foreach (var o in new[] { 1f, 0.95f, 0.7f, 1f, 0.55f, 0.9f, 1f, 0.8f })
                    { Tema.Doldur(g, new RectangleF(lx, ly, lw * o, Tema.S(3)), Tema.S(1.5f), Renk.KoyuMu ? Renk.CizgiKoyu : Color.FromArgb(0xE6, 0xE6, 0xEA)); ly += Tema.S(9); }
                }
                y += oh + Tema.S(14);

                // Ad ve durum
                var (durum, durumRenk, aciklama) = Ozet();
                var fAd = Tema.YaziKalin(Tema.Pt.Baslik); var ad = k.Ad != "" ? k.Ad : "Adı okunamadı";
                float adH = Math.Min(YaziYuk(olc, ad, fAd, w), Tema.S(66)) + Tema.S(4);
                if (ciz) YaziSar(g, ad, fAd, Renk.Yazi, new RectangleF(x, y, w, adH));
                y += adH;
                float dH = YaziYuk(olc, durum, fg, w) + Tema.S(2);
                if (ciz) YaziSar(g, durum, fg, durumRenk, new RectangleF(x, y, w, dH));
                y += dH;
                if (aciklama != "")
                {
                    y += Tema.S(6); float h = YaziYuk(olc, aciklama, fi, w) + Tema.S(2);
                    if (ciz) YaziSar(g, aciklama, fi, Renk.Yazi2, new RectangleF(x, y, w, h));
                    y += h;
                }
                y += Tema.S(12);

                // Düğmeler: tam genişlikte ana düğme, altında yan yana ikincil düğmeler
                bool dugme = !k.ListeSatiri || k.Benzer != null;
                bool iki = !k.ListeSatiri && !kontrol, tek = k.ListeSatiri && k.Benzer != null && yonetir || kontrol && yonetir;
                bool isaret = yonetir && k.Durum == "guncel" && k.Isaret != "";
                int bh = Tema.S(Olcu.Buton), bx = (int)x, bw = (int)w;
                if (!ciz)
                {
                    AcBtn.Visible = dugme; YazdirBtn.Visible = dugme && (iki || tek); KaydetBtn.Visible = dugme && iki; IsaretBtn.Visible = isaret;
                    if (dugme) AcBtn.SetBounds(bx, (int)y, bw, Tema.S(34));
                }
                if (dugme)
                {
                    y += Tema.S(34) + Tema.S(8);
                    if (!ciz && iki) { int yarim = (bw - Tema.S(8)) / 2; YazdirBtn.SetBounds(bx, (int)y, yarim, bh); KaydetBtn.SetBounds(bx + bw - yarim, (int)y, yarim, bh); }
                    else if (!ciz && tek) YazdirBtn.SetBounds(bx, (int)y, bw, bh);
                    if (iki || tek) y += bh + Tema.S(8);
                    if (isaret) { if (!ciz) IsaretBtn.SetBounds(bx, (int)y, bw, bh); y += bh + Tema.S(8); }
                    y += Tema.S(8);
                }

                void Bolum(string metin, bool cizgi)
                {
                    if (cizgi) { if (ciz) Tema.Ayrac(g, x, x + w, y); y += Tema.S(11); }
                    if (ciz && metin != "") Tema.YaziCiz(g, metin, Tema.YaziKalin(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(x, y, w, Tema.S(20)));
                    if (metin != "") y += Tema.S(24);
                }

                // Anahtar - değer satırları; kopyalanabilir değere tıklanınca kopyalanır
                float aw = Tema.S(88), rh = Tema.S(25);
                void Satir(string anahtar, string deger, Color? renk = null, bool kalin = false, string kopya = null, Action<string> kopyala = null)
                {
                    if (string.IsNullOrEmpty(deger)) return;
                    var f = kalin ? Tema.YaziKalin(Tema.Pt.Govde) : fg;
                    float vw = w - aw - (kopya != null ? Tema.S(28) : 0), th = YaziYuk(olc, deger, f, vw), h = Math.Max(rh, th + Tema.S(7));
                    if (ciz)
                    {
                        float ty = y + (rh - fg.GetHeight(g)) / 2f;
                        Tema.YaziCiz(g, anahtar, fg, Renk.Yazi2, new RectangleF(x, y, aw, rh));
                        if (kopya != null)
                        {
                            var ka = new RectangleF(x + aw - Tema.S(6), y, w - aw + Tema.S(6), h); int i = tiklar.Count; var d2 = deger; var ky = k.Id + "|" + kopya;
                            tiklar.Add((ka, () => { kopyalandi = ky; kopyaZaman.Stop(); kopyaZaman.Start(); Invalidate(); kopyala(d2); }));
                            bool tamam = kopyalandi == ky;
                            if (i == uzerinde) Tema.Doldur(g, ka, Tema.S(4), Renk.Hover);
                            if (i == uzerinde || tamam || OdakGorunur && i == odak)
                                Tema.Ikon(g, tamam ? Ik.Tik : Ik.Kopyala, new RectangleF(ka.Right - Tema.S(26), y, Tema.S(22), rh), 14, tamam ? Renk.YesilKoyu : Renk.Yazi2);
                        }
                        if (th < fg.GetHeight(g) * 1.6f) Tema.YaziCiz(g, deger, f, renk ?? Renk.Yazi, new RectangleF(x + aw, y, vw + Tema.S(2), rh)); // anahtarla aynı çizgide
                        else YaziSar(g, deger, f, renk ?? Renk.Yazi, new RectangleF(x + aw, ty, vw, th + Tema.S(2)));
                    }
                    y += h;
                }

                // Profil: öğrencinin iki rapor türünde şu anki durumu (listede hangi satır seçili olursa olsun)
                if (profil && !k.ListeSatiri)
                {
                    Bolum("Öğrenci", dugme);
                    foreach (var tur in new[] { "RAM", "ÇÖZGER" })
                    {
                        var (metin, renk) = TurDurumu(gecmis, tur);
                        Satir(tur, metin, renk);
                    }
                    y += Tema.S(8);
                }

                bool tcVar = k.Tc != "" && !k.Tc.StartsWith("AD:");
                Bolum(k.ListeSatiri ? "Öğrenci" : "Rapor", dugme);
                if (!k.ListeSatiri)
                {
                    var bit = RaporTablosu.BitisTarihi(k);
                    Satir(k.Bitis == "" && !k.Surekli && bit != "" ? "Yenileme" : "Bitiş", bit != "" ? bit : k.SureBilinmiyor || kontrol ? "Okunamadı" : "", bit == "" ? Renk.TuruncuKoyu : (Color?)null, bit == "");
                    Satir("Rapor tarihi", k.Tarih != "" ? RaporIstemci.Tarih(k.Tarih) : kontrol ? "Okunamadı" : "", k.Tarih == "" ? Renk.TuruncuKoyu : (Color?)null, k.Tarih == "");
                }
                var kk = k;
                if (k.No != "" && (k.Tur == "RAM" || k.ListeSatiri)) Satir("Rapor no", k.No, null, false, "no", _ => Kopya?.Invoke(kk, "no"));
                if (tcVar) Satir("TC", k.Tc, null, false, "tc", _ => Kopya?.Invoke(kk, "tc")); else if (kontrol) Satir("TC", "Okunamadı", Renk.TuruncuKoyu, true);
                Satir("Alt tür", k.Alt);
                Satir("Eğitim", k.Egitim);
                if (!k.ListeSatiri && k.Eklendi != "") Satir("Eklendi", Buyuk(RaporIstemci.KisaZaman(k.Eklendi)) + (k.Gonderen != "" && k.Gonderen != "Telegram" ? ", " + k.Gonderen : ""));
                y += Tema.S(8);

                // Veli bilgisi: kapalı gelir, açık bırakılınca açık kalır
                bool veliDugme = false;
                if (VeliGorunur)
                {
                    if (ciz) Tema.Ayrac(g, x, x + w, y);
                    y += Tema.S(7);
                    float hh = Tema.S(28);
                    if (ciz)
                    {
                        var ha = new RectangleF(x - Tema.S(6), y, w + Tema.S(12), hh); int hi = tiklar.Count;
                        tiklar.Add((ha, () => { if (!veliAcik) VeliAc(); else { veliAcik = false; Yerlestir(); } }));
                        if (hi == uzerinde) Tema.Doldur(g, ha, Tema.S(4), Renk.Hover);
                        Tema.YaziCiz(g, "Veli", Tema.YaziKalin(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(x, y, w, hh));
                        Tema.Ikon(g, veliAcik ? Ik.AsagiOk : Ik.Sag, new RectangleF(x + w - Tema.S(16), y, Tema.S(16), hh), 12, Renk.Yazi2);
                        if (!veliAcik) Tema.YaziCiz(g, k.VeliNeden != "" ? "Eksik bilgi var" : "Göster", fi, k.VeliNeden != "" ? Renk.TuruncuKoyu : Renk.Yazi2, new RectangleF(x, y, w - Tema.S(22), hh), StringAlignment.Far);
                    }
                    y += hh;
                    if (veliAcik)
                    {
                        if (!veliVar)
                        {
                            var m = veliHata != "" ? "Alınamadı: " + veliHata : "Alınıyor…"; float h = YaziYuk(olc, m, fi, w) + Tema.S(8);
                            if (ciz) YaziSar(g, m, fi, veliHata != "" ? Renk.HataKoyu : Renk.Yazi2, new RectangleF(x, y + Tema.S(3), w, h));
                            y += h;
                        }
                        else
                        {
                            foreach (var (etiket, deger) in new[] { ("Ad", veliAd), ("Telefon", veliTel), ("Adres", veliAdres) })
                                if (string.IsNullOrWhiteSpace(deger)) Satir(etiket, "Eksik", Renk.TuruncuKoyu, true);
                                else { var e2 = etiket == "Ad" ? "Veli adı" : etiket; Satir(etiket, deger, null, false, "v:" + etiket, d2 => VeliKopya?.Invoke(e2, d2)); }
                            if (k.VeliNeden != "") Satir("Kontrol", char.ToUpper(k.VeliNeden[0], Tr) + k.VeliNeden.Substring(1), Renk.TuruncuKoyu);
                            if (veliElle) Satir("Kaynak", "Elle düzeltildi", Renk.Yazi2);
                            if (!veliDuzeni)
                            {
                                veliDugme = true; y += Tema.S(6);
                                bool eksik = string.IsNullOrWhiteSpace(veliAd) || string.IsNullOrWhiteSpace(veliTel) || string.IsNullOrWhiteSpace(veliAdres);
                                if (!ciz) { var m = eksik ? "Eksikleri tamamla" : "Düzenle"; if (VeliBtn.Text != m) VeliBtn.Text = m; VeliBtn.SetBounds(bx, (int)y, bw, bh); }
                                y += bh;
                            }
                        }
                    }
                    y += Tema.S(8);
                }
                if (!ciz && VeliBtn.Visible != veliDugme) VeliBtn.Visible = veliDugme;

                // Öğrencinin diğer raporları
                if (!kontrol && !k.ListeSatiri && !profil) // profilde hepsi zaten soldaki listede
                {
                    var diger = gecmis.Where(r => r.Id != k.Id).ToList();
                    Bolum("Diğer raporları", true);
                    if (diger.Count == 0) { if (ciz) Tema.YaziCiz(g, "Başka raporu yok", fg, Renk.Yazi2, new RectangleF(x, y, w, rh)); y += rh; }
                    foreach (var r in diger)
                    {
                        float h = Tema.S(28);
                        if (ciz)
                        {
                            var a = new RectangleF(x - Tema.S(6), y, w + Tema.S(12), h); int i = tiklar.Count; var rr = r;
                            tiklar.Add((a, () => Sec?.Invoke(rr)));
                            if (i == uzerinde) Tema.Doldur(g, a, Tema.S(4), Renk.Hover);
                            string yil(string iso) => iso != null && iso.Length >= 4 ? iso.Substring(0, 4) : "";
                            var bas = yil(r.Tarih); var son = r.Surekli ? "süresiz" : r.SonGun?.Year.ToString() ?? "";
                            var (dm, dr, _) = RaporTablosu.Durum(r);
                            Tema.YaziCiz(g, r.Tur != "" ? r.Tur : "?", fg, Renk.Yazi2, new RectangleF(x, y, Tema.S(64), h));
                            Tema.YaziCiz(g, bas != "" && son != "" ? bas + " – " + son : bas + son, fg, r.Durum == "eski" ? Renk.Yazi2 : Renk.Yazi, new RectangleF(x + Tema.S(68), y, Tema.S(90), h));
                            Tema.YaziCiz(g, r.Durum == "eski" ? "eski" : dm, fi, dr, new RectangleF(x + Tema.S(160), y, w - Tema.S(160), h), StringAlignment.Far);
                        }
                        y += h;
                    }
                    if (diger.Count > 1 && Gecmis != null)
                    {
                        float h = Tema.S(28);
                        if (ciz)
                        {
                            var a = new RectangleF(x - Tema.S(6), y, w + Tema.S(12), h); int i = tiklar.Count;
                            tiklar.Add((a, () => Gecmis?.Invoke(kk)));
                            if (i == uzerinde) Tema.Doldur(g, a, Tema.S(4), Renk.Hover);
                            Tema.YaziCiz(g, "Hepsini listede göster", fg, Renk.Vurgu, new RectangleF(x, y, w, h));
                        }
                        y += h;
                    }
                }
                return (int)Math.Ceiling(y + Tema.S(14));
            }
            finally { if (g == null) olc.Dispose(); }
        }

        /// <summary>Bir rapor türünde öğrencinin durumu: geçerli olanın bitişi, yoksa en sonuncusunun dolduğu ya da hiç olmadığı.</summary>
        static (string, Color) TurDurumu(List<RKayit> raporlar, string tur)
        {
            var l = raporlar.Where(r => r.Tur == tur).ToList();
            if (l.Count == 0) return ("Yok", Renk.TuruncuKoyu);
            var r0 = l.Where(r => r.Durum == "guncel").OrderByDescending(r => r.Surekli).ThenByDescending(r => r.SonGun ?? DateTime.MinValue).FirstOrDefault();
            if (r0 == null) return ("Geçerli raporu yok", Renk.HataKoyu);
            var (metin, renk, dikkat) = RaporTablosu.Durum(r0);
            var bit = r0.Surekli ? "" : RaporTablosu.BitisTarihi(r0);
            return (bit != "" ? metin + ", " + bit : metin, dikkat ? renk : Renk.Yazi);
        }

        static string Buyuk(string s) => s.Length > 0 ? char.ToUpper(s[0], Tr) + s.Substring(1) : s;
    }
}
