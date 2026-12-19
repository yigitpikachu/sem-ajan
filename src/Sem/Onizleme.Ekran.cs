// Önizleme sahneleri: diğer bilgisayarların ekranları (tepsi menüsü, Sem Paylaş, köşe kartları, kapanma uyarısı, duyuru,
// sorun bildir, uzaktan kontrol hapı, tuş göstergesi). Sahte veri; gerçek kişi/öğrenci yok.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Sem.Ajan;

namespace Sem.Arayuz
{
    static partial class Onizleme
    {
        static partial void EkranSahneleri(List<(string, Func<Bitmap>)> l)
        {
            l.Add(("80-tepsi-menusu", TepsiMenusuResmi));
            l.Add(("81-sem-paylas-bos", () => Pencere(new PaylasForm(new string[0], onizleme: true))));
            l.Add(("81b-sem-paylas-secim", () =>
            {
                var f = new PaylasForm(Array.Empty<string>(), onizleme: true);
                foreach (var ad in new[] { "Müdür", "İdare", "Öğretmen", "Mücahit", "Kurucu", "Ofis", "Toplantı" })
                    f.OnizlemeKanal("CIHAZ", ad, ad, "", "", "pc", "Bilgisayar");
                f.OnizlemeKanal("SON");
                f.OnizlemeTikla("İdare");
                f.OnizlemeTikla("Müdür");
                f.OnizlemeTikla("Müdür");
                return Pencere(f);
            }));
            l.Add(("82-sem-paylas-gonderiyor", SemPaylasGonderiyor));
            l.Add(("83-kose-karti-gelen-dosya", () => Pencere(new SoruKarti("dosya", "Galaxy A54 dosya gönderiyor", "- veli-izin.pdf  (240 KB)\n- foto-1.jpg  (2,1 MB)\nToplam 2,3 MB", 24, c => { }))));
            l.Add(("84-kose-karti-mudur-yazdir", () => Pencere(new SoruKarti("mudur", "Ayşe'nin iPhone'u dosya gönderiyor", "- ders-plani-hafta-12.pdf  (1,4 MB)\n- etkinlik-fotografi-uzun-adli-dosya.jpg  (3,2 MB)\n- liste.xlsx  (48 KB)\n- not.txt  (2 KB)\n… ve 2 dosya daha\nToplam 4,9 MB", 120, c => { }))));
            l.Add(("85-kose-karti-mesaj", () => YanYana(
                Pencere(new MetinKarti("Müdür", "Toplantı 15:00'te idari katta, dosyaları getirin lütfen.", "ls:1", true)),
                Pencere(new MetinKarti("Mücahit", "Yarın sabah servis 08:15'te kalkıyor. Öğrenci listesini kapıya asabilir misiniz? Ayrıca veli toplantısı için salon anahtarı bende, isteyen alabilir.")))));
            l.Add(("86-bildirim-kartlari", () => AltAlta(
                Pencere(new BildirimForm("Ayşe'nin iPhone'u, Mücahit dosya gönderdi", "5 dosya\nAçmak için tıklayın", Ik.KlasorAc, Renk.Mavi, () => { })),
                Pencere(new BildirimForm("Rapor kontrol bekliyor", "rapor-taramasi-0412.pdf\nOnaylamak için tıklayın", Ik.Goz, Renk.Turuncu, () => { })),
                Pencere(new BildirimForm("Sorun bildirildi", "Yönetime iletildi. En kısa sürede bakılacak.", Ik.TikDaire, Renk.Yesil)),
                Pencere(new BildirimForm("Yazdırılamadı", "foto-1.jpg\nYazıcı çevrim dışı.", Ik.Uyari, Renk.Hata, () => { })))));
            l.Add(("87-kapanma-uyarisi", () => { var f = new UyariForm(null, 299, 2, 15, "Mesai bitti, bilgisayar otomatik olarak kapanacak."); f.OnizlemeToplam(380); return Pencere(f); }));
            l.Add(("88-kapanma-uyarisi-sifre", () => { var f = new UyariForm(null, 184, 1, 15, "Mesai bitti, bilgisayar otomatik olarak kapanacak."); f.OnizlemeToplam(380); f.OnizlemeSifre("Şifre yanlış, tekrar deneyin."); return Pencere(f); }));
            l.Add(("89-yeniden-baslatma-uyarisi", () => { var f = new UyariForm(null, 58, 0, 15, "Yönetici bu bilgisayarı yeniden başlatıyor.", true); f.OnizlemeToplam(120); return Pencere(f); }));
            l.Add(("92-sorun-bildir", () => Pencere(new SorunForm(null, SahteEkranJpeg()))));
            l.Add(("93-duyuru-ekrani", () => DuyuruResmi("Cuma günü yapılacak veli toplantısı gelecek haftaya alındı. Yeni tarih için idareyle görüşebilirsiniz.", "Veli toplantısı ertelendi")));
            l.Add(("94-duyuru-ekrani-uzun", () => DuyuruResmi(string.Join("\n\n", Enumerable.Range(1, 9).Select(i => i + ". madde: Servis saatleri, veli görüşmeleri ve rapor teslimleriyle ilgili bu haftaki düzenlemeler aşağıdadır. Lütfen okuyup ekibinize de iletin.")), "Bu haftanın düzenlemeleri")));
            l.Add(("95-uzaktan-kontrol-ve-izleme", HapResmi));
            l.Add(("96-tus-gostergesi", () => Cizim(2 * 360, 2 * 120, g =>
            {
                MasaustuCiz(g, 2 * 360, 2 * 120);
                int i = 0;
                foreach (var (caps, acik) in new[] { (true, true), (true, false), (false, true), (false, false) })
                    using (var b = TusGostergesi.OnizlemeResmi(caps, acik)) { g.DrawImage(b, (i % 2) * 360 + (360 - b.Width) / 2, (i / 2) * 120 + (120 - b.Height) / 2); i++; }
            })));
        }

