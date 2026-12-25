// Merkez > Polis Vakfı ve Evde Destek. Polis Vakfı: öğrenciler, öğrenci x ay evrak durumu, eksik bordrolar, ayrılanlar. Evde Destek: öğrenciler, denetim evrakları, ayrılanlar.
// Klasörler yalnız okunur (yazan yerler: "Evrak ekle", öğrenci bilgisi, pasife alma, belge kaldırma). RAM'ler Raporlar arşivinden eşleşir, kopyalanmaz.
// Mantık: PolisVakfi/ (testli). Liste ve ayrıntı: PvListesi.cs, tablo ve bordro: PvIzgara.cs, pencereler: PvPencereleri.cs.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.PolisVakfi;
using MK = Sem.Arayuz.MesajKutusu;
using Timer = System.Windows.Forms.Timer;

namespace Sem.Yonetici
{
    class PolisVakfiForm : ModernForm
    {
        const int Ogrenciler = 0, Durumlar = 1, Bordrolar = 2, Ayrilanlar = 3, Denetim = 4;
        const int PencereAy = 7;

        readonly Action<string, int> kaydet; readonly Func<List<Pc>> pcListesi; readonly Func<string> raporPc;
        bool Panelde => pcListesi != null;

        // veriler
        List<PvKisi> kisiler = new List<PvKisi>(); List<PvRapor> raporlar = new List<PvRapor>();
        List<PvSatir> satirlar = new List<PvSatir>();
        PvSonuc tumu = new PvSonuc();    // evde destek dahil bütün klasörler
        PvSonuc sonuc = new PvSonuc();   // Vakıf evrakı izlenen öğrenciler
        Dictionary<string, PvEk.AyToplami> toplamlar = new Dictionary<string, PvEk.AyToplami>();
        string arsivDurumu = "", depoHatasi = ""; bool arsivSorunu, arsivOkunuyor, tarandi, taraniyor, yenidenTara, klasorYok, mesgul;

        // görünüm durumu
        bool evde; int sekme; string evrakOgrenci = "";
        string baslangicAy = AyKaydir(DateTime.Today.ToString("yyyy-MM", CultureInfo.InvariantCulture), 1 - PencereAy);
        int siraSutun = -1; bool siraTers, listeleniyor;

        // denetimler
        readonly Giris ara; readonly Buton ogrenciEkle, evrakEkle, dahaBtn, onceki, sonraki, listeKopya, resimKopya, klasorBtn;
        readonly Hap[] haplar; readonly Segmentli bolumSec;
        readonly UyariSeridi serit; readonly TabloBaslik tbas; readonly PvTablosu tablo; readonly PvDenetci denetci;
        readonly PvIzgara izgara; readonly PvIzgaraSeridi ayBaslik, toplamSerit; readonly PvBordroListesi bordro;
        readonly DuzEtiket donem, ozet; readonly RaporAlt alt; readonly InceCubuk cubuk; readonly PvEvrakGorunumu evrak; readonly PvDenetimGorunumu denetim;
        readonly ToolTip ipucu = new ToolTip { InitialDelay = 250, ReshowDelay = 100, AutoPopDelay = 20000 };
        readonly Timer durumZamani = new Timer { Interval = 15000 }, araZaman = new Timer { Interval = 180 }, bilgiZaman = new Timer { Interval = 5000 };

        /// <summary>Panelde arama kutusu ve ekleme düğmeleri sayfanın üst şeridinde durur.</summary>
        public Control[] UstDenetimler => evde ? new Control[] { ogrenciEkle, ara } : new Control[] { evrakEkle, ogrenciEkle, ara };
        public string BolumAdi => evde ? "Evde Destek" : "Polis Vakfı";
        public string BaslikBilgi { get; private set; } = "";
        public event Action BaslikDegisti;

        static string KlasorDosyasi => Path.Combine(Depo.Klasor, "polisvakfi_klasor.txt");
        public static string KokKlasor()
        {
            try { if (File.Exists(KlasorDosyasi)) { var k = File.ReadAllText(KlasorDosyasi).Trim(); if (k != "") return k; } } catch { }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "POLİS VAKFI");
        }

