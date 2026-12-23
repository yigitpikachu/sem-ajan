// Baskı ve toner, İnternet ve ağ, Sorun bildirimleri pencereleri (yönetim paneli).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.Ortak;
using MK = Sem.Arayuz.MesajKutusu;

namespace Sem.Yonetici
{
    static class Izleme
    {
        static readonly CultureInfo Tr = new CultureInfo("tr-TR");
        public static string Sayi(long n) => n.ToString("N0", Tr);
        public static string Ondalik(double d) => d.ToString("0.#", Tr);
        public static bool Zaman(string s, out DateTime d) => DateTime.TryParseExact(s, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out d);
        public static double Ciftle(string s) { double d; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : 0; }
        public static string AyAdi(string ay) { DateTime d; return DateTime.TryParseExact(ay + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d.ToString("MMMM yyyy", Tr) : ay; }
        public static string Sure(TimeSpan t) => t.TotalMinutes < 60 ? Math.Max(1, (int)Math.Round(t.TotalMinutes)) + " dk" : (int)t.TotalHours + " sa " + t.Minutes + " dk";

        /// <summary>Birden çok satırı bir satır listesine böler.</summary>
        public static List<string[]> Satirlar(byte[] veri) =>
            Encoding.UTF8.GetString(veri ?? new byte[0]).Split('\n').Where(x => x.Trim() != "").Select(x => x.Split('|')).ToList();

        /// <summary>Yazıcı ve internet işlerini yapan bilgisayar (Müdür): önce bu bilgisayar.</summary>
        /// Panel ilk taramayı bitirmeden (SonDurum yokken) ya da işaret okunamadığında panelin çalıştığı bilgisayar esas alınır:
        /// panel Müdür bilgisayarında açık olduğuna göre o bilgisayar açıktır ("Müdür kapalı" denmesin).
        public static Pc YoneticiBul(IEnumerable<Pc> pcler)
        {
            var l = pcler.ToList();
            bool Ben(Pc p) => p.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase) || p.Ip == "127.0.0.1";
            return l.Where(p => p.Acik && p.SonDurum != null && p.SonDurum["yonetici"] == "1").OrderBy(p => Ben(p) ? 0 : 1).FirstOrDefault()
                ?? l.Where(p => Ben(p) && (p.Acik || p.SonDurum == null)).Select(p => p.SonDurum == null ? new Pc { Ad = p.Ad, Ip = "127.0.0.1", Acik = true } : p).FirstOrDefault();
        }

        // ------------------------------------------------------------ Sorun bildirimleri (panelde saklanır)
        public static string SorunKlasor => Path.Combine(Depo.Klasor, "sorun");
        static readonly HashSet<string> alinan = new HashSet<string>();

        /// <summary>DURUM'daki bekleyen bildirimleri alır, kaydeder ve bilgisayardan siler. Yeni alınanların özetini döndürür.</summary>
        public static List<string> SorunlariAl(Pc p, string bekleyen)
        {
            var yeni = new List<string>();
            foreach (var id in (bekleyen ?? "").Split(';').Where(x => x != ""))
            {
                lock (alinan) if (!alinan.Add(p.Ad + "_" + id)) continue;
                try
                {
                    var c = Baglanti.Gonder(p.Ip, new Mesaj("SORUN_AL") { ["id"] = id }, 15000);
                    if (!c.Tamam) continue;
                    Directory.CreateDirectory(SorunKlasor);
                    var ad = p.Ad + "_" + id;
                    var sb = new StringBuilder();
                    sb.AppendLine("pc=" + p.Baslik); sb.AppendLine("pcad=" + p.Ad); sb.AppendLine("zaman=" + c["zaman"]); sb.AppendLine("kullanici=" + c["kullanici"]);
                    sb.AppendLine("yazici=" + c["yazici"]); sb.AppendLine("saglik=" + c["saglik"]);
                    sb.AppendLine("not=" + Convert.ToBase64String(Encoding.UTF8.GetBytes(c["not"])));
                    File.WriteAllText(Path.Combine(SorunKlasor, ad + ".txt"), sb.ToString());
                    SorunGecmisiEkle(p.Ad, "bildirildi", c["zaman"], (c["kullanici"] != "" ? c["kullanici"] + ": " : "") + c["not"]);
                    if (c.Veri.Length > 0) File.WriteAllBytes(Path.Combine(SorunKlasor, ad + ".jpg"), c.Veri);
                    try { Baglanti.Gonder(p.Ip, new Mesaj("SORUN_SIL") { ["id"] = id }, 5000); } catch { }
                    var not = c["not"].Trim();
                    yeni.Add(not == "" ? "Ekran görüntüsü gönderdi" : not.Length > 80 ? not.Substring(0, 80) + "…" : not);
                }
                catch { lock (alinan) alinan.Remove(p.Ad + "_" + id); }
            }
            return yeni;
        }