        static Bitmap AltAlta(params Bitmap[] l)
        {
            var b = new Bitmap(l.Max(x => x.Width), l.Sum(x => x.Height));
            using (var g = Graphics.FromImage(b)) { g.Clear(Arka); int y = 0; foreach (var i in l) { g.DrawImage(i, 0, y); y += i.Height; i.Dispose(); } }
            return b;
        }

        /// <summary>Sahte masaüstü zemini (duvar kâğıdı + iki pencere).</summary>
        static void MasaustuCiz(Graphics g, int w, int h)
        {
            Tema.Kaliteli(g);
            using (var br = new LinearGradientBrush(new Rectangle(0, 0, w, h), Color.FromArgb(0x9F, 0xC4, 0xDD), Color.FromArgb(0xDF, 0xD8, 0xD0), 35f)) g.FillRectangle(br, 0, 0, w, h);
        }

        static Bitmap SahteMasaustu(int w, int h)
        {
            var b = new Bitmap(w, h);
            using (var g = Graphics.FromImage(b))
            {
                MasaustuCiz(g, w, h);
                Tema.Doldur(g, new RectangleF(w * 0.08f, h * 0.1f, w * 0.5f, h * 0.55f), 8, Color.FromArgb(225, 255, 255, 255));
                Tema.Doldur(g, new RectangleF(w * 0.4f, h * 0.3f, w * 0.48f, h * 0.5f), 8, Color.FromArgb(245, 255, 255, 255));
                using (var br = new SolidBrush(Color.FromArgb(0x33, 0x55, 0x77))) for (int i = 0; i < 8; i++) g.FillRectangle(br, w * 0.44f, h * 0.36f + i * 22, w * (0.25f + (i % 3) * 0.06f), 8);
                using (var br = new SolidBrush(Color.FromArgb(170, 255, 255, 255))) g.FillRectangle(br, 0, h - 40, w, 40);
            }
            return b;
        }

        static string SahteEkranJpeg()
        {
            using (var b = SahteMasaustu(640, 400)) using (var ms = new MemoryStream()) { b.Save(ms, ImageFormat.Jpeg); return Convert.ToBase64String(ms.ToArray()); }
        }

