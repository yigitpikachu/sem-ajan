// Evde Destek > Denetim evrakları sekmesi. Başlıklar ve altlarındaki evrak tek listede; dosyalar düğmeyle ya da sürükleyip bırakarak yüklenir.
// Dosya işleri PolisVakfi/PvDenetim.cs'te (testli).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.PolisVakfi;
using MK = Sem.Arayuz.MesajKutusu;

namespace Sem.Yonetici
{
    class PvDenetimGorunumu : Panel
    {
        readonly Func<string> kok;
        readonly Buton yukle, baslikEkle; readonly DuzEtiket ozet; readonly DenetimListesi liste; readonly Control sarma;
        List<PvDenetimBaslik> basliklar = new List<PvDenetimBaslik>(); string arama = "", hata = "", sonrakiSecim; bool okundu, okunuyor, yeniden, mesgul;
        /// <summary>İşlem kaydı ve alt satırdaki kısa bilgi.</summary>
        public Action<string, int> Kaydet; public Action<string, bool> Bilgi;
        /// <summary>Uzun süren kopyalamada ilerleme çubuğu.</summary>
        public Action<bool> Mesgul;
        public ListBox Liste => liste;
        public int Sayi => basliklar.Sum(b => b.Evraklar.Count);
        public event Action Okundu;

        public PvDenetimGorunumu(Func<string> kok)
        {
            this.kok = kok; BackColor = Renk.Zemin; AllowDrop = true;
            yukle = new Buton("Evrak yükle", Ik.Yukle, ButonTuru.Birincil); yukle.Click += (s, e) => YukleSor();
            baslikEkle = new Buton("Başlık ekle", Ik.Ekle, ButonTuru.Ikincil); baslikEkle.Click += (s, e) => BaslikEkle();
            ozet = new DuzEtiket { Font = Tema.Yazi(Tema.Pt.Ikincil), ForeColor = Renk.Yazi2, BackColor = Renk.Zemin, UseMnemonic = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleRight };
            liste = new DenetimListesi { Bos = BosYazi, AllowDrop = true };
            liste.DoubleClick += (s, e) => { if (liste.Secili?.Evrak != null) Ac(liste.Secili.Evrak); };
            liste.BaslikYukle += b => DosyaSec(b.Ad);
            liste.MouseUp += (s, e) => { if (e.Button == MouseButtons.Right && liste.Secili != null) Menu(liste.Secili).ImlecteGoster(FindForm()); };
            liste.KeyDown += (s, e) =>
            {
                var x = liste.Secili; if (x == null) return;
                if (e.KeyCode == Keys.Enter) { e.Handled = true; if (x.Evrak != null) Ac(x.Evrak); else DosyaSec(x.Baslik.Ad); }
                if (e.KeyCode == Keys.F2 && !(x.Evrak == null && x.Baslik.Ad == "")) { e.Handled = true; AdDegistir(x); }
                if (e.KeyCode == Keys.Delete && x.Evrak != null) { e.Handled = true; Kaldir(x.Evrak); }
                if (e.KeyCode == Keys.Apps || e.KeyCode == Keys.F10 && e.Shift)
                {
                    e.Handled = true; var r = liste.GetItemRectangle(liste.SelectedIndex); var m = Menu(x); m.IlkiSec(); m.NoktadaGoster(FindForm(), liste.PointToScreen(new Point(Tema.S(24), r.Bottom)));
                }
            };
            foreach (Control c in new Control[] { this, liste })
            {
                c.DragEnter += (s, e) => e.Effect = Birakilabilir(e) ? DragDropEffects.Copy : DragDropEffects.None;
                c.DragOver += (s, e) => { bool o = Birakilabilir(e); e.Effect = o ? DragDropEffects.Copy : DragDropEffects.None; liste.Hedef = o ? HedefBaslik(e) : null; };
                c.DragLeave += (s, e) => liste.Hedef = null;
                c.DragDrop += (s, e) => { var b = HedefBaslik(e); liste.Hedef = null; if (Birakilabilir(e)) Yukle(b ?? "", (string[])e.Data.GetData(DataFormats.FileDrop)); };
            }
            sarma = InceKaydirma.Sar(liste); Controls.AddRange(new Control[] { yukle, baslikEkle, ozet, sarma });
        }

