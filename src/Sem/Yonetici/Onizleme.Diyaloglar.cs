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
            var ayarAd = new[] { "54-ayarlar-ozellikler", "54b-ayarlar-paylasim", "54c-ayarlar-bilgisayarlar", "54d-ayarlar-zamanlama" };
            for (int i = 0; i < 4; i++) { int n = i; l.Add((ayarAd[i], () => { var f = new AyarlarForm(ayar(), n != 1, true, null, null); f.OnizlemeSekme(n); return Pencere(f); })); }
            YonetimAyar Oto(bool acik)
            {
                var a = ayar(); a.SabahKart = a.BakimAcik = a.YedekAcik = acik;
                a.BakimSon = DateTime.Today.AddDays(-4).AddHours(19).AddMinutes(48).ToString("s") + "|t|6 bilgisayarın bakımı bitti"; a.YedekSon = DateTime.Today.AddDays(-1).AddHours(17).AddMinutes(34).ToString("s") + "|t|214 dosya yedeklendi";
                return a;
            }
            var otoAd = new[] { "56-otomatik-sabah", "56b-otomatik-bakim", "56c-otomatik-yedek", "56d-otomatik-duyurular" };
            for (int i = 0; i < 4; i++) { int n = i; l.Add((otoAd[i], () => { var f = new OtomatikForm(Oto(true)); f.OnizlemeSekme(n); return Pencere(f); })); }
            l.Add(("56e-otomatik-kapali", () => { var f = new OtomatikForm(Oto(false)); f.OnizlemeSekme(1); return Pencere(f); }));
            l.Add(("56f-otomatik-hata", () => { var f = new OtomatikForm(Oto(true)); f.OnizlemeHazirla(); Hepsi(f).OfType<Giris>().First(g => g.Kutu.AccessibleName == "Yedek klasörü").Text = "Yedekler"; Bas(f, "Kaydet"); return Pencere(f); }));
            l.Add(("57c-duyuru-haftalik", () => { var f = new DuyuruYazForm(2, "", new[] { "İdare (Ela)", "İdare (Sümeyye)" }, true); var _ = f.Handle; Hepsi(f).OfType<Segmentli>().First().Secili = 1; return Pencere(f); }));
            l.Add(("57d-duyuru-simdi-secimli", () => Pencere(new DuyuruYazForm(2, "", new[] { "İdare (Ela)", "İdare (Sümeyye)" }, true))));
            l.Add(("75b-etkinlik-sorunlar", () => AnaPencere(true, new string[0], null, Olcu.AnaGenislik, Olcu.AnaYukseklik, 2, f => { f.OnizlemeEskiKayitlar(); f.OnizlemeKayitlar(); Hepsi(f).OfType<Segmentli>().First(x => x.AccessibleName == "Süzgeç").Secili = 1; })));
            l.Add(("57-duyuru-gonder", () => Pencere(new DuyuruYazForm(2, "", new[] { "İdare (Ela)", "İdare (Sümeyye)" }))));
            Bitmap Guncelleme(string durum)
            {
                var pcler = SahtePcler(); var bu = Version.Parse(Sabitler.Surum); string eski = bu.Major + "." + bu.Minor + "." + (bu.Build - 2), yeni = bu.Major + "." + bu.Minor + "." + (bu.Build + 1);
                foreach (var p in pcler.Where(p => p.SonDurum != null))
                {
                    p.SonDurum["surum"] = durum != "guncel" && (p.Ad == "MUCAHIT" || p.Ad == "OGRETMEN-MSI") ? eski : Sabitler.Surum; p.SonDurum["oto_guncelle"] = p.Ad == "MUCAHIT" ? "0" : "1"; p.SonDurum["ek"] = "1"; p.SonDurum["bos_gb"] = p.Ad == "IDARE-SUMEYYE" ? "8.2" : "64";
                    p.SonDurum["yeniden_bekliyor"] = p.Ad == "IDARE-ELA" ? "1" : "0"; p.SonDurum["sem_tarih"] = DateTime.Today.AddDays(p.Ad == "MUCAHIT" ? -21 : -3).ToString("yyyy-MM-dd");
                }
                var f = new GuncellemeForm(pcler); f.OnizlemeHazirla();
                if (durum == "yeni" || durum == "indiriliyor") f.OnizlemeYeni(yeni, "## Yenilikler\n- Raporlar ve Sağlık sayfaları yenilendi.\n- Duyurular kapalı bilgisayarlara açılınca gider.\n- Yazıcı kurulumunda sürücü klasörü önce denetlenir.");
                if (durum == "indiriliyor") f.OnizlemeIndiriliyor();
                if (durum == "eski" || durum == "guncel") f.OnizlemeYeni(Sabitler.Surum, "");
                if (durum == "hata") f.OnizlemeDenetlenemedi();
                return Pencere(f);
            }
            l.Add(("58-guncellemeler", () => Guncelleme("yeni")));
            l.Add(("58b-guncellemeler-denetleniyor", () => Guncelleme("")));
            l.Add(("58c-guncellemeler-eski-var", () => Guncelleme("eski")));
            l.Add(("58d-guncellemeler-guncel", () => Guncelleme("guncel")));
            l.Add(("58e-guncellemeler-hata", () => Guncelleme("hata")));
            l.Add(("58f-guncellemeler-indiriliyor", () => Guncelleme("indiriliyor")));
            YonetimAyar Haf()
            {
                var a = ayar(); for (int g = 1; g < 7; g++) { a.Kapanma[g] = g == 6 ? "17:00" : "18:00"; a.Acilis[g] = g == 6 ? "" : "08:30"; } a.Kapanma[0] = "";
                a.AcilistaAc = true; a.AcilisOzel["IDARE-ELA"] = "08:00"; a.Kapanmayan.Add("MUCAHIT"); return a;
            }
            l.Add(("60-acilis-ve-kapanis", () => Pencere(new AcKapForm(Haf(), SahtePcler(), p => p.Ad == "MUDUR"))));
            l.Add(("60b-acilis-kapanis-hata", () => { var f = new AcKapForm(Haf(), SahtePcler(), p => p.Ad == "MUDUR"); f.OnizlemeHazirla(); Hepsi(f).OfType<Giris>().First(g => g.Kutu.AccessibleName == "Salı kapanış").Text = "08:00"; Bas(f, "Kaydet"); return Pencere(f); }));
            l.Add(("60c-ozel-saat", () => Pencere(new SaatForm("İdare (Ela)", true, "08:00"))));
            l.Add(("61-yazici-kur", () => Pencere(new YaziciForm(2))));
            l.Add(("61b-yazici-kur-hata", () => { var f = new YaziciForm(2); f.OnizlemeHazirla(); Bas(f, "Kur"); return Pencere(f); }));
            Bitmap Sen(string senaryo, Func<Bitmap> ciz) { Senaryo = senaryo; try { return ciz(); } finally { Senaryo = ""; } }
            Bitmap Prog(int kac, Action<ProgramForm> yap) { var f = new ProgramForm(SahtePcler().Where(p => p.Acik).Take(kac).ToList()); return Canli(f, 1200, () => { yap?.Invoke(f); Pompala(50); }); }
            l.Add(("62-program-kur", () => Prog(2, null)));
            l.Add(("62b-program-secili", () => Prog(3, f => f.OnizlemeSec(0, "Zoom", "7-Zip", "VLC"))));
            l.Add(("62c-program-kaldir", () => Prog(2, f => f.OnizlemeSec(1, "Zoom Workplace", "VLC media player"))));
            l.Add(("62d-program-ulasilamadi", () => Sen("hata", () => Prog(2, null))));
            Bitmap Masa(string senaryo, Action<MasaustuForm> yap) => Sen(senaryo, () => { var f = new MasaustuForm(SahtePcler().Where(p => p.Acik).Take(4).ToList()); return Canli(f, 1200, () => { yap?.Invoke(f); }); });
            void Uygula(MasaustuForm f) { MesajKutusu.OnizlemeYanit = k => Bas(k, "Düzenle"); try { Cagir(f, "Uygula"); Pompala(600); } finally { MesajKutusu.OnizlemeYanit = null; } }
            l.Add(("63-masaustu-duzeni", () => Masa("", null)));
            l.Add(("63b-masaustu-duzenli", () => Masa("duzenli", null)));
            l.Add(("63c-masaustu-bitti", () => Masa("eksik", Uygula)));
            l.Add(("64-bilgiler", () => Canli(new BilgiForm(pc()))));
            l.Add(("64b-bilgiler-programlar", () => { var f = new BilgiForm(pc()); return Canli(f, 900, () => { f.OnizlemeSekme(1); Pompala(50); }); }));
            l.Add(("64c-bilgiler-hata", () => Sen("hata", () => Canli(new BilgiForm(pc())))));
            l.Add(("67-ekrani-gor", () => Canli(new EkranGorForm(pc()))));
            l.Add(("67b-ekrani-gor-koptu", () => { var f = new EkranGorForm(pc()); try { return Canli(f, 900, () => { Senaryo = "hata"; Cagir(f, "Iste"); Pompala(400); }); } finally { Senaryo = ""; } }));
            l.Add(("68b-uzaktan-kontrol", () => Canli(new UzakForm(pc()), 2600)));
            l.Add(("68c-uzaktan-kontrol-koptu", () => { try { return Canli(new UzakForm(pc()), 1200, () => { Senaryo = "hata"; Pompala(2600); }); } finally { Senaryo = ""; } }));
            Bitmap Dosya(string senaryo, string yol, Action<DosyaTarayici> yap) { var f = new DosyaTarayici(pc()); try { return Canli(f, 500, () => { Senaryo = senaryo; if (yol != "") f.OnizlemeGit(yol); Pompala(400); yap?.Invoke(f); Pompala(50); }); } finally { Senaryo = ""; } }
            l.Add(("73-dosyalar", () => Dosya("", "", null)));
            l.Add(("73b-dosyalar-klasor", () => Dosya("", @"C:\Users\Ogretmen\Documents\2026-2027 Eğitim öğretim yılı\Bireysel eğitim programları\Kasım", f => { var t = Hepsi(f).OfType<TabloKutusu>().First(); t.Liste.SetSelected(1, true); t.Liste.SetSelected(2, true); })));
            l.Add(("73c-dosyalar-bos", () => Dosya("bos", @"C:\Users\Ogretmen\Downloads", null)));
            l.Add(("73d-dosyalar-aktarim", () => Dosya("", @"C:\Users\Ogretmen\Documents", f => f.OnizlemeAktarim(3, 12, "veli-izin.pdf"))));
            l.Add(("73f-dosya-bul", () => Pencere(new DosyaBulForm(SahtePcler()))));
            l.Add(("73g-dosya-bul-sonuc", () => { var f = new DosyaBulForm(SahtePcler()); return Canli(f, 400, () => { var p = SahtePcler(); f.OnizlemeDoldur("veli izin", new[] {
                (p[0], "F|C:\\Users\\Ogretmen\\Desktop\\veli izin formu.docx|24576|18.12.2026 10:42"), (p[1], "F|C:\\Users\\Ayse\\Documents\\2026-2027\\Veli İzin Dilekçesi.pdf|183000|02.11.2026 15:03\nF|D:\\Arsiv\\veli-izin-gezi.pdf|92000|14.05.2026 09:12") }); Pompala(100); }); }));
            l.Add(("73h-bilgisayar-hazirla", () => Pencere(new HazirlaForm("Terapi 3", "", true))));
            List<(string, string)> IsPc() => SahtePcler().Where(p => p.Ad != "MUDUR").Select(p => (p.Ad, p.Baslik)).ToList();
            void Isler(Action a)
            {
                var eski = IslerDeposu.Klasor; var k = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sem-onizleme-isler");
                System.IO.Directory.CreateDirectory(k); IslerDeposu.Klasor = k;
                try
                {
                    var b = DateTime.Today;
                    IslerDeposu.Yaz(new[] {
                        new Sem.Mantik.IsKaydi { Id = "1", Ad = "SGK bildirgesi", Tarih = b.AddDays(-1), Tekrar = "aylik" },
                        new Sem.Mantik.IsKaydi { Id = "2", Ad = "Kira ödemesi", Tarih = b.AddDays(2), Tekrar = "aylik" },
                        new Sem.Mantik.IsKaydi { Id = "3", Ad = "Servis aracı muayenesi", Tarih = b.AddDays(9), Tekrar = "yillik", UyariGun = 15, Pcler = { "IDARE-SUMEYYE" } },
                        new Sem.Mantik.IsKaydi { Id = "4", Ad = "MEB yıl sonu raporu", Tarih = b.AddDays(120), Tekrar = "tek" } });
                    IslerDeposu.RaporYaz(2, 5);
                    a();
                }
                finally { IslerDeposu.Klasor = eski; }
            }
            l.Add(("73i-yapilacaklar", () => { Bitmap r = null; Isler(() => { var f = new IslerForm(IsPc()); r = Canli(f, 400, () => { f.OnizlemeSec(1); Pompala(50); }); }); return r; }));
            l.Add(("73i2-yapilacaklar-oteki", () => { Bitmap r = null; Isler(() => { var f = new IslerForm(); r = Canli(f, 400, () => { f.OnizlemeSec(1); Pompala(50); }); }); return r; }));
            l.Add(("73j2-is-ekle-oteki", () => Pencere(new IsDuzenleForm(null))));
            l.Add(("73j-is-ekle", () => Pencere(new IsDuzenleForm(null, IsPc()))));
            foreach (var koyu in new[] { false, true })
            {
                bool ky = koyu; var ek = koyu ? "-koyu" : "";
                l.Add(("73k-kart-bos" + ek, () => KartSahnesi(ky, true, false)));
                l.Add(("73l-kart-dolu" + ek, () => KartSahnesi(ky, false, false)));
                l.Add(("73m-kart-genis" + ek, () => KartSahnesi(ky, false, true)));
            }
            NotSahneleri(l);
            l.Add(("73e-dosyalar-hata", () => Dosya("hata", @"C:\Users\Ogretmen\Documents", null)));
            Bitmap Teshis(string senaryo, int sekme = 0, bool kapali = false)
            {
                Senaryo = senaryo; var p = pc(); if (kapali) p.Acik = false;
                var f = new TeshisForm(p, SahtePcler(), (a, b) => { });
                try { return Canli(f, senaryo == "hata" || kapali ? 400 : 1500, () => { if (sekme > 0) { f.OnizlemeSekme(sekme); Pompala(100); } }); }
                finally { Senaryo = ""; }
            }
            l.Add(("65-teshis", () => Teshis("")));
            l.Add(("65b-teshis-bulgulu", () => Teshis("bulgu")));
            l.Add(("65i-teshis-yavas", () => Teshis("yavas")));
            l.Add(("65c-teshis-yukleniyor", () => Pencere(new TeshisForm(pc(), SahtePcler(), (a, b) => { }) { OnizlemeBekle = true })));
            l.Add(("65d-teshis-ulasilamadi", () => Teshis("hata")));
            l.Add(("65e-teshis-kapali", () => Teshis("", 0, true)));
            l.Add(("65f-teshis-is-suruyor", () => Teshis("suruyor")));
            l.Add(("65g-teshis-gecmis", () => Teshis("gecmis", 1)));
            l.Add(("65h-teshis-acilis", () => Teshis("", 2)));
            l.Add(("65i-teshis-bakim", () => Teshis("suruyor", 3)));
            l.Add(("65j-teshis-gecmis-bos", () => Teshis("bos", 1)));
            IslemKaydi Is() => new IslemKaydi { Id = "1", Islem = "checkup", Ad = "", Durum = "t", Asama = "", Sonuc = "", Ek = "", Ilerleme = 100, Bas = DateTime.Today.AddHours(9), Bit = DateTime.Today.AddHours(9).AddMinutes(48) };
            l.Add(("66-islem-detayi", () => Canli(new IslemDetayForm(pc(), Is(), "Tam check-up"), 400)));
            l.Add(("66b-islem-detayi-yukleniyor", () => Pencere(new IslemDetayForm(pc(), Is(), "Tam check-up") { OnizlemeBekle = true })));
            l.Add(("66c-islem-detayi-hata", () => { Senaryo = "hata"; try { return Canli(new IslemDetayForm(pc(), Is(), "Tam check-up"), 400); } finally { Senaryo = ""; } }));
            l.Add(("68-sifre-degistir", () => Pencere(new SifreDegistirForm(new byte[32]))));
            l.Add(("69-giris", () => Pencere(new GirisFormu(s => true, true))));
            l.Add(("69b-giris-kayitli", () => Pencere(new GirisFormu(s => true, true, true))));
            l.Add(("69c-giris-kilitli", () => Pencere(new GirisFormu(s => true, true, true, true))));
            l.Add(("69d-giris-diger", () => Pencere(new GirisFormu(s => true, false))));
            l.Add(("70-kurulum-sihirbazi", () => Pencere(new KurulumForm())));
            l.Add(("70b-kurulum-guncelle", () => Pencere(new KurulumForm(true, new Sem.Ajan.AjanAyar { Anahtar = new byte[32] }, "1.9.30"))));
            l.Add(("70c-kurulum-suruyor", () => { var f = new KurulumForm(false, new Sem.Ajan.AjanAyar(), null); f.OnizlemeDurum(true, "Kuruluyor, pencereyi kapatmayın…"); return Pencere(f); }));
            l.Add(("70d-kurulum-hata", () => { var f = new KurulumForm(false, new Sem.Ajan.AjanAyar(), null); f.OnizlemeDurum(false, "İşlem tamamlanamadı"); return Pencere(f); }));
            l.Add(("71-gruplar", () => Pencere(new GruplarForm())));
            l.Add(("72-bilgisayari-duzenle", () => Pencere(new PcDuzenleForm(pc(), false))));
            l.Add(("74-duyurular-sayfa", () => AnaPencere(true, new string[0], null, Olcu.AnaGenislik, Olcu.AnaYukseklik, 1, f => f.OnizlemeDuyurular())));
            l.Add(("75-etkinlik-sayfa", () => AnaPencere(true, new string[0], null, Olcu.AnaGenislik, Olcu.AnaYukseklik, 2, f => { f.OnizlemeEskiKayitlar(); f.OnizlemeKayitlar(); })));
            MerkezSahneleri(l);
            l.Add(("97-sabah-durumu-ve-toplanti-modu", () =>
            {
                var s = DateTime.Now;
                return YanYana(Pencere(AnaForm.OnizlemeSabah()), Pencere(MesajKutusu.SecimFormu("Toplantı modu",
                    "Seçilen saate kadar bütün bilgisayarlarda otomatik kapanma bekler, duyurular ve gelen dosya kartları ekrana gelmez (dosyalar Sem Dosyalar'a konur, sonra tek bildirim çıkar). Saat dolunca kendiliğinden biter.", v => { },
                    ("1 saat", "Bitiş " + s.AddHours(1).ToString("HH:mm"), Ik.Saat), ("2 saat", "Bitiş " + s.AddHours(2).ToString("HH:mm"), Ik.Saat),
                    ("3 saat", "Bitiş " + s.AddHours(3).ToString("HH:mm"), Ik.Saat), ("Saat yaz…", "Bitiş saatini kendiniz girin", Ik.Takvim))));
            }));
            l.Add(("98-yedek-ve-tekrarlayan-duyurular", () =>
            {
                var a = AnaForm.OnizlemeKur(SahtePcler(), true, new string[0], Olcu.AnaGenislik, Olcu.AnaYukseklik, null);
                return YanYana(Pencere(a.OnizlemeYedek()), Pencere(a.OnizlemeTekrar()));
            }));
            l.Add(("99-duyuru-detayi-ve-tekrar-zamani", () =>
            {
                var k = new DuyuruKaydi { Baslik = "Toplantı", Metin = "Öğretmenler odasında 10 dakika sonra kısa bir toplantı yapılacaktır.", Zaman = DateTime.Now.AddMinutes(-12) };
                k.Hedef.AddRange(new[] { "OGRETMEN", "IDARE-ELA", "IDARE-SUMEYYE", "KURUCU", "MUCAHIT" });
                k.Ulasan.AddRange(k.Hedef.Where(h => h != "KURUCU"));
                k.Okuyan["OGRETMEN"] = k.Zaman.AddMinutes(1); k.Okuyan["IDARE-ELA"] = k.Zaman.AddMinutes(3);
                return YanYana(Pencere(new DuyuruDetayForm(k, a => a == "OGRETMEN" ? "Öğretmen" : a == "IDARE-ELA" ? "İdare (Ela)" : a == "IDARE-SUMEYYE" ? "İdare (Sümeyye)" : a == "KURUCU" ? "Kurucu" : "Mücahit")), Pencere(new DuyuruYazForm(0)));
            }));
        }
    }
}
