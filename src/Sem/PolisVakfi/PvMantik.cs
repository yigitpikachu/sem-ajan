// Polis Vakfı evrak takibi: klasörleri tarar, her öğrenci ve ay için hangi belgenin eksik olduğunu bulur.
// Bu dosya yalnız .NET temel sınıflarını kullanır (arayüz yok), böylece birim testleriyle denenebilir.
// Gerçek klasör yapısı: <kök>\<ÖĞRENCİ>\<YIL>\<YIL-AA>\ dosyalar. Eski aylarda dosya adları serbest
// ("ADI 05 BEP MEB.pdf", "ADI Mayıs Bep Sem.pdf", yazım hatalarıyla), 2026-06'dan sonra "1 BORDRO.pdf" ... "6 FATURA VAKIF.pdf".
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Sem.PolisVakfi
{
    public enum PvTur { Bordro = 1, BepVakif = 2, BepMeb = 3, Ram = 4, FaturaMeb = 5, FaturaVakif = 6 }

    public enum PvAyDurum
    {
        /// <summary>O aya ait hiçbir BEP ya da fatura yok: ay atlanır (öğrenci o ay gelmemiş).</summary>
        Gerekmiyor,
        /// <summary>Gerekli belgelerin hepsi var.</summary>
        Tam,
        /// <summary>Ay başlamış ama bazı belgeler eksik.</summary>
        Eksik
    }

    public enum PvGrup
    {
        /// <summary>Sicil numarası olan ve güncel evrağı olan (ya da yeni eklenen) Polis Vakfı öğrencisi.</summary>
        Aktif,
        /// <summary>Pasife alınmış ya da sicili olduğu halde son 6 ayda hiç evrağı olmayan.</summary>
        Ayrilan,
        /// <summary>Sicil numarası olmayan: evde destek öğrencisi, Polis Vakfı evrağı takip edilmez.</summary>
        EvdeDestek
    }

    public class PvDosya
    {
        public string Yol = "";
        public PvTur Tur;
        public long Boyut;
        public bool Pdf;
        /// <summary>Siteye en çok 2 MB yüklenebilir.</summary>
        public bool Buyuk => Boyut > PvMantik.EnCokBayt;
    }

    public class PvAy
    {
        public string Kod = "";   // yyyy-MM
        public string Klasor = "";
        public Dictionary<PvTur, List<PvDosya>> Dosyalar = new Dictionary<PvTur, List<PvDosya>>();
        /// <summary>Hangi tür belirlenemeyen dosyalar (adı okunamadı): kullanıcıya gösterilir, tahmin edilmez.</summary>
        public List<string> Taninmayan = new List<string>();

        /// <summary>Raporlar arşivinde bu aya uyan RAM raporları (kopyalanmaz, yalnız eşleştirilir).</summary>
        public List<PvRapor> ArsivRam = new List<PvRapor>();
        public bool Var(PvTur t) => (Dosyalar.ContainsKey(t) && Dosyalar[t].Count > 0) || (t == PvTur.Ram && ArsivRam.Count > 0);
        public IEnumerable<PvDosya> Hepsi => Dosyalar.Values.SelectMany(x => x);

        /// <summary>O ayda hangi belgeler gerekli (RAM yalnız 2026-06 ve sonrası için ayrı belge sayılır).</summary>
        public PvTur[] Gerekli => PvMantik.GerekliTurler(Kod);

        public PvAyDurum Durum
        {
            get
            {
                // BEP ya da fatura yoksa öğrenci o ay gelmemiştir. Bordro ya da RAM tek başına ayı başlatmaz.
                bool basladi = Var(PvTur.BepVakif) || Var(PvTur.BepMeb) || Var(PvTur.FaturaMeb) || Var(PvTur.FaturaVakif);
                if (!basladi) return PvAyDurum.Gerekmiyor;
                return Eksikler.Count == 0 ? PvAyDurum.Tam : PvAyDurum.Eksik;
            }
        }

        public List<PvTur> Eksikler => Gerekli.Where(t => !Var(t)).ToList();
        /// <summary>Aynı belgeden birden fazla dosya olan türler: hangisinin yükleneceği belli olmadığı için uyarılır.
        /// Yanındaki .xls ya da fotoğraf asıl sayılır, PDF'iyle çift sayılmaz.</summary>
        public List<PvTur> Cift => Dosyalar.Where(k => k.Value.Count(d => d.Pdf) > 1 || (k.Value.Count > 1 && !k.Value.Any(d => d.Pdf))).Select(k => k.Key).OrderBy(t => (int)t).ToList();
        /// <summary>Var ama siteye olduğu gibi yüklenemeyecek dosyalar (PDF değil ya da 2 MB üstü).</summary>
        public IEnumerable<PvDosya> Sorunlu => Hepsi.Where(d => d.Pdf ? d.Buyuk : !Dosyalar[d.Tur].Any(x => x.Pdf));
    }

    public class PvOgrenci
    {
        public string Ad = "";
        public string Klasor = "";
        public SortedDictionary<string, PvAy> Aylar = new SortedDictionary<string, PvAy>(StringComparer.Ordinal);
        public PvAy Ay(string kod) { PvAy a; return Aylar.TryGetValue(kod, out a) ? a : null; }

        public PvAyDurum DurumuNe(string kod) { var a = Ay(kod); return a == null ? PvAyDurum.Gerekmiyor : a.Durum; }
    }

    public class PvSonuc
    {
        public string Kok = "";
        public List<PvOgrenci> Ogrenciler = new List<PvOgrenci>();
        /// <summary>Tarama sırasında okunamayan klasörler (izin yok vb.); ekranda uyarı olarak gösterilir.</summary>
        public List<string> Uyarilar = new List<string>();
    }

    public static class PvMantik
    {
        public const long EnCokBayt = 2L * 1024 * 1024;
        /// <summary>Bu aydan (dahil) sonrası altı belgeyle takip edilir; öncesinde RAM ayrı belge sayılmaz.</summary>
        public const string RamBaslangic = "2026-06";

        public static PvTur[] GerekliTurler(string ayKodu)
        {
            if (string.CompareOrdinal(ayKodu, RamBaslangic) >= 0)
                return new[] { PvTur.Bordro, PvTur.BepVakif, PvTur.BepMeb, PvTur.Ram, PvTur.FaturaMeb, PvTur.FaturaVakif };
            return new[] { PvTur.Bordro, PvTur.BepVakif, PvTur.BepMeb, PvTur.FaturaMeb, PvTur.FaturaVakif };
        }

        public static string TurAdi(PvTur t)
        {
            switch (t)
            {
                case PvTur.Bordro: return "BORDRO";
                case PvTur.BepVakif: return "BEP VAKIF";
                case PvTur.BepMeb: return "BEP MEB";
                case PvTur.Ram: return "RAM";
                case PvTur.FaturaMeb: return "FATURA MEB";
                default: return "FATURA VAKIF";
            }
        }

        public static string KisaTurAdi(PvTur t)
        {
            switch (t)
            {
                case PvTur.Bordro: return "Bordro";
                case PvTur.BepVakif: return "BEP V";
                case PvTur.BepMeb: return "BEP M";
                case PvTur.Ram: return "RAM";
                case PvTur.FaturaMeb: return "Fat. M";
                default: return "Fat. V";
            }
        }

        // ------------------------------------------------------------------ dosya adı sınıflandırma

        /// <summary>Türkçe harfleri sade büyük harfe çevirir (kültür ayarından bağımsız, her bilgisayarda aynı sonuç).</summary>
        public static string Sadelestir(string s)
        {
            var sb = new StringBuilder((s ?? "").Length);
            foreach (var c in s ?? "")
            {
                switch (c)
                {
                    case 'İ': case 'ı': case 'I': case 'i': sb.Append('I'); break;
                    case 'Ş': case 'ş': sb.Append('S'); break;
                    case 'Ğ': case 'ğ': sb.Append('G'); break;
                    case 'Ü': case 'ü': sb.Append('U'); break;
                    case 'Ö': case 'ö': sb.Append('O'); break;
                    case 'Ç': case 'ç': sb.Append('C'); break;
                    default: sb.Append(char.ToUpperInvariant(c)); break;
                }
            }
            return sb.ToString();
        }

        static string[] Parcala(string dosyaAdi)
        {
            var ad = Path.GetFileNameWithoutExtension(dosyaAdi ?? "");
            return Regex.Split(Sadelestir(ad), "[^A-Z0-9]+").Where(x => x != "").ToArray();
        }

        static readonly string[] bordroKelime = { "BORDRO", "BODRO", "BORDO", "BRODRO" };
        static readonly string[] mebKelime = { "MEB", "MEM", "MEP", "MBE" };
        static readonly string[] vakifKelime = { "VAKIF", "VAKFI", "SEM" };

        /// <summary>
        /// Dosya adından belge türünü bulur; emin olamazsa null (tahmin edilmez).
        /// "SEM" eski adlarda Vakıf'ı (Sem merkezi) anlatır: "Mayıs Bep Sem" = Vakıf BEP.
        /// </summary>
        public static PvTur? Siniflandir(string dosyaAdi)
        {
            var t = Parcala(dosyaAdi);
            if (t.Length == 0) return null;
            if (t.Contains("DUZENLEME")) return null; // "VAKIF BEP DÜZENLEME.xlsx" gibi çalışma tabloları belge değildir
            bool meb = t.Any(x => mebKelime.Contains(x)), vakif = t.Any(x => vakifKelime.Contains(x));
            bool bordro = t.Any(x => bordroKelime.Contains(x)), ram = t.Contains("RAM");
            bool fatura = t.Contains("FATURA"), bep = t.Contains("BEP");
            int say = (bordro ? 1 : 0) + (ram ? 1 : 0) + (fatura ? 1 : 0) + (bep ? 1 : 0);
            if (say != 1) return null; // hiçbiri ya da karışık: belirsiz
            if (bordro) return PvTur.Bordro;
            if (ram) return PvTur.Ram;
            if (meb == vakif) return null; // iki taraf da var ya da hiçbiri: belirsiz
            if (fatura) return meb ? PvTur.FaturaMeb : PvTur.FaturaVakif;
            return meb ? PvTur.BepMeb : PvTur.BepVakif;
        }

        // ------------------------------------------------------------------ klasör tarama

        static readonly Regex yilDeseni = new Regex(@"^\d{4}$", RegexOptions.Compiled);
        static readonly Regex ayDeseni = new Regex(@"^(\d{4})-(0[1-9]|1[0-2])$", RegexOptions.Compiled);

        /// <summary>
        /// Kök klasörün altında, içinde yıl klasörü (2026 gibi) bulunan her klasör bir öğrencidir
        /// (CLAUDE, EVRAKLAR gibi klasörler yıl içermediği için atlanır). Hiçbir dosya değiştirilmez.
        /// </summary>
        public static PvSonuc Tara(string kok)
        {
            var s = new PvSonuc { Kok = kok ?? "" };
            if (string.IsNullOrEmpty(kok) || !Directory.Exists(kok)) { s.Uyarilar.Add("Klasör bulunamadı: " + kok); return s; }
            IEnumerable<string> ogrKlasorleri;
            try { ogrKlasorleri = Directory.GetDirectories(kok).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToList(); }
            catch (Exception e) { s.Uyarilar.Add("Klasör okunamadı: " + e.Message); return s; }
            foreach (var ok in ogrKlasorleri)
            {
                if (Path.GetFileName(ok).Equals(PvDenetim.Klasor, StringComparison.OrdinalIgnoreCase)) continue; // içinde "2026" adlı başlık olabilir
                try
                {
                    var yillar = Directory.GetDirectories(ok).Where(y => yilDeseni.IsMatch(Path.GetFileName(y))).ToList();
                    if (yillar.Count == 0) continue;
                    var o = new PvOgrenci { Ad = AdBicimi(Path.GetFileName(ok)), Klasor = ok };
                    foreach (var y in yillar)
                        foreach (var ak in Directory.GetDirectories(y))
                        {
                            var m = ayDeseni.Match(Path.GetFileName(ak));
                            if (!m.Success) continue;
                            // Ay klasörünün yıl klasörüyle uyumu: "2026" içindeki "2025-12" gibi yanlış yerleşimler de görünsün diye kod klasör adından alınır
                            o.Aylar[m.Value] = AyOku(ak, m.Value);
                        }
                    s.Ogrenciler.Add(o);
                }
                catch (Exception e) { s.Uyarilar.Add(Path.GetFileName(ok) + ": " + e.Message); }
            }
            return s;
        }

        static PvAy AyOku(string klasor, string kod)
        {
            var a = new PvAy { Kod = kod, Klasor = klasor };
            foreach (var f in Directory.GetFiles(klasor))
            {
                var ad = Path.GetFileName(f);
                if (ad.StartsWith("~$") || ad.Equals("Thumbs.db", StringComparison.OrdinalIgnoreCase) || ad.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                var tur = Siniflandir(ad);
                if (tur == null) { a.Taninmayan.Add(ad); continue; }
                long boyut = 0; try { boyut = new FileInfo(f).Length; } catch { }
                var d = new PvDosya { Yol = f, Tur = tur.Value, Boyut = boyut, Pdf = Path.GetExtension(f).Equals(".pdf", StringComparison.OrdinalIgnoreCase) };
                List<PvDosya> l;
                if (!a.Dosyalar.TryGetValue(d.Tur, out l)) a.Dosyalar[d.Tur] = l = new List<PvDosya>();
                l.Add(d);
            }
            return a;
        }

        /// <summary>İki ay kodu (yyyy-MM) arasındaki (uçlar dahil) ayları sırayla verir.</summary>
        public static List<string> AyAraligi(string bas, string son)
        {
            var l = new List<string>();
            int y, m, y2, m2;
            if (!Coz(bas, out y, out m) || !Coz(son, out y2, out m2)) return l;
            while (y < y2 || (y == y2 && m <= m2)) { l.Add(y.ToString("0000") + "-" + m.ToString("00")); m++; if (m > 12) { m = 1; y++; } if (l.Count > 240) break; }
            return l;
        }

        static bool Coz(string k, out int y, out int m)
        {
            y = m = 0; var r = ayDeseni.Match(k ?? "");
            if (!r.Success) return false;
            y = int.Parse(r.Groups[1].Value); m = int.Parse(k.Substring(5, 2)); return true;
        }

        public static string AyAdi(string kod)
        {
            int y, m; if (!Coz(kod, out y, out m)) return kod;
            var ay = new[] { "Ocak", "Şubat", "Mart", "Nisan", "Mayıs", "Haziran", "Temmuz", "Ağustos", "Eylül", "Ekim", "Kasım", "Aralık" };
            return ay[m - 1] + " " + y;
        }

        public static string KisaAyAdi(string kod)
        {
            int y, m; if (!Coz(kod, out y, out m)) return kod;
            var ay = new[] { "Oca", "Şub", "Mar", "Nis", "May", "Haz", "Tem", "Ağu", "Eyl", "Eki", "Kas", "Ara" };
            return ay[m - 1] + " " + (y % 100).ToString("00");
        }

        // ------------------------------------------------------------------ ad biçimi

        /// <summary>Her yerde aynı yazım: her sözcüğün yalnız baş harfi büyük ("Deniz Örnek Yıldız"), Türkçe İ/I kuralıyla.</summary>
        public static string AdBicimi(string ad)
        {
            var tr = new System.Globalization.CultureInfo("tr-TR");
            var p = (ad ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < p.Length; i++) p[i] = p[i].Substring(0, 1).ToUpper(tr) + p[i].Substring(1).ToLower(tr);
            return string.Join(" ", p);
        }

        // ------------------------------------------------------------------ öğrenci grubu

        /// <summary>Ad karşılaştırma anahtarı: Türkçe harf ve fazla boşluk farkı yok sayılır.</summary>
        public static string AdAnahtari(string ad) => string.Join(" ", Sadelestir(ad ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));

        /// <summary>Öğrencinin hangi listede görüneceği. Hiçbir dosya taşınmaz; güncel evrak gelince kendiliğinden aktife döner.</summary>
        public static PvGrup Grup(PvKisi k, PvOgrenci klasor, DateTime bugun)
        {
            if (k.Pasif) return PvGrup.Ayrilan;
            var sinir = bugun.AddMonths(-6);
            var sinirAy = sinir.Year.ToString("0000") + "-" + sinir.Month.ToString("00");
            var guncel = klasor == null ? new List<PvAy>() : klasor.Aylar.Values.Where(a => string.CompareOrdinal(a.Kod, sinirAy) >= 0).ToList();
            if (string.IsNullOrEmpty(k.Sicil))
                // Sicili yazılmamış ama Vakıf evrağı olan öğrenci kaybolmasın
                return guncel.Any(a => a.Var(PvTur.BepVakif) || a.Var(PvTur.FaturaVakif)) ? PvGrup.Aktif : PvGrup.EvdeDestek;
            if (guncel.Any(a => a.Dosyalar.Count > 0 || a.Taninmayan.Count > 0)) return PvGrup.Aktif;
            var eklenmeSiniri = sinir.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            return string.CompareOrdinal(k.Eklenme ?? "", eklenmeSiniri) >= 0 ? PvGrup.Aktif : PvGrup.Ayrilan;
        }

        // ------------------------------------------------------------------ bordro listesi

        public class BordroSatiri { public string Ogrenci = ""; public List<string> Aylar = new List<string>(); }

        /// <summary>
        /// Hangi öğrencinin hangi ay için bordrosu eksik: yalnız o ay BEP ya da faturası olan (ay başlamış) öğrenciler.
        /// Bordroyu veliler atar; geri kalan belgeler kurumda hazırlanır.
        /// </summary>
        public static List<BordroSatiri> EksikBordrolar(PvSonuc s, IEnumerable<string> aylar)
        {
            var sonuc = new List<BordroSatiri>(); var liste = aylar.ToList();
            foreach (var o in s.Ogrenciler)
            {
                var eksik = new BordroSatiri { Ogrenci = o.Ad };
                foreach (var kod in liste)
                {
                    var a = o.Ay(kod);
                    if (a != null && a.Durum != PvAyDurum.Gerekmiyor && !a.Var(PvTur.Bordro)) eksik.Aylar.Add(kod);
                }
                if (eksik.Aylar.Count > 0) sonuc.Add(eksik);
            }
            return sonuc;
        }
    }
}
