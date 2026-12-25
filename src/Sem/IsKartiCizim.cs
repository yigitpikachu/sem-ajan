// Masaüstü kartının ölçüsü ve çizimi. Pencereden bağımsızdır: önizleme de aynı kodu kullanır.
// Yazılar GDI+ ile çizilir (alfa 254): Windows'un yazı motoru saydam resimde harflerin saydamlığını bozar.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Linq;
using Sem.Arayuz;
using Sem.Mantik;

namespace Sem.Ajan
{
    /// <summary>Kartta gösterilecekler.</summary>
    class KartVerisi
    {
        public List<(IsKaydi Is, DateTime Gun)> Yakin = new List<(IsKaydi, DateTime)>(), Ileri = new List<(IsKaydi, DateTime)>();
        public int Gecen, Yaklasan;
        public DateTime Bugun = DateTime.Today;
        /// <summary>Yönetimin gönderdiği iş varken kart kapatılamaz.</summary>
        public bool Kapanir = true;
        public bool Koyu;

        public static KartVerisi Kur(List<IsKaydi> l, (int Gecen, int Yaklasan) rapor, bool kapanir, bool koyu) => new KartVerisi
        {
            Yakin = IsMantik.Yaklasanlar(l, DateTime.Today), Ileri = IsMantik.Ileridekiler(l, DateTime.Today),
            Gecen = rapor.Gecen, Yaklasan = rapor.Yaklasan, Kapanir = kapanir, Koyu = koyu
        };
    }

    enum KartBolge { Yok, Govde, Ac, Ekle, Isaret, GeriAl, Kapat }

    /// <summary>Kartın anlık hâli ve son çizimde oluşan tıklama bölgeleri (kart köşesine göre).</summary>
    class KartHali
    {
        public bool Genis, FareUstunde;
        public int Kaydirma, KaydirmaSiniri;
        public (KartBolge Tur, string Id) Uzerinde;
        /// <summary>İşaretlenmiş, henüz kaydedilmemiş işler: "Geri al" bu sürede çalışır.</summary>
        public HashSet<string> Isaretli = new HashSet<string>();
        public readonly List<(RectangleF Alan, KartBolge Tur, string Id)> Bolgeler = new List<(RectangleF, KartBolge, string)>();
    }

    static class IsKartiCizim
    {
        public const int EnCok = 5;
        /// <summary>Resmin kart dışında kalan kenarı (gölge ve kapat düğmesi).</summary>
        public static int Pay => Tema.S(14);
        public static int TamGenislik => Tema.S(300);
        const int UstH = 46, SatirH = 46, RaporH = 34, AltH = 38, AyH = 30, IleriH = 32, KapaliH = 52, Bosluk = 6;
        static readonly CultureInfo Tr = new CultureInfo("tr-TR");

        /// <summary>Masaüstü kartlarının renkleri.</summary>
        internal class Palet
        {
            public Color Zemin, Kenar, Yazi, Yazi2, Cizgi, Halka, Uzerinde, Vurgu, Hata, Turuncu;
            // Yazı renkleri 254 alfa: Tema.YaziCiz bunları GDI+ ile çizer
            static Color Y(Color c) => Color.FromArgb(254, c);
            static Color R(int x) => Color.FromArgb(x >> 16 & 255, x >> 8 & 255, x & 255);
            public static readonly Palet Acik = new Palet { Zemin = Color.FromArgb(250, 255, 255, 255), Kenar = Color.FromArgb(28, 0, 0, 0), Yazi = Y(Renk.Yazi), Yazi2 = Y(Renk.Yazi2), Cizgi = Renk.Cizgi, Halka = Renk.AlanKenar, Uzerinde = Renk.Hover, Vurgu = Y(Renk.Vurgu), Hata = Y(Renk.HataKoyu), Turuncu = Y(Renk.TuruncuKoyu) };
            public static readonly Palet Koyu = new Palet { Zemin = Color.FromArgb(248, 32, 34, 38), Kenar = Color.FromArgb(34, 255, 255, 255), Yazi = Y(Renk.KoyuYazi), Yazi2 = Y(Renk.KoyuYazi2), Cizgi = R(0x36393E), Halka = R(0x6B7179), Uzerinde = R(0x2D3035), Vurgu = Y(R(0x6CBBE8)), Hata = Y(R(0xFF8F87)), Turuncu = Y(R(0xF0B45C)) };
        }

