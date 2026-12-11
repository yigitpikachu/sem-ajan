// Rapor arşivi (ÇÖZGER / RAM): panel sayfası, kurulum sihirbazı, kontrol / düzeltme penceresi.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.Ortak;
using MK = Sem.Arayuz.MesajKutusu;

namespace Sem.Yonetici
{
    // ================================================================== Veri (rapor bilgisayarından gelen durum)
    class RKayit
    {
        public string Id, Durum, Tur, Alt, Ad, Tc, Tarih, Bitis, Dosya, Eklendi, Gonderen, Neden, Metin;
        public bool Surekli;
        public string TurTam => Tur + (Alt != "" ? " (" + Alt + ")" : "");
        public int GunKaldi
        {
            get
            {
                DateTime b;
                if (Surekli || !DateTime.TryParseExact(Bitis, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out b)) return int.MaxValue;
                return (int)(b.Date - DateTime.Today).TotalDays;
            }
        }
    }

    class RDurum
    {
        public bool Acik, Bagli, GirisVar, GecmisBitti;
        public string Grup = "", Hesap = "", Klasor = "", Makine = "", Paylasim = "", PaylasimDurum = "", Asama = "", Hata = "", SonKontrol = "", GirisAdimi = "";
        public int Ilerleme, Toplam, Atlanan;
        public List<RKayit> Kayitlar = new List<RKayit>();
        public List<string[]> Olaylar = new List<string[]>(); // zaman | tür | metin
        public string Imza = "";
    }

    static class RaporIstemci
    {
        static readonly CultureInfo Tr = new CultureInfo("tr-TR");

        /// <summary>Rapor arşivini çalıştıran bilgisayar (DURUM'da rapor=1;...).</summary>
        public static Pc Bul(IEnumerable<Pc> pcler) =>
            pcler.Where(p => p.Acik && p.SonDurum != null && p.SonDurum["rapor"].StartsWith("1;"))
                 .OrderBy(p => p.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase) ? 0 : 1).FirstOrDefault();

        public static RDurum Durum(Pc host)
        {
            var c = Baglanti.Gonder(host.Ip, new Mesaj("RAPOR_DURUM"), 15000);
            if (!c.Tamam) throw new Exception(c["aciklama"].Contains("Bilinmeyen") ? host.Baslik + " bilgisayarındaki Sem güncellenmeli." : c["aciklama"]);
            var metin = Encoding.UTF8.GetString(c.Veri);
            var j = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(metin);
            string S(Dictionary<string, object> d, string k) => d.TryGetValue(k, out var v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : "";
            bool B(Dictionary<string, object> d, string k) => d.TryGetValue(k, out var v) && v is bool b && b;
            int I(Dictionary<string, object> d, string k) { int n; return int.TryParse(S(d, k), out n) ? n : 0; }
            var r = new RDurum
            {
                Acik = B(j, "acik"), Bagli = B(j, "bagli"), GirisVar = B(j, "girisVar"), GecmisBitti = B(j, "gecmisBitti"),
                Grup = S(j, "grup"), Hesap = S(j, "hesap"), Klasor = S(j, "klasor"), Makine = S(j, "makine"), Paylasim = S(j, "paylasim"), PaylasimDurum = S(j, "paylasimDurum"),
                Asama = S(j, "asama"), Hata = S(j, "hata"), SonKontrol = S(j, "sonKontrol"), GirisAdimi = S(j, "girisAdimi"),
                Ilerleme = I(j, "ilerleme"), Toplam = I(j, "toplam"), Atlanan = I(j, "atlanan"),
            };
            if (j.TryGetValue("kayitlar", out var kl) && kl is System.Collections.IEnumerable e)
                foreach (var o in e.OfType<Dictionary<string, object>>())
                    r.Kayitlar.Add(new RKayit
                    {
                        Id = S(o, "id"), Durum = S(o, "durum"), Tur = S(o, "tur"), Alt = S(o, "alt"), Ad = S(o, "ad"), Tc = S(o, "tc"),
                        Tarih = S(o, "tarih"), Bitis = S(o, "bitis"), Surekli = B(o, "surekli"), Dosya = S(o, "dosya"), Eklendi = S(o, "eklendi"),
                        Gonderen = S(o, "gonderen"), Neden = S(o, "neden"), Metin = S(o, "metin"),
                    });
            if (j.TryGetValue("olaylar", out var ol) && ol is System.Collections.IEnumerable oe)
                foreach (var s in oe.OfType<string>()) { var p = s.Split(new[] { '|' }, 3); if (p.Length == 3) r.Olaylar.Add(p); }
            // Liste yalnız değişince yeniden çizilsin (kaydırma yeri kaybolmasın)
            r.Imza = string.Join(";", r.Kayitlar.Select(k => k.Id + k.Durum + k.Ad + k.Tur + k.Bitis + k.Dosya)) + "#" + r.Olaylar.Count + (r.Olaylar.LastOrDefault()?[2] ?? "");
            return r;
        }

        /// <summary>Raporu geçici klasöre alıp varsayılan PDF programıyla açar. Bir günden eski geçici dosyalar silinir.</summary>
        public static void Ac(Pc host, RKayit k)
        {
            var c = Baglanti.Gonder(host.Ip, new Mesaj("RAPOR_DOSYA") { ["id"] = k.Id }, 60000);
            if (!c.Tamam) throw new Exception(c["aciklama"]);
            var klasor = Path.Combine(Path.GetTempPath(), "Sem Raporlar");
            Directory.CreateDirectory(klasor);
            foreach (var f in Directory.GetFiles(klasor)) try { if ((DateTime.Now - File.GetCreationTime(f)).TotalHours > 24) File.Delete(f); } catch { }
            var ad = new string(c["ad"].Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? ' ' : ch).ToArray());
            var yol = Path.Combine(klasor, ad);
            File.WriteAllBytes(yol, c.Veri);
            Process.Start(new ProcessStartInfo(yol) { UseShellExecute = true });
        }

