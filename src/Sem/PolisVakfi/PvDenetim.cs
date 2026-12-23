// Evde Destek > Denetim evrakları: Polis Vakfı klasöründeki "DENETİM EVRAKLARI" klasörü. Her başlık bir alt klasördür, başlıksız evrak klasörün kendisinde durur.
// Arayüzsüz, ağsız, testli. Yüklenen dosya kopyalanır (aslına dokunulmaz), var olanın üzerine yazılmaz, kaldırılan silinmez: KALDIRILANLAR klasörüne taşınır.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Sem.PolisVakfi
{
    public class PvDenetimEvrak
    {
        public string Baslik = "", Ad = "", Yol = "";
        public long Boyut; public DateTime Eklenme;
    }

    public class PvDenetimBaslik
    {
        /// <summary>"" ise başlıksız evrak.</summary>
        public string Ad = "";
        public List<PvDenetimEvrak> Evraklar = new List<PvDenetimEvrak>();
    }

    public static class PvDenetim
    {
        public const string Klasor = "DENETİM EVRAKLARI";
        public static string Yol(string kok) => Path.Combine(kok, Klasor);

        static readonly StringComparer tr = StringComparer.Create(new System.Globalization.CultureInfo("tr-TR"), true);
        static bool Gizli(string ad) => ad.StartsWith("~$") || ad.EndsWith(".yukleniyor", StringComparison.OrdinalIgnoreCase) || ad.Equals("Thumbs.db", StringComparison.OrdinalIgnoreCase) || ad.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase);

        /// <summary>Başlıklar ada göre sıralı, başlıksız evrak (varsa) en sonda. Klasör henüz yoksa boş liste.</summary>
        public static List<PvDenetimBaslik> Listele(string kok)
        {
            var l = new List<PvDenetimBaslik>(); var ust = Yol(kok);
            if (!Directory.Exists(ust)) return l;
            foreach (var d in Directory.GetDirectories(ust).OrderBy(Path.GetFileName, tr)) l.Add(new PvDenetimBaslik { Ad = Path.GetFileName(d), Evraklar = Oku(d, Path.GetFileName(d)) });
            var acik = Oku(ust, ""); if (acik.Count > 0) l.Add(new PvDenetimBaslik { Evraklar = acik });
            return l;
        }

        static List<PvDenetimEvrak> Oku(string klasor, string baslik)
        {
            var l = new List<PvDenetimEvrak>();
            foreach (var f in Directory.GetFiles(klasor).Where(f => !Gizli(Path.GetFileName(f))).OrderBy(Path.GetFileName, tr))
            {
                var e = new PvDenetimEvrak { Baslik = baslik, Ad = Path.GetFileName(f), Yol = f };
                try { var fi = new FileInfo(f); e.Boyut = fi.Length; e.Eklenme = fi.CreationTime; } catch { }
                l.Add(e);
            }
            return l;
        }

        /// <summary>Windows'un kabul etmediği karakterler atılır, boşluklar teke iner.</summary>
        public static string TemizAd(string ad)
        {
            var t = Regex.Replace(ad ?? "", @"[\\/:*?""<>|\x00-\x1f]", " ");
            return Regex.Replace(t, @"\s+", " ").Trim().TrimEnd('.').Trim();
        }

        static string BaslikKlasoru(string kok, string baslik)
        {
            if (string.IsNullOrEmpty(baslik)) return Yol(kok);
            if (TemizAd(baslik) != baslik) throw new Exception("Başlık adı geçersiz.");
            return Path.Combine(Yol(kok), baslik);
        }

        /// <summary>Hata varsa metnini, yoksa null döndürür. ad, klasör adında kullanılacak biçime getirilir.</summary>
        public static string BaslikEkle(string kok, ref string ad)
        {
            ad = TemizAd(ad); var hata = AdDenetle(ad, 80); if (hata != null) return hata;
            if (!Directory.Exists(kok)) return "Polis Vakfı klasörü bulunamadı.";
            var k = BaslikKlasoru(kok, ad); if (Directory.Exists(k)) return "Bu başlık zaten var.";
            Directory.CreateDirectory(k); return null;
        }

        static readonly Regex ayrilmis = new Regex(@"^(con|prn|aux|nul|com\d|lpt\d)(\..*)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static string AdDenetle(string ad, int enCok) => ad == "" ? "Bir ad yazın." : ad.Length > enCok ? "Ad en çok " + enCok + " karakter olabilir." : ayrilmis.IsMatch(ad) ? "Windows bu adı kabul etmiyor." : null;

        public static string BaslikAdDegistir(string kok, string eski, ref string yeni)
        {
            yeni = TemizAd(yeni); var hata = AdDenetle(yeni, 80); if (hata != null) return hata;
            string a = BaslikKlasoru(kok, eski), b = BaslikKlasoru(kok, yeni);
            if (a == b) return null;
            if (a.Equals(b, StringComparison.OrdinalIgnoreCase)) { var ara = a + ".yukleniyor"; Directory.Move(a, ara); Directory.Move(ara, b); return null; } // yalnız büyük/küçük harf
            if (Directory.Exists(b)) return "Bu başlık zaten var.";
            Directory.Move(a, b); return null;
        }

        /// <summary>Yalnız boş başlık kaldırılır.</summary>
        public static string BaslikKaldir(string kok, string ad)
        {
            if (string.IsNullOrEmpty(ad)) return "Başlık seçilmedi.";
            var k = BaslikKlasoru(kok, ad); if (!Directory.Exists(k)) return null;
            if (Oku(k, ad).Count > 0 || Directory.GetDirectories(k).Length > 0) return "Başlıkta evrak var. Önce evrakları taşıyın ya da kaldırın.";
            foreach (var f in Directory.GetFiles(k)) File.Delete(f); // yalnız Thumbs.db gibi gizli artıklar
            Directory.Delete(k); return null;
        }

        public class YuklemeSonucu { public int Eklenen, ZatenVar; public List<string> Hatalar = new List<string>(); public string Son = ""; }

        /// <summary>
        /// Dosyaları başlığın klasörüne kopyalar. Aynı adla aynı içerik varsa atlanır; ad aynı, içerik farklıysa "(2)" eklenir.
        /// Kopya geçici adla yazılıp bitince adını alır: yarım kalan dosya listede görünmez.
        /// </summary>
        public static YuklemeSonucu Yukle(string kok, string baslik, IEnumerable<string> dosyalar)
        {
            var s = new YuklemeSonucu();
            if (!Directory.Exists(kok)) { s.Hatalar.Add("Polis Vakfı klasörü bulunamadı."); return s; }
            var klasor = BaslikKlasoru(kok, baslik); Directory.CreateDirectory(klasor);
            foreach (var f in dosyalar)
            {
                var ad = Path.GetFileName(f); string gecici = "";
                try
                {
                    if (Directory.Exists(f)) { s.Hatalar.Add(ad + ": klasör yüklenmez, içindeki dosyaları seçin"); continue; }
                    if (Path.GetFullPath(Path.GetDirectoryName(Path.GetFullPath(f))).Equals(Path.GetFullPath(klasor), StringComparison.OrdinalIgnoreCase)) { s.ZatenVar++; continue; }
                    var hedef = Path.Combine(klasor, ad); bool ayni = false;
                    for (int i = 2; File.Exists(hedef); i++)
                    {
                        if (AyniIcerik(f, hedef)) { ayni = true; break; }
                        hedef = Path.Combine(klasor, Path.GetFileNameWithoutExtension(ad) + " (" + i + ")" + Path.GetExtension(ad));
                    }
                    if (ayni) { s.ZatenVar++; continue; }
                    gecici = hedef + ".yukleniyor"; File.Copy(f, gecici, true);
                    File.SetAttributes(gecici, FileAttributes.Normal); File.SetCreationTime(gecici, DateTime.Now);
                    File.Move(gecici, hedef); gecici = ""; s.Eklenen++; s.Son = hedef;
                }
                catch (Exception e) { s.Hatalar.Add(ad + ": " + e.Message); }
                finally { if (gecici != "") try { File.Delete(gecici); } catch { } }
            }
            return s;
        }

        static bool AyniIcerik(string a, string b)
        {
            if (new FileInfo(a).Length != new FileInfo(b).Length) return false;
            using (var x = new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var y = new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var h = System.Security.Cryptography.SHA256.Create())
                return h.ComputeHash(x).SequenceEqual(h.ComputeHash(y));
        }

        static string Icinde(string kok, string yol)
        {
            var tam = Path.GetFullPath(yol); var on = Path.GetFullPath(Yol(kok)).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!tam.StartsWith(on, StringComparison.OrdinalIgnoreCase)) throw new Exception("Dosya denetim evrakları klasöründe değil.");
            if (!File.Exists(tam)) throw new Exception("Dosya bulunamadı, listeyi yenileyin.");
            return tam;
        }

        static string BosYer(string klasor, string govde, string uzanti)
        {
            var hedef = Path.Combine(klasor, govde + uzanti);
            for (int i = 2; File.Exists(hedef); i++) hedef = Path.Combine(klasor, govde + " (" + i + ")" + uzanti);
            return hedef;
        }

        /// <summary>Evrakı başka başlığa taşır; yeni yolunu döndürür.</summary>
        public static string Tasi(string kok, string yol, string baslik)
        {
            var tam = Icinde(kok, yol); var klasor = BaslikKlasoru(kok, baslik); Directory.CreateDirectory(klasor);
            if (Path.GetDirectoryName(tam).Equals(Path.GetFullPath(klasor), StringComparison.OrdinalIgnoreCase)) return tam;
            var hedef = BosYer(klasor, Path.GetFileNameWithoutExtension(tam), Path.GetExtension(tam)); File.Move(tam, hedef); return hedef;
        }

        /// <summary>Uzantı korunur. Hata varsa metnini, yoksa null döndürür.</summary>
        public static string AdDegistir(string kok, string yol, string yeniAd, out string yeniYol)
        {
            var tam = Icinde(kok, yol); yeniYol = tam; var uz = Path.GetExtension(tam); var ad = TemizAd(yeniAd);
            if (uz != "" && ad.EndsWith(uz, StringComparison.OrdinalIgnoreCase)) ad = ad.Substring(0, ad.Length - uz.Length).TrimEnd();
            var hata = AdDenetle(ad, 120); if (hata != null) return hata;
            var hedef = Path.Combine(Path.GetDirectoryName(tam), ad + uz);
            if (hedef == tam) return null;
            if (File.Exists(hedef) && !hedef.Equals(tam, StringComparison.OrdinalIgnoreCase)) return "Bu başlıkta aynı adlı evrak var.";
            File.Move(tam, hedef); yeniYol = hedef; return null;
        }

        /// <summary>Evrak silinmez, KALDIRILANLAR klasörüne taşınır; yeni yolunu döndürür.</summary>
        public static string Kaldir(string kok, string yol)
        {
            var tam = Icinde(kok, yol); var klasor = Path.Combine(kok, PvBelgeler.KaldirilanKlasor); Directory.CreateDirectory(klasor);
            var ust = Path.GetFileName(Path.GetDirectoryName(tam));
            var hedef = BosYer(klasor, "DENETİM - " + (ust == Klasor ? "" : ust + " - ") + Path.GetFileNameWithoutExtension(tam), Path.GetExtension(tam));
            File.Move(tam, hedef); return hedef;
        }
    }
}
