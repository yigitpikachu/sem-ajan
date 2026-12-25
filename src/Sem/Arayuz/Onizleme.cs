// ÖNİZLEME (yalnız geliştirici): gerçek pencereleri örnek (sahte) veriyle kurup PNG olarak kaydeder. Windows'ta da çalışır,
// Linux'ta mono + xvfb ile:
//   dotnet build src/Sem/Sem.csproj -c Release
//   SEM_ONIZLEME=1 xvfb-run -a -s "-screen 0 1600x1000x24" mono src/Sem/bin/Release/net48/Sem.exe /onizleme <klasör> [ad-filtresi]
// Ortam değişkeni yoksa /onizleme hiçbir şey yapmaz. Sahte veride gerçek öğrenci/TC yoktur.
// Yeni ekran eklemek için Sahneler() listesine (ad, üretici) ekleyin; üretici bir Control/Form ya da hazır Bitmap döndürür.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Sem.Arayuz
{
    static partial class Onizleme
    {
        public static int Calistir(string[] args)
        {
            if (args.FirstOrDefault() == "--liste") { Ortak.Yalitim.Ac(); var u = new StreamWriter(Console.OpenStandardOutput(), new System.Text.UTF8Encoding(false)); foreach (var (a, _) in Sahneler()) u.WriteLine(a); u.Flush(); return 0; }
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new System.Text.UTF8Encoding(false)) { AutoFlush = true });
            bool davranis = args.FirstOrDefault() == "--davranis"; if (davranis) args = args.Skip(1).ToArray();
            var klasor = args.FirstOrDefault() ?? "onizleme";
            var filtre = args.Skip(1).FirstOrDefault() ?? "";
            Directory.CreateDirectory(klasor);
            Ortak.Yalitim.Ac(); // bundan sonra ağ, internet ve kurulu hizmet kapalı
            Yonetici.Baglanti.OnizlemeCevap = KapaliCevap;
            Yonetici.Depo.OnizlemeKlasoru = klasor; Mantik.NotDeposu.GelenDosya = () => Path.Combine(klasor, "not-gelen.txt");
            if (davranis) { int kalan = 1; try { kalan = Davranis(klasor); } finally { Environment.Exit(kalan); } }
            int n = 0;
            foreach (var (ad, uret) in Sahneler())
            {
                // Filtre: virgülle birden çok parça; ad bunlardan biriyle başlıyor ya da onu içeriyorsa çizilir
                if (filtre != "" && !filtre.Split(',').Any(p => p != "" && (p[0] == '=' ? ad == p.Substring(1) : ad.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0))) continue;
                if (CanliGecis) Gorunus.Cevir(RenkTakimi.Acik);
                try
                {
                    using (var bmp = uret())
                    {
                        var yol = Path.Combine(klasor, ad + ".png");
                        bmp.Save(yol, ImageFormat.Png);
                        Console.WriteLine("kaydedildi: " + yol + "  " + bmp.Width + "x" + bmp.Height);
                        n++;
                    }
                }
                catch (Exception e) { Console.WriteLine("HATA " + ad + ": " + e); }
            }
            Console.WriteLine(n + " önizleme");
            Environment.Exit(0); // arka plan iş parçacıkları (ağ denemeleri) beklenmez
            return 0;
        }

        static readonly List<(string, Func<Bitmap>)> ekSahneler = new List<(string, Func<Bitmap>)>();
        /// <summary>Diğer dosyalardaki önizlemeler buraya ekler (partial sınıfta static kurucudan).</summary>
        public static void SahneEkle(string ad, Func<Bitmap> uret) => ekSahneler.Add((ad, uret));

        static IEnumerable<(string, Func<Bitmap>)> Sahneler()
        {
            var l = new List<(string, Func<Bitmap>)>();
            YonetimSahneleri(l);
            PolisVakfiSahneleri(l);
            EkranSahneleri(l);
            l.Add(("20-mesaj-kutusu-sor", () => Pencere(MesajKutusu.SorFormu("Hemen kapatılsın mı?", "İdare (Ela) ve İdare (Sümeyye) şimdi kapatılacak. Kaydedilmemiş işler kaybolabilir.", "Kapat", true, v => { }))));
            l.Add(("21-mesaj-kutusu-bilgi", () => Pencere(MesajKutusu.BilgiFormu("Duyuru gönderildi", "6 bilgisayara ulaştı. Okuyanlar Duyurular sayfasında görünür."))));
            l.Add(("22-mesaj-kutusu-secim", () => Pencere(MesajKutusu.SecimFormu("Yazıcı kur", "Yazıcı nasıl kurulsun?", v => { },
                ("Ağdaki yazıcıyı bul", "Aynı ağdaki yazıcılar taranır", Ik.Ara), ("IP adresiyle", "Yazıcının ekranındaki adresi yazın", Ik.YaziciIk)))));
            l.Add(("23-gorunum-sec", () => Pencere(Sem.Ajan.Ekran.GorunumFormu(s => { }))));
            l.Add(("90-ikonlar", IkonTablosu));
            l.Add(("91-denetimler", Denetimler));
            l.AddRange(ekSahneler);
            return l;
        }

        static partial void YonetimSahneleri(List<(string, Func<Bitmap>)> l);
        static partial void EkranSahneleri(List<(string, Func<Bitmap>)> l);

        public static Color Arka => Renk.KoyuMu ? Color.FromArgb(0x0C, 0x0D, 0x0F) : Color.FromArgb(0xD9, 0xDB, 0xE0);

        /// <summary>SEM_ONIZLEME_TEMA=koyu-canli: pencere açık kurulur, çizilmeden hemen önce koyuya çevrilir. Resim, koyu kurulanla aynı çıkmalı.</summary>
        static readonly bool CanliGecis = Environment.GetEnvironmentVariable("SEM_ONIZLEME_TEMA") == "koyu-canli";

        /// <summary>Form ya da denetimi bitmap'e çizer; etrafına gri pay bırakır.</summary>
        public static Bitmap Pencere(Control c, int pay = 24)
        {
            if (c is ModernForm mf) mf.OnizlemeHazirla();
            if (c is Form f) { f.StartPosition = FormStartPosition.Manual; f.Location = Point.Empty; }
            c.CreateControl();
            if (!c.IsHandleCreated) { var h = c.Handle; }
            c.PerformLayout();
            Application.DoEvents();
            if (CanliGecis) Gorunus.Cevir(RenkTakimi.Koyu, c);
            // Boyutlanabilen pencerenin gizli kenarlığı resme girmesin (sağda ve altta siyah şerit kalıyordu)
            var b = c is Form ? c.ClientSize : c.Size;
            var ic = new Bitmap(b.Width, b.Height, PixelFormat.Format32bppRgb);
            using (var g = Graphics.FromImage(ic)) Ciz(c, ic, g, true);
            var dis = new Bitmap(b.Width + pay * 2, b.Height + pay * 2);
            using (var g = Graphics.FromImage(dis))
            {
                g.Clear(pay == 0 ? Color.Transparent : Arka);
                g.TranslateTransform(pay, pay);
                if (c.Region != null) g.IntersectClip(c.Region);
                else if (c is ModernForm || c is AcilirMenu || c is TepsiMenusu || c is Yonetici.TepsiPanel)
                    using (var bolge = Tema.PencereBolgesi(c.ClientSize)) g.IntersectClip(bolge);
                g.DrawImageUnscaled(ic, 0, 0);
            }
            ic.Dispose();
            if (c is Form ff) ff.Dispose();
            return dis;
        }

        static readonly System.Reflection.MethodInfo boyaArka = typeof(Control).GetMethod("OnPaintBackground", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic),
            boya = typeof(Control).GetMethod("OnPaint", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic),
            ogeCiz = typeof(ListBox).GetMethod("OnDrawItem", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        static bool Gorunur(Control c) => Tema.KendiGorunur(c);

        /// <summary>Windows GDI metinleri için her denetimi kendi yerel koordinatlarında çizer.</summary>
        static void Ciz(Control c, Bitmap zemin, Graphics g, bool kok = false)
        {
            if (!Gorunur(c) && !kok) return;
            // GDI (TextRenderer) bir Bitmap'e doğrudan yazınca ClearType kenarlarını siyahla karıştırır.
            using (var tampon = BufferedGraphicsManager.Current.Allocate(g, new Rectangle(0, 0, c.Width, c.Height)))
            {
                var yerel = tampon.Graphics;
                yerel.DrawImageUnscaled(zemin, 0, 0);
                Boya(c, yerel, kok);
                tampon.Render(g);
            }
            for (int i = c.Controls.Count - 1; i >= 0; i--)
            {
                var k = c.Controls[i];
                if (!Gorunur(k) || k.Width <= 0 || k.Height <= 0 || !c.ClientRectangle.IntersectsWith(k.Bounds)) continue;
                using (var katman = new Bitmap(k.Width, k.Height, PixelFormat.Format32bppRgb))
                {
                    using (var kg = Graphics.FromImage(katman))
                    {
                        if (k.BackColor.A < 255) kg.DrawImageUnscaled(zemin, -k.Left, -k.Top);
                        else kg.Clear(k.BackColor);
                        Ciz(k, katman, kg);
                    }
                    g.DrawImageUnscaled(katman, k.Left, k.Top);
                }
            }
        }

        static void Boya(Control c, Graphics g, bool kok)
        {
            g.IntersectClip(new Rectangle(0, 0, c.Width, c.Height));
            var pe = new PaintEventArgs(g, new Rectangle(0, 0, c.Width, c.Height));
            // Sarılan etiketin son satırı kutuya sığmıyorsa bildir (kesilen yazı gözden kaçmasın)
            if (c is DuzEtiket de && !de.AutoSize && !de.AutoEllipsis && de.Text.Length > 0 && c.Width > 0)
            {
                int gerek = TextRenderer.MeasureText(g, de.Text, de.Font, new Size(c.Width - de.Padding.Horizontal, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix).Height;
                if (gerek > c.Height + Tema.S(3)) Console.WriteLine("KESIK " + gerek + "/" + c.Height + ": " + de.Text);
            }
            if (c is TextBoxBase tb)
            {
                using (var b = new SolidBrush(tb.BackColor)) g.FillRectangle(b, 0, 0, c.Width, c.Height);
                var t = tb is TextBox tx && tx.UseSystemPasswordChar ? new string('•', tb.Text.Length) : tb.Text;
                bool bos = t.Length == 0 && tb.Parent is Giris && !tb.Multiline;
                Tema.YaziCiz(g, bos ? ((Giris)tb.Parent).Ipucu : t, tb.Font, bos ? Renk.Yazi3 : tb.ForeColor, new RectangleF(1, 0, c.ClientSize.Width - 2, c.Height), StringAlignment.Near, tb.Multiline ? StringAlignment.Near : StringAlignment.Center, !tb.Multiline);
            }
            else if (c is Label lbl && (lbl.Parent is Giris || lbl.Height < lbl.Font.Height + 2))
            {
                // Mono, sığmayan satırı hiç çizmez (LineLimit); Windows'taki gibi kırparak ortaya çiz
                if (c.BackColor.A == 255) using (var b = new SolidBrush(c.BackColor)) g.FillRectangle(b, 0, 0, c.Width, c.Height);
                Tema.YaziCiz(g, lbl.Text, lbl.Font, lbl.ForeColor, new RectangleF(lbl.Padding.Left, 0, c.Width - lbl.Padding.Horizontal, c.Height), StringAlignment.Near, StringAlignment.Center, true);
            }
            else
            {
                if (c.BackColor.A == 255 || kok) boyaArka.Invoke(c, new object[] { pe });
                boya.Invoke(c, new object[] { pe });
                if (c is ListBox lb && lb.DrawMode != DrawMode.Normal)
                {
                    using (var b = new SolidBrush(lb.BackColor)) g.FillRectangle(b, 0, 0, c.Width, c.Height);
                    // Boş durum yazısı pencere iletisinde çizilir (WM_PAINT / WM_ERASEBKGND): burada elle
                    if (lb.Items.Count == 0 && lb is Yonetici.CizimListesi cl) cl.OnizlemeBos(g);
                    else if (lb.Items.Count == 0 && lb is Yonetici.DuyuruListesi dl && dl.BosBaslik != "") Tema.BosCiz(g, lb.ClientRectangle, dl.BosIkon, dl.BosBaslik, dl.BosAlt);
                    else if (lb.Items.Count == 0 && lb is Yonetici.KayitListesi kl && kl.BosBaslik != "") Tema.BosCiz(g, lb.ClientRectangle, kl.BosIkon, kl.BosBaslik, kl.BosAlt);
                    int y = 0; // Windows'ta satır genişliği istemci alanı kadardır (çubuk hariç)
                    for (int i = lb.TopIndex; i < lb.Items.Count && y < c.Height; i++)
                    {
                        int h = lb.ItemHeight;
                        var st = lb.SelectedIndices.Contains(i) ? DrawItemState.Selected : DrawItemState.None;
                        ogeCiz.Invoke(lb, new object[] { new DrawItemEventArgs(g, lb.Font, new Rectangle(0, y, c.Width - (lb.ScrollAlwaysVisible ? SystemInformation.VerticalScrollBarWidth : 0), h), i, st) });
                        y += h;
                    }
                }
            }
        }

        /// <summary>Doğrudan çizim (Graphics alan) ile bitmap.</summary>
        public static Bitmap Cizim(int w, int h, Action<Graphics> ciz, int pay = 24)
        {
            var b = new Bitmap(w + pay * 2, h + pay * 2);
            using (var ic = new Bitmap(w, h))
            {
                using (var g = Graphics.FromImage(ic)) { g.Clear(Arka); ciz(g); }
                using (var g = Graphics.FromImage(b)) { g.Clear(Arka); g.DrawImageUnscaled(ic, pay, pay); }
            }
            return b;
        }

        /// <summary>Ortak denetimler bir arada (düğmeler, alanlar, anahtarlar, segment, kutu listesi, ayar grubu): hizalama denetimi için.</summary>
        static Bitmap Denetimler()
        {
            var f = new Form { FormBorderStyle = FormBorderStyle.None, BackColor = Renk.Zemin, ClientSize = Tema.S(600, 420) };
            int y = Tema.S(16), x = Tema.S(16);
            Action<Control> koy = c => { c.Location = new Point(x, y); f.Controls.Add(c); x = c.Right + Tema.S(8); };
            koy(new Buton("Kaydet", "", ButonTuru.Birincil)); koy(new Buton("Vazgeç")); koy(new Buton("Ekranı gör", Ik.Goz, ButonTuru.Birincil));
            koy(new Buton("Duyuru", Ik.Megafon)); koy(new Buton("", Ik.Yenile, ButonTuru.Sade)); koy(new Buton("Sil", Ik.Sil, ButonTuru.Tehlike));
            x = Tema.S(16); y += Tema.S(44);
            koy(new Giris { Width = Tema.S(200), Ipucu = "Ad soyad" }); koy(new Giris { Width = Tema.S(160), Text = "Toplantı" }); koy(new Giris { Ara = true, Ipucu = "Ara", Width = Tema.S(150), Height = Tema.S(28) });
            x = Tema.S(16); y += Tema.S(44);
            koy(new Segmentli(("Görünen özellikler", ""), ("Paylaşım", ""), ("Bu bilgisayar", ""))); koy(new Segmentli(("", Ik.Kareler), ("", Ik.Liste)) { Secili = 1 }); koy(new Adim(1, 60, 15, "dk"));
            x = Tema.S(16); y += Tema.S(44);
            var grup = new AyarGrubu { Width = Tema.S(300) }; koy(grup);
            grup.Ekle(new Anahtar("Ekran görme ve uzaktan kontrol") { Acik = true }); grup.Ekle(new Anahtar("Duyuru geçmişi", "Kim okudu, ne zaman") { Acik = true }); grup.Ekle(new Anahtar("Duvar kâğıdı"));
            var kl = new KutuListesi { Width = Tema.S(220) }; koy(kl);
            kl.Ekle("Dosya gönder", Ik.Gonder, null).Ekle("Kilitle", Ik.Kilit, null, "basılı tut").Ekle("Kapat", Ik.Guc, null, "", true);
            x = Tema.S(16); y = grup.Bottom + Tema.S(16);
            var l = Yazi.Bolum("Bölüm etiketi"); koy(l);
            f.ClientSize = new Size(f.ClientSize.Width, y + Tema.S(40));
            var b = Pencere(f);
            return b;
        }

        static Bitmap IkonTablosu()
        {
            var adlar = typeof(Ik).GetFields().Where(f => f.IsLiteral).Select(f => (f.Name, (string)f.GetValue(null))).ToList();
            int sut = 6, w = 150, h = 40, sat = (adlar.Count + sut - 1) / sut;
            return Cizim(sut * w, sat * h, g =>
            {
                g.Clear(Renk.Zemin); Tema.Kaliteli(g);
                for (int i = 0; i < adlar.Count; i++)
                {
                    float x = (i % sut) * w, y = (i / sut) * h;
                    Tema.Ikon(g, adlar[i].Item2, new RectangleF(x + 6, y, 24, h), 16, Renk.Yazi);
                    Tema.Ikon(g, adlar[i].Item2, new RectangleF(x + 30, y, 24, h), 13, Renk.Yazi2);
                    Tema.YaziCiz(g, adlar[i].Item1, Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi, new RectangleF(x + 58, y, w - 60, h));
                }
            });
        }
    }
}