        public static string Tarih(string iso) => iso != null && iso.Length >= 10 ? iso.Substring(8, 2) + "." + iso.Substring(5, 2) + "." + iso.Substring(0, 4) : "";
        public static string KisaZaman(string s)
        {
            DateTime d;
            if (!DateTime.TryParseExact(s, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return s;
            if (d.Date == DateTime.Today) return "bugün " + d.ToString("HH:mm");
            if (d.Date == DateTime.Today.AddDays(-1)) return "dün " + d.ToString("HH:mm");
            return d.ToString(d.Year == DateTime.Today.Year ? "d MMM" : "d MMM yyyy", Tr);
        }

        /// <summary>"gg.aa.yyyy" → "yyyy-MM-dd" (boşsa boş; hatalıysa null)</summary>
        public static string IsoTarih(string s)
        {
            s = (s ?? "").Trim();
            if (s == "") return "";
            DateTime d;
            return DateTime.TryParseExact(s.Replace('/', '.').Replace('-', '.'), new[] { "d.M.yyyy", "dd.MM.yyyy" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d.ToString("yyyy-MM-dd") : null;
        }

        public static string Katla(string s) => Rapor.RaporOkuyucu.Katla((s ?? "").ToUpper(Tr));
    }

    // ================================================================== Satır (rapor, grup, bilgisayar seçimi)
    /// <summary>Solda renkli nokta ya da simge, iki satır yazı, sağda soluk bilgi. Üzerine gelince açık zemin; seçilebilir.</summary>
    class RaporSatiri : Control
    {
        public Color Nokta = Color.Empty;
        public string Ikon = "", Alt = "", Sag = "", Sag2 = "";
        public Color SagRenk = Renk.Yazi3;
        public bool Secili;
        bool uzerinde;

        public RaporSatiri(string baslik, string alt = "", string sag = "")
        {
            Text = baslik; Alt = alt; Sag = sag;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Cursor = Cursors.Hand;
            Height = Tema.S(alt == "" ? 40 : 52);
        }

        protected override void OnMouseEnter(EventArgs e) { uzerinde = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { uzerinde = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            if (Secili || uzerinde)
                using (var p = Tema.Yuvarlak(r, Tema.S(10)))
                {
                    using (var b = new SolidBrush(Secili ? Renk.Acik(Renk.Mavi, 22) : Renk.Hover)) g.FillPath(b, p);
                    if (Secili) using (var pen = new Pen(Renk.Mavi, Tema.S(1.5f))) g.DrawPath(pen, p);
                }
            int x = Tema.S(14);
            if (Ikon != "")
            {
                var daire = new RectangleF(x, (Height - Tema.S(32)) / 2f, Tema.S(32), Tema.S(32));
                using (var b = new SolidBrush(Nokta != Color.Empty ? Renk.Acik(Nokta, 30) : Renk.Hover)) g.FillEllipse(b, daire);
                Tema.IkonCiz(g, Ikon, 11f, Nokta != Color.Empty ? Nokta : Renk.Yazi2, daire);
                x += Tema.S(44);
            }
            else if (Nokta != Color.Empty)
            {
                float d = Tema.S(8);
                using (var b = new SolidBrush(Nokta)) g.FillEllipse(b, x, (Height - d) / 2f, d, d);
                x += Tema.S(22);
            }
            float sagG = 0;
            var fSag = Tema.Yazi(9f);
            if (Sag != "" || Sag2 != "")
            {
                sagG = Math.Min(Width * 0.45f, Math.Max(Tema.Olc(g, Sag, fSag), Tema.Olc(g, Sag2, fSag)) + Tema.S(4));
                var sx = Width - Tema.S(14) - sagG;
                if (Sag2 == "") Tema.YaziCiz(g, Sag, fSag, SagRenk, new RectangleF(sx, 0, sagG, Height), StringAlignment.Far);
                else
                {
                    Tema.YaziCiz(g, Sag, Tema.YaziKalin(9f), SagRenk, new RectangleF(sx, Tema.S(8), sagG, Tema.S(18)), StringAlignment.Far);
                    Tema.YaziCiz(g, Sag2, fSag, Renk.Yazi3, new RectangleF(sx, Tema.S(27), sagG, Tema.S(18)), StringAlignment.Far);
                }
                sagG += Tema.S(16);
            }
            float w = Width - x - Tema.S(14) - sagG;
            if (Alt == "") Tema.YaziCiz(g, Text, Tema.Yazi(10f), Renk.Yazi, new RectangleF(x, 0, w, Height));
            else
            {
                Tema.YaziCiz(g, Text, Tema.YaziKalin(10f), Renk.Yazi, new RectangleF(x, Tema.S(7), w, Tema.S(20)));
                Tema.YaziCiz(g, Alt, Tema.Yazi(9f), Renk.Yazi2, new RectangleF(x, Tema.S(27), w, Tema.S(18)));
            }
        }
    }

    /// <summary>İnce ilerleme çubuğu; toplam bilinmiyorsa kayan parça.</summary>
    class InceCubuk : Control
    {
        public float Oran = -1; // -1: belirsiz
        float kay;
        readonly Timer t = new Timer { Interval = 30 };
        public InceCubuk()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Height = Tema.S(4);
            t.Tick += (s, e) => { kay = (kay + 0.012f) % 1.4f; Invalidate(); };
        }
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); t.Enabled = Visible; }
        protected override void Dispose(bool d) { if (d) t.Dispose(); base.Dispose(d); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            float h = Height;
            using (var p = Tema.Yuvarlak(new RectangleF(0, 0, Width, h), h / 2)) using (var b = new SolidBrush(Renk.Hover)) g.FillPath(b, p);
            RectangleF r;
            if (Oran >= 0) r = new RectangleF(0, 0, Math.Max(h, Width * Math.Min(1, Oran)), h);
            else { float bw = Width * 0.3f; r = new RectangleF(Width * kay - bw, 0, bw, h); }
            g.SetClip(new RectangleF(0, 0, Width, h));
            using (var p = Tema.Yuvarlak(r, h / 2)) using (var b = new SolidBrush(Renk.Mavi)) g.FillPath(b, p);
        }
    }

    // ================================================================== Panel sayfası
    class RaporlarForm : ModernForm
    {
        readonly List<Pc> pcler; readonly YonetimAyar ayarlar;
        readonly Action<string, int> kaydet;
        Pc host; RDurum d; string sonImza = "";
        readonly KartPanel kart;
        readonly Label baslik, alt, ozet;
        readonly InceCubuk cubuk;
        readonly Buton klasorBtn, ayarBtn;
        readonly Giris ara;
        readonly SatirListesi liste = new SatirListesi();
        readonly Timer zaman = new Timer { Interval = 15000 };
        bool aliniyor, klasorVar;
        static readonly CultureInfo Tr = new CultureInfo("tr-TR");

        public RaporlarForm(List<Pc> pcler, YonetimAyar ayarlar, Action<string, int> kaydet) : base("Raporlar", 760, 620)
        {
            SabitBoyut = true; this.pcler = pcler; this.ayarlar = ayarlar; this.kaydet = kaydet;
            int g = Icerik.Width;
            kart = new KartPanel { Location = new Point(0, 0), Size = new Size(g, Tema.S(96)), Dolgu = Renk.Yuzey, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            baslik = Yazi.Etiket("Rapor arşivi", 11.5f, true, Renk.Yazi, false); baslik.AutoEllipsis = true;
            alt = Yazi.Etiket("Durum alınıyor…", 9.25f, false, Renk.Yazi2, false); alt.AutoEllipsis = true;
            cubuk = new InceCubuk { Visible = false };
            klasorBtn = new Buton("Klasörü aç", Ik.KlasorAc, ButonTuru.Ikincil) { Anchor = AnchorStyles.Top | AnchorStyles.Right };
            ayarBtn = new Buton("", Ik.Ayar, ButonTuru.Sade) { Size = Tema.S(36, 36), Anchor = AnchorStyles.Top | AnchorStyles.Right };
            new ToolTip().SetToolTip(ayarBtn, "Rapor arşivi ayarları");
            kart.Controls.AddRange(new Control[] { klasorBtn, ayarBtn, baslik, alt, cubuk });
            kart.Resize += (s, e) => KartDiz();
            klasorBtn.Click += (s, e) => KlasoruAc();
            ayarBtn.Click += (s, e) => Ayarlar();

            ara = new Giris { Ipucu = "Öğrenci ara (ad ya da TC)", Location = new Point(0, Tema.S(110)), Size = new Size(Tema.S(300), Tema.S(40)) };
            ara.TextChanged += (s, e) => Ciz();
            ozet = Yazi.Etiket("", 9f, false, Renk.Yazi3, false); ozet.TextAlign = ContentAlignment.MiddleRight; ozet.AutoEllipsis = true;
            ozet.SetBounds(Tema.S(310), Tema.S(110), g - Tema.S(310), Tema.S(40)); ozet.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            liste.Kutu.SetBounds(0, Tema.S(162), g, Icerik.Height - Tema.S(162));
            liste.Kutu.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Icerik.Controls.AddRange(new Control[] { kart, ara, ozet, liste.Kutu });
            KartDiz();
            zaman.Tick += (s, e) => Al();
            Shown += (s, e) => { Al(); zaman.Start(); };
            FormClosed += (s, e) => zaman.Dispose();
        }

        void KartDiz()
        {
            int w = kart.Width;
            ayarBtn.Location = new Point(w - ayarBtn.Width - Tema.S(14), Tema.S(14));
            // Görünürlük değiştirmek yerine dışarı alınır (Mono/WinForms'ta gizli açılan düğme bazen geri gelmiyor)
            klasorBtn.Location = klasorVar ? new Point(ayarBtn.Left - klasorBtn.Width - Tema.S(6), Tema.S(14)) : new Point(-Tema.S(400), 0);
            int sag = (klasorVar ? klasorBtn.Left : ayarBtn.Left) - Tema.S(12);
            baslik.SetBounds(Tema.S(20), Tema.S(18), sag - Tema.S(20), Tema.S(26));
            alt.SetBounds(Tema.S(20), Tema.S(46), sag - Tema.S(20), Tema.S(22));
            cubuk.SetBounds(Tema.S(20), Tema.S(76), w - Tema.S(40), Tema.S(4));
        }

        void Ui(Action a) { try { if (!IsDisposed && IsHandleCreated) BeginInvoke(a); } catch { } }

        void Al()
        {
            if (aliniyor) return; aliniyor = true;
            host = RaporIstemci.Bul(pcler);
            var h = host;
            Task.Run(() =>
            {
                RDurum yeni = null; string hata = "";
                try { if (h != null) yeni = RaporIstemci.Durum(h); }
                catch (Exception ex) { hata = ex.Message; }
                Ui(() =>
                {
                    aliniyor = false;
                    d = yeni;
                    UstCiz(hata);
                    zaman.Interval = d != null && d.Asama != "" ? 2000 : 15000;
                    var imza = d?.Imza ?? "yok" + hata;
                    if (imza != sonImza) { sonImza = imza; Ciz(); }
                });
            });
        }

        void UstCiz(string hata)
        {
            cubuk.Visible = false;
            klasorVar = d != null;
            ayarBtn.Text = ""; ayarBtn.Size = Tema.S(36, 36);
            if (host == null)
            {
                bool kurulu = ayarlar.RaporPc != "";
                baslik.Text = kurulu ? "Rapor bilgisayarı kapalı" : "Rapor arşivi kurulmadı";
                alt.Text = kurulu ? ayarlar.RaporPc + " açıldığında raporlar burada görünür. Bu arada gruba atılanlar kaybolmaz, açılınca alınır."
                                  : "Telegram grubuna atılan raporları kendiliğinden klasörler.";
                if (!kurulu) { ayarBtn.Text = "Kur"; ayarBtn.Ikon = Ik.Ekle; ayarBtn.Tur = ButonTuru.Birincil; ayarBtn.BoyutAyarla(); }
                baslik.ForeColor = Renk.Yazi; KartDiz(); return;
            }
            ayarBtn.Ikon = Ik.Ayar; ayarBtn.Tur = ButonTuru.Sade;
            if (d == null) { baslik.Text = "Rapor bilgisayarına ulaşılamadı"; alt.Text = hata; KartDiz(); return; }
            int arsiv = d.Kayitlar.Count(k => k.Durum == "guncel" || k.Durum == "eski");
            if (d.Asama != "")
            {
                baslik.Text = d.Asama + (d.Toplam > 0 ? "  " + d.Ilerleme + " / " + d.Toplam : d.Ilerleme > 0 ? "  (" + d.Ilerleme + " mesaj)" : "") + "…";
                baslik.ForeColor = Renk.MaviKoyu;
                alt.Text = (d.Grup != "" ? d.Grup + " · " : "") + arsiv + " rapor arşivde" + (d.Atlanan > 0 ? " · rapor olmayan " + d.Atlanan + " dosya atlandı" : "");
                cubuk.Oran = d.Toplam > 0 ? (float)d.Ilerleme / d.Toplam : -1; cubuk.Visible = true; cubuk.Invalidate();
            }
            else if (d.Hata != "") { baslik.Text = "⚠  Bağlantı sorunu"; baslik.ForeColor = Renk.HataKoyu; alt.Text = d.Hata; }
            else if (!d.Acik) { baslik.Text = "Rapor arşivi kapalı"; baslik.ForeColor = Renk.Yazi; alt.Text = "Ayarlardan Telegram'a giriş yapıp grup seçin."; }
            else if (d.Bagli)
            {
                baslik.Text = "●  Telegram'a bağlı · " + d.Grup; baslik.ForeColor = Renk.YesilKoyu;
                alt.Text = (d.SonKontrol != "" ? "Son kontrol " + RaporIstemci.KisaZaman(d.SonKontrol) + " · " : "") + arsiv + " rapor arşivde · " +
                           (d.PaylasimDurum.StartsWith("hata") ? "ağ paylaşımı kurulamadı" : d.Paylasim);
            }
            else { baslik.Text = "Telegram'a bağlanıyor…"; baslik.ForeColor = Renk.Yazi; alt.Text = d.Grup; }
            KartDiz();
        }

        // ------------------------------------------------------------------ Liste
        void Ciz()
        {
            liste.Temizle();
            int g = liste.Genislik;
            if (d == null)
            {
                if (host == null && ayarlar.RaporPc == "")
                    liste.Ekle(new BosPanel(Ik.Belge, "ÇÖZGER ve RAM raporları tek yerde", "Gruba atılan raporlar türüne göre ayrılır, ad soyadla klasörlenir, süresi dolmadan hatırlatılır.") { Width = g }, 260);
                liste.Bitir(); ozet.Text = ""; return;
            }
            var arsiv = d.Kayitlar.Where(k => k.Durum == "guncel" || k.Durum == "eski").ToList();
            var guncel = arsiv.Where(k => k.Durum == "guncel").ToList();
            int ogrenci = arsiv.Select(k => k.Tc != "" ? k.Tc : RaporIstemci.Katla(k.Ad)).Distinct().Count();
            ozet.Text = ogrenci + " öğrenci · " + guncel.Count(k => k.Tur == "ÇÖZGER") + " ÇÖZGER · " + guncel.Count(k => k.Tur == "RAM") + " RAM";

            var q = RaporIstemci.Katla(ara.Text.Trim());
            if (q != "") { Arama(arsiv.Concat(d.Kayitlar.Where(k => k.Durum == "kontrol")).ToList(), q); liste.Bitir(); return; }

            var kontrol = d.Kayitlar.Where(k => k.Durum == "kontrol").OrderBy(k => k.Eklendi).ToList();
            if (kontrol.Count > 0)
            {
                liste.Baslik("Kontrol bekliyor · " + kontrol.Count);
                foreach (var k in kontrol)
                {
                    var s = Satir(k.Ad != "" ? k.Ad : "Okunamayan dosya", (k.Tur != "" ? k.TurTam + " · " : "") + Ilk(k.Neden), "Kontrol et", (k.Gonderen != "" ? k.Gonderen + " · " : "") + RaporIstemci.KisaZaman(k.Eklendi));
                    s.Ikon = Ik.Goz; s.Nokta = Renk.Turuncu; s.SagRenk = Renk.Turuncu;
                    s.Click += (o, e) => KontrolEt(k);
                }
            }
            var gecen = guncel.Where(k => k.GunKaldi < 0).OrderBy(k => k.Bitis).ToList();
            var yaklasan = guncel.Where(k => k.GunKaldi >= 0 && k.GunKaldi <= 30).OrderBy(k => k.Bitis).ToList();
            if (gecen.Count > 0)
            {
                liste.Baslik("Süresi dolmuş · " + gecen.Count);
                foreach (var k in gecen)
                {
                    var s = Satir(k.Ad, k.TurTam, -k.GunKaldi + " gün önce doldu", RaporIstemci.Tarih(k.Bitis));
                    s.Ikon = Ik.Takvim; s.Nokta = Renk.Hata; s.SagRenk = Renk.HataKoyu; Menu(s, k);
                }
            }
            if (yaklasan.Count > 0)
            {
                liste.Baslik("30 gün içinde dolacak · " + yaklasan.Count);
                foreach (var k in yaklasan)
                {
                    var s = Satir(k.Ad, k.TurTam, k.GunKaldi == 0 ? "bugün doluyor" : k.GunKaldi + " gün kaldı", RaporIstemci.Tarih(k.Bitis));
                    s.Ikon = Ik.Takvim; s.Nokta = Renk.Turuncu; s.SagRenk = Renk.Turuncu; Menu(s, k);
                }
            }
            var son = arsiv.OrderByDescending(k => k.Eklendi).Take(12).ToList();
            if (son.Count > 0)
            {
                liste.Baslik("Son eklenenler");
                foreach (var k in son)
                {
                    var s = Satir(k.Ad, k.TurTam + (k.Durum == "eski" ? " · Eski klasöründe (daha yenisi var)" : k.Surekli ? " · süresiz" : k.Bitis != "" ? " · bitiş " + RaporIstemci.Tarih(k.Bitis) : ""), RaporIstemci.KisaZaman(k.Eklendi));
                    s.Ikon = Ik.Belge; s.Nokta = k.Tur == "RAM" ? Renk.Mavi : Renk.YesilKoyu; Menu(s, k);
                }
            }
            else if (kontrol.Count == 0)
                liste.Ekle(new BosPanel(Ik.Belge, d.GecmisBitti ? "Henüz rapor yok" : "Eski raporlar hazırlanıyor", d.GecmisBitti ? "Gruba atılan ÇÖZGER ve RAM raporları burada görünür." : "Gruptaki eski mesajlar taranıyor; bulunan raporlar birazdan burada.") { Width = g }, 240);

            if (d.Olaylar.Count > 0)
            {
                liste.Baslik("Son işlemler");
                foreach (var o in Enumerable.Reverse(d.Olaylar).Take(8))
                    liste.Ikili(o[2], RaporIstemci.KisaZaman(o[0]), o[1] == "2" ? Renk.HataKoyu : Renk.Yazi2);
            }
            liste.Bitir();
        }

        static string Ilk(string s) => s == "" ? "" : char.ToUpper(s[0], Tr) + s.Substring(1);

        void Arama(List<RKayit> l, string q)
        {
            var uyan = l.Where(k => RaporIstemci.Katla(k.Ad).Contains(q) || (k.Tc != "" && k.Tc.StartsWith(q))).ToList();
            if (uyan.Count == 0) { liste.Ekle(new BosPanel(Ik.Ara, "Bulunamadı", "Bu ada ya da TC'ye ait rapor yok.") { Width = liste.Genislik }, 220); return; }
            foreach (var ogr in uyan.GroupBy(k => k.Tc != "" ? k.Tc : RaporIstemci.Katla(k.Ad)).OrderBy(x => x.First().Ad, StringComparer.Create(Tr, true)))
            {
                liste.Baslik(ogr.First().Ad + (ogr.First().Tc != "" ? " · " + ogr.First().Tc : ""));
                foreach (var k in ogr.OrderBy(k => k.Durum == "kontrol" ? 0 : k.Durum == "guncel" ? 1 : 2).ThenByDescending(k => k.Tarih))
                {
                    var durum = k.Durum == "kontrol" ? "kontrol bekliyor" : k.Durum == "eski" ? "eski" : k.Surekli ? "süresiz" : k.Bitis == "" ? "" : k.GunKaldi < 0 ? "süresi doldu" : "bitiş " + RaporIstemci.Tarih(k.Bitis);
                    var s = Satir(k.TurTam, "Rapor tarihi " + (k.Tarih != "" ? RaporIstemci.Tarih(k.Tarih) : "bilinmiyor") + (k.Dosya != "" && k.Durum != "kontrol" ? " · " + k.Dosya : ""), durum);
                    s.Ikon = k.Durum == "kontrol" ? Ik.Goz : Ik.Belge;
                    s.Nokta = k.Durum == "kontrol" ? Renk.Turuncu : k.Durum == "eski" ? Renk.Yazi3 : k.GunKaldi < 0 ? Renk.Hata : k.Tur == "RAM" ? Renk.Mavi : Renk.YesilKoyu;
                    if (k.Durum == "kontrol") s.Click += (o, e) => KontrolEt(k); else Menu(s, k);
                }
            }
        }

        RaporSatiri Satir(string baslik, string altYazi, string sag, string sag2 = "")
        {
            var s = new RaporSatiri(baslik, altYazi, sag) { Sag2 = sag2, Width = liste.Genislik, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            liste.Ekle(s, 54);
            return s;
        }

        void Menu(RaporSatiri s, RKayit k)
        {
            s.MouseUp += (o, e) =>
            {
                if (e.Button == MouseButtons.Left && ModifierKeys == Keys.None && e.Clicks == 1) { }
                new AcilirMenu().Ekle("Aç", Ik.Ac, () => DosyaAc(k))
                    .Ekle("Düzelt…", Ik.Duzenle, () => KontrolEt(k))
                    .Ayrac().Ekle("Arşivden kaldır", Ik.Sil, () => Kaldir(k), true).ImlecteGoster(this);
            };
            s.DoubleClick += (o, e) => DosyaAc(k);
        }

        void DosyaAc(RKayit k)
        {
            var h = host; if (h == null) return;
            Task.Run(() =>
            {
                try { RaporIstemci.Ac(h, k); }
                catch (Exception ex) { Ui(() => MK.Bilgi(Sahip, "Açılamadı", ex.Message, true)); }
            });
        }

        void KontrolEt(RKayit k)
        {
            if (host == null) return;
            var adlar = d?.Kayitlar.Where(x => x.Durum == "guncel" || x.Durum == "eski").Select(x => (x.Ad, x.Tc)).Distinct().ToList() ?? new List<(string, string)>();
            using (var f = new RaporKontrolForm(host, k, adlar))
                if (f.ShowDialog(Sahip) == DialogResult.OK)
                {
                    kaydet?.Invoke(f.Sonuc, 1);
                    sonImza = ""; Al();
                }
        }

        void Kaldir(RKayit k)
        {
            if (MK.Sor(Sahip, "Arşivden kaldırılsın mı?", k.Ad + " · " + k.TurTam + " arşivden çıkarılır. (Dosya Sem'in silinenler klasöründe saklanır.)", "Kaldır", true) != true) return;
            var h = host;
            Task.Run(() =>
            {
                try
                {
                    var c = Baglanti.Gonder(h.Ip, new Mesaj("RAPOR_KALDIR") { ["id"] = k.Id }, 15000);
                    if (!c.Tamam) throw new Exception(c["aciklama"]);
                    kaydet?.Invoke("Raporlar: " + k.Ad + " · " + k.Tur + " arşivden kaldırıldı", 0);
                }
                catch (Exception ex) { Ui(() => MK.Bilgi(Sahip, "Kaldırılamadı", ex.Message, true)); }
                Ui(() => { sonImza = ""; Al(); });
            });
        }

        void KlasoruAc()
        {
            if (host == null || d == null) return;
            var yol = host.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase) ? d.Klasor : d.Paylasim;
            try { Process.Start("explorer.exe", "\"" + yol + "\""); }
            catch (Exception ex) { MK.Bilgi(Sahip, "Klasör açılamadı", yol + "\n" + ex.Message, true); }
        }

        void Ayarlar()
        {
            using (var f = new RaporKurulumForm(pcler, ayarlar, host, d, kaydet)) f.ShowDialog(Sahip);
            sonImza = ""; Al();
        }
    }

    // ================================================================== Kontrol / düzeltme
    class RaporKontrolForm : ModernForm
    {
        readonly Pc host; readonly RKayit k;
        readonly Buton cozger, ram, kaydetBtn;
        readonly Giris ad, tc, altTur, tarih, bitis;
        readonly Anahtar surekli;
        readonly Label durum, altEtiket;
        string tur;
        public string Sonuc = "";

        public RaporKontrolForm(Pc host, RKayit k, List<(string ad, string tc)> bilinen) : base(k.Durum == "kontrol" ? "Raporu kontrol et" : "Raporu düzelt", 560, 640)
        {
            this.host = host; this.k = k; tur = k.Tur;
            int g = Icerik.Width, y = 0;
            if (k.Durum == "kontrol")
            {
                var neden = Yazi.Etiket("Otomatik arşivlenmedi: " + k.Neden + ". Dosyayı açıp bilgileri tamamlayın.", 9.5f, false, Renk.Yazi2, false);
                neden.SetBounds(0, y, g, Tema.S(40)); Icerik.Controls.Add(neden); y += Tema.S(44);
            }
            var ac = new Buton("Dosyayı aç", Ik.Ac, ButonTuru.Ikincil) { Location = new Point(0, y) };
            ac.Click += (s, e) => Task.Run(() => { try { RaporIstemci.Ac(host, k); } catch (Exception ex) { BeginInvoke((Action)(() => durum.Text = "Açılamadı: " + ex.Message)); } });
            Icerik.Controls.Add(ac); y += Tema.S(52);

            Etiket("Tür", ref y);
            cozger = new Buton("ÇÖZGER", "", ButonTuru.Ikincil) { Location = new Point(0, y), Width = Tema.S(120) };
            ram = new Buton("RAM", "", ButonTuru.Ikincil) { Location = new Point(Tema.S(128), y), Width = Tema.S(120) };
            cozger.Click += (s, e) => TurSec("ÇÖZGER"); ram.Click += (s, e) => TurSec("RAM");
            Icerik.Controls.AddRange(new Control[] { cozger, ram }); y += Tema.S(48);

            Etiket("Ad soyad", ref y);
            ad = Kutu(k.Ad, "Ör. Zehra Özsoy", ref y, g);
            // Bilinen öğrenciler: yazarken tamamlanır, TC kendiliğinden dolar
            var oneri = new AutoCompleteStringCollection(); oneri.AddRange(bilinen.Select(x => x.ad).Distinct().ToArray());
            ad.Kutu.AutoCompleteCustomSource = oneri; ad.Kutu.AutoCompleteMode = AutoCompleteMode.SuggestAppend; ad.Kutu.AutoCompleteSource = AutoCompleteSource.CustomSource;
            ad.TextChanged += (s, e) => { var b = bilinen.FirstOrDefault(x => x.ad == ad.Text.Trim() && x.tc != ""); if (b.tc != null && tc.Text.Trim() == "") tc.Text = b.tc; };
            Etiket("TC kimlik no (biliniyorsa)", ref y);
            tc = Kutu(k.Tc, "11 hane", ref y, g / 2);
            altEtiket = Etiket("RAM rapor türü (ör. Destek Eğitim)", ref y);
            altTur = Kutu(k.Alt, "Destek Eğitim", ref y, g / 2);
            var t1 = Yazi.Etiket("Rapor tarihi", 9f, true, Renk.Yazi2); t1.Location = new Point(0, y);
            var t2 = Yazi.Etiket("Bitiş tarihi", 9f, true, Renk.Yazi2); t2.Location = new Point(g / 2 + Tema.S(8), y);
            Icerik.Controls.AddRange(new Control[] { t1, t2 }); y += Tema.S(22);
            tarih = new Giris { Ipucu = "gg.aa.yyyy", Text = RaporIstemci.Tarih(k.Tarih), Location = new Point(0, y), Width = g / 2 - Tema.S(8) };
            bitis = new Giris { Ipucu = "gg.aa.yyyy", Text = RaporIstemci.Tarih(k.Bitis), Location = new Point(g / 2 + Tema.S(8), y), Width = g / 2 - Tema.S(8) };
            Icerik.Controls.AddRange(new Control[] { tarih, bitis }); y += Tema.S(52);
            surekli = new Anahtar("Süresiz (sürekli) rapor") { Location = new Point(0, y), Width = g / 2, Acik = k.Surekli };
            surekli.Degisti += (s, e) => bitis.Enabled = !surekli.Acik;
            bitis.Enabled = !k.Surekli;
            Icerik.Controls.Add(surekli); y += Tema.S(40);
            durum = Yazi.Etiket("", 9f, false, Renk.HataKoyu, false); durum.SetBounds(g / 2 + Tema.S(8), y, g / 2 - Tema.S(8), Tema.S(32)); durum.TextAlign = ContentAlignment.MiddleRight;
            Icerik.Controls.Add(durum); y += Tema.S(8);

            kaydetBtn = AltDugmeler(k.Durum == "kontrol" ? "Arşivle" : "Kaydet", ButonTuru.Birincil, Ik.Tik);
            kaydetBtn.Click += (s, e) => Gonder(false);
            if (k.Durum == "kontrol")
            {
                var degil = new Buton("Rapor değil", Ik.Sil, ButonTuru.Sade) { Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
                degil.Location = new Point(0, Icerik.Height - degil.Height);
                degil.Click += (s, e) => Gonder(true);
                Icerik.Controls.Add(degil);
            }
            TurSec(tur);
        }

        Label Etiket(string metin, ref int y)
        {
            var l = Yazi.Etiket(metin, 9f, true, Renk.Yazi2); l.Location = new Point(0, y); Icerik.Controls.Add(l); y += Tema.S(22); return l;
        }

        Giris Kutu(string metin, string ipucu, ref int y, int w)
        {
            var gk = new Giris { Ipucu = ipucu, Text = metin ?? "", Location = new Point(0, y), Width = w };
            Icerik.Controls.Add(gk); y += Tema.S(52); return gk;
        }

        void TurSec(string t)
        {
            tur = t;
            cozger.Tur = t == "ÇÖZGER" ? ButonTuru.Birincil : ButonTuru.Ikincil; cozger.Invalidate();
            ram.Tur = t == "RAM" ? ButonTuru.Birincil : ButonTuru.Ikincil; ram.Invalidate();
            if (altTur != null) { altTur.Enabled = t == "RAM"; altEtiket.ForeColor = t == "RAM" ? Renk.Yazi2 : Renk.Yazi3; }
        }

        void Gonder(bool yoksay)
        {
            var m = new Mesaj("RAPOR_KARAR") { ["id"] = k.Id };
            if (yoksay) m["islem"] = "yoksay";
            else
            {
                var t1 = RaporIstemci.IsoTarih(tarih.Text); var t2 = RaporIstemci.IsoTarih(bitis.Text);
                if (tur != "ÇÖZGER" && tur != "RAM") { durum.Text = "Türü seçin: ÇÖZGER mi RAM mı?"; return; }
                if (ad.Text.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Length < 2) { durum.Text = "Ad ve soyadı yazın."; return; }
                if (tc.Text.Trim() != "" && !Rapor.RaporOkuyucu.TcDogru(tc.Text.Trim())) { durum.Text = "TC kimlik numarası geçersiz (boş da bırakabilirsiniz)."; return; }
                if (t1 == null || t2 == null) { durum.Text = "Tarihi gg.aa.yyyy olarak yazın (ör. 02.06.2026)."; return; }
                // ÇÖZGER'de bitiş yazılmadıysa: bir yıllık sayılır
                if (t2 == "" && !surekli.Acik && tur == "ÇÖZGER" && t1 != "") t2 = DateTime.ParseExact(t1, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddYears(1).AddDays(-1).ToString("yyyy-MM-dd");
                m["islem"] = "kaydet"; m["tur"] = tur; m["ad"] = ad.Text.Trim(); m["tc"] = tc.Text.Trim(); m["alt"] = tur == "RAM" ? altTur.Text.Trim() : "";
                m["tarih"] = t1; m["bitis"] = surekli.Acik ? "" : t2; m["surekli"] = surekli.Acik ? "1" : "0";
            }
            kaydetBtn.Enabled = false; durum.ForeColor = Renk.Yazi2; durum.Text = "Kaydediliyor…";
            Task.Run(() =>
            {
                string hata = "";
                try { var c = Baglanti.Gonder(host.Ip, m, 30000); if (!c.Tamam) hata = c["aciklama"]; }
                catch (Exception ex) { hata = ex.Message; }
                BeginInvoke((Action)(() =>
                {
                    kaydetBtn.Enabled = true;
                    if (hata != "") { durum.ForeColor = Renk.HataKoyu; durum.Text = hata; return; }
                    Sonuc = yoksay ? "Raporlar: bir dosya \"rapor değil\" olarak işaretlendi" : "Raporlar: " + ad.Text.Trim() + " · " + tur + (k.Durum == "kontrol" ? " onaylanıp arşivlendi" : " düzeltildi");
                    DialogResult = DialogResult.OK; Close();
                }));
            });
        }
    }

    // ================================================================== Kurulum ve ayarlar
    class RaporKurulumForm : ModernForm
    {
        readonly List<Pc> pcler; readonly YonetimAyar ayarlar; readonly Action<string, int> kaydet;
        Pc host; readonly RDurum d;
        readonly Panel govde;
        readonly Label adimYazi, durum;
        readonly Buton ileri, geri;
        Action ileriIs, geriIs;
        static readonly CultureInfo Tr = new CultureInfo("tr-TR");

        public RaporKurulumForm(List<Pc> pcler, YonetimAyar ayarlar, Pc host, RDurum d, Action<string, int> kaydet) : base("Rapor arşivi", 580, 600)
        {
            SabitBoyut = true;
            this.pcler = pcler; this.ayarlar = ayarlar; this.host = host; this.d = d; this.kaydet = kaydet;
            int g = Icerik.Width;
            adimYazi = Yazi.UstBaslik("", Renk.Yazi3); adimYazi.Location = new Point(0, 0);
            govde = new Panel { Location = new Point(0, Tema.S(28)), Size = new Size(g, Icerik.Height - Tema.S(28) - Tema.S(96)), BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            durum = Yazi.Etiket("", 9.25f, false, Renk.Yazi2, false); durum.SetBounds(0, Icerik.Height - Tema.S(90), g, Tema.S(42)); durum.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            ileri = new Buton("İleri", Ik.Sag, ButonTuru.Birincil) { Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            geri = new Buton("Geri", Ik.Sol, ButonTuru.Sade) { Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
            ileri.Location = new Point(g - ileri.Width, Icerik.Height - ileri.Height); geri.Location = new Point(0, Icerik.Height - geri.Height);
            ileri.Click += (s, e) => ileriIs?.Invoke(); geri.Click += (s, e) => geriIs?.Invoke();
            Icerik.Controls.AddRange(new Control[] { adimYazi, govde, durum, ileri, geri });
            if (host != null && d != null && d.GirisVar && d.Acik) Yonet();
            else if (host != null) AnahtarAdimi();
            else BilgisayarAdimi();
        }

        void Ui(Action a) { try { if (!IsDisposed) BeginInvoke(a); } catch { } }

        void Adim(string ust, string ileriYazi, Action ileriA, Action geriA)
        {
            foreach (Control c in govde.Controls.Cast<Control>().ToList()) { govde.Controls.Remove(c); c.Dispose(); }
            adimYazi.Text = ust.ToUpper(Tr); durum.Text = ""; durum.ForeColor = Renk.Yazi2;
            ileriIs = ileriA; geriIs = geriA;
            ileri.Visible = ileriA != null; ileri.Enabled = true;
            if (ileriA != null) { ileri.Text = ileriYazi; ileri.BoyutAyarla(); ileri.Width = Math.Max(ileri.Width, Tema.S(110)); ileri.Left = Icerik.Width - ileri.Width; }
            geri.Visible = geriA != null;
        }

        Label Metin(string s, ref int y, float boyut = 9.75f, Color? renk = null, int yuk = 0)
        {
            var l = Yazi.Etiket(s, boyut, false, renk ?? Renk.Yazi2, false);
            using (var gr = CreateGraphics()) yuk = yuk > 0 ? Tema.S(yuk) : (int)Math.Ceiling(gr.MeasureString(s, l.Font, govde.Width).Height) + Tema.S(6);
            l.SetBounds(0, y, govde.Width, yuk); govde.Controls.Add(l); y += yuk + Tema.S(6); return l;
        }

        Giris Kutu(string ipucu, ref int y, string metin = "", bool sifre = false)
        {
            var k = new Giris(sifre) { Ipucu = ipucu, Text = metin, Location = new Point(0, y), Width = govde.Width };
            govde.Controls.Add(k); y += Tema.S(52); return k;
        }

        void Hata(string s) { durum.ForeColor = Renk.HataKoyu; durum.Text = s; ileri.Enabled = true; }
        void Bekle(string s) { durum.ForeColor = Renk.Yazi2; durum.Text = s; ileri.Enabled = false; }

        /// <summary>Komutu rapor bilgisayarına arka planda gönderir; sonucu arayüzde işler.</summary>
        void Gonder(Pc hedef, Mesaj m, int zaman, Action<Mesaj> tamam)
        {
            Task.Run(() =>
            {
                Mesaj c = null; string h = "";
                try { c = Baglanti.Gonder(hedef.Ip, m, zaman); if (!c.Tamam) h = c["aciklama"].Contains("Bilinmeyen") ? hedef.Baslik + " bilgisayarındaki Sem güncellenmeli (1.9.0)." : c["aciklama"]; }
                catch (Exception ex) { h = ex.Message; }
                Ui(() => { if (h != "") Hata(h); else { ileri.Enabled = true; tamam(c); } });
            });
        }

        // ------------------------------------------------------------------ Yönet (kurulu)
        void Yonet()
        {
            Adim("Ayarlar", null, null, null);
            int y = 0;
            void Satir(string baslik, string alt, string ikon, Action a, Color? renk = null)
            {
                var s = new RaporSatiri(baslik, alt, "") { Ikon = ikon, Nokta = renk ?? Color.Empty, Width = govde.Width, Location = new Point(0, y), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
                s.Click += (o, e) => a(); govde.Controls.Add(s); y += Tema.S(58);
            }
            Satir("Telegram hesabı: " + (d.Hesap != "" ? d.Hesap : "giriş yapıldı"), "Yeniden giriş yapmak ya da başka hesaba geçmek için", Ik.Kisi, AnahtarAdimi);
            Satir("Grup: " + d.Grup, "Raporların alındığı Telegram grubunu değiştir", Ik.Kisiler, GrupAdimi);
            Satir("Masaüstü kısayolları", ayarlar.RaporKisayol.Count + " bilgisayarda \"Raporlar\" kısayolu · arşiv ağda salt okunur", Ik.Masaustu, ErisimAdimi);
            Satir("Rapor bilgisayarı: " + host.Baslik, "Arşiv " + d.Klasor + " klasöründe · başka bilgisayara taşı", Ik.Bina, TasimaAdimi);
            Satir("Telegram bağlantısını kaldır", "Arşiv ve klasörler yerinde kalır; yeni raporlar alınmaz", Ik.Kapat, Kaldir, Renk.Hata);
        }

        void Kaldir()
        {
            if (MK.Sor(this, "Bağlantı kaldırılsın mı?", "Sem, Telegram hesabından çıkış yapar ve yeni raporları almaz. Arşivdeki raporlar silinmez.", "Kaldır", true) != true) return;
            Bekle("Kaldırılıyor…");
            Gonder(host, new Mesaj("RAPOR_KAPAT") { ["cikis"] = "1" }, 30000, c => { kaydet?.Invoke("Raporlar: Telegram bağlantısı kaldırıldı", 0); DialogResult = DialogResult.OK; Close(); });
        }

        // ------------------------------------------------------------------ 1. Bilgisayar
        void BilgisayarAdimi()
        {
            Pc secili = null; var satirlar = new List<RaporSatiri>();
            Adim("1 / 5 · Rapor bilgisayarı", "İleri", () =>
            {
                if (secili == null) { Hata("Bir bilgisayar seçin."); return; }
                host = secili; ayarlar.RaporPc = secili.Ad; ayarlar.Yaz();
                AnahtarAdimi();
            }, null);
            int y = 0;
            Metin("Raporları Telegram'dan alıp arşivleyecek bilgisayarı seçin. Gün içinde en uzun açık kalan bilgisayar olsun; arşiv onun diskinde durur, diğerleri ağdan açar.", ref y);
            var acik = pcler.Where(p => p.Acik && p.SonDurum != null).OrderBy(p => p.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(p => p.Baslik).ToList();
            if (acik.Count == 0) { Metin("Açık bilgisayar bulunamadı.", ref y, 10f, Renk.HataKoyu); return; }
            var kutu = new Panel { Location = new Point(0, y), Size = new Size(govde.Width, govde.Height - y), AutoScroll = true, BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            govde.Controls.Add(kutu);
            int yy = 0;
            foreach (var p in acik)
            {
                bool uygun = p.SonDurum.Alan.ContainsKey("rapor");
                var s = new RaporSatiri(p.Baslik + (p.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase) ? " (bu bilgisayar)" : ""),
                    uygun ? p.Ip + " · Sem " + p.SonDurum["surum"] : "Sem " + p.SonDurum["surum"] + ": önce güncellenmeli", "") { Ikon = p.Ikon, Width = kutu.Width - Tema.S(20), Location = new Point(0, yy) };
                s.Click += (o, e) =>
                {
                    if (!uygun) { Hata(p.Baslik + " bilgisayarındaki Sem eski; önce Güncellemeler'den güncelleyin."); return; }
                    secili = p; foreach (var x in satirlar) { x.Secili = x == s; x.Invalidate(); }
                    durum.Text = "";
                };
                if (secili == null && uygun) { secili = p; s.Secili = true; }
                satirlar.Add(s); kutu.Controls.Add(s); yy += Tema.S(56);
            }
        }

        // ------------------------------------------------------------------ 2. Telegram anahtarı
        void AnahtarAdimi()
        {
            Giris id = null, hash = null;
            Adim("2 / 5 · Telegram anahtarı", "İleri", () =>
            {
                int n;
                if (!int.TryParse(id.Text.Trim(), out n)) { Hata("api_id yalnız rakamlardan oluşur."); return; }
                if (hash.Text.Trim().Length != 32) { Hata("api_hash 32 karakterdir; tamamını kopyalayın."); return; }
                TelefonAdimi(id.Text.Trim(), hash.Text.Trim());
            }, host != null && d != null && d.GirisVar ? (Action)Yonet : BilgisayarAdimi);
            int y = 0;
            Metin("Telegram, raporları okuyacak programlar için bir kerelik bir anahtar istiyor. 2 dakika sürer:", ref y, 9.75f, Renk.Yazi);
            Metin("1.  my.telegram.org adresine girin, okulun Telegram numarasını yazın. Kod Telegram uygulamasına gelir.\n" +
                  "2.  \"API development tools\"a tıklayın.\n" +
                  "3.  App title: Sem Ajan, Short name: semajan yazıp \"Create application\"a basın.\n" +
                  "4.  Çıkan App api_id ve App api_hash değerlerini aşağıya yapıştırın.", ref y);
            var ac = new Buton("my.telegram.org'u aç", Ik.Ac, ButonTuru.Ikincil) { Location = new Point(0, y) };
            ac.Click += (s, e) => { try { Process.Start(new ProcessStartInfo("https://my.telegram.org/apps") { UseShellExecute = true }); } catch { } };
            govde.Controls.Add(ac); y += Tema.S(54);
            Metin("App api_id", ref y, 9f, Renk.Yazi2, 18);
            id = Kutu("ör. 1234567", ref y);
            Metin("App api_hash", ref y, 9f, Renk.Yazi2, 18);
            hash = Kutu("32 karakter", ref y);
        }

        // ------------------------------------------------------------------ 3. Giriş
        void TelefonAdimi(string apiId, string apiHash)
        {
            Giris tel = null, kod = null, sifre = null;
            string asama = "telefon";
            int y = 0;
            Adim("3 / 5 · Telegram'a giriş", "Kod gönder", null, AnahtarAdimi);
            Metin("Okulun Telegram hesabının telefon numarasını yazın. Telegram uygulamasına bir giriş kodu gelecek.", ref y);
            tel = Kutu("+90 5xx xxx xx xx", ref y, "+90 ");
            var kodE = Metin("Telegram'a gelen kod", ref y, 9f, Renk.Yazi2, 20); kodE.Visible = false;
            kod = Kutu("5 haneli kod", ref y); kod.Visible = false;
            var sifreE = Metin("İki adımlı doğrulama şifresi (Telegram'da açıksa)", ref y, 9f, Renk.Yazi2, 20); sifreE.Visible = false;
            sifre = Kutu("Şifre", ref y, "", true); sifre.Visible = false;
            Action devam = null;
            devam = () =>
            {
                var m = new Mesaj("RAPOR_GIRIS");
                if (asama == "telefon")
                {
                    var t = new string(tel.Text.Where(c => char.IsDigit(c) || c == '+').ToArray());
                    if (t.Length < 11) { Hata("Telefon numarasını +90 ile başlayarak yazın."); return; }
                    m["adim"] = "telefon"; m["api_id"] = apiId; m["api_hash"] = apiHash; m["deger"] = t;
                    Bekle("Telegram'a bağlanılıyor…");
                }
                else if (asama == "kod") { if (kod.Text.Trim().Length < 4) { Hata("Kodu yazın."); return; } m["adim"] = "kod"; m["deger"] = kod.Text.Trim(); Bekle("Kod doğrulanıyor…"); }
                else { if (sifre.Text == "") { Hata("Şifreyi yazın."); return; } m["adim"] = "sifre"; m["deger"] = sifre.Text; Bekle("Şifre doğrulanıyor…"); }
                Gonder(host, m, 60000, c =>
                {
                    var s = c["sonraki"];
                    if (s == "kod") { asama = "kod"; kodE.Visible = kod.Visible = true; kod.Focus(); ileri.Text = "Doğrula"; durum.Text = "Kod Telegram uygulamasına gönderildi (SMS değil)."; }
                    else if (s == "sifre") { asama = "sifre"; sifreE.Visible = sifre.Visible = true; sifre.Focus(); ileri.Text = "Doğrula"; durum.Text = "Bu hesapta iki adımlı doğrulama açık."; }
                    else { kaydet?.Invoke("Raporlar: Telegram'a giriş yapıldı (" + c["hesap"] + ")", 1); GrupAdimi(); }
                });
            };
            ileriIs = devam; ileri.Visible = true;
            tel.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) devam(); };
            kod.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) devam(); };
            sifre.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) devam(); };
        }

        // ------------------------------------------------------------------ 4. Grup
        void GrupAdimi()
        {
            long secili = 0; string seciliAd = "";
            Anahtar gecmis = null;
            Adim("4 / 5 · Telegram grubu", "İleri", () =>
            {
                if (secili == 0) { Hata("Raporların atıldığı grubu seçin."); return; }
                Bekle("Grup kaydediliyor…");
                Gonder(host, new Mesaj("RAPOR_GRUP") { ["id"] = secili.ToString(), ["ad"] = seciliAd, ["gecmis"] = gecmis.Acik ? "1" : "0" }, 60000, c =>
                {
                    kaydet?.Invoke("Raporlar: grup seçildi (" + seciliAd + ")" + (gecmis.Acik ? ", eski raporlar arşivleniyor" : ""), 1);
                    ErisimAdimi();
                });
            }, d != null && d.GirisVar && d.Acik ? (Action)Yonet : null);
            int y = 0;
            Metin("Raporların atıldığı grubu seçin.", ref y, 9.75f, Renk.Yazi);
            gecmis = new Anahtar("Gruptaki eski raporları da arşivle", "Gruba bugüne kadar atılmış raporlar da klasörlenir. Eskiler için gruba yanıt yazılmaz, kimseye bildirim gitmez.")
            { Width = govde.Width, Location = new Point(0, govde.Height - Tema.S(64)), Acik = d == null || !d.Acik, Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            govde.Controls.Add(gecmis);
            var kutu = new Panel { Location = new Point(0, y), Size = new Size(govde.Width, gecmis.Top - y - Tema.S(8)), AutoScroll = true, BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            govde.Controls.Add(kutu);
            Bekle("Gruplar alınıyor…");
            Gonder(host, new Mesaj("RAPOR_GRUPLAR"), 60000, c =>
            {
                durum.Text = "";
                var satirlar = new List<RaporSatiri>(); int yy = 0;
                foreach (var s0 in Encoding.UTF8.GetString(c.Veri).Split('\n').Where(x => x.Contains("|")))
                {
                    var p = s0.Split(new[] { '|' }, 3); long id; long.TryParse(p[0], out id);
                    var s = new RaporSatiri(p[2], p[1] != "0" ? p[1] + " üye" : "grup", "") { Ikon = Ik.Kisiler, Width = kutu.Width - Tema.S(20), Location = new Point(0, yy) };
                    s.Click += (o, e) => { secili = id; seciliAd = p[2]; foreach (var x in satirlar) { x.Secili = x == s; x.Invalidate(); } };
                    if (d != null && d.Grup == p[2]) { s.Secili = true; secili = id; seciliAd = p[2]; }
                    satirlar.Add(s); kutu.Controls.Add(s); yy += Tema.S(56);
                }
                if (satirlar.Count == 0) Hata("Bu hesap hiçbir grupta değil. Hesabı rapor grubuna ekleyip tekrar deneyin.");
            });
        }

        // ------------------------------------------------------------------ 5. Erişim (masaüstü kısayolları)
        void ErisimAdimi()
        {
            var anahtarlar = new List<(Pc p, Anahtar a)>();
            bool ilkKurulum = ayarlar.RaporKisayol.Count == 0;
            Adim("5 / 5 · Kimler açabilsin", "Bitir", () =>
            {
                ayarlar.RaporKisayol.Clear();
                foreach (var (p, a) in anahtarlar) if (a.Acik) ayarlar.RaporKisayol.Add(p.Ad);
                ayarlar.RaporPc = host.Ad; ayarlar.Yaz();
                var hedef = "\\\\" + host.Ad + "\\" + "Raporlar";
                // Açık olanlara hemen; kapalılara açılınca (panel eşitler)
                foreach (var (p, a) in anahtarlar.Where(x => x.p.Acik))
                    Task.Run(() => { try { Baglanti.Gonder(p.Ip, new Mesaj("RAPOR_KISAYOL") { ["hedef"] = a.Acik ? hedef : "" }, 8000); } catch { } });
                kaydet?.Invoke("Raporlar: " + ayarlar.RaporKisayol.Count + " bilgisayarın masaüstüne \"Raporlar\" kısayolu konuyor", 1);
                DialogResult = DialogResult.OK; Close();
            }, d != null && d.GirisVar && d.Acik ? (Action)Yonet : null);
            int y = 0;
            Metin("Arşiv ağda salt okunur paylaşılır: açılabilir, kopyalanabilir ama silinemez ve değiştirilemez. Seçtiğiniz bilgisayarların masaüstüne \"Raporlar\" kısayolu konur.", ref y);
            var kutu = new Panel { Location = new Point(0, y), Size = new Size(govde.Width, govde.Height - y), AutoScroll = true, BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            govde.Controls.Add(kutu);
            int yy = 0;
            foreach (var p in pcler.OrderBy(p => Gruplar.Sira(p.Grup)).ThenBy(p => p.Baslik))
            {
                bool varsayilan = ilkKurulum ? (p.Ad == host.Ad || p.SonDurum?["yonetici"] == "1") : ayarlar.RaporKisayol.Contains(p.Ad);
                var a = new Anahtar(p.Baslik + (p.Acik ? "" : "  (kapalı, açılınca konur)")) { Width = kutu.Width - Tema.S(24), Location = new Point(0, yy), Acik = varsayilan };
                kutu.Controls.Add(a); anahtarlar.Add((p, a)); yy += Tema.S(38);
            }
        }

        // ------------------------------------------------------------------ Başka bilgisayara taşıma
        void TasimaAdimi()
        {
            Pc secili = null; var satirlar = new List<RaporSatiri>();
            Adim("Rapor bilgisayarını değiştir", "Taşı", () =>
            {
                if (secili == null) { Hata("Yeni bilgisayarı seçin."); return; }
                if (MK.Sor(this, "Arşiv taşınsın mı?", "Raporlar, yedekler ve Telegram oturumu " + host.Baslik + " bilgisayarından " + secili.Baslik + " bilgisayarına taşınır. İlerleme Raporlar sayfasında görünür. Tekrar giriş yapmanız gerekmez.", "Taşı") != true) return;
                Bekle("Taşıma başlatılıyor…");
                var eski = host;
                Gonder(secili, new Mesaj("RAPOR_TASI_BASLA") { ["kaynak"] = eski.Ip }, 30000, c =>
                {
                    ayarlar.RaporPc = secili.Ad; ayarlar.Yaz();
                    kaydet?.Invoke("Raporlar: arşiv " + eski.Baslik + " → " + secili.Baslik + " taşınıyor", 0);
                    DialogResult = DialogResult.OK; Close();
                });
            }, Yonet);
            int y = 0;
            Metin("Arşivin taşınacağı bilgisayarı seçin. Eski bilgisayardaki klasör silinmez, kopya olarak kalır.", ref y);
            var kutu = new Panel { Location = new Point(0, y), Size = new Size(govde.Width, govde.Height - y), AutoScroll = true, BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            govde.Controls.Add(kutu);
            int yy = 0;
            foreach (var p in pcler.Where(p => p.Acik && p.SonDurum != null && p.Ad != host.Ad).OrderBy(p => p.Baslik))
            {
                bool uygun = p.SonDurum.Alan.ContainsKey("rapor");
                var s = new RaporSatiri(p.Baslik, uygun ? p.Ip : "Sem önce güncellenmeli", "") { Ikon = p.Ikon, Width = kutu.Width - Tema.S(20), Location = new Point(0, yy) };
                s.Click += (o, e) => { if (!uygun) return; secili = p; foreach (var x in satirlar) { x.Secili = x == s; x.Invalidate(); } };
                satirlar.Add(s); kutu.Controls.Add(s); yy += Tema.S(56);
            }
        }
    }
}
