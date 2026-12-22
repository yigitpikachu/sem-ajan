// Bir öğrencinin bir ayının evrakları: solda belge listesi, sağda Raporlar'daki gibi hızlı önizleme.
// Ok tuşları: yukarı/aşağı belge, sağ/sol ay. "Yanlış, kaldır" dosyayı silmez, KALDIRILANLAR klasörüne taşır.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.PolisVakfi;
using MK = Sem.Arayuz.MesajKutusu;

namespace Sem.Yonetici
{
    class PvEvrakGorunumu : Panel
    {
        readonly Buton geri, onceki, sonraki, ac, goster, kaldir;
        readonly Label baslik, ayYazi;
        readonly BelgeListesi liste = new BelgeListesi();
        readonly RaporOnizleme onizleme = new RaporOnizleme();
        readonly Func<string> kokAl;
        PvOgrenci ogrenci = new PvOgrenci();
        List<string> aylar = new List<string>();
        string kod = "", gosterilen = "";

        /// <summary>Listeye dönülür.</summary>
        public Action Geri;
        /// <summary>Bir dosya kaldırıldı: klasörler yeniden okunmalı.</summary>
        public Action Degisti;
        public Action<string, int> Kaydet;
        /// <summary>Arşivdeki raporu indirir (arka planda çağrılır).</summary>
        public Func<string, (string ad, byte[] veri)> RaporAl;

        public PvEvrakGorunumu(Func<string> kokAl)
        {
            this.kokAl = kokAl;
            BackColor = Renk.Zemin;
            geri = new Buton("Geri", Ik.Sol, ButonTuru.Sade);
            onceki = new Buton("", Ik.Sol, ButonTuru.Ikincil); sonraki = new Buton("", Ik.Sag, ButonTuru.Ikincil);
            ac = new Buton("Aç", Ik.Belge, ButonTuru.Ikincil);
            goster = new Buton("Klasörde göster", Ik.KlasorAc, ButonTuru.Ikincil);
            kaldir = new Buton("Yanlış, kaldır", Ik.Sil, ButonTuru.Ikincil);
            baslik = Yazi.Etiket("", Tema.Pt.Baslik, true, null, false); baslik.AutoEllipsis = true; baslik.TextAlign = ContentAlignment.MiddleLeft;
            ayYazi = Yazi.Etiket("", Tema.Pt.Govde, true, null, false); ayYazi.TextAlign = ContentAlignment.MiddleCenter;
            liste.ItemHeight = Tema.S(46);
            Controls.AddRange(new Control[] { geri, baslik, onceki, ayYazi, sonraki, liste, onizleme, ac, goster, kaldir });
            geri.Click += (s, e) => Geri?.Invoke();
            onceki.Click += (s, e) => AyKaydir(-1);
            sonraki.Click += (s, e) => AyKaydir(1);
            ac.Click += (s, e) => Ac();
            onizleme.Ac += (s, e) => Ac();
            goster.Click += (s, e) => KlasordeGoster();
            kaldir.Click += (s, e) => Kaldir();
            liste.SelectedIndexChanged += (s, e) => Sec();
        }

        PvBelge Secili => liste.SelectedItem as PvBelge;

        protected override void OnResize(EventArgs e) { base.OnResize(e); Diz(); }

        void Diz()
        {
            int w = ClientSize.Width, h = ClientSize.Height, bh = Tema.S(Olcu.ButonKucuk), sol = Tema.S(264), ara = Tema.S(12);
            geri.SetBounds(0, 0, Tema.S(80), bh);
            sonraki.SetBounds(w - Tema.S(34), 0, Tema.S(34), bh);
            ayYazi.SetBounds(sonraki.Left - Tema.S(128), 0, Tema.S(124), bh);
            onceki.SetBounds(ayYazi.Left - Tema.S(38), 0, Tema.S(34), bh);
            baslik.SetBounds(geri.Right + ara, 0, Math.Max(10, onceki.Left - geri.Right - 2 * ara), bh);
            int ust = bh + Tema.S(10);
            kaldir.SetBounds(0, h - bh, sol, bh);
            ac.SetBounds(0, h - 2 * bh - Tema.S(6), Tema.S(80), bh);
            goster.SetBounds(Tema.S(86), ac.Top, sol - Tema.S(86), bh);
            liste.SetBounds(0, ust, sol, Math.Max(20, ac.Top - ust - Tema.S(10)));
            onizleme.SetBounds(sol + ara, ust, Math.Max(20, w - sol - ara), Math.Max(20, h - ust));
        }

