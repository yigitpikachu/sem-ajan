// Ayar pencereleri: Ayarlar, Otomatik işler, Açılış ve kapanış, Yazıcı kur, Güncellemeler.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sem.Ajan;
using Sem.Arayuz;
using Sem.Ortak;

namespace Sem.Yonetici
{
    /// <summary>Ayar sayfası: bölüm başlığı, ayraçlı satırlar, gri açıklama. Yukarıdan aşağı dizer.</summary>
    class AyarSayfasi : Panel
    {
        int y; AyarGrubu grup;
        public AyarSayfasi(int genislik) { BackColor = Renk.Zemin; Width = genislik; }
        public void Bolum(string metin)
        {
            if (y > 0) y += Tema.S(14);
            var l = Yazi.Bolum(metin); l.Location = new Point(0, y); Controls.Add(l); y += Tema.S(21);
            grup = null;
        }
        public T Ekle<T>(T c) where T : Control
        {
            if (grup == null) { grup = new AyarGrubu { Location = new Point(0, y), Width = Width }; Controls.Add(grup); }
            grup.Ekle(c); y = grup.Bottom; Height = y; return c;
        }
        public Anahtar Ac(string metin, string aciklama, bool deger) => Ekle(new Anahtar(metin, aciklama) { Acik = deger, Height = Tema.S(aciklama == "" ? 34 : 48) });
        public void Not(string metin)
        {
            var l = Yazi.Etiket(metin, Tema.Pt.Ikincil, false, Renk.Yazi2, false);
            using (var g = CreateGraphics()) l.SetBounds(0, y + Tema.S(8), Width, Tema.OlcYukseklik(g, metin, l.Font, Width - Tema.S(4)) + Tema.S(6));
            Controls.Add(l); y = l.Bottom; Height = y; grup = null;
        }
    }

    static class AyarYardim
    {
        /// <summary>Bir pencerenin girdilerinin o anki hâli: değişiklik var mı diye karşılaştırılır.</summary>
        public static string Ozet(Control kap) => string.Join("\u0001", Hepsi(kap).Select(c => c is Giris g ? g.Text : c is Anahtar a ? (a.Acik ? "1" : "0") : c is Adim d ? d.Deger.ToString() : c is Segmentli s ? s.Secili.ToString() : c is Hap h && h.Ok ? h.Text : c is AcKapForm.SaatCipi sc ? sc.Text : null).Where(x => x != null));
        static IEnumerable<Control> Hepsi(Control k) { foreach (Control c in k.Controls) { yield return c; if (!(c is Giris)) foreach (var x in Hepsi(c)) yield return x; } }

        /// <summary>Pencere, açık sekmenin içeriği kadar olur; sekme değişince alt kenar oynar, başlık ve sekmeler yerinde kalır.</summary>
        public static void SekmeyeSigdir(ModernForm f, SekmeSeridi sekme, List<AyarSayfasi> sayfalar)
        {
            void Boy()
            {
                var p = sayfalar[sekme.Secili]; if (p.Parent != f.Icerik) return; // küçük ekranda içerik kaydırılıyor
                int h = f.Icerik.Top + p.Bottom + Tema.S(16 + Olcu.Buton + 16); if (f.ClientSize.Height == h) return;
                f.ClientSize = new Size(f.ClientSize.Width, h);
                var alan = Tema.CalismaAlani(f); if (f.Bottom > alan.Bottom) f.Top = Math.Max(alan.Top, alan.Bottom - f.Height);
            }
            sekme.Degisti += Boy; Boy();
        }

        /// <summary>Kaydedilmemiş değişiklik varken kapatılırsa sorar.</summary>
        public static void KapanirkenSor(ModernForm f, Func<string> ozet)
        {
            string ilk = null; f.Shown += (s, e) => ilk = ilk ?? ozet();
            f.FormClosing += (s, e) =>
            {
                if (f.DialogResult == DialogResult.OK || ilk == null || ozet() == ilk) return;
                if (MesajKutusu.Sor(f, "Değişiklikler kaydedilmedi", "Pencereyi kapatırsanız yaptığınız değişiklikler silinir.", "Kaydetmeden kapat", true) != true) { e.Cancel = true; f.DialogResult = DialogResult.None; }
            };
        }

        /// <summary>Alttaki düğmelerin solunda hata ya da sonuç yazısı.</summary>
        public static Label AltYazi(ModernForm f)
        {
            var dugme = f.Icerik.Controls.OfType<Buton>().Where(b => (b.Anchor & AnchorStyles.Bottom) != 0 && (b.Anchor & AnchorStyles.Top) == 0).ToList();
            var l = Yazi.Etiket("", Tema.Pt.Govde, false, Renk.HataKoyu, false); l.TextAlign = ContentAlignment.MiddleLeft; l.AutoEllipsis = true;
            l.SetBounds(0, dugme[0].Top, dugme.Min(b => b.Left) - Tema.S(12), dugme[0].Height); l.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            f.Icerik.Controls.Add(l); return l;
        }

        /// <summary>"s|t|özet" kaydı: "dün 19:40, 6 bilgisayar temiz".</summary>
        public static string SonKayit(string kayit)
        {
            var x = (kayit ?? "").Split(new[] { '|' }, 3); DateTime z;
            return x.Length < 3 || !DateTime.TryParse(x[0], out z) ? kayit ?? "" : SaglikForm.Zaman(z) + ", " + x[2];
        }
    }

    // ================================================================== Ayarlar
    class AyarlarForm : ModernForm
    {
        public readonly YonetimAyar Ayar;
        public bool Paylasim, Telefon; public GorunusSecimi Gorunum;
        readonly SekmeSeridi sekme = new SekmeSeridi("Özellikler", "Paylaşım", "Bilgisayarlar", "Zamanlama");
        readonly List<AyarSayfasi> sayfalar = new List<AyarSayfasi>();

