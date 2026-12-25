// ============================================================================================================
// Sem arayüz tasarım dili ("Masa"). Bütün pencereler bu dosyadaki ölçü, renk ve yazıları kullanır; pencereye özel değer yok.
// Kararların nedeni ve kullanım kuralları: DESIGN.md
//
// RENK (Renk.*)   Zemin/Yuzey beyaz · YanMenu #F4F6F8 · Alan (pasif düğme, rozet zemini) · Cizgi / CizgiKoyu (kenarlık) ·
//                 AlanKenar (yazı alanı kenarı) · Hover · Secili (yan menü) · VurguZemin (seçili satır) · Yazi / Yazi2 / Yazi3
//                 Mavi #1C8FD0 = yalnız birincil düğme, açık anahtar ve seçim işareti dolgusu
//                 Vurgu #0B66A3 = mavi yazı, bağlantı, odak halkası, seçili satır çubuğu
//                 Koyu görünümün karşılıkları RenkTakimi.Koyu içinde. Renk.X her çizimde okunur; static alanda saklanmaz. Seçim: Gorunus.cs
//                 Durum: Yesil / Turuncu / Hata nokta ve dolgu içindir; yazıda ...Koyu karşılığı kullanılır (YaziCiz kendisi çevirir).
// YAZI            Tema.Yazi(pt) / Tema.YaziKalin(pt). 11 px rozet ve tuş · 12 px ikincil · 13 px gövde · 15 px başlık.
//                 Yazı ile zemin arasında en az 4,5:1 karşıtlık vardır (birincil düğmedeki beyaz yazı dışında: 3,5:1, yarı kalın).
// ÖLÇÜ (Olcu.*)   Düğme 32 (kompakt 28) · menü satırı 30 · liste satırı 34 · üst çubuk 52 · yan menü 204 · ayrıntı paneli 296 ·
//                 köşe 6 (kart 8). Hepsi Tema.S(...) ile ölçeklenir.
// İKON            Ikonlar.cs, çizgi ikon: Tema.Ikon(g, Ik.X, alan, px, renk).
// DENETİMLER      Kontroller.cs. Hepsi OdakliDenetim'den gelir: Tab ile gezilir, odak halkası çizer, klavyeyle çalışır.
// ÖNİZLEME        tools/onizleme.ps1 (görüntü), tools/davranis.ps1 (işlev).
// ============================================================================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Sem.Arayuz
{
    /// <summary>Bir görünümün (açık ya da koyu) bütün renkleri. Yeni renk buraya iki değeriyle eklenir.</summary>
    public sealed class RenkTakimi
    {
        static Color R(int rgb) => Color.FromArgb(rgb >> 16 & 255, rgb >> 8 & 255, rgb & 255);
        public bool KoyuMu;
        public Color Mavi, Vurgu, VurguZemin, Yesil, YesilKoyu, YesilZemin, Turuncu, TuruncuKoyu, TuruncuZemin, Hata, HataKoyu, HataZemin, HataKutu, Pembe, PembeKoyu,
            Zemin, Yuzey, YanMenu, GrafikMor, Alan, Cizgi, CizgiKoyu, AlanKenar, Hover, Basili, Secili, HoverSaydam, SeciliSaydam, PencereKenari, Yazi, Yazi2, Yazi3;

        // Zemin ile Yuzey burada aynı beyazdır ama ayrı değer sayılır (Color.White adlı renktir): görünüm değişince her biri kendi karşılığını bulur.
        public static readonly RenkTakimi Acik = new RenkTakimi
        {
            Mavi = R(0x1C8FD0), Vurgu = R(0x0B66A3), VurguZemin = R(0xE5F0F8),
            Yesil = R(0x2E9E52), YesilKoyu = R(0x1E7E3E), YesilZemin = R(0xE7F4EA),
            Turuncu = R(0xD98200), TuruncuKoyu = R(0x935600), TuruncuZemin = R(0xFDF3E0),
            Hata = R(0xC62F28), HataKoyu = R(0xB3261E), HataZemin = R(0xFCEBEA), HataKutu = R(0xFAEEED),
            Pembe = R(0xDE007A), PembeKoyu = R(0xBA0066), GrafikMor = R(0x7B5CB8),
            Zemin = Color.White, Yuzey = R(0xFFFFFF), YanMenu = R(0xF4F6F8), Alan = R(0xEFF2F5), Hover = R(0xEFF2F5), Basili = R(0xE3E7EC), Secili = R(0xE2E7EC),
            Cizgi = R(0xE4E7EB), CizgiKoyu = R(0xD0D5DB), AlanKenar = R(0xB9C1CA), PencereKenari = R(0xBABEC4),
            HoverSaydam = Color.FromArgb(16, 16, 40, 64), SeciliSaydam = Color.FromArgb(30, 16, 40, 64),
            Yazi = R(0x1A1D21), Yazi2 = R(0x535A64), Yazi3 = R(0x69717C),
        };

        // Saf siyah yok: yan menü en koyu, sayfa biraz açık, üstünde duran yüzey (alan, düğme, menü, kart) daha açık. Masaüstü kartlarıyla aynı aile.
        // Dolgu mavisi açık temadakinden koyudur (parlamaz, beyaz yazı 4,5:1); yazıdaki mavi kartlardaki açık mavidir.
        public static readonly RenkTakimi Koyu = new RenkTakimi
        {
            KoyuMu = true,
            Mavi = R(0x2476AD), Vurgu = R(0x6CBBE8), VurguZemin = R(0x223A4C),
            Yesil = R(0x46A866), YesilKoyu = R(0x74CB90), YesilZemin = R(0x1F3628),
            Turuncu = R(0xD9952F), TuruncuKoyu = R(0xF0B45C), TuruncuZemin = R(0x3A301F),
            Hata = R(0xE0584F), HataKoyu = R(0xFF8F87), HataZemin = R(0x432A2A), HataKutu = R(0x352628),
            Pembe = R(0xF05BA6), PembeKoyu = R(0xD94A92), GrafikMor = R(0xA78EDC),
            Zemin = R(0x1E2023), Yuzey = R(0x27292D), YanMenu = R(0x191B1D), Alan = R(0x2B2E33), Hover = R(0x2B2E33), Basili = R(0x373B41), Secili = R(0x33373D),
            Cizgi = R(0x34373C), CizgiKoyu = R(0x474B52), AlanKenar = R(0x6E747D), PencereKenari = R(0x43464C),
            HoverSaydam = Color.FromArgb(18, 255, 255, 255), SeciliSaydam = Color.FromArgb(32, 255, 255, 255),
            Yazi = R(0xECEEF0), Yazi2 = R(0xB3B8BF), Yazi3 = R(0x979DA6),
        };
    }

    /// <summary>Geçerli görünümün renkleri. Değerler <see cref="RenkTakimi"/> içindedir; görünümü <see cref="Gorunus"/> seçer.</summary>
    public static class Renk
    {
        static Color R(int rgb) => Color.FromArgb(rgb >> 16 & 255, rgb >> 8 & 255, rgb & 255);
        static volatile RenkTakimi t = RenkTakimi.Acik;
        internal static RenkTakimi Takim { get => t; set => t = value; }
        public static bool KoyuMu => t.KoyuMu;

        /// <summary>Dışarı verilen resim (pano, yazdırma) görünüm koyuyken de açık renklerle çizilir.</summary>
        internal static void AcikCiz(Action ciz) { var eski = t; t = RenkTakimi.Acik; try { ciz(); } finally { t = eski; } }

        /// <summary>Birincil düğme, açık anahtar, seçim işareti dolgusu. Yazıda kullanılmaz (Vurgu kullanılır).</summary>
        public static Color Mavi => t.Mavi;
        /// <summary>Mavi yazı, bağlantı, odak halkası, seçili satır çubuğu.</summary>
        public static Color Vurgu => t.Vurgu;
        public static Color MaviKoyu => t.Vurgu;
        /// <summary>Seçili satır ve mavi rozet zemini.</summary>
        public static Color VurguZemin => t.VurguZemin;

        // Durum: sade adlı olanı nokta ve dolgu, "Koyu" ekli olanı yazı (koyu görünümde açık tonudur), Zemin olanı uyarı satırı ve rozet
        public static Color Yesil => t.Yesil;
        public static Color YesilKoyu => t.YesilKoyu;
        public static Color YesilZemin => t.YesilZemin;
        public static Color Turuncu => t.Turuncu;
        public static Color TuruncuKoyu => t.TuruncuKoyu;
        public static Color TuruncuZemin => t.TuruncuZemin;
        public static Color Hata => t.Hata;
        public static Color HataKoyu => t.HataKoyu;
        public static Color HataZemin => t.HataZemin;
        /// <summary>Birkaç satırlık hata kutusunun zemini (daha hafif).</summary>
        public static Color HataKutu => t.HataKutu;

        // Logo renkleri: yalnız logoda ve grup noktalarında
        public static Color Pembe => t.Pembe;
        public static Color PembeKoyu => t.PembeKoyu;

        // Zemin ve yüzeyler
        /// <summary>Sayfa zemini.</summary>
        public static Color Zemin => t.Zemin;
        /// <summary>Sayfanın üstünde duran yüzey: yazı alanı, düğme, menü, kart.</summary>
        public static Color Yuzey => t.Yuzey;
        public static Color YanMenu => t.YanMenu;
        /// <summary>Grafikte ikinci çizgi (durum bildirmez; kırmızı, turuncu, yeşil uyarıya ayrılmıştır).</summary>
        public static Color GrafikMor => t.GrafikMor;
        /// <summary>Pasif düğme, rozet, tuş ve boş görüntü zemini.</summary>
        public static Color Alan => t.Alan;
        /// <summary>Ayraç çizgisi.</summary>
        public static Color Cizgi => t.Cizgi;
        /// <summary>Düğme ve kart kenarı.</summary>
        public static Color CizgiKoyu => t.CizgiKoyu;
        /// <summary>Yazı alanı ve işaret kutusu kenarı.</summary>
        public static Color AlanKenar => t.AlanKenar;
        public static Color Hover => t.Hover;
        public static Color Basili => t.Basili;
        /// <summary>Yan menüde seçili öğe.</summary>
        public static Color Secili => t.Secili;
        /// <summary>Saydam üzerine gelme / basılı rengi (renkli zeminlerde).</summary>
        public static Color HoverSaydam => t.HoverSaydam;
        public static Color SeciliSaydam => t.SeciliSaydam;
        public static Color PencereKenari => t.PencereKenari;
        /// <summary>Her görünümde koyu kalan yüzey (uzak ekran, bilgi hapı) ve üstündeki yazı.</summary>
        public static readonly Color Koyu = R(0x18191B), KoyuCubuk = R(0x232528), KoyuYazi = R(0xF2F3F5), KoyuYazi2 = R(0xA9ADB3);
        /// <summary>Diğer programların üstünde duran koyu bilgi hapı: açıkta yazı rengi, koyuda ondan ayrılan bir gri.</summary>
        public static Color HapZemin => t.KoyuMu ? R(0x34383E) : t.Yazi;

        // Yazı
        public static Color Yazi => t.Yazi;
        public static Color Yazi2 => t.Yazi2;
        public static Color Yazi3 => t.Yazi3;

        /// <summary>Durum rengi yazıda kullanılacaksa okunur karşılığı.</summary>
        public static Color Metin(Color c) => c == Mavi ? Vurgu : c == Yesil ? YesilKoyu : c == Turuncu ? TuruncuKoyu : c == Hata ? HataKoyu : c;
        /// <summary>Üstünde beyaz yazı ya da simge duran renkli dolgu (düğme). Koyu görünümde durum renkleri açık olduğundan koyultulur.</summary>
        public static Color Dolgu(Color c) => !t.KoyuMu || c == t.Mavi ? c : Karistir(c, Color.Black, c == t.Hata ? 0.2 : 0.34);

        public static Color Acik(Color c, int alfa) => Color.FromArgb(alfa, c);
        public static Color Karistir(Color a, Color b, double t) =>
            Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        /// <summary>Rengin zemin üstündeki saydam hâlinin opak karşılığı (ör. %13 yeşil hap zemini).</summary>
        public static Color Ton(Color c, double oran) => t.KoyuMu ? Karistir(t.Zemin, c, Math.Min(1, oran * 1.5)) : Karistir(Color.White, c, oran);
        /// <summary>Siyah gölge; koyu zeminde görünsün diye güçlenir.</summary>
        public static Color Golge(int alfa) => Color.FromArgb(t.KoyuMu ? Math.Min(255, alfa * 3) : alfa, 0, 0, 0);
        /// <summary>Yüzen yüzeyin ince kenarı: açıkta saydam siyah, koyuda saydam beyaz.</summary>
        public static Color InceKenar(int alfa) => t.KoyuMu ? Color.FromArgb(Math.Min(255, alfa), 255, 255, 255) : Color.FromArgb(alfa, 0, 0, 0);
    }

    /// <summary>Ortak ölçüler (96 DPI piksel; kullanırken Tema.S ile ölçekleyin).</summary>
    public static class Olcu
    {
        public const int Buton = 28, ButonKucuk = 26, Satir = 28, ListeSatiri = 32, AracCubugu = 46, YanMenu = 184, Denetci = 272,
            AnaGenislik = 1040, AnaYukseklik = 620, Yaricap = 7, KartYaricap = 10, BuyukYaricap = 12, Ikon = 16, IkonKucuk = 13;
    }

    public static class Tema
    {
        public static readonly float Olcek;
        static readonly string yaziAilesi, kalinAilesi, iriAilesi;
        static readonly bool kalinStil;
        static readonly float yaziKat = 1f;

        /// <summary>Hazır yazı boyutları (punto).</summary>
        public static class Pt { public const float Etiket = 8.25f, Ikincil = 9f, Govde = 9.75f, Baslik = 11.25f, Buyuk = 14f;
            /// <summary>Herkesin kullandığı gönderme/alma pencerelerinde biraz büyük gövde (14 px) ve ince pencere başlığı (22 px).</summary>
            public const float Okuma = 10.5f, Iri = 16.5f; }

        static Tema()
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) Olcek = Math.Max(1f, g.DpiX / 96f);
            // Önizleme (Onizleme.cs): SEM_ONIZLEME_OLCEK=2 ile 2x keskin görüntü; yazılar da aynı katla büyür
            if (Environment.GetEnvironmentVariable("SEM_ONIZLEME") == "1" && float.TryParse(Environment.GetEnvironmentVariable("SEM_ONIZLEME_OLCEK"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ok) && ok >= 1)
            { yaziKat = ok / Olcek; Olcek = ok; }
            var mevcut = new HashSet<string>(FontFamily.Families.Select(f => f.Name));
            if (mevcut.Contains("Segoe UI Variable Text"))
            { yaziAilesi = "Segoe UI Variable Text"; kalinAilesi = mevcut.Contains("Segoe UI Variable Text Semibold") ? "Segoe UI Variable Text Semibold" : null; }
            else if (mevcut.Contains("Segoe UI"))
            { yaziAilesi = "Segoe UI"; kalinAilesi = mevcut.Contains("Segoe UI Semibold") ? "Segoe UI Semibold" : null; }
            else
            {
                yaziAilesi = new[] { "Inter", "DejaVu Sans" }.FirstOrDefault(mevcut.Contains) ?? FontFamily.GenericSansSerif.Name;
                kalinAilesi = yaziAilesi == "Inter" && mevcut.Contains("Inter SemiBold") ? "Inter SemiBold" : null;
            }
            kalinStil = kalinAilesi == null;
            if (kalinStil) kalinAilesi = yaziAilesi;
            iriAilesi = mevcut.Contains("Segoe UI Semilight") ? "Segoe UI Semilight" : yaziAilesi;
        }

        public static int S(float x) => (int)Math.Round(x * Olcek);
        public static Size S(int w, int h) => new Size(S(w), S(h));
        public static Point P(int x, int y) => new Point(S(x), S(y));
        public static Padding Pd(int l, int t, int r, int b) => new Padding(S(l), S(t), S(r), S(b));

        /// <summary>Yazı ölçeği: bütün arayüz bu birkaç boyutu kullanır (11, 12, 13, 15 px). 14 punto ve üstü olduğu gibi kalır.</summary>
        public static float Basamak(float boyut)
        {
            if (boyut == Pt.Okuma) return boyut;
            if (boyut < 8.75f) return Pt.Etiket;
            if (boyut < 9.5f) return Pt.Ikincil;
            if (boyut < 11f) return Pt.Govde;
            if (boyut < 14f) return Pt.Baslik;
            return boyut;
        }

        static readonly Dictionary<string, Font> yaziOnbellek = new Dictionary<string, Font>();

        /// <summary>Yazı tipi; boyut punto cinsinden. Önbellekten gelir: çağıran Dispose ETMEMELİ.</summary>
        public static Font Yazi(float boyut, FontStyle stil = FontStyle.Regular)
        {
            if ((stil & FontStyle.Bold) != 0) return YaziKalin(boyut);
            return Onbellek(yaziAilesi, Basamak(boyut), stil);
        }
        /// <summary>Vurgulu yazı (yarı kalın). Önbellekten gelir, Dispose edilmez.</summary>
        public static Font YaziKalin(float boyut) => Onbellek(kalinAilesi, Basamak(boyut), kalinStil ? FontStyle.Bold : FontStyle.Regular);

        /// <summary>İri ve ince pencere başlığı (Sem Paylaş). Önbellekten gelir, Dispose edilmez.</summary>
        public static Font YaziIri(float boyut) => Onbellek(iriAilesi, boyut, FontStyle.Regular);

        static Font Onbellek(string aile, float boyut, FontStyle stil)
        {
            var k = aile + "|" + boyut + "|" + (int)stil;
            lock (yaziOnbellek)
            {
                if (!yaziOnbellek.TryGetValue(k, out var f)) yaziOnbellek[k] = f = new Font(aile, boyut * yaziKat, stil);
                return f;
            }
        }

        public static GraphicsPath Yuvarlak(RectangleF r, float yaricap)
        {
            var p = new GraphicsPath();
            float d = Math.Min(yaricap * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Kaliteli(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        }

        /// <summary>Yuvarlak dolgu (+ isteğe bağlı ince kenar).</summary>
        public static void Doldur(Graphics g, RectangleF r, float yaricap, Color dolgu, Color? cizgi = null)
        {
            using (var p = Yuvarlak(r, yaricap))
            {
                if (dolgu.A > 0) using (var b = new SolidBrush(dolgu)) g.FillPath(b, p);
                if (cizgi != null) using (var pen = new Pen(cizgi.Value, 1f)) g.DrawPath(pen, p);
            }
        }

        /// <summary>Kart: düz dolgu, ince kenar. golge: tek, çok hafif alt gölge (yalnız yüzen yüzeyler).</summary>
        public static void Kart(Graphics g, Rectangle r, float yaricap, Color dolgu, Color? cizgi = null, bool golge = true)
        {
            if (golge)
                using (var gp = Yuvarlak(new RectangleF(r.X, r.Y + S(1), r.Width, r.Height), yaricap))
                using (var b = new SolidBrush(Renk.Golge(10))) g.FillPath(b, gp);
            Doldur(g, r, yaricap, dolgu, cizgi);
        }

        /// <summary>Yüzen yüzey (menü, işlem çubuğu, bildirim): tek yumuşak gölge + belirgin ince kenar. yukselti 0..1 gölgeyi biraz büyütür.</summary>
        public static void YuzenKart(Graphics g, RectangleF r, float yaricap, Color dolgu, float yukselti, Color? cizgi = null)
        {
            int kat = 4;
            for (int i = kat; i >= 1; i--)
            {
                var gr = RectangleF.Inflate(new RectangleF(r.X, r.Y + S(2 + yukselti * 2), r.Width, r.Height), i * 0.8f, i * 0.8f);
                using (var gp = Yuvarlak(gr, yaricap + i))
                using (var b = new SolidBrush(Renk.Golge(5))) g.FillPath(b, gp);
            }
            Doldur(g, r, yaricap, dolgu, cizgi ?? Renk.InceKenar(31));
        }

        /// <summary>Vektör ikon (eski çağrılar): boyut punto; ikon kutusu ≈ boyut × 1.33 piksel.</summary>
        public static void IkonCiz(Graphics g, string ikon, float boyut, Color renk, RectangleF alan) =>
            Vektor.Ciz(g, ikon, alan, (float)Math.Round(boyut * 4f / 3f * Olcek), renk);

        /// <summary>Vektör ikon: px tasarım pikseli (16 standart, 13 küçük), ölçeklenir.</summary>
        public static void Ikon(Graphics g, string ikon, RectangleF alan, float px, Color renk, float kalinlik = 1.6f) =>
            Vektor.Ciz(g, ikon, alan, S(px), renk, kalinlik);

        /// <summary>Durum noktası (7 px): açık yeşil, uyarı turuncu, kapalı gri. halka: seçili satırda beyaz halka.</summary>
        public static void Nokta(Graphics g, float cx, float cy, Color renk, float cap = 7, Color? halka = null)
        {
            float d = S(cap);
            if (halka != null) using (var b = new SolidBrush(halka.Value)) g.FillEllipse(b, cx - d / 2 - S(2), cy - d / 2 - S(2), d + S(4), d + S(4));
            using (var b = new SolidBrush(renk)) g.FillEllipse(b, cx - d / 2, cy - d / 2, d, d);
        }

        /// <summary>Renkli zeminli kare ikon (bildirim, boş durum, seçenek kartı): 32 px, köşe 8.</summary>
        public static void IkonKare(Graphics g, RectangleF r, string ikon, Color ton)
        {
            Doldur(g, r, S(Olcu.Yaricap), Renk.Ton(ton, 0.12));
            Vektor.Ciz(g, ikon, r, (float)Math.Round(Math.Min(r.Width, r.Height) / 2f), Renk.Metin(ton));
        }

        /// <summary>Renkli hap (ör. "RAM", "Kontrol"): x,y sol üst; genişliği döndürür.</summary>
        public static float Hap(Graphics g, string metin, float x, float y, Color ton, float yukseklik = 20)
        {
            var f = YaziKalin(Pt.Etiket);
            float w = Olc(g, metin, f) + S(16), h = S(yukseklik);
            Doldur(g, new RectangleF(x, y, w, h), S(4), Renk.Ton(ton, 0.12));
            var yazi = Renk.Metin(ton);
            YaziCiz(g, metin, f, yazi != ton ? yazi : Renk.KoyuMu ? Renk.Karistir(ton, Color.White, 0.35) : ton.GetBrightness() > 0.35f ? Renk.Karistir(ton, Color.Black, 0.35) : yazi, new RectangleF(x, y, w, h), StringAlignment.Center);
            return w;
        }

        /// <summary>İnce ilerleme çubuğu (4 px).</summary>
        public static void Ilerleme(Graphics g, RectangleF r, float oran, Color? renk = null)
        {
            Doldur(g, r, r.Height / 2, Renk.Alan);
            if (oran > 0) Doldur(g, new RectangleF(r.X, r.Y, Math.Max(r.Height, r.Width * Math.Min(1, oran)), r.Height), r.Height / 2, renk ?? Renk.Mavi);
        }

        /// <summary>Seçili liste satırı: açık mavi zemin, solda 3 px vurgu çubuğu. Yazı renkleri değişmez.</summary>
        public static void SeciliSatir(Graphics g, RectangleF r)
        {
            Doldur(g, r, S(4), Renk.VurguZemin);
            Doldur(g, new RectangleF(r.X, r.Y + S(2), S(3), r.Height - S(4)), S(1.5f), Renk.Vurgu);
        }

        /// <summary>Klavye odağı halkası (2 px, vurgu rengi). Dolgulu düğmede içeride beyaz ince çizgiyle ayrılır.</summary>
        public static void OdakCiz(Graphics g, RectangleF r, float yaricap, bool dolgulu = false)
        {
            float k = Math.Max(2, S(2));
            var d = RectangleF.Inflate(r, -k / 2f, -k / 2f);
            using (var p = Yuvarlak(d, Math.Max(1, yaricap - k / 2f))) using (var pen = new Pen(Renk.Vurgu, k)) g.DrawPath(pen, p);
            if (!dolgulu) return;
            var ic = RectangleF.Inflate(r, -k - 0.5f, -k - 0.5f);
            using (var p = Yuvarlak(ic, Math.Max(1, yaricap - k))) using (var pen = new Pen(Color.White, 1f)) g.DrawPath(pen, p);
        }

        /// <summary>İşaret kutusu (16 px).</summary>
        public static void IsaretKutusu(Graphics g, RectangleF r, bool secili, bool etkin = true)
        {
            if (secili) { Doldur(g, r, S(4), etkin ? Renk.Mavi : Renk.AlanKenar); Ikon(g, Ik.Tik, r, 12, Color.White, 2.4f); }
            else Doldur(g, new RectangleF(r.X + .5f, r.Y + .5f, r.Width - 1, r.Height - 1), S(4), etkin ? Renk.Yuzey : Renk.Alan, Renk.AlanKenar);
        }

        /// <summary>Uzun dosya adını uzantısı ve sonu görünecek şekilde ortadan kısaltır: "etkinlik-fotoğ…kasım.jpg".</summary>
        public static string OrtadanKisalt(Graphics g, string metin, Font f, float genislik, int son = 10)
        {
            metin = metin ?? "";
            if (Olc(g, metin, f) <= genislik) return metin;
            son = Math.Min(metin.Length / 2, son);
            var kuyruk = metin.Substring(metin.Length - son);
            int az = 1, cok = metin.Length - son;
            while (az < cok) { int n = (az + cok + 1) / 2; if (Olc(g, metin.Substring(0, n).TrimEnd() + "…" + kuyruk, f) <= genislik) az = n; else cok = n - 1; }
            return metin.Substring(0, az).TrimEnd() + "…" + kuyruk;
        }

        /// <summary>Yatay ince ayraç çizgisi.</summary>
        public static void Ayrac(Graphics g, float x1, float x2, float y)
        {
            // Tam piksel satırı doldurulur: kalemle çizilen çizgi, piksel kaydırma açıkken bir üst satıra düşüyordu
            using (var b = new SolidBrush(Renk.Cizgi)) g.FillRectangle(b, (int)x1, (int)y, (int)x2 - (int)x1, 1);
        }

        /// <summary>Anahtar-değer satırları (denetçi paneli): solda gri anahtar, sağda değer. Kullanılan yüksekliği döndürür.</summary>
        public static float AnahtarDeger(Graphics g, RectangleF alan, IEnumerable<(string anahtar, string deger, Color? renk)> satirlar, float anahtarGen = 0)
        {
            var fa = Yazi(Pt.Ikincil + 0.4f); var fd = Yazi(Pt.Ikincil + 0.4f);
            var l = satirlar.ToList();
            if (anahtarGen <= 0) anahtarGen = l.Count == 0 ? 0 : l.Max(s => Olc(g, s.anahtar, fa)) + S(14);
            float y = alan.Y, h = S(22);
            foreach (var s in l)
            {
                YaziCiz(g, s.anahtar, fa, Renk.Yazi2, new RectangleF(alan.X, y, anahtarGen, h));
                YaziCiz(g, s.deger, fd, s.renk ?? Renk.Yazi, new RectangleF(alan.X + anahtarGen, y, alan.Width - anahtarGen, h));
                y += h + S(2);
            }
            return y - alan.Y;
        }

        /// <summary>
        /// Yazı çizer. Tek satır ve dikey ortalı yazı, büyük harf yüksekliğinin ortası alanın ortasına gelecek şekilde (optik) yerleşir;
        /// düğme, çip ve satırlarda ikonla aynı orta çizgide durur. uzunuBol: satıra sığmayan boşluksuz yazı (internet adresi) harften bölünür.
        /// </summary>
        public static void YaziCiz(Graphics g, string metin, Font f, Color renk, RectangleF alan,
            StringAlignment yatay = StringAlignment.Near, StringAlignment dikey = StringAlignment.Center, bool tekSatir = true, bool uzunuBol = false)
        {
            metin = metin ?? "";
            if (metin == "") return;
            renk = Renk.Metin(renk);
            if (tekSatir && dikey == StringAlignment.Center)
            {
                var (ust, satir) = OptikUst(g, f, alan.Y + alan.Height / 2f);
                alan = new RectangleF(alan.X, ust, alan.Width, satir);
                dikey = StringAlignment.Near;
            }
            // Opak renkte Windows'un kendi yazı motoru (ClearType). Yarı saydam renkte TextRenderer saydamlığı yok saydığı için GDI+.
            if (renk.A == 255 && !Mono)
            {
                var b = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping | TextFormatFlags.PreserveGraphicsTranslateTransform;
                b |= yatay == StringAlignment.Center ? TextFormatFlags.HorizontalCenter : yatay == StringAlignment.Far ? TextFormatFlags.Right : TextFormatFlags.Left;
                b |= dikey == StringAlignment.Center ? TextFormatFlags.VerticalCenter : dikey == StringAlignment.Far ? TextFormatFlags.Bottom : TextFormatFlags.Top;
                b |= tekSatir ? TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis : TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis;
                if (tekSatir) b |= TextFormatFlags.NoClipping;
                else if (uzunuBol) b |= TextFormatFlags.TextBoxControl;
                TextRenderer.DrawText(g, metin, f, Rectangle.Round(alan), renk, b);
                return;
            }
            // Mono (önizleme) tek satırda "…" ile kısaltmaz: Windows'taki gibi sığmayan yazı elle kısaltılır
            if (Mono && tekSatir && alan.Width > 0 && Olc(g, metin, f) > alan.Width + 0.5f)
            {
                int n = metin.Length;
                while (n > 1 && Olc(g, metin.Substring(0, n).TrimEnd() + "…", f) > alan.Width) n--;
                metin = metin.Substring(0, n).TrimEnd() + "…";
            }
            var eski = g.TextRenderingHint;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (var br = new SolidBrush(renk))
            using (var sf = new StringFormat(StringFormat.GenericTypographic) { Alignment = yatay, LineAlignment = dikey, Trimming = StringTrimming.EllipsisCharacter })
            {
                sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
                if (tekSatir) sf.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
                var kirp = g.Save();
                if (!tekSatir) g.IntersectClip(alan);
                g.DrawString(metin, f, br, alan, sf);
                g.Restore(kirp);
            }
            g.TextRenderingHint = eski;
        }

        /// <summary>Tek satır yazının üst kenarı ve satır yüksekliği: büyük harf yüksekliğinin ortası <paramref name="orta"/>'ya gelir.</summary>
        public static (float ust, float satir) OptikUst(Graphics g, Font f, float orta)
        {
            var fam = f.FontFamily; var st = f.Style;
            float em = fam.GetEmHeight(st);
            float px = f.SizeInPoints * g.DpiY / 72f;
            float yukari = fam.GetCellAscent(st) * px / em, asagi = fam.GetCellDescent(st) * px / em;
            float buyukHarf = px * 0.70f;          // Segoe UI ve Inter: büyük harf ≈ 0.70 em
            float taban = orta + buyukHarf / 2f;   // taban çizgisi
            return ((float)Math.Round(taban - yukari), (float)Math.Ceiling(yukari + asagi) + 1);
        }

        /// <summary>Ortak boş durum: ortada yuvarlak zeminli simge, kısa başlık ve tek satır açıklama.</summary>
        public static void BosCiz(Graphics g, Rectangle alan, string ikon, string baslik, string alt)
        {
            Kaliteli(g);
            int cap = S(44);
            float y = alan.Y + Math.Max(S(24), alan.Height * 0.36f - S(56));
            var daire = new RectangleF(alan.X + (alan.Width - cap) / 2f, y, cap, cap);
            Doldur(g, daire, S(Olcu.KartYaricap), Renk.Alan);
            Ikon(g, ikon, daire, 20, Renk.Yazi3);
            YaziCiz(g, baslik, YaziKalin(Pt.Govde), Renk.Yazi, new RectangleF(alan.X + S(16), daire.Bottom + S(12), alan.Width - S(32), S(22)), StringAlignment.Center);
            if (!string.IsNullOrEmpty(alt))
                YaziCiz(g, alt, Yazi(Pt.Ikincil), Renk.Yazi2, new RectangleF(alan.X + S(32), daire.Bottom + S(36), alan.Width - S(64), S(40)), StringAlignment.Center, StringAlignment.Near, false);
        }

        /// <summary>Yazının genişliği; YaziCiz ile aynı motorla ölçülür.</summary>
        public static float Olc(Graphics g, string metin, Font f) =>
            Mono ? g.MeasureString(metin ?? "", f, int.MaxValue, StringFormat.GenericTypographic).Width
                 : TextRenderer.MeasureText(g, metin ?? "", f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;

        /// <summary>Çok satırlı yazının verilen genişlikteki yüksekliği (YaziCiz ile aynı motor).</summary>
        public static int OlcYukseklik(Graphics g, string metin, Font f, int genislik, bool uzunuBol = false) =>
            string.IsNullOrEmpty(metin) ? 0 : Mono ? (int)Math.Ceiling(g.MeasureString(metin, f, genislik, StringFormat.GenericTypographic).Height)
                 : TextRenderer.MeasureText(g, metin, f, new Size(genislik, int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.WordBreak | (uzunuBol ? TextFormatFlags.TextBoxControl : 0)).Height;

        public static readonly bool Mono = Type.GetType("Mono.Runtime") != null;

        static readonly System.Reflection.FieldInfo monoGorunur = typeof(Control).GetField("is_visible", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        static readonly System.Reflection.MethodInfo netGorunur = typeof(Control).GetMethod("GetState", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null, new[] { typeof(int) }, null);
        /// <summary>Denetimin kendi Visible değeri: üst pencere henüz gösterilmemiş olsa da (Visible o zaman hep false döner).</summary>
        public static bool KendiGorunur(Control c)
        {
            try { return monoGorunur != null ? (bool)monoGorunur.GetValue(c) : netGorunur != null ? (bool)netGorunur.Invoke(c, new object[] { 0x2 }) : c.Visible; }
            catch { return c.Visible; }
        }

        // ---------------------------------------------------------------- Windows 11 pencere süsleri
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);

        public static bool Win11 => Environment.OSVersion.Platform == PlatformID.Win32NT && Environment.OSVersion.Version.Major >= 10 && Environment.OSVersion.Version.Build >= 22000;

        /// <summary>Pencere açık ve etkin sayılır ama ekrana çıkmaz (DWMWA_CLOAK). İlk çizim bitene kadar beyaz görünmesin diye kullanılır.</summary>
        public static bool Perdele(IntPtr h, bool perdeli)
        {
            if (Mono) return false;
            try { int v = perdeli ? 1 : 0; return DwmSetWindowAttribute(h, 13, ref v, 4) == 0; } catch { return false; }
        }

        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref DwmKenar m);
        [StructLayout(LayoutKind.Sequential)] struct DwmKenar { public int Sol, Sag, Ust, Alt; }

        /// <summary>
        /// Kenarlıksız pencereye Windows'un yumuşak gölgesini verir (Windows 10 ve 11; Claude / Windows 11 pencereleri gibi):
        /// çerçeve çizimi açılır ve 1 piksel içeri uzatılır. Başarısızsa false (pencere eskisi gibi kalır).
        /// </summary>
        public static bool YumusakGolge(IntPtr h)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT || Environment.OSVersion.Version.Major < 10) return false;
            try
            {
                int v = 2; // DWMWA_NCRENDERING_POLICY = DWMNCRP_ENABLED
                DwmSetWindowAttribute(h, 2, ref v, 4);
                var m = new DwmKenar { Sol = 1, Sag = 1, Ust = 1, Alt = 1 };
                return DwmExtendFrameIntoClientArea(h, ref m) == 0;
            }
            catch { return false; }
        }

        public static bool KoseleriYuvarla(IntPtr h)
        {
            if (!Win11) return false;
            try { int v = 2; return DwmSetWindowAttribute(h, 33, ref v, 4) == 0; } catch { return false; }
        }

        // GDI+ bir yolu Region'a çevirirken karşılıklı köşeleri farklı yuvarlayabilir.
        // Çizginin dış sınırını piksel merkezlerinde hesaplayıp dört köşeye yansıt.
        internal static Region PencereBolgesi(Size boyut)
        {
            int w = boyut.Width, h = boyut.Height;
            int r = Math.Min(S(Olcu.Yaricap), (Math.Min(w, h) - 1) / 2);
            var bolge = new Region(new Rectangle(0, r, w, h - 2 * r));
            for (int y = 0; y < r; y++)
            {
                int x = (int)Math.Ceiling(r - Math.Sqrt((r + 0.5) * (r + 0.5) - (r - y) * (r - y)));
                bolge.Union(new Rectangle(x, y, w - 2 * x, 1));
                bolge.Union(new Rectangle(x, h - y - 1, w - 2 * x, 1));
            }
            return bolge;
        }

        // Ana pencerenin DWM gölgesi ve köşeleri. Çerçeveyi kendimiz çizdiğimizde
        // Windows'un ikinci bir kenar çizmesini önle. Windows 10'da köşeleri bölgeyle kes.
        internal static void AcilirCerceveKur(Control c)
        {
            bool sistemKosesi = false;
            void BolgeyiAyarla()
            {
                if (!c.IsHandleCreated || sistemKosesi || c is Form f && !f.TopLevel ||
                    c.ClientSize.Width < 2 || c.ClientSize.Height < 2) return;
                c.Region = PencereBolgesi(c.ClientSize);
            }
            c.HandleCreated += (s, e) =>
            {
                if (c is Form f && !f.TopLevel) { c.Region = null; return; }
                KoyuCerceve(c.Handle);
                sistemKosesi = KoseleriYuvarla(c.Handle);
                YumusakGolge(c.Handle);
                if (sistemKosesi)
                {
                    c.Region = null;
                    int yok = -2; // DWMWA_BORDER_COLOR = DWMWA_COLOR_NONE
                    DwmSetWindowAttribute(c.Handle, 34, ref yok, 4);
                }
                else BolgeyiAyarla();
            };
            c.ClientSizeChanged += (s, e) => BolgeyiAyarla();
        }

        internal static void PencereKenari(Graphics g, Size boyut, bool yuvarlak = true)
        {
            int w = boyut.Width, h = boyut.Height;
            if (w < 2 || h < 2) return;
            var durum = g.Save();
            try
            {
                // HighQuality yarım piksel kaydırır: 0'daki çizgi kırpılırken w-1 ve h-1 iki piksele yayılır.
                g.PixelOffsetMode = PixelOffsetMode.None;
                g.SmoothingMode = yuvarlak ? SmoothingMode.AntiAlias : SmoothingMode.None;
                using (var pen = new Pen(Renk.PencereKenari))
                {
                    if (yuvarlak)
                        using (var p = Yuvarlak(new RectangleF(0, 0, w - 1, h - 1), S(Olcu.Yaricap))) g.DrawPath(pen, p);
                    else g.DrawRectangle(pen, 0, 0, w - 1, h - 1);
                }
            }
            finally { g.Restore(durum); }
        }

        /// <summary>Kenarlıksız, boyutlandırılabilir pencerede kenara yakın noktayı boyutlandırma koduna çevirir (WM_NCHITTEST).</summary>
        public static int KenarBul(Form f, Point ekran, int sonuc, int k)
        {
            if (sonuc != 1 /* HTCLIENT */ || f.WindowState != FormWindowState.Normal) return sonuc;
            var p = f.PointToClient(ekran); int w = f.ClientSize.Width, h = f.ClientSize.Height;
            bool sol = p.X < k, sag = p.X >= w - k, ust = p.Y < k, alt = p.Y >= h - k;
            int c = k * 4;
            bool solK = p.X < c, sagK = p.X >= w - c, ustK = p.Y < c, altK = p.Y >= h - c;
            if ((ust || sol) && ustK && solK) return 13; if ((ust || sag) && ustK && sagK) return 14;
            if ((alt || sol) && altK && solK) return 16; if ((alt || sag) && altK && sagK) return 17;
            if (sol) return 10; if (sag) return 11; if (ust) return 12; if (alt) return 15;
            return sonuc;
        }

        /// <summary>Windows'un çizdiği başlık çubuğunu ve pencere kenarını görünüme uydurur (Windows 10 1809 ve sonrası).</summary>
        public static void KoyuCerceve(IntPtr h)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT || Environment.OSVersion.Version.Build < 17763) return;
            try { int v = Renk.KoyuMu ? 1 : 0; if (DwmSetWindowAttribute(h, 20, ref v, 4) != 0) DwmSetWindowAttribute(h, 19, ref v, 4); } catch { } // 20H1 öncesinde özelliğin numarası 19'du
        }

        public static void BaslikRengi(IntPtr h, Color c)
        {
            KoyuCerceve(h);
            if (!Win11) return;
            try
            {
                int v = c.R | (c.G << 8) | (c.B << 16);
                DwmSetWindowAttribute(h, 35, ref v, 4);       // başlık çubuğu rengi
                int y = Renk.Yazi.R | (Renk.Yazi.G << 8) | (Renk.Yazi.B << 16);
                DwmSetWindowAttribute(h, 36, ref y, 4);       // başlık yazı rengi
                int k = Renk.Cizgi.R | (Renk.Cizgi.G << 8) | (Renk.Cizgi.B << 16);
                DwmSetWindowAttribute(h, 34, ref k, 4);       // kenarlık rengi
            }
            catch { }
        }

        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] static extern bool SistemBilgisi(int ne, int p, ref int deger, int f);
        /// <summary>Windows'ta "animasyonları göster" kapalıysa false: geçişler atlanır.</summary>
        public static bool HareketVar
        {
            get { if (Environment.OSVersion.Platform != PlatformID.Win32NT) return false; try { int v = 1; return !SistemBilgisi(0x1042 /* SPI_GETCLIENTAREAANIMATION */, 0, ref v, 0) || v != 0; } catch { return true; } }
        }

        /// <summary>Çalışma alanı; önizlemede SEM_ONIZLEME_EKRAN=1092x580 ile küçük ekran denenir.</summary>
        public static Rectangle CalismaAlani(Control c)
        {
            var e = Environment.GetEnvironmentVariable("SEM_ONIZLEME") == "1" ? Environment.GetEnvironmentVariable("SEM_ONIZLEME_EKRAN") ?? "" : "";
            var p = e.Split('x');
            if (p.Length == 2 && int.TryParse(p[0], out var w) && int.TryParse(p[1], out var h)) return new Rectangle(0, 0, S(w), S(h));
            return Screen.FromControl(c).WorkingArea;
        }

        /// <summary>Pencereyi kısa bir saydamlık geçişiyle açar.</summary>
        public static void Belir(Form f, int sureMs = 120)
        {
            if (!HareketVar) return;
            if (Environment.OSVersion.Platform != PlatformID.Win32NT || !f.TopLevel) return;
            try
            {
                f.Opacity = 0;
                var bas = DateTime.Now;
                var t = new Timer { Interval = 15 };
                t.Tick += (s, e) =>
                {
                    double o = Math.Min(1, (DateTime.Now - bas).TotalMilliseconds / sureMs);
                    try { f.Opacity = o < 1 ? o : 1; } catch { }
                    if (o >= 1) { t.Stop(); t.Dispose(); }
                };
                f.FormClosed += (s, e) => t.Dispose();
                t.Start();
            }
            catch { }
        }

        public static Image Logo()
        {
            var s = typeof(Tema).Assembly.GetManifestResourceStream("logo.png");
            return s == null ? null : Image.FromStream(s);
        }
    }
}
