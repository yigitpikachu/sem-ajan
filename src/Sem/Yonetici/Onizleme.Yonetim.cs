// Önizleme sahneleri: yönetim paneli (ana pencere, menü, tepsi paneli, bildirim). Sahte bilgisayarlar; gerçek veri yok.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using Sem.Ortak;
using Sem.Yonetici;

namespace Sem.Arayuz
{
    static partial class Onizleme
    {
        static partial void YonetimSahneleri(List<(string, Func<Bitmap>)> l)
        {
            l.Add(("01-ana-pencere-liste-denetci", () => AnaPencere(true, new[] { "IDARE-ELA" })));
            l.Add(("02-ana-pencere-izgara-secim", () => AnaPencere(false, new[] { "IDARE-ELA", "IDARE-SUMEYYE" })));
            l.Add(("03-ana-pencere-liste-coklu-secim", () => AnaPencere(true, new[] { "IDARE-ELA", "IDARE-SUMEYYE", "KURUCU" })));
            l.Add(("04-ana-pencere-liste-secimsiz-bildirim", () => AnaPencere(true, new string[0], "Duyuru gönderildi: 6 bilgisayara ulaştı.")));
            l.Add(("05-bilgisayar-sag-tik-menusu", SagTikMenusu));
            l.Add(("05b-yonetim-tepsi-menusu", () =>
            {
                using (var f = new AnaForm(false, null, onizleme: true))
                {
                    var m = f.YonetimTepsiMenusu();
                    m.Yerlestir();
                    m.OnizlemeUzerinde = 0;
                    return Pencere(m);
                }
            }));
            l.Add(("06-tepsi-paneli", () => Pencere(new TepsiPanel(6, 7, "17:00", 1, () => { }, () => { }, () => { }, () => { }, () => { }))));
            l.Add(("07-ana-pencere-dar-izgara", () => AnaPencere(false, new[] { "IDARE-ELA", "MUCAHIT", "MUDUR" }, null, 900, 640)));
            l.Add(("08-ana-pencere-dar-liste", () => AnaPencere(true, new[] { "IDARE-ELA" }, null, 860, 600)));
            ZorSahneler(l);
            l.Add(("08b-ana-pencere-kucuk-ekran", () => AnaPencere(true, new[] { "IDARE-SUMEYYE" }, null, 1072, 530)));
            RaporSahneleri(l);
            SaglikSahneleri(l);
            DiyalogSahneleri(l);
        }

        /// <summary>Sahte bilgisayarlar (B00'daki gibi).</summary>
        public static List<Pc> SahtePcler()
        {
            Func<string, string, string, string, bool, Pc> pc = (ad, gorunen, grup, ip, acik) =>
            {
                var p = new Pc { Ad = ad, GorunenAd = gorunen, Grup = grup, Ip = ip, Acik = acik };
                if (acik)
                {
                    p.SonDurum = new Mesaj("DURUM");
                    p.SonDurum["kapanma"] = "17:00"; p.SonDurum["acik_sure"] = (3 * 3600 + 12 * 60).ToString(); p.SonDurum["yazicilar"] = "Canon LBP;Microsoft Print to PDF";
                    p.SonGorulme = DateTime.Now;
                    p.Onizleme = SahteEkran(ad.GetHashCode());
                }
                else p.SonGorulme = DateTime.Today.AddDays(-1).AddHours(17).AddMinutes(2);
                return p;
            };
            Gruplar.Gecici(("ogretmen", "Öğretmenler"), ("ofis", "Ofis"), ("diger", "Diğer"));
            var l = new List<Pc>
            {
                pc("OGRETMEN", "Öğretmen", "ogretmen", "192.168.1.101", true),
                pc("OGRETMEN-MSI", "Öğretmen (MSI)", "ogretmen", "192.168.1.102", true),
                pc("IDARE-ELA", "İdare (Ela)", "ofis", "192.168.1.103", true),
                pc("IDARE-SUMEYYE", "İdare (Sümeyye)", "ofis", "192.168.1.104", true),
                pc("KURUCU", "Kurucu", "ofis", "192.168.1.105", false),
                pc("MUCAHIT", "Mücahit", "ofis", "192.168.1.106", true),
                pc("MUDUR", "Müdür", "ofis", "192.168.1.107", true),
            };
            l[3].SonDurum["saglik"] = "disk|Disk %92";
            return l;
        }