        bool Birakilabilir(DragEventArgs e) => !mesgul && e.Data.GetDataPresent(DataFormats.FileDrop);
        /// <summary>Bırakılan yerdeki başlık; boş alanda "" (başlıksız).</summary>
        string HedefBaslik(DragEventArgs e)
        {
            int i = liste.IndexFromPoint(liste.PointToClient(new Point(e.X, e.Y)));
            return i >= 0 && i < liste.Items.Count ? ((DenetimSatiri)liste.Items[i]).Baslik.Ad : "";
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e); if (sarma == null) return;
            yukle.Location = new Point(0, 0); baslikEkle.Location = new Point(yukle.Right + Tema.S(8), 0);
            ozet.SetBounds(baslikEkle.Right + Tema.S(12), 0, Math.Max(0, Width - Tema.S(12) - baslikEkle.Right - Tema.S(12)), yukle.Height);
            sarma.SetBounds(0, yukle.Bottom + Tema.S(8), Width, Math.Max(liste.ItemHeight, Height - yukle.Bottom - Tema.S(8)));
        }

        (string, string, string) BosYazi() => hata != "" ? (Ik.Uyari, "Evraklar okunamadı", hata) : !okundu ? (Ik.Belge, "Evraklar okunuyor…", "")
            : arama != "" ? (Ik.Ara, "Sonuç yok", "\"" + arama + "\" ile eşleşen evrak ya da başlık yok.")
            : (Ik.Belge, "Henüz denetim evrakı yok", "Dosyaları buraya sürükleyin ya da \"Evrak yükle\" ile seçin. İstenen her evrak için bir başlık açabilirsiniz.");

        // ------------------------------------------------------------------ okuma
        public void Ara(string s) { s = (s ?? "").Trim(); if (s == arama) return; arama = s; Yaz(); }

        /// <summary>Klasör arka planda okunur; seçim korunur.</summary>
        public async void Oku(string secilecek = null)
        {
            if (secilecek != null) sonrakiSecim = secilecek;
            if (okunuyor) { yeniden = true; return; }
            okunuyor = true; var k = kok(); List<PvDenetimBaslik> l = null; string h = "";
            try { l = await Task.Run(() => PvDenetim.Listele(k)); } catch (Exception e) { h = e.Message; }
            okunuyor = false; if (IsDisposed) return;
            if (yeniden) { yeniden = false; Oku(); return; } // okurken değişti: yalnız son hâli gösterilir
            var sec = sonrakiSecim; sonrakiSecim = null; Yerlestir(l ?? new List<PvDenetimBaslik>(), h, sec);
        }
        internal void Yerlestir(List<PvDenetimBaslik> l, string h = "", string secilecek = null) { basliklar = l; hata = h; okundu = true; Yaz(secilecek); Okundu?.Invoke(); }

        void Yaz(string secilecek = null)
        {
            var once = secilecek ?? liste.Secili?.Anahtar; int ust = liste.TopIndex; var satir = new List<DenetimSatiri>();
            bool Uyar(string s) => System.Globalization.CultureInfo.GetCultureInfo("tr-TR").CompareInfo.IndexOf(s, arama, System.Globalization.CompareOptions.IgnoreCase) >= 0;
            foreach (var b in basliklar)
            {
                bool hepsi = arama == "" || b.Ad != "" && Uyar(b.Ad); var ev = b.Evraklar.Where(x => hepsi || Uyar(x.Ad)).ToList();
                if (!hepsi && ev.Count == 0) continue;
                satir.Add(new DenetimSatiri { Baslik = b }); satir.AddRange(ev.Select(x => new DenetimSatiri { Baslik = b, Evrak = x }));
            }
            liste.BeginUpdate(); liste.Items.Clear(); liste.Items.AddRange(satir.ToArray());
            int i = once == null ? -1 : satir.FindIndex(x => x.Anahtar.Equals(once, StringComparison.OrdinalIgnoreCase)); if (i >= 0) liste.SelectedIndex = i;
            if (ust > 0 && ust < satir.Count && secilecek == null) liste.TopIndex = ust;
            liste.EndUpdate(); liste.Invalidate();
            int bos = basliklar.Count(b => b.Ad != "" && b.Evraklar.Count == 0);
            ozet.Text = basliklar.Count == 0 ? "" : Sayi + " evrak" + (bos > 0 ? ", " + bos + " başlık boş" : ""); ozet.ForeColor = bos > 0 ? Renk.TuruncuKoyu : Renk.Yazi2;
        }

