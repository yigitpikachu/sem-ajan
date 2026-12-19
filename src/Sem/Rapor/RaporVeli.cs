using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Sem.Ortak;

namespace Sem.Rapor
{
    /// <summary>Öğrencinin veli bilgisi (rapordan okunur ya da elle yazılır). Yalnız rapor arşivi bilgisayarında, Veri\veli.json'da durur.</summary>
    public class VeliKaydi
    {
        public string Ad = "", Tel = "", Adres = "";
        public bool Elle;            // elle yazıldı / düzeltildi: rapordan okunan bilgi üzerine yazmaz
        public string Tarih = "";    // bilginin okunduğu raporun tarihi (daha yeni rapor eskisinin yerine geçer)
        public string Zaman = "";
        public bool Bos => Ad == "" && Tel == "" && Adres == "";
    }

    public class VeliDosyasi
    {
        public Dictionary<string, VeliKaydi> Veliler = new Dictionary<string, VeliKaydi>();
        /// <summary>Veli bilgisi aranmış raporlar (bulunmasa da); aynı rapor yeniden okunmaz.</summary>
        public List<string> Taranan = new List<string>();
        public int Surum;            // okuyucu sürümü: yükselince bütün raporlar yeniden okunur (elle yazılanlar korunur)
    }

    public static partial class RaporArsivi
    {
        static string VeliDosya => Path.Combine(Veri, "veli.json");
        static VeliDosyasi veli;
        static readonly object veliKilit = new object();

        static VeliDosyasi VeliAl()
        {
            lock (veliKilit)
            {
                if (veli == null)
                {
                    veli = Oku<VeliDosyasi>(VeliDosya) ?? new VeliDosyasi();
                    if (veli.Veliler == null) veli.Veliler = new Dictionary<string, VeliKaydi>();
                    if (veli.Taranan == null) veli.Taranan = new List<string>();
                    if (veli.Surum < 4) { veli.Taranan.Clear(); veli.Surum = 4; } // 1.9.19: ayrıştırıcı gerçek RAM / ÇÖZGER örnekleriyle düzeltildi
                    foreach (var v in veli.Veliler.Values) { v.Ad = v.Ad ?? ""; v.Tel = v.Tel ?? ""; v.Adres = v.Adres ?? ""; v.Tarih = v.Tarih ?? ""; v.Zaman = v.Zaman ?? ""; }
                }
                return veli;
            }
        }

        static void VeliKaydet() { lock (veliKilit) Yaz(VeliDosya, veli); }

        /// <summary>Öğrenci anahtarı: geçerli TC, yoksa "AD:" + sadeleştirilmiş ad.</summary>
        internal static string VeliAnahtar(string tc, string ad) => !string.IsNullOrEmpty(tc) && !tc.StartsWith("AD:") ? tc : "AD:" + RaporOkuyucu.AdAnahtar(ad);

        // kilit ve veliKilit altında. Yalnız adla kayıt varsa dizini bir kez tara.
        static ILookup<string, string> VeliAdEslesmeleri() =>
            dizin.Where(k => k.Durum == "guncel" || k.Durum == "eski")
                 .ToLookup(k => VeliAnahtar("", k.Ad), k => k.Tc);

        // TC sonradan öğrenilince yeni bir PDF'den okunan bilgi, adla kaydedilmiş
        // elle düzeltmeyi gölgelemesin. Adı hâlâ başka bir öğrenci kullanıyorsa taşıma.
        static string VeliKayitAnahtari(VeliDosyasi v, string anahtar, string ad, Lazy<ILookup<string, string>> eslesmeler)
        {
            if (anahtar.Length != 11 || anahtar.StartsWith("AD:") || string.IsNullOrWhiteSpace(ad)) return anahtar;
            if (v.Veliler.TryGetValue(anahtar, out var mevcut) && mevcut.Elle) return anahtar;
            var adAnahtari = VeliAnahtar("", ad);
            if (!v.Veliler.TryGetValue(adAnahtari, out var eski) || (mevcut != null && !eski.Elle)) return anahtar;
            var tcler = eslesmeler.Value[adAnahtari];
            return tcler.Any() && tcler.All(tc => tc == anahtar) ? adAnahtari : anahtar;
        }

