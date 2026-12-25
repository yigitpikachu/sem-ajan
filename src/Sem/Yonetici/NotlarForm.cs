// "Notlar" penceresi: solda arama ve liste, sağda not. Masaüstü kartı ve hızlı not kısayolu buradan ayarlanır.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Sem.Ajan;
using Sem.Arayuz;
using Sem.Mantik;

namespace Sem.Yonetici
{
    class NotlarForm : ModernForm
    {
        public const string YeniNotOlayi = @"Local\SemYeniNot", DegistiOlayi = @"Local\SemNotDegisti";

        readonly Segmentli bolum; readonly Buton ekle, geriAl, kaliciSil; readonly Giris ara; readonly NotListesi liste; readonly Panel sar; readonly NotDuzenleyici yaz; readonly Anahtar kart; readonly KisayolSatiri kisayol; readonly NotGeriAl seritGeriAl;
        readonly System.Windows.Forms.Timer araZaman = new System.Windows.Forms.Timer { Interval = 120 }; bool dolduruluyor;
        bool Silinenler => bolum.Secili == 1;

        public NotlarForm() : base("Notlar", 860, 580)
        {
            SabitBoyut = true;
            bolum = new Segmentli(("Notlar", ""), ("Silinenler", "")) { AccessibleName = "Bölüm" }; ekle = new Buton("Yeni not", Ik.Ekle, ButonTuru.Birincil); ara = new Giris { Ara = true, Ipucu = "Notlarda ara", Kisayol = "Ctrl F" };
            liste = new NotListesi(NotRenk.Acik, false); sar = InceKaydirma.Sar(liste); yaz = new NotDuzenleyici(NotRenk.Acik, false) { EkBilgi = GonderimBilgisi }; yaz.Gonder.Visible = Pcler().Count > 0; seritGeriAl = new NotGeriAl(NotRenk.Acik);
            geriAl = new Buton("Geri al", Ik.Geri, ButonTuru.Birincil) { Visible = false }; kaliciSil = new Buton("Kalıcı sil…", Ik.Sil, ButonTuru.Ikincil) { Visible = false };
            kart = new Anahtar("Masaüstünde not kartını göster", "İğneli notlar masaüstünde durur.") { Acik = KartOku()?.Acik ?? false }; kisayol = new KisayolSatiri();
            Icerik.Controls.AddRange(new Control[] { seritGeriAl, bolum, ekle, ara, sar, yaz, geriAl, kaliciSil, kart, kisayol });
            geriAl.BringToFront(); kaliciSil.BringToFront(); seritGeriAl.BringToFront();
            Icerik.Layout += (s, e) => Diz(); Icerik.Paint += (s, e) => { if (kart == null) return; using (var b = new SolidBrush(Renk.Cizgi)) { e.Graphics.FillRectangle(b, yaz.Left - Tema.S(1), 0, 1, kart.Top - Tema.S(12)); e.Graphics.FillRectangle(b, 0, kart.Top - Tema.S(8), Icerik.Width, 1); } };

            ekle.Click += (s, e) => YeniNotAc();
            bolum.Degisti += (s, e) => { yaz.Bitir(); ara.Text = ""; Doldur(null); };
            araZaman.Tick += (s, e) => { araZaman.Stop(); Doldur(yaz.NotId); }; ara.TextChanged += (s, e) => { araZaman.Stop(); araZaman.Interval = 120; araZaman.Start(); };
            ara.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Down && liste.Items.Count > 0) { e.Handled = true; liste.Focus(); if (liste.SelectedIndex < 0) liste.SelectedIndex = 0; } };
            liste.SelectedIndexChanged += (s, e) => { if (!dolduruluyor && liste.Secili != null && liste.Secili.Id != yaz.NotId) Ac(liste.Secili); };
            liste.Ac += n => { if (!Silinenler) yaz.Kutu.Focus(); };
            liste.Igne += n => { Dene(() => NotDeposu.MasaustuYaz(n.Id, !n.Masaustu)); yaz.Tazele(); Doldur(yaz.NotId); Bildir(); };
            yaz.Kaydedildi += () => { if (!Silinenler) Doldur(yaz.NotId, false); Bildir(); };
            yaz.Silindi += (id, g) => { Doldur(null); seritGeriAl.Goster(id, g); Bildir(); };
            yaz.Is.Click += (s, e) => { if (yaz.Kaydet()) IsYap(this, yaz.NotId); yaz.Tazele(); Doldur(yaz.NotId); };
            yaz.Gonder.Click += (s, e) => { if (yaz.Kaydet()) GonderSor(this, yaz.NotId); yaz.Tazele(); Doldur(yaz.NotId); };
            seritGeriAl.GeriAlindi += () => { Doldur(null); Bildir(); };
            geriAl.Click += (s, e) => { var n = liste.Secili; if (n == null) return; Dene(() => NotDeposu.GeriAl(n.Id)); Doldur(null); Bildir(); };
            kaliciSil.Click += (s, e) => { var n = liste.Secili; if (n != null && MesajKutusu.Sor(this, "Not kalıcı silinsin mi?", "\"" + NotMantik.Baslik(n.Metin) + "\" bir daha geri alınamaz.", "Kalıcı sil", true) == true) { Dene(() => NotDeposu.KaliciSil(n.Id)); Doldur(null); } };
            kart.Degisti += (s, e) => { Dene(() => NotDeposu.KartDegistir(k => k.Acik = kart.Acik)); Bildir(); };
            Activated += (s, e) => { if (!yaz.Degisti) { yaz.Tazele(); Doldur(yaz.NotId); } var k = KartOku(); if (k != null && kart.Acik != k.Acik) kart.Acik = k.Acik; }; // kart ya da hızlı not bu arada değiştirmiş olabilir
            Dene(() => NotDeposu.Temizle(DateTime.UtcNow)); Doldur(null); Icerik.PerformLayout();
        }

        void Diz()
        {
            if (kisayol == null) return; int g = Icerik.Width, h = Icerik.Height, sol = Tema.S(272), alt = h - Tema.S(46), son = alt - Tema.S(14);
            bolum.Location = new Point(0, Tema.S(1)); ekle.Location = new Point(sol - ekle.Width, 0); ara.SetBounds(0, Tema.S(38), sol, ara.Height);
            sar.SetBounds(0, ara.Bottom + Tema.S(8), sol + Tema.S(8), son - ara.Bottom - Tema.S(8)); seritGeriAl.SetBounds(0, son - Tema.S(36), sol, Tema.S(32));
            int x = sol + Tema.S(16); yaz.SetBounds(x, -Tema.S(8), g - x + Tema.S(8), son + Tema.S(8));
            geriAl.Location = new Point(g - geriAl.Width, 0); kaliciSil.Location = new Point(geriAl.Left - kaliciSil.Width - Tema.S(8), 0);
            int yari = (g - Tema.S(32)) / 2; kart.SetBounds(0, alt, yari, Tema.S(46)); kisayol.SetBounds(g - yari, alt, yari, Tema.S(46)); Icerik.Invalidate();
        }

        static NotKartDurumu KartOku() { try { return NotDeposu.Kart(); } catch (IOException) { return null; } }

        void Dene(Action a) { try { a(); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { MesajKutusu.Bilgi(this, "Kaydedilemedi", "Değişiklik kaydedilemedi, yeniden deneyin. " + e.Message, true); } }

        /// <summary>Listeyi yeniden okur. secili null: ilk not açılır. notuAc false: yazılan nota dokunulmaz.</summary>
        void Doldur(string secili, bool notuAc = true)
        {
            dolduruluyor = true;
            try { liste.Silinenler = Silinenler; liste.Aranan = ara.Text.Trim(); liste.Doldur(NotMantik.Ara(Silinenler ? NotDeposu.Silinenler() : NotDeposu.Liste(), liste.Aranan), secili); }
            catch (IOException) { araZaman.Interval = 1000; araZaman.Start(); return; } finally { dolduruluyor = false; } // bir not o an kilitli: elindeki liste kalır, birazdan yeniden bakılır
            bool araniyor = ara.Kutu.Focused && liste.Aranan != "";
            if (notuAc && liste.Secili == null && !yaz.Degisti && (secili == null || araniyor))
            {
                if (liste.Items.Count > 0) { dolduruluyor = true; liste.SelectedIndex = 0; dolduruluyor = false; Ac(liste.Secili); } else if (!araniyor || Silinenler) yaz.Yukle(null);
            }
            bool var = liste.Secili != null; yaz.Visible = !Silinenler || var; geriAl.Visible = kaliciSil.Visible = Silinenler && var;
            foreach (var b in new[] { yaz.Kopyala, yaz.Igne, yaz.Is, yaz.Sil }) b.Visible = !Silinenler; yaz.Gonder.Visible = !Silinenler && Pcler().Count > 0 && !yaz.Gonderilen;
        }

        void Ac(NotKaydi n)
        {
            if (!yaz.Bitir()) { dolduruluyor = true; int i = liste.Items.Cast<NotKaydi>().ToList().FindIndex(x => x.Id == yaz.NotId); liste.SelectedIndex = i; dolduruluyor = false; return; }
            NotKaydi g = null; try { g = NotDeposu.Getir(n.Id); } catch (IOException) { } yaz.Yukle(g ?? n); yaz.Gonder.Visible = !Silinenler && Pcler().Count > 0 && !yaz.Gonderilen;
        }

        void YeniNotAc() { if (!yaz.Bitir()) return; if (Silinenler) bolum.Secili = 0; ara.Text = ""; araZaman.Stop(); dolduruluyor = true; liste.ClearSelected(); dolduruluyor = false; yaz.Yukle(null); yaz.Visible = true; yaz.Gonder.Visible = Pcler().Count > 0; yaz.Kutu.Focus(); }

        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            if (k == (Keys.Control | Keys.F)) { ara.Focus(); ara.Kutu.SelectAll(); return true; }
            if (k == (Keys.Control | Keys.N)) { YeniNotAc(); return true; }
            if (k == Keys.Escape && ara.Kutu.Focused && ara.Text != "") { ara.Text = ""; return true; }
            return base.ProcessCmdKey(ref m, k);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!yaz.Bitir() && e.CloseReason != CloseReason.WindowsShutDown) { e.Cancel = true; MesajKutusu.Bilgi(this, "Not kaydedilemedi", "Yazınız pencerede duruyor. Birazdan yeniden kapatmayı deneyin ya da metni kopyalayın.", true); }
            base.OnFormClosing(e); if (!e.Cancel) Bildir();
        }
        protected override void Dispose(bool d) { if (d) { if (!IsDisposed) yaz?.Bitir(); araZaman.Dispose(); } base.Dispose(d); }

        // ------------------------------------------------------------------ Nottan iş, bilgisayara gönderme
        /// <summary>Gönderilebilecek bilgisayarlar: yalnız yönetim bilgisayarında dolu.</summary>
        public static List<(string Ad, string Baslik)> Pcler() => OnizlemePcler ?? Depo.ListeOku().Where(p => !p.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)).Select(p => (p.Ad, p.Baslik)).ToList();

        internal static List<(string Ad, string Baslik)> OnizlemePcler;

        static NotKaydi Bul(string id) { try { var n = NotDeposu.Getir(id); return n?.Silinme == null ? n : null; } catch (IOException) { return null; } }

        /// <summary>Durum satırı: işin günü ve notun gönderildiği bilgisayarlara ulaşıp ulaşmadığı.</summary>
        public static string GonderimBilgisi(string id)
        {
            var n = Bul(id); if (n == null) return ""; var p = Pcler(); Dictionary<string, HashSet<string>> t; try { t = NotDeposu.Teslim(); } catch (IOException) { return ""; } var a = NotDeposu.TeslimAnahtari(n); var l = new List<string>();
            if (n.IsGunu != null) l.Add("Yapılacaklar'da: " + n.IsGunu.Value.ToString("d MMM", new System.Globalization.CultureInfo("tr-TR")));
            string Ad(string x) => p.Where(y => y.Ad.Equals(x, StringComparison.OrdinalIgnoreCase)).Select(y => y.Baslik).FirstOrDefault() ?? x;
            var bekleyen = n.Pcler.Where(x => !(t.TryGetValue(x, out var k) && k.Contains(a))).ToList(); var ulasan = n.Pcler.Except(bekleyen).ToList();
            if (ulasan.Count > 0) l.Add(ulasan.Count == 1 ? Ad(ulasan[0]) + ": ulaştı" : ulasan.Count + " bilgisayara ulaştı");
            if (bekleyen.Count > 0) l.Add((bekleyen.Count == 1 ? Ad(bekleyen[0]) : bekleyen.Count + " bilgisayar") + ": bekliyor");
            return string.Join(" · ", l);
        }

        /// <summary>Nota tarih verip Yapılacaklar'a ekler; tarih notta geçiyorsa hazır gelir. Not yerinde kalır.</summary>
        static void IsYap(IWin32Window sahip, string id)
        {
            var n = Bul(id); if (n == null) return; var ad = NotMantik.Baslik(n.Metin); if (ad.Length > 80) ad = ad.Substring(0, 80).TrimEnd();
            var pcler = Pcler(); var k = IsDuzenleForm.Sor(sahip, new IsKaydi { Id = Guid.NewGuid().ToString("N"), Ad = ad, Tarih = NotMantik.TarihBul(n.Metin, DateTime.Today) ?? DateTime.Today, Tekrar = "tek" }, pcler, true); if (k == null) return;
            try { IslerDeposu.Ekle(k, pcler.Count == 0); NotDeposu.IsGunuYaz(id, k.Tarih); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { MesajKutusu.Bilgi(sahip, "Kaydedilemedi", "İş kaydedilemedi, yeniden deneyin. " + e.Message, true); }
        }

        static void GonderSor(IWin32Window sahip, string id)
        {
            var n = Bul(id); if (n == null || n.Gonderilen) return;
            using (var f = new NotGonderForm(n, Pcler())) { f.ShowDialog(sahip); if (f.Sonuc == null) return; try { NotDeposu.PclerYaz(id, f.Sonuc); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { MesajKutusu.Bilgi(sahip, "Gönderilemedi", "Seçim kaydedilemedi, yeniden deneyin. " + e.Message, true); } }
        }

        // ------------------------------------------------------------------ Ayrı süreç: tek pencere
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int surec);
        static string KomutDosya => Path.Combine(Depo.Klasor, "not-komut.txt");

        /// <summary>Pencereyi açar ya da açık olanı öne getirir. komut: "", "/is:kimlik" ya da "/gonder:kimlik".</summary>
        public static void Baslat(string komut) { AllowSetForegroundWindow(-1); using (Process.Start(new ProcessStartInfo(typeof(NotlarForm).Assembly.Location, ("/notlar " + komut).Trim()) { UseShellExecute = false })) { } }

        static bool Isaret(string olay) { try { if (!EventWaitHandle.TryOpenExisting(olay, out var h)) return false; using (h) h.Set(); return true; } catch (UnauthorizedAccessException) { return false; } }
        /// <summary>Masaüstündeki kart hemen yenilensin.</summary>
        static void Bildir() { if (!Ortak.Yalitim.Etkin) Isaret(DegistiOlayi); }
        /// <summary>Boş hızlı not. Saatin yanındaki kısım çalışmıyorsa pencerede açılır.</summary>
        public static void YeniNot() { AllowSetForegroundWindow(-1); if (!Isaret(YeniNotOlayi)) Baslat("/yeni"); }

        public static void Calistir(string komut)
        {
            using (var m = new Mutex(true, @"Local\SemNotlarPencere", out bool yeni))
            using (var goster = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\SemNotlarPencereGoster"))
            {
                if (!yeni) { try { File.WriteAllText(KomutDosya, komut); } catch (IOException) { } goster.Set(); return; }
                using (var f = new NotlarForm { StartPosition = FormStartPosition.CenterScreen, ShowInTaskbar = true })
                {
                    var bekle = ThreadPool.RegisterWaitForSingleObject(goster, (s, z) => { try { f.BeginInvoke((Action)(() => { if (f.WindowState == FormWindowState.Minimized) f.WindowState = FormWindowState.Normal; f.Activate(); string k = ""; try { k = File.ReadAllText(KomutDosya); File.Delete(KomutDosya); } catch (IOException) { } f.Komut(k); })); } catch (InvalidOperationException) { } }, null, -1, false);
                    f.Shown += (s, e) => { f.Activate(); f.BeginInvoke((Action)(() => f.Komut(komut))); };
                    Application.Run(f); bekle.Unregister(null);
                }
            }
        }

        void Komut(string k)
        {
            if (!CanFocus) return; // açık bir soru penceresi varsa önce o yanıtlanır
            if (k == "/yeni") { YeniNotAc(); return; } int i = k.IndexOf(':'); if (i < 0) return; var id = k.Substring(i + 1);
            if (Silinenler) bolum.Secili = 0; if (!yaz.Bitir()) return; ara.Text = ""; araZaman.Stop(); Doldur(id); if (liste.Secili != null) Ac(liste.Secili);
            if (k.StartsWith("/is:")) IsYap(this, id); else if (k.StartsWith("/gonder:")) GonderSor(this, id); yaz.Tazele(); Doldur(id);
        }

        internal void OnizlemeSec(string baslik) { var n = liste.Items.Cast<NotKaydi>().FirstOrDefault(x => NotMantik.Baslik(x.Metin) == baslik); if (n != null) { liste.SelectedItem = n; } }
        internal void OnizlemeAra(string s) { ara.Text = s; araZaman.Stop(); Doldur(null); }
        internal void OnizlemeBolum(int i) => bolum.Secili = i;
        internal NotDuzenleyici OnizlemeYaz => yaz;

        /// <summary>Hızlı not kısayolu: kutuya tıklayıp yeni tuşlara basılır; Esc vazgeçer, Sil tuşu kapatır.</summary>
        class KisayolSatiri : OdakliDenetim
        {
            bool dinliyor, ustunde; string hata = ""; Keys secili;
            public KisayolSatiri() : base(AccessibleRole.PushButton) { var d = KartOku() ?? new NotKartDurumu(); secili = (Keys)d.Kisayol; if (d.KisayolHata && secili != 0) hata = "Başka program kullanıyor, değiştirin"; Cursor = Cursors.Hand; Ad(); }
            void Ad() { AccessibleName = "Hızlı not kısayolu: " + NotKisayolu.Metin(secili) + ". Değiştirmek için basın"; Invalidate(); }
            protected override void OnMouseEnter(EventArgs e) { ustunde = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { ustunde = false; Invalidate(); base.OnMouseLeave(e); }
            protected override void OnClick(EventArgs e) { base.OnClick(e); Focus(); dinliyor = true; hata = ""; Invalidate(); }
            protected override void OnLostFocus(EventArgs e) { dinliyor = false; base.OnLostFocus(e); }
            protected override bool ProcessCmdKey(ref Message m, Keys k)
            {
                if (!dinliyor) { if (k == Keys.Enter || k == Keys.Space) { OnClick(EventArgs.Empty); return true; } return base.ProcessCmdKey(ref m, k); }
                var t = k & Keys.KeyCode; if (t == Keys.ControlKey || t == Keys.ShiftKey || t == Keys.Menu) return true;
                if (k == Keys.Tab || k == (Keys.Shift | Keys.Tab)) { dinliyor = false; return base.ProcessCmdKey(ref m, k); }
                if (k == Keys.Escape) { dinliyor = false; Invalidate(); return true; }
                Sec(k == Keys.Delete || k == Keys.Back ? Keys.None : k); return true;
            }
            internal void Sec(Keys k)
            {
                if (k != Keys.None && k != secili) { hata = NotKisayolu.Uygunsuz(k) ?? (NotKisayolu.Bos(k, Handle) ? "" : "Başka program kullanıyor, başka seçin"); if (hata != "") { Invalidate(); return; } }
                try { NotDeposu.KartDegistir(d => { d.Kisayol = (int)k; d.KisayolHata = false; }); secili = k; hata = ""; dinliyor = false; } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { hata = "Kaydedilemedi, yeniden deneyin"; }
                Ad(); Bildir();
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; Tema.Kaliteli(g); var f = Tema.Yazi(Tema.Pt.Govde); string s = dinliyor ? "Tuşlara basın…" : NotKisayolu.Metin(secili);
                float w = Math.Max(Tema.S(118), Tema.Olc(g, s, f) + Tema.S(24)), h = Tema.S(Olcu.Buton); var r = new RectangleF(Width - w - 1, (Height - h) / 2f, w, h);
                Tema.Doldur(g, r, Tema.S(Olcu.Yaricap), ustunde && !dinliyor ? Renk.Hover : Renk.Yuzey, dinliyor ? Renk.Mavi : Renk.CizgiKoyu); Tema.YaziCiz(g, s, f, dinliyor ? Renk.Vurgu : Renk.Yazi, r, StringAlignment.Center);
                if (OdakGorunur && !dinliyor) Tema.OdakCiz(g, r, Tema.S(Olcu.Yaricap));
                float o = Height / 2f, yg = r.X - Tema.S(10); Tema.YaziCiz(g, "Hızlı not kısayolu", f, Renk.Yazi, new RectangleF(0, o - Tema.S(19), yg, Tema.S(20)));
                Tema.YaziCiz(g, hata != "" ? hata : dinliyor ? "Esc: vazgeç, Sil: kapat" : secili == 0 ? "Açmak için tıklayıp F8'e basın." : "Her yerden boş not açar.", Tema.Yazi(Tema.Pt.Ikincil), hata != "" ? Renk.HataKoyu : Renk.Yazi2, new RectangleF(0, o + Tema.S(1), yg, Tema.S(18)));
            }
        }
    }

    /// <summary>Notun gönderileceği bilgisayarlar.</summary>
    class NotGonderForm : ModernForm
    {
        public List<string> Sonuc;
        public NotGonderForm(NotKaydi n, List<(string Ad, string Baslik)> pcler) : base("Notu gönder", 420, 300)
        {
            // Seçilmiş ama listeden çıkmış bilgisayar da görünür ki seçimi kaldırılabilsin
            var l = pcler.ToList(); foreach (var a in n.Pcler) if (!l.Any(p => p.Ad.Equals(a, StringComparison.OrdinalIgnoreCase))) l.Add((a, a));
            var ad = Yazi.Etiket(NotMantik.Baslik(n.Metin), Tema.Pt.Govde, true, null, false); ad.AutoEllipsis = true; ad.SetBounds(0, 0, Icerik.Width, Tema.S(22));
            var yerler = new HapSecici(true, l.Select(p => (p.Baslik, Color.Empty)).ToArray()) { Location = new Point(0, Tema.S(34)), Width = Icerik.Width, AccessibleName = "Gönderileceği bilgisayarlar" };
            for (int i = 0; i < l.Count; i++) if (n.Pcler.Contains(l[i].Ad, StringComparer.OrdinalIgnoreCase)) yerler.Secililer.Add(i);
            var acik = Yazi.Etiket("Seçilen bilgisayarların masaüstünde \"Yönetimden\" yazısıyla görünür. Kapalı olanlara açılınca gider. Notu değiştirirseniz orada da değişir, silerseniz oradan da kalkar.", Tema.Pt.Ikincil, false, Renk.Yazi2, false);
            acik.SetBounds(0, yerler.Bottom + Tema.S(14), Icerik.Width, Tema.S(54)); Icerik.Controls.AddRange(new Control[] { ad, yerler, acik });
            var tamam = Diyalog.AltDugmeler(this, n.Pcler.Count > 0 ? "Kaydet" : "Gönder", ButonTuru.Birincil, n.Pcler.Count > 0 ? "" : Ik.Gonder);
            Action etkin = () => tamam.Enabled = yerler.Secililer.Count > 0 || n.Pcler.Count > 0; etkin(); yerler.Degisti += (s, e) => etkin();
            tamam.Click += (s, e) => { Sonuc = yerler.Secililer.OrderBy(i => i).Select(i => l[i].Ad).ToList(); Close(); };
        }
    }
}
