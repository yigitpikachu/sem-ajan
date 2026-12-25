// Raporlar: küçük pencereler. Ortak satır ve alan, atlanan dosyalar, öğrenci listesi, veli bilgisi, kontrol / düzeltme.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.Ortak;
using MK = Sem.Arayuz.MesajKutusu;

namespace Sem.Yonetici
{
    /// <summary>
    /// Pencere içi liste satırı: solda simge, bir ya da iki satır yazı, sağda kısa bilgi ya da ok. Yukarı / aşağı oklarla komşu satıra
    /// geçilir, Enter ya da boşluk tıklama sayılır. Kapalı (Enabled = false) satır soluk çizilir ve seçilemez.
    /// </summary>
    class RaporSatiri : OdakliDenetim
    {
        /// <summary>Simgenin rengi (boşsa gri). Simge yoksa solda nokta.</summary>
        public Color Nokta = Color.Empty;
        public string Ikon = "", Alt = "", Sag = "";
        /// <summary>Sağda ok: tıklayınca başka bir adım açılır.</summary>
        public bool Ok;
        /// <summary>İsteğe bağlı 3. satır: dosyanın ilk satırları (atlananlarda açmadan ne olduğu görünsün). En çok 2 satır.</summary>
        public string Ozet { get => ozet; set { ozet = value ?? ""; Height = Tema.S(ozet == "" ? (Alt == "" ? 36 : 48) : 92); Invalidate(); } }
        string ozet = "";
        bool secili, uzerinde;
        public bool Secili { get => secili; set { if (secili != value) { secili = value; Invalidate(); } } }

        public RaporSatiri(string baslik, string alt = "", string sag = "") : base(AccessibleRole.ListItem)
        {
            Text = baslik; Alt = alt; Sag = sag; AccessibleName = baslik + (alt != "" ? ", " + alt : "");
            Cursor = Cursors.Hand; Height = Tema.S(alt == "" ? 36 : 48);
        }