        static Bitmap DuyuruResmi(string metin, string baslik)
        {
            int w = Tema.S(1280), h = Tema.S(800);
            using (var arka = SahteMasaustu(w, h))
            {
                var f = new DuyuruForm(metin, baslik, null, new Rectangle(0, 0, w, h), arka);
                return Pencere(f, 0);
            }
        }

        static Bitmap TepsiMenusuResmi()
        {
            int w = 420, h = 240;
            return Cizim(w, h, g =>
            {
                MasaustuCiz(g, w, h);
                var ogeler = new[] { ("Dosya gönder…", Ik.GonderOk), ("Sem Dosyalar", Ik.Klasor), (null, null), ("Sorun bildir…", Ik.Uyari) };
                int mw = Tema.S(220), x = Tema.S(130), y0 = Tema.S(56), y = y0 + Tema.S(5);
                int mh = Tema.S(5) * 2 + ogeler.Sum(o => o.Item1 == null ? Tema.S(9) : Tema.S(Olcu.Satir));
                Tema.YuzenKart(g, new RectangleF(x, y0, mw, mh), Tema.S(Olcu.KartYaricap), Renk.Yuzey, 0.6f);
                int i = 0;
                foreach (var (m, ik) in ogeler)
                {
                    if (m == null) { TepsiMenusu.AyracCiz(g, new Rectangle(x + Tema.S(5), y, mw - Tema.S(10), Tema.S(9))); y += Tema.S(9); continue; }
                    TepsiMenusu.OgeCiz(g, new Rectangle(x + Tema.S(5), y, mw - Tema.S(10), Tema.S(Olcu.Satir)), m, ik, i++ == 0);
                    y += Tema.S(Olcu.Satir);
                }
            });
        }

        static Bitmap SemPaylasGonderiyor()
        {
            var k = Path.Combine(Path.GetTempPath(), "sem-onizleme-paylas");
            Directory.CreateDirectory(k);
            var yollar = new[] { ("kis.png", 2100000), ("yaz.png", 2600000), ("otizm.png", 2300000) }.Select(x =>
            {
                var y = Path.Combine(k, x.Item1);
                if (!File.Exists(y) || new FileInfo(y).Length != x.Item2) File.WriteAllBytes(y, new byte[x.Item2]);
                return y;
            }).ToList();
            var f = new PaylasForm(yollar, onizleme: true);
            f.OnizlemeKanal("CIHAZ", "1", "Müdür", "", "", "yonetici", "");
            f.OnizlemeKanal("CIHAZ", "2", "Mücahit", "", "", "pc", "İdare");
            f.OnizlemeKanal("CIHAZ", "3", "Ayşe'nin iPhone'u", "", "", "telefon", "");
            f.OnizlemeKanal("CIHAZ", "4", "Galaxy A54", "LocalSend", "", "telefon", "");
            f.OnizlemeKanal("SON");
            f.OnizlemeCihaz("2", true, 1, 0.64f, true);
            f.OnizlemeCihaz("3", true, 2);
            f.OnizlemeDurum("Gönderiliyor… Alıcı onayı bekleniyor.");
            return Pencere(f);
        }

        static Bitmap HapResmi()
        {
            int w = 560, h = 120;
            return Cizim(w, h, g =>
            {
                MasaustuCiz(g, w, h);
                foreach (var (m, ik, y) in new[] { ("Yönetici bu bilgisayara bağlı", "", 20), ("Yönetici ekranı görüntüledi", Ik.Goz, 68) })
                {
                    var sz = Hap.Boyut(m);
                    var st = g.Save();
                    g.TranslateTransform((w - sz.Width) / 2, Tema.S(y));
                    Tema.Doldur(g, new RectangleF(0, 0, sz.Width, sz.Height), sz.Height / 2f, Color.FromArgb(240, Renk.Yazi));
                    Hap.Ciz(g, sz.Width, sz.Height, m, ik);
                    g.Restore(st);
                }
            });
        }
    }
}
