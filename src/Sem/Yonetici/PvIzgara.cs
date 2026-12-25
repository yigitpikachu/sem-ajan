// Polis Vakfı: evrak durumu tablosu (öğrenci x ay) ve eksik bordro listesi.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.PolisVakfi;

namespace Sem.Yonetici
{
    /// <summary>
    /// Satır öğrenci, sütun ay. Tam ay tik, eksik ay açık turuncu zeminde eksiğin adı, atlanan ay çizgi: durum yalnız renkle anlatılmaz.
    /// Fareyle ya da oklarla gezilir, tıklama ve Enter o ayın evrakını açar. Başlık ve fatura toplamı kaymaz.
    /// </summary>
    class PvIzgara : CizimListesi
    {
        public List<string> Aylar = new List<string>();
        public Func<(string ikon, string baslik, string alt)> Bos;
        public event Action<PvOgrenci, string> Ac;
        int sutun, ustSutun = -1;
        readonly Ipucu ipucu = new Ipucu { ShowAlways = true, InitialDelay = 250, ReshowDelay = 100, AutoPopDelay = 20000 };
        string sonIpucu = "";

        public PvIzgara() { ItemHeight = Tema.S(36); AccessibleName = "Evrak durumu"; }
        protected override void Dispose(bool d) { if (d) ipucu.Dispose(); base.Dispose(d); }
        int Gen => Math.Min(Width, Parent?.Width ?? Width) - Tema.S(12);

        public static (float x, float w) Yer(int genislik, int ayAdet, int i)
        {
            float ad = Math.Max(Tema.S(150), Math.Min(Tema.S(240), genislik * .23f)), w = (genislik - ad) / Math.Max(1, ayAdet);
            return i < 0 ? (0, ad) : (ad + i * w, w);
        }
        public int Sutun { get => sutun; set { int y = Math.Max(0, Math.Min(Aylar.Count - 1, value)); if (y != sutun) { sutun = y; SatirYenile(SelectedIndex); } } }

        int SutunBul(Point p) { for (int i = 0; i < Aylar.Count; i++) { var (x, w) = Yer(Gen, Aylar.Count, i); if (p.X >= x && p.X < x + w) return i; } return -1; }
        int SatirBul(Point p) { int i = IndexFromPoint(p); return i >= 0 && i < Items.Count && GetItemRectangle(i).Contains(p) ? i : -1; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = SatirBul(e.Location), c = i < 0 ? -1 : SutunBul(e.Location);
            if (c != ustSutun) { ustSutun = c; SatirYenile(i); }
            var imlec = c >= 0 ? Cursors.Hand : Cursors.Default; if (Cursor != imlec) Cursor = imlec;
            var t = c >= 0 ? Ipucu((PvOgrenci)Items[i], Aylar[c]) : "";
            if (t != sonIpucu) { sonIpucu = t; ipucu.SetToolTip(this, t); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { ustSutun = -1; base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int i = SatirBul(e.Location), c = SutunBul(e.Location);
            if (e.Button != MouseButtons.Left || i < 0 || c < 0) return;
            Sutun = c; Ac?.Invoke((PvOgrenci)Items[i], Aylar[c]);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            // Sağ / sol sütun değiştirir (ListBox'ta satır değiştirirdi)
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right) { e.Handled = true; Sutun += e.KeyCode == Keys.Right ? 1 : -1; }
            else if (e.KeyCode == Keys.Enter && SelectedItem is PvOgrenci o && sutun < Aylar.Count) { e.Handled = true; Ac?.Invoke(o, Aylar[sutun]); }
            base.OnKeyDown(e);
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); if (SelectedIndex < 0 && Items.Count > 0) SelectedIndex = 0; SatirYenile(SelectedIndex); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); SatirYenile(SelectedIndex); }

