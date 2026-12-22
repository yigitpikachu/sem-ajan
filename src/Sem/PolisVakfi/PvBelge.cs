// Bir öğrencinin bir ayındaki belgelerin ekranda listelenecek hali ve yanlış belgenin kaldırılması. Arayüzsüz, testli.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Sem.PolisVakfi
{
    public class PvBelge
    {
        /// <summary>null: adı tanınmayan dosya.</summary>
        public PvTur? Tur;
        public string Ad = "";      // listedeki başlık
        public string Alt = "";     // dosya adı, rapor tarihleri ya da "eksik"
        public string Yol = "";     // ay klasöründeki dosya
        public string RaporId = ""; // Raporlar arşivindeki RAM
        public bool Uyari;
        public bool Eksik => Yol == "" && RaporId == "";
        public string Anahtar => (Tur == null ? "?" : ((int)Tur.Value).ToString()) + "|" + Yol + "|" + RaporId;
    }

    public static class PvBelgeler
    {
        public const string KaldirilanKlasor = "KALDIRILANLAR";

        /// <summary>Sırayla her tür (eksikse "eksik" satırı), arşivdeki RAM'ler ve tanınmayan dosyalar. a null olabilir.</summary>
        public static List<PvBelge> Listele(PvAy a, string kod)
        {
            var l = new List<PvBelge>();
            var turler = PvMantik.GerekliTurler(kod).ToList();
            if (a != null) turler = turler.Union(a.Dosyalar.Keys).OrderBy(t => (int)t).ToList();
            foreach (var t in turler)
            {
                int once = l.Count;
                List<PvDosya> d;
                if (a != null && a.Dosyalar.TryGetValue(t, out d))
                    foreach (var x in d.OrderByDescending(x => x.Pdf).ThenBy(x => x.Yol, StringComparer.OrdinalIgnoreCase))
                        l.Add(new PvBelge { Tur = t, Ad = PvMantik.TurAdi(t), Yol = x.Yol, Alt = Path.GetFileName(x.Yol),
                                            Uyari = a.Sorunlu.Contains(x) || a.Cift.Contains(t) });
                if (a != null && t == PvTur.Ram)
                    foreach (var r in a.ArsivRam)
                        l.Add(new PvBelge { Tur = t, Ad = PvMantik.TurAdi(t), RaporId = r.Id,
                                            Alt = "Arşiv · " + (r.Baslangic?.ToString("dd.MM.yyyy") ?? "?") + " – " + (r.Surekli ? "süresiz" : r.SonGun?.ToString("dd.MM.yyyy") ?? "?") });
                if (l.Count == once) l.Add(new PvBelge { Tur = t, Ad = PvMantik.TurAdi(t), Alt = "eksik" });
            }
            if (a != null)
                foreach (var ad in a.Taninmayan)
                    l.Add(new PvBelge { Ad = "Tanınmayan", Alt = ad, Yol = Path.Combine(a.Klasor, ad), Uyari = true });
            return l;
        }

        /// <summary>
        /// Yanlış belgeyi ay klasöründen KALDIRILANLAR klasörüne taşır (silinmez). Yalnız Polis Vakfı klasörünün içindeki
        /// dosyalar taşınır; var olanın üzerine yazılmaz. Yeni yolu döndürür.
        /// </summary>
        public static string Kaldir(string kok, string yol, string ogrenci, string kod)
        {
            var tam = Path.GetFullPath(yol);
            var on = Path.GetFullPath(kok).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!tam.StartsWith(on, StringComparison.OrdinalIgnoreCase)) throw new Exception("Dosya Polis Vakfı klasöründe değil.");
            var klasor = Path.Combine(on, KaldirilanKlasor); Directory.CreateDirectory(klasor);
            var govde = PvDepo.KlasorAdi(ogrenci) + " - " + kod + " - " + Path.GetFileNameWithoutExtension(tam);
            var uzanti = Path.GetExtension(tam);
            var hedef = Path.Combine(klasor, govde + uzanti);
            for (int i = 2; File.Exists(hedef); i++) hedef = Path.Combine(klasor, govde + " (" + i + ")" + uzanti);
            File.Move(tam, hedef);
            return hedef;
        }
    }
}
