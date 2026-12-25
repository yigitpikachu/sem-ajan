// Önizleme ve davranış denetimi: not kartı, not paneli, Notlar penceresi. Bütün bilgiler uydurmadır.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Sem.Ajan;
using Sem.Mantik;
using Sem.Yonetici;

namespace Sem.Arayuz
{
    static partial class Onizleme
    {
        /// <summary>Kendi klasöründe notlarla çalıştırır. kac: kaç örnek not yazılsın.</summary>
        static void NotOrtami(int kac, Action a)
        {
            var eski = NotDeposu.AnaKlasor; var gelen = NotDeposu.GelenDosya; var k = Path.Combine(Path.GetTempPath(), "sem-onizleme-not-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(k); NotDeposu.AnaKlasor = () => k; NotDeposu.GelenDosya = () => Path.Combine(k, "gelen.txt");
            NotlarForm.OnizlemePcler = SahtePcler().Where(p => p.Ad != "MUDUR").Select(p => (p.Ad, p.Baslik)).ToList();
            var degistir = typeof(NotDeposu).GetMethod("Degistir", BindingFlags.Static | BindingFlags.NonPublic);
            try
            {
                var ornek = new (string Metin, double GunOnce, bool Masa, bool Silik)[] {
                    ("Servis şoförü Kemal Bey\n0532 000 00 11\nSabah 07.40'ta kapıda oluyor.", 0.02, true, false),
                    ("Kurum hesabı\nTR00 0000 0000 0000 0000 0000 01", 1, true, false),
                    ("Wi-Fi misafir şifresi\nmisafir2026", 3, true, false),
                    ("Kırtasiye: A4 kâğıt, zımba teli, laminasyon filmi", 0.2, false, false),
                    ("15 Ocak'ta yangın tüpleri dolacak\nFirma: 0212 000 00 22", 2, false, false),
                    ("Veli toplantısı için konuşulacaklar\nServis saatleri, devamsızlık, yeni dönem programı", 6, false, false),
                    ("Asansör bakım firması\n0216 000 00 33", 12, false, false),
                    ("Eski kargo takip numarası 000123", 4, false, true),
                    ("Tabela ölçüsü 120 x 60", 20, false, true) };
                for (int i = 0; i < Math.Min(kac, ornek.Length); i++)
                {
                    var o = ornek[i]; var id = "ornek" + i; NotDeposu.MetinYaz(id, o.Metin, null);
                    degistir.Invoke(null, new object[] { id, (Action<NotKaydi>)(n => { n.Degisme = DateTime.UtcNow.AddDays(-o.GunOnce); n.Masaustu = o.Masa; if (i == 4) n.Pcler.Add("IDARE-SUMEYYE"); if (o.Silik) n.Silinme = DateTime.UtcNow.AddDays(-o.GunOnce); }) });
                }
                a();
            }
            finally { NotlarForm.OnizlemePcler = null; NotDeposu.AnaKlasor = eski; NotDeposu.GelenDosya = gelen; try { Directory.Delete(k, true); } catch (IOException) { } }
        }

        static Bitmap NotOrtami(int kac, Func<Bitmap> a) { Bitmap r = null; NotOrtami(kac, () => { r = a(); }); return r; }

        static Bitmap NotKartSahnesi(bool koyu)
        {
            var resimler = new List<Bitmap>();
            Bitmap Kart(NotBolge ust = NotBolge.Yok, int kac = 0) { var h = NotKartHali.Kur(NotDeposu.Liste(), koyu); if (ust != NotBolge.Yok) { h.FareUstunde = true; NotKartiCizim.Ciz(h, Tema.S(700), out _).Dispose(); var b = h.Bolgeler.Where(x => x.Tur == ust).Skip(kac).First(); h.Uzerinde = (b.Tur, b.Id, b.Kopya); } return NotKartiCizim.Ciz(h, Tema.S(700), out _); }
            NotOrtami(9, () => { File.WriteAllLines(NotDeposu.GelenDosya(), new[] { "# d" }.Concat(NotMantik.GonderSatirlari(new[] { new NotKaydi { Id = "gelen", Metin = "Cuma günü 16.00'da kısa toplantı var, etüt odasında olacağız.", Degisme = DateTime.UtcNow, Pcler = { "PC" } } }, "PC"))); resimler.Add(Kart(NotBolge.Kopya)); });
            NotOrtami(0, () => { NotDeposu.MetinYaz("k", "Kargo firması\nTakip adresi https://kargo.example.com/gonderi/takip/2026/ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789abcdefghijk?dil=tr burada\n0532 000 00 11\nTR00 0000 0000 0000 0000 0000 01", null); resimler.Add(Kart()); }); NotOrtami(0, () => resimler.Add(Kart()));
            int ara = Tema.S(12), kenar = Tema.S(24); var r = new Bitmap(resimler[0].Width + Math.Max(resimler[1].Width, resimler[2].Width) + ara + 2 * kenar, Math.Max(resimler[0].Height, resimler[1].Height + resimler[2].Height + ara) + 2 * kenar);
            using (var g = Graphics.FromImage(r))
            {
                using (var b = new LinearGradientBrush(new Rectangle(0, 0, r.Width, r.Height), koyu ? Color.FromArgb(24, 38, 62) : Color.FromArgb(176, 208, 228), koyu ? Color.FromArgb(52, 66, 92) : Color.FromArgb(226, 236, 226), 60f)) g.FillRectangle(b, 0, 0, r.Width, r.Height);
                g.DrawImageUnscaled(resimler[0], kenar, kenar); int x = kenar + resimler[0].Width + ara; g.DrawImageUnscaled(resimler[1], x, kenar); g.DrawImageUnscaled(resimler[2], x, kenar + resimler[1].Height + ara);
            }
            resimler.ForEach(b => b.Dispose()); return r;
        }

        static void NotSahneleri(List<(string, Func<Bitmap>)> l)
        {
            foreach (var koyu in new[] { false, true })
            {
                bool ky = koyu; var ek = koyu ? "-koyu" : "";
                l.Add(("74a-not-kart" + ek, () => NotKartSahnesi(ky)));
                Bitmap Panel(int kac, string id, bool kalici, Action<NotPaneli> yap = null) => NotOrtami(kac, () => { var f = new NotPaneli(ky, kalici, null); f.Yukle(id); return Canli(f, 200, () => { yap?.Invoke(f); Pompala(50); }); });
                l.Add(("74b-not-panel-liste" + ek, () => Panel(9, null, false)));
                l.Add(("74c-not-panel-ara" + ek, () => Panel(9, null, false, f => f.OnizlemeAra("firma"))));
                l.Add(("74d-not-panel-yaz" + ek, () => Panel(9, "ornek0", false)));
                l.Add(("74e-not-hizli" + ek, () => Panel(0, "", true)));
            }
            Bitmap Pencere_(int kac, Action<NotlarForm> yap = null, bool oteki = false) => NotOrtami(kac, () => { if (oteki) NotlarForm.OnizlemePcler = new List<(string, string)>(); if (kac > 0) NotDeposu.KartDegistir(k => k.Acik = true); var f = new NotlarForm(); return Canli(f, 300, () => { yap?.Invoke(f); Pompala(100); }); });
            l.Add(("74f-notlar", () => Pencere_(9)));
            l.Add(("74g-notlar-ara", () => Pencere_(9, f => f.OnizlemeAra("0212"))));
            l.Add(("74h-notlar-bos", () => Pencere_(0)));
            l.Add(("74h2-notlar-oteki", () => Pencere_(9, null, true)));
            l.Add(("74i-notlar-silinenler", () => Pencere_(9, f => f.OnizlemeBolum(1))));
            l.Add(("74j-not-gonder", () => Pencere(new NotGonderForm(new NotKaydi { Id = "a", Metin = "Cuma 16.00 toplantı" }, SahtePcler().Where(p => p.Ad != "MUDUR").Select(p => (p.Ad, p.Baslik)).ToList()))));
        }

        // ------------------------------------------------------------------ Davranış
        static void DavranisNot()
        {
            NotOrtami(0, () =>
            {
                using (var f = new NotPaneli(false, true, null))
                {
                    var h = f.Handle; f.Yukle(""); f.OnizlemeYaz.Kutu.Text = "Hızlı not\n0532 000 00 11"; f.Close();
                    Beklenen("hızlı not kapanınca kaydedilir", NotDeposu.Liste().Count == 1 && NotDeposu.Liste()[0].Metin.StartsWith("Hızlı not"));
                    Beklenen("ilk notta masaüstü kartı kendiliğinden açılır", NotDeposu.Kart().Acik);
                }
                using (var f = new NotPaneli(false, true, null)) { var h = f.Handle; f.Yukle(""); f.Close(); Beklenen("boş not kaydedilmez", NotDeposu.Liste().Count == 1); }
                var id = NotDeposu.Liste()[0].Id;
                using (var f = new NotPaneli(false, false, null))
                {
                    var h = f.Handle; f.Yukle(id); f.OnizlemeYaz.Kutu.Text = "Değişti"; f.Dispose();
                    Beklenen("panel birden kapanırsa yazı kalır", NotDeposu.Getir(id).Metin == "Değişti");
                }
                using (var f = new NotPaneli(false, false, null))
                {
                    var h = f.Handle; f.Yukle(id); var y = f.OnizlemeYaz; y.Kutu.Text = "Değişti ve uzadı"; y.Kaydet(); y.Kutu.Text = "De"; y.Kaydet(); y.Kutu.Text = ""; f.Close();
                    Beklenen("boşaltılan not, sonradan eklenen yazısıyla silinenlere gider", NotDeposu.Silinenler().Single().Metin == "Değişti ve uzadı"); NotDeposu.GeriAl(id);
                }
                NotDeposu.KartDegistir(k => k.Acik = false); NotDeposu.MetinYaz("iki", "İkinci not", null);
                Beklenen("kapatılan kart yeni notla açılmaz", !NotDeposu.Kart().Acik);
            });
            NotOrtami(9, () =>
            {
                using (var f = new NotlarForm())
                {
                    var h = f.Handle; Pompala(50); f.OnizlemeAra("0212"); var l = Hepsi(f).OfType<NotListesi>().First();
                    Beklenen("arama tek notu bulur ve açar", l.Items.Count == 1 && f.OnizlemeYaz.NotId == "ornek4");
                    f.OnizlemeAra(""); f.OnizlemeSec("Kurum hesabı"); Beklenen("listeden seçilen not açılır", f.OnizlemeYaz.NotId == "ornek1");
                    f.OnizlemeYaz.Kutu.Text = "Kurum hesabı değişti"; f.OnizlemeSec("Wi-Fi misafir şifresi");
                    Beklenen("başka nota geçince yazı kaydedilir, doğru not açılır", NotDeposu.Getir("ornek1").Metin == "Kurum hesabı değişti" && f.OnizlemeYaz.NotId == "ornek2" && f.OnizlemeYaz.Kutu.Text.StartsWith("Wi-Fi"));
                    int once = NotDeposu.Liste().Count; Bas(f.OnizlemeYaz.Sil); Beklenen("silinen not listeden kalkar", NotDeposu.Liste().Count == once - 1);
                    f.OnizlemeBolum(1); Beklenen("silinen not Silinenler'de", l.Items.Cast<NotKaydi>().Any(n => n.Id == "ornek2"));
                    l.SelectedItem = l.Items.Cast<NotKaydi>().First(n => n.Id == "ornek2"); Calistir(f, "Geri al"); Beklenen("geri alınan not listeye döner", NotDeposu.Liste().Any(n => n.Id == "ornek2"));
                    f.OnizlemeBolum(0); f.OnizlemeSec("Kurum hesabı değişti"); bool masa = NotDeposu.Getir("ornek1").Masaustu; Bas(f.OnizlemeYaz.Igne); Beklenen("iğne masaüstünden kaldırır", NotDeposu.Getir("ornek1").Masaustu == !masa);
                    f.OnizlemeYaz.Kutu.Text = "Kapanmadan yazıldı"; f.Close(); Beklenen("pencere kapanınca kaydedilir", NotDeposu.Getir("ornek1").Metin == "Kapanmadan yazıldı");
                }
            });
            NotOrtami(0, () =>
            {
                NotDeposu.MetinYaz("cok", "Kargo\n0532 000 00 11\nTR00 0000 0000 0000 0000 0000 01\nornek@ornek.com", null); var h = NotKartHali.Kur(NotDeposu.Liste(), false); NotKartiCizim.Ciz(h, 700, out var boy).Dispose();
                var c = h.Bolgeler.Where(b => b.Tur == NotBolge.Kopya).ToList(); Beklenen("kartta telefon, IBAN ve e-posta düğmesinin üçü de sığar", c.Count == 3 && c.All(b => b.Alan.Right < boy.Width && b.Alan.Bottom < boy.Height));
            });
            NotOrtami(1, () =>
            {
                Beklenen("yönetim bilgisayarında F8 açık gelir", NotDeposu.Kart().Kisayol == (int)Keys.F8);
                NotlarForm.OnizlemePcler = new List<(string, string)>(); NotDeposu.KartDegistir(k => k.X = 5); Beklenen("öbür bilgisayarda kapalı gelir", NotDeposu.Kart().Kisayol == 0);
                NotDeposu.KartDegistir(k => k.Kisayol = (int)Keys.F8); Beklenen("öbür bilgisayarda açılınca açık kalır", NotDeposu.Kart().Kisayol == (int)Keys.F8);
                NotlarForm.OnizlemePcler = SahtePcler().Select(p => (p.Ad, p.Baslik)).ToList(); NotDeposu.KartDegistir(k => k.Kisayol = 0); Beklenen("yönetimde kapatılınca kapalı kalır", NotDeposu.Kart().Kisayol == 0);
            });
            Beklenen("kısayol: F8 olur, tek harf ve F5 olmaz", NotKisayolu.Uygunsuz(Keys.F8) == null && NotKisayolu.Uygunsuz(Keys.N) != null && NotKisayolu.Uygunsuz(Keys.Control | Keys.C) != null && NotKisayolu.Uygunsuz(Keys.F5) != null);
            Beklenen("kısayol: Alt + N olur", NotKisayolu.Uygunsuz(Keys.Alt | Keys.N) == null);
        }
        static void Bas(Control c) => typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(c, new object[] { EventArgs.Empty });
    }
}
