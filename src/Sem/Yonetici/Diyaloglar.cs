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
        public static string Metin(IWin32Window sahip, string baslik, string aciklama, string varsayilan, string tamam = "Tamam")
        {
            using (var f = new ModernForm(baslik, 380, 240))
            {
                var a = Yazi.Etiket(aciklama, Tema.Pt.Govde, false, Renk.Yazi2, false); a.SetBounds(0, 0, f.Icerik.Width, Tema.S(48));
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

        public static Buton AltDugmeler(ModernForm f, string tamamMetni, ButonTuru tur = ButonTuru.Birincil, string ikon = "", string kapat = "Vazgeç")
        {
            var tamam = new Buton(tamamMetni, ikon, tur) { Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            tamam.Width = Math.Max(tamam.Width, Tema.S(96));
            var vazgec = new Buton(kapat, "", ButonTuru.Ikincil) { Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            vazgec.Width = Math.Max(vazgec.Width, Tema.S(72));
            tamam.Location = new Point(f.Icerik.Width - tamam.Width, f.Icerik.Height - tamam.Height);
            vazgec.Location = new Point(tamam.Left - vazgec.Width - Tema.S(8), tamam.Top);
            vazgec.Click += (s, e) => { f.DialogResult = DialogResult.Cancel; f.Close(); };
            f.Icerik.Controls.Add(tamam); f.Icerik.Controls.Add(vazgec);
            return tamam;
        }

        public static Label Baslik(Control kap, string metin, int y)
        {
            var l = Yazi.Etiket(metin, Tema.Pt.Ikincil, true, Renk.Yazi2); l.Location = new Point(0, y); kap.Controls.Add(l); return l;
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

    /// <summary>
    /// Yönetim ekranına giriş: alan adı üstte, hata alanın hemen altında, tam genişlikte tek düğme.
    /// Denetim arka planda yapılır; hizmet cevap vermiyorsa bu ayrıca yazılır ve hatalı deneme sayılmaz.
    /// </summary>
    class GirisFormu : ModernForm
    {
        public GirisFormu(Func<string, bool> dogrula, bool anaPc, bool kayitli = false, bool kilitli = false)
            : base(null, 312, anaPc ? 240 : 206)
        {
            Text = "Sem Ajan"; ShowInTaskbar = true; StartPosition = FormStartPosition.CenterScreen;
            int g = Icerik.Width;
            var logo = new PictureBox { Image = Tema.Logo(), SizeMode = PictureBoxSizeMode.Zoom, Size = Tema.S(40, 40), BackColor = Color.Transparent };
            var baslik = Yazi.Etiket("Sem Ajan", Tema.Pt.Baslik, true, Renk.Yazi, false);
            baslik.SetBounds(Tema.S(52), 0, g - Tema.S(80), Tema.S(22));
            var alt = Yazi.Etiket(kilitli ? "Oturum kilitli, şifre yeniden istenir" : "Yönetici girişi", Tema.Pt.Govde, false, Renk.Yazi2, false);
            alt.SetBounds(Tema.S(52), Tema.S(21), g - Tema.S(52), Tema.S(20));
            bool kaydiKullan = anaPc && kayitli && !kilitli;
            const string KayitYazi = "Kayıtlı şifre kullanılacak";
            var alan = Yazi.Etiket("Yönetici şifresi", Tema.Pt.Govde, false, Renk.Yazi, false);
            alan.SetBounds(0, Tema.S(58), g, Tema.S(20));
            var sifre = new Giris(true) { Location = Tema.P(0, 80), Width = g, Bicim = GirisBicimi.Yok, GozVar = true,
                Ipucu = kaydiKullan ? KayitYazi : "", TabIndex = 0 };
            sifre.Kutu.AccessibleName = "Yönetici şifresi";
            var hata = Yazi.Etiket("", Tema.Pt.Ikincil, false, Renk.HataKoyu, false);
            hata.SetBounds(0, Tema.S(114), g, Tema.S(18));
            var hatirla = new Anahtar("Şifreyi hatırla") { KutuBicimi = true, Location = Tema.P(0, 134), Size = Tema.S(200, 28), Acik = kayitli, Visible = anaPc, TabIndex = 1 };
            var gir = new Buton("Giriş yap", "", ButonTuru.Birincil) { Location = Tema.P(0, anaPc ? 172 : 138), Size = new Size(g, Tema.S(34)), TabIndex = 2 };
            Icerik.Controls.AddRange(new Control[] { logo, baslik, alt, alan, sifre, hata, hatirla, gir });

            void Hata(string m) { hata.Text = m; hata.AccessibleName = m; sifre.Hatali = m != ""; }
            void ElleGir() { kaydiKullan = false; sifre.Ipucu = ""; }
            sifre.TextChanged += (s, e) => { if (kaydiKullan) ElleGir(); if (sifre.Text != "") Hata(""); };
            hatirla.Degisti += (s, e) =>
            {
                if (hatirla.Acik) return;
                ElleGir();
                if (!AjanAyar.SifreyiUnut())
                {
                    hatirla.Acik = true;
                    Hata("Kayıtlı şifre silinemedi.");
                }
            };
            int deneme = 0; bool suruyor = false;
            Action dene = async () =>
            {
                if (suruyor) return;
                string aday = sifre.Text;
                if (kaydiKullan)
                {
                    try { aday = AjanAyar.HatirlananSifre(); }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.Cryptography.CryptographicException)
                    {
                        hatirla.Acik = false; Hata("Kayıtlı şifre okunamadı. Şifrenizi yazın."); sifre.Focus(); return;
                    }
                }
                if (string.IsNullOrEmpty(aday)) { Hata("Şifrenizi yazın."); sifre.Focus(); return; }
                bool dogru = false, cevapYok = false;
                suruyor = true; gir.Enabled = sifre.Enabled = hatirla.Enabled = false; Hata("");
                gir.Text = "Kontrol ediliyor…"; gir.Width = g;
                try { dogru = await Task.Run(() => dogrula(aday)); } catch { cevapYok = true; }
                if (IsDisposed) return;
                suruyor = false; gir.Enabled = sifre.Enabled = hatirla.Enabled = true; gir.Text = "Giriş yap"; gir.Width = g;
                if (DialogResult == DialogResult.Cancel) return; // denetlenirken pencere kapatıldı
                if (cevapYok) { Hata("Sem Ajan hizmeti cevap vermiyor. Yeniden deneyin."); sifre.Focus(); return; }
                if (dogru)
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
                deneme++; bool kayittan = kaydiKullan;
                if (kaydiKullan) hatirla.Acik = false;
                sifre.Text = "";
                Hata(kayittan ? "Kayıtlı şifre artık geçerli değil. Şifrenizi yazın." : "Şifre yanlış, tekrar deneyin." + (deneme == 2 ? " Bir hakkınız kaldı." : ""));
                sifre.Focus();
                if (deneme < 3) return;
                MesajKutusu.Bilgi(this, "Giriş yapılamadı", "Şifre üç kez yanlış girildi, giriş penceresi kapanıyor. Yeniden denemek için Sem Ajan'ı tekrar açın.", true);
                DialogResult = DialogResult.Cancel; Close();
            };
            gir.Click += (s, e) => dene();
            sifre.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; dene(); } };
            Shown += (s, e) => { Activate(); sifre.Focus(); };
        }
    }

    /// <summary>IP adresiyle bilgisayar ekleme. ekle: eklendiyse "", eklenemediyse nedeni döner; pencere o zaman açık kalır.</summary>
    class BilgisayarEkleForm : ModernForm
    {
        public BilgisayarEkleForm(Func<string, string> ekle) : base("Bilgisayar ekle", 360, 250)
        {
            int g = Icerik.Width;
            var a = Yazi.Etiket("Aynı ağdaki bilgisayarlar kendiliğinden listelenir. Görünmeyen bir bilgisayarı adresiyle ekleyin.", Tema.Pt.Govde, false, Renk.Yazi2, false);
            a.SetBounds(0, 0, g, Tema.S(40));
            var alan = Yazi.Etiket("IP adresi", Tema.Pt.Govde, false, Renk.Yazi, false); alan.SetBounds(0, Tema.S(50), g, Tema.S(20));
            var ip = new Giris { Location = Tema.P(0, 72), Width = g, Ipucu = "192.168.1.25", Bicim = GirisBicimi.Yok };
            ip.Kutu.AccessibleName = "IP adresi";
            var hata = Yazi.Etiket("", Tema.Pt.Ikincil, false, Renk.HataKoyu, false); hata.SetBounds(0, Tema.S(106), g, Tema.S(18));
            Icerik.Controls.AddRange(new Control[] { a, alan, ip, hata });
            var ok = Diyalog.AltDugmeler(this, "Ekle");
            int sag = ok.Right; bool suruyor = false;
            void Yaz(string s) { ok.Text = s; ok.Width = Math.Max(ok.Width, Tema.S(96)); ok.Left = sag - ok.Width; }
            Action dene = async () =>
            {
                if (suruyor) return;
                var m = ip.Text.Trim(); System.Net.IPAddress adres;
                if (m.Split('.').Length != 4 || !System.Net.IPAddress.TryParse(m, out adres)) { hata.Text = m == "" ? "Bir IP adresi yazın." : "Adres dört sayıdan oluşur, örneğin 192.168.1.25."; ip.Hatali = true; ip.Focus(); return; }
                suruyor = true; hata.Text = ""; ip.Enabled = ok.Enabled = false; Yaz("Aranıyor…");
                string sonuc; try { sonuc = await Task.Run(() => ekle(m)); } catch (Exception e) { sonuc = e.Message; }
                if (IsDisposed || DialogResult == DialogResult.Cancel) return;
                suruyor = false; ip.Enabled = ok.Enabled = true; Yaz("Ekle");
                if (sonuc == "") { DialogResult = DialogResult.OK; Close(); return; }
                hata.Text = sonuc; ip.Hatali = true; ip.Focus();
            };
            ip.TextChanged += (s, e) => hata.Text = "";
            ok.Click += (s, e) => dene();
            ip.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; dene(); } };
            Shown += (s, e) => ip.Focus();
        }
    }

    class DuyuruYazForm : ModernForm
    {
        readonly Giris bas, metin;
        public string Baslik => bas.Text.Trim();
        public string Metin => metin.Text.Trim();
        /// <summary>Her hafta gidecek duyuruysa günü ve saati; hemen gönderilecekse null.</summary>
        public TekrarAlani Tekrar => haftalik ? tekrar : null;
        readonly TekrarAlani tekrar; bool haftalik;

        /// <summary>kisi 0: yalnız tekrarlayan duyuru. tekrarVar: "Şimdi / Her hafta" seçimi gösterilir. B04: hazır mesaj çipleri, başlık, mesaj, alıcılar (gri kutuda mavi çipler), altta kısa açıklama ve Gönder.</summary>
        public DuyuruYazForm(int kisi, string ek = "", IEnumerable<string> alicilar = null, bool tekrarVar = false) : base(kisi == 0 ? "Tekrarlayan duyuru" : "Duyuru gönder", 460, 430)
        {
            SabitBoyut = true;
            int g = Icerik.Width, y = 0;
            if (kisi > 0) AltBaslik = kisi + " bilgisayar";
            var hz = Yazi.Etiket("Hazır:", Tema.Pt.Govde, false, Renk.Yazi2, false); hz.TextAlign = ContentAlignment.MiddleLeft;
            using (var gr = CreateGraphics()) hz.SetBounds(0, y, (int)Tema.Olc(gr, hz.Text, hz.Font) + Tema.S(10), Tema.S(Olcu.ButonKucuk));
            Icerik.Controls.Add(hz);
            int x = hz.Right + Tema.S(4);
            var cipler = new List<Buton>(); var hazirlar = new List<string>();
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
                btn.Click += (s, e) =>
                {
                    // Elle yazılmış metnin üstüne yazılmaz, altına eklenir; hazır metinler birbirinin yerine geçer
                    bool elle = metin.Text.Trim() != "" && !hazirlar.Contains(metin.Text.Trim());
                    if (!elle) bas.Text = b == "Yemek" ? "Duyuru" : b;
                    metin.Text = elle ? metin.Text.TrimEnd() + "\r\n" + m : m; foreach (var c in cipler) c.Secili = c == btn; metin.Focus(); metin.Kutu.SelectionStart = metin.Kutu.TextLength;
                };
                hazirlar.Add(m); cipler.Add(btn); Icerik.Controls.Add(btn);
            }
            y += Tema.S(Olcu.ButonKucuk) + Tema.S(14);
            bas.Location = new Point(0, y); y += bas.Height + Tema.S(10);
            metin.Location = new Point(0, y); y += metin.Height + Tema.S(10);
            Icerik.Controls.Add(bas); Icerik.Controls.Add(metin);
            Segmentli zaman = null;
            if (tekrarVar && kisi > 0) { zaman = new Segmentli(("Şimdi gönder", ""), ("Her hafta tekrarla", "")) { Location = new Point(0, y), AccessibleName = "Ne zaman" }; Icerik.Controls.Add(zaman); y = zaman.Bottom + Tema.S(12); }
            var adlar = alicilar?.ToList() ?? new List<string>(); AliciKutusu kutu = null;
            if (adlar.Count > 0) { kutu = new AliciKutusu(adlar) { Location = new Point(0, y), Width = g }; Icerik.Controls.Add(kutu); }
            if (kisi == 0 || zaman != null) { tekrar = new TekrarAlani(g) { Location = new Point(0, y), Visible = false }; Icerik.Controls.Add(tekrar); }
            var ok = Diyalog.AltDugmeler(this, "Gönder", ButonTuru.Birincil, Ik.Megafon);
            var acik = Yazi.Etiket("", Tema.Pt.Ikincil, false, Renk.Yazi2, false);
            int sol = Icerik.Controls.OfType<Buton>().Where(c => (c.Anchor & AnchorStyles.Bottom) != 0).Min(c => c.Left) - Tema.S(16);
            acik.SetBounds(0, ok.Top - Tema.S(12), sol, ok.Height + Tema.S(12)); acik.TextAlign = ContentAlignment.MiddleLeft; acik.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            Icerik.Controls.Add(acik);
            Action duzen = () =>
            {
                haftalik = kisi == 0 || zaman != null && zaman.Secili == 1;
                if (kutu != null) kutu.Visible = !haftalik; if (tekrar != null) tekrar.Visible = haftalik;
                int son = haftalik ? tekrar.Bottom : kutu != null ? kutu.Bottom + Tema.S(10) : y;
                acik.ForeColor = Renk.Yazi2;
                acik.Text = haftalik ? "Bütün bilgisayarlara gönderilir. Kapalı olanlar açılınca görür." : "Ekranın ortasında görünür, Tamam'a basılana kadar kapanmaz." + (ek != "" ? " " + ek : "");
                if (kisi > 0) AltBaslik = haftalik ? "Bütün bilgisayarlar" : kisi + " bilgisayar";
                int sag = ok.Right; ok.Text = haftalik ? "Ekle" : "Gönder"; ok.Left = sag - ok.Width;
                Height += son + Tema.S(8) - ok.Top;
            };
            duzen(); if (zaman != null) zaman.Degisti += (s, e) => duzen();
            ok.Click += (s, e) =>
            {
                if (Metin == "") { metin.Hatali = true; acik.Text = "Önce mesajınızı yazın."; acik.ForeColor = Renk.HataKoyu; metin.Focus(); return; }
                if (haftalik && !tekrar.Oku()) return;
                DialogResult = DialogResult.OK; Close();
            };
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
                var f = Tema.Yazi(Tema.Pt.Ikincil);
                if (ciz) Tema.Doldur(g, new RectangleF(0, 0, Width, Height), Tema.S(Olcu.KartYaricap), Renk.Alan);
                // En çok 12 ad; kalanı "ve N bilgisayar daha" (pencere ekrandan uzun olmasın)
                foreach (var ad in adlar.Count > 13 ? adlar.Take(12).Concat(new[] { "ve " + (adlar.Count - 12) + " bilgisayar daha" }) : adlar)
                {
                    float w = Tema.Olc(g, ad, f) + Tema.S(20);
                    if (x + w > Width - Tema.S(8) && x > Tema.S(8)) { x = Tema.S(8); y += h + Tema.S(6); }
                    if (ciz)
                    {
                        Tema.Doldur(g, new RectangleF(x, y, w, h), Tema.S(4), Renk.Yuzey, Renk.Cizgi);
                        Tema.YaziCiz(g, ad, f, Renk.Yazi, new RectangleF(x, y, w, h), StringAlignment.Center);
                    }
                    x += w + Tema.S(6);
                }
                return y + h + Tema.S(8);
            }
            protected override void OnPaint(PaintEventArgs e) { Tema.Kaliteli(e.Graphics); Diz(e.Graphics, true); }
        }
    }

    class SifreDegistirForm : ModernForm
    {
        readonly Giris eski, yeni1, yeni2;
        public string YeniSifre => yeni1.Text;

        public SifreDegistirForm(byte[] mevcutAnahtar) : base("Şifre değiştir", 360, 380)
        {
            int g = Icerik.Width;
            var a = Yazi.Etiket("Bütün bilgisayarların şifresi birlikte değişir. Kapalı olanlar açılınca yeni şifreye geçer.", Tema.Pt.Govde, false, Renk.Yazi2, false);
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
            eski.GozVar = yeni1.GozVar = yeni2.GozVar = true;
            Action<Giris, string> uyar = (alan, m) => { hata.Text = m; alan.Hatali = true; alan.Focus(); };
            Action degistir = () =>
            {
                eski.Hatali = yeni1.Hatali = yeni2.Hatali = false;
                if (!Sifreleme.Esit(Sifreleme.AnahtarUret(eski.Text), mevcutAnahtar)) { uyar(eski, "Şu anki şifre yanlış."); return; }
                if (yeni1.Text.Length < 8) { uyar(yeni1, "Yeni şifre en az 8 karakter olmalı."); return; }
                if (yeni1.Text != yeni2.Text) { uyar(yeni2, "Yeni şifreler aynı değil."); return; }
                DialogResult = DialogResult.OK; Close();
            };
            ok.Click += (s, e) => degistir();
            foreach (var alan in new[] { eski, yeni1, yeni2 })
            {
                alan.TextChanged += (s, e) => hata.Text = "";
                alan.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; if (alan == yeni2) degistir(); else SelectNextControl(alan, true, true, true, true); } };
            }
            Shown += (s, e) => eski.Focus();
        }
    }

}

