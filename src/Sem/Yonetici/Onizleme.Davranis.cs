// Davranış denetimi (yalnız geliştirici): gerçek pencereleri sahte veriyle kurar, tıklama ve klavye karşılığı olan işlevleri çalıştırıp sonucu denetler.
//   SEM_ONIZLEME=1 Sem.exe /onizleme --davranis <boş klasör>
// Ağ, internet ve kurulu hizmet kapalıdır (Yalitim); yalnız verilen klasöre yazılır.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sem.PolisVakfi;
using Sem.Yonetici;

namespace Sem.Arayuz
{
    static partial class Onizleme
    {
        static int davranisHata, davranisSayi;

        static void Beklenen(string ne, bool tamam)
        {
            davranisSayi++; if (!tamam) davranisHata++;
            Console.WriteLine((tamam ? "geçti:  " : "KALDI:  ") + ne);
        }

        static int Davranis(string klasor)
        {
            var testler = new List<(string, Action)>
            {
                ("arama ve seçim", AnaForm.DavranisSecim),
                ("dosya bırakma", AnaForm.DavranisBirakma),
                ("evrak yerleştirme", () => DavranisEvrak(Path.Combine(klasor, "evrak"))),
            };
            EkDavranislar(testler, klasor);
            foreach (var (ad, test) in testler)
            {
                Console.WriteLine("== " + ad);
                try { test(); } catch (Exception e) { Beklenen(ad + " hata vermeden bitti: " + e, false); }
                finally { MesajKutusu.OnizlemeYanit = null; }
            }
            Console.WriteLine(davranisSayi + " denetim, " + davranisHata + " kaldı");
            return davranisHata;
        }

        static partial void EkDavranislar(List<(string, Action)> l, string klasor);

        internal static void Denetle(string ne, bool tamam) => Beklenen(ne, tamam);

        /// <summary>Mesaj kutusunda yazısı verilen düğmeye basar.</summary>
        internal static void Bas(Form f, string dugme)
        {
            var b = Hepsi(f).OfType<Buton>().First(x => x.Text == dugme);
            typeof(Buton).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(b, new object[] { EventArgs.Empty });
        }

        internal static IEnumerable<Control> Hepsi(Control c) => c.Controls.Cast<Control>().SelectMany(k => new[] { k }.Concat(Hepsi(k)));

        static void Bekle(Task t) { while (!t.IsCompleted) { Application.DoEvents(); Thread.Sleep(5); } t.GetAwaiter().GetResult(); }

    }
}

namespace Sem.Yonetici
{
    public partial class AnaForm
    {
        static AnaForm DavranisFormu(bool liste) { var f = OnizlemeKur(Sem.Arayuz.Onizleme.SahtePcler(), liste, new string[0], 1100, 680, null); var h = f.Handle; return f; }
        string SeciliAdlar => string.Join(",", kartlar.Values.Where(k => k.Secili).Select(k => k.Pc.Ad).OrderBy(x => x, StringComparer.Ordinal));

        internal static void DavranisSecim()
        {
            foreach (var liste in new[] { true, false })
                using (var f = DavranisFormu(liste))
                {
                    var g = liste ? "Liste: " : "Kart: ";
                    f.araKutu.Text = "idare"; f.TumunuSec();
                    Sem.Arayuz.Onizleme.Denetle(g + "aramada Tümünü seç yalnız görünenleri seçer", f.SeciliAdlar == "IDARE-ELA,IDARE-SUMEYYE");
                    f.TumunuSec();
                    Sem.Arayuz.Onizleme.Denetle(g + "ikinci basış seçimi kaldırır", f.SeciliAdlar == "");
                    f.araKutu.Text = "müdür"; f.GrupSec("ofis");
                    Sem.Arayuz.Onizleme.Denetle(g + "aramada grup seçimi yalnız görünenleri seçer", f.SeciliAdlar == "MUDUR");
                    f.araKutu.Text = ""; f.TumunuSec();
                    Sem.Arayuz.Onizleme.Denetle(g + "arama boşken Tümünü seç hepsini seçer", f.kartlar.Values.All(k => k.Secili));
                    f.araKutu.Text = "ela";
                    Sem.Arayuz.Onizleme.Denetle(g + "arama daralınca görünmeyenler seçimden çıkar", f.SeciliAdlar == "IDARE-ELA" && f.secimYazi.Text.StartsWith("1 "));
                    f.araKutu.Text = "bulunmayan"; f.TumunuSec();
                    Sem.Arayuz.Onizleme.Denetle(g + "sonuç yokken Tümünü seç hiçbir şey seçmez", f.SeciliAdlar == "");
                }
        }

        internal static void DavranisBirakma()
        {
            foreach (var liste in new[] { true, false })
                using (var f = DavranisFormu(liste))
                {
                    var g = liste ? "Liste: " : "Kart: ";
                    Func<string, Point> yer = ad => f.BilgisayarYeri(ad);
                    Func<Point, string> hedef = n => string.Join(",", f.DosyaHedefi(n.X, n.Y).Select(p => p.Ad).OrderBy(x => x, StringComparer.Ordinal));
                    f.kartlar["MUDUR"].Secili = true;
                    Sem.Arayuz.Onizleme.Denetle(g + "seçili olmayan bilgisayara bırakılan dosya yalnız ona gider", hedef(yer("IDARE-ELA")) == "IDARE-ELA");
                    f.kartlar["IDARE-ELA"].Secili = true;
                    Sem.Arayuz.Onizleme.Denetle(g + "seçili bilgisayara bırakılan dosya bütün seçime gider", hedef(yer("MUDUR")) == "IDARE-ELA,MUDUR");
                    Sem.Arayuz.Onizleme.Denetle(g + "kapalı bilgisayar hedef olarak bulunur (bırakma kapalı gösterilir)", hedef(yer("KURUCU")) == "KURUCU" && !f.kartlar["KURUCU"].Pc.Acik);
                    string soru = "";
                    Sem.Arayuz.MesajKutusu.OnizlemeYanit = k => { soru = string.Join(" ", Sem.Arayuz.Onizleme.Hepsi(k).OfType<Label>().Select(x => x.Text)); Sem.Arayuz.Onizleme.Bas(k, "Vazgeç"); };
                    var dosya = System.IO.Path.Combine(Depo.Klasor, "ornek.txt"); System.IO.File.WriteAllText(dosya, "x");
                    f.DosyaGonder(new[] { dosya }, new List<Pc> { f.kartlar["IDARE-ELA"].Pc });
                    Sem.Arayuz.Onizleme.Denetle(g + "onayda dosyanın gideceği bilgisayarın adı yazıyor", soru.Contains("İdare (Ela)") && soru.Contains("ornek.txt"));
                }
        }

        Point BilgisayarYeri(string ad)
        {
            if (ayarlar.Liste) return liste.SatirYeri(kartlar[ad].Pc);
            var k = kartlar[ad]; return k.PointToScreen(new Point(k.Width / 2, k.Height / 2));
        }
    }
}
