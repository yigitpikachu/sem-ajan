// Polis Vakfı yedeği: hangi dosyaların yedek bilgisayarına gideceğini belirler. Arayüzsüz, ağsız, testli.
// Satır biçimi: "göreli yol|boyut|değişme (UTC saniye)". Yedekte olmayan ya da boyutu/zamanı değişen dosya gönderilir.
// Hiçbir şey silinmez: ana bilgisayarda silinen dosya yedekte kalır.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Sem.PolisVakfi
{
    public static class PvYedekMantik
    {
        public const long EnCokDosyaBayt = 64L * 1024 * 1024;

        public static bool Yedeklenir(string goreli)
        {
            var ad = Path.GetFileName(goreli ?? "") ?? "";
            var k = ad.ToLowerInvariant();
            if (k == "") return false;
            if (k.StartsWith("~$") || k == "thumbs.db" || k == "desktop.ini") return false;
            if (k.EndsWith(".tmp") || k.EndsWith(".onceki") || k.EndsWith(".yukleniyor")) return false;
            return true;
        }

        /// <summary>Kök klasördeki yedeklenecek dosyalar. Çok büyük dosyalar atlanır (sayısı atlanan'da).</summary>
        public static List<string> YerelListe(string kok, out int atlanan)
        {
            atlanan = 0; var l = new List<string>();
            if (string.IsNullOrEmpty(kok) || !Directory.Exists(kok)) return l;
            var tamKok = Path.GetFullPath(kok).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            foreach (var f in Directory.GetFiles(kok, "*", SearchOption.AllDirectories))
            {
                var goreli = Path.GetFullPath(f).Substring(tamKok.Length);
                if (!Yedeklenir(goreli)) continue;
                FileInfo fi; try { fi = new FileInfo(f); } catch { continue; }
                if (fi.Length > EnCokDosyaBayt) { atlanan++; continue; }
                l.Add(goreli + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks / TimeSpan.TicksPerSecond);
            }
            return l;
        }

        /// <summary>Yedekte olmayan ya da değişmiş dosyalar.</summary>
        public static List<string> Gidecekler(IEnumerable<string> yerel, IEnumerable<string> uzak)
        {
            var orada = new HashSet<string>(uzak.Where(x => x != ""), StringComparer.OrdinalIgnoreCase);
            return yerel.Where(x => !orada.Contains(x)).ToList();
        }

        public static string[] Parcala(string satir)
        {
            var p = satir.Split('|');
            return p.Length == 3 ? p : null;
        }
    }
}