        /// <summary>Yaklaşan iş yok ve daraltılmış: tek satırlık küçük hâl.</summary>
        static bool Kucuk(KartVerisi v, KartHali d) => v.Yakin.Count == 0 && !Genis(v, d);
        static bool Acilir(KartVerisi v) => v.Ileri.Count > 0 || v.Yakin.Count > EnCok;
        static bool Genis(KartVerisi v, KartHali d) => d.Genis && Acilir(v);
        static bool RaporVar(KartVerisi v) => v.Gecen + v.Yaklasan > 0;
        static string RaporMetni(KartVerisi v) =>
            v.Gecen > 0 && v.Yaklasan > 0 ? v.Gecen + " raporun süresi doldu, " + v.Yaklasan + " yaklaşıyor" : v.Gecen > 0 ? v.Gecen + " raporun süresi doldu" : v.Yaklasan + " raporun süresi yaklaşıyor";
        static string AltMetni(KartVerisi v)
        {
            int gizli = Math.Max(0, v.Yakin.Count - EnCok);
            return gizli > 0 ? gizli + " iş daha" + (v.Ileri.Count > 0 ? ", ileri tarihli " + v.Ileri.Count : "") : "İleri tarihli " + v.Ileri.Count + " iş";
        }

        static IEnumerable<IGrouping<DateTime, (IsKaydi Is, DateTime Gun)>> Aylar(KartVerisi v) => v.Ileri.GroupBy(x => new DateTime(x.Gun.Year, x.Gun.Month, 1));

        static int Icerik(KartVerisi v, bool genis)
        {
            int h = Tema.S(SatirH) * (genis ? v.Yakin.Count : Math.Min(EnCok, v.Yakin.Count));
            if (genis) h += Aylar(v).Count() * Tema.S(AyH) + v.Ileri.Count * Tema.S(IleriH);
            return h;
        }

        /// <summary>Kartın boyu (gölgesiz). enCokYukseklik: ekranda kalan yer; sığmayan işler tekerlekle kayar.</summary>
        public static Size Olc(KartVerisi v, KartHali d, int enCokYukseklik)
        {
            bool genis = Genis(v, d);
            if (Kucuk(v, d))
            {
                d.Kaydirma = d.KaydirmaSiniri = 0;
                return new Size(Tema.S(AltSatir(v) != "" ? 284 : 204), Tema.S(AltSatir(v) != "" ? KapaliH : 44));
            }
            int sabit = Tema.S(UstH) + (RaporVar(v) ? Tema.S(RaporH) : 0) + (Acilir(v) ? Tema.S(AltH) : Tema.S(Bosluk));
            int ic = Icerik(v, genis), gorunen = Math.Min(ic, Math.Max(Tema.S(SatirH), Math.Min(Tema.S(400), enCokYukseklik - sabit)));
            d.KaydirmaSiniri = ic - gorunen; d.Kaydirma = Math.Max(0, Math.Min(d.Kaydirma, d.KaydirmaSiniri));
            return new Size(TamGenislik, sabit + gorunen);
        }

        /// <summary>Küçük hâlin ikinci satırı: süresi dolan rapor, yoksa sıradaki iş.</summary>
        static string AltSatir(KartVerisi v) =>
            v.Gecen > 0 ? v.Gecen + " raporun süresi doldu" : RaporVar(v) ? RaporMetni(v) : v.Ileri.Count > 0 ? v.Ileri[0].Gun.ToString("d MMM", Tr) + ": " + v.Ileri[0].Is.Ad : "";

