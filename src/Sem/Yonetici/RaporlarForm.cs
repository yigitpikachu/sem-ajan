// Rapor arşivi (ÇÖZGER / RAM): veri, bağlantı (panel ya da Raporlar penceresi), ortak görünüm (arama + tablo),
// panel sayfası, "Sem Raporlar" penceresi, kurulum sihirbazı, kontrol / düzeltme penceresi.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.Ortak;
using MK = Sem.Arayuz.MesajKutusu;
using Timer = System.Windows.Forms.Timer;

namespace Sem.Yonetici
{
    // ================================================================== Veri (rapor bilgisayarından gelen durum)
    class RKayit
    {
        public string Id, Durum, Tur, Alt, Ad, Tc, No, Tarih, Bitis, Dosya, Eklendi, Gonderen, Neden, Metin;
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
        public string YedekAd = "", SonYedek = "", YedekHata = "";
        public string Grup = "", Hesap = "", Klasor = "", Makine = "", Paylasim = "", PaylasimDurum = "", Asama = "", Hata = "", SonKontrol = "", GirisAdimi = "", Yetki = "";
        public int Ilerleme, Toplam, Atlanan;
        public List<RKayit> Kayitlar = new List<RKayit>();
        public List<string[]> Olaylar = new List<string[]>(); // zaman | tür | metin
        public string Imza = "";
        public bool Yonetir => Yetki == "tam" || Yetki == "yonet";
    }

    /// <summary>Rapor bilgisayarıyla konuşma yolu: panelde doğrudan, Raporlar penceresinde bu bilgisayarın Sem hizmeti üzerinden.</summary>
    interface IRaporKanal
    {
        Mesaj Gonder(Mesaj m, int zaman);
        string Ad { get; }
    }

    class PanelKanali : IRaporKanal
    {
        public readonly Pc Host;
        public PanelKanali(Pc host) { Host = host; }
        public string Ad => Host.Baslik;
        public Mesaj Gonder(Mesaj m, int zaman) => Baglanti.Gonder(Host.Ip, m, zaman);
    }

    /// <summary>Raporlar penceresi: istek yerel Sem hizmetine (SemAjanPaylas kanalı) gider, hizmet bu bilgisayarın adıyla iletir.</summary>
    class PencereKanali : IRaporKanal
    {
        public string Ad => "rapor bilgisayarı";
        public Mesaj Gonder(Mesaj m, int zaman)
        {
            using (var p = new NamedPipeClientStream(".", Sabitler.PaylasPipe, PipeDirection.InOut))
            {
                try { p.Connect(3000); } catch { throw new Exception("Sem Ajan hizmetine ulaşılamadı. Bilgisayarı yeniden başlatmayı deneyin."); }
                var yaz = new StreamWriter(p, new UTF8Encoding(false)) { AutoFlush = true };
                var oku = new StreamReader(p, new UTF8Encoding(false));
                var id = Guid.NewGuid().ToString("N");
                yaz.WriteLine(Ajan.EkranHatti.Paketle(new[] { "RAPOR", id, Convert.ToBase64String(m.Paketle()), zaman.ToString() }));
                var son = DateTime.Now.AddMilliseconds(zaman + 20000);
                var oku1 = Task.Run(() =>
                {
                    string s;
                    while ((s = oku.ReadLine()) != null)
                    {
                        var a = Ajan.EkranHatti.Coz(s);
                        if (a.Length >= 3 && a[0] == "RAPOR_CEVAP" && a[1] == id) return Mesaj.Coz(Convert.FromBase64String(a[2]));
                    }
                    return null;
                });
                if (!oku1.Wait(TimeSpan.FromMilliseconds(zaman + 20000)) || oku1.Result == null) throw new TimeoutException("Rapor bilgisayarı cevap vermedi.");
                return oku1.Result;
            }
        }
    }

    static class RaporIstemci
    {
        static readonly CultureInfo Tr = new CultureInfo("tr-TR");

        /// <summary>Rapor arşivini çalıştıran bilgisayar (DURUM'da rapor=1;...).</summary>
        /// <param name="secili">Panelde seçili rapor bilgisayarı: varsa yalnız o (eski bir kopya açık olsa bile ona bağlanılmaz).</param>
        public static Pc Bul(IEnumerable<Pc> pcler, string secili = "")
        {
            var l = pcler.Where(p => p.Acik && p.SonDurum != null && p.SonDurum["rapor"].StartsWith("1;")).ToList();
            if (!string.IsNullOrEmpty(secili)) return l.FirstOrDefault(p => p.Ad == secili);
            return l.OrderBy(p => p.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase) ? 0 : 1).FirstOrDefault();
        }

        /// <summary>Açık ve Sem'i güncel yedek bilgisayarı (rapor bilgisayarı kapalıyken yedekten kurmak için).</summary>
        public static Pc YedekPc(IEnumerable<Pc> pcler, YonetimAyar a) =>
            a.RaporYedek == "" ? null : pcler.FirstOrDefault(p => p.Ad == a.RaporYedek && p.Acik && p.SonDurum != null && p.SonDurum.Alan.ContainsKey("rapor"));

        public static RDurum Durum(IRaporKanal k)
        {
            var c = k.Gonder(new Mesaj("RAPOR_DURUM"), 15000);
            if (!c.Tamam) throw new Exception(c["aciklama"].Contains("Bilinmeyen") ? k.Ad + " bilgisayarındaki Sem güncellenmeli." : c["aciklama"]);
            var metin = Encoding.UTF8.GetString(c.Veri);
            var j = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(metin);
            string S(Dictionary<string, object> d, string a) => d.TryGetValue(a, out var v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : "";
            bool B(Dictionary<string, object> d, string a) => d.TryGetValue(a, out var v) && v is bool b && b;
            int I(Dictionary<string, object> d, string a) { int n; return int.TryParse(S(d, a), out n) ? n : 0; }
            var r = new RDurum
            {
                Acik = B(j, "acik"), Bagli = B(j, "bagli"), GirisVar = B(j, "girisVar"), GecmisBitti = B(j, "gecmisBitti"),
                Grup = S(j, "grup"), Hesap = S(j, "hesap"), Klasor = S(j, "klasor"), Makine = S(j, "makine"), Paylasim = S(j, "paylasim"), PaylasimDurum = S(j, "paylasimDurum"),
                YedekAd = S(j, "yedekAd"), SonYedek = S(j, "sonYedek"), YedekHata = S(j, "yedekHata"),
                Asama = S(j, "asama"), Hata = S(j, "hata"), SonKontrol = S(j, "sonKontrol"), GirisAdimi = S(j, "girisAdimi"), Yetki = S(j, "yetki"),
                Ilerleme = I(j, "ilerleme"), Toplam = I(j, "toplam"), Atlanan = I(j, "atlanan"),
            };
            if (j.TryGetValue("kayitlar", out var kl) && kl is System.Collections.IEnumerable e)
                foreach (var o in e.OfType<Dictionary<string, object>>())
                    r.Kayitlar.Add(new RKayit
                    {
                        Id = S(o, "id"), Durum = S(o, "durum"), Tur = S(o, "tur"), Alt = S(o, "alt"), Ad = S(o, "ad"), Tc = S(o, "tc"), No = S(o, "no"),
                        Tarih = S(o, "tarih"), Bitis = S(o, "bitis"), Surekli = B(o, "surekli"), Dosya = S(o, "dosya"), Eklendi = S(o, "eklendi"),
                        Gonderen = S(o, "gonderen"), Neden = S(o, "neden"), Metin = S(o, "metin"),
                    });
            if (j.TryGetValue("olaylar", out var ol) && ol is System.Collections.IEnumerable oe)
                foreach (var s in oe.OfType<string>()) { var p = s.Split(new[] { '|' }, 3); if (p.Length == 3) r.Olaylar.Add(p); }
            // Liste yalnız değişince yeniden çizilsin (kaydırma ve seçim kaybolmasın)
            r.Imza = string.Join(";", r.Kayitlar.Select(x => x.Id + x.Durum + x.Ad + x.Tur + x.Bitis + x.Tarih + x.No + x.Tc)) + "#" + r.Olaylar.Count + (r.Olaylar.LastOrDefault()?[2] ?? "");
            return r;
        }

        public static (string ad, byte[] veri) Dosya(IRaporKanal k, RKayit r)
        {
            var c = k.Gonder(new Mesaj("RAPOR_DOSYA") { ["id"] = r.Id }, 60000);
            if (!c.Tamam) throw new Exception(c["aciklama"]);
            var ad = new string(c["ad"].Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? ' ' : ch).ToArray());
            return (ad, c.Veri);
        }

        /// <summary>Raporu geçici klasöre alıp varsayılan PDF programıyla açar. Bir günden eski geçici dosyalar silinir.</summary>
        public static void Ac(IRaporKanal k, RKayit r)
        {
            var (ad, veri) = Dosya(k, r);
            var klasor = Path.Combine(Path.GetTempPath(), "Sem Raporlar");
            Directory.CreateDirectory(klasor);
            foreach (var f in Directory.GetFiles(klasor)) try { if ((DateTime.Now - File.GetCreationTime(f)).TotalHours > 24) File.Delete(f); } catch { }
            var yol = Path.Combine(klasor, ad);
            File.WriteAllBytes(yol, veri);
            Process.Start(new ProcessStartInfo(yol) { UseShellExecute = true });
        }

