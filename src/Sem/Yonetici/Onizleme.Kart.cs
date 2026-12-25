// Önizleme: masaüstü kartı, duvar kâğıdının üstünde (açık/koyu, boş/dolu/genişletilmiş).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using Sem.Ajan;
using Sem.Arayuz;
using Sem.Mantik;

namespace Sem.Arayuz
{
    static partial class Onizleme
    {
        static List<IsKaydi> KartIsleri(bool yakin)
        {
            var b = DateTime.Today;
            var l = new List<IsKaydi> {
                new IsKaydi { Id = "4", Ad = "Servis aracı muayenesi", Tarih = b.AddDays(18), Tekrar = "yillik" },
                new IsKaydi { Id = "5", Ad = "Yangın tüpü kontrolü", Tarih = b.AddDays(26), Tekrar = "yillik" },
                new IsKaydi { Id = "6", Ad = "MEB dönem sonu raporu", Tarih = b.AddDays(47), Tekrar = "tek" },
                new IsKaydi { Id = "7", Ad = "İşyeri sigortası yenileme", Tarih = b.AddDays(130), Tekrar = "yillik" } };
            if (yakin) l.AddRange(new[] {
                new IsKaydi { Id = "1", Ad = "SGK bildirgesi", Tarih = b.AddDays(-1), Tekrar = "aylik" },
                new IsKaydi { Id = "2", Ad = "Kira ödemesi", Tarih = b.AddDays(1), Tekrar = "aylik" },
                new IsKaydi { Id = "3", Ad = "Bakanlık fatura girişi", Tarih = b.AddDays(3), Tekrar = "aylik" } });
            return l;
        }

        static Bitmap KartSahnesi(bool koyu, bool bos, bool genis)
        {
            var kartlar = new List<Bitmap>();
            Bitmap Kart(KartVerisi v, KartHali d) => IsKartiCizim.Ciz(v, d, IsKartiCizim.Olc(v, d, Tema.S(700)));
            if (bos)
            {
                kartlar.Add(Kart(KartVerisi.Kur(new List<IsKaydi>(), (0, 0), false, koyu), new KartHali()));
                kartlar.Add(Kart(KartVerisi.Kur(KartIsleri(false), (0, 0), false, koyu), new KartHali()));
                kartlar.Add(Kart(KartVerisi.Kur(KartIsleri(false), (2, 5), false, koyu), new KartHali()));
            }
            else if (genis)
            {
                kartlar.Add(Kart(KartVerisi.Kur(KartIsleri(true), (2, 5), false, koyu), new KartHali { Genis = true }));
                kartlar.Add(Kart(KartVerisi.Kur(KartIsleri(false), (0, 0), true, koyu), new KartHali { Genis = true }));
            }
            else
            {
                kartlar.Add(Kart(KartVerisi.Kur(KartIsleri(true), (2, 5), false, koyu), new KartHali()));
                var isaretli = new KartHali(); isaretli.Isaretli.Add("1");
                // Başka bilgisayar: kendi işi ile yönetimin gönderdiği iş birlikte
                var karma = KartIsleri(true).Where(k => k.Id != "4").ToList(); karma.First(k => k.Id == "2").Ad = "Ayşe'nin BEP dosyası"; karma.First(k => k.Id == "3").Ad = "Dönem sonu gelişim raporları"; karma.First(k => k.Id == "3").Gonderilen = true;
                kartlar.Add(Kart(KartVerisi.Kur(karma, (0, 0), false, koyu), isaretli));
            }
            int ara = Tema.S(12), kenar = Tema.S(24);
            var r = bos ? new Bitmap(kartlar.Max(x => x.Width) + kenar * 2, kartlar.Sum(x => x.Height) + kenar * 2 + ara * 2) : new Bitmap(kartlar.Sum(x => x.Width) + kenar * 2 + ara, kartlar.Max(x => x.Height) + kenar * 2);
            using (var g = Graphics.FromImage(r))
            {
                using (var b = new LinearGradientBrush(new Rectangle(0, 0, r.Width, r.Height), koyu ? Color.FromArgb(24, 38, 62) : Color.FromArgb(176, 208, 228), koyu ? Color.FromArgb(52, 66, 92) : Color.FromArgb(226, 236, 226), 60f)) g.FillRectangle(b, 0, 0, r.Width, r.Height);
                int x = kenar, y = kenar;
                foreach (var k in kartlar) { g.DrawImageUnscaled(k, bos ? r.Width - kenar - k.Width : x, y); if (bos) y += k.Height + ara; else x += k.Width + ara; k.Dispose(); }
            }
            return r;
        }
    }
}
