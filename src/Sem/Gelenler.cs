// Gelenler: bu bilgisayara gelen dosya, mesaj, duyuru ve bildirimler. Köşedeki kart kaçırılınca buradan bulunur.
// Kayıt kullanıcının kendi klasöründedir (AppData\Local\Sem\gelenler.txt), başka bilgisayara gitmez; 30 gün saklanır.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.Mantik;
using Sem.Ortak;
using MK = Sem.Arayuz.MesajKutusu;

namespace Sem.Ajan
{
    static class Gelenler
    {
        static readonly GelenKaydi kayit = new GelenKaydi(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sem", "gelenler.txt"));
        /// <summary>Yazılamazsa kart yine gösterilir; geçmiş ikincildir.</summary>
        public static void Ekle(GelenTur tur, string kimden, string metin, string klasor = "", string dosya = "", string yanit = "")
        {
            if (Yalitim.Etkin) return;
            try { kayit.Ekle(new Gelen { Tur = tur, Kimden = kimden ?? "", Metin = metin ?? "", Klasor = klasor ?? "", Dosya = dosya ?? "", Yanit = yanit ?? "" }); } catch (Exception e) { Gunluk.Yaz("Gelenler: " + e.Message); }
        }
        public static List<Gelen> Oku() => Yalitim.Etkin ? new List<Gelen>() : kayit.Oku(DateTime.Now);
        public static void Temizle() { if (!Yalitim.Etkin) kayit.Temizle(); }
        public static void Ac() { try { Process.Start(Application.ExecutablePath, "/gelenler"); } catch { } }

        /// <summary>/gelenler: tek pencere; zaten açıksa öne gelir.</summary>
        public static void Calistir()
        {
            bool yeni;
            using (var m = new Mutex(true, @"Local\SemGelenler", out yeni))
            using (var goster = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\SemGelenlerGoster"))
            {
                if (!yeni) { goster.Set(); return; }
                var f = new GelenlerForm(Oku, Temizle);
                var t = new System.Windows.Forms.Timer { Interval = 300 };
                t.Tick += (s, e) => { if (goster.WaitOne(0)) { if (f.WindowState == FormWindowState.Minimized) f.WindowState = FormWindowState.Normal; f.Activate(); f.Yenile(); } };
                t.Start(); Application.Run(f); t.Dispose();
            }
        }
    }

    class GelenlerForm : ModernForm
    {
        readonly Func<List<Gelen>> oku; readonly Segmentli suz; readonly GelenListesi liste; readonly Buton temizle;
        List<Gelen> hepsi = new List<Gelen>();
        internal GelenListesi Liste => liste;

        public GelenlerForm(Func<List<Gelen>> oku, Action sil) : base("Gelenler", 480, 480)
        {
            this.oku = oku; ShowInTaskbar = true; StartPosition = FormStartPosition.CenterScreen; MinimumSize = new Size(Tema.S(380), Tema.S(320));
            int g = Icerik.Width;
            suz = new Segmentli(("Tümü", ""), ("Dosyalar", ""), ("Mesajlar", ""), ("Duyurular", "")) { Location = new Point(0, 0), AccessibleName = "Süzgeç" };
            temizle = new Buton("Temizle…", Ik.Sil, ButonTuru.Ikincil) { Anchor = AnchorStyles.Top | AnchorStyles.Right }; temizle.BoyutAyarla(); temizle.Location = new Point(g - temizle.Width, 0);
            liste = new GelenListesi(); var sarma = InceKaydirma.Sar(liste);
            int y = Math.Max(suz.Bottom, temizle.Bottom) + Tema.S(8);
            sarma.SetBounds(0, y, g, Icerik.Height - y); sarma.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Icerik.Controls.AddRange(new Control[] { suz, temizle, sarma });
            suz.Degisti += (s, e) => Yaz(); liste.Ac += AcOge;
            temizle.Click += (s, e) => { if (MK.Sor(this, "Geçmiş temizlensin mi?", "Bu bilgisayardaki gelen kayıtları silinir. Gelen dosyalar yerinde kalır.", "Temizle", true) != true) return; try { sil(); } catch (Exception x) { MK.Bilgi(this, "Temizlenemedi", x.Message, true); } Yenile(); };
            KeyPreview = true; KeyDown += (s, e) => { if (e.KeyCode == Keys.F5) { e.Handled = true; Yenile(); } };
            Activated += (s, e) => Yenile(); Yenile();
        }

        public void Yenile()
        {
            List<Gelen> l; string hata = ""; try { l = oku(); } catch (Exception e) { l = new List<Gelen>(); hata = e.Message; }
            if (hata == "" && liste.Hata == "" && l.Count == hepsi.Count && (l.Count == 0 || l[0].Zaman == hepsi[0].Zaman)) return;
            hepsi = l; liste.Hata = hata; Yaz();
        }
        void Yaz()
        {
            int s = suz.Secili; liste.Suzulu = s > 0;
            liste.Doldur(hepsi.Where(x => s == 0 || (s == 1 ? x.Tur == GelenTur.Dosya : s == 2 ? x.Tur == GelenTur.Mesaj : x.Tur == GelenTur.Duyuru)));
            temizle.Enabled = hepsi.Count > 0;
        }

        internal void OnizlemeSuz(int i) { suz.Secili = i; Yaz(); }

        void AcOge(Gelen g)
        {
            if (g.Tur == GelenTur.Dosya)
            {
                try
                {
                    var y = g.Dosya == "" ? "" : Path.Combine(g.Klasor, g.Dosya);
                    if (y != "" && File.Exists(y)) Process.Start("explorer.exe", "/select,\"" + y + "\"");
                    else if (Directory.Exists(g.Klasor)) { if (y != "") MK.Bilgi(this, "Dosya yerinde değil", g.Dosya + " taşınmış, silinmiş ya da adı değişmiş."); Process.Start("explorer.exe", "\"" + g.Klasor + "\""); }
                    else MK.Bilgi(this, "Klasör bulunamadı", "Sem Dosyalar klasörü yerinde değil.", true);
                }
                catch (Exception e) { MK.Bilgi(this, "Açılamadı", e.Message, true); }
                return;
            }
            if (g.Tur == GelenTur.Mesaj) { new MetinKarti(g.Kimden, g.Metin, g.Yanit, g.Yanit != "", g.Zaman).Show(); return; } // kart kopyalama ve yanıtı da taşır
            MK.Bilgi(this, g.Kimden, g.Zaman.ToString("d MMMM yyyy HH:mm", Yonetici.Merkez.Tr) + "\n\n" + g.Metin);
        }
    }

    /// <summary>Günlere ayrılmış, iki satırlı liste: üstte gönderen, altta dosya adı ya da metnin başı.</summary>
    class GelenListesi : Yonetici.CizimListesi
    {
        public event Action<Gelen> Ac; public bool Suzulu; public string Hata = "";
        public GelenListesi() { ItemHeight = Tema.S(44); AccessibleName = "Gelenler"; }
        class Satir { public Gelen G; public string Gun = ""; public override string ToString() => (Gun != "" ? Gun + ", " : "") + G.Kimden + ", " + G.Metin; }
        public void Doldur(IEnumerable<Gelen> l)
        {
            int tepe = TopIndex; DateTime gun = DateTime.MinValue; var s = new List<object>();
            foreach (var g in l) { var x = new Satir { G = g }; if (g.Zaman.Date != gun) { gun = g.Zaman.Date; x.Gun = Yonetici.KayitListesi.GunAdi(gun); } s.Add(x); }
            BeginUpdate(); Items.Clear(); Items.AddRange(s.ToArray()); if (tepe > 0 && tepe < Items.Count) TopIndex = tepe; EndUpdate(); Invalidate();
        }
        int Gen => Math.Min(Width, Parent?.Width ?? Width) - Tema.S(12);
        protected override void BosCiz(Graphics g) => Tema.BosCiz(g, new Rectangle(0, 0, Gen, Height), Hata != "" ? Ik.Uyari : Ik.Indir, Hata != "" ? "Geçmiş okunamadı" : Suzulu ? "Bu türde kayıt yok" : "Henüz bir şey gelmedi",
            Hata != "" ? Hata : Suzulu ? "" : "Size gönderilen dosyalar, mesajlar ve duyurular 30 gün burada kalır.");
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); Cursor = Uzerinde >= 0 && Uzerinde < Items.Count ? Cursors.Hand : Cursors.Default; }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            int i = IndexFromPoint(e.Location); base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left && i >= 0 && i < Items.Count && GetItemRectangle(i).Contains(e.Location)) Ac?.Invoke(((Satir)Items[i]).G);
        }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Enter && SelectedItem is Satir s) { e.Handled = true; Ac?.Invoke(s.G); } base.OnKeyDown(e); }
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            using (var bg = BufferedGraphicsManager.Current.Allocate(e.Graphics, e.Bounds)) { Ciz(bg.Graphics, e); bg.Render(); }
        }
        void Ciz(Graphics g, DrawItemEventArgs e)
        {
            var x = (Satir)Items[e.Index]; var o = x.G; var b = e.Bounds; int gen = Gen; Tema.Kaliteli(g); var r = new RectangleF(b.X, b.Y, gen, b.Height);
            using (var z = new SolidBrush(BackColor)) g.FillRectangle(z, b);
            if (e.Index == Uzerinde) Tema.Doldur(g, r, Tema.S(4), Renk.Hover); else if (e.Index > 0) Tema.Ayrac(g, r.X + (x.Gun != "" ? 0 : Tema.S(44)), r.Right, b.Y);
            if (Focused && ShowFocusCues && (e.State & DrawItemState.Focus) != 0) Tema.OdakCiz(g, r, Tema.S(4));
            Tema.Ikon(g, o.Tur == GelenTur.Dosya ? Ik.Dosya : o.Tur == GelenTur.Mesaj ? Ik.Sohbet : o.Tur == GelenTur.Duyuru ? Ik.Megafon : Ik.Zil, new RectangleF(b.X + Tema.S(12), b.Y, Tema.S(18), b.Height), 18, Renk.Vurgu);
            // Günün ilk satırında gün, diğerlerinde yalnız saat
            string za = x.Gun != "" ? x.Gun + " " + o.Zaman.ToString("HH:mm") : o.Zaman.ToString("HH:mm"); var fs = Tema.Yazi(Tema.Pt.Ikincil); float zw = Tema.Olc(g, za, fs) + Tema.S(4), sag = b.X + gen - Tema.S(12), sol = b.X + Tema.S(44);
            Tema.YaziCiz(g, za, fs, Renk.Yazi2, new RectangleF(sag - zw, b.Y + Tema.S(4), zw, Tema.S(18)), StringAlignment.Far);
            Tema.YaziCiz(g, o.Kimden, Tema.YaziKalin(Tema.Pt.Govde), Renk.Yazi, new RectangleF(sol, b.Y + Tema.S(4), sag - zw - Tema.S(8) - sol, Tema.S(18)));
            var alt = o.Metin.Replace("\r", " ").Replace("\n", " "); var fg = Tema.Yazi(Tema.Pt.Govde);
            Tema.YaziCiz(g, o.Tur == GelenTur.Dosya && o.Dosya != "" ? Tema.OrtadanKisalt(g, alt, fg, sag - sol, 10) : alt, fg, Renk.Yazi2, new RectangleF(sol, b.Y + Tema.S(22), sag - sol, Tema.S(18)));
        }
    }
}
