// Polis Vakfı ekranının önizlemesi (tamamı uydurma verilerle): SEM_ONIZLEME=1 Sem.exe /onizleme <klasör> polisvakfi
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Sem.PolisVakfi;

namespace Sem.Arayuz
{
    static partial class Onizleme
    {
        static void PolisVakfiSahneleri(List<(string, Func<Bitmap>)> l)
        {
            l.Add(("80-polisvakfi-ogrenciler", () => PolisVakfi()));
        }

        static Bitmap PolisVakfi()
        {
            var kok = Path.Combine(Path.GetTempPath(), "pv_onizleme_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(kok);
            var kisiler = new[]
            {
                new PvKisi { Ad = "Deniz Örnek Yıldız", Tc = "10000000146", Veli = "Kemal Yıldız", VeliTc = "10000000146", Sicil = "111222", Telefon = "0555 000 00 00" },
                new PvKisi { Ad = "Ege Demo", Tc = "10000000146", Veli = "Ayşe Demo", Sicil = "333444" },
                new PvKisi { Ad = "Can Deneme", Tc = "10000000146", Veli = "Okan Deneme", Sicil = "555666", Telefon = "0555 111 11 11" },
                new PvKisi { Ad = "Ada Sınama", Tc = "10000000146", Veli = "Elif Sınama" }
            };
            PvDepo.Kaydet(kok, kisiler.ToList());
            for (int i = 0; i < 3; i++)
            {
                var kod = DateTime.Today.ToString("yyyy-MM");
                var ay = Path.Combine(kok, PvDepo.KlasorAdi(kisiler[i].Ad), DateTime.Today.Year.ToString(), kod);
                Directory.CreateDirectory(ay);
                foreach (var t in PvMantik.GerekliTurler(kod))
                    if (i == 0 || t != PvTur.Bordro) File.WriteAllText(Path.Combine(ay, (int)t + " " + PvMantik.TurAdi(t) + ".pdf"), "x");
            }
            File.WriteAllText(Path.Combine(Yonetici.Depo.Klasor, "polisvakfi_klasor.txt"), kok);
            var f = new Yonetici.PolisVakfiForm((m, t) => { });
            f.OnizlemeHazirla();
            f.StartPosition = FormStartPosition.Manual; f.Location = Point.Empty; f.Show();
            for (int i = 0; i < 40; i++) { Application.DoEvents(); Thread.Sleep(50); } // klasör taraması bitsin (giriş: iki bölüm kartı)
            return Pencere(f);
        }
    }
}
