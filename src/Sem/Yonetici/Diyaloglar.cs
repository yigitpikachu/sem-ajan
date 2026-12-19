using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sem.Ajan;
using Sem.Arayuz;
using Sem.Ortak;

namespace Sem.Yonetici
{
    static class Diyalog
    {
        /// <summary>Önizleme için: Metin diyaloğunun penceresi (gösterilmeden).</summary>
        public static ModernForm MetinFormu(string baslik, string aciklama, string varsayilan, string tamam = "Tamam")
        {
            var f = new ModernForm(baslik, 460, 250);
            var a = Yazi.Etiket(aciklama, 10f, false, Renk.Yazi2, false); a.SetBounds(0, 0, f.Icerik.Width, Tema.S(48));
            var g = new Giris { Text = varsayilan, Location = new Point(0, Tema.S(56)), Width = f.Icerik.Width };
            f.Icerik.Controls.Add(a); f.Icerik.Controls.Add(g);
            AltDugmeler(f, tamam);
            return f;
        }

        public static string Metin(IWin32Window sahip, string baslik, string aciklama, string varsayilan, string tamam = "Tamam")
        {
            using (var f = new ModernForm(baslik, 460, 250))
            {
                var a = Yazi.Etiket(aciklama, 10f, false, Renk.Yazi2, false); a.SetBounds(0, 0, f.Icerik.Width, Tema.S(48));
                var g = new Giris { Text = varsayilan, Location = new Point(0, Tema.S(56)), Width = f.Icerik.Width };
                f.Icerik.Controls.Add(a); f.Icerik.Controls.Add(g);
                var ok = AltDugmeler(f, tamam);
                string sonuc = null;
                ok.Click += (s, e) => { sonuc = g.Text; f.DialogResult = DialogResult.OK; f.Close(); };
                g.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; sonuc = g.Text; f.DialogResult = DialogResult.OK; f.Close(); } };
                f.Shown += (s, e) => g.Focus();
                return f.ShowDialog(sahip) == DialogResult.OK ? sonuc : null;
            }
        }

        public static Buton AltDugmeler(ModernForm f, string tamamMetni, ButonTuru tur = ButonTuru.Birincil, string ikon = "")
        {
            var tamam = new Buton(tamamMetni, ikon, tur) { Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            tamam.Width = Math.Max(tamam.Width, Tema.S(96));
            var vazgec = new Buton("Vazgeç", "", ButonTuru.Ikincil) { Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            vazgec.Width = Math.Max(vazgec.Width, Tema.S(84));
            tamam.Location = new Point(f.Icerik.Width - tamam.Width, f.Icerik.Height - tamam.Height);
            vazgec.Location = new Point(tamam.Left - vazgec.Width - Tema.S(8), tamam.Top);
            vazgec.Click += (s, e) => { f.DialogResult = DialogResult.Cancel; f.Close(); };
            f.Icerik.Controls.Add(tamam); f.Icerik.Controls.Add(vazgec);
            return tamam;
        }

        public static Label Baslik(Control kap, string metin, int y)
        {
            var l = Yazi.Etiket(metin, 9.5f, true, Renk.Yazi2); l.Location = new Point(0, y); kap.Controls.Add(l); return l;
        }

        /// <summary>Saat metnini çözer ("18", "830", "1830", "18.30", "18:30" → 18:30). 00:00–23:59 dışı geçersiz.</summary>
        public static bool SaatCoz(string metin, out TimeSpan saat)
        {
            saat = TimeSpan.Zero;
            var d = Arayuz.SaatTarih.Saat(metin);
            if (d == null) return false;
            saat = new TimeSpan(int.Parse(d.Substring(0, 2)), int.Parse(d.Substring(3, 2)), 0);
            return true;
        }
    }

    /// <summary>Yönetim ekranına giriş.</summary>
    class GirisFormu : ModernForm
    {
        public GirisFormu(Func<string, bool> dogrula, bool anaPc, bool kayitli = false, bool kilitli = false)
            : base(null, 332, anaPc ? 216 : 180)
        {
            Text = "Sem Ajan"; ShowInTaskbar = true; StartPosition = FormStartPosition.CenterScreen;
            int g = Icerik.Width;
            var logo = new PictureBox { Image = Tema.Logo(), SizeMode = PictureBoxSizeMode.Zoom, Size = Tema.S(40, 40) };
            var baslik = Yazi.Etiket("Sem Ajan", Tema.Pt.Baslik, true, Renk.Yazi, false);
            baslik.SetBounds(Tema.S(52), 0, g - Tema.S(80), Tema.S(22));
            var alt = Yazi.Etiket(kilitli ? "Oturum kilitli" : "Bilgisayar yönetimi", Tema.Pt.Govde, false, Renk.Yazi2, false);
            alt.SetBounds(Tema.S(52), Tema.S(22), g - Tema.S(64), Tema.S(20));
            bool kaydiKullan = anaPc && kayitli && !kilitli;
            var sifre = new Giris(true) { Location = Tema.P(0, 56), Width = g, Bicim = GirisBicimi.Yok,
                Ipucu = kaydiKullan ? "Kayıtlı şifreyle giriş yap" : "Yönetici şifresi", TabIndex = 0 };
            var hatirla = new Anahtar("Şifreyi hatırla") { Location = Tema.P(0, 92), Width = g, Acik = kayitli,
                Visible = anaPc, TabIndex = 1, AccessibleName = "Şifreyi hatırla", AccessibleRole = AccessibleRole.CheckButton };
            var hata = Yazi.Etiket("", Tema.Pt.Govde, false, Renk.HataKoyu, false);
            hata.SetBounds(0, Tema.S(anaPc ? 128 : 92), g, Tema.S(20));
            var gir = new Buton("Giriş yap", "", ButonTuru.Birincil) { Location = Tema.P(0, anaPc ? 152 : 116), Width = g, TabIndex = 2 };
            Icerik.Controls.AddRange(new Control[] { logo, baslik, alt, sifre, hatirla, hata, gir });

            void ElleGir()
            {
                kaydiKullan = false;
                sifre.Ipucu = "Yönetici şifresi";
            }
            sifre.TextChanged += (s, e) => { if (kaydiKullan) ElleGir(); };
            hatirla.Degisti += (s, e) =>
            {
                if (hatirla.Acik) return;
                ElleGir();
                if (!AjanAyar.SifreyiUnut())
                {
                    hatirla.Acik = true;
                    hata.Text = "Kayıtlı şifre silinemedi.";
                }
            };
            int deneme = 0;
            Action dene = () =>
            {
                string aday = sifre.Text;
                if (kaydiKullan)
                {
                    try { aday = AjanAyar.HatirlananSifre(); }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.Cryptography.CryptographicException)
                    {
                        hata.Text = "Kayıt okunamadı. Şifrenizi girin.";
                        hatirla.Acik = false; sifre.Focus(); return;
                    }
                }
                if (string.IsNullOrEmpty(aday)) { sifre.Focus(); return; }
                if (dogrula(aday))
                {
                    if (anaPc && hatirla.Acik && !kaydiKullan)
                    {
                        try { AjanAyar.SifreHatirla(aday); }
                        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.Cryptography.CryptographicException)
                        {
                            MesajKutusu.Bilgi(this, "Şifre kaydedilemedi", "Bir sonraki girişte şifrenizi tekrar girin.", true);
                        }
                    }
                    sifre.Text = ""; DialogResult = DialogResult.OK; Close(); return;
                }
                deneme++; hata.Text = deneme >= 3 ? "Çok fazla hatalı deneme." : "Şifre yanlış, tekrar deneyin.";
                if (kaydiKullan) hatirla.Acik = false;
                sifre.Text = ""; sifre.Focus();
                if (deneme >= 3) { DialogResult = DialogResult.Cancel; Close(); }
            };
            gir.Click += (s, e) => dene();
            sifre.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; dene(); } };
            Shown += (s, e) => { Activate(); sifre.Focus(); };
        }
    }

    class DuyuruYazForm : ModernForm
    {
        readonly Giris bas, metin;
        public string Baslik => bas.Text.Trim();
        public string Metin => metin.Text.Trim();

        /// <summary>B04: hazır mesaj çipleri, başlık, mesaj, alıcılar (gri kutuda mavi çipler), altta kısa açıklama ve Gönder.</summary>
        public DuyuruYazForm(int kisi, string ek = "", IEnumerable<string> alicilar = null) : base("Duyuru gönder", 528, 470)
        {
            SabitBoyut = true;
            int g = Icerik.Width, y = 0;
            if (kisi > 0) AltBaslik = kisi + " bilgisayar";
            var hz = Yazi.Etiket("Hazır:", Tema.Pt.Govde, false, Renk.Yazi2, false); hz.TextAlign = ContentAlignment.MiddleLeft;
            using (var gr = CreateGraphics()) hz.SetBounds(0, y, (int)Tema.Olc(gr, hz.Text, hz.Font) + Tema.S(10), Tema.S(Olcu.ButonKucuk));
            Icerik.Controls.Add(hz);
            int x = hz.Right + Tema.S(4);
            var cipler = new List<Buton>();
            bas = new Giris { Text = "Duyuru", Ipucu = "Başlık", Width = g };
            metin = new Giris(false, true) { Ipucu = "Mesaj", Width = g, Height = Tema.S(92) };
            foreach (var (b0, m) in new[] {
                ("Toplantı", "Öğretmenler odasında 10 dakika sonra kısa bir toplantı yapılacaktır."),
                ("Mesai bitiyor", "Mesai bitiyor. Bilgisayarlar birazdan kapanacak, lütfen işlerinizi kaydedin."),
                ("Yemek", "Yemek hazır, afiyet olsun!"),
                ("Ders bitiyor", "Ders süresi bitmek üzere. Lütfen çalışmalarınızı kaydedin.") })
            {
                var b = b0;
                var btn = new Buton(b, "", ButonTuru.Ikincil) { Height = Tema.S(Olcu.ButonKucuk) };
                btn.BoyutAyarla(); btn.Location = new Point(x, y); x += btn.Width + Tema.S(6);
                btn.Click += (s, e) => { bas.Text = b == "Yemek" ? "Duyuru" : b; metin.Text = m; foreach (var c in cipler) c.Secili = c == btn; metin.Focus(); };
                cipler.Add(btn); Icerik.Controls.Add(btn);
            }
            y += Tema.S(Olcu.ButonKucuk) + Tema.S(14);
            bas.Location = new Point(0, y); y += bas.Height + Tema.S(10);
            metin.Location = new Point(0, y); y += metin.Height + Tema.S(10);
            Icerik.Controls.Add(bas); Icerik.Controls.Add(metin);
            var adlar = alicilar?.ToList() ?? new List<string>();
            if (adlar.Count > 0)
            {
                var kutu = new AliciKutusu(adlar) { Location = new Point(0, y), Width = g };
                Icerik.Controls.Add(kutu); y = kutu.Bottom + Tema.S(10);
            }
            var ok = Diyalog.AltDugmeler(this, "Gönder", ButonTuru.Birincil, Ik.Megafon);
            var acik = Yazi.Etiket((kisi > 0 ? "Ekranın ortasında görünür, Tamam'a basılana kadar kapanmaz." : "") + (ek != "" ? (kisi > 0 ? " " : "") + ek : ""), Tema.Pt.Ikincil, false, Renk.Yazi2, false);
            int sol = Icerik.Controls.OfType<Buton>().Where(c => (c.Anchor & AnchorStyles.Bottom) != 0).Min(c => c.Left) - Tema.S(16);
            acik.SetBounds(0, ok.Top - Tema.S(6), sol, ok.Height + Tema.S(12)); acik.TextAlign = ContentAlignment.MiddleLeft; acik.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            Icerik.Controls.Add(acik);
            Height -= ok.Top - y - Tema.S(8);
            ok.Click += (s, e) => { if (Metin == "") { metin.Focus(); return; } DialogResult = DialogResult.OK; Close(); };
            Shown += (s, e) => metin.Focus();
        }

        /// <summary>Alıcılar: gri kutuda mavi çipler (yalnız gösterim).</summary>
        class AliciKutusu : Control
        {
            readonly List<string> adlar;
            public AliciKutusu(List<string> adlar)
            {
                this.adlar = adlar;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
                BackColor = Renk.Zemin; Height = Tema.S(44);
            }
            protected override void OnResize(EventArgs e)
            {
                base.OnResize(e);
                using (var g = CreateGraphics()) { int h = (int)Diz(g, false) ; if (h != Height) Height = h; }
            }
            float Diz(Graphics g, bool ciz)
            {
                float x = Tema.S(8), y = Tema.S(8), h = Tema.S(26);
                var f = Tema.YaziKalin(Tema.Pt.Ikincil);
                if (ciz) Tema.Doldur(g, new RectangleF(0, 0, Width, Height), Tema.S(Olcu.KartYaricap), Renk.Alan);
                foreach (var ad in adlar)
                {
                    float w = Tema.Olc(g, ad, f) + Tema.S(20);
                    if (x + w > Width - Tema.S(8) && x > Tema.S(8)) { x = Tema.S(8); y += h + Tema.S(6); }
                    if (ciz)
                    {
                        Tema.Doldur(g, new RectangleF(x, y, w, h), h / 2, Renk.Ton(Renk.Mavi, 0.14));
                        Tema.YaziCiz(g, ad, f, Renk.MaviKoyu, new RectangleF(x, y, w, h), StringAlignment.Center);
                    }
                    x += w + Tema.S(6);
                }
                return y + h + Tema.S(8);
            }
            protected override void OnPaint(PaintEventArgs e) { Tema.Kaliteli(e.Graphics); Diz(e.Graphics, true); }
        }
    }

    class KapanmaForm : ModernForm
    {
        readonly Anahtar otomatik;
        readonly Anahtar[] gun = new Anahtar[7];
        readonly Giris[] saat = new Giris[7];
        readonly Adim uyari, erteleDk, erteleHak;
        public Mesaj Sonuc;

        public KapanmaForm(Mesaj ornek, int kisi) : base("Kapanma saatleri", 560, 690)
        {
            int g = Icerik.Width;
            var a = Yazi.Etiket("Seçili " + kisi + " bilgisayara uygulanacak.", 10f, false, Renk.Yazi2); a.Location = new Point(0, 0);
            Icerik.Controls.Add(a);
            otomatik = new Anahtar("Otomatik kapanma", "Kapalıysa bu bilgisayarlar hiç otomatik kapanmaz (ör. yönetici bilgisayarı).") { Location = new Point(0, Tema.S(34)), Width = g, Acik = ornek["otomatik"] != "0" };
            Icerik.Controls.Add(otomatik);

            var kart = new KartPanel { Location = new Point(0, Tema.S(100)), Size = new Size(g, Tema.S(7 * 40 + 24)), BackColor = Renk.Zemin, Golge = false };
            Icerik.Controls.Add(kart);
            int y = Tema.S(10);
            foreach (int d in new[] { 1, 2, 3, 4, 5, 6, 0 })
            {
                var deger = ornek.Alan.ContainsKey("kapanma_" + AjanAyar.GunKod[d]) ? ornek["kapanma_" + AjanAyar.GunKod[d]] : (d == 6 ? "17:00" : "18:00");
                TimeSpan t; bool var_ = Diyalog.SaatCoz(deger, out t);
                saat[d] = new Giris { Text = var_ ? t.ToString(@"hh\:mm") : (d == 6 ? "17:00" : "18:00"), Width = Tema.S(92), Location = new Point(g - Tema.S(110), y), Height = Tema.S(36), Enabled = var_ };
                saat[d].Kutu.TextAlign = HorizontalAlignment.Center; saat[d].Kutu.MaxLength = 5;
                gun[d] = new Anahtar(AjanAyar.GunAd[d], "") { Location = new Point(Tema.S(18), y + Tema.S(2)), Width = g - Tema.S(150), Acik = var_, BackColor = Renk.Yuzey };
                int dd = d;
                gun[d].Degisti += (s, e) => saat[dd].Enabled = gun[dd].Acik;
                kart.Controls.Add(gun[d]); kart.Controls.Add(saat[d]);
                y += Tema.S(40);
            }
            var not = Yazi.Etiket("Kapalı günlerde bilgisayar otomatik kapanmaz.", 9f, false, Renk.Yazi3); not.Location = new Point(0, kart.Bottom + Tema.S(6));
            Icerik.Controls.Add(not);

            y = kart.Bottom + Tema.S(34);
            uyari = Satir("Kaç dakika önce uyarı çıksın", ornek["uyari_dk"], 5, 1, 30, "dk", ref y);
            erteleDk = Satir("Ertele düğmesi kaç dakika ertelesin", ornek["ertele_dk"], 15, 1, 120, "dk", ref y);
            erteleHak = Satir("Günde en fazla kaç kez ertelenebilsin", ornek["ertele_hak"], 2, 0, 10, "kez", ref y);

            var ok = Diyalog.AltDugmeler(this, "Kaydet", ButonTuru.Birincil);
            ok.Click += (s, e) =>
            {
                var m = new Mesaj("AYAR");
                for (int d = 0; d < 7; d++)
                {
                    TimeSpan t = TimeSpan.Zero;
                    if (gun[d].Acik && !Diyalog.SaatCoz(saat[d].Text, out t)) { MesajKutusu.Bilgi(this, "Saat hatalı", AjanAyar.GunAd[d] + " için saati 18:00 biçiminde yazın.", true); return; }
                    m["kapanma_" + AjanAyar.GunKod[d]] = gun[d].Acik ? t.ToString(@"hh\:mm") : "";
                }
                m["uyari_dk"] = uyari.Deger.ToString(); m["ertele_dk"] = erteleDk.Deger.ToString(); m["ertele_hak"] = erteleHak.Deger.ToString();
                m["otomatik"] = otomatik.Acik ? "1" : "0";
                Sonuc = m; DialogResult = DialogResult.OK; Close();
            };
        }

        Adim Satir(string etiket, string deger, int vars, int min, int max, string birim, ref int y)
        {
            int v; if (!int.TryParse(deger, out v)) v = vars;
            var l = Yazi.Etiket(etiket, 10f); l.Location = new Point(0, y + Tema.S(8));
            var a = new Adim(min, max, v, birim) { Location = new Point(Icerik.Width - Tema.S(140), y) };
            Icerik.Controls.Add(l); Icerik.Controls.Add(a);
            y += Tema.S(42);
            return a;
        }
    }

    /// <summary>Küçük, yuvarlak köşeli işaret kutusu.</summary>
    class IsaretKutusu : Control
    {
        bool isaretli;
        public bool Isaretli { get => isaretli; set { isaretli = value; Invalidate(); } }
        public IsaretKutusu()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Size = Tema.S(40, 30); Cursor = Cursors.Hand;
        }
        protected override void OnClick(EventArgs e) { Isaretli = !Isaretli; base.OnClick(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            float k = Tema.S(20);
            var r = new RectangleF((Width - k) / 2f, (Height - k) / 2f, k, k);
            using (var yol = Tema.Yuvarlak(r, Tema.S(6)))
            {
                if (isaretli) { using (var b = new SolidBrush(Renk.Mavi)) g.FillPath(b, yol); Tema.IkonCiz(g, Ik.Tik, 8.5f, Color.White, r); }
                else using (var b = new SolidBrush(Renk.Yuzey)) using (var pen = new Pen(Renk.CizgiKoyu, Tema.S(1.5f))) { g.FillPath(b, yol); g.DrawPath(pen, yol); }
            }
        }
    }

    /// <summary>
    /// Açılış ve kapanış: üstte merkezin programı (açık günler, gün gün açılış ve kapanış saati),
    /// yanda her bilgisayar için "Genel / Özel saat / Hiç" seçimi. Uyarı ve erteleme "Gelişmiş"te.
    /// </summary>
    class AcKapForm : ModernForm
    {
        readonly YonetimAyar ayar;
        readonly Anahtar[] gun = new Anahtar[7];
        readonly Giris[] acSaat = new Giris[7], kapSaat = new Giris[7];
        readonly Anahtar acilista;
        readonly Adim uyari, erteleDk, erteleHak;
        readonly Func<Pc, bool> yoneticiMi;
        // mod: "" = genel (programdaki saat), "-" = hiç, "08:30" = özel saat
        readonly List<(Pc Pc, string[] Mod)> satirlar = new List<(Pc, string[])>();

        public AcKapForm(YonetimAyar ayar, List<Pc> pcler, Func<Pc, bool> yoneticiMi) : base("Açılış ve kapanış", 880, 640)
        {
            SabitBoyut = true; this.ayar = ayar; this.yoneticiMi = yoneticiMi;
            int g = Icerik.Width, L = Tema.S(400), x2 = L + Tema.S(36), R = g - x2;
            int kw = Tema.S(76), kolAc = L - Tema.S(16) - 2 * kw - Tema.S(10), kolKap = L - Tema.S(16) - kw;

            // ---------------- Sol: program
            var u1 = Yazi.UstBaslik("Program", Renk.Yazi3); u1.Location = new Point(0, 0); Icerik.Controls.Add(u1);
            foreach (var (metin, x) in new[] { ("Açılış", kolAc), ("Kapanış", kolKap) })
            {
                var h = Yazi.Etiket(metin, 8.5f, true, Renk.Yazi2, false); h.TextAlign = ContentAlignment.BottomCenter; h.SetBounds(x, 0, kw, Tema.S(20)); Icerik.Controls.Add(h);
            }
            var kart = new KartPanel { Location = new Point(0, Tema.S(24)), Size = new Size(L, Tema.S(7 * 36 + 14)), BackColor = Renk.Zemin, Golge = false };
            Icerik.Controls.Add(kart);
            int y = Tema.S(8);
            foreach (int d in new[] { 1, 2, 3, 4, 5, 6, 0 })
            {
                TimeSpan t; bool acik = Diyalog.SaatCoz(ayar.Kapanma[d], out t);
                kapSaat[d] = SaatKutusu(acik ? t.ToString(@"hh\:mm") : (d == 6 ? "17:00" : "18:00"), new Point(kolKap, y), acik, "");
                acSaat[d] = SaatKutusu(acik ? ayar.Acilis[d] : "", new Point(kolAc, y), acik, "yok");
                gun[d] = new Anahtar(AjanAyar.GunAd[d]) { Location = new Point(Tema.S(16), y + Tema.S(1)), Width = kolAc - Tema.S(24), Acik = acik, BackColor = Renk.Yuzey };
                int dd = d;
                gun[d].Degisti += (s, e) => { foreach (var k in new[] { acSaat[dd], kapSaat[dd] }) { k.Enabled = gun[dd].Acik; k.Invalidate(); } };
                kart.Controls.Add(gun[d]); kart.Controls.Add(acSaat[d]); kart.Controls.Add(kapSaat[d]);
                y += Tema.S(36);
            }
            y = kart.Bottom + Tema.S(6);
            var n1 = Yazi.Etiket("Açılış boşsa o gün saatle açılmaz. Kapalı günlerde bilgisayarlar açılmaz ve otomatik kapanmaz.", 9f, false, Renk.Yazi3, false);
            n1.SetBounds(0, y, L, Tema.S(36)); Icerik.Controls.Add(n1);
            y += Tema.S(44);
            acilista = new Anahtar("Müdür açılınca diğerlerini de aç", "Günün ilk açılışında; özel saati olan kendi saatini bekler") { Location = new Point(0, y), Width = L, Acik = ayar.AcilistaAc };
            Icerik.Controls.Add(acilista);
            y += Tema.S(62);

            // Gelişmiş: uyarı ve erteleme (katlanır)
            var gelismis = new Buton("Uyarı ve erteleme · " + ayar.UyariDk + " dk önce uyarır, " + ayar.ErteleHak + " kez " + ayar.ErteleDk + " dk ertelenir", Ik.Ayar, ButonTuru.Sade) { Location = new Point(0, y) };
            Icerik.Controls.Add(gelismis);
            y += gelismis.Height + Tema.S(6);
            var gp = new Panel { Location = new Point(0, y), Size = new Size(L, Tema.S(3 * 42)), BackColor = Renk.Zemin, Visible = false };
            Icerik.Controls.Add(gp);
            int gy = 0;
            uyari = Satir(gp, "Kaç dakika önce uyarsın", ayar.UyariDk, 1, 30, "dk", L, ref gy);
            erteleDk = Satir(gp, "Ertele kaç dakika", ayar.ErteleDk, 1, 120, "dk", L, ref gy);
            erteleHak = Satir(gp, "Günde en fazla erteleme", ayar.ErteleHak, 0, 10, "kez", L, ref gy);
            gelismis.Click += (s, e) =>
            {
                gp.Visible = !gp.Visible;
                int fark = gp.Visible ? Math.Max(0, gp.Bottom + Tema.S(90) - Icerik.Height) : -Math.Max(0, ClientSize.Height - Tema.S(640));
                if (fark != 0) { Height += fark; Top -= fark / 2; }
            };

            // ---------------- Sağ: bilgisayarlar
            var u4 = Yazi.UstBaslik("Bilgisayarlar", Renk.Yazi3); u4.Location = new Point(x2, 0); Icerik.Controls.Add(u4);
            int cw = Tema.S(86), sutunAc = R - Tema.S(18) - 2 * cw - Tema.S(16), sutunKap = R - Tema.S(18) - cw - Tema.S(8);
            foreach (var (metin, x) in new[] { ("Açılış", sutunAc), ("Kapanış", sutunKap) })
            {
                var h = Yazi.Etiket(metin, 8.5f, true, Renk.Yazi2, false); h.TextAlign = ContentAlignment.BottomCenter; h.SetBounds(x2 + x, 0, cw, Tema.S(20)); Icerik.Controls.Add(h);
            }
            int listeAlt = Icerik.Height - Tema.S(110);
            var lkart = new KartPanel { Location = new Point(x2, Tema.S(24)), Size = new Size(R, listeAlt - Tema.S(24)), BackColor = Renk.Zemin, Golge = false, Padding = Tema.Pd(2, 8, 2, 8), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left };
            var liste = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Renk.Yuzey };
            lkart.Controls.Add(InceKaydirma.Sar(liste));
            Icerik.Controls.Add(lkart);
            int sy = 0;
            var ipucuAc = new ToolTip();
            FormClosed += (s, e) => ipucuAc.Dispose();
            foreach (var p in pcler.OrderBy(p => yoneticiMi(p) ? 0 : 1).ThenBy(p => Gruplar.Sira(p.Grup)).ThenBy(p => p.Baslik, StringComparer.CurrentCultureIgnoreCase))
            {
                bool yon = yoneticiMi(p);
                var sat = new Panel { Location = new Point(0, sy), Size = new Size(R - Tema.S(18), Tema.S(44)), BackColor = Renk.Yuzey };
                var renk = Gruplar.KodRengi(p.Grup);
                var ad = p.Baslik; var alt = yon ? "Diğerlerini o açar" : p.Mac == "" ? "Bir kez açılınca uzaktan açılır" : Gruplar.Ad(p.Grup);
                if (!yon && p.Mac == "") ipucuAc.SetToolTip(sat, Gruplar.Ad(p.Grup) + ": uzaktan açılış sinyali için bilgisayarın bir kez açılmış olması gerekir");
                sat.Paint += (s, e) =>
                {
                    var gg = e.Graphics; Tema.Kaliteli(gg);
                    using (var b = new SolidBrush(renk)) gg.FillEllipse(b, Tema.S(14), Tema.S(18), Tema.S(8), Tema.S(8));
                    Tema.YaziCiz(gg, ad, Tema.YaziKalin(9.75f), Renk.Yazi, new RectangleF(Tema.S(30), Tema.S(4), sutunAc - Tema.S(36), Tema.S(20)));
                    Tema.YaziCiz(gg, alt, Tema.Yazi(8.25f), Renk.Yazi3, new RectangleF(Tema.S(30), Tema.S(22), sutunAc - Tema.S(36), Tema.S(18)));
                };
                string ozel;
                var mod = new[]
                {
                    yon ? "-" : ayar.Acilmayan.Contains(p.Ad) ? "-" : ayar.AcilisOzel.TryGetValue(p.Ad, out ozel) ? ozel : "",
                    yon && !ayar.YoneticiAyarli ? "-" : ayar.Kapanmayan.Contains(p.Ad) ? "-" : ayar.KapanisOzel.TryGetValue(p.Ad, out ozel) ? ozel : "",
                };
                for (int i = 0; i < 2; i++)
                {
                    var c = new Buton("", "", ButonTuru.Ikincil) { Location = new Point(i == 0 ? sutunAc : sutunKap, Tema.S(5)) };
                    int ii = i;
                    Action yaz = () => { c.Text = mod[ii] == "" ? "Genel" : mod[ii] == "-" ? "Hiç" : mod[ii]; c.BoyutAyarla(); c.Width = cw; };
                    yaz();
                    if (yon && i == 0) { c.Text = "—"; c.Enabled = false; }
                    else c.Click += (s, e) => new AcilirMenu()
                        .Ekle("Genel (programdaki saat)", Ik.Takvim, () => { mod[ii] = ""; yaz(); })
                        .Ekle("Özel saat…", Ik.Saat, () => { var t = SaatForm.Sor(this, ad + (ii == 0 ? " · açılış" : " · kapanış"), mod[ii].Contains(":") ? mod[ii] : ii == 0 ? "08:30" : "18:00"); if (t != null) { mod[ii] = t; yaz(); } })
                        .Ekle(ii == 0 ? "Hiç (sabah açılmasın)" : "Hiç (otomatik kapanmasın)", Ik.Duraklat, () => { mod[ii] = "-"; yaz(); })
                        .Goster(c, false);
                    sat.Controls.Add(c);
                }
                liste.Controls.Add(sat);
                satirlar.Add((p, mod));
                sy += Tema.S(46);
            }
            if (pcler.Count == 0)
            {
                var bos = Yazi.Etiket("Henüz bilgisayar yok.", 10f, false, Renk.Yazi3); bos.BackColor = Renk.Yuzey; bos.Location = Tema.P(16, 12); liste.Controls.Add(bos);
            }
            var n2 = Yazi.Etiket("Özel saat, açık günlerin hepsinde geçerli. Saatli açma için Müdür o saatte açık olmalı. Kapalı bilgisayarlara ayarlar açıldıklarında uygulanır.", 9f, false, Renk.Yazi3, false);
            n2.SetBounds(x2, listeAlt + Tema.S(6), R, Tema.S(48)); n2.Anchor = AnchorStyles.Bottom | AnchorStyles.Left; Icerik.Controls.Add(n2);

            var ok = Diyalog.AltDugmeler(this, "Kaydet", ButonTuru.Birincil);
            ok.Click += (s, e) => Kaydet();
        }

        Giris SaatKutusu(string metin, Point yer, bool etkin, string ipucu)
        {
            var k = new Giris { Text = metin, Width = Tema.S(76), Height = Tema.S(34), Location = yer, Enabled = etkin, Bicim = GirisBicimi.Saat };
            if (ipucu != "") k.Ipucu = ipucu;
            k.Kutu.TextAlign = HorizontalAlignment.Center; k.Kutu.MaxLength = 5;
            return k;
        }

        Adim Satir(Panel kap, string etiket, int deger, int min, int max, string birim, int L, ref int y)
        {
            var l = Yazi.Etiket(etiket, 10f); l.Location = new Point(0, y + Tema.S(8));
            var a = new Adim(min, max, deger, birim); a.Location = new Point(L - a.Width, y);
            kap.Controls.Add(l); kap.Controls.Add(a);
            y += Tema.S(42);
            return a;
        }

        void Kaydet()
        {
            var kap = new string[7]; var ac = new string[7];
            for (int d = 0; d < 7; d++)
            {
                if (!gun[d].Acik) { kap[d] = ""; ac[d] = ""; continue; }
                TimeSpan tk;
                if (!Diyalog.SaatCoz(kapSaat[d].Text, out tk)) { MesajKutusu.Bilgi(this, "Saat hatalı", AjanAyar.GunAd[d] + " kapanış saatini 18:00 biçiminde yazın.", true); return; }
                kap[d] = tk.ToString(@"hh\:mm");
                if (acSaat[d].Text.Trim() != "")
                {
                    TimeSpan ta;
                    if (!Diyalog.SaatCoz(acSaat[d].Text, out ta)) { MesajKutusu.Bilgi(this, "Saat hatalı", AjanAyar.GunAd[d] + " açılış saatini 08:30 biçiminde yazın ya da boş bırakın.", true); return; }
                    ac[d] = ta.ToString(@"hh\:mm");
                }
                else ac[d] = "";
            }
            for (int d = 0; d < 7; d++) { ayar.Kapanma[d] = kap[d]; ayar.Acilis[d] = ac[d]; }
            ayar.AcilistaAc = acilista.Acik;
            ayar.SabahSaat = "";
            ayar.UyariDk = uyari.Deger; ayar.ErteleDk = erteleDk.Deger; ayar.ErteleHak = erteleHak.Deger;
            foreach (var x in satirlar)
            {
                var ad = x.Pc.Ad;
                ayar.Acilmayan.Remove(ad); ayar.AcilisOzel.Remove(ad); ayar.Kapanmayan.Remove(ad); ayar.KapanisOzel.Remove(ad);
                if (x.Mod[0] == "-") ayar.Acilmayan.Add(ad); else if (x.Mod[0] != "") ayar.AcilisOzel[ad] = x.Mod[0];
                if (x.Mod[1] == "-") ayar.Kapanmayan.Add(ad); else if (x.Mod[1] != "") ayar.KapanisOzel[ad] = x.Mod[1];
                if (yoneticiMi(x.Pc)) { ayar.Acilmayan.Remove(ad); ayar.AcilisOzel.Remove(ad); ayar.YoneticiAyarli = true; }
            }
            ayar.AcKapTanimli = true;
            ayar.Sabah = ayar.AcilistaAc || ayar.Acilis.Any(x => x != "") || ayar.AcilisOzel.Count > 0;
            DialogResult = DialogResult.OK; Close();
        }
    }

    /// <summary>Tek bir saat sorar (ör. bilgisayara özel açılış saati).</summary>
    class SaatForm : ModernForm
    {
        readonly Giris kutu;
        public string Saat;

        SaatForm(string baslik, string saat) : base("Özel saat", 380, 250)
        {
            int g = Icerik.Width;
            var a = Yazi.Etiket(baslik, 10f, true, Renk.Yazi, false); a.SetBounds(0, 0, g, Tema.S(24)); a.AutoEllipsis = true;
            var b = Yazi.Etiket("Açık günlerin hepsinde bu saat kullanılır.", 9f, false, Renk.Yazi3, false); b.SetBounds(0, Tema.S(26), g, Tema.S(20));
            kutu = new Giris { Text = saat, Width = Tema.S(110), Height = Tema.S(38), Location = new Point(0, Tema.S(56)) };
            kutu.Kutu.TextAlign = HorizontalAlignment.Center; kutu.Kutu.MaxLength = 5;
            Icerik.Controls.AddRange(new Control[] { a, b, kutu });
            var ok = Diyalog.AltDugmeler(this, "Tamam", ButonTuru.Birincil);
            Action tamam = () =>
            {
                TimeSpan t;
                if (!Diyalog.SaatCoz(kutu.Text, out t)) { MesajKutusu.Bilgi(this, "Saat hatalı", "Saati 08:30 biçiminde yazın.", true); return; }
                Saat = t.ToString(@"hh\:mm"); DialogResult = DialogResult.OK; Close();
            };
            ok.Click += (s, e) => tamam();
            kutu.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; tamam(); } };
            Shown += (s, e) => { kutu.Kutu.Focus(); kutu.Kutu.SelectAll(); };
        }

        public static string Sor(IWin32Window sahip, string baslik, string saat)
        {
            using (var f = new SaatForm(baslik, saat)) return f.ShowDialog(sahip) == DialogResult.OK ? f.Saat : null;
        }
    }

    class YaziciForm : ModernForm
    {
        /// <summary>Merkezdeki Canon i-SENSYS X 1643P'nin adresi.</summary>
        public const string VarsayilanIp = "192.168.1.50";
        readonly Giris klasor, ip, ad, surucu;
        public string Klasor => klasor.Text.Trim();
        public string Ip => ip.Text.Trim();
        public string Ad => ad.Text.Trim();
        public string Surucu => surucu.Text.Trim();

        public YaziciForm() : base("Yazıcı kur", 560, 560)
        {
            int g = Icerik.Width;
            var a = Yazi.Etiket("Canon'un sitesinden indirdiğiniz sürücü dosyasını çift tıklayıp bir klasöre açın, sonra o klasörü seçin (içinde .inf dosyası olan klasör).", 10f, false, Renk.Yazi2, false);
            a.SetBounds(0, 0, g, Tema.S(48)); Icerik.Controls.Add(a);

            Diyalog.Baslik(Icerik, "Sürücü klasörü", Tema.S(60));
            klasor = new Giris { Location = new Point(0, Tema.S(84)), Width = g - Tema.S(112), Ipucu = "Klasör seçin" };
            var sec = new Buton("Seç…", Ik.Klasor, ButonTuru.Ikincil) { Location = new Point(g - Tema.S(104), Tema.S(84)), Width = Tema.S(104), Height = Tema.S(42) };
            sec.Click += (s, e) => { using (var d = new FolderBrowserDialog { Description = "Sürücü klasörünü seçin" }) if (d.ShowDialog(this) == DialogResult.OK) klasor.Text = d.SelectedPath; };
            Diyalog.Baslik(Icerik, "Yazıcının IP adresi", Tema.S(140));
            ip = new Giris { Text = VarsayilanIp, Location = new Point(0, Tema.S(164)), Width = Tema.S(220), Ipucu = "ör. 192.168.1.50" };
            var ipNot = Yazi.Etiket("Yazıcının ekranında Menü > Ağ ayarları\nbölümünde yazar.", 9f, false, Renk.Yazi3, false); ipNot.SetBounds(Tema.S(236), Tema.S(166), g - Tema.S(236), Tema.S(40));
            Diyalog.Baslik(Icerik, "Bilgisayarlarda görünecek ad", Tema.S(220));
            ad = new Giris { Text = "Canon i-SENSYS X 1643P", Location = new Point(0, Tema.S(244)), Width = g };
            Diyalog.Baslik(Icerik, "Sürücü adı (isteğe bağlı)", Tema.S(300));
            surucu = new Giris { Location = new Point(0, Tema.S(324)), Width = g, Ipucu = "Boş bırakın, otomatik bulunur" };
            Icerik.Controls.AddRange(new Control[] { klasor, sec, ip, ipNot, ad, surucu });

            var ok = Diyalog.AltDugmeler(this, "Kur", ButonTuru.Birincil, Ik.Yazici);
            ok.Click += (s, e) =>
            {
                if (!Directory.Exists(Klasor) || Directory.GetFiles(Klasor, "*.inf", SearchOption.AllDirectories).Length == 0)
                { MesajKutusu.Bilgi(this, "Sürücü bulunamadı", "Seçilen klasörde .inf dosyası yok. Sürücüyü önce bir klasöre açmanız gerekiyor.", true); return; }
                System.Net.IPAddress x;
                if (!System.Net.IPAddress.TryParse(Ip, out x)) { MesajKutusu.Bilgi(this, "IP adresi hatalı", "Yazıcının IP adresini 192.168.1.50 biçiminde yazın.", true); return; }
                DialogResult = DialogResult.OK; Close();
            };
        }
    }

    class SifreDegistirForm : ModernForm
    {
        readonly Giris eski, yeni1, yeni2;
        public string YeniSifre => yeni1.Text;

        public SifreDegistirForm(byte[] mevcutAnahtar) : base("Şifre değiştir", 436, 404)
        {
            int g = Icerik.Width;
            var a = Yazi.Etiket("Tüm bilgisayarların şifresi birlikte değişir. O an kapalı olanlar açıldıklarında kendiliğinden yeni şifreye geçer.", 10f, false, Renk.Yazi2, false);
            a.SetBounds(0, 0, g, Tema.S(42)); Icerik.Controls.Add(a);
            Diyalog.Baslik(Icerik, "Şu anki şifre", Tema.S(46));
            eski = new Giris(true) { Location = Tema.P(0, 68), Width = g };
            Diyalog.Baslik(Icerik, "Yeni şifre", Tema.S(112));
            yeni1 = new Giris(true) { Location = Tema.P(0, 134), Width = g, Ipucu = "En az 8 karakter" };
            Diyalog.Baslik(Icerik, "Yeni şifre tekrar", Tema.S(178));
            yeni2 = new Giris(true) { Location = Tema.P(0, 200), Width = g };
            var hata = Yazi.Etiket("", Tema.Pt.Govde, false, Renk.HataKoyu, false);
            hata.SetBounds(0, Tema.S(238), g, Tema.S(20));
            Icerik.Controls.AddRange(new Control[] { eski, yeni1, yeni2, hata });
            var ok = Diyalog.AltDugmeler(this, "Değiştir", ButonTuru.Birincil, Ik.Anahtar);
            ok.Click += (s, e) =>
            {
                if (!Sifreleme.Esit(Sifreleme.AnahtarUret(eski.Text), mevcutAnahtar)) { hata.Text = "Şu anki şifre yanlış."; return; }
                if (yeni1.Text.Length < 8) { hata.Text = "Yeni şifre en az 8 karakter olmalı."; return; }
                if (yeni1.Text != yeni2.Text) { hata.Text = "Yeni şifreler aynı değil."; return; }
                DialogResult = DialogResult.OK; Close();
            };
            Shown += (s, e) => eski.Focus();
        }
    }

    /// <summary>Uzaktaki bilgisayarın klasörlerinde gezip dosya indirmeye yarar.</summary>
    class DosyaTarayici : ModernForm
    {
        readonly Pc pc;
        readonly Label yol, durum;
        readonly DosyaListesi l;
        readonly Buton gonder;
        string mevcut = "";

        void Yukle(string[] dosyalar)
        {
            if (mevcut == "") { durum.Text = "Önce bir klasör açın."; return; }
            var hedef = mevcut;
            var liste = dosyalar.Where(File.Exists).ToList();
            if (liste.Count == 0) { durum.Text = "Klasör gönderilemez, dosya seçin."; return; }
            durum.Text = "Gönderiliyor…"; UseWaitCursor = true;
            Task.Run(() =>
            {
                int ok = 0; string hata = "";
                foreach (var f in liste)
                {
                    try
                    {
                        if (new FileInfo(f).Length > 400L * 1024 * 1024) { hata = Path.GetFileName(f) + " çok büyük"; continue; }
                        var m = new Mesaj("DOSYA_GONDER") { Veri = File.ReadAllBytes(f) }; m["ad"] = Path.GetFileName(f); m["klasor"] = hedef;
                        var c = Baglanti.Gonder(pc.Ip, m, 180000);
                        if (c.Tamam) ok++; else hata = c["aciklama"];
                    }
                    catch (Exception e) { hata = e.Message; }
                }
                BeginInvoke((Action)(() => { UseWaitCursor = false; Git(hedef); durumSonra = "" + ok + " dosya gönderildi" + (hata != "" ? "  ·  Hata: " + hata : ""); }));
            });
        }

        string durumSonra = "";

        public DosyaTarayici(Pc pc) : base("Dosyalar  ·  " + pc.Baslik, 656, 468)
        {
            this.pc = pc;
            int g = Icerik.Width;
            var geri = new Buton("", Ik.Sol, ButonTuru.Ikincil) { Size = Tema.S(32, 32) };
            var bas = new Buton("", Ik.Ev, ButonTuru.Ikincil) { Size = Tema.S(32, 32), Location = Tema.P(40, 0) };
            yol = Yazi.Etiket("", Tema.Pt.Govde, false, Renk.Yazi2, false); yol.SetBounds(Tema.S(84), 0, g - Tema.S(84), Tema.S(32)); yol.TextAlign = ContentAlignment.MiddleLeft; yol.AutoEllipsis = true;
            var kart = new KartPanel { Location = Tema.P(0, 44), Size = new Size(g, Icerik.Height - Tema.S(88)), Padding = Tema.Pd(6, 8, 6, 12), BackColor = Renk.Zemin, Golge = false, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            l = new DosyaListesi { Dock = DockStyle.Fill };
            kart.Controls.Add(InceKaydirma.Sar(l));
            durum = Yazi.Etiket("", 9.5f, false, Renk.Yazi2, false); durum.SetBounds(0, Icerik.Height - Tema.S(40), g - Tema.S(200), Tema.S(40)); durum.TextAlign = ContentAlignment.MiddleLeft;
            var indir = new Buton("Seçilenleri indir", Ik.Indir, ButonTuru.Birincil);
            indir.Location = new Point(g - indir.Width, Icerik.Height - indir.Height);
            gonder = new Buton("Buraya gönder", Ik.Yukle, ButonTuru.Ikincil) { Enabled = false };
            gonder.Location = new Point(indir.Left - gonder.Width - Tema.S(8), indir.Top);
            durum.Width = gonder.Left - Tema.S(8);
            Icerik.Controls.AddRange(new Control[] { geri, bas, yol, kart, durum, indir, gonder });
            gonder.Click += (s, e) =>
            {
                using (var o = new OpenFileDialog { Multiselect = true, Title = "Bu klasöre gönderilecek dosyaları seçin" })
                    if (o.ShowDialog(this) == DialogResult.OK) Yukle(o.FileNames);
            };
            l.AllowDrop = true;
            l.DragEnter += (s, e) => e.Effect = mevcut != "" && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            l.DragDrop += (s, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] f) Yukle(f); };

            geri.Click += (s, e) => { var p = mevcut == "" ? null : Path.GetDirectoryName(mevcut.TrimEnd('\\')); Git(string.IsNullOrEmpty(p) || mevcut.TrimEnd('\\').Length <= 2 ? "" : p); };
            bas.Click += (s, e) => Git("");
            l.DoubleClick += (s, e) =>
            {
                if (!(l.SelectedItem is DosyaListesi.Oge o)) return;
                if (o.Klasor) Git(o.Yol); else Indir();
            };
            indir.Click += (s, e) => Indir();
            Shown += (s, e) => Git("");
        }

        void Git(string p)
        {
            durum.Text = "Yükleniyor…"; UseWaitCursor = true;
            Task.Run(() =>
            {
                try
                {
                    var m = new Mesaj("DOSYA_LISTE"); m["yol"] = p;
                    var c = Baglanti.Gonder(pc.Ip, m, 10000);
                    BeginInvoke((Action)(() =>
                    {
                        UseWaitCursor = false;
                        if (!c.Tamam) { durum.Text = c["aciklama"]; return; }
                        mevcut = p; yol.Text = p == "" ? "Kısayollar" : p;
                        l.BeginUpdate(); l.Items.Clear();
                        foreach (var s in c["liste"].Split('\n').Where(x => x.Length > 2))
                        {
                            var a = s.Split('|');
                            if (a.Length < 2) continue;
                            long boy = 0;
                            if (a[0] == "F" && (a.Length <= 2 || !long.TryParse(a[2], out boy))) continue;
                            l.Items.Add(new DosyaListesi.Oge
                            {
                                Klasor = a[0] == "D", Yol = a[1],
                                Ad = p == "" ? KisaAd(a[1]) : Path.GetFileName(a[1]),
                                Boyut = a[0] == "F" ? Boyut(boy) : "",
                                Tarih = a.Length > 3 ? a[3] : ""
                            });
                        }
                        l.EndUpdate();
                        gonder.Enabled = p != "";
                        durum.Text = durumSonra != "" ? durumSonra : l.Items.Count + " öğe" + (p != "" ? "  ·  dosyaları buraya sürükleyebilirsiniz" : "");
                        durumSonra = "";
                    }));
                }
                catch (Exception e) { BeginInvoke((Action)(() => { UseWaitCursor = false; durum.Text = "Hata: " + e.Message; })); }
            });
        }

        static string KisaAd(string yol)
        {
            var parca = yol.TrimEnd('\\').Split('\\');
            if (parca.Length <= 1) return yol + "  (disk)";
            if (yol.IndexOf("Public", StringComparison.OrdinalIgnoreCase) >= 0) return "Ortak masaüstü";
            var son = parca[parca.Length - 1];
            var tr = son == "Desktop" || son == "Masaüstü" ? "Masaüstü" : son == "Documents" ? "Belgeler" : son == "Downloads" ? "İndirilenler" : son;
            return tr + "  (" + parca[2] + ")";
        }

        void Indir()
        {
            var dosyalar = l.SelectedItems.Cast<DosyaListesi.Oge>().Where(o => !o.Klasor).Select(o => o.Yol).ToList();
            if (dosyalar.Count == 0) { durum.Text = "İndirmek için dosya seçin."; return; }
            string hedef;
            using (var d = new FolderBrowserDialog { Description = "İndirilen dosyalar nereye kaydedilsin?", SelectedPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop) })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                hedef = d.SelectedPath;
            }
            durum.Text = "İndiriliyor…"; UseWaitCursor = true;
            Task.Run(() =>
            {
                int ok = 0; string hata = "";
                foreach (var f in dosyalar)
                {
                    try
                    {
                        var m = new Mesaj("DOSYA_AL"); m["yol"] = f;
                        var c = Baglanti.Gonder(pc.Ip, m, 180000);
                        if (!c.Tamam) { hata = c["aciklama"]; continue; }
                        var yer = Path.Combine(hedef, c["ad"]);
                        for (int i = 2; File.Exists(yer); i++) yer = Path.Combine(hedef, Path.GetFileNameWithoutExtension(c["ad"]) + " (" + i + ")" + Path.GetExtension(c["ad"]));
                        File.WriteAllBytes(yer, c.Veri); ok++;
                    }
                    catch (Exception e) { hata = e.Message; }
                }
                BeginInvoke((Action)(() => { UseWaitCursor = false; durum.Text = "" + ok + " dosya indirildi" + (hata != "" ? "  ·  Hata: " + hata : "") + "  ·  klasör: " + hedef; }));
            });
        }

        static string Boyut(long b) => b < 1024 ? b + " B" : b < 1048576 ? (b / 1024) + " KB" : (b / 1048576.0).ToString("0.0") + " MB";
    }

    class DosyaListesi : ListBox
    {
        public class Oge { public bool Klasor; public string Yol, Ad, Boyut, Tarih; public override string ToString() => Ad; }

        public DosyaListesi()
        {
            DrawMode = DrawMode.OwnerDrawFixed; ItemHeight = Tema.S(44); BorderStyle = BorderStyle.None;
            BackColor = Renk.Yuzey; IntegralHeight = false; SelectionMode = SelectionMode.MultiExtended;
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            var o = (Oge)Items[e.Index];
            var g = e.Graphics; Tema.Kaliteli(g);
            bool sec = (e.State & DrawItemState.Selected) != 0;
            using (var b = new SolidBrush(Renk.Yuzey)) g.FillRectangle(b, e.Bounds);
            var r = new RectangleF(e.Bounds.X + Tema.S(4), e.Bounds.Y + Tema.S(2), e.Bounds.Width - Tema.S(8), e.Bounds.Height - Tema.S(4));
            if (sec) using (var p = Tema.Yuvarlak(r, Tema.S(8))) using (var b = new SolidBrush(Color.FromArgb(226, 243, 251))) g.FillPath(b, p);
            Tema.IkonCiz(g, o.Klasor ? Ik.Klasor : Ik.Belge, 13f, o.Klasor ? Renk.Turuncu : Renk.Mavi, new RectangleF(r.X + Tema.S(6), r.Y, Tema.S(32), r.Height));
            Tema.YaziCiz(g, o.Ad, Tema.Yazi(10f), Renk.Yazi, new RectangleF(r.X + Tema.S(46), r.Y, r.Width - Tema.S(280), r.Height));
            Tema.YaziCiz(g, o.Boyut, Tema.Yazi(9f), Renk.Yazi2, new RectangleF(r.Right - Tema.S(230), r.Y, Tema.S(80), r.Height), StringAlignment.Far);
            Tema.YaziCiz(g, o.Tarih, Tema.Yazi(9f), Renk.Yazi3, new RectangleF(r.Right - Tema.S(140), r.Y, Tema.S(130), r.Height), StringAlignment.Far);
        }
    }
}