        protected override void OnMouseEnter(EventArgs e) { uzerinde = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { uzerinde = false; Invalidate(); base.OnMouseLeave(e); }
        // Sağ tık seçim ya da işlem sayılmaz
        protected override void OnClick(EventArgs e) { if (!(e is MouseEventArgs m) || m.Button == MouseButtons.Left) base.OnClick(e); }
        protected override bool IsInputKey(Keys k) => k == Keys.Up || k == Keys.Down || base.IsInputKey(k);
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)
            {
                e.Handled = true;
                var l = Parent?.Controls.OfType<RaporSatiri>().Where(s => s.Enabled).OrderBy(s => s.Top).ToList();
                int i = l?.IndexOf(this) ?? -1, j = i + (e.KeyCode == Keys.Down ? 1 : -1);
                if (i >= 0 && j >= 0 && j < l.Count) l[j].Focus();
            }
            else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; OnClick(EventArgs.Empty); }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            var r = new RectangleF(0, 0, Width, Height);
            if (Secili) Tema.SeciliSatir(g, r);
            else if (uzerinde && Enabled && Cursor != Cursors.Default) Tema.Doldur(g, r, Tema.S(4), Renk.Hover);
            else Tema.Ayrac(g, Tema.S(12), Width - Tema.S(12), Height - 1);
            if (OdakGorunur) Tema.OdakCiz(g, r, Tema.S(4));
            Color ana = Enabled ? Renk.Yazi : Renk.Yazi3, ikincil = Enabled ? Renk.Yazi2 : Renk.Yazi3;
            float x = Tema.S(12), ustH = ozet == "" ? Height : Tema.S(48);
            if (Ikon != "") { Tema.Ikon(g, Ikon, new RectangleF(x, 0, Tema.S(18), ustH), 18, !Enabled ? Renk.Yazi3 : Nokta != Color.Empty ? Renk.Metin(Nokta) : Renk.Yazi2); x += Tema.S(30); }
            else if (Nokta != Color.Empty) { Tema.Nokta(g, x + Tema.S(4), ustH / 2f, Nokta); x += Tema.S(18); }
            float son = Width - Tema.S(12); var fi = Tema.Yazi(Tema.Pt.Ikincil);
            if (Ok) { Tema.Ikon(g, Ik.Sag, new RectangleF(son - Tema.S(14), 0, Tema.S(14), ustH), 12, Renk.Yazi3); son -= Tema.S(24); }
            if (Sag != "") { float sw = Math.Min(Width * 0.4f, Tema.Olc(g, Sag, fi) + Tema.S(4)); Tema.YaziCiz(g, Sag, fi, ikincil, new RectangleF(son - sw, 0, sw, ustH), StringAlignment.Far); son -= sw + Tema.S(12); }
            float w = son - x, orta = ustH / 2f;
            var fb = Secili ? Tema.YaziKalin(Tema.Pt.Govde) : Tema.Yazi(Tema.Pt.Govde);
            if (Alt == "") Tema.YaziCiz(g, Text, fb, ana, new RectangleF(x, 0, w, ustH));
            else
            {
                Tema.YaziCiz(g, Text, fb, ana, new RectangleF(x, orta - Tema.S(19), w, Tema.S(20)));
                Tema.YaziCiz(g, Alt, fi, ikincil, new RectangleF(x, orta, w, Tema.S(18)));
            }
            if (ozet == "") return;
            using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisWord, FormatFlags = StringFormatFlags.LineLimit })
            using (var b = new SolidBrush(Renk.Yazi2))
                g.DrawString(ozet, fi, b, new RectangleF(x - Tema.S(2), Tema.S(48), w + Tema.S(4), fi.GetHeight(g) * 2 + 2), sf);
        }
    }

    /// <summary>Etiket, giriş kutusu ve altında kısa yardım / hata yazısı. Hata yazmaya başlayınca kalkar.</summary>
    class FormAlan
    {
        public readonly Label Etiket, Alt; public readonly Giris Kutu;
        string yardim;
        /// <summary>Alandan çıkınca telefon "05xx xxx xx xx" biçimine getirilir.</summary>
        public void TelefonBicimi() => Kutu.Kutu.Leave += (s, e) => { var y = Sem.Mantik.Bicim.Telefon(Kutu.Text); if (y != Kutu.Text.Trim()) Kutu.Text = y; };
        public FormAlan(Control kap, string etiket, string metin, string ipucu, int x, int y, int w, string yardim = "", int satir = 1)
        {
            this.yardim = yardim;
            Etiket = Yazi.Etiket(etiket, Tema.Pt.Ikincil, true, Renk.Yazi2); Etiket.Location = new Point(x, y);
            Kutu = new Giris(false, satir > 1) { Ipucu = ipucu, Text = metin ?? "", Location = new Point(x, y + Tema.S(20)), Width = w };
            Kutu.Kutu.AccessibleName = etiket;
            if (satir > 1) { Kutu.Height = Tema.S(18 + satir * 19); Kutu.Kutu.AcceptsReturn = false; }
            Alt = Yazi.Etiket(yardim, Tema.Pt.Ikincil, false, Renk.Yazi2, false); Alt.AutoEllipsis = true;
            Alt.SetBounds(x, Kutu.Bottom + Tema.S(3), w, Tema.S(18));
            Kutu.TextChanged += (s, e) => HataKaldir();
            kap.Controls.AddRange(new Control[] { Etiket, Kutu, Alt });
        }
        public int Son => Alt.Bottom + Tema.S(7);
        public string Metin => Kutu.Text.Trim();
        public string Yardim { get => yardim; set { yardim = value; if (!Kutu.Hatali) { Alt.ForeColor = Renk.Yazi2; Alt.Text = value; } } }
        void HataKaldir() { if (Alt.ForeColor == Renk.HataKoyu) { Alt.ForeColor = Renk.Yazi2; Alt.Text = yardim; } }
        /// <summary>Hatayı alanın altına yazar ve alana gider. Her zaman false döner.</summary>
        public bool Hata(string s) { Kutu.Hatali = true; Alt.ForeColor = Renk.HataKoyu; Alt.Text = s; Kutu.Focus(); return false; }
        public bool Etkin { set { Kutu.Enabled = value; Etiket.ForeColor = value ? Renk.Yazi2 : Renk.Yazi3; } }
        public bool Gorunur { set { Kutu.Visible = Etiket.Visible = Alt.Visible = value; } }
    }

    // ================================================================== Atlananlar (rapor değil / okunamadı / büyük)
    /// <summary>
    /// Atlanan dosyaları gözden geçirme: solda dosyalar, sağda seçilinin sayfası. "Kontrole al" (rapormuş), "Yok say" (listeden gizle), "Geri al".
    /// İşlemden sonra sıradaki dosya seçilir.
    /// </summary>
    class RaporAtlananForm : ModernForm
    {
        readonly IRaporKanal kanal; readonly Action<string, int> kaydet;
        RDurum d;
        readonly Panel kutu; readonly Label durum; readonly Anahtar yokSayilanlar;
        bool mesgul;
        // Sağda seçili dosyanın önizlemesi ve işlemleri (Osman 1.9.6: açmadan rapor mu anlaşılsın)
        internal readonly RaporOnizleme Onizleme = new RaporOnizleme();
        readonly Buton kontrolBtn, acBtn, yokBtn;
        RAtlanan secili;

        public RaporAtlananForm(IRaporKanal kanal, RDurum d, Action<string, int> kaydet) : base("Atlanan dosyalar", 900, 540)
        {
            SabitBoyut = true;
            this.kanal = kanal; this.d = d; this.kaydet = kaydet;
            const AnchorStyles altSol = AnchorStyles.Bottom | AnchorStyles.Left, dikey = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
            int pw = Tema.S(440), g = Icerik.Width - pw - Tema.S(24), px = g + Tema.S(24), bh = Tema.S(Olcu.Buton), y = 0;
            kontrolBtn = new Buton("Kontrole al", Ik.Tik, ButonTuru.Birincil) { Anchor = altSol };
            acBtn = new Buton("Dosyayı aç", Ik.Goz, ButonTuru.Ikincil) { Anchor = altSol };
            yokBtn = new Buton("Yok say", "", ButonTuru.Ikincil) { Anchor = altSol };
            Onizleme.SetBounds(px, 0, pw, Icerik.Height - bh - Tema.S(12)); Onizleme.Anchor = dikey;
            Onizleme.Ac += (s, e) => { if (secili != null && secili.Var) Ac(secili); };
            kontrolBtn.Location = new Point(px, Icerik.Height - bh);
            acBtn.Location = new Point(kontrolBtn.Right + Tema.S(8), kontrolBtn.Top);
            yokBtn.Location = new Point(px + pw - yokBtn.Width, kontrolBtn.Top);
            kontrolBtn.Click += (s, e) => { if (secili != null) Islem(secili, "kontrol", "Kontrole alınıyor…"); };
            acBtn.Click += (s, e) => { if (secili != null) Ac(secili); };
            yokBtn.Click += (s, e) => { if (secili == null) return; if (secili.YokSay) Islem(secili, "geri", "Geri alınıyor…"); else Islem(secili, "yoksay", "Kaydediliyor…"); };
            var ac = Yazi.Etiket("Rapor sayılmayan ya da okunamayan dosyalar 30 gün saklanır. Rapor olanı kontrole alın.", Tema.Pt.Govde, false, Renk.Yazi2, false);
            ac.SetBounds(0, y, g, Tema.S(40)); y += Tema.S(48);
            yokSayilanlar = new Anahtar("Yok sayılanları da göster") { Location = new Point(0, y), Width = g };
            yokSayilanlar.Degisti += (s, e) => Ciz();
            y += Tema.S(40);
            kutu = new Panel { AutoScroll = true, BackColor = Renk.Zemin, Size = new Size(g, Icerik.Height - y - Tema.S(36)) };
            var dis = InceKaydirma.Sar(kutu); dis.SetBounds(0, y, g, Icerik.Height - y - Tema.S(36)); dis.Anchor = dikey;
            durum = Yazi.Etiket("", Tema.Pt.Ikincil, false, Renk.Yazi2, false); durum.SetBounds(0, Icerik.Height - Tema.S(26), g, Tema.S(22)); durum.AutoEllipsis = true; durum.Anchor = altSol;
            Icerik.Controls.AddRange(new Control[] { ac, yokSayilanlar, dis, durum, Onizleme, kontrolBtn, acBtn, yokBtn });
            Ciz();
        }

        void Ciz(int sira = 0)
        {
            kutu.SuspendLayout();
            foreach (Control c in kutu.Controls.Cast<Control>().ToList()) { kutu.Controls.Remove(c); c.Dispose(); }
            var l = d.Atlananlar.Where(x => yokSayilanlar.Acik || !x.YokSay).ToList();
            int yy = 0, w = kutu.Width - Tema.S(30);
            if (l.Count == 0)
            {
                var bos = Yazi.Etiket(yokSayilanlar.Acik ? "Atlanan dosya yok." : "Bakılacak dosya kalmadı.", Tema.Pt.Govde, false, Renk.Yazi2, false);
                bos.SetBounds(0, Tema.S(8), w, Tema.S(30)); kutu.Controls.Add(bos);
            }
            foreach (var a in l)
            {
                var ad = a.Dosya != "" ? a.Dosya : a.Foto ? "Fotoğraf" : "Dosya";
                bool okunmadi = a.Neden.StartsWith("okunamadı", StringComparison.CurrentCultureIgnoreCase);
                var s = new RaporSatiri(ad, a.Neden + (a.Gonderen != "" ? ", " + a.Gonderen : "") + ", " + RaporIstemci.KisaZaman(a.Tarih), a.YokSay ? "Yok sayıldı" : "")
                { Ikon = a.Foto ? Ik.Resim : Ik.Belge, Width = w, Location = new Point(0, yy), Nokta = okunmadi ? Renk.Turuncu : Color.Empty, Ozet = a.Metin, Tag = a.Id };
                s.Secili = secili != null && secili.Id == a.Id;
                s.Click += (o, e) => Sec(a); s.Enter += (o, e) => Sec(a);
                s.MouseUp += (o, e) => { if (e.Button == MouseButtons.Right) { Sec(a); IslemMenu(a); } };
                kutu.Controls.Add(s); yy += s.Height;
            }
            kutu.ResumeLayout();
            if (secili == null || !l.Any(x => x.Id == secili.Id)) Sec(l.Count == 0 ? null : l[Math.Max(0, Math.Min(sira, l.Count - 1))]);
            else Dugmeler();
            if (!mesgul) { durum.ForeColor = Renk.Yazi2; durum.Text = l.Count == 0 ? "" : l.Count + " dosya"; }
        }

        void Sec(RAtlanan a)
        {
            bool ayni = a != null && secili != null && a.Id == secili.Id;
            secili = a;
            foreach (var r in kutu.Controls.OfType<RaporSatiri>())
            {
                r.Secili = a != null && r.Tag as string == a.Id;
                if (r.Secili && !ayni) kutu.ScrollControlIntoView(r);
            }
            Dugmeler();
            if (ayni) return;
            if (a == null) { Onizleme.Bos("Listeden bir dosya seçin"); return; }
            var kn = kanal; var id = a.Id;
            Onizleme.Yukle(a.Var && kn != null ? (Func<(string, byte[])>)(() => RaporIstemci.Dosya(kn, id, "kontrol")) : null, a.Metin);
        }

        void Dugmeler()
        {
            bool var = secili != null;
            kontrolBtn.Enabled = yokBtn.Enabled = var && !mesgul; acBtn.Enabled = var && secili.Var && !mesgul;
            var y = secili != null && secili.YokSay ? "Geri al" : "Yok say";
            if (yokBtn.Text != y) { yokBtn.Text = y; yokBtn.BoyutAyarla(); yokBtn.Left = Onizleme.Right - yokBtn.Width; }
        }

        void IslemMenu(RAtlanan a)
        {
            if (mesgul) return;
            var m = new AcilirMenu();
            m.Ekle("Kontrole al", Ik.Tik, () => Islem(a, "kontrol", "Kontrole alınıyor…"));
            if (a.Var) m.Ekle("Dosyayı aç", Ik.Goz, () => Ac(a));
            if (a.YokSay) m.Ekle("Geri al", Ik.Geri, () => Islem(a, "geri", "Geri alınıyor…"));
            else m.Ekle("Yok say", Ik.Kapat, () => Islem(a, "yoksay", "Kaydediliyor…"));
            m.ImlecteGoster(this);
        }

        void Yaz(string s, Color renk) { durum.ForeColor = renk; durum.Text = s; }
        void Ui(Action a) { try { if (!IsDisposed && IsHandleCreated) BeginInvoke(a); } catch { } }

        void Ac(RAtlanan a)
        {
            Yaz("Açılıyor…", Renk.Yazi2);
            Task.Run(() =>
            {
                string h = null;
                try { RaporIstemci.AcDosya(RaporIstemci.Dosya(kanal, a.Id, "kontrol")); } catch (Exception ex) { h = ex.Message; }
                Ui(() => Yaz(h == null ? "Açıldı" : "Açılamadı: " + h, h == null ? Renk.YesilKoyu : Renk.HataKoyu));
            });
        }

        void Islem(RAtlanan a, string islem, string bekle)
        {
            if (mesgul) return;
            int sira = d.Atlananlar.Where(x => yokSayilanlar.Acik || !x.YokSay).ToList().FindIndex(x => x.Id == a.Id);
            mesgul = true; Dugmeler(); Yaz(bekle, Renk.Yazi2);
            Task.Run(() =>
            {
                string h = null, sonuc = "";
                try
                {
                    var c = kanal.Gonder(new Mesaj("RAPOR_ATLANAN") { ["id"] = a.Id, ["islem"] = islem, ["kullanici"] = Environment.UserName }, 20000);
                    if (!c.Tamam) throw new Exception(c["aciklama"]);
                    sonuc = c["sonuc"];
                    d = RaporIstemci.Durum(kanal);
                }
                catch (Exception ex) { h = ex.Message; }
                Ui(() =>
                {
                    mesgul = false; Dugmeler();
                    if (h != null) { Yaz("Yapılamadı: " + h, Renk.HataKoyu); return; }
                    Ciz(sira);
                    Yaz(islem == "kontrol" ? (sonuc == "sirada" ? "Telegram'dan yeniden alınıyor, birkaç dakika içinde Bakılacak'ta görünür" : "Bakılacak listesine alındı") : islem == "yoksay" ? "Yok sayıldı" : "Geri alındı", Renk.YesilKoyu);
                    if (islem == "kontrol") kaydet?.Invoke("Raporlar: atlanan bir dosya kontrole alındı", 0);
                });
            });
        }
    }

    // ================================================================== İçe aktarma ilerlemesi
    /// <summary>Klasörden ya da ZIP'ten aktarma sürerken: kaçıncı dosyada olduğu, sonuç sayıları ve "Durdur". Kapatmak da durdurur.</summary>
    class RaporAktarimForm : ModernForm
    {
        public readonly System.Threading.CancellationTokenSource Iptal = new System.Threading.CancellationTokenSource();
        readonly Label durum, ayrinti; readonly InceCubuk cubuk; readonly Buton dur; bool bitti;
        public RaporAktarimForm(string baslik) : base(baslik, 420, 190)
        {
            durum = Yazi.Etiket("PDF dosyaları aranıyor…", Tema.Pt.Govde, false, Renk.Yazi, false); durum.SetBounds(0, 0, Icerik.Width, Tema.S(22));
            cubuk = new InceCubuk(); cubuk.SetBounds(0, Tema.S(30), Icerik.Width, Tema.S(4));
            ayrinti = Yazi.Etiket("", Tema.Pt.Ikincil, false, Renk.Yazi2, false); ayrinti.SetBounds(0, Tema.S(44), Icerik.Width, Tema.S(38));
            dur = new Buton("Durdur", "", ButonTuru.Ikincil) { Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            dur.Location = new Point(Icerik.Width - dur.Width, Icerik.Height - dur.Height); dur.Click += (s, e) => Durdur();
            Icerik.Controls.AddRange(new Control[] { durum, cubuk, ayrinti, dur }); SabitBoyut = true;
            FormClosing += (s, e) => { if (!bitti) { e.Cancel = true; Durdur(); } };
        }
        void Durdur() { Iptal.Cancel(); dur.Enabled = false; durum.Text = "Durduruluyor, sıradaki dosya bitince kapanır…"; }
        public void Ilerle(int sira, int toplam, string sayilar)
        {
            if (!Iptal.IsCancellationRequested) durum.Text = "İçe aktarılıyor, " + sira + " / " + toplam;
            cubuk.Oran = (sira - 1f) / Math.Max(1, toplam); cubuk.Invalidate(); ayrinti.Text = sayilar;
        }
        public void Bitir() { bitti = true; Close(); }
        protected override void Dispose(bool d) { if (d) Iptal.Dispose(); base.Dispose(d); }
    }

    // ================================================================== Öğrenci listesi
    /// <summary>
    /// Öğrenci listesini yapıştırma (e-Okul / MEBBİS tablosu, başlık satırıyla). Önce bu bilgisayarda çözülüp denetlenir,
    /// sonra rapor bilgisayarına gönderilir; liste yalnız orada saklanır. Panelde ve "Yönet" izinli bilgisayarlarda açılır.
    /// </summary>
    class OgrenciListesiForm : ModernForm
    {
        public string Sonuc = "";
        readonly OgrenciListesiGovdesi govde; readonly Buton kaydet;

        public OgrenciListesiForm(IRaporKanal kanal, int sayi, string zaman) : base("Öğrenci listesi", 520, 440)
        {
            kaydet = AltDugmeler("Kaydet"); kaydet.Enabled = false;
            govde = new OgrenciListesiGovdesi(sayi, zaman) { Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            govde.SetBounds(0, 0, Icerik.Width, kaydet.Top - Tema.S(12)); govde.Yerlestir();
            Icerik.Controls.Add(govde);
            govde.Degisti += () => kaydet.Enabled = govde.Gecerli;
            kaydet.Click += (s, e) =>
            {
                if (!govde.KisaListeOnayi(this)) return;
                var metin = govde.Metin;
                kaydet.Enabled = govde.Enabled = false; govde.Yaz("Rapor bilgisayarına gönderiliyor…", Renk.Yazi2);
                Task.Run(() =>
                {
                    Mesaj c; try { c = kanal.Gonder(OgrenciListesiGovdesi.Mesaj(metin), 60000); } catch (Exception ex) { c = Mesaj.Hata(ex.Message); }
                    try
                    {
                        BeginInvoke((Action)(() =>
                        {
                            govde.Enabled = true;
                            if (c == null || !c.Tamam) { govde.Yaz("Kaydedilemedi: " + (c?["aciklama"] ?? "rapor bilgisayarı cevap vermedi"), Renk.HataKoyu); kaydet.Enabled = true; return; }
                            Sonuc = OgrenciListesiGovdesi.SonucMetni(c);
                            DialogResult = DialogResult.OK; Close();
                        }));
                    }
                    catch { }
                });
            };
        }
    }

    /// <summary>Öğrenci listesi yapıştırma alanı: açıklama, "Panodan yapıştır", kutu ve kaç öğrenci bulunduğu. Pencerede ve arşiv ayarlarında aynıdır.</summary>
    class OgrenciListesiGovdesi : Panel
    {
        readonly Label aciklama, not, durum; readonly Buton yapistir; readonly Giris kutu; readonly int eskiSayi; int bulunan;
        public event Action Degisti;
        public bool Gecerli => bulunan > 0;
        public string Metin => kutu.Text;

        public OgrenciListesiGovdesi(int sayi, string zaman)
        {
            BackColor = Renk.Zemin; eskiSayi = sayi;
            aciklama = Yazi.Etiket("e-Okul ya da MEBBİS'teki öğrenci listesini başlık satırıyla birlikte kopyalayıp buraya yapıştırın. T.C. kimlik no, rapor kayıt no, ad, soyad ve önerilen eğitim türü sütunları kendiliğinden bulunur.", Tema.Pt.Govde, false, Renk.Yazi, false);
            not = Yazi.Etiket((sayi > 0 ? "Şu an " + sayi + " öğrenci var, son güncelleme " + RaporIstemci.KisaZaman(zaman) + ". " : "") + "Yeni liste eskisinin yerine geçer. Yalnız bu beş bilgi, rapor bilgisayarında saklanır.", Tema.Pt.Ikincil, false, Renk.Yazi2, false);
            yapistir = new Buton("Panodan yapıştır", Ik.Kopyala, ButonTuru.Ikincil);
            yapistir.Click += (s, e) => { try { kutu.Text = Clipboard.GetText(); } catch (Exception ex) { Yaz("Pano okunamadı: " + ex.Message, Renk.HataKoyu); } };
            durum = Yazi.Etiket("", Tema.Pt.Govde, false, Renk.Yazi2, false); durum.AutoEllipsis = true; durum.TextAlign = ContentAlignment.MiddleLeft;
            kutu = new Giris(false, true) { Ipucu = "Listeyi buraya yapıştırın" };
            kutu.Kutu.ScrollBars = ScrollBars.Vertical; kutu.Kutu.WordWrap = false; kutu.Kutu.MaxLength = 0; kutu.Kutu.Font = Tema.Yazi(Tema.Pt.Ikincil);
            kutu.TextChanged += (s, e) => Denetle();
            Controls.AddRange(new Control[] { aciklama, not, yapistir, durum, kutu });
            Resize += (s, e) => Yerlestir();
        }

        public void Yerlestir()
        {
            int w = Width, y = 0;
            int Yuk(Label l) => TextRenderer.MeasureText(l.Text, l.Font, new Size(Math.Max(50, w), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + Tema.S(4);
            aciklama.SetBounds(0, y, w, Yuk(aciklama)); y = aciklama.Bottom + Tema.S(4);
            not.SetBounds(0, y, w, Yuk(not)); y = not.Bottom + Tema.S(8);
            yapistir.Location = new Point(0, y); durum.SetBounds(yapistir.Right + Tema.S(12), y, Math.Max(0, w - yapistir.Right - Tema.S(12)), yapistir.Height); y += yapistir.Height + Tema.S(8);
            kutu.SetBounds(0, y, w, Math.Max(Tema.S(80), Height - y));
        }

        public void Yaz(string s, Color renk) { durum.ForeColor = renk; durum.Text = s; }

        void Denetle()
        {
            bulunan = 0;
            if (kutu.Text.Trim() == "") Yaz("", Renk.Yazi2);
            else
            {
                var (l, atlanan, hata) = Rapor.RaporOkuyucu.ListeCoz(kutu.Text);
                if (hata != null) Yaz(hata, Renk.HataKoyu);
                else { bulunan = l.Count; Yaz(l.Count + " öğrenci bulundu" + (atlanan > 0 ? ", TC'si geçersiz " + atlanan + " satır atlanacak" : ""), l.Count > 0 ? Renk.YesilKoyu : Renk.HataKoyu); }
            }
            Degisti?.Invoke();
        }

        /// <summary>Yeni liste eskisinden belirgin kısaysa (yarım kopyalanmış olabilir) sorar.</summary>
        public bool KisaListeOnayi(Form sahip) => !Kisa(eskiSayi, bulunan) ||
            MK.Sor(sahip, "Yeni liste daha kısa", "Şu an " + eskiSayi + " öğrenci var, yapıştırılan listede " + bulunan + " öğrenci bulundu. Liste eksik kopyalanmış olabilir. Yine de yerine geçsin mi?", "Yerine geçir", true) == true;
        internal static bool Kisa(int eski, int yeni) => eski >= 10 && yeni < eski * 0.8;

        public static Mesaj Mesaj(string metin) => new Mesaj("RAPOR_LISTE") { ["kullanici"] = Environment.UserName, Veri = Encoding.UTF8.GetBytes(metin) };
        public static string SonucMetni(Mesaj c)
        {
            string at = c["atlanan"], inc = c["incelenecek"];
            return c["sayi"] + " öğrenci kaydedildi" + (at != "0" && at != "" ? ", " + at + " satır atlandı" : "") + (inc != "0" && inc != "" ? ", " + inc + " rapor incelenecek" : "");
        }
    }

    // ================================================================== Veli bilgisi
    /// <summary>
    /// Veli bilgisini elle yazma / düzeltme. Solda raporun kendisi (bakarak yazılır), sağda veli adı, telefon, adres.
    /// Kayıt bitene kadar pencere açık kalır: kaydedilemezse yazılanlar durur. "Kaydet, sonrakine geç" listede art arda girmek içindir.
    /// </summary>
    class VeliForm : ModernForm
    {
        readonly FormAlan veli, tel, adres; readonly Label durum; readonly Buton kaydet, ileri;
        internal readonly RaporOnizleme Onizleme;
        public bool Sonraki;
        /// <summary>(veli, telefon, adres) kaydeder; hata metni ya da "" döner. Arka planda çağrılır.</summary>
        public Func<string, string, string, string> KaydetIs;
        public string VeliAd => veli.Metin; public string Tel => tel.Metin; public string Adres => string.Join(" ", adres.Metin.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));

        public VeliForm(IRaporKanal kanal, RKayit k, string vAd, string vTel, string vAdres, string sonrakiAd) : base("Veli bilgisi", 880, 540)
        {
            SabitBoyut = true; AltBaslik = k.Ad + ", " + k.TurTam;
            int off = Tema.S(460), g = Icerik.Width - off, y = 0;
            Onizleme = new RaporOnizleme { Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left };
            Onizleme.SetBounds(0, 0, off - Tema.S(24), Icerik.Height);
            Onizleme.Ac += (s, e) => Task.Run(() => { try { RaporIstemci.Ac(kanal, k, "kontrol"); } catch { } });
            Icerik.Controls.Add(Onizleme);
            if (kanal != null) Onizleme.Yukle(() => RaporIstemci.Dosya(kanal, k, "kontrol"));
            if (k.VeliNeden != "")
            {
                var u = Yazi.Etiket(char.ToUpper(k.VeliNeden[0], CultureInfo.GetCultureInfo("tr-TR")) + k.VeliNeden.Substring(1) + ". Rapora bakarak tamamlayın.", Tema.Pt.Govde, false, Renk.TuruncuKoyu, false);
                u.SetBounds(off, y, g, Tema.S(22)); Icerik.Controls.Add(u); y += Tema.S(32);
            }
            veli = new FormAlan(Icerik, "Veli adı soyadı", vAd, "Ör. Ayşe Yılmaz", off, y, g); y = veli.Son;
            tel = new FormAlan(Icerik, "Telefon", vTel, "05xx xxx xx xx", off, y, g); tel.TelefonBicimi(); y = tel.Son;
            adres = new FormAlan(Icerik, "Adres", vAdres, "Mahalle, sokak, no, ilçe", off, y, g, "Yalnız rapor bilgisayarında saklanır.", 3); y = adres.Son;
            tel.Kutu.TextChanged += (s, e) => TelBak(); TelBak();
            durum = Yazi.Etiket("", Tema.Pt.Govde, false, Renk.Yazi2, false); durum.SetBounds(off, y, g, Tema.S(40)); Icerik.Controls.Add(durum);
            kaydet = AltDugmeler("Kaydet");
            kaydet.Click += (s, e) => Kaydet(false);
            if (sonrakiAd != "")
            {
                ileri = new Buton("Kaydet, sonrakine geç", "", ButonTuru.Ikincil) { Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
                ileri.Location = new Point(off, Icerik.Height - ileri.Height);
                ileri.Click += (s, e) => Kaydet(true);
                Icerik.Controls.Add(ileri);
            }
            // Enter: sıradaki alana geçer, adreste kaydeder (sırayla giriliyorsa sonrakine geçer)
            veli.Kutu.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; tel.Kutu.Focus(); } };
            tel.Kutu.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; adres.Kutu.Focus(); } };
            adres.Kutu.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Kaydet(ileri != null); } };
            Shown += (s, e) => (veli.Metin == "" ? veli : tel.Metin == "" ? tel : adres).Kutu.Focus();
        }

        // Kaydetmeyi engellemez: yurt dışı ya da iki numara yazılmış olabilir
        void TelBak() { int n = tel.Metin.Count(char.IsDigit); tel.Yardim = n > 0 && n < 10 ? "Numara eksik görünüyor" : ""; }

        void Kaydet(bool sonraki)
        {
            Sonraki = sonraki;
            if (KaydetIs == null) { DialogResult = DialogResult.OK; Close(); return; }
            if (!kaydet.Enabled) return;
            Mesgul(true); durum.ForeColor = Renk.Yazi2; durum.Text = "Kaydediliyor…";
            string v = VeliAd, t = Tel, a = Adres; var is_ = KaydetIs;
            Task.Run(() =>
            {
                string h; try { h = is_(v, t, a) ?? ""; } catch (Exception ex) { h = ex.Message; }
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        Mesgul(false);
                        if (h != "") { durum.ForeColor = Renk.HataKoyu; durum.Text = "Kaydedilemedi: " + h; return; }
                        DialogResult = DialogResult.OK; Close();
                    }));
                }
                catch { }
            });
        }
        void Mesgul(bool m) { kaydet.Enabled = !m; if (ileri != null) ileri.Enabled = !m; veli.Etkin = tel.Etkin = adres.Etkin = !m; }
    }

    // ================================================================== Kontrol / düzeltme
    /// <summary>Okunamayan raporun bilgilerini tamamlama ya da arşivdekini düzeltme. Solda rapor, sağda alanlar; hatalar alanın altında.</summary>
    class RaporKontrolForm : ModernForm
    {
        readonly IRaporKanal kanal; readonly RKayit k;
        readonly Buton kaydetBtn, ileri, degil;
        readonly Segmentli turSec; readonly Label turHata;
        readonly FormAlan ad, tc, altTur, no, tarih, bitis;
        readonly Anahtar surekli;
        readonly Label durum;
        string tur = "";
        public string Sonuc = "";
        public bool YokSayildi;
        /// <summary>"Kaydet, sonrakine geç" ile kapandı.</summary>
        public bool Sonraki;
        internal readonly RaporOnizleme Onizleme;

        public RaporKontrolForm(IRaporKanal kanal, RKayit k, List<(string ad, string tc)> bilinen, bool sonrakiVar = false) : base(k.Durum == "kontrol" ? "Raporu kontrol et" : "Raporu düzelt", 900, 580)
        {
            SabitBoyut = true;
            this.kanal = kanal; this.k = k;
            bool kontrol = k.Durum == "kontrol";
            // Solda raporun kendisi, sağda bilgiler: bakarak yazılır (Osman 1.9.6)
            int off = Tema.S(460), g = Icerik.Width - off, y = 0, ara = Tema.S(16), yarim = (g - ara) / 2, sagX = yarim + ara, altH = Tema.S(Olcu.Buton + 12);
            Onizleme = new RaporOnizleme { Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left };
            Onizleme.SetBounds(0, 0, off - Tema.S(24), Icerik.Height);
            Onizleme.Ac += (s, e) => DosyayiAc();
            if (kanal != null) Onizleme.Yukle(() => RaporIstemci.Dosya(kanal, k, "kontrol"));
            Icerik.Controls.Add(Onizleme);
            // Alanlar kendi içinde kayar: kısa ekranda düğmeler yerinde kalır
            var sag = new Panel { AutoScroll = true, BackColor = Renk.Zemin, Size = new Size(g + Tema.S(14), Icerik.Height - altH) };
            var dis = InceKaydirma.Sar(sag); dis.SetBounds(off, 0, g + Tema.S(14), Icerik.Height - altH);
            dis.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Icerik.Controls.Add(dis);
            var ac = new Buton("Dosyayı aç", Ik.Goz, ButonTuru.Ikincil) { Height = Tema.S(Olcu.ButonKucuk) }; ac.Location = new Point(g - ac.Width, y);
            ac.Click += (s, e) => DosyayiAc();
            var neden = Yazi.Etiket(kontrol ? (k.Neden != "" ? k.Neden : "Bilgiler okunamadı") + ". Soldaki rapora bakarak tamamlayın." : "Soldaki rapora bakarak düzeltin.", Tema.Pt.Govde, false, kontrol ? Renk.TuruncuKoyu : Renk.Yazi2, false);
            neden.SetBounds(0, y, ac.Left - ara, Tema.S(40)); neden.TextAlign = ContentAlignment.MiddleLeft; ac.Top = y + Tema.S(6);
            sag.Controls.AddRange(new Control[] { neden, ac }); y += Tema.S(48);

            var te = Yazi.Etiket("Tür", Tema.Pt.Ikincil, true, Renk.Yazi2); te.Location = new Point(0, y); y += Tema.S(20);
            turSec = new Segmentli(("ÇÖZGER", ""), ("RAM", "")) { Location = new Point(0, y), Height = Tema.S(Olcu.Buton), AccessibleName = "Rapor türü" }; turSec.Boyutla();
            if (k.Tur != "ÇÖZGER" && k.Tur != "RAM") turSec.Secili = -1; else { turSec.Secili = k.Tur == "RAM" ? 1 : 0; tur = k.Tur; }
            turSec.Degisti += (s, e) => TurDegisti();
            turHata = Yazi.Etiket("", Tema.Pt.Ikincil, false, Renk.HataKoyu, false); turHata.SetBounds(turSec.Right + Tema.S(12), y, g - turSec.Right - Tema.S(12), turSec.Height); turHata.TextAlign = ContentAlignment.MiddleLeft;
            sag.Controls.AddRange(new Control[] { te, turSec, turHata }); y += Tema.S(Olcu.Buton + 12);

            ad = new FormAlan(sag, "Ad soyad", k.Ad, "Ör. Zehra Özsoy", 0, y, yarim);
            tc = new FormAlan(sag, "TC kimlik no", k.Tc != null && k.Tc.StartsWith("AD:") ? "" : k.Tc, "11 hane", sagX, y, yarim, "Bilinmiyorsa boş bırakın"); y = tc.Son;
            // Bilinen öğrenciler: yazarken tamamlanır, TC kendiliğinden dolar
            var oneri = new AutoCompleteStringCollection(); oneri.AddRange(bilinen.Select(x => x.ad).Distinct().ToArray());
            ad.Kutu.Kutu.AutoCompleteCustomSource = oneri; ad.Kutu.Kutu.AutoCompleteMode = AutoCompleteMode.SuggestAppend; ad.Kutu.Kutu.AutoCompleteSource = AutoCompleteSource.CustomSource;
            ad.Kutu.TextChanged += (s, e) => { var b = bilinen.FirstOrDefault(x => x.ad == ad.Metin && x.tc != ""); if (b.tc != null && !b.tc.StartsWith("AD:") && tc.Metin == "") tc.Kutu.Text = b.tc; };
            tarih = new FormAlan(sag, "Rapor tarihi", RaporIstemci.Tarih(k.Tarih), "gg.aa.yyyy", 0, y, yarim);
            bitis = new FormAlan(sag, "Bitiş tarihi", RaporIstemci.Tarih(k.Bitis), "gg.aa.yyyy", sagX, y, yarim); y = bitis.Son;
            surekli = new Anahtar("Süresiz rapor") { Location = new Point(0, y), Width = g, Acik = k.Surekli };
            surekli.Degisti += (s, e) => BitisBak();
            sag.Controls.Add(surekli); y += Tema.S(44);
            altTur = new FormAlan(sag, "RAM rapor türü", k.Alt, "Ör. Destek Eğitim", 0, y, yarim);
            no = new FormAlan(sag, "Rapor kayıt no", k.No, "Ör. 9117904", sagX, y, yarim); y = no.Son;
            tarih.Kutu.TextChanged += (s, e) => BitisBak(); bitis.Kutu.TextChanged += (s, e) => BitisBak();
            durum = Yazi.Etiket("", Tema.Pt.Govde, false, Renk.Yazi2, false); durum.SetBounds(0, y, g, Tema.S(40)); sag.Controls.Add(durum);

            kaydetBtn = AltDugmeler(kontrol ? "Arşivle" : "Kaydet");
            kaydetBtn.Click += (s, e) => Gonder(false, false);
            if (kontrol)
            {
                degil = new Buton("Rapor değil", "", ButonTuru.Sade) { Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
                degil.Location = new Point(off - Tema.S(12), Icerik.Height - degil.Height);
                degil.Click += (s, e) => Gonder(true, false);
                Icerik.Controls.Add(degil);
                if (sonrakiVar)
                {
                    ileri = new Buton("Arşivle ve sonraki", "", ButonTuru.Ikincil) { Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
                    ileri.Location = new Point(degil.Right + Tema.S(4), degil.Top);
                    ileri.Click += (s, e) => Gonder(false, true);
                    Icerik.Controls.Add(ileri);
                }
            }
            TurDegisti();
            Shown += (s, e) => { if (tur == "") turSec.Focus(); else (ad.Metin == "" ? ad : tc.Metin == "" ? tc : tarih.Metin == "" ? tarih : ad).Kutu.Focus(); };
        }

        void DosyayiAc() => Task.Run(() =>
        {
            try { RaporIstemci.Ac(kanal, k, "kontrol"); }
            catch (Exception ex) { try { BeginInvoke((Action)(() => { durum.ForeColor = Renk.HataKoyu; durum.Text = "Dosya açılamadı: " + ex.Message; })); } catch { } }
        });

        void TurDegisti()
        {
            tur = turSec.Secili == 1 ? "RAM" : turSec.Secili == 0 ? "ÇÖZGER" : "";
            if (tur != "") turHata.Text = "";
            altTur.Gorunur = no.Gorunur = tur == "RAM";
            BitisBak();
        }

        /// <summary>Bitiş boş bırakılırsa ne kaydedileceği önceden yazılır (ÇÖZGER bir yıllık sayılır).</summary>
        void BitisBak()
        {
            bitis.Etkin = !surekli.Acik;
            var t = RaporIstemci.IsoTarih(tarih.Kutu.Text);
            bitis.Yardim = surekli.Acik ? "Süresiz raporda bitiş olmaz" : bitis.Metin != "" ? "" : tur == "ÇÖZGER" ? "Boşsa bir yıllık sayılır" + (!string.IsNullOrEmpty(t) ? ": " + BirYil(t).ToString("dd.MM.yyyy") : "") : "Yazmıyorsa boş bırakın";
        }
        static DateTime BirYil(string iso) => DateTime.ParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddYears(1).AddDays(-1);

        bool Denetle(out string t1, out string t2)
        {
            t1 = RaporIstemci.IsoTarih(tarih.Kutu.Text); t2 = RaporIstemci.IsoTarih(bitis.Kutu.Text);
            const string bicim = "gg.aa.yyyy olarak yazın, ör. 02.06.2026";
            if (tur == "") { turHata.Text = "Türü seçin"; turSec.Focus(); return false; }
            if (ad.Metin.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Length < 2) return ad.Hata("Ad ve soyadı birlikte yazın");
            if (tc.Metin != "" && !Rapor.RaporOkuyucu.TcDogru(tc.Metin)) return tc.Hata("TC kimlik no geçersiz, boş da bırakabilirsiniz");
            if (t1 == null) return tarih.Hata(bicim);
            if (t2 == null && !surekli.Acik) return bitis.Hata(bicim);
            return true;
        }

        void Gonder(bool yoksay, bool sonraki)
        {
            var m = new Mesaj("RAPOR_KARAR") { ["id"] = k.Id, ["kullanici"] = Environment.UserName, ["ad"] = k.Ad };
            if (yoksay) m["islem"] = "yoksay";
            else
            {
                if (!Denetle(out var t1, out var t2)) return;
                // ÇÖZGER'de bitiş yazılmadıysa: bir yıllık sayılır
                if (t2 == "" && !surekli.Acik && tur == "ÇÖZGER" && t1 != "") t2 = BirYil(t1).ToString("yyyy-MM-dd");
                m["islem"] = "kaydet"; m["tur"] = tur; m["ad"] = ad.Metin; m["tc"] = tc.Metin; m["alt"] = tur == "RAM" ? altTur.Metin : ""; m["no"] = tur == "RAM" ? no.Metin : k.No ?? "";
                m["tarih"] = t1; m["bitis"] = surekli.Acik ? "" : t2; m["surekli"] = surekli.Acik ? "1" : "0";
            }
            Sonraki = sonraki; Mesgul(true); durum.ForeColor = Renk.Yazi2; durum.Text = "Kaydediliyor…";
            string sonAd = ad.Metin, sonTur = tur;
            Task.Run(() =>
            {
                string hata = "";
                try { var c = kanal.Gonder(m, 30000); if (!c.Tamam) hata = c["aciklama"]; }
                catch (Exception ex) { hata = ex.Message; }
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        Mesgul(false);
                        if (hata != "") { durum.ForeColor = Renk.HataKoyu; durum.Text = "Kaydedilemedi: " + hata; return; }
                        YokSayildi = yoksay;
                        Sonuc = yoksay ? "Raporlar: bir dosya \"rapor değil\" olarak işaretlendi" : "Raporlar: " + sonAd + ", " + sonTur + (k.Durum == "kontrol" ? " onaylanıp arşivlendi" : " düzeltildi");
                        DialogResult = DialogResult.OK; Close();
                    }));
                }
                catch { }
            });
        }
        void Mesgul(bool x) { kaydetBtn.Enabled = !x; if (ileri != null) ileri.Enabled = !x; if (degil != null) degil.Enabled = !x; }
    }

    /// <summary>Yok / Görüntüle / Yönet seçimi.</summary>
    class UcluSecim : Segmentli
    {
        public int Secim { get => Secili; set => Secili = value; }
        public UcluSecim(params string[] secenek) : base(secenek.Select(s => (s, "")).ToArray()) { }
    }
}