namespace Sem.Yonetici
{
}

namespace Sem.Yonetici
{
    /// <summary>Yan yana seçenekler (ör. grup seçimi). Sığmayanlar alt satıra geçer, denetim uzar. Klavye: sol/sağ ok.
    /// coklu: birden çok seçenek seçilebilir (<see cref="Secililer"/>); oklarla gezilir, boşlukla seçilir.</summary>
    class HapSecici : OdakliDenetim
    {
        readonly (string Metin, Color Renk)[] secenekler;
        readonly List<RectangleF> alanlar = new List<RectangleF>();
        int secili, uzerinde = -1;
        public event EventHandler Degisti;
        public int Secili { get => secili; set { secili = value; Invalidate(); Degisti?.Invoke(this, EventArgs.Empty); } }

        public readonly HashSet<int> Secililer = new HashSet<int>();
        readonly bool coklu;
        void Degistir(int i) { if (!Secililer.Remove(i)) Secililer.Add(i); secili = i; Invalidate(); Degisti?.Invoke(this, EventArgs.Empty); }

        public HapSecici(params (string, Color)[] secenekler) : this(false, secenekler) { }
        public HapSecici(bool coklu, (string, Color)[] secenekler) : base(coklu ? AccessibleRole.CheckButton : AccessibleRole.RadioButton)
        {
            this.coklu = coklu;
            this.secenekler = secenekler; Height = Tema.S(Olcu.Buton); Cursor = Cursors.Hand;
        }