        // Sorun geçmişi: bilgisayar başına bildirildi/görüldü/çözüldü olayları (çözülen sorun dosyası silinse de kalır)
        static string SorunGecmisDosya => Path.Combine(Depo.Klasor, "sorun_gecmisi.txt");
        static readonly object gecmisKilit = new object();

        public static void SorunGecmisiEkle(string pcAd, string olay, string bildirimZamani, string not)
        {
            try
            {
                Func<string, string> t = s => (s ?? "").Replace("\t", " ").Replace("\r", " ").Replace("\n", " ").Trim();
                var satir = t(pcAd) + "\t" + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\t" + olay + "\t" + t(bildirimZamani) + "\t" + (t(not).Length > 120 ? t(not).Substring(0, 120) + "…" : t(not));
                lock (gecmisKilit)
                {
                    var l = Depo.GuvenliOku(SorunGecmisDosya).ToList();
                    l.Add(satir);
                    if (l.Count > 1000) l.RemoveRange(0, l.Count - 1000);
                    Depo.GuvenliYaz(SorunGecmisDosya, l);
                }
            }
            catch { }
        }

        /// <summary>Bir bilgisayarın sorun geçmişi, yeniden eskiye: (işlem zamanı, olay, bildirim zamanı, not).</summary>
        public static List<(string Zaman, string Olay, string Bildirim, string Not)> SorunGecmisi(string pcAd)
        {
            lock (gecmisKilit)
                return Depo.GuvenliOku(SorunGecmisDosya).Select(x => x.Split('\t')).Where(a => a.Length >= 5 && a[0].Equals(pcAd, StringComparison.OrdinalIgnoreCase))
                    .Select(a => (a[1], a[2], a[3], a[4])).Reverse().ToList();
        }

        public class Sorun { public string Dosya, Pc, PcAd, Zaman, Kullanici, Not, Yazici, Saglik, Resim, Durum; }

        /// <summary>Sorunu "görüldü" olarak işaretler (dosyada saklanır).</summary>
        public static void SorunGoruldu(Sorun x)
        {
            try { if (!File.ReadAllLines(x.Dosya).Contains("durum=goruldu")) File.AppendAllText(x.Dosya, "durum=goruldu" + Environment.NewLine); x.Durum = "goruldu"; } catch { }
        }

        /// <summary>Bildiren bilgisayara "sorun görüldü/çözüldü" bildirimi gönderir (arka planda); sonucu Etkinlik'e yazar.</summary>
        public static void SorunBildirimi(Sorun x, string durum, Func<string, Pc> pcBul, Action<string, int> kaydet)
        {
            var p = pcBul?.Invoke(x.PcAd);
            var ne = durum == "goruldu" ? "görüldü" : "çözüldü";
            SorunGecmisiEkle(x.PcAd, ne, x.Zaman, x.Not);
            if (p == null || !p.Acik) { kaydet?.Invoke(x.Pc + ": sorun " + ne + " olarak işaretlendi (bilgisayar kapalı, öğretmene bildirim gitmedi)", 0); return; }
            Task.Run(() =>
            {
                try
                {
                    var c = Baglanti.Gonder(p.Ip, new Mesaj("SORUN_COZULDU") { ["durum"] = durum }, 8000);
                    if (c.Tamam) kaydet?.Invoke(x.Pc + ": sorun " + ne + ", öğretmene bildirildi" + (c["bekliyor"] == "1" ? " (oturum açılınca görecek)" : ""), 1);
                    else kaydet?.Invoke(x.Pc + ": sorun " + ne + ", bildirim gitmedi: " + (c["aciklama"].StartsWith("Bilinmeyen") ? "Sem güncellenmeli" : c["aciklama"]), 2);
                }
                catch (Exception e) { kaydet?.Invoke(x.Pc + ": sorun " + ne + ", bildirim gitmedi: " + e.Message, 2); }
            });
        }

