// Merkez sayfaları: Yazıcı, İnternet ve ağ, Sorun bildirimleri, Lisanslar. Ana pencerenin içine gömülür; düğmeleri üst şeritte durur.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.Ortak;
using MK = Sem.Arayuz.MesajKutusu;

namespace Sem.Yonetici
{
    /// <summary>Merkez sayfalarının ortak parçaları: üst şerit düğmesi, ölçüler, hata yazısı.</summary>
    static class Merkez
    {
        public static readonly CultureInfo Tr = new CultureInfo("tr-TR");
        public static int Pay => Tema.S(16);
        public static int AltH => Tema.S(36);
        public static Buton UstDugme(string metin, string ikon) => new Buton(metin, ikon, ButonTuru.Ikincil) { Height = Tema.S(Olcu.ButonKucuk) };
        /// <summary>Ayrıntı panelinin genişliği; dar pencerede 0 (panel kalkar).</summary>
        public static int DenetciW(int w) => w >= Tema.S(760) ? Tema.S(Olcu.Denetci) : 0;
        public static string HataMetni(string s) => (s ?? "").StartsWith("Bilinmeyen") ? "O bilgisayardaki Sem Ajan güncellenmeli." : s;
        public static void IlkiniSec(TabloKutusu t) { if (t.Liste.Items.Count > 0 && t.Liste.SelectedIndex < 0) t.Liste.SelectedIndex = 0; }
        /// <summary>Kısa zaman: bugün 14:05, dün 09:10, 12 Kas 08:30.</summary>
        public static string Kisa(DateTime d) => d == DateTime.MinValue ? "" : d.Date == DateTime.Today ? "Bugün " + d.ToString("HH:mm") : d.Date == DateTime.Today.AddDays(-1) ? "Dün " + d.ToString("HH:mm") : d.ToString(d.Year == DateTime.Today.Year ? "d MMM HH:mm" : "d MMM yyyy HH:mm", Tr);
    }

    // ================================================================== Yazıcı
    /// <summary>Yazıcının adı, durumu, toneri ve sayacı tek şeritte; sağda "Toner değişti".</summary>
    class TonerSeridi : CizPaneli
    {
        public readonly Buton Degisti = new Buton("Toner değişti…", Ik.Yenile, ButonTuru.Ikincil) { Visible = false };
        public string Ad = "Yazıcı bilgisi alınıyor…", Durum = ""; public Color Nokta = Color.Empty, DurumRenk = Renk.Yazi2;
        public readonly List<(string etiket, string deger, string alt, float oran, Color renk)> Kolonlar = new List<(string, string, string, float, Color)>();
        readonly Ipucu ipucu = new Ipucu { ShowAlways = true, InitialDelay = 300, AutoPopDelay = 30000 };
        public string Ayrinti = "";

        public TonerSeridi()
        {
            BackColor = Renk.Zemin; Height = Tema.S(88); AccessibleRole = AccessibleRole.StaticText; Controls.Add(Degisti);
            Ciz = g =>
            {
                int sol = Merkez.Pay, dw = Tema.KendiGorunur(Degisti) ? Degisti.Width + Tema.S(20) : 0, w = Width - sol * 2 - dw;
                float adW = Kolonlar.Count == 0 ? w : Math.Min(Tema.S(260), w * .32f);
                Tema.Ikon(g, Ik.Yazici, new RectangleF(sol, Tema.S(14), Tema.S(20), Tema.S(22)), 20, Renk.Yazi2);
                Tema.YaziCiz(g, Ad, Tema.YaziKalin(Tema.Pt.Baslik), Renk.Yazi, new RectangleF(sol + Tema.S(30), Tema.S(13), adW - Tema.S(38), Tema.S(24)));
                float dx = sol + Tema.S(30);
                if (!Nokta.IsEmpty) { Tema.Nokta(g, dx + Tema.S(4), Tema.S(49), Nokta, 8); dx += Tema.S(16); }
                Tema.YaziCiz(g, Durum, Tema.Yazi(Tema.Pt.Ikincil), DurumRenk, new RectangleF(dx, Tema.S(40), sol + adW - Tema.S(8) - dx, Tema.S(Kolonlar.Count == 0 ? 18 : 34)), StringAlignment.Near, StringAlignment.Near, Kolonlar.Count == 0);
                if (Kolonlar.Count > 0)
                {
                    float kw = (w - adW) / Kolonlar.Count, x = sol + adW;
                    foreach (var k in Kolonlar)
                    {
                        float ic = kw - Tema.S(16);
                        Tema.YaziCiz(g, k.etiket, Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(x, Tema.S(8), ic, Tema.S(18)));
                        Tema.YaziCiz(g, k.deger, Tema.YaziKalin(Tema.Pt.Govde), Renk.Yazi, new RectangleF(x, Tema.S(26), ic, Tema.S(20)));
                        Tema.YaziCiz(g, k.alt, Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(x, Tema.S(46), ic, Tema.S(18)));
                        if (k.oran >= 0)
                        {
                            Tema.Doldur(g, new RectangleF(x, Tema.S(68), ic, Tema.S(4)), Tema.S(2), Renk.Cizgi);
                            if (k.oran > 0) Tema.Doldur(g, new RectangleF(x, Tema.S(68), Math.Max(Tema.S(4), ic * Math.Min(1, k.oran)), Tema.S(4)), Tema.S(2), k.renk);
                        }
                        x += kw;
                    }
                }
                Tema.Ayrac(g, 0, Width, Height - 1);
            };
        }
        public void Goster()
        {
            var tam = string.Join("\n", new[] { Ad, Durum }.Concat(Kolonlar.Select(k => k.etiket + ": " + k.deger + (k.alt != "" ? ", " + k.alt : ""))).Concat(new[] { Ayrinti }).Where(x => x != ""));
            AccessibleName = tam.Replace("\n", ". "); ipucu.SetToolTip(this, tam); Yerles(); Invalidate();
        }
        void Yerles() => Degisti.Location = new Point(Width - Merkez.Pay - Degisti.Width, Tema.S(26));
        protected override void OnResize(EventArgs e) { base.OnResize(e); if (Degisti != null) Yerles(); }
        protected override void Dispose(bool d) { if (d) ipucu.Dispose(); base.Dispose(d); }
    }

    class BaskiForm : ModernForm, IUstluSayfa
    {
        readonly List<Pc> pcler; readonly Pc yonetici;
        readonly TonerSeridi toner = new TonerSeridi();
        readonly SekmeSeridi sekme = new SekmeSeridi("Yazıcılar", "Bilgisayarlar", "Son baskılar");
        readonly TabloKutusu yazicilar, bilgisayarlar, son; readonly BosDurum bos = new BosDurum();
        readonly RaporAlt alt = new RaporAlt { Yan = 16 }; readonly Denetci denetci = new Denetci(); readonly Buton kuyruk;
        List<(string pc, string[] p)> kayitlar; bool yukleniyor = true;
        /// <summary>"Kuyruğu temizle": AnaForm verir (önce sorar, sonucu Etkinlik'e yazar).</summary>
        public Action KuyrukTemizle;

        public IEnumerable<Control> UstDenetimler => new Control[] { kuyruk };
        public string BaslikBilgi { get; private set; } = "";
        public event Action BaslikDegisti;

