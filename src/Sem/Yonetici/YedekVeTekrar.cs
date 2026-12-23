// Yedekten geri yükleme penceresi ve tekrarlayan duyurunun gün/saat penceresi.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.Ortak;
using MK = Sem.Arayuz.MesajKutusu;

namespace Sem.Yonetici
{
    /// <summary>Bir bilgisayarın yedeğindeki dosyalar: son hâli ve eski sürümleri tek tabloda; ara, aç, klasörde göster, geri gönder.</summary>
    class YedekForm : ModernForm
    {
        class Kayit { public string Yol, Rel, Surum; public DateTime Zaman, SurumGunu; public long Boyut; }
        readonly string kok; readonly Action<string, string> gonder; readonly Giris ara; readonly TabloKutusu liste; readonly BosDurum bos = new BosDurum();
        readonly Buton ac, goster, geri; readonly Label durum; List<Kayit> hepsi = new List<Kayit>();

        public YedekForm(string kok, string pcAd, Action<string, string> gonder) : base("Yedek", 660, 480)
        {
            AltBaslik = pcAd; this.kok = kok; this.gonder = gonder; int g = Icerik.Width;
            ara = new Giris { Ara = true, Ipucu = "Dosya ara", Width = Tema.S(280), Location = Point.Empty }; ara.TextChanged += (s, e) => Suz();
            var klasor = new Buton("Yedek klasörünü aç", Ik.KlasorAc, ButonTuru.Sade) { Anchor = AnchorStyles.Top | AnchorStyles.Right }; klasor.Location = new Point(g - klasor.Width, 0);
            klasor.Click += (s, e) => { try { Process.Start("explorer.exe", "\"" + kok + "\""); } catch { } };
            liste = new TabloKutusu("Yedekteki dosyalar", ("Dosya", .44f), ("Sürüm", .22f), ("Değiştirilme", .22f), ("Boyut", .12f));
            liste.SetBounds(0, ara.Bottom + Tema.S(4), g, Icerik.Height - ara.Bottom - Tema.S(4 + 48)); liste.Anchor = bos.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right; bos.Bounds = liste.Bounds;
            liste.Liste.BosIkon = Ik.Ara; liste.Liste.BosBaslik = "Dosya bulunamadı"; liste.Liste.BosAlt = "Aramayı değiştirin.";
            geri = new Buton("Geri gönder…", Ik.Gonder, ButonTuru.Birincil); goster = new Buton("Klasörde göster", Ik.Klasor, ButonTuru.Ikincil); ac = new Buton("Aç", Ik.Ac, ButonTuru.Ikincil);
            int x = g; foreach (var b in new[] { geri, goster, ac }) { b.Anchor = AnchorStyles.Bottom | AnchorStyles.Right; b.Location = new Point(x - b.Width, Icerik.Height - b.Height); x = b.Left - Tema.S(8); }
            durum = Yazi.Etiket("", Tema.Pt.Govde, false, Renk.Yazi2, false); durum.TextAlign = ContentAlignment.MiddleLeft; durum.AutoEllipsis = true; durum.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right; durum.SetBounds(0, ac.Top, x - Tema.S(4), ac.Height);
            Icerik.Controls.AddRange(new Control[] { ara, klasor, liste, bos, durum, ac, goster, geri });
            liste.Visible = false; bos.Kur(Ik.Klasor, "Yedek okunuyor", "", "", true); Dugmeler();
            liste.Liste.SelectedIndexChanged += (s, e) => Dugmeler(); liste.Liste.DoubleClick += (s, e) => Ac();
            liste.Liste.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { Ac(); e.Handled = true; } };
            ac.Click += (s, e) => Ac(); geri.Click += (s, e) => { if (Secili != null) gonder(Secili.Yol, Secili.Rel); };
            goster.Click += (s, e) => { if (Secili != null) try { Process.Start("explorer.exe", "/select,\"" + Secili.Yol + "\""); } catch { } };
        }
        Kayit Secili => liste.Secili?.Etiket as Kayit;
        void Dugmeler() => ac.Enabled = goster.Enabled = geri.Enabled = Secili != null;

        void Ac()
        {
            var k = Secili; if (k == null) return;
            if (Ajan.Klasorler.CalistirilabilirMi(k.Yol)) { MK.Bilgi(this, "Açılmadı", "Bu dosya bir program ya da betik (" + Path.GetExtension(k.Yol) + "). Güvenlik için buradan açılmaz; gerekiyorsa klasörde gösterip kontrol edin.", true); return; }
            try { Process.Start(new ProcessStartInfo(k.Yol) { UseShellExecute = true }); } catch (Exception ex) { MK.Bilgi(this, "Açılamadı", ex.Message, true); }
        }

