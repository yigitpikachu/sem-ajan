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
            l.Add(("62-program-kur", () => Pencere(new ProgramForm(SahtePcler().Take(2).ToList()))));
            l.Add(("63-masaustu-duzeni", () => Pencere(new MasaustuForm(SahtePcler().Take(3).ToList()))));
            l.Add(("64-bilgiler", () => Pencere(new BilgiForm(pc()))));
            l.Add(("65-teshis", () => Pencere(new TeshisForm(pc(), SahtePcler(), (a, b) => { }))));
            l.Add(("66-islem-detayi", () => Pencere(new IslemDetayForm(pc(), new IslemKaydi { Id = "1", Islem = "checkup", Ad = "", Durum = "s", Asama = "Disk taraması", Sonuc = "", Ek = "", Ilerleme = 40, Bas = DateTime.Now.AddMinutes(-12) }, "Tam check-up"))));
            l.Add(("67-ekrani-gor", () => Pencere(new EkranGorForm(pc()))));
            l.Add(("68-sifre-degistir", () => Pencere(new SifreDegistirForm(new byte[32]))));
            l.Add(("69-giris", () => Pencere(new GirisFormu(s => true))));
            l.Add(("70-kurulum-sihirbazi", () => Pencere(new KurulumForm())));
            l.Add(("71-gruplar-ve-bilgisayar-ekle", () => YanYana(Pencere(new GruplarForm()), Pencere(Diyalog.MetinFormu("Bilgisayar ekle", "Liste kendiliğinden dolar. Bir bilgisayar görünmüyorsa IP adresini yazın (ör. 192.168.1.25).", "", "Ekle")))));
            l.Add(("72-bilgisayari-duzenle", () => Pencere(new PcDuzenleForm(pc(), false))));
            l.Add(("73-dosya-tarayici", () => Pencere(new DosyaTarayici(pc()))));
            l.Add(("74-duyurular-sayfa", () => AnaPencere(true, new string[0], null, 1240, 780, 1, f => f.OnizlemeDuyurular())));
            l.Add(("75-etkinlik-sayfa", () => AnaPencere(true, new string[0], null, 1240, 780, 2, f => f.OnizlemeKayitlar())));
            l.Add(("76-yazici-sayfa", () => AnaPencere(true, new string[0], null, 1240, 780, 3)));
            l.Add(("77-internet-ve-ag-sayfa", () => AnaPencere(true, new string[0], null, 1240, 780, 4)));
            l.Add(("78-sorunlar-sayfa", () => AnaPencere(true, new string[0], null, 1240, 780, 5)));
            l.Add(("79-lisanslar-sayfa", () => AnaPencere(true, new string[0], null, 1240, 780, 6)));
        }
    }
}