        public BaskiForm(List<Pc> pcler, Pc yonetici) : base("Yazıcı", 880, 540)
        {
            SabitBoyut = true; this.pcler = pcler; this.yonetici = yonetici;
            kuyruk = Merkez.UstDugme("Kuyruğu temizle…", Ik.Sil); kuyruk.Click += (s, e) => KuyrukTemizle?.Invoke();
            yazicilar = new TabloKutusu("Yazıcılar", ("Yazıcı", .46f), ("Bu ay", .2f), ("Belge", .14f), ("Geçen ay", .2f));
            bilgisayarlar = new TabloKutusu("Bilgisayarlar", ("Bilgisayar", .46f), ("Bu ay", .2f), ("Belge", .14f), ("Geçen ay", .2f));
            son = new TabloKutusu("Son baskılar", ("Belge", .38f), ("Bilgisayar", .22f), ("Zaman", .24f), ("Sayfa", .16f));
            foreach (var t in new[] { yazicilar, bilgisayarlar, son }) { t.Liste.BosIkon = Ik.Yazici; t.Liste.BosBaslik = "Baskı kaydı yok"; t.Liste.BosAlt = "Bu ay ve geçen ay basılan belgeler burada görünür."; t.Liste.SelectedIndexChanged += (s, e) => DenetciGuncelle(); t.Visible = false; }
            toner.Degisti.Click += (s, e) => TonerDegisti();
            sekme.Degisti += Goster; bos.Dugme.Click += (s, e) => Yukle();
            Icerik.Controls.AddRange(new Control[] { toner, sekme, yazicilar, bilgisayarlar, son, bos, alt, denetci });
            bos.Kur(Ik.Yazici, "Baskı kayıtları alınıyor", "Açık bilgisayarların yazdırma kayıtları okunuyor.", "", true);
            Icerik.Resize += (s, e) => Diz(); Diz(); toner.Goster(); DenetciGuncelle();
            Shown += (s, e) => { Task.Run(TonerOku); Yukle(); };
        }

        TabloKutusu Aktif => sekme.Secili == 0 ? yazicilar : sekme.Secili == 1 ? bilgisayarlar : son;
        void Ui(Action a) { try { if (!IsDisposed) BeginInvoke(a); } catch { } }

        void Diz()
        {
            int w = Icerik.ClientSize.Width, h = Icerik.ClientSize.Height, pay = Merkez.Pay, dw = Merkez.DenetciW(w), lw = w - dw;
            toner.SetBounds(0, 0, w, toner.Height);
            int y = toner.Bottom + Tema.S(10); sekme.Location = new Point(pay, y); y = sekme.Bottom + Tema.S(4);
            foreach (var t in new[] { yazicilar, bilgisayarlar, son }) t.SetBounds(pay, y, lw - pay - Tema.S(4), Math.Max(Tema.S(60), h - y - Merkez.AltH));
            bos.SetBounds(pay, y, lw - pay * 2, Math.Max(Tema.S(60), h - y - Merkez.AltH)); alt.SetBounds(0, h - Merkez.AltH, lw, Merkez.AltH);
            denetci.Visible = dw > 0; if (dw > 0) denetci.SetBounds(w - dw, toner.Bottom, dw, h - toner.Bottom);
        }

        void Goster()
        {
            bos.Visible = yukleniyor; foreach (var t in new[] { yazicilar, bilgisayarlar, son }) t.Visible = !yukleniyor && t == Aktif;
            if (!yukleniyor) Merkez.IlkiniSec(Aktif); DenetciGuncelle();
        }

        // ---- Toner
        void TonerOku()
        {
            if (yonetici == null) { Ui(() => TonerYaz("Yazıcı bilgisi yok", "Müdür bilgisayarı kapalı. Sayaç ve toner o bilgisayardan okunur.", Color.Empty, Renk.Yazi2)); return; }
            Mesaj c;
            try { c = Baglanti.Gonder(yonetici.Ip, new Mesaj("TONER_DURUM"), 15000); }
            catch (Exception ex) { Ui(() => TonerYaz("Yazıcı bilgisi okunamadı", ex.Message, Renk.Turuncu, Renk.TuruncuKoyu)); return; }
            if (!c.Tamam) { Ui(() => TonerYaz("Yazıcı bilgisi okunamadı", Merkez.HataMetni(c["aciklama"]), Renk.Turuncu, Renk.TuruncuKoyu)); return; }
            Ui(() => TonerCiz(c));
        }
        void TonerYaz(string ad, string durum, Color nokta, Color renk) { toner.Ad = ad; toner.Durum = durum; toner.Nokta = nokta; toner.DurumRenk = renk; toner.Kolonlar.Clear(); toner.Degisti.Visible = false; toner.Ayrinti = ""; toner.Goster(); }

        void TonerCiz(Mesaj c)
        {
            long L(string k) { long n; long.TryParse(c[k], out n); return n; }
            int yuzde; if (!int.TryParse(c["yuzde"], out yuzde)) yuzde = -1;
            bool ulasti = c["ulasti"] == "1", uyari = c["uyari"] != ""; long sayac = L("sayac"), kalan = L("kalan_sayfa"), basilan = L("basilan"); double gunluk = Izleme.Ciftle(c["gunluk"]);
            toner.Ad = c["model"] != "" ? c["model"].Split('/')[0].Trim() : "Yazıcı";
            toner.Durum = uyari ? c["uyari"] : !ulasti ? "Yazıcıya şu an ulaşılamıyor" : c["ekran"] != "" ? "Ekranında: " + c["ekran"] : "Bağlı";
            toner.Nokta = uyari ? Renk.Hata : ulasti ? Renk.Yesil : Renk.Turuncu; toner.DurumRenk = uyari ? Renk.HataKoyu : ulasti ? Renk.Yazi2 : Renk.TuruncuKoyu;
            toner.Kolonlar.Clear(); toner.Ayrinti = "";
            DateTime d; bool degisim = Izleme.Zaman(c["degisim"], out d);
            float oran = yuzde >= 0 ? yuzde / 100f : degisim && basilan + kalan > 0 ? (float)kalan / (basilan + kalan) : -1;
            var renk = uyari ? Renk.Hata : oran >= 0 && oran <= .1f ? Renk.Turuncu : Renk.Mavi;
            string kalanM = degisim ? "Yaklaşık " + Izleme.Sayi(kalan) + " sayfa kaldı" : "";
            if (yuzde >= 0) toner.Kolonlar.Add(("Toner", "%" + yuzde, kalanM != "" ? kalanM : "Yazıcının bildirdiği seviye", oran, renk));
            else toner.Kolonlar.Add(("Toner", degisim ? kalanM : "Bilinmiyor", degisim ? (c["kalan_gun"] != "" ? c["kalan_gun"] + " gün yeter" : "Süre için veri az") : "Yazıcı bildirmiyor", oran, renk));
            toner.Kolonlar.Add(("Son toner değişimi", degisim ? d.ToString("d MMMM", Merkez.Tr) : "Kayıtlı değil", degisim ? Izleme.Sayi(basilan) + " sayfa basıldı" : "Değişince düğmeye basın", -1, renk));
            toner.Kolonlar.Add(("Sayaç", sayac > 0 ? Izleme.Sayi(sayac) + " sayfa" : "Okunamadı", gunluk > 0 ? "Günde ortalama " + Izleme.Ondalik(gunluk) : "", -1, renk));
            if (yuzde >= 0 && c["kalan_gun"] != "") toner.Ayrinti = "Bu hızla yaklaşık " + c["kalan_gun"] + " gün yeter.";
            if (degisim && c["verim_ogrenildi"] != "1") toner.Ayrinti = (toner.Ayrinti + " Tahmin, bir kartuş " + Izleme.Sayi(L("verim")) + " sayfa sayılarak yapılıyor; ilk değişimden sonra gerçek değer öğrenilir.").Trim();
            if (!degisim) toner.Ayrinti = "Toner değiştiğinde \"Toner değişti\" deyin; sayfalar o andan sayılır ve bitiş tahmin edilir.";
            toner.Degisti.Visible = true; toner.Goster();
        }

