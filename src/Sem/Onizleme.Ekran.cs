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
            l.Add(("80-tepsi-menusu", () => TepsiMenusuResmi(true)));
            l.Add(("80b-tepsi-paylasim-kapali", () => TepsiMenusuResmi(false)));
            l.Add(("81-sem-paylas-bos", () => Pencere(new PaylasForm(new string[0], onizleme: true))));
            l.Add(("81b-sem-paylas-secim", () =>
            {
                var f = Paylas(1, 7);
                f.OnizlemeTikla("2"); f.OnizlemeTikla("3"); f.OnizlemeTikla("3");
                return Pencere(f);
            }));
            l.Add(("81c-sem-paylas-kimse-yok", () => { var f = Paylas(2, 0); return Pencere(f); }));
            l.Add(("81d-sem-paylas-cok-dosya", () => { var f = Paylas(9, 14); f.OnizlemeTikla("1"); f.OnizlemeTikla("4"); f.OnizlemeNot("Hafta sonu etkinliğinin fotoğrafları"); return Pencere(f); }));
            l.Add(("81e-sem-paylas-hata", () =>
            {
                var f = Paylas(3, 6); f.OnizlemeKanali = a => true;
                foreach (var i in new[] { "1", "2", "4" }) f.OnizlemeTikla(i);
                Bas(f, "Gönder (3 kişi)");
                f.OnizlemeKanal("BITTI", "1", "1", "3 dosya gönderildi"); f.OnizlemeKanal("BITTI", "2", "0", "Karşı taraf dosyayı almayı reddettiği için gönderim eddedildi"); f.OnizlemeKanal("BITTI", "4", "0", "Gönderilemedi: bağlanılamadı");
                return Pencere(f);
            }));
            l.Add(("81f-sem-paylas-bitti", () =>
            {
                var f = Paylas(3, 6); f.OnizlemeKanali = a => true; f.OnizlemeTikla("2"); Bas(f, "Gönder");
                f.OnizlemeKanal("BITTI", "2", "1", "3 dosya gönderildi");
                return Pencere(f);
            }));
            l.Add(("81g-sem-paylas-hizmet-yok", () => { var f = Paylas(1, 0, false); f.OnizlemeKanal("KOPTU"); return Pencere(f); }));
            l.Add(("81h-sem-paylas-surukle", () => { var f = Paylas(0, 4); f.OnizlemeSurukle(); return Pencere(f); }));
            l.Add(("81i-sem-paylas-surukle-ek", () => { var f = Paylas(2, 4); f.OnizlemeSurukle(); return Pencere(f); }));
            l.Add(("81j-sem-paylas-okunuyor", () => { var f = Paylas(0, 4); f.OnizlemeTikla("2"); f.OnizlemeOkunuyor(); return Pencere(f); }));
            l.Add(("81k-sem-paylas-yalniz-not", () =>
            {
                var f = Paylas(0, 4); f.OnizlemeKanali = a => true; f.OnizlemeNot("Toplantı 15:00'e alındı."); f.OnizlemeTikla("2"); Bas(f, "Gönder");
                f.OnizlemeKanal("BITTI", "2", "1", "not iletildi"); return Pencere(f);
            }));
            l.Add(("81l-sem-paylas-tek-hata", () =>
            {
                var f = Paylas(1, 6); f.OnizlemeKanali = a => true; f.OnizlemeTikla("5"); Bas(f, "Gönder");
                f.OnizlemeKanal("BITTI", "5", "0", "Bu bilgisayarda açık oturum yok, dosya bırakılamadı"); return Pencere(f);
            }));
            l.Add(("82-sem-paylas-gonderiyor", SemPaylasGonderiyor));
            l.Add(("83-kose-karti-gelen-dosya", () => Pencere(new SoruKarti("dosya", "Galaxy A54 dosya gönderiyor", "- veli-izin.pdf  (240 KB)\n- foto-1.jpg  (2,1 MB)\nToplam 2,3 MB", 24, c => { }))));
            l.Add(("84-kose-karti-mudur-yazdir", () => Pencere(new SoruKarti("mudur", "Ayşe'nin iPhone'u dosya gönderiyor", "- ders-plani-hafta-12.pdf  (1,4 MB)\n- etkinlik-fotografi-uzun-adli-dosya.jpg  (3,2 MB)\n- liste.xlsx  (48 KB)\n- not.txt  (2 KB)\n… ve 2 dosya daha\nToplam 4,9 MB", 120, c => { }))));
            l.Add(("84b-kose-karti-uzun-ad", () => Pencere(new SoruKarti("dosya", "Özel Eğitim Koordinatörlüğü Toplantı Salonu Bilgisayarı dosya gönderiyor", "- 2026-2027 Güz Dönemi Bireyselleştirilmiş Eğitim Programı Değerlendirme Tutanağı (son hali).docx  (12,4 MB)\nToplam 12,4 MB", 11, c => { }))));
            l.Add(("85-kose-karti-mesaj", () => YanYana(
                Pencere(new MetinKarti("Müdür", "Toplantı 15:00'te idari katta, dosyaları getirin lütfen.", "ls:1", true)),
                Pencere(new MetinKarti("Mücahit", "Yarın sabah servis 08:15'te kalkıyor. Öğrenci listesini kapıya asabilir misiniz? Ayrıca veli toplantısı için salon anahtarı bende, isteyen alabilir.")))));
            l.Add(("85b-kose-karti-yanit", () => { var f = new MetinKarti("Müdür", "Toplantı 15:00'te idari katta, dosyaları getirin lütfen.", "ls:1", true); var _ = f.Handle; Bas(f, "Yanıtla"); return Pencere(f); }));
            l.Add(("85c-kose-karti-yanit-durumlari", () => YanYana(MesajYanit("KOPTU"), MesajYanit("BITTI", "ls:1", "1", ""))));
            l.Add(("85d-kose-karti-uzun-mesaj", () => Pencere(new MetinKarti("Özel Eğitim Koordinatörlüğü Toplantı Salonu Bilgisayarı", string.Concat(Enumerable.Repeat("Yarın sabah servis 08:15'te kalkıyor, öğrenci listesini kapıya asabilir misiniz? ", 9)), "ls:1", true))));
            l.Add(("86-bildirim-kartlari", () => AltAlta(
                Pencere(new BildirimForm("Ayşe'nin iPhone'u, Mücahit dosya gönderdi", "5 dosya, Sem Dosyalar klasöründe", Ik.KlasorAc, Renk.Mavi, () => { }, "Klasörü aç", true)),
                Pencere(new BildirimForm("Rapor kontrol bekliyor", "rapor-taramasi-0412.pdf", Ik.Goz, Renk.Turuncu, () => { }, "Raporu kontrol et", true)),
                Pencere(new BildirimForm("Dosya alınıyor", "Galaxy A54 gönderiyor. Bitince klasör açılacak.", Ik.Indir, Renk.Mavi, kalici: true)),
                Pencere(new BildirimForm("Sorun bildirildi", "Yönetime iletildi. En kısa sürede bakılacak.", Ik.TikDaire, Renk.Yesil)),
                Pencere(new BildirimForm("Yazdırılamadı", "foto-1.jpg\nYazıcı çevrim dışı.", Ik.Uyari, Renk.Hata, () => { }, "Klasörü aç", true)))));
            l.Add(("86b-kose-kartlari-ust-uste", KoseKartlari));
            l.Add(("87b-kapanma-kosede", () => Pencere(new KapanmaKarti("Bilgisayar kapanacak", DateTime.Now.AddSeconds(299)))));
            l.Add(("87-kapanma-uyarisi", () => { var f = new UyariForm(null, 299, 2, 15, "Mesai bitti, bilgisayar otomatik olarak kapanacak."); f.OnizlemeToplam(380); return Pencere(f); }));
            l.Add(("88-kapanma-uyarisi-sifre", () => { var f = new UyariForm(null, 184, 1, 15, "Mesai bitti, bilgisayar otomatik olarak kapanacak."); f.OnizlemeToplam(380); f.OnizlemeSifre("Şifre yanlış, tekrar deneyin."); return Pencere(f); }));
            l.Add(("89-yeniden-baslatma-uyarisi", () => { var f = new UyariForm(null, 58, 0, 15, "Yönetici bu bilgisayarı yeniden başlatıyor.", true); f.OnizlemeToplam(120); return Pencere(f); }));
            l.Add(("93-gelenler", () => Pencere(new GelenlerForm(SahteGelenler, () => { }))));
            l.Add(("93b-gelenler-bos", () => Pencere(new GelenlerForm(() => new List<Sem.Mantik.Gelen>(), () => { }))));
            l.Add(("93c-gelenler-tur-bos", () => { var f = new GelenlerForm(() => SahteGelenler().Where(x => x.Tur == Sem.Mantik.GelenTur.Dosya).ToList(), () => { }); f.OnizlemeSuz(3); return Pencere(f); }));
            l.Add(("93d-gelenler-okunamadi", () => Pencere(new GelenlerForm(() => { throw new IOException("Dosya başka bir program tarafından kullanılıyor."); }, () => { }))));
            l.Add(("92-sorun-bildir", () => Pencere(new SorunForm(null, SahteEkranJpeg()))));
            l.Add(("92b-sorun-goruntusuz", () => Pencere(new SorunForm(null, ""))));
            l.Add(("92c-sorun-gonderiliyor", () => Pencere(Sorun(true))));
            l.Add(("92d-sorun-hata", () => Pencere(Sorun(false))));
            l.Add(("92e-sorun-goruntu-buyuk", () => { using (var r = SahteMasaustu(1366, 768)) return Pencere(SorunForm.ResimPenceresi(r, new Size(1366, 728))); }));
            l.Add(("93-duyuru-ekrani", () => DuyuruResmi("Cuma günü yapılacak veli toplantısı gelecek haftaya alındı. Yeni tarih için idareyle görüşebilirsiniz.", "Veli toplantısı ertelendi")));
            l.Add(("94-duyuru-ekrani-uzun", () => DuyuruResmi(string.Join("\n\n", Enumerable.Range(1, 9).Select(i => i + ". madde: Servis saatleri, veli görüşmeleri ve rapor teslimleriyle ilgili bu haftaki düzenlemeler aşağıdadır. Lütfen okuyup ekibinize de iletin.")), "Bu haftanın düzenlemeleri")));
            l.Add(("95-uzaktan-kontrol-ve-izleme", HapResmi));
            l.Add(("96-tus-gostergesi", () => Cizim(2 * Tema.S(360), 2 * Tema.S(120), g =>
            {
                int kw = Tema.S(360), kh = Tema.S(120); MasaustuCiz(g, 2 * kw, 2 * kh);
                int i = 0;
                foreach (var (caps, acik) in new[] { (true, true), (true, false), (false, true), (false, false) })
                    using (var b = TusGostergesi.OnizlemeResmi(caps, acik)) { g.DrawImage(b, (i % 2) * kw + (kw - b.Width) / 2, (i / 2) * kh + (kh - b.Height) / 2); i++; }
            })));
        }

        static SorunForm Sorun(bool ulasir)
        {
            var f = new SorunForm(null, SahteEkranJpeg()) { OnizlemeKanali = a => ulasir }; var _ = f.Handle;
            f.OnizlemeNot("Yazıcı kâğıt sıkıştı diyor, kapağı açtım ama kâğıt görünmüyor."); Bas(f, "Gönder"); return f;
        }

        /// <summary>Aynı anda açık kartlar: 1366x768 ekranda gerçek dizilişle.</summary>
        static Bitmap KoseKartlari()
        {
            var kartlar = new[]
            {
                Pencere(new KapanmaKarti("Bilgisayar kapanacak", DateTime.Now.AddSeconds(299)), 0),
                Pencere(new SoruKarti("dosya", "Galaxy A54 dosya gönderiyor", "- veli-izin.pdf  (240 KB)\nToplam 240 KB", 24, c => { }), 0),
                Pencere(new BildirimForm("Sorun bildirildi", "Yönetime iletildi. En kısa sürede bakılacak.", Ik.TikDaire, Renk.Yesil), 0),
            };
            int w = 1366, h = Math.Max(768, kartlar.Sum(k => k.Height) + Tema.S(100)); var b = SahteMasaustu(w, h);
            var yer = KoseKarti.Yerler(new Rectangle(0, 0, w, h - 40), kartlar.Select(k => k.Size).ToList());
            using (var g = Graphics.FromImage(b)) for (int i = 0; i < kartlar.Length; i++) { g.DrawImageUnscaled(kartlar[i], yer[i]); kartlar[i].Dispose(); }
            return b;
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

        internal static List<Sem.Mantik.Gelen> SahteGelenler()
        {
            Sem.Mantik.Gelen G(int g, int sa, int dk, Sem.Mantik.GelenTur t, string k, string m, string d = "", string y = "") => new Sem.Mantik.Gelen { Zaman = DateTime.Today.AddDays(g).AddHours(sa).AddMinutes(dk), Tur = t, Kimden = k, Metin = m, Klasor = @"C:\Yok", Dosya = d, Yanit = y };
            return new List<Sem.Mantik.Gelen> { G(0, 11, 42, Sem.Mantik.GelenTur.Mesaj, "Müdür", "Veli toplantısı saat 15.00'e alındı, sınıf listesini\nbana iletir misin?", "", "sem:0"), G(0, 10, 5, Sem.Mantik.GelenTur.Dosya, "İdare (Ela)", "ders programı aralık.xlsx", "ders programı aralık.xlsx"),
                G(0, 9, 0, Sem.Mantik.GelenTur.Duyuru, "Toplantı", "Öğretmenler odasında 10 dakika sonra kısa bir toplantı yapılacaktır."), G(-1, 17, 55, Sem.Mantik.GelenTur.Bildirim, "Bakım sürüyor", "Bakım sürüyor. Bitince yeniden uyarılacak."),
                G(-1, 14, 20, Sem.Mantik.GelenTur.Dosya, "Ayşe'nin iPhone'u", "4 dosya"), G(-6, 10, 11, Sem.Mantik.GelenTur.Dosya, "Müdür", "Güz Dönemi Bireyselleştirilmiş Eğitim Programı Değerlendirme Tutanağı (son hâli).docx", "Güz Dönemi Bireyselleştirilmiş Eğitim Programı Değerlendirme Tutanağı (son hâli).docx") };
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

        // Menü ekrana çıkmadan gerçek yerleşim ve ToolStripRenderer yolunu çalıştır.
        sealed class TepsiOrnegi : TepsiMenusu
        {
            internal void Hazirla()
            {
                OnOpening(new System.ComponentModel.CancelEventArgs());
                PerformLayout();
                Size = GetPreferredSize(Size.Empty);
                Items.Cast<ToolStripItem>().First(o => o.Available).Select();
            }

            // Mono, açılmamış menünün öğelerini çizmez: resim boş çıkmasın
            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                if (!Tema.Mono) return;
                int pay = Tema.S(5); bool ilk = true;
                foreach (ToolStripItem o in Items)
                {
                    if (!o.Available) continue;
                    var r = o.Bounds;
                    if (o is ToolStripSeparator) { AyracCiz(e.Graphics, r); continue; }
                    OgeCiz(e.Graphics, new Rectangle(r.X + pay, r.Y, r.Width - 2 * pay, r.Height), o.Text, o.Tag as string, ilk, o.Enabled); ilk = false;
                }
            }
        }

        static Bitmap TepsiMenusuResmi(bool paylasim)
        {
            using (var m = new TepsiOrnegi())
            {
                Action bos = () => { }; ToolStripItem raporlar;
                foreach (var o in Ekran.TepsiDoldur(m, bos, bos, bos, bos, bos, out raporlar)) o.Visible = paylasim;
                raporlar.Visible = paylasim;
                m.Hazirla();
                return Pencere(m);
            }
        }

        /// <summary>Uydurma dosyalar ve kişilerle Sem Paylaş penceresi.</summary>
        internal static PaylasForm Paylas(int dosya, int kisi, bool son = true)
        {
            var k = Path.Combine(Path.GetTempPath(), "sem-onizleme-paylas"); Directory.CreateDirectory(k);
            var adlar = new[] { "etkinlik-programi.pdf", "Güz Dönemi Bireyselleştirilmiş Eğitim Programı Değerlendirme Tutanağı (son hali).docx", "ogrenci-listesi.xlsx", "foto-1.jpg", "foto-2.jpg", "foto-3.jpg", "foto-4.jpg", "foto-5.jpg", "foto-6.jpg" };
            var f = new PaylasForm(adlar.Take(dosya).Select((a, i) => { var y = Path.Combine(k, a); if (!File.Exists(y)) File.WriteAllBytes(y, new byte[(i + 1) * 310000]); return y; }).ToList(), onizleme: true);
            var kisiler = new[] { ("Müdür", "yonetici", ""), ("İdare", "pc", "İdare"), ("Öğretmen odası", "pc", "Öğretmenler"), ("Ayşe'nin iPhone'u", "telefon", ""), ("Özel Eğitim Koordinatörlüğü Toplantı Salonu", "pc", "Sınıflar"), ("Galaxy A54", "telefon", ""), ("Fizyoterapi", "pc", "Sınıflar") };
            for (int i = 0; i < kisi; i++) { var (ad, tur, grup) = i < kisiler.Length ? kisiler[i] : ("Sınıf " + (i + 1), "pc", "Sınıflar"); f.OnizlemeKanal("CIHAZ", (i + 1).ToString(), ad, "", "", tur, grup); }
            if (son) f.OnizlemeKanal("SON");
            return f;
        }

        /// <summary>Yanıt gönderilirken hizmetten gelen sonuçtan sonraki kart.</summary>
        static Bitmap MesajYanit(params string[] sonuc)
        {
            var f = new MetinKarti("Müdür", "Toplantı 15:00'te idari katta, dosyaları getirin lütfen.", "ls:1", true) { OnizlemeKanali = a => true }; var _ = f.Handle;
            Bas(f, "Yanıtla"); YanitYaz(f, "Geliyorum, dosyalar yanımda."); Bas(f, "Gönder"); f.KanalGeldi(sonuc); return Pencere(f);
        }
        internal static void YanitYaz(Control c, string m) { foreach (Control x in c.Controls) { if (x is Giris g) g.Text = m; else YanitYaz(x, m); } }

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
            f.OnizlemeKanal("CIHAZ", "5", "Öğretmen", "", "", "pc", "Sınıflar");
            f.OnizlemeKanal("CIHAZ", "4", "Galaxy A54", "LocalSend", "", "telefon", "");
            f.OnizlemeKanal("SON");
            f.OnizlemeCihaz("2", 1, 0.64f);
            f.OnizlemeCihaz("3", 2, 1, "3 dosya gönderildi");
            f.OnizlemeCihaz("5", 1);
            return Pencere(f);
        }

        static Bitmap HapResmi()
        {
            int w = Tema.S(560), h = Tema.S(120);
            return Cizim(w, h, g =>
            {
                MasaustuCiz(g, w, h);
                foreach (var (m, ik, y) in new[] { ("Yönetici bu bilgisayara bağlı", "", 20), ("Yönetici ekranı görüntüledi", Ik.Goz, 68) })
                {
                    var sz = Hap.Boyut(m);
                    var st = g.Save();
                    g.TranslateTransform((w - sz.Width) / 2, Tema.S(y));
                    Tema.Doldur(g, new RectangleF(0, 0, sz.Width, sz.Height), sz.Height / 2f, Color.FromArgb(240, Renk.HapZemin));
                    Hap.Ciz(g, sz.Width, sz.Height, m, ik);
                    g.Restore(st);
                }
            });
        }
    }
}