        /// <summary>Kartı verilen boyda çizer (açılırken ara boylar da gelir: içerik kırpılır). Resim her kenarda <see cref="Pay"/> kadar geniştir.</summary>
        public static Bitmap Ciz(KartVerisi v, KartHali d, Size boy)
        {
            int pay = Pay; var p = v.Koyu ? Palet.Koyu : Palet.Acik;
            var bmp = new Bitmap(boy.Width + pay * 2, boy.Height + pay * 2, PixelFormat.Format32bppArgb);
            d.Bolgeler.Clear();
            using (var g = Graphics.FromImage(bmp))
            {
                float yaricap = Zemin(g, boy, p, v.Koyu); var kutu = new RectangleF(0, 0, boy.Width, boy.Height);
                var durum = g.Save();
                using (var yol = Tema.Yuvarlak(kutu, yaricap)) g.SetClip(yol, CombineMode.Intersect);
                d.Bolgeler.Add((kutu, KartBolge.Govde, ""));
                if (Kucuk(v, d)) KucukCiz(g, v, d, p, boy); else TamCiz(g, v, d, p, boy);
                g.Restore(durum);
                Kenar(g, boy, p, yaricap);
                if (d.FareUstunde && v.Kapanir) d.Bolgeler.Add((KapatCiz(g, d.Uzerinde.Tur == KartBolge.Kapat), KartBolge.Kapat, ""));
            }
            return bmp;
        }

        // Masaüstü kartlarının ortak parçaları (Yapılacaklar ve Notlar)
        /// <summary>Çizimi hazırlar; gölgeyi ve zemini çizer. Köşe yarıçapını döndürür.</summary>
        internal static float Zemin(Graphics g, Size boy, Palet p, bool koyu)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.TranslateTransform(Pay, Pay);
            float yaricap = Math.Min(Tema.S(20), boy.Height / 2f);
            for (float i = Tema.S(20), adim = i / 20; i > 0.01f; i -= adim)
                using (var yol = Tema.Yuvarlak(new RectangleF(-i / 2f, -i / 2f + Tema.S(3), boy.Width + i, boy.Height + i), yaricap + i / 2f))
                using (var b = new SolidBrush(Color.FromArgb(koyu ? 7 : 3, 0, 0, 0))) g.FillPath(b, yol);
            using (var yol = Tema.Yuvarlak(new RectangleF(0, 0, boy.Width, boy.Height), yaricap)) using (var b = new SolidBrush(p.Zemin)) g.FillPath(b, yol);
            return yaricap;
        }
        internal static void Kenar(Graphics g, Size boy, Palet p, float yaricap)
        {
            using (var yol = Tema.Yuvarlak(new RectangleF(.5f, .5f, boy.Width - 1, boy.Height - 1), yaricap)) using (var k = new Pen(p.Kenar, 1f)) g.DrawPath(k, yol);
        }

