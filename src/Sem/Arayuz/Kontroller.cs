using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Sem.Arayuz
{
    public enum ButonTuru { Birincil, Ikincil, Sade, Tehlike, Basari, Uyari }

    /// <summary>
    /// Düğme: 32 px yükseklik, 7 px köşe, 16 px ikon + 13 px yazı aynı orta çizgide.
    /// Birincil (vurgu dolgu), Ikincil (gri #F4F4F6 zemin), Sade (zeminsiz, üzerine gelince gri), Tehlike/Basari/Uyari (renkli dolgu).
    /// </summary>
    public class Buton : Control
    {
        public string Ikon { get; set; } = "";
        ButonTuru tur = ButonTuru.Ikincil;
        public ButonTuru Tur { get => tur; set { tur = value; Invalidate(); } }
        public float Yaricap { get; set; } = Olcu.Yaricap;
        public bool Dikey { get; set; }  // ikon üstte, yazı altta (eski işlem çubuğu)
        /// <summary>Seçili (aç/kapa düğmesi, ör. araç çubuğundaki görünüm): beyaz zemin, ince kenar.</summary>
        public bool Secili { get => secili; set { secili = value; Invalidate(); } }
        bool uzerinde, basili, secili, yaziAtandi;

        /// <summary>true ise tıklamak yetmez; düğme dolana kadar basılı tutulunca <see cref="Onaylandi"/> çalışır.</summary>
        public bool BasiliTut { get; set; }
        public int TutSuresiMs { get; set; } = 900;
        public event EventHandler Onaylandi, KisaBasildi;
        float ilerleme; bool tamamlandi; DateTime tutBaslangic;
        Timer tutZaman;

        public Buton(string metin, string ikon = "", ButonTuru tur = ButonTuru.Ikincil)
        {
            Text = metin; Ikon = ikon ?? ""; this.tur = tur;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            base.Font = Tema.Yazi(Tema.Pt.Govde);
            Cursor = Cursors.Hand;
            Height = Tema.S(Olcu.Buton);
            Margin = Tema.Pd(4, 4, 4, 4);
            BoyutAyarla();
        }

        /// <summary>Yazı tipi atanmadıysa: dolgulu düğmede yarı kalın, diğerlerinde normal 13 px.</summary>
        public override Font Font { get => yaziAtandi ? base.Font : Dolgulu ? Tema.YaziKalin(Tema.Pt.Govde) : Tema.Yazi(Tema.Pt.Govde); set { yaziAtandi = true; base.Font = value; } }
        bool Dolgulu => tur != ButonTuru.Ikincil && tur != ButonTuru.Sade;

        int dogal; // yazının kesilmediği en küçük genişlik

        public void BoyutAyarla()
        {
            using (var g = CreateGraphics())
            {
                var w = Tema.Olc(g, Text, Font);
                if (Dikey) { dogal = Math.Max(Tema.S(60), (int)w + Tema.S(14)); Width = dogal; Height = Tema.S(62); }
                else if (Text == "") { dogal = 0; Width = Math.Max(Height, Tema.S(Olcu.Buton)); }
                else { dogal = (int)Math.Ceiling(w) + Tema.S(Ikon != "" ? 24 + 22 : 28); Width = dogal; }
            }
        }

        // Yazılı düğme hiçbir yerde yazısından dar olamaz (yazı kesilmesin)
        protected override void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified)
        {
            if (!Dikey && Text != "" && dogal > 0 && width < dogal) width = dogal;
            base.SetBoundsCore(x, y, width, height, specified);
        }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { uzerinde = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { uzerinde = basili = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            basili = true; Invalidate();
            if (BasiliTut && Enabled && e.Button == MouseButtons.Left) TutBaslat();
            base.OnMouseDown(e);
        }

        /// <summary>Basılı tutma süresini başlatır (fare ve klavye ortak).</summary>
        void TutBaslat()
        {
            tamamlandi = false; tutBaslangic = DateTime.Now;
            if (tutZaman == null) { tutZaman = new Timer { Interval = 15 }; tutZaman.Tick += (s, a) => TutAdim(); Disposed += (s, a) => tutZaman.Dispose(); }
            tutZaman.Start();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            bool kisa = BasiliTut && !tamamlandi && basili && (DateTime.Now - tutBaslangic).TotalMilliseconds < 350;
            basili = false; Invalidate(); base.OnMouseUp(e);
            if (kisa) KisaBasildi?.Invoke(this, EventArgs.Empty);
        }

        void TutAdim()
        {
            if (basili && !tamamlandi)
            {
                ilerleme = (float)Math.Min(1, (DateTime.Now - tutBaslangic).TotalMilliseconds / TutSuresiMs);
                if (ilerleme >= 1) { tamamlandi = true; basili = false; Onaylandi?.Invoke(this, EventArgs.Empty); }
            }
            else
            {
                ilerleme -= tamamlandi ? 0.05f : 0.12f;
                if (ilerleme <= 0) { ilerleme = 0; tutZaman.Stop(); }
            }
            Invalidate();
        }

        protected override void OnClick(EventArgs e) { if (!BasiliTut) base.OnClick(e); }
        // Klavye: BasiliTut düğmede Space/Enter basılı tutulunca da fareyle aynı onay çalışır
        Keys tutTusu = Keys.None;
        protected override bool IsInputKey(Keys keyData) => (BasiliTut && keyData == Keys.Enter) || base.IsInputKey(keyData);
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                if (!BasiliTut) OnClick(EventArgs.Empty);
                else if (tutTusu == Keys.None && Enabled) { tutTusu = e.KeyCode; basili = true; Invalidate(); TutBaslat(); } // tekrar eden KeyDown'lar yok sayılır
            }
            base.OnKeyDown(e);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (tutTusu == Keys.None || e.KeyCode != tutTusu) { base.OnKeyUp(e); return; }
            tutTusu = Keys.None;
            bool kisa = !tamamlandi && basili && (DateTime.Now - tutBaslangic).TotalMilliseconds < 350;
            basili = false; Invalidate(); base.OnKeyUp(e);
            if (kisa) KisaBasildi?.Invoke(this, EventArgs.Empty);
        }

        // Tuş basılıyken odak giderse (KeyUp başka denetime gider) basılı tutma bırakılır
        protected override void OnLostFocus(EventArgs e)
        {
            if (tutTusu != Keys.None) { tutTusu = Keys.None; basili = false; Invalidate(); }
            base.OnLostFocus(e);
        }

        (Color dolgu, Color yazi, Color? cizgi) Renkler()
        {
            Color ana;
            switch (tur)
            {
                case ButonTuru.Birincil: ana = Renk.Mavi; break;
                case ButonTuru.Tehlike: ana = Renk.Hata; break;
                case ButonTuru.Basari: ana = Renk.Yesil; break;
                case ButonTuru.Uyari: ana = Renk.Turuncu; break;
                default: ana = Color.Empty; break;
            }
            if (!Enabled) return (tur == ButonTuru.Sade ? Color.Transparent : Renk.Alan, Renk.Yazi3, null);
            if (ana != Color.Empty)
            {
                var d = basili ? Renk.Karistir(ana, Color.Black, 0.16) : uzerinde ? Renk.Karistir(ana, Color.Black, 0.07) : ana;
                return (d, Color.White, null);
            }
            if (secili) return (Renk.Yuzey, Renk.Yazi, Renk.CizgiKoyu);
            if (tur == ButonTuru.Sade)
                return (basili ? Renk.SeciliSaydam : uzerinde ? Renk.HoverSaydam : Color.Transparent, Renk.Yazi, null);
            return (basili ? Color.FromArgb(0xE4, 0xE4, 0xE7) : uzerinde ? Color.FromArgb(0xEC, 0xEC, 0xEE) : Renk.Alan, Renk.Yazi, null);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            var (dolgu, yazi, cizgi) = Renkler();
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var p = Tema.Yuvarlak(r, Tema.S(Yaricap)))
            {
                if (dolgu.A > 0) using (var b = new SolidBrush(dolgu)) g.FillPath(b, p);
                if (cizgi != null) using (var pen = new Pen(cizgi.Value)) g.DrawPath(pen, p);
                if (Focused && ShowFocusCues) using (var pen = new Pen(Renk.Acik(Renk.Mavi, 140), Tema.S(2))) g.DrawPath(pen, p);
                if (ilerleme > 0)
                {
                    // Basılı tutma: düğme soldan sağa dolar
                    var eski = g.Clip; g.SetClip(p, CombineMode.Intersect);
                    var renk = ForeColorOzel != Color.Empty ? ForeColorOzel : Renk.Hata;
                    using (var b = new SolidBrush(Renk.Acik(renk, tamamlandi ? 70 : 46))) g.FillRectangle(b, r.X, r.Y, r.Width * ilerleme, r.Height);
                    g.Clip = eski;
                }
            }
            var ikonRenk = yazi;
            if ((tur == ButonTuru.Sade || tur == ButonTuru.Ikincil) && Enabled) ikonRenk = ForeColorOzel != Color.Empty ? ForeColorOzel : Text == "" ? Renk.Yazi2 : Renk.Yazi2;
            if (tur == ButonTuru.Sade && ForeColorOzel != Color.Empty && Enabled && Text != "" && (ForeColorOzel == Renk.Hata || ForeColorOzel == Renk.Turuncu || ForeColorOzel == Renk.Mavi)) yazi = ForeColorOzel; // Mavi: bağlantı görünümü
            var f = Font;
            if (Dikey)
            {
                Tema.Ikon(g, Ikon, new RectangleF(0, Tema.S(8), Width, Tema.S(26)), 18, ikonRenk);
                Tema.YaziCiz(g, Text, Tema.Yazi(Tema.Pt.Ikincil), Enabled ? yazi : Renk.Yazi3, new RectangleF(0, Tema.S(36), Width, Tema.S(20)), StringAlignment.Center);
                return;
            }
            if (Ikon != "" && Text != "")
            {
                // İkon + yazı grubunu ortala
                float yw = Tema.Olc(g, Text, f);
                float toplam = Tema.S(16 + 6) + yw;
                float x0 = Math.Max(Tema.S(10), (Width - toplam) / 2f);
                Tema.Ikon(g, Ikon, new RectangleF(x0, 0, Tema.S(16), Height), 16, ikonRenk);
                Tema.YaziCiz(g, Text, f, yazi, new RectangleF(x0 + Tema.S(22), 0, Width - x0 - Tema.S(22) - Tema.S(4), Height));
            }
            else if (Ikon != "") Tema.Ikon(g, Ikon, new RectangleF(0, 0, Width, Height), 16, ikonRenk);
            else Tema.YaziCiz(g, Text, f, yazi, new RectangleF(0, 0, Width, Height), StringAlignment.Center);
        }

        /// <summary>İkonun (Sade düğmede yazının da, kırmızı/turuncu ise) özel rengi; basılı tutmada dolgu rengi.</summary>
        public Color ForeColorOzel { get; set; } = Color.Empty;
    }

    /// <summary>Boş liste yerine görünen ortak boş durum (simge, başlık, açıklama).</summary>
    public class BosPanel : Control
    {
        readonly string ikon, baslik, alt;
        public BosPanel(string ikon, string baslik, string alt)
        {
            this.ikon = ikon; this.baslik = baslik; this.alt = alt;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Height = Tema.S(240);
        }
        protected override void OnPaint(PaintEventArgs e) => Tema.BosCiz(e.Graphics, ClientRectangle, ikon, baslik, alt);
    }

    /// <summary>
    /// Metin kutusu: 32 px, beyaz zemin, ince kenar, 7 px köşe; odakta vurgu kenarı.
    /// Ara=true: gri (#F4F4F6) zeminli, kenarsız, solda büyüteç ikonlu arama alanı. İpucu yazısı boşken görünür.
    /// </summary>
    /// <summary>Saat ve tarih kutularının yazım düzeltmesi (Osman 1.9.11): "1830" → 18:30, "830" → 08:30, "13122026" → 13.12.2026.</summary>
    public enum GirisBicimi { Otomatik, Yok, Saat, Tarih }

    public static class SaatTarih
    {
        /// <summary>Saati "HH:mm" biçimine çevirir. Ayırıcı nokta, virgül, boşluk ya da hiç olabilir. Geçersizse null.</summary>
        public static string Saat(string metin)
        {
            var s = (metin ?? "").Trim();
            if (s == "") return null;
            s = System.Text.RegularExpressions.Regex.Replace(s, @"[.,;\-\s]+", ":");
            int h, m;
            if (s.All(char.IsDigit))
            {
                if (s.Length <= 2) { h = int.Parse(s); m = 0; }
                else if (s.Length <= 4) { h = int.Parse(s.Substring(0, s.Length - 2)); m = int.Parse(s.Substring(s.Length - 2)); }
                else return null;
            }
            else
            {
                var p = s.Split(':');
                if (p.Length != 2 || p[0].Length < 1 || p[0].Length > 2 || p[1].Length < 1 || p[1].Length > 2 || !p[0].All(char.IsDigit) || !p[1].All(char.IsDigit)) return null;
                h = int.Parse(p[0]); m = int.Parse(p[1]);
                if (p[1].Length == 1) m *= 10; // "18:3" → 18:30
            }
            if (h < 0 || h > 23 || m < 0 || m > 59) return null;
            return h.ToString("00") + ":" + m.ToString("00");
        }

        /// <summary>Tarihi "gg.aa.yyyy" biçimine çevirir. Ayırıcı / - boşluk ya da hiç olabilir; yıl 2 haneli olabilir. Geçersizse null.</summary>
        public static string Tarih(string metin)
        {
            var s = (metin ?? "").Trim();
            if (s == "") return null;
            s = System.Text.RegularExpressions.Regex.Replace(s, @"[/,\-\s]+", ".").Trim('.');
            string g, a, y;
            if (s.All(char.IsDigit))
            {
                if (s.Length == 8) { g = s.Substring(0, 2); a = s.Substring(2, 2); y = s.Substring(4); }
                else if (s.Length == 6) { g = s.Substring(0, 2); a = s.Substring(2, 2); y = s.Substring(4); }
                else return null;
            }
            else
            {
                var p = s.Split('.');
                if (p.Length != 3 || p.Any(x => x == "" || !x.All(char.IsDigit))) return null;
                g = p[0]; a = p[1]; y = p[2];
            }
            if (g.Length > 2 || a.Length > 2 || (y.Length != 2 && y.Length != 4)) return null;
            int gun = int.Parse(g), ay = int.Parse(a), yil = int.Parse(y);
            if (y.Length == 2) yil += 2000;
            if (ay < 1 || ay > 12 || yil < 1900 || yil > 2100 || gun < 1 || gun > DateTime.DaysInMonth(yil, ay)) return null;
            return gun.ToString("00") + "." + ay.ToString("00") + "." + yil;
        }
    }

    public class Giris : UserControl
    {
        public readonly TextBox Kutu;
        readonly Label ipucuYazi;
        string ipucu = "";
        bool ara;
        public string Ipucu { get => ipucu; set { ipucu = value ?? ""; ipucuYazi.Text = ipucu; IpucuGoster(); } }
        /// <summary>Arama alanı görünümü (araç çubuğu).</summary>
        public bool Ara { get => ara; set { ara = value; Kutu.BackColor = ara ? Renk.Alan : Renk.Yuzey; ipucuYazi.BackColor = Kutu.BackColor; PerformLayout(); Invalidate(); } }

        /// <summary>
        /// Saat/tarih kutusu: yazarken ayırıcı kendiliğinden gelir ("18" → "18:", "1312" → "13.12."), kutudan çıkınca
        /// yazım düzeltilir ("830" → "08:30"). Otomatik: ilk değeri ya da ipucu saat/tarih gibi görünen kutular.
        /// </summary>
        public GirisBicimi Bicim = GirisBicimi.Otomatik;
        GirisBicimi bicim = GirisBicimi.Yok;
        int oncekiUzunluk;

        bool bicimBelli;

        void BicimBelirle()
        {
            bicimBelli = true;
            if (Bicim != GirisBicimi.Otomatik) { bicim = Bicim; return; }
            var o = Kutu.Text.Trim() != "" ? Kutu.Text.Trim() : ipucu.Trim();
            if (System.Text.RegularExpressions.Regex.IsMatch(o, @"^\d{1,2}:\d{2}$")) bicim = GirisBicimi.Saat;
            else if (System.Text.RegularExpressions.Regex.IsMatch(o, @"^\d{2}\.\d{2}\.\d{4}$") || o.Equals("gg.aa.yyyy", StringComparison.OrdinalIgnoreCase)) bicim = GirisBicimi.Tarih;
            else bicim = GirisBicimi.Yok;
            oncekiUzunluk = Kutu.TextLength;
        }

        void YazarkenBicimle()
        {
            int n = Kutu.TextLength; bool eklendi = n > oncekiUzunluk; oncekiUzunluk = n;
            if (bicim == GirisBicimi.Yok || !eklendi || Kutu.SelectionStart != n) return;
            var t = Kutu.Text; string ek = null;
            if (bicim == GirisBicimi.Saat && System.Text.RegularExpressions.Regex.IsMatch(t, @"^\d{2}$") && int.Parse(t) <= 23) ek = ":";
            else if (bicim == GirisBicimi.Tarih && (System.Text.RegularExpressions.Regex.IsMatch(t, @"^\d{2}$") || System.Text.RegularExpressions.Regex.IsMatch(t, @"^\d{1,2}\.\d{2}$"))) ek = ".";
            if (ek == null || (Kutu.MaxLength > 0 && n + 1 > Kutu.MaxLength)) return;
            Kutu.AppendText(ek); oncekiUzunluk = Kutu.TextLength;
        }

        void CikinceBicimle()
        {
            if (bicim == GirisBicimi.Yok || Kutu.Text.Trim() == "") return;
            var d = bicim == GirisBicimi.Saat ? SaatTarih.Saat(Kutu.Text) : SaatTarih.Tarih(Kutu.Text);
            if (d != null && d != Kutu.Text) Kutu.Text = d;
        }

        public Giris(bool sifre = false, bool cokSatir = false)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Kutu = new TextBox
            {
                BorderStyle = BorderStyle.None, Font = Tema.Yazi(Tema.Pt.Govde), BackColor = Renk.Yuzey, ForeColor = Renk.Yazi,
                UseSystemPasswordChar = sifre, Multiline = cokSatir, AcceptsReturn = cokSatir, ScrollBars = ScrollBars.None
            };
            ipucuYazi = new Label { AutoSize = false, Font = Kutu.Font, ForeColor = Renk.Yazi3, BackColor = Renk.Yuzey, UseMnemonic = false, Cursor = Cursors.IBeam };
            ipucuYazi.Click += (s, e) => Kutu.Focus();
            Controls.Add(ipucuYazi); Controls.Add(Kutu); ipucuYazi.BringToFront();
            Height = cokSatir ? Tema.S(120) : Tema.S(Olcu.Buton);
            Kutu.GotFocus += (s, e) => { IpucuGoster(); Invalidate(); };
            Kutu.LostFocus += (s, e) => { IpucuGoster(); Invalidate(); };
            Kutu.TextChanged += (s, e) => IpucuGoster();
            Kutu.HandleCreated += (s, e) => IpucuGoster();
            Kutu.Enter += (s, e) => { if (!bicimBelli) BicimBelirle(); }; // ilk değer kurucudan sonra verilir: odakta bakılır
            Kutu.TextChanged += (s, e) => YazarkenBicimle();
            Kutu.Leave += (s, e) => CikinceBicimle();
            // Ayırıcı kendiliğinden geldiyse kullanıcının yazdığı ikinci ayırıcı yutulur ("18" + ":" → "18:", "18::" olmaz)
            Kutu.KeyPress += (s, e) =>
            {
                if (bicim == GirisBicimi.Yok || ":.,".IndexOf(e.KeyChar) < 0 || Kutu.SelectionLength > 0 || Kutu.SelectionStart != Kutu.TextLength) return;
                var t = Kutu.Text; if (t.EndsWith(":") || t.EndsWith(".")) e.Handled = true;
            };
            Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) CikinceBicimle(); };
            Cursor = Cursors.IBeam;
            Click += (s, e) => Kutu.Focus();
            IpucuGoster();
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);

        // Windows'ta sistemin ipucu yazısı (EM_SETCUEBANNER; odaktayken de görünür, imleç üstünde kalır). Mono'da (önizleme) üstteki etiket.
        void IpucuGoster()
        {
            if (!Tema.Mono)
            {
                ipucuYazi.Visible = false;
                try { if (Kutu.IsHandleCreated) SendMessage(Kutu.Handle, 0x1501, (IntPtr)1, ipucu); } catch { }
                return;
            }
            ipucuYazi.Visible = ipucu != "" && Kutu.Text == "";
        }

        public override string Text { get => Kutu.Text; set => Kutu.Text = value; }
        public new event EventHandler TextChanged { add => Kutu.TextChanged += value; remove => Kutu.TextChanged -= value; }
        public new void Focus() => Kutu.Focus();

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int px = Tema.S(ara ? 30 : 10);
            if (Kutu.Multiline) Kutu.SetBounds(Tema.S(10), Tema.S(8), Width - Tema.S(16), Height - Tema.S(16));
            else
            {
                // TextBox yazısı da optik ortaya: satır yüksekliği yerine büyük harf ortası alanın ortasında
                int h = Kutu.PreferredHeight, y = (Height - h) / 2;
                using (var g = CreateGraphics()) y = (int)Tema.OptikUst(g, Kutu.Font, Height / 2f).ust;
                Kutu.SetBounds(px, Math.Max(1, y), Width - px - Tema.S(8), h);
            }
            ipucuYazi.SetBounds(Kutu.Left, Kutu.Top, Kutu.Width, Kutu.Multiline ? Tema.S(22) : Kutu.Height);
            ipucuYazi.Padding = new Padding(Kutu.Multiline ? 0 : 1, 0, 0, 0);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            bool odak = Kutu.Focused;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            if (ara)
            {
                Tema.Doldur(g, r, Tema.S(Olcu.Yaricap), Renk.Alan, odak ? Renk.Mavi : (Color?)null);
                Tema.Ikon(g, Ik.Ara, new RectangleF(Tema.S(9), 0, Tema.S(14), Height), 14, Renk.Yazi3);
                return;
            }
            using (var p = Tema.Yuvarlak(r, Tema.S(Olcu.Yaricap)))
            {
                using (var b = new SolidBrush(Renk.Yuzey)) g.FillPath(b, p);
                using (var pen = new Pen(odak ? Renk.Mavi : Renk.CizgiKoyu, odak ? Tema.S(1.5f) : 1)) g.DrawPath(pen, p);
            }
        }
    }

    /// <summary>macOS tarzı aç/kapa anahtarı (34×20, açıkken vurgu rengi), solunda başlık ve isteğe bağlı açıklama.</summary>
    public class Anahtar : Control
    {
        bool acik;
        public string Aciklama { get; set; } = "";
        public event EventHandler Degisti;
        public bool Acik { get => acik; set { if (acik != value) { acik = value; Invalidate(); Degisti?.Invoke(this, EventArgs.Empty); } } }

        public Anahtar(string baslik, string aciklama = "")
        {
            Text = baslik; Aciklama = aciklama ?? "";
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Cursor = Cursors.Hand;
            Height = Tema.S(Aciklama == "" ? 36 : 50);
        }

        protected override void OnClick(EventArgs e) { if (Enabled) Acik = !Acik; base.OnClick(e); }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space) { OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyUp(e);
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        /// <summary>Açıklama tek satıra sığmıyorsa satır iki satırlık açıklama kadar uzar (yazı anahtarın altına girmez).</summary>
        int AciklamaYuksekligi(Graphics g, int yaziG) =>
            (int)Math.Ceiling(g.MeasureString(Aciklama, Tema.Yazi(Tema.Pt.Ikincil), Math.Max(10, yaziG)).Height);
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Aciklama == "" || Width < Tema.S(80) || !IsHandleCreated && Parent == null) return;
            using (var g = CreateGraphics())
            {
                int ah = AciklamaYuksekligi(g, Width - Tema.S(46)), tek = (int)Math.Ceiling(g.MeasureString("Ag", Tema.Yazi(Tema.Pt.Ikincil)).Height);
                int gerek = ah > tek * 1.5 ? Tema.S(30) + ah + Tema.S(10) : 0;
                if (gerek > Height) Height = gerek;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            int w = Tema.S(34), h = Tema.S(20);
            var r = new RectangleF(Width - w - 1, (Height - h) / 2f, w, h);
            Tema.Doldur(g, r, h / 2f, !Enabled ? Renk.Alan : acik ? Renk.Mavi : Color.FromArgb(0xDE, 0xDE, 0xE2));
            float d = h - Tema.S(4);
            var top = new RectangleF(acik ? r.Right - d - Tema.S(2) : r.X + Tema.S(2), r.Y + Tema.S(2), d, d);
            using (var b = new SolidBrush(Color.FromArgb(18, 0, 0, 0))) g.FillEllipse(b, top.X, top.Y + 0.6f, top.Width, top.Height);
            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, top);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, ClientRectangle);
            int yaziG = Width - w - Tema.S(12);
            if (Aciklama == "")
                Tema.YaziCiz(g, Text, Tema.Yazi(Tema.Pt.Govde), Enabled ? Renk.Yazi : Renk.Yazi3, new RectangleF(0, 0, yaziG, Height));
            else
            {
                int ah = AciklamaYuksekligi(g, yaziG);
                float ust = (Height - Tema.S(20) - ah) / 2f;
                if (ah > Tema.S(22))
                {
                    Tema.YaziCiz(g, Text, Tema.Yazi(Tema.Pt.Govde), Enabled ? Renk.Yazi : Renk.Yazi3, new RectangleF(0, ust, yaziG, Tema.S(20)));
                    Tema.YaziCiz(g, Aciklama, Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(0, ust + Tema.S(20), yaziG, ah + Tema.S(2)), StringAlignment.Near, StringAlignment.Near, false);
                    return;
                }
                float ort = Height / 2f;
                Tema.YaziCiz(g, Text, Tema.Yazi(Tema.Pt.Govde), Enabled ? Renk.Yazi : Renk.Yazi3, new RectangleF(0, ort - Tema.S(19), yaziG, Tema.S(20)));
                Tema.YaziCiz(g, Aciklama, Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(0, ort + Tema.S(1), yaziG, Tema.S(18)));
            }
        }
    }

    /// <summary>Ayar grubunda satır (B03): solda başlık ve açıklama, sağda küçük ikincil düğme ("Düzenle") ya da verilen denetim (saat alanı, seçici).</summary>
    public class AyarSatiri : Control
    {
        public readonly Control Sag;
        public Buton Dugme => Sag as Buton;
        public string Aciklama { get; set; } = "";
        public event Action Tik;
        public AyarSatiri(string baslik, string aciklama, string dugme, string ikon = "")
        {
            Text = baslik; Aciklama = aciklama ?? "";
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Height = Tema.S(Aciklama == "" ? 44 : 56);
            var d = new Buton(dugme, ikon, ButonTuru.Ikincil) { Height = Tema.S(Olcu.ButonKucuk) };
            d.BoyutAyarla();
            d.Click += (s, e) => Tik?.Invoke();
            Sag = d;
            Controls.Add(Sag);
        }
        public AyarSatiri(string baslik, string aciklama, Control sag)
        {
            Text = baslik; Aciklama = aciklama ?? "";
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Height = Math.Max(Tema.S(Aciklama == "" ? 44 : 56), sag.Height + Tema.S(12));
            Sag = sag; Controls.Add(Sag);
        }
        protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); if (Sag != null) Sag.Location = new Point(Width - Sag.Width, (Height - Sag.Height) / 2); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            int yaziG = Width - (Sag?.Width ?? 0) - Tema.S(12);
            if (Aciklama == "") Tema.YaziCiz(g, Text, Tema.Yazi(Tema.Pt.Govde), Renk.Yazi, new RectangleF(0, 0, yaziG, Height));
            else
            {
                float ort = Height / 2f;
                Tema.YaziCiz(g, Text, Tema.Yazi(Tema.Pt.Govde), Renk.Yazi, new RectangleF(0, ort - Tema.S(19), yaziG, Tema.S(20)));
                Tema.YaziCiz(g, Aciklama, Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(0, ort + Tema.S(1), yaziG, Tema.S(18)));
            }
        }
    }

    /// <summary>[ − ] 15 [ + ] sayı seçici.</summary>
    public class Adim : Control
    {
        int deger, min, max;
        public string Birim { get; set; } = "";
        public int Deger { get => deger; set { deger = Math.Max(min, Math.Min(max, value)); Invalidate(); } }

        public Adim(int min, int max, int deger, string birim = "")
        {
            this.min = min; this.max = max; Deger = deger; Birim = birim;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Size = Tema.S(132, Olcu.Buton);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.X < Height) Deger--; else if (e.X > Width - Height) Deger++;
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            Tema.Doldur(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Tema.S(Olcu.Yaricap), Renk.Yuzey, Renk.CizgiKoyu);
            Tema.Ikon(g, Ik.Eksi, new RectangleF(0, 0, Height, Height), 14, deger > min ? Renk.Yazi : Renk.Yazi3);
            Tema.Ikon(g, Ik.Ekle, new RectangleF(Width - Height, 0, Height, Height), 14, deger < max ? Renk.Yazi : Renk.Yazi3);
            Tema.YaziCiz(g, deger + (Birim == "" ? "" : " " + Birim), Tema.YaziKalin(Tema.Pt.Govde), Renk.Yazi, new RectangleF(Height, 0, Width - Height * 2, Height), StringAlignment.Center);
        }
    }

    /// <summary>Beyaz, ince kenarlı, yuvarlak köşeli kart panel. Cizgisiz=true: yüzen yüzey (tek yumuşak gölge).</summary>
    public class KartPanel : Panel
    {
        public float Yaricap = Olcu.KartYaricap;
        public Color Dolgu = Renk.Yuzey;
        public bool Golge = true;
        public bool Cizgisiz;
        /// <summary>Başka kontrollerin üstünde yüzen panellerde köşeler dışarıda kalan alan kesilir (gri kare köşe görünmesin).</summary>
        public bool Kirp { get => kirp; set { kirp = value; BolgeAyarla(); } }
        bool kirp;

        public KartPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using (var b = new SolidBrush(Parent?.BackColor ?? Renk.Zemin)) e.Graphics.FillRectangle(b, ClientRectangle);
            Tema.Kaliteli(e.Graphics);
            if (Cizgisiz) Tema.YuzenKart(e.Graphics, new RectangleF(Tema.S(5), Tema.S(2), Width - Tema.S(10), Height - Tema.S(10)), Tema.S(Yaricap), Dolgu, 0);
            else Tema.Kart(e.Graphics, new Rectangle(0, 0, Width - 1, Height - Tema.S(Golge ? 2 : 1)), Tema.S(Yaricap), Dolgu, Renk.Cizgi, Golge);
        }

        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); BolgeAyarla(); }

        void BolgeAyarla()
        {
            if (!kirp || Width <= 0 || Height <= 0) return;
            var r = Cizgisiz ? new RectangleF(Tema.S(5), Tema.S(2), Width - Tema.S(10), Height - Tema.S(10)) : new RectangleF(0, 0, Width, Height - Tema.S(Golge ? 1 : 0));
            if (Cizgisiz) r = RectangleF.Inflate(r, Tema.S(4), Tema.S(3)); r.Height += Cizgisiz ? Tema.S(3) : 0; // gölgenin bir kısmı kalsın
            using (var yol = Tema.Yuvarlak(r, Tema.S(Yaricap) + Tema.S(3)))
            {
                var eski = Region; Region = new Region(yol); eski?.Dispose();
            }
        }
    }

    /// <summary>Basit etiket üretici.</summary>
    public static class Yazi
    {
        public static Label Etiket(string metin, float boyut = Tema.Pt.Govde, bool kalin = false, Color? renk = null, bool otomatik = true) => new Label
        {
            Text = metin, Font = kalin ? Tema.YaziKalin(boyut) : Tema.Yazi(boyut), ForeColor = renk ?? Renk.Yazi,
            AutoSize = otomatik, BackColor = Color.Transparent, UseMnemonic = false
        };

        /// <summary>Küçük bölüm etiketi: 11 px, yarı kalın, üçüncül renk (ör. "Merkez", "İşlemler").</summary>
        public static Label Bolum(string metin, Color? renk = null) => Etiket(metin, Tema.Pt.Etiket, true, renk ?? Renk.Yazi3);

        /// <summary>Eski ad: <see cref="Bolum"/> ile aynı (artık büyük harfe çevrilmez).</summary>
        public static Label UstBaslik(string metin, Color? renk = null) => Bolum(metin, renk);
    }

    /// <summary>
    /// Kenarlıksız, yuvarlak köşeli pencere: 52 px başlık şeridi (başlık 15 px yarı kalın, yanında gri AltBaslik, sağda kapat),
    /// altında ince çizgi; içerik <see cref="Icerik"/> panelinde (üstten 64 px). Başlıktan tutup taşınır.
    /// Diyalogların, uyarıların ve kurulum penceresinin temeli.
    /// </summary>
    public class ModernForm : Form
    {
        public readonly Panel Icerik;
        protected readonly Buton KapatDugmesi;
        readonly string baslik;
        readonly bool baslikVar;
        string altBaslik = "";
        /// <summary>Başlığın yanındaki gri kısa bilgi (ör. "2 bilgisayar").</summary>
        public string AltBaslik { get => altBaslik; set { altBaslik = value ?? ""; Invalidate(new Rectangle(0, 0, Width, BaslikYuksekligi)); } }
        /// <summary>Başlık şeridinin yüksekliği.</summary>
        public static int BaslikYuksekligi => Tema.S(44);

        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);

        static Icon uygulamaIkonu;
        static bool ikonArandi;
        /// <summary>Uygulama ikonu tek kez okunur ve tüm pencerelerde paylaşılır (ikon sızıntısını önler).</summary>
        public static Icon UygulamaIkonu
        {
            get
            {
                if (!ikonArandi)
                {
                    ikonArandi = true;
                    try { uygulamaIkonu = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
                }
                return uygulamaIkonu;
            }
        }

        public ModernForm(string baslik, int genislik, int yukseklik, bool kapatilabilir = true)
        {
            this.baslik = baslik; baslikVar = baslik != null;
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterParent;
            BackColor = Renk.Zemin; ShowInTaskbar = false; KeyPreview = true;
            Font = Tema.Yazi(Tema.Pt.Govde);
            // Başlıklı pencerelerde içerik ölçüsünü koruyup yalnız dış payları azalt.
            ClientSize = baslikVar ? Tema.S(genislik - 16, yukseklik - 18) : Tema.S(genislik, yukseklik);
            DoubleBuffered = true;
            if (UygulamaIkonu != null) Icon = UygulamaIkonu;
            Text = baslik ?? "Sem Ajan";

            Icerik = new Panel { BackColor = Renk.Zemin, Location = Tema.P(16, baslikVar ? 56 : 16) };
            Icerik.Size = new Size(ClientSize.Width - 2 * Icerik.Left, ClientSize.Height - Icerik.Top - Tema.S(16));
            Icerik.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(Icerik);

            if (kapatilabilir)
            {
                KapatDugmesi = new Buton("", Ik.Kapat, ButonTuru.Sade) { Size = Tema.S(28, 28), Location = new Point(ClientSize.Width - Tema.S(8 + 28), (BaslikYuksekligi - Tema.S(28)) / 2), Anchor = AnchorStyles.Top | AnchorStyles.Right, TabStop = false };
                KapatDugmesi.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
                Controls.Add(KapatDugmesi);
                KapatDugmesi.BringToFront();
            }
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape && kapatilabilir) { DialogResult = DialogResult.Cancel; Close(); } };
            MouseDown += (s, e) => { if (e.Button == MouseButtons.Left && e.Y < BaslikYuksekligi && !Gomulu) Tasi(); };
        }

        /// <summary>true ise pencere içeriğe göre kısaltılmaz.</summary>
        protected bool SabitBoyut;

        /// <summary>Pencereyi başka bir denetimin içine sayfa olarak yerleştirir (başlık, kenar ve kapat düğmesi olmadan).</summary>
        public bool Gomulu { get; private set; }
        public void Gom(Control kap)
        {
            Gomulu = true; SabitBoyut = true;
            TopLevel = false; FormBorderStyle = FormBorderStyle.None; Dock = DockStyle.Fill;
            if (KapatDugmesi != null) KapatDugmesi.Visible = false;
            kap.Controls.Add(this);
            Icerik.Anchor = AnchorStyles.None; Icerik.Dock = DockStyle.Fill; // çapa (anchor) Windows'ta tutamaç kurulurken içeriği yukarı kaydırıyordu
            Show();
            OnShown(EventArgs.Empty);
        }

        /// <summary>Diyalog sahibi her zaman en üstteki pencere olmalı: sayfa olarak gömülü bir form sahip verilirse
        /// Windows'ta diyalog arkada kalıp ana pencere kilitleniyordu (Raporlar "Kontrol et", Atlanan dosyalar).</summary>
        public static IWin32Window UstPencere(IWin32Window o)
        {
            if (o is Control c && !c.IsDisposed) { var t = c.TopLevelControl; if (t != null) return t; }
            return o;
        }
        public new DialogResult ShowDialog(IWin32Window sahip) => base.ShowDialog(UstPencere(sahip));

        /// <summary>Bu pencereden açılacak diyaloglar için sahip (sayfa olarak gömülüyse ana pencere).</summary>
        public IWin32Window Sahip => TopLevel ? this : (IWin32Window)(TopLevelControl ?? this);

        /// <summary>İçerik ile alttaki düğmeler arasındaki fazla boşluğu kaldırır; pencere içeriği kadar olur.</summary>
        protected override void OnLoad(EventArgs e)
        {
            if (!SabitBoyut)
            {
                int icerikAlt = 0, dugmeUst = int.MaxValue;
                foreach (Control c in Icerik.Controls)
                {
                    if ((c.Anchor & AnchorStyles.Bottom) != 0 && (c.Anchor & AnchorStyles.Top) == 0) { dugmeUst = Math.Min(dugmeUst, c.Top); continue; }
                    int alt = c.Bottom;
                    if (c is Label l && !l.AutoSize && l.Text != "")
                        using (var g = l.CreateGraphics()) alt = l.Top + Math.Min(l.Height, (int)Math.Ceiling(g.MeasureString(l.Text, l.Font, l.Width).Height) + Tema.S(4));
                    icerikAlt = Math.Max(icerikAlt, alt);
                }
                int fazla = dugmeUst == int.MaxValue ? 0 : dugmeUst - icerikAlt - Tema.S(16);
                if (fazla > 0) Height -= fazla;
            }
            base.OnLoad(e);
            Tema.Belir(this);
        }

        /// <summary>Önizleme için: OnLoad'daki boyut ayarını pencere gösterilmeden uygular.</summary>
        public void OnizlemeHazirla() { if (!IsHandleCreated) CreateHandle(); OnLoad(EventArgs.Empty); }

        protected void Tasi() { if (Environment.OSVersion.Platform == PlatformID.Win32NT) { ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); } }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; /* CS_DROPSHADOW */ return cp; }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // CS_DROPSHADOW yeterli. DWM çerçevesini istemci alanına taşımayın.
            if (TopLevel) Tema.KoseleriYuvarla(Handle);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }

        // Diyalog açıkken arkadaki pencere hafifçe kararır: hangi pencerenin önde olduğu her zaman belli olur
        Form karartma;
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr sonra, int x, int y, int cx, int cy, uint f);

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (Gomulu || !Modal || Tema.Mono) return;
            try
            {
                var sahip = Owner;
                if (sahip != null && !sahip.TopLevel) sahip = sahip.TopLevelControl as Form;
                if (sahip == null || !sahip.Visible || sahip.WindowState == FormWindowState.Minimized) return;
                karartma = new Form
                {
                    FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                    BackColor = Color.FromArgb(20, 24, 32), Opacity = 0.22, Bounds = sahip.Bounds, Enabled = false,
                };
                karartma.Show(sahip);
                SetWindowPos(karartma.Handle, Handle, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
                Activate();
                FormClosed += (s, a) => { try { karartma?.Close(); karartma?.Dispose(); karartma = null; } catch { } };
            }
            catch { }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics; Tema.Kaliteli(g);
            if (Gomulu) return;
            if (baslikVar)
            {
                int h = BaslikYuksekligi;
                var fb = Tema.YaziKalin(Tema.Pt.Baslik);
                float bw = Math.Min(Tema.Olc(g, baslik, fb), Width - Tema.S(110));
                Tema.YaziCiz(g, baslik, fb, Renk.Yazi, new RectangleF(Icerik.Left, 0, bw + Tema.S(4), h));
                if (altBaslik != "")
                    Tema.YaziCiz(g, altBaslik, Tema.Yazi(Tema.Pt.Ikincil + 0.4f), Renk.Yazi2, new RectangleF(Icerik.Left + bw + Tema.S(12), 0, Width - bw - Tema.S(80), h));
                Tema.Ayrac(g, Icerik.Left, Width - Icerik.Left, h);
            }
        }

        /// <summary>Alta sağa yaslı "Vazgeç / Tamam" düğmeleri ekler.</summary>
        protected Buton AltDugmeler(string tamamMetni = "Tamam", ButonTuru tur = ButonTuru.Birincil, string ikon = "")
        {
            var tamam = new Buton(tamamMetni, ikon, tur) { Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            var vazgec = new Buton("Vazgeç", "", ButonTuru.Ikincil) { Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            tamam.MinimumSize = new Size(Tema.S(96), 0); tamam.Width = Math.Max(tamam.Width, Tema.S(96));
            vazgec.Width = Math.Max(vazgec.Width, Tema.S(84));
            tamam.Location = new Point(Icerik.Width - tamam.Width, Icerik.Height - tamam.Height);
            vazgec.Location = new Point(tamam.Left - vazgec.Width - Tema.S(8), tamam.Top);
            vazgec.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Icerik.Controls.Add(tamam); Icerik.Controls.Add(vazgec); tamam.BringToFront(); vazgec.BringToFront();
            return tamam;
        }
    }

    /// <summary>
    /// Açılır menü (B01): 10 px köşe, tek yumuşak gölge, 30 px satırlar, küçük bölüm başlıkları, ayraçlar,
    /// sağda kısa ipucu ("basılı tut") ve alt menü (›). Üzerine gelinen satır vurgu rengiyle dolar. Dışına tıklanınca kapanır.
    /// </summary>
    public class AcilirMenu : Form
    {
        class Oge
        {
            public string Metin, Ikon, Ipucu = "", Bolum; public Action Tik; public Action<AcilirMenu> Alt;
            public bool Tehlike, Ayrac; public Rectangle Alan;
            public bool Secilebilir => !Ayrac && Bolum == null;
        }
        readonly List<Oge> ogeler = new List<Oge>();
        readonly Font yazi = Tema.Yazi(Tema.Pt.Govde);
        int uzerinde = -1;
        AcilirMenu altMenu, ustMenu; int altIndeks = -1;

        public AcilirMenu()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            TopMost = true; BackColor = Renk.Yuzey; DoubleBuffered = true; KeyPreview = true;
            Deactivate += (s, e) => BeginInvoke((Action)KapanmaDenetle);
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        }

        void KapanmaDenetle()
        {
            if (IsDisposed) return;
            // Alt menü açıldığında üst menü kapanmaz; ikisinin de dışına tıklanınca hepsi kapanır
            var aktif = ActiveForm;
            for (var m = altMenu; m != null; m = m.altMenu) if (aktif == m) return;
            if (ustMenu != null && aktif == ustMenu) { Close(); return; }
            var kok = this; while (kok.ustMenu != null) kok = kok.ustMenu;
            if (aktif == kok) return;
            kok.HepsiniKapat();
        }

        void HepsiniKapat() { altMenu?.HepsiniKapat(); if (!IsDisposed) Close(); }

        protected override CreateParams CreateParams
        {
            get { var c = base.CreateParams; c.ClassStyle |= 0x20000; /* CS_DROPSHADOW */ return c; }
        }

        public AcilirMenu Ekle(string metin, string ikon, Action tik, bool tehlike = false, string ipucu = "")
        { ogeler.Add(new Oge { Metin = metin, Ikon = ikon, Tik = tik, Tehlike = tehlike, Ipucu = ipucu ?? "" }); return this; }

        /// <summary>Küçük gri bölüm başlığı (ör. bilgisayar adı, "Zamanlama"). Önünde öğe varsa ayraç da eklenir.</summary>
        public AcilirMenu Bolum(string baslik)
        {
            if (ogeler.Count > 0 && !ogeler[ogeler.Count - 1].Ayrac) Ayrac();
            ogeler.Add(new Oge { Bolum = baslik }); return this;
        }

        /// <summary>Üzerine gelince yanda açılan alt menü.</summary>
        public AcilirMenu AltMenu(string metin, string ikon, Action<AcilirMenu> doldur)
        { ogeler.Add(new Oge { Metin = metin, Ikon = ikon, Alt = doldur }); return this; }

        public AcilirMenu Ayrac() { if (ogeler.Count > 0 && !ogeler[ogeler.Count - 1].Ayrac) ogeler.Add(new Oge { Ayrac = true }); return this; }

        /// <summary>Öğeleri yerleştirir ve menü boyutunu ayarlar (önizlemede de kullanılır).</summary>
        public void Yerlestir()
        {
            while (ogeler.Count > 0 && ogeler[ogeler.Count - 1].Ayrac) ogeler.RemoveAt(ogeler.Count - 1);
            int pad = Tema.S(5), satir = Tema.S(Olcu.Satir), ayrac = Tema.S(9), bolum = Tema.S(24), gen = 0, ipG = 0;
            var fb = Tema.YaziKalin(Tema.Pt.Etiket); var fi = Tema.Yazi(Tema.Pt.Etiket);
            using (var g = CreateGraphics())
                foreach (var o in ogeler)
                {
                    if (o.Secilebilir) gen = Math.Max(gen, (int)Math.Ceiling(Tema.Olc(g, o.Metin, yazi)));
                    else if (o.Bolum != null) gen = Math.Max(gen, (int)Math.Ceiling(Tema.Olc(g, o.Bolum, fb)) - Tema.S(26));
                    if (o.Ipucu != "") ipG = Math.Max(ipG, (int)Math.Ceiling(Tema.Olc(g, o.Ipucu, fi)) + Tema.S(20));
                    if (o.Alt != null) ipG = Math.Max(ipG, Tema.S(24));
                }
            int w = Math.Max(Tema.S(200), gen + ipG + Tema.S(10 + 16 + 10 + 14) + 2 * pad), y = pad;
            foreach (var o in ogeler)
            {
                int h = o.Ayrac ? ayrac : o.Bolum != null ? bolum : satir;
                o.Alan = new Rectangle(pad, y, w - 2 * pad, h); y += h;
            }
            ClientSize = new Size(w, y + pad);
            if (IsHandleCreated) dwmYuvarlak = Tema.KoseleriYuvarla(Handle);
        }

        /// <summary>Menüyü bir kontrolün üstünde (yukari) ya da altında gösterir.</summary>
        public void Goster(Control yanina, bool yukari)
        {
            Yerlestir();
            var p = yanina.PointToScreen(Point.Empty);
            var ekran = Screen.FromControl(yanina).WorkingArea;
            int x = Math.Min(p.X + yanina.Width - Width, ekran.Right - Width);
            int y = yukari ? p.Y - Height - Tema.S(6) : p.Y + yanina.Height + Tema.S(6);
            Location = new Point(Math.Max(ekran.Left, x), Math.Max(ekran.Top, Math.Min(y, ekran.Bottom - Height)));
            Tema.Belir(this, 90);
            Show((Form)(yanina.TopLevelControl ?? yanina.FindForm()));
        }

        /// <summary>Menüyü fare imlecinin olduğu yerde gösterir.</summary>
        public void ImlecteGoster(Control sahip)
        {
            Yerlestir();
            var p = Cursor.Position; var ekran = Screen.FromPoint(p).WorkingArea;
            Location = new Point(Math.Min(p.X, ekran.Right - Width), Math.Min(p.Y, ekran.Bottom - Height));
            Tema.Belir(this, 90);
            Show((Form)(sahip.TopLevelControl ?? sahip.FindForm()));
        }

        void AltAc(int i)
        {
            if (altIndeks == i && altMenu != null && !altMenu.IsDisposed) return;
            AltKapat();
            var o = ogeler[i];
            var m = new AcilirMenu { ustMenu = this };
            o.Alt(m);
            m.Yerlestir();
            var p = PointToScreen(new Point(Width - Tema.S(4), o.Alan.Y - Tema.S(5)));
            var ekran = Screen.FromPoint(p).WorkingArea;
            if (p.X + m.Width > ekran.Right) p.X = PointToScreen(Point.Empty).X - m.Width + Tema.S(4);
            m.Location = new Point(p.X, Math.Min(p.Y, ekran.Bottom - m.Height));
            m.FormClosed += (s, e) => { if (altMenu == m) { altMenu = null; altIndeks = -1; Invalidate(); } };
            altMenu = m; altIndeks = i;
            m.Show(this);
        }

        void AltKapat() { if (altMenu != null && !altMenu.IsDisposed) altMenu.Close(); altMenu = null; altIndeks = -1; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = ogeler.FindIndex(o => o.Secilebilir && o.Alan.Contains(e.Location));
            if (i != uzerinde)
            {
                uzerinde = i; Cursor = i >= 0 ? Cursors.Hand : Cursors.Default; Invalidate();
                if (i >= 0 && ogeler[i].Alt != null) AltAc(i); else if (i >= 0) AltKapat();
            }
        }

        protected override void OnMouseLeave(EventArgs e) { uzerinde = -1; Invalidate(); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            var o = ogeler.FirstOrDefault(x => x.Secilebilir && x.Alan.Contains(e.Location));
            if (o == null) return;
            if (o.Alt != null) { AltAc(ogeler.IndexOf(o)); return; }
            var kok = this; while (kok.ustMenu != null) kok = kok.ustMenu;
            var sahip = kok.Owner; // menü kapandıktan sonra çalışsın
            kok.HepsiniKapat();
            if (o.Tik == null) return;
            if (sahip != null && sahip.IsHandleCreated) sahip.BeginInvoke(o.Tik); else o.Tik();
        }

        /// <summary>Öğenin menüdeki alanı (önizleme, alt menü konumu).</summary>
        public Rectangle OgeAlani(int i) => i >= 0 && i < ogeler.Count ? ogeler[i].Alan : Rectangle.Empty;

        /// <summary>Önizleme: bir satırı üzerine gelinmiş gibi gösterir.</summary>
        public int OnizlemeUzerinde { set { uzerinde = value; } }

        protected override void OnPaint(PaintEventArgs e) => Ciz(e.Graphics);

        public void Ciz(Graphics g)
        {
            Tema.Kaliteli(g);
            g.Clear(Renk.Yuzey);
            for (int i = 0; i < ogeler.Count; i++)
            {
                var o = ogeler[i]; var r = o.Alan;
                if (o.Ayrac) { Tema.Ayrac(g, r.X + Tema.S(8), r.Right - Tema.S(8), r.Y + r.Height / 2); continue; }
                if (o.Bolum != null)
                {
                    Tema.YaziCiz(g, o.Bolum, Tema.YaziKalin(Tema.Pt.Etiket), Renk.Yazi3, new RectangleF(r.X + Tema.S(9), r.Y + Tema.S(2), r.Width - Tema.S(18), r.Height));
                    continue;
                }
                bool vurgu = i == uzerinde || i == altIndeks;
                if (vurgu) Tema.Doldur(g, r, Tema.S(6), o.Tehlike ? Renk.Hata : Renk.Mavi);
                var renk = vurgu ? Color.White : o.Tehlike ? Renk.Hata : Renk.Yazi;
                Tema.Ikon(g, o.Ikon, new RectangleF(r.X + Tema.S(9), r.Y, Tema.S(16), r.Height), 16, vurgu ? Color.White : o.Tehlike ? Renk.Hata : Renk.Yazi2);
                Tema.YaziCiz(g, o.Metin, yazi, renk, new RectangleF(r.X + Tema.S(35), r.Y, r.Width - Tema.S(40), r.Height));
                if (o.Ipucu != "")
                    Tema.YaziCiz(g, o.Ipucu, Tema.Yazi(Tema.Pt.Etiket), vurgu ? Color.FromArgb(220, 255, 255, 255) : Renk.Yazi3, new RectangleF(r.X, r.Y, r.Width - Tema.S(10), r.Height), StringAlignment.Far);
                if (o.Alt != null)
                    Tema.Ikon(g, Ik.Sag, new RectangleF(r.Right - Tema.S(22), r.Y, Tema.S(14), r.Height), 12, vurgu ? Color.White : Renk.Yazi3);
            }
            Tema.PencereKenari(g, Width, Height, dwmYuvarlak, Tema.S(Olcu.KartYaricap));
        }
        bool dwmYuvarlak;
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); dwmYuvarlak = Tema.KoseleriYuvarla(Handle); }
    }

    /// <summary>
    /// Saatin yanındaki simgenin menüsü (B09). Tepsi menüsünün öne gelme ve kapanma davranışı Windows'ta kalsın diye
    /// ContextMenuStrip'tir; görünümü AcilirMenu ile aynıdır: beyaz, 10 px köşe, 30 px satır, 16 px ikon, üzerine gelince vurgu dolgusu.
    /// Öğenin ikon adı Tag'de durur.
    /// </summary>
    public class TepsiMenusu : ContextMenuStrip
    {
        public TepsiMenusu()
        {
            Renderer = new Cizici(); ShowImageMargin = false; ShowCheckMargin = false;
            Padding = new Padding(Tema.S(5)); BackColor = Renk.Yuzey; Font = Tema.Yazi(Tema.Pt.Govde);
        }

        public ToolStripMenuItem Ekle(string metin, string ikon, EventHandler tik)
        {
            var o = new ToolStripMenuItem(metin, null, tik) { Tag = ikon ?? "", AutoSize = false, Height = Tema.S(Olcu.Satir), Margin = Padding.Empty, Padding = Padding.Empty };
            Items.Add(o); return o;
        }

        public ToolStripSeparator Ayrac()
        {
            var a = new ToolStripSeparator { AutoSize = false, Height = Tema.S(9), Margin = Padding.Empty };
            Items.Add(a); return a;
        }

        /// <summary>Görünen öğelerin hepsi aynı genişlikte: en uzun yazı + ikon + boşluklar (en az 200 px).</summary>
        protected override void OnOpening(System.ComponentModel.CancelEventArgs e)
        {
            int w = Tema.S(200);
            using (var g = CreateGraphics())
                foreach (ToolStripItem o in Items)
                    if (o is ToolStripMenuItem) w = Math.Max(w, (int)Math.Ceiling(Tema.Olc(g, o.Text, Font)) + Tema.S(35 + 18));
            foreach (ToolStripItem o in Items) o.Width = w;
            base.OnOpening(e);
        }

        bool dwmYuvarlak;
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); dwmYuvarlak = Tema.KoseleriYuvarla(Handle); }

        /// <summary>Bir menü satırını çizer (önizlemede de kullanılır).</summary>
        public static void OgeCiz(Graphics g, Rectangle r, string metin, string ikon, bool vurgu, bool etkin = true)
        {
            Tema.Kaliteli(g);
            if (vurgu && etkin) Tema.Doldur(g, r, Tema.S(6), Renk.Mavi);
            var renk = !etkin ? Renk.Yazi3 : vurgu ? Color.White : Renk.Yazi;
            if (!string.IsNullOrEmpty(ikon)) Tema.Ikon(g, ikon, new RectangleF(r.X + Tema.S(9), r.Y, Tema.S(16), r.Height), 16, !etkin ? Renk.Yazi3 : vurgu ? Color.White : Renk.Yazi2);
            Tema.YaziCiz(g, metin, Tema.Yazi(Tema.Pt.Govde), renk, new RectangleF(r.X + Tema.S(35), r.Y, r.Width - Tema.S(40), r.Height));
        }

        public static void AyracCiz(Graphics g, Rectangle r) => Tema.Ayrac(g, r.X + Tema.S(8), r.Right - Tema.S(8), r.Y + r.Height / 2);

        /// <summary>Kenar ve köşe: Windows 11'de sistemin yuvarlak köşesi, Windows 10'da düz ince kenar.</summary>
        public static void KenarCiz(Graphics g, int w, int h, bool yuvarlak) => Tema.PencereKenari(g, w, h, yuvarlak, Tema.S(Olcu.KartYaricap));

        class Cizici : ToolStripRenderer
        {
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => e.Graphics.Clear(Renk.Yuzey);
            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) =>
                KenarCiz(e.Graphics, e.ToolStrip.Width, e.ToolStrip.Height, (e.ToolStrip as TepsiMenusu)?.dwmYuvarlak ?? false);
            protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }
            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                var o = e.Item;
                OgeCiz(e.Graphics, new Rectangle(0, 0, o.Width, o.Height), o.Text, o.Tag as string, o.Selected, o.Enabled);
            }
            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { }
            protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e) { }
            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) => AyracCiz(e.Graphics, new Rectangle(0, 0, e.Item.Width, e.Item.Height));
        }
    }

    /// <summary>Gri, yuvarlak zeminde yan yana seçenekler (görünüm seçici, sekmeler). Seçili olan beyaz ve hafif gölgeli.</summary>
    public class Segmentli : Control
    {
        readonly List<(string metin, string ikon)> secenekler = new List<(string, string)>();
        int secili, uzerinde = -1;
        public event EventHandler Degisti;
        public int Secili { get => secili; set { if (secili != value) { secili = value; Invalidate(); Degisti?.Invoke(this, EventArgs.Empty); } } }
        /// <summary>Yalnız ikonlu seçenekte her bölmenin genişliği.</summary>
        public int IkonGenislik = 30;

        public Segmentli(params (string metin, string ikon)[] l)
        {
            secenekler.AddRange(l);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Cursor = Cursors.Hand; Height = Tema.S(28);
            Boyutla();
        }

        List<RectangleF> bolmeler; int bolmeYuk = -1, bolmeIkonG = -1;

        List<RectangleF> Bolmeler()
        {
            if (bolmeler != null && bolmeYuk == Height && bolmeIkonG == IkonGenislik) return bolmeler;
            var l = new List<RectangleF>(); float x = Tema.S(2);
            var f = Tema.Yazi(Tema.Pt.Govde);
            if (Tema.Mono)
            {
                using (var g = CreateGraphics())
                    foreach (var s in secenekler)
                    {
                        float w = s.metin == "" ? Tema.S(IkonGenislik) : Tema.Olc(g, s.metin, f) + Tema.S(s.ikon != "" ? 46 : 28);
                        l.Add(new RectangleF(x, Tema.S(2), w, Height - Tema.S(4))); x += w;
                    }
            }
            else
            {
                foreach (var s in secenekler)
                {
                    float w = s.metin == "" ? Tema.S(IkonGenislik)
                        : TextRenderer.MeasureText(s.metin, f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width + Tema.S(s.ikon != "" ? 46 : 28);
                    l.Add(new RectangleF(x, Tema.S(2), w, Height - Tema.S(4))); x += w;
                }
            }
            bolmeler = l; bolmeYuk = Height; bolmeIkonG = IkonGenislik;
            return l;
        }

        public void Boyutla() { var l = Bolmeler(); if (l.Count > 0) Width = (int)Math.Ceiling(l[l.Count - 1].Right) + Tema.S(2); }

        protected override void OnMouseMove(MouseEventArgs e) { int i = Bolmeler().FindIndex(r => r.Contains(e.Location)); if (i != uzerinde) { uzerinde = i; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { uzerinde = -1; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { int i = Bolmeler().FindIndex(r => r.Contains(e.Location)); if (i >= 0) Secili = i; base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            Tema.Doldur(g, new RectangleF(0, 0, Width, Height), Tema.S(Olcu.Yaricap), Renk.Alan);
            var l = Bolmeler();
            for (int i = 0; i < l.Count; i++)
            {
                var r = l[i]; var s = secenekler[i];
                if (i == secili)
                {
                    Tema.Doldur(g, new RectangleF(r.X, r.Y + 1, r.Width, r.Height), Tema.S(5), Color.FromArgb(22, 0, 0, 0));
                    Tema.Doldur(g, r, Tema.S(5), Renk.Yuzey);
                }
                else if (i == uzerinde) Tema.Doldur(g, r, Tema.S(5), Renk.HoverSaydam);
                var renk = i == secili ? Renk.Yazi : Renk.Yazi2;
                if (s.metin == "") Tema.Ikon(g, s.ikon, r, 16, renk);
                else if (s.ikon == "") Tema.YaziCiz(g, s.metin, Tema.Yazi(Tema.Pt.Govde), renk, r, StringAlignment.Center);
                else
                {
                    Tema.Ikon(g, s.ikon, new RectangleF(r.X + Tema.S(12), r.Y, Tema.S(16), r.Height), 16, renk);
                    Tema.YaziCiz(g, s.metin, Tema.Yazi(Tema.Pt.Govde), renk, new RectangleF(r.X + Tema.S(34), r.Y, r.Width - Tema.S(36), r.Height));
                }
            }
        }
    }

    /// <summary>
    /// Gri (#F4F4F6), 9 px köşeli kutuda alt alta işlem satırları (B00 denetçi "İşlemler", B07 tepsi paneli).
    /// Satır: 16 px ikon, 13 px yazı, sağda küçük ipucu ("basılı tut", "1 kontrol"). Tehlikeli satır kırmızı.
    /// basiliTut: satır dolana kadar basılı tutulunca çalışır; kısa basışta <see cref="KisaBasildi"/>.
    /// </summary>
    public class KutuListesi : Control
    {
        class Satir { public string Metin, Ikon, Ipucu; public Color? IpucuRenk; public Action Tik; public bool Tehlike, Tut, Etkin = true; public RectangleF Alan; }
        readonly List<Satir> satirlar = new List<Satir>();
        int uzerinde = -1, basili = -1; float ilerleme; DateTime tutBas; bool tamam;
        Timer tutZaman;
        public int SatirYuksekligi = 32;
        public event Action<string> KisaBasildi;

        public KutuListesi()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Height = Tema.S(8);
        }

        public KutuListesi Ekle(string metin, string ikon, Action tik, string ipucu = "", bool tehlike = false, bool basiliTut = false, Color? ipucuRenk = null)
        {
            satirlar.Add(new Satir { Metin = metin, Ikon = ikon, Tik = tik, Ipucu = ipucu ?? "", Tehlike = tehlike, Tut = basiliTut, IpucuRenk = ipucuRenk });
            Height = Tema.S(8) + satirlar.Count * Tema.S(SatirYuksekligi); Invalidate(); return this;
        }

        public void Temizle() { satirlar.Clear(); Height = Tema.S(8); Invalidate(); }
        /// <summary>Satırı etkin/edilgin yapar (sıra numarasıyla).</summary>
        public void Etkin(int i, bool etkin) { if (i >= 0 && i < satirlar.Count) { satirlar[i].Etkin = etkin; Invalidate(); } }

        RectangleF Alan(int i) => new RectangleF(Tema.S(4), Tema.S(4) + i * Tema.S(SatirYuksekligi), Width - Tema.S(8), Tema.S(SatirYuksekligi));
        int Bul(Point p) { for (int i = 0; i < satirlar.Count; i++) if (Alan(i).Contains(p) && satirlar[i].Etkin) return i; return -1; }

        protected override void OnMouseMove(MouseEventArgs e) { int i = Bul(e.Location); if (i != uzerinde) { uzerinde = i; Cursor = i >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { uzerinde = -1; basili = -1; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            basili = Bul(e.Location); tamam = false; tutBas = DateTime.Now; ilerleme = 0;
            if (basili >= 0 && satirlar[basili].Tut)
            {
                if (tutZaman == null) { tutZaman = new Timer { Interval = 15 }; tutZaman.Tick += (s, a) => TutAdim(); Disposed += (s, a) => tutZaman.Dispose(); }
                tutZaman.Start();
            }
            Invalidate();
        }
        void TutAdim()
        {
            if (basili < 0 || tamam) { ilerleme = Math.Max(0, ilerleme - 0.12f); if (ilerleme == 0) tutZaman.Stop(); Invalidate(); return; }
            ilerleme = (float)Math.Min(1, (DateTime.Now - tutBas).TotalMilliseconds / 900);
            if (ilerleme >= 1) { tamam = true; var s = satirlar[basili]; basili = -1; s.Tik?.Invoke(); }
            Invalidate();
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            int i = Bul(e.Location), b = basili; basili = -1; Invalidate();
            if (b < 0 || i != b) return;
            var s = satirlar[i];
            if (s.Tut) { if (!tamam) KisaBasildi?.Invoke(s.Metin); return; }
            s.Tik?.Invoke();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            Tema.Doldur(g, new RectangleF(0, 0, Width, Height), Tema.S(9), Renk.Alan);
            for (int i = 0; i < satirlar.Count; i++)
            {
                var s = satirlar[i]; var r = Alan(i);
                if (i == uzerinde) Tema.Doldur(g, r, Tema.S(6), basili == i ? Renk.SeciliSaydam : Renk.HoverSaydam);
                if (s.Tut && ilerleme > 0 && (basili == i || (tamam && uzerinde == i)))
                    Tema.Doldur(g, new RectangleF(r.X, r.Y, r.Width * ilerleme, r.Height), Tema.S(6), Renk.Acik(s.Tehlike ? Renk.Hata : Renk.Mavi, 40));
                var renk = !s.Etkin ? Renk.Yazi3 : s.Tehlike ? Renk.Hata : Renk.Yazi;
                Tema.Ikon(g, s.Ikon, new RectangleF(r.X + Tema.S(10), r.Y, Tema.S(16), r.Height), 16, !s.Etkin ? Renk.Yazi3 : s.Tehlike ? Renk.Hata : Renk.Yazi2);
                Tema.YaziCiz(g, s.Metin, Tema.Yazi(Tema.Pt.Govde), renk, new RectangleF(r.X + Tema.S(36), r.Y, r.Width - Tema.S(40), r.Height));
                if (s.Ipucu != "")
                    Tema.YaziCiz(g, s.Ipucu, Tema.Yazi(Tema.Pt.Etiket), s.IpucuRenk ?? Renk.Yazi3, new RectangleF(r.X, r.Y, r.Width - Tema.S(10), r.Height), StringAlignment.Far);
            }
        }
    }

    /// <summary>
    /// Ayar grubu (B03): beyaz, ince kenarlı, 10 px köşeli kutu; içine eklenen denetimler alt alta dizilir, aralarında ince çizgi.
    /// Kullanım: var grup = new AyarGrubu { Width = w }; grup.Ekle(new Anahtar("Başlık", "açıklama")); (yükseklik kendiliğinden)
    /// </summary>
    public class AyarGrubu : Panel
    {
        public AyarGrubu()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Renk.Yuzey; Padding = Tema.Pd(14, 2, 14, 2);
        }

        public T Ekle<T>(T c) where T : Control
        {
            c.BackColor = Renk.Yuzey; Controls.Add(c); c.VisibleChanged += (s, e) => Diz();
            int sonH = c.Height; c.Resize += (s, e) => { if (c.Height != sonH) { sonH = c.Height; Diz(); } };
            Diz(); return c;
        }

        public void Diz()
        {
            int y = Padding.Top;
            foreach (Control c in Controls)
            {
                if (!Tema.KendiGorunur(c)) continue;
                c.SetBounds(Padding.Left, y, Width - Padding.Horizontal, c.Height); y += c.Height + 1;
            }
            Height = y - 1 + Padding.Bottom;
            Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); if (Controls.Count > 0) foreach (Control c in Controls) c.Width = Width - Padding.Horizontal; }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            using (var b = new SolidBrush(Parent?.BackColor ?? Renk.Zemin)) g.FillRectangle(b, ClientRectangle);
            Tema.Kaliteli(g);
            Tema.Doldur(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Tema.S(Olcu.KartYaricap), Renk.Yuzey, Renk.Cizgi);
            Control onceki = null;
            foreach (Control c in Controls)
            {
                if (!Tema.KendiGorunur(c)) continue;
                if (onceki != null) Tema.Ayrac(g, Padding.Left, Width - Padding.Right, c.Top - 1);
                onceki = c;
            }
        }
    }

    /// <summary>
    /// Windows'un kalın kaydırma çubuğu yerine ince, yuvarlak bir çubuk (Mac tarzı).
    /// İçerik kontrolünün kendi çubuğu, kutunun dışına taşırılarak gizlenir; tekerlek ve dokunmatik kaydırma aynen çalışır.
    /// Zamanlayıcı yalnız gerektiğinde çalışır: pencere küçültülünce, gizliyken ve çubuk durulunca durur.
    /// </summary>
    public class InceKaydirma : Control
    {
        readonly Func<int[]> oku;      // {değer, en çok, sayfa}
        readonly Action<int> yaz;
        readonly Control ic;
        readonly Timer zaman = new Timer { Interval = 50 };
        int sonDeger = -1; DateTime sonHareket = DateTime.MinValue;
        bool uzerinde, surukle; int surukleFark; float opaklik;
        Form form;
        readonly EventHandler formResize, formVisible;

        InceKaydirma(Control ic, Func<int[]> oku, Action<int> yaz)
        {
            this.ic = ic; this.oku = oku; this.yaz = yaz;
            formResize = (s, e) => Uyandir();
            formVisible = (s, e) => Uyandir();
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Width = Tema.S(12); Cursor = Cursors.Default;
            zaman.Tick += (s, e) => Denetle();
            ic.Resize += (s, e) => Uyandir();
            ic.VisibleChanged += (s, e) => Uyandir();
            ic.ControlAdded += (s, e) => Uyandir();
            ic.ControlRemoved += (s, e) => Uyandir();
        }

        void FormuBirak()
        {
            if (form == null) return;
            form.Resize -= formResize;
            form.VisibleChanged -= formVisible;
            form = null;
        }

        /// <summary>Zamanlayıcıyı (gerekiyorsa) başlatır.</summary>
        void Uyandir()
        {
            if (IsDisposed) return;
            if (form == null) { form = FindForm(); if (form != null) { form.Resize += formResize; form.VisibleChanged += formVisible; } }
            if (Calismali()) { if (!zaman.Enabled) zaman.Start(); } else zaman.Stop();
        }

        bool Calismali()
        {
            if (!IsHandleCreated || !ic.IsHandleCreated || !Visible) return false;
            var f = form ?? FindForm();
            return f != null && f.Visible && f.WindowState != FormWindowState.Minimized;
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Uyandir(); }
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); Uyandir(); }
        protected override void OnParentChanged(EventArgs e) { base.OnParentChanged(e); FormuBirak(); Uyandir(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { FormuBirak(); zaman.Dispose(); }
            base.Dispose(disposing);
        }

        /// <summary>Kaydırılabilir paneli (AutoScroll) ince çubuklu bir kutuya sarar; kutuyu döndürür.</summary>
        public static Panel Sar(ScrollableControl ic) =>
            Sar(ic, () => new[] { -ic.AutoScrollPosition.Y, ic.DisplayRectangle.Height, ic.ClientSize.Height }, v => ic.AutoScrollPosition = new Point(0, v));

        /// <summary>Liste kutusunu ince çubuklu bir kutuya sarar.</summary>
        public static Panel Sar(ListBox ic)
        {
            ic.ScrollAlwaysVisible = true; // satır genişliği sabit kalsın (gizli çubuk hep aynı yeri kaplar)
            return Sar(ic, () => new[] { ic.TopIndex * ic.ItemHeight, ic.Items.Count * ic.ItemHeight, ic.ClientSize.Height },
                    v => { if (ic.Items.Count > 0) ic.TopIndex = Math.Max(0, Math.Min(ic.Items.Count - 1, (int)Math.Round(v / (double)ic.ItemHeight))); });
        }

        static Panel Sar(Control ic, Func<int[]> oku, Action<int> yaz)
        {
            int sb = SystemInformation.VerticalScrollBarWidth;
            var kutu = new Panel { Dock = ic.Dock, BackColor = ic.BackColor, Margin = ic.Margin };
            ic.Dock = DockStyle.None;
            var cubuk = new InceKaydirma(ic, oku, yaz) { BackColor = ic.BackColor };
            kutu.Controls.Add(cubuk); kutu.Controls.Add(ic); cubuk.BringToFront();
            kutu.Resize += (s, e) =>
            {
                ic.SetBounds(0, 0, kutu.ClientSize.Width + sb, kutu.ClientSize.Height);
                cubuk.SetBounds(kutu.ClientSize.Width - cubuk.Width, 0, cubuk.Width, kutu.ClientSize.Height);
            };
            if (ic is ScrollableControl sc) sc.Padding = new Padding(sc.Padding.Left, sc.Padding.Top, sc.Padding.Right + sb, sc.Padding.Bottom);
            if (ic is ScrollableControl sc2) sc2.Scroll += (s, e) => cubuk.Esitle(true);
            ic.MouseWheel += (s, e) => { try { ic.BeginInvoke((Action)(() => cubuk.Esitle(true))); } catch { } };
            ic.Paint += (s, e) => cubuk.Esitle(false);
            return kutu;
        }

        /// <summary>Konum değiştiyse çubuğu yeniden çizer.</summary>
        void Esitle(bool hemen = true)
        {
            if (!IsHandleCreated || !ic.IsHandleCreated) return;
            Uyandir();
            var d = oku();
            if (d[0] == sonDeger) return;
            sonDeger = d[0]; sonHareket = DateTime.Now;
            if (opaklik < 0.8f && d[1] > d[2] + 1) opaklik = 0.8f;
            Invalidate();
            if (hemen) Update();
        }

        void Denetle()
        {
            if (!Calismali()) { zaman.Stop(); return; }
            var d = oku(); bool gerek = d[1] > d[2] + 1;
            if (d[0] != sonDeger) { if (sonDeger >= 0) sonHareket = DateTime.Now; sonDeger = d[0]; Invalidate(); }
            bool yeni = (DateTime.Now - sonHareket).TotalMilliseconds < 1200;
            float hedef = !gerek ? 0f : (uzerinde || surukle) ? 1f : yeni ? 0.8f : 0.3f;
            if (Math.Abs(hedef - opaklik) > 0.01f) { opaklik += (hedef - opaklik) * 0.35f; Invalidate(); }
            else if (!uzerinde && !surukle && !yeni) { opaklik = hedef; zaman.Stop(); } // duruldu: bir sonraki kaydırma/boyut değişikliğine kadar bekle
        }

        Rectangle Basparmak(int[] d)
        {
            int h = Height - Tema.S(8);
            if (d[1] <= d[2]) return Rectangle.Empty;
            int bh = Math.Max(Tema.S(36), (int)(h * (double)d[2] / d[1]));
            int y = Tema.S(4) + (int)((h - bh) * (double)d[0] / Math.Max(1, d[1] - d[2]));
            int w = uzerinde || surukle ? Tema.S(8) : Tema.S(5);
            return new Rectangle(Width - w - Tema.S(2), y, w, bh);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using (var b = new SolidBrush(BackColor)) e.Graphics.FillRectangle(b, ClientRectangle);
            if (opaklik < 0.02f) return;
            var r = Basparmak(oku()); if (r.IsEmpty) return;
            Tema.Kaliteli(e.Graphics);
            using (var yol = Tema.Yuvarlak(r, r.Width / 2f))
            using (var b = new SolidBrush(Color.FromArgb((int)(opaklik * (uzerinde || surukle ? 150 : 110)), Renk.Yazi))) e.Graphics.FillPath(b, yol);
        }

        protected override void OnMouseEnter(EventArgs e) { uzerinde = true; Uyandir(); Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { uzerinde = false; Uyandir(); Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            var d = oku(); var r = Basparmak(d); if (r.IsEmpty) return;
            if (e.Y >= r.Top && e.Y <= r.Bottom) { surukle = true; surukleFark = e.Y - r.Top; Capture = true; }
            else yaz(Math.Max(0, Math.Min(d[1] - d[2], d[0] + (e.Y < r.Top ? -d[2] : d[2]))));
            Uyandir();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!surukle) return;
            var d = oku(); var r = Basparmak(d); int h = Height - Tema.S(8) - r.Height;
            double oran = Math.Max(0, Math.Min(1, (e.Y - surukleFark - Tema.S(4)) / (double)Math.Max(1, h)));
            yaz((int)(oran * (d[1] - d[2])));
        }

        protected override void OnMouseUp(MouseEventArgs e) { surukle = false; Capture = false; Uyandir(); Invalidate(); }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            var d = oku(); yaz(Math.Max(0, Math.Min(d[1] - d[2], d[0] - e.Delta)));
            Uyandir();
        }
    }
}
