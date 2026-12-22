// Polis Vakfı klasörünü seçilen yedek bilgisayarına kopyalar (Raporlar yedeği gibi): 10 dakikada bir yalnız yeni ya da değişen dosyalar,
// şifreli Sem bağlantısıyla. Yedek bilgisayarı kapalıysa sonraki tura kalır. Hiçbir dosya silinmez.
// Panel (saatin yanındaki Sem Ajan) açık oldukça çalışır; yedek bilgisayarındaki Sem'in de bu sürüme güncellenmiş olması gerekir.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Sem.Ortak;
using Sem.PolisVakfi;

namespace Sem.Yonetici
{
    static class PvYedek
    {
        static string AyarDosyasi => Path.Combine(Depo.Klasor, "polisvakfi_yedek.txt");
        static readonly object kilit = new object();
        static Timer zaman;
        static int calisiyor;
        public static volatile string Durum = "";
        public static Action<string, int> Olay;

        public static void Oku(out string ad, out string ip)
        {
            ad = ""; ip = "";
            try
            {
                if (!File.Exists(AyarDosyasi)) return;
                var p = File.ReadAllText(AyarDosyasi).Trim().Split('|');
                if (p.Length == 2) { ip = p[0]; ad = p[1]; }
            }
            catch { }
        }

        public static void Sec(string ad, string ip)
        {
            try
            {
                if (string.IsNullOrEmpty(ad)) { if (File.Exists(AyarDosyasi)) File.Delete(AyarDosyasi); Durum = ""; return; }
                File.WriteAllText(AyarDosyasi, ip + "|" + ad);
            }
            catch { }
        }

        public static void Baslat(Func<string> kok)
        {
            if (zaman != null) return;
            zaman = new Timer(_ => Calistir(kok()), null, 90 * 1000, 10 * 60 * 1000);
        }

        public static void Simdi(Func<string> kok) { ThreadPool.QueueUserWorkItem(_ => Calistir(kok())); }

        static Mesaj Gonder(string ip, byte[] anahtar, Mesaj m, int ms) => Ag.Gonder(ip, anahtar, m, ms);

        static void Calistir(string kok)
        {
            if (Interlocked.Exchange(ref calisiyor, 1) == 1) return;
            try
            {
                string ad, ip; Oku(out ad, out ip);
                if (ad == "") return;
                if (!Directory.Exists(kok)) { Durum = "Yedek: Polis Vakfı klasörü bulunamadı"; return; }
                var anahtar = Baglanti.Anahtar ?? Sem.Ajan.AjanAyar.PanelAnahtari();
                if (anahtar == null) { Durum = "Yedek: panel kilitli, şifre girilince devam eder"; return; }

                Mesaj c;
                try { c = Gonder(ip, anahtar, new Mesaj("PV_YEDEK_LISTE"), 15000); }
                catch
                {
                    // Adres değişmiş olabilir: ada göre yeniden bul
                    var k = Kesif.Sor(1500).FirstOrDefault(x => x.Ad.Equals(ad, StringComparison.OrdinalIgnoreCase));
                    if (k == null) { Durum = "Yedek: " + ad + " kapalı (açılınca yedeklenir)"; return; }
                    ip = k.Ip; Sec(ad, ip);
                    c = Gonder(ip, anahtar, new Mesaj("PV_YEDEK_LISTE"), 15000);
                }
                if (!c.Tamam) { Durum = "Yedek sorunu: " + (c["aciklama"].Contains("Bilinmeyen") ? ad + " bilgisayarındaki Sem güncellenmeli" : c["aciklama"]); return; }

                int atlanan;
                var yerel = PvYedekMantik.YerelListe(kok, out atlanan);
                var uzak = Encoding.UTF8.GetString(c.Veri ?? new byte[0]).Split('\n');
                var gidecek = PvYedekMantik.Gidecekler(yerel, uzak);
                int gonderilen = 0, hata = 0;
                foreach (var x in gidecek.Take(150))
                {
                    var p = PvYedekMantik.Parcala(x); if (p == null) continue;
                    byte[] veri;
                    try { using (var fs = new FileStream(Path.Combine(kok, p[0]), FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) { veri = new byte[fs.Length]; int o = 0, n; while (o < veri.Length && (n = fs.Read(veri, o, veri.Length - o)) > 0) o += n; } }
                    catch { hata++; continue; } // dosya açık ya da silinmiş: sonraki turda yeniden denenir
                    var y = Gonder(ip, anahtar, new Mesaj("PV_YEDEK_YAZ") { ["yol"] = p[0], ["zaman"] = p[2], Veri = veri }, 60000);
                    if (!y.Tamam) { Durum = "Yedek sorunu: " + y["aciklama"]; return; }
                    gonderilen++;
                }
                int kalan = gidecek.Count - gonderilen - hata;
                Durum = "Yedek: " + ad + ", " + DateTime.Now.ToString("HH:mm") + (kalan > 0 ? " (" + kalan + " dosya sırada)" : " tamam")
                        + (atlanan > 0 ? " · " + atlanan + " büyük dosya atlandı" : "") + (hata > 0 ? " · " + hata + " dosya okunamadı" : "");
                if (gonderilen > 0 && Olay != null) Olay("Polis Vakfı yedeği: " + gonderilen + " dosya " + ad + " bilgisayarına kopyalandı", 0);
            }
            catch (Exception e) { Durum = "Yedek sorunu: " + e.Message; }
            finally { Interlocked.Exchange(ref calisiyor, 0); }
        }
    }
}
