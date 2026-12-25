// Rapor bilgisayarı kapalıyken: yedek bilgisayarındaki kopyadan salt okunur görüntüleme, açma ve yazdırma.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Sem.Mantik;
using Sem.Ajan;
using Sem.Ortak;

namespace Sem.Rapor
{
    public static partial class RaporArsivi
    {
        /// <summary>Bu bilgisayarın yedeği artık geçerli değil (rapor bilgisayarı başka bir yedek seçti): okumaya cevap vermez.</summary>
        static string YedekGecersizDosya => Path.Combine(AjanAyar.Klasor, "rapor-yedek-gecersiz");
        /// <summary>İzinli bilgisayarın bildiği güncel yedek bilgisayarı (rapor bilgisayarı açıkken öğrenilir).</summary>
        static string YedekAdiDosya => Path.Combine(AjanAyar.Klasor, "rapor-yedek-adi.txt");

        public static void YedekAdiKaydet(string ad)
        {
            try { if (!File.Exists(YedekAdiDosya) || File.ReadAllText(YedekAdiDosya) != ad) { Directory.CreateDirectory(AjanAyar.Klasor); File.WriteAllText(YedekAdiDosya, ad ?? ""); } }
            catch (Exception e) { Gunluk("Yedek adı yazılamadı: " + e.Message); }
        }
        static string YedekAdiOku() { try { return File.Exists(YedekAdiDosya) ? File.ReadAllText(YedekAdiDosya).Trim() : ""; } catch { return ""; } }

        /// <summary>Yedek bilgisayarı: yedekten okuma kayıtlarını rapor bilgisayarına verir (bir kopyası .alindi olarak kalır).</summary>
        static Mesaj YedekErisimVer()
        {
            var r = Mesaj.Basari();
            lock (erisimKilit)
                if (File.Exists(YedekErisimDosya))
                {
                    r.Veri = File.ReadAllBytes(YedekErisimDosya);
                    File.AppendAllText(YedekErisimDosya + ".alindi", Encoding.UTF8.GetString(r.Veri), new UTF8Encoding(false));
                    File.Delete(YedekErisimDosya);
                }
            return r;
        }

        /// <summary>Rapor bilgisayarı: yedekten yapılan açma ve yazdırmalar erişim kaydına eklenir.</summary>
        static void YedekErisimAl(string ip, byte[] anahtar)
        {
            try
            {
                var c = Ag.Gonder(ip, anahtar, new Mesaj("RAPOR_YEDEK_ERISIM"), 15000);
                if (c.Tamam && c.Veri != null && c.Veri.Length > 0)
                    lock (erisimKilit) File.AppendAllText(ErisimDosya(DateTime.Now), Encoding.UTF8.GetString(c.Veri), new UTF8Encoding(false));
            }
            catch (Exception e) { Gunluk("Yedek erişim kaydı alınamadı: " + e.Message); }
        }

        static string YedekErisimDosya => Path.Combine(AjanAyar.Klasor, "rapor-yedek-erisim.txt"); // yedek kopyanın dışında durur
        static string yedekOkunanIp = "", yedekOkunanAd = "";