        void TonerDegisti()
        {
            if (yonetici == null) return;
            if (MK.Sor(Sahip, "Toner değişti mi?", "Sayfa sayımı ve kalan sayfa tahmini şu andan yeniden başlar. Yalnız kartuşu gerçekten değiştirdiyseniz onaylayın.", "Toner değişti") != true) return;
            toner.Degisti.Enabled = false; alt.Mesaj("Kaydediliyor…");
            Task.Run(() =>
            {
                string sonuc;
                try { var c = Baglanti.Gonder(yonetici.Ip, new Mesaj("TONER_DEGISTI"), 15000); sonuc = c.Tamam ? "" : Merkez.HataMetni(c["aciklama"]); }
                catch (Exception ex) { sonuc = ex.Message; }
                Ui(() => { toner.Degisti.Enabled = true; alt.Mesaj(sonuc == "" ? "Toner değişimi kaydedildi." : "Kaydedilemedi: " + sonuc, sonuc != ""); });
                if (sonuc == "") TonerOku();
            });
        }

        // ---- Baskı kayıtları
        void Yukle()
        {
            Task.Run(() =>
            {
                var veriler = new System.Collections.Concurrent.ConcurrentDictionary<string, List<string>>(); int hata = 0;
                Parallel.ForEach(pcler, p =>
                {
                    try
                    {
                        var c = Baglanti.Gonder(p.Ip, new Mesaj("BASKI_DEFTERI") { ["gun"] = "62" }, 30000);
                        if (!c.Tamam) { Interlocked.Increment(ref hata); return; }
                        veriler[p.Baslik] = Izleme.BaskiBirlestir(p.Baslik, Encoding.UTF8.GetString(c.Veri).Split('\n').Where(x => x.Contains("|")));
                    }
                    catch { Interlocked.Increment(ref hata); }
                });
                foreach (var ad in Izleme.BaskiOnbellek()) if (!veriler.ContainsKey(ad)) veriler[ad] = Izleme.BaskiOku(ad);
                var hepsi = veriler.SelectMany(kv => kv.Value.Select(s => (pc: kv.Key, p: s.Split('|')))).Where(x => x.p.Length >= 5).ToList();
                Ui(() => { kayitlar = hepsi; yukleniyor = false; Doldur(hata); });
            });
        }

        /// <summary>Yazıcı adını sadeleştirir (aynı yazıcının farklı sürücü adları tek satırda toplanır).</summary>
        internal static string Yazici(string ad)
        {
            ad = (ad ?? "").Trim();
            if (ad == "") return "Bilinmeyen yazıcı";
            if (ad.IndexOf("SENSYS", StringComparison.OrdinalIgnoreCase) >= 0 || ad.IndexOf("imageRUNNER", StringComparison.OrdinalIgnoreCase) >= 0) ad = "Canon " + ad;
            foreach (var m in new[] { "Canon", "Brother", "HP", "Epson", "Samsung", "Xerox", "Kyocera", "Ricoh", "Lexmark", "Pantum" })
                if (ad.IndexOf(m, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    var md = System.Text.RegularExpressions.Regex.Match(ad, "[A-Z]{1,4}[- ]?\\d{3,5}[A-Z]{0,4}");
                    return m + (md.Success ? " " + md.Value : "");
                }
            return ad.Length > 40 ? ad.Substring(0, 40) : ad;
        }
        static int S(string[] p) { int n; return int.TryParse(p[4], out n) ? n : 0; }
        static readonly string buAy = DateTime.Today.ToString("yyyy-MM"), gecenAy = DateTime.Today.AddMonths(-1).ToString("yyyy-MM");
        static string Sayfa(int n) => n == 0 ? "" : Izleme.Sayi(n) + " sayfa";

        void Doldur(int hata)
        {
            var iki = kayitlar.Where(x => x.p[0].StartsWith(buAy) || x.p[0].StartsWith(gecenAy)).ToList();
            IEnumerable<TabloSatiri> Grupla(Func<(string pc, string[] p), string> ad) => iki.GroupBy(ad).Select(g =>
            {
                int bu = g.Where(x => x.p[0].StartsWith(buAy)).Sum(x => S(x.p)), once = g.Where(x => x.p[0].StartsWith(gecenAy)).Sum(x => S(x.p)), belge = g.Count(x => x.p[0].StartsWith(buAy));
                return (bu, once, s: new TabloSatiri(g.Key, g.Key, new Hucre(Sayfa(bu), Renk.Yazi, true, bu), new Hucre(belge == 0 ? "" : Izleme.Sayi(belge), null, false, belge), new Hucre(Sayfa(once), null, false, once)));
            }).OrderByDescending(x => x.bu).ThenByDescending(x => x.once).Select(x => x.s);
            yazicilar.Doldur(Grupla(x => Yazici(x.p[3]))); bilgisayarlar.Doldur(Grupla(x => x.pc));
            son.Doldur(kayitlar.OrderByDescending(x => x.p[0]).Take(300).Select(x => { DateTime d; Izleme.Zaman(x.p[0], out d); return new TabloSatiri(x, x.p[2] == "" ? "Adsız belge" : x.p[2], x.pc, new Hucre(Merkez.Kisa(d), null, false, d), new Hucre(Izleme.Sayi(S(x.p)), null, false, S(x.p))); }));
            bool okunamadi = hata > 0 && kayitlar.Count == 0;
            foreach (var t in new[] { yazicilar, bilgisayarlar, son }) { t.Liste.BosBaslik = okunamadi ? "Baskı kayıtları okunamadı" : "Baskı kaydı yok"; t.Liste.BosAlt = okunamadi ? "Bilgisayarlar yanıt vermedi. Sayfaya yeniden girince tekrar denenir." : "Bu ay ve geçen ay basılan belgeler burada görünür."; }
            sekme.Sayi(0, yazicilar.Satirlar.Count.ToString()); sekme.Sayi(1, bilgisayarlar.Satirlar.Count.ToString());
            int sayfa = iki.Where(x => x.p[0].StartsWith(buAy)).Sum(x => S(x.p)), bl = iki.Count(x => x.p[0].StartsWith(buAy));
            BaslikBilgi = hata > 0 && kayitlar.Count == 0 ? "" : bl == 0 ? "Bu ay baskı yok" : "Bu ay " + Izleme.Sayi(sayfa) + " sayfa, " + Izleme.Sayi(bl) + " belge"; BaslikDegisti?.Invoke();
            if (hata > 0) alt.Durum(hata + " bilgisayar okunamadı" + (okunamadi ? "" : ", önceki kayıtları gösteriliyor"), Renk.Turuncu, Renk.TuruncuKoyu, "Kapalı ya da ulaşılamayan bilgisayarların en son okunan kayıtları kullanılır.");
            else alt.Durum("Her bilgisayarın Windows yazdırma kaydından okundu", Renk.Yesil, Renk.Yazi2, "");
            Goster();
        }

        void DenetciGuncelle()
        {
            var ic = new DenetciIcerik { Imza = "yok" }; var s = yukleniyor ? null : Aktif.Secili;
            if (s == null) { bool bosmu = yukleniyor || Aktif.Satirlar.Count == 0; ic.Baslik = bosmu ? "Ayrıntı" : "Kayıt seçin"; ic.Aciklama = bosmu ? "Seçilen kaydın dağılımı burada görünür." : "Dağılımı burada görünür."; denetci.Kur(ic); return; }
            ic.Imza = "kayit";
            if (sekme.Secili == 2)
            {
                var (pc, p) = ((string, string[]))s.Etiket; ic.Baslik = s.Hucreler[0].Metin; ic.Durum = s.Hucreler[2].Metin;
                ic.Bilgiler.Add(("Bilgisayar", pc, null)); if (p[1] != "") ic.Bilgiler.Add(("Windows kullanıcısı", p[1], null));
                ic.Bilgiler.Add(("Yazıcı", p[3] == "" ? "Bilinmiyor" : p[3], null)); ic.Bilgiler.Add(("Sayfa", Izleme.Sayi(S(p)), null));
            }
            else
            {
                bool yz = sekme.Secili == 0; var ad = (string)s.Etiket;
                var ay = kayitlar.Where(x => x.p[0].StartsWith(buAy) && (yz ? Yazici(x.p[3]) : x.pc) == ad).ToList();
                ic.Baslik = ad; ic.Durum = ay.Count == 0 ? "Bu ay baskı yok" : yz ? "Bu ay hangi bilgisayardan" : "Bu ay hangi yazıcıdan";
                foreach (var g in ay.GroupBy(x => yz ? x.pc : Yazici(x.p[3])).OrderByDescending(g => g.Sum(x => S(x.p))).Take(12)) ic.Bilgiler.Add((g.Key, Sayfa(g.Sum(x => S(x.p))), null));
            }
            denetci.Kur(ic);
        }
        internal void OnizlemeSekme(int i) => sekme.Secili = i;
    }