        static void KucukCiz(Graphics g, KartVerisi v, KartHali d, Palet p, Size boy)
        {
            var alt = AltSatir(v); bool acilir = Acilir(v), uyari = v.Gecen > 0;
            if (acilir) d.Bolgeler.Add((new RectangleF(0, 0, boy.Width, boy.Height), KartBolge.Ac, ""));
            float cap = Tema.S(24), x = Tema.S(14);
            var daire = new RectangleF(x, (boy.Height - cap) / 2f, cap, cap);
            using (var b = new SolidBrush(Color.FromArgb(v.Koyu ? 44 : 26, uyari ? p.Hata : p.Vurgu))) g.FillEllipse(b, daire);
            Tema.Ikon(g, uyari ? Ik.Belge : Ik.Tik, daire, 14, uyari ? p.Hata : p.Vurgu, 2.2f);
            float yx = daire.Right + Tema.S(10), yg = boy.Width - yx - Tema.S(acilir ? 64 : 42);
            var baslik = v.Ileri.Count == 0 && !RaporVar(v) ? "Yapılacak iş yok" : "Yaklaşan iş yok";
            if (alt == "") Yaz(g, baslik, Tema.YaziKalin(Tema.Pt.Govde), p.Yazi, new RectangleF(yx, 0, yg, boy.Height));
            else
            {
                Yaz(g, baslik, Tema.YaziKalin(Tema.Pt.Govde), p.Yazi, new RectangleF(yx, Tema.S(8), yg, Tema.S(18)));
                Yaz(g, alt, Tema.Yazi(Tema.Pt.Ikincil), uyari ? p.Hata : p.Yazi2, new RectangleF(yx, Tema.S(26), yg, Tema.S(17)));
            }
            EkleCiz(g, d, p, boy.Width - Tema.S(acilir ? 60 : 38), boy.Height / 2f);
            if (acilir) Tema.Ikon(g, Ik.AsagiOk, new RectangleF(boy.Width - Tema.S(32), 0, Tema.S(18), boy.Height), 14, d.Uzerinde.Tur == KartBolge.Ac ? p.Yazi : p.Yazi2, 2f);
        }