        /// <summary>Yedek bilgisayarı: kopyadan cevap verir. İzinler rapor bilgisayarından kopyalanan ayardakilerdir.</summary>
        static Mesaj YedektenOku(Mesaj m, string pc, bool yonetici)
        {
            var dizinYolu = Path.Combine(YedekKopya, "dizin.json");
            if (ayar.Acik || !File.Exists(dizinYolu) || File.Exists(YedekGecersizDosya)) return Mesaj.Hata("Bu bilgisayarda rapor yedeği yok.");
            var kopya = Oku<RaporAyar>(Path.Combine(YedekKopya, "ayar.json")) ?? new RaporAyar();
            bool panel = m["pencere"] != "1" && pc != "" && (yonetici || pc.Equals(kopya.PanelAd ?? "", StringComparison.OrdinalIgnoreCase));
            var izin = panel ? "tam" : RaporIzin.Bul(kopya.Izinler, pc);
            if (izin == "") return Mesaj.Hata("Bu bilgisayarın raporlara erişim izni yok. İzni yönetim panelinden verilebilir.");
            if (!RaporIzin.YedektenOkunur(m.Komut)) return Mesaj.Hata("Rapor bilgisayarı kapalı: şu an yalnız rapor açılıp yazdırılabilir.");

            var l = (Oku<List<RaporKayit>>(dizinYolu) ?? new List<RaporKayit>()).Where(k => k.Durum == "guncel" || k.Durum == "eski").ToList();
            foreach (var k in l) Doldur(k);
            Mesaj r;
            if (m.Komut == "RAPOR_DURUM") r = YedekDurumu(kopya, l);
            else if (m.Komut == "RAPOR_FOTO")
            {
                r = Mesaj.Basari();
                foreach (var id in (m["ids"] ?? "").Split(',').Select(x => x.Trim()).Take(8))
                {
                    var k = l.FirstOrDefault(x => x.Id == id);
                    var jpg = k == null || k.Id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ? "" : Path.Combine(YedekKopya, "foto", k.Id + ".jpg");
                    if (jpg != "" && File.Exists(jpg)) { r.Veri = File.ReadAllBytes(jpg); r["id"] = k.Id; break; }
                }
            }
            else
            {
                var k = l.FirstOrDefault(x => x.Id == m["id"]);
                var yol = k == null || k.Hash == "" || k.Hash.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ? "" : Path.Combine(YedekKopya, "yedek", k.Hash + ".pdf");
                if (yol == "" || !File.Exists(yol)) return Mesaj.Hata("Bu rapor yedekte yok; rapor bilgisayarı açılınca görülebilir.");
                r = Mesaj.Basari();
                var ad = k.Dosya != "" ? Path.GetFileName(k.Dosya) : k.Id + ".pdf";
                r["ad"] = ad; r.Veri = File.ReadAllBytes(yol);
                var islem = m["amac"] == "yazdir" ? "yazdırdı" : m["amac"] == "kaydet" ? "masaüstüne kaydetti" : "açtı";
                string T(string s) => (s ?? "").Replace("|", "/").Replace("\r", " ").Replace("\n", " ");
                lock (erisimKilit)
                    try { File.AppendAllText(YedekErisimDosya, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "|" + T(pc) + "|" + T(m["kullanici"]) + "|yedekten " + islem + "|" + T(k.Ad + " (" + ad + ")") + "\r\n", new UTF8Encoding(false)); }
                    catch (Exception e) { Gunluk("Erişim kaydı yazılamadı: " + e.Message); }
            }
            r["yedekten"] = "1";
            return r;
        }

        static Mesaj YedekDurumu(RaporAyar kopya, List<RaporKayit> l)
        {
            var d = new Dictionary<string, object>
            {
                ["acik"] = true, ["bagli"] = false, ["grup"] = kopya.GrupAd ?? "", ["yetki"] = "gor", ["makine"] = Environment.MachineName,
                ["yedekten"] = YedekZamani(),
                ["kayitlar"] = l.Select(k => new Dictionary<string, object>
                {
                    ["id"] = k.Id, ["durum"] = k.Durum, ["tur"] = k.Tur, ["alt"] = k.AltTur, ["ad"] = k.Ad, ["tc"] = k.Tc, ["no"] = k.No,
                    ["tarih"] = k.Tarih, ["bitis"] = k.Bitis, ["surekli"] = k.Surekli, ["dosya"] = k.Dosya, ["eklendi"] = k.Eklendi, ["gonderen"] = k.Gonderen,
                }).ToList(),
                ["atlananlar"] = new object[0], ["ogrenciler"] = new object[0], ["olaylar"] = new object[0], ["denetimSorun"] = new object[0],
            };
            var r = Mesaj.Basari(); r.Veri = Encoding.UTF8.GetBytes(Json.Serialize(d)); return r;
        }

        /// <summary>
        /// Rapor bilgisayarına bağlanılamayınca güncel yedek bilgisayarına sorulur (yalnız o: eski yedeklerin bayat
        /// listesi ve izinleri kullanılmasın). Cevap yoksa ya da yedek bilinmiyorsa null.
        /// </summary>
        public static Mesaj YedektenSor(Mesaj m, byte[] anahtar, int zaman)
        {
            var ad = YedekAdiOku();
            if (ad == "" || anahtar == null || !RaporIzin.YedektenOkunur(m.Komut)) return null;
            m["yedekten"] = "1";
            try
            {
                Mesaj Gecerli(Mesaj c) => c != null && (c["yedekten"] == "1" || c["aciklama"].StartsWith("Bu rapor yedekte yok")) ? c : null;
                // Bu bilgisayar yedeğin kendisi olabilir (hizmet içinden çağrılır)
                if (ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)) return Gecerli(Isle(m, ""));
                Mesaj Dene(string ip) { try { return Gecerli(Ag.Gonder(ip, anahtar, m, zaman)); } catch { return null; } }
                var cevap = yedekOkunanIp != "" && yedekOkunanAd == ad ? Dene(yedekOkunanIp) : null;
                if (cevap != null) return cevap;
                var k = Kesif.Sor(1500).FirstOrDefault(x => x.Ad.Equals(ad, StringComparison.OrdinalIgnoreCase));
                if (k == null) return null;
                cevap = Dene(k.Ip);
                if (cevap != null) { yedekOkunanIp = k.Ip; yedekOkunanAd = ad; }
                return cevap;
            }
            finally { m.Alan.Remove("yedekten"); }
        }
    }
}