    // ================================================================== İnternet ve ağ
    class AgForm : ModernForm, IUstluSayfa
    {
        readonly Pc yonetici; readonly List<Pc> pcler;
        readonly SekmeSeridi sekme = new SekmeSeridi("İnternet", "Ağdaki cihazlar");
        readonly SonucBasligi sonuc = new SonucBasligi(); readonly Label hizB = Yazi.Bolum("Hız ölçümleri"), kesB = Yazi.Bolum("Kesintiler");
        readonly TabloKutusu hizlar, kesintiler, liste; readonly BosDurum bos = new BosDurum(); readonly RaporAlt alt = new RaporAlt { Yan = 16 }; readonly Denetci denetci = new Denetci();
        readonly Buton rapor, hepsi;
        List<string[]> karne, cihazlar; bool yukleniyor, islemde;

        public IEnumerable<Control> UstDenetimler => new Control[] { rapor, hepsi };
        public string BaslikBilgi { get; private set; } = "";
        public event Action BaslikDegisti;

        public AgForm(Pc yonetici, List<Pc> pcler) : base("İnternet ve ağ", 880, 540)
        {
            SabitBoyut = true; this.yonetici = yonetici; this.pcler = pcler;
            rapor = Merkez.UstDugme("Aylık rapor…", Ik.Belge); rapor.Enabled = false; rapor.Click += (s, e) => RaporAc();
            hepsi = Merkez.UstDugme("Hepsini tanıdık say…", Ik.TikDaire); hepsi.Visible = false; hepsi.Click += (s, e) => HepsiTanidik();
            hizlar = new TabloKutusu("Hız ölçümleri", ("Zaman", .3f), ("İndirme", .25f), ("Yükleme", .25f), ("Gecikme", .2f)); hizlar.Liste.BosIkon = Ik.Aktivite; hizlar.Liste.BosBaslik = "Henüz ölçüm yok"; hizlar.Liste.BosAlt = "İlk ölçüm, Müdür bilgisayarı açıkken 09:00'dan sonra yapılır.";
            kesintiler = new TabloKutusu("Kesintiler", ("Başlangıç", .38f), ("Süre", .27f), ("Neden", .35f)); kesintiler.Liste.BosIkon = Ik.Wifi; kesintiler.Liste.BosBaslik = "Kesinti kaydı yok"; kesintiler.Liste.BosAlt = "";
            hizlar.Liste.SelectionMode = kesintiler.Liste.SelectionMode = SelectionMode.None;
            liste = new TabloKutusu("Ağdaki cihazlar", ("Cihaz", .44f), ("IP adresi", .26f), ("Son görülme", .3f)); liste.Liste.BosIkon = Ik.Wifi; liste.Liste.BosBaslik = "Cihaz bulunamadı"; liste.Liste.BosAlt = "Ağ taraması birkaç dakikada bir yapılır.";
            liste.Liste.SelectedIndexChanged += (s, e) => DenetciGuncelle();
            liste.Liste.DoubleClick += (s, e) => { if (liste.Secili != null) Adlandir(Secili); };
            liste.Liste.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter && liste.Secili != null) { Adlandir(Secili); e.Handled = true; } else if (e.KeyCode == Keys.F5) { Yukle(); e.Handled = true; } else if ((e.KeyCode == Keys.Apps || e.KeyCode == Keys.F10 && e.Shift) && liste.Secili != null) { Menu(); e.Handled = true; } };
            liste.Liste.MouseUp += (s, e) => { if (e.Button != MouseButtons.Right) return; int i = liste.Liste.IndexFromPoint(e.Location); if (i < 0) return; liste.Liste.SelectedIndex = i; Menu(); };
            sekme.Degisti += Goster; bos.Dugme.Click += (s, e) => Yukle();
            Icerik.Controls.AddRange(new Control[] { sekme, sonuc, hizB, kesB, hizlar, kesintiler, liste, bos, alt, denetci });
            Icerik.Resize += (s, e) => Diz(); yukleniyor = true; Goster();
            Shown += (s, e) => Yukle();
        }

        string[] Secili => (string[])liste.Secili?.Etiket;
        string Olcen => yonetici == null ? "Müdür" : yonetici.Baslik;
        void Ui(Action a) { try { if (!IsDisposed) BeginInvoke(a); } catch { } }

        void Diz()
        {
            int w = Icerik.ClientSize.Width, h = Icerik.ClientSize.Height, pay = Merkez.Pay; bool ag = sekme.Secili == 1; int dw = ag && karne != null ? Merkez.DenetciW(w) : 0, lw = w - dw, altY = h - Merkez.AltH;
            sekme.Location = new Point(pay, Tema.S(10)); int y = sekme.Bottom + Tema.S(4);
            bos.SetBounds(pay, y, w - pay * 2, Math.Max(Tema.S(60), altY - y)); alt.SetBounds(0, altY, lw, Merkez.AltH);
            liste.SetBounds(pay, y, lw - pay - Tema.S(4), Math.Max(Tema.S(60), altY - y));
            sonuc.SetBounds(pay, y + Tema.S(10), w - pay * 2, Tema.S(44));
            int ty = y + Tema.S(66), ara = Tema.S(28), sol = (w - pay * 2 - ara) * 54 / 100, sagX = pay + sol + ara;
            hizB.Location = new Point(pay, ty); kesB.Location = new Point(sagX, ty); ty += Tema.S(22);
            hizlar.SetBounds(pay, ty, sol, Math.Max(Tema.S(60), altY - ty)); kesintiler.SetBounds(sagX, ty, w - pay - sagX, Math.Max(Tema.S(60), altY - ty));
            denetci.Visible = dw > 0; if (dw > 0) denetci.SetBounds(w - dw, 0, dw, h);
        }

        void Goster()
        {
            bool ag = sekme.Secili == 1, var_ = karne != null;
            bos.Visible = !var_; liste.Visible = var_ && ag; foreach (Control c in new Control[] { sonuc, hizB, kesB, hizlar, kesintiler }) c.Visible = var_ && !ag;
            rapor.Visible = !ag; rapor.Enabled = var_ && !islemde;
            hepsi.Visible = ag && Yeniler > 0; hepsi.Enabled = !islemde;
            if (yonetici == null) bos.Kur(Ik.Kopuk, "Müdür bilgisayarı kapalı", "Kesintiler, hız ölçümleri ve ağdaki cihazlar o bilgisayarda tutulur. Açılınca burada görünür.", "", false);
            else if (yukleniyor && !var_) bos.Kur(Ik.Wifi, "Bilgiler alınıyor", Olcen + " bilgisayarından okunuyor.", "", true);
            alt.Durum(!var_ ? "" : ag ? "Ağa yeni bir cihaz katılınca haber verilir" : Olcen + " bilgisayarı ölçer: dakikada bir bağlantı, günde bir hız", Color.Empty, Renk.Yazi2, "");
            if (ag && var_) Merkez.IlkiniSec(liste);
            Diz(); DenetciGuncelle(); BaslikDegisti?.Invoke();
        }