        public PolisVakfiForm(Action<string, int> kaydet, Func<List<Pc>> pcListesi = null, Func<string> raporPc = null, bool evde = false) : base("Polis Vakfı", 1040, 620)
        {
            SabitBoyut = true; this.kaydet = kaydet; this.pcListesi = pcListesi; this.raporPc = raporPc; this.evde = evde;
            ara = new Giris { Ara = true, Kisayol = "Ctrl F", Ipucu = "Ad, veli, TC, sicil, telefon", Size = Tema.S(236, 30) };
            ara.TextChanged += (s, e) => { araZaman.Stop(); araZaman.Start(); };
            araZaman.Tick += (s, e) => AramayiUygula();
            ara.Kutu.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true; AramayiUygula(); var l = AcikListe;
                    if (l.Items.Count > 0) { l.Focus(); if (l.SelectedIndex < 0) l.SelectedIndex = 0; }
                }
                if (e.KeyCode == Keys.Escape && ara.Text != "") { e.SuppressKeyPress = e.Handled = true; ara.Text = ""; AramayiUygula(); }
            };
            ogrenciEkle = new Buton("Öğrenci ekle", Ik.Ekle, ButonTuru.Ikincil) { Height = Tema.S(30) };
            evrakEkle = new Buton("Evrak ekle", Ik.Belge, ButonTuru.Birincil) { Height = Tema.S(30) };
            ogrenciEkle.Click += (s, e) => Duzenle(null);
            evrakEkle.Click += (s, e) => EvrakEkle();
            ipucu.SetToolTip(evrakEkle, "BEP, bordro ve faturaları tanır, öğrenci ve ay klasörüne yerleştirir");

            haplar = new[] { "Öğrenciler", "Evrak durumu", "Eksik bordrolar", "Ayrılanlar", "Denetim evrakları" }.Select((ad, i) => new Hap(ad) { Tag = i, Height = Tema.S(30) }).ToArray();
            foreach (var h in haplar) h.Click += (s, e) => SekmeSec((int)((Hap)s).Tag);
            haplar[0].Secili = true;
            dahaBtn = new Buton("", Ik.Secenekler, ButonTuru.Sade) { Size = Tema.S(32, 30), AccessibleName = "Diğer işlemler" };
            ipucu.SetToolTip(dahaBtn, "Yenile, klasör, yedek bilgisayarı");
            dahaBtn.Click += (s, e) => MenuAc(IslemMenusu(), dahaBtn);
            bolumSec = new Segmentli(("Polis Vakfı", ""), ("Evde Destek", "")) { AccessibleName = "Bölüm", Secili = evde ? 1 : 0 };
            bolumSec.Degisti += (s, e) => Bolum(bolumSec.Secili == 1);

            serit = new UyariSeridi { Visible = false };
            tbas = new TabloBaslik { KendiSirasi = PvSutun.Ad, Sutunlar = w => PvSutun.Bul(this.evde, sekme == Ayrilanlar, w) };
            tbas.Tikla += kod => { siraTers = siraSutun == kod && !siraTers; siraSutun = kod; Listele(); };
            tablo = new PvTablosu { Bos = BosYazi };
            tablo.SelectedIndexChanged += (s, e) => { if (!listeleniyor) denetci.Goster(tablo.Secili); };
            tablo.DoubleClick += (s, e) => { if (tablo.Secili != null && !tablo.SonTikKopya) VarsayilanIs(tablo.Secili); };
            tablo.MouseUp += (s, e) => { if (e.Button == MouseButtons.Right && tablo.Secili != null) SatirMenusu(tablo.Secili).ImlecteGoster(FindForm()); };
            tablo.KeyDown += (s, e) =>
            {
                if (tablo.Secili == null) return;
                if (e.KeyCode == Keys.Enter) { e.Handled = true; VarsayilanIs(tablo.Secili); }
                if (e.KeyCode == Keys.Apps || e.KeyCode == Keys.F10 && e.Shift)
                {
                    e.Handled = true; var r = tablo.GetItemRectangle(tablo.SelectedIndex);
                    var m = SatirMenusu(tablo.Secili); m.IlkiSec(); m.NoktadaGoster(FindForm(), tablo.PointToScreen(new Point(Tema.S(24), r.Bottom)));
                }
            };
            tablo.Kopya += Kopyala;
            denetci = new PvDenetci();
            denetci.Kopya += Kopyala; denetci.Evraklar += s => EvraklariAc(s.Kisi.Ad); denetci.Duzenle += Duzenle; denetci.KlasorAc += OgrenciKlasoru; denetci.Pasif += PasifSor;
            denetci.AyAc += (s, kod) => EvrakGoster(s.Klasor.Ad, kod); denetci.RaporAc += RaporAc;

            onceki = new Buton("", Ik.Sol, ButonTuru.Ikincil) { Size = Tema.S(30, 28), AccessibleName = "Önceki aylar" };
            sonraki = new Buton("", Ik.Sag, ButonTuru.Ikincil) { Size = Tema.S(30, 28), AccessibleName = "Sonraki aylar" };
            onceki.Click += (s, e) => { baslangicAy = AyKaydir(baslangicAy, -6); IzgaraYaz(); Diz(); };
            sonraki.Click += (s, e) => { baslangicAy = AyKaydir(baslangicAy, 6); IzgaraYaz(); Diz(); };
            donem = Etiket(true); ozet = Etiket(false); ozet.TextAlign = ContentAlignment.MiddleRight;
            izgara = new PvIzgara { Bos = BosYazi }; izgara.Ac += (o, kod) => EvrakGoster(o.Ad, kod);
            ayBaslik = new PvIzgaraSeridi(false); toplamSerit = new PvIzgaraSeridi(true);
            bordro = new PvBordroListesi { VeliBul = VeliKaydi, Bos = BosYazi }; bordro.Hatirlat += BordroHatirlat;
            listeKopya = new Buton("Listeyi kopyala", Ik.Kopyala, ButonTuru.Ikincil) { Height = Tema.S(Olcu.ButonKucuk) };
            resimKopya = new Buton("Görüntüyü kopyala", Ik.Resim, ButonTuru.Ikincil) { Height = Tema.S(Olcu.ButonKucuk) };
            listeKopya.Click += (s, e) => MetniKopyala(); resimKopya.Click += (s, e) => GoruntuKopyala();
            ipucu.SetToolTip(resimKopya, "Tabloyu resim olarak kopyalar. WhatsApp'ta ya da e-postada Ctrl+V ile yapıştırın.");
            klasorBtn = new Buton("Klasörü seç", Ik.Klasor, ButonTuru.Birincil) { Visible = false }; klasorBtn.Click += (s, e) => KlasorSec();
            alt = new RaporAlt(); cubuk = new InceCubuk { Visible = false, Oran = -1 };
            bilgiZaman.Tick += (s, e) => { bilgiZaman.Stop(); alt.Mesaj(""); };

            evrak = new PvEvrakGorunumu(() => KokKlasor()) { Visible = false };
            evrak.Geri = EvraktanDon; evrak.Degisti = () => Tara(); evrak.Kaydet = (m, t) => { kaydet(m, t); if (t == 2) Bilgi(m, true); };
            evrak.RaporAl = id =>
            {
                var pc = RaporPcBul(); if (pc == null) throw new Exception("Rapor bilgisayarına ulaşılamadı");
                return RaporIstemci.Dosya(new PanelKanali(pc), id, "ac");
            };

            denetim = new PvDenetimGorunumu(() => KokKlasor()) { Visible = false, Kaydet = kaydet, Bilgi = (m, h) => Bilgi(m, h), Mesgul = v => { mesgul = v; Diz(); } };
            denetim.Okundu += Sayilar;

            Icerik.Controls.Add(evrak); Icerik.Controls.Add(denetim);
            if (!Panelde) Icerik.Controls.AddRange(new Control[] { bolumSec, ara, ogrenciEkle, evrakEkle });
            Icerik.Controls.AddRange(haplar);
            Icerik.Controls.AddRange(new Control[] { dahaBtn, serit, onceki, donem, sonraki, listeKopya, resimKopya, ozet, tbas, InceKaydirma.Sar(tablo), ayBaslik, InceKaydirma.Sar(izgara), toplamSerit, InceKaydirma.Sar(bordro), klasorBtn, denetci.Kutu, cubuk, alt });
            Icerik.Resize += (s, e) => Diz();
            durumZamani.Tick += (s, e) => DurumYaz(); durumZamani.Start();
            Shown += (s, e) => { Diz(); Tara(); ArsivOku(); };
            SatirlariKur();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { ipucu.Dispose(); durumZamani.Dispose(); araZaman.Dispose(); bilgiZaman.Dispose(); if (Panelde) { ara.Dispose(); ogrenciEkle.Dispose(); evrakEkle.Dispose(); } }
            base.Dispose(disposing);
        }

        static DuzEtiket Etiket(bool kalin) => new DuzEtiket { Font = kalin ? Tema.YaziKalin(Tema.Pt.Govde) : Tema.Yazi(Tema.Pt.Ikincil), ForeColor = kalin ? Renk.Yazi : Renk.Yazi2, BackColor = Renk.Zemin, UseMnemonic = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
        static void MenuAc(AcilirMenu m, Control c) { m.IlkiSec(); m.NoktadaGoster(c.FindForm(), c.PointToScreen(new Point(0, c.Height + Tema.S(4)))); }
        static void Gorunsun(Control c, bool g) { if (Tema.KendiGorunur(c) != g) c.Visible = g; }
        void Ui(Action a) { try { if (!IsDisposed && IsHandleCreated) BeginInvoke(a); } catch { } }
        /// <summary>İşlem sonucu durum satırında kısa süre görünür.</summary>
        void Bilgi(string s, bool hata = false) { alt.Mesaj(s, hata); bilgiZaman.Stop(); bilgiZaman.Interval = hata ? 9000 : 5000; bilgiZaman.Start(); }

        static string AyKaydir(string kod, int ay)
        {
            int y = int.Parse(kod.Substring(0, 4)), m = int.Parse(kod.Substring(5, 2)) - 1 + ay;
            y += (int)Math.Floor(m / 12.0); m = ((m % 12) + 12) % 12;
            return y.ToString("0000") + "-" + (m + 1).ToString("00");
        }

        // ------------------------------------------------------------------ yerleşim
        ListBox AcikListe => sekme == Denetim ? denetim.Liste : sekme == Durumlar ? izgara : sekme == Bordrolar ? (ListBox)bordro : tablo;
        bool EvrakAcik => evrakOgrenci != "";

        void Diz()
        {
            int w = Icerik.ClientSize.Width, h = Icerik.ClientSize.Height; if (w <= 0 || h <= 0 || alt == null) return;
            int pay = Panelde ? Tema.S(16) : 0, altH = Tema.S(36), y0 = 0;
            Gorunsun(evrak, EvrakAcik);
            alt.SetBounds(0, h - altH, w, altH);
            if (EvrakAcik)
            {
                foreach (Control c in Icerik.Controls) if (c != evrak && c != alt) Gorunsun(c, false);
                evrak.SetBounds(0, 0, w, h - altH); evrak.Pay = pay; return;
            }
            if (!Panelde)
            {   // tek başına açılan pencere: bölüm seçimi, arama ve ekleme düğmeleri içeride
                Gorunsun(bolumSec, true); Gorunsun(ara, true); Gorunsun(ogrenciEkle, true); Gorunsun(evrakEkle, !evde);
                bolumSec.Location = new Point(0, 0); int x = w;
                if (!evde) { evrakEkle.Location = new Point(x -= evrakEkle.Width, 0); x -= Tema.S(8); }
                ogrenciEkle.Location = new Point(x -= ogrenciEkle.Width, 0); x -= Tema.S(8);
                int aw = Math.Min(Tema.S(236), Math.Max(Tema.S(120), x - bolumSec.Right - Tema.S(16))); ara.SetBounds(x - aw, 0, aw, Tema.S(30));
                y0 = Tema.S(38);
            }
            bool liste = sekme == Ogrenciler || sekme == Ayrilanlar, bos = klasorYok && tarandi;
            bool dg = liste && !bos && w >= Tema.S(760); int dw = dg ? Tema.S(Olcu.Denetci) : 0, lw = w - dw;
            Gorunsun(denetci.Kutu, dg); if (dg) denetci.Kutu.SetBounds(w - dw, y0, dw, h - y0 - altH);

            int y = y0 + Tema.S(10), hx = pay;
            foreach (var p in haplar.OrderBy(p => (int)p.Tag == Denetim ? 0.5 : (int)p.Tag)) { int i = (int)p.Tag; bool g = !bos && (evde ? i == Ogrenciler || i == Ayrilanlar || i == Denetim : i != Denetim); Gorunsun(p, g); if (g) { p.Location = new Point(hx, y); hx += p.Width + Tema.S(2); } }
            Gorunsun(dahaBtn, true); dahaBtn.Location = new Point(lw - pay - dahaBtn.Width, y);
            y += Tema.S(36);
            if (Tema.KendiGorunur(serit)) { serit.SetBounds(pay - Tema.S(16), y - Tema.S(8), lw - (pay - Tema.S(16)) * 2, Tema.S(48)); y += Tema.S(42); }

            bool durumlar = sekme == Durumlar && !bos, bordrolar = sekme == Bordrolar && !bos;
            foreach (var c in new Control[] { onceki, sonraki, donem, ayBaslik, toplamSerit, izgara.Parent }) Gorunsun(c, durumlar);
            foreach (var c in new Control[] { listeKopya, resimKopya, bordro.Parent }) Gorunsun(c, bordrolar);
            Gorunsun(ozet, durumlar || bordrolar); Gorunsun(tbas, liste && !bos); Gorunsun(tablo.Parent, liste || bos); Gorunsun(klasorBtn, bos); Gorunsun(alt, true);
            int bh = Tema.S(Olcu.ButonKucuk), son = h - altH;
            bool dn = sekme == Denetim && !bos; Gorunsun(denetim, dn); if (dn) denetim.SetBounds(pay, y + Tema.S(2), w - pay - Tema.S(4), Math.Max(Tema.S(80), son - y - Tema.S(2)));
            if (durumlar || bordrolar)
            {
                int sol = pay;
                if (durumlar)
                {
                    onceki.SetBounds(sol, y, onceki.Width, bh); sonraki.SetBounds(onceki.Right + Tema.S(4), y, sonraki.Width, bh);
                    int dg2 = TextRenderer.MeasureText(donem.Text, donem.Font).Width + Tema.S(6); donem.SetBounds(sonraki.Right + Tema.S(10), y, dg2, bh); sol = donem.Right;
                }
                else { listeKopya.Location = new Point(sol, y); resimKopya.Location = new Point(listeKopya.Right + Tema.S(8), y); sol = resimKopya.Right; }
                ozet.SetBounds(sol + Tema.S(12), y, Math.Max(0, w - pay - sol - Tema.S(12)), bh); y += bh + Tema.S(6);
            }
            if (durumlar)
            {
                ayBaslik.SetBounds(pay, y, w - pay * 2, Tema.S(30)); y += Tema.S(30);
                int th = Tema.S(54); toplamSerit.SetBounds(pay, son - th, w - pay * 2, th);
                int yer = Math.Max(izgara.ItemHeight, son - th - y); izgara.Parent.SetBounds(pay, y, w - pay * 2 + Tema.S(12), izgara.Items.Count == 0 ? yer : Math.Max(izgara.ItemHeight, yer / izgara.ItemHeight * izgara.ItemHeight));
            }
            else if (dn) { }
            else if (bordrolar) { int yer = Math.Max(bordro.ItemHeight, son - y); bordro.Parent.SetBounds(pay, y, w - pay - Tema.S(4), bordro.Items.Count == 0 ? yer : Math.Max(bordro.ItemHeight, yer / bordro.ItemHeight * bordro.ItemHeight)); }
            else
            {
                if (!bos) { tbas.SetBounds(pay, y, lw - pay - Tema.S(16), Tema.S(30)); y += Tema.S(30); }
                int yer = Math.Max(tablo.ItemHeight, son - y); tablo.Parent.SetBounds(pay, y, lw - pay - Tema.S(4), tablo.Items.Count == 0 ? yer : Math.Max(tablo.ItemHeight, yer / tablo.ItemHeight * tablo.ItemHeight));
                klasorBtn.Location = new Point(pay + (tablo.Parent.Width - Tema.S(12) - klasorBtn.Width) / 2, tablo.Parent.Top + Math.Max(Tema.S(24), (int)(tablo.Parent.Height * 0.36f) - Tema.S(56)) + Tema.S(44 + 12 + 22 + 52));
                klasorBtn.BringToFront();
            }
            cubuk.SetBounds(0, son - Tema.S(3), w, Tema.S(3)); Gorunsun(cubuk, taraniyor || mesgul); cubuk.BringToFront();
        }

        (string, string, string) BosYazi()
        {
            bool aramada = ara.Text.Trim() != "";
            if (!tarandi) return (Ik.Klasor, "Klasörler okunuyor…", "");
            if (klasorYok) return (Ik.Klasor, "Polis Vakfı klasörü bulunamadı", KokKlasor());
            if (depoHatasi != "" && (sekme == Ogrenciler || sekme == Ayrilanlar)) return (Ik.Uyari, "Öğrenci bilgileri okunamadı", "Bilgi dosyası bozuk ya da başka bir programda açık. Dosyaya dokunulmadı.");
            if (aramada) return (Ik.Ara, "Sonuç yok", "\"" + ara.Text.Trim() + "\" ile eşleşen öğrenci bulunamadı.");
            if (sekme == Ayrilanlar) return (Ik.Kisiler, "Ayrılan öğrenci yok", evde ? "Pasife aldığınız öğrenciler burada görünür." : "Pasife alınanlar ve son 6 ayda evrakı gelmeyenler burada görünür.");
            if (sekme == Bordrolar) return (Ik.TikDaire, "Bekleyen bordro yok", "BEP'i ya da faturası olan her ayın bordrosu gelmiş.");
            if (sekme == Durumlar) return (Ik.Belge, "İzlenecek evrak yok", "Öğrencilerin evrakı geldikçe aylar burada dolar.");
            return (Ik.Kisiler, "Henüz öğrenci yok", "\"Öğrenci ekle\" ile başlayın.");
        }

        // ------------------------------------------------------------------ bölüm, sekme, liste
        /// <summary>Polis Vakfı ya da Evde Destek. Veriler ortaktır, yeniden okunmaz.</summary>
        public void Bolum(bool evdeDestek)
        {
            if (evde == evdeDestek && !EvrakAcik) return;
            evde = evdeDestek; evrakOgrenci = ""; siraSutun = -1; siraTers = false; araZaman.Stop(); ara.Text = "";
            if (bolumSec.Secili != (evde ? 1 : 0)) bolumSec.Secili = evde ? 1 : 0;
            SekmeSec(Ogrenciler); if (evde && tarandi) denetim.Oku();
        }

        void SekmeSec(int s)
        {
            sekme = s; foreach (var h in haplar) h.Secili = (int)h.Tag == s;
            ara.Ipucu = s == Denetim ? "Evrak ya da başlık" : "Ad, veli, TC, sicil, telefon"; if (s == Denetim) denetim.Oku();
            tbas.Invalidate(); Yenile();
        }
        void AramayiUygula() { araZaman.Stop(); if (EvrakAcik) return; Yenile(); }

        /// <summary>Açık görünümü eldeki verilerle yeniden yazar.</summary>
        void Yenile()
        {
            tablo.Evde = evde; tablo.Ayrilan = sekme == Ayrilanlar; tbas.Invalidate();
            Sayilar(); Listele(); denetim.Ara(sekme == Denetim ? ara.Text : ""); if (!evde) { IzgaraYaz(); BordroYaz(); }
            if (EvrakAcik) EvrakYenile();
            DurumYaz(); Diz();
        }

        /// <summary>Öğrenci satırları: bilgisi olanlar ve yalnız klasörü olanlar.</summary>
        void SatirlariKur()
        {
            PvEk.RamEsle(sonuc, kisiler, raporlar);
            satirlar = kisiler.Select(k => PvSatir.Kur(k, false, tumu, tarandi, raporlar)).ToList();
            if (depoHatasi == "") satirlar.AddRange(tumu.Ogrenciler.Where(o => !kisiler.Any(k => PvYazi.AyniAd(k.Ad, o.Ad))).Select(o => PvSatir.Kur(new PvKisi { Ad = o.Ad }, true, tumu, tarandi, raporlar)));
            Yenile(); BekleyeniAc(); if (tarandi) acilacak = "";
        }

        void Sayilar()
        {
            var b = satirlar.Where(s => s.Evde == evde).ToList(); var aktif = b.Where(s => !s.Ayrilan).ToList();
            void Yaz(int i, int n) { var t = n == 0 && (i == Bordrolar || i == Denetim) ? "" : n.ToString(); if (haplar[i].Sayi != t) { haplar[i].Sayi = t; haplar[i].Boyutla(); haplar[i].Invalidate(); } }
            Yaz(Ogrenciler, aktif.Count); Yaz(Ayrilanlar, b.Count - aktif.Count); Yaz(Denetim, denetim.Sayi); if (!evde) Yaz(Bordrolar, PvMantik.EksikBordrolar(sonuc, BordroAylari()).Count);
            int eksik = aktif.Count(s => s.EksikAylar.Count > 0), ram = aktif.Count(s => s.RamDikkat);
            var m = !tarandi ? "Okunuyor…" : klasorYok || depoHatasi != "" ? "" : string.Join(", ", new[] { !evde && eksik > 0 ? eksik + " öğrencide eksik evrak" : "", ram > 0 ? ram + " RAM uyarısı" : "" }.Where(x => x != "")); // öğrenci sayısı sekmede yazıyor
            if (m != BaslikBilgi) { BaslikBilgi = m; BaslikDegisti?.Invoke(); }
        }

        void Listele(string secilecek = null)
        {
            if (sekme != Ogrenciler && sekme != Ayrilanlar) return;
            var once = secilecek ?? tablo.Secili?.Kisi.Ad; int ust = tablo.TopIndex; bool ayr = sekme == Ayrilanlar;
            var l = klasorYok && tarandi || depoHatasi != "" ? new List<PvSatir>() : satirlar.Where(s => s.Evde == evde && s.Ayrilan == ayr && s.Uyar(ara.Text)).ToList();
            var tr = StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), true);
            IOrderedEnumerable<PvSatir> Sirala<T>(Func<PvSatir, T> al, IComparer<T> kiyas) => siraTers ? l.OrderByDescending(al, kiyas) : l.OrderBy(al, kiyas);
            // Boş hücreler her iki yönde de sonda kalır
            IOrderedEnumerable<PvSatir> Metin(Func<PvSatir, string> al) { var x = l.OrderBy(s => al(s) == ""); return siraTers ? x.ThenByDescending(al, tr) : x.ThenBy(al, tr); }
            IOrderedEnumerable<PvSatir> sirali;
            switch (siraSutun)
            {
                case PvSutun.Veli: sirali = Metin(s => s.Kisi.Veli); break;
                case PvSutun.Sicil: sirali = Metin(s => s.Kisi.Sicil); break;
                case PvSutun.Telefon: sirali = Metin(s => s.Kisi.Telefon); break;
                case PvSutun.Adres: sirali = Metin(s => s.Kisi.Adres); break;
                case PvSutun.Evrak: sirali = ayr ? Metin(s => s.Evrak) : Sirala(s => -s.EvrakSirasi, Comparer<int>.Default); break;
                case PvSutun.Ram: sirali = Sirala(s => s.RamSirasi, Comparer<long>.Default); break;
                default: sirali = Metin(s => s.Kisi.Ad); break;
            }
            l = sirali.ThenBy(s => s.Kisi.Ad, tr).ToList();
            tbas.SiraSutun = siraSutun; tbas.SiraTers = siraTers; tbas.Invalidate();
            listeleniyor = true; tablo.BeginUpdate(); tablo.Items.Clear(); tablo.Items.AddRange(l.ToArray());
            int i = once == null ? -1 : l.FindIndex(s => PvYazi.AyniAd(s.Kisi.Ad, once));
            if (l.Count > 0) tablo.SelectedIndex = Math.Max(0, i);
            if (i >= 0 && secilecek == null && ust < l.Count) tablo.TopIndex = ust;
            tablo.EndUpdate(); listeleniyor = false; denetci.ListeBos = l.Count == 0;
            denetci.Goster(tablo.Secili);
        }

        List<string> Aylar() => PvMantik.AyAraligi(baslangicAy, AyKaydir(baslangicAy, PencereAy - 1));

        void IzgaraYaz()
        {
            var aylar = Aylar(); izgara.Aylar = ayBaslik.Aylar = toplamSerit.Aylar = aylar; toplamSerit.Toplamlar = toplamlar;
            donem.Text = PvMantik.AyAdi(aylar[0]) + " – " + PvMantik.AyAdi(aylar[aylar.Count - 1]);
            var l = sonuc.Ogrenciler.Where(o => AdUyar(o.Ad)).OrderBy(o => o.Ad, StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), true)).ToList();
            ListeDoldur(izgara, l, o => o.Ad);
            int tam = 0, eksikAy = 0, eksikBelge = 0, sorun = 0;
            foreach (var a in l.SelectMany(o => aylar.Select(o.Ay)).Where(a => a != null && a.Durum != PvAyDurum.Gerekmiyor))
            {
                if (a.Durum == PvAyDurum.Tam) tam++; else { eksikAy++; eksikBelge += a.Eksikler.Count; }
                sorun += a.Sorunlu.Count() + a.Cift.Count;
            }
            if (sekme == Durumlar) ozet.Text = eksikAy + tam == 0 ? "" : tam + " ay tam, " + eksikAy + " ay eksik" + (eksikBelge > 0 ? " (" + eksikBelge + " belge)" : "") + (sorun > 0 ? ", " + sorun + " uygun olmayan ya da çift dosya" : "");
            ayBaslik.Invalidate(); toplamSerit.Invalidate(); izgara.Invalidate();
        }

        void BordroYaz()
        {
            var hepsi = PvMantik.EksikBordrolar(sonuc, BordroAylari()); var l = hepsi.Where(s => AdUyar(s.Ogrenci)).ToList();
            ListeDoldur(bordro, l, s => s.Ogrenci); listeKopya.Enabled = resimKopya.Enabled = l.Count > 0;
            if (sekme == Bordrolar) ozet.Text = l.Count == 0 ? "" : l.Count + " öğrenci, " + l.Sum(b => b.Aylar.Count) + " bordro bekleniyor";
        }

        bool AdUyar(string ad)
        {
            if (ara.Text.Trim() == "") return true;
            return (satirlar.FirstOrDefault(s => PvYazi.AyniAd(s.Kisi.Ad, ad)) ?? new PvSatir { Kisi = new PvKisi { Ad = ad } }).Uyar(ara.Text);
        }

        /// <summary>Listeyi doldurur; seçili satır ve kaydırma yeri korunur.</summary>
        static void ListeDoldur<T>(ListBox l, List<T> satirlar, Func<T, string> anahtar)
        {
            var once = l.SelectedItem is T x ? anahtar(x) : null; int ust = l.TopIndex;
            l.BeginUpdate(); l.Items.Clear(); foreach (var s in satirlar) l.Items.Add(s);
            int i = once == null ? -1 : satirlar.FindIndex(s => PvYazi.AyniAd(anahtar(s), once)); if (i >= 0) l.SelectedIndex = i;
            if (ust > 0 && ust < l.Items.Count) l.TopIndex = ust;
            l.EndUpdate();
        }

        /// <summary>2026-06'dan, en son BEP ya da fatura olan aya kadar.</summary>
        List<string> BordroAylari()
        {
            var son = PvMantik.RamBaslangic;
            foreach (var a in sonuc.Ogrenciler.SelectMany(o => o.Aylar.Values)) if (a.Durum != PvAyDurum.Gerekmiyor && string.CompareOrdinal(a.Kod, son) > 0) son = a.Kod;
            return PvMantik.AyAraligi(PvMantik.RamBaslangic, son);
        }

        // ------------------------------------------------------------------ durum satırı, uyarılar
        void DurumYaz()
        {
            var u = sonuc.Uyarilar.Where(x => !klasorYok).ToList();
            serit.Ayarla(Ik.Uyari, u.Count == 0 || EvrakAcik ? "" : u.Count == 1 ? u[0] : u.Count + " klasör ya da dosya okunamadı", "Ayrıntı", () => MK.Bilgi(Sahip, "Okunamayanlar", string.Join("\n\n", u), true));
            string yad, yip; PvYedek.Oku(out yad, out yip);
            var yedek = !Panelde ? "" : yad == "" ? "Yedek bilgisayarı seçilmedi" : PvYedek.Durum != "" ? PvYedek.Durum : "Yedek: " + yad + ", ilk kopyalama birkaç dakika içinde";
            var tam = "Klasör: " + KokKlasor() + (arsivDurumu != "" ? "\n" + arsivDurumu : "") + (yedek != "" ? "\n" + yedek : "");
            if (taraniyor && !tarandi) alt.Durum("Klasörler okunuyor…", Color.Empty, Renk.Yazi2, tam);
            else if (klasorYok) alt.Durum("Klasör bulunamadı", Renk.Turuncu, Renk.TuruncuKoyu, tam);
            else if (depoHatasi != "") alt.Durum("Öğrenci bilgileri okunamadı", Renk.Hata, Renk.HataKoyu, depoHatasi + "\n" + tam);
            else if (arsivSorunu) alt.Durum(arsivDurumu, Renk.Turuncu, Renk.TuruncuKoyu, tam);
            else alt.Durum(arsivDurumu != "" ? arsivDurumu : KokKlasor(), arsivDurumu != "" ? Renk.Yesil : Color.Empty, Renk.Yazi2, tam);
            alt.Sag = yedek;
        }

        // ------------------------------------------------------------------ okuma
        /// <summary>Klasörler ve Vakıf fatura tutarları arka planda okunur (ağ ya da yavaş disk olsa da pencere donmaz).</summary>
        void Tara()
        {
            if (taraniyor) { yenidenTara = true; return; } // okurken değişen klasör, okuma bitince yeniden okunur
            taraniyor = true; Gorunsun(cubuk, true); DurumYaz();
            var kok = KokKlasor(); if (evde) denetim.Oku();
            Task.Run(() =>
            {
                if (!tarandi) { try { var ilk = PvDepo.Yukle(kok); Ui(() => { if (!tarandi) { kisiler = ilk; SatirlariKur(); } }); } catch { } } // öğrenciler hemen görünsün, evrak durumu sonra gelir
                bool yok = !Directory.Exists(kok); string dh = "";
                PvSonuc s;
                try { s = PvMantik.Tara(kok); } catch (Exception e) { s = new PvSonuc { Kok = kok }; s.Uyarilar.Add("Tarama başarısız: " + e.Message); }
                var liste = new List<PvKisi>();
                try { liste = PvDepo.Yukle(kok); } catch (Exception e) { dh = e.Message; }
                var takip = Takip(s, liste);
                var tutarlar = new Dictionary<string, PvEk.AyToplami>();
                try { tutarlar = PvEk.FaturaToplamlari(takip, PvFatura.Oku); } catch (Exception e) { s.Uyarilar.Add("Fatura tutarları okunamadı: " + e.Message); }
                Action bitti = () =>
                {
                    taraniyor = false; if (IsDisposed) return;
                    tarandi = true; klasorYok = yok; depoHatasi = dh; sonuc = takip; tumu = s; kisiler = liste; toplamlar = tutarlar;
                    ogrenciEkle.Enabled = !yok && dh == ""; evrakEkle.Enabled = !yok && dh == "";
                    SatirlariKur();
                    if (yenidenTara) { yenidenTara = false; Tara(); }
                };
                try { BeginInvoke(bitti); } catch { taraniyor = false; }
            });
        }

        /// <summary>Evde destek öğrencileri Vakıf evrak tablosunda, bordro listesinde ve fatura toplamında yer almaz.</summary>
        static PvSonuc Takip(PvSonuc s, List<PvKisi> liste)
        {
            var evdekiler = new HashSet<string>(liste.Where(k => PvEk.EvdeMi(k, s.Ogrenciler.FirstOrDefault(o => PvYazi.AyniAd(o.Ad, k.Ad)), DateTime.Today)).Select(k => PvMantik.AdAnahtari(k.Ad)));
            return new PvSonuc { Kok = s.Kok, Uyarilar = s.Uyarilar, Ogrenciler = s.Ogrenciler.Where(o => !evdekiler.Contains(PvMantik.AdAnahtari(o.Ad))).ToList() };
        }

        Pc RaporPcBul() => pcListesi == null ? null : RaporIstemci.Bul(pcListesi(), raporPc?.Invoke() ?? "");
        void ArsivYaz(string s, bool sorun) { arsivDurumu = s; arsivSorunu = sorun; DurumYaz(); }

        /// <summary>
        /// RAM raporlarını Raporlar arşivinden alır (dosya kopyalanmaz) ve RAM raporundaki veli, telefon, adres bilgisini
        /// öğrencinin boş alanlarına yazar.
        /// </summary>
        void ArsivOku()
        {
            if (arsivOkunuyor || pcListesi == null) return;
            var pc = RaporPcBul();
            if (pc == null) { ArsivYaz("Rapor arşivine ulaşılamadı, RAM raporları yalnız klasörden sayılıyor", true); return; }
            arsivOkunuyor = true;
            var kok = KokKlasor();
            Task.Run(() =>
            {
                var bulunan = new List<PvRapor>(); string hata = "";
                var veliler = new List<(string tc, string veli, string tel, string adres)>();
                try
                {
                    var kanal = new PanelKanali(pc);
                    var d = RaporIstemci.Durum(kanal);
                    bulunan = d.Kayitlar.Where(k => k.Tur == "RAM" && (k.Durum == "guncel" || k.Durum == "eski") && k.Dosya != "")
                        .Select(k => new PvRapor { Id = k.Id, Tc = k.Tc ?? "", Ad = k.Ad ?? "", Tarih = k.Tarih ?? "", Bitis = k.Bitis ?? "", Surekli = k.Surekli }).ToList();
                    foreach (var k in PvDepo.Yukle(kok).Where(x => x.Tc != "" && (x.Veli == "" || x.Telefon == "" || x.Adres == "")))
                    {
                        if (PvEk.Raporlari(bulunan, k).Count == 0) continue;
                        var c = kanal.Gonder(new Sem.Ortak.Mesaj("RAPOR_VELI") { ["tc"] = k.Tc, ["ad"] = k.Ad }, 15000);
                        if (c.Tamam) veliler.Add((k.Tc, c["ad"], c["tel"], c["adres"]));
                    }
                }
                catch (Exception e) { hata = e.Message; }
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        arsivOkunuyor = false; if (IsDisposed) return;
                        int dolan = 0;
                        try { foreach (var v in veliler) if (PvDepo.Doldur(kok, v.tc, v.veli, v.tel, v.adres)) dolan++; }
                        catch (Exception e) { hata = e.Message; }
                        if (bulunan.Count > 0 || hata == "") raporlar = bulunan;
                        ArsivYaz(hata != "" ? "Rapor arşivi okunamadı: " + hata : "Rapor arşivi bağlı, " + raporlar.Count + " RAM raporu", hata != "");
                        if (dolan > 0) { kaydet("Polis Vakfı: " + dolan + " öğrencinin boş bilgisi RAM raporundan dolduruldu", 1); Tara(); }
                        SatirlariKur();
                    }));
                }
                catch { arsivOkunuyor = false; }
            });
        }

        // ------------------------------------------------------------------ öğrenci işlemleri
        void VarsayilanIs(PvSatir s) { if (s.Profilsiz || s.Evde || s.Klasor == null) Duzenle(s); else EvraklariAc(s.Kisi.Ad); }

        AcilirMenu SatirMenusu(PvSatir s)
        {
            var m = new AcilirMenu(); var k = s.Kisi;
            if (!s.Profilsiz && !s.Evde && s.Klasor != null) m.Ekle("Evrakları gör", Ik.Belge, () => EvraklariAc(k.Ad), false, "Enter");
            m.Ekle(s.Profilsiz ? "Bilgilerini gir…" : "Bilgileri düzenle…", Ik.Duzenle, () => Duzenle(s));
            m.Ekle("Klasörü aç", Ik.KlasorAc, () => OgrenciKlasoru(s));
            if (s.Profilsiz) return m;
            m.Ayrac();
            if (k.Tc != "") m.Ekle("TC kopyala", Ik.Kopyala, () => Kopyala("TC", k.Tc));
            if (k.Telefon != "") m.Ekle("Telefonu kopyala", Ik.Kopyala, () => Kopyala("Telefon", k.TelefonYazi));
            return m.Ayrac().Ekle(k.Pasif ? "Yeniden etkinleştir…" : "Pasife al…", k.Pasif ? Ik.Geri : Ik.Eksi, () => PasifSor(s));
        }

        void Kopyala(string ne, string deger)
        {
            try { Clipboard.SetText(deger.Trim()); Bilgi(ne + " kopyalandı"); } catch (Exception e) { Bilgi("Kopyalanamadı: " + e.Message, true); }
        }

        /// <summary>Öğrenci bilgisi penceresi; null: yeni öğrenci.</summary>
        void Duzenle(PvSatir s)
        {
            if (mesgul) return;
            bool yeni = s == null || s.Profilsiz;
            using (var f = OgrenciFormu(s))
            {
                if (f.ShowDialog(UstPencere(this)) != DialogResult.OK) return;
                var ad = PvMantik.AdBicimi(f.Kisi.Ad);
                kaydet("Polis Vakfı: öğrenci " + (yeni ? "eklendi: " : "güncellendi: ") + f.Kisi.Ad, 1);
                HizliOku(ad, ad + (yeni ? " eklendi" : " kaydedildi"));
            }
        }

        internal PvOgrenciForm OgrenciFormu(PvSatir s)
        {
            var kok = KokKlasor(); bool yeni = s == null || s.Profilsiz; var eskiTc = yeni ? "" : s.Kisi.Tc;
            return new PvOgrenciForm(yeni ? null : s.Kisi, evde, s != null && s.Profilsiz ? s.Kisi.Ad : "")
            { KaydetIs = k => yeni ? PvDepo.Ekle(kok, k, DateTime.Today) : PvDepo.Guncelle(kok, eskiTc, k) };
        }

        /// <summary>Kayıttan ya da klasör taşındıktan sonra: bilgiler ve klasörler hemen, fatura tutarları arkadan okunur. Öğrenci bulunduğu sekmede seçilir.</summary>
        async void HizliOku(string ad, string mesaj)
        {
            var kok = KokKlasor(); mesgul = true; Gorunsun(cubuk, true);
            try
            {
                var (t, l) = await Task.Run(() => (PvMantik.Tara(kok), PvDepo.Yukle(kok)));
                if (IsDisposed) return;
                tumu = t; kisiler = l; sonuc = Takip(t, l); SatirlariKur(); Sec(ad);
                if (mesaj != "") Bilgi(mesaj);
            }
            catch (Exception e) { if (!IsDisposed) Bilgi("Liste yenilenemedi: " + e.Message, true); }
            finally { mesgul = false; if (!IsDisposed) Tara(); }
        }

        /// <summary>Raporlar'daki öğrencinin Polis Vakfı'ndaki adı (TC ya da ad eşleşir; yalnız klasörü olanlar da); yoksa "".</summary>
        public static string OgrenciAdi(string tc, string ad)
        {
            try
            {
                var kok = KokKlasor(); if (!Directory.Exists(kok)) return "";
                var bulunan = PvDepo.AdiBul(PvDepo.Yukle(kok), tc, ad);
                if (bulunan != null) return bulunan;
                var klasor = Directory.GetDirectories(kok).Select(Path.GetFileName).FirstOrDefault(x => PvYazi.AyniAd(x, ad));
                return klasor ?? "";
            }
            catch { return ""; }
        }

        string acilacak = "";
        /// <summary>Panel menüde öbür bölüme geçsin (true: Evde Destek).</summary>
        public event Action<bool> BolumIstendi;
        /// <summary>Başka sayfadan gelindi: öğrenci listedeyse hemen, değilse liste okununca seçilir.</summary>
        public void Goster(string ad) { acilacak = ad; BekleyeniAc(); }
        void BekleyeniAc()
        {
            if (!tarandi || acilacak == "") return; // klasörler okunmadan bölüm belli olmaz
            var s = satirlar.FirstOrDefault(x => PvYazi.AyniAd(x.Kisi.Ad, acilacak)); if (s == null) return;
            var ad = acilacak; acilacak = "";
            if (s.Evde != evde) { if (BolumIstendi != null) BolumIstendi(s.Evde); else Bolum(s.Evde); }
            Sec(ad);
        }

        /// <summary>Öğrenciyi, hangi bölüm ve sekmedeyse orada gösterir.</summary>
        void Sec(string ad)
        {
            var s = satirlar.FirstOrDefault(x => PvYazi.AyniAd(x.Kisi.Ad, ad)); if (s == null || s.Evde != evde) return;
            if (!s.Uyar(ara.Text)) { ara.Text = ""; araZaman.Stop(); }
            int hedef = s.Ayrilan ? Ayrilanlar : Ogrenciler;
            if (sekme != hedef) { sekme = hedef; foreach (var h in haplar) h.Secili = (int)h.Tag == hedef; Yenile(); }
            Listele(ad);
        }

        void PasifSor(PvSatir s)
        {
            if (mesgul || s.Profilsiz) return;
            bool yap = !s.Kisi.Pasif; string adi = s.Kisi.Ad, tcNo = s.Kisi.Tc;
            if (MK.Sor(Sahip, yap ? "Öğrenci pasife alınsın mı?" : "Öğrenci yeniden etkinleştirilsin mi?", yap ? adi + " Ayrılanlar sekmesine geçer. Klasörü silinmez, \"" + PvDepo.EskiKlasor + "\" klasörüne taşınır. İstediğiniz zaman geri alabilirsiniz."
                : adi + " yeniden Öğrenciler sekmesinde görünür, klasörü eski yerine taşınır.", yap ? "Pasife al" : "Etkinleştir") != true) return;
            PasifYap(adi, tcNo, yap);
        }

        internal async void PasifYap(string adi, string tcNo, bool yap)
        {
            var kok = KokKlasor(); mesgul = true; Gorunsun(cubuk, true); alt.Mesaj("Klasör taşınıyor…");
            string hata; try { hata = await Task.Run(() => PvDepo.PasifYap(kok, tcNo, yap)); } catch (Exception e) { hata = e.Message; }
            mesgul = false; if (IsDisposed) return;
            if (hata != null) { alt.Mesaj(""); Diz(); MK.Bilgi(Sahip, yap ? "Pasife alınamadı" : "Etkinleştirilemedi", hata, true); return; }
            kaydet("Polis Vakfı: " + adi + (yap ? " pasife alındı" : " yeniden aktif"), 1);
            HizliOku(adi, adi + (yap ? " pasife alındı, Ayrılanlar sekmesinde" : " yeniden etkin"));
        }

        void OgrenciKlasoru(PvSatir s)
        {
            var k = s.Klasor != null && s.Klasor.Klasor != "" && Directory.Exists(s.Klasor.Klasor) ? s.Klasor.Klasor : PvDepo.KlasorBul(KokKlasor(), s.Kisi);
            if (k == null) { MK.Bilgi(Sahip, "Klasör yok", s.Kisi.Ad + " için klasör bulunamadı.", true); return; }
            KlasorAc(k);
        }

        internal void KlasorAc(string yol)
        {
            try { if (Directory.Exists(yol)) Process.Start("explorer.exe", "\"" + yol + "\""); else Bilgi("Klasör bulunamadı: " + yol, true); }
            catch (Exception e) { Bilgi("Klasör açılamadı: " + e.Message, true); }
        }

        void RaporAc(PvRapor r)
        {
            var pc = RaporPcBul();
            if (pc == null) { MK.Bilgi(Sahip, "Rapor açılamadı", "Rapor bilgisayarına ulaşılamadı.", true); return; }
            alt.Mesaj("Rapor açılıyor…");
            Task.Run(() =>
            {
                string hata = "";
                try { RaporIstemci.AcDosya(RaporIstemci.Dosya(new PanelKanali(pc), r.Id, "ac")); } catch (Exception e) { hata = e.Message; }
                Ui(() => { alt.Mesaj(""); if (hata != "") MK.Bilgi(Sahip, "Rapor açılamadı", hata, true); });
            });
        }

        // ------------------------------------------------------------------ bordro
        internal PvKisi VeliKaydi(string ogrenci) => kisiler.FirstOrDefault(x => PvYazi.AyniAd(x.Ad, ogrenci));

        /// <summary>Veliye WhatsApp'ta hazır bordro mesajını açar. Mesaj gönderilmez: Gönder'e kullanıcı basar. Cep numarası yoksa mesaj kopyalanır.</summary>
        internal void BordroHatirlat(PvMantik.BordroSatiri s)
        {
            var metin = PvEk.BordroMesaji(s.Ogrenci, s.Aylar);
            var no = PvEk.WaNumarasi(VeliKaydi(s.Ogrenci)?.Telefon);
            try
            {
                if (no == "") { Clipboard.SetText(metin); Bilgi(s.Ogrenci + " için mesaj kopyalandı. Telefonu eklenirse WhatsApp doğrudan açılır."); return; }
                Process.Start(new ProcessStartInfo("https://wa.me/" + no + "?text=" + Uri.EscapeDataString(metin)) { UseShellExecute = true });
                Bilgi(s.Ogrenci + " için mesaj WhatsApp'ta açıldı, göndermek için orada Gönder'e basın");
                kaydet("Polis Vakfı: " + s.Ogrenci + " için bordro mesajı WhatsApp'ta açıldı", 0);
            }
            catch (Exception e) { Bilgi((no == "" ? "Mesaj kopyalanamadı: " : "WhatsApp açılamadı: ") + e.Message, true); kaydet("WhatsApp açılamadı: " + e.Message, 2); }
        }

        void MetniKopyala()
        {
            var sb = new StringBuilder(); int n = 0;
            foreach (var s in bordro.Items.Cast<PvMantik.BordroSatiri>()) { n++; sb.AppendLine(s.Ogrenci + ": " + string.Join(", ", s.Aylar.Select(PvMantik.AyAdi)) + " bordrosu eksik"); }
            if (n == 0) return;
            try { Clipboard.SetText(sb.ToString()); Bilgi(n + " öğrencinin eksik bordro listesi kopyalandı"); kaydet("Polis Vakfı: eksik bordro listesi kopyalandı", 1); }
            catch (Exception e) { Bilgi("Kopyalanamadı: " + e.Message, true); }
        }

        /// <summary>Eksik bordro tablosunun tamamını (kaydırma gerekse de) resim olarak panoya kopyalar.</summary>
        void GoruntuKopyala()
        {
            if (bordro.Items.Count == 0) return;
            try
            {
                using (var resim = bordro.Resim()) Clipboard.SetImage(resim);
                Bilgi("Görüntü kopyalandı. WhatsApp'ta ya da e-postada Ctrl+V ile yapıştırın.");
                kaydet("Polis Vakfı: eksik bordro tablosunun görüntüsü kopyalandı", 1);
            }
            catch (Exception e) { Bilgi("Kopyalanamadı: " + e.Message, true); }
        }

        // ------------------------------------------------------------------ evrak
        /// <summary>Seçilen klasördeki ya da dosyalardaki evrakı tanıyıp yerleştirir. Okuma, gözden geçirme ve sonuç PvEvrakForm'da.</summary>
        void EvrakEkle()
        {
            if (mesgul) return;
            var kok = KokKlasor();
            try
            {
                var liste = PvDepo.Yukle(kok);
                if (liste.Count == 0) { MK.Bilgi(Sahip, "Öğrenci listesi boş", "Evrakın kime ait olduğunun bulunması için önce öğrencileri ekleyin.", true); return; }
                var gelen = Path.Combine(kok, "CLAUDE"); var baslangic = Directory.Exists(gelen) ? gelen : kok;
                int nasil = MK.Secim(Sahip, "Evrak ekle", "BEP, bordro ve faturalar tanınır, öğrencinin ay klasörüne yerleştirilir. Yerleştirmeden önce sonucu görürsünüz.",
                    ("Klasör seç", "İçindeki bütün PDF, fotoğraf ve .xls bordrolar okunur", Ik.Klasor),
                    ("Dosya seç", "Yalnız seçtiğiniz dosyalar okunur", Ik.Belge));
                if (nasil < 0) return;
                List<string> dosyalar;
                if (nasil == 0)
                    using (var d = new FolderBrowserDialog { Description = "Evrakların bulunduğu klasörü seçin", SelectedPath = baslangic })
                    { if (d.ShowDialog(Sahip) != DialogResult.OK) return; dosyalar = PvEvrakAyirici.Dosyalar(kok, d.SelectedPath); }
                else
                    using (var d = new OpenFileDialog { Title = "Evrakları seçin", Filter = "PDF, fotoğraf ve Excel bordrosu|*.pdf;*.jpg;*.jpeg;*.png;*.xls", Multiselect = true, InitialDirectory = baslangic })
                    { if (d.ShowDialog(Sahip) != DialogResult.OK) return; dosyalar = d.FileNames.ToList(); }
                if (dosyalar.Count == 0) { MK.Bilgi(Sahip, "Evrak bulunamadı", "Klasörde PDF, fotoğraf ya da .xls bordro yok.", true); return; }
                if (dosyalar.Count > PvEvrakAyirici.EnCokDosya) { MK.Bilgi(Sahip, "Çok fazla dosya", "Bir kerede en çok " + PvEvrakAyirici.EnCokDosya + " dosya okunur. Daha dar bir klasör seçin.", true); return; }
                using (var f = new PvEvrakForm(kok, liste, dosyalar, kaydet)) { f.ShowDialog(UstPencere(this)); if (f.Degisti && !IsDisposed) Tara(); }
            }
            catch (Exception e) { MK.Bilgi(Sahip, "Evrak eklenemedi", e.Message, true); }
        }

        /// <summary>Öğrencinin bir ayının belge listesi ve önizlemesi; sekmelerin yerini alır.</summary>
        internal void EvrakGoster(string ogrenci, string ay)
        {
            var o = tumu.Ogrenciler.FirstOrDefault(x => PvYazi.AyniAd(x.Ad, ogrenci)); if (o == null) return;
            evrakOgrenci = o.Ad; Diz(); evrak.Goster(o, ay); DurumYaz();
            if (IsHandleCreated) evrak.Odaklan();
        }

        void EvrakYenile()
        {
            var o = tumu.Ogrenciler.FirstOrDefault(x => PvYazi.AyniAd(x.Ad, evrakOgrenci));
            if (o == null) { EvraktanDon(); return; }
            evrak.Goster(o, evrak.Kod);
        }

        /// <summary>Öğrencinin en son evraklı ayı.</summary>
        internal void EvraklariAc(string ogrenci)
        {
            var o = tumu.Ogrenciler.FirstOrDefault(x => PvYazi.AyniAd(x.Ad, ogrenci));
            if (o == null) { MK.Bilgi(Sahip, "Evrak yok", "Bu öğrencinin henüz klasörü yok.", false); return; }
            EvrakGoster(o.Ad, o.Aylar.Values.Where(a => a.Dosyalar.Count > 0).Select(a => a.Kod).LastOrDefault() ?? DateTime.Today.ToString("yyyy-MM", CultureInfo.InvariantCulture));
        }

        /// <summary>Gelinen sekmeye, aynı satıra döner.</summary>
        void EvraktanDon()
        {
            evrakOgrenci = ""; Diz(); Yenile(); if (IsHandleCreated) AcikListe.Focus();
        }

        // ------------------------------------------------------------------ klasör, yedek, klavye
        AcilirMenu IslemMenusu()
        {
            var m = new AcilirMenu().Ekle("Yenile", Ik.Yenile, () => { Tara(); ArsivOku(); }, false, "F5").Ayrac();
            m.Ekle("Polis Vakfı klasörünü aç", Ik.KlasorAc, () => KlasorAc(KokKlasor())).Ekle("Başka klasör seç…", Ik.Klasor, KlasorSec);
            string yad, yip; PvYedek.Oku(out yad, out yip);
            return m.Ayrac().Ekle("Yedek bilgisayarı…", Ik.Kalkan, YedekSec, false, yad);
        }

        void KlasorSec()
        {
            using (var d = new FolderBrowserDialog { Description = "Öğrenci klasörlerinin bulunduğu Polis Vakfı klasörünü seçin", SelectedPath = KokKlasor() })
            {
                if (d.ShowDialog(Sahip) != DialogResult.OK) return;
                try { File.WriteAllText(KlasorDosyasi, d.SelectedPath); } catch (Exception e) { Bilgi("Klasör seçimi kaydedilemedi: " + e.Message, true); kaydet("Polis Vakfı klasörü kaydedilemedi: " + e.Message, 2); return; }
                Tara();
            }
        }

        /// <summary>Yedek bilgisayarı seçimi: Polis Vakfı klasörü 10 dakikada bir yalnız yeni ya da değişen dosyalarla oraya kopyalanır.</summary>
        void YedekSec()
        {
            if (pcListesi == null) { MK.Bilgi(Sahip, "Yedek", "Yedekleme yalnız Sem Ajan'ın ana penceresinden ayarlanır.", false); return; }
            var h = pcListesi(); var yon = Izleme.YoneticiBul(h);
            var adaylar = h.Where(x => yon == null || !x.Ad.Equals(yon.Ad, StringComparison.OrdinalIgnoreCase)).OrderBy(x => x.Baslik).ToList();
            string yad, yip; PvYedek.Oku(out yad, out yip);
            var secenekler = adaylar.Select(x => (x.Baslik + (x.Ad.Equals(yad, StringComparison.OrdinalIgnoreCase) ? " (seçili)" : ""), x.Ip + (x.Acik ? "" : ", kapalı"), Ik.Masaustu)).ToList();
            if (yad != "") secenekler.Add(("Yedeklemeyi kapat", "Var olan yedek dosyaları yerinde kalır", Ik.Kapat));
            int i = MK.Secim(Sahip, "Yedek bilgisayarı", "Polis Vakfı klasörü seçtiğiniz bilgisayara düzenli kopyalanır. Dosyalar şifreli gider, orada yalnız yöneticiler görebilir. O bilgisayarda Sem'in güncel sürümü olmalı.", secenekler.ToArray());
            if (i < 0) return;
            if (i >= adaylar.Count) { PvYedek.Sec("", ""); kaydet("Polis Vakfı: yedekleme kapatıldı", 0); DurumYaz(); Bilgi("Yedekleme kapatıldı"); return; }
            PvYedek.Sec(adaylar[i].Ad, adaylar[i].Ip);
            kaydet("Polis Vakfı: yedek bilgisayarı " + adaylar[i].Baslik + " seçildi", 1);
            PvYedek.Durum = "Yedek: " + adaylar[i].Baslik + ", kopyalama başlıyor…";
            PvYedek.Simdi(() => KokKlasor()); DurumYaz();
        }

        /// <summary>Ctrl+F / Ctrl+K arama, F5 yenileme; ana pencere de bu yolu kullanır.</summary>
        public bool Kisayol(Keys k)
        {
            if (k == Keys.F5) { Tara(); ArsivOku(); return true; }
            if (k != (Keys.Control | Keys.F) && k != (Keys.Control | Keys.K)) return false;
            if (EvrakAcik) EvraktanDon();
            ara.Focus(); ara.Kutu.SelectAll(); return true;
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys k) => EvrakAcik && evrak.Tus(k) || Kisayol(k) || base.ProcessCmdKey(ref msg, k);
    }
}