        /// <summary>Öğrencinin verilen ayını gösterir. Aynı ay yeniden verilirse seçili belge korunur.</summary>
        public void Goster(PvOgrenci o, string ayKodu)
        {
            var onceAnahtar = ogrenci.Ad == o.Ad && kod == ayKodu ? Secili?.Anahtar : null;
            int onceSira = ogrenci.Ad == o.Ad && kod == ayKodu ? liste.SelectedIndex : -1;
            ogrenci = o; kod = ayKodu;
            aylar = o.Aylar.Values.Where(a => a.Dosyalar.Count > 0 || a.Taninmayan.Count > 0).Select(a => a.Kod).Union(new[] { ayKodu }).OrderBy(x => x, StringComparer.Ordinal).ToList();
            baslik.Text = o.Ad; ayYazi.Text = PvMantik.AyAdi(kod);
            onceki.Enabled = aylar.IndexOf(kod) > 0; sonraki.Enabled = aylar.IndexOf(kod) < aylar.Count - 1;
            var belgeler = PvBelgeler.Listele(o.Ay(kod), kod);
            liste.BeginUpdate(); liste.Items.Clear(); foreach (var b in belgeler) liste.Items.Add(b); liste.EndUpdate();
            int i = belgeler.FindIndex(b => b.Anahtar == onceAnahtar);
            if (i < 0) i = onceSira >= 0 ? Math.Min(onceSira, belgeler.Count - 1) : Math.Max(0, belgeler.FindIndex(b => !b.Eksik));
            gosterilen = "";
            if (belgeler.Count > 0) liste.SelectedIndex = i;
            Sec();
        }

        public bool Tus(Keys tus)
        {
            if (tus == Keys.Left) AyKaydir(-1);
            else if (tus == Keys.Right) AyKaydir(1);
            else if (tus == Keys.Up) { if (liste.SelectedIndex > 0) liste.SelectedIndex--; }
            else if (tus == Keys.Down) { if (liste.SelectedIndex < liste.Items.Count - 1) liste.SelectedIndex++; }
            else if (tus == Keys.Enter) Ac();
            else if (tus == Keys.Escape) Geri?.Invoke();
            else return false;
            return true;
        }

        void AyKaydir(int adim)
        {
            int i = aylar.IndexOf(kod) + adim;
            if (i >= 0 && i < aylar.Count) Goster(ogrenci, aylar[i]);
        }

        void Sec()
        {
            var b = Secili;
            ac.Enabled = b != null && !b.Eksik;
            goster.Enabled = b != null && b.Yol != "" || ogrenci.Klasor != "";
            kaldir.Enabled = b != null && b.Yol != ""; // arşivdeki RAM Raporlar bölümünden yönetilir
            var anahtar = b == null ? "" : ogrenci.Ad + "|" + kod + "|" + b.Anahtar;
            if (anahtar == gosterilen) return;
            gosterilen = anahtar;
            if (b == null || b.Eksik) { onizleme.Bos("Bu ay için " + (b == null ? "belge" : b.Ad) + " yok"); return; }
            onizleme.Bekleme = b.RaporId != "" ? "Rapor bilgisayarından alınıyor" : "Dosya okunuyor";
            if (b.RaporId != "") { var id = b.RaporId; var al = RaporAl; onizleme.Yukle(al == null ? (Func<(string, byte[])>)null : () => al(id)); return; }
            var yol = b.Yol;
            onizleme.Yukle(() => Oku(yol));
        }

        static (string ad, byte[] veri) Oku(string yol)
        {
            if (Path.GetExtension(yol).Equals(".xls", StringComparison.OrdinalIgnoreCase)) return ("bordro.pdf", PvExcel.Cevir(yol).pdf);
            return (Path.GetFileName(yol), File.ReadAllBytes(yol));
        }

        static readonly string[] acilabilir = { ".pdf", ".jpg", ".jpeg", ".png", ".xls", ".xlsx" };

