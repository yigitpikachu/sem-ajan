// Notların ortak denetimleri: liste, yazma alanı, kopyalama düğmeleri. Masaüstündeki panel (açık/koyu) ve Notlar penceresi aynı parçaları kullanır.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.Mantik;

namespace Sem.Yonetici
{
    class NotRenk
    {
        public Color Zemin, Yazi, Yazi2, Cizgi, Uzerinde, Vurgu, Secili, Hata; public bool Koyu_;
        static Color O(Color c) => Color.FromArgb(255, c);
        // Her pencere kendi örneğini alır: görünüm değişince Gorunus.Cevir içindeki renkleri yerinde çevirir
        static NotRenk Kur(RenkTakimi t) => new NotRenk { Koyu_ = t.KoyuMu, Zemin = t.Zemin, Yazi = t.Yazi, Yazi2 = t.Yazi2, Cizgi = t.Cizgi, Uzerinde = t.Hover, Vurgu = t.Vurgu, Secili = t.VurguZemin, Hata = t.HataKoyu };
        /// <summary>Uygulamanın o anki görünümü (Notlar penceresi).</summary>
        public static NotRenk Uygulama() => Kur(Renk.Takim);
        /// <summary>Masaüstü kartından açılan panel: kartın rengi.</summary>
        public static NotRenk Acik() => Kur(RenkTakimi.Acik);
        public static NotRenk Koyu() => KoyuKur();
        static NotRenk KoyuKur()
        {
            var p = Ajan.IsKartiCizim.Palet.Koyu; return new NotRenk { Koyu_ = true, Zemin = O(p.Zemin), Yazi = O(p.Yazi), Yazi2 = O(p.Yazi2), Cizgi = p.Cizgi, Uzerinde = p.Uzerinde, Vurgu = O(p.Vurgu), Hata = O(p.Hata), Secili = Renk.Karistir(O(p.Zemin), O(p.Vurgu), .2) };
        }
    }

    static class Pano
    {
        /// <summary>Panoyu o an başka program tutuyorsa kısa süre yeniden dener.</summary>
        public static bool Kopyala(string s) { try { Clipboard.SetDataObject(s, true, 5, 60); return true; } catch (System.Runtime.InteropServices.ExternalException) { return false; } }
    }

