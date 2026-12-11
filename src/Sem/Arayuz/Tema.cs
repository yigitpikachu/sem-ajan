// Sem arayüz tasarım dili: sıcak kırık beyaz zemin, logodaki dört renk, yuvarlak köşeler, Fluent ikonlar.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Sem.Arayuz
{
    public static class Renk
    {
        // Logo renkleri
        public static readonly Color Mavi = Color.FromArgb(28, 154, 214);
        public static readonly Color MaviKoyu = Color.FromArgb(18, 126, 182);
        public static readonly Color Yesil = Color.FromArgb(122, 184, 48);
        public static readonly Color YesilKoyu = Color.FromArgb(98, 156, 32);
        public static readonly Color Turuncu = Color.FromArgb(240, 152, 40);
        public static readonly Color Pembe = Color.FromArgb(222, 0, 122);
        public static readonly Color PembeKoyu = Color.FromArgb(186, 0, 102);

        // Durum renkleri: hata kırmızı (pembe yalnızca logoda kalır)
        public static readonly Color Hata = Color.FromArgb(220, 53, 69);
        public static readonly Color HataKoyu = Color.FromArgb(184, 36, 52);

        // Zemin ve yüzeyler (sıcak kırık beyaz, kurum sitesindeki #fffdf8 tonundan)
        public static readonly Color Zemin = Color.FromArgb(247, 247, 244);
        public static readonly Color YanMenu = Color.FromArgb(240, 240, 236);
        public static readonly Color Yuzey = Color.White;
        public static readonly Color Cizgi = Color.FromArgb(231, 230, 226);
        public static readonly Color CizgiKoyu = Color.FromArgb(212, 211, 205);
        public static readonly Color Hover = Color.FromArgb(236, 235, 231);

        // Yazı
        public static readonly Color Yazi = Color.FromArgb(30, 36, 44);
        public static readonly Color Yazi2 = Color.FromArgb(104, 110, 120);
        public static readonly Color Yazi3 = Color.FromArgb(150, 154, 160);

        public static Color Acik(Color c, int alfa) => Color.FromArgb(alfa, c);
        public static Color Karistir(Color a, Color b, double t) =>
            Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

    /// <summary>Fluent UI System Icons (MIT) karakter kodları.</summary>
    public static class Ik
    {
        public const string Masaustu = "", Megafon = "", Yukle = "", Indir = "", Kilit = "",
            Guc = "", Yenile = "", Gunes = "", Saat = "", Takvim = "", Duraklat = "",
            Resim = "", Yazici = "", Anahtar_ = "", ProgramEkle = "", Esitle = "", Ekle = "",
            Sil = "", Anahtar = "", Gecmis = "", Tik = "", TikDaire = "", Kapat = "",
            Daha = "", Klasor = "", Belge = "", Ara = "", Ayar = "", Uyari = "",
            Bilgi = "", Kisi = "", Yukari = "", Ev = "", Gonder = "", Zamanlayici = "",
            Kalkan = "", HepsiniSec = "", Dizustu = "", Zil = "", Sag = "", Kopuk = "",
            Daire = "", Uygulamalar = "", HataDaire = "", Goz = "", Sol = "", Eksi = "",
            KapatDaire = "",
            Kamera = "\uf255", Liste = "\uf4ee", Kareler = "\uf463", Kisiler = "\uf5a9", Duzenle = "\uf3de",
            Mezuniyet = "\ue6e7", Kalp = "\uf47a", Bina = "\uf205", Kitap = "\uf8fe", Yapboz = "\ue9ea",
            Muzik = "\ue855", Firca = "\uf593", Sohbet = "\uf287", Secenekler = "\uf588", Buyut = "\uf160",
            Ac = "\uf583", Etiket = "\uf77d", Yildiz = "\uf710", Ogretmen = "\uf5ce", Oyun = "\uf451",
            Okundu = "\uf522", AsagiOk = "\uf2a4", Pencere = "\uee5e", GozKapali = "\ue5f6", Parilti = "\ueb34",
            Telefon = "\uf5e1", YaziciIk = "\uf62b", GonderOk = "\uf69a", Kopyala = "\uf32c", BulutYukle = "\ue394",
            Dosya = "\uf379", KlasorAc = "\uf42f", Fotograf = "\uf489", DuvarKagidi = "\uf867", Paylas = "\uf6b0", Esitle2 = "\uf191";
    }

    public static class Tema
    {
        public static readonly float Olcek;
        static readonly PrivateFontCollection ikonlar = new PrivateFontCollection();
        static readonly string yaziAilesi;
        static IntPtr ikonBellek;

        static Tema()
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) Olcek = Math.Max(1f, g.DpiX / 96f);
            var mevcut = FontFamily.Families.Select(f => f.Name).ToList();
            yaziAilesi = new[] { "Segoe UI", "Inter", "DejaVu Sans" }.FirstOrDefault(mevcut.Contains) ?? FontFamily.GenericSansSerif.Name;
            try
            {
                byte[] b;
                using (var s = typeof(Tema).Assembly.GetManifestResourceStream("ikon.ttf"))
                using (var ms = new MemoryStream()) { s.CopyTo(ms); b = ms.ToArray(); }
                // Dosyadan yüklemek her ortamda en güvenilir yol; olmazsa bellekten dene.
                try
                {
                    var yol = Path.Combine(Path.GetTempPath(), "sem_ikon_" + b.Length + ".ttf");
                    if (!File.Exists(yol) || new FileInfo(yol).Length != b.Length) File.WriteAllBytes(yol, b);
                    ikonlar.AddFontFile(yol);
                }
                catch
                {
                    ikonBellek = Marshal.AllocCoTaskMem(b.Length);
                    Marshal.Copy(b, 0, ikonBellek, b.Length);
                    ikonlar.AddMemoryFont(ikonBellek, b.Length);
                }
            }
            catch { }
        }

        public static int S(float x) => (int)Math.Round(x * Olcek);
        public static Size S(int w, int h) => new Size(S(w), S(h));
        public static Point P(int x, int y) => new Point(S(x), S(y));
        public static Padding Pd(int l, int t, int r, int b) => new Padding(S(l), S(t), S(r), S(b));

        // Yazı ölçeği: bütün arayüz bu birkaç boyutu kullanır (8.5 küçük etiket, 9 ikincil, 10 gövde, 12 bölüm başlığı).
        // Eski çağrılardaki ara boyutlar en yakın basamağa oturtulur; 14 ve üstü (sayfa başlığı, büyük sayılar) olduğu gibi kalır.
        public static float Basamak(float boyut)
        {
            if (boyut < 8.75f) return 8.5f;
            if (boyut < 9.5f) return 9f;
            if (boyut < 11f) return 10f;
            if (boyut <= 13.5f) return 12f;
            return boyut;
        }

        static readonly System.Collections.Generic.Dictionary<string, Font> yaziOnbellek = new System.Collections.Generic.Dictionary<string, Font>();
        static readonly bool yariKalinVar = FontFamily.Families.Any(f => f.Name == "Segoe UI Semibold");

        /// <summary>Yazı tipi; boyut punto cinsinden. Önbellekten gelir: çağıran Dispose ETMEMELİ.</summary>
        public static Font Yazi(float boyut, FontStyle stil = FontStyle.Regular)
        {
            if ((stil & FontStyle.Bold) != 0) return YaziKalin(boyut);
            return Onbellek(yaziAilesi, Basamak(boyut), stil);
        }
        /// <summary>Vurgulu yazı: Segoe UI Semibold (yoksa kalın). Önbellekten gelir, Dispose edilmez.</summary>
        public static Font YaziKalin(float boyut) =>
            yariKalinVar ? Onbellek("Segoe UI Semibold", Basamak(boyut), FontStyle.Regular) : Onbellek(yaziAilesi, Basamak(boyut), FontStyle.Bold);

        static Font Onbellek(string aile, float boyut, FontStyle stil)
        {
            var k = aile + "|" + boyut + "|" + (int)stil;
            lock (yaziOnbellek)
            {
                if (!yaziOnbellek.TryGetValue(k, out var f)) yaziOnbellek[k] = f = new Font(aile, boyut, stil);
                return f;
            }
        }

        static readonly bool sistemdeIkon = FontFamily.Families.Any(f => f.Name == "FluentSystemIcons-Regular");
        public static Font Ikon(float boyut) =>
            sistemdeIkon ? new Font("FluentSystemIcons-Regular", boyut, GraphicsUnit.Point)
            : ikonlar.Families.Length > 0 ? new Font(ikonlar.Families[0], boyut, GraphicsUnit.Point) : new Font(yaziAilesi, boyut);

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

        public static void Kart(Graphics g, Rectangle r, float yaricap, Color dolgu, Color? cizgi = null, bool golge = true)
        {
            if (golge)
            {
                for (int i = 3; i >= 1; i--)
                {
                    var gr = new RectangleF(r.X, r.Y + S(i), r.Width, r.Height);
                    using (var gp = Yuvarlak(gr, yaricap + i))
                    using (var b = new SolidBrush(Color.FromArgb(7, 20, 24, 32))) g.FillPath(b, gp);
                }
            }
            using (var p = Yuvarlak(r, yaricap))
            {
                using (var b = new SolidBrush(dolgu)) g.FillPath(b, p);
                if (cizgi != null) using (var pen = new Pen(cizgi.Value, 1f)) g.DrawPath(pen, p);
            }
        }

        /// <summary>Kenarlıksız, gölgeli kart. yukselti 0..1 arası: üzerine gelince kart hafifçe kalkar, gölge büyür.</summary>
        public static void YuzenKart(Graphics g, RectangleF r, float yaricap, Color dolgu, float yukselti, Color? cizgi = null)
        {
            int kat = 3 + (int)Math.Round(yukselti * 4);
            for (int i = kat; i >= 1; i--)
            {
                var gr = new RectangleF(r.X - i * 0.5f, r.Y + S(i) * (0.6f + yukselti * 0.6f), r.Width + i, r.Height);
                using (var gp = Yuvarlak(gr, yaricap + i))
                using (var b = new SolidBrush(Color.FromArgb((int)(6 + yukselti * 3), 20, 24, 32))) g.FillPath(b, gp);
            }
            using (var p = Yuvarlak(r, yaricap))
            {
                using (var b = new SolidBrush(dolgu)) g.FillPath(b, p);
                if (cizgi != null) using (var pen = new Pen(cizgi.Value, 1f)) g.DrawPath(pen, p);
            }
        }

        public static void IkonCiz(Graphics g, string ikon, float boyut, Color renk, RectangleF alan)
        {
            using (var f = Ikon(boyut))
            using (var b = new SolidBrush(renk))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(ikon, f, b, alan, sf);
        }

        public static void YaziCiz(Graphics g, string metin, Font f, Color renk, RectangleF alan,
            StringAlignment yatay = StringAlignment.Near, StringAlignment dikey = StringAlignment.Center, bool tekSatir = true)
        {
            metin = metin ?? "";
            // Opak renkte Windows'un kendi yazı motoru (ClearType, eşit harf aralığı). Yarı saydam renkte TextRenderer
            // saydamlığı yok saydığı için GDI+ ile, ızgaraya oturtulmuş yumuşatmayla çizilir.
            if (renk.A == 255 && !Mono)
            {
                var b = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping | TextFormatFlags.PreserveGraphicsTranslateTransform;
                b |= yatay == StringAlignment.Center ? TextFormatFlags.HorizontalCenter : yatay == StringAlignment.Far ? TextFormatFlags.Right : TextFormatFlags.Left;
                b |= dikey == StringAlignment.Center ? TextFormatFlags.VerticalCenter : dikey == StringAlignment.Far ? TextFormatFlags.Bottom : TextFormatFlags.Top;
                b |= tekSatir ? TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis : TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis;
                var r = Rectangle.Round(alan);
                TextRenderer.DrawText(g, metin, f, r, renk, b);
                return;
            }
            var eski = g.TextRenderingHint;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (var br = new SolidBrush(renk))
            using (var sf = new StringFormat(StringFormat.GenericTypographic) { Alignment = yatay, LineAlignment = dikey, Trimming = StringTrimming.EllipsisCharacter })
            {
                sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
                if (tekSatir) sf.FormatFlags |= StringFormatFlags.NoWrap;
                var kirp = g.Save(); g.IntersectClip(alan);
                g.DrawString(metin, f, br, alan, sf);
                g.Restore(kirp);
            }
            g.TextRenderingHint = eski;
        }

        /// <summary>Ortak boş durum: ortada yuvarlak zeminli simge, kısa başlık ve tek satır açıklama.</summary>
        public static void BosCiz(Graphics g, Rectangle alan, string ikon, string baslik, string alt)
        {
            Kaliteli(g);
            int cap = S(52);
            float y = alan.Y + Math.Max(S(24), alan.Height * 0.36f - S(60));
            var daire = new RectangleF(alan.X + (alan.Width - cap) / 2f, y, cap, cap);
            using (var b = new SolidBrush(Renk.Hover)) g.FillEllipse(b, daire);
            IkonCiz(g, ikon, 16f, Renk.Yazi3, daire);
            YaziCiz(g, baslik, YaziKalin(10f), Renk.Yazi, new RectangleF(alan.X + S(16), daire.Bottom + S(14), alan.Width - S(32), S(22)), StringAlignment.Center);
            if (!string.IsNullOrEmpty(alt))
                YaziCiz(g, alt, Yazi(9f), Renk.Yazi2, new RectangleF(alan.X + S(32), daire.Bottom + S(38), alan.Width - S(64), S(40)), StringAlignment.Center, StringAlignment.Near, false);
        }

        /// <summary>Yazının genişliği; YaziCiz ile aynı motorla ölçülür.</summary>
        public static float Olc(Graphics g, string metin, Font f) =>
            Mono ? g.MeasureString(metin ?? "", f).Width
                 : TextRenderer.MeasureText(g, metin ?? "", f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;

        public static readonly bool Mono = Type.GetType("Mono.Runtime") != null;

        // ---------------------------------------------------------------- Windows 11 pencere süsleri
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);

        public static bool Win11 => Environment.OSVersion.Platform == PlatformID.Win32NT && Environment.OSVersion.Version.Major >= 10 && Environment.OSVersion.Version.Build >= 22000;

        public static bool KoseleriYuvarla(IntPtr h)
        {
            if (!Win11) return false;
            try { int v = 2; return DwmSetWindowAttribute(h, 33, ref v, 4) == 0; } catch { return false; }
        }

        /// <summary>Kenarlıksız pencerenin kenar çizgisi: Windows 11'de sistemin yuvarlak köşesine uyar, Windows 10'da düz dikdörtgen.</summary>
        public static void PencereKenari(Graphics g, int w, int h, bool yuvarlak, float yaricap)
        {
            using (var pen = new Pen(Color.FromArgb(170, 172, 178))) // pencere kenarı arka plandan net ayrılsın
            {
                if (yuvarlak) { Kaliteli(g); using (var p = Yuvarlak(new RectangleF(0, 0, w - 1, h - 1), yaricap)) g.DrawPath(pen, p); }
                else { var eski = g.SmoothingMode; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None; g.DrawRectangle(pen, 0, 0, w - 1, h - 1); g.SmoothingMode = eski; }
            }
        }

        /// <summary>Kenarlıksız, boyutlandırılabilir pencerede kenara yakın noktayı boyutlandırma koduna çevirir (WM_NCHITTEST).</summary>
        public static int KenarBul(Form f, Point ekran, int sonuc, int k)
        {
            if (sonuc != 1 /* HTCLIENT */ || f.WindowState != FormWindowState.Normal) return sonuc;
            var p = f.PointToClient(ekran); int w = f.ClientSize.Width, h = f.ClientSize.Height;
            bool sol = p.X < k, sag = p.X >= w - k, ust = p.Y < k, alt = p.Y >= h - k;
            // Köşe alanı geniş tutulur: yuvarlak köşede asıl köşe pikselleri kesik olduğundan kenar boyunca köşeye yakın bölge de çapraz boyutlar
            int c = k * 4;
            bool solK = p.X < c, sagK = p.X >= w - c, ustK = p.Y < c, altK = p.Y >= h - c;
            if ((ust || sol) && ustK && solK) return 13; if ((ust || sag) && ustK && sagK) return 14;
            if ((alt || sol) && altK && solK) return 16; if ((alt || sag) && altK && sagK) return 17;
            if (sol) return 10; if (sag) return 11; if (ust) return 12; if (alt) return 15;
            return sonuc;
        }

        public static void BaslikRengi(IntPtr h, Color c)
        {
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

        /// <summary>Pencereyi kısa bir saydamlık geçişiyle açar.</summary>
        public static void Belir(Form f, int sureMs = 140)
        {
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