        /// <summary>Masaüstü gibi görünen sahte ekran görüntüsü (mavi zemin, iki pencere).</summary>
        static Bitmap SahteEkran(int tohum)
        {
            var b = new Bitmap(480, 270);
            using (var g = Graphics.FromImage(b))
            {
                Tema.Kaliteli(g);
                using (var br = new LinearGradientBrush(new Rectangle(0, 0, 480, 270), Color.FromArgb(0x9F, 0xC4, 0xDD), Color.FromArgb(0xCF, 0xDB, 0xE6), 45f)) g.FillRectangle(br, 0, 0, 480, 270);
                int k = Math.Abs(tohum % 40);
                Tema.Doldur(g, new RectangleF(60 + k, 50, 290, 150), 8, Color.FromArgb(215, 255, 255, 255));
                Tema.Doldur(g, new RectangleF(140 + k, 92, 270, 140), 8, Color.FromArgb(245, 255, 255, 255));
                using (var br = new SolidBrush(Color.FromArgb(150, 255, 255, 255))) g.FillRectangle(br, 0, 252, 480, 18);
            }
            return b;
        }

        static Bitmap AnaPencere(bool liste, string[] secili, string tost = null, int w = Olcu.AnaGenislik, int h = Olcu.AnaYukseklik, int sayfa = -1, Action<AnaForm> hazirla = null)
        {
            var f = AnaForm.OnizlemeKur(SahtePcler(), liste, secili, w, h, tost);
            if (sayfa >= 0) { f.OnizlemeSayfa(sayfa); hazirla?.Invoke(f); }
            return Pencere(f);
        }

        static Bitmap SagTikMenusu()
        {
            var f = AnaForm.OnizlemeKur(SahtePcler(), true, new[] { "IDARE-ELA" }, Olcu.AnaGenislik, Olcu.AnaYukseklik, null);
            var m = f.OnizlemeMenu();
            m.Yerlestir();
            var alt = m.OnizlemeAltMenu(out var alan);
            int pay = 24, x = m.Width - Tema.S(4), y = alan.Top - Tema.S(5);
            var bmp = new Bitmap(x + alt.Width + pay * 2, Math.Max(m.Height, y + alt.Height) + pay * 2);
            using (var g = Graphics.FromImage(bmp))
            using (var ana = Pencere(m, 0))
            using (var altResim = Pencere(alt, 0))
            {
                g.Clear(Arka);
                g.DrawImageUnscaled(ana, pay, pay);
                g.DrawImageUnscaled(altResim, pay + x, pay + y);
            }
            f.Dispose();
            return bmp;
        }
    }
}

namespace Sem.Yonetici
{
    public partial class AnaForm
    {
        bool onizlemeModu;

        /// <summary>Önizleme: pencereyi sahte bilgisayarlarla, gösterilmeden kurar.</summary>
        internal static AnaForm OnizlemeKur(List<Pc> pcListe, bool listeGorunum, string[] secili, int w, int h, string tost)
        {
            var f = new AnaForm(false, null, onizleme: true);
            f.ClientSize = new Size(Sem.Arayuz.Tema.S(w), Sem.Arayuz.Tema.S(h));
            lock (f.pcKilit) { f.pcler.Clear(); f.pcler.AddRange(pcListe); }
            f.ayarlar.Liste = listeGorunum; f.ayarlar.Onizleme = true;
            f.OzellikleriUygula();
            f.menuSaglik.Rozet = "1"; f.menuSaglik.RozetUyari = true; f.menuRapor.Rozet = "3";
            f.ListeyiCiz();
            f.secimDegisiyor = true;
            foreach (var ad in secili) if (f.kartlar.TryGetValue(ad, out var k)) k.Secili = true;
            f.secimDegisiyor = false;
            f.SecimGuncelle();
            f.PerformLayout();
            f.Yerlestir();
            if (tost != null) f.Tost(tost);
            if (f.tostAnim.Enabled) { f.tostAnim.Stop(); f.tost.Top = f.TostHedefY(); }
            return f;
        }

        internal Sem.Arayuz.AcilirMenu OnizlemeMenu() => DigerMenu();
        internal PolisVakfiForm OnizlemePolis => PolisSayfasi;
        internal void OnizlemeSayfa(int i) { SayfaGoster(i); PerformLayout(); Yerlestir(); }
    }
}