        public AyarlarForm(YonetimAyar mevcut, bool paylasimAcik, bool telefonAcik, Action acKapAc, Action otomatikAc = null) : base("Ayarlar", 480, 520)
        {
            Ayar = mevcut;
            Icerik.Controls.Add(sekme);
            sekme.Degisti += () => { for (int i = 0; i < sayfalar.Count; i++) sayfalar[i].Visible = i == sekme.Secili; };
            AyarSayfasi Sayfa()
            {
                var p = new AyarSayfasi(Icerik.Width) { Location = new Point(0, sekme.Bottom + Tema.S(10)), Visible = sayfalar.Count == 0 };
                sayfalar.Add(p); Icerik.Controls.Add(p); return p;
            }

            var s1 = Sayfa();
            s1.Bolum("Görünüm");
            var gorunum = new Segmentli(("Açık", ""), ("Koyu", ""), ("Windows ile aynı", "")) { AccessibleName = "Görünüm", Secili = (int)Gorunus.Secim };
            s1.Ekle(new AyarSatiri("Renkler", "Yalnız bu bilgisayarda.", gorunum));
            s1.Bolum("İzleme");
            var onizleme = s1.Ac("Ekran görme ve uzaktan kontrol", "Kapanınca bilgisayarlar da ekran isteğini reddeder.", mevcut.Onizleme);
            var duyuru = s1.Ac("Duyuru geçmişi", "Duyuruyu kimin ne zaman okuduğu görünür.", mevcut.Duyurular);
            s1.Bolum("Kurulum");
            var dosya = s1.Ac("Dosya gönder ve al", "", mevcut.Dosya);
            var yazici = s1.Ac("Yazıcı kur ve onar", "", mevcut.Yazici);
            var program = s1.Ac("Program kur", "", mevcut.Program);
            var duvar = s1.Ac("Duvar kâğıdı", "", mevcut.Duvar);
            s1.Not("Kapatılan özellik menülerden kalkar.");

            var s2 = Sayfa();
            s2.Bolum("Dosya paylaşımı");
            var paylasim = s2.Ac("Bilgisayarlar arasında dosya paylaşımı", "", paylasimAcik);
            var telefon = s2.Ac("Telefonlardan dosya kabul et", "Telefonda LocalSend uygulaması gerekir.", telefonAcik);
            s2.Not("LocalSend, bilgisayarları adlarıyla gösterir; bu bilgisayar \"Müdür\" olarak görünür. Dosya gelince Kaydet, Yazdır ya da Reddet sorulur.");
            s2.Bolum("Mesajlar");
            var yanit = s2.Ac("Gelen mesaja yanıt verilebilsin", "", mevcut.MesajYanit);

            var s3 = Sayfa();
            s3.Bolum("Bütün bilgisayarlarda");
            var tus = s3.Ac("Caps Lock ve Num Lock göstergesi", "", mevcut.TusGosterge);
            var klasik = s3.Ac("Klasik sağ tık menüsü", "Windows 11'de, bir sonraki oturum açılışında geçerli olur.", mevcut.KlasikMenu);
            s3.Not("Klasik menüde \"Sem ile gönder\" ve diğer seçenekler doğrudan görünür. Windows 10'a dokunulmaz.");

            var s4 = Sayfa();
            void Pencere(string metin, string aciklama, Action ac) { var r = s4.Ekle(new AyarSatiri(metin, aciklama, "Aç…")); r.Dugme.AccessibleName = metin + ", aç"; r.Tik += () => ac?.Invoke(); }
            s4.Bolum("Zamanlı işler");
            Pencere("Açılış ve kapanış", "Açık günler, açılma ve kapanma saatleri", acKapAc);
            Pencere("Otomatik işler", "Sabah özeti, akşam bakımı, gece yedeği, bekleyen duyurular", otomatikAc);
            s4.Not("Bu iki pencere kendi Kaydet düğmesiyle kaydedilir.");

            void TelefonDurumu() { telefon.Enabled = paylasim.Acik; telefon.Invalidate(); }
            paylasim.Degisti += (s, e) => TelefonDurumu(); TelefonDurumu();

            var ok = Diyalog.AltDugmeler(this, "Kaydet", ButonTuru.Birincil);
            ok.Click += (s, e) =>
            {
                Ayar.Onizleme = onizleme.Acik; Ayar.Dosya = dosya.Acik; Ayar.Yazici = yazici.Acik; Ayar.Program = program.Acik; Ayar.Duvar = duvar.Acik; Ayar.Duyurular = duyuru.Acik;
                Ayar.MesajYanit = yanit.Acik; Ayar.KlasikMenu = klasik.Acik; Ayar.TusGosterge = tus.Acik;
                Paylasim = paylasim.Acik; Telefon = telefon.Acik; Gorunum = (GorunusSecimi)gorunum.Secili;
                DialogResult = DialogResult.OK; Close();
            };
            AyarYardim.SekmeyeSigdir(this, sekme, sayfalar);
            AyarYardim.KapanirkenSor(this, () => AyarYardim.Ozet(Icerik));
        }

        internal void OnizlemeSekme(int i) => sekme.Secili = i;
    }

    // ================================================================== Otomatik işler
    /// <summary>Sabah özeti, akşam bakımı, gece yedeği ve bekleyen duyuru süresi. "Şimdi" düğmeleri kaydedilmiş ayarla çalışır: değişiklik varsa önce kaydetmeyi sorar.</summary>
    class OtomatikForm : ModernForm
    {
        public Action SimdiBakim, SimdiYedek, GeriYukle, SabahGoster;
        /// <summary>Alanlar okunup doğrulandıktan sonra ayarı yazar.</summary>
        public Action Kaydet;
        public bool SabahKart, BakimAcik, BakimWu, BakimKapat, YedekAcik;
        public string SabahSaat, BakimSaat, YedekSaat, YedekYol, YedekEk;
        public int BakimGun, YedekGun, DuyuruSaat;
        readonly SekmeSeridi sekme = new SekmeSeridi("Sabah özeti", "Akşam bakımı", "Gece yedeği", "Bekleyen duyurular");
        readonly List<AyarSayfasi> sayfalar = new List<AyarSayfasi>();
        readonly Label alt; string ilk;
        readonly Func<bool> oku;