        /// <summary>Önizleme ve denetim: diskteki bildirimler yerine uydurma liste.</summary>
        internal static Func<List<Sorun>> OnizlemeSorunlar;
        public static List<Sorun> Sorunlar()
        {
            if (OnizlemeSorunlar != null) return OnizlemeSorunlar();
            var l = new List<Sorun>();
            try
            {
                if (!Directory.Exists(SorunKlasor)) return l;
                foreach (var f in Directory.GetFiles(SorunKlasor, "*.txt"))
                {
                    var d = new Dictionary<string, string>();
                    foreach (var s in File.ReadAllLines(f)) { int i = s.IndexOf('='); if (i > 0) d[s.Substring(0, i)] = s.Substring(i + 1); }
                    string v(string k) => d.TryGetValue(k, out var x) ? x : "";
                    string not; try { not = Encoding.UTF8.GetString(Convert.FromBase64String(v("not"))); } catch { not = ""; }
                    var j = Path.ChangeExtension(f, ".jpg");
                    var dosyaAd = Path.GetFileNameWithoutExtension(f); int alt = dosyaAd.LastIndexOf('_');
                    var pcAd = v("pcad") != "" ? v("pcad") : alt > 0 ? dosyaAd.Substring(0, alt) : "";
                    l.Add(new Sorun { Dosya = f, Pc = v("pc"), PcAd = pcAd, Durum = v("durum"), Zaman = v("zaman"), Kullanici = v("kullanici"), Not = not, Yazici = v("yazici"), Saglik = v("saglik"), Resim = File.Exists(j) ? j : "" });
                }
            }
            catch { }
            return l.OrderByDescending(x => x.Zaman).ToList();
        }

        // ------------------------------------------------------------ Baskı defteri önbelleği (kapalı bilgisayarlar da görünsün)
        static string BaskiDosya(string pc) => Path.Combine(Depo.Klasor, "baski", string.Concat(pc.Split(Path.GetInvalidFileNameChars())) + ".txt");

        public static List<string> BaskiBirlestir(string pc, IEnumerable<string> yeni)
        {
            var f = BaskiDosya(pc);
            var set = new SortedSet<string>(StringComparer.Ordinal);
            try { if (File.Exists(f)) foreach (var s in File.ReadAllLines(f)) if (s.Contains("|")) set.Add(s); } catch { }
            foreach (var s in yeni) set.Add(s);
            var sinir = DateTime.Today.AddDays(-400).ToString("yyyy-MM-dd");
            var l = set.Where(s => string.CompareOrdinal(s, sinir) >= 0).ToList();
            try { Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllLines(f, l); } catch { }
            return l;
        }

        public static List<string> BaskiOnbellek()
        {
            var k = Path.Combine(Depo.Klasor, "baski");
            try { return Directory.Exists(k) ? Directory.GetFiles(k, "*.txt").Select(Path.GetFileNameWithoutExtension).ToList() : new List<string>(); }
            catch { return new List<string>(); }
        }

        public static List<string> BaskiOku(string pc) { try { var f = BaskiDosya(pc); return File.Exists(f) ? File.ReadAllLines(f).ToList() : new List<string>(); } catch { return new List<string>(); } }