namespace Sem.Yonetici
{
    /// <summary>GitHub'dan yeni sürüm denetimi ve tüm bilgisayarlara dağıtım.</summary>
    class GuncellemeForm : ModernForm
    {
        public byte[] Exe; public string YeniSurum; public bool DosyadanSec, EskileriGuncelle; public bool? OtoGuncelle;
        readonly Label durum, notlar;
        readonly Buton dagit;
        readonly Panel durumIkon;
        string ikon = Ik.Esitle; Color renk = Renk.Mavi;

        readonly Anahtar oto; readonly AyarGrubu otoGrup;
        readonly Buton dosya, kapat;

        readonly SatirListesi tablo = new SatirListesi();
        int tabloSatir;
        readonly Buton eskiler;

        /// <summary>Bilgisayar sürümü: "1.9.0" → Version; okunamazsa null.</summary>
        public static Version SurumOku(string s) { Version v; return Version.TryParse((s ?? "").Trim(), out v) ? v : null; }

        public GuncellemeForm(List<Pc> pcler) : base("Güncellemeler", 620, 420)
        {
            // Otomatik güncelleme: bilgisayarlarda karışıksa öyle söylenir; anahtar değişince hepsine uygulanır
            var otoDegerler = pcler.Where(p => p.Acik && !string.IsNullOrEmpty(p.SonDurum?["oto_guncelle"])).Select(p => p.SonDurum["oto_guncelle"]).ToList();
            int otoAcikSay = otoDegerler.Count(x => x != "0"), otoKapaliSay = otoDegerler.Count - otoAcikSay;
            bool otoAcik = otoAcikSay >= otoKapaliSay;
            bool karisik = otoAcikSay > 0 && otoKapaliSay > 0;
            int g = Icerik.Width;
            var kart = new Panel { Location = new Point(0, 0), Size = new Size(g, Tema.S(72)), BackColor = Renk.Zemin };
            kart.Paint += (s, e) => { Tema.Kaliteli(e.Graphics); Tema.Doldur(e.Graphics, new RectangleF(0, 0, kart.Width, kart.Height), Tema.S(Olcu.KartYaricap), Renk.Alan); };
            durumIkon = new Panel { Size = Tema.S(36, 36), Location = Tema.P(16, 18), BackColor = Renk.Alan };
            durumIkon.Paint += (s, e) => { Tema.Kaliteli(e.Graphics); Tema.IkonKare(e.Graphics, new RectangleF(0, 0, durumIkon.Width, durumIkon.Height), ikon, renk); };
            durum = Yazi.Etiket("Yeni sürüm denetleniyor…", Tema.Pt.Govde, true, Renk.Yazi, false); durum.BackColor = Renk.Alan; durum.SetBounds(Tema.S(64), Tema.S(16), g - Tema.S(80), Tema.S(20)); durum.AutoEllipsis = true;
            var kurulu = Yazi.Etiket("Kurulu sürüm: " + Sabitler.Surum, Tema.Pt.Ikincil, false, Renk.Yazi2, false); kurulu.BackColor = Renk.Alan; kurulu.SetBounds(Tema.S(64), Tema.S(38), g - Tema.S(80), Tema.S(18));
            kart.Controls.AddRange(new Control[] { durumIkon, durum, kurulu });
            Icerik.Controls.Add(kart);

            notlar = Yazi.Etiket("", Tema.Pt.Ikincil, false, Renk.Yazi2, false);
            Icerik.Controls.Add(notlar);

            dagit = new Buton("İndir ve tüm bilgisayarlara dağıt", Ik.Indir, ButonTuru.Birincil) { Width = g, Visible = false };
            dagit.Click += (s, e) => Dagit();
            Icerik.Controls.Add(dagit);

            oto = new Anahtar("Otomatik güncelleme" + (karisik ? " · karışık" : ""), karisik
                ? otoAcikSay + " bilgisayarda açık, " + otoKapaliSay + " bilgisayarda kapalı. Değiştirince hepsine uygulanır."
                : "Bilgisayarlar yeni sürümü kendileri denetleyip kurar.") { Acik = otoAcik, Height = Tema.S(54) };
            oto.Degisti += (s, e) => OtoGuncelle = oto.Acik;
            otoGrup = new AyarGrubu { Width = g }; otoGrup.Ekle(oto);
            Icerik.Controls.Add(otoGrup);

            // Bilgisayarların sürümleri: bu panelin sürümünden eski olanlar tek tuşla güncellenir
            var bu = SurumOku(Sabitler.Surum);
            // Sürüm tablosu: Sem sürümü, otomatik güncelleme, bekleyen Windows yeniden başlatması, boş disk, son Sem güncellemesi.
            // Kapalı bilgisayarlarda son görülen bilgiler soluk yazılır.
            var sirali = pcler.OrderBy(p => p.Acik ? 0 : 1).ThenBy(p => p.Baslik, StringComparer.CurrentCultureIgnoreCase).ToList();
            int eskiSay = pcler.Count(p => p.Acik && SurumOku(p.SonDurum?["surum"]) is Version sv && bu != null && sv < bu);
            tabloSatir = sirali.Count;
            tablo.Kutu.SetBounds(0, 0, g, Tema.S(40));
            Icerik.Controls.Add(tablo.Kutu);
            tablo.Temizle();
            tablo.Baslik("Bilgisayarlar · sürüm, güncelleme, disk");
            foreach (var p in sirali)
            {
                var d = p.SonDurum;
                var v = d?["surum"] ?? "";
                var sv = SurumOku(v);
                var parca = new List<string>();
                parca.Add(sv == null ? "sürüm bilinmiyor" : v + (bu != null && sv < bu ? " (eski)" : ""));
                var o = d?["oto_guncelle"] ?? "";
                if (o != "") parca.Add(o == "0" ? "oto. kapalı" : "oto. açık");
                if (d != null && d.Alan.ContainsKey("ek"))
                {
                    if (d["yeniden_bekliyor"] == "1") parca.Add("yeniden başlatma bekliyor");
                    double gb;
                    if (double.TryParse(d["bos_gb"], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out gb))
                        parca.Add(gb.ToString("0.#") + " GB boş");
                    DateTime t;
                    if (DateTime.TryParseExact(d["sem_tarih"], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out t))
                        parca.Add("güncelleme " + t.ToString("d MMM", new System.Globalization.CultureInfo("tr-TR")));
                }
                else if (d != null) parca.Add("ayrıntı için Sem güncellenmeli");
                if (!p.Acik) parca.Add(d == null ? "kapalı" : "kapalı, son bilinen");
                bool uyari = d != null && (d["yeniden_bekliyor"] == "1" || (double.TryParse(d["bos_gb"], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var bg) && bg < 10) || (sv != null && bu != null && sv < bu));
                tablo.Ikili(p.Baslik, string.Join(" · ", parca), !p.Acik ? Renk.Yazi3 : uyari ? Renk.HataKoyu : (Color?)null);
            }
            tablo.Bitir();
            eskiler = new Buton("Yalnız eskileri güncelle (" + eskiSay + ")", Ik.Esitle, ButonTuru.Ikincil) { Width = g, Visible = eskiSay > 0 };
            eskiler.Click += (s, e) => { EskileriGuncelle = true; DialogResult = DialogResult.OK; Close(); };
            Icerik.Controls.Add(eskiler);

            dosya = new Buton("Dosyadan güncelle…", Ik.Klasor, ButonTuru.Sade);
            dosya.BoyutAyarla();
            dosya.Click += (s, e) => { DosyadanSec = true; DialogResult = DialogResult.OK; Close(); };
            kapat = new Buton("Kapat", "", ButonTuru.Ikincil);
            kapat.Width = Tema.S(100);
            kapat.Click += (s, e) => { DialogResult = OtoGuncelle != null ? DialogResult.OK : DialogResult.Cancel; Close(); };
            Icerik.Controls.Add(dosya); Icerik.Controls.Add(kapat);
            Diz();

            Shown += (s, e) => Denetle();
        }

