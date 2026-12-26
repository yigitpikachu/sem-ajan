// Telegram grubundan rapor isteme: komut adı, liste numarası ve bekleyen seçimler (arayüzsüz, ağsız).
using System;
using System.Collections.Generic;
using System.Linq;

namespace Sem.Mantik
{
    public static class RaporSorgu
    {
        /// <summary>
        /// Mesajın ilk kelimesinden (RaporOkuyucu.Katla ile sadeleştirilmiş) istenen türler:
        /// "rapor" ikisi, "ram" yalnız RAM, "çözger" yalnız ÇÖZGER. Komut değilse null.
        /// </summary>
        public static string[] Turler(string ilkKelime)
        {
            switch (ilkKelime)
            {
                case "RAPOR": return new[] { "RAM", "ÇÖZGER" };
                case "RAM": return new[] { "RAM" };
                case "COZGER": return new[] { "ÇÖZGER" };
                default: return null;
            }
        }

        /// <summary>Listeden seçim: "2", "2." ya da "2)" → 2. Mesajda başka bir şey varsa 0.</summary>
        public static int SecimNo(string metin)
        {
            var s = (metin ?? "").Trim().TrimEnd('.', ')');
            return s.Length >= 1 && s.Length <= 2 && s.All(c => c >= '0' && c <= '9') ? int.Parse(s) : 0;
        }
    }

    public class RaporSecenek { public string Anahtar = "", Ad = "", Ek = ""; }

    /// <summary>Gruba yazılan listeler: numarayı yalnız soran kişi, süresi içinde ve bir kez seçebilir.</summary>
    public class RaporSecimler
    {
        public static readonly TimeSpan Sure = TimeSpan.FromMinutes(10);
        class Bekleyen { public string[] Turler; public List<RaporSecenek> Liste; public DateTime Zaman; public int Mesaj; }
        readonly Dictionary<long, Bekleyen> l = new Dictionary<long, Bekleyen>();

        /// <summary>zaman ve mesaj: gruba yazılan listenin sunucu saati ve numarası.</summary>
        public void Koy(long kisi, string[] turler, List<RaporSecenek> liste, DateTime zaman, int mesaj) =>
            l[kisi] = new Bekleyen { Turler = turler, Liste = liste, Zaman = zaman, Mesaj = mesaj };

        public void Sil(long kisi) => l.Remove(kisi);

        /// <summary>Seçilen öğrenci. Bekleyen liste yoksa, süresi geçtiyse, listeden önce yazıldıysa ya da numara listede yoksa null.</summary>
        public RaporSecenek Sec(long kisi, int no, DateTime zaman, int mesaj, out string[] turler)
        {
            turler = null;
            if (!l.TryGetValue(kisi, out var b) || mesaj <= b.Mesaj) return null;
            if (zaman - b.Zaman > Sure) { l.Remove(kisi); return null; }
            if (no < 1 || no > b.Liste.Count) return null;
            l.Remove(kisi);
            turler = b.Turler;
            return b.Liste[no - 1];
        }

        /// <summary>Listenin satırları: "1. Ad". Aynı adlılar ayırt edilsin diye yanlarına Ek yazılır.</summary>
        public static string Satirlar(List<RaporSecenek> liste) =>
            string.Join("\n", liste.Select((x, i) => (i + 1) + ". " + x.Ad + (x.Ek != "" && liste.Count(y => y.Ad == x.Ad) > 1 ? " (" + x.Ek + ")" : "")));
    }
}