        /// <summary>Raporu merkezin yazıcısına (Canon) gönderir; hata yoksa null.</summary>
        public static string Yazdir(IRaporKanal k, RKayit r)
        {
            var (ad, veri) = Dosya(k, r);
            var klasor = Path.Combine(Path.GetTempPath(), "Sem Raporlar");
            Directory.CreateDirectory(klasor);
            var yol = Path.Combine(klasor, ad);
            File.WriteAllBytes(yol, veri);
            return Ajan.Yazdirici.Yazdir(yol);
        }

        /// <summary>Raporu kullanıcının masaüstüne kaydeder; dosya adını döndürür.</summary>
        public static string MasaustuneKaydet(IRaporKanal k, RKayit r)
        {
            var (ad, veri) = Dosya(k, r);
            var masa = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var yol = Path.Combine(masa, ad);
            for (int i = 2; File.Exists(yol); i++) yol = Path.Combine(masa, Path.GetFileNameWithoutExtension(ad) + " (" + i + ")" + Path.GetExtension(ad));
            File.WriteAllBytes(yol, veri);
            return Path.GetFileName(yol);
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


    // ================================================================== Tablo
    /// <summary>Sütun yerleri (başlık ve satırlar aynı hesabı kullanır).</summary>
    static class RaporSutun
    {
        public static readonly string[] Ad = { "Ad soyad", "Tür", "Rapor tarihi", "Bitiş", "Rapor no", "TC kimlik no" };
        static readonly float[] Oran = { 0.26f, 0.20f, 0.12f, 0.14f, 0.13f, 0.15f };
        public static RectangleF[] Bul(int genislik)
        {
            float x = Tema.S(16), w = genislik - Tema.S(32);
            var r = new RectangleF[Oran.Length];
            for (int i = 0; i < Oran.Length; i++) { r[i] = new RectangleF(x, 0, w * Oran[i] - Tema.S(8), 0); x += w * Oran[i]; }
            return r;
        }
    }

    class TabloBaslik : Control
    {
        public TabloBaslik()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Renk.Zemin; Height = Tema.S(30);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            var s = RaporSutun.Bul(Width - Tema.S(20));
            for (int i = 0; i < s.Length; i++)
                Tema.YaziCiz(g, RaporSutun.Ad[i].ToUpper(new CultureInfo("tr-TR")), Tema.YaziKalin(8f), Renk.Yazi3, new RectangleF(s[i].X, 0, s[i].Width, Height));
            using (var p = new Pen(Renk.Cizgi)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
        }
    }

    /// <summary>Raporlar: bir satır bir rapor. En yeni üstte. Çift tık açar, sağ tık menü.</summary>
    class RaporTablosu : ListBox
    {
        int uzerinde = -1, uzerindeSutun = -1;
        public string BosBaslik = "Rapor yok", BosAlt = "";
        /// <summary>TC ya da rapor no hücresine tıklanınca: (kayıt, "tc" / "no"). Tek tıkla kopyalanır.</summary>
        public event Action<RKayit, string> Kopya;
        /// <summary>Öğrencinin adına tıklanınca: bütün raporları (öğrenci geçmişi).</summary>
        public event Action<RKayit> Ogrenci;
        public bool AdTiklanir = true; // öğrenci görünümünde ad tıklanmaz
        string kopyalandi = ""; // "id|alan": hücrede kısa süre "Kopyalandı" yazar
        readonly Timer kopyaZaman = new Timer { Interval = 1400 };

        /// <summary>Fare bu satırın kopyalanabilir hücresinde mi: 4 = rapor no (RAM), 5 = TC; değilse -1.</summary>
        int KopyaSutunu(int i, Point p)
        {
            if (i < 0 || i >= Items.Count) return -1;
            var k = (RKayit)Items[i]; var s = RaporSutun.Bul(Width);
            // Ad (üst satır, yazının üstü): öğrenci geçmişi
            if (AdTiklanir && k.Durum != "kontrol" && k.Ad != "" && p.X >= s[0].X && p.Y - GetItemRectangle(i).Y < Tema.S(26))
                using (var g = CreateGraphics()) if (p.X <= s[0].X + Tema.Olc(g, k.Ad, Tema.YaziKalin(10f)) + Tema.S(4)) return 0;
            for (int c = 4; c <= 5; c++)
                if (p.X >= s[c].X - Tema.S(6) && p.X <= s[c].Right)
                    return (c == 4 ? k.Tur == "RAM" && k.No != "" : k.Tc != "" && !k.Tc.StartsWith("AD:")) ? c : -1;
            return -1;
        }
        public RaporTablosu()
        {
            DrawMode = DrawMode.OwnerDrawFixed; ItemHeight = Tema.S(46); BorderStyle = BorderStyle.None;
            BackColor = Renk.Zemin; IntegralHeight = false;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            kopyaZaman.Tick += (s, e) => { kopyaZaman.Stop(); kopyalandi = ""; Invalidate(); };
        }
        protected override void Dispose(bool d) { if (d) kopyaZaman.Dispose(); base.Dispose(d); }
        public RKayit Secili => SelectedIndex >= 0 ? (RKayit)Items[SelectedIndex] : null;

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = IndexFromPoint(e.Location);
            int c = KopyaSutunu(i, e.Location);
            if (i != uzerinde || c != uzerindeSutun) { uzerinde = i; uzerindeSutun = c; Invalidate(); }
            Cursor = i >= 0 ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { uzerinde = -1; uzerindeSutun = -1; Invalidate(); base.OnMouseLeave(e); }
        /// <summary>Kopyalanabilir hücreye çift tıklanınca rapor açılmasın.</summary>
        public bool SonTikKopya;
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { int i = IndexFromPoint(e.Location); if (i >= 0) SelectedIndex = i; }
            SonTikKopya = false;
            if (e.Button == MouseButtons.Left)
            {
                int i = IndexFromPoint(e.Location), c = KopyaSutunu(i, e.Location);
                if (c == 0) { SonTikKopya = true; Ogrenci?.Invoke((RKayit)Items[i]); }
                if (c > 0)
                {
                    var k = (RKayit)Items[i]; var alan = c == 4 ? "no" : "tc";
                    SonTikKopya = true; kopyalandi = k.Id + "|" + alan; kopyaZaman.Stop(); kopyaZaman.Start(); Invalidate();
                    Kopya?.Invoke(k, alan);
                }
            }
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Items.Count == 0) Tema.BosCiz(e.Graphics, ClientRectangle, Ik.Belge, BosBaslik, BosAlt);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            var k = (RKayit)Items[e.Index];
            var g = e.Graphics; Tema.Kaliteli(g);
            var b = e.Bounds;
            using (var z = new SolidBrush(Renk.Zemin)) g.FillRectangle(z, b);
            bool sec = (e.State & DrawItemState.Selected) != 0;
            if (sec || e.Index == uzerinde)
                using (var p = Tema.Yuvarlak(new RectangleF(b.X + 2, b.Y + 2, b.Width - 4, b.Height - 4), Tema.S(10)))
                using (var br = new SolidBrush(sec ? Renk.Acik(Renk.Mavi, 26) : Renk.Hover)) g.FillPath(br, p);
            var s = RaporSutun.Bul(b.Width);
            RectangleF H(int i) => new RectangleF(s[i].X, b.Y, s[i].Width, b.Height);
            bool eski = k.Durum == "eski", kontrol = k.Durum == "kontrol";
            var ana = eski ? Renk.Yazi3 : Renk.Yazi;

            bool adUstunde = e.Index == uzerinde && uzerindeSutun == 0;
            var adAlan = new RectangleF(s[0].X, b.Y + Tema.S(5), s[0].Width, Tema.S(20));
            Tema.YaziCiz(g, k.Ad != "" ? k.Ad : "Okunamayan dosya", Tema.YaziKalin(10f), adUstunde ? Renk.MaviKoyu : ana, adAlan);
            if (adUstunde)
            {
                float aw = Tema.Olc(g, k.Ad, Tema.YaziKalin(10f));
                using (var pen = new Pen(Renk.MaviKoyu)) g.DrawLine(pen, adAlan.X, adAlan.Bottom - Tema.S(1), adAlan.X + Math.Min(aw, adAlan.Width), adAlan.Bottom - Tema.S(1));
            }
            var alt = kontrol ? "Kontrol bekliyor · " + k.Neden : eski ? "Eski rapor (daha yenisi var)" : "Eklendi " + RaporIstemci.KisaZaman(k.Eklendi);
            Tema.YaziCiz(g, alt, Tema.Yazi(8.5f), kontrol ? Renk.Turuncu : Renk.Yazi3, new RectangleF(s[0].X, b.Y + Tema.S(24), s[0].Width, Tema.S(17)));

            // Tür: küçük renkli hap
            var tur = k.Tur != "" ? k.Tur : "?";
            var renk = kontrol ? Renk.Turuncu : eski ? Renk.Yazi3 : k.Tur == "RAM" ? Renk.MaviKoyu : Renk.YesilKoyu;
            var f = Tema.YaziKalin(8.5f);
            float tw = Tema.Olc(g, tur, f) + Tema.S(16);
            var hap = new RectangleF(s[1].X, b.Y + (b.Height - Tema.S(22)) / 2f, tw, Tema.S(22));
            using (var p = Tema.Yuvarlak(hap, Tema.S(11))) using (var br = new SolidBrush(Renk.Acik(renk, 30))) g.FillPath(br, p);
            Tema.YaziCiz(g, tur, f, renk, hap, StringAlignment.Center);
            if (k.Alt != "") Tema.YaziCiz(g, k.Alt, Tema.Yazi(8f), Renk.Yazi3, new RectangleF(hap.Right + Tema.S(6), b.Y, s[1].Right - hap.Right - Tema.S(6), b.Height));

            Tema.YaziCiz(g, k.Tarih != "" ? RaporIstemci.Tarih(k.Tarih) : "—", Tema.Yazi(9.5f), ana, H(2));

            // Bitiş: dolmuşsa kırmızı, 30 gün içindeyse turuncu
            int gun = k.GunKaldi;
            string bit = k.Surekli ? "Süresiz" : k.Bitis != "" ? RaporIstemci.Tarih(k.Bitis) : "—";
            var bitRenk = eski || k.Surekli ? Renk.Yazi3 : gun < 0 ? Renk.HataKoyu : gun <= 30 ? Renk.Turuncu : ana;
            bool vurgu = !eski && !k.Surekli && gun <= 30;
            if (vurgu)
            {
                Tema.YaziCiz(g, bit, Tema.YaziKalin(9.5f), bitRenk, new RectangleF(s[3].X, b.Y + Tema.S(5), s[3].Width, Tema.S(20)));
                Tema.YaziCiz(g, gun < 0 ? -gun + " gün önce doldu" : gun == 0 ? "bugün doluyor" : gun + " gün kaldı", Tema.Yazi(8.5f), bitRenk, new RectangleF(s[3].X, b.Y + Tema.S(24), s[3].Width, Tema.S(17)));
            }
            else Tema.YaziCiz(g, bit, Tema.Yazi(9.5f), bitRenk, H(3));

            // Rapor no yalnız RAM'de önemli (ÇÖZGER'de gösterilmez)
            KopyaHucresi(g, k, "no", k.Tur == "RAM" && k.No != "" ? k.No : "", H(4), e.Index, ana);
            KopyaHucresi(g, k, "tc", k.Tc != "" && !k.Tc.StartsWith("AD:") ? k.Tc : "", H(5), e.Index, ana);
        }

