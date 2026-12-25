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
        /// <summary>İşin kartında ayrıca görüneceği bilgisayarların adları; boşsa yalnız panelin bilgisayarında görünür.</summary>
        public List<string> Pcler = new List<string>();
        /// <summary>Bu bilgisayara panelden gönderildi (kullanıcının kendi işi değil). Dosyaya yazılmaz.</summary>
        public bool Gonderilen;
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

        /// <summary>Uyarı süresine henüz girmemiş işler, en yakını üstte (tekrar eden işin yalnız sıradaki günü).</summary>
        public static List<(IsKaydi Is, DateTime Gun)> Ileridekiler(IEnumerable<IsKaydi> l, DateTime bugun) =>
            l.Select(k => (k, s: Sonraki(k))).Where(x => x.s != null && (x.s.Value - bugun.Date).TotalDays > x.k.UyariGun)
             .OrderBy(x => x.s.Value).ThenBy(x => x.k.Ad).Select(x => (x.k, x.s.Value)).ToList();

        /// <summary>İleri tarihli işin kalan süresi, dar sütun için kısa: "18 gün", "4 ay", "2 yıl".</summary>
        public static string KisaKalan(DateTime gun, DateTime bugun)
        {
            int f = (int)(gun.Date - bugun.Date).TotalDays;
            return f <= 60 ? f + " gün" : f < 700 ? (int)Math.Round(f / 30.4) + " ay" : (int)Math.Round(f / 365.25) + " yıl";
        }

        /// <summary>Kartta işaretlenen işi, o arada başka yerde kapatılmadıysa kapatır. gun: işaretlendiğinde görünen son gün.</summary>
        public static bool YapildiGun(IEnumerable<IsKaydi> l, string id, DateTime gun, DateTime bugun)
        {
            var k = l.FirstOrDefault(x => x.Id == id);
            if (k == null || Sonraki(k) != gun.Date) return false;
            Yapildi(k, bugun); return true;
        }

        /// <summary>Verilen bilgisayarın kartına gidecek satırlar. Biten işler ve öbür bilgisayarların adları gönderilmez.</summary>
        public static List<string> KartSatirlari(IEnumerable<IsKaydi> l, string pc) =>
            l.Where(k => Sonraki(k) != null && k.Pcler.Contains(pc, StringComparer.OrdinalIgnoreCase))
             .Select(k => Satir(new IsKaydi { Id = k.Id, Ad = k.Ad, Tarih = k.Tarih, Tekrar = k.Tekrar, UyariGun = k.UyariGun, Yapilan = k.Yapilan })).ToList();

        /// <summary>Karttan panele bildirilen işaret: "id|yyyy-MM-dd".</summary>
        public static string Isaret(string id, DateTime gun) => id + "|" + gun.ToString(Bicim, CultureInfo.InvariantCulture);
        public static (string Id, DateTime Gun)? IsaretOku(string s)
        {
            var a = (s ?? "").Split('|'); DateTime t;
            if (a.Length != 2 || a[0] == "" || !DateTime.TryParseExact(a[1], Bicim, CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) return null;
            return (a[0], t);
        }

        public static string Kalan(DateTime gun, DateTime bugun)
        {
            int f = (int)(gun.Date - bugun.Date).TotalDays;
            return f < 0 ? -f + " gün gecikti" : f == 0 ? "bugün son gün" : f == 1 ? "yarın" : f + " gün kaldı";
        }

        const string Bicim = "yyyy-MM-dd";
        public static string Satir(IsKaydi k) => string.Join("\t", k.Id, Temiz(k.Ad), k.Tarih.ToString(Bicim, CultureInfo.InvariantCulture), k.Tekrar, k.UyariGun.ToString(CultureInfo.InvariantCulture), k.Yapilan == DateTime.MinValue ? "" : k.Yapilan.ToString(Bicim, CultureInfo.InvariantCulture), string.Join(";", k.Pcler.Select(Temiz)));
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
                if (a.Length > 6) k.Pcler = a[6].Split(';').Where(x => x != "").ToList();
                l.Add(k);
            }
            return l;
        }
    }
}