        void Diz()
        {
            alanlar.Clear(); float x = 0, y = 0, h = Tema.S(Olcu.Buton); var f = Tema.YaziKalin(Tema.Pt.Govde);
            using (var g = CreateGraphics())
                foreach (var (metin, renk) in secenekler)
                {
                    float w = Tema.Olc(g, metin, f) + Tema.S(renk == Color.Empty ? 24 : 40);
                    if (x > 0 && x + w > Width) { x = 0; y += h + Tema.S(6); }
                    alanlar.Add(new RectangleF(x + .5f, y + .5f, w, h - 1.5f)); x += w + Tema.S(6);
                }
            Height = (int)(y + h);
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); if (secenekler != null) Diz(); }

        protected override bool IsInputKey(Keys k) => k == Keys.Left || k == Keys.Right || base.IsInputKey(k);
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left && secili > 0) { Secili--; e.Handled = true; }
            else if (e.KeyCode == Keys.Right && secili < secenekler.Length - 1) { Secili++; e.Handled = true; }
            else if (coklu && e.KeyCode == Keys.Space && secili < secenekler.Length) { Degistir(secili); e.Handled = true; }
            base.OnKeyDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e) { int i = alanlar.FindIndex(a => a.Contains(e.Location)); if (i != uzerinde) { uzerinde = i; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { uzerinde = -1; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { int i = alanlar.FindIndex(a => a.Contains(e.Location)); if (i < 0) return; if (coklu) Degistir(i); else Secili = i; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            for (int i = 0; i < alanlar.Count; i++)
            {
                var (metin, renk) = secenekler[i]; bool s = coklu ? Secililer.Contains(i) : i == secili; var r = alanlar[i];
                Tema.Doldur(g, r, Tema.S(Olcu.Yaricap), s ? Renk.VurguZemin : i == uzerinde ? Renk.Hover : Renk.Yuzey, s ? Renk.Vurgu : Renk.CizgiKoyu);
                if (i == secili && OdakGorunur) Tema.OdakCiz(g, r, Tema.S(Olcu.Yaricap));
                float tx = r.X + Tema.S(12);
                if (renk != Color.Empty)
                {
                    using (var b = new SolidBrush(renk)) g.FillEllipse(b, tx, r.Y + r.Height / 2 - Tema.S(4), Tema.S(8), Tema.S(8));
                    tx += Tema.S(16);
                }
                Tema.YaziCiz(g, metin, s ? Tema.YaziKalin(Tema.Pt.Govde) : Tema.Yazi(Tema.Pt.Govde), Renk.Yazi, new RectangleF(tx, r.Y, r.Right - tx - Tema.S(4), r.Height));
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

        public PcDuzenleForm(Pc pc, bool altQAcik) : base("Bilgisayarı düzenle", 440, 522)
        {
            int g = Icerik.Width;
            Simge = pc.Simge;
            var a = Yazi.Etiket(pc.Ad + "  ·  " + pc.Ip, Tema.Pt.Govde, false, Renk.Yazi2); a.Location = new Point(0, 0);
            Diyalog.Baslik(Icerik, "Görünen ad", Tema.S(30));
            ad = new Giris { Text = pc.GorunenAd, Location = new Point(0, Tema.S(54)), Width = g, Ipucu = "ör. Duyu Bütünleme Odası" };
            Diyalog.Baslik(Icerik, "Grup", Tema.S(110));
            grup = new HapSecici(Gruplar.Liste.Select(x => (x.Ad, x.Renk)).ToArray()) { Location = new Point(0, Tema.S(134)), Width = g };
            grup.Secili = Gruplar.Sira(pc.Grup);
            int ek = grup.Height - Tema.S(Olcu.Buton); Height += ek; // gruplar alt satıra geçtiyse altındakiler kayar
            Diyalog.Baslik(Icerik, "Simge", Tema.S(188) + ek);
            var akis = new FlowLayoutPanel { Location = new Point(-Tema.S(3), Tema.S(212) + ek), Size = new Size(g + Tema.S(6), Tema.S(104)), BackColor = Renk.Zemin };
            foreach (var (ikon, ipucu) in Simgeler.Liste)
            {
                var b = new Buton("", ikon) { Secili = ikon == pc.Ikon, AccessibleName = ipucu, Size = Tema.S(46, 44), Margin = Tema.Pd(3, 3, 3, 3), Tag = ikon };
                tip.SetToolTip(b, ipucu);
                b.Click += (s, e) => { Simge = (string)b.Tag; foreach (var x in simgeler) x.Secili = x == b; };
                simgeler.Add(b); akis.Controls.Add(b);
            }
            altQ = new Anahtar("Alt+Q ile öndeki programı kapat", "Sol Alt + Q, öndeki programı kapatır. Kaydedilmemiş belge varsa program yine sorar.") { Location = new Point(0, Tema.S(328) + ek), Width = g, Acik = altQAcik };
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

        public GruplarForm() : base("Grupları düzenle", 380, 360)
        {
            SabitBoyut = true;
            aciklama = Yazi.Etiket("Adları değiştirin, yeni grup ekleyin. Silinen gruptaki bilgisayarlar en alttaki gruba geçer.", Tema.Pt.Govde, false, Renk.Yazi2, false);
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
            sat.Sil = new Buton("", Ik.Sil, ButonTuru.Sade) { Size = Tema.S(38, 38), AccessibleName = "Grubu sil" };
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
            ekle.Location = new Point(Tema.S(14), y);
            int icerikAlt = y + (ekle.Visible ? ekle.Height : 0);
            // Pencere satır sayısına göre uzayıp kısalır; alttaki düğmeler sabit kalır.
            int dugmeH = Tema.S(44) + Tema.S(24);
            ClientSize = new Size(ClientSize.Width, Icerik.Top + icerikAlt + dugmeH + Tema.S(20));
        }
    }

    /// <summary>Bir duyurunun ayrıntısı: kimlere ulaştı, kim ne zaman okudu.</summary>
    class DuyuruDetayForm : ModernForm
    {
        public bool TekrarGonder;

        public DuyuruDetayForm(DuyuruKaydi k, Func<string, string> gorunenAd) : base(k.Baslik == "" ? "Duyuru" : k.Baslik, 460, 480)
        {
            int g = Icerik.Width;
            var satirlar = k.Ulasan.Union(k.Hedef, StringComparer.OrdinalIgnoreCase).OrderBy(a => k.Okuyan.ContainsKey(a) ? 2 : k.Ulasan.Contains(a, StringComparer.OrdinalIgnoreCase) ? 1 : 0).ThenBy(gorunenAd).ToList();
            int okuyan = satirlar.Count(a => k.Okuyan.ContainsKey(a));
            var zaman = Yazi.Etiket((k.Zaman.Date == DateTime.Today ? "Bugün " + k.Zaman.ToString("HH:mm") : k.Zaman.ToString("dd.MM.yyyy HH:mm")), Tema.Pt.Govde, false, Renk.Yazi2); zaman.Location = new Point(0, 0);
            var metin = Yazi.Etiket(k.Metin, Tema.Pt.Govde, false, Renk.Yazi, false);
            int mh; using (var gr = CreateGraphics()) mh = Math.Min(Tema.S(120), Tema.OlcYukseklik(gr, k.Metin, metin.Font, g) + Tema.S(4));
            metin.SetBounds(0, Tema.S(26), g, mh);
            Icerik.Controls.Add(zaman); Icerik.Controls.Add(metin);
            int y = Tema.S(26) + mh + Tema.S(16);
            var ust = Yazi.Bolum(satirlar.Count == 0 ? "Hiçbir bilgisayara ulaşmadı" : okuyan + " / " + satirlar.Count + " bilgisayar okudu"); ust.Location = new Point(0, y); Icerik.Controls.Add(ust);
            y += Tema.S(24);
            // Önce ilgilenilmesi gerekenler (ulaşmayan, okumayan). En çok 8 satır görünür, fazlası kayar: düğmeler hep ekranda.
            const int Satir = 32;
            var ic = new Panel { AutoScroll = true, BackColor = Renk.Zemin, Size = new Size(g, Math.Min(8, satirlar.Count) * Tema.S(Satir)) };
            var liste = new Panel { Location = Point.Empty, Size = new Size(g - Tema.S(satirlar.Count > 8 ? 14 : 0), satirlar.Count * Tema.S(Satir)), BackColor = Renk.Zemin };
            liste.Paint += (s, e) =>
            {
                var gg = e.Graphics; Tema.Kaliteli(gg);
                for (int i = 0; i < satirlar.Count; i++)
                {
                    var a = satirlar[i]; DateTime z; bool okudu = k.Okuyan.TryGetValue(a, out z), ulasti = k.Ulasan.Contains(a, StringComparer.OrdinalIgnoreCase);
                    float sy = i * Tema.S(Satir), h = Tema.S(Satir);
                    Tema.Ikon(gg, okudu ? Ik.TikDaire : ulasti ? Ik.Saat : Ik.Guc, new RectangleF(0, sy, Tema.S(16), h), 16, okudu ? Renk.Yesil : Renk.Yazi3);
                    var dy = okudu ? (z.Date == k.Zaman.Date ? z.ToString("HH:mm") : z.ToString("dd.MM HH:mm")) + " okudu" : ulasti ? "Henüz okumadı" : "Ulaşmadı (kapalıydı)";
                    float dw = Tema.Olc(gg, dy, Tema.Yazi(Tema.Pt.Govde)) + Tema.S(2); // ad, durum yazısından kalan bütün yeri kullanır
                    Tema.YaziCiz(gg, gorunenAd(a), Tema.Yazi(Tema.Pt.Govde), Renk.Yazi, new RectangleF(Tema.S(26), sy, liste.Width - Tema.S(26 + 10) - dw, h));
                    Tema.YaziCiz(gg, dy, Tema.Yazi(Tema.Pt.Govde), okudu ? Renk.Yazi2 : Renk.TuruncuKoyu, new RectangleF(liste.Width - dw, sy, dw, h), StringAlignment.Far);
                    if (i > 0) Tema.Ayrac(gg, 0, liste.Width, sy);
                }
            };
            ic.Controls.Add(liste);
            Control kutu = satirlar.Count > 8 ? InceKaydirma.Sar(ic) : ic; kutu.Dock = DockStyle.None; kutu.SetBounds(0, y, g, ic.Height); Icerik.Controls.Add(kutu);
            y += kutu.Height + Tema.S(20);

            bool okumayanVar = okuyan < satirlar.Count;
            var kapat = new Buton("Kapat") { Width = Tema.S(96) };
            kapat.Location = new Point(g - kapat.Width, y);
            kapat.Click += (s, e) => Close();
            Icerik.Controls.Add(kapat);
            if (okumayanVar)
            {
                var tekrar = new Buton("Okumayanlara tekrar gönder", Ik.Gonder);
                tekrar.Location = new Point(g - tekrar.Width, y); kapat.Left = tekrar.Left - kapat.Width - Tema.S(8);
                tekrar.Click += (s, e) => { TekrarGonder = true; DialogResult = DialogResult.OK; Close(); };
                Icerik.Controls.Add(tekrar);
            }
            foreach (Control c in Icerik.Controls) c.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            SabitBoyut = true;
            ClientSize = new Size(ClientSize.Width, Icerik.Top + y + kapat.Height + Tema.S(20));
        }
    }

    /// <summary>Saatin yanındaki simgeye tıklanınca açılan küçük hızlı panel (B07): başlık, iki sayı kutusu, işlem kutusu, "Paneli aç".</summary>
    class TepsiPanel : Form
    {
        public TepsiPanel(int acik, int toplam, string kapanma, int rapor, Action duyuru, Action bugunKapanmasin, Action kilitle, Action raporlar, Action paneliAc, Action yeniNot = null)
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true;
            BackColor = Renk.Yuzey; DoubleBuffered = true; KeyPreview = true; Font = Tema.Yazi(Tema.Pt.Govde);
            Tema.AcilirCerceveKur(this);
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
                    Tema.YaziCiz(gg, i == 0 ? acik + " / " + toplam : kapanma, Tema.YaziKalin(Tema.Pt.Buyuk), Renk.Yazi, new RectangleF(r.X + Tema.S(14), r.Y + Tema.S(8), r.Width - Tema.S(20), Tema.S(28)));
                    Tema.YaziCiz(gg, i == 0 ? "bilgisayar açık" : "bugünkü kapanma", Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(r.X + Tema.S(14), r.Y + Tema.S(38), r.Width - Tema.S(20), Tema.S(18)));
                }
            };
            Controls.Add(kutular);

            var liste = new KutuListesi { Location = new Point(x0, kutular.Bottom + Tema.S(10)), Width = g };
            liste.Ekle("Yeni not", Ik.Not, () => { Close(); yeniNot?.Invoke(); });
            liste.Ekle("Duyuru gönder", Ik.Megafon, () => { Close(); duyuru(); });
            // Bütün açık bilgisayarları etkiler: basılı tutarak onaylanır (sonra "Geri al" bildirimi çıkar)
            liste.Ekle("Bugün kapanmasın", Ik.Saat, () => { Close(); bugunKapanmasin(); }, acik > 0 ? "basılı tutun" : "", false, true);
            liste.Ekle("Hepsini kilitle", Ik.Kilit, () => { Close(); kilitle(); }, "basılı tutun", false, true);
            liste.Ekle("Raporlar", Ik.Belge, () => { Close(); raporlar(); }, rapor > 0 ? rapor + " rapor bekliyor" : "", false, false, rapor > 0 ? (Color?)Renk.Turuncu : null);
            if (acik == 0) liste.Etkin(2, false);
            Controls.Add(liste);

            var ac = new Buton("Paneli aç", "", ButonTuru.Birincil) { Location = new Point(x0, liste.Bottom + Tema.S(10)), Width = g, Height = Tema.S(Olcu.Buton) };
            ac.Click += (s, e) => { Close(); paneliAc(); };
            Controls.Add(ac);
            ClientSize = new Size(ClientSize.Width, ac.Bottom + Tema.S(14));

            var alan = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(alan.Right - Width - Tema.S(12), alan.Bottom - Height - Tema.S(12));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Tema.PencereKenari(e.Graphics, ClientSize);
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); Activate(); }
    }
}