        void Ac()
        {
            var b = Secili;
            if (b == null || b.Eksik) return;
            try
            {
                if (b.RaporId != "")
                {
                    var al = RaporAl; var id = b.RaporId;
                    if (al != null) System.Threading.Tasks.Task.Run(() => { try { RaporIstemci.AcDosya(al(id)); } catch (Exception e) { Kaydet?.Invoke("Rapor açılamadı: " + e.Message, 2); } });
                }
                else if (acilabilir.Contains(Path.GetExtension(b.Yol).ToLowerInvariant())) Process.Start(new ProcessStartInfo(b.Yol) { UseShellExecute = true });
                else KlasordeGoster();
            }
            catch (Exception e) { MK.Bilgi(FindForm(), "Açılamadı", e.Message, true); }
        }

        void KlasordeGoster()
        {
            try
            {
                var b = Secili;
                if (b != null && b.Yol != "" && File.Exists(b.Yol)) { Process.Start("explorer.exe", "/select,\"" + b.Yol + "\""); return; }
                var ay = ogrenci.Ay(kod);
                var klasor = ay != null ? ay.Klasor : ogrenci.Klasor;
                if (Directory.Exists(klasor)) Process.Start("explorer.exe", "\"" + klasor + "\"");
            }
            catch (Exception e) { MK.Bilgi(FindForm(), "Klasör açılamadı", e.Message, true); }
        }

        void Kaldir()
        {
            var b = Secili;
            if (b == null || b.Yol == "") return;
            if (MK.Sor(FindForm(), "Belge kaldırılsın mı?", ogrenci.Ad + " · " + PvMantik.AyAdi(kod) + " · " + b.Ad + "\n" + Path.GetFileName(b.Yol) +
                       "\n\nDosya silinmez, KALDIRILANLAR klasörüne taşınır. Doğrusunu Evrak ekle ile ekleyebilirsiniz.", "Kaldır") != true) return;
            try
            {
                PvBelgeler.Kaldir(kokAl(), b.Yol, ogrenci.Ad, kod);
                Kaydet?.Invoke("Polis Vakfı: " + ogrenci.Ad + " " + PvMantik.AyAdi(kod) + " " + b.Ad + " KALDIRILANLAR'a taşındı", 0);
                gosterilen = "";
                Degisti?.Invoke();
            }
            catch (Exception e) { MK.Bilgi(FindForm(), "Kaldırılamadı", e.Message + "\n\nDosya başka bir programda açıksa kapatıp yeniden deneyin.", true); }
        }

        /// <summary>Belge satırları: durum noktası, tür adı, dosya adı.</summary>
        class BelgeListesi : CizimListesi
        {
            protected override void OnDrawItem(DrawItemEventArgs e)
            {
                if (e.Index < 0 || e.Index >= Items.Count) return;
                var b = (PvBelge)Items[e.Index]; var g = e.Graphics; Tema.Kaliteli(g);
                var r = e.Bounds;
                using (var f = new SolidBrush(Renk.Zemin)) g.FillRectangle(f, r);
                var ic = new RectangleF(r.X, r.Y + Tema.S(2), r.Width - Tema.S(2), r.Height - Tema.S(4));
                if (e.Index == SelectedIndex) Tema.Doldur(g, ic, Tema.S(8), Renk.Alan);
                else if (e.Index == Uzerinde) Tema.Doldur(g, ic, Tema.S(8), Color.FromArgb(10, 0, 0, 0));
                var nokta = b.Eksik ? Renk.Hata : b.Uyari ? Renk.Turuncu : Renk.Yesil;
                Tema.Doldur(g, new RectangleF(r.X + Tema.S(12), r.Y + (r.Height - Tema.S(9)) / 2f, Tema.S(9), Tema.S(9)), Tema.S(4.5f), nokta);
                float x = r.X + Tema.S(32), w = r.Width - Tema.S(40);
                Tema.YaziCiz(g, b.Ad, Tema.YaziKalin(Tema.Pt.Govde), Renk.Yazi, new RectangleF(x, r.Y + Tema.S(5), w, Tema.S(18)));
                Tema.YaziCiz(g, b.Alt, Tema.Yazi(Tema.Pt.Ikincil), b.Eksik ? Renk.HataKoyu : Renk.Yazi3, new RectangleF(x, r.Y + Tema.S(24), w, Tema.S(17)));
            }
        }
    }
}