        /// <summary>Görünen parçaları alt alta dizer, pencereyi içeriği kadar boyutlandırır.</summary>
        void Diz()
        {
            int g = Icerik.Width, y = Tema.S(92);
            int nh = 0;
            if (notlar.Text != "")
            {
                using (var gr = notlar.CreateGraphics()) nh = Math.Min(Tema.S(140), (int)Math.Ceiling(gr.MeasureString(notlar.Text, notlar.Font, g).Height) + Tema.S(2));
            }
            notlar.SetBounds(0, y, g, nh); notlar.Visible = nh > 0; if (nh > 0) y += nh + Tema.S(12);
            if (Tema.KendiGorunur(dagit)) { dagit.Location = new Point(0, y); y += dagit.Height + Tema.S(16); }
            otoGrup.Location = new Point(0, y); y += otoGrup.Height + Tema.S(12);
            int sh = Math.Min(Tema.S(230), Tema.S(30) + tabloSatir * Tema.S(26));
            tablo.Kutu.SetBounds(0, y, g, sh); y += sh + Tema.S(8);
            if (Tema.KendiGorunur(eskiler)) { eskiler.Location = new Point(0, y); y += eskiler.Height + Tema.S(12); }
            y += Tema.S(6);
            dosya.Location = new Point(0, y + (kapat.Height - dosya.Height) / 2);
            kapat.Location = new Point(g - kapat.Width, y);
            y += kapat.Height;
            foreach (Control c in Icerik.Controls) c.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            ClientSize = new Size(ClientSize.Width, Icerik.Top + y + Tema.S(20));
        }

