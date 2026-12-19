using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Media;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.Ortak;

namespace Sem.Ajan
{
    /// <summary>
    /// Sağ altta beliren kart (B11) taban sınıfı: 360 px, 16 px iç boşluk; solda 32 px renkli ikon karesi, yanında başlık,
    /// sağda kısa bilgi (saat, geri sayım) ve isteğe bağlı kapat; içerik başlığın altında, başlıkla aynı hizada (44 px girinti).
    /// Üst üste gelen kartlar yukarı doğru dizilir.
    /// </summary>
    class KoseKarti : ModernForm
    {
        static readonly List<KoseKarti> acik = new List<KoseKarti>();
        protected override bool ShowWithoutActivation => true;
        /// <summary>Başlık hizası: içerik bu x'ten başlar.</summary>
        protected static int Girinti => Tema.S(44);
        protected string UstIkon = Ik.Zil, UstBaslik = "", UstSag = "";
        protected Color UstTon = Renk.Mavi;
        protected Buton KapatX;

        public KoseKarti(int w = 360) : base(null, w, 120, false)
        {
            TopMost = true; StartPosition = FormStartPosition.Manual; ShowInTaskbar = false;
            BackColor = Renk.Yuzey; Icerik.BackColor = Renk.Yuzey;
            SabitBoyut = true;
            Icerik.Paint += (s, e) => UstCiz(e.Graphics);
            Load += (s, e) => { acik.Add(this); Diz(); };
            FormClosed += (s, e) => { acik.Remove(this); Diz(); };
        }

        /// <summary>İçerik yüksekliğine göre kartı boyutlar (iç boşluk 16 px).</summary>
        protected void Boyutla(int icerik)
        {
            int p = Tema.S(16);
            ClientSize = new Size(ClientSize.Width, icerik + 2 * p);
            Icerik.SetBounds(p, p, ClientSize.Width - 2 * p, icerik);
            if (KapatX != null) KapatX.Location = new Point(Icerik.Width - KapatX.Width + Tema.S(4), -Tema.S(4));
        }

        /// <summary>Sağ üstte küçük kapat düğmesi (saatin sağında).</summary>
        protected void KapatEkle()
        {
            KapatX = new Buton("", Ik.Kapat, ButonTuru.Sade) { Size = Tema.S(24, 24), TabStop = false };
            KapatX.Click += (s, e) => Close();
            Icerik.Controls.Add(KapatX);
            KapatX.Location = new Point(Icerik.Width - KapatX.Width + Tema.S(4), -Tema.S(4));
        }

        protected void SagYaz(string m) { if (UstSag == m) return; UstSag = m; Icerik.Invalidate(new Rectangle(0, 0, Icerik.Width, Tema.S(24))); }

        void UstCiz(Graphics g)
        {
            Tema.Kaliteli(g);
            Tema.IkonKare(g, new RectangleF(0, 0, Tema.S(32), Tema.S(32)), UstIkon, UstTon);
            float sag = Icerik.Width - (KapatX != null && Tema.KendiGorunur(KapatX) ? Tema.S(26) : 0), mw = 0;
            var fs = Tema.Yazi(Tema.Pt.Ikincil);
            if (UstSag != "")
            {
                mw = Tema.Olc(g, UstSag, fs) + Tema.S(10);
                Tema.YaziCiz(g, UstSag, fs, Renk.Yazi3, new RectangleF(sag - mw, 0, mw, Tema.S(18)), StringAlignment.Far);
            }
            Tema.YaziCiz(g, UstBaslik, Tema.YaziKalin(Tema.Pt.Govde), Renk.Yazi, new RectangleF(Girinti, 0, sag - mw - Girinti, Tema.S(18)));
        }

        /// <summary>Başlığın altındaki gri açıklama (çok satır); alt kenarını döndürür.</summary>
        protected int Aciklama(string metin, int y, int enCokSatir = 6)
        {
            if (string.IsNullOrEmpty(metin)) return y;
            var f = Tema.Yazi(Tema.Pt.Govde);
            int w = Icerik.Width - Girinti, h;
            using (var g = CreateGraphics()) h = Math.Min(Tema.OlcYukseklik(g, metin, f, w), (int)Math.Ceiling(f.GetHeight(g)) * enCokSatir) + Tema.S(2);
            var l = new Label { Text = metin, AutoSize = false, Font = f, ForeColor = Renk.Yazi2, BackColor = Renk.Yuzey, UseMnemonic = false, AutoEllipsis = true };
            l.SetBounds(Girinti, y, w, h);
            Icerik.Controls.Add(l);
            return y + h;
        }

        /// <summary>Sağa yaslı düğmeler (soldan sağa sırayla verilir; sonuncusu en sağda). y: düğmelerin üstü.</summary>
        protected void Dugmeler(int y, params Buton[] l)
        {
            int x = Icerik.Width;
            for (int i = l.Length - 1; i >= 0; i--)
            {
                var b = l[i]; if (!Tema.KendiGorunur(b)) continue;
                b.Height = Tema.S(Olcu.Buton); b.BoyutAyarla(); b.Width = Math.Max(b.Width, Tema.S(84));
                b.Location = new Point(x - b.Width, y); x = b.Left - Tema.S(8);
                if (b.Parent == null) Icerik.Controls.Add(b);
            }
        }

        static void Diz()
        {
            var alan = Screen.PrimaryScreen.WorkingArea;
            int y = alan.Bottom - Tema.S(16);
            foreach (var k in acik.ToList())
            {
                y -= k.Height;
                k.Location = new Point(alan.Right - k.Width - Tema.S(16), y);
                y -= Tema.S(10);
            }
        }
    }

    /// <summary>"X dosya gönderiyor / yazdırmak istiyor" (B11): dosya listesi, geri sayım, Reddet / Kabul et (Müdür'de Yazdır ve "Her zaman izin ver").</summary>
    class SoruKarti : KoseKarti
    {
        readonly Action<int> cevap;
        bool bitti;
        readonly DateTime son;
        readonly int sure;