        /// <summary>Dosyaları okur (yedek ağ klasöründe olabilir; pencere donmasın diye arka planda).</summary>
        public void Doldur()
        {
            Task.Run(() =>
            {
                var l = new List<Kayit>(); string hata = "";
                try { Topla(l, Path.Combine(kok, "Güncel"), "Son hâli", DateTime.MaxValue); } catch (Exception ex) { hata = ex.Message; }
                try
                {
                    var eski = Path.Combine(kok, "Eski");
                    if (Directory.Exists(eski)) foreach (var d in Directory.GetDirectories(eski).OrderByDescending(x => x))
                    {
                        DateTime t; var ad = Path.GetFileName(d); bool tarih = DateTime.TryParseExact(ad, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t);
                        Topla(l, d, tarih ? t.ToString("d MMM yyyy", Merkez.Tr) + " öncesi" : ad, tarih ? t : DateTime.MinValue);
                    }
                }
                catch (Exception ex) { hata = ex.Message; }
                try { if (!IsDisposed) BeginInvoke((Action)(() => { hepsi = l; bos.Visible = l.Count == 0; liste.Visible = l.Count > 0; if (l.Count == 0) bos.Kur(Ik.Klasor, hata == "" ? "Yedekte dosya yok" : "Yedek okunamadı", hata, "", false); Suz(); if (hata != "" && l.Count > 0) { durum.Text = "Bazı dosyalar okunamadı"; durum.ForeColor = Renk.TuruncuKoyu; } })); } catch { }
            });
        }
        static void Topla(List<Kayit> l, string klasor, string surum, DateTime gun)
        {
            if (!Directory.Exists(klasor)) return;
            foreach (var fi in Directory.EnumerateFiles(klasor, "*", SearchOption.AllDirectories).Select(x => new FileInfo(x)).OrderByDescending(x => x.LastWriteTime).Take(300))
                l.Add(new Kayit { Yol = fi.FullName, Rel = fi.FullName.Substring(klasor.Length).TrimStart('\\'), Surum = surum, SurumGunu = gun, Zaman = fi.LastWriteTime, Boyut = fi.Length });
        }
        void Suz()
        {
            var q = ara.Text.Trim(); var l = hepsi.Where(k => q == "" || Merkez.Tr.CompareInfo.IndexOf(k.Rel, q, CompareOptions.IgnoreCase) >= 0).ToList();
            liste.Doldur(l.Select(k => new TabloSatiri(k, k.Rel, new Hucre(k.Surum, k.SurumGunu == DateTime.MaxValue ? Renk.Yazi : (Color?)null, false, k.SurumGunu), new Hucre(Merkez.Kisa(k.Zaman), null, false, k.Zaman),
                new Hucre(k.Boyut < 1048576 ? (k.Boyut / 1024 + 1) + " KB" : (k.Boyut / 1048576.0).ToString("0.#", Merkez.Tr) + " MB", null, false, k.Boyut)) { Ikon = Ik.Belge }));
            durum.ForeColor = Renk.Yazi2; durum.Text = q == "" ? hepsi.Count + " dosya" : l.Count + " dosya bulundu"; Dugmeler();
        }
    }

    /// <summary>Tekrarlayan duyurunun günü, saati ve bitişi (duyuru penceresinin içinde); hata alanın altında yazar.</summary>
    class TekrarAlani : Panel
    {
        static readonly int[] gunler = { 1, 2, 3, 4, 5, 6, 0 }; static readonly string[] kisa = { "Pzt", "Sal", "Çar", "Per", "Cum", "Cmt", "Paz" };
        readonly Segmentli gun; readonly FormAlan saat, bitis;
        public int Gun { get; private set; } public TimeSpan Saat { get; private set; } public DateTime? Bitis { get; private set; }

        public TekrarAlani(int g)
        {
            BackColor = Renk.Zemin; int y = 0;
            gun = new Segmentli(kisa.Select(x => (x, "")).ToArray()) { Location = new Point(0, y), AccessibleName = "Gün", Secili = Math.Max(0, Array.IndexOf(gunler, (int)DateTime.Today.DayOfWeek)) }; y = gun.Bottom + Tema.S(12);
            int w = (g - Tema.S(16)) / 2; Controls.Add(gun);
            saat = new FormAlan(this, "Saat", "08:45", "08:45", 0, y, w); bitis = new FormAlan(this, "Son gönderim tarihi", DateTime.Today.AddMonths(3).ToString("dd.MM.yyyy"), "Süresiz", w + Tema.S(16), y, w, "Boş bırakırsanız süresiz.");
            saat.Kutu.Bicim = GirisBicimi.Saat; bitis.Kutu.Bicim = GirisBicimi.Tarih;
            Size = new Size(g, Math.Max(saat.Son, bitis.Son));
        }
        /// <summary>Alanları okur; hatalıysa alanın altına yazar ve false döner.</summary>
        public bool Oku()
        {
            TimeSpan ts; DateTime bt = DateTime.MinValue; bool ok = true;
            if (!Diyalog.SaatCoz(saat.Metin, out ts)) { saat.Hata("08:45 biçiminde yazın."); ok = false; }
            var b = bitis.Metin.Trim();
            if (b != "" && !DateTime.TryParseExact(SaatTarih.Tarih(b) ?? "", "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out bt)) { bitis.Hata("31.05.2027 biçiminde yazın."); ok = false; }
            else if (b != "" && bt < DateTime.Today) { bitis.Hata("Bu tarih geçmiş."); ok = false; }
            if (!ok) return false;
            Gun = gunler[gun.Secili]; Saat = ts; Bitis = b == "" ? (DateTime?)null : bt; return true;
        }
    }
}
