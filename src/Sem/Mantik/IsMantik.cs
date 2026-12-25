// "Yapılacaklar": aylık, yıllık ya da tek seferlik işler ve ne zaman hatırlatılacakları.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Sem.Mantik
{
    public class IsKaydi
    {
        public string Id = "", Ad = "";
        /// <summary>İlk son gün; tekrar eden işlerde gün (ve yıllıkta ay) buradan alınır.</summary>
        public DateTime Tarih;
        /// <summary>"aylik", "yillik" ya da "tek".</summary>
        public string Tekrar = "aylik";
        public int UyariGun = 3;
        /// <summary>Yapıldı işaretlenen son son gün; MinValue = hiç.</summary>
        public DateTime Yapilan;
    }

    public static class IsMantik
    {
        /// <summary>n. tekrarın son günü (0 = ilk). Kısa aylarda ayın son gününe iner, sonraki ay yine asıl güne döner.</summary>
        static DateTime Tekrar(IsKaydi k, int n) => k.Tekrar == "yillik" ? k.Tarih.AddYears(n) : k.Tarih.AddMonths(n);

        /// <summary>Yapılmamış en eski son gün; tek seferlik iş yapıldıysa null.</summary>
        public static DateTime? Sonraki(IsKaydi k)
        {
            if (k.Yapilan < k.Tarih) return k.Tarih;
            if (k.Tekrar == "tek") return null;
            for (int n = 1; n < 2400; n++) { var t = Tekrar(k, n); if (t > k.Yapilan) return t; }
            return null;
        }

        /// <summary>Yapıldı: bekleyen iş kapanır. Birkaç dönem işaretlenmeden geçtiyse hepsi birden kapanır.</summary>
        public static void Yapildi(IsKaydi k, DateTime bugun)
        {
            var s = Sonraki(k); if (s == null) return;
            var son = s.Value;
            if (k.Tekrar != "tek")
                for (int n = 1; n < 2400; n++) { var t = Tekrar(k, n); if (t > bugun) break; if (t > son) son = t; }
            k.Yapilan = son;
        }

        /// <summary>Gecikenler ve uyarı süresine girenler, en yakını üstte.</summary>
        public static List<(IsKaydi Is, DateTime Gun)> Yaklasanlar(IEnumerable<IsKaydi> l, DateTime bugun) =>
            l.Select(k => (k, s: Sonraki(k))).Where(x => x.s != null && (x.s.Value - bugun.Date).TotalDays <= x.k.UyariGun)
             .OrderBy(x => x.s.Value).ThenBy(x => x.k.Ad).Select(x => (x.k, x.s.Value)).ToList();

        public static string Kalan(DateTime gun, DateTime bugun)
        {
            int f = (int)(gun.Date - bugun.Date).TotalDays;
            return f < 0 ? -f + " gün gecikti" : f == 0 ? "bugün son gün" : f == 1 ? "yarın" : f + " gün kaldı";
        }

        const string Bicim = "yyyy-MM-dd";
        public static string Satir(IsKaydi k) => string.Join("\t", k.Id, Temiz(k.Ad), k.Tarih.ToString(Bicim, CultureInfo.InvariantCulture), k.Tekrar, k.UyariGun.ToString(CultureInfo.InvariantCulture), k.Yapilan == DateTime.MinValue ? "" : k.Yapilan.ToString(Bicim, CultureInfo.InvariantCulture));
        static string Temiz(string s) => (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();

        public static List<IsKaydi> Oku(IEnumerable<string> satirlar)
        {
            var l = new List<IsKaydi>();
            foreach (var s in satirlar)
            {
                var a = s.Split('\t'); DateTime t, y; int u;
                if (a.Length < 5 || a[1] == "" || !DateTime.TryParseExact(a[2], Bicim, CultureInfo.InvariantCulture, DateTimeStyles.None, out t) || !int.TryParse(a[4], out u)) continue;
                var k = new IsKaydi { Id = a[0], Ad = a[1], Tarih = t, Tekrar = a[3] == "yillik" || a[3] == "tek" ? a[3] : "aylik", UyariGun = Math.Max(0, Math.Min(365, u)) };
                if (a.Length > 5 && DateTime.TryParseExact(a[5], Bicim, CultureInfo.InvariantCulture, DateTimeStyles.None, out y)) k.Yapilan = y;
                l.Add(k);
            }
            return l;
        }
    }
}