        static void TamCiz(Graphics g, KartVerisi v, KartHali d, Palet p, Size boy)
        {
            bool genis = Genis(v, d); int x = Tema.S(18), sag = boy.Width - x;
            Yaz(g, "Yapılacaklar", Tema.YaziKalin(Tema.Pt.Baslik), p.Yazi, new RectangleF(x, Tema.S(4), Tema.S(180), Tema.S(UstH - 4)));
            EkleCiz(g, d, p, sag - Tema.S(24), Tema.S(4) + Tema.S(UstH - 4) / 2f); sag -= Tema.S(34);
            if (v.Yakin.Count > 0) Yaz(g, v.Yakin.Count.ToString(), Tema.YaziKalin(Tema.Pt.Buyuk), p.Vurgu, new RectangleF(sag - Tema.S(60), Tema.S(4), Tema.S(60), Tema.S(UstH - 4)), StringAlignment.Far);
            else Yaz(g, "Yaklaşan iş yok", Tema.Yazi(Tema.Pt.Ikincil), p.Yazi2, new RectangleF(sag - Tema.S(110), Tema.S(4), Tema.S(110), Tema.S(UstH - 4)), StringAlignment.Far);

            sag += Tema.S(34);

            // Alt bölüm sabit durur; ortadaki işler kayar
            int alt = boy.Height - (Acilir(v) ? Tema.S(AltH) : Tema.S(Bosluk)), icAlt = alt - (RaporVar(v) ? Tema.S(RaporH) : 0), icUst = Tema.S(UstH);
            var icerik = new RectangleF(0, icUst, boy.Width, Math.Max(0, icAlt - icUst));
            var durum = g.Save(); g.SetClip(icerik, CombineMode.Intersect);
            int y = icUst - (genis ? d.Kaydirma : 0);
            foreach (var (k, gun) in genis ? v.Yakin : v.Yakin.Take(EnCok)) { IsSatiri(g, v, d, p, k, gun, x, sag, y, icerik, y > icUst - d.Kaydirma); y += Tema.S(SatirH); }
            if (genis)
                foreach (var ay in Aylar(v))
                {
                    if (y > Tema.S(UstH) - d.Kaydirma) Cizgi(g, p, x, sag, y);
                    Yaz(g, ay.Key.ToString(ay.Key.Year == v.Bugun.Year ? "MMMM" : "MMMM yyyy", Tr), Tema.YaziKalin(Tema.Pt.Ikincil), p.Yazi2, new RectangleF(x, y + Tema.S(4), sag - x, Tema.S(AyH - 4)));
                    y += Tema.S(AyH);
                    foreach (var (k, gun) in ay)
                    {
                        Yaz(g, gun.Day.ToString(), Tema.YaziKalin(Tema.Pt.Govde), p.Vurgu, new RectangleF(x, y, Tema.S(20), Tema.S(IleriH)), StringAlignment.Center);
                        Yaz(g, k.Ad, Tema.Yazi(Tema.Pt.Govde), p.Yazi, new RectangleF(x + Tema.S(30), y, sag - x - Tema.S(30 + 60), Tema.S(IleriH)));
                        Yaz(g, IsMantik.KisaKalan(gun, v.Bugun), Tema.Yazi(Tema.Pt.Ikincil), p.Yazi2, new RectangleF(sag - Tema.S(56), y, Tema.S(56), Tema.S(IleriH)), StringAlignment.Far);
                        y += Tema.S(IleriH);
                    }
                }
            g.Restore(durum);
            if (genis && d.KaydirmaSiniri > 0 && icerik.Height > 0)
            {
                float oran = icerik.Height / (icerik.Height + d.KaydirmaSiniri), boyu = Math.Max(Tema.S(24), icerik.Height * oran), yol = icerik.Height - boyu;
                Tema.Doldur(g, new RectangleF(boy.Width - Tema.S(7), icerik.Y + yol * d.Kaydirma / d.KaydirmaSiniri, Tema.S(3), boyu), Tema.S(1.5f), Color.FromArgb(v.Koyu ? 90 : 60, p.Yazi));
            }

            if (RaporVar(v))
            {
                if (v.Yakin.Count > 0 || genis) Cizgi(g, p, x, sag, icAlt);
                var renk = v.Gecen > 0 ? p.Hata : p.Turuncu;
                Tema.Ikon(g, Ik.Belge, new RectangleF(x, icAlt, Tema.S(20), Tema.S(RaporH)), 15, renk, 1.8f);
                Yaz(g, RaporMetni(v), Tema.Yazi(Tema.Pt.Ikincil), renk, new RectangleF(x + Tema.S(30), icAlt, sag - x - Tema.S(30), Tema.S(RaporH)));
            }
            if (!Acilir(v)) return;
            var ac = new RectangleF(0, alt, boy.Width, boy.Height - alt); d.Bolgeler.Add((ac, KartBolge.Ac, ""));
            if (d.Uzerinde.Tur == KartBolge.Ac) using (var b = new SolidBrush(p.Uzerinde)) g.FillRectangle(b, ac);
            Cizgi(g, p, 0, boy.Width, alt);
            Yaz(g, genis ? "Daralt" : AltMetni(v), Tema.Yazi(Tema.Pt.Ikincil), p.Yazi2, new RectangleF(x, alt, sag - x - Tema.S(24), Tema.S(AltH)));
            Tema.Ikon(g, genis ? Ik.Yukari : Ik.AsagiOk, new RectangleF(sag - Tema.S(16), alt, Tema.S(16), Tema.S(AltH)), 14, p.Yazi2, 2f);
        }

