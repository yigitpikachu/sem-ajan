// Ortak tablo: sıralanan sütun başlığı + satırlar. Bakım, ağ, yazıcı, lisans, dosya ve güncelleme ekranları bunu kullanır.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Sem.Arayuz;

namespace Sem.Yonetici
{
    /// <summary>Tek hücre: yazı, renk (boş: ilk sütun koyu, diğerleri gri), yarı kalın ve sıralama değeri (boş: yazının kendisi).</summary>
    class Hucre
    {
        public string Metin = ""; public Color? Renk; public bool Kalin; public IComparable Sira;
        public Hucre(string metin, Color? renk = null, bool kalin = false, IComparable sira = null) { Metin = metin ?? ""; Renk = renk; Kalin = kalin; Sira = sira; }
        public static implicit operator Hucre(string s) => new Hucre(s);
    }

    class TabloSatiri
    {
        public object Etiket; public Hucre[] Hucreler;
        /// <summary>İlk sütunun önündeki durum noktası ya da simge.</summary>
        public Color? Nokta; public string Ikon = ""; public Color? IkonRenk;
        /// <summary>Kapalı bilgisayar gibi geride kalan satır.</summary>
        public bool Soluk;
        /// <summary>İşaret kutulu tabloda seçili mi, seçilebilir mi.</summary>
        public bool Isaretli, IsaretYok;
        public TabloSatiri(object etiket, params Hucre[] hucreler) { Etiket = etiket; Hucreler = hucreler; }
        public override string ToString() => string.Join(", ", Hucreler.Select(h => h.Metin).Where(x => x != ""));
    }

    /// <summary>Başlık ve liste birlikte. Başlığa tıklayınca sıralar; seçim ve işaretler korunur. İpucu, sığmayan hücrenin tamamını gösterir.</summary>
    class TabloKutusu : Panel
    {
        public readonly TabloListesi Liste; public readonly TabloBaslik Ust;
        readonly Control sarma;
        List<TabloSatiri> satirlar = new List<TabloSatiri>();
        /// <summary>İşaretli tabloda bir işaret değişince.</summary>
        public event Action IsaretDegisti;