        int Yeniler => cihazlar?.Count(x => x.Length >= 7 && x[6] == "y") ?? 0;

        void Yukle()
        {
            if (yonetici == null) return;
            yukleniyor = true; Goster(); Task.Run(Oku);
        }
        void Oku()
        {
            string hata = "";
            try
            {
                var k = Baglanti.Gonder(yonetici.Ip, new Mesaj("INTERNET_KARNE") { ["ay"] = "" }, 15000);
                var r = Baglanti.Gonder(yonetici.Ip, new Mesaj("RADAR_LISTE"), 15000);
                if (!k.Tamam || !r.Tamam) hata = Merkez.HataMetni((k.Tamam ? r : k)["aciklama"]);
                else { var kl = Izleme.Satirlar(k.Veri); var rl = Izleme.Satirlar(r.Veri); Ui(() => { karne = kl; cihazlar = rl; yukleniyor = false; KarneyiCiz(); CihazlariCiz(); Goster(); }); return; }
            }
            catch (Exception ex) { hata = ex.Message; }
            Ui(() => { yukleniyor = false; if (karne == null) { Goster(); bos.Kur(Ik.Kopuk, "Bilgiler alınamadı", hata, "Yeniden dene", false); } else { Goster(); alt.Mesaj("Yenilenemedi: " + hata, true); } });
        }

        void KarneyiCiz()
        {
            var ay = DateTime.Today.ToString("yyyy-MM"); long olcum = 0, ok = 0;
            foreach (var g in karne.Where(x => x[0] == "G" && x.Length >= 4 && x[1].StartsWith(ay))) { long a, b; if (long.TryParse(g[2], out a) && long.TryParse(g[3], out b)) { olcum += a; ok += b; } }
            var kes = karne.Where(x => x[0] == "K" && x.Length >= 4).Select(k => { DateTime a, b; Izleme.Zaman(k[1], out a); Izleme.Zaman(k[2], out b); return (bas: a, sure: b > a ? b - a : TimeSpan.Zero, ag: k[3] == "ag"); }).OrderByDescending(x => x.bas).ToList();
            var buAy = kes.Where(x => x.bas.ToString("yyyy-MM") == ay).ToList(); var top = TimeSpan.FromMinutes(buAy.Sum(x => x.sure.TotalMinutes));
            var ozet = "Bu ay " + (buAy.Count == 0 ? "kesinti yok" : buAy.Count + " kesinti, toplam " + Izleme.Sure(top)) + (olcum > 0 ? ", bağlantı oranı %" + (ok * 100.0 / olcum).ToString("0.#", Merkez.Tr) : "") + ".";
            var simdi = karne.FirstOrDefault(x => x[0] == "S" && x.Length > 1); DateTime t; var sd = yonetici.SonDurum;
            // Ölçüm yoksa "bağlı" denmez: ölçen bilgisayar son ölçüm zamanını DURUM'da bildirir
            if (simdi != null && Izleme.Zaman(simdi[1], out t)) sonuc.Kur("İnternet kesik", "Kesinti başlangıcı: " + Merkez.Kisa(t) + ". " + ozet, 2);
            else if (sd != null && sd.Alan.ContainsKey("internet_olcum"))
            {
                bool olculdu = Izleme.Zaman(sd["internet_olcum"], out t);
                if (olculdu && (DateTime.Now - t).TotalMinutes < 10) sonuc.Kur("İnternet bağlı", "Son ölçüm " + t.ToString("HH:mm") + ". " + ozet, 0);
                else sonuc.Kur(olculdu ? "Ölçüm güncel değil" : "İnternet henüz ölçülmedi", olculdu ? "Son ölçüm: " + Merkez.Kisa(t) + ". " + ozet : "Sem Ajan açıldıktan bir dakika sonra ölçülür. " + ozet, olculdu ? 1 : 3);
            }
            else sonuc.Kur("İnternet durumu bilinmiyor", (sd == null ? "Durum okunuyor. " : sd["yonetici"] == "0" ? "Ölçüm birkaç dakika içinde başlar. " : Olcen + " bilgisayarındaki Sem Ajan güncellenmeli. ") + ozet, 3);
            hizlar.Doldur(karne.Where(x => x[0] == "H" && x.Length >= 5).OrderByDescending(x => x[1]).Take(31).Select(x =>
            {
                DateTime d; Izleme.Zaman(x[1], out d); double i = Izleme.Ciftle(x[2]), y = Izleme.Ciftle(x[3]), ms = Izleme.Ciftle(x[4]);
                return new TabloSatiri(x, new Hucre(Merkez.Kisa(d), null, false, d), new Hucre(Izleme.Ondalik(i) + " Mbit/sn", Renk.Yazi, false, i), new Hucre(Izleme.Ondalik(y) + " Mbit/sn", Renk.Yazi, false, y), new Hucre(Izleme.Ondalik(ms) + " ms", null, false, ms));
            }));
            kesintiler.Doldur(kes.Take(60).Select(x => new TabloSatiri(x, new Hucre(Merkez.Kisa(x.bas), null, false, x.bas), new Hucre(Izleme.Sure(x.sure), Renk.Yazi, false, x.sure), new Hucre(x.ag ? "Modem ya da yerel ağ" : "İnternet")) { Nokta = x.ag ? Renk.Turuncu : Renk.Hata }));
        }

        static bool Simdi(DateTime d) => (DateTime.Now - d).TotalMinutes < 15;
        string CihazAdi(string[] c)
        {
            var sem = pcler.FirstOrDefault(p => p.Ip == c[1] || p.Mac != "" && p.Mac.Equals(c[0], StringComparison.OrdinalIgnoreCase));
            return c[2] != "" ? c[2] : sem != null ? sem.Baslik : c[3] != "" ? c[3] : "Adsız cihaz";
        }
        static long IpSira(string ip) { long n = 0; foreach (var p in ip.Split('.')) { int k; int.TryParse(p, out k); n = n * 256 + k; } return n; }
        void CihazlariCiz()
        {
            var secim = Secili?[0];
            var l = cihazlar.Where(x => x.Length >= 7).OrderBy(x => x[6] == "y" ? 0 : 1).ThenByDescending(x => x[5]).ToList(); int agda = 0;
            liste.Doldur(l.Select(c =>
            {
                DateTime d; Izleme.Zaman(c[5], out d); bool s = Simdi(d), yeni = c[6] == "y"; if (s) agda++;
                return new TabloSatiri(c, new Hucre(CihazAdi(c) + (yeni ? " (yeni)" : ""), null, yeni), new Hucre(c[1], null, false, IpSira(c[1])), new Hucre(s ? "Şu an ağda" : Merkez.Kisa(d), null, false, d)) { Nokta = yeni ? Renk.Turuncu : s ? Renk.Yesil : Renk.AlanKenar, Soluk = !s && !yeni };
            }).ToList());
            for (int i = 0; secim != null && i < liste.Liste.Items.Count; i++) if (((string[])((TabloSatiri)liste.Liste.Items[i]).Etiket)[0] == secim) { liste.Liste.SelectedIndex = i; break; }
            sekme.Sayi(1, l.Count.ToString());
            BaslikBilgi = agda + " cihaz ağda" + (Yeniler > 0 ? ", " + Yeniler + " yeni" : "");
        }

