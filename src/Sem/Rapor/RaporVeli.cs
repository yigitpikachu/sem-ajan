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
                    if (veli.Surum < 3) { veli.Taranan.Clear(); veli.Surum = 3; } // 1.9.19: ayrıştırıcı gerçek RAM / ÇÖZGER örnekleriyle düzeltildi
                    foreach (var v in veli.Veliler.Values) { v.Ad = v.Ad ?? ""; v.Tel = v.Tel ?? ""; v.Adres = v.Adres ?? ""; v.Tarih = v.Tarih ?? ""; v.Zaman = v.Zaman ?? ""; }
                }
                return veli;
            }
        }

        static void VeliKaydet() { lock (veliKilit) Yaz(VeliDosya, veli); }

        /// <summary>Öğrenci anahtarı: geçerli TC, yoksa "AD:" + sadeleştirilmiş ad.</summary>
        static string VeliAnahtar(string tc, string ad) => tc != "" && !tc.StartsWith("AD:") ? tc : "AD:" + RaporOkuyucu.AdAnahtar(ad);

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
            lock (veliKilit)
            {
                var a = VeliAnahtar(tc, ad); VeliKaydi x;
                // TC sonradan öğrenildiyse ad anahtarlı kayıt TC'ye taşınır
                if (!v.Veliler.TryGetValue(a, out x) && a.Length == 11 && ad != "" && v.Veliler.TryGetValue("AD:" + RaporOkuyucu.AdAnahtar(ad), out x))
                { v.Veliler.Remove("AD:" + RaporOkuyucu.AdAnahtar(ad)); v.Veliler[a] = x; VeliKaydet(); }
                r["ad"] = x?.Ad ?? ""; r["tel"] = x?.Tel ?? ""; r["adres"] = x?.Adres ?? ""; r["elle"] = x != null && x.Elle ? "1" : "0";
            }
            return r;
        }

        /// <summary>Güncel raporu olup adresi bilinmeyen öğrenciler: her öğrencinin en yeni güncel raporunun kimliği (elle girilsin).</summary>
        static Mesaj VeliEksik()
        {
            var v = VeliAl(); var r = Mesaj.Basari();
            List<RaporKayit> l; lock (kilit) l = dizin.Where(k => k.Durum == "guncel").ToList();
            var ids = new List<string>();
            lock (veliKilit)
                foreach (var g in l.GroupBy(k => VeliAnahtar(k.Tc, k.Ad)))
                    if (!(v.Veliler.TryGetValue(g.Key, out var x) && x.Adres != "")) ids.Add(g.OrderByDescending(k => k.Tarih).First().Id);
            r.Veri = System.Text.Encoding.UTF8.GetBytes(string.Join("\n", ids));
            return r;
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
            }
            VeliKaydet();
            return Mesaj.Basari();
        }
    }
}