        // ------------------------------------------------------------ Aylık internet raporu (yazdırılabilir sayfa)
        public static string RaporYaz(string ay, List<string[]> s)
        {
            string H(string x) => WebUtility.HtmlEncode(x);
            var kes = s.Where(x => x[0] == "K" && x.Length >= 4).ToList();
            var hiz = s.Where(x => x[0] == "H" && x.Length >= 5).ToList();
            var gun = s.Where(x => x[0] == "G" && x.Length >= 4).ToList();
            long olcum = 0, ok = 0;
            foreach (var g in gun)
            {
                long a, b;
                if (long.TryParse(g[2], out a) && long.TryParse(g[3], out b)) { olcum += a; ok += b; }
            }
            var toplam = TimeSpan.Zero;
            var kesSatir = new StringBuilder();
            foreach (var k in kes)
            {
                DateTime a, b; if (!Zaman(k[1], out a) || !Zaman(k[2], out b)) continue;
                toplam += b - a;
                kesSatir.Append("<tr><td>" + a.ToString("dd.MM.yyyy ddd", Tr) + "</td><td>" + a.ToString("HH:mm") + "</td><td>" + b.ToString("HH:mm") + "</td><td>" + Sure(b - a) + "</td><td>" + (k[3] == "ag" ? "Yerel ağ / modem" : "İnternet (servis sağlayıcı)") + "</td></tr>");
            }
            var hizSatir = new StringBuilder();
            foreach (var h in hiz)
            {
                DateTime a; Zaman(h[1], out a);
                hizSatir.Append("<tr><td>" + a.ToString("dd.MM.yyyy ddd HH:mm", Tr) + "</td><td>" + Ondalik(Ciftle(h[2])) + "</td><td>" + Ondalik(Ciftle(h[3])) + "</td><td>" + h[4] + "</td></tr>");
            }
            double ortI = hiz.Count > 0 ? hiz.Average(x => Ciftle(x[2])) : 0, ortY = hiz.Count > 0 ? hiz.Average(x => Ciftle(x[3])) : 0;
            double minI = hiz.Count > 0 ? hiz.Min(x => Ciftle(x[2])) : 0;
            var html = new StringBuilder();
            html.Append("<!doctype html><html lang=tr><head><meta charset=utf-8><title>İnternet raporu " + H(AyAdi(ay)) + "</title><style>" +
                "body{font-family:'Segoe UI',Arial,sans-serif;color:#1e242c;margin:32px auto;max-width:860px;padding:0 16px}h1{font-size:22px;margin:0}" +
                ".alt{color:#686e78;margin:4px 0 24px}.kutu{display:flex;gap:12px;flex-wrap:wrap;margin-bottom:24px}.k{border:1px solid #e7e6e2;border-radius:8px;padding:12px 16px;min-width:150px}" +
                ".k b{display:block;font-size:20px}.k span{color:#686e78;font-size:13px}h2{font-size:15px;margin:28px 0 8px}table{border-collapse:collapse;width:100%;font-size:13px}" +
                "td,th{border-bottom:1px solid #e7e6e2;padding:6px 8px;text-align:left}th{color:#686e78;font-weight:600}.not{color:#686e78;font-size:12px;margin-top:28px}" +
                "button{float:right;padding:8px 14px;border:1px solid #d4d3cd;background:#fff;border-radius:6px;cursor:pointer}@media print{button{display:none}}</style></head><body>");
            html.Append("<button onclick='print()'>Yazdır / PDF</button><h1>İnternet bağlantı raporu</h1><p class=alt>" + H(AyAdi(ay)) + " · Sem Özel Eğitim ve Rehabilitasyon Merkezi</p>");
            html.Append("<div class=kutu><div class=k><b>%" + (olcum > 0 ? (ok * 100.0 / olcum).ToString("0.0", Tr) : "-") + "</b><span>erişilebilirlik</span></div>" +
                "<div class=k><b>" + kes.Count + "</b><span>kesinti</span></div><div class=k><b>" + (kes.Count > 0 ? Sure(toplam) : "0 dk") + "</b><span>toplam kesinti</span></div>" +
                "<div class=k><b>" + (hiz.Count > 0 ? Ondalik(ortI) + " / " + Ondalik(ortY) : "-") + "</b><span>ortalama indirme / yükleme (Mbit/sn)</span></div>" +
                "<div class=k><b>" + (hiz.Count > 0 ? Ondalik(minI) : "-") + "</b><span>en düşük indirme (Mbit/sn)</span></div></div>");
            html.Append("<h2>Kesintiler</h2>" + (kes.Count == 0 ? "<p>Bu ay kesinti kaydedilmedi.</p>" : "<table><tr><th>Tarih</th><th>Başlangıç</th><th>Bitiş</th><th>Süre</th><th>Tür</th></tr>" + kesSatir + "</table>"));
            html.Append("<h2>Günlük hız testleri</h2>" + (hiz.Count == 0 ? "<p>Hız testi kaydı yok.</p>" : "<table><tr><th>Zaman</th><th>İndirme (Mbit/sn)</th><th>Yükleme (Mbit/sn)</th><th>Gecikme (ms)</th></tr>" + hizSatir + "</table>"));
            html.Append("<p class=not>Ölçüm: yönetim bilgisayarı açıkken her dakika 1.1.1.1, 8.8.8.8 ve 208.67.222.222 adreslerine ulaşılabilirlik denetlenir; en az iki dakika süren erişimsizlik kesinti sayılır. " +
                "Hız testi her iş günü saat 09:00'dan sonra bir kez Cloudflare hız sunucusuyla yapılır. Toplam " + Sayi(olcum) + " dakika ölçüldü.</p></body></html>");
            var k2 = Path.Combine(Depo.Klasor, "rapor"); Directory.CreateDirectory(k2);
            var yol = Path.Combine(k2, "internet-" + ay + ".html");
            File.WriteAllText(yol, html.ToString(), new UTF8Encoding(true));
            return yol;
        }
    }