        public OtomatikForm(YonetimAyar a) : base("Otomatik işler", 520, 560)
        {
            Icerik.Controls.Add(sekme);
            sekme.Degisti += () => { for (int i = 0; i < sayfalar.Count; i++) sayfalar[i].Visible = i == sekme.Secili; };
            AyarSayfasi Sayfa()
            {
                var p = new AyarSayfasi(Icerik.Width) { Location = new Point(0, sekme.Bottom + Tema.S(10)), Visible = sayfalar.Count == 0 };
                sayfalar.Add(p); Icerik.Controls.Add(p); return p;
            }
            Giris Alan(AyarSayfasi p, string etiket, string deger, int gen, GirisBicimi bicim, string ipucu = "", string aciklama = "")
            {
                var g = new Giris { Text = deger, Width = Tema.S(gen), Ipucu = ipucu, Bicim = bicim }; g.Kutu.AccessibleName = etiket;
                p.Ekle(new AyarSatiri(etiket, aciklama, g)); return g;
            }
            Buton Dugme(string m, string ik) { var b = new Buton(m, ik, ButonTuru.Ikincil) { Height = Tema.S(Olcu.ButonKucuk) }; b.BoyutAyarla(); return b; }
            void Bagla(Anahtar ust, params Control[] altlar) { void D() { foreach (var c in altlar) { (c.Parent as AyarSatiri ?? c).Enabled = ust.Acik; } } ust.Degisti += (s, e) => D(); D(); }

            // Sabah özeti
            var p1 = Sayfa();
            var sabah = p1.Ac("Her açık gün sabah özeti göster", "Açılmayan bilgisayarlar, yazıcı, internet, sorunlar, bakım ve yedek", a.SabahKart);
            var sabahSaat = Alan(p1, "Saat", a.SabahKartSaat, 72, GirisBicimi.Saat);
            var sg = Dugme("Şimdi göster", Ik.Gunes); p1.Ekle(new AyarSatiri("Bugünün özeti", "", sg)); sg.Click += (s, e) => SabahGoster?.Invoke();
            Bagla(sabah, sabahSaat);

            // Akşam bakımı
            var p2 = Sayfa();
            var bakim = p2.Ac("Haftada bir akşam bakımı yap", "Kapalı bilgisayarlar ağdan açılır, eski Sem Ajan güncellenir.", a.BakimAcik);
            var gunler = new[] { 1, 2, 3, 4, 5, 6, 0 }; var kisa = new[] { "Paz", "Pzt", "Sal", "Çar", "Per", "Cum", "Cmt" };
            var gunSec = new Segmentli(gunler.Select(i => (kisa[i], "")).ToArray()) { Secili = Math.Max(0, Array.IndexOf(gunler, a.BakimGun)) };
            p2.Ekle(new AyarSatiri("Gün", "", gunSec));
            var bakimSaat = Alan(p2, "Başlama saati", a.BakimSaat, 72, GirisBicimi.Saat);
            var wu = p2.Ac("Windows güncellemelerini kur", "", a.BakimWu);
            var kapat = p2.Ac("Bitince bilgisayarları kapat", "Oturumu açık olan kapatılmaz, kapanma saatini bekler.", a.BakimKapat);
            var bs = Dugme("Şimdi başlat", Ik.Yenile);
            p2.Ekle(new AyarSatiri("Bakımı şimdi yap", a.BakimSon != "" ? "Son: " + AyarYardim.SonKayit(a.BakimSon) : "Henüz yapılmadı", bs));
            p2.Not("Geçici dosyalar temizlenir, hızlı virüs taraması yapılır, seçiliyse Windows güncellemeleri kurulur. Bu bilgisayar ve saatin yanındaki Sem Ajan açık olmalı. Bakım sürerken bilgisayarlar otomatik kapanmaz.");
            Bagla(bakim, gunSec, bakimSaat, wu, kapat);

            // Gece yedeği
            var p3 = Sayfa();
            var yedek = p3.Ac("Her açık gün Sem Dosyalar'ı yedekle", "Yalnız değişen dosyalar bu bilgisayara kopyalanır.", a.YedekAcik);
            var yedekSaat = Alan(p3, "Saat", a.YedekSaat, 72, GirisBicimi.Saat, "", "Kapanma saatinden önce olmalı");
            var yolKutu = new Panel { BackColor = Renk.Zemin, Width = Tema.S(250) };
            var yol = new Giris { Text = a.YedekYol, Ipucu = "D:\\Sem Yedek", Bicim = GirisBicimi.Yok }; yol.Kutu.AccessibleName = "Yedek klasörü";
            var gozat = new Buton("Seç…", "", ButonTuru.Ikincil) { Height = yol.Height }; gozat.BoyutAyarla(); yolKutu.Height = yol.Height;
            yol.Width = yolKutu.Width - gozat.Width - Tema.S(6); gozat.Left = yolKutu.Width - gozat.Width; yolKutu.Controls.Add(yol); yolKutu.Controls.Add(gozat);
            p3.Ekle(new AyarSatiri("Yedek klasörü", "D:\\ ya da USB disk", yolKutu));
            gozat.Click += (s, e) => { using (var d = new KlasorSecici { SelectedPath = yol.Text }) if (d.ShowDialog(this) == DialogResult.OK) yol.Text = d.SelectedPath; };
            var ek = Alan(p3, "Ek klasör", a.YedekEk, 250, GirisBicimi.Yok, "C:\\Users\\Public\\Documents", "İsteğe bağlı, her bilgisayarda");
            var yedekGun = new Adim(1, 365, a.YedekGun, "gün"); p3.Ekle(new AyarSatiri("Eski sürümleri sakla", "", yedekGun));
            var ikili = new Panel { BackColor = Renk.Zemin }; var ys = Dugme("Şimdi yedekle", Ik.BulutYukle); var gy = Dugme("Geri yükle…", Ik.Gecmis);
            gy.Left = ys.Width + Tema.S(6); ikili.Size = new Size(gy.Right, ys.Height); ikili.Controls.Add(ys); ikili.Controls.Add(gy);
            p3.Ekle(new AyarSatiri("Yedek", a.YedekSon != "" ? "Son: " + AyarYardim.SonKayit(a.YedekSon) : "Henüz alınmadı", ikili));
            gy.Click += (s, e) => GeriYukle?.Invoke();
            p3.Not("Dosya başına en çok " + a.YedekSinirMb + " MB; daha büyük dosyalar atlanır.");
            Bagla(yedek, yedekSaat, yolKutu, ek, yedekGun);

            // Bekleyen duyurular
            var p4 = Sayfa();
            var duyuru = new Adim(1, 336, a.DuyuruGecerlilikSaat, "saat");
            p4.Ekle(new AyarSatiri("Kapalı bilgisayar için bekleme süresi", "Bilgisayar bu süre içinde açılırsa duyuru ona da gider.", duyuru));

            var ok = Diyalog.AltDugmeler(this, "Kaydet", ButonTuru.Birincil);
            alt = AyarYardim.AltYazi(this); AyarYardim.SekmeyeSigdir(this, sekme, sayfalar);
            foreach (var g in new[] { sabahSaat, bakimSaat, yedekSaat, yol, ek }) g.TextChanged += (s, e) => { if (alt.Text != "") alt.Text = ""; };

            bool Hata(int sayfa, Giris g, string m) { sekme.Secili = sayfa; g.Hatali = true; alt.ForeColor = Renk.HataKoyu; alt.Text = m; g.Focus(); return false; }
            oku = () =>
            {
                TimeSpan t; alt.Text = "";
                if (!Diyalog.SaatCoz(sabahSaat.Text, out t)) return Hata(0, sabahSaat, "Saati 08:15 biçiminde yazın."); SabahSaat = t.ToString(@"hh\:mm");
                if (!Diyalog.SaatCoz(bakimSaat.Text, out t)) return Hata(1, bakimSaat, "Saati 19:00 biçiminde yazın."); BakimSaat = t.ToString(@"hh\:mm");
                if (!Diyalog.SaatCoz(yedekSaat.Text, out t)) return Hata(2, yedekSaat, "Saati 17:30 biçiminde yazın."); YedekSaat = t.ToString(@"hh\:mm");
                YedekYol = yol.Text.Trim(); YedekEk = ek.Text.Trim();
                if (yedek.Acik && (YedekYol == "" || !Path.IsPathRooted(YedekYol))) return Hata(2, yol, "Tam yol yazın, örneğin D:\\Sem Yedek.");
                if (YedekEk != "" && !Path.IsPathRooted(YedekEk)) return Hata(2, ek, "Ek klasörü tam yoluyla yazın ya da boş bırakın.");
                SabahKart = sabah.Acik; BakimAcik = bakim.Acik; BakimWu = wu.Acik; BakimKapat = kapat.Acik; YedekAcik = yedek.Acik;
                BakimGun = gunler[Math.Max(0, gunSec.Secili)]; YedekGun = yedekGun.Deger; DuyuruSaat = duyuru.Deger;
                return true;
            };
            bs.Click += (s, e) => { if (OnceKaydet("Bakım")) SimdiBakim?.Invoke(); };
            ys.Click += (s, e) => { if (OnceKaydet("Yedek")) SimdiYedek?.Invoke(); };
            ok.Click += (s, e) => { if (!oku()) return; Kaydet?.Invoke(); DialogResult = DialogResult.OK; Close(); };
            Shown += (s, e) => ilk = AyarYardim.Ozet(Icerik);
            FormClosing += (s, e) =>
            {
                if (DialogResult == DialogResult.OK || ilk == null || AyarYardim.Ozet(Icerik) == ilk) return;
                if (MesajKutusu.Sor(this, "Değişiklikler kaydedilmedi", "Pencereyi kapatırsanız yaptığınız değişiklikler silinir.", "Kaydetmeden kapat", true) != true) { e.Cancel = true; DialogResult = DialogResult.None; }
            };
        }

        /// <summary>Kaydedilmemiş değişiklik varsa önce kaydetmeyi sorar; iş yalnız kaydedilmiş ayarla başlar.</summary>
        bool OnceKaydet(string ne)
        {
            if (ilk == null || AyarYardim.Ozet(Icerik) == ilk) return true;
            if (!oku()) return false;
            if (MesajKutusu.Sor(this, "Önce kaydedilsin mi?", ne + " kaydedilmiş ayarlarla çalışır. Yaptığınız değişiklikler önce kaydedilir.", "Kaydet ve sürdür") != true) return false;
            Kaydet?.Invoke(); ilk = AyarYardim.Ozet(Icerik); alt.ForeColor = Renk.YesilKoyu; alt.Text = "Değişiklikler kaydedildi."; return true;
        }

        internal void OnizlemeSekme(int i) => sekme.Secili = i;
    }

    // ================================================================== Açılış ve kapanış
    /// <summary>
    /// Solda haftanın programı (açık günler, açılış ve kapanış saati), sağda her bilgisayar için "Genel / özel saat / Hiç" seçimi,
    /// altta uyarı ve erteleme.
    /// </summary>
    class AcKapForm : ModernForm
    {
        readonly YonetimAyar ayar;
        readonly Anahtar[] gun = new Anahtar[7];
        readonly Giris[] acSaat = new Giris[7], kapSaat = new Giris[7];
        readonly Label[] kapali = new Label[7];
        readonly Anahtar acilista;
        readonly Adim uyari, erteleDk, erteleHak;
        readonly Func<Pc, bool> yoneticiMi;
        readonly Label alt;
        // mod: "" = genel (programdaki saat), "-" = hiç, "08:30" = özel saat
        readonly List<(Pc Pc, string[] Mod)> satirlar = new List<(Pc, string[])>();