        void Durum(string metin, string ik, Color r) { durum.Text = metin; ikon = ik; renk = r; durumIkon.Invalidate(); }
        internal void OnizlemeYeni(string numara, string not) { Durum("Yeni sürüm hazır: " + numara, Ik.Indir, Renk.Turuncu); notlar.Text = not; dagit.Visible = true; Diz(); }

        Guncelleme.Surum bulunan;

        void Denetle()
        {
            Task.Run(() =>
            {
                try
                {
                    var s = Guncelleme.SonSurum();
                    BeginInvoke((Action)(() =>
                    {
                        bulunan = s;
                        if (s.YeniMi)
                        {
                            Durum("Yeni sürüm hazır: " + s.Numara, Ik.Indir, Renk.Turuncu);
                            notlar.Text = string.IsNullOrWhiteSpace(s.Notlar) ? "Bu sürümle ilgili not yok." : s.Notlar.Trim();
                            dagit.Visible = true;
                        }
                        else { Durum("Sem Ajan güncel", Ik.TikDaire, Renk.Yesil); notlar.Text = "En son sürüm (" + s.Etiket + ") zaten kurulu."; }
                        Diz();
                    }));
                }
                catch (Exception e)
                {
                    var yok = e is WebException we && we.Response is HttpWebResponse r && r.StatusCode == HttpStatusCode.NotFound;
                    BeginInvoke((Action)(() =>
                    {
                        if (yok) { Durum("Henüz yayınlanmış sürüm yok", Ik.Bilgi, Renk.Mavi); notlar.Text = "Yeni bir sürüm yayınlanınca burada görünecek."; }
                        else { Durum("Denetlenemedi", Ik.Uyari, Renk.Hata); notlar.Text = "İnternet bağlantısını kontrol edin. (" + e.Message + ")"; }
                        Diz();
                    }));
                }
            });
        }