        /// <param name="sutunlar">Ad ve genişlik payı; payı eksi olan sütun sağa yaslanır.</param>
        public TabloKutusu(string ad, params (string ad, float oran)[] sutunlar)
        {
            BackColor = Renk.Zemin;
            Liste = new TabloListesi(this, sutunlar) { AccessibleName = ad };
            Ust = new TabloBaslik { Sutunlar = g => Liste.Yerler(g).Select((r, i) => (i, sutunlar[i].ad, r)).ToList(), AccessibleName = ad + ", sütun başlıkları" };
            Ust.Tikla += i => { if (Ust.SiraSutun != i) { Ust.SiraSutun = i; Ust.SiraTers = false; } else if (!Ust.SiraTers) Ust.SiraTers = true; else { Ust.SiraSutun = -1; Ust.SiraTers = false; } Ust.Invalidate(); Yaz(); };
            sarma = InceKaydirma.Sar(Liste);
            Controls.Add(sarma); Controls.Add(Ust);
        }
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e); if (sarma == null) return;
            Ust.SetBounds(0, 0, Math.Max(10, Width - Tema.S(12)), Tema.S(30));
            sarma.SetBounds(0, Ust.Bottom, Width, Math.Max(10, Height - Ust.Bottom));
        }

        public IReadOnlyList<TabloSatiri> Satirlar => satirlar;
        public TabloSatiri Secili => Liste.SelectedItem as TabloSatiri;
        public List<TabloSatiri> Secilenler => Liste.SelectedItems.Cast<TabloSatiri>().ToList();
        public List<TabloSatiri> Isaretliler => satirlar.Where(x => x.Isaretli).ToList();

        public void Doldur(IEnumerable<TabloSatiri> yeni) { satirlar = yeni.ToList(); Yaz(); }
        void Yaz()
        {
            var sec = new HashSet<object>(Liste.SelectionMode == SelectionMode.None ? new object[0] : Liste.SelectedItems.Cast<TabloSatiri>().Select(x => x.Etiket).Where(x => x != null));
            IEnumerable<TabloSatiri> s = satirlar; int k = Ust.SiraSutun;
            if (k >= 0)
            {
                var kiyas = Comparer<TabloSatiri>.Create((a, b) => Kiyasla(a.Hucreler[k], b.Hucreler[k]) * (Ust.SiraTers ? -1 : 1));
                s = satirlar.OrderBy(x => x, kiyas);
            }
            int ust = Liste.TopIndex;
            Liste.BeginUpdate(); Liste.Items.Clear();
            foreach (var x in s) Liste.Items.Add(x);
            if (sec.Count > 0) for (int i = 0; i < Liste.Items.Count; i++) if (sec.Contains(((TabloSatiri)Liste.Items[i]).Etiket)) Liste.SetSelected(i, true);
            if (ust > 0 && ust < Liste.Items.Count) Liste.TopIndex = ust;
            Liste.EndUpdate(); Liste.Invalidate();
        }
        static int Kiyasla(Hucre a, Hucre b)
        {
            if (a.Sira != null && b.Sira != null) return a.Sira.CompareTo(b.Sira);
            if (a.Sira != null || b.Sira != null) return a.Sira != null ? -1 : 1; // değeri olmayan sonda
            return string.Compare(a.Metin, b.Metin, StringComparison.CurrentCultureIgnoreCase);
        }
        internal void IsaretBildir() => IsaretDegisti?.Invoke();
    }

    class TabloListesi : CizimListesi
    {
        readonly TabloKutusu kutu; readonly (string ad, float oran)[] sutunlar;
        /// <summary>Satır başında işaret kutusu: tıklayınca ya da boşlukla işaretlenir.</summary>
        public bool Kutulu;
        public string BosIkon = Ik.Masaustu, BosBaslik = "Kayıt yok", BosAlt = "";
        readonly Ipucu ipucu = new Ipucu { ShowAlways = true, InitialDelay = 400, AutoPopDelay = 30000 }; string ipucuYazi = "";

        public TabloListesi(TabloKutusu kutu, (string, float)[] sutunlar) { this.kutu = kutu; this.sutunlar = sutunlar; ItemHeight = Tema.S(Olcu.ListeSatiri); }
        protected override void Dispose(bool d) { if (d) ipucu.Dispose(); base.Dispose(d); }

        int Gen => Math.Min(Width, Parent?.Width ?? Width) - Tema.S(12);
        int Sol => Tema.S(Kutulu ? 34 : 12);
        bool OnekVar => kutu.Satirlar.Any(x => x.Nokta != null || x.Ikon != "");
        public List<RectangleF> Yerler(int genislik)
        {
            float x = Sol + (OnekVar ? Tema.S(kutu.Satirlar.Any(s => s.Ikon != "") ? 26 : 18) : 0), w = genislik - x - Tema.S(12), top = sutunlar.Sum(s => Math.Abs(s.oran));
            var r = new List<RectangleF>();
            foreach (var (_, oran) in sutunlar) { float p = w * Math.Abs(oran) / top; r.Add(new RectangleF(x, 0, p - Tema.S(10), 0)); x += p; }
            return r;
        }

        protected override void BosCiz(Graphics g) { Tema.Kaliteli(g); Tema.BosCiz(g, new Rectangle(0, 0, Gen, ClientSize.Height), BosIkon, BosBaslik, BosAlt); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        void Isaretle(int i)
        {
            if (i < 0 || i >= Items.Count) return;
            var s = (TabloSatiri)Items[i]; if (s.IsaretYok) return;
            s.Isaretli = !s.Isaretli; SatirYenile(i); kutu.IsaretBildir();
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (Kutulu && Enabled && e.Button == MouseButtons.Left && e.X < Gen) { int i = IndexFromPoint(e.Location); if (i >= 0 && GetItemRectangle(i).Contains(e.Location)) Isaretle(i); }
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Kutulu && e.KeyCode == Keys.Space) { Isaretle(SelectedIndex); e.Handled = true; e.SuppressKeyPress = true; }
            base.OnKeyDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            string yazi = ""; int i = IndexFromPoint(e.Location);
            if (i >= 0 && i < Items.Count && GetItemRectangle(i).Contains(e.Location))
            {
                var y = Yerler(Gen); int k = y.FindIndex(a => e.X >= a.X && e.X < a.Right);
                if (k >= 0) { var h = ((TabloSatiri)Items[i]).Hucreler[k]; if (TextRenderer.MeasureText(h.Metin, h.Kalin ? Tema.YaziKalin(Tema.Pt.Govde) : Tema.Yazi(Tema.Pt.Govde), Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width > y[k].Width) yazi = h.Metin; }
            }
            if (yazi != ipucuYazi) { ipucuYazi = yazi; ipucu.SetToolTip(this, yazi); }
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            if (Tema.Mono) { SatirCiz(e); return; }
            using (var bg = BufferedGraphicsManager.Current.Allocate(e.Graphics, e.Bounds)) { SatirCiz(new DrawItemEventArgs(bg.Graphics, e.Font, e.Bounds, e.Index, e.State, e.ForeColor, e.BackColor)); bg.Render(e.Graphics); }
        }
        void SatirCiz(DrawItemEventArgs e)
        {
            var o = (TabloSatiri)Items[e.Index]; var g = e.Graphics; Tema.Kaliteli(g); var b = e.Bounds;
            using (var z = new SolidBrush(BackColor)) g.FillRectangle(z, b);
            bool secim = SelectionMode != SelectionMode.None, sec = secim && !Kutulu && (e.State & DrawItemState.Selected) != 0;
            var r = new RectangleF(b.X, b.Y, Gen, b.Height);
            if (sec) Tema.SeciliSatir(g, r);
            else if (secim && Enabled && e.Index == Uzerinde) Tema.Doldur(g, r, Tema.S(4), Renk.Hover);
            else Tema.Ayrac(g, r.X + Tema.S(12), r.Right - Tema.S(12), b.Bottom - 1);
            if (secim && Focused && ShowFocusCues && (e.State & DrawItemState.Focus) != 0) Tema.OdakCiz(g, r, Tema.S(4));
            var y = Yerler(Gen);
            if (Kutulu && !o.IsaretYok) Tema.IsaretKutusu(g, new RectangleF(b.X + Tema.S(12), b.Y + (b.Height - Tema.S(16)) / 2f, Tema.S(16), Tema.S(16)), o.Isaretli, Enabled);
            if (o.Ikon != "") Tema.Ikon(g, o.Ikon, new RectangleF(b.X + Sol, b.Y, Tema.S(16), b.Height), 16, o.Soluk ? Renk.Yazi3 : o.IkonRenk ?? Renk.Yazi2);
            else if (o.Nokta is Color n) Tema.Nokta(g, b.X + Sol + Tema.S(4), b.Y + b.Height / 2f, Renk.KoyuMu && n == Renk.Cizgi ? Renk.AlanKenar : n, 8); // soluk nokta koyuda seçilsin
            for (int i = 0; i < y.Count && i < o.Hucreler.Length; i++)
            {
                var h = o.Hucreler[i]; bool bos = h.Metin == "";
                var f = h.Kalin || sec && i == 0 ? Tema.YaziKalin(Tema.Pt.Govde) : Tema.Yazi(Tema.Pt.Govde);
                var renk = bos || !Enabled ? Renk.Yazi3 : h.Renk ?? (i == 0 && !o.Soluk ? Renk.Yazi : Renk.Yazi2);
                Tema.YaziCiz(g, bos ? "—" : h.Metin, f, renk, new RectangleF(b.X + y[i].X, b.Y, y[i].Width, b.Height), sutunlar[i].oran < 0 && !bos ? StringAlignment.Far : StringAlignment.Near);
            }
        }
    }

    /// <summary>Pencere içi sekmeler ("Durum | Yapılan işlemler | …"): seçili olan açık mavi zeminli.</summary>
    class SekmeSeridi : Panel
    {
        readonly List<Hap> haplar = new List<Hap>(); int secili;
        public event Action Degisti;
        public SekmeSeridi(params string[] adlar)
        {
            BackColor = Renk.Zemin;
            for (int i = 0; i < adlar.Length; i++)
            {
                int n = i; var h = new Hap(adlar[i]) { Secili = i == 0, TabIndex = i }; h.Click += (s, e) => Secili = n;
                haplar.Add(h); Controls.Add(h);
            }
            Diz();
        }
        void Diz() { int x = 0; foreach (var h in haplar) { h.Boyutla(); h.Location = new Point(x, 0); x += h.Width + Tema.S(4); } Size = new Size(x, haplar[0].Height); }
        public int Secili { get => secili; set { if (secili == value) return; secili = value; for (int i = 0; i < haplar.Count; i++) haplar[i].Secili = i == value; Degisti?.Invoke(); } }
        public void Sayi(int i, string s) { if (haplar[i].Sayi == s) return; haplar[i].Sayi = s; Diz(); }
    }
}