        // ------------------------------------------------------------------ işlemler
        IWin32Window Sahip => FindForm();
        void YukleSor()
        {
            if (mesgul) return; var l = basliklar.Where(b => b.Ad != "").ToList();
            if (l.Count == 0) { DosyaSec(""); return; }
            var m = new AcilirMenu(); foreach (var b in l.Take(20)) { var ad = b.Ad; m.Ekle(ad, Ik.Klasor, () => DosyaSec(ad), false, b.Evraklar.Count == 0 ? "boş" : ""); }
            m.Ayrac().Ekle("Başlıksız", Ik.Belge, () => DosyaSec("")).Ekle("Yeni başlık…", Ik.Ekle, () => { var ad = BaslikEkle(); if (ad != null) DosyaSec(ad); });
            m.IlkiSec(); m.NoktadaGoster(FindForm(), yukle.PointToScreen(new Point(0, yukle.Height + Tema.S(4))));
        }

        void DosyaSec(string baslik)
        {
            if (mesgul) return;
            using (var d = new OpenFileDialog { Title = baslik == "" ? "Yüklenecek evrakları seçin" : baslik + " için evrak seçin", Multiselect = true, Filter = "Evrak (PDF, Word, Excel, fotoğraf)|*.pdf;*.doc;*.docx;*.xls;*.xlsx;*.jpg;*.jpeg;*.png;*.tif;*.tiff|Bütün dosyalar|*.*" })
                if (d.ShowDialog(Sahip) == DialogResult.OK) Yukle(baslik, d.FileNames);
        }

        internal async void Yukle(string baslik, string[] dosyalar)
        {
            if (mesgul || dosyalar == null || dosyalar.Length == 0) return;
            var k = kok(); MesgulYap(true); PvDenetim.YuklemeSonucu s;
            try { s = await Task.Run(() => PvDenetim.Yukle(k, baslik, dosyalar)); } catch (Exception e) { s = new PvDenetim.YuklemeSonucu(); s.Hatalar.Add(e.Message); }
            if (IsDisposed) return; MesgulYap(false);
            if (s.Eklenen > 0) Kaydet?.Invoke("Evde Destek: " + s.Eklenen + " denetim evrakı yüklendi" + (baslik != "" ? ", " + baslik : ""), 1);
            Oku(s.Son != "" ? s.Son : null);
            var m = s.Eklenen > 0 ? s.Eklenen + " evrak yüklendi" + (s.ZatenVar > 0 ? ", " + s.ZatenVar + " evrak zaten vardı" : "") : s.ZatenVar > 0 ? (s.ZatenVar == 1 ? "Bu evrak zaten yüklü" : "Bu evraklar zaten yüklü") : "";
            if (m != "") Bilgi?.Invoke(m, false);
            if (s.Hatalar.Count > 0) MK.Bilgi(Sahip, s.Eklenen > 0 ? "Bazı evraklar yüklenemedi" : "Evrak yüklenemedi", string.Join("\n", s.Hatalar.Take(8)) + (s.Hatalar.Count > 8 ? "\nve " + (s.Hatalar.Count - 8) + " dosya daha" : ""), true);
        }
        void MesgulYap(bool v) { mesgul = v; yukle.Enabled = baslikEkle.Enabled = !v; Mesgul?.Invoke(v); }

        /// <summary>Eklenen başlığın adı; vazgeçilirse null.</summary>
        string BaslikEkle()
        {
            if (mesgul) return null; string ad = "", yazi = "Denetimde istenen evrakın adını yazın. Başlık boş kaldıkça listede turuncu görünür.";
            while (true)
            {
                ad = Diyalog.Metin(Sahip, "Başlık ekle", yazi, ad, "Ekle"); if (ad == null) return null;
                string h; try { h = PvDenetim.BaslikEkle(kok(), ref ad); } catch (Exception e) { h = e.Message; }
                if (h == null) { Kaydet?.Invoke("Evde Destek: denetim başlığı eklendi: " + ad, 1); Oku("b|" + ad); return ad; }
                yazi = h;
            }
        }

