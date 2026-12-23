// Bir bakım işleminin ayrıntılı raporu: SFC'nin onardığı dosyalar, bulunan virüsler, disk taraması özeti.
// Ajan "# Başlık" / "- madde" / düz satır biçiminde metin döndürür; burada okunur ve yazdırılabilir.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.Ortak;

namespace Sem.Yonetici
{
    class IslemDetayForm : ModernForm
    {
        readonly SatirListesi liste = new SatirListesi();
        readonly RaporAlt alt = new RaporAlt { Yan = 0 };
        readonly SonucBasligi ust = new SonucBasligi();
        readonly BosDurum bos = new BosDurum();
        readonly Buton yazdir;
        readonly Pc pc; readonly IslemKaydi islem; readonly string pcAd, baslik, tarih;
        string metin = "";

        public IslemDetayForm(Pc pc, IslemKaydi x, string baslik) : base("İşlem ayrıntısı", 540, 440)
        {
            SabitBoyut = true; this.pc = pc; islem = x; this.baslik = baslik; pcAd = pc.Baslik;
            tarih = x.Bas.ToString("d MMMM yyyy HH:mm", new System.Globalization.CultureInfo("tr-TR"));
            ust.Kur(baslik, pcAd + ", " + tarih + (x.Bit > x.Bas ? ", " + IslemKaydi.Sure(x.Bit - x.Bas) + " sürdü" : ""), x.Suruyor ? 3 : x.Durum == "t" ? 0 : x.Durum == "y" ? 1 : 2);
            yazdir = new Buton("Yazdır", Ik.Yazdir, ButonTuru.Ikincil) { Enabled = false };
            Icerik.Controls.AddRange(new Control[] { ust, yazdir, liste.Kutu, alt, bos });
            Icerik.Resize += (s, e) => Diz(); Diz();
            yazdir.Click += (s, e) => Yazdir();
            bos.Dugme.Click += (s, e) => { bos.Kur(Ik.Belge, "Ayrıntılar alınıyor…", "", "", true); Yukle(); };
            Shown += (s, e) => { if (!OnizlemeBekle) Yukle(); };
            bos.Kur(Ik.Belge, "Ayrıntılar alınıyor…", "", "", true); bos.BringToFront();
        }

        void Diz()
        {
            int w = Icerik.ClientSize.Width, h = Icerik.ClientSize.Height, y = Tema.S(54), ah = Tema.S(32);
            yazdir.Location = new Point(w - yazdir.Width, Tema.S(4)); ust.SetBounds(0, 0, yazdir.Left - Tema.S(16), Tema.S(44));
            liste.Kutu.SetBounds(0, y, w, h - y - ah); alt.SetBounds(0, h - ah, w, ah); bos.SetBounds(0, y, w, h - y);
        }

        /// <summary>Yalnız önizleme: yükleme durumunda bekler, bilgisayara sormaz.</summary>
        internal bool OnizlemeBekle;

        void Yukle()
        {
            Task.Run(() =>
            {
                try
                {
                    var r = Baglanti.Gonder(pc.Ip, new Mesaj("ISLEM_DETAY") { ["id"] = islem.Id }, 60000);
                    if (!r.Tamam) { bool eski = r["aciklama"].Contains("Bilinmeyen"); Ui(() => bos.Kur(eski ? Ik.Indir : Ik.Uyari, eski ? "Bu bilgisayardaki Sem eski" : "Ayrıntılar okunamadı", eski ? "Güncellemeler sayfasından güncelledikten sonra yeniden deneyin." : r["aciklama"], "Yeniden dene", false)); return; }
                    var m = Encoding.UTF8.GetString(r.Veri ?? new byte[0]);
                    Ui(() => { metin = m; Ciz(); bos.Visible = false; alt.Durum("Yazdır, ayrıntıyı tarayıcıda açar; oradan PDF olarak da kaydedebilirsiniz.", Color.Empty, Renk.Yazi2, ""); yazdir.Enabled = true; });
                }
                catch (Exception ex) { Ui(() => bos.Kur(Ik.Kopuk, "Bilgisayara ulaşılamadı", ex.Message == "Bilgisayara ulaşılamadı" ? "Kapalı olabilir ya da ağ bağlantısı kesilmiştir." : ex.Message, "Yeniden dene", false)); }
            });
        }