        void Dagit()
        {
            dagit.Enabled = false; dagit.Text = "İndiriliyor…";
            Task.Run(() =>
            {
                try
                {
                    var exe = Guncelleme.Indir(bulunan); // özet ve sürüm burada doğrulanır
                    BeginInvoke((Action)(() => { Exe = exe; YeniSurum = bulunan.Numara.ToString(); DialogResult = DialogResult.OK; Close(); }));
                }
                catch (Exception e)
                {
                    BeginInvoke((Action)(() => { dagit.Enabled = true; dagit.Text = "Tekrar dene"; Durum("İndirilemedi", Ik.Uyari, Renk.Hata); notlar.Text = e.Message; Diz(); }));
                }
            });
        }
    }
}

namespace Sem.Yonetici
{
    /// <summary>Yan yana hap şeklinde seçenekler (ör. grup seçimi).</summary>
    class HapSecici : Control
    {
        readonly (string Metin, Color Renk)[] secenekler;
        readonly List<RectangleF> alanlar = new List<RectangleF>();
        int secili, uzerinde = -1;
        public event EventHandler Degisti;
        public int Secili { get => secili; set { secili = value; Invalidate(); Degisti?.Invoke(this, EventArgs.Empty); } }

        public HapSecici(params (string, Color)[] secenekler)
        {
            this.secenekler = secenekler;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Height = Tema.S(Olcu.Buton); Cursor = Cursors.Hand;
        }