        void AdDegistir(DenetimSatiri x)
        {
            if (mesgul) return; var ad = x.Evrak != null ? Path.GetFileNameWithoutExtension(x.Evrak.Ad) : x.Baslik.Ad; string yazi = x.Evrak != null ? "Evrakın yeni adını yazın." : "Başlığın yeni adını yazın.";
            while (true)
            {
                ad = Diyalog.Metin(Sahip, "Adını değiştir", yazi, ad, "Kaydet"); if (ad == null) return;
                string h, sec = "b|" + ad;
                try { if (x.Evrak != null) h = PvDenetim.AdDegistir(kok(), x.Evrak.Yol, ad, out sec); else { h = PvDenetim.BaslikAdDegistir(kok(), x.Baslik.Ad, ref ad); sec = "b|" + ad; } }
                catch (Exception e) { h = e is IOException && x.Evrak != null ? "Evrak başka bir programda açık olabilir. Kapatıp yeniden deneyin." : e.Message; }
                if (h == null) { Oku(sec); return; }
                yazi = h;
            }
        }

        void Ac(PvDenetimEvrak e)
        {
            try { if (!File.Exists(e.Yol)) { Bilgi?.Invoke("Evrak bulunamadı, liste yenilendi", true); Oku(); return; } Process.Start(new ProcessStartInfo(e.Yol) { UseShellExecute = true }); }
            catch (Exception x) { Bilgi?.Invoke("Evrak açılamadı: " + x.Message, true); }
        }
        void KlasordeGoster(string yol, bool sec)
        {
            try { Process.Start("explorer.exe", sec ? "/select,\"" + yol + "\"" : "\"" + yol + "\""); } catch (Exception x) { Bilgi?.Invoke("Klasör açılamadı: " + x.Message, true); }
        }

        void Kaldir(PvDenetimEvrak e)
        {
            if (mesgul || MK.Sor(Sahip, "Evrak kaldırılsın mı?", e.Ad + "\n\nDosya silinmez, KALDIRILANLAR klasörüne taşınır.", "Kaldır") != true) return;
            try { PvDenetim.Kaldir(kok(), e.Yol); Kaydet?.Invoke("Evde Destek: denetim evrakı kaldırıldı: " + e.Ad, 1); Bilgi?.Invoke("Evrak kaldırıldı", false); }
            catch (Exception x) { MK.Bilgi(Sahip, "Evrak kaldırılamadı", x is IOException ? "Evrak başka bir programda açık olabilir. Kapatıp yeniden deneyin." : x.Message, true); }
            Oku();
        }

