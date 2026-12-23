// Önizleme sahneleri: zor durumlar (çok bilgisayar, uzun adlar, ilk tarama, hepsi kapalı, farklı şifre, giriş hataları). Uydurma veri.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Sem.Ortak;
using Sem.Yonetici;

namespace Sem.Arayuz
{
    static partial class Onizleme
    {
        static void ZorSahneler(List<(string, Func<Bitmap>)> l)
        {
            l.Add(("09-zor-cok-bilgisayar-liste", () => ZorPencere(CokPc(), true, new[] { "PC-05" })));
            l.Add(("09b-zor-cok-bilgisayar-kart", () => ZorPencere(CokPc(), false, new[] { "PC-05", "PC-06" }, 1040, 640)));
            l.Add(("09c-zor-farkli-sifre", () => { var p = SahtePcler(); p[4].Hata = "Şifre uyuşmuyor"; return ZorPencere(p, true, new[] { "KURUCU" }); }));
            l.Add(("09d-zor-hepsi-kapali", () => ZorPencere(Kapali(), true, new[] { "MUDUR" })));
            l.Add(("09e-zor-ilk-tarama", () => { PcBilgi.IlkTarama = true; try { return ZorPencere(Kapali(), true, new[] { "MUDUR" }); } finally { PcBilgi.IlkTarama = false; } }));
            l.Add(("09f-zor-bos-liste", () => ZorPencere(new List<Pc>(), true, new string[0])));
            l.Add(("69e-giris-hatali", () => YanYana(GirisDene(s => false), GirisDene(s => { throw new TimeoutException(); }))));
            l.Add(("71b-bilgisayar-ekle", () => YanYana(Pencere(new BilgisayarEkleForm(ip => "")), Pencere(EkleDene("192.168.1"), 24), Pencere(EkleDene("192.168.1.240"), 24))));
            l.Add(("57b-duyuru-gonder-cok-alici", () => Pencere(new DuyuruYazForm(34, "", CokPc().Select(p => p.Baslik)))));
            l.Add(("99b-duyuru-detayi-cok", () =>
            {
                var k = new DuyuruKaydi { Baslik = "Toplantı", Metin = "Öğretmenler odasında 10 dakika sonra kısa bir toplantı yapılacaktır.", Zaman = DateTime.Now.AddMinutes(-12) };
                var pcler = CokPc(); k.Hedef.AddRange(pcler.Select(p => p.Ad)); k.Ulasan.AddRange(pcler.Where(p => p.Acik).Select(p => p.Ad));
                foreach (var a in k.Ulasan.Take(20)) k.Okuyan[a] = k.Zaman.AddMinutes(2);
                return Pencere(new DuyuruDetayForm(k, a => pcler.First(p => p.Ad == a).Baslik));
            }));
        }

        static Bitmap ZorPencere(List<Pc> l, bool liste, string[] secili, int w = Olcu.AnaGenislik, int h = Olcu.AnaYukseklik)
        {
            Gruplar.Gecici(("ogretmen", "Öğretmenler"), ("ofis", "Ofis"), ("diger", "Diğer"));
            return Pencere(AnaForm.OnizlemeKur(l, liste, secili, w, h, null));
        }

        static List<Pc> Kapali() { var l = SahtePcler(); foreach (var p in l) { p.Acik = false; p.SonDurum = null; p.SonGorulme = DateTime.Today.AddDays(-3).AddHours(16); } return l; }

        internal static List<Pc> CokPc()
        {
            var ornek = SahtePcler(); var l = new List<Pc>();
            for (int i = 1; i <= 34; i++)
            {
                var o = ornek[i % ornek.Count];
                l.Add(new Pc
                {
                    Ad = "PC-" + i.ToString("00"), GorunenAd = i % 5 == 0 ? "Duyu Bütünleme ve Fizik Tedavi Uygulama Odası " + i : i % 7 == 0 ? "" : "Bireysel Eğitim " + i,
                    Grup = i % 3 == 0 ? "ofis" : i % 3 == 1 ? "ogretmen" : "diger", Ip = "192.168.1." + (100 + i), Acik = o.Acik, SonDurum = o.SonDurum, SonGorulme = o.SonGorulme, Onizleme = o.Onizleme
                });
            }
            return l;
        }

        static Bitmap GirisDene(Func<string, bool> dogrula)
        {
            var f = new GirisFormu(dogrula, true); Yaz(f, "yanlış"); Calistir(f, "Giriş yap"); return Pencere(f);
        }
        static BilgisayarEkleForm EkleDene(string ip)
        {
            var f = new BilgisayarEkleForm(x => "Ulaşılamadı. Bilgisayar açık ve Sem Ajan kurulu olmalı."); Yaz(f, ip); Calistir(f, "Ekle"); return f;
        }

        internal static void Yaz(Form f, string metin) => Hepsi(f).OfType<Giris>().First().Text = metin;

        /// <summary>Düğmeye basar ve arka plandaki iş bitene kadar (düğme yeniden etkinleşene ya da pencere kapanana kadar) bekler.</summary>
        internal static void Calistir(Form f, string dugme)
        {
            var h = f.Handle; var b = Hepsi(f).OfType<Buton>().First(x => x.Text == dugme);
            // Mesaj döngüsü yokken await'in arayüz iş parçacığına dönmesi için (gerçek pencerede ShowDialog bunu kurar)
            WindowsFormsSynchronizationContext.AutoInstall = false; SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            Bas(f, dugme);
            for (int i = 0; i < 400 && !f.IsDisposed && !b.Enabled; i++) { Application.DoEvents(); Thread.Sleep(5); }
            Application.DoEvents();
        }

        internal static void Tus(Control c, Keys k) => typeof(Control).GetMethod("OnKeyDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(c, new object[] { new KeyEventArgs(k) });
    }
}