        protected override void OnMouseMove(MouseEventArgs e) { int i = alanlar.FindIndex(a => a.Contains(e.Location)); if (i != uzerinde) { uzerinde = i; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { uzerinde = -1; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { int i = alanlar.FindIndex(a => a.Contains(e.Location)); if (i >= 0) Secili = i; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            alanlar.Clear();
            float x = 0;
            var f = Tema.Yazi(Tema.Pt.Govde);
                for (int i = 0; i < secenekler.Length; i++)
                {
                    var (metin, renk) = secenekler[i];
                    bool s = i == secili;
                    float w = Tema.Olc(g, metin, f) + Tema.S(renk == Color.Empty ? 24 : 40);
                    var r = new RectangleF(x, 0.5f, w, Height - 1.5f);
                    alanlar.Add(r);
                    // Seçili: vurgu zemini ve koyu yazı; diğerleri gri alan (kenarsız)
                    Tema.Doldur(g, r, Tema.S(Olcu.Yaricap), s ? Renk.VurguZemin : i == uzerinde ? Renk.Secili : Renk.Alan);
                    if (s) Tema.Doldur(g, r, Tema.S(Olcu.Yaricap), Color.Transparent, Renk.Mavi);
                    float tx = r.X + Tema.S(12);
                    if (renk != Color.Empty)
                    {
                        using (var b = new SolidBrush(renk)) g.FillEllipse(b, tx + Tema.S(2), r.Y + r.Height / 2 - Tema.S(4), Tema.S(8), Tema.S(8));
                        tx += Tema.S(16);
                    }
                    Tema.YaziCiz(g, metin, f, Renk.Yazi, new RectangleF(tx, r.Y, w, r.Height));
                    x += w + Tema.S(8);
                }
        }
    }

    /// <summary>Bilgisayara görünen ad, grup ve simge verme.</summary>
    class PcDuzenleForm : ModernForm
    {
        readonly Giris ad;
        readonly HapSecici grup;
        readonly List<Buton> simgeler = new List<Buton>();
        public string GorunenAd => ad.Text.Trim();
        public string Grup => Gruplar.Liste[grup.Secili].Kod;
        public string Simge { get; private set; }
        readonly Anahtar altQ;
        readonly ToolTip tip = new ToolTip();
        public bool AltQ => altQ.Acik;

        protected override void Dispose(bool disposing) { if (disposing) tip.Dispose(); base.Dispose(disposing); }

        public PcDuzenleForm(Pc pc, bool altQAcik) : base("Bilgisayarı düzenle", 520, 556)
        {
            int g = Icerik.Width;
            Simge = pc.Simge;
            var a = Yazi.Etiket(pc.Ad + "  ·  " + pc.Ip, 9.5f, false, Renk.Yazi3); a.Location = new Point(0, 0);
            Diyalog.Baslik(Icerik, "Görünen ad", Tema.S(30));
            ad = new Giris { Text = pc.GorunenAd, Location = new Point(0, Tema.S(54)), Width = g, Ipucu = "ör. Duyu Bütünleme Odası" };
            Diyalog.Baslik(Icerik, "Grup", Tema.S(110));
            grup = new HapSecici(Gruplar.Liste.Select(x => (x.Ad, x.Renk)).ToArray()) { Location = new Point(0, Tema.S(134)), Width = g };
            grup.Secili = Gruplar.Sira(pc.Grup);
            Diyalog.Baslik(Icerik, "Simge", Tema.S(188));
            var akis = new FlowLayoutPanel { Location = new Point(-Tema.S(3), Tema.S(212)), Size = new Size(g + Tema.S(6), Tema.S(104)), BackColor = Renk.Zemin };
            foreach (var (ikon, ipucu) in Simgeler.Liste)
            {
                var b = new Buton("", ikon, ikon == pc.Ikon ? ButonTuru.Birincil : ButonTuru.Ikincil) { Size = Tema.S(46, 44), Margin = Tema.Pd(3, 3, 3, 3), Tag = ikon };
                tip.SetToolTip(b, ipucu);
                b.Click += (s, e) => { Simge = (string)b.Tag; foreach (var x in simgeler) { x.Tur = x == b ? ButonTuru.Birincil : ButonTuru.Ikincil; x.Invalidate(); } };
                simgeler.Add(b); akis.Controls.Add(b);
            }
            altQ = new Anahtar("Alt+Q ile öndeki programı kapat", "Sol Alt + Q, öndeki programı kapatır. Kaydedilmemiş belge varsa program yine sorar.") { Location = new Point(0, Tema.S(328)), Width = g, Acik = altQAcik };
            Icerik.Controls.AddRange(new Control[] { a, ad, grup, akis, altQ });
            var ok = Diyalog.AltDugmeler(this, "Kaydet", ButonTuru.Birincil);
            ok.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };
            ad.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; DialogResult = DialogResult.OK; Close(); } };
            Shown += (s, e) => ad.Focus();
        }
    }

    /// <summary>Grup adlarını değiştirme, grup ekleme ve silme.</summary>
    class GruplarForm : ModernForm
    {
        class Satir { public string Kod; public Giris Ad; public Control Nokta; public Buton Sil; }
        readonly List<Satir> satirlar = new List<Satir>();
        readonly Buton ekle;
        readonly Label aciklama;
        readonly ToolTip tip = new ToolTip();
        const int Ust = 44, SatirH = 46;

        protected override void Dispose(bool disposing) { if (disposing) tip.Dispose(); base.Dispose(disposing); }

        public List<(string Kod, string Ad)> Sonuc =>
            satirlar.Select(x => (x.Kod, x.Ad.Text.Trim() != "" ? x.Ad.Text.Trim() : Gruplar.Ad(x.Kod))).ToList();

        public GruplarForm() : base("Grupları düzenle", 460, 400)
        {
            SabitBoyut = true;
            aciklama = Yazi.Etiket("Adları değiştirin, yeni grup ekleyin. Silinen gruptaki bilgisayarlar en alttaki gruba geçer.", 9.5f, false, Renk.Yazi2, false);
            aciklama.SetBounds(0, 0, Icerik.Width, Tema.S(38));
            Icerik.Controls.Add(aciklama);
            foreach (var g in Gruplar.Liste) SatirEkle(g.Kod, g.Ad);
            ekle = new Buton("Grup ekle", Ik.Ekle, ButonTuru.Sade);
            ekle.Click += (s, e) =>
            {
                var sat = SatirEkle(Gruplar.YeniKod(satirlar.Select(x => x.Kod)), "");
                // Yeni grup genel grubun üstüne girsin
                satirlar.Remove(sat); satirlar.Insert(satirlar.Count - 1, sat);
                Yerlesim(); sat.Ad.Focus();
            };
            Icerik.Controls.Add(ekle);
            var ok = Diyalog.AltDugmeler(this, "Kaydet", ButonTuru.Birincil);
            ok.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };
            Yerlesim();
        }