        AcilirMenu Menu(DenetimSatiri x)
        {
            var m = new AcilirMenu(); var e = x.Evrak;
            if (e == null)
            {
                m.Ekle("Bu başlığa evrak yükle…", Ik.Yukle, () => DosyaSec(x.Baslik.Ad), false, "Enter");
                m.Ekle("Klasörü aç", Ik.KlasorAc, () => KlasordeGoster(x.Baslik.Ad == "" ? PvDenetim.Yol(kok()) : Path.Combine(PvDenetim.Yol(kok()), x.Baslik.Ad), false));
                if (x.Baslik.Ad == "") return m;
                m.Ekle("Adını değiştir…", Ik.Duzenle, () => AdDegistir(x), false, "F2");
                return m.Ayrac().Ekle("Başlığı kaldır", Ik.Eksi, () =>
                {
                    string h; try { h = PvDenetim.BaslikKaldir(kok(), x.Baslik.Ad); } catch (Exception ex) { h = ex.Message; }
                    if (h != null) MK.Bilgi(Sahip, "Başlık kaldırılamadı", h, true); Oku();
                });
            }
            m.Ekle("Aç", Ik.Ac, () => Ac(e), false, "Enter").Ekle("Klasörde göster", Ik.KlasorAc, () => KlasordeGoster(e.Yol, true)).Ekle("Adını değiştir…", Ik.Duzenle, () => AdDegistir(x), false, "F2").Ayrac();
            foreach (var b in basliklar.Where(b => b.Ad != "" && b.Ad != e.Baslik).Take(12))
            {
                var ad = b.Ad; m.Ekle("Taşı: " + ad, Ik.Klasor, () =>
                { try { Oku(PvDenetim.Tasi(kok(), e.Yol, ad)); } catch (Exception ex) { MK.Bilgi(Sahip, "Evrak taşınamadı", ex is IOException ? "Evrak başka bir programda açık olabilir." : ex.Message, true); } });
            }
            return m.Ayrac().Ekle("Kaldır…", Ik.Eksi, () => Kaldir(e), false, "Delete");
        }
    }

    class DenetimSatiri
    {
        public PvDenetimBaslik Baslik; public PvDenetimEvrak Evrak;
        public string Anahtar => Evrak != null ? Evrak.Yol : "b|" + Baslik.Ad;
        public override string ToString() => Evrak != null ? Evrak.Ad : (Baslik.Ad == "" ? "Başlıksız" : Baslik.Ad) + ", " + (Baslik.Evraklar.Count == 0 ? "evrak yok" : Baslik.Evraklar.Count + " evrak");
    }

    /// <summary>Başlık satırı: durum simgesi, ad, sayı, sağda "Yükle". Evrak satırı: girintili ad, sağda tarih ve boyut.</summary>
    class DenetimListesi : CizimListesi
    {
        public Func<(string ikon, string baslik, string alt)> Bos; public event Action<PvDenetimBaslik> BaslikYukle;
        string hedef; bool eylemde;
        /// <summary>Dosya sürüklenirken bırakılacağı başlık.</summary>
        public string Hedef { get => hedef; set { if (hedef == value) return; hedef = value; Invalidate(); } }
        public DenetimListesi() { ItemHeight = Tema.S(Olcu.ListeSatiri); AccessibleName = "Denetim evrakları"; }
        public DenetimSatiri Secili => SelectedItem as DenetimSatiri;
        int Gen => Math.Min(Width, Parent?.Width ?? Width) - Tema.S(12);
        protected override void BosCiz(Graphics g) { var (i, b, a) = Bos(); Tema.BosCiz(g, new Rectangle(0, 0, Gen, Height), i, b, a); }
        Rectangle EylemYeri(Rectangle b) { int w = Tema.S(76); return new Rectangle(b.X + Gen - w - Tema.S(6), b.Y + Tema.S(3), w, b.Height - Tema.S(6)); }
        bool Eylemde(Point p) { int i = IndexFromPoint(p); return i >= 0 && i < Items.Count && ((DenetimSatiri)Items[i]).Evrak == null && EylemYeri(GetItemRectangle(i)).Contains(p); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); bool v = Eylemde(e.Location); if (v != eylemde) { eylemde = v; Cursor = v ? Cursors.Hand : Cursors.Default; SatirYenile(Uzerinde); } }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Right) { int i = IndexFromPoint(e.Location); if (i >= 0 && i < Items.Count) SelectedIndex = i; } base.OnMouseDown(e); }
        protected override void OnMouseClick(MouseEventArgs e) { base.OnMouseClick(e); if (e.Button == MouseButtons.Left && Eylemde(e.Location)) BaslikYukle?.Invoke(((DenetimSatiri)Items[IndexFromPoint(e.Location)]).Baslik); }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            using (var bg = BufferedGraphicsManager.Current.Allocate(e.Graphics, e.Bounds)) { Ciz(bg.Graphics, e); bg.Render(); }
        }
        void Ciz(Graphics g, DrawItemEventArgs e)
        {
            var o = (DenetimSatiri)Items[e.Index]; var b = e.Bounds; Tema.Kaliteli(g); int gen = Gen;
            using (var z = new SolidBrush(BackColor)) g.FillRectangle(z, b);
            bool sec = (e.State & DrawItemState.Selected) != 0, uz = e.Index == Uzerinde, bas = o.Evrak == null; var r = new RectangleF(b.X, b.Y, gen, b.Height);
            if (hedef != null && hedef == o.Baslik.Ad) Tema.Doldur(g, r, Tema.S(4), Renk.VurguZemin);
            else if (sec) Tema.SeciliSatir(g, r);
            else if (uz) Tema.Doldur(g, r, Tema.S(4), Renk.Hover);
            else if (bas && e.Index > 0) Tema.Ayrac(g, r.X, r.Right, b.Y);
            if (Focused && ShowFocusCues && (e.State & DrawItemState.Focus) != 0) Tema.OdakCiz(g, r, Tema.S(4));
            var f = Tema.Yazi(Tema.Pt.Govde); var fk = Tema.YaziKalin(Tema.Pt.Govde); var fs = Tema.Yazi(Tema.Pt.Ikincil);
            if (bas)
            {
                bool bosMu = o.Baslik.Evraklar.Count == 0, adsiz = o.Baslik.Ad == "";
                Tema.Ikon(g, adsiz ? Ik.Belge : bosMu ? Ik.Daire : Ik.TikDaire, new RectangleF(b.X + Tema.S(12), b.Y, Tema.S(16), b.Height), 16, adsiz ? Renk.Yazi2 : bosMu ? Renk.Turuncu : Renk.Yesil);
                var ey = EylemYeri(b); string sayi = bosMu ? "Evrak yok" : o.Baslik.Evraklar.Count + " evrak"; float sw = Tema.Olc(g, sayi, fs) + Tema.S(4), x = b.X + Tema.S(38);
                string ad = adsiz ? "Başlıksız" : o.Baslik.Ad; float aw = Math.Min(Tema.Olc(g, ad, fk) + Tema.S(2), ey.Left - x - sw - Tema.S(20));
                Tema.YaziCiz(g, ad, fk, Renk.Yazi, new RectangleF(x, b.Y, aw, b.Height));
                Tema.YaziCiz(g, sayi, fs, bosMu ? Renk.TuruncuKoyu : Renk.Yazi2, new RectangleF(x + aw + Tema.S(10), b.Y, sw, b.Height));
                if (uz && eylemde) Tema.Doldur(g, ey, Tema.S(Olcu.Yaricap), Renk.VurguZemin);
                Tema.Ikon(g, Ik.Yukle, new RectangleF(ey.X + Tema.S(9), ey.Y, Tema.S(14), ey.Height), 14, Renk.Vurgu);
                Tema.YaziCiz(g, "Yükle", f, Renk.Vurgu, new RectangleF(ey.X + Tema.S(28), ey.Y, ey.Width - Tema.S(28), ey.Height));
                return;
            }
            string uzn = Path.GetExtension(o.Evrak.Ad).ToLowerInvariant(); bool resim = uzn == ".jpg" || uzn == ".jpeg" || uzn == ".png" || uzn == ".tif" || uzn == ".tiff";
            Tema.Ikon(g, resim ? Ik.Resim : Ik.Belge, new RectangleF(b.X + Tema.S(38), b.Y, Tema.S(16), b.Height), 16, Renk.Yazi2);
            float bw = Tema.S(64), tw = Tema.S(104), sag = b.X + gen - Tema.S(12);
            Tema.YaziCiz(g, Sem.Ajan.PaylasForm.Boyut(o.Evrak.Boyut), fs, Renk.Yazi2, new RectangleF(sag - bw, b.Y, bw, b.Height), StringAlignment.Far);
            Tema.YaziCiz(g, o.Evrak.Eklenme == DateTime.MinValue ? "" : o.Evrak.Eklenme.ToString("dd.MM.yyyy"), fs, Renk.Yazi2, new RectangleF(sag - bw - tw, b.Y, tw, b.Height), StringAlignment.Far);
            float nx = b.X + Tema.S(62), nw = sag - bw - tw - nx; var yf = sec ? fk : f; // uzantı görünür kalsın diye ortadan kısalır
            Tema.YaziCiz(g, Tema.OrtadanKisalt(g, o.Evrak.Ad, yf, nw, 10), yf, Renk.Yazi, new RectangleF(nx, b.Y, nw, b.Height));
        }
    }
}