        void DenetciGuncelle()
        {
            if (sekme.Secili != 1 || karne == null) return;
            var c = Secili; var ic = new DenetciIcerik { Imza = "yok" };
            if (c == null) { ic.Baslik = "Cihaz seçin"; ic.Aciklama = "Adını, adresini ve ne zaman görüldüğünü burada görürsünüz."; denetci.Kur(ic); return; }
            DateTime son, ilk; Izleme.Zaman(c[5], out son); bool s = Simdi(son), yeni = c[6] == "y";
            ic.Imza = c[0] + c[2] + c[6] + islemde; ic.Baslik = CihazAdi(c); ic.Durum = s ? "Şu an ağda" : "Şu an ağda değil"; ic.DurumRenk = s ? Renk.YesilKoyu : Renk.Yazi2;
            if (yeni) ic.Not = new DenetciNotu { Baslik = "Yeni cihaz", Metin = "Kimin olduğunu biliyorsanız ad verin ya da tanıdık sayın.", Ikon = Ik.Uyari };
            ic.Bilgiler.Add(("IP adresi", c[1], null)); ic.Bilgiler.Add(("Donanım adresi", c[0], null)); if (c[3] != "") ic.Bilgiler.Add(("Bildirdiği ad", c[3], null));
            if (Izleme.Zaman(c[4], out ilk)) ic.Bilgiler.Add(("İlk görülme", Merkez.Kisa(ilk), null)); ic.Bilgiler.Add(("Son görülme", Merkez.Kisa(son), null));
            ic.Birincil = (c[2] == "" ? "Ad ver…" : "Adını değiştir…", Ik.Duzenle, () => Adlandir(c));
            if (yeni) ic.Ikincil = ("Tanıdık say", Ik.Tik, () => Degistir("tamam", c[0], ""));
            denetci.Kur(ic);
        }

        void Menu()
        {
            var c = Secili; if (c == null) return; var m = new AcilirMenu();
            m.Ekle(c[2] == "" ? "Ad ver…" : "Adını değiştir…", Ik.Duzenle, () => Adlandir(c)); if (c[6] == "y") m.Ekle("Tanıdık say", Ik.Tik, () => Degistir("tamam", c[0], ""));
            m.Ekle("IP adresini kopyala", Ik.Kopyala, () => Kopyala(c[1])); m.Ekle("Donanım adresini kopyala", Ik.Kopyala, () => Kopyala(c[0]));
            m.ImlecteGoster(this);
        }
        void Kopyala(string s) { try { Clipboard.SetText(s); alt.Mesaj("Kopyalandı: " + s); } catch { alt.Mesaj("Kopyalanamadı.", true); } }

        void Adlandir(string[] c)
        {
            if (islemde) return;
            var ad = Diyalog.Metin(Sahip, c[2] == "" ? "Cihaza ad ver" : "Cihazın adını değiştir", c[1] + ", " + c[0] + "\nÖrneğin: Modem, Canon yazıcı, Müdürün telefonu", c[2], "Kaydet");
            if (ad != null) Degistir("ad", c[0], ad.Trim());
        }
        void HepsiTanidik()
        {
            if (MK.Sor(Sahip, "Yeni cihazların hepsi tanıdık mı?", Yeniler + " yeni cihaz tanıdık sayılacak ve bir daha uyarılmayacak.\nTanımadığınız bir cihaz varsa önce ona bakın.", "Tanıdık say") == true) Degistir("tamam", "hepsi", "");
        }
        void Degistir(string islem, string mac, string ad)
        {
            islemde = true; Goster(); alt.Mesaj("Kaydediliyor…");
            Task.Run(() =>
            {
                string hata = null;
                try { var c = Baglanti.Gonder(yonetici.Ip, new Mesaj("RADAR_DEGISTIR") { ["islem"] = islem, ["mac"] = mac, ["ad"] = ad }, 10000); if (!c.Tamam) hata = Merkez.HataMetni(c["aciklama"]); }
                catch (Exception e) { hata = e.Message; }
                Ui(() => { islemde = false; Goster(); alt.Mesaj(hata == null ? "Kaydedildi." : "Kaydedilemedi: " + hata, hata != null); });
                if (hata == null) Oku();
            });
        }

