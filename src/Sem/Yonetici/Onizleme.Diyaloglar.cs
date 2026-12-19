// Önizleme sahneleri: panel diyalogları ve merkez sayfaları (sahte bilgisayarlar, sahte veriler).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Sem.Ortak;
using Sem.Yonetici;

namespace Sem.Arayuz
{
    static partial class Onizleme
    {
        /// <summary>Birden çok görüntüyü yan yana tek PNG'de birleştirir.</summary>
        static Bitmap YanYana(params Bitmap[] l)
        {
            var b = new Bitmap(l.Sum(x => x.Width), l.Max(x => x.Height));
            using (var g = Graphics.FromImage(b)) { g.Clear(Arka); int x = 0; foreach (var i in l) { g.DrawImage(i, x, 0); x += i.Width; i.Dispose(); } }
            return b;
        }

        static void DiyalogSahneleri(List<(string, Func<Bitmap>)> l)
        {
            Func<YonetimAyar> ayar = () => new YonetimAyar { RaporPc = "MUCAHIT" };
            Func<Pc> pc = () => SahtePcler()[2];
            l.Add(("54-ayarlar-gorunen-ozellikler", () => Pencere(new AyarlarForm(ayar(), true, true, null, null))));
            l.Add(("55-ayarlar-diger-sekmeler", () =>
            {
                var bl = new List<Bitmap>();
                for (int i = 1; i < 4; i++) { var f = new AyarlarForm(ayar(), true, false, null, null); f.OnizlemeSekme(i); bl.Add(Pencere(f)); }
                return YanYana(bl.ToArray());
            }));
            l.Add(("56-otomatik-isler", () => Pencere(new OtomatikForm(ayar()))));
            l.Add(("57-duyuru-gonder", () => Pencere(new DuyuruYazForm(2, "", new[] { "İdare (Ela)", "İdare (Sümeyye)" }))));
            l.Add(("58-guncellemeler", () =>
            {
                var pcler = SahtePcler();
                foreach (var p in pcler.Where(p => p.SonDurum != null)) { p.SonDurum["surum"] = p.Ad == "MUCAHIT" ? "1.8.7" : "1.9.0"; p.SonDurum["oto_guncelle"] = "1"; p.SonDurum["ek"] = "1"; p.SonDurum["bos_gb"] = p.Ad == "IDARE-SUMEYYE" ? "8.2" : "64"; p.SonDurum["sem_tarih"] = DateTime.Today.AddDays(-3).ToString("yyyy-MM-dd"); }
                var f = new GuncellemeForm(pcler);
                f.OnizlemeYeni("1.9.1", "Raporlar ve Sağlık sayfaları yenilendi. Duyurular kapalı bilgisayarlara açılınca gider.");
                return Pencere(f);
            }));
            l.Add(("59-kapanma-saatleri", () => Pencere(new KapanmaForm(pc().SonDurum, 2))));
            l.Add(("60-acilis-ve-kapanis", () => Pencere(new AcKapForm(ayar(), SahtePcler(), p => p.Ad == "MUDUR"))));
            l.Add(("61-yazici-kur", () => Pencere(new YaziciForm())));
            l.Add(("62-program-kur", () => Canli(new ProgramForm(SahtePcler().Take(2).ToList()))));
            l.Add(("63-masaustu-duzeni", () => Canli(new MasaustuForm(SahtePcler().Take(3).ToList()))));
            l.Add(("64-bilgiler", () => Canli(new BilgiForm(pc()))));
            l.Add(("65-teshis", () => Canli(new TeshisForm(pc(), SahtePcler(), (a, b) => { }), 2500)));
            l.Add(("66-islem-detayi", () => Pencere(new IslemDetayForm(pc(), new IslemKaydi { Id = "1", Islem = "checkup", Ad = "", Durum = "s", Asama = "Disk taraması", Sonuc = "", Ek = "", Ilerleme = 40, Bas = DateTime.Now.AddMinutes(-12) }, "Tam check-up"))));
            l.Add(("67-ekrani-gor", () => Canli(new EkranGorForm(pc()))));
            l.Add(("68-sifre-degistir", () => Pencere(new SifreDegistirForm(new byte[32]))));
            l.Add(("69-giris", () => Pencere(new GirisFormu(s => true, true))));
            l.Add(("69b-giris-kayitli", () => Pencere(new GirisFormu(s => true, true, true))));
            l.Add(("69c-giris-kilitli", () => Pencere(new GirisFormu(s => true, true, true, true))));
            l.Add(("69d-giris-diger", () => Pencere(new GirisFormu(s => true, false))));
            l.Add(("70-kurulum-sihirbazi", () => Pencere(new KurulumForm())));
            l.Add(("71-gruplar-ve-bilgisayar-ekle", () => YanYana(Pencere(new GruplarForm()), Pencere(Diyalog.MetinFormu("Bilgisayar ekle", "Liste kendiliğinden dolar. Bir bilgisayar görünmüyorsa IP adresini yazın (ör. 192.168.1.25).", "", "Ekle")))));
            l.Add(("72-bilgisayari-duzenle", () => Pencere(new PcDuzenleForm(pc(), false))));
            l.Add(("73-dosya-tarayici", () => Canli(new DosyaTarayici(pc()))));
            l.Add(("74-duyurular-sayfa", () => AnaPencere(true, new string[0], null, Olcu.AnaGenislik, Olcu.AnaYukseklik, 1, f => f.OnizlemeDuyurular())));
            l.Add(("75-etkinlik-sayfa", () => AnaPencere(true, new string[0], null, Olcu.AnaGenislik, Olcu.AnaYukseklik, 2, f => f.OnizlemeKayitlar())));
            l.Add(("76-yazici-sayfa", () => CanliSayfa(3)));
            l.Add(("77-internet-ve-ag-sayfa", () => CanliSayfa(4)));
            l.Add(("78-sorunlar-sayfa", () => AnaPencere(true, new string[0], null, Olcu.AnaGenislik, Olcu.AnaYukseklik, 5)));
            l.Add(("97-sabah-durumu-ve-toplanti-modu", () =>
            {
                var s = DateTime.Now;
                return YanYana(Pencere(AnaForm.OnizlemeSabah()), Pencere(MesajKutusu.SecimFormu("Toplantı / etkinlik modu",
                    "Seçilen saate kadar bütün bilgisayarlarda otomatik kapanma bekler, duyurular ve gelen dosya kartları ekrana gelmez (dosyalar Sem Dosyalar'a konur, sonra tek bildirim çıkar). Saat dolunca kendiliğinden biter.", v => { },
                    ("1 saat", s.AddHours(1).ToString("HH:mm") + "'e kadar", Ik.Saat), ("2 saat", s.AddHours(2).ToString("HH:mm") + "'e kadar", Ik.Saat),
                    ("3 saat", s.AddHours(3).ToString("HH:mm") + "'e kadar", Ik.Saat), ("Saat yaz…", "Bitiş saatini kendiniz girin", Ik.Takvim))));
            }));
            l.Add(("98-yedek-ve-tekrarlayan-duyurular", () =>
            {
                var a = AnaForm.OnizlemeKur(SahtePcler(), true, new string[0], Olcu.AnaGenislik, Olcu.AnaYukseklik, null);
                return YanYana(Pencere(a.OnizlemeYedek()), Pencere(a.OnizlemeTekrar()));
            }));
            l.Add(("99-duyuru-ve-sorun-detayi", () =>
            {
                var k = new DuyuruKaydi { Baslik = "Toplantı", Metin = "Öğretmenler odasında 10 dakika sonra kısa bir toplantı yapılacaktır.", Zaman = DateTime.Now.AddMinutes(-12) };
                k.Hedef.AddRange(new[] { "OGRETMEN", "IDARE-ELA", "IDARE-SUMEYYE", "KURUCU", "MUCAHIT" });
                k.Ulasan.AddRange(k.Hedef.Where(h => h != "KURUCU"));
                k.Okuyan["OGRETMEN"] = k.Zaman.AddMinutes(1); k.Okuyan["IDARE-ELA"] = k.Zaman.AddMinutes(3);
                var resim = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sem-onizleme-sorun.jpg");
                using (var b = SahteEkran(7)) b.Save(resim, System.Drawing.Imaging.ImageFormat.Jpeg);
                var x = new Izleme.Sorun { Dosya = "", Pc = "Öğretmen", PcAd = "OGRETMEN", Zaman = DateTime.Now.AddMinutes(-25).ToString("yyyy-MM-dd HH:mm"), Kullanici = "ogretmen", Not = "Yazıcı kâğıt sıkıştı diyor, çıktı alamıyorum.", Yazici = "Canon LBP6030: kâğıt sıkışması", Saglik = "Disk %71 dolu", Resim = resim, Durum = "" };
                return YanYana(Pencere(new DuyuruDetayForm(k, a => a == "OGRETMEN" ? "Öğretmen" : a == "IDARE-ELA" ? "İdare (Ela)" : a == "IDARE-SUMEYYE" ? "İdare (Sümeyye)" : a == "KURUCU" ? "Kurucu" : "Mücahit")), Pencere(new SorunDetayForm(x)));
            }));
            l.Add(("79-lisanslar-sayfa", () => CanliSayfa(6)));
        }
    }
}
