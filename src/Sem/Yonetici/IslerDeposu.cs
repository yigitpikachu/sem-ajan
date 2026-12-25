// Yapılacaklar ve masaüstü kartının ayarları: panel ile masaüstündeki kart aynı kullanıcı klasörünü okur.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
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

        /// <summary>Listeyi okur, değiştirir, yazar. Panel ile kart ayrı süreçlerdir: ikisi aynı anda yazıp birbirinin değişikliğini silmesin.
        /// Liste okunamazsa yazmadan hata verir (boş liste gerçek listenin üstüne yazılmaz).</summary>
        public static void Degistir(Action<List<IsKaydi>> degisiklik)
        {
            using (var kilit = new Mutex(false, @"Local\SemIsler"))
            {
                bool alindi = false;
                try { alindi = kilit.WaitOne(3000); } catch (AbandonedMutexException) { alindi = true; }
                if (!alindi) throw new IOException("Liste şu an kullanılıyor.");
                try { var l = OkuKesin(); degisiklik(l); Yaz(l); }
                finally { kilit.ReleaseMutex(); }
            }
        }

        /// <summary>Güncel liste, yoksa hata. Dosya başka bir programda kilitliyse yedeğe geçilmez: eski liste asıl dosyanın üstüne yazılıp son işleri silerdi.
        /// Yedek yalnız asıl dosya yok ya da boşken (yazma yarıda kalmış) okunur.</summary>
        public static List<IsKaydi> OkuKesin()
        {
            foreach (var f in new[] { Yol("isler.txt"), Yol("isler.txt.yedek") })
            {
                var s = SatirlarKesin(f);
                if (s.Any(x => x.Trim() != "")) return IsMantik.Oku(s);
            }
            return new List<IsKaydi>();
        }

        /// <summary>Dosya yoksa boş; kilitliyse kısa süre yeniden dener, sonra hata verir.</summary>
        static string[] SatirlarKesin(string f)
        {
            for (int i = 0; ; i++)
                try { return File.ReadAllLines(f, System.Text.Encoding.UTF8); }
                catch (FileNotFoundException) { return new string[0]; }
                catch (DirectoryNotFoundException) { return new string[0]; }
                catch (Exception e) when (i < 5 && (e is IOException || e is UnauthorizedAccessException)) { Thread.Sleep(40); }
        }

        /// <summary>Kart açık mı, ekrandaki yeri ve genişletilmiş mi ("acik=1", "x=…", "y=…", "genis=1").</summary>
        public static (bool Acik, int? X, int? Y, bool Genis) Kart()
        {
            bool acik = false, genis = false; int? x = null, y = null;
            if (!File.Exists(Yol("isler-kart.txt"))) return (false, null, null, false);
            try
            {
                foreach (var s in File.ReadAllLines(Yol("isler-kart.txt")))
                {
                    var a = s.Split('='); int n; if (a.Length != 2 || !int.TryParse(a[1], out n)) continue;
                    if (a[0] == "acik") acik = n == 1; else if (a[0] == "x") x = n; else if (a[0] == "y") y = n; else if (a[0] == "genis") genis = n == 1;
                }
            }
            catch { }
            return (acik, x, y, genis);
        }
        public static void KartYaz(bool acik, int? x, int? y, bool genis)
        {
            try { Depo.GuvenliYaz(Yol("isler-kart.txt"), new List<string> { "acik=" + (acik ? 1 : 0), x == null ? "" : "x=" + x, y == null ? "" : "y=" + y, "genis=" + (genis ? 1 : 0) }); } catch { }
        }

        /// <summary>Panelin bu bilgisayara gönderdiği işler: hizmet yazar, kullanıcı yalnız okur. İlk satır damga.</summary>
        internal static string UzakKlasor;
        public static string UzakDosya => Path.Combine(UzakKlasor ?? Sem.Ajan.AjanAyar.OrtakKlasor, "isler.txt");
        public static bool UzakVar => File.Exists(UzakDosya);
        public static List<IsKaydi> UzakOku()
        {
            if (!UzakVar) return new List<IsKaydi>();
            var l = IsMantik.Oku(File.ReadAllLines(UzakDosya, System.Text.Encoding.UTF8)); foreach (var k in l) k.Gonderilen = true; return l;
        }

        /// <summary>İşi listeye ekler. kartAc: listenin ilk işiyse kart kendiliğinden açılır; sonra kapatılırsa kapalı kalır.</summary>
        public static void Ekle(IsKaydi k, bool kartAc)
        {
            bool ilk = false; Degistir(l => { ilk = l.Count == 0; l.Add(k); });
            if (ilk && kartAc) { var d = Kart(); if (!d.Acik) KartYaz(true, d.X, d.Y, d.Genis); }
        }

        /// <summary>Kartın okuduğu dosyaların değişme zamanları: değişmediyse hiçbiri açılmaz.</summary>
        public static string KartDamgasi() =>
            string.Join("|", new[] { Yol("isler.txt"), Yol("isler-kart.txt"), Yol("rapor-sayisi.txt"), UzakDosya }.Select(f => File.GetLastWriteTimeUtc(f).Ticks));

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
