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
    /// Kendi çizilen denetimlerin tabanı: çift tamponlu çizim, Tab ile odak, klavyeyle gezilirken odak halkası.
    /// Odak halkası Windows'taki gibi yalnız klavye kullanılırken görünür (fareyle tıklayınca çıkmaz).
    /// </summary>
    public abstract class OdakliDenetim : Control
    {
        protected OdakliDenetim(AccessibleRole rol, bool tab = true)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
            BackColor = Color.Transparent; AccessibleRole = rol; TabStop = tab;
        }
        /// <summary>Önizlemede odak halkasını göstermek için.</summary>
        internal bool OdakZorla;
        protected bool OdakGorunur => OdakZorla || Focused && ShowFocusCues;
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnChangeUICues(UICuesEventArgs e) { base.OnChangeUICues(e); if (e.ChangeFocus) Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { if (CanSelect && TabStop && !Focused) Focus(); base.OnMouseDown(e); }
    }

    /// <summary>
    /// Düğme: 28 px yükseklik, 7 px köşe, 16 px ikon + 13 px yazı aynı orta çizgide.
    /// Birincil (açık mavi dolgu; pencerede en çok bir tane), Ikincil (beyaz, ince kenarlı), Sade (zeminsiz), Tehlike/Basari/Uyari (renkli dolgu).
    /// </summary>
    public class Buton : OdakliDenetim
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

        public Buton(string metin, string ikon = "", ButonTuru tur = ButonTuru.Ikincil) : base(AccessibleRole.PushButton)
        {
            Text = metin; Ikon = ikon ?? ""; this.tur = tur;
            if (metin == "") AccessibleName = ikon == Ik.Kapat ? "Kapat" : ikon == Ik.Yenile ? "Yenile" : ikon == Ik.Sil ? "Sil" : ikon == Ik.Ekle ? "Ekle" : ikon == Ik.Daha ? "Diğer işlemler" : null;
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
                else { dogal = (int)Math.Ceiling(w) + Tema.S(Ikon != "" ? 20 + 22 : 24); Width = dogal; }
            }
        }

        // Yazılı düğme hiçbir yerde yazısından dar olamaz (yazı kesilmesin)
        protected override void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified)
        {
            if (!Dikey && Text != "" && dogal > 0 && width < dogal) width = dogal;
            base.SetBoundsCore(x, y, width, height, specified);
        }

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
        bool tusBasili; // tuş basılı kalınca aynı işlem tekrar tekrar çalışmasın
        /// <summary>Düğmeye basılmış gibi yapar (Enter kısayolu olan pencereler).</summary>
        public void Tikla() { if (Enabled && Visible) OnClick(EventArgs.Empty); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                if (!BasiliTut) { if (!tusBasili && Enabled) { tusBasili = true; OnClick(EventArgs.Empty); } e.Handled = true; }
                else if (tutTusu == Keys.None && Enabled) { tutTusu = e.KeyCode; basili = true; Invalidate(); TutBaslat(); } // tekrar eden KeyDown'lar yok sayılır
            }
            base.OnKeyDown(e);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            tusBasili = false;
            if (tutTusu == Keys.None || e.KeyCode != tutTusu) { base.OnKeyUp(e); return; }
            tutTusu = Keys.None;
            bool kisa = !tamamlandi && basili && (DateTime.Now - tutBaslangic).TotalMilliseconds < 350;
            basili = false; Invalidate(); base.OnKeyUp(e);
            if (kisa) KisaBasildi?.Invoke(this, EventArgs.Empty);
        }

        // Tuş basılıyken odak giderse (KeyUp başka denetime gider) basılı tutma bırakılır
        protected override void OnLostFocus(EventArgs e)
        {
            tusBasili = false;
            if (tutTusu != Keys.None) { tutTusu = Keys.None; basili = false; }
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
            if (!Enabled) return (tur == ButonTuru.Sade ? Color.Transparent : Renk.Alan, Renk.Yazi3, tur == ButonTuru.Sade ? (Color?)null : Renk.Cizgi);
            if (ana != Color.Empty)
            {
                ana = Renk.Dolgu(ana);
                var d = basili ? Renk.Karistir(ana, Color.Black, 0.2) : uzerinde ? Renk.KoyuMu ? Renk.Karistir(ana, Color.White, 0.08) : Renk.Karistir(ana, Color.Black, 0.09) : ana;
                return (d, Color.White, null);
            }
            if (secili) return (Renk.VurguZemin, Renk.Vurgu, Renk.Vurgu);
            if (tur == ButonTuru.Sade)
                return (basili ? Renk.SeciliSaydam : uzerinde ? Renk.HoverSaydam : Color.Transparent, Renk.Yazi, null);
            return (basili ? Renk.Basili : uzerinde ? Renk.Hover : Renk.Yuzey, Renk.Yazi, Renk.CizgiKoyu);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            var (dolgu, yazi, cizgi) = Renkler();
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var p = Tema.Yuvarlak(r, Tema.S(Yaricap)))
            {
                if (Dolgulu && Enabled) Cam.Renkli(g, r, Tema.S(Yaricap), dolgu);
                else if (tur == ButonTuru.Ikincil && Enabled && !secili) Cam.Beyaz(g, r, Tema.S(Yaricap), dolgu, cizgi ?? Renk.CizgiKoyu);
                else
                {
                    if (dolgu.A > 0) using (var b = new SolidBrush(dolgu)) g.FillPath(b, p);
                    if (cizgi != null) using (var pen = new Pen(cizgi.Value)) g.DrawPath(pen, p);
                }
                if (ilerleme > 0)
                {
                    // Basılı tutma: düğme soldan sağa dolar
                    var eski = g.Clip; g.SetClip(p, CombineMode.Intersect);
                    var renk = ForeColorOzel != Color.Empty ? ForeColorOzel : Renk.Hata;
                    using (var b = new SolidBrush(Renk.Acik(renk, tamamlandi ? 70 : 46))) g.FillRectangle(b, r.X, r.Y, r.Width * ilerleme, r.Height);
                    g.Clip = eski;
                }
            }
            if (OdakGorunur) Tema.OdakCiz(g, new RectangleF(0, 0, Width, Height), Tema.S(Yaricap), Dolgulu && Enabled);
            var ikonRenk = yazi;
            if ((tur == ButonTuru.Sade || tur == ButonTuru.Ikincil) && Enabled && !secili) ikonRenk = ForeColorOzel != Color.Empty ? Renk.Metin(ForeColorOzel) : Renk.Yazi2;
            if ((tur == ButonTuru.Sade || tur == ButonTuru.Ikincil) && ForeColorOzel != Color.Empty && Enabled && Text != "" && Renk.Metin(ForeColorOzel) != ForeColorOzel) yazi = Renk.Metin(ForeColorOzel); // kırmızı, amber, mavi (bağlantı)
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
    /// Metin kutusu: 28 px, beyaz zemin, ince kenar, 7 px köşe; odakta 2 px vurgu, hatalıyken kırmızı kenar.
    /// Ara=true: solda büyüteç, yazı varken sağda temizleme düğmesi. Göster düğmesi: şifre alanında <see cref="GozVar"/>.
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
        public bool Ara { get => ara; set { ara = value; Kutu.AccessibleName = ara ? "Ara" : null; PerformLayout(); Invalidate(); } }
        bool hatali, gozVar, sagUzerinde;
        /// <summary>Alan hatalı: kenar kırmızı olur (açıklaması altına yazılır). Yazılınca kendiliğinden kalkar.</summary>
        public bool Hatali { get => hatali; set { if (hatali != value) { hatali = value; Invalidate(); } } }
        /// <summary>Şifre alanının sağında göster/gizle düğmesi.</summary>
        public bool GozVar { get => gozVar; set { gozVar = value; PerformLayout(); Invalidate(); } }
        /// <summary>Aramada sağda soluk kısayol yazısı (ör. "Ctrl F").</summary>
        public string Kisayol = "";
        bool TemizleVar => ara && Kutu.TextLength > 0;
        RectangleF SagAlan => new RectangleF(Width - Tema.S(28), Tema.S(2), Tema.S(26), Height - Tema.S(4));
        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool u = (TemizleVar || gozVar) && SagAlan.Contains(e.Location);
            if (u != sagUzerinde) { sagUzerinde = u; Cursor = u ? Cursors.Hand : Cursors.IBeam; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { if (sagUzerinde) { sagUzerinde = false; Invalidate(); } base.OnMouseLeave(e); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!SagAlan.Contains(e.Location)) return;
            if (TemizleVar) { Kutu.Text = ""; Kutu.Focus(); }
            else if (gozVar) { Kutu.UseSystemPasswordChar = !Kutu.UseSystemPasswordChar; Kutu.Focus(); Kutu.SelectionStart = Kutu.TextLength; Invalidate(); }
        }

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
            Kutu = new MetinKutusu
            {
                AutoSize = false, BorderStyle = BorderStyle.None, Font = Tema.Yazi(Tema.Pt.Govde), BackColor = Renk.Yuzey, ForeColor = Renk.Yazi,
                UseSystemPasswordChar = sifre, Multiline = cokSatir, AcceptsReturn = cokSatir, ScrollBars = ScrollBars.None
            };
            ipucuYazi = new Label { AutoSize = false, Font = Kutu.Font, ForeColor = Renk.Yazi3, BackColor = Renk.Yuzey, UseMnemonic = false, Cursor = Cursors.IBeam };
            ipucuYazi.Click += (s, e) => Kutu.Focus();
            Controls.Add(ipucuYazi); Controls.Add(Kutu); ipucuYazi.BringToFront();
            Height = cokSatir ? Tema.S(120) : Tema.S(Olcu.Buton);
            Kutu.GotFocus += (s, e) => { IpucuGoster(); Invalidate(); };
            Kutu.LostFocus += (s, e) => { IpucuGoster(); Invalidate(); };
            Kutu.TextChanged += (s, e) => { IpucuGoster(); hatali = false; Invalidate(); };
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

        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Kutu.BackColor = ipucuYazi.BackColor = Enabled ? Renk.Yuzey : Renk.Alan; Invalidate(); }

        // Windows'ta kutunun kendi soluk yazısı (odaktayken de görünür, imleç üstünde kalır). Mono'da (önizleme) üstteki etiket.
        void IpucuGoster()
        {
            if (!Tema.Mono)
            {
                ipucuYazi.Visible = false;
                ((MetinKutusu)Kutu).SolukYazi = ipucu;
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
                // PreferredHeight %150'de GDI yazısından 2 piksel kısa kalıyor, "ğ", "y", "p" altından kesiliyordu
                int h = Math.Max(Kutu.PreferredHeight, TextRenderer.MeasureText("Ağy", Kutu.Font).Height), y = (Height - h) / 2;
                using (var g = CreateGraphics()) y = (int)Tema.OptikUst(g, Kutu.Font, Height / 2f).ust;
                Kutu.SetBounds(px, Math.Max(1, y), Width - px - Tema.S(gozVar ? 30 : ara ? 30 : 8) - (ara && Kisayol != "" ? TextRenderer.MeasureText(Kisayol, Tema.Yazi(Tema.Pt.Etiket)).Width - Tema.S(8) : 0), h);
            }
            ipucuYazi.SetBounds(Kutu.Left, Kutu.Top, Kutu.Width, Kutu.Multiline ? Tema.S(22) : Kutu.Height);
            ipucuYazi.Padding = new Padding(Kutu.Multiline ? 0 : 1, 0, 0, 0);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            bool odak = Kutu.Focused;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var p = Tema.Yuvarlak(r, Tema.S(Olcu.Yaricap)))
            {
                using (var b = new SolidBrush(Enabled ? Renk.Yuzey : Renk.Alan)) g.FillPath(b, p);
                if (!odak) using (var pen = new Pen(hatali ? Renk.Hata : Renk.AlanKenar)) g.DrawPath(pen, p);
            }
            if (odak)
            {
                float k = Math.Max(2, Tema.S(1.5f));
                using (var p = Tema.Yuvarlak(new RectangleF(k / 2, k / 2, Width - k - .5f, Height - k - .5f), Tema.S(Olcu.Yaricap)))
                using (var pen = new Pen(hatali ? Renk.Hata : Renk.Mavi, k)) g.DrawPath(pen, p);
            }
            if (ara) Tema.Ikon(g, Ik.Ara, new RectangleF(Tema.S(9), 0, Tema.S(14), Height), 14, Renk.Yazi3);
            if (TemizleVar || gozVar)
            {
                if (sagUzerinde) Tema.Doldur(g, RectangleF.Inflate(SagAlan, -Tema.S(1), -Tema.S(1)), Tema.S(4), Renk.Hover);
                Tema.Ikon(g, TemizleVar ? Ik.Kapat : Kutu.UseSystemPasswordChar ? Ik.Goz : Ik.GozKapali, SagAlan, TemizleVar ? 12 : 16, Renk.Yazi2);
            }
            else if (Kisayol != "" && !odak && Width > Tema.S(150))
            {
                var f = Tema.Yazi(Tema.Pt.Etiket); float w = Tema.Olc(g, Kisayol, f) + Tema.S(12);
                var kr = new RectangleF(Width - w - Tema.S(7), (Height - Tema.S(18)) / 2f, w, Tema.S(18));
                Tema.Doldur(g, kr, Tema.S(4), Renk.Alan); Tema.YaziCiz(g, Kisayol, f, Renk.Yazi2, kr, StringAlignment.Center);
            }
        }
    }

    /// <summary>Aç/kapa anahtarı (34×20, açıkken mavi), solunda başlık ve isteğe bağlı açıklama. <see cref="KutuBicimi"/> ile işaret kutusu olur
    /// (hemen uygulanmayan, bir düğmeyle birlikte geçerli olan seçimler için).</summary>
    public class Anahtar : OdakliDenetim
    {
        bool acik;
        /// <summary>Solda işaret kutusu, sağında yazı.</summary>
        public bool KutuBicimi;
        public string Aciklama { get; set; } = "";
        public event EventHandler Degisti;
        public bool Acik { get => acik; set { if (acik != value) { acik = value; Invalidate(); Degisti?.Invoke(this, EventArgs.Empty); } } }

        public Anahtar(string baslik, string aciklama = "") : base(AccessibleRole.CheckButton)
        {
            Text = baslik; Aciklama = aciklama ?? ""; AccessibleDescription = Aciklama;
            Cursor = Cursors.Hand;
            Height = Tema.S(Aciklama == "" ? 32 : 46);
        }

        protected override void OnClick(EventArgs e) { if (Enabled) Acik = !Acik; base.OnClick(e); }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space) { OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyUp(e);
        }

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

        /// <summary>Genişliği pencereye eklenmeden verilen satır da iki satırlık açıklamayı kesmesin (yalnız gerektiği kadar uzar).</summary>
        protected override void OnParentChanged(EventArgs e)
        {
            base.OnParentChanged(e); if (Parent == null || KutuBicimi || Aciklama == "" || Width < Tema.S(80)) return;
            using (var g = CreateGraphics()) Height = Math.Max(Height, Tema.S(24) + AciklamaYuksekligi(g, Width - Tema.S(46)));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            if (KutuBicimi)
            {
                var k = new RectangleF(0, (Height - Tema.S(16)) / 2f, Tema.S(16), Tema.S(16));
                Tema.IsaretKutusu(g, k, acik, Enabled);
                Tema.YaziCiz(g, Text, Tema.Yazi(Tema.Pt.Govde), Enabled ? Renk.Yazi : Renk.Yazi3, new RectangleF(Tema.S(24), 0, Width - Tema.S(24), Height));
                if (OdakGorunur) Tema.OdakCiz(g, new RectangleF(0, k.Y - Tema.S(4), Math.Min(Width, Tema.S(32) + Tema.Olc(g, Text, Tema.Yazi(Tema.Pt.Govde))), k.Height + Tema.S(8)), Tema.S(4));
                return;
            }
            int w = Tema.S(32), h = Tema.S(18);
            var r = new RectangleF(Width - w - 1, (Height - h) / 2f, w, h);
            Tema.Doldur(g, r, h / 2f, !Enabled ? Renk.Alan : acik ? Renk.Mavi : Renk.AlanKenar);
            float d = h - Tema.S(4);
            var top = new RectangleF(acik ? r.Right - d - Tema.S(2) : r.X + Tema.S(2), r.Y + Tema.S(2), d, d);
            using (var b = new SolidBrush(Color.FromArgb(18, 0, 0, 0))) g.FillEllipse(b, top.X, top.Y + 0.6f, top.Width, top.Height);
            using (var b = new SolidBrush(!Enabled && Renk.KoyuMu ? Renk.AlanKenar : Color.White)) g.FillEllipse(b, top);
            if (OdakGorunur) Tema.OdakCiz(g, RectangleF.Inflate(r, Math.Min(Tema.S(2), 1), Tema.S(2)), h / 2f + Tema.S(2), acik);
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
                    Tema.YaziCiz(g, Aciklama, Tema.Yazi(Tema.Pt.Ikincil), Enabled ? Renk.Yazi2 : Renk.Yazi3, new RectangleF(0, ust + Tema.S(20), yaziG, ah + Tema.S(6)), StringAlignment.Near, StringAlignment.Near, false);
                    return;
                }
                float ort = Height / 2f;
                Tema.YaziCiz(g, Text, Tema.Yazi(Tema.Pt.Govde), Enabled ? Renk.Yazi : Renk.Yazi3, new RectangleF(0, ort - Tema.S(19), yaziG, Tema.S(20)));
                Tema.YaziCiz(g, Aciklama, Tema.Yazi(Tema.Pt.Ikincil), Enabled ? Renk.Yazi2 : Renk.Yazi3, new RectangleF(0, ort + Tema.S(1), yaziG, Tema.S(18)));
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
            Height = Tema.S(Aciklama == "" ? 38 : 48);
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
            Height = Math.Max(Tema.S(Aciklama == "" ? 38 : 48), sag.Height + Tema.S(12));
            Sag = sag; Controls.Add(Sag);
        }
        protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); if (Sag != null) Sag.Location = new Point(Width - Sag.Width, (Height - Sag.Height) / 2); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            int yaziG = Width - (Sag?.Width ?? 0) - Tema.S(12);
            if (Aciklama == "") Tema.YaziCiz(g, Text, Tema.Yazi(Tema.Pt.Govde), Enabled ? Renk.Yazi : Renk.Yazi3, new RectangleF(0, 0, yaziG, Height));
            else
            {
                float ort = Height / 2f;
                Tema.YaziCiz(g, Text, Tema.Yazi(Tema.Pt.Govde), Enabled ? Renk.Yazi : Renk.Yazi3, new RectangleF(0, ort - Tema.S(19), yaziG, Tema.S(20)));
                Tema.YaziCiz(g, Aciklama, Tema.Yazi(Tema.Pt.Ikincil), Enabled ? Renk.Yazi2 : Renk.Yazi3, new RectangleF(0, ort + Tema.S(1), yaziG, Tema.S(18)));
            }
        }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(true); }
    }

    /// <summary>[ − ] 15 [ + ] sayı seçici.</summary>
    public class Adim : OdakliDenetim
    {
        int deger, min, max;
        public string Birim { get; set; } = "";
        public int Deger { get => deger; set { deger = Math.Max(min, Math.Min(max, value)); Invalidate(); } }

        public Adim(int min, int max, int deger, string birim = "") : base(AccessibleRole.SpinButton)
        {
            this.min = min; this.max = max; Deger = deger; Birim = birim;
            Size = Tema.S(116, Olcu.Buton);
        }

        int uz; // -1 eksi, 1 artı üzerinde
        protected override void OnMouseMove(MouseEventArgs e) { int u = e.X < Height ? -1 : e.X > Width - Height ? 1 : 0; if (u != uz) { uz = u; Cursor = u != 0 ? Cursors.Hand : Cursors.Default; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { uz = 0; Invalidate(); base.OnMouseLeave(e); }
        protected override bool IsInputKey(Keys k) => k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || base.IsInputKey(k);
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up || e.KeyCode == Keys.Add) { Deger++; e.Handled = true; }
            else if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down || e.KeyCode == Keys.Subtract) { Deger--; e.Handled = true; }
            base.OnKeyDown(e);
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
            if (uz != 0 && (uz < 0 ? deger > min : deger < max)) Tema.Doldur(g, new RectangleF(uz < 0 ? Tema.S(3) : Width - Height + Tema.S(3), Tema.S(3), Height - Tema.S(6), Height - Tema.S(6)), Tema.S(4), Renk.Hover);
            if (OdakGorunur) Tema.OdakCiz(g, new RectangleF(0, 0, Width, Height), Tema.S(Olcu.Yaricap));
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
    /// <summary>Yazısı tam sol kenarından başlayan etiket (Windows'un Label'ı 3 px içeriden yazar, alanlarla hizalanmaz).</summary>
    public class DuzEtiket : Label
    {
        TextFormatFlags Bayrak()
        {
            var b = TextFormatFlags.NoPadding | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl;
            if (!UseMnemonic) b |= TextFormatFlags.NoPrefix;
            if (AutoEllipsis) b |= TextFormatFlags.EndEllipsis;
            var h = TextAlign;
            if (h == ContentAlignment.TopRight || h == ContentAlignment.MiddleRight || h == ContentAlignment.BottomRight) b |= TextFormatFlags.Right;
            else if (h == ContentAlignment.TopCenter || h == ContentAlignment.MiddleCenter || h == ContentAlignment.BottomCenter) b |= TextFormatFlags.HorizontalCenter;
            if (h == ContentAlignment.MiddleLeft || h == ContentAlignment.MiddleRight || h == ContentAlignment.MiddleCenter) b |= TextFormatFlags.VerticalCenter;
            else if (h == ContentAlignment.BottomLeft || h == ContentAlignment.BottomRight || h == ContentAlignment.BottomCenter) b |= TextFormatFlags.Bottom;
            return b;
        }
        public override Size GetPreferredSize(Size onerilen)
        {
            var s = base.GetPreferredSize(onerilen);
            if (Tema.Mono || Text == "" || s.Height >= Font.Height * 2) return s;
            return new Size(Math.Min(s.Width, TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + 1 + Padding.Horizontal), s.Height);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Tema.Mono || Image != null) { base.OnPaint(e); return; }
            var r = new Rectangle(Padding.Left, Padding.Top, Width - Padding.Horizontal, Height - Padding.Vertical);
            TextRenderer.DrawText(e.Graphics, Text, Font, r, Enabled ? ForeColor : Renk.Yazi3, Bayrak());
        }
        protected override void OnForeColorChanged(EventArgs e) { var o = Renk.Metin(ForeColor); if (o != ForeColor) ForeColor = o; else base.OnForeColorChanged(e); }
    }

    public static class Yazi
    {
        public static Label Etiket(string metin, float boyut = Tema.Pt.Govde, bool kalin = false, Color? renk = null, bool otomatik = true) => new DuzEtiket
        {
            Text = metin, Font = kalin ? Tema.YaziKalin(boyut) : Tema.Yazi(boyut), ForeColor = Renk.Metin(renk ?? Renk.Yazi),
            AutoSize = otomatik, BackColor = Color.Transparent, UseMnemonic = false
        };

        /// <summary>Küçük bölüm etiketi: 12 px, yarı kalın, ikincil renk (ör. "Öğrenciler", "Bakım").</summary>
        public static Label Bolum(string metin, Color? renk = null) => Etiket(metin, Tema.Pt.Ikincil, true, renk ?? Renk.Yazi2);

        /// <summary>Eski ad: <see cref="Bolum"/> ile aynı (artık büyük harfe çevrilmez).</summary>
        public static Label UstBaslik(string metin, Color? renk = null) => Bolum(metin, renk);
    }

    /// <summary>
    /// Kenarlıksız, yuvarlak köşeli pencere: 40 px başlık şeridi (başlık 15 px yarı kalın, yanında gri AltBaslik, sağda kapat),
    /// içerik <see cref="Icerik"/> panelinde. Başlıktan tutup taşınır. Ekrana sığmazsa içerik kayar, alttaki düğmeler yerinde kalır.
    /// Diyalogların, uyarıların ve kurulum penceresinin temeli.
    /// </summary>
    public class ModernForm : Form
    {
        public readonly Panel Icerik;
        protected readonly Buton KapatDugmesi;
        readonly string baslik;
        readonly bool baslikVar;
        int camBoy;
        /// <summary>Üstteki cam ışığının boyu (piksel). İçerik paneli kendi payını aynı ışıkla boyar.</summary>
        protected int CamBoyu { get => camBoy; set { camBoy = value; CamAyarla(); } }
        protected void CamAyarla() { var c = (CamPanel)Icerik; c.Boy = Gomulu ? 0 : camBoy; c.Kaydir = c.Top; c.Invalidate(); Invalidate(); }
        string altBaslik = "";
        /// <summary>Başlığın yanındaki gri kısa bilgi (ör. "2 bilgisayar").</summary>
        public string AltBaslik { get => altBaslik; set { altBaslik = value ?? ""; Invalidate(new Rectangle(0, 0, Width, BaslikYuksekligi)); } }
        /// <summary>Başlık şeridinin yüksekliği.</summary>
        public static int BaslikYuksekligi => Tema.S(40);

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
            Tema.AcilirCerceveKur(this);
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterParent;
            BackColor = Renk.Zemin; ShowInTaskbar = false; KeyPreview = true;
            Font = Tema.Yazi(Tema.Pt.Govde);
            // Başlıklı pencerelerde içerik ölçüsünü koruyup yalnız dış payları azalt.
            ClientSize = baslikVar ? Tema.S(genislik - 16, yukseklik - 26) : Tema.S(genislik, yukseklik);
            DoubleBuffered = true;
            if (UygulamaIkonu != null) Icon = UygulamaIkonu;
            Text = baslik ?? "Sem Ajan";

            camBoy = Tema.S(baslikVar ? 46 : 64);
            Icerik = new CamPanel { BackColor = Renk.Zemin, Location = Tema.P(16, baslikVar ? 48 : 16) };
            Icerik.LocationChanged += (s, e) => CamAyarla();
            ((CamPanel)Icerik).Boy = camBoy; ((CamPanel)Icerik).Kaydir = Icerik.Top;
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
            Gomulu = true; SabitBoyut = true; Region = null; ((CamPanel)Icerik).Boy = 0;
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
            EkranaSigdir();
            Tema.Belir(this);
        }

        /// <summary>
        /// Pencere çalışma alanından büyükse küçültür. İçinde uzayıp kısalan bir liste varsa liste kısalır; yoksa düğmelerin üstündeki
        /// içerik kaydırılabilir bir alana alınır. Pencere ekranın dışına taşmaz.
        /// </summary>
        void EkranaSigdir()
        {
            if (Gomulu || !TopLevel || WindowState != FormWindowState.Normal) return;
            var alan = Tema.CalismaAlani((Control)Owner ?? this);
            int enCokH = alan.Height - Tema.S(16), enCokW = alan.Width - Tema.S(16);
            if (MinimumSize.Height > enCokH || MinimumSize.Width > enCokW) MinimumSize = new Size(Math.Min(MinimumSize.Width, enCokW), Math.Min(MinimumSize.Height, enCokH));
            if (Width > enCokW) Width = enCokW;
            int fazla = Height - enCokH;
            if (fazla > 0)
            {
                bool esnek = Icerik.Controls.Cast<Control>().Any(c => (c.Dock == DockStyle.Fill || c.Dock == DockStyle.None && (c.Anchor & (AnchorStyles.Top | AnchorStyles.Bottom)) == (AnchorStyles.Top | AnchorStyles.Bottom)) && c.Height - fazla >= Tema.S(140));
                if (!esnek && !SabitBoyut) IcerigiKaydir();
                Height = enCokH;
            }
            if (StartPosition == FormStartPosition.Manual && fazla <= 0) return; // yerini kendisi belirleyen (köşe kartı) pencere
            var yer = Owner != null && Owner.Visible && Owner.WindowState != FormWindowState.Minimized ? new Point(Owner.Left + (Owner.Width - Width) / 2, Owner.Top + (Owner.Height - Height) / 2)
                : StartPosition == FormStartPosition.CenterScreen || fazla > 0 ? new Point(alan.Left + (alan.Width - Width) / 2, alan.Top + (alan.Height - Height) / 2) : Location;
            Location = new Point(Math.Max(alan.Left, Math.Min(yer.X, alan.Right - Width)), Math.Max(alan.Top, Math.Min(yer.Y, alan.Bottom - Height)));
        }

        /// <summary>Alta sabitlenmiş düğmeler dışındaki içeriği kaydırılabilir bir panele taşır.</summary>
        void IcerigiKaydir()
        {
            var hepsi = Icerik.Controls.Cast<Control>().ToList();
            var alttaki = hepsi.Where(c => c.Dock == DockStyle.Bottom || c.Dock == DockStyle.None && (c.Anchor & AnchorStyles.Bottom) != 0 && (c.Anchor & AnchorStyles.Top) == 0).ToList();
            var kayan = hepsi.Except(alttaki).ToList();
            if (kayan.Count == 0) return;
            int ust = alttaki.Where(Tema.KendiGorunur).Select(c => c.Top).DefaultIfEmpty(Icerik.Height + Tema.S(12)).Min();
            int pay = Tema.S(12); // kaydırma çubuğu sağ kenar boşluğunda dursun, içeriği örtmesin
            var yer = alttaki.ToDictionary(c => c, c => c.Bounds);
            Icerik.SuspendLayout();
            Icerik.Width += pay;
            foreach (var c in alttaki) c.Bounds = yer[c];
            var panel = new Panel { AutoScroll = true, BackColor = Icerik.BackColor, Bounds = new Rectangle(0, 0, Icerik.Width, Math.Max(Tema.S(60), ust - pay)) };
            foreach (var c in kayan)
            {
                var b = c.Bounds; c.Anchor = AnchorStyles.Top | AnchorStyles.Left;
                Icerik.Controls.Remove(c); panel.Controls.Add(c); c.Bounds = b;
            }
            for (int i = 0; i < kayan.Count; i++) panel.Controls.SetChildIndex(kayan[i], i);
            var kutu = InceKaydirma.Sar(panel);
            kutu.Bounds = panel.Bounds; kutu.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Icerik.Controls.Add(kutu); kutu.SendToBack();
            Icerik.ResumeLayout();
        }

        /// <summary>Önizleme için: OnLoad'daki boyut ayarını pencere gösterilmeden uygular.</summary>
        public void OnizlemeHazirla() { if (!IsHandleCreated) CreateHandle(); OnLoad(EventArgs.Empty); }

        protected void Tasi() { if (Environment.OSVersion.Platform == PlatformID.Win32NT) { ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); } }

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
                    BackColor = Renk.KoyuMu ? Color.Black : Color.FromArgb(20, 24, 32), Opacity = Renk.KoyuMu ? 0.4 : 0.18, Bounds = sahip.Bounds, Enabled = false,
                };
                karartma.Show(sahip);
                SetWindowPos(karartma.Handle, Handle, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
                Activate();
                FormClosed += (s, a) => { try { karartma?.Close(); karartma?.Dispose(); karartma = null; } catch { } };
            }
            catch { }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { base.OnPaintBackground(e); if (!Gomulu) Cam.Baslik(e.Graphics, Width, camBoy, BackColor); }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics; Tema.Kaliteli(g);
            if (Gomulu) return;
            Tema.PencereKenari(g, ClientSize);
            if (baslikVar)
            {
                int h = BaslikYuksekligi;
                var fb = Tema.YaziKalin(Tema.Pt.Baslik);
                float bw = Math.Min(Tema.Olc(g, baslik, fb), Width - Tema.S(110));
                Tema.YaziCiz(g, baslik, fb, Renk.Yazi, new RectangleF(Icerik.Left, 0, bw + Tema.S(4), h));
                if (altBaslik != "")
                    Tema.YaziCiz(g, altBaslik, Tema.Yazi(Tema.Pt.Ikincil + 0.4f), Renk.Yazi2, new RectangleF(Icerik.Left + bw + Tema.S(12), 0, Width - bw - Tema.S(80), h));
            }
        }

        /// <summary>Alta sağa yaslı "Vazgeç / Tamam" düğmeleri ekler.</summary>
        protected Buton AltDugmeler(string tamamMetni = "Tamam", ButonTuru tur = ButonTuru.Birincil, string ikon = "")
        {
            var tamam = new Buton(tamamMetni, ikon, tur) { Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            var vazgec = new Buton("Vazgeç", "", ButonTuru.Ikincil) { Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            tamam.MinimumSize = new Size(Tema.S(84), 0); tamam.Width = Math.Max(tamam.Width, Tema.S(84));
            vazgec.Width = Math.Max(vazgec.Width, Tema.S(72));
            tamam.Location = new Point(Icerik.Width - tamam.Width, Icerik.Height - tamam.Height);
            vazgec.Location = new Point(tamam.Left - vazgec.Width - Tema.S(8), tamam.Top);
            vazgec.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Icerik.Controls.Add(tamam); Icerik.Controls.Add(vazgec); tamam.BringToFront(); vazgec.BringToFront();
            return tamam;
        }
    }

    /// <summary>
    /// Açılır menü (B01): yuvarlak köşe, ince kenar, 30 px satırlar, küçük bölüm başlıkları, ayraçlar,
    /// sağda kısa ipucu ("basılı tut") ve alt menü (›). Ok tuşları, Enter, Esc ve baş harfle de kullanılır. Dışına tıklanınca kapanır.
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
            Tema.AcilirCerceveKur(this);
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            TopMost = true; BackColor = Renk.Yuzey; DoubleBuffered = true; KeyPreview = true;
            Deactivate += (s, e) => BeginInvoke((Action)KapanmaDenetle);
            AccessibleRole = AccessibleRole.MenuPopup; AccessibleName = "Menü";
        }

        Bitmap arka; // menünün altında kalan ekranın bulanık hâli (buzlu cam)
        protected override void OnLoad(EventArgs e) { base.OnLoad(e); ArkaAl(); }
        internal void ArkaAl() { arka?.Dispose(); arka = Cam.Arka(Bounds); }
        protected override void Dispose(bool d) { if (d) { arka?.Dispose(); arka = null; } base.Dispose(d); }

        // Klavye: yukarı/aşağı gez, sağ alt menüyü açar, sol kapatır, Enter çalıştırır, harf o harfle başlayan öğeye gider
        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            var secilebilir = Enumerable.Range(0, ogeler.Count).Where(i => ogeler[i].Secilebilir).ToList();
            if (secilebilir.Count == 0) return base.ProcessCmdKey(ref m, k);
            int s = secilebilir.IndexOf(uzerinde);
            switch (k)
            {
                case Keys.Escape: if (ustMenu != null) Close(); else HepsiniKapat(); return true;
                case Keys.Down: Git(secilebilir[(s + 1) % secilebilir.Count]); return true;
                case Keys.Up: Git(secilebilir[s <= 0 ? secilebilir.Count - 1 : s - 1]); return true;
                case Keys.Home: Git(secilebilir[0]); return true;
                case Keys.End: Git(secilebilir[secilebilir.Count - 1]); return true;
                case Keys.Left: if (ustMenu != null) Close(); return true;
                case Keys.Right: if (s >= 0 && ogeler[uzerinde].Alt != null) AltAcKlavye(); return true;
                case Keys.Enter: case Keys.Space: if (s >= 0) { if (ogeler[uzerinde].Alt != null) AltAcKlavye(); else Calistir(ogeler[uzerinde]); } return true;
            }
            if (k >= Keys.A && k <= Keys.Z || k >= Keys.D0 && k <= Keys.D9)
            {
                var h = ((char)k).ToString();
                foreach (var i in secilebilir.Skip(s + 1).Concat(secilebilir.Take(s + 1)))
                    if (string.Compare(ogeler[i].Metin, 0, h, 0, 1, new System.Globalization.CultureInfo("tr-TR"), System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) == 0) { Git(i); return true; }
            }
            return base.ProcessCmdKey(ref m, k);
        }
        void Git(int i) { AltKapat(); uzerinde = i; Invalidate(); }
        void AltAcKlavye() { int i = uzerinde; AltAc(i); if (altMenu != null) { altMenu.uzerinde = altMenu.ogeler.FindIndex(o => o.Secilebilir); altMenu.Invalidate(); altMenu.Activate(); } }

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
            int pad = Tema.S(5), satir = Tema.S(Olcu.Satir), ayrac = Tema.S(7), bolum = Tema.S(22), gen = 0, ipG = 0;
            var fb = Tema.YaziKalin(Tema.Pt.Etiket); var fi = Tema.Yazi(Tema.Pt.Etiket);
            using (var g = CreateGraphics())
                foreach (var o in ogeler)
                {
                    if (o.Secilebilir) gen = Math.Max(gen, (int)Math.Ceiling(Tema.Olc(g, o.Metin, yazi)));
                    else if (o.Bolum != null) gen = Math.Max(gen, (int)Math.Ceiling(Tema.Olc(g, o.Bolum, fb)) - Tema.S(26));
                    if (o.Ipucu != "") ipG = Math.Max(ipG, (int)Math.Ceiling(Tema.Olc(g, o.Ipucu, fi)) + Tema.S(20));
                    if (o.Alt != null) ipG = Math.Max(ipG, Tema.S(24));
                }
            int w = Math.Max(Tema.S(180), gen + ipG + Tema.S(10 + 16 + 10 + 14) + 2 * pad), y = pad;
            foreach (var o in ogeler)
            {
                int h = o.Ayrac ? ayrac : o.Bolum != null ? bolum : satir;
                o.Alan = new Rectangle(pad, y, w - 2 * pad, h); y += h;
            }
            ClientSize = new Size(w, y + pad);
        }

        /// <summary>Klavyeyle açılan menüde ilk öğe seçili gelir.</summary>
        public AcilirMenu IlkiSec() { uzerinde = ogeler.FindIndex(o => o.Secilebilir); return this; }

        /// <summary>Menüyü verilen ekran noktasında gösterir (klavyeyle açılınca seçili satırın yanında).</summary>
        public void NoktadaGoster(Control sahip, Point p)
        {
            Yerlestir();
            var ekran = Screen.FromPoint(p).WorkingArea;
            Location = new Point(Math.Max(ekran.Left, Math.Min(p.X, ekran.Right - Width)), Math.Max(ekran.Top, Math.Min(p.Y, ekran.Bottom - Height)));
            Show((Form)(sahip.TopLevelControl ?? sahip.FindForm()));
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
            Show((Form)(yanina.TopLevelControl ?? yanina.FindForm()));
        }

        /// <summary>Menüyü fare imlecinin olduğu yerde gösterir.</summary>
        public void ImlecteGoster(Control sahip)
        {
            Yerlestir();
            var p = Cursor.Position; var ekran = Screen.FromPoint(p).WorkingArea;
            Location = new Point(Math.Max(ekran.Left, Math.Min(p.X, ekran.Right - Width)), Math.Max(ekran.Top, Math.Min(p.Y, ekran.Bottom - Height)));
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
            Calistir(o);
        }

        void Calistir(Oge o)
        {
            var kok = this; while (kok.ustMenu != null) kok = kok.ustMenu;
            var sahip = kok.Owner; // menü kapandıktan sonra çalışsın
            kok.HepsiniKapat();
            if (o.Tik == null) return;
            if (sahip != null && sahip.IsHandleCreated) sahip.BeginInvoke(o.Tik); else o.Tik();
        }

        internal AcilirMenu OnizlemeAltMenu(out Rectangle alan)
        {
            uzerinde = ogeler.FindIndex(o => o.Alt != null);
            var oge = ogeler[uzerinde];
            alan = oge.Alan;
            var m = new AcilirMenu();
            oge.Alt(m);
            m.Yerlestir();
            return m;
        }

        /// <summary>Önizleme: bir satırı üzerine gelinmiş gibi gösterir.</summary>
        public int OnizlemeUzerinde { set { uzerinde = value; } }

        protected override void OnPaint(PaintEventArgs e) => Ciz(e.Graphics);

        public void Ciz(Graphics g)
        {
            Tema.Kaliteli(g);
            if (arka != null) g.DrawImageUnscaled(arka, 0, 0); else { g.Clear(Renk.Yuzey); Cam.Baslik(g, Width, Math.Min(Height, Tema.S(40)), Renk.Yuzey); }
            for (int i = 0; i < ogeler.Count; i++)
            {
                var o = ogeler[i]; var r = o.Alan;
                if (o.Ayrac) { Tema.Ayrac(g, r.X + Tema.S(8), r.Right - Tema.S(8), r.Y + r.Height / 2); continue; }
                if (o.Bolum != null)
                {
                    Tema.YaziCiz(g, o.Bolum, Tema.YaziKalin(Tema.Pt.Etiket), Renk.Yazi2, new RectangleF(r.X + Tema.S(9), r.Y + Tema.S(2), r.Width - Tema.S(18), r.Height));
                    continue;
                }
                bool vurgu = i == uzerinde || i == altIndeks;
                if (vurgu) Tema.Doldur(g, r, Tema.S(Olcu.Yaricap - 2), o.Tehlike ? Color.FromArgb(215, Renk.HataZemin) : Renk.KoyuMu ? Color.FromArgb(215, Renk.VurguZemin) : Color.FromArgb(200, 0xD6, 0xE9, 0xF6));
                var renk = o.Tehlike ? Renk.HataKoyu : Renk.Yazi;
                Tema.Ikon(g, o.Ikon, new RectangleF(r.X + Tema.S(9), r.Y, Tema.S(16), r.Height), 16, o.Tehlike ? Renk.HataKoyu : vurgu ? Renk.Vurgu : Renk.Yazi2);
                Tema.YaziCiz(g, o.Metin, yazi, renk, new RectangleF(r.X + Tema.S(35), r.Y, r.Width - Tema.S(40), r.Height));
                if (o.Ipucu != "")
                    Tema.YaziCiz(g, o.Ipucu, Tema.Yazi(Tema.Pt.Etiket), Renk.Yazi3, new RectangleF(r.X, r.Y, r.Width - Tema.S(10), r.Height), StringAlignment.Far);
                if (o.Alt != null)
                    Tema.Ikon(g, Ik.Sag, new RectangleF(r.Right - Tema.S(22), r.Y, Tema.S(14), r.Height), 12, vurgu ? Renk.Vurgu : Renk.Yazi3);
            }
            Tema.PencereKenari(g, ClientSize);
        }
    }

    /// <summary>
    /// Saatin yanındaki simgenin menüsü (B09). Tepsi menüsünün öne gelme ve kapanma davranışı Windows'ta kalsın diye
    /// ContextMenuStrip'tir; görünümü AcilirMenu ile aynıdır: beyaz, yuvarlak köşe, 30 px satır, 16 px ikon, üzerine gelince açık mavi zemin.
    /// Öğenin ikon adı Tag'de durur.
    /// </summary>
    public class TepsiMenusu : ContextMenuStrip
    {
        // ToolStripDropDownMenu yerleşimde Padding'i DefaultPadding'e geri döndürür.
        // Satırlar x=0'da başlar, yatay boşluğu çizici verir.
        protected override Padding DefaultPadding => new Padding(0, Tema.S(5), 0, Tema.S(5));

        public TepsiMenusu()
        {
            DropShadowEnabled = false;
            Tema.AcilirCerceveKur(this);
            Renderer = new Cizici(); ShowImageMargin = false; ShowCheckMargin = false;
            BackColor = Renk.Yuzey; Font = Tema.Yazi(Tema.Pt.Govde); Gorunus.Kaydet(this);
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
            base.OnOpening(e);
            if (e.Cancel) return;
            int w = Tema.S(200);
            using (var g = CreateGraphics())
                foreach (ToolStripItem o in Items)
                    if (o.Available && o is ToolStripMenuItem) w = Math.Max(w, (int)Math.Ceiling(Tema.Olc(g, o.Text, Font)) + Tema.S(35 + 18 + 10));
            MinimumSize = new Size(w, 0);
            foreach (ToolStripItem o in Items) o.Width = w;
        }

        /// <summary>Bir menü satırını çizer (önizlemede de kullanılır).</summary>
        public static void OgeCiz(Graphics g, Rectangle r, string metin, string ikon, bool vurgu, bool etkin = true)
        {
            Tema.Kaliteli(g);
            if (vurgu && etkin) Tema.Doldur(g, r, Tema.S(4), Renk.VurguZemin);
            var renk = !etkin ? Renk.Yazi3 : Renk.Yazi;
            if (!string.IsNullOrEmpty(ikon)) Tema.Ikon(g, ikon, new RectangleF(r.X + Tema.S(9), r.Y, Tema.S(16), r.Height), 16, !etkin ? Renk.Yazi3 : vurgu ? Renk.Vurgu : Renk.Yazi2);
            Tema.YaziCiz(g, metin, Tema.Yazi(Tema.Pt.Govde), renk, new RectangleF(r.X + Tema.S(35), r.Y, r.Width - Tema.S(40), r.Height));
        }

        public static void AyracCiz(Graphics g, Rectangle r) => Tema.Ayrac(g, r.X + Tema.S(8), r.Right - Tema.S(8), r.Y + r.Height / 2);

        class Cizici : ToolStripRenderer
        {
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { e.Graphics.Clear(Renk.Yuzey); Cam.Baslik(e.Graphics, e.ToolStrip.Width, Math.Min(e.ToolStrip.Height, Tema.S(40)), Renk.Yuzey); }
            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) =>
                Tema.PencereKenari(e.Graphics, e.ToolStrip.ClientSize);
            protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }
            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                var o = e.Item;
                int pay = Tema.S(5);
                OgeCiz(e.Graphics, new Rectangle(pay, 0, o.Width - 2 * pay, o.Height), o.Text, o.Tag as string, o.Selected, o.Enabled);
            }
            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { }
            protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e) { }
            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) => AyracCiz(e.Graphics, new Rectangle(0, 0, e.Item.Width, e.Item.Height));
        }
    }

    /// <summary>Gri, yuvarlak zeminde yan yana seçenekler (görünüm seçici, sekmeler). Seçili olan beyaz ve hafif gölgeli.</summary>
    public class Segmentli : OdakliDenetim
    {
        readonly List<(string metin, string ikon)> secenekler = new List<(string, string)>();
        int secili, uzerinde = -1;
        public event EventHandler Degisti;
        public int Secili { get => secili; set { if (secili != value) { secili = value; Invalidate(); Degisti?.Invoke(this, EventArgs.Empty); } } }
        /// <summary>Yalnız ikonlu seçenekte her bölmenin genişliği.</summary>
        public int IkonGenislik = 30;

        public Segmentli(params (string metin, string ikon)[] l) : base(AccessibleRole.PageTabList)
        {
            secenekler.AddRange(l);
            Cursor = Cursors.Hand; Height = Tema.S(26);
            Boyutla();
        }

        protected override bool IsInputKey(Keys k) => k == Keys.Left || k == Keys.Right || base.IsInputKey(k);
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left && secili > 0) { Secili--; e.Handled = true; }
            else if (e.KeyCode == Keys.Right && secili < secenekler.Count - 1) { Secili++; e.Handled = true; }
            base.OnKeyDown(e);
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
                        float w = s.metin == "" ? Tema.S(IkonGenislik) : Tema.Olc(g, s.metin, f) + Tema.S(s.ikon != "" ? 42 : 22);
                        l.Add(new RectangleF(x, Tema.S(2), w, Height - Tema.S(4))); x += w;
                    }
            }
            else
            {
                foreach (var s in secenekler)
                {
                    float w = s.metin == "" ? Tema.S(IkonGenislik)
                        : TextRenderer.MeasureText(s.metin, f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width + Tema.S(s.ikon != "" ? 42 : 22);
                    l.Add(new RectangleF(x, Tema.S(2), w, Height - Tema.S(4))); x += w;
                }
            }
            bolmeler = l; bolmeYuk = Height; bolmeIkonG = IkonGenislik;
            return l;
        }

        /// <summary>Seçeneklerin yazısını değiştirir (ör. yanındaki sayılar); seçim yerinde kalır.</summary>
        public void Yazilar(params string[] yeni)
        {
            if (yeni.Length != secenekler.Count || yeni.SequenceEqual(secenekler.Select(s => s.metin))) return;
            for (int i = 0; i < yeni.Length; i++) secenekler[i] = (yeni[i], secenekler[i].ikon);
            bolmeler = null; Boyutla(); Invalidate();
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
                    Cam.Beyaz(g, new RectangleF(r.X + .5f, r.Y + .5f, r.Width - 1, r.Height - 1.5f), Tema.S(5), Enabled ? Renk.Yuzey : Renk.Alan, Renk.CizgiKoyu, Enabled);
                    if (OdakGorunur) Tema.OdakCiz(g, r, Tema.S(5));
                }
                else if (i == uzerinde) Tema.Doldur(g, r, Tema.S(5), Renk.HoverSaydam);
                var renk = !Enabled ? Renk.Yazi3 : i == secili ? Renk.Yazi : Renk.Yazi2;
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
    /// Alt alta işlem satırları (ayrıntı paneli, saat yanındaki panel). Kutusuz; üzerine gelinen satır açık gri olur.
    /// Satır: 16 px ikon, 13 px yazı, sağda küçük ipucu ("basılı tut", "1 kontrol"). Tehlikeli satır kırmızı.
    /// basiliTut: satır dolana kadar basılı tutulunca çalışır (fare, Enter ya da boşluk); kısa basışta <see cref="KisaBasildi"/>.
    /// </summary>
    public class KutuListesi : OdakliDenetim
    {
        class Satir { public string Metin, Ikon, Ipucu; public Color? IpucuRenk; public Action Tik; public bool Tehlike, Tut, Etkin = true; public RectangleF Alan; }
        readonly List<Satir> satirlar = new List<Satir>();
        int uzerinde = -1, basili = -1; float ilerleme; DateTime tutBas; bool tamam;
        Timer tutZaman;
        public int SatirYuksekligi = 28;
        public event Action<string> KisaBasildi;

        public KutuListesi() : base(AccessibleRole.List) { Height = 0; }

        // Kısa basışta satırın kendi içinde uyarı: ipucu 2 sn "dolana kadar tutun" olur
        int uyarSatir = -1; Timer uyarZaman;
        void KisaUyar(int i)
        {
            uyarSatir = i; Invalidate();
            if (uyarZaman == null) { uyarZaman = new Timer { Interval = 2000 }; uyarZaman.Tick += (s, a) => { uyarZaman.Stop(); uyarSatir = -1; Invalidate(); }; Disposed += (s, a) => uyarZaman.Dispose(); }
            uyarZaman.Stop(); uyarZaman.Start();
            KisaBasildi?.Invoke(satirlar[i].Metin);
        }

        int odak; bool tus;
        protected override bool IsInputKey(Keys k) => k == Keys.Up || k == Keys.Down || k == Keys.Enter || base.IsInputKey(k);
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)
            {
                int yon = e.KeyCode == Keys.Down ? 1 : -1, i = odak + yon;
                while (i >= 0 && i < satirlar.Count && !satirlar[i].Etkin) i += yon;
                if (i >= 0 && i < satirlar.Count) { TusBirak(false); odak = i; Invalidate(); }
                e.Handled = true;
            }
            else if ((e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) && odak < satirlar.Count && satirlar[odak].Etkin)
            {
                if (!tus) { tus = true; if (satirlar[odak].Tut) TutBaslat(odak); else satirlar[odak].Tik?.Invoke(); }
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }
        protected override void OnKeyUp(KeyEventArgs e) { if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) TusBirak(true); base.OnKeyUp(e); }
        protected override void OnLostFocus(EventArgs e) { TusBirak(false); base.OnLostFocus(e); }
        void TusBirak(bool uyar)
        {
            if (!tus) return; tus = false;
            int b = basili; basili = -1; Invalidate();
            if (uyar && b >= 0 && !tamam && b < satirlar.Count) KisaUyar(b);
        }
        void TutBaslat(int i)
        {
            basili = i; tamam = false; tutBas = DateTime.Now; ilerleme = 0;
            if (tutZaman == null) { tutZaman = new Timer { Interval = 15 }; tutZaman.Tick += (s, a) => TutAdim(); Disposed += (s, a) => tutZaman.Dispose(); }
            tutZaman.Start(); Invalidate();
        }

        public KutuListesi Ekle(string metin, string ikon, Action tik, string ipucu = "", bool tehlike = false, bool basiliTut = false, Color? ipucuRenk = null)
        {
            satirlar.Add(new Satir { Metin = metin, Ikon = ikon, Tik = tik, Ipucu = ipucu ?? "", Tehlike = tehlike, Tut = basiliTut, IpucuRenk = ipucuRenk });
            Height = satirlar.Count * Tema.S(SatirYuksekligi); Invalidate(); return this;
        }

        public void Temizle() { satirlar.Clear(); odak = 0; uyarSatir = -1; Height = 0; Invalidate(); }
        /// <summary>Satırı etkin/edilgin yapar (sıra numarasıyla).</summary>
        public void Etkin(int i, bool etkin) { if (i >= 0 && i < satirlar.Count) { satirlar[i].Etkin = etkin; Invalidate(); } }

        RectangleF Alan(int i) => new RectangleF(0, i * Tema.S(SatirYuksekligi), Width, Tema.S(SatirYuksekligi));
        int Bul(Point p) { for (int i = 0; i < satirlar.Count; i++) if (Alan(i).Contains(p) && satirlar[i].Etkin) return i; return -1; }

        protected override void OnMouseMove(MouseEventArgs e) { int i = Bul(e.Location); if (i != uzerinde) { uzerinde = i; Cursor = i >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { uzerinde = -1; basili = -1; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            basili = Bul(e.Location); tamam = false; tutBas = DateTime.Now; ilerleme = 0;
            if (basili >= 0) odak = basili;
            if (basili >= 0 && satirlar[basili].Tut) TutBaslat(basili);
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
            if (s.Tut) { if (!tamam) KisaUyar(i); return; }
            s.Tik?.Invoke();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            for (int i = 0; i < satirlar.Count; i++)
            {
                var s = satirlar[i]; var r = Alan(i);
                if (i == uzerinde || basili == i) Tema.Doldur(g, r, Tema.S(4), basili == i ? Renk.Basili : s.Tehlike ? Renk.HataZemin : Renk.Hover);
                if (i == odak && OdakGorunur) Tema.OdakCiz(g, r, Tema.S(4));
                if (s.Tut && ilerleme > 0 && (basili == i || (tamam && uzerinde == i)))
                    Tema.Doldur(g, new RectangleF(r.X, r.Y, r.Width * ilerleme, r.Height), Tema.S(4), Renk.Acik(s.Tehlike ? Renk.Hata : Renk.Mavi, 40));
                var renk = !s.Etkin ? Renk.Yazi3 : s.Tehlike ? Renk.Hata : Renk.Yazi;
                Tema.Ikon(g, s.Ikon, new RectangleF(r.X + Tema.S(6), r.Y, Tema.S(16), r.Height), 16, !s.Etkin ? Renk.AlanKenar : s.Tehlike ? Renk.HataKoyu : Renk.Yazi2);
                Tema.YaziCiz(g, s.Metin, Tema.Yazi(Tema.Pt.Govde), renk, new RectangleF(r.X + Tema.S(32), r.Y, r.Width - Tema.S(36), r.Height));
                if (i == uyarSatir)
                    Tema.YaziCiz(g, "dolana kadar tutun", Tema.YaziKalin(Tema.Pt.Etiket), Renk.TuruncuKoyu, new RectangleF(r.X, r.Y, r.Width - Tema.S(8), r.Height), StringAlignment.Far);
                else if (s.Ipucu != "")
                    Tema.YaziCiz(g, s.Ipucu, Tema.Yazi(Tema.Pt.Etiket), !s.Etkin ? Renk.Yazi3 : s.IpucuRenk ?? Renk.Yazi3, new RectangleF(r.X, r.Y, r.Width - Tema.S(8), r.Height), StringAlignment.Far);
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
            BackColor = Renk.Zemin; Padding = Tema.Pd(0, 1, 0, 1);
        }

        public T Ekle<T>(T c) where T : Control
        {
            c.BackColor = Renk.Zemin; Controls.Add(c); c.VisibleChanged += (s, e) => Diz();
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
            Tema.Ayrac(g, 0, Width, 0); Tema.Ayrac(g, 0, Width, Height - 1);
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

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);

        /// <summary>Çok satırlı, dikey çubuklu metin kutusunu sarar. sagPay: sağda çubuğa ayrılan yer.</summary>
        public static Panel Sar(TextBox ic, int sagPay)
        {
            const int SatirSay = 0xBA, IlkSatir = 0xCE, Kaydir = 0xB6;
            int sat = TextRenderer.MeasureText("Ağy", ic.Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Height, sb = SystemInformation.VerticalScrollBarWidth;
            Func<int, int> sor = m => (int)SendMessage(ic.Handle, m, IntPtr.Zero, IntPtr.Zero);
            var cubuk = new InceKaydirma(ic, () => new[] { sor(IlkSatir) * sat, sor(SatirSay) * sat, ic.ClientSize.Height / sat * sat },
                v => SendMessage(ic.Handle, Kaydir, IntPtr.Zero, (IntPtr)((int)Math.Round(v / (double)sat) - sor(IlkSatir)))) { BackColor = ic.BackColor };
            // Metin kutusu kendi çubuğunu gizleyen dar bir kırpma panelinde durur; ince çubuk yazının dışındadır
            var kutu = new Panel { BackColor = ic.BackColor }; var kirp = new Panel { BackColor = ic.BackColor };
            kirp.Controls.Add(ic); kutu.Controls.Add(cubuk); kutu.Controls.Add(kirp);
            kutu.Resize += (s, e) =>
            {
                kirp.SetBounds(0, 0, kutu.Width - sagPay, kutu.Height); ic.SetBounds(0, 0, kirp.Width + sb, kutu.Height);
                cubuk.SetBounds(kutu.Width - cubuk.Width, 0, cubuk.Width, kutu.Height);
            };
            ic.MouseWheel += (s, e) => { try { ic.BeginInvoke((Action)(() => cubuk.Esitle())); } catch { } };
            ic.KeyUp += (s, e) => cubuk.Esitle(); ic.MouseMove += (s, e) => { if (e.Button != MouseButtons.None) cubuk.Esitle(); };
            return kutu;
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
            if (opaklik < 0.9f && d[1] > d[2] + 1) opaklik = 0.9f;
            Invalidate();
            if (hemen) Update();
        }

        void Denetle()
        {
            if (!Calismali()) { zaman.Stop(); return; }
            var d = oku(); bool gerek = d[1] > d[2] + 1;
            if (d[0] != sonDeger) { if (sonDeger >= 0) sonHareket = DateTime.Now; sonDeger = d[0]; Invalidate(); }
            bool yeni = (DateTime.Now - sonHareket).TotalMilliseconds < 1200;
            float hedef = !gerek ? 0f : (uzerinde || surukle) ? 1f : yeni ? 0.9f : 0.6f;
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
            float opaklik = Ortak.Yalitim.Etkin ? Math.Max(this.opaklik, 0.6f) : this.opaklik; // önizlemede zamanlayıcı çalışmaz: çubuk duruk hâliyle görünsün
            if (opaklik < 0.02f) return;
            var r = Basparmak(oku()); if (r.IsEmpty) return;
            Tema.Kaliteli(e.Graphics);
            using (var yol = Tema.Yuvarlak(r, r.Width / 2f))
            using (var b = new SolidBrush(Color.FromArgb((int)(opaklik * (uzerinde || surukle ? 170 : 125)), Renk.Yazi2))) e.Graphics.FillPath(b, yol);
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