        static string Ipucu(PvOgrenci o, string kod)
        {
            var a = o.Ay(kod); var t = o.Ad + ", " + PvMantik.AyAdi(kod);
            if (a == null || a.Durum == PvAyDurum.Gerekmiyor) return t + "\nBu ay BEP ya da fatura yok, atlanır.";
            t += a.Eksikler.Count == 0 ? "\nBütün belgeler tam." : "\nEksik: " + string.Join(", ", a.Eksikler.Select(PvYazi.Tur));
            foreach (var d in a.Sorunlu) t += "\n" + Path.GetFileName(d.Yol) + (d.Pdf ? "" : " (PDF değil)") + (d.Buyuk ? " (2 MB üstü)" : "");
            foreach (var c in a.Cift) t += "\nÇift dosya: " + PvYazi.Tur(c) + " için " + a.Dosyalar[c].Count + " dosya var";
            foreach (var n in a.Taninmayan) t += "\nTanınmayan dosya: " + n;
            foreach (var r in a.ArsivRam) t += "\nRAM arşivde: " + (r.Baslangic?.ToString("dd.MM.yyyy") ?? "?") + " – " + (r.Surekli ? "süresiz" : r.SonGun?.ToString("dd.MM.yyyy") ?? "?");
            return t;
        }

        /// <summary>Hücrenin kısa yazısı: eksiğin adı, "3 eksik", dosya sorunu varsa "Uyarı".</summary>
        public static (string metin, bool eksik, bool uyari) Hucre(PvAy a)
        {
            if (a == null || a.Durum == PvAyDurum.Gerekmiyor) return ("—", false, false);
            bool uyari = a.Sorunlu.Any() || a.Cift.Count > 0;
            var e = a.Eksikler;
            if (e.Count == 0) return (uyari ? "Uyarı" : "", false, uyari);
            return (e.Count == 1 ? PvYazi.Tur(e[0]) : e.Count + " eksik", true, uyari);
        }

        protected override void BosCiz(Graphics g)
        {
            if (Bos == null) return;
            var (ikon, b, a) = Bos(); Tema.Kaliteli(g); Tema.BosCiz(g, new Rectangle(0, 0, Gen, ClientSize.Height), ikon, b, a);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            if (Tema.Mono) { SatirCiz(e.Graphics, e); return; }
            using (var bg = BufferedGraphicsManager.Current.Allocate(e.Graphics, e.Bounds)) { SatirCiz(bg.Graphics, e); bg.Render(e.Graphics); }
        }