    /// <summary>Kaydırılabilir, satır satır doldurulan basit liste.</summary>
    class SatirListesi
    {
        public readonly Panel Govde; public readonly Panel Kutu;
        int y;
        public SatirListesi() { Govde = new Panel { AutoScroll = true, BackColor = Renk.Zemin }; Kutu = InceKaydirma.Sar(Govde); }
        public int Genislik => Kutu.Width - Tema.S(20);
        public void Temizle() { Govde.SuspendLayout(); foreach (Control c in Govde.Controls.Cast<Control>().ToList()) { Govde.Controls.Remove(c); c.Dispose(); } y = 0; Govde.AutoScrollPosition = Point.Empty; }
        public void Bitir() => Govde.ResumeLayout();
        public Label Baslik(string metin) { if (y > 0) y += Tema.S(10); var l = Yazi.UstBaslik(metin, Renk.Yazi3); l.Location = new Point(0, y); Govde.Controls.Add(l); y += Tema.S(24); return l; }
        public Label Metin(string metin, Color? renk = null, float boyut = 9.75f, bool kalin = false, int yuk = 22)
        {
            var l = Yazi.Etiket(metin, boyut, kalin, renk ?? Renk.Yazi, false); l.SetBounds(0, y, Genislik, Tema.S(yuk)); l.AutoEllipsis = true; l.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Govde.Controls.Add(l); y += Tema.S(yuk) + Tema.S(2); return l;
        }
        /// <summary>Solda metin, sağda soluk ek bilgi.</summary>
        public Label Ikili(string sol, string sag, Color? solRenk = null, Action tik = null, bool kalin = false)
        {
            var b = Yazi.Etiket(sag, Tema.Pt.Ikincil, false, Renk.Yazi3, false);
            // Sağ sütun yazının kendi genişliğinde: kesilmez, sol taraf pencereyle uzayıp kısalır
            int solPay = Math.Min(Genislik / 2, TextRenderer.MeasureText(sol, Tema.Yazi(Tema.Pt.Govde)).Width + Tema.S(20));
            int sw = Math.Min(Genislik - solPay, TextRenderer.MeasureText(sag, b.Font).Width + Tema.S(6));
            var a = Yazi.Etiket(sol, Tema.Pt.Govde, kalin, solRenk ?? Renk.Yazi, false); a.SetBounds(0, y, Genislik - sw - Tema.S(8), Tema.S(22)); a.AutoEllipsis = true; a.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            b.SetBounds(Genislik - sw, y + Tema.S(1), sw, Tema.S(22)); b.TextAlign = ContentAlignment.TopRight; b.AutoEllipsis = true; b.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            if (tik != null) foreach (var c in new[] { a, b }) { c.Cursor = Cursors.Hand; c.Click += (s, e) => tik(); c.MouseEnter += (s, e) => a.ForeColor = Renk.Mavi; c.MouseLeave += (s, e) => a.ForeColor = solRenk ?? Renk.Yazi; }
            Govde.Controls.Add(a); Govde.Controls.Add(b); y += Tema.S(26); return a;
        }
        /// <summary>Durum satırı: solda nokta (0 gri bilgi, 1 yeşil iyi, 2 turuncu dikkat), yanında yazı. Üç boşlukla başlayan metin girintili ayrıntıdır.</summary>
        public Control Durum(string metin, int tur)
        {
            bool ic = (metin ?? "").StartsWith("   "); metin = (metin ?? "").Trim();
            int h = Tema.S(ic ? 24 : 30);
            var c = new Panel { BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            c.SetBounds(0, y, Genislik, h);
            c.Paint += (s, e) =>
            {
                var g = e.Graphics; Tema.Kaliteli(g);
                float x = Tema.S(ic ? 22 : 4);
                Tema.Nokta(g, x + Tema.S(3), h / 2f, tur == 2 ? Renk.Turuncu : tur == 1 ? Renk.Yesil : Renk.Yazi3, ic ? 5 : 7);
                Tema.YaziCiz(g, metin, ic ? Tema.Yazi(Tema.Pt.Ikincil) : Tema.Yazi(Tema.Pt.Govde), ic ? Renk.Yazi2 : Renk.Yazi, new RectangleF(x + Tema.S(16), 0, c.Width - x - Tema.S(16), h));
            };
            Govde.Controls.Add(c); y += h; return c;
        }
        /// <summary>İki satırlı öğe (44 px): üstte kalın başlık ve sağda gri bilgi, altta gri açıklama; sağda ikon (ör. sil). Tıklanabilir, üzerine gelince gri.</summary>
        public Control Oge(string baslik, string aciklama, string sag, string ikon, Action tik)
        {
            int h = Tema.S(48);
            bool uz = false;
            var c = new Panel { BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Cursor = tik != null ? Cursors.Hand : Cursors.Default };
            c.SetBounds(0, y, Genislik, h);
            c.Paint += (s, e) =>
            {
                var g = e.Graphics; Tema.Kaliteli(g);
                if (uz) Tema.Doldur(g, new RectangleF(0, Tema.S(2), c.Width - 1, h - Tema.S(4)), Tema.S(Olcu.Yaricap), Renk.Hover);
                float ik = string.IsNullOrEmpty(ikon) ? 0 : Tema.S(28), sw = string.IsNullOrEmpty(sag) ? 0 : Math.Min(c.Width / 2f, Tema.Olc(g, sag, Tema.Yazi(Tema.Pt.Ikincil)) + Tema.S(12));
                Tema.YaziCiz(g, baslik, Tema.YaziKalin(Tema.Pt.Govde), Renk.Yazi, new RectangleF(Tema.S(8), Tema.S(6), c.Width - Tema.S(16) - sw - ik, Tema.S(18)));
                if (sw > 0) Tema.YaziCiz(g, sag, Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(c.Width - ik - sw - Tema.S(4), Tema.S(6), sw, Tema.S(18)), StringAlignment.Far);
                Tema.YaziCiz(g, aciklama, Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(Tema.S(8), Tema.S(25), c.Width - Tema.S(16) - ik, Tema.S(17)));
                if (ik > 0) Tema.Ikon(g, ikon, new RectangleF(c.Width - ik - Tema.S(4), 0, ik, h), 16, uz ? Renk.Hata : Renk.Yazi3);
            };
            if (tik != null) { c.Click += (s, e) => tik(); c.MouseEnter += (s, e) => { uz = true; c.Invalidate(); }; c.MouseLeave += (s, e) => { uz = false; c.Invalidate(); }; }
            Govde.Controls.Add(c); y += h; return c;
        }
        public void Bosluk(int px) => y += Tema.S(px);
        public void Ekle(Control c, int yuk) { c.Location = new Point(0, y); Govde.Controls.Add(c); y += Tema.S(yuk); }
        public void EklePx(Control c) { c.Location = new Point(0, y); Govde.Controls.Add(c); y += c.Height; }
    }
}
