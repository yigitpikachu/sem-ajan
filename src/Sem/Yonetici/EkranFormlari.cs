// Başka bir bilgisayarın ekranı: yalnız izleme (Ekranı gör) ve fareyle klavyenin gönderildiği uzaktan kontrol.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.Ortak;
using Timer = System.Windows.Forms.Timer;

namespace Sem.Yonetici
{
    /// <summary>
    /// Uzak ekranın görüntüsü, oranı korunarak. Bağlantı koparsa son görüntü kararır ve üstüne ne olduğu yazılır:
    /// eski görüntü canlı sanılmaz.
    /// </summary>
    class EkranCizimi : Control
    {
        protected static readonly Color Koyu = Color.FromArgb(28, 30, 34);
        public Image Resim;
        string baslik = "", metin = "";
        public EkranCizimi()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Koyu; AccessibleRole = AccessibleRole.Graphic;
        }
        /// <summary>Boş başlık: görüntü olduğu gibi gösterilir.</summary>
        public void Yazi(string baslik, string metin = "") { if (this.baslik == baslik && this.metin == metin) return; this.baslik = baslik; this.metin = metin; AccessibleDescription = baslik + " " + metin; Invalidate(); }
        public bool Yazili => baslik != "";

        protected RectangleF Alan()
        {
            if (Resim == null) return RectangleF.Empty;
            float o = Math.Min(Width / (float)Resim.Width, Height / (float)Resim.Height), w = Resim.Width * o, h = Resim.Height * o;
            return new RectangleF((Width - w) / 2, (Height - h) / 2, w, h);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(BackColor);
            if (Resim != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(Resim, Alan());
            }
            if (baslik == "") return;
            if (Resim != null) using (var b = new SolidBrush(Color.FromArgb(190, Koyu))) g.FillRectangle(b, ClientRectangle);
            Tema.Kaliteli(g); float y = Height / 2f - Tema.S(metin == "" ? 14 : 26);
            Tema.YaziCiz(g, baslik, Tema.YaziKalin(Tema.Pt.Baslik), Color.White, new RectangleF(Tema.S(16), y, Width - Tema.S(32), Tema.S(28)), StringAlignment.Center);
            if (metin != "") Tema.YaziCiz(g, metin, Tema.Yazi(Tema.Pt.Govde), Color.FromArgb(205, 208, 214), new RectangleF(Tema.S(16), y + Tema.S(28), Width - Tema.S(32), Tema.S(24)), StringAlignment.Center);
        }
    }

    /// <summary>Durum noktası ve yanında yazı.</summary>
    class DurumYazisi : CizPaneli
    {
        string metin = ""; Color renk = Renk.Yazi3;
        public DurumYazisi() { BackColor = Renk.Zemin; AccessibleRole = AccessibleRole.StaticText; Ciz = g => { if (metin == "") return; Tema.Nokta(g, Tema.S(5), Height / 2f, renk, 8); Tema.YaziCiz(g, metin, Tema.Yazi(Tema.Pt.Govde), Renk.Yazi2, new RectangleF(Tema.S(16), 0, Width - Tema.S(16), Height)); }; }
        public void Yaz(string metin, Color renk) { if (this.metin == metin && this.renk == renk) return; this.metin = metin; this.renk = renk; AccessibleName = metin; Invalidate(); }
    }

    /// <summary>Bir bilgisayarın ekranını büyük ve birkaç saniyede bir yenilenerek gösterir.</summary>
    class EkranGorForm : ModernForm
    {
        readonly Pc pc;
        readonly EkranCizimi resim = new EkranCizimi();
        readonly DurumYazisi durum = new DurumYazisi();
        readonly Buton kaydet;
        readonly Timer zaman;
        volatile bool istekte; DateTime sonGelen = DateTime.MinValue;

        public EkranGorForm(Pc pc) : base("Ekranı gör", 860, 570)
        {
            this.pc = pc; SabitBoyut = true; AltBaslik = pc.Baslik;
            var alan = Screen.PrimaryScreen.WorkingArea;
            int w = Math.Min(Tema.S(960), (int)(alan.Width * 0.8)), h = (int)((w - 2 * Icerik.Left) * 9 / 16.0) + Icerik.Top + Tema.S(16 + 44);
            if (h > alan.Height * 0.92) h = (int)(alan.Height * 0.92);
            ClientSize = new Size(w, h);
            Icerik.Size = new Size(ClientSize.Width - 2 * Icerik.Left, ClientSize.Height - Icerik.Top - Tema.S(16));
            var kapat = new Buton("Kapat", "", ButonTuru.Ikincil) { Width = Tema.S(84) }; kapat.Click += (s, e) => Close();
            kaydet = new Buton("Görüntüyü kaydet…", Ik.Indir, ButonTuru.Ikincil) { Enabled = false };
            kaydet.Click += (s, e) => Kaydet(); resim.AccessibleName = pc.Baslik + " ekranı";
            Icerik.Controls.AddRange(new Control[] { resim, durum, kaydet, kapat });
            void Diz()
            {
                int g = Icerik.Width;
                kapat.Location = new Point(g - kapat.Width, Icerik.Height - kapat.Height); kaydet.Location = new Point(kapat.Left - kaydet.Width - Tema.S(8), kapat.Top);
                resim.SetBounds(0, 0, g, kapat.Top - Tema.S(12)); durum.SetBounds(0, kapat.Top, kaydet.Left - Tema.S(12), kapat.Height);
            }
            Icerik.Layout += (s, e) => Diz(); Diz();
            durum.Yaz("Görüntü alınıyor…", Renk.Yazi3);
            if (pc.Onizleme != null) resim.Resim = (Image)pc.Onizleme.Clone(); else resim.Yazi("Görüntü alınıyor…");

            zaman = new Timer { Interval = 2500 };
            // Pencere (ya da yönetim ekranı) simge durumundayken görüntü istenmez
            zaman.Tick += (s, e) => { if (Visible && WindowState != FormWindowState.Minimized && (Owner == null || Owner.WindowState != FormWindowState.Minimized)) Iste(); };
            Shown += (s, e) => { Iste(); zaman.Start(); };
            FormClosed += (s, e) => { zaman.Dispose(); resim.Resim?.Dispose(); resim.Resim = null; };
        }

        void Iste()
        {
            if (istekte) return;
            istekte = true;
            Task.Run(() =>
            {
                Image img = null; string hata = null;
                try
                {
                    var m = new Mesaj("EKRAN_RESMI"); m["genislik"] = "1280"; m["goster"] = "1"; // açıkça büyütüldü: kullanıcıya köşede işaret çıkar
                    var c = Baglanti.Gonder(pc.Ip, m, 10000);
                    if (c.Tamam) using (var ms = new MemoryStream(c.Veri)) using (var kaynak = Image.FromStream(ms)) img = new Bitmap(kaynak); else hata = c["aciklama"];
                }
                catch (Exception e) { hata = e.Message; }
                istekte = false;
                if (IsDisposed) { img?.Dispose(); return; }
                try { BeginInvoke((Action)(() => { if (IsDisposed) img?.Dispose(); else Geldi(img, hata); })); }
                catch { img?.Dispose(); }
            });
        }

        void Geldi(Image img, string hata)
        {
            if (img != null)
            {
                var eski = resim.Resim; resim.Resim = img; eski?.Dispose(); resim.Yazi(""); resim.Invalidate();
                sonGelen = DateTime.Now; kaydet.Enabled = true; durum.Yaz("Canlı, son görüntü " + sonGelen.ToString("HH:mm:ss"), Renk.Yesil); return;
            }
            resim.Yazi("Görüntü alınamıyor", hata == "" ? "" : hata);
            durum.Yaz("Yeniden deneniyor" + (sonGelen != DateTime.MinValue ? ", son görüntü " + sonGelen.ToString("HH:mm:ss") : "…"), Renk.Turuncu);
        }

        void Kaydet()
        {
            if (resim.Resim == null) return;
            using (var kopya = new Bitmap(resim.Resim)) // pencere açıkken yeni görüntü gelebilir
            using (var d = new SaveFileDialog { Filter = "Resim (JPG)|*.jpg", FileName = pc.Baslik + " " + (sonGelen == DateTime.MinValue ? DateTime.Now : sonGelen).ToString("yyyy-MM-dd HH.mm") + ".jpg" })
                if (d.ShowDialog(this) == DialogResult.OK)
                    try { kopya.Save(d.FileName, ImageFormat.Jpeg); durum.Yaz("Kaydedildi: " + Path.GetFileName(d.FileName), Renk.Yesil); }
                    catch (Exception e) { MesajKutusu.Bilgi(this, "Görüntü kaydedilemedi", e.Message); }
        }
    }

    /// <summary>Uzaktaki ekranı gösterir; fare ve klavye o bilgisayara gider.</summary>
    class UzakForm : Form
    {
        readonly Pc pc;
        readonly Gorunum gor;
        readonly CizPaneli ust;
        readonly Segmentli kalite;
        volatile bool kapali, net, kucuk_, kopuk = true;
        volatile int gorGenislik = 1366;
        string durum = "Bağlanıyor…"; Color durumRenk = Renk.Yazi3;
        readonly object kuyrukKilit = new object();
        readonly List<string> kuyruk = new List<string>();
        readonly AutoResetEvent girdiVar = new AutoResetEvent(false);
        readonly ManualResetEventSlim kareBitti = new ManualResetEventSlim(false);

        public UzakForm(Pc pc)
        {
            this.pc = pc;
            Text = pc.Baslik + ", uzaktan kontrol";
            HandleCreated += (s, a) => { Tema.KoseleriYuvarla(Handle); Tema.KoyuCerceve(Handle); };
            if (ModernForm.UygulamaIkonu != null) Icon = ModernForm.UygulamaIkonu;
            BackColor = Renk.Zemin; Font = Tema.Yazi(Tema.Pt.Govde);
            var e = Screen.FromPoint(Cursor.Position).WorkingArea;
            Size = new Size(Math.Min(e.Width - Tema.S(64), Tema.S(1280)), Math.Min(e.Height - Tema.S(48), Tema.S(800)));
            StartPosition = FormStartPosition.CenterScreen; KeyPreview = true; MinimumSize = Tema.S(700, 420);

            ust = new CizPaneli { Dock = DockStyle.Top, Height = Tema.S(Olcu.AracCubugu), BackColor = Renk.Zemin };
            var kes = new Buton("Bağlantıyı kes", Ik.Kapat, ButonTuru.Ikincil); var buyut = new Buton("", Ik.Buyult, ButonTuru.Ikincil) { Size = Tema.S(32, 32), AccessibleName = "Pencereyi büyüt" };
            kalite = new Segmentli(("Hızlı", ""), ("Net", "")) { AccessibleName = "Görüntü" };
            new Ipucu { ShowAlways = true }.SetToolTip(kalite, "Hızlı: akıcı görüntü. Net: küçük yazılar daha okunaklı, görüntü biraz yavaşlar.");
            ust.Controls.AddRange(new Control[] { kalite, buyut, kes });
            void Diz()
            {
                int y = (ust.Height - kes.Height) / 2;
                kes.Location = new Point(ust.Width - kes.Width - Tema.S(12), y); buyut.Location = new Point(kes.Left - buyut.Width - Tema.S(8), y);
                kalite.Location = new Point(buyut.Left - kalite.Width - Tema.S(8), (ust.Height - kalite.Height) / 2); ust.Invalidate();
            }
            ust.Layout += (s, a) => Diz();
            ust.Ciz = g =>
            {
                float w = kalite.Left - Tema.S(28);
                Tema.YaziCiz(g, pc.Baslik, Tema.YaziKalin(Tema.Pt.Baslik), Renk.Yazi, new RectangleF(Tema.S(16), Tema.S(6), w, Tema.S(22)));
                Tema.Nokta(g, Tema.S(20), Tema.S(37), durumRenk, 8);
                Tema.YaziCiz(g, durum, Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(Tema.S(30), Tema.S(28), w - Tema.S(14), Tema.S(18)));
                Tema.Ayrac(g, 0, ust.Width, ust.Height - 1);
            };
            kes.Click += (s, a) => Close();
            buyut.Click += (s, a) => { WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized; gor.Focus(); };
            kalite.Degisti += (s, a) => { net = kalite.Secili == 1; gor.Focus(); };

            gor = new Gorunum { Dock = DockStyle.Fill, AccessibleName = pc.Baslik + " ekranı" };
            gor.Yazi("Bağlanıyor…");
            Controls.Add(gor); Controls.Add(ust);
            gor.Olay += Ekle;
            gor.Resize += (s, a) => gorGenislik = gor.Width;
            Resize += (s, a) => { kucuk_ = WindowState == FormWindowState.Minimized; buyut.AccessibleName = WindowState == FormWindowState.Maximized ? "Pencereyi küçült" : "Pencereyi büyüt"; };

            Shown += (s, a) => { gor.Focus(); new Thread(KareDongu) { IsBackground = true }.Start(); new Thread(GirdiDongu) { IsBackground = true }.Start(); };
            FormClosed += (s, a) =>
            {
                kapali = true;
                try { girdiVar.Set(); } catch (ObjectDisposedException) { }
                try { kareBitti.Set(); } catch (ObjectDisposedException) { }
                Task.Run(() => { try { Baglanti.Gonder(pc.Ip, new Mesaj("UZAK_BITTI"), 2000); } catch { } });
                gor.Resim?.Dispose(); gor.Resim = null;
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                kapali = true;
                try { girdiVar.Set(); } catch (ObjectDisposedException) { }
                try { kareBitti.Set(); } catch (ObjectDisposedException) { }
                girdiVar.Dispose();
                kareBitti.Dispose();
            }
            base.Dispose(disposing);
        }

        // Klavye: tüm tuşlar (Tab, oklar dahil) uzak bilgisayara gitsin
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            const int WM_KEYDOWN = 0x100, WM_SYSKEYDOWN = 0x104;
            if (gor.Focused && (msg.Msg == WM_KEYDOWN || msg.Msg == WM_SYSKEYDOWN)) { Ekle("k," + (int)(keyData & Keys.KeyCode) + ",1"); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnKeyUp(KeyEventArgs e) { if (gor.Focused) { Ekle("k," + (int)e.KeyCode + ",0"); e.Handled = true; } base.OnKeyUp(e); }

        /// <summary>Görüntü yokken yeni tıklama ve tuş gönderilmez (görmeden basılmasın); yalnız bırakma olayları gider ki tuş basılı kalmasın.</summary>
        void Ekle(string olay)
        {
            if (kapali || kopuk && !(olay.StartsWith("u,") || olay.StartsWith("k,") && olay.EndsWith(",0"))) return;
            lock (kuyrukKilit)
            {
                if (olay.StartsWith("m,") && kuyruk.Count > 0 && kuyruk[kuyruk.Count - 1].StartsWith("m,")) kuyruk[kuyruk.Count - 1] = olay; // fare hareketini birleştir
                else kuyruk.Add(olay);
            }
            try { girdiVar.Set(); } catch (ObjectDisposedException) { }
        }

        void GirdiDongu()
        {
            while (!kapali)
            {
                try { girdiVar.WaitOne(500); } catch (ObjectDisposedException) { break; }
                if (kapali) break;
                string paket;
                lock (kuyrukKilit) { if (kuyruk.Count == 0) continue; paket = string.Join(";", kuyruk); kuyruk.Clear(); }
                try { var m = new Mesaj("UZAK_GIRDI"); m["olaylar"] = paket; Baglanti.Gonder(pc.Ip, m, 3000); } catch { }
                Thread.Sleep(15);
            }
        }

        void KareDongu()
        {
            int hata = 0; var sayac = System.Diagnostics.Stopwatch.StartNew(); int kare = 0; long bayt = 0;
            var adim = System.Diagnostics.Stopwatch.StartNew();
            int temel = 0; // elimizdeki son karenin sırası; 0 ise tam kare istenir
            while (!kapali)
            {
                // Yalnızca değişen bölgeler geldiği için saniyede 20 kareye (net kipte 15) kadar çıkılır;
                // pencere küçültülmüşse saniyede 1 kez bağlantı tazelenir.
                bool kucuk = kucuk_;
                int bekle = (kucuk ? 1000 : net ? 66 : 50) - (int)adim.ElapsedMilliseconds;
                if (bekle > 0) Thread.Sleep(bekle);
                adim.Restart();
                if (kucuk) { temel = 0; try { Baglanti.Gonder(pc.Ip, new Mesaj("UZAK_GIRDI"), 2000); } catch { } continue; } // bağlantı bandı açık kalsın
                try
                {
                    var m = new Mesaj("UZAK_KARE");
                    m["genislik"] = Math.Max(640, Math.Min(net ? 1920 : 1366, gorGenislik)).ToString();
                    m["kalite"] = net ? "80" : "55";
                    m["temel"] = temel.ToString();
                    var c = Baglanti.Gonder(pc.Ip, m, 8000);
                    if (!c.Tamam) { Koptu("Görüntü alınamıyor", c["aciklama"]); temel = 0; Thread.Sleep(1500); continue; }
                    hata = 0; kare++; bayt += c.Veri.Length;
                    if (Ajan.FarkCozucu.PaketMi(c.Veri))
                    {
                        var f = Ajan.FarkCozucu.Coz(c.Veri);
                        temel = f.Sira;
                        if (f.Tur != 0)
                        {
                            try { kareBitti.Reset(); } catch (ObjectDisposedException) { foreach (var p in f.Parcalar) p.Resim.Dispose(); break; }
                            try
                            {
                                BeginInvoke((Action)(() =>
                                {
                                    try
                                    {
                                        if (kapali) return;
                                        var eski = gor.Resim as Bitmap;
                                        var yeni = Ajan.FarkCozucu.Uygula(eski, f);
                                        if (yeni == null) { temel = 0; return; } // elimizdeki görüntü uymuyor: tam kare iste
                                        if (yeni != eski) { gor.Resim = yeni; eski?.Dispose(); gor.Invalidate(); }
                                        else foreach (var p in f.Parcalar) gor.AlaniYenile(p.Alan);
                                        Bagli();
                                    }
                                    finally { foreach (var p in f.Parcalar) p.Resim.Dispose(); try { kareBitti.Set(); } catch (ObjectDisposedException) { } }
                                }));
                            }
                            catch { foreach (var p in f.Parcalar) p.Resim.Dispose(); break; }
                            try { kareBitti.Wait(2000); } catch (ObjectDisposedException) { break; } // sıradaki istek uygulanmış kareye göre gitsin
                        }
                        else if (kopuk) try { BeginInvoke((Action)(() => { if (gor.Resim != null) Bagli(); })); } catch { break; } // değişiklik yok ama bağlantı geri geldi
                    }
                    else
                    {
                        // Eski sürüm (1.5.1 ve öncesi): her seferinde tam JPEG gelir
                        temel = 0;
                        Bitmap img;
                        using (var ms = new MemoryStream(c.Veri))
                        using (var kaynak = Image.FromStream(ms))
                            img = new Bitmap(kaynak);
                        try
                        {
                            BeginInvoke((Action)(() =>
                            {
                                if (kapali) { img.Dispose(); return; }
                                var eski = gor.Resim; gor.Resim = img; eski?.Dispose(); gor.Invalidate(); Bagli();
                            }));
                        }
                        catch { img.Dispose(); }
                    }
                    if (sayac.ElapsedMilliseconds > 2000)
                    {
                        Durum(BagliYazi + ". " + kare * 1000 / sayac.ElapsedMilliseconds + " kare/sn, " + (bayt * 8 / 1000 / sayac.ElapsedMilliseconds) + " Mbit/sn", Renk.Yesil);
                        kare = 0; bayt = 0; sayac.Restart();
                    }
                }
                catch (Exception e) { temel = 0; if (++hata > 1) Koptu("Bağlantı koptu, yeniden deneniyor", e.Message); Thread.Sleep(1000); }
            }
        }

        const string BagliYazi = "Bağlı, fare ve klavye bu bilgisayara gidiyor";
        /// <summary>Görüntü geldi: girdi açılır, varsa uyarı kalkar.</summary>
        void Bagli() { if (!kopuk) return; kopuk = false; gor.Yazi(""); DurumYaz(BagliYazi, Renk.Yesil); }
        void Koptu(string baslik, string aciklama)
        {
            kopuk = true;
            try { BeginInvoke((Action)(() => { if (kapali || !kopuk) return; gor.Yazi(baslik, aciklama); DurumYaz("Bağlı değil, fare ve klavye gönderilmiyor", Renk.Turuncu); })); } catch { }
        }
        void Durum(string t, Color r) { try { BeginInvoke((Action)(() => { if (!kopuk) DurumYaz(t, r); })); } catch { } }
        void DurumYaz(string t, Color r) { durum = t; durumRenk = r; ust.AccessibleName = pc.Baslik + ". " + t; ust.Invalidate(); }

        /// <summary>Görüntüyü çizer ve fare olaylarını 0-65535 koordinata çevirir.</summary>
        class Gorunum : EkranCizimi
        {
            public event Action<string> Olay;
            public Gorunum() { SetStyle(ControlStyles.Selectable, true); TabStop = true; }
            protected override bool IsInputKey(Keys keyData) => true;

            /// <summary>Görüntünün değişen bölgesini ekranda yeniden çizer.</summary>
            public void AlaniYenile(Rectangle r)
            {
                var a = Alan(); if (a.Width <= 0) return;
                float o = a.Width / Resim.Width;
                Invalidate(Rectangle.Inflate(Rectangle.Round(new RectangleF(a.X + r.X * o, a.Y + r.Y * o, r.Width * o, r.Height * o)), 2, 2));
            }

            bool Koordinat(Point p, out int x, out int y)
            {
                var a = Alan(); x = y = 0;
                if (a.Width <= 0 || !a.Contains(p)) return false;
                x = (int)((p.X - a.X) / a.Width * 65535); y = (int)((p.Y - a.Y) / a.Height * 65535);
                return true;
            }

            static int Dugme(MouseButtons b) => b == MouseButtons.Right ? 1 : b == MouseButtons.Middle ? 2 : 0;

            protected override void OnMouseMove(MouseEventArgs e) { int x, y; if (Koordinat(e.Location, out x, out y)) Olay?.Invoke("m," + x + "," + y); }
            protected override void OnMouseDown(MouseEventArgs e) { Focus(); int x, y; if (Koordinat(e.Location, out x, out y)) { Olay?.Invoke("m," + x + "," + y); Olay?.Invoke("d," + Dugme(e.Button)); } }
            protected override void OnMouseUp(MouseEventArgs e) { int x, y; if (Koordinat(e.Location, out x, out y)) Olay?.Invoke("m," + x + "," + y); Olay?.Invoke("u," + Dugme(e.Button)); }
            protected override void OnMouseWheel(MouseEventArgs e) => Olay?.Invoke("w," + e.Delta);
        }
    }
}