        public SoruKarti(string tur, string baslik, string metin, int sn, Action<int> cevap)
        {
            this.cevap = cevap; sure = Math.Max(10, sn); son = DateTime.Now.AddSeconds(sure);
            UstIkon = Ik.Indir; UstTon = Renk.Mavi; UstBaslik = baslik;
            bool mudur = tur == "mudur";

            // Özet: "- ad  (boyut)" satırları dosya listesi olur; diğer satırlar (… ve N dosya daha, Toplam) altta gri
            var dosyalar = new List<(string ad, string boyut)>(); var diger = new List<string>();
            foreach (var satir in (metin ?? "").Replace("\r", "").Split('\n'))
            {
                if (satir.Trim() == "") continue;
                if (satir.StartsWith("- "))
                {
                    var s = satir.Substring(2); int a = s.LastIndexOf("  (");
                    if (a > 0 && s.EndsWith(")")) dosyalar.Add((s.Substring(0, a), s.Substring(a + 3, s.Length - a - 4))); else dosyalar.Add((s, ""));
                }
                else diger.Add(satir.Trim());
            }
            int y = Tema.S(20);
            if (dosyalar.Count == 0) y = Aciklama(metin, y, 8);
            else
            {
                y = Aciklama(mudur ? "Kaydedebilir ya da yazdırabilirsiniz." : "Kabul ederseniz Sem Dosyalar klasörüne kaydedilir.", y);
                if (dosyalar.Count < 2) diger.RemoveAll(x => x.StartsWith("Toplam "));
                var liste = new DosyaListesi(dosyalar, diger) { Location = new Point(Girinti, y + Tema.S(6)), Width = Icerik.Width - Girinti };
                Icerik.Controls.Add(liste);
                y = liste.Bottom;
            }
            y += Tema.S(14);

            var kabul = new Buton(mudur ? "Kaydet" : "Kabul et", "", ButonTuru.Birincil);
            var red = new Buton("Reddet", "", ButonTuru.Ikincil);
            kabul.Click += (s, e) => Bitir(1);
            red.Click += (s, e) => Bitir(0);
            if (mudur)
            {
                var her = new Buton("Bu telefona her zaman izin ver", "", ButonTuru.Sade) { Height = Tema.S(28), Font = Tema.Yazi(Tema.Pt.Ikincil), ForeColorOzel = Renk.Mavi };
                her.BoyutAyarla(); her.Location = new Point(Girinti - Tema.S(10), y - Tema.S(6));
                her.Click += (s, e) => Bitir(2);
                Icerik.Controls.Add(her);
                y += Tema.S(28);
                var yaz = new Buton("Yazdır", Ik.YaziciIk, ButonTuru.Ikincil);
                yaz.Click += (s, e) => Bitir(3);
                Dugmeler(y, red, yaz, kabul);
            }
            else Dugmeler(y, red, kabul);
            Boyutla(y + Tema.S(Olcu.Buton));
            KalanYaz();

            var t = new System.Windows.Forms.Timer { Interval = 250 };
            t.Tick += (s, e) =>
            {
                KalanYaz();
                if ((son - DateTime.Now).TotalSeconds <= 0) Bitir(-1); // süre doldu: gönderene "Cevap verilmedi" gider, "Reddedildi" değil
            };
            t.Start();
            FormClosed += (s, e) => { t.Dispose(); Bitir(-1); };
            Shown += (s, e) => SystemSounds.Asterisk.Play();
        }

        void KalanYaz()
        {
            var k = Math.Max(0, (int)Math.Ceiling((son - DateTime.Now).TotalSeconds));
            SagYaz(k / 60 + ":" + (k % 60).ToString("00"));
        }

        void Bitir(int c)
        {
            if (bitti) return; bitti = true;
            try { cevap(c); } catch { }
            if (!IsDisposed) BeginInvoke((Action)Close);
        }

        /// <summary>Dosya satırları: belge simgesi, ad, sağda boyut; altta gri ek satırlar.</summary>
        class DosyaListesi : Control
        {
            readonly List<(string ad, string boyut)> d; readonly List<string> ek;
            public DosyaListesi(List<(string, string)> d, List<string> ek)
            {
                this.d = d; this.ek = ek;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
                BackColor = Renk.Yuzey; Height = Tema.S(26) * (d.Count + ek.Count);
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; Tema.Kaliteli(g);
                int h = Tema.S(26), y = 0;
                var fs = Tema.Yazi(Tema.Pt.Ikincil);
                foreach (var (ad, boyut) in d)
                {
                    float bw = boyut == "" ? 0 : Tema.Olc(g, boyut, fs) + Tema.S(12);
                    Tema.Ikon(g, Ik.Belge, new RectangleF(0, y, Tema.S(16), h), 16, Renk.Yazi2);
                    var st = g.Save(); g.SetClip(new RectangleF(Tema.S(26), y, Width - Tema.S(26) - bw, h));
                    Tema.YaziCiz(g, ad, Tema.Yazi(Tema.Pt.Govde), Renk.Yazi, new RectangleF(Tema.S(26), y, Width - Tema.S(26) - bw, h));
                    g.Restore(st);
                    if (boyut != "") Tema.YaziCiz(g, boyut, fs, Renk.Yazi3, new RectangleF(Width - bw, y, bw, h), StringAlignment.Far);
                    y += h;
                }
                foreach (var m in ek) { Tema.YaziCiz(g, m, fs, Renk.Yazi3, new RectangleF(Tema.S(26), y, Width - Tema.S(26), h)); y += h; }
            }
        }
    }

    /// <summary>Gelen yazı mesajı (B11): kopyalanabilir, izin varsa yanıtlanabilir.</summary>
    class MetinKarti : KoseKarti
    {
        PaylasKanali kanal;
        bool yanitAcik, gidiyor;