        public AcKapForm(YonetimAyar ayar, List<Pc> pcler, Func<Pc, bool> yoneticiMi) : base("Açılış ve kapanış", 744, 520)
        {
            SabitBoyut = true; this.ayar = ayar; this.yoneticiMi = yoneticiMi;
            var mudur = pcler.FirstOrDefault(yoneticiMi)?.Baslik ?? "Yönetici bilgisayarı";
            int g = Icerik.Width, L = Tema.S(336), x2 = L + Tema.S(14), R = g - x2, ic = Tema.S(12), kw = Tema.S(58), kolKap = L - ic - kw, kolAc = kolKap - kw - Tema.S(6), satirH = Tema.S(33), basH = Tema.S(30);
            var ok = Diyalog.AltDugmeler(this, "Kaydet", ButonTuru.Birincil);
            alt = AyarYardim.AltYazi(this);
            var kay = new Panel { AutoScroll = true, BackColor = Renk.Zemin };
            var kutu = InceKaydirma.Sar(kay); kutu.SetBounds(0, 0, g + Tema.S(12), ok.Top - Tema.S(14)); kutu.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Icerik.Width += Tema.S(12); ok.Left -= Tema.S(12); foreach (var b in Icerik.Controls.OfType<Buton>().Where(b => b != ok)) b.Left -= Tema.S(12);
            Icerik.Controls.Add(kutu);

            void Ust(Control kart, string metin, int x, int w, bool baslik, bool orta = false) { var h = Yazi.Etiket(metin, Tema.Pt.Ikincil, baslik, baslik ? Renk.Yazi : Renk.Yazi2, false); h.TextAlign = orta ? ContentAlignment.MiddleCenter : ContentAlignment.MiddleLeft; h.SetBounds(x, 1, w, basH - 1); kart.Controls.Add(h); }

            // ---------------- Sol: haftanın programı
            var hafta = new CamKart { BasH = basH, Bounds = new Rectangle(0, 0, L, basH + 7 * satirH + 2) };
            hafta.Paint += (s, e) => { for (int i = 1; i < 7; i++) Tema.Ayrac(e.Graphics, ic, L - ic, basH + i * satirH); };
            Ust(hafta, "Haftanın programı", ic, kolAc - ic, true); Ust(hafta, "Açılış", kolAc, kw, false, true); Ust(hafta, "Kapanış", kolKap, kw, false, true);
            kay.Controls.Add(hafta); int y = basH;
            foreach (int d in new[] { 1, 2, 3, 4, 5, 6, 0 })
            {
                TimeSpan t; bool acik = Diyalog.SaatCoz(ayar.Kapanma[d], out t); int dd = d;
                kapSaat[d] = SaatKutusu(acik ? t.ToString(@"hh\:mm") : d == 6 ? "17:00" : "18:00", AjanAyar.GunAd[d] + " kapanış", "");
                acSaat[d] = SaatKutusu(acik ? ayar.Acilis[d] : "", AjanAyar.GunAd[d] + " açılış", "yok");
                kapSaat[d].Location = new Point(kolKap, y + (satirH - kapSaat[d].Height) / 2 + 1); acSaat[d].Location = new Point(kolAc, kapSaat[d].Top);
                kapali[d] = Yazi.Etiket("Kapalı", Tema.Pt.Govde, false, Renk.Yazi2, false); kapali[d].TextAlign = ContentAlignment.MiddleCenter; kapali[d].SetBounds(kolAc, y, kolKap + kw - kolAc, satirH - 2);
                gun[d] = new Anahtar(AjanAyar.GunAd[d]) { Acik = acik, Bounds = new Rectangle(ic, y + 1, kolAc - ic - Tema.S(20), satirH - 1) };
                gun[d].Degisti += (s, e) => GunDurumu(dd);
                foreach (var k in new[] { acSaat[d], kapSaat[d] }) k.TextChanged += (s, e) => { if (alt.Text != "") alt.Text = ""; };
                hafta.Controls.AddRange(new Control[] { gun[d], acSaat[d], kapSaat[d], kapali[d] }); GunDurumu(d);
                y += satirH;
            }
            Label Not(string metin, int x, int ust, int w) { var n = Yazi.Etiket(metin, Tema.Pt.Ikincil, false, Renk.Yazi2, false); using (var gr = CreateGraphics()) n.SetBounds(x, ust, w, Tema.OlcYukseklik(gr, metin, n.Font, w - Tema.S(4)) + Tema.S(4)); kay.Controls.Add(n); return n; }
            var n1 = Not("Açılış boşsa bilgisayarlar o gün saatle açılmaz. Kapalı günde açılmaz, kendiliğinden de kapanmaz.", Tema.S(2), hafta.Bottom + Tema.S(8), L - Tema.S(4));

            // ---------------- Sağ: bilgisayarlar. Genel ayara uyanlar sade durur, özel saat ve "Hiç" öne çıkar
            int cipW = Tema.S(64), sutKap = R - Tema.S(18) - cipW, sutAc = sutKap - cipW - Tema.S(2), ph = Tema.S(33);
            var pcKart = new CamKart { BasH = basH, Bounds = new Rectangle(x2, 0, R, hafta.Height) }; kay.Controls.Add(pcKart);
            Ust(pcKart, "Bilgisayarlar", ic, sutAc - ic, true); Ust(pcKart, "Açılış", sutAc, cipW, false, true); Ust(pcKart, "Kapanış", sutKap, cipW, false, true);
            var liste = new Panel { AutoScroll = true, BackColor = Renk.Yuzey };
            var lkutu = InceKaydirma.Sar(liste); lkutu.SetBounds(Tema.S(4), basH + 1, R - Tema.S(8), pcKart.Height - basH - Tema.S(4)); lkutu.BackColor = Renk.Yuzey; pcKart.Controls.Add(lkutu);
            var ipucu = new Ipucu { ShowAlways = true, InitialDelay = 300 }; Disposed += (s, e) => ipucu.Dispose();
            int sy = 0; bool elle = false;
            foreach (var p in pcler.OrderBy(p => yoneticiMi(p) ? 0 : 1).ThenBy(p => Gruplar.Sira(p.Grup)).ThenBy(p => p.Baslik, StringComparer.CurrentCultureIgnoreCase))
            {
                bool yon = yoneticiMi(p), macYok = !yon && p.Mac == ""; string ad = p.Baslik; elle |= macYok; int ust = sy;
                var sat = new CizPaneli { BackColor = Renk.Yuzey, Bounds = new Rectangle(1 - Tema.S(4), sy, R - 2, ph) };
                sat.Ciz = gr =>
                {
                    if (ust > 0) Tema.Ayrac(gr, ic, R - 2 - ic, 0);
                    Tema.Ikon(gr, Ik.Masaustu, new RectangleF(ic, 0, Tema.S(16), ph), 16, yon ? Renk.Vurgu : Renk.Yazi3);
                    float ax = ic + Tema.S(24), aw = sutAc - ax - Tema.S(macYok ? 22 : 4);
                    Tema.YaziCiz(gr, ad, yon ? Tema.YaziKalin(Tema.Pt.Govde) : Tema.Yazi(Tema.Pt.Govde), Renk.Yazi, new RectangleF(ax, 0, aw, ph));
                    if (macYok) Tema.Ikon(gr, Ik.Bilgi, new RectangleF(ax + Math.Min(aw, Tema.Olc(gr, ad, Tema.Yazi(Tema.Pt.Govde))) + Tema.S(4), 0, Tema.S(14), ph), 14, Renk.Turuncu);
                };
                if (macYok) ipucu.SetToolTip(sat, "İlk kez elle açılmalı. Bir kez açılınca sonraki sabahlar buradan açılır.");
                string ozel;
                var mod = new[]
                {
                    yon ? "-" : ayar.Acilmayan.Contains(p.Ad) ? "-" : ayar.AcilisOzel.TryGetValue(p.Ad, out ozel) ? ozel : "",
                    yon && !ayar.YoneticiAyarli ? "-" : ayar.Kapanmayan.Contains(p.Ad) ? "-" : ayar.KapanisOzel.TryGetValue(p.Ad, out ozel) ? ozel : "",
                };
                for (int i = 0; i < 2; i++)
                {
                    if (yon && i == 0) { var elleL = Yazi.Etiket("elle", Tema.Pt.Govde, false, Renk.Yazi3, false); elleL.TextAlign = ContentAlignment.MiddleCenter; elleL.SetBounds(sutAc - 1, 0, cipW, ph - 2); sat.Controls.Add(elleL); continue; }
                    int ii = i; var c = new SaatCipi { Size = new Size(cipW, Tema.S(24)) }; c.Location = new Point((i == 0 ? sutAc : sutKap) - 1, (ph - c.Height) / 2);
                    void Yaz() { c.Mod = mod[ii]; c.AccessibleName = ad + (ii == 0 ? " açılış: " : " kapanış: ") + c.Text; }
                    Yaz();
                    c.Click += (s, e) => new AcilirMenu()
                        .Ekle("Genel", Ik.Takvim, () => { mod[ii] = ""; Yaz(); }, false, "haftanın programı")
                        .Ekle("Özel saat…", Ik.Saat, () => { var t = SaatForm.Sor(this, ad, ii == 0, mod[ii].Contains(":") ? mod[ii] : ii == 0 ? "08:30" : "18:00"); if (t != null) { mod[ii] = t; Yaz(); } })
                        .Ekle("Hiç", Ik.Duraklat, () => { mod[ii] = "-"; Yaz(); }, false, ii == 0 ? "sabah açılmaz" : "otomatik kapanmaz")
                        .Goster(c, false);
                    sat.Controls.Add(c);
                }
                liste.Controls.Add(sat); satirlar.Add((p, mod)); sy += ph;
            }
            if (pcler.Count == 0) { var bos = Yazi.Etiket("Henüz bilgisayar yok.", Tema.Pt.Govde, false, Renk.Yazi2); bos.Location = Tema.P(12, 10); liste.Controls.Add(bos); }
            var n2 = Not("Genel, haftanın programına uyar. Saatle açılma için " + mudur + " o saatte açık olmalı." + (elle ? " Turuncu işaretli bilgisayar ilk kez elle açılmalı." : ""), x2 + Tema.S(2), hafta.Bottom + Tema.S(8), R - Tema.S(4));

            // ---------------- Alt: birlikte açma ve kapanma uyarısı
            y = Math.Max(n1.Bottom, n2.Bottom) + Tema.S(10);
            var serit = new CamKart { Bounds = new Rectangle(0, y, g, Tema.S(46 + 44) + 2) }; kay.Controls.Add(serit);
            serit.Paint += (s, e) => Tema.Ayrac(e.Graphics, ic, g - ic, Tema.S(46));
            acilista = new Anahtar(mudur + " açılınca diğerlerini de aç", "Günün ilk açılışında. Özel saati olan kendi saatini bekler.") { Bounds = new Rectangle(ic, 1, g - 2 * ic, Tema.S(45)), Acik = ayar.AcilistaAc };
            serit.Controls.Add(acilista);
            int sx = ic, sut = Tema.S(46), sh = Tema.S(44);
            Adim Sayi(string etiket, int deger, int min, int max, string birim)
            {
                var a = new Adim(min, max, deger, birim) { AccessibleName = etiket, Width = Tema.S(100) };
                var l = Yazi.Etiket(etiket, Tema.Pt.Govde); serit.Controls.Add(l); l.Location = new Point(sx, sut + (sh - l.Height) / 2 + 1);
                a.Location = new Point(l.Right + Tema.S(8), sut + (sh - a.Height) / 2 + 1); serit.Controls.Add(a); sx = a.Right + Tema.S(22); return a;
            }
            uyari = Sayi("Kapanmadan önce uyar", ayar.UyariDk, 1, 30, "dk");
            erteleDk = Sayi("Erteleme", ayar.ErteleDk, 1, 120, "dk");
            erteleHak = Sayi("Günde en çok", ayar.ErteleHak, 0, 10, "kez");

            ClientSize = new Size(ClientSize.Width, ClientSize.Height + serit.Bottom + Tema.S(2) - kutu.Height);
            ok.Click += (s, e) => Kaydet();
            AyarYardim.KapanirkenSor(this, () => AyarYardim.Ozet(Icerik));
        }