        /// <summary>Raporda bulunan veli bilgisini kaydeder: elle yazılana dokunmaz; boş alan dolar; daha yeni rapor eskisinin yerine geçer.</summary>
        static void VeliIsle(RaporKayit k, RaporBilgi b)
        {
            if (k == null || b == null) return;
            var v = VeliAl();
            lock (veliKilit)
            {
                if (!v.Taranan.Contains(k.Id)) v.Taranan.Add(k.Id);
                if (b.Veli == "" && b.VeliTel == "" && b.VeliAdres == "") return;
                var a = VeliAnahtar(k.Tc, k.Ad);
                if (!v.Veliler.TryGetValue(a, out var x)) { x = new VeliKaydi(); v.Veliler[a] = x; }
                if (x.Elle) return;
                bool yeni = string.CompareOrdinal(k.Tarih, x.Tarih) >= 0;
                if (b.Veli != "" && (x.Ad == "" || yeni)) x.Ad = b.Veli;
                if (b.VeliTel != "" && (x.Tel == "" || yeni)) x.Tel = b.VeliTel;
                if (b.VeliAdres != "" && (x.Adres == "" || yeni)) x.Adres = b.VeliAdres;
                if (yeni) x.Tarih = k.Tarih;
                x.Zaman = Simdi();
            }
        }

        /// <summary>
        /// Arşivdeki raporların PDF'inden veli bilgisi okunur (yeni raporlar ve ilk kez: bütün arşiv). Her turda en çok 40 rapor, en yeniler önce;
        /// zayıf bilgisayar yorulmasın. Panelde "Veli bilgileri okunuyor 12 / 400" görünür; bitince Etkinlik'e yazılır.
        /// </summary>
        static void VelileriOku()
        {
            var v = VeliAl();
            List<RaporKayit> l;
            lock (kilit) lock (veliKilit)
                l = dizin.Where(k => (k.Durum == "guncel" || k.Durum == "eski") && k.Dosya != "" && !v.Taranan.Contains(k.Id))
                         .OrderByDescending(k => k.Durum == "guncel").ThenByDescending(k => k.Tarih).ToList();
            if (l.Count == 0) return;
            int ilk = l.Count, bulunan = 0, n = 0;
            bool buyuk = ilk > 40;
            if (buyuk) Olay("Veli bilgileri rapordan okunuyor (" + ilk + " rapor)", 0);
            foreach (var k in l.Take(40))
            {
                if (!calisiyor) break;
                try
                {
                    asama = "Veli bilgileri okunuyor"; toplam = Math.Min(40, ilk); ilerleme = n;
                    var yol = Path.Combine(Kok(), k.Dosya);
                    if (!File.Exists(yol)) { lock (veliKilit) v.Taranan.Add(k.Id); continue; }
                    var s = Calistir(() => RaporMetin.PdfOku(File.ReadAllBytes(yol)));
                    var b = RaporOkuyucu.Coz(s.Metin, s.Ocr);
                    if (b.Veli != "" || b.VeliTel != "" || b.VeliAdres != "") bulunan++;
                    VeliIsle(k, b);
                }
                catch (Exception e) { Gunluk("Veli okuma (" + k.Dosya + "): " + e.Message); lock (veliKilit) v.Taranan.Add(k.Id); }
                n++;
                Thread.Sleep(300);
            }
            asama = ""; ilerleme = toplam = 0;
            VeliKaydet();
            if (buyuk && ilk <= 40) Olay("Veli bilgileri okundu: " + bulunan + " raporda bulundu, kalanı boş (raporda yazmıyor ya da okunamadı)", 1);
            else if (buyuk) Olay("Veli bilgileri okunuyor: " + n + " / " + ilk + " rapor tamam; kalanı sonraki turlarda", 0);
        }

        // ------------------------------------------------------------------ Komutlar (yalnız "Yönet" izni / panel)
        static Mesaj VeliVer(string tc, string ad)
        {
            var v = VeliAl(); var r = Mesaj.Basari();
            lock (kilit) lock (veliKilit)
            {
                var a = VeliAnahtar(tc, ad);
                var kaynak = VeliKayitAnahtari(v, a, ad, new Lazy<ILookup<string, string>>(VeliAdEslesmeleri));
                v.Veliler.TryGetValue(kaynak, out var x);
                // TC sonradan öğrenildiyse ad anahtarlı kayıt TC'ye taşınır
                if (kaynak != a) { v.Veliler.Remove(kaynak); v.Veliler[a] = x; VeliKaydet(); }
                r["ad"] = x?.Ad ?? ""; r["tel"] = x?.Tel ?? ""; r["adres"] = x?.Adres ?? ""; r["elle"] = x != null && x.Elle ? "1" : "0";
            }
            return r;
        }