        void Ui(Action a) { try { if (!IsDisposed) BeginInvoke(a); } catch { } }

        void Ciz()
        {
            liste.Temizle();
            int w = liste.Genislik; var f = Tema.Yazi(Tema.Pt.Govde);
            using (var gr = CreateGraphics())
                foreach (var ham in metin.Replace("\r", "").Split('\n'))
                {
                    var s = ham.TrimEnd();
                    if (s.StartsWith("# ")) { liste.Baslik(s.Substring(2)); continue; }
                    if (s == "") { liste.Bosluk(4); continue; }
                    bool madde = s.StartsWith("- "); var yazi = madde ? s.Substring(2) : s; int sol = madde ? Tema.S(16) : 0;
                    bool yol = madde && yazi.IndexOf(":\\", StringComparison.Ordinal) == 1; // dosya yolu: ad görünsün, ortası kısalsın
                    int h = yol ? f.Height + Tema.S(5) : Tema.OlcYukseklik(gr, yazi, f, w - sol) + Tema.S(5);
                    var p = new CizPaneli { Size = new Size(w, h), BackColor = Renk.Zemin, AccessibleName = yazi };
                    p.Ciz = g =>
                    {
                        if (madde) Tema.Nokta(g, Tema.S(6), Tema.S(10), Renk.Yazi3, 4);
                        Tema.YaziCiz(g, yol ? Tema.OrtadanKisalt(g, yazi, f, p.Width - sol, Math.Min(40, yazi.Length - yazi.LastIndexOf('\\'))) : yazi, f, Renk.Yazi, new RectangleF(sol, 0, p.Width - sol, h), StringAlignment.Near, StringAlignment.Near, yol);
                    };
                    liste.EklePx(p);
                }
            liste.Bitir();
        }

        void Yazdir()
        {
            try
            {
                var sb = new StringBuilder();
                sb.Append("<!doctype html><html lang=tr><head><meta charset=utf-8><title>").Append(WebUtility.HtmlEncode(baslik + " - " + pcAd)).Append("</title><style>")
                  .Append("body{font-family:'Segoe UI',sans-serif;max-width:760px;margin:32px auto;color:#1d2330;padding:0 16px}h1{font-size:20px;margin:0}")
                  .Append(".alt{color:#667;margin:4px 0 20px}h2{font-size:13px;text-transform:uppercase;letter-spacing:.06em;color:#556;border-bottom:1px solid #dde;padding-bottom:4px;margin-top:24px}")
                  .Append("p{margin:4px 0;line-height:1.45}li{margin:3px 0;line-height:1.45}@media print{body{margin:0 auto}}</style></head><body>");
                sb.Append("<h1>").Append(WebUtility.HtmlEncode(baslik)).Append("</h1><div class=alt>").Append(WebUtility.HtmlEncode(pcAd + " · " + tarih)).Append("</div>");
                bool ul = false;
                foreach (var ham in metin.Replace("\r", "").Split('\n'))
                {
                    var s = ham.TrimEnd();
                    bool madde = s.StartsWith("- ");
                    if (ul && !madde) { sb.Append("</ul>"); ul = false; }
                    if (s.StartsWith("# ")) sb.Append("<h2>").Append(WebUtility.HtmlEncode(s.Substring(2))).Append("</h2>");
                    else if (madde) { if (!ul) { sb.Append("<ul>"); ul = true; } sb.Append("<li>").Append(WebUtility.HtmlEncode(s.Substring(2))).Append("</li>"); }
                    else if (s != "") sb.Append("<p>").Append(WebUtility.HtmlEncode(s)).Append("</p>");
                }
                if (ul) sb.Append("</ul>");
                sb.Append("<script>window.onload=function(){window.print()}</script></body></html>");
                var yol = Path.Combine(Path.GetTempPath(), "Sem-rapor-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".html");
                File.WriteAllText(yol, sb.ToString(), new UTF8Encoding(true));
                Process.Start(new ProcessStartInfo(yol) { UseShellExecute = true });
            }
            catch (Exception ex) { alt.Mesaj("Açılamadı: " + ex.Message, true); }
        }
    }
}
