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
        readonly DuzEtiket baslik, ayYazi, belgeAd, belgeAlt;
        readonly Panel listeKutu;
        readonly BelgeListesi liste = new BelgeListesi();
        readonly RaporOnizleme onizleme = new RaporOnizleme();
        readonly Func<string> kokAl;
        PvOgrenci ogrenci = new PvOgrenci();
        List<string> aylar = new List<string>();
        string kod = "", gosterilen = ""; int pay;
        public string Kod => kod;
        /// <summary>Kenar boşluğu (sayfada 16 px, tek başına pencerede 0).</summary>
        public int Pay { set { if (pay != value) { pay = value; Diz(); } } }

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
            geri = new Buton("Geri", Ik.Sol, ButonTuru.Ikincil);
            onceki = new Buton("", Ik.Sol, ButonTuru.Ikincil) { AccessibleName = "Önceki ay" }; sonraki = new Buton("", Ik.Sag, ButonTuru.Ikincil) { AccessibleName = "Sonraki ay" };
            ac = new Buton("Aç", Ik.Belge, ButonTuru.Ikincil);
            goster = new Buton("Klasörde göster", Ik.KlasorAc, ButonTuru.Ikincil);
            kaldir = new Buton("Kaldır…", Ik.Eksi, ButonTuru.Ikincil);
            baslik = Etiket(true, Renk.Yazi); ayYazi = Etiket(true, Renk.Yazi); ayYazi.TextAlign = ContentAlignment.MiddleCenter;
            belgeAd = Etiket(true, Renk.Yazi); belgeAlt = Etiket(false, Renk.Yazi2);
            liste.ItemHeight = Tema.S(48); liste.AccessibleName = "Ayın belgeleri"; liste.DoubleClick += (s, e) => Ac();
            listeKutu = InceKaydirma.Sar(liste);
            Controls.AddRange(new Control[] { geri, baslik, onceki, ayYazi, sonraki, listeKutu, belgeAd, belgeAlt, ac, goster, kaldir, onizleme });
            geri.Click += (s, e) => Geri?.Invoke();
            onceki.Click += (s, e) => AyKaydir(-1);
            sonraki.Click += (s, e) => AyKaydir(1);
            ac.Click += (s, e) => Ac();
            onizleme.Ac += (s, e) => Ac();
            goster.Click += (s, e) => KlasordeGoster();
            kaldir.Click += (s, e) => Kaldir();
            liste.SelectedIndexChanged += (s, e) => Sec();
        }

        static DuzEtiket Etiket(bool kalin, Color renk) => new DuzEtiket { Font = kalin ? Tema.YaziKalin(Tema.Pt.Govde) : Tema.Yazi(Tema.Pt.Ikincil), ForeColor = renk, BackColor = Renk.Zemin, UseMnemonic = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
        public void Odaklan() => liste.Focus();

        PvBelge Secili => liste.SelectedItem as PvBelge;

        protected override void OnResize(EventArgs e) { base.OnResize(e); Diz(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); int x = listeKutu.Right + Tema.S(4);
            using (var p = new Pen(Renk.Cizgi)) { e.Graphics.DrawLine(p, 0, Tema.S(46), Width, Tema.S(46)); e.Graphics.DrawLine(p, x, Tema.S(46), x, Height); }
        }

        void Diz()
        {
            int w = ClientSize.Width, h = ClientSize.Height, bh = Tema.S(Olcu.ButonKucuk), sol = pay + Tema.S(248), ara = Tema.S(16), y = Tema.S(10);
            // Üst satır: geri, öğrenci, sağda ay
            geri.BoyutAyarla(); geri.SetBounds(pay, y, geri.Width, Tema.S(30));
            sonraki.SetBounds(w - pay - Tema.S(30), y, Tema.S(30), Tema.S(30));
            ayYazi.SetBounds(sonraki.Left - Tema.S(122), y, Tema.S(118), Tema.S(30));
            onceki.SetBounds(ayYazi.Left - Tema.S(34), y, Tema.S(30), Tema.S(30));
            baslik.SetBounds(geri.Right + Tema.S(14), y, Math.Max(10, onceki.Left - geri.Right - Tema.S(28)), Tema.S(30));
            int ust = y + Tema.S(42);
            listeKutu.SetBounds(pay, ust, sol - pay, Math.Max(20, h - ust - Tema.S(4)));
            // Sağda seçili belge: adı ve işlemleri, altında sayfası
            int sx = sol + ara, son = w - pay, by = ust + Tema.S(4);
            foreach (var b in new[] { kaldir, goster, ac }) { b.BoyutAyarla(); b.SetBounds(son - b.Width, by, b.Width, bh); son = b.Left - Tema.S(8); }
            belgeAd.SetBounds(sx, ust - Tema.S(1), Math.Max(10, son - sx), Tema.S(20)); belgeAlt.SetBounds(sx, ust + Tema.S(18), Math.Max(10, son - sx), Tema.S(18));
            onizleme.SetBounds(sx, ust + Tema.S(44), Math.Max(20, w - pay - sx), Math.Max(20, h - ust - Tema.S(52)));
            Invalidate();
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
            if (tus == Keys.Enter && Controls.OfType<Buton>().Any(b => b.Focused)) return false; // Tab ile gelinen düğmeye basılır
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
            belgeAd.Text = b == null ? "" : b.Tur == null ? "Tanınmayan dosya" : PvYazi.Tur(b.Tur.Value);
            belgeAlt.Text = b == null ? "" : b.Eksik ? "Bu ay için gelmedi" : b.Yol != "" ? Path.GetFileName(b.Yol) : "Rapor arşivinden, " + b.Alt.Replace("Arşiv · ", "");
            belgeAlt.ForeColor = b != null && b.Eksik ? Renk.TuruncuKoyu : Renk.Yazi2;
            var anahtar = b == null ? "" : ogrenci.Ad + "|" + kod + "|" + b.Anahtar;
            if (anahtar == gosterilen) return;
            gosterilen = anahtar;
            if (b == null || b.Eksik) { onizleme.Bos(b == null ? "Bu ay için belge yok" : PvYazi.Tur(b.Tur.Value) + " gelmedi. Gelince \"Evrak ekle\" ile ekleyin."); return; }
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
            if (MK.Sor(FindForm(), "Belge bu aydan kaldırılsın mı?", ogrenci.Ad + ", " + PvMantik.AyAdi(kod) + ", " + (b.Tur == null ? "tanınmayan dosya" : PvYazi.Tur(b.Tur.Value)) + "\n" + Path.GetFileName(b.Yol) +
                       "\n\nDosya silinmez, KALDIRILANLAR klasörüne taşınır. Doğrusunu \"Evrak ekle\" ile ekleyebilirsiniz.", "Kaldır") != true) return;
            try
            {
                PvBelgeler.Kaldir(kokAl(), b.Yol, ogrenci.Ad, kod);
                Kaydet?.Invoke("Polis Vakfı: " + ogrenci.Ad + " " + PvMantik.AyAdi(kod) + " " + b.Ad + " KALDIRILANLAR'a taşındı", 0);
                gosterilen = "";
                Degisti?.Invoke();
            }
            catch (Exception e) { MK.Bilgi(FindForm(), "Kaldırılamadı", e.Message + "\n\nDosya başka bir programda açıksa kapatıp yeniden deneyin.", true); }
        }

        /// <summary>Belge satırları: durum ikonu, tür, altında dosya adı.</summary>
        class BelgeListesi : CizimListesi
        {
            int Gen => Math.Min(Width, Parent?.Width ?? Width) - Tema.S(12);
            protected override void BosCiz(Graphics g) { Tema.Kaliteli(g); Tema.BosCiz(g, new Rectangle(0, 0, Gen, ClientSize.Height), Ik.Belge, "Belge yok", ""); }
            protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); SatirYenile(SelectedIndex); }
            protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); SatirYenile(SelectedIndex); }
            protected override void OnDrawItem(DrawItemEventArgs e)
            {
                if (e.Index < 0 || e.Index >= Items.Count) return;
                if (Tema.Mono) { SatirCiz(e.Graphics, e); return; }
                using (var bg = BufferedGraphicsManager.Current.Allocate(e.Graphics, e.Bounds)) { SatirCiz(bg.Graphics, e); bg.Render(e.Graphics); }
            }
            void SatirCiz(Graphics g, DrawItemEventArgs e)
            {
                var b = (PvBelge)Items[e.Index]; Tema.Kaliteli(g);
                using (var f = new SolidBrush(BackColor)) g.FillRectangle(f, e.Bounds);
                bool sec = (e.State & DrawItemState.Selected) != 0;
                var r = new RectangleF(e.Bounds.X, e.Bounds.Y, Gen, e.Bounds.Height);
                if (sec) Tema.SeciliSatir(g, r); else if (e.Index == Uzerinde) Tema.Doldur(g, r, Tema.S(4), Renk.Hover);
                else if (e.Index + 1 != SelectedIndex) Tema.Ayrac(g, r.X + Tema.S(12), r.Right - Tema.S(12), r.Bottom - 1);
                if (sec && Focused && ShowFocusCues) Tema.OdakCiz(g, r, Tema.S(4));
                Tema.Ikon(g, b.Eksik ? Ik.Eksi : b.Uyari ? Ik.Uyari : Ik.Tik, new RectangleF(r.X + Tema.S(12), r.Y, Tema.S(16), r.Height), 15, b.Eksik || b.Uyari ? Renk.TuruncuKoyu : Renk.YesilKoyu);
                float x = r.X + Tema.S(38), w = r.Right - x - Tema.S(8), orta = r.Y + r.Height / 2f;
                Tema.YaziCiz(g, b.Tur == null ? "Tanınmayan dosya" : PvYazi.Tur(b.Tur.Value), sec ? Tema.YaziKalin(Tema.Pt.Govde) : Tema.Yazi(Tema.Pt.Govde), Renk.Yazi, new RectangleF(x, orta - Tema.S(19), w, Tema.S(20)));
                Tema.YaziCiz(g, b.Eksik ? "Eksik" : b.Alt.Replace("Arşiv · ", "Arşivden, "), Tema.Yazi(Tema.Pt.Ikincil), b.Eksik ? Renk.TuruncuKoyu : Renk.Yazi2, new RectangleF(x, orta, w, Tema.S(18)));
            }
        }
    }
}