        /// <summary>
        /// Kontrol edilecekler: güncel RAM raporu olan öğrencilerden adresi ya da telefonu eksik / şüpheli olanlar (ÇÖZGER'de adres yoktur, listelenmez).
        /// Satır: "rapor kimliği|neden" (öğrencinin en yeni güncel RAM raporu).
        /// </summary>
        static Mesaj VeliEksik()
        {
            var v = VeliAl(); var r = Mesaj.Basari();
            var satir = new List<string>();
            var eslesmeler = new Lazy<ILookup<string, string>>(VeliAdEslesmeleri);
            lock (kilit) lock (veliKilit)
                foreach (var g in dizin.Where(k => k.Durum == "guncel" && k.Tur == "RAM").GroupBy(k => VeliAnahtar(k.Tc, k.Ad)))
                {
                    var rapor = g.OrderByDescending(k => k.Tarih).First();
                    v.Veliler.TryGetValue(VeliKayitAnahtari(v, g.Key, rapor.Ad, eslesmeler), out var x);
                    var neden = VeliNedeni(x);
                    if (neden != "") satir.Add(rapor.Id + "|" + neden);
                }
            r.Veri = System.Text.Encoding.UTF8.GetBytes(string.Join("\n", satir));
            return r;
        }

        /// <summary>Boşsa ya da şüpheliyse nedeni (adres yok, adres şüpheli, telefon yok, telefon şüpheli); tamamsa "".</summary>
        static string VeliNedeni(VeliKaydi x)
        {
            // Elle yazılan bilgi şüpheli sayılmaz; yalnız boş kalan alan listede tutar.
            bool elle = x?.Elle == true;
            var nedenler = new List<string>();
            var adres = x?.Adres ?? ""; var tel = x?.Tel ?? "";
            if (string.IsNullOrWhiteSpace(adres)) nedenler.Add("adres yok");
            else if (!elle)
            {
                int harf = adres.Count(char.IsLetter), rakam = adres.Count(char.IsDigit);
                bool kurum = System.Text.RegularExpressions.Regex.IsMatch(RaporOkuyucu.Katla(adres.ToUpper(new System.Globalization.CultureInfo("tr-TR"))), "HASTANE|MUDURLUGU|BAKANLIGI|REHBERLIK|ARASTIRMA|UNIVERSITE|OKULU");
                bool bozuk = adres.IndexOfAny(new[] { '?', '\uFFFD', '|', '_', '~' }) >= 0 || (adres.Length > 0 && harf + rakam < adres.Length * 0.6);
                if (adres.Length < 15 || rakam == 0 || kurum || bozuk) nedenler.Add("adres şüpheli");
            }
            if (tel == "") nedenler.Add("telefon yok");
            else if (!elle && new string(tel.Where(char.IsDigit).ToArray()) is string d && !(d.Length == 11 && d.StartsWith("05"))) nedenler.Add("telefon şüpheli");
            return string.Join(", ", nedenler);
        }

        static Mesaj VeliYaz(string tc, string ad, string vAd, string tel, string adres)
        {
            var v = VeliAl();
            lock (veliKilit)
            {
                var a = VeliAnahtar(tc, ad);
                var yeni = new VeliKaydi { Ad = RaporOkuyucu.AdDuzelt((vAd ?? "").Trim()), Tel = (tel ?? "").Trim(), Adres = System.Text.RegularExpressions.Regex.Replace((adres ?? "").Trim(), @"\s+", " "), Elle = true, Zaman = Simdi() };
                if (yeni.Ad.Length > 80 || yeni.Tel.Length > 40 || yeni.Adres.Length > 300) return Mesaj.Hata("Bilgi çok uzun.");
                if (v.Veliler.TryGetValue(a, out var eski)) yeni.Tarih = eski.Tarih;
                v.Veliler[a] = yeni; // boşsa da kalır: "Elle" işareti rapordan yeniden doldurmayı engeller
                try { VeliKaydet(); }
                catch
                {
                    if (eski == null) v.Veliler.Remove(a); else v.Veliler[a] = eski;
                    throw;
                }
            }
            return Mesaj.Basari();
        }
    }
}