        /// <summary>TC / rapor no hücresi: üzerine gelince mavi ve kopya simgesi; tıklanınca kısa süre "Kopyalandı".</summary>
        void KopyaHucresi(Graphics g, RKayit k, string alan, string deger, RectangleF h, int satir, Color ana)
        {
            if (deger == "") { Tema.YaziCiz(g, "—", Tema.Yazi(9.5f), Renk.Yazi3, h); return; }
            if (kopyalandi == k.Id + "|" + alan)
            {
                Tema.IkonCiz(g, Ik.Tik, 10f, Renk.YesilKoyu, new RectangleF(h.X, h.Y, Tema.S(16), h.Height));
                Tema.YaziCiz(g, "Kopyalandı", Tema.YaziKalin(9f), Renk.YesilKoyu, new RectangleF(h.X + Tema.S(20), h.Y, h.Width - Tema.S(20), h.Height));
                return;
            }
            bool ust = satir == uzerinde && uzerindeSutun == (alan == "no" ? 4 : 5);
            Tema.YaziCiz(g, deger, Tema.Yazi(9.5f), ust ? Renk.MaviKoyu : ana, h);
            if (satir == uzerinde)
            {
                float w = Tema.Olc(g, deger, Tema.Yazi(9.5f));
                if (w + Tema.S(22) < h.Width + Tema.S(8))
                    Tema.IkonCiz(g, Ik.Kopyala, 9f, ust ? Renk.MaviKoyu : Renk.Yazi3, new RectangleF(h.X + w + Tema.S(6), h.Y, Tema.S(16), h.Height));
            }
        }
    }

    /// <summary>Küçük seçim hapı (Tümü / ÇÖZGER / RAM / ...).</summary>
    class Hap : Control
    {
        public bool Secili; bool uzerinde;
        public Hap(string metin)
        {
            Text = metin;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Cursor = Cursors.Hand; Height = Tema.S(30); Boyutla();
        }
        public void Boyutla() { using (var g = CreateGraphics()) Width = (int)Tema.Olc(g, Text, Tema.YaziKalin(9f)) + Tema.S(26); }
        protected override void OnMouseEnter(EventArgs e) { uzerinde = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { uzerinde = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var p = Tema.Yuvarlak(r, r.Height / 2))
            {
                using (var b = new SolidBrush(Secili ? Renk.Yazi : uzerinde ? Renk.Hover : Renk.Yuzey)) g.FillPath(b, p);
                if (!Secili) using (var pen = new Pen(Renk.Cizgi)) g.DrawPath(pen, p);
            }
            Tema.YaziCiz(g, Text, Tema.YaziKalin(9f), Secili ? Color.White : Renk.Yazi2, new RectangleF(0, 0, Width, Height), StringAlignment.Center);
        }
    }

    // ================================================================== Ortak görünüm (panel sayfası ve Raporlar penceresi)
    class RaporGorunumu : Panel
    {
        readonly Func<IRaporKanal> kanalBul;
        readonly bool panelde;
        readonly Action ayarlar;
        readonly Action<string, int> kaydet;
        IRaporKanal kanal; RDurum d; string sonImza = "", sonHata = "";
        readonly KartPanel kart;
        readonly Label baslik, alt, ozet, bilgi;
        readonly InceCubuk cubuk;
        readonly Buton klasorBtn, ayarBtn;
        readonly Giris ara;
        readonly List<Hap> haplar = new List<Hap>();
        readonly Panel ogrBar; readonly Label ogrAd, ogrAlt; string ogrenciTc = ""; // öğrenci geçmişi görünümü
        readonly Hap hapKontrol; bool kontrolGorunur; // görünürlük kendi bayrağıyla (Visible, pencere gizliyken false döner)
        readonly TabloBaslik tbas;
        readonly RaporTablosu tablo;
        readonly System.Windows.Forms.Timer zaman = new System.Windows.Forms.Timer { Interval = 15000 }, bilgiZaman = new System.Windows.Forms.Timer { Interval = 4000 };
        string filtre = "tumu";
        bool aliniyor, klasorVar;
        static readonly CultureInfo Tr = new CultureInfo("tr-TR");

        /// <summary>Kurulmamış/kapalı durumda gösterilecek açıklama (panelde rapor bilgisayarının adı).</summary>
        public Func<(string baslik, string alt, bool kur)> KanalYokMetni;
        public Func<string> KurYazisi = () => "Kur";

        public RaporGorunumu(Func<IRaporKanal> kanalBul, bool panelde, Action ayarlar, Action<string, int> kaydet)
        {
            this.kanalBul = kanalBul; this.panelde = panelde; this.ayarlar = ayarlar; this.kaydet = kaydet;
            BackColor = Renk.Zemin;
            kart = new KartPanel { Dolgu = Renk.Yuzey };
            baslik = Yazi.Etiket("Raporlar", 11.5f, true, Renk.Yazi, false); baslik.AutoEllipsis = true;
            alt = Yazi.Etiket("Bağlanıyor…", 9.25f, false, Renk.Yazi2, false); alt.AutoEllipsis = true;
            cubuk = new InceCubuk { Visible = false };
            klasorBtn = new Buton("Klasörü aç", Ik.KlasorAc, ButonTuru.Ikincil);
            ayarBtn = new Buton("", Ik.Ayar, ButonTuru.Sade) { Size = Tema.S(36, 36) };
            new ToolTip().SetToolTip(ayarBtn, "Rapor arşivi ayarları");
            kart.Controls.AddRange(new Control[] { klasorBtn, ayarBtn, baslik, alt, cubuk });
            klasorBtn.Click += (s, e) => KlasoruAc();
            ayarBtn.Click += (s, e) => ayarlar?.Invoke();
            if (!panelde) ayarBtn.Visible = false;

            ara = new Giris { Ipucu = "Ara: ad, TC ya da rapor no" };
            ara.TextChanged += (s, e) => { if (ogrenciTc != "") { ogrenciTc = ""; tablo.AdTiklanir = true; Diz(); } Listele(); };
            ara.Kutu.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Down && tablo.Items.Count > 0) { tablo.Focus(); if (tablo.SelectedIndex < 0) tablo.SelectedIndex = 0; e.Handled = true; }
                if (e.KeyCode == Keys.Enter && tablo.Items.Count > 0) { e.SuppressKeyPress = true; Ac((RKayit)tablo.Items[Math.Max(0, tablo.SelectedIndex)]); }
            };
            foreach (var (kod, ad) in new[] { ("tumu", "Tümü"), ("cozger", "ÇÖZGER"), ("ram", "RAM"), ("sure", "Süresi yaklaşan"), ("eski", "Eskiler") })
            {
                var h = new Hap(ad) { Tag = kod, Secili = kod == filtre };
                h.Click += (s, e) => { filtre = (string)((Hap)s).Tag; foreach (var x in haplar) { x.Secili = x == s; x.Invalidate(); } Listele(); };
                haplar.Add(h);
            }
            hapKontrol = new Hap("Kontrol bekleyen") { Tag = "kontrol" };
            hapKontrol.Click += (s, e) => { filtre = "kontrol"; foreach (var x in haplar) { x.Secili = x == hapKontrol; x.Invalidate(); } Listele(); };
            haplar.Add(hapKontrol);
            // Öğrenci geçmişi: haplar yerine "← Tüm raporlar · Ad · TC · kaç rapor"
            ogrBar = new Panel { BackColor = Renk.Zemin, Height = Tema.S(36) };
            var geriBtn = new Buton("Tüm raporlar", Ik.Sol, ButonTuru.Ikincil) { Location = new Point(0, 0) };
            geriBtn.Click += (s, e) => OgrenciKapat();
            ogrAd = Yazi.Etiket("", 11f, true, Renk.Yazi, false); ogrAd.AutoEllipsis = true;
            ogrAlt = Yazi.Etiket("", 9f, false, Renk.Yazi3, false); ogrAlt.AutoEllipsis = true;
            ogrBar.Controls.AddRange(new Control[] { geriBtn, ogrAd, ogrAlt });
            ogrBar.Resize += (s, e) =>
            {
                ogrAd.SetBounds(geriBtn.Right + Tema.S(16), 0, Tema.S(260), ogrBar.Height);
                ogrAd.Width = Math.Min(Tema.S(300), TextRenderer.MeasureText(ogrAd.Text, ogrAd.Font).Width + Tema.S(6));
                ogrAlt.SetBounds(ogrAd.Right + Tema.S(8), 0, Math.Max(0, ogrBar.Width - ogrAd.Right - Tema.S(8)), ogrBar.Height);
                ogrAd.TextAlign = ogrAlt.TextAlign = ContentAlignment.MiddleLeft;
            };
            ozet = Yazi.Etiket("", 9f, false, Renk.Yazi3, false); ozet.TextAlign = ContentAlignment.MiddleRight; ozet.AutoEllipsis = true;
            tbas = new TabloBaslik();
            tablo = new RaporTablosu();
            tablo.DoubleClick += (s, e) => { var k = tablo.Secili; if (k != null && !tablo.SonTikKopya) Ac(k); };
            tablo.Ogrenci += k => OgrenciAc(k);
            tablo.Kopya += (k, alan) => { if (alan == "tc") Kopyala(k.Tc, "TC kopyalandı: " + k.Tc + " (" + k.Ad + ")"); else Kopyala(k.No, "Rapor no kopyalandı: " + k.No + " (" + k.Ad + ")"); };
            tablo.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter && tablo.Secili != null) Ac(tablo.Secili); if (e.KeyCode == Keys.Escape && ogrenciTc != "") OgrenciKapat(); };
            tablo.MouseUp += (s, e) => { if (e.Button == MouseButtons.Right && tablo.Secili != null) Menu(tablo.Secili); };
            bilgi = Yazi.Etiket("", 9f, false, Renk.Yazi3, false); bilgi.AutoEllipsis = true;
            bilgiZaman.Tick += (s, e) => { bilgiZaman.Stop(); bilgi.ForeColor = Renk.Yazi3; bilgi.Text = AltBilgi(); };

            Controls.Add(kart); Controls.Add(ara); foreach (var h in haplar) Controls.Add(h); Controls.Add(ogrBar); Controls.Add(ozet); Controls.Add(tbas);
            Controls.Add(InceKaydirma.Sar(tablo)); Controls.Add(bilgi);
            Resize += (s, e) => Diz();
            zaman.Tick += (s, e) => Al();
            HandleCreated += (s, e) => { Diz(); Al(); zaman.Start(); };
        }

        protected override void Dispose(bool disposing) { if (disposing) { zaman.Dispose(); bilgiZaman.Dispose(); } base.Dispose(disposing); }

        void Diz()
        {
            int w = Width, y = 0;
            kart.SetBounds(0, y, w, Tema.S(92)); y += Tema.S(108);
            ayarBtn.Location = new Point(kart.Width - ayarBtn.Width - Tema.S(14), Tema.S(14));
            int sagUc = panelde ? ayarBtn.Left : kart.Width - Tema.S(8);
            klasorBtn.Location = klasorVar ? new Point(sagUc - klasorBtn.Width - Tema.S(6), Tema.S(14)) : new Point(-Tema.S(400), 0);
            int sag = (klasorVar ? klasorBtn.Left : sagUc) - Tema.S(12);
            baslik.SetBounds(Tema.S(20), Tema.S(16), sag - Tema.S(20), Tema.S(26));
            alt.SetBounds(Tema.S(20), Tema.S(44), sag - Tema.S(20), Tema.S(22));
            cubuk.SetBounds(Tema.S(20), Tema.S(74), kart.Width - Tema.S(40), Tema.S(4));

            ara.SetBounds(0, y, Math.Min(Tema.S(420), w / 2), Tema.S(42));
            ozet.SetBounds(ara.Right + Tema.S(12), y, w - ara.Right - Tema.S(12), Tema.S(42)); y += Tema.S(54);
            int x = 0;
            bool ogr = ogrenciTc != "";
            foreach (var h in haplar)
            {
                if (ogr || (h == hapKontrol && !kontrolGorunur)) { h.Location = new Point(-Tema.S(2000), y); continue; }
                h.Location = new Point(x, y); x += h.Width + Tema.S(6);
            }
            if (ogr) ogrBar.SetBounds(0, y - Tema.S(3), w, Tema.S(36)); else ogrBar.SetBounds(-Tema.S(3000), y, w, Tema.S(36));
            y += Tema.S(42);
            tbas.SetBounds(0, y, w, Tema.S(30)); y += Tema.S(32);
            var kutu = tablo.Parent;
            kutu.SetBounds(0, y, w, Math.Max(Tema.S(60), Height - y - Tema.S(30)));
            bilgi.SetBounds(Tema.S(4), Height - Tema.S(26), w - Tema.S(8), Tema.S(24));
        }

        void Ui(Action a) { try { if (!IsDisposed && IsHandleCreated) BeginInvoke(a); } catch { } }

        public void Al()
        {
            if (aliniyor) return; aliniyor = true;
            kanal = kanalBul();
            var k = kanal;
            Task.Run(() =>
            {
                RDurum yeni = null; string hata = "";
                try { if (k != null) yeni = RaporIstemci.Durum(k); }
                catch (Exception ex) { hata = ex.Message; }
                Ui(() =>
                {
                    aliniyor = false;
                    d = yeni; sonHata = hata;
                    UstCiz();
                    zaman.Interval = d != null && d.Asama != "" ? 2000 : 15000;
                    var imza = d?.Imza ?? "yok" + hata;
                    if (imza != sonImza) { sonImza = imza; Listele(); }
                });
            });
        }

        public void Yenile() { sonImza = ""; Al(); }

        void UstCiz()
        {
            cubuk.Visible = false; baslik.ForeColor = Renk.Yazi;
            klasorVar = panelde && d != null;
            if (kanal == null)
            {
                var (b, a, kur) = KanalYokMetni?.Invoke() ?? ("Rapor bilgisayarına ulaşılamadı", "", false);
                baslik.Text = b; alt.Text = a;
                if (kur) { ayarBtn.Text = KurYazisi(); ayarBtn.Ikon = ayarBtn.Text == "Kur" ? Ik.Ekle : Ik.Yenile; ayarBtn.Tur = ButonTuru.Birincil; ayarBtn.BoyutAyarla(); }
                Diz(); return;
            }
            ayarBtn.Text = ""; ayarBtn.Ikon = Ik.Ayar; ayarBtn.Tur = ButonTuru.Sade; ayarBtn.Size = Tema.S(36, 36);
            if (d == null) { baslik.Text = "Rapor bilgisayarına ulaşılamadı"; alt.Text = sonHata; Diz(); return; }
            int arsiv = d.Kayitlar.Count(k => k.Durum == "guncel" || k.Durum == "eski");
            if (d.Asama != "")
            {
                baslik.Text = d.Asama + (d.Toplam > 0 ? "  " + d.Ilerleme + " / " + d.Toplam : d.Ilerleme > 0 ? "  (" + d.Ilerleme + " mesaj)" : "") + "…";
                baslik.ForeColor = Renk.MaviKoyu;
                alt.Text = (d.Grup != "" ? d.Grup + " · " : "") + arsiv + " rapor arşivde" + (d.Atlanan > 0 ? " · rapor olmayan " + d.Atlanan + " dosya atlandı" : "");
                cubuk.Oran = d.Toplam > 0 ? (float)d.Ilerleme / d.Toplam : -1; cubuk.Visible = true; cubuk.Invalidate();
            }
            else if (d.Hata != "") { baslik.Text = "⚠  Bağlantı sorunu"; baslik.ForeColor = Renk.HataKoyu; alt.Text = d.Hata; }
            else if (!d.Acik) { baslik.Text = "Rapor arşivi kapalı"; alt.Text = panelde ? "Ayarlardan Telegram'a giriş yapıp grup seçin." : "Yönetim panelinden açılabilir."; }
            else if (d.Bagli)
            {
                baslik.Text = "●  Telegram'a bağlı · " + d.Grup; baslik.ForeColor = Renk.YesilKoyu;
                alt.Text = (d.SonKontrol != "" ? "Son kontrol " + RaporIstemci.KisaZaman(d.SonKontrol) + " · " : "") + arsiv + " rapor arşivde" +
                           (panelde ? " · " + (d.YedekAd == "" ? "yedek bilgisayarı seçilmedi" : d.YedekHata != "" ? "⚠ yedek: " + d.YedekHata : "yedek " + d.YedekAd + (d.SonYedek != "" ? " (" + RaporIstemci.KisaZaman(d.SonYedek) + ")" : "")) : "");
            }
            else { baslik.Text = "Telegram'a bağlanıyor…"; alt.Text = d.Grup; }
            Diz();
        }

        // ------------------------------------------------------------------ Liste
        void Listele()
        {
            var secili = tablo.Secili?.Id;
            tablo.BeginUpdate();
            tablo.Items.Clear();
            if (d == null)
            {
                tablo.BosBaslik = kanal == null && panelde ? "ÇÖZGER ve RAM raporları tek yerde" : "Raporlar alınamadı";
                tablo.BosAlt = kanal == null && panelde ? "Gruba atılan raporlar türüne göre ayrılır, aranır, süresi dolmadan hatırlatılır." : sonHata;
                tablo.EndUpdate(); ozet.Text = ""; bilgi.Text = ""; tablo.Invalidate(); return;
            }
            int kontrolSay = d.Kayitlar.Count(k => k.Durum == "kontrol");
            bool kontrolGoster = d.Yonetir && kontrolSay > 0;
            if (kontrolGorunur != kontrolGoster || (kontrolGoster && hapKontrol.Text != "Kontrol bekleyen · " + kontrolSay))
            {
                hapKontrol.Text = "Kontrol bekleyen · " + kontrolSay; hapKontrol.Boyutla(); kontrolGorunur = kontrolGoster;
                if (!kontrolGoster && filtre == "kontrol") { filtre = "tumu"; foreach (var x in haplar) x.Secili = (string)x.Tag == "tumu"; }
                Diz();
            }

            var q = RaporIstemci.Katla(ara.Text.Trim());
            IEnumerable<RKayit> l = d.Kayitlar;
            if (ogrenciTc != "")
            {
                // Öğrenci geçmişi: o öğrencinin bütün raporları, en yeni rapor tarihi üstte (arama ve haplar devre dışı)
                var ol = d.Kayitlar.Where(k => k.Durum != "kontrol" && OgrenciAnahtari(k) == ogrenciTc).OrderByDescending(k => k.Tarih).ThenByDescending(k => k.Eklendi).ToList();
                foreach (var k in ol) tablo.Items.Add(k);
                tablo.BosBaslik = "Rapor yok"; tablo.BosAlt = "";
                if (secili != null) for (int i = 0; i < tablo.Items.Count; i++) if (((RKayit)tablo.Items[i]).Id == secili) { tablo.SelectedIndex = i; break; }
                tablo.EndUpdate(); tablo.Invalidate();
                var ilk = ol.FirstOrDefault();
                ogrAd.Text = ilk?.Ad ?? "";
                ogrAlt.Text = (ilk != null && ilk.Tc != "" && !ilk.Tc.StartsWith("AD:") ? "TC " + ilk.Tc + " · " : "") + string.Join(", ", new[] { "RAM", "ÇÖZGER" }.Select(t => (t, n: ol.Count(k => k.Tur == t))).Where(x => x.n > 0).Select(x => x.n + " " + x.t)) + " raporu";
                ogrBar.Width++; ogrBar.Width--; // yerleşimi yenile
                if (!bilgiZaman.Enabled) bilgi.Text = ol.Count + " rapor · en yenisi üstte · Çift tık: aç · Sağ tık: yazdır, kaydet";
                return;
            }
            // Arama her şeyde (eskiler dahil); aramasız görünümde eskiler yalnız "Eskiler"de
            if (q != "") l = l.Where(k => RaporIstemci.Katla(k.Ad).Contains(q) || (k.Tc != "" && k.Tc.StartsWith(q)) || (k.No != "" && RaporIstemci.Katla(k.No).Contains(q)));
            switch (filtre)
            {
                case "cozger": l = l.Where(k => k.Tur == "ÇÖZGER" && (q != "" || k.Durum != "eski")); break;
                case "ram": l = l.Where(k => k.Tur == "RAM" && (q != "" || k.Durum != "eski")); break;
                case "sure": l = l.Where(k => k.Durum == "guncel" && k.GunKaldi <= 30).OrderBy(k => k.GunKaldi); break;
                case "eski": l = l.Where(k => k.Durum == "eski"); break;
                case "kontrol": l = l.Where(k => k.Durum == "kontrol"); break;
                default: l = l.Where(k => q != "" || k.Durum != "eski"); break;
            }
            if (filtre != "sure") l = l.OrderBy(k => k.Durum == "kontrol" && d.Yonetir ? 0 : 1).ThenByDescending(k => k.Eklendi);
            var liste = l.ToList();
            foreach (var k in liste) tablo.Items.Add(k);
            tablo.BosBaslik = q != "" ? "Bulunamadı" : filtre == "sure" ? "Süresi yaklaşan rapor yok" : d.GecmisBitti ? "Henüz rapor yok" : "Eski raporlar hazırlanıyor";
            tablo.BosAlt = q != "" ? "Bu ada, TC'ye ya da rapor numarasına ait rapor yok." : filtre == "sure" ? "30 gün içinde süresi dolacak rapor olunca burada görünür." : d.GecmisBitti ? "Gruba atılan ÇÖZGER ve RAM raporları burada görünür." : "Gruptaki eski mesajlar taranıyor; bulunan raporlar birazdan burada.";
            if (secili != null) for (int i = 0; i < tablo.Items.Count; i++) if (((RKayit)tablo.Items[i]).Id == secili) { tablo.SelectedIndex = i; break; }
            tablo.EndUpdate(); tablo.Invalidate();

            var guncel = d.Kayitlar.Where(k => k.Durum == "guncel").ToList();
            int ogrenci = guncel.Select(k => k.Tc != "" ? k.Tc : RaporIstemci.Katla(k.Ad)).Distinct().Count();
            ozet.Text = ogrenci + " öğrenci · " + guncel.Count(k => k.Tur == "ÇÖZGER") + " ÇÖZGER · " + guncel.Count(k => k.Tur == "RAM") + " RAM";
            if (!bilgiZaman.Enabled) bilgi.Text = AltBilgi(liste.Count);
        }

        static string OgrenciAnahtari(RKayit k) => k.Tc != "" ? k.Tc : "AD:" + RaporIstemci.Katla(k.Ad);

        void OgrenciAc(RKayit k)
        {
            ogrenciTc = OgrenciAnahtari(k); tablo.AdTiklanir = false;
            ogrAd.Text = k.Ad;
            Diz(); Listele();
            tablo.Focus();
        }

        void OgrenciKapat() { ogrenciTc = ""; tablo.AdTiklanir = true; Diz(); Listele(); ara.Focus(); }

        string AltBilgi(int gosterilen = -1)
        {
            if (d == null) return "";
            if (gosterilen < 0) gosterilen = tablo.Items.Count;
            var guncel = d.Kayitlar.Where(k => k.Durum == "guncel").ToList();
            int gecen = guncel.Count(k => k.GunKaldi < 0), yak = guncel.Count(k => k.GunKaldi >= 0 && k.GunKaldi <= 30);
            return gosterilen + " rapor gösteriliyor" + (gecen > 0 ? " · " + gecen + " raporun süresi doldu" : "") + (yak > 0 ? " · " + yak + " rapor 30 gün içinde doluyor" : "") +
                   " · Ada tık: öğrencinin bütün raporları · TC / rapor no'ya tık: kopyala · Çift tık: aç";
        }

        void Bilgi(string s, bool hata = false)
        {
            bilgi.ForeColor = hata ? Renk.HataKoyu : Renk.YesilKoyu; bilgi.Text = s;
            bilgiZaman.Stop(); bilgiZaman.Start();
        }

        void Menu(RKayit k)
        {
            var m = new AcilirMenu();
            if (k.Durum == "kontrol") { if (d.Yonetir) m.Ekle("Kontrol et…", Ik.Goz, () => KontrolEt(k)); m.Ekle("Dosyayı aç", Ik.Ac, () => Ac(k, true)); }
            else
            {
                m.Ekle("Aç", Ik.Ac, () => Ac(k)).Ekle("Yazdır", Ik.YaziciIk, () => Yazdir(k)).Ekle("Masaüstüne kaydet", Ik.Indir, () => Kaydet(k));
                if (ogrenciTc == "") m.Ekle("Öğrencinin bütün raporları", Ik.Gecmis, () => OgrenciAc(k));
                if (k.Tc != "") m.Ekle("TC'yi kopyala", Ik.Kopyala, () => Kopyala(k.Tc, "TC kopyalandı: " + k.Tc));
                if (k.Tur == "RAM" && k.No != "") m.Ekle("Rapor no'yu kopyala", Ik.Kopyala, () => Kopyala(k.No, "Rapor no kopyalandı: " + k.No));
                if (d.Yonetir) m.Ayrac().Ekle("Düzelt…", Ik.Duzenle, () => KontrolEt(k)).Ekle("Arşivden kaldır", Ik.Sil, () => Kaldir(k), true);
            }
            m.ImlecteGoster(FindForm());
        }

        void Kopyala(string s, string mesaj) { try { Clipboard.SetText(s); Bilgi(mesaj); } catch (Exception ex) { Bilgi("Kopyalanamadı: " + ex.Message, true); } }

        void Ac(RKayit k, bool dosya = false)
        {
            if (k.Durum == "kontrol" && !dosya) { if (d != null && d.Yonetir) KontrolEt(k); else Ac(k, true); return; }
            var kn = kanal; if (kn == null) return;
            Bilgi("Açılıyor: " + k.Ad + "…");
            Task.Run(() =>
            {
                try { RaporIstemci.Ac(kn, k); Ui(() => Bilgi("Açıldı: " + k.Ad + " · " + k.Tur)); }
                catch (Exception ex) { Ui(() => Bilgi("Açılamadı: " + ex.Message, true)); }
            });
        }

        void Yazdir(RKayit k)
        {
            var kn = kanal; if (kn == null) return;
            Bilgi("Yazıcıya gönderiliyor: " + k.Ad + "…");
            Task.Run(() =>
            {
                string h;
                try { h = RaporIstemci.Yazdir(kn, k); } catch (Exception ex) { h = ex.Message; }
                Ui(() => Bilgi(h == null ? "Yazıcıya gönderildi: " + k.Ad + " · " + k.Tur : "Yazdırılamadı: " + h, h != null));
            });
        }

        void Kaydet(RKayit k)
        {
            var kn = kanal; if (kn == null) return;
            Task.Run(() =>
            {
                try { var ad = RaporIstemci.MasaustuneKaydet(kn, k); Ui(() => Bilgi("Masaüstüne kaydedildi: " + ad)); }
                catch (Exception ex) { Ui(() => Bilgi("Kaydedilemedi: " + ex.Message, true)); }
            });
        }

        void KontrolEt(RKayit k)
        {
            if (kanal == null || d == null || !d.Yonetir) return;
            var adlar = d.Kayitlar.Where(x => x.Durum == "guncel" || x.Durum == "eski").Select(x => (x.Ad, x.Tc)).Distinct().ToList();
            using (var f = new RaporKontrolForm(kanal, k, adlar))
                if (f.ShowDialog(FindForm()) == DialogResult.OK)
                {
                    kaydet?.Invoke(f.Sonuc, 1); Bilgi(f.Sonuc.Replace("Raporlar: ", ""));
                    Yenile();
                }
        }

        void Kaldir(RKayit k)
        {
            if (MK.Sor(FindForm(), "Arşivden kaldırılsın mı?", k.Ad + " · " + k.TurTam + " arşivden çıkarılır. (Dosya Sem'in silinenler klasöründe saklanır.)", "Kaldır", true) != true) return;
            var kn = kanal;
            Task.Run(() =>
            {
                try
                {
                    var c = kn.Gonder(new Mesaj("RAPOR_KALDIR") { ["id"] = k.Id }, 15000);
                    if (!c.Tamam) throw new Exception(c["aciklama"]);
                    kaydet?.Invoke("Raporlar: " + k.Ad + " · " + k.Tur + " arşivden kaldırıldı", 0);
                    Ui(() => Bilgi("Arşivden kaldırıldı: " + k.Ad));
                }
                catch (Exception ex) { Ui(() => Bilgi("Kaldırılamadı: " + ex.Message, true)); }
                Ui(Yenile);
            });
        }

        void KlasoruAc()
        {
            if (!(kanal is PanelKanali pk) || d == null) return;
            var yol = pk.Host.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase) ? d.Klasor : d.Paylasim;
            try { Process.Start("explorer.exe", "\"" + yol + "\""); }
            catch (Exception ex) { MK.Bilgi(FindForm(), "Klasör açılamadı", yol + "\n" + ex.Message, true); }
        }

        public RDurum Durum => d;
        public IRaporKanal Kanal => kanal;
    }

    // ================================================================== Panel sayfası (Merkez > Raporlar)
    class RaporlarForm : ModernForm
    {
        readonly RaporGorunumu gor;
        public RaporlarForm(List<Pc> pcler, YonetimAyar ayarlar, Action<string, int> kaydet) : base("Raporlar", 900, 640)
        {
            SabitBoyut = true;
            RaporGorunumu g2 = null;
            gor = g2 = new RaporGorunumu(() => { var h = RaporIstemci.Bul(pcler, ayarlar.RaporPc); return h != null ? new PanelKanali(h) : null; }, true, () =>
            {
                var h = RaporIstemci.Bul(pcler, ayarlar.RaporPc);
                using (var f = new RaporKurulumForm(pcler, ayarlar, h, g2.Durum, kaydet)) f.ShowDialog(Sahip);
                g2.Yenile();
            }, kaydet)
            {
                Dock = DockStyle.Fill,
                KanalYokMetni = () => ayarlar.RaporPc == ""
                    ? ("Rapor arşivi kurulmadı", "Telegram grubuna atılan raporları kendiliğinden klasörler.", true)
                    : RaporIstemci.YedekPc(pcler, ayarlar) is Pc y
                        ? ("Rapor bilgisayarı kapalı", (pcler.FirstOrDefault(p => p.Ad == ayarlar.RaporPc)?.Baslik ?? ayarlar.RaporPc) + " açılınca raporlar burada görünür. Arızalıysa arşiv " + y.Baslik + " bilgisayarındaki yedekten kurulabilir.", true)
                        : ("Rapor bilgisayarı kapalı", (pcler.FirstOrDefault(p => p.Ad == ayarlar.RaporPc)?.Baslik ?? ayarlar.RaporPc) + " açıldığında raporlar burada görünür. Bu arada gruba atılanlar kaybolmaz.", false),
                KurYazisi = () => ayarlar.RaporPc != "" ? "Yedekten kur" : "Kur",
            };
            Icerik.Controls.Add(gor);
        }
    }

    // ================================================================== "Sem Raporlar" penceresi (masaüstü kısayolu)
    /// <summary>İzin verilen bilgisayarlarda: arama, açma, kaydetme; "Yönet" izniyle onay, düzeltme, kaldırma. Yönetim paneline erişim yok.</summary>
    class RaporPenceresi : ModernForm
    {
        public RaporPenceresi(EventWaitHandle goster) : base("Sem Raporlar", 1000, 700)
        {
            SabitBoyut = true; ShowInTaskbar = true; StartPosition = FormStartPosition.CenterScreen;
            var kanal = new PencereKanali();
            var gor = new RaporGorunumu(() => kanal, false, null, null)
            {
                Dock = DockStyle.Fill,
                KanalYokMetni = () => ("Rapor bilgisayarına ulaşılamadı", "", false),
            };
            Icerik.Controls.Add(gor);
            Shown += (s, e) => gor.Focus();
            if (goster != null)
                new Thread(() => { try { while (goster.WaitOne()) BeginInvoke((Action)(() => { if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; Activate(); })); } catch { } }) { IsBackground = true }.Start();
        }
    }


    // ================================================================== Kontrol / düzeltme
    class RaporKontrolForm : ModernForm
    {
        readonly IRaporKanal kanal; readonly RKayit k;
        readonly Buton cozger, ram, kaydetBtn;
        readonly Giris ad, tc, altTur, no, tarih, bitis;
        readonly Anahtar surekli;
        readonly Label durum, altEtiket, noEtiket;
        string tur;
        public string Sonuc = "";

        public RaporKontrolForm(IRaporKanal kanal, RKayit k, List<(string ad, string tc)> bilinen) : base(k.Durum == "kontrol" ? "Raporu kontrol et" : "Raporu düzelt", 560, 640)
        {
            this.kanal = kanal; this.k = k; tur = k.Tur;
            int g = Icerik.Width, y = 0;
            if (k.Durum == "kontrol")
            {
                var neden = Yazi.Etiket("Otomatik arşivlenmedi: " + k.Neden + ". Dosyayı açıp bilgileri tamamlayın.", 9.5f, false, Renk.Yazi2, false);
                neden.SetBounds(0, y, g, Tema.S(40)); Icerik.Controls.Add(neden); y += Tema.S(44);
            }
            var ac = new Buton("Dosyayı aç", Ik.Ac, ButonTuru.Ikincil) { Location = new Point(0, y) };
            ac.Click += (s, e) => Task.Run(() => { try { RaporIstemci.Ac(kanal, k); } catch (Exception ex) { BeginInvoke((Action)(() => durum.Text = "Açılamadı: " + ex.Message)); } });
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
            // RAM: rapor türü ve rapor kayıt no yan yana
            altEtiket = Yazi.Etiket("RAM rapor türü", 9f, true, Renk.Yazi2); altEtiket.Location = new Point(0, y);
            noEtiket = Yazi.Etiket("Rapor kayıt no", 9f, true, Renk.Yazi2); noEtiket.Location = new Point(g / 2 + Tema.S(8), y);
            Icerik.Controls.AddRange(new Control[] { altEtiket, noEtiket }); y += Tema.S(22);
            altTur = new Giris { Ipucu = "Destek Eğitim", Text = k.Alt ?? "", Location = new Point(0, y), Width = g / 2 - Tema.S(8) };
            no = new Giris { Ipucu = "ör. 9117904", Text = k.No ?? "", Location = new Point(g / 2 + Tema.S(8), y), Width = g / 2 - Tema.S(8) };
            Icerik.Controls.AddRange(new Control[] { altTur, no }); y += Tema.S(52);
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
            if (altTur != null) { altTur.Enabled = no.Enabled = t == "RAM"; altEtiket.ForeColor = noEtiket.ForeColor = t == "RAM" ? Renk.Yazi2 : Renk.Yazi3; }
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
                m["islem"] = "kaydet"; m["tur"] = tur; m["ad"] = ad.Text.Trim(); m["tc"] = tc.Text.Trim(); m["alt"] = tur == "RAM" ? altTur.Text.Trim() : ""; m["no"] = tur == "RAM" ? no.Text.Trim() : k.No ?? "";
                m["tarih"] = t1; m["bitis"] = surekli.Acik ? "" : t2; m["surekli"] = surekli.Acik ? "1" : "0";
            }
            kaydetBtn.Enabled = false; durum.ForeColor = Renk.Yazi2; durum.Text = "Kaydediliyor…";
            Task.Run(() =>
            {
                string hata = "";
                try { var c = kanal.Gonder(m, 30000); if (!c.Tamam) hata = c["aciklama"]; }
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
            if (host == null && ayarlar.RaporPc != "" && RaporIstemci.YedekPc(pcler, ayarlar) != null) YedektenKurAdimi();
            else if (host != null && d != null && d.GirisVar && d.Acik) Yonet();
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

        /// <summary>Kaydırılan listeyi Sem'in ince kaydırma çubuğuyla gövdeye koyar (Windows'un kalın çubuğu görünmez).</summary>
        void Kaydirmali(Panel kutu)
        {
            var b = kutu.Bounds; var an = kutu.Anchor;
            kutu.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            var dis = InceKaydirma.Sar(kutu);
            dis.Bounds = b; dis.Anchor = an;
            govde.Controls.Add(dis);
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
            int yon = ayarlar.RaporErisim.Count(x => x.Value == "yonet"), gor = ayarlar.RaporErisim.Count(x => x.Value == "gor");
            Satir("Kimler açabilsin", (yon + gor == 0 ? "Henüz hiçbir bilgisayar seçilmedi" : (yon > 0 ? yon + " bilgisayar yönetir" : "") + (yon > 0 && gor > 0 ? ", " : "") + (gor > 0 ? gor + " bilgisayar görüntüler" : "")) + " · masaüstünde \"Raporlar\"", Ik.Masaustu, ErisimAdimi);
            Satir("Rapor bilgisayarı: " + host.Baslik, "Arşiv " + d.Klasor + " klasöründe · başka bilgisayara taşı", Ik.Bina, TasimaAdimi);
            var yb = pcler.FirstOrDefault(p => p.Ad == ayarlar.RaporYedek);
            Satir("Yedek bilgisayarı: " + (ayarlar.RaporYedek == "" ? "seçilmedi" : yb?.Baslik ?? ayarlar.RaporYedek),
                ayarlar.RaporYedek == "" ? "Arşivin ikinci kopyası başka bir bilgisayarda tutulsun" : d.YedekHata != "" ? d.YedekHata : d.SonYedek != "" ? "Son yedek " + RaporIstemci.KisaZaman(d.SonYedek) + " · yeni raporlar hemen kopyalanır" : "İlk yedek birkaç dakika içinde alınır",
                Ik.Kopyala, YedekAdimi, ayarlar.RaporYedek == "" || d.YedekHata != "" ? Renk.Turuncu : (Color?)null);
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
            Kaydirmali(kutu);
            int yy = 0;
            foreach (var p in acik)
            {
                bool uygun = p.SonDurum.Alan.ContainsKey("rapor");
                var s = new RaporSatiri(p.Baslik + (p.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase) ? " (bu bilgisayar)" : ""),
                    uygun ? p.Ip + " · Sem " + p.SonDurum["surum"] : "Sem " + p.SonDurum["surum"] + ": önce güncellenmeli", "") { Ikon = p.Ikon, Width = kutu.Width - Tema.S(30), Location = new Point(0, yy) };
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
            gecmis = new Anahtar("Gruptaki eski raporları da arşivle", "Gruba bugüne kadar atılmış raporlar da klasörlenir. Eskilere yalnız 👍 (okunamayana 👀) konur, yanıt yazılmaz.")
            { Width = govde.Width, Location = new Point(0, govde.Height - Tema.S(64)), Acik = d == null || !d.Acik, Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            govde.Controls.Add(gecmis);
            var kutu = new Panel { Location = new Point(0, y), Size = new Size(govde.Width, gecmis.Top - y - Tema.S(8)), AutoScroll = true, BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            Kaydirmali(kutu);
            Bekle("Gruplar alınıyor…");
            Gonder(host, new Mesaj("RAPOR_GRUPLAR"), 60000, c =>
            {
                durum.Text = "";
                var satirlar = new List<RaporSatiri>(); int yy = 0;
                foreach (var s0 in Encoding.UTF8.GetString(c.Veri).Split('\n').Where(x => x.Contains("|")))
                {
                    var p = s0.Split(new[] { '|' }, 3); long id; long.TryParse(p[0], out id);
                    var s = new RaporSatiri(p[2], p[1] != "0" ? p[1] + " üye" : "grup", "") { Ikon = Ik.Kisiler, Width = kutu.Width - Tema.S(30), Location = new Point(0, yy) };
                    s.Click += (o, e) => { secili = id; seciliAd = p[2]; foreach (var x in satirlar) { x.Secili = x == s; x.Invalidate(); } };
                    if (d != null && d.Grup == p[2]) { s.Secili = true; secili = id; seciliAd = p[2]; }
                    satirlar.Add(s); kutu.Controls.Add(s); yy += Tema.S(56);
                }
                if (satirlar.Count == 0) Hata("Bu hesap hiçbir grupta değil. Hesabı rapor grubuna ekleyip tekrar deneyin.");
            });
        }

        // ------------------------------------------------------------------ 5. Erişim (Sem Raporlar penceresi)
        void ErisimAdimi()
        {
            var secimler = new List<(Pc p, UcluSecim s)>();
            bool ilkKurulum = ayarlar.RaporErisim.Count == 0;
            Adim("5 / 5 · Kimler açabilsin", "Bitir", () =>
            {
                ayarlar.RaporErisim.Clear();
                foreach (var (p, sc) in secimler) if (sc.Secim > 0) ayarlar.RaporErisim[p.Ad] = sc.Secim == 2 ? "yonet" : "gor";
                ayarlar.RaporPc = host.Ad; ayarlar.Yaz();
                var izin = ayarlar.RaporIzinMetni();
                Bekle("İzinler kaydediliyor…");
                // Önce rapor bilgisayarına izinler; sonra açık bilgisayarlara kısayol (kapalılar açılınca panel eşitler)
                Gonder(host, new Mesaj("RAPOR_IZINLER") { ["izinler"] = izin }, 15000, c =>
                {
                    foreach (var (p, sc) in secimler.Where(x => x.p.Acik))
                    {
                        var hedef = sc.Secim > 0 ? host.Ip + "|" + host.Ad + "|" + (sc.Secim == 2 ? "yonet" : "gor") : "";
                        Task.Run(() => { try { Baglanti.Gonder(p.Ip, new Mesaj("RAPOR_KISAYOL") { ["hedef"] = hedef }, 8000); } catch { } });
                    }
                    int n = secimler.Count(x => x.s.Secim > 0);
                    kaydet?.Invoke("Raporlar: " + n + " bilgisayara \"Raporlar\" erişimi verildi", 1);
                    DialogResult = DialogResult.OK; Close();
                });
            }, d != null && d.GirisVar && d.Acik ? (Action)Yonet : null);
            int y = 0;
            Metin("Seçilen bilgisayarların masaüstüne \"Raporlar\" kısayolu konur. Açılan pencerede yalnız raporlar vardır; Sem Ajan paneline erişilmez.", ref y);
            Metin("Görüntüle: arar, açar, kaydeder.   Yönet: ayrıca okunamayanları onaylar, düzeltir, kaldırır.", ref y, 9f, Renk.Yazi3);
            var kutu = new Panel { Location = new Point(0, y), Size = new Size(govde.Width, govde.Height - y), AutoScroll = true, BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            Kaydirmali(kutu);
            int yy = 0, sw = Tema.S(246);
            foreach (var p in pcler.OrderBy(p => p.Ad == host.Ad ? 0 : 1).ThenBy(p => Gruplar.Sira(p.Grup)).ThenBy(p => p.Baslik))
            {
                string seviye;
                if (ilkKurulum) seviye = p.Ad == host.Ad || p.SonDurum?["yonetici"] == "1" ? "yonet" : "";
                else ayarlar.RaporErisim.TryGetValue(p.Ad, out seviye);
                var ad = new RaporSatiri(p.Baslik, (p.Ad == host.Ad ? "rapor bilgisayarı" : p.SonDurum?["yonetici"] == "1" ? "yönetim paneli" : "") + (p.Acik ? "" : (p.Ad == host.Ad || p.SonDurum?["yonetici"] == "1" ? " · " : "") + "kapalı, açılınca uygulanır"), "")
                { Ikon = p.Ikon, Width = kutu.Width - Tema.S(30) - sw - Tema.S(8), Location = new Point(0, yy), Cursor = Cursors.Default };
                var sc = new UcluSecim("Yok", "Görüntüle", "Yönet") { Width = sw, Location = new Point(kutu.Width - Tema.S(30) - sw, yy + (ad.Height - Tema.S(32)) / 2), Secim = seviye == "yonet" ? 2 : seviye == "gor" ? 1 : 0 };
                kutu.Controls.Add(ad); kutu.Controls.Add(sc); secimler.Add((p, sc)); yy += ad.Height + Tema.S(2);
            }
        }

        // ------------------------------------------------------------------ Yedek bilgisayarı
        void YedekAdimi()
        {
            string secili = ayarlar.RaporYedek; var satirlar = new List<RaporSatiri>();
            Adim("Yedek bilgisayarı", "Kaydet", () =>
            {
                var yp = pcler.FirstOrDefault(p => p.Ad == secili);
                if (yp != null && (yp.SonDurum == null || !yp.SonDurum.Alan.ContainsKey("rapor")) && yp.Acik) { Hata(yp.Baslik + " bilgisayarındaki Sem eski; önce güncelleyin."); return; }
                Bekle("Kaydediliyor…");
                Gonder(host, new Mesaj("RAPOR_YEDEK") { ["hedef"] = secili == "" ? "" : (yp?.Ip ?? "") + "|" + secili }, 15000, c =>
                {
                    ayarlar.RaporYedek = secili; ayarlar.Yaz();
                    kaydet?.Invoke(secili == "" ? "Raporlar: yedek bilgisayarı kaldırıldı" : "Raporlar: arşivin ikinci kopyası " + (yp?.Baslik ?? secili) + " bilgisayarında tutulacak", 1);
                    DialogResult = DialogResult.OK; Close();
                });
            }, Yonet);
            int y = 0;
            Metin("Arşivin bir kopyası bu bilgisayarda da tutulur; gelen her rapor birkaç dakika içinde buraya da kopyalanır. Rapor bilgisayarı arızalanırsa arşiv buradan tek tıkla kurulur, Telegram'a yeniden girmek gerekmez. Kopya gizli bir klasördedir, kullanıcı görmez.", ref y);
            var kutu = new Panel { Location = new Point(0, y), Size = new Size(govde.Width, govde.Height - y), AutoScroll = true, BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            Kaydirmali(kutu);
            int yy = 0;
            void Ekle(string ad, string baslik, string alt, string ikon)
            {
                var s = new RaporSatiri(baslik, alt, "") { Ikon = ikon, Width = kutu.Width - Tema.S(30), Location = new Point(0, yy), Secili = ad == secili };
                s.Click += (o, e) => { secili = ad; foreach (var x in satirlar) { x.Secili = x == s; x.Invalidate(); } durum.Text = ""; };
                satirlar.Add(s); kutu.Controls.Add(s); yy += s.Height + Tema.S(4);
            }
            Ekle("", "Yedek tutma", "Arşiv yalnız rapor bilgisayarında durur", Ik.Kapat);
            foreach (var p in pcler.Where(p => p.Ad != host.Ad).OrderBy(p => Gruplar.Sira(p.Grup)).ThenBy(p => p.Baslik))
                Ekle(p.Ad, p.Baslik, p.Acik ? p.Ip : "kapalı · açılınca yedeklenir", p.Ikon);
        }

        /// <summary>Rapor bilgisayarı kapalı / arızalı: arşivi yedek bilgisayarında kurar (o bilgisayar rapor bilgisayarı olur).</summary>
        void YedektenKurAdimi()
        {
            var y = RaporIstemci.YedekPc(pcler, ayarlar);
            var eskiAd = pcler.FirstOrDefault(p => p.Ad == ayarlar.RaporPc)?.Baslik ?? ayarlar.RaporPc;
            Adim("Yedekten kur", "Yedekten kur", () =>
            {
                if (MK.Sor(this, "Arşiv yedekten kurulsun mu?", y.Baslik + " rapor bilgisayarı olur: raporlar, Telegram bağlantısı ve izinler oraya geçer. " + eskiAd + " sonra açılırsa oradaki eski kopya kendiliğinden durdurulur.", "Yedekten kur") != true) return;
                Bekle("Başlatılıyor…");
                var eski = eskiAd;
                Gonder(y, new Mesaj("RAPOR_TASI_BASLA") { ["kaynak"] = "yedek" }, 30000, c =>
                {
                    ayarlar.RaporPc = y.Ad; ayarlar.RaporYedek = ""; ayarlar.Yaz();
                    kaydet?.Invoke("Raporlar: arşiv yedekten " + y.Baslik + " bilgisayarında kuruluyor (" + eski + " kapalıydı). Yeni bir yedek bilgisayarı seçin.", 2);
                    DialogResult = DialogResult.OK; Close();
                });
            }, null);
            int yy = 0;
            Metin(eskiAd + " bilgisayarına ulaşılamıyor. Kısa süreliğine kapalıysa beklemeniz yeterli; açılınca kaldığı yerden devam eder.", ref yy);
            Metin("Arızalıysa ya da uzun süre açılmayacaksa arşiv, " + y.Baslik + " bilgisayarındaki yedekten kurulabilir. Son yedekten sonra gelen raporlar kaybolmaz: Telegram'dan yeniden alınır.", ref yy);
            // Yedeğin ne zaman alındığı kendiliğinden sorulur; yedek yoksa kurulamaz
            Bekle(y.Baslik + " bilgisayarındaki yedeğe bakılıyor…");
            Gonder(y, new Mesaj("RAPOR_YEDEK_VAR"), 10000, c =>
            {
                if (c["var"] == "1") { durum.ForeColor = Renk.YesilKoyu; durum.Text = "✓ " + y.Baslik + " bilgisayarında yedek var · son yedek " + RaporIstemci.KisaZaman(c["zaman"]); }
                else { Hata(y.Baslik + " bilgisayarında henüz yedek yok; yedekten kurulamaz."); ileri.Enabled = false; }
            });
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
            Kaydirmali(kutu);
            int yy = 0;
            foreach (var p in pcler.Where(p => p.Acik && p.SonDurum != null && p.Ad != host.Ad).OrderBy(p => p.Baslik))
            {
                bool uygun = p.SonDurum.Alan.ContainsKey("rapor");
                var s = new RaporSatiri(p.Baslik, uygun ? p.Ip : "Sem önce güncellenmeli", "") { Ikon = p.Ikon, Width = kutu.Width - Tema.S(30), Location = new Point(0, yy) };
                s.Click += (o, e) => { if (!uygun) return; secili = p; foreach (var x in satirlar) { x.Secili = x == s; x.Invalidate(); } };
                satirlar.Add(s); kutu.Controls.Add(s); yy += Tema.S(56);
            }
        }
    }

    /// <summary>Üç seçenekli bölmeli düğme (Yok / Görüntüle / Yönet).</summary>
    class UcluSecim : Control
    {
        readonly string[] secenek; int secim, uzerinde = -1;
        public event EventHandler Degisti;
        public int Secim { get => secim; set { secim = value; Invalidate(); } }
        public UcluSecim(params string[] secenek)
        {
            this.secenek = secenek;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Cursor = Cursors.Hand; Height = Tema.S(32);
        }
        int Bolum(int x) => Math.Max(0, Math.Min(secenek.Length - 1, x * secenek.Length / Math.Max(1, Width)));
        protected override void OnMouseMove(MouseEventArgs e) { var b = Bolum(e.X); if (b != uzerinde) { uzerinde = b; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { uzerinde = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { var b = Bolum(e.X); if (b != secim) { Secim = b; Degisti?.Invoke(this, EventArgs.Empty); } base.OnMouseDown(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var p = Tema.Yuvarlak(r, Tema.S(8)))
            {
                using (var b = new SolidBrush(Renk.Hover)) g.FillPath(b, p);
            }
            float w = (Width - Tema.S(6)) / (float)secenek.Length;
            for (int i = 0; i < secenek.Length; i++)
            {
                var h = new RectangleF(Tema.S(3) + i * w, Tema.S(3), w, Height - Tema.S(6));
                if (i == secim)
                {
                    var renk = i == 0 ? Renk.Yuzey : i == 1 ? Renk.Yuzey : Renk.Yazi;
                    using (var p = Tema.Yuvarlak(h, Tema.S(6)))
                    {
                        using (var b = new SolidBrush(renk)) g.FillPath(b, p);
                        if (i != 2) using (var pen = new Pen(Renk.Cizgi)) g.DrawPath(pen, p);
                    }
                }
                var yaziRenk = i == secim ? (i == 2 ? Color.White : Renk.Yazi) : i == uzerinde ? Renk.Yazi2 : Renk.Yazi3;
                Tema.YaziCiz(g, secenek[i], Tema.YaziKalin(8.75f), yaziRenk, h, StringAlignment.Center);
            }
        }
    }
}
