// Rapor bilgisayarı kapalıyken: yedek bilgisayarındaki kopyadan salt okunur görüntüleme, açma ve yazdırma.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Sem.Ajan;
using Sem.Ortak;

namespace Sem.Rapor
{
    public static partial class RaporArsivi
    {
        /// <summary>Yedek bilgisayarına sorulabilen komutlar (yalnız okuma).</summary>
        public static readonly string[] YedektenKomutlar = { "RAPOR_DURUM", "RAPOR_DOSYA", "RAPOR_FOTO" };
        static string YedekErisimDosya => Path.Combine(AjanAyar.Klasor, "rapor-yedek-erisim.txt"); // yedek kopyanın dışında durur
        static string yedekOkunanIp = "";

        /// <summary>Yedek bilgisayarı: kopyadan cevap verir. İzinler rapor bilgisayarından kopyalanan ayardakilerdir.</summary>
        static Mesaj YedektenOku(Mesaj m, string pc, bool yonetici)
        {
            var dizinYolu = Path.Combine(YedekKopya, "dizin.json");
            if (ayar.Acik || !File.Exists(dizinYolu)) return Mesaj.Hata("Bu bilgisayarda rapor yedeği yok.");
            var kopya = Oku<RaporAyar>(Path.Combine(YedekKopya, "ayar.json")) ?? new RaporAyar();
            bool panel = m["pencere"] != "1" && pc != "" && (yonetici || pc.Equals(kopya.PanelAd ?? "", StringComparison.OrdinalIgnoreCase));
            var izin = panel ? "tam" : IzinBul(kopya.Izinler, pc);
            if (izin == "") return Mesaj.Hata("Bu bilgisayarın raporlara erişim izni yok. İzni yönetim panelinden verilebilir.");
            if (Array.IndexOf(YedektenKomutlar, m.Komut) < 0) return Mesaj.Hata("Rapor bilgisayarı kapalı: şu an yalnız rapor açılıp yazdırılabilir.");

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
        /// Rapor bilgisayarına ulaşılamayınca yedeği tutan bilgisayarı arar. Yalnız yedekten geldiğini söyleyen cevap kabul edilir
        /// (eski sürümler bu isteği kendi arşivine sorulmuş sanar). Bulunamazsa null.
        /// </summary>
        public static Mesaj YedektenSor(Mesaj m, byte[] anahtar, string kapaliAd, int zaman)
        {
            if (Array.IndexOf(YedektenKomutlar, m.Komut) < 0 || anahtar == null) return null;
            m["yedekten"] = "1";
            try
            {
                // Bu bilgisayar yedeğin kendisi olabilir (hizmet içinden çağrılır)
                if (File.Exists(Path.Combine(YedekKopya, "dizin.json"))) { var y = Isle(m, ""); if (y != null && y.Tamam && y["yedekten"] == "1") return y; }
                Mesaj Dene(string ip, int sure)
                {
                    try { var c = Ag.Gonder(ip, anahtar, m, sure); return c != null && (c["yedekten"] == "1" || c["aciklama"].StartsWith("Bu rapor yedekte yok")) ? c : null; }
                    catch { return null; }
                }
                var cevap = yedekOkunanIp != "" ? Dene(yedekOkunanIp, zaman) : null;
                if (cevap != null) return cevap;
                foreach (var k in Kesif.Sor(1500).Where(k => !k.Ad.Equals(kapaliAd, StringComparison.OrdinalIgnoreCase) && !k.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)))
                {
                    cevap = Dene(k.Ip, zaman);
                    if (cevap != null) { yedekOkunanIp = k.Ip; return cevap; }
                }
                return null;
            }
            finally { m.Alan.Remove("yedekten"); }
        }
    }
}