        /// <summary>Bilgisayarın açılış ya da kapanış seçimi. "Genel" sade gri yazı, özel saat mavi, "Hiç" gri dolgulu; üzerine gelince düğme gibi belirir.</summary>
        internal class SaatCipi : OdakliDenetim
        {
            string mod = ""; bool uz;
            public string Mod { get => mod; set { mod = value; Text = mod == "" ? "Genel" : mod == "-" ? "Hiç" : mod; Invalidate(); } }
            public SaatCipi() : base(AccessibleRole.ButtonDropDown) { Cursor = Cursors.Hand; Mod = ""; }
            protected override void OnMouseEnter(EventArgs e) { uz = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { uz = false; Invalidate(); base.OnMouseLeave(e); }
            protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space || e.KeyCode == Keys.Down) { e.Handled = true; OnClick(EventArgs.Empty); } base.OnKeyDown(e); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; Tema.Kaliteli(g); var r = new RectangleF(.5f, .5f, Width - 1, Height - 1); float y = Tema.S(Olcu.Yaricap);
                bool ozel = mod.Contains(":");
                if (ozel) Tema.Doldur(g, r, y, uz ? Renk.Ton(Renk.Mavi, 0.2) : Renk.VurguZemin);
                else if (mod == "-") Tema.Doldur(g, r, y, uz ? Renk.Basili : Renk.Alan);
                else if (uz) Cam.Beyaz(g, r, y, Renk.Yuzey, Renk.CizgiKoyu);
                if (OdakGorunur) Tema.OdakCiz(g, new RectangleF(0, 0, Width, Height), y);
                float w = uz ? Width - Tema.S(14) : Width;
                Tema.YaziCiz(g, Text, ozel ? Tema.YaziKalin(Tema.Pt.Govde) : Tema.Yazi(Tema.Pt.Govde), ozel ? Renk.Vurgu : mod == "-" ? Renk.Yazi : Renk.Yazi2, new RectangleF(0, 0, w, Height), StringAlignment.Center);
                if (uz) Tema.Ikon(g, Ik.AsagiOk, new RectangleF(Width - Tema.S(18), 0, Tema.S(14), Height), 12, Renk.Yazi2);
            }
        }

        void GunDurumu(int d) { bool a = gun[d].Acik; acSaat[d].Visible = kapSaat[d].Visible = a; kapali[d].Visible = !a; }

        static Giris SaatKutusu(string metin, string ad, string ipucu)
        {
            var k = new Giris { Text = metin, Width = Tema.S(58), Height = Tema.S(25), Bicim = GirisBicimi.Saat };
            if (ipucu != "") k.Ipucu = ipucu;
            k.Kutu.TextAlign = HorizontalAlignment.Center; k.Kutu.MaxLength = 5; k.Kutu.AccessibleName = ad; return k;
        }