        void RaporAc()
        {
            var secim = MK.Secim(Sahip, "Aylık rapor", "Hangi ayın raporu açılsın? Tarayıcıda açılır, oradan yazdırabilir ya da PDF kaydedebilirsiniz.",
                ("Bu ay", Izleme.AyAdi(DateTime.Today.ToString("yyyy-MM")), Ik.Takvim), ("Geçen ay", Izleme.AyAdi(DateTime.Today.AddMonths(-1).ToString("yyyy-MM")), Ik.Takvim));
            if (secim < 0) return;
            var ay = DateTime.Today.AddMonths(-secim).ToString("yyyy-MM"); islemde = true; Goster(); alt.Mesaj("Rapor hazırlanıyor…");
            Task.Run(() =>
            {
                string hata = "";
                try
                {
                    var k = Baglanti.Gonder(yonetici.Ip, new Mesaj("INTERNET_KARNE") { ["ay"] = ay }, 15000);
                    if (!k.Tamam) hata = Merkez.HataMetni(k["aciklama"]);
                    else Process.Start(new ProcessStartInfo(Izleme.RaporYaz(ay, Izleme.Satirlar(k.Veri))) { UseShellExecute = true });
                }
                catch (Exception ex) { hata = ex.Message; }
                Ui(() => { islemde = false; Goster(); alt.Mesaj(hata == "" ? "Rapor tarayıcıda açıldı." : "Rapor açılamadı: " + hata, hata != ""); });
            });
        }
        internal void OnizlemeSekme(int i) => sekme.Secili = i;
    }

    // ================================================================== Sorun bildirimleri
    /// <summary>Seçili bildirimin tamamı: not (uzunsa kayar), ekran görüntüsü, bilgisayarın durumu; altta sabit düğmeler.</summary>
    class SorunAyrinti : Panel
    {
        readonly Label baslik = Yazi.Etiket("", Tema.Pt.Baslik, true, Renk.Yazi, false), zaman = Yazi.Etiket("", Tema.Pt.Ikincil, false, Renk.Yazi2, false);
        readonly Panel govde = new Panel { AutoScroll = true, BackColor = Renk.Zemin }; readonly Control sarma;
        public readonly Buton Cozuldu = new Buton("Çözüldü…", Ik.Tik, ButonTuru.Birincil), Goruldu = new Buton("Görüldü", Ik.Goz, ButonTuru.Ikincil), Ac = new Buton("Görüntüyü aç", Ik.Ac, ButonTuru.Ikincil);
        Izleme.Sorun x; Image resim; PictureBox kutu;

        public SorunAyrinti()
        {
            BackColor = Renk.Zemin; SetStyle(ControlStyles.ResizeRedraw, true); baslik.AutoEllipsis = zaman.AutoEllipsis = true;
            sarma = InceKaydirma.Sar(govde); Ac.Click += (s, e) => ResimAc();
            Controls.AddRange(new Control[] { baslik, zaman, sarma, Cozuldu, Goruldu, Ac });
        }
        protected override void OnPaint(PaintEventArgs e) { base.OnPaint(e); using (var p = new Pen(Renk.Cizgi)) e.Graphics.DrawLine(p, 0, 0, 0, Height); }
        protected override void Dispose(bool d) { if (d) resim?.Dispose(); base.Dispose(d); }
        void ResimAc() { try { if (x?.Resim != "") Process.Start(new ProcessStartInfo(x.Resim) { UseShellExecute = true }); } catch { } }

        public void Kur(Izleme.Sorun yeni)
        {
            bool ayni = x != null && yeni != null && x.Dosya == yeni.Dosya && x.Zaman == yeni.Zaman && x.Resim == yeni.Resim; x = yeni;
            if (!ayni) { if (kutu != null) kutu.Image = null; resim?.Dispose(); resim = null; if (x != null && x.Resim != "") try { using (var fs = File.OpenRead(x.Resim)) using (var k = Image.FromStream(fs)) resim = new Bitmap(k); } catch { } }
            Yerles();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); if (sarma != null) Yerles(); }
        void Yerles()
        {
            int sol = Tema.S(18), g = Math.Max(Tema.S(80), Width - sol * 2), y = Tema.S(14);
            foreach (Control c in new Control[] { baslik, zaman, sarma, Cozuldu, Goruldu, Ac }) c.Visible = x != null;
            govde.SuspendLayout(); foreach (var c in govde.Controls.Cast<Control>().ToList()) { govde.Controls.Remove(c); c.Dispose(); } kutu = null; govde.AutoScrollPosition = Point.Empty;
            if (x == null) { govde.ResumeLayout(); return; }
            DateTime z; Izleme.Zaman(x.Zaman, out z);
            baslik.Text = x.Pc; baslik.SetBounds(sol, y, g, Tema.S(24)); zaman.Text = (z == DateTime.MinValue ? x.Zaman : z.ToString("d MMMM dddd HH:mm", Merkez.Tr)) + (x.Durum == "goruldu" ? ", görüldü bildirimi gitti" : ""); zaman.SetBounds(sol, baslik.Bottom, g, Tema.S(20));
            int altY = Height - Tema.S(14) - Cozuldu.Height;
            Cozuldu.Location = new Point(sol, altY); int bx = Cozuldu.Right + Tema.S(8); Goruldu.Visible = x.Durum != "goruldu"; if (x.Durum != "goruldu") { Goruldu.Location = new Point(bx, altY); bx = Goruldu.Right + Tema.S(8); }
            Ac.Visible = x.Resim != "" && bx + Ac.Width <= Width - Tema.S(8); Ac.Location = new Point(bx, altY);
            sarma.SetBounds(sol, zaman.Bottom + Tema.S(12), g + Tema.S(10), Math.Max(Tema.S(40), altY - Tema.S(12) - zaman.Bottom - Tema.S(12)));
            int gy = 0, gw = g - Tema.S(4);
            void Yaz(string s, Font f, Color r, int bosluk) { int h; using (var gr = CreateGraphics()) h = Tema.OlcYukseklik(gr, s, f, gw - Tema.S(4)) + Tema.S(4); var l = new CizPaneli { BackColor = Renk.Zemin, AccessibleName = s, AccessibleRole = AccessibleRole.StaticText, Bounds = new Rectangle(0, gy, gw, h) }; l.Ciz = q => Tema.YaziCiz(q, s, f, r, new RectangleF(0, 0, gw, h), StringAlignment.Near, StringAlignment.Near, false); govde.Controls.Add(l); gy += h + Tema.S(bosluk); }
            Yaz(x.Not.Trim() == "" ? "Not yazılmamış." : x.Not.Trim(), Tema.Yazi(Tema.Pt.Okuma), x.Not.Trim() == "" ? Renk.Yazi2 : Renk.Yazi, 12);
            if (resim != null)
            {
                kutu = new PictureBox { Image = resim, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Renk.Yuzey, Cursor = Cursors.Hand, AccessibleName = "Ekran görüntüsü, büyütmek için tıklayın", Bounds = new Rectangle(0, gy, gw, Math.Max(Tema.S(60), Math.Min(gw * resim.Height / Math.Max(1, resim.Width), Tema.S(420)))) };
                kutu.Click += (s, e) => ResimAc(); govde.Controls.Add(kutu); gy += kutu.Height + Tema.S(12);
            }
            else if (x.Resim != "") Yaz("Ekran görüntüsü açılamadı.", Tema.Yazi(Tema.Pt.Ikincil), Renk.TuruncuKoyu, 8);
            foreach (var (ad, deger) in new[] { ("Yazıcı", x.Yazici), ("Bilgisayar", x.Saglik), ("Windows kullanıcısı", x.Kullanici) }) if (deger != "") Yaz(ad + ": " + deger, Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi2, 2);
            govde.ResumeLayout(); Invalidate();
        }
    }

    class SorunlarForm : ModernForm, IUstluSayfa
    {
        readonly TabloKutusu liste; readonly SorunAyrinti ayrinti = new SorunAyrinti(); readonly BosDurum bos = new BosDurum();
        List<Izleme.Sorun> kayitlar = new List<Izleme.Sorun>();
        public Action Degisti; public Func<string, Pc> PcBul; public Action<string, int> Kaydet;
        public IEnumerable<Control> UstDenetimler => new Control[0];
        public string BaslikBilgi { get; private set; } = "";
        public event Action BaslikDegisti;

        public SorunlarForm() : base("Sorun bildirimleri", 880, 540)
        {
            SabitBoyut = true;
            liste = new TabloKutusu("Sorun bildirimleri", ("Bilgisayar", .27f), ("Not", .47f), ("Zaman", .26f));
            liste.Liste.SelectedIndexChanged += (s, e) => ayrinti.Kur(Secili);
            ayrinti.Cozuldu.Click += (s, e) => Cozuldu(); ayrinti.Goruldu.Click += (s, e) => Goruldu();
            bos.Kur(Ik.Sohbet, "Bekleyen sorun yok", "Öğretmenler saatin yanındaki Sem simgesinden \"Sorun bildir\" deyince burada görünür.", "", false);
            Icerik.Controls.AddRange(new Control[] { liste, ayrinti, bos });
            Icerik.Resize += (s, e) => Diz(); Yenile();
            Shown += (s, e) => Yenile();
        }
        static string Anahtar(Izleme.Sorun x) => x.Dosya + "|" + x.PcAd + "|" + x.Zaman;
        Izleme.Sorun Secili => liste.Secili == null ? null : kayitlar.FirstOrDefault(x => Anahtar(x) == (string)liste.Secili.Etiket);

        void Diz()
        {
            int w = Icerik.ClientSize.Width, h = Icerik.ClientSize.Height, pay = Merkez.Pay, dw = Math.Max(Tema.S(330), Math.Min(Tema.S(520), w * 46 / 100));
            bos.SetBounds(pay, 0, w - pay * 2, h); liste.SetBounds(pay, Tema.S(6), Math.Max(Tema.S(60), w - dw - pay - Tema.S(4)), Math.Max(Tema.S(60), h - Tema.S(12))); ayrinti.SetBounds(w - dw, 0, dw, h);
        }
        void Yenile()
        {
            kayitlar = Izleme.Sorunlar(); int yeni = kayitlar.Count(x => x.Durum != "goruldu");
            liste.Doldur(kayitlar.Select(x =>
            {
                DateTime z; Izleme.Zaman(x.Zaman, out z); bool g = x.Durum == "goruldu"; var not = x.Not.Trim().Replace("\r", " ").Replace("\n", " ");
                return new TabloSatiri(Anahtar(x), new Hucre(x.Pc, null, !g), not == "" ? "Yalnız ekran görüntüsü" : not, new Hucre(Merkez.Kisa(z), null, false, z)) { Nokta = g ? Renk.AlanKenar : Renk.Turuncu };
            }));
            bool var_ = kayitlar.Count > 0; liste.Visible = ayrinti.Visible = var_; bos.Visible = !var_;
            Diz(); if (var_) Merkez.IlkiniSec(liste); ayrinti.Kur(Secili);
            BaslikBilgi = !var_ ? "" : (yeni > 0 ? yeni + " yeni" : "") + (yeni > 0 && yeni < kayitlar.Count ? ", " : "") + (yeni < kayitlar.Count ? kayitlar.Count - yeni + " görüldü" : ""); BaslikDegisti?.Invoke();
        }
        void Goruldu()
        {
            var x = Secili; if (x == null) return;
            Izleme.SorunGoruldu(x); Izleme.SorunBildirimi(x, "goruldu", PcBul, Kaydet); Yenile(); Degisti?.Invoke();
        }
        void Cozuldu()
        {
            var x = Secili; if (x == null) return;
            if (MK.Sor(Sahip, "Sorun çözüldü mü?", x.Pc + " bilgisayarına \"çözüldü\" bildirimi gider. Bildirim ve ekran görüntüsü silinir; notu bilgisayarın sorun geçmişinde kalır.", "Çözüldü") != true) return;
            try { if (x.Dosya != "") File.Delete(x.Dosya); if (x.Resim != "") File.Delete(x.Resim); }
            catch (Exception ex) { if (File.Exists(x.Dosya)) { MK.Bilgi(Sahip, "Kaldırılamadı", ex.Message, true); return; } }
            Izleme.SorunBildirimi(x, "cozuldu", PcBul, Kaydet); Yenile(); Degisti?.Invoke();
        }
    }

    // ================================================================== Lisanslar
    /// <summary>Bilgisayarların Windows ve Office lisansları. Sorunlu, okunamayan ve kapalı bilgisayarlar ayrı sayılır.</summary>
    class LisansForm : ModernForm, IUstluSayfa
    {
        internal enum Hal { Bekliyor, Iyi, Sorun, Okunamadi, Yok, Kapali }
        readonly List<Pc> pcler; readonly TabloKutusu liste; readonly SonucBasligi sonuc = new SonucBasligi(); readonly BosDurum bos = new BosDurum(); readonly Buton yenile;
        readonly Dictionary<Pc, (string win, string off)> okunan = new Dictionary<Pc, (string, string)>(); int tur; bool okunuyor;
        public IEnumerable<Control> UstDenetimler => new Control[] { yenile };
        public string BaslikBilgi { get; private set; } = "";
        public event Action BaslikDegisti { add { } remove { } }

        public LisansForm(List<Pc> pcler) : base("Lisanslar", 880, 540)
        {
            SabitBoyut = true; this.pcler = pcler.OrderBy(p => p.Acik ? 0 : 1).ThenBy(p => p.Baslik, StringComparer.CurrentCultureIgnoreCase).ToList();
            yenile = Merkez.UstDugme("Yeniden oku", Ik.Yenile); yenile.Click += (s, e) => Oku();
            liste = new TabloKutusu("Lisanslar", ("Bilgisayar", .26f), ("Windows", .34f), ("Office", .4f)); liste.Liste.SelectionMode = SelectionMode.None;
            bos.Kur(Ik.Kalkan, "Açık bilgisayar yok", "Windows ve Office lisansları açık bilgisayarlardan okunur.", "", false);
            Icerik.Controls.AddRange(new Control[] { sonuc, liste, bos }); Icerik.Resize += (s, e) => Diz();
            bool acik = pcler.Any(p => p.Acik); bos.Visible = !acik; sonuc.Visible = liste.Visible = acik; yenile.Enabled = acik; Diz(); Ciz();
            Shown += (s, e) => Oku();
        }
        void Diz()
        {
            int w = Icerik.ClientSize.Width, h = Icerik.ClientSize.Height, pay = Merkez.Pay;
            bos.SetBounds(pay, 0, w - pay * 2, h); sonuc.SetBounds(pay, Tema.S(14), w - pay * 2, Tema.S(44));
            liste.SetBounds(pay, Tema.S(66), Math.Max(Tema.S(60), w - pay - Tema.S(4)), Math.Max(Tema.S(60), h - Tema.S(72)));
        }

        internal static Hal WindowsHali(string s) => s == null ? Hal.Bekliyor : s == "Etkin" ? Hal.Iyi : s == "" || s == "?" ? Hal.Okunamadi : Hal.Sorun;
        /// <summary>Office kurulu değilse bu bir sorun değildir.</summary>
        internal static Hal OfficeHali(string s) => s == null ? Hal.Bekliyor : s == "" || s == "?" ? Hal.Okunamadi : s == "Kurulu değil" ? Hal.Yok : s.StartsWith("Etkin (") || s == "Etkin" || s.Contains("hesapla etkin") ? Hal.Iyi : Hal.Sorun;
        static Hal Genel(Pc p, (string win, string off) o)
        {
            if (!p.Acik) return Hal.Kapali; var w = WindowsHali(o.win); var f = OfficeHali(o.off);
            return w == Hal.Bekliyor ? w : w == Hal.Sorun || f == Hal.Sorun ? Hal.Sorun : w == Hal.Okunamadi || f == Hal.Okunamadi ? Hal.Okunamadi : Hal.Iyi;
        }
        static Color RenkBul(Hal h) => h == Hal.Iyi ? Renk.Yesil : h == Hal.Sorun ? Renk.Hata : h == Hal.Okunamadi ? Renk.Turuncu : Renk.Yazi3;

        void Oku()
        {
            var acik = pcler.Where(p => p.Acik).ToList(); if (okunuyor || acik.Count == 0) return;
            okunuyor = true; yenile.Enabled = false; int no = ++tur; okunan.Clear(); Ciz();
            Task.Run(() =>
            {
                Parallel.ForEach(acik, p =>
                {
                    (string, string) o;
                    try { var c = Baglanti.Gonder(p.Ip, new Mesaj("ENVANTER"), 30000); o = c.Tamam ? (c["lisans"], c["office"]) : ("", ""); } catch { o = ("", ""); }
                    Ui(() => { if (no == tur) { okunan[p] = o; Ciz(); } });
                });
                Ui(() => { if (no == tur) { okunuyor = false; yenile.Enabled = true; Ciz(); } });
            });
        }
        void Ui(Action a) { try { if (!IsDisposed) BeginInvoke(a); } catch { } }

        void Ciz()
        {
            var l = pcler.Select(p => { okunan.TryGetValue(p, out var o); return (p, o, h: Genel(p, o)); }).ToList();
            Hucre H(Hal h, string s, Hal genel) => genel == Hal.Kapali ? new Hucre("", null, false, 9) : new Hucre(h == Hal.Bekliyor ? "Okunuyor…" : h == Hal.Okunamadi ? "Okunamadı" : s, h == Hal.Sorun ? Renk.HataKoyu : h == Hal.Okunamadi ? Renk.TuruncuKoyu : (Color?)null, h == Hal.Sorun, h == Hal.Sorun ? 0 : h == Hal.Okunamadi ? 1 : 2);
            liste.Doldur(l.Select(x => new TabloSatiri(x.p, x.p.Baslik + (x.h == Hal.Kapali ? " (kapalı)" : ""), H(WindowsHali(x.o.win), x.o.win, x.h), H(OfficeHali(x.o.off), x.o.off, x.h)) { Nokta = RenkBul(x.h), Soluk = x.h == Hal.Kapali }));
            int N(Hal h) => l.Count(x => x.h == h); int sorun = N(Hal.Sorun), okunamadi = N(Hal.Okunamadi), kapali = N(Hal.Kapali), iyi = N(Hal.Iyi);
            var ozet = string.Join(", ", new[] { (iyi, "sorunsuz"), (sorun, "sorunlu"), (okunamadi, "okunamadı"), (kapali, "kapalı") }.Where(x => x.Item1 > 0).Select(x => x.Item1 + " " + x.Item2));
            if (okunuyor || N(Hal.Bekliyor) > 0) sonuc.Kur("Lisanslar okunuyor", pcler.Count(p => p.Acik) + " bilgisayardan " + okunan.Count + " tanesi okundu.", 3);
            else if (sorun > 0) sonuc.Kur(sorun + " bilgisayarda lisans sorunu var", ozet + ".", 2);
            else if (iyi == 0) sonuc.Kur("Lisanslar okunamadı", ozet + ".", 1);
            else sonuc.Kur(okunamadi + kapali == 0 ? "Bütün lisanslar etkin" : "Okunan lisansların hepsi etkin", ozet + ".", okunamadi > 0 ? 1 : 0);
        }
    }
}