        void SatirCiz(Graphics g, DrawItemEventArgs e)
        {
            var o = (PvOgrenci)Items[e.Index]; var b = e.Bounds; Tema.Kaliteli(g);
            using (var z = new SolidBrush(BackColor)) g.FillRectangle(z, b);
            bool sec = (e.State & DrawItemState.Selected) != 0 && Focused, ust = e.Index == Uzerinde;
            var fg = Tema.Yazi(Tema.Pt.Govde); var fk = Tema.YaziKalin(Tema.Pt.Ikincil);
            var (_, adW) = Yer(Gen, Aylar.Count, -1);
            Tema.YaziCiz(g, o.Ad, ust || sec ? Tema.YaziKalin(Tema.Pt.Govde) : fg, Renk.Yazi, new RectangleF(b.X + Tema.S(12), b.Y, adW - Tema.S(20), b.Height));
            for (int i = 0; i < Aylar.Count; i++)
            {
                var (x, w) = Yer(Gen, Aylar.Count, i); var (metin, eksik, uyari) = Hucre(o.Ay(Aylar[i]));
                var r = new RectangleF(b.X + x + Tema.S(2), b.Y + Tema.S(3), w - Tema.S(4), b.Height - Tema.S(7));
                if (eksik) Tema.Doldur(g, r, Tema.S(4), Renk.TuruncuZemin);
                if (ust && i == ustSutun) Tema.Doldur(g, r, Tema.S(4), Renk.HoverSaydam);
                if (sec && i == sutun) Tema.OdakCiz(g, r, Tema.S(4));
                if (metin == "") Tema.Ikon(g, Ik.Tik, r, 15, Renk.YesilKoyu);
                else if (metin == "—") Tema.YaziCiz(g, metin, fg, Renk.Yazi3, r, StringAlignment.Center);
                else if (uyari)
                {
                    float mw = Math.Min(r.Width - Tema.S(18), Tema.Olc(g, metin, fk)), bas = r.X + (r.Width - mw - Tema.S(18)) / 2f;
                    Tema.Ikon(g, Ik.Uyari, new RectangleF(bas, r.Y, Tema.S(14), r.Height), 13, Renk.TuruncuKoyu);
                    Tema.YaziCiz(g, metin, fk, Renk.TuruncuKoyu, new RectangleF(bas + Tema.S(18), r.Y, mw + 2, r.Height));
                }
                else Tema.YaziCiz(g, metin, fk, Renk.TuruncuKoyu, r, StringAlignment.Center);
            }
            Tema.Ayrac(g, b.X + Tema.S(12), b.X + Gen - Tema.S(12), b.Bottom - 1);
        }
    }

    /// <summary>Tablonun kaymayan şeritleri: üstte ay adları, altta Vakıf faturası toplamı.</summary>
    class PvIzgaraSeridi : Control
    {
        readonly bool toplam;
        public List<string> Aylar = new List<string>();
        public Dictionary<string, PvEk.AyToplami> Toplamlar = new Dictionary<string, PvEk.AyToplami>();
        readonly Ipucu ipucu = new Ipucu { ShowAlways = true, InitialDelay = 250, AutoPopDelay = 20000 };
        string sonIpucu = "";
        public PvIzgaraSeridi(bool toplam)
        {
            this.toplam = toplam; Height = Tema.S(toplam ? 54 : 30); BackColor = Renk.Zemin; AccessibleName = toplam ? "Vakıf faturası toplamı" : "Aylar";
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }
        protected override void Dispose(bool d) { if (d) ipucu.Dispose(); base.Dispose(d); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            string t = "";
            if (toplam)
                for (int i = 0; i < Aylar.Count; i++)
                {
                    var (x, w) = PvIzgara.Yer(Width, Aylar.Count, i); PvEk.AyToplami a;
                    if (e.X >= x && e.X < x + w && Toplamlar.TryGetValue(Aylar[i], out a)) t = Ipucu(Aylar[i], a);
                }
            if (t != sonIpucu) { sonIpucu = t; ipucu.SetToolTip(this, t); }
            base.OnMouseMove(e);
        }

        static string Ipucu(string kod, PvEk.AyToplami t)
        {
            var m = PvMantik.AyAdi(kod) + ", " + t.Adet + " Vakıf faturası\nFaturalardaki derslerin toplamı: " + t.Seans + " seans"
                  + (t.SeansBedeli > 0 ? "\nTutar ÷ seans bedeli (" + PvYazi.Para(t.SeansBedeli) + " TL, KDV dahil): " + t.SeansHesap + " seans" : "\nSeans bedeli faturadan okunamadı");
            m += t.Supheli == 0 ? "\nİki hesap tutuyor." : "\n" + t.Supheli + " faturada iki hesap doğrulanamadı, faturayı kontrol edin.";
            return t.Okunamayan > 0 ? m + "\n" + t.Okunamayan + " fatura okunamadı, toplama girmedi." : m;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g); var fi = Tema.Yazi(Tema.Pt.Ikincil); var fk = Tema.YaziKalin(Tema.Pt.Ikincil);
            var bu = DateTime.Today.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
            var (_, adW) = PvIzgara.Yer(Width, Aylar.Count, -1);
            if (!toplam)
            {
                Tema.YaziCiz(g, "Öğrenci", fi, Renk.Yazi2, new RectangleF(Tema.S(12), 0, adW, Height));
                for (int i = 0; i < Aylar.Count; i++)
                {
                    var (x, w) = PvIzgara.Yer(Width, Aylar.Count, i); bool simdi = Aylar[i] == bu;
                    Tema.YaziCiz(g, PvMantik.KisaAyAdi(Aylar[i]), simdi ? fk : fi, simdi ? Renk.Vurgu : Renk.Yazi2, new RectangleF(x, 0, w, Height), StringAlignment.Center);
                }
                Tema.Ayrac(g, 0, Width, Height - 1);
                return;
            }
            Tema.Ayrac(g, 0, Width, 0);
            var ust = new RectangleF(Tema.S(12), Tema.S(8), adW - Tema.S(16), Tema.S(20));
            Tema.YaziCiz(g, "Vakıf faturası", Tema.YaziKalin(Tema.Pt.Govde), Renk.Yazi, ust);
            ust.Y += Tema.S(19); Tema.YaziCiz(g, "TL ve seans", fi, Renk.Yazi2, ust);
            for (int i = 0; i < Aylar.Count; i++)
            {
                var (x, w) = PvIzgara.Yer(Width, Aylar.Count, i); PvEk.AyToplami t;
                var r = new RectangleF(x, Tema.S(8), w, Tema.S(20));
                if (!Toplamlar.TryGetValue(Aylar[i], out t)) { Tema.YaziCiz(g, "—", fi, Renk.Yazi3, new RectangleF(x, 0, w, Height), StringAlignment.Center); continue; }
                bool sorun = t.Supheli > 0 || t.Okunamayan > 0;
                Tema.YaziCiz(g, t.Adet == 0 ? "—" : PvYazi.Para(t.Tutar), Tema.YaziKalin(Tema.Pt.Ikincil), Renk.Yazi, r, StringAlignment.Center);
                r.Y += Tema.S(19);
                var alt = t.Okunamayan > 0 ? t.Okunamayan + " okunamadı" : t.Supheli > 0 ? t.Seans + " seans, bakın" : t.Seans + " seans";
                Tema.YaziCiz(g, alt, fi, sorun ? Renk.TuruncuKoyu : Renk.Yazi2, r, StringAlignment.Center);
            }
        }
    }

    /// <summary>
    /// Bordrosu bekleyen öğrenciler: veli, telefon, aylar ve satır sonunda "WhatsApp'tan yaz". Yalnız düğme (ya da Enter) mesajı açar;
    /// ada ya da telefona tıklamak bir şey göndermez.
    /// </summary>
    class PvBordroListesi : CizimListesi
    {
        public Func<string, PvKisi> VeliBul = _ => null;
        public Func<(string ikon, string baslik, string alt)> Bos;
        public event Action<PvMantik.BordroSatiri> Hatirlat;
        bool dugmeUst, dugmeBas;
        readonly Ipucu ipucu = new Ipucu { ShowAlways = true, InitialDelay = 300, AutoPopDelay = 20000 };
        string sonIpucu = "";

        public PvBordroListesi() { ItemHeight = Tema.S(48); AccessibleName = "Bordrosu bekleyen öğrenciler"; }
        protected override void Dispose(bool d) { if (d) ipucu.Dispose(); base.Dispose(d); }
        int Gen => Math.Min(Width, Parent?.Width ?? Width) - Tema.S(12);

        static float Ad(int g) => Math.Max(Tema.S(140), g * .24f);
        static float Veli(int g) => Math.Max(Tema.S(120), g * .20f);
        static int DugmeW => Tema.S(134);
        RectangleF Dugme(RectangleF b) => new RectangleF(b.X + Gen - DugmeW - Tema.S(8), b.Y + (b.Height - Tema.S(Olcu.ButonKucuk)) / 2f, DugmeW, Tema.S(Olcu.ButonKucuk));

        /// <summary>Aylar yıl yıl: "2026: Kas, Ara". Hiçbir ay gizlenmez; sığmayan satır ipucunda tamdır.</summary>
        public static List<string> AySatirlari(IEnumerable<string> aylar) => aylar.GroupBy(a => a.Substring(0, 4)).OrderBy(a => a.Key, StringComparer.Ordinal)
            .Select(a => a.Key + ": " + string.Join(", ", a.Select(k => PvMantik.KisaAyAdi(k).Split(' ')[0]))).ToList();

        int SatirBul(Point p) { int i = IndexFromPoint(p); return i >= 0 && i < Items.Count && GetItemRectangle(i).Contains(p) ? i : -1; }
        bool Telefonlu(PvMantik.BordroSatiri s) => PvEk.WaNumarasi(VeliBul(s.Ogrenci)?.Telefon) != "";

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = SatirBul(e.Location); bool d = i >= 0 && Dugme(GetItemRectangle(i)).Contains(e.Location);
            if (d != dugmeUst) { dugmeUst = d; SatirYenile(i); }
            var imlec = d ? Cursors.Hand : Cursors.Default; if (Cursor != imlec) Cursor = imlec;
            var t = "";
            if (i >= 0)
            {
                var s = (PvMantik.BordroSatiri)Items[i];
                t = d ? Telefonlu(s) ? "WhatsApp'ta hazır mesajı açar. Göndermek için orada Gönder'e basın." : "Geçerli cep numarası yok. Hazır mesaj kopyalanır." : string.Join(", ", s.Aylar.Select(PvMantik.AyAdi)) + " bordrosu bekleniyor";
            }
            if (t != sonIpucu) { sonIpucu = t; ipucu.SetToolTip(this, t); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { dugmeUst = dugmeBas = false; base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); dugmeBas = e.Button == MouseButtons.Left && dugmeUst; SatirYenile(SatirBul(e.Location)); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e); bool bas = dugmeBas; dugmeBas = false; int i = SatirBul(e.Location); SatirYenile(i);
            if (bas && i >= 0 && e.Button == MouseButtons.Left && Dugme(GetItemRectangle(i)).Contains(e.Location)) Hatirlat?.Invoke((PvMantik.BordroSatiri)Items[i]);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter && SelectedItem is PvMantik.BordroSatiri s) { e.Handled = true; Hatirlat?.Invoke(s); }
            base.OnKeyDown(e);
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); SatirYenile(SelectedIndex); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); SatirYenile(SelectedIndex); }

        protected override void BosCiz(Graphics g)
        {
            if (Bos == null) return;
            var (ikon, b, a) = Bos(); Tema.Kaliteli(g); Tema.BosCiz(g, new Rectangle(0, 0, Gen, ClientSize.Height), ikon, b, a);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            if (Tema.Mono) { SatirCiz(e.Graphics, e); return; }
            using (var bg = BufferedGraphicsManager.Current.Allocate(e.Graphics, e.Bounds)) { SatirCiz(bg.Graphics, e); bg.Render(e.Graphics); }
        }

        void SatirCiz(Graphics g, DrawItemEventArgs e)
        {
            var s = (PvMantik.BordroSatiri)Items[e.Index]; var b = e.Bounds; Tema.Kaliteli(g);
            using (var z = new SolidBrush(BackColor)) g.FillRectangle(z, b);
            bool sec = (e.State & DrawItemState.Selected) != 0, ust = e.Index == Uzerinde;
            var r = new RectangleF(b.X, b.Y, Gen, b.Height);
            if (sec) Tema.SeciliSatir(g, r); else if (ust) Tema.Doldur(g, r, Tema.S(4), Renk.Hover);
            else if (e.Index + 1 != SelectedIndex) Tema.Ayrac(g, r.X + Tema.S(12), r.Right - Tema.S(12), b.Bottom - 1);
            if (sec && Focused && ShowFocusCues) Tema.OdakCiz(g, r, Tema.S(4));
            var d = Dugme(b); bool du = ust && dugmeUst;
            IcerikCiz(g, s, r, d.X - Tema.S(12) - r.X, Gen);
            Tema.Doldur(g, d, Tema.S(Olcu.Yaricap), du && dugmeBas ? Renk.Basili : du ? Renk.Hover : Renk.Yuzey, Renk.CizgiKoyu);
            Tema.YaziCiz(g, Telefonlu(s) ? "WhatsApp'tan yaz" : "Mesajı kopyala", Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi, d, StringAlignment.Center);
        }

        void IcerikCiz(Graphics g, PvMantik.BordroSatiri s, RectangleF r, float son, int gen)
        {
            var fg = Tema.Yazi(Tema.Pt.Govde); var fi = Tema.Yazi(Tema.Pt.Ikincil);
            float x = r.X + Tema.S(12), aw = Ad(gen), vw = Veli(gen), orta = r.Y + r.Height / 2f;
            Tema.YaziCiz(g, s.Ogrenci, Tema.YaziKalin(Tema.Pt.Govde), Renk.Yazi, new RectangleF(x, r.Y, aw - Tema.S(20), r.Height));
            var v = VeliBul(s.Ogrenci); bool veli = !string.IsNullOrEmpty(v?.Veli), tel = !string.IsNullOrEmpty(v?.Telefon);
            Tema.YaziCiz(g, veli ? v.Veli : "Veli girilmemiş", fg, veli ? Renk.Yazi : Renk.Yazi2, new RectangleF(r.X + aw, orta - Tema.S(19), vw - Tema.S(8), Tema.S(20)));
            Tema.YaziCiz(g, tel ? v.TelefonYazi : "Telefon yok", fi, tel ? Renk.Yazi2 : Renk.TuruncuKoyu, new RectangleF(r.X + aw, orta, vw - Tema.S(8), Tema.S(18)));
            var l = AySatirlari(s.Aylar); float ax = r.X + aw + vw, w = son - aw - vw, sh = Tema.S(19), y = orta - l.Count * sh / 2f;
            foreach (var m in l) { Tema.YaziCiz(g, m, fg, Renk.TuruncuKoyu, new RectangleF(ax, y, w, sh)); y += sh; }
        }

        /// <summary>Listenin tamamının beyaz zeminli resmi (düğmeler olmadan): WhatsApp'a ya da e-postaya yapıştırmak için.</summary>
        public Bitmap Resim() { Bitmap b = null; Renk.AcikCiz(() => b = ResimCiz()); return b; }
        Bitmap ResimCiz()
        {
            var l = Items.Cast<PvMantik.BordroSatiri>().ToList();
            int gen = Tema.S(760), bas = Tema.S(48), sh = Tema.S(30), y = bas + sh;
            int Yuk(PvMantik.BordroSatiri s) => Math.Max(Tema.S(48), AySatirlari(s.Aylar).Count * Tema.S(19) + Tema.S(12));
            var resim = new Bitmap(gen, y + l.Sum(Yuk) + Tema.S(12));
            // Ekranla uyumlu ara belleğe çizilir: saydamlık taşıyan resme doğrudan yazılan ClearType yazı bozuk çıkar
            using (var hedef = Graphics.FromImage(resim)) using (var ara = BufferedGraphicsManager.Current.Allocate(hedef, new Rectangle(Point.Empty, resim.Size)))
            {
                var g = ara.Graphics; g.Clear(Color.White); Tema.Kaliteli(g); g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                Tema.YaziCiz(g, "Bordrosu eksik öğrenciler, " + DateTime.Today.ToString("dd.MM.yyyy"), Tema.YaziKalin(Tema.Pt.Baslik), Renk.Yazi, new RectangleF(Tema.S(12), 0, gen - Tema.S(24), bas));
                var fi = Tema.Yazi(Tema.Pt.Ikincil);
                foreach (var (m, x) in new[] { ("Öğrenci", (float)Tema.S(12)), ("Veli", Ad(gen)), ("Bordrosu eksik aylar", Ad(gen) + Veli(gen)) }) Tema.YaziCiz(g, m, fi, Renk.Yazi2, new RectangleF(x, bas, gen - x, sh));
                Tema.Ayrac(g, 0, gen, y - 1);
                foreach (var s in l)
                {
                    int h = Yuk(s); IcerikCiz(g, s, new RectangleF(0, y, gen, h), gen - Tema.S(12), gen);
                    y += h; Tema.Ayrac(g, Tema.S(12), gen - Tema.S(12), y - 1);
                }
                ara.Render(hedef);
            }
            return resim;
        }
    }
}