        public MetinKarti(string kimden, string metin, string hedef = "", bool yanitIzni = false)
        {
            UstIkon = Ik.Sohbet; UstTon = Renk.Mavi; UstBaslik = kimden; UstSag = DateTime.Now.ToString("HH:mm");
            KapatEkle();
            metin = metin ?? "";
            var f = Tema.Yazi(Tema.Pt.Govde);
            int w = Icerik.Width - Girinti, h, satir;
            using (var g = CreateGraphics()) { satir = (int)Math.Ceiling(f.GetHeight(g)); h = Tema.OlcYukseklik(g, metin, f, w - Tema.S(4)) + Tema.S(2); }
            bool uzun = h > satir * 8;
            h = Math.Min(h, satir * 8);
            var kutu = new TextBox
            {
                Text = metin.Replace("\r\n", "\n").Replace("\n", "\r\n"), ReadOnly = true, Multiline = true, BorderStyle = BorderStyle.None,
                BackColor = Renk.Yuzey, ForeColor = Renk.Yazi2, Font = f, ScrollBars = uzun ? ScrollBars.Vertical : ScrollBars.None, TabStop = false,
            };
            int y = Tema.S(20);
            kutu.SetBounds(Girinti, y, w, h);
            y += h + Tema.S(14);
            bool yanitVar = yanitIzni && hedef != "";
            var kopyala = new Buton("Kopyala", "", yanitVar ? ButonTuru.Ikincil : ButonTuru.Birincil) { Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            var yanitla = new Buton("Yanıtla", "", ButonTuru.Birincil) { Anchor = AnchorStyles.Bottom | AnchorStyles.Right, Visible = yanitVar };
            var giris = new Giris(false) { Ipucu = "Yanıtınızı yazın", Visible = false, Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            var durum = new Label { AutoSize = false, Font = Tema.Yazi(Tema.Pt.Ikincil), ForeColor = Renk.Yazi3, BackColor = Renk.Yuzey, TextAlign = ContentAlignment.MiddleLeft, Anchor = AnchorStyles.Bottom | AnchorStyles.Left, Visible = false };
            Icerik.Controls.AddRange(new Control[] { kutu, giris, durum });
            Dugmeler(y, kopyala, yanitla);
            Boyutla(y + Tema.S(Olcu.Buton));

            Action diz = () =>
            {
                int alt = Icerik.Height - Tema.S(Olcu.Buton);
                Dugmeler(alt, kopyala, yanitla);
                int sol = Math.Min(Tema.KendiGorunur(kopyala) ? kopyala.Left : int.MaxValue, Tema.KendiGorunur(yanitla) ? yanitla.Left : int.MaxValue);
                if (sol == int.MaxValue) sol = Icerik.Width;
                durum.SetBounds(Girinti, alt, Math.Max(0, sol - Girinti - Tema.S(8)), Tema.S(Olcu.Buton));
            };
            diz();

            kopyala.Click += (s, e) => { try { Clipboard.SetText(metin); kopyala.Text = "Kopyalandı"; kopyala.Ikon = Ik.Tik; diz(); } catch { } };

            Action gonder = () =>
            {
                var t = giris.Text.Trim();
                if (t == "" || gidiyor) return;
                gidiyor = true; giris.Enabled = false; yanitla.Enabled = false;
                yanitla.Text = "Gönderiliyor"; diz();
                if (kanal == null)
                {
                    kanal = new PaylasKanali();
                    kanal.Geldi += a => { try { BeginInvoke((Action)(() =>
                    {
                        if (a[0] == "BITTI" && a.Length >= 3)
                        {
                            gidiyor = false;
                            if (a[2] == "1")
                            {
                                giris.Visible = false; yanitla.Visible = false; kopyala.Visible = false;
                                durum.Text = "Yanıt gönderildi"; durum.ForeColor = Renk.YesilKoyu; durum.Visible = true; diz();
                                var z = new System.Windows.Forms.Timer { Interval = 2500 }; z.Tick += (s2, e2) => { z.Dispose(); Close(); }; z.Start();
                            }
                            else Hata(a.Length > 3 ? a[3] : "Gönderilemedi");
                        }
                        else if (a[0] == "KOPTU" && gidiyor) { gidiyor = false; kanal = null; Hata("Bağlantı koptu"); }
                    })); } catch { } };
                    if (!kanal.Baglan()) { kanal = null; gidiyor = false; Hata("Sem Ajan hizmetine ulaşılamadı"); return; }
                }
                kanal.Gonder("GONDER", hedef, "", t);
            };
            this.hata = m => { giris.Enabled = true; yanitla.Enabled = true; yanitla.Text = "Gönder"; durum.Text = m; durum.ForeColor = Renk.HataKoyu; durum.Visible = true; diz(); giris.Focus(); };

            yanitla.Click += (s, e) =>
            {
                if (!yanitAcik)
                {
                    yanitAcik = true;
                    int d = Tema.S(Olcu.Buton + 10);
                    Top -= d; Height += d;
                    giris.SetBounds(Girinti, Icerik.Height - Tema.S(Olcu.Buton * 2 + 10), Icerik.Width - Girinti, Tema.S(Olcu.Buton));
                    giris.Visible = true; kopyala.Visible = false;
                    yanitla.Text = "Gönder"; yanitla.Ikon = Ik.GonderOk; diz();
                    Activate(); giris.Focus();
                    return;
                }
                gonder();
            };
            giris.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; gonder(); } };

            Shown += (s, e) => { kutu.Select(0, 0); (yanitVar ? (Control)yanitla : kopyala).Focus(); SystemSounds.Asterisk.Play(); };
            FormClosed += (s, e) => { try { kanal?.Dispose(); } catch { } };
        }

        Action<string> hata;
        void Hata(string m) => hata?.Invoke(m);
    }