        static void IsSatiri(Graphics g, KartVerisi v, KartHali d, Palet p, IsKaydi k, DateTime gun, int x, int sag, int y, RectangleF icerik, bool cizgi)
        {
            int h = Tema.S(SatirH), yx = x + Tema.S(30); bool isaretli = d.Isaretli.Contains(k.Id);
            if (cizgi) Cizgi(g, p, yx, sag, y);
            var halka = new RectangleF(x + .5f, y + (h - Tema.S(20)) / 2f, Tema.S(20) - 1, Tema.S(20) - 1);
            var dokunma = RectangleF.Intersect(new RectangleF(0, y, yx, h), icerik);
            if (!dokunma.IsEmpty) d.Bolgeler.Add((dokunma, isaretli ? KartBolge.GeriAl : KartBolge.Isaret, k.Id));
            bool uzerinde = d.Uzerinde.Id == k.Id && d.Uzerinde.Tur == KartBolge.Isaret;
            if (isaretli) { using (var b = new SolidBrush(Renk.Mavi)) g.FillEllipse(b, halka); Tema.Ikon(g, Ik.Tik, halka, 13, Color.White, 2.6f); }
            else
            {
                using (var c = new Pen(uzerinde ? Renk.Mavi : p.Halka, Tema.S(1.5f))) g.DrawEllipse(c, halka);
                if (uzerinde) Tema.Ikon(g, Ik.Tik, halka, 13, Renk.Mavi, 2.4f);
            }
            float gen = sag - yx - (isaretli ? Tema.S(56) : 0);
            var ad = new RectangleF(yx, y + Tema.S(6), gen, Tema.S(18));
            Yaz(g, k.Ad, Tema.Yazi(Tema.Pt.Govde), isaretli ? p.Yazi2 : p.Yazi, ad);
            double kalan = (gun - v.Bugun).TotalDays;
            Yaz(g, isaretli ? "Yapıldı" : IsMantik.Kalan(gun, v.Bugun) + (k.Gonderilen ? " · yönetimden" : ""), Tema.Yazi(Tema.Pt.Ikincil), isaretli ? p.Yazi2 : kalan < 0 ? p.Hata : kalan <= 1 ? p.Turuncu : p.Yazi2, new RectangleF(yx, y + Tema.S(24), gen, Tema.S(16)));
            if (!isaretli) return;
            var geri = new RectangleF(sag - Tema.S(52), y, Tema.S(52), h);
            Yaz(g, "Geri al", Tema.YaziKalin(Tema.Pt.Ikincil), p.Vurgu, geri, StringAlignment.Far);
            var gt = RectangleF.Intersect(geri, icerik); if (!gt.IsEmpty) d.Bolgeler.Add((gt, KartBolge.GeriAl, k.Id));
        }

        static void EkleCiz(Graphics g, KartHali d, Palet p, float x, float orta) => d.Bolgeler.Add((EkleCiz(g, p, x, orta, d.Uzerinde.Tur == KartBolge.Ekle), KartBolge.Ekle, ""));
        /// <summary>Yuvarlak "+" düğmesi, sol kenarı x'te. Tıklama alanını döndürür.</summary>
        internal static RectangleF EkleCiz(Graphics g, Palet p, float x, float orta, bool ust)
        {
            var r = new RectangleF(x, orta - Tema.S(12), Tema.S(24), Tema.S(24));
            using (var b = new SolidBrush(ust ? Renk.Mavi : p.Uzerinde)) g.FillEllipse(b, r);
            Tema.Ikon(g, Ik.Ekle, r, 14, ust ? Color.White : p.Vurgu, 2.2f);
            return RectangleF.Inflate(r, Tema.S(3), Tema.S(3));
        }

        /// <summary>Fare kartın üstündeyken sol üst köşede kapat düğmesi. Tıklama alanını döndürür.</summary>
        internal static RectangleF KapatCiz(Graphics g, bool ust)
        {
            var r = new RectangleF(-Tema.S(6), -Tema.S(6), Tema.S(22), Tema.S(22));
            using (var b = new SolidBrush(ust ? Color.FromArgb(255, 90, 96, 104) : Color.FromArgb(255, 118, 124, 132))) g.FillEllipse(b, r);
            Tema.Ikon(g, Ik.Kapat, r, 12, Color.White, 2.4f);
            return r;
        }

        internal static void Cizgi(Graphics g, Palet p, float x1, float x2, float y) { using (var b = new SolidBrush(p.Cizgi)) g.FillRectangle(b, x1, y, x2 - x1, 1); }
        static void Yaz(Graphics g, string s, Font f, Color c, RectangleF r, StringAlignment hiza = StringAlignment.Near) => Tema.YaziCiz(g, s, f, c, r, hiza);
    }
}
