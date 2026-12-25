// "Dosya bul": adla arama. Saf kısımlar (testli) ve klasör dolaşımı.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Sem.Ortak
{
    public static class DosyaAramaMantik
    {
        public const int EnCok = 200, SureMs = 20000, EnDerin = 14;
        static readonly CultureInfo tr = CultureInfo.GetCultureInfo("tr-TR");

        /// <summary>Büyük/küçük harf ve Türkçe harf farkı gözetmeden karşılaştırma için: "ŞİİR.DOCX" = "siir.docx".</summary>
        public static string Sade(string s)
        {
            var sb = new StringBuilder((s ?? "").Normalize(NormalizationForm.FormC).ToLower(tr));
            for (int i = 0; i < sb.Length; i++)
                switch (sb[i]) { case 'ı': sb[i] = 'i'; break; case 'ş': sb[i] = 's'; break; case 'ç': sb[i] = 'c'; break; case 'ğ': sb[i] = 'g'; break; case 'ö': sb[i] = 'o'; break; case 'ü': sb[i] = 'u'; break; case 'â': sb[i] = 'a'; break; case 'î': sb[i] = 'i'; break; case 'û': sb[i] = 'u'; break; }
            return sb.ToString();
        }

        public static string[] Kelimeler(string aranan) => Sade(aranan).Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);

        /// <summary>Bütün kelimeler dosya adında geçiyorsa (sıra önemsiz).</summary>
        public static bool Uyuyor(string ad, string[] kelimeler)
        {
            if (kelimeler.Length == 0) return false;
            var s = Sade(ad);
            return kelimeler.All(k => s.Contains(k));
        }

        /// <summary>Kişisel dosya bulunmayacak sistem klasörleri. kokte: sürücünün hemen altındaki klasör.</summary>
        public static bool Atla(string klasorAdi, bool kokte)
        {
            var a = Sade(klasorAdi);
            if (a == "appdata" || a == "node_modules" || a.StartsWith("$")) return true;
            if (!kokte) return false;
            return a == "windows" || a == "program files" || a == "program files (x86)" || a == "programdata" || a == "system volume information" || a == "recovery" || a == "perflogs" || a == "sem silinenler" || a == "windows.old";
        }

        /// <summary>Kökleri sırayla, önce yüzeydeki klasörlerden dolaşır. Süre ya da sayı sınırında durursa yarim=true.</summary>
        public static List<FileInfo> Ara(IEnumerable<string> kokler, string aranan, out bool yarim, int sureMs = SureMs, int enCok = EnCok)
        {
            var bulunan = new List<FileInfo>(); var k = Kelimeler(aranan); yarim = false;
            if (k.Length == 0) return bulunan;
            var saat = Stopwatch.StartNew();
            var sira = new Queue<Tuple<DirectoryInfo, int>>(); var gorulen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var y in kokler) if (gorulen.Add(y)) sira.Enqueue(Tuple.Create(new DirectoryInfo(y), 0));
            while (sira.Count > 0)
            {
                if (saat.ElapsedMilliseconds > sureMs) { yarim = true; break; }
                var o = sira.Dequeue(); var d = o.Item1; bool kokte = d.Parent == null;
                try
                {
                    foreach (var x in d.EnumerateFileSystemInfos())
                    {
                        if ((x.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                        if (x is DirectoryInfo alt)
                        {
                            if (o.Item2 < EnDerin && !Atla(alt.Name, kokte) && gorulen.Add(alt.FullName)) sira.Enqueue(Tuple.Create(alt, o.Item2 + 1));
                        }
                        else if (x is FileInfo f && !f.Name.StartsWith("~$") && Uyuyor(f.Name, k))
                        {
                            bulunan.Add(f);
                            if (bulunan.Count >= enCok) { yarim = true; return bulunan; }
                        }
                    }
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is System.Security.SecurityException) { }
            }
            return bulunan;
        }
    }
}