        Satir SatirEkle(string kod, string ad)
        {
            int g = Icerik.Width;
            var renk = Gruplar.KodRengi(kod);
            var sat = new Satir { Kod = kod };
            sat.Nokta = new Panel { Size = Tema.S(14, 14), BackColor = Renk.Zemin };
            sat.Nokta.Paint += (s, e) => { Tema.Kaliteli(e.Graphics); using (var b = new SolidBrush(renk)) e.Graphics.FillEllipse(b, Tema.S(1), Tema.S(1), Tema.S(11), Tema.S(11)); };
            sat.Ad = new Giris { Text = ad, Width = g - Tema.S(76), Ipucu = "Grup adı, ör. Öğretmenler odası" };
            sat.Ad.Kutu.MaxLength = 30;
            sat.Sil = new Buton("", Ik.Sil, ButonTuru.Sade) { Size = Tema.S(38, 38), ForeColorOzel = Renk.Hata, TabStop = false };
            if (kod == Gruplar.Varsayilan) { sat.Sil.Visible = false; tip.SetToolTip(sat.Ad.Kutu, "Gruba atanmamış bilgisayarlar burada durur."); }
            else tip.SetToolTip(sat.Sil, "Grubu sil");
            sat.Sil.Click += (s, e) =>
            {
                satirlar.Remove(sat);
                Icerik.Controls.Remove(sat.Nokta); Icerik.Controls.Remove(sat.Ad); Icerik.Controls.Remove(sat.Sil);
                sat.Nokta.Dispose(); sat.Ad.Dispose(); sat.Sil.Dispose();
                Yerlesim();
            };
            Icerik.Controls.AddRange(new[] { sat.Nokta, (Control)sat.Ad, sat.Sil });
            satirlar.Add(sat);
            return sat;
        }