        void Hata(Giris k, string m) { k.Hatali = true; alt.Text = m; k.Focus(); }

        void Kaydet()
        {
            var kap = new string[7]; var ac = new string[7];
            foreach (int d in new[] { 1, 2, 3, 4, 5, 6, 0 })
            {
                if (!gun[d].Acik) { kap[d] = ""; ac[d] = ""; continue; }
                TimeSpan tk, ta;
                if (!Diyalog.SaatCoz(kapSaat[d].Text, out tk)) { Hata(kapSaat[d], AjanAyar.GunAd[d] + " kapanış saatini 18:00 biçiminde yazın."); return; }
                kap[d] = tk.ToString(@"hh\:mm");
                if (acSaat[d].Text.Trim() == "") { ac[d] = ""; continue; }
                if (!Diyalog.SaatCoz(acSaat[d].Text, out ta)) { Hata(acSaat[d], AjanAyar.GunAd[d] + " açılış saatini 08:30 biçiminde yazın ya da boş bırakın."); return; }
                if (ta >= tk) { Hata(kapSaat[d], AjanAyar.GunAd[d] + " kapanış saati açılıştan sonra olmalı."); return; }
                ac[d] = ta.ToString(@"hh\:mm");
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

    /// <summary>Tek bir saat sorar (bilgisayara özel açılış ya da kapanış saati).</summary>
    class SaatForm : ModernForm
    {
        public string Saat;
        internal SaatForm(string bilgisayar, bool acilis, string saat) : base("Özel saat", 290, 220)
        {
            AltBaslik = bilgisayar;
            var alan = new FormAlan(Icerik, acilis ? "Açılış saati" : "Kapanış saati", saat, "08:30", 0, 0, Icerik.Width, "Açık günlerin hepsinde bu saat geçerli olur.");
            alan.Kutu.Bicim = GirisBicimi.Saat; alan.Kutu.Kutu.MaxLength = 5;
            var ok = Diyalog.AltDugmeler(this, "Tamam", ButonTuru.Birincil);
            void Tamam()
            {
                TimeSpan t; if (!Diyalog.SaatCoz(alan.Metin, out t)) { alan.Hata("Saati 08:30 biçiminde yazın."); return; }
                Saat = t.ToString(@"hh\:mm"); DialogResult = DialogResult.OK; Close();
            }
            ok.Click += (s, e) => Tamam();
            alan.Kutu.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Tamam(); } };
            Shown += (s, e) => { alan.Kutu.Focus(); alan.Kutu.Kutu.SelectAll(); };
        }
        public static string Sor(IWin32Window sahip, string bilgisayar, bool acilis, string saat) { using (var f = new SaatForm(bilgisayar, acilis, saat)) return f.ShowDialog(sahip) == DialogResult.OK ? f.Saat : null; }
    }

    // ================================================================== Yazıcı kur
    /// <summary>Sürücü klasörünü ve yazıcı bilgisini alır. Klasör arka planda denetlenip paketlenir; sorun ilgili alanın altına yazılır.</summary>
    class YaziciForm : ModernForm
    {
        /// <summary>Merkezdeki Canon i-SENSYS X 1643P'nin adresi.</summary>
        public const string VarsayilanIp = "192.168.1.50";
        readonly FormAlan klasor, ip, ad, surucu; readonly Buton ok, sec; readonly Label alt; bool mesgul;
        public string Ip, Ad, Surucu;
        /// <summary>Sürücü klasörünün sıkıştırılmış hâli.</summary>
        public byte[] Paket;

        public YaziciForm(int kisi = 0) : base("Yazıcı kur", 440, 520)
        {
            if (kisi > 0) AltBaslik = kisi + " bilgisayar";
            int g = Icerik.Width;
            var a = Yazi.Etiket("Canon'un sitesinden indirdiğiniz sürücüyü bir klasöre açın, sonra o klasörü seçin.", Tema.Pt.Govde, false, Renk.Yazi2, false); a.SetBounds(0, 0, g, Tema.S(42)); Icerik.Controls.Add(a);
            sec = new Buton("Seç…", Ik.Klasor, ButonTuru.Ikincil); sec.BoyutAyarla();
            klasor = new FormAlan(Icerik, "Sürücü klasörü", "", "Klasör seçin", 0, Tema.S(46), g - sec.Width - Tema.S(8), "İçinde .inf dosyası olan klasör"); klasor.Kutu.Bicim = GirisBicimi.Yok;
            sec.Height = klasor.Kutu.Height; sec.Location = new Point(g - sec.Width, klasor.Kutu.Top); Icerik.Controls.Add(sec);
            sec.Click += (s, e) => { using (var d = new KlasorSecici { Description = "Sürücü klasörünü seçin", SelectedPath = klasor.Metin }) if (d.ShowDialog(this) == DialogResult.OK) klasor.Kutu.Text = d.SelectedPath; };
            ip = new FormAlan(Icerik, "Yazıcının IP adresi", VarsayilanIp, "192.168.1.50", 0, klasor.Son, g, "Yazıcının ekranında, Menü > Ağ ayarları bölümünde yazar"); ip.Kutu.Bicim = GirisBicimi.Yok;
            ad = new FormAlan(Icerik, "Bilgisayarlarda görünecek ad", "Canon i-SENSYS X 1643P", "", 0, ip.Son, g);
            surucu = new FormAlan(Icerik, "Sürücü adı", "", "Boş bırakılırsa otomatik bulunur", 0, ad.Son, g, "İsteğe bağlı");
            ok = Diyalog.AltDugmeler(this, "Kur", ButonTuru.Birincil, Ik.Yazici); alt = AyarYardim.AltYazi(this); alt.ForeColor = Renk.Yazi2;
            ok.Click += (s, e) => Kur();
            FormClosing += (s, e) => { if (mesgul && DialogResult != DialogResult.OK) { e.Cancel = true; DialogResult = DialogResult.None; } };
        }