    /// <summary>Yalnız simgeli küçük düğme.</summary>
    class NotDugme : OdakliDenetim
    {
        readonly NotRenk r; string ikon; bool ustunde, basili, secili;
        public string Simge { get => ikon; set { ikon = value; Invalidate(); } }
        /// <summary>Açık seçim (ör. masaüstünde gösteriliyor).</summary>
        public bool Secili { get => secili; set { secili = value; Invalidate(); } }
        public NotDugme(NotRenk r, string ikon, string ad) : base(AccessibleRole.PushButton) { this.r = r; this.ikon = ikon; AccessibleName = ad; Size = Tema.S(28, 28); Cursor = Cursors.Hand; }
        protected override void OnMouseEnter(EventArgs e) { ustunde = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { ustunde = basili = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { basili = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { basili = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { e.Handled = true; OnClick(EventArgs.Empty); } base.OnKeyDown(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g); var k = new RectangleF(0, 0, Width, Height); if (basili) k.Inflate(-Tema.S(1), -Tema.S(1));
            if (secili) Tema.Doldur(g, k, Tema.S(Olcu.Yaricap), r.Secili); else if (ustunde && Enabled) Tema.Doldur(g, k, Tema.S(Olcu.Yaricap), r.Uzerinde);
            Tema.Ikon(g, ikon, k, 16, !Enabled ? Color.FromArgb(90, r.Yazi2) : secili ? r.Vurgu : ustunde ? r.Yazi : r.Yazi2, 1.7f);
            if (OdakGorunur) Tema.OdakCiz(g, k, Tema.S(Olcu.Yaricap));
        }
    }

    /// <summary>Arama kutusu (koyu panelde de çalışır).</summary>
    class NotArama : Panel
    {
        public readonly TextBox Kutu; readonly NotRenk r;
        public NotArama(NotRenk r)
        {
            this.r = r; DoubleBuffered = true; BackColor = r.Zemin; Height = Tema.S(32); Cursor = Cursors.IBeam;
            Kutu = new MetinKutusu { SolukYazi = "Notlarda ara", SolukRenk = r.Yazi2, BorderStyle = BorderStyle.None, Font = Tema.Yazi(Tema.Pt.Govde), BackColor = r.Uzerinde, ForeColor = r.Yazi, AccessibleName = "Notlarda ara" }; Controls.Add(Kutu);
            if (Tema.Mono) { var ip = Yazi.Etiket("Notlarda ara", Tema.Pt.Govde, false, r.Yazi2); ip.BackColor = r.Uzerinde; ip.Location = new Point(Tema.S(30), Tema.S(7)); Controls.Add(ip); ip.BringToFront(); Kutu.TextChanged += (s, e) => ip.Visible = Kutu.TextLength == 0; } // önizleme: sistemin soluk yazısı yalnız Windows'ta
            Click += (s, e) => Kutu.Focus(); Kutu.TextChanged += (s, e) => Invalidate(); Resize += (s, e) => { Kutu.SetBounds(Tema.S(32), (Height - Kutu.Height) / 2, Width - Tema.S(42), Kutu.Height); Invalidate(); };
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g); Tema.Doldur(g, new RectangleF(0, 0, Width, Height), Tema.S(8), r.Uzerinde); Tema.Ikon(g, Ik.Ara, new RectangleF(Tema.S(9), 0, Tema.S(16), Height), 14, r.Yazi2, 1.8f);
        }
    }

    /// <summary>Not listesi: başlık, altında devamı ve tarih; sağda masaüstünde gösterme iğnesi.</summary>
    class NotListesi : CizimListesi
    {
        readonly NotRenk r; readonly Ipucu ipucu = new Ipucu { InitialDelay = 500 }; bool igneUstunde;
        /// <summary>Pencerede tek tık seçer; panelde tek tık notu açar.</summary>
        readonly bool panel;
        public string Aranan = ""; public bool Silinenler;
        /// <summary>Not açılsın (panelde tık, her ikisinde Enter) ya da iğnesine basıldı.</summary>
        public event Action<NotKaydi> Ac, Igne;
        public NotListesi(NotRenk r, bool panel) { this.r = r; this.panel = panel; BackColor = r.Zemin; ItemHeight = Tema.S(52); AccessibleName = "Notlar"; }
        public NotKaydi Secili => SelectedItem as NotKaydi;

        int Gen => Math.Min(Width, Parent?.Width ?? Width) - Tema.S(12);
        RectangleF IgneAlani(Rectangle s) => new RectangleF(Gen - Tema.S(34), s.Y + (s.Height - Tema.S(28)) / 2f, Tema.S(28), Tema.S(28));
        NotKaydi Altta(Point p, out bool igne)
        {
            int i = IndexFromPoint(p); igne = false; if (i < 0 || i >= Items.Count || !GetItemRectangle(i).Contains(p)) return null;
            igne = !Silinenler && IgneAlani(GetItemRectangle(i)).Contains(p); return (NotKaydi)Items[i];
        }

        public void Doldur(List<NotKaydi> l, string secili)
        {
            int ust = TopIndex; BeginUpdate(); Items.Clear(); foreach (var n in l) Items.Add(n);
            int i = l.FindIndex(n => n.Id == secili); if (i >= 0) SelectedIndex = i;
            if (ust > 0 && ust < Items.Count) TopIndex = ust; EndUpdate(); Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e); var n = Altta(e.Location, out bool igne); Cursor = n == null ? Cursors.Default : Cursors.Hand;
            if (igne != igneUstunde) { igneUstunde = igne; SatirYenile(Uzerinde); ipucu.SetToolTip(this, igne ? n.Masaustu ? "Masaüstünden kaldır" : "Masaüstünde göster" : ""); }
        }
        protected override void OnMouseDown(MouseEventArgs e) { Altta(e.Location, out bool igne); if (!igne) base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e); if (e.Button != MouseButtons.Left) return; var n = Altta(e.Location, out bool igne); if (n == null) return;
            if (!igne && panel) Ac?.Invoke(n); // iğneyi WndProc işler
        }
        // Liste iletileri sistemde işlenir: iğneye basınca satır seçilmesin
        protected override void WndProc(ref Message m)
        {
            if ((m.Msg == 0x201 || m.Msg == 0x203) && m.LParam != IntPtr.Zero) { long l = m.LParam.ToInt64(); var p = new Point((short)(l & 0xFFFF), (short)(l >> 16 & 0xFFFF)); var n = Altta(p, out bool igne); if (igne) { if (!Focused) Focus(); Igne?.Invoke(n); return; } }
            base.WndProc(ref m);
        }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Enter && Secili != null) { e.Handled = e.SuppressKeyPress = true; Ac?.Invoke(Secili); } base.OnKeyDown(e); }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            if (Tema.Mono) { Satir(e.Graphics, e.Bounds, e.Index, (e.State & DrawItemState.Selected) != 0); return; }
            using (var bg = BufferedGraphicsManager.Current.Allocate(e.Graphics, e.Bounds)) { Satir(bg.Graphics, e.Bounds, e.Index, (e.State & DrawItemState.Selected) != 0); bg.Render(); }
        }

        void Satir(Graphics g, Rectangle b, int i, bool secili)
        {
            var n = (NotKaydi)Items[i]; Tema.Kaliteli(g); using (var f = new SolidBrush(r.Zemin)) g.FillRectangle(f, b);
            bool ust = i == Uzerinde; var satir = new RectangleF(0, b.Y + Tema.S(1), Gen, b.Height - Tema.S(2));
            if (secili) Tema.Doldur(g, satir, Tema.S(8), r.Secili); else if (ust) Tema.Doldur(g, satir, Tema.S(8), r.Uzerinde);
            float x = Tema.S(12), sag = Gen - Tema.S(Silinenler ? 12 : 40); var kucuk = Tema.Yazi(Tema.Pt.Ikincil);
            var tarih = Silinenler ? NotMantik.KalanGun(n.Silinme ?? DateTime.UtcNow, DateTime.UtcNow) + " gün sonra kalkar" : NotMantik.Tarih(n.Degisme, DateTime.Now); float tg = Tema.Olc(g, tarih, kucuk) + 1;
            Tema.YaziCiz(g, NotMantik.Baslik(n.Metin), Tema.YaziKalin(Tema.Pt.Govde), r.Yazi, new RectangleF(x, b.Y + Tema.S(7), sag - x, Tema.S(20)));
            var on = Silinenler ? "" : n.Gonderilen ? "Yönetimden" : n.Pcler.Count > 0 ? "Gönderildi" : n.IsGunu != null ? "Yapılacaklar'da" : ""; float ox = x;
            Tema.YaziCiz(g, tarih, kucuk, r.Yazi2, new RectangleF(ox, b.Y + Tema.S(27), tg, Tema.S(17))); ox += tg + Tema.S(8);
            if (on != "") { float w = Tema.Olc(g, on, kucuk) + 1; Tema.YaziCiz(g, on, kucuk, r.Vurgu, new RectangleF(ox, b.Y + Tema.S(27), w, Tema.S(17))); ox += w + Tema.S(8); }
            if (sag - ox > Tema.S(24)) Tema.YaziCiz(g, NotMantik.Ozet(n.Metin, Aranan), kucuk, r.Yazi2, new RectangleF(ox, b.Y + Tema.S(27), sag - ox, Tema.S(17)));
            if (Silinenler) return;
            var ig = IgneAlani(b); if (ust && igneUstunde) Tema.Doldur(g, ig, Tema.S(Olcu.Yaricap), Color.FromArgb(r.Koyu_ ? 40 : 24, r.Yazi2));
            if (n.Masaustu || ust || secili) Tema.Ikon(g, Ik.Igne, ig, 15, n.Masaustu ? r.Vurgu : r.Yazi2, 1.7f);
        }

        protected override void BosCiz(Graphics g)
        {
            Tema.Kaliteli(g); string b = Aranan != "" ? "Sonuç yok" : Silinenler ? "Silinen not yok" : "Henüz not yok", a = Aranan != "" ? "Başka bir kelime deneyin." : Silinenler ? "Silinen notlar 30 gün burada durur." : "Telefon, şifre, kısa bilgiler için.";
            int cap = Tema.S(40), y = Math.Max(Tema.S(16), (int)(ClientSize.Height * .3) - cap / 2); var d = new RectangleF((Gen - cap) / 2f, y, cap, cap);
            Tema.Doldur(g, d, Tema.S(Olcu.KartYaricap), r.Uzerinde); Tema.Ikon(g, Aranan != "" ? Ik.Ara : Silinenler ? Ik.Sil : Ik.Not, d, 19, r.Yazi2);
            Tema.YaziCiz(g, b, Tema.YaziKalin(Tema.Pt.Govde), r.Yazi, new RectangleF(0, d.Bottom + Tema.S(10), Gen, Tema.S(20)), StringAlignment.Center);
            Tema.YaziCiz(g, a, Tema.Yazi(Tema.Pt.Ikincil), r.Yazi2, new RectangleF(Tema.S(12), d.Bottom + Tema.S(32), Gen - Tema.S(24), Tema.S(40)), StringAlignment.Center, StringAlignment.Near, false);
        }
        protected override void Dispose(bool d) { if (d) ipucu.Dispose(); base.Dispose(d); }
    }

    /// <summary>Nottaki telefon, IBAN gibi bilgiler: tıklayınca kopyalanır. En çok iki sıra.</summary>
    class NotCipleri : OdakliDenetim
    {
        readonly NotRenk r; List<NotBilgisi> l = new List<NotBilgisi>(); readonly List<RectangleF> yer = new List<RectangleF>(); int ustunde = -1, odak; string kopyalanan = "";
        readonly Timer zaman = new Timer { Interval = 1600 };
        public NotCipleri(NotRenk r) : base(AccessibleRole.PushButton) { this.r = r; Height = 0; zaman.Tick += (s, e) => { zaman.Stop(); kopyalanan = ""; Invalidate(); }; }
        public void Doldur(string metin)
        {
            var y = NotMantik.Bilgiler(metin); if (y.Select(x => x.Goster).SequenceEqual(l.Select(x => x.Goster))) return;
            l = y; odak = 0; AccessibleName = "Kopyala: " + string.Join(", ", l.Select(x => x.Goster)); Diz();
        }
        void Diz()
        {
            yer.Clear(); float x = 0, y = 0, h = Tema.S(26); int sira = 0;
            using (var g = CreateGraphics())
                foreach (var b in l)
                {
                    float w = Math.Min(Width, Tema.Olc(g, b.Goster, Tema.Yazi(Tema.Pt.Ikincil)) + Tema.S(36)); if (x > 0 && x + w > Width) { if (++sira == 2) break; x = 0; y += h + Tema.S(6); }
                    yer.Add(new RectangleF(x, y, w, h)); x += w + Tema.S(6);
                }
            int yeni = yer.Count == 0 ? 0 : (int)(y + h); TabStop = yer.Count > 0; if (Height != yeni) Height = yeni; Invalidate();
        }
        int gen = -1; protected override void OnResize(EventArgs e) { base.OnResize(e); if (r != null && gen != Width) { gen = Width; Diz(); } }
        void Kopyala(int i) { if (i < 0 || i >= yer.Count || !Pano.Kopyala(l[i].Kopya)) return; kopyalanan = l[i].Kopya; zaman.Stop(); zaman.Start(); Invalidate(); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int i = yer.FindIndex(a => a.Contains(e.Location)); if (i != ustunde) { ustunde = i; Cursor = i < 0 ? Cursors.Default : Cursors.Hand; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); ustunde = -1; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (e.Button == MouseButtons.Left) Kopyala(yer.FindIndex(a => a.Contains(e.Location))); }
        protected override bool IsInputKey(Keys k) => k == Keys.Left || k == Keys.Right || base.IsInputKey(k);
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right) { odak = Math.Max(0, Math.Min(yer.Count - 1, odak + (e.KeyCode == Keys.Left ? -1 : 1))); Invalidate(); e.Handled = true; }
            else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { Kopyala(odak); e.Handled = true; }
            base.OnKeyDown(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            for (int i = 0; i < yer.Count; i++)
            {
                bool tamam = kopyalanan == l[i].Kopya; Tema.Doldur(g, yer[i], Tema.S(8), i == ustunde ? r.Secili : r.Uzerinde);
                Tema.Ikon(g, tamam ? Ik.Tik : Ik.Kopyala, new RectangleF(yer[i].X + Tema.S(8), yer[i].Y, Tema.S(14), yer[i].Height), 13, r.Vurgu, 1.8f);
                Tema.YaziCiz(g, tamam ? "Kopyalandı" : l[i].Goster, Tema.Yazi(Tema.Pt.Ikincil), r.Vurgu, new RectangleF(yer[i].X + Tema.S(27), yer[i].Y, yer[i].Width - Tema.S(34), yer[i].Height));
                if (OdakGorunur && i == odak) Tema.OdakCiz(g, yer[i], Tema.S(8));
            }
        }
        protected override void Dispose(bool d) { if (d) zaman.Dispose(); base.Dispose(d); }
    }

    /// <summary>"Not silindi · Geri al": 8 saniye görünür.</summary>
    class NotGeriAl : OdakliDenetim
    {
        readonly NotRenk r; readonly Timer zaman = new Timer { Interval = 8000 }; string id, yazi = ""; public event Action GeriAlindi;
        public NotGeriAl(NotRenk r) : base(AccessibleRole.PushButton) { this.r = r; Height = Tema.S(32); Visible = false; Cursor = Cursors.Hand; AccessibleName = "Not silindi, geri al"; zaman.Tick += (s, e) => { zaman.Stop(); Visible = false; }; }
        public void Goster(string id, bool gonderilen) { this.id = id; yazi = gonderilen ? "Not kaldırıldı" : "Not silindi"; Visible = true; BringToFront(); zaman.Stop(); zaman.Start(); Invalidate(); }
        protected override void OnClick(EventArgs e) { base.OnClick(e); try { NotDeposu.GeriAl(id); } catch (IOException) { return; } catch (UnauthorizedAccessException) { return; } zaman.Stop(); Visible = false; GeriAlindi?.Invoke(); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; OnClick(EventArgs.Empty); } base.OnKeyDown(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g); var k = new RectangleF(0, 0, Width, Height); Tema.Doldur(g, k, Tema.S(8), r.Uzerinde);
            Tema.YaziCiz(g, yazi, Tema.Yazi(Tema.Pt.Ikincil), r.Yazi, new RectangleF(Tema.S(12), 0, Width, Height)); Tema.YaziCiz(g, "Geri al", Tema.YaziKalin(Tema.Pt.Ikincil), r.Vurgu, new RectangleF(0, 0, Width - Tema.S(12), Height), StringAlignment.Far);
            if (OdakGorunur) Tema.OdakCiz(g, k, Tema.S(8));
        }
        protected override void Dispose(bool d) { if (d) zaman.Dispose(); base.Dispose(d); }
    }

    /// <summary>
    /// Notun yazıldığı alan. Kaydet düğmesi yoktur: yazmaya ara verince (yarım saniye) ya da aralıksız yazarken 2 saniyede bir kaydeder.
    /// Kaydedilemezse yazı alanda kalır, durum satırında yazar ve yeniden denenir.
    /// </summary>
    class NotDuzenleyici : Panel
    {
        readonly NotRenk r; public readonly TextBox Kutu; readonly Panel sar; readonly NotCipleri cipler; readonly Label durum, bosYazi;
        /// <summary>Hızlı notta sol üstteki ad.</summary>
        public readonly Label Baslik;
        public readonly NotDugme Geri, Kopyala, Igne, Is, Gonder, Sil, Kapat;
        readonly Timer kayit = new Timer { Interval = 500 }; DateTime? ilkDegisim; bool yukleniyor; readonly Ipucu ipucu = new Ipucu { InitialDelay = 400 };
        /// <summary>enUzun: açıldığından beri kaydedilen en uzun hâl; içi boşaltılıp silinen not bununla geri gelir.</summary>
        string id = "", kayitli, enUzun; bool gonderilen; DateTime? silinme;
        public string NotId => id;
        public bool Gonderilen => gonderilen;
        /// <summary>Kaydedilmemiş yazı var.</summary>
        public bool Degisti { get; private set; }
        /// <summary>Durum satırının başındaki ek bilgi (ör. gönderildiği bilgisayarlar).</summary>
        public Func<string, string> EkBilgi;
        /// <summary>Not kaydedildi ya da seçimleri değişti.</summary>
        public event Action Kaydedildi;
        /// <summary>Not silindi (içi boşaltılıp kapatılan not da silinenlere gider).</summary>
        public event Action<string, bool> Silindi;

        public NotDuzenleyici(NotRenk r, bool panel)
        {
            this.r = r; BackColor = r.Zemin; DoubleBuffered = true;
            Kutu = new TextBox { Multiline = true, AcceptsReturn = true, WordWrap = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, BackColor = r.Zemin, ForeColor = r.Yazi, Font = Tema.Yazi(Tema.Pt.Okuma), MaxLength = NotMantik.EnCokUzunluk, AccessibleName = "Not" };
            sar = InceKaydirma.Sar(Kutu, Tema.S(14)); cipler = new NotCipleri(r);
            durum = Yazi.Etiket("", Tema.Pt.Ikincil, false, r.Yazi2, false); durum.AutoEllipsis = true; durum.TextAlign = ContentAlignment.MiddleLeft;
            NotDugme D(string ikon, string ad) { var b = new NotDugme(r, ikon, ad); ipucu.SetToolTip(b, ad); Controls.Add(b); return b; }
            Geri = D(Ik.Sol, "Tüm notlar"); Kopyala = D(Ik.Kopyala, "Notu kopyala"); Igne = D(Ik.Igne, "Masaüstünde göster"); Is = D(Ik.Takvim, "Tarih ver, Yapılacaklar'a ekle…"); Gonder = D(Ik.Gonder, "Bilgisayara gönder…"); Sil = D(Ik.Sil, "Sil"); Kapat = D(Ik.Kapat, "Kapat");
            Geri.Visible = Kapat.Visible = panel; Gonder.Visible = false; Controls.AddRange(new Control[] { sar, cipler, durum });
            Baslik = Yazi.Etiket("Yeni not", Tema.Pt.Baslik, true, r.Yazi); Baslik.Visible = false; Baslik.Location = new Point(Tema.S(14), Tema.S(11)); Controls.Add(Baslik);
            // Yazma imleci görünsün diye bir iki nokta sağdan başlar
            bosYazi = Yazi.Etiket("Notunuzu yazın…", Tema.Pt.Okuma, false, r.Yazi2); bosYazi.BackColor = r.Zemin; bosYazi.Cursor = Cursors.IBeam; bosYazi.Location = new Point(Tema.S(19), Tema.S(46)); Controls.Add(bosYazi); bosYazi.BringToFront();
            bosYazi.MouseDown += (s, e) => Kutu.Focus(); Kutu.TextChanged += (s, e) => bosYazi.Visible = Kutu.TextLength == 0;
            Kutu.TextChanged += (s, e) => { if (yukleniyor) return; Degisti = true; if (ilkDegisim == null) ilkDegisim = DateTime.UtcNow; durum.ForeColor = r.Yazi2; kayit.Stop(); if ((DateTime.UtcNow - ilkDegisim.Value).TotalSeconds >= 2) Kaydet(); else { kayit.Interval = 500; kayit.Start(); } Dugmeler(); };
            Kutu.KeyDown += (s, e) => { if (e.Control && e.KeyCode == Keys.A) { Kutu.SelectAll(); e.SuppressKeyPress = true; } };
            kayit.Tick += (s, e) => { kayit.Stop(); Kaydet(); };
            cipler.SizeChanged += (s, e) => PerformLayout();
            Kopyala.Click += (s, e) => { if (Pano.Kopyala(Kutu.Text.Trim())) { Kopyala.Simge = Ik.Tik; var t = new Timer { Interval = 1600 }; t.Tick += (a, b) => { t.Dispose(); if (!Kopyala.IsDisposed) Kopyala.Simge = Ik.Kopyala; }; t.Start(); } };
            Igne.Click += (s, e) => { if (Kaydet() && Dene(() => NotDeposu.MasaustuYaz(id, !Igne.Secili))) { Igne.Secili = !Igne.Secili; IgneIpucu(); Kaydedildi?.Invoke(); } };
            Sil.Click += (s, e) => SilTikla();
            Yukle(null);
        }

        void IgneIpucu() { Igne.AccessibleName = Igne.Secili ? "Masaüstünden kaldır" : "Masaüstünde göster"; ipucu.SetToolTip(Igne, Igne.AccessibleName); }

        /// <summary>Notu açar; null: yeni not. Önceki not <see cref="Bitir"/> ile kapatılmış olmalı.</summary>
        public void Yukle(NotKaydi n)
        {
            kayit.Stop(); ilkDegisim = null; Degisti = false; yukleniyor = true;
            id = n?.Id ?? NotDeposu.YeniId(); kayitli = enUzun = n?.Metin; gonderilen = n?.Gonderilen == true; silinme = n?.Silinme;
            Kutu.Text = (n?.Metin ?? "").Replace("\n", "\r\n"); Kutu.ReadOnly = gonderilen || n?.Silinme != null; Kutu.BackColor = r.Zemin; Kutu.ClearUndo(); Kutu.SelectionStart = Kutu.TextLength; Kutu.SelectionLength = 0; if (Kutu.IsHandleCreated) Kutu.ScrollToCaret();
            Igne.Secili = n?.Masaustu ?? true; IgneIpucu(); Sil.AccessibleName = gonderilen ? "Bu bilgisayardan kaldır" : "Sil"; ipucu.SetToolTip(Sil, Sil.AccessibleName);
            yukleniyor = false; cipler.Doldur(Kutu.Text); Dugmeler(); DurumYaz(); PerformLayout();
        }

        /// <summary>Başka yerde değişen (kart, panel) ve burada değiştirilmemiş notu tazeler.</summary>
        public void Tazele()
        {
            if (Degisti || kayitli == null) return; NotKaydi n; try { n = NotDeposu.Getir(id); } catch (IOException) { return; }
            if (n == null || n.Silinme != null) return;
            if (n.Metin != kayitli) { int yer = Kutu.SelectionStart; Yukle(n); Kutu.SelectionStart = Math.Min(yer, Kutu.TextLength); } else { Igne.Secili = n.Masaustu; IgneIpucu(); DurumYaz(); }
        }

        bool Bos => Kutu.Text.Trim() == "";
        void Dugmeler() { Kopyala.Enabled = !Bos; Igne.Enabled = Is.Enabled = Gonder.Enabled = Sil.Enabled = kayitli != null; }

        public void DurumYaz() { durum.ForeColor = r.Yazi2; durum.Text = silinme != null ? NotMantik.KalanGun(silinme.Value, DateTime.UtcNow) + " gün içinde geri alabilirsiniz" : gonderilen ? "Yönetimden geldi, değiştirilemez" : kayitli == null ? "Yazdıkça kendiliğinden kaydedilir" : Degisti ? "Kaydediliyor…" : EkBilgi?.Invoke(id) is string s && s != "" ? s : "Kaydedildi"; }

        bool Dene(Action a)
        {
            try { a(); return true; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { durum.ForeColor = r.Hata; durum.Text = "Kaydedilemedi, yeniden deneniyor"; return false; }
        }

        /// <summary>Bekleyen yazıyı hemen kaydeder. Boş not yazılmaz (kapatılırken silinenlere gider).</summary>
        public bool Kaydet()
        {
            kayit.Stop(); if (!Degisti || gonderilen) return true;
            cipler.Doldur(Kutu.Text); if (Bos) { ilkDegisim = null; return true; }
            var m = NotMantik.Duzelt(Kutu.Text);
            if (!Dene(() => NotDeposu.MetinYaz(id, m, kayitli))) { kayit.Interval = 2000; kayit.Start(); return false; }
            kayitli = m; if (m.Length >= (enUzun ?? "").Length) enUzun = m; Degisti = false; ilkDegisim = null; Dugmeler(); DurumYaz(); Kaydedildi?.Invoke(); return true;
        }

        /// <summary>Notu kapatmadan önce: yazıyı kaydeder; içi boşaltıldıysa eski metniyle silinenlere taşır. Kaydedilemezse false.</summary>
        public bool Bitir()
        {
            if (gonderilen || !Degisti) return true;
            if (!Bos) return Kaydet();
            kayit.Stop(); if (kayitli != null) { if (!Dene(() => NotDeposu.Sil(id, enUzun))) return false; Degisti = false; kayitli = null; Silindi?.Invoke(id, false); }
            Degisti = false; return true;
        }

        void SilTikla()
        {
            if (kayitli == null) return; if (!Bos && !Kaydet()) return; var bosaltilan = Bos ? enUzun : null;
            if (!Dene(() => NotDeposu.Sil(id, bosaltilan))) return; kayit.Stop(); Degisti = false; var s = id; kayitli = null; Silindi?.Invoke(s, gonderilen);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e); if (durum == null || Kapat == null) return; int x = Width - Tema.S(8), dy = Tema.S(8), kenar = Tema.S(16);
            Geri.Location = new Point(Tema.S(8), dy);
            foreach (var b in new[] { Kapat, Sil, Gonder, Is, Igne, Kopyala }) { if (!Tema.KendiGorunur(b)) continue; x -= b.Width; b.Location = new Point(x, dy); x -= Tema.S(2); }
            durum.SetBounds(kenar, Height - Tema.S(32), Width - 2 * kenar, Tema.S(24));
            cipler.SetBounds(kenar, durum.Top - cipler.Height - (cipler.Height > 0 ? Tema.S(6) : 0), Width - 2 * kenar, cipler.Height);
            int ust = Tema.S(46); sar.SetBounds(kenar, ust, Width - kenar - Tema.S(4), Math.Max(0, cipler.Top - Tema.S(8) - ust));
        }

        protected override void Dispose(bool d) { if (d) { kayit.Dispose(); ipucu.Dispose(); } base.Dispose(d); }
    }
}