    /// <summary>Telefondan gelen dosyaları yazıcıya gönderir (fotoğraf ve PDF; diğerleri Windows'un "yazdır" komutuyla).</summary>
    static class Yazdirici
    {
        public static string YaziciBul()
        {
            var l = PrinterSettings.InstalledPrinters.Cast<string>().ToList();
            return l.FirstOrDefault(x => x.Contains("1643")) ?? l.FirstOrDefault(x => x.IndexOf("Canon", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? new PrinterSettings().PrinterName;
        }

        static readonly string[] Resim = { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff" };

        /// <summary>Dosyayı yazdırır; olmazsa hata mesajı döndürür.</summary>
        public static string Yazdir(string yol)
        {
            var uz = Path.GetExtension(yol).ToLowerInvariant();
            var sayfalar = new List<Image>();
            try
            {
                if (Resim.Contains(uz)) sayfalar.Add(Image.FromFile(yol));
                else if (uz == ".pdf")
                {
                    try { sayfalar.AddRange(PdfSayfalari(yol)); }
                    catch (Exception e) { Gunluk.Yaz("PDF çizilemedi: " + e.Message); return KabukYazdir(yol); }
                }
                else return KabukYazdir(yol);
                if (sayfalar.Count == 0) return "Dosyada sayfa yok";
                int i = 0;
                using (var pd = new PrintDocument())
                {
                    pd.PrinterSettings.PrinterName = YaziciBul();
                    pd.DocumentName = "Sem - " + Path.GetFileName(yol);
                    pd.PrintController = new StandardPrintController(); // "yazdırılıyor" penceresi çıkmasın
                    pd.OriginAtMargins = false;
                    pd.DefaultPageSettings.Margins = new Margins(0, 0, 0, 0);
                    pd.QueryPageSettings += (s, e) => { var im = sayfalar[i]; e.PageSettings.Landscape = im.Width > im.Height * 1.05; };
                    pd.PrintPage += (s, e) =>
                    {
                        var im = sayfalar[i];
                        // Kenar boşluğu (MarginBounds = 2,5 cm) yerine yazıcının basabildiği alanın tamamı: sayfa tam dolar
                        // (PDF'in kendi kenar boşluğu zaten var). Çizim başlangıcı yazıcının basılabilir alanının köşesidir.
                        var pa = e.PageSettings.PrintableArea;
                        float aw = e.PageSettings.Landscape ? pa.Height : pa.Width, ah = e.PageSettings.Landscape ? pa.Width : pa.Height;
                        if (aw < 100 || ah < 100) { aw = e.PageBounds.Width - 30; ah = e.PageBounds.Height - 30; }
                        float pay = 6; aw -= pay * 2; ah -= pay * 2; // ~1,5 mm: yazıcı kenarı kesmesin
                        float o = Math.Min(aw / im.Width, ah / im.Height);
                        float w = im.Width * o, h = im.Height * o;
                        e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        e.Graphics.DrawImage(im, pay + (aw - w) / 2, pay + (ah - h) / 2, w, h);
                        i++;
                        e.HasMorePages = i < sayfalar.Count;
                    };
                    pd.Print();
                }
                return null;
            }
            catch (Exception e) { return e.Message; }
            finally { foreach (var s in sayfalar) s.Dispose(); }
        }

        static string KabukYazdir(string yol)
        {
            try
            {
                var p = Process.Start(new ProcessStartInfo(yol) { Verb = "print", UseShellExecute = true, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden });
                return null;
            }
            catch { return "Bu dosya türü yazdırılamıyor (" + Path.GetExtension(yol) + "). PDF ya da fotoğraf gönderin."; }
        }

        // ---------------------------------------------------------------- PDF: Windows'un yerleşik PDF çizicisi (Windows.Data.Pdf)
        const string WinRT = ", ContentType=WindowsRuntime";
        static Type T(string ad, string derleme) => Type.GetType(ad + ", " + derleme + WinRT, true);
        static readonly Type Uzanti = Type.GetType("System.WindowsRuntimeSystemExtensions, System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089", true);
        static readonly Type AkisUzanti = Type.GetType("System.IO.WindowsRuntimeStreamExtensions, System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089", true);

        static object Bekle(object islem, Type donus)
        {
            if (donus.IsGenericType)
            {
                var sonucTur = donus.GetGenericArguments()[0];
                var m = Uzanti.GetMethods().First(x => x.Name == "AsTask" && x.IsGenericMethod && x.GetParameters().Length == 1
                    && x.GetParameters()[0].ParameterType.Name.StartsWith("IAsyncOperation`")).MakeGenericMethod(sonucTur);
                var t = (Task)m.Invoke(null, new[] { islem });
                t.Wait(60000);
                return t.GetType().GetProperty("Result").GetValue(t);
            }
            var ma = Uzanti.GetMethods().First(x => x.Name == "AsTask" && !x.IsGenericMethod && x.GetParameters().Length == 1 && x.GetParameters()[0].ParameterType.Name == "IAsyncAction");
            ((Task)ma.Invoke(null, new[] { islem })).Wait(60000);
            return null;
        }

        static object Cagir(Type tur, object nesne, string ad, params object[] arg)
        {
            var m = tur.GetMethods().First(x => x.Name == ad && x.GetParameters().Length == arg.Length);
            var r = m.Invoke(nesne, arg);
            return m.ReturnType.Name.StartsWith("IAsync") ? Bekle(r, m.ReturnType) : r;
        }

        internal static List<Image> PdfSayfalari(string yol, int uzunKenar = 2480, int enCok = 50)
        {
            var tDosya = T("Windows.Storage.StorageFile", "Windows.Storage");
            var tPdf = T("Windows.Data.Pdf.PdfDocument", "Windows.Data.Pdf");
            var tSecenek = T("Windows.Data.Pdf.PdfPageRenderOptions", "Windows.Data.Pdf");
            var tBellek = T("Windows.Storage.Streams.InMemoryRandomAccessStream", "Windows.Storage.Streams");
            var dosya = Cagir(tDosya, null, "GetFileFromPathAsync", Path.GetFullPath(yol));
            var belge = Cagir(tPdf, null, "LoadFromFileAsync", dosya);
            uint adet = (uint)tPdf.GetProperty("PageCount").GetValue(belge);
            var sonuc = new List<Image>();
            for (uint i = 0; i < Math.Min(adet, (uint)enCok); i++)
            {
                var sayfa = tPdf.GetMethod("GetPage").Invoke(belge, new object[] { i });
                var tSayfa = sayfa.GetType();
                var boyut = tSayfa.GetProperty("Size").GetValue(sayfa); // Windows.Foundation.Size (DIP)
                double gen = Convert.ToDouble(boyut.GetType().GetProperty("Width").GetValue(boyut));
                double yuk = Convert.ToDouble(boyut.GetType().GetProperty("Height").GetValue(boyut));
                var sec = Activator.CreateInstance(tSecenek);
                double olcek = uzunKenar / Math.Max(gen, yuk); // varsayılan: uzun kenar ~300 dpi A4
                tSecenek.GetProperty("DestinationWidth").SetValue(sec, (uint)Math.Round(gen * olcek));
                tSecenek.GetProperty("DestinationHeight").SetValue(sec, (uint)Math.Round(yuk * olcek));
                var akis = Activator.CreateInstance(tBellek);
                var render = tSayfa.GetMethods().First(x => x.Name == "RenderToStreamAsync" && x.GetParameters().Length == 2);
                Bekle(render.Invoke(sayfa, new[] { akis, sec }), render.ReturnType);
                var asStream = AkisUzanti.GetMethods().First(x => x.Name == "AsStream" && x.GetParameters().Length == 1 && x.GetParameters()[0].ParameterType.Name == "IRandomAccessStream");
                using (var s = (Stream)asStream.Invoke(null, new[] { akis }))
                {
                    s.Position = 0;
                    var ms = new MemoryStream(); s.CopyTo(ms); ms.Position = 0;
                    sonuc.Add(Image.FromStream(ms));
                }
                (sayfa as IDisposable)?.Dispose();
            }
            return sonuc;
        }
    }

    // ==================================================================== Sem Paylaş penceresi (/paylas)

    /// <summary>Hizmetle konuşan yerel kanal (SemAjanPaylas).</summary>
    class PaylasKanali : IDisposable
    {
        NamedPipeClientStream p; StreamWriter yaz;
        public event Action<string[]> Geldi;

        public bool Baglan()
        {
            try
            {
                // Hizmet dosyaları bu kullanıcının kimliğiyle açar (bürünme izni gerekir)
                p = new NamedPipeClientStream(".", Sabitler.PaylasPipe, PipeDirection.InOut, PipeOptions.Asynchronous, System.Security.Principal.TokenImpersonationLevel.Impersonation);
                p.Connect(3000);
                // Kimliğimize bürünebilecek sunucu yalnız Sem hizmeti olabilir (hizmet dururken açılan sahte boruya bağlanılmaz)
                if (!Yerel.BoruSunucusuHizmetMi(p)) { p.Dispose(); p = null; return false; }
                yaz = new StreamWriter(p, new UTF8Encoding(false)) { AutoFlush = true };
                var oku = new StreamReader(p, new UTF8Encoding(false));
                new Thread(() =>
                {
                    try { string s; while ((s = oku.ReadLine()) != null) Geldi?.Invoke(EkranHatti.Coz(s)); } catch { }
                    Geldi?.Invoke(new[] { "KOPTU" });
                }) { IsBackground = true }.Start();
                return true;
            }
            catch { return false; }
        }

        public void Gonder(params string[] a) { try { lock (this) yaz?.WriteLine(EkranHatti.Paketle(a)); } catch { } }
        public void Dispose() { try { p?.Dispose(); } catch { } }
    }

    class PaylasForm : ModernForm
    {
        readonly List<string> dosyalar = new List<string>();
        readonly BirakmaAlani alan;
        readonly Giris mesaj;
        readonly FlowLayoutPanel liste;
        readonly Buton gonder, yenile;
        readonly Label durum; string hataMetni = "";
        readonly PaylasKanali kanal = new PaylasKanali();
        readonly Dictionary<string, CihazKarti> kartlar = new Dictionary<string, CihazKarti>();
        int bekleyen;
        bool aramaBitti;
        bool tekrar; // son gönderimde başarısız olan var: "Tekrar gönder" yalnız onlara gider

        public PaylasForm(IEnumerable<string> ilk, bool onizleme = false) : base("Sem Paylaş", 516, 444)
        {
            SabitBoyut = true; ShowInTaskbar = true; StartPosition = FormStartPosition.CenterScreen; AllowDrop = true;
            int g = Icerik.Width;

            alan = new BirakmaAlani { Location = new Point(0, 0), Size = new Size(g, Tema.S(60)) };
            alan.Click += (s, e) => DosyaSec();
            alan.Temizle += () => { dosyalar.Clear(); alan.Dosyalar = dosyalar; YeniGonderim(); Guncelle(); };
            Icerik.Controls.Add(alan);

            mesaj = new Giris(false) { Location = new Point(0, Tema.S(68)), Width = g, Ipucu = "Mesaj ekle (isteğe bağlı)" };
            mesaj.TextChanged += (s, e) => { YeniGonderim(); Guncelle(); };
            Icerik.Controls.Add(mesaj);

            var bas = Yazi.Bolum("Kime"); bas.Location = new Point(0, Tema.S(110));
            Icerik.Controls.Add(bas);

            // Cihazlar gri, yuvarlak bir kutuda alt alta (B10); kutu kendi içinde ince çubukla kayar
            int ly = Tema.S(132), lh = Icerik.Height - ly - Tema.S(Olcu.Buton + 12);
            var kutuZemin = new Panel { Location = new Point(0, ly), Size = new Size(g, lh), BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom };
            kutuZemin.Paint += (s, e) => { Tema.Kaliteli(e.Graphics); Tema.Doldur(e.Graphics, new RectangleF(0, 0, kutuZemin.Width - 1, kutuZemin.Height - 1), Tema.S(Olcu.BuyukYaricap), Renk.Alan); };
            // Cihazlar küçük kartlar halinde, satır başına 3 (Osman 1.9.8): adlar sığar, çok cihaz tek bakışta görünür
            liste = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, WrapContents = true, AutoScroll = true, BackColor = Renk.Alan, Padding = new Padding(0) };
            liste.ControlAdded += (s, e) =>
            {
                int ara = Tema.S(6), w = (liste.Parent.ClientSize.Width - 2 * ara - Math.Max(Tema.S(12), SystemInformation.VerticalScrollBarWidth)) / 3;
                e.Control.Width = w; e.Control.Margin = new Padding(0, 0, (liste.Controls.Count - 1) % 3 == 2 ? 0 : ara, ara);
            };
            liste.Paint += (s, e) =>
            {
                if (liste.Controls.Count > 0) return;
                var r = new RectangleF(0, 0, liste.ClientSize.Width - liste.Padding.Horizontal, liste.ClientSize.Height);
                if (!aramaBitti) return;
                Tema.YaziCiz(e.Graphics, "Açık bilgisayar ya da telefon bulunamadı", Tema.Yazi(Tema.Pt.Govde), Renk.Yazi2, new RectangleF(r.X, r.Height / 2 - Tema.S(20), r.Width, Tema.S(20)), StringAlignment.Center);
                Tema.YaziCiz(e.Graphics, "Telefonda LocalSend açıksa burada görünür.", Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi3, new RectangleF(r.X, r.Height / 2, r.Width, Tema.S(20)), StringAlignment.Center);
            };
            var listeKutu = InceKaydirma.Sar(liste);
            int p6 = Tema.S(6);
            listeKutu.SetBounds(p6, p6, g - 2 * p6, lh - 2 * p6); listeKutu.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            kutuZemin.Controls.Add(listeKutu);
            Icerik.Controls.Add(kutuZemin);

            durum = new Label { Text = "Cihazlar aranıyor…", AutoSize = false, Font = Tema.Yazi(Tema.Pt.Govde), ForeColor = Renk.Yazi2, BackColor = Renk.Zemin, AutoEllipsis = true, UseMnemonic = false };
            durum.TextAlign = ContentAlignment.MiddleLeft;
            durum.Click += (s, e) => { if (hataMetni != "" && durum.ForeColor == Renk.Hata) MesajKutusu.Bilgi(this, "Gönderilemedi", hataMetni, true); };
            durum.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
            yenile = new Buton("", Ik.Yenile, ButonTuru.Sade) { Anchor = AnchorStyles.Right | AnchorStyles.Bottom };
            gonder = new Buton("Gönder", Ik.GonderOk, ButonTuru.Birincil) { Anchor = AnchorStyles.Right | AnchorStyles.Bottom };
            gonder.Width = Math.Max(gonder.Width, Tema.S(110));
            gonder.Location = new Point(g - gonder.Width, Icerik.Height - gonder.Height);
            yenile.Location = new Point(gonder.Left - yenile.Width - Tema.S(8), gonder.Top);
            durum.SetBounds(0, gonder.Top, yenile.Left - Tema.S(12), gonder.Height);
            yenile.Click += (s, e) => Ara();
            gonder.Click += (s, e) => Gonder();
            Icerik.Controls.AddRange(new Control[] { durum, yenile, gonder });

            DragEnter += (s, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            DragDrop += (s, e) => Ekle((string[])e.Data.GetData(DataFormats.FileDrop));
            foreach (Control c in new Control[] { alan, liste }) { c.AllowDrop = true; c.DragEnter += (s, e) => e.Effect = DragDropEffects.Copy; c.DragDrop += (s, e) => Ekle((string[])e.Data.GetData(DataFormats.FileDrop)); }

            kanal.Geldi += a => { try { BeginInvoke((Action)(() => KanalGeldi(a))); } catch { } };
            Ekle(ilk);
            Shown += (s, e) =>
            {
                if (onizleme) return;
                if (!kanal.Baglan()) { durum.Text = "Sem Ajan hizmetine ulaşılamadı."; durum.ForeColor = Renk.Hata; return; }
                Ara();
            };
            FormClosed += (s, e) => kanal.Dispose();
            Guncelle();
        }

        // Önizleme yardımcıları (Onizleme.Ekran.cs)
        internal void OnizlemeKanal(params string[] a) => KanalGeldi(a);
        internal void OnizlemeCihaz(string id, bool secili, int durum = 0, float ilerleme = 0, bool uzerinde = false)
        {
            if (!kartlar.TryGetValue(id, out var k)) return;
            k.Secili = secili; k.Durum = durum; k.Ilerleme = ilerleme; k.OnizlemeUzerinde = uzerinde;
            if (durum == 1) bekleyen++;
            Guncelle();
        }
        internal void OnizlemeTikla(string id) => kartlar[id].OnizlemeTikla();
        internal void OnizlemeDurum(string m) => durum.Text = m;

        void DosyaSec()
        {
            using (var o = new OpenFileDialog { Multiselect = true, Title = "Gönderilecek dosyaları seçin" })
                if (o.ShowDialog(this) == DialogResult.OK) Ekle(o.FileNames);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);

        /// <summary>Tek Sem Paylaş penceresi: zaten açıksa dosyalar ona eklenir (sağ tıkta her dosya ayrı işlem olarak gelir).</summary>
        public static void Calistir(IEnumerable<string> yollar)
        {
            var liste = yollar.Where(y => !string.IsNullOrWhiteSpace(y)).ToList();
            var boru = "SemPaylasForm-" + Process.GetCurrentProcess().SessionId;
            bool yeni;
            using (var m = new Mutex(true, @"Local\SemPaylasForm", out yeni))
            {
                if (!yeni)
                {
                    try { AllowSetForegroundWindow(-1); } catch { }
                    for (int i = 0; i < 25; i++)
                    {
                        try
                        {
                            using (var c = new NamedPipeClientStream(".", boru, PipeDirection.Out))
                            {
                                c.Connect(400);
                                using (var w = new StreamWriter(c, new UTF8Encoding(false))) { foreach (var y in liste) w.WriteLine(y); w.WriteLine(""); }
                                return;
                            }
                        }
                        catch { Thread.Sleep(200); }
                    }
                    return;
                }
                var f = new PaylasForm(liste);
                new Thread(() =>
                {
                    while (true)
                    {
                        try
                        {
                            using (var sv = new NamedPipeServerStream(boru, PipeDirection.In, 1))
                            {
                                sv.WaitForConnection();
                                var gelen = new List<string>();
                                using (var r = new StreamReader(sv, new UTF8Encoding(false))) { string l; while ((l = r.ReadLine()) != null && l != "") gelen.Add(l); }
                                while (!f.IsHandleCreated) Thread.Sleep(50);
                                f.BeginInvoke((Action)(() =>
                                {
                                    f.Ekle(gelen);
                                    if (f.WindowState == FormWindowState.Minimized) f.WindowState = FormWindowState.Normal;
                                    f.Activate();
                                }));
                            }
                        }
                        catch { Thread.Sleep(200); }
                    }
                }) { IsBackground = true }.Start();
                Application.Run(f);
            }
        }

        void Ekle(IEnumerable<string> yollar)
        {
            if (yollar == null) return;
            foreach (var y in yollar)
            {
                if (Directory.Exists(y)) { foreach (var f in Directory.GetFiles(y, "*", SearchOption.AllDirectories).Take(500)) if (!dosyalar.Contains(f)) dosyalar.Add(f); }
                else if (File.Exists(y) && !dosyalar.Contains(y)) dosyalar.Add(y);
            }
            alan.Dosyalar = dosyalar;
            YeniGonderim();
            Guncelle();
        }

        /// <summary>Dosya, mesaj ya da seçim değişti: sonraki gönderim seçili herkese gider.</summary>
        void YeniGonderim()
        {
            if (!tekrar) return;
            tekrar = false;
            if (gonder != null) gonder.Text = "Gönder";
        }

        void Ara()
        {
            foreach (var k in kartlar.Values) k.Dispose();
            kartlar.Clear(); liste.Controls.Clear(); aramaBitti = false; liste.Invalidate();
            durum.Text = "Cihazlar aranıyor…"; durum.ForeColor = Renk.Yazi2;
            yenile.Enabled = false;
            kanal.Gonder("CIHAZLAR");
        }

        void KanalGeldi(string[] a)
        {
            switch (a[0])
            {
                case "CIHAZ":
                {
                    if (kartlar.ContainsKey(a[1])) break;
                    var k = new CihazKarti(a[1], a[2], a[3], a[4], a[5], a.Length > 6 ? a[6] : "");
                    k.Click += (s, e) =>
                    {
                        if (bekleyen != 0) return;
                        k.Secili = !k.Secili;
                        YeniGonderim();
                        SecimBilgisi();
                        Guncelle();
                    };
                    kartlar[a[1]] = k; liste.Controls.Add(k);
                    break;
                }
                case "SON":
                    yenile.Enabled = true;
                    aramaBitti = true; liste.Invalidate();
                    if (bekleyen == 0) SecimBilgisi();
                    Guncelle();
                    break;
                case "ILERLEME":
                {
                    CihazKarti k; int y;
                    if (kartlar.TryGetValue(a[1], out k) && int.TryParse(a[2], out y)) { k.Ilerleme = y / 100f; k.Durum = 1; k.Invalidate(); }
                    break;
                }
                case "BITTI":
                {
                    CihazKarti k;
                    if (kartlar.TryGetValue(a[1], out k)) { k.Durum = a[2] == "1" ? 2 : 3; k.Not = a[3]; k.Invalidate(); }
                    bekleyen = Math.Max(0, bekleyen - 1);
                    if (bekleyen == 0)
                    {
                        int ok = kartlar.Values.Count(x => x.Durum == 2), hata = kartlar.Values.Count(x => x.Durum == 3);
                        // Hatanın tamamı aşağıda okunur; sığmazsa tıklayınca tam metin açılır
                        hataMetni = string.Join("\n", kartlar.Values.Where(x => x.Durum == 3).Select(x => x.Ad + ": " + x.Not));
                        durum.Text = hata == 0 ? "Gönderildi" + (ok > 1 ? " (" + ok + " cihaz)" : "") : (ok > 0 ? ok + " başarılı. " : "") + hataMetni;
                        durum.AutoEllipsis = true; durum.Cursor = hata > 0 ? Cursors.Hand : Cursors.Default;
                        durum.ForeColor = hata == 0 ? Renk.YesilKoyu : Renk.Hata;
                        tekrar = hata > 0;
                        gonder.Text = tekrar ? "Tekrar gönder" : "Gönder";
                        Guncelle();
                    }
                    break;
                }
                case "KOPTU":
                    if (!IsDisposed && bekleyen > 0) { durum.Text = "Hizmet bağlantısı koptu."; durum.ForeColor = Renk.Hata; bekleyen = 0; Guncelle(); }
                    break;
            }
        }

        void SecimBilgisi()
        {
            int secili = kartlar.Values.Count(k => k.Secili);
            durum.ForeColor = Renk.Yazi2;
            durum.Cursor = Cursors.Default;
            durum.Text = secili > 0 ? secili + " cihaz seçili" : kartlar.Count == 0 ? "Cihaz bulunamadı" :
                kartlar.Count + " cihaz bulundu" + (kartlar.Values.Any(k => k.Tur == "telefon") ? "" : " · telefonda LocalSend'i açın");
        }

        void Guncelle()
        {
            bool icerik = dosyalar.Count > 0 || mesaj.Text.Trim() != "";
            gonder.Enabled = bekleyen == 0 && icerik && kartlar.Values.Any(k => k.Secili);
        }

        void Gonder()
        {
            var hedefler = kartlar.Values.Where(k => k.Secili && (!tekrar || k.Durum == 3)).ToList();
            if (hedefler.Count == 0) return;
            bekleyen = hedefler.Count;
            // Tekrar gönderirken başarılı olanların durumu kalır, yalnız başarısızlar yeniden denenir
            foreach (var k in kartlar.Values) if (!tekrar || k.Durum == 3 || !k.Secili) { k.Durum = 0; k.Not = ""; k.Ilerleme = 0; k.Invalidate(); }
            tekrar = false;
            durum.Text = "Gönderiliyor… Alıcı onayı bekleniyor."; durum.ForeColor = Renk.Yazi2;
            foreach (var k in hedefler) { k.Durum = 1; k.Invalidate(); kanal.Gonder("GONDER", k.Id, string.Join("\n", dosyalar), mesaj.Text.Trim()); }
            Guncelle();
        }

        /// <summary>Kesik çizgili bırakma alanı.</summary>
        class BirakmaAlani : Control
        {
            public event Action Temizle;
            List<string> d = new List<string>();
            bool uzerinde;
            Rectangle temizleAlan;
            long toplam;
            public List<string> Dosyalar
            {
                set
                {
                    // Her boyamada (özellikle ağ sürücülerinde) dosyalara yeniden erişme.
                    d = value.ToList(); toplam = 0;
                    foreach (var f in d) try { toplam += new FileInfo(f).Length; } catch { }
                    Invalidate();
                }
            }

            public BirakmaAlani()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
                BackColor = Renk.Zemin; Cursor = Cursors.Hand;
            }
            protected override void OnMouseEnter(EventArgs e) { uzerinde = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { uzerinde = false; Invalidate(); base.OnMouseLeave(e); }
            protected override void OnMouseClick(MouseEventArgs e)
            {
                if (d.Count > 0 && temizleAlan.Contains(e.Location)) { Temizle?.Invoke(); return; }
                base.OnClick(e);
            }
            protected override void OnClick(EventArgs e) { }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; Tema.Kaliteli(g);
                g.Clear(BackColor);
                var r = new RectangleF(1, 1, Width - 3, Height - 3);
                using (var p = Tema.Yuvarlak(r, Tema.S(Olcu.KartYaricap)))
                {
                    if (uzerinde) using (var b = new SolidBrush(Renk.Ton(Renk.Mavi, 0.05))) g.FillPath(b, p);
                    using (var pen = new Pen(uzerinde ? Renk.Mavi : Renk.CizgiKoyu, Tema.S(1.2f)) { DashPattern = new[] { 4f, 3f } }) g.DrawPath(pen, p);
                }
                // Solda mavi zeminli klasör karesi, yanında iki satır, sağda bağlantılar
                var ik = new RectangleF(Tema.S(16), (Height - Tema.S(36)) / 2f, Tema.S(36), Tema.S(36));
                Tema.Doldur(g, ik, Tema.S(8), Renk.VurguZemin);
                Tema.Ikon(g, d.Count == 0 ? Ik.BulutYukle : d.Count == 1 ? Ik.Dosya : Ik.Klasor, ik, 18, Renk.Mavi);
                float x = ik.Right + Tema.S(14);
                var fb = Tema.Yazi(Tema.Pt.Govde);
                string ekle = d.Count == 0 ? "Seç" : "Ekle";
                float ew = Tema.Olc(g, ekle, fb), tw = d.Count == 0 ? 0 : Tema.Olc(g, "Temizle", fb);
                float sag = Width - Tema.S(18) - tw - (tw > 0 ? Tema.S(18) : 0) - ew;
                string baslik, alt;
                if (d.Count == 0) { baslik = "Dosyaları buraya sürükleyin"; alt = "ya da seçmek için tıklayın"; }
                else
                {
                    baslik = (d.Count == 1 ? Path.GetFileName(d[0]) : d.Count + " dosya") + "  ·  " + Boyut(toplam);
                    alt = d.Count == 1 ? Path.GetDirectoryName(d[0]) : string.Join(", ", d.Take(3).Select(Path.GetFileName)) + (d.Count > 3 ? "…" : "");
                }
                Tema.YaziCiz(g, baslik, Tema.YaziKalin(Tema.Pt.Govde), Renk.Yazi, new RectangleF(x, Height / 2f - Tema.S(19), sag - x - Tema.S(12), Tema.S(18)));
                Tema.YaziCiz(g, alt, Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(x, Height / 2f + Tema.S(1), sag - x - Tema.S(12), Tema.S(18)));
                Tema.YaziCiz(g, ekle, fb, Renk.Mavi, new RectangleF(sag, 0, ew + Tema.S(2), Height));
                if (d.Count > 0)
                {
                    temizleAlan = new Rectangle((int)(Width - Tema.S(18) - tw - Tema.S(6)), (Height - Tema.S(30)) / 2, (int)tw + Tema.S(12), Tema.S(30));
                    Tema.YaziCiz(g, "Temizle", fb, Renk.Yazi2, new RectangleF(Width - Tema.S(18) - tw, 0, tw + Tema.S(2), Height));
                }
            }

            static string Boyut(long b) => b >= 1024 * 1024 ? (b / 1024.0 / 1024).ToString("0.0") + " MB" : Math.Max(1, b / 1024) + " KB";
        }

        /// <summary>Küçük cihaz kartı (1.9.8): üstte renkli simge karesi (bilgisayar mavi, telefon turuncu) ve sağda seçim dairesi,
        /// altta ad ve durum. Seçiliyken mavi çerçeve + açık mavi zemin; gönderirken en altta ince ilerleme çubuğu.</summary>
        class CihazKarti : Control
        {
            public readonly string Id, Ad, Alt, Simge, Tur;
            bool secili;
            public bool Secili
            {
                get => secili;
                set { if (secili != value) { secili = value; Invalidate(); } }
            }
            public int Durum; // 0 boş, 1 gönderiliyor, 2 tamam, 3 hata
            public float Ilerleme;
            public string Not = "";
            bool uzerinde;
            readonly Color renk;

            public CihazKarti(string id, string ad, string grupYaModel, string simge, string tur, string grupAd = "")
            {
                Id = id; Ad = ad; Tur = tur;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
                BackColor = Renk.Alan; Cursor = Cursors.Hand;
                Size = Tema.S(144, 78); Margin = Padding.Empty;
                if (tur == "telefon" || tur == "diger") { Simge = Ik.Telefon; Alt = (grupYaModel != "" ? grupYaModel + "  ·  " : "") + "Telefon"; renk = Renk.Turuncu; }
                else
                {
                    Simge = simge != "" ? simge : Ik.Ekran;
                    Alt = tur == "yonetici" ? "Yönetici" : grupAd != "" ? grupAd : Yonetici.Gruplar.Ad(grupYaModel == "" ? Yonetici.Gruplar.Varsayilan : grupYaModel);
                    renk = Renk.Mavi;
                }
            }

            protected override void OnMouseEnter(EventArgs e) { uzerinde = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { uzerinde = false; Invalidate(); base.OnMouseLeave(e); }

            public void OnizlemeTikla() => OnClick(EventArgs.Empty);
            /// <summary>Önizleme: üzerine gelinmiş gibi.</summary>
            public bool OnizlemeUzerinde { set { uzerinde = value; } }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; Tema.Kaliteli(g); g.Clear(BackColor);
                var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
                var zemin = Secili ? Renk.VurguZemin : uzerinde ? Color.FromArgb(0xFB, 0xFB, 0xFC) : Renk.Yuzey;
                Tema.Doldur(g, r, Tema.S(Olcu.Yaricap), zemin, Secili ? Renk.Mavi : Renk.Cizgi);
                float p = Tema.S(8);
                var ik = new RectangleF(p, p, Tema.S(24), Tema.S(24));
                Tema.IkonKare(g, ik, Simge, renk);
                // Sağ üstte seçim dairesi: seçili mavi dolu + tik, değilse ince halka; hata kırmızı
                float c = Tema.S(16);
                var d = new RectangleF(Width - p - c, p + (ik.Height - c) / 2f, c, c);
                if (Durum == 3) Tema.Ikon(g, Ik.HataDaire, d, 16, Renk.Hata);
                else if (Durum == 2) Tema.Ikon(g, Ik.TikDaire, d, 16, Renk.Yesil);
                else if (Secili) { using (var b = new SolidBrush(Renk.Mavi)) g.FillEllipse(b, d); Tema.Ikon(g, Ik.Tik, d, 10, Color.White, 2f); }
                else using (var pen = new Pen(Renk.Yazi3, Tema.S(1.2f))) g.DrawEllipse(pen, d);
                string alt = Durum == 2 ? "Gönderildi" : Durum == 3 ? (Not != "" ? Not : "Gönderilemedi") : Durum == 1 ? (Ilerleme > 0 ? "Gönderiliyor %" + (int)(Ilerleme * 100) : "Onay bekleniyor…") : Alt;
                var altRenk = Durum == 2 ? Renk.YesilKoyu : Durum == 3 ? Renk.HataKoyu : Durum == 1 ? Renk.MaviKoyu : Renk.Yazi2;
                float w = Width - 2 * p, y = ik.Bottom + Tema.S(4);
                Tema.YaziCiz(g, Ad, Tema.YaziKalin(Tema.Pt.Govde), Renk.Yazi, new RectangleF(p, y, w, Tema.S(18)));
                Tema.YaziCiz(g, alt, Tema.Yazi(Tema.Pt.Ikincil), altRenk, new RectangleF(p, y + Tema.S(18), w, Tema.S(16)));
                if (Durum == 1 && Ilerleme > 0) Tema.Ilerleme(g, new RectangleF(p, Height - Tema.S(7), w, Tema.S(3)), Ilerleme);
            }
        }
    }
}