        void Kur()
        {
            IPAddress x; string yol = klasor.Metin;
            if (yol == "") { klasor.Hata("Sürücü klasörünü seçin."); return; }
            if (ip.Metin.Split('.').Length != 4 || !IPAddress.TryParse(ip.Metin, out x)) { ip.Hata("Adres dört sayıdan oluşur, örneğin 192.168.1.50."); return; }
            if (ad.Metin == "") { ad.Hata("Yazıcının görünecek adını yazın."); return; }
            Ip = ip.Metin; Ad = ad.Metin; Surucu = surucu.Metin;
            mesgul = true; ok.Enabled = sec.Enabled = false; foreach (var f in new[] { klasor, ip, ad, surucu }) f.Etkin = false; alt.Text = "Sürücü hazırlanıyor…";
            Task.Run(() =>
            {
                byte[] veri = null; string hata = "";
                try
                {
                    if (!Directory.Exists(yol)) hata = "Bu klasör bulunamadı.";
                    else if (!Directory.EnumerateFiles(yol, "*.inf", SearchOption.AllDirectories).Any()) hata = "Bu klasörde .inf dosyası yok. Sürücüyü önce bir klasöre açın.";
                    else
                    {
                        var tmp = Path.Combine(Path.GetTempPath(), "sem_yazici_" + Guid.NewGuid().ToString("N") + ".zip");
                        try { ZipFile.CreateFromDirectory(yol, tmp, CompressionLevel.Optimal, false); veri = File.ReadAllBytes(tmp); }
                        finally { try { File.Delete(tmp); } catch { } }
                    }
                }
                catch (Exception e) { hata = "Klasör okunamadı: " + e.Message; }
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        mesgul = false; ok.Enabled = sec.Enabled = true; foreach (var f in new[] { klasor, ip, ad, surucu }) f.Etkin = true; alt.Text = "";
                        if (hata != "") { klasor.Hata(hata); return; }
                        Paket = veri; DialogResult = DialogResult.OK; Close();
                    }));
                }
                catch { }
            });
        }
    }

    // ================================================================== Güncellemeler
    /// <summary>
    /// Yeni sürüm denetimi ve dağıtım. Tek ana düğme kaç bilgisayarın güncelleneceğini söyler ve onay ister.
    /// Otomatik güncelleme anahtarı değiştiği anda uygulanır.
    /// </summary>
    class GuncellemeForm : ModernForm
    {
        public byte[] Exe; public string YeniSurum; public bool DosyadanSec, EskileriGuncelle;
        /// <summary>Otomatik güncelleme anahtarı değişince: ayarı kaydeder ve bilgisayarlara gönderir.</summary>
        public Action<bool> OtoUygula;
        readonly List<Pc> pcler;
        readonly SonucBasligi bas = new SonucBasligi();
        readonly Buton guncelle, denetle, eskiler, dosya, kapat; readonly Label notlar; readonly Panel notGovde = new Panel { AutoScroll = true, BackColor = Renk.Alan }; readonly Control notKutu;
        readonly TabloKutusu tablo = new TabloKutusu("Bilgisayarların sürümleri", ("Bilgisayar", .20f), ("Sürüm", .10f), ("Durum", .44f), ("Boş disk", .11f), ("Güncellendi", .15f));
        readonly Anahtar oto; readonly Label alt;
        Guncelleme.Surum bulunan; bool mesgul, onizleme;

        /// <summary>Bilgisayar sürümü: "1.9.0" → Version; okunamazsa null.</summary>
        public static Version SurumOku(string s) { Version v; return Version.TryParse((s ?? "").Trim(), out v) ? v : null; }
        static Version Bu => SurumOku(Sabitler.Surum);
        static bool BuPc(Pc p) => p.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase);

        public GuncellemeForm(List<Pc> pcler) : base("Güncellemeler", 640, 520)
        {
            SabitBoyut = true; this.pcler = pcler;
            guncelle = new Buton("Güncelle", Ik.Indir, ButonTuru.Birincil) { Visible = false }; denetle = new Buton("Yeniden denetle", Ik.Yenile, ButonTuru.Ikincil);
            guncelle.Click += (s, e) => Guncelle(); denetle.Click += (s, e) => Denetle();
            notlar = Yazi.Etiket("", Tema.Pt.Govde, false, Renk.Yazi, false); notlar.BackColor = Renk.Alan; notGovde.Controls.Add(notlar); notKutu = InceKaydirma.Sar(notGovde); notKutu.BackColor = Renk.Alan; notKutu.Visible = false;
            tablo.Liste.SelectionMode = SelectionMode.None; tablo.Liste.TabStop = false; tablo.Liste.BosBaslik = "Bilgisayar yok"; tablo.Liste.BosAlt = "Bilgisayarlar eklenince sürümleri burada görünür.";

            // Bilgisayarlarda karışıksa öyle söylenir; anahtar değişince hepsine uygulanır
            var degerler = pcler.Where(p => p.Acik && !string.IsNullOrEmpty(p.SonDurum?["oto_guncelle"])).Select(p => p.SonDurum["oto_guncelle"] != "0").ToList();
            int acikSay = degerler.Count(x => x), kapaliSay = degerler.Count - acikSay;
            const string OtoYazi = "Bilgisayarlar yeni sürümü kendileri denetleyip kurar.";
            oto = new Anahtar("Otomatik güncelleme", acikSay > 0 && kapaliSay > 0 ? acikSay + " bilgisayarda açık, " + kapaliSay + " bilgisayarda kapalı. Değiştirince hepsine uygulanır." : OtoYazi) { Acik = acikSay >= kapaliSay, Height = Tema.S(48) };
            oto.Degisti += (s, e) => { oto.Aciklama = OtoYazi; oto.Invalidate(); OtoUygula?.Invoke(oto.Acik); AltYaz("Otomatik güncelleme " + (oto.Acik ? "açıldı" : "kapatıldı") + ". Kapalı bilgisayarlara açılınca uygulanır.", false); };

            dosya = new Buton("Dosyadan güncelle…", "", ButonTuru.Ikincil); dosya.Click += (s, e) => { DosyadanSec = true; DialogResult = DialogResult.OK; Close(); };
            eskiler = new Buton("", "", ButonTuru.Ikincil) { Visible = false }; eskiler.Click += (s, e) => EskileriSor();
            kapat = new Buton("Kapat", "", ButonTuru.Ikincil) { Width = Tema.S(72) }; kapat.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            alt = Yazi.Etiket("", Tema.Pt.Ikincil, false, Renk.Yazi2, false); alt.AutoEllipsis = true; alt.TextAlign = ContentAlignment.MiddleLeft;
            Icerik.Controls.AddRange(new Control[] { bas, denetle, guncelle, notKutu, tablo, oto, alt, dosya, eskiler, kapat });
            Icerik.Layout += (s, e) => Diz();
            bas.Kur("Yeni sürüm denetleniyor…", "Kurulu sürüm " + Sabitler.Surum, 3); denetle.Enabled = false; TabloYaz();
            Shown += (s, e) => { if (!onizleme) Denetle(); };
        }

        void AltYaz(string m, bool hata) { alt.ForeColor = hata ? Renk.HataKoyu : Renk.Yazi2; alt.Text = m; }
        Version Hedef => bulunan != null && bulunan.YeniMi ? bulunan.Numara : Bu;
        bool YeniVar => bulunan != null && bulunan.YeniMi;
        List<Pc> Eskiler => pcler.Where(p => p.Acik && !BuPc(p) && SurumOku(p.SonDurum?["surum"]) is Version v && v < Bu).ToList();
        List<Pc> Hedefler => YeniVar ? pcler.Where(p => p.Acik && !(SurumOku(p.SonDurum?["surum"]) is Version v && v >= Hedef)).ToList() : Eskiler;

        void TabloYaz()
        {
            tablo.Doldur(pcler.OrderBy(p => p.Acik ? 0 : 1).ThenBy(p => p.Baslik, StringComparer.CurrentCultureIgnoreCase).Select(p =>
            {
                var d = p.SonDurum; var v = SurumOku(d?["surum"]); double gb; DateTime t = DateTime.MinValue;
                bool eski = v != null && v < Hedef, ayrinti = d != null && d.Alan.ContainsKey("ek"), bekliyor = ayrinti && d["yeniden_bekliyor"] == "1";
                bool diskVar = ayrinti & double.TryParse(d?["bos_gb"], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out gb);
                if (ayrinti) DateTime.TryParseExact(d["sem_tarih"], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out t);
                string durum = !p.Acik ? (d == null ? "Kapalı" : eski ? "Kapalı, açılınca güncellenmeli" : "Kapalı") : v == null ? "Sürüm bilinmiyor" : eski ? "Güncelleme bekliyor" : bekliyor ? "Yeniden başlatma bekliyor" : "Güncel";
                if (p.Acik && eski && bekliyor) durum = "Güncellenip yeniden başlatılmalı";
                if (p.Acik && d?["oto_guncelle"] == "0") durum += ", otomatik kapalı";
                bool dikkat = p.Acik && (v == null || eski || bekliyor);
                return new TabloSatiri(p.Ad, p.Baslik, new Hucre(d?["surum"] ?? "", null, false, v), new Hucre(durum, dikkat ? Renk.TuruncuKoyu : (Color?)null, dikkat),
                    new Hucre(diskVar ? gb.ToString("0.#") + " GB" : "", diskVar && gb < 10 && p.Acik ? Renk.TuruncuKoyu : (Color?)null, diskVar && gb < 10 && p.Acik, diskVar ? gb : (IComparable)null),
                    new Hucre(t != DateTime.MinValue ? t.ToString("d MMM", new System.Globalization.CultureInfo("tr-TR")) : "", null, false, t != DateTime.MinValue ? t : (IComparable)null))
                { Nokta = !p.Acik ? Renk.Yazi3 : dikkat ? Renk.Turuncu : Renk.Yesil, Soluk = !p.Acik };
            }));
            int n = Hedefler.Count, eskiSay = Eskiler.Count;
            guncelle.Text = n + " bilgisayarı güncelle"; guncelle.BoyutAyarla(); guncelle.Visible = n > 0;
            eskiler.Text = "Yalnız eskileri " + Sabitler.Surum + " yap (" + eskiSay + ")"; eskiler.BoyutAyarla(); eskiler.Visible = YeniVar && eskiSay > 0;
            Diz();
        }

        void Diz()
        {
            if (kapat == null) return;
            int g = Icerik.Width, h = Icerik.Height, x = g, y = Tema.S(46);
            foreach (var b in new[] { guncelle, denetle }) if (Tema.KendiGorunur(b)) { b.Location = new Point(x - b.Width, Tema.S(4)); x = b.Left - Tema.S(8); }
            bas.SetBounds(0, 0, Math.Max(Tema.S(120), x - Tema.S(8)), Tema.S(44));
            if (Tema.KendiGorunur(notKutu))
            {
                int nh; using (var gr = notlar.CreateGraphics()) nh = Tema.OlcYukseklik(gr, notlar.Text, notlar.Font, g - Tema.S(40)) + Tema.S(4);
                notlar.SetBounds(Tema.S(12), Tema.S(10), g - Tema.S(36), nh); notGovde.AutoScrollMinSize = new Size(0, nh + Tema.S(20));
                notKutu.SetBounds(0, y + Tema.S(4), g, Math.Min(nh + Tema.S(20), Tema.S(112))); y = notKutu.Bottom + Tema.S(6);
            }
            kapat.Location = new Point(g - kapat.Width, h - kapat.Height); dosya.Location = new Point(0, kapat.Top); eskiler.Location = new Point(dosya.Right + Tema.S(8), kapat.Top);
            int sol = (Tema.KendiGorunur(eskiler) ? eskiler.Right : dosya.Right) + Tema.S(12); alt.SetBounds(sol, kapat.Top, Math.Max(10, kapat.Left - sol - Tema.S(8)), kapat.Height);
            oto.SetBounds(0, kapat.Top - oto.Height - Tema.S(12), g, oto.Height);
            tablo.SetBounds(0, y, g + Tema.S(12) > Icerik.Width ? g : g + Tema.S(12), Math.Max(Tema.S(80), oto.Top - y - Tema.S(6)));
        }

        internal void OnizlemeYeni(string numara, string not) { onizleme = true; Bulundu(new Guncelleme.Surum { Etiket = "v" + numara, Numara = Version.Parse(numara), Notlar = not }); }
        internal void OnizlemeDenetlenemedi() { onizleme = true; Denetlenemedi(new WebException("Uzak ad çözülemedi: 'api.github.com'")); }
        internal void OnizlemeIndiriliyor() => Indiriliyor();

        void Bulundu(Guncelleme.Surum s)
        {
            bulunan = s; denetle.Enabled = true;
            if (s.YeniMi)
            {
                bas.Kur("Yeni sürüm hazır: " + s.Numara, "Kurulu sürüm " + Sabitler.Surum, 3);
                notlar.Text = string.IsNullOrWhiteSpace(s.Notlar) ? "Bu sürümle ilgili not yok." : string.Join("\r\n", s.Notlar.Trim().Replace("\r", "").Split('\n').Select(x => x.StartsWith("#") ? x.TrimStart('#', ' ') : x.StartsWith("- ") || x.StartsWith("* ") ? "• " + x.Substring(2) : x));
                notKutu.Visible = true;
            }
            else { notKutu.Visible = false; int n = Eskiler.Count; bas.Kur(n > 0 ? n + " bilgisayar eski sürümde" : pcler.Any(p => !p.Acik) ? "Açık bilgisayarlar güncel" : "Bütün bilgisayarlar güncel", "Kurulu sürüm " + Sabitler.Surum + ", yayınlanan " + s.Numara, n > 0 ? 1 : 0); }
            TabloYaz();
        }
        void Denetlenemedi(Exception e)
        {
            denetle.Enabled = true; notKutu.Visible = false;
            if (e is WebException we && we.Response is HttpWebResponse r && r.StatusCode == HttpStatusCode.NotFound) bas.Kur("Yayınlanmış sürüm yok", "Yeni bir sürüm yayınlanınca burada görünür. Kurulu sürüm " + Sabitler.Surum, 3);
            else { bas.Kur("Yeni sürüm denetlenemedi", "İnternet bağlantısını kontrol edin.", 1); AltYaz(e.Message, true); }
            TabloYaz();
        }

        void Denetle()
        {
            denetle.Enabled = false; AltYaz("", false); bas.Kur("Yeni sürüm denetleniyor…", "Kurulu sürüm " + Sabitler.Surum, 3);
            Task.Run(() =>
            {
                Guncelleme.Surum s = null; Exception hata = null;
                try { s = Guncelleme.SonSurum(); } catch (Exception e) { hata = e; }
                try { BeginInvoke((Action)(() => { if (hata == null) Bulundu(s); else Denetlenemedi(hata); })); } catch { }
            });
        }

        string KapaliNotu() { int k = pcler.Count(p => !p.Acik); return k > 0 ? " Kapalı " + k + " bilgisayar bu kez atlanır." : ""; }

        void EskileriSor()
        {
            var l = Eskiler; if (l.Count == 0) return;
            if (MesajKutusu.Sor(this, l.Count + " bilgisayar güncellensin mi?", "Bu bilgisayardaki Sem Ajan " + Sabitler.Surum + " kurulur: " + Adlar(l) + ". Sem Ajan o bilgisayarlarda kısa süre kapanıp açılır." + KapaliNotu(), "Güncelle") != true) return;
            EskileriGuncelle = true; DialogResult = DialogResult.OK; Close();
        }
        static string Adlar(List<Pc> l) => string.Join(", ", l.Take(6).Select(p => p.Baslik)) + (l.Count > 6 ? " ve " + (l.Count - 6) + " bilgisayar daha" : "");

        void Guncelle()
        {
            if (!YeniVar) { EskileriSor(); return; }
            var l = Hedefler;
            if (MesajKutusu.Sor(this, l.Count + " bilgisayar güncellensin mi?", "Sem Ajan " + bulunan.Numara + " indirilir, doğrulanır ve kurulur: " + Adlar(l) + ". Sem Ajan o bilgisayarlarda kısa süre kapanıp açılır." + KapaliNotu(), "Güncelle") != true) return;
            Indiriliyor();
            Task.Run(() =>
            {
                byte[] exe = null; string hata = "";
                try { exe = Guncelleme.Indir(bulunan); } catch (Exception e) { hata = e.Message; } // özet ve sürüm burada doğrulanır
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        mesgul = false;
                        if (hata == "") { Exe = exe; YeniSurum = bulunan.Numara.ToString(); DialogResult = DialogResult.OK; Close(); return; }
                        guncelle.Enabled = denetle.Enabled = dosya.Enabled = eskiler.Enabled = true; bas.Kur("Sürüm indirilemedi", hata, 2); TabloYaz();
                    }));
                }
                catch { }
            });
        }
        void Indiriliyor()
        {
            mesgul = true; guncelle.Enabled = denetle.Enabled = dosya.Enabled = eskiler.Enabled = false;
            guncelle.Text = "İndiriliyor…"; Diz(); bas.Kur("Sürüm indiriliyor: " + bulunan.Numara, "Kapatırsanız güncelleme başlamaz.", 3);
        }
    }
}
