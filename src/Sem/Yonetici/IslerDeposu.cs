// Yapılacaklar ve masaüstü kartının ayarları: panel ile masaüstündeki kart aynı kullanıcı klasörünü okur.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Sem.Mantik;

namespace Sem.Yonetici
{
    static class IslerDeposu
    {
        /// <summary>Önizleme için başka klasör.</summary>
        internal static string Klasor;
        static string Yol(string ad) => Path.Combine(Klasor ?? Depo.Klasor, ad);

        public static bool Var => File.Exists(Yol("isler.txt"));
        public static List<IsKaydi> Oku() => Var ? IsMantik.Oku(Depo.GuvenliOku(Yol("isler.txt"))) : new List<IsKaydi>();
        /// <summary>İlk satır başlık: liste boşalsa da dosya boş kalmaz (boş dosya bozuk sayılıp yedeği okunur).</summary>
        public static void Yaz(IEnumerable<IsKaydi> l) => Depo.GuvenliYaz(Yol("isler.txt"), new[] { "# yapilacaklar" }.Concat(l.Select(IsMantik.Satir)).ToList());

        /// <summary>Kart açık mı ve ekrandaki yeri ("acik=1", "x=…", "y=…").</summary>
        public static (bool Acik, int? X, int? Y) Kart()
        {
            bool acik = false; int? x = null, y = null;
            if (!File.Exists(Yol("isler-kart.txt"))) return (false, null, null);
            try
            {
                foreach (var s in File.ReadAllLines(Yol("isler-kart.txt")))
                {
                    var a = s.Split('='); int n; if (a.Length != 2 || !int.TryParse(a[1], out n)) continue;
                    if (a[0] == "acik") acik = n == 1; else if (a[0] == "x") x = n; else if (a[0] == "y") y = n;
                }
            }
            catch { }
            return (acik, x, y);
        }
        public static void KartYaz(bool acik, int? x, int? y)
        {
            try { Depo.GuvenliYaz(Yol("isler-kart.txt"), new List<string> { "acik=" + (acik ? 1 : 0), x == null ? "" : "x=" + x, y == null ? "" : "y=" + y }); } catch { }
        }

        /// <summary>Panelin son gördüğü süresi dolan ve dolmak üzere olan rapor sayısı.</summary>
        public static void RaporYaz(int gecen, int yaklasan)
        {
            try { var m = gecen + " " + yaklasan; var f = Yol("rapor-sayisi.txt"); if (!File.Exists(f) || File.ReadAllText(f) != m) File.WriteAllText(f, m); } catch { }
        }
        public static (int Gecen, int Yaklasan) Rapor()
        {
            try { var a = File.ReadAllText(Yol("rapor-sayisi.txt")).Split(' '); return (int.Parse(a[0]), int.Parse(a[1])); } catch { return (0, 0); }
        }
    }
}