        void Yerlesim()
        {
            int y = Tema.S(Ust);
            foreach (var x in satirlar)
            {
                x.Nokta.Location = new Point(Tema.S(2), y + (x.Ad.Height - x.Nokta.Height) / 2);
                x.Ad.Location = new Point(Tema.S(26), y);
                x.Sil.Location = new Point(Icerik.Width - x.Sil.Width, y + (x.Ad.Height - x.Sil.Height) / 2);
                y += Tema.S(SatirH);
            }
            ekle.Visible = satirlar.Count < Gruplar.EnFazla;
            ekle.Location = new Point(Tema.S(16), y);
            int icerikAlt = y + (ekle.Visible ? ekle.Height : 0);
            // Pencere satır sayısına göre uzayıp kısalır; alttaki düğmeler sabit kalır.
            int dugmeH = Tema.S(44) + Tema.S(24);
            ClientSize = new Size(ClientSize.Width, Icerik.Top + icerikAlt + dugmeH + Tema.S(20));
        }
    }

    /// <summary>Özellikleri aç/kapa ve sabah açılma saati.</summary>
    /// <summary>Ayarlar (B03): başlıkta sekmeler, her sekmede çerçeveli gruplar içinde aç/kapa satırları.</summary>
    class AyarlarForm : ModernForm
    {
        public readonly YonetimAyar Ayar;
        public bool Paylasim, Telefon;
        readonly Anahtar onizleme, dosya, yazici, program, duvar, duyuru, paylasim, telefon, yanit, klasik, tusGosterge;
        readonly Segmentli sekme;
        readonly List<Panel> sayfalar = new List<Panel>();

        public AyarlarForm(YonetimAyar mevcut, bool paylasimAcik, bool telefonAcik, Action acKapAc, Action otomatikAc = null) : base("Ayarlar", 680, 600)
        {
            SabitBoyut = true;
            int g = Icerik.Width;
            Ayar = mevcut;
            sekme = new Segmentli(("Görünen özellikler", ""), ("Paylaşım", ""), ("Bu bilgisayar", ""), ("Otomatik işler", "")) { Anchor = AnchorStyles.Top };
            sekme.Location = new Point((ClientSize.Width - sekme.Width) / 2 + Tema.S(30), (BaslikYuksekligi - sekme.Height) / 2);
            Controls.Add(sekme); sekme.BringToFront();
            sekme.Degisti += (s, e) => { for (int i = 0; i < sayfalar.Count; i++) sayfalar[i].Visible = i == sekme.Secili; };

            int y = 0; Panel sayfa = null; AyarGrubu grup = null;
            Action yeniSayfa = () =>
            {
                sayfa = new Panel { BackColor = Renk.Zemin, Location = Point.Empty, Size = new Size(g, Icerik.Height - Tema.S(48)), Visible = sayfalar.Count == 0 };
                sayfalar.Add(sayfa); Icerik.Controls.Add(sayfa); y = 0;
            };
            Action<string> bolum = metin =>
            {
                if (y > 0) y += Tema.S(18);
                var l = Yazi.Bolum(metin); l.Location = new Point(Tema.S(4), y); sayfa.Controls.Add(l); y += Tema.S(22);
                grup = new AyarGrubu { Location = new Point(0, y), Width = g }; sayfa.Controls.Add(grup);
                grup.Resize += (s, e) => { };
            };
            Func<string, string, bool, Anahtar> ekle = (metin, aciklama, acik) =>
            {
                var a = grup.Ekle(new Anahtar(metin, aciklama) { Acik = acik, Height = Tema.S(aciklama == "" ? 40 : 54) });
                y = grup.Bottom; return a;
            };
            Action<string> not = metin =>
            {
                var l = Yazi.Etiket(metin, Tema.Pt.Ikincil, false, Renk.Yazi2, false);
                using (var gr = CreateGraphics()) l.SetBounds(Tema.S(4), y + Tema.S(8), g - Tema.S(8), (int)Math.Ceiling(gr.MeasureString(metin, l.Font, g - Tema.S(8)).Height) + Tema.S(4));
                sayfa.Controls.Add(l); y = l.Bottom;
            };
            Action<string, string, string, Action> dugmeSatiri = (metin, aciklama, ikon, tik) =>
            {
                var r = grup.Ekle(new AyarSatiri(metin, aciklama, "Düzenle", ikon));
                r.Tik += () => tik?.Invoke(); y = grup.Bottom;
            };

            // Görünen özellikler
            yeniSayfa();
            bolum("İzleme");
            onizleme = ekle("Ekran görme ve uzaktan kontrol", "Kapanınca bilgisayarlar da ekran isteğini reddeder", mevcut.Onizleme);
            duyuru = ekle("Duyuru geçmişi", "Kim okudu, ne zaman", mevcut.Duyurular);
            bolum("Kurulum");
            dosya = ekle("Dosya gönder ve al", "", mevcut.Dosya);
            yazici = ekle("Yazıcı kur ve onar", "", mevcut.Yazici);
            program = ekle("Program kur", "", mevcut.Program);
            duvar = ekle("Duvar kâğıdı", "", mevcut.Duvar);
            not("Kapatılan özellikler menülerden kalkar.");

            // Paylaşım
            yeniSayfa();
            bolum("Dosya paylaşımı");
            paylasim = ekle("Bilgisayarlar arası dosya paylaşımı", "", paylasimAcik);
            telefon = ekle("Telefonlardan dosya kabul et", "LocalSend uygulamasıyla", telefonAcik);
            not("Telefondaki LocalSend uygulaması bilgisayarları adlarıyla görür. Bu bilgisayar telefonlarda \"Müdür\" olarak görünür: gelen dosya için Kaydet, Yazdır ya da Reddet sorulur.");
            bolum("Mesajlar");
            yanit = ekle("Gelen mesaja yanıt verilebilsin", "", mevcut.MesajYanit);

            // Bu bilgisayar / bilgisayarlarda
            yeniSayfa();
            bolum("Bilgisayarlarda");
            tusGosterge = ekle("Caps Lock ve Num Lock göstergesi", "", mevcut.TusGosterge);
            klasik = ekle("Klasik sağ tık menüsü", "Windows 11 için; sonraki oturum açılışında", mevcut.KlasikMenu);
            not("Klasik menüde \"Sem ile gönder\" dahil bütün seçenekler doğrudan görünür. Windows 10'a dokunulmaz.");

            // Otomatik işler
            yeniSayfa();
            bolum("Zamanlama");
            dugmeSatiri("Açılış ve kapanış", "Açık günler, kapanma saatleri, sabah açılma", Ik.Takvim, acKapAc);
            dugmeSatiri("Otomatik işler", "Sabah durum kartı, akşam bakımı, gece yedeği", Ik.Zamanlayici, otomatikAc);
            not("Kapalı bilgisayarlara bekleyen duyuruların süresi de Otomatik işler'den ayarlanır.");

            paylasim.Degisti += (s, e) => { telefon.Enabled = paylasim.Acik; telefon.Invalidate(); };
            telefon.Enabled = paylasim.Acik;

            // Pencere en uzun sekme kadar
            int enUzun = sayfalar.Max(p => p.Controls.Cast<Control>().Max(c => c.Bottom));
            Height -= Icerik.Height - Tema.S(48) - enUzun - Tema.S(8);
            foreach (var p in sayfalar) p.Height = enUzun + Tema.S(8);

            var ok = Diyalog.AltDugmeler(this, "Kaydet", ButonTuru.Birincil);
            ok.Click += (s, e) =>
            {
                Ayar.Onizleme = onizleme.Acik; Ayar.Dosya = dosya.Acik; Ayar.Yazici = yazici.Acik; Ayar.Program = program.Acik;
                Ayar.Duvar = duvar.Acik; Ayar.Duyurular = duyuru.Acik;
                Ayar.MesajYanit = yanit.Acik; Ayar.KlasikMenu = klasik.Acik; Ayar.TusGosterge = tusGosterge.Acik;
                Paylasim = paylasim.Acik; Telefon = telefon.Acik;
                DialogResult = DialogResult.OK; Close();
            };
        }

        internal void OnizlemeSekme(int i) => sekme.Secili = i;
    }

    /// <summary>Bir bilgisayarın ekranını büyük ve birkaç saniyede bir yenilenerek gösterir.</summary>
    class EkranGorForm : ModernForm
    {
        readonly Pc pc;
        readonly PictureBox resim;
        readonly Label durum;
        readonly Timer zaman;
        volatile bool istekte;
        Image son;

        public EkranGorForm(Pc pc) : base(pc.Baslik + "  ·  ekran", 960, 640)
        {
            this.pc = pc; SabitBoyut = true;
            var alan = Screen.PrimaryScreen.WorkingArea;
            int w = Math.Min(Tema.S(960), (int)(alan.Width * 0.8)), h = (int)((w - 2 * Icerik.Left) * 9 / 16.0) + Icerik.Top + Tema.S(16 + 56);
            if (h > alan.Height * 0.92) { h = (int)(alan.Height * 0.92); }
            ClientSize = new Size(w, h);
            Icerik.Size = new Size(ClientSize.Width - 2 * Icerik.Left, ClientSize.Height - Icerik.Top - Tema.S(16));
            int g = Icerik.Width;
            var kart = new KartPanel { Location = new Point(0, 0), Size = new Size(g, Icerik.Height - Tema.S(56)), BackColor = Renk.Zemin, Golge = false, Dolgu = Color.FromArgb(28, 30, 34), Padding = Tema.Pd(1, 1, 1, 2) };
            resim = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(28, 30, 34) };
            kart.Controls.Add(resim);
            durum = Yazi.Etiket("Görüntü alınıyor…", 9.5f, false, Renk.Yazi2, false);
            durum.SetBounds(0, Icerik.Height - Tema.S(42), g - Tema.S(260), Tema.S(42)); durum.TextAlign = ContentAlignment.MiddleLeft;
            var kaydet = new Buton("Kaydet", Ik.Indir, ButonTuru.Ikincil);
            var kapat = new Buton("Kapat", "", ButonTuru.Birincil) { Width = Tema.S(110) };
            kapat.Location = new Point(g - kapat.Width, Icerik.Height - kapat.Height);
            kaydet.Location = new Point(kapat.Left - kaydet.Width - Tema.S(8), kapat.Top);
            kapat.Click += (s, e) => Close();
            kaydet.Click += (s, e) => Kaydet();
            Icerik.Controls.AddRange(new Control[] { kart, durum, kaydet, kapat });
            if (pc.Onizleme != null) resim.Image = son = (Image)pc.Onizleme.Clone(); // "son" kapanınca/yenisi gelince atılır

            zaman = new Timer { Interval = 2500 };
            // Pencere (ya da yönetim ekranı) simge durumundayken görüntü istenmez
            zaman.Tick += (s, e) => { if (Visible && WindowState != FormWindowState.Minimized && (Owner == null || Owner.WindowState != FormWindowState.Minimized)) Iste(); };
            Shown += (s, e) => { Iste(); zaman.Start(); };
            FormClosed += (s, e) => { zaman.Dispose(); son?.Dispose(); };
        }

        void Iste()
        {
            if (istekte) return;
            istekte = true;
            Task.Run(() =>
            {
                Image img = null; string hata = null;
                try
                {
                    var m = new Mesaj("EKRAN_RESMI"); m["genislik"] = "1280"; m["goster"] = "1"; // açıkça büyütüldü: kullanıcıya köşede işaret çıkar
                    var c = Baglanti.Gonder(pc.Ip, m, 10000);
                    if (c.Tamam) using (var ms = new MemoryStream(c.Veri)) using (var kaynak = Image.FromStream(ms)) img = new Bitmap(kaynak); else hata = c["aciklama"];
                }
                catch (Exception e) { hata = e.Message; }
                istekte = false;
                if (IsDisposed) { img?.Dispose(); return; }
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (img != null) { var eski = son; son = img; resim.Image = img; eski?.Dispose(); durum.Text = "Canlı  ·  " + DateTime.Now.ToString("HH:mm:ss"); durum.ForeColor = Renk.YesilKoyu; }
                        else { durum.Text = hata; durum.ForeColor = Renk.Hata; }
                    }));
                }
                catch { img?.Dispose(); }
            });
        }

        void Kaydet()
        {
            if (resim.Image == null) return;
            using (var d = new SaveFileDialog { Filter = "PNG resmi|*.png", FileName = pc.Ad + " " + DateTime.Now.ToString("yyyy-MM-dd HH.mm") + ".png", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop) })
                if (d.ShowDialog(this) == DialogResult.OK) resim.Image.Save(d.FileName, System.Drawing.Imaging.ImageFormat.Png);
        }
    }

    /// <summary>Bir duyurunun ayrıntısı: kimlere ulaştı, kim ne zaman okudu.</summary>
    class DuyuruDetayForm : ModernForm
    {
        public bool TekrarGonder;

        public DuyuruDetayForm(DuyuruKaydi k, Func<string, string> gorunenAd) : base(k.Baslik == "" ? "Duyuru" : k.Baslik, 500, 560)
        {
            int g = Icerik.Width;
            var zaman = Yazi.Etiket(k.Zaman.ToString("dd.MM.yyyy HH:mm"), 9f, false, Renk.Yazi3); zaman.Location = new Point(0, 0);
            var metin = Yazi.Etiket(k.Metin, 10f, false, Renk.Yazi, false);
            int mh;
            using (var gr = metin.CreateGraphics()) mh = Math.Min(Tema.S(120), (int)Math.Ceiling(gr.MeasureString(k.Metin, metin.Font, g).Height) + Tema.S(4));
            metin.SetBounds(0, Tema.S(24), g, mh);
            Icerik.Controls.Add(zaman); Icerik.Controls.Add(metin);
            int y = Tema.S(24) + mh + Tema.S(16);
            var ust = Yazi.UstBaslik("Okuma durumu", Renk.Yazi3); ust.Location = new Point(0, y); Icerik.Controls.Add(ust);
            y += Tema.S(24);
            // Ulaşmayanlar (gönderirken kapalıydı) da listelenir, "tekrar gönder" onlara da gider
            var satirlar = k.Ulasan.Union(k.Hedef, StringComparer.OrdinalIgnoreCase).OrderBy(a => k.Okuyan.ContainsKey(a) ? 0 : k.Ulasan.Contains(a, StringComparer.OrdinalIgnoreCase) ? 1 : 2).ThenBy(gorunenAd).ToList();
            var kart = new KartPanel { Location = new Point(0, y), Size = new Size(g, Math.Max(1, satirlar.Count) * Tema.S(40) + Tema.S(12)), BackColor = Renk.Zemin, Golge = false };
            int sy = Tema.S(6);
            if (satirlar.Count == 0)
            {
                var l = Yazi.Etiket("Duyuru hiçbir bilgisayara ulaşmadı.", 9.5f, false, Renk.Yazi2); l.BackColor = Renk.Yuzey; l.Location = new Point(Tema.S(16), Tema.S(16)); kart.Controls.Add(l);
            }
            foreach (var a in satirlar)
            {
                DateTime z; bool okudu = k.Okuyan.TryGetValue(a, out z); bool ulasti = k.Ulasan.Contains(a, StringComparer.OrdinalIgnoreCase);
                var satir = new Panel { Location = new Point(Tema.S(8), sy), Size = new Size(g - Tema.S(16), Tema.S(40)), BackColor = Renk.Yuzey };
                string ad = gorunenAd(a);
                satir.Paint += (s, e) =>
                {
                    var gg = e.Graphics; Tema.Kaliteli(gg);
                    Tema.IkonCiz(gg, okudu ? Ik.TikDaire : Ik.Saat, 11f, okudu ? Renk.Yesil : Renk.Yazi3, new RectangleF(0, 0, Tema.S(32), satir.Height));
                    Tema.YaziCiz(gg, ad, Tema.Yazi(10f), Renk.Yazi, new RectangleF(Tema.S(36), 0, satir.Width - Tema.S(200), satir.Height));
                    Tema.YaziCiz(gg, okudu ? "Okudu  ·  " + (z.Date == k.Zaman.Date ? z.ToString("HH:mm") : z.ToString("dd.MM HH:mm")) : ulasti ? "Henüz okumadı" : "Ulaşmadı (kapalıydı)", Tema.Yazi(9f), okudu ? Renk.YesilKoyu : Renk.Yazi3,
                        new RectangleF(satir.Width - Tema.S(170), 0, Tema.S(160), satir.Height), StringAlignment.Far);
                };
                kart.Controls.Add(satir); sy += Tema.S(40);
            }
            Icerik.Controls.Add(kart);
            y += kart.Height + Tema.S(20);

            bool okumayanVar = satirlar.Any(a => !k.Okuyan.ContainsKey(a));
            var kapat = new Buton("Kapat", "", ButonTuru.Birincil) { Width = Tema.S(110) };
            kapat.Location = new Point(g - kapat.Width, y);
            kapat.Click += (s, e) => Close();
            Icerik.Controls.Add(kapat);
            if (okumayanVar)
            {
                var tekrar = new Buton("Okumayanlara tekrar gönder", Ik.Gonder, ButonTuru.Sade) { Font = Tema.Yazi(9.5f) };
                tekrar.BoyutAyarla(); tekrar.Location = new Point(0, y + (kapat.Height - tekrar.Height) / 2);
                tekrar.Click += (s, e) => { TekrarGonder = true; DialogResult = DialogResult.OK; Close(); };
                Icerik.Controls.Add(tekrar);
            }
            foreach (Control c in Icerik.Controls) c.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            SabitBoyut = true;
            ClientSize = new Size(ClientSize.Width, Icerik.Top + y + kapat.Height + Tema.S(22));
        }
    }

    /// <summary>Saatin yanındaki simgeye tıklanınca açılan küçük hızlı panel (B07): başlık, iki sayı kutusu, işlem kutusu, "Paneli aç".</summary>
    class TepsiPanel : Form
    {
        public TepsiPanel(int acik, int toplam, string kapanma, int rapor, Action duyuru, Action bugunKapanmasin, Action kilitle, Action raporlar, Action paneliAc)
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true;
            BackColor = Renk.Yuzey; DoubleBuffered = true; KeyPreview = true; Font = Tema.Yazi(Tema.Pt.Govde);
            ClientSize = Tema.S(330, 300);
            Deactivate += (s, e) => Close();
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
            int x0 = Tema.S(14), g = ClientSize.Width - x0 * 2;

            var logo = new PictureBox { Image = Tema.Logo(), SizeMode = PictureBoxSizeMode.Zoom, Size = Tema.S(28, 28), Location = new Point(x0, Tema.S(16)), BackColor = Renk.Yuzey };
            var ad = Yazi.Etiket("Sem Ajan", Tema.Pt.Govde, true); ad.Location = new Point(x0 + Tema.S(36), Tema.S(12)); ad.BackColor = Renk.Yuzey;
            var ad2 = Yazi.Etiket(DateTime.Now.ToString("d MMMM dddd", new System.Globalization.CultureInfo("tr-TR")), Tema.Pt.Ikincil, false, Renk.Yazi2); ad2.Location = new Point(x0 + Tema.S(36), Tema.S(30)); ad2.BackColor = Renk.Yuzey;
            Controls.AddRange(new Control[] { logo, ad, ad2 });

            // İki sayı kutusu: açık bilgisayar ve bugünkü kapanma
            var kutular = new Panel { Location = new Point(x0, Tema.S(56)), Size = new Size(g, Tema.S(66)), BackColor = Renk.Yuzey };
            kutular.Paint += (s, e) =>
            {
                var gg = e.Graphics; Tema.Kaliteli(gg);
                float w = (kutular.Width - Tema.S(8)) / 2f;
                for (int i = 0; i < 2; i++)
                {
                    var r = new RectangleF(i * (w + Tema.S(8)), 0, w, kutular.Height);
                    Tema.Doldur(gg, r, Tema.S(Olcu.KartYaricap), Renk.Alan);
                    Tema.YaziCiz(gg, i == 0 ? acik + " / " + toplam : kapanma, Tema.YaziKalin(15f), Renk.Yazi, new RectangleF(r.X + Tema.S(14), r.Y + Tema.S(8), r.Width - Tema.S(20), Tema.S(28)));
                    Tema.YaziCiz(gg, i == 0 ? "bilgisayar açık" : "bugünkü kapanma", Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(r.X + Tema.S(14), r.Y + Tema.S(38), r.Width - Tema.S(20), Tema.S(18)));
                }
            };
            Controls.Add(kutular);

            var liste = new KutuListesi { Location = new Point(x0, kutular.Bottom + Tema.S(10)), Width = g };
            liste.Ekle("Duyuru gönder", Ik.Megafon, () => { Close(); duyuru(); });
            // Bütün açık bilgisayarları etkiler: basılı tutarak onaylanır (sonra "Geri al" bildirimi çıkar)
            liste.Ekle("Bugün kapanmasın", Ik.Saat, () => { Close(); bugunKapanmasin(); }, acik > 0 ? "basılı tut" : "", false, true);
            liste.Ekle("Hepsini kilitle", Ik.Kilit, () => { Close(); kilitle(); }, "basılı tut", false, true);
            liste.Ekle("Raporlar", Ik.Belge, () => { Close(); raporlar(); }, rapor > 0 ? rapor + " bekliyor" : "", false, false, rapor > 0 ? (Color?)Renk.Turuncu : null);
            if (acik == 0) liste.Etkin(1, false);
            liste.KisaBasildi += m => KisaUyari = m;
            Controls.Add(liste);

            var ac = new Buton("Paneli aç", "", ButonTuru.Birincil) { Location = new Point(x0, liste.Bottom + Tema.S(10)), Width = g, Height = Tema.S(Olcu.Buton) };
            ac.Click += (s, e) => { Close(); paneliAc(); };
            Controls.Add(ac);
            ClientSize = new Size(ClientSize.Width, ac.Bottom + Tema.S(14));

            var alan = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(alan.Right - Width - Tema.S(12), alan.Bottom - Height - Tema.S(12));
        }

        /// <summary>Basılı tutulması gereken satıra kısa basılınca ipucu yazısı kısa süre değişir.</summary>
        string KisaUyari { set { Text = value; } }

        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ClassStyle |= 0x20000; return c; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            dwmYuvarlak = Tema.KoseleriYuvarla(Handle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Tema.Kaliteli(e.Graphics);
            Tema.PencereKenari(e.Graphics, Width, Height, dwmYuvarlak, Tema.S(12));
        }
        bool dwmYuvarlak;

        protected override void OnShown(EventArgs e) { base.OnShown(e); Activate(); }
    }
}
