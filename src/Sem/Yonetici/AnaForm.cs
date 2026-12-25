using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sem.Ajan;
using Sem.Arayuz;
using Sem.Ortak;
using MK = Sem.Arayuz.MesajKutusu;

namespace Sem.Yonetici
{
    public partial class AnaForm : Form
    {
        readonly List<Pc> pcler;
        readonly object pcKilit = new object();
        readonly Dictionary<string, PcKart> kartlar = new Dictionary<string, PcKart>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, GrupBaslik> basliklar = new Dictionary<string, GrupBaslik>();
        readonly System.Windows.Forms.Timer yenile, onizlemeZaman;
        int yenileniyor, onizleniyor;
        YonetimAyar ayarlar;

        // Saatin yanında çalışma
        readonly bool tepsiModu;
        readonly NotifyIcon tepsi;
        bool gorunurIzin, oturumAcik, cikiliyor, tepsiBilgisiVerildi, basladi;

        // Görünüm (Tasarım B): yan menü | araç çubuğu + sayfa. Bilgisayarlar sayfası: liste + denetçi (varsayılan) ya da kart ızgarası.
        readonly Panel yan, arac, sayfaPc, sayfaDuyuru, sayfaKayit, sayfaYazici, sayfaAg, sayfaSorun, sayfaLisans, sayfaSaglik, sayfaRapor, sayfaPolis;
        readonly MenuOgesi menuPc, menuDuyuru, menuKayit, menuPaylas, menuGuncelle, menuAyar, menuYazici, menuAg, menuSorun, menuLisans, menuSaglik, menuRapor, menuPolis, menuEvde, menuIs, menuNot;
        readonly Label ogrenciBaslik, bakimBaslik;
        readonly Panel menuCizgi;
        readonly UyariSeridi serit;
        readonly Izgara izgara;
        readonly Panel izgaraKutu, listeKutu;
        readonly PcListesi liste;
        readonly Denetci denetci;
        readonly Panel altBosluk = new Panel { Height = Tema.S(8), Width = Tema.S(10), Margin = Padding.Empty, BackColor = Renk.Zemin };
        readonly Label bosMesaj, secimYazi;
        string pcAlt = "", bugunKapanma = "Plan yok";
        readonly KartPanel islemCubugu;
        readonly List<Buton> islemDugmeleri = new List<Buton>();
        readonly KayitListesi kayit;
        readonly DuyuruListesi duyurular;
        readonly KartPanel tost; readonly Label tostYazi; readonly Panel tostIkon; string tostIkonAd = Ik.Bilgi; Color tostTon = Renk.Mavi;
        readonly System.Windows.Forms.Timer tostZaman, tostAnim;
        readonly Buton dahaBtn;
        readonly Segmentli gorunumSec;
        readonly Giris araKutu;
        /// <summary>Her sayfanın araç çubuğundaki başlığı, alt yazısı ve sağdaki kendi düğmeleri.</summary>
        readonly Dictionary<Panel, (string baslik, string alt, Panel eylem)> sayfaBilgi = new Dictionary<Panel, (string, string, Panel)>();

        public AnaForm() : this(false, null) { }

        readonly string acJetonu;

        public AnaForm(bool tepsiModu, EventWaitHandle gosterSinyali, string acJetonu = "", bool onizleme = false)
        {
            onizlemeModu = onizleme;
            pcler = onizleme ? new List<Pc>() : Depo.ListeOku();
            ayarlar = onizleme ? new YonetimAyar() : YonetimAyar.Oku();
            this.acJetonu = acJetonu ?? "";
            this.tepsiModu = tepsiModu; gorunurIzin = !tepsiModu;
            Text = "Sem Ajan";
            StartPosition = FormStartPosition.CenterScreen; ClientSize = Tema.S(Olcu.AnaGenislik, Olcu.AnaYukseklik); MinimumSize = Tema.S(820, 540);
            // Küçük ekranlarda (1366×768, %125 ölçek) pencere çalışma alanına sığsın; en küçük boyut da ekranı aşmasın
            {
                var alan = Screen.PrimaryScreen.WorkingArea;
                MinimumSize = new Size(Math.Min(MinimumSize.Width, alan.Width - 20), Math.Min(MinimumSize.Height, alan.Height - 20));
                ClientSize = new Size(Math.Min(ClientSize.Width, alan.Width - 40), Math.Min(ClientSize.Height, alan.Height - 40));
            }
            BackColor = Renk.Zemin; Font = Tema.Yazi(Tema.Pt.Govde); DoubleBuffered = true;
            // Kenarlıksız, yuvarlak köşeli pencere: kendi küçült/büyüt/kapat düğmeleri, kenardan boyutlandırma
            FormBorderStyle = FormBorderStyle.None; Padding = new Padding(1);
            // Kenara yakın fare olayları (iç denetimlerin üstünde olsa bile) pencereyi boyutlandırır
            Application.AddMessageFilter(new KenarFiltresi(this, () => Tema.S(7)));
            if (ModernForm.UygulamaIkonu != null) Icon = ModernForm.UygulamaIkonu;

            // ------------------------------------------------ Yan menü: üstte günlük işler, altta (her zaman görünür) etkinlik, güncellemeler, ayarlar
            yan = new CamPanel { YanMenu = true, Dock = DockStyle.Left, Width = Tema.S(Olcu.YanMenu), BackColor = Renk.YanMenu };
            yan.Paint += (s, e) => { using (var pen = new Pen(Renk.Cizgi)) e.Graphics.DrawLine(pen, yan.Width - 1, 0, yan.Width - 1, yan.Height); };
            var logo = new PictureBox { Image = Tema.Logo(), SizeMode = PictureBoxSizeMode.Zoom, Size = Tema.S(28, 28), Location = Tema.P(14, 11), BackColor = Color.Transparent };
            var ad = Yazi.Etiket("Sem Ajan", Tema.Pt.Govde, true); ad.Location = Tema.P(49, 9);
            var ad2 = Yazi.Etiket("Yönetici · " + Sabitler.Surum, Tema.Pt.Ikincil, false, Renk.Yazi2); ad2.Location = Tema.P(49, 25);
            yan.Controls.AddRange(new Control[] { logo, ad, ad2 });

            Func<string, string, MenuOgesi> menu = (m, ik) => { var o = new MenuOgesi(m, ik) { Width = yan.Width - Tema.S(16) - 1, Left = Tema.S(8), TabIndex = yan.Controls.Count }; yan.Controls.Add(o); return o; };
            menuPc = menu("Bilgisayarlar", Ik.Masaustu); menuPc.Aktif = true;
            menuDuyuru = menu("Duyurular", Ik.Megafon);
            menuPaylas = menu("Sem Paylaş", Ik.Paylas);
            menuIs = menu("Yapılacaklar", Ik.Takvim); menuIs.RozetUyari = true;
            menuNot = menu("Notlar", Ik.Not);
            ogrenciBaslik = Yazi.Bolum("Öğrenciler"); yan.Controls.Add(ogrenciBaslik);
            menuRapor = menu("Raporlar", Ik.Belge); menuRapor.RozetUyari = true;
            menuPolis = menu("Polis Vakfı", Ik.Kitap);
            menuEvde = menu("Evde Destek", Ik.Ev);
            bakimBaslik = Yazi.Bolum("Bakım"); yan.Controls.Add(bakimBaslik);
            menuSaglik = menu("Sağlık", Ik.Kalp);
            menuYazici = menu("Yazıcı", Ik.YaziciIk);
            menuAg = menu("İnternet ve ağ", Ik.Wifi);
            menuSorun = menu("Sorunlar", Ik.Uyari); menuSorun.RozetUyari = true;
            menuLisans = menu("Lisanslar", Ik.Anahtar);
            menuCizgi = new Panel { BackColor = Renk.Cizgi, Height = 1, Width = yan.Width - Tema.S(32), Left = Tema.S(16) }; yan.Controls.Add(menuCizgi);
            menuKayit = menu("Etkinlik", Ik.Aktivite); menuKayit.RozetUyari = true;
            menuGuncelle = menu("Güncellemeler", Ik.Indir);
            menuAyar = menu("Ayarlar", Ik.Ayar);
            yan.Resize += (s, e) => MenuyuDiz();

            // ------------------------------------------------ Üst çubuk: başlık, özet, arama, görünüm, diğer işlemler, toplantı, pencere düğmeleri
            arac = new CamPanel { Dock = DockStyle.Top, Height = Tema.S(Olcu.AracCubugu), BackColor = Renk.Zemin, Boy = Tema.S(Olcu.AracCubugu) };
            arac.Paint += (s, e) => AracCiz(e.Graphics);
            araKutu = new Giris { Ara = true, Ipucu = "Bilgisayar ara", Kisayol = "Ctrl F", Size = Tema.S(220, 28) };
            araKutu.TextChanged += (s, e) => ListeyiCiz();
            araKutu.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { araKutu.Text = ""; e.SuppressKeyPress = true; } else if (e.KeyCode == Keys.Down && ayarlar.Liste) { liste.Focus(); e.SuppressKeyPress = true; } };
            gorunumSec = new Segmentli(("", Ik.Kareler), ("", Ik.Liste)) { Secili = ayarlar.Liste ? 1 : 0 };
            gorunumSec.Degisti += (s, e) => GorunumDegistir(gorunumSec.Secili == 1);
            gorunumSec.AccessibleName = "Görünüm: kart ya da liste";
            dahaBtn = new Buton("", Ik.Daha, ButonTuru.Sade) { Size = Tema.S(28, 26) };
            islemIpucu.SetToolTip(gorunumSec, "Kart ya da liste görünümü"); islemIpucu.SetToolTip(dahaBtn, "Bilgisayar ekle, yenile, şifre değiştir…");
            Disposed += (s, e) => islemIpucu.Dispose();
            pencereDugmeleri = new PencereDugmeleri(this);
            arac.Controls.AddRange(new Control[] { araKutu, gorunumSec, dahaBtn, pencereDugmeleri });
            ToplantiDugmesiKur(arac);
            arac.Resize += (s, e) => UstDugmeleriDiz();
            dahaBtn.Click += (s, e) => ListeMenusu().Goster(dahaBtn, false);

            // ------------------------------------------------ Bilgisayarlar sayfası
            sayfaPc = new Panel { Dock = DockStyle.Fill, BackColor = Renk.Zemin };
            sayfaBilgi[sayfaPc] = ("Bilgisayarlar", "", null);

            // Liste + denetçi (varsayılan)
            liste = new PcListesi { Dock = DockStyle.Fill };
            liste.SeciliMi = p => kartlar.TryGetValue(p.Ad, out var k) && k.Secili;
            liste.Tiklandi += ListeTiklandi;
            liste.CiftTiklandi += p => Guvenli(() => Duzenle(p));
            liste.SagTiklandi += p =>
            {
                if (!(kartlar.TryGetValue(p.Ad, out var k) && k.Secili)) ListeTiklandi(p, Keys.None);
                DigerMenu().ImlecteGoster(this);
            };
            liste.MenuIstendi += p => { if (!(kartlar.TryGetValue(p.Ad, out var k) && k.Secili)) ListeTiklandi(p, Keys.None); DigerMenu().IlkiSec().NoktadaGoster(this, liste.SatirAlti(p)); };
            liste.TumuIstendi += () => { if (AramadakiKartlar().Any(k => !k.Secili)) TumunuSec(); };
            liste.GrupTiklandi += gr => GrupSec(gr.Kod);
            liste.GrupSurukleBasladi += kod => { liste.DoDragDrop(new DataObject(GrupVerisi, kod), DragDropEffects.Move); liste.Hedef = null; };
            liste.SurukleBasladi += p => { if (kartlar.TryGetValue(p.Ad, out var k)) liste.DoDragDrop(new DataObject(typeof(PcKart).FullName, k), DragDropEffects.Move); liste.Hedef = null; };
            BirakmaHedefi(liste);
            listeKutu = InceKaydirma.Sar(liste);
            denetci = new Denetci { Dock = DockStyle.Right };

            // Kart ızgarası (A tarzı)
            izgara = new Izgara { Dock = DockStyle.Fill, Padding = Tema.Pd(16, 12, 8, 0) };
            BirakmaHedefi(izgara);
            izgara.Resize += (s, e) => GenislikleriAyarla();
            bosMesaj = Yazi.Etiket("Henüz bilgisayar bulunamadı.\nDiğer bilgisayarlarda Sem Ajan kurulu ve açık olmalı. Birkaç saniye içinde burada görünürler.", Tema.Pt.Govde, false, Renk.Yazi2, false);
            bosMesaj.TextAlign = ContentAlignment.MiddleCenter; bosMesaj.Size = Tema.S(620, 80); bosMesaj.Visible = false;
            izgaraKutu = InceKaydirma.Sar(izgara);

            // Yüzen işlem çubuğu (yalnız ızgarada, seçim varken): "2 seçili | Duyuru  Dosya gönder …"
            islemCubugu = new KartPanel { Height = Tema.S(56), Yaricap = Olcu.KartYaricap, BackColor = Renk.Zemin, Cizgisiz = true, Kirp = true, Visible = false };
            secimYazi = new Label { AutoSize = false, Font = Tema.YaziKalin(Tema.Pt.Ikincil), ForeColor = Renk.Yazi, BackColor = Renk.Yuzey, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
            secimYazi.Paint += (s, e) => { using (var pen = new Pen(Renk.Cizgi)) e.Graphics.DrawLine(pen, secimYazi.Width - 1, Tema.S(6), secimYazi.Width - 1, secimYazi.Height - Tema.S(6)); };
            islemCubugu.Controls.Add(secimYazi);

            // Küçük bildirim (tost): beyaz kart, solda renkli ikon
            tost = new KartPanel { Size = Tema.S(380, 64), Yaricap = Olcu.KartYaricap, Visible = false, BackColor = Renk.Zemin, Cizgisiz = true, Kirp = true };
            tostIkon = new Panel { Size = Tema.S(32, 32), BackColor = Renk.Yuzey };
            tostIkon.Paint += (s, e) => { Tema.Kaliteli(e.Graphics); Tema.IkonKare(e.Graphics, new RectangleF(0, 0, tostIkon.Width, tostIkon.Height), tostIkonAd, tostTon); };
            tostYazi = Yazi.Etiket("", Tema.Pt.Govde, false, Renk.Yazi, false); tostYazi.BackColor = Renk.Yuzey;
            tostYazi.TextAlign = ContentAlignment.MiddleLeft;
            tost.Controls.Add(tostIkon); tost.Controls.Add(tostYazi);
            tostZaman = new System.Windows.Forms.Timer { Interval = 5000 };
            tostZaman.Tick += (s, e) => { tost.Visible = false; tostZaman.Stop(); };
            tostAnim = new System.Windows.Forms.Timer { Interval = 15 };
            tostAnim.Tick += (s, e) =>
            {
                int hedef = TostHedefY();
                tost.Top += (int)Math.Floor((hedef - tost.Top) * 0.35);
                if (Math.Abs(tost.Top - hedef) <= 1) { tost.Top = hedef; tostAnim.Stop(); }
            };
            tostIkon.Click += (s, e) => { tost.Visible = false; }; tost.Click += (s, e) => SayfaGoster(2); tostYazi.Click += (s, e) => SayfaGoster(2);

            serit = new UyariSeridi { Dock = DockStyle.Top, Visible = false };
            sayfaPc.Controls.Add(izgaraKutu); sayfaPc.Controls.Add(listeKutu); sayfaPc.Controls.Add(serit); sayfaPc.Controls.Add(denetci);
            izgara.Controls.Add(bosMesaj);
            izgara.Controls.Add(altBosluk); // alttaki işlem çubuğu son sıradaki kartları örtmesin
            sayfaPc.Controls.Add(islemCubugu); islemCubugu.BringToFront();
            sayfaPc.Resize += (s, e) => Yerlestir();

            // ------------------------------------------------ Duyurular sayfası
            sayfaDuyuru = SayfaOlustur("Gönderilen duyurular", "Duyurular", "Kimin okuduğu, \"Tamam\"a basılınca görünür", out var dbas);
            var yeniDuyuru = new Buton("Yeni duyuru", Ik.Megafon, ButonTuru.Birincil) { Height = Tema.S(Olcu.ButonKucuk) };
            var tekrarBtn = new Buton("Tekrarlayan", Ik.Takvim, ButonTuru.Ikincil) { Height = Tema.S(Olcu.ButonKucuk) };
            dbas.Controls.Add(tekrarBtn); dbas.Controls.Add(yeniDuyuru);
            yeniDuyuru.Click += (s, e) => Guvenli(() => { var h = AcikHedefler(); if (h.Count == 0 && Atlananlar(h).Count == 0) Tost("Bilgisayar yok."); else DuyuruGonder(h); });
            tekrarBtn.Click += (s, e) => Guvenli(TekrarlayanDuyuruYonet);
            duyurular = new DuyuruListesi { Dock = DockStyle.Fill };
            duyurular.MouseUp += (s, e) => { int i = duyurular.IndexFromPoint(e.Location); if (i >= 0) Guvenli(() => DuyuruDetay((DuyuruKaydi)duyurular.Items[i])); };
            duyurular.BosBaslik = "Henüz duyuru gönderilmedi"; duyurular.BosAlt = "Gönderdiğiniz duyurular ve kimlerin okuduğu burada görünür.";
            var dkutu = InceKaydirma.Sar(duyurular); dkutu.Dock = DockStyle.Fill;
            sayfaDuyuru.Controls.Add(dkutu); dkutu.BringToFront();

            // ------------------------------------------------ Etkinlik sayfası
            sayfaKayit = SayfaOlustur("Yapılan işlemler", "Etkinlik", "Bu oturumdaki işlemler ve olaylar", out var kbas);
            var kayitSuz = new Segmentli(("Tümü", ""), ("Sorunlar", "")) { AccessibleName = "Süzgeç" }; kbas.Controls.Add(kayitSuz); kayitSuz.Degisti += (s, e) => kayit.YalnizSorun = kayitSuz.Secili == 1;
            kayit = new KayitListesi { Dock = DockStyle.Fill, BosBaslik = "Henüz işlem yok", BosAlt = "Gönderdiğiniz komutlar, sonuçları ve bilgisayarlardan gelen olaylar burada listelenir." };
            // Satıra tıklayınca ayrıntı: tam metin, zaman ve varsa kimler / hangi öğrenciler
            kayit.Ac += o => MK.Bilgi(this, o.Tur == 2 ? "Etkinlik · sorun" : o.Tur == 1 ? "Etkinlik · tamamlandı" : "Etkinlik",
                o.Zaman.ToString("d MMMM yyyy HH:mm:ss", Tr) + "\n\n" + o.Metin + (o.Detay != "" ? "\n\n" + o.Detay : ""), o.Tur == 2);
            var kkutu = InceKaydirma.Sar(kayit); kkutu.Dock = DockStyle.Fill;
            sayfaKayit.Controls.Add(kkutu); kkutu.BringToFront();

            // ------------------------------------------------ Merkez sayfaları (tek bilgisayarla ilgili olmayanlar)
            sayfaYazici = SayfaOlustur("Merkez", "Yazıcı", "Baskı defteri, sayfa sayacı ve toner tahmini", out var ybas);
            sayfaAg = SayfaOlustur("Merkez", "İnternet ve ağ", "Kesintiler, hız testi ve ağdaki cihazlar", out var abas);
            sayfaSorun = SayfaOlustur("Merkez", "Sorunlar", "Öğretmenlerin \"Sorun bildir\" ile gönderdikleri", out var sbas);
            sayfaLisans = SayfaOlustur("Merkez", "Lisanslar", "Windows ve Office lisans durumu", out var lbas);
            sayfaSaglik = SayfaOlustur("Merkez", "Sağlık", "Teşhis özeti ve toplu bakım", out var hbas);
            sayfaRapor = SayfaOlustur("Merkez", "Raporlar", "ÇÖZGER ve RAM raporları, ad soyadla klasörlenmiş", out var rbas);
            sayfaPolis = SayfaOlustur("Merkez", "Polis Vakfı", "Hangi evrak eksik, hangi öğrencinin bordrosu gerekli", out var pvbas);

            Controls.Add(sayfaPc); Controls.Add(sayfaDuyuru); Controls.Add(sayfaKayit);
            Controls.Add(sayfaYazici); Controls.Add(sayfaAg); Controls.Add(sayfaSorun); Controls.Add(sayfaLisans); Controls.Add(sayfaSaglik); Controls.Add(sayfaRapor); Controls.Add(sayfaPolis);
            Controls.Add(arac); Controls.Add(yan);
            Controls.Add(tost); tost.BringToFront();
            // Boş yerden tutup taşıma, çift tıklayınca büyütme (başlık çubuğu yerine)
            foreach (var c in new Control[] { yan, arac, logo, ad, ad2 }) TasimaEkle(c);

            menuPc.Click += (s, e) => SayfaGoster(0);
            menuDuyuru.Click += (s, e) => SayfaGoster(1);
            menuKayit.Click += (s, e) => SayfaGoster(2);
            menuYazici.Click += (s, e) => SayfaGoster(3);
            menuAg.Click += (s, e) => SayfaGoster(4);
            menuSorun.Click += (s, e) => SayfaGoster(5);
            menuLisans.Click += (s, e) => SayfaGoster(6);
            menuSaglik.Click += (s, e) => SayfaGoster(7);
            menuRapor.Click += (s, e) => SayfaGoster(8);
            menuPolis.Click += (s, e) => SayfaGoster(9);
            menuEvde.Click += (s, e) => SayfaGoster(10);
            menuPaylas.Click += (s, e) => PaylasAc();
            menuIs.Click += (s, e) => Guvenli(() => { if (!Yetki()) return; using (var f = new IslerForm(IsPcleri())) f.ShowDialog(this); IsKontrol(); });
            menuNot.Click += (s, e) => Guvenli(() => NotlarForm.Baslat(""));
            menuGuncelle.Click += (s, e) => Guvenli(Guncellemeler);
            menuAyar.Click += (s, e) => Guvenli(AyarlariAc);

            OzellikleriUygula();

            // ------------------------------------------------ Saatin yanındaki simge
            tepsi = new NotifyIcon { Icon = Icon, Text = "Sem Ajan" };
            Disposed += (s, e) => tepsi.Dispose();
            tepsi.MouseUp += (s, e) =>
            {
                if (e.Button == MouseButtons.Left) Guvenli(TepsiPaneli);
                else if (e.Button == MouseButtons.Right)
                    YonetimTepsiMenusu().ImlecteGoster(this);
            };
            tepsi.BalloonTipClicked += (s, e) => Guvenli(PaneliAc);

            yenile = new System.Windows.Forms.Timer { Interval = 10000 };
            yenile.Tick += (s, e) => { Yenile(); SurumDenetle(); IsKontrol(); };
            onizlemeZaman = new System.Windows.Forms.Timer { Interval = 20000 };
            onizlemeZaman.Tick += (s, e) => OnizlemeYenile();

            Load += (s, e) =>
            {
                KoseleriAyarla();
                if (tepsiModu) return;
                if (!Giris()) { Cik(); return; }
                Basla();
            };
            if (tepsiModu) { CreateHandle(); BeginInvoke((Action)TepsideBasla); }

            if (onizleme) return;
            TepsiSimgesi.Goster(tepsi, Cik);

            // Güncellemeden sonra yeni sürümle açılan ekran tarafı "yeni sürüm var" sinyali verir: zamanlayıcıyı beklemeden geç.
            new Thread(() =>
            {
                try
                {
                    using (var ys = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\SemYeniSurum"))
                        while (ys.WaitOne())
                        {
                            PanelKaydi("sinyal geldi");
                            // Sinyal, dosya yerine konmadan biraz önce gelebilir: 2 dakika boyunca 3 saniyede bir bakılır
                            for (int i = 0; i < 40 && !IsDisposed; i++)
                            {
                                BeginInvoke((Action)(() => { sonSurumDenetimi = DateTime.MinValue; SurumDenetle(); }));
                                Thread.Sleep(3000);
                                if (yeniSurumGoruldu != null) break;
                            }
                        }
                }
                catch (Exception ex) { PanelKaydi("sinyal dinlenemedi: " + ex.Message); }
            }) { IsBackground = true }.Start();

            if (gosterSinyali != null)
                new Thread(() =>
                {
                    try { while (gosterSinyali.WaitOne()) BeginInvoke((Action)(() => Guvenli(PaneliAc))); } catch { }
                }) { IsBackground = true }.Start();
        }

        /// <summary>Sayfa paneli kurar. Başlık ve alt yazı araç çubuğunda görünür; bas: sayfanın araç çubuğundaki kendi düğmeleri (sağdan sola dizilir).</summary>
        Panel SayfaOlustur(string ust, string baslik, string alt, out Panel bas)
        {
            var sayfa = new Panel { Dock = DockStyle.Fill, BackColor = Renk.Zemin, Padding = Tema.Pd(16, 12, 16, 12), Visible = false };
            bas = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Color.Transparent, Visible = false, Margin = Padding.Empty, Padding = Padding.Empty };
            arac.Controls.Add(bas);
            sayfaBilgi[sayfa] = (baslik, alt, bas);
            return sayfa;
        }

        // ------------------------------------------------------------------ Açılış, saatin yanında çalışma
        protected override void SetVisibleCore(bool value)
        {
            if (!gorunurIzin) { value = false; if (!IsHandleCreated) CreateHandle(); }
            base.SetVisibleCore(value);
        }

        void TepsideBasla()
        {
            // ajan.ini kullanıcıya kapalı: anahtar ilk girişte bu kullanıcı için saklanır; yoksa bir kez şifre sorulur
            var anahtar = AjanAyar.PanelAnahtari();
            if (anahtar == null) { if (!Giris()) { Cik(); return; } anahtar = Baglanti.Anahtar; }
            Baglanti.Anahtar = anahtar; // durum için; işlem yapmadan önce şifre sorulur
            Basla();
            // Güncelleme sonrası yeniden açılış: pencere açıktıysa şifre sormadan geri gelsin
            if (acJetonu != "" && JetonGecerli(acJetonu))
            {
                oturumAcik = true; PaneliAc();
                if (Environment.GetCommandLineArgs().Any(a => a.Equals("/kucuk", StringComparison.OrdinalIgnoreCase))) WindowState = FormWindowState.Minimized;
                Tost("Sem Ajan " + Sabitler.Surum + " sürümüne geçildi.");
            }
        }

        static string JetonDosyasi => Path.Combine(Depo.Klasor, "yeniden.jeton");

        /// <summary>Dosyada jetonun kendisi değil özeti durur: dosyayı okuyan biri jetonu kullanamaz.</summary>
        static string JetonOzeti(string jeton)
        {
            using (var h = System.Security.Cryptography.SHA256.Create())
                return Convert.ToBase64String(h.ComputeHash(System.Text.Encoding.UTF8.GetBytes("sem-jeton:" + jeton)));
        }

        static bool JetonGecerli(string jeton)
        {
            try
            {
                if (!File.Exists(JetonDosyasi)) return false;
                bool taze = (DateTime.Now - File.GetLastWriteTime(JetonDosyasi)).TotalSeconds < 90;
                bool esit = File.ReadAllText(JetonDosyasi).Trim() == JetonOzeti(jeton);
                File.Delete(JetonDosyasi); // tek kullanımlık
                return taze && esit;
            }
            catch { return false; }
        }

        DateTime? yenidenBaslat;

        /// <summary>Yeni sürüme geçer: kendini yeni Sem.exe ile yeniden açar; pencere açıksa ve oturum açıksa şifre sorulmadan geri gelir.</summary>
        void YeniSurumeGec(bool pencereAcik)
        {
            var arg = "/yonetim /tepsi /yeniden";
            if (pencereAcik && oturumAcik)
            {
                var jeton = Guid.NewGuid().ToString("N");
                try { File.WriteAllText(JetonDosyasi, JetonOzeti(jeton)); arg += " /ac:" + jeton; } catch { }
            }
            else if (pencereAcik) arg = "/yonetim /yeniden";
            if (pencereAcik && WindowState == FormWindowState.Minimized) arg += " /kucuk";
            PanelKaydi("yeni sürümle açılıyor: " + System.Text.RegularExpressions.Regex.Replace(arg, "/ac:\\S+", "/ac:…"));
            Process.Start(new ProcessStartInfo(AjanAyar.KurulumExe, arg) { UseShellExecute = false });
            Cik();
        }

        void Basla()
        {
            if (basladi) return;
            basladi = true; PcBilgi.IlkTarama = true;
            PanelKaydi("panel başladı: " + Environment.CommandLine);
            // Panel kapalıyken (saatin yanında) güncellendiyse kendiliğinden yeni sürüme geçer; bunu açıkça söyle
            try
            {
                var f = Path.Combine(Depo.Klasor, "surum.txt");
                var eski = File.Exists(f) ? File.ReadAllText(f).Trim() : "";
                if (eski != Sabitler.Surum)
                {
                    Directory.CreateDirectory(Depo.Klasor); File.WriteAllText(f, Sabitler.Surum);
                    if (eski != "" && acJetonu == "") BeginInvoke((Action)(() => Tost("Sem Ajan " + Sabitler.Surum + " sürümüne güncellendi.")));
                }
            }
            catch { }
            ListeyiCiz(); SecimGuncelle(); Yenile(); yenile.Start(); onizlemeZaman.Start(); BostaKilitKur();
            try { SorunRozeti(); } catch { }
            try { SaglikTaramasiKur(); } catch { }
            try { OzellikZamaniKur(); } catch { }
            try { PvYedek.Olay = (m, t) => Kaydet(m, t); PvYedek.Baslat(() => PolisVakfiForm.KokKlasor()); } catch { }
            Task.Run(() =>
            {
                try { var s2 = Guncelleme.SonSurum(); if (s2.YeniMi) BeginInvoke((Action)(() => { menuGuncelle.Rozet = "Yeni"; menuGuncelle.Invalidate(); Tost("Yeni sürüm hazır: " + s2.Numara + ". Yan menüden \"Güncellemeler\"e tıklayın."); })); }
                catch { }
            });
        }

        // ------------------------------------------------------------------ Boşta kilit
        // Panel açıkken bilgisayar 15 dakika kullanılmazsa ya da Windows kilitlenirse oturum kapanır: pencere gizlenir,
        // tekrar açınca şifre sorulur. Başka bir Sem penceresi (uzak masaüstü, dosya aktarımı vb.) açıkken kilitlenmez.
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetLastInputInfo(ref SonGirdi g);
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct SonGirdi { public uint Boy; public uint Zaman; }
        const int BostaKilitDakika = 15;
        bool kilitli;
        System.Windows.Forms.Timer bostaZaman;

        static double BostaDakika()
        {
            var g = new SonGirdi { Boy = 8 };
            if (!GetLastInputInfo(ref g)) return 0;
            return unchecked((uint)Environment.TickCount - g.Zaman) / 60000.0;
        }

        void BostaKilitKur()
        {
            if (bostaZaman != null) return;
            bostaZaman = new System.Windows.Forms.Timer { Interval = 30000 };
            bostaZaman.Tick += (s, e) => { if (oturumAcik && BostaDakika() >= BostaKilitDakika) OturumuKilitle("boşta kaldı"); };
            bostaZaman.Start();
            Microsoft.Win32.SystemEvents.SessionSwitch += WindowsKilitlendi;
            Disposed += (s, e) => { Microsoft.Win32.SystemEvents.SessionSwitch -= WindowsKilitlendi; bostaZaman.Dispose(); };
        }

        void WindowsKilitlendi(object s, Microsoft.Win32.SessionSwitchEventArgs e)
        {
            if (e.Reason != Microsoft.Win32.SessionSwitchReason.SessionLock) return;
            try { BeginInvoke((Action)(() => { if (oturumAcik) OturumuKilitle("Windows kilitlendi"); })); } catch { }
        }

        void OturumuKilitle(string neden)
        {
            if (cikiliyor) return;
            foreach (Form f in Application.OpenForms) if (f != this && f.Visible) return;
            oturumAcik = false; kilitli = true;
            if (Visible) Hide();
            try { PanelKaydi("oturum kilitlendi (" + neden + ")"); } catch { }
        }

        /// <summary>Şifre oturumda bir kez sorulur; boşta kalınca ya da Windows kilitlenince yeniden sorulur.</summary>
        bool Yetki()
        {
            if (oturumAcik) return true;
            return Giris();
        }

        void PaneliAc()
        {
            if (!Yetki()) return;
            gorunurIzin = true;
            if (!Visible) Show();
            PerdeyiAc();
            if (WindowState == FormWindowState.Minimized) ShowWindow(Handle, 9); // SW_RESTORE: tam ekrandan küçültüldüyse tam ekrana döner
            Activate(); BringToFront();
            Basla();
            ListeyiCiz(); OnizlemeYenile();
        }

        void Cik()
        {
            cikiliyor = true;
            Application.Exit();
        }

        // ------------------------------------------------------------------ Kenarlıksız pencere
        int Kenar => Tema.S(5);
        PencereDugmeleri pencereDugmeleri;
        bool dwmYuvarlak;
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ReleaseCapture();
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);

        void TasimaEkle(Control c)
        {
            c.MouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Left || Environment.OSVersion.Platform != PlatformID.Win32NT) return;
                if (e.Clicks == 2) { PencereDugmeleri.BuyutKucult(this); return; }
                ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); // WM_NCLBUTTONDOWN, HTCAPTION
            };
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.Style |= 0x00020000 | 0x00010000 | 0x00080000; // WS_MINIMIZEBOX | WS_MAXIMIZEBOX | WS_SYSMENU: görev çubuğundan küçültme
                // WS_THICKFRAME: Windows ancak "boyutlandırılabilir" pencerede kenardan boyutlandırmayı başlatır.
                // Görünen çerçeve WM_NCCALCSIZE ile kaldırılır; pencere yine kenarlıksız görünür.
                cp.Style |= 0x00040000;
                // CS_DROPSHADOW kullanılmaz: kalın çerçeveli pencerede sağda ve altta sert gri bir şerit bırakıyordu
                return cp;
            }
        }

        bool golgeVerildi;

        void KoseleriAyarla()
        {
            if (!IsHandleCreated) return;
            if (!dwmYuvarlak) dwmYuvarlak = Tema.KoseleriYuvarla(Handle); // Windows 11: sistemin yumuşak köşesi
            if (!golgeVerildi) golgeVerildi = Tema.YumusakGolge(Handle); // pencerenin etrafında hafif gölge (Osman 1.9.10)
            bool tam = WindowState == FormWindowState.Maximized;
            // Kenar payı yok: boyutlandırma KenarFiltresi ile içerik üstünden de çalışır. Windows 10'da yalnız 1 piksellik kenar çizgisi.
            var pd = new Padding(tam || dwmYuvarlak ? 0 : 1);
            if (Padding != pd) Padding = pd;
            UstDugmeleriDiz();
            if (dwmYuvarlak) return;
            // Windows 10: sahte yuvarlatma yok, pencere düz köşeli
            if (Region != null) { var eski = Region; Region = null; eski.Dispose(); }
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); if (!gosterildi && Renk.KoyuMu) perdeli = Tema.Perdele(Handle, true); if (!Tema.Mono) GorevCubugu.PencereyiTanit(Handle); MaximizedBounds = Screen.FromHandle(Handle).WorkingArea; KoseleriAyarla(); }
        protected override void OnHandleDestroyed(EventArgs e) { if (!Tema.Mono) GorevCubugu.PencereyiBirak(Handle); base.OnHandleDestroyed(e); }
        // Koyu görünümde pencere ilk çizim bitince ortaya çıkar: Windows yeni pencereyi çizilene kadar beyaz gösteriyordu
        bool perdeli, gosterildi;
        void PerdeyiAc()
        {
            gosterildi = true; if (!perdeli) return;
            RedrawWindow(Handle, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0004 | 0x0080 | 0x0100 | 0x0400); // INVALIDATE|ERASE|ALLCHILDREN|UPDATENOW|FRAME
            perdeli = false; Tema.Perdele(Handle, false);
        }
        protected override void OnShown(EventArgs e) { try { base.OnShown(e); } finally { PerdeyiAc(); } }
        bool boyutlaniyor;
        IEnumerable<Control> BoyutPanelleri() => new Control[] { yan, sayfaPc, sayfaDuyuru, sayfaKayit, sayfaYazici, sayfaAg, sayfaSorun, sayfaLisans, sayfaSaglik, sayfaRapor, sayfaPolis, izgara }.Where(c => c != null);
        bool Gorunur => Visible && WindowState != FormWindowState.Minimized;
        FormWindowState oncekiDurum = FormWindowState.Normal;
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e); KoseleriAyarla();
            // Simge durumundan dönünce gizliyken atlanan çizim yapılır
            if (oncekiDurum == FormWindowState.Minimized && WindowState != FormWindowState.Minimized && basladi) { ListeyiCiz(); if (sayfaDuyuru.Visible) DuyurulariCiz(); }
            oncekiDurum = WindowState;
        }
        protected override void OnLocationChanged(EventArgs e) { base.OnLocationChanged(e); if (IsHandleCreated) MaximizedBounds = Screen.FromControl(this).WorkingArea; }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Padding.Left == 0) return;
            var g = e.Graphics;
            // Kenar payı: yan menünün yanı yan menü renginde, gerisi zemin renginde, kesintisiz görünsün
            Cam.Yan(g, new Rectangle(0, 0, yan.Right, Height));
            Tema.Kaliteli(g);
            if (dwmYuvarlak) return; // Windows 11 kenarı kendi çizer
            Tema.PencereKenari(g, ClientSize, false);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr h, IntPtr r, IntPtr rgn, uint flags);

        protected override void WndProc(ref Message m)
        {
            // Boyut değişince (büyüt, küçült, sürükleyerek boyutlandır, kenara yasla) önce bütün yerleşim yapılır,
            // çizim kapalı tutulur; sonra pencere tek seferde çizilir. Böylece parça parça, sonradan çizilme görünmez.
            if (m.Msg == 0x47 && m.LParam != IntPtr.Zero && !Tema.Mono && IsHandleCreated && Visible && WindowState != FormWindowState.Minimized
                && (System.Runtime.InteropServices.Marshal.ReadInt32(m.LParam, IntPtr.Size * 2 + 16) & 0x1) == 0) // WM_WINDOWPOSCHANGED, SWP_NOSIZE yok
            {
                SendMessage(Handle, 0x0B, IntPtr.Zero, IntPtr.Zero); // WM_SETREDRAW kapalı
                try { base.WndProc(ref m); }
                finally
                {
                    SendMessage(Handle, 0x0B, (IntPtr)1, IntPtr.Zero);
                    RedrawWindow(Handle, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0004 | 0x0080 | 0x0100 | 0x0400); // INVALIDATE|ERASE|ALLCHILDREN|UPDATENOW|FRAME
                }
                return;
            }
            // WM_NCCALCSIZE: Windows'un çerçeve hesabı HİÇ çalıştırılmaz (base çağrılırsa iç alanı kalın çerçeve kadar daraltır ve
            // üstte/yanda o çerçeve görünür). İç alan = pencerenin tamamı; büyütülünce MaximizedBounds çalışma alanına sığdırır.
            if (m.Msg == 0x83 && m.WParam != IntPtr.Zero && !Tema.Mono) { m.Result = IntPtr.Zero; return; }
            if (!Tema.Mono)
            {
                // İç alan pencerenin tamamı olduğundan Windows'un başlık çubuğunu çizmesine izin verilmez; yoksa etkinleşince,
                // başlık ya da simge değişince eski tip başlık çubuğu pencerenin üstüne çizilir.
                if (m.Msg == 0x85 || m.Msg == 0xAE || m.Msg == 0xAF) { m.Result = IntPtr.Zero; return; } // WM_NCPAINT, WM_NCUAHDRAWCAPTION, WM_NCUAHDRAWFRAME
                if (m.Msg == 0x86) { m.LParam = (IntPtr)(-1); base.WndProc(ref m); m.Result = (IntPtr)1; return; } // WM_NCACTIVATE: yeniden çizmeden
                if ((m.Msg == 0x0C || m.Msg == 0x80) && IsHandleCreated) // WM_SETTEXT, WM_SETICON: çizim için görünmez sayılır
                {
                    int st = GetWindowLong(Handle, -16);
                    SetWindowLong(Handle, -16, st & ~0x10000000);
                    try { base.WndProc(ref m); } finally { SetWindowLong(Handle, -16, st); }
                    return;
                }
            }
            base.WndProc(ref m);
            if (m.Msg == 0x84) // WM_NCHITTEST: kenardan boyutlandırma
            {
                long lp = m.LParam.ToInt64();
                var p = new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF));
                m.Result = (IntPtr)Tema.KenarBul(this, p, m.Result.ToInt32(), Kenar);
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindow(IntPtr pencere, int komut);
        /// <summary>Tepsi menüsünden çıkış: panel kapalıyken nelerin duracağını söyler.</summary>
        void CikSor()
        {
            if (MK.Sor(Visible ? this : null, "Sem Ajan'dan çıkılsın mı?", "Yönetici paneli kapanır. Yeniden açılana kadar sabah durumu, akşam bakımı, gece yedeği ve tekrarlayan duyurular çalışmaz. Bilgisayarların otomatik kapanması sürer.", "Çık") == true) Cik();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!cikiliyor && (e.CloseReason == CloseReason.UserClosing || e.CloseReason == CloseReason.None || e.CloseReason == CloseReason.TaskManagerClosing))
            {
                // Kapat düğmesi ve Alt+Q (dışarıdan gelen WM_CLOSE; WinForms bunu "TaskManagerClosing" sayar) pencereyi gizler; Sem Ajan saatin yanında çalışmaya devam eder.
                e.Cancel = true; Hide();
                return;
            }
            base.OnFormClosing(e);
        }

        /// <summary>Sem Paylaş penceresi (kurulu Sem.exe açar; saatin yanındaki menüyle aynı yol).</summary>
        void PaylasAc()
        {
            if (onizlemeModu) return;
            try { Process.Start(AjanAyar.KurulumExe, "/paylas"); }
            catch { if (Visible) Tost("Sem Paylaş açılamadı. Bu bilgisayarda Sem Ajan kurulu olmalı."); }
        }

        /// <summary>Üst çubuktaki "…" menüsü: listeyle ve bilgisayarların tamamıyla ilgili seyrek işler.</summary>
        internal AcilirMenu ListeMenusu()
        {
            bool hepsi = AramadakiKartlar().Count > 0 && AramadakiKartlar().All(k => k.Secili);
            return new AcilirMenu()
                .Ekle("Yenile", Ik.Yenile, () => { Yenile(); OnizlemeYenile(); }, false, "F5")
                .Ekle(hepsi ? "Seçimi kaldır" : "Tümünü seç", Ik.HepsiniSec, TumunuSec, false, hepsi ? "Esc" : "Ctrl A")
                .Ayrac()
                .Ekle("Dosya bul…", Ik.Ara, () => Guvenli(DosyaBul))
                .Ekle("Bilgisayar ekle…", Ik.Ekle, () => Guvenli(BilgisayarEkle))
                .Ekle("Grupları düzenle…", Ik.Etiket, () => Guvenli(GruplariDuzenle))
                .Ekle("Şifre değiştir…", Ik.Kilit, () => Guvenli(SifreDegistir));
        }

        void SecimiKaldir()
        {
            secimDegisiyor = true;
            try { foreach (var k in kartlar.Values) k.Secili = false; } finally { secimDegisiyor = false; }
            SecimGuncelle();
        }

        // Kısayollar: Ctrl+F / Ctrl+K ara, F5 yenile, Esc seçimi kaldır
        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            if (PcSayfasi)
            {
                if (k == (Keys.Control | Keys.F) || k == (Keys.Control | Keys.K)) { araKutu.Focus(); araKutu.Kutu.SelectAll(); return true; }
                if (k == Keys.F5) { Yenile(); OnizlemeYenile(); return true; }
                if (k == Keys.Escape && !araKutu.Kutu.Focused && !(ActiveControl is TextBox) && kartlar.Values.Any(x => x.Secili)) { SecimiKaldir(); return true; }
            }
            else if (aktifSayfa == sayfaRapor && sayfaRapor.Controls.Cast<Control>().SelectMany(c => c.Controls.Cast<Control>()).OfType<RaporlarForm>().FirstOrDefault() is RaporlarForm rf && rf.Gorunum.AraKisayolu(k)) return true;
            else if (aktifSayfa == sayfaPolis && PolisSayfasi is PolisVakfiForm pf && pf.Kisayol(k)) return true;
            return base.ProcessCmdKey(ref m, k);
        }

        internal AcilirMenu YonetimTepsiMenusu() =>
            new AcilirMenu().Ekle("Paneli aç", Ik.Ac, () => Guvenli(PaneliAc))
                .Ekle("Yeni not", Ik.Ekle, () => Guvenli(NotlarForm.YeniNot)).Ekle("Notlar", Ik.Not, () => Guvenli(() => NotlarForm.Baslat("")))
                .Ekle("Sabah durumu", Ik.Gunes, () => Guvenli(() => SabahKarti(true)))
                .Ekle(ToplantiAcik ? "Toplantı modunu bitir (" + ToplantiSaati + ")" : "Toplantı modu…", Ik.Duraklat, () => Guvenli(ToplantiDegistir))
                .Ekle("Dosya gönder…", Ik.Paylas, PaylasAc)
                .Ekle("Sem Dosyalar klasörü", Ik.Klasor, () => { try { Process.Start("explorer.exe", "\"" + Sem.Ajan.Klasorler.Kok + "\""); } catch { } })
                .Ekle("Gelenler", Ik.Indir, Sem.Ajan.Gelenler.Ac)
                .Ayrac().Ekle("Sem Ajan'dan çık…", Ik.Kapat, CikSor);

        void TepsiPaneli() => TepsiPaneliOlustur().Show();

        TepsiPanel TepsiPaneliOlustur()
        {
            List<Pc> kopya; lock (pcKilit) kopya = pcler.ToList();
            int acik = kopya.Count(p => p.Acik);
            int rapor; int.TryParse(menuRapor.Rozet, out rapor);
            return new TepsiPanel(acik, kopya.Count, bugunKapanma, rapor,
                () => Guvenli(() => { if (!Yetki()) return; var h = AcikHedefler(); if (h.Count == 0) Tost("Açık bilgisayar yok."); else DuyuruGonder(h); }),
                () => Guvenli(() => { if (!Yetki()) return; BugunKapanmasin(AcikHedefler(true), true); }),
                () => Guvenli(() => { if (!Yetki()) return; var h = AcikHedefler(); if (h.Count == 0) Tost("Kilitlenecek açık bilgisayar yok."); else if (SurenIslem("Kilitle")) Uygula("Hepsini kilitle", h, p => new Mesaj("KILITLE"), bitti: () => SurenBitti("Kilitle")); }),
                () => Guvenli(() => { PaneliAc(); SayfaGoster(8); }),
                () => Guvenli(PaneliAc), () => Guvenli(NotlarForm.YeniNot));
        }

        /// <summary>Açık olan bilgisayarlar; istenirse bu bilgisayar da dahil.</summary>
        List<Pc> AcikHedefler(bool buDahil = false)
        {
            List<Pc> tum; lock (pcKilit) tum = pcler.Where(p => buDahil || !p.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)).ToList();
            return HedefKaydet(tum.Where(p => p.Acik).ToList(), tum.Where(p => !p.Acik).ToList());
        }

        DateTime sonSurumDenetimi = DateTime.MinValue;
        DateTime? yeniSurumGoruldu;
        string engelKaydi = "";
        bool gecisHatasiKaydedildi;
        KartPanel surumKarti;

        /// <summary>Yapılacaklar kartı: bilgisayarda işaretlenenleri listeye işler, o bilgisayara seçilen işleri gönderir (değiştiyse).</summary>
        void IsKartEsitle(Pc p, Mesaj d)
        {
            if (!d.Alan.ContainsKey("is_kart") || !IslerDeposu.Var) return; // eski sürüm ya da Yapılacaklar hiç kullanılmamış
            bool bu = p.Ip == "127.0.0.1" || p.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase);
            try
            {
                var isaret = d["is_yapilan"].Split(';').Where(x => Sem.Mantik.IsMantik.IsaretOku(x) != null).ToList();
                var biten = new List<string>();
                if (isaret.Count > 0)
                    IslerDeposu.Degistir(l =>
                    {
                        foreach (var x in isaret)
                        {
                            var i = Sem.Mantik.IsMantik.IsaretOku(x).Value;
                            if (Sem.Mantik.IsMantik.YapildiGun(l, i.Id, i.Gun, DateTime.Today)) biten.Add(l.First(k => k.Id == i.Id).Ad);
                        }
                    });
                foreach (var ad in biten) Kaydet(p.Baslik + ": \"" + ad + "\" yapıldı işaretlendi", 1);
                var satirlar = bu ? new List<string>() : Sem.Mantik.IsMantik.KartSatirlari(IslerDeposu.OkuKesin(), p.Ad);
                // Damgada panelin bilgisayarı da yazar: iş göndermeyen ikinci bir panel, öbürünün gönderdiği kartı kaldırmaz
                string on = Environment.MachineName + ":", damga = satirlar.Count == 0 ? "" : on + Sifreleme.Ozet(string.Join("\n", satirlar));
                if (isaret.Count == 0 && (damga == d["is_kart"] || damga == "" && !d["is_kart"].StartsWith(on, StringComparison.OrdinalIgnoreCase))) return;
                var m = new Mesaj("IS_KART") { Veri = System.Text.Encoding.UTF8.GetBytes(string.Join("\n", satirlar)) };
                m["damga"] = damga; m["onay"] = string.Join(";", isaret);
                try { Baglanti.Gonder(p.Ip, m, 3000); } catch { }
            }
            catch (IOException) { } // liste o an kullanılıyor ya da bilgisayar kapandı: bir sonraki yenilemede
        }

        /// <summary>Notlar: o bilgisayar için seçilen notları gönderir (değiştiyse) ve ulaştığını yazar. Bilgisayarların kendi notları panele gelmez.</summary>
        void NotKartEsitle(Pc p, Mesaj d)
        {
            if (!d.Alan.ContainsKey("not_kart") || !Sem.Mantik.NotDeposu.Var) return; // eski sürüm ya da hiç not yok
            if (p.Ip == "127.0.0.1" || p.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)) return;
            try
            {
                var hepsi = Sem.Mantik.NotDeposu.HepsiBellekten(); if (hepsi == null) return; // okunamayan var: eksik listeyle gönderilmiş notlar geri çekilmesin
                var l = hepsi.Where(n => n.Silinme == null && n.Pcler.Contains(p.Ad, StringComparer.OrdinalIgnoreCase)).ToList();
                // Yazmaya devam ederken yarım cümleler gitmesin
                if (l.Any(n => Math.Abs((DateTime.UtcNow - n.Degisme).TotalSeconds) < 15)) return;
                var satirlar = Sem.Mantik.NotMantik.GonderSatirlari(l, p.Ad);
                string ben = Environment.MachineName, ozet = satirlar.Count == 0 ? "" : Sifreleme.Ozet(string.Join("\n", satirlar));
                if (ozet != Sem.Mantik.NotMantik.GelenOzeti(d["not_kart"], ben))
                {
                    var m = new Mesaj("NOT_KART") { Veri = System.Text.Encoding.UTF8.GetBytes(string.Join("\n", satirlar)) }; m["gonderen"] = ben; m["ozet"] = ozet;
                    try { if (!Baglanti.Gonder(p.Ip, m, 3000).Tamam) return; } catch { return; }
                }
                Sem.Mantik.NotDeposu.TeslimYaz(p.Ad, l);
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { } // bir sonraki yenilemede
        }

        List<(string Ad, string Baslik)> IsPcleri()
        {
            lock (pcKilit) return pcler.Where(p => p.Ip != "127.0.0.1" && !p.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)).OrderBy(p => Gruplar.Sira(p.Grup)).ThenBy(p => p.Baslik).Select(p => (p.Ad, p.Baslik)).ToList();
        }

        DateTime sonIsKontrol;
        /// <summary>Yapılacaklar: menüdeki sayı; kart kapalıysa günde bir kez köşede hatırlatma.</summary>
        void IsKontrol()
        {
            try
            {
                if (!IslerDeposu.Var) return;
                var l = Sem.Mantik.IsMantik.Yaklasanlar(IslerDeposu.Oku(), DateTime.Today);
                var rz = l.Count > 0 ? l.Count.ToString() : "";
                if (menuIs.Rozet != rz) { menuIs.Rozet = rz; menuIs.Invalidate(); }
                var bugun = DateTime.Today.ToString("yyyy-MM-dd");
                if (l.Count == 0 || IslerDeposu.Kart().Acik || ayarlar.IsBildirim == bugun || DateTime.Now.Hour < 8) return;
                ayarlar.IsBildirim = bugun; ayarlar.Yaz();
                var metin = string.Join(", ", l.Take(3).Select(x => x.Is.Ad + " (" + Sem.Mantik.IsMantik.Kalan(x.Gun, DateTime.Today) + ")")) + (l.Count > 3 ? " ve " + (l.Count - 3) + " iş daha" : "");
                new Sem.Ajan.BildirimForm("Yapılacaklar", metin, Ik.Takvim, Renk.Turuncu, () => Guvenli(() => { if (!Yetki()) return; PaneliAc(); using (var f = new IslerForm(IsPcleri())) f.ShowDialog(this); IsKontrol(); })).Show();
            }
            catch (Exception e) { if ((DateTime.Now - sonIsKontrol).TotalHours > 1) { sonIsKontrol = DateTime.Now; Kaydet("Yapılacaklar okunamadı: " + e.Message, 2); } }
        }

        /// <summary>Bilgisayar güncellenince (Program Files'taki Sem.exe yenilenince) panel kendini yeni sürümle açar.
        /// Geçemezse "Yeni sürüm hazır" kartı çıkar, tek tıkla yeniden açılır.</summary>
        void SurumDenetle()
        {
            if ((DateTime.Now - sonSurumDenetimi).TotalSeconds < 9) return;
            sonSurumDenetimi = DateTime.Now;
            string yeni = "";
            try
            {
                if (!File.Exists(AjanAyar.KurulumExe)) { PanelKaydi("exe yok: " + AjanAyar.KurulumExe); return; }
                var v = Kurulum.KurulumSurumBilgisi(); if (v == null) return;
                PanelKaydi("denetim: " + v.ProductName + " " + v.FileMajorPart + "." + v.FileMinorPart + "." + v.FileBuildPart + ", bu " + Sabitler.Surum + ", görünür " + Visible);
                if (v.ProductName != "Sem Ajan" || new Version(v.FileMajorPart, v.FileMinorPart, v.FileBuildPart) <= Version.Parse(Sabitler.Surum)) return;
                yeni = v.FileMajorPart + "." + v.FileMinorPart + "." + v.FileBuildPart;
                if (!Visible) { PanelKaydi("gizli, yeni sürümle açılıyor"); YeniSurumeGec(false); return; }
                // Panel o an kullanılmıyorsa (küçültülmüş ya da başka programdaysa, açık bir pencere yoksa) sessizce yeni sürümle aynı hâlde yeniden açılır
                if ((WindowState == FormWindowState.Minimized || Form.ActiveForm == null) && !Application.OpenForms.Cast<Form>().Any(f => f != this && f.Visible))
                { PanelKaydi("kullanılmıyor, yeni sürümle yeniden açılıyor"); YeniSurumeGec(true); return; }
                if (yeniSurumGoruldu == null) { yeniSurumGoruldu = DateTime.Now; Kaydet("Yeni sürüm kuruldu: " + yeni + "."); PanelKaydi("yeni sürüm kartı"); }
                // Açık panelde hemen "Yeniden aç" kartı: tek tıkla yeni sürüme geçilir
                SurumKartiGoster(yeni);
                return;
            }
            catch (Exception ex)
            {
                PanelKaydi("hata: " + ex);
                if (!gecisHatasiKaydedildi) { gecisHatasiKaydedildi = true; Kaydet("Yeni sürüme geçilemedi: " + ex.Message, 2); }
            }
        }

        string sonPanelKaydi = "";

        /// <summary>Sürüm geçişi teşhisi için %LocalAppData%\Sem\panel.log (aynı satır tekrar yazılmaz, 200 KB'ı geçince sıfırlanır).</summary>
        void PanelKaydi(string s)
        {
            try
            {
                lock (JetonKilit)
                {
                    if (s == sonPanelKaydi) return;
                    sonPanelKaydi = s;
                    var f = Path.Combine(Depo.Klasor, "panel.log");
                    if (File.Exists(f) && new FileInfo(f).Length > 200 * 1024) File.Delete(f);
                    File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  [" + Sabitler.Surum + " pid " + Process.GetCurrentProcess().Id + "] " + s + Environment.NewLine, System.Text.Encoding.UTF8);
                }
            }
            catch { }
        }
        static readonly object JetonKilit = new object();

        void SurumKartiGoster(string yeni)
        {
            if (surumKarti != null) { surumKarti.Visible = true; surumKarti.BringToFront(); Yerlestir(); return; }
            surumKarti = new KartPanel { Size = Tema.S(360, 104), Yaricap = Olcu.KartYaricap, BackColor = Renk.Zemin, Cizgisiz = true, Kirp = true };
            var b1 = Yazi.Etiket("Yeni sürüm hazır" + (yeni != "" ? " · " + yeni : ""), Tema.Pt.Govde, true, Renk.Yazi, false);
            b1.BackColor = Renk.Yuzey; b1.SetBounds(Tema.S(20), Tema.S(14), surumKarti.Width - Tema.S(40), Tema.S(20));
            var b2 = Yazi.Etiket("Panel yeniden açılınca yeni sürüm kullanılır.", Tema.Pt.Ikincil, false, Renk.Yazi2, false);
            b2.BackColor = Renk.Yuzey; b2.SetBounds(Tema.S(20), Tema.S(34), surumKarti.Width - Tema.S(40), Tema.S(18));
            var ac = new Buton("Yeniden aç", Ik.Yenile, ButonTuru.Birincil) { Height = Tema.S(Olcu.ButonKucuk) };
            ac.Location = new Point(Tema.S(20), Tema.S(60));
            ac.Click += (s, e) =>
            {
                try { YeniSurumeGec(true); }
                catch (Exception ex) { Kaydet("Yeniden açılamadı: " + ex.Message, 2); Tost("Yeniden açılamadı. Saatin yanındaki simgeden çıkıp Sem Ajan'ı yeniden açın."); }
            };
            surumKarti.Controls.AddRange(new Control[] { b1, b2, ac });
            Controls.Add(surumKarti); surumKarti.BringToFront();
            Yerlestir();
        }

        // ------------------------------------------------------------------ Görünüm
        void SayfaGoster(int i)
        {
            if (i == 1 && !ayarlar.Duyurular) i = 0;
            if (i == 3 && !ayarlar.Yazici) i = 0;
            bool evde = i == 10; if (evde) i = 9; // Polis Vakfı ve Evde Destek aynı sayfanın iki bölümüdür: aralarında geçince veriler yeniden okunmaz
            var sayfalar = new[] { sayfaPc, sayfaDuyuru, sayfaKayit, sayfaYazici, sayfaAg, sayfaSorun, sayfaLisans, sayfaSaglik, sayfaRapor, sayfaPolis };
            var menuler = new[] { menuPc, menuDuyuru, menuKayit, menuYazici, menuAg, menuSorun, menuLisans, menuSaglik, menuRapor, menuPolis };
            for (int k = 0; k < sayfalar.Length; k++)
            {
                // Merkez sayfaları her açılışta yeni verilerle kurulur; ayrılınca boşaltılır
                if (k >= 3 && k != i) SayfaIcerigi(sayfalar[k], null);
                sayfalar[k].Visible = k == i; menuler[k].Aktif = k == i;
            }
            menuPolis.Aktif = i == 9 && !evde; menuEvde.Aktif = evde;
            aktifSayfa = sayfalar[i];
            // Görünen sayfa en önde: Fill en son yerleşir, başlık şeridinin altına girmez
            aktifSayfa.BringToFront(); tost.BringToFront(); surumKarti?.BringToFront(); PerformLayout();
            UstDugmeleriDiz(); arac.Invalidate();
            if (i == 9 && PolisSayfasi is PolisVakfiForm acik) { acik.Bolum(evde); PolisUstu(acik); return; }
            if (i == 1) DuyurulariCiz();
            if (i == 2) { menuKayit.Rozet = ""; menuKayit.Invalidate(); }
            if (i >= 3) Guvenli(() =>
            {
                List<Pc> h; lock (pcKilit) h = pcler.ToList();
                ModernForm f;
                if (i == 3) f = new BaskiForm(h.Where(p => p.Acik).ToList(), Izleme.YoneticiBul(h)) { KuyrukTemizle = () => Guvenli(KuyruklariTemizle) };
                else if (i == 4) f = new AgForm(Izleme.YoneticiBul(h), h);
                else if (i == 5) f = new SorunlarForm { Degisti = SorunRozeti, Kaydet = (m, t) => Kaydet(m, t), PcBul = ad => { lock (pcKilit) return pcler.FirstOrDefault(p => p.Ad.Equals(ad, StringComparison.OrdinalIgnoreCase)); } };
                else if (i == 7) f = new SaglikForm(h, (s, t) => Kaydet(s, t), SaglikRozeti);
                else if (i == 8) f = new RaporlarForm(h, ayarlar, (s, t) => Kaydet(s, t));
                else if (i == 9) f = new PolisVakfiForm((s, t) => Kaydet(s, t), () => { lock (pcKilit) return pcler.ToList(); }, () => ayarlar.RaporPc, evde);
                else f = new LisansForm(h);
                SayfaIcerigi(sayfalar[i], f);
                if (f is RaporlarForm rf) { rf.PolisAc = ad => BeginInvoke((Action)(() => { SayfaGoster(9); PolisSayfasi?.Goster(ad); })); RaporUstu(rf); }
                if (f is IUstluSayfa us) SayfaUstu(sayfalar[i], us);
                if (f is PolisVakfiForm pf) { pf.BaslikDegisti += () => PolisBasligi(pf); pf.BolumIstendi += e => SayfaGoster(e ? 10 : 9); PolisUstu(pf); }
                if (i == 5) SorunRozeti();
            });
        }

        /// <summary>Merkez sayfasının düğmeleri üst şeritte, kısa özeti başlığın yanında durur; gövde sayfayı kenarına kadar doldurur.</summary>
        void SayfaUstu(Panel sayfa, IUstluSayfa f)
        {
            var (_, _, bas) = sayfaBilgi[sayfa];
            foreach (Control c in bas.Controls.Cast<Control>().ToList()) { bas.Controls.Remove(c); c.Dispose(); }
            foreach (var c in f.UstDenetimler) bas.Controls.Add(c);
            sayfa.Padding = Padding.Empty;
            void Yaz() { var (b, _, e) = sayfaBilgi[sayfa]; sayfaBilgi[sayfa] = (b, f.BaslikBilgi, e); if (aktifSayfa == sayfa) { UstDugmeleriDiz(); arac.Invalidate(); } }
            f.BaslikDegisti += Yaz; Yaz();
        }

        /// <summary>Raporlar sayfasının araması ve sayısı üst şeritte durur (Bilgisayarlar sayfasıyla aynı yerde).</summary>
        void RaporUstu(RaporlarForm f)
        {
            var g = f.Gorunum; var (_, _, bas) = sayfaBilgi[sayfaRapor];
            foreach (Control c in bas.Controls.Cast<Control>().ToList()) bas.Controls.Remove(c);
            bas.Controls.Add(g.AraKutusu);
            void Yaz() { var (b, _, e) = sayfaBilgi[sayfaRapor]; sayfaBilgi[sayfaRapor] = (b, g.BaslikBilgi != "" ? g.BaslikBilgi : "ÇÖZGER ve RAM raporları", e); if (aktifSayfa == sayfaRapor) arac.Invalidate(); }
            sayfaRapor.Padding = Padding.Empty; // liste ve ayrıntı paneli sayfayı kenarına kadar doldurur
            g.BaslikDegisti += Yaz; Yaz(); UstDugmeleriDiz();
        }

        PolisVakfiForm PolisSayfasi => sayfaPolis.Controls.Cast<Control>().SelectMany(c => c.Controls.Cast<Control>()).OfType<PolisVakfiForm>().FirstOrDefault();

        /// <summary>Polis Vakfı / Evde Destek: arama ve ekleme düğmeleri üst şeritte, başlık açık bölümün adı.</summary>
        void PolisUstu(PolisVakfiForm f)
        {
            var (_, _, bas) = sayfaBilgi[sayfaPolis];
            foreach (Control c in bas.Controls.Cast<Control>().ToList()) bas.Controls.Remove(c);
            foreach (var c in f.UstDenetimler) { c.Margin = new Padding(Tema.S(8), 0, 0, 0); bas.Controls.Add(c); }
            sayfaPolis.Padding = Padding.Empty;
            PolisBasligi(f); UstDugmeleriDiz();
        }
        void PolisBasligi(PolisVakfiForm f) { var (_, _, e) = sayfaBilgi[sayfaPolis]; sayfaBilgi[sayfaPolis] = (f.BolumAdi, f.BaslikBilgi, e); if (aktifSayfa == sayfaPolis) arac.Invalidate(); }

        /// <summary>Bir merkez sayfasının gövdesini değiştirir (eski pencere içeriği kapatılır).</summary>
        void SayfaIcerigi(Panel sayfa, ModernForm f)
        {
            foreach (var eski in sayfa.Controls.OfType<ModernForm>().ToList()) { sayfa.Controls.Remove(eski); eski.Close(); eski.Dispose(); }
            if (f == null) return;
            var govde = sayfa.Controls.OfType<Panel>().FirstOrDefault(c => c.Name == "govde");
            if (govde == null) { govde = new Panel { Name = "govde", Dock = DockStyle.Fill, BackColor = Renk.Zemin }; sayfa.Controls.Add(govde); govde.BringToFront(); }
            foreach (var eski in govde.Controls.OfType<ModernForm>().ToList()) { govde.Controls.Remove(eski); eski.Close(); eski.Dispose(); }
            f.Gom(govde);
        }

        void SaglikRozeti()
        {
            try
            {
                List<Pc> h; lock (pcKilit) h = pcler.ToList();
                int n = SaglikTarama.SorunluSayisi(h);
                menuSaglik.Rozet = n > 0 ? n.ToString() : ""; menuSaglik.RozetUyari = true; menuSaglik.Invalidate();
            }
            catch { }
        }

        // Açık bilgisayarlar 6 saatte bir sırayla taranır (Müdür bilgisayarını yormamak için tek tek)
        System.Windows.Forms.Timer saglikZaman;
        bool saglikTaraniyor;
        void SaglikTaramasiKur()
        {
            saglikZaman = new System.Windows.Forms.Timer { Interval = 10 * 60 * 1000 };
            saglikZaman.Tick += (s, e) =>
            {
                saglikZaman.Interval = 6 * 60 * 60 * 1000;
                if (saglikTaraniyor) return; saglikTaraniyor = true;
                List<Pc> h; lock (pcKilit) h = pcler.Where(p => p.Acik).ToList();
                System.Threading.Tasks.Task.Run(() =>
                {
                    try
                    {
                        foreach (var p in h)
                        {
                            var d = SaglikTarama.Tara(p);
                            foreach (var b in SaglikTarama.YeniCiddi(p, d)) Kaydet(p.Baslik + ": " + b + " (Bilgisayar sağlığı)", 2);
                        }
                    }
                    catch { }
                    finally { saglikTaraniyor = false; try { BeginInvoke((Action)SaglikRozeti); } catch { } }
                });
            };
            saglikZaman.Start();
        }

        // ------------------------------------------------------------------ Rapor arşivi
        int raporArsivSon = -1, raporKontrolSon = -1;
        readonly Dictionary<string, DateTime> raporKisayolGonderildi = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Etkinlik satırının ayrıntısı: rapor bilgisayarının son olaylarından, yeni gelen raporların kimler olduğu (öğrenci, tür, bitiş).</summary>
        string RaporOlayDetayi(Pc p, int adet, params string[] oneki)
        {
            try
            {
                var c = Baglanti.Gonder(p.Ip, new Mesaj("RAPOR_OLAYLAR") { ["adet"] = Math.Min(100, adet * 4 + 10).ToString() }, 8000);
                if (!c.Tamam || c.Veri == null) return "";
                var l = System.Text.Encoding.UTF8.GetString(c.Veri).Split('\n').Select(x => x.Split(new[] { '|' }, 3)).Where(a => a.Length == 3 && oneki.Any(o => a[2].StartsWith(o)))
                         .Select(a => a[0].Length >= 16 ? a[0].Substring(11) + "  " + a[2] : a[2]).ToList();
                return string.Join("\n", l.Skip(Math.Max(0, l.Count - adet)));
            }
            catch { return ""; }
        }

        /// <summary>DURUM'daki "1;kontrol;yaklaşan;geçen;arşiv;aşama;hata" özeti: menü rozeti, Etkinlik kaydı, günde bir süre bildirimi.</summary>
        void RaporOzeti(Pc p, string ozet)
        {
            var x = ozet.Split(';'); if (x.Length < 7) return;
            int kontrol, yaklasan, gecen, arsiv;
            int.TryParse(x[1], out kontrol); int.TryParse(x[2], out yaklasan); int.TryParse(x[3], out gecen); int.TryParse(x[4], out arsiv);
            if (ayarlar.RaporPc == "")
            {
                // Ayarlar yalnız arayüz iş parçacığında değişir (Yenile'nin iş parçacığından yazılmaz)
                var ad = p.Ad;
                try { BeginInvoke((Action)(() => { if (ayarlar.RaporPc == "") { ayarlar.RaporPc = ad; ayarlar.Yaz(); } })); } catch { }
                return;
            }
            else if (!string.Equals(ayarlar.RaporPc, p.Ad, StringComparison.OrdinalIgnoreCase))
            {
                // Seçili rapor bilgisayarı başkası (taşındı ya da yedekten kuruldu): bu eski kopya durur, iki yerden alınmaz
                lock (raporKisayolGonderildi)
                {
                    if (raporKisayolGonderildi.TryGetValue("BIRAK:" + p.Ad, out var son) && (DateTime.Now - son).TotalMinutes < 5) return;
                    raporKisayolGonderildi["BIRAK:" + p.Ad] = DateTime.Now;
                }
                try { if (Baglanti.Gonder(p.Ip, new Mesaj("RAPOR_BIRAK"), 15000).Tamam) Kaydet("Raporlar: " + p.Baslik + " bilgisayarındaki eski rapor arşivi durduruldu (rapor bilgisayarı artık " + ayarlar.RaporPc + ")", 0); } catch { }
                return;
            }
            // Eski raporlar toplanırken her yeni rapor için ayrı kayıt düşmesin: aşama bitince toplu
            if (x[5] == "")
            {
                if (raporArsivSon >= 0 && arsiv > raporArsivSon) Kaydet("Raporlar: " + (arsiv - raporArsivSon) + " yeni rapor arşivlendi", 1, RaporOlayDetayi(p, arsiv - raporArsivSon, "Arşivlendi", "Fotoğrafın yerine PDF"));
                if (raporKontrolSon >= 0 && kontrol > raporKontrolSon) Kaydet("Raporlar: " + (kontrol - raporKontrolSon) + " rapor kontrol bekliyor (Raporlar sayfasından onaylayın)", 2, RaporOlayDetayi(p, kontrol - raporKontrolSon, "Kontrol bekliyor"));
                raporArsivSon = arsiv; raporKontrolSon = kontrol;
            }
            try
            {
                BeginInvoke((Action)(() =>
                {
                    int n = kontrol + yaklasan + gecen;
                    var rz = n > 0 ? n.ToString() : "";
                    if (menuRapor.Rozet != rz) { menuRapor.Rozet = rz; menuRapor.Invalidate(); }
                    IslerDeposu.RaporYaz(gecen, yaklasan); // masaüstündeki kart buradan okur
                    // Süresi dolan / 30 gün içinde dolacak raporlar: günde bir kez, sabah 8'den sonra
                    var bugun = DateTime.Today.ToString("yyyy-MM-dd");
                    if (yaklasan + gecen > 0 && ayarlar.RaporBildirim != bugun && DateTime.Now.Hour >= 8)
                    {
                        ayarlar.RaporBildirim = bugun; ayarlar.Yaz();
                        var metin = (gecen > 0 ? gecen + " raporun süresi doldu" : "") + (gecen > 0 && yaklasan > 0 ? ", " : "") + (yaklasan > 0 ? yaklasan + " raporun süresi 30 gün içinde doluyor" : "") + ".";
                        Kaydet("Raporlar: " + metin, 2);
                        try { new Sem.Ajan.BildirimForm("Rapor süreleri", metin.Substring(0, 1).ToUpper() + metin.Substring(1), Ik.Takvim, Renk.Turuncu, () => Guvenli(() => { PaneliAc(); SayfaGoster(8); })).Show(); } catch { }
                    }
                }));
            }
            catch { }
        }

        /// <summary>
        /// Raporlar erişimini eşitler: rapor bilgisayarına izin listesi (RAPOR_IZINLER), her bilgisayara masaüstü kısayolu
        /// ("ip|ad|seviye"; erişimi olmayandan kaldırılır). Kapalı olanlar açılınca eşitlenir.
        /// </summary>
        void RaporKisayolEsitle(Pc p, Mesaj d, Pc raporPc)
        {
            if (!d.Alan.ContainsKey("rapor_kisayol") || raporPc == null) return;
            Mesaj gonder = null, yedek = null;
            if (string.Equals(p.Ad, raporPc.Ad, StringComparison.OrdinalIgnoreCase) && d.Alan.ContainsKey("rapor_izin") && !string.Equals(d["rapor_izin"], ayarlar.RaporIzinMetni(), StringComparison.OrdinalIgnoreCase))
                gonder = new Mesaj("RAPOR_IZINLER") { ["izinler"] = ayarlar.RaporIzinMetni() };
            // Yedek bilgisayarı: adı (ve açıksa güncel adresi) rapor bilgisayarında doğru mu
            if (string.Equals(p.Ad, raporPc.Ad, StringComparison.OrdinalIgnoreCase) && d.Alan.ContainsKey("rapor_yedek"))
            {
                Pc yp = null; if (ayarlar.RaporYedek != "") lock (pcKilit) yp = pcler.FirstOrDefault(x => string.Equals(x.Ad, ayarlar.RaporYedek, StringComparison.OrdinalIgnoreCase));
                var olan = d["rapor_yedek"].Split('|');
                bool dogru = ayarlar.RaporYedek == "" ? d["rapor_yedek"] == ""
                    : string.Equals(olan[0], ayarlar.RaporYedek, StringComparison.OrdinalIgnoreCase) && (yp == null || !yp.Acik || (olan.Length > 1 && olan[1] == yp.Ip));
                if (!dogru) yedek = new Mesaj("RAPOR_YEDEK") { ["hedef"] = ayarlar.RaporYedek == "" ? "" : (yp?.Ip ?? "") + "|" + ayarlar.RaporYedek }; // "ip|ad"
            }
            string seviye; ayarlar.RaporErisim.TryGetValue(p.Ad, out seviye);
            var hedef = seviye == "gor" || seviye == "yonet" ? raporPc.Ip + "|" + raporPc.Ad + "|" + seviye : "";
            bool kisayol = d["rapor_kisayol"] != hedef;
            if (gonder == null && yedek == null && !kisayol) return;
            lock (raporKisayolGonderildi)
            {
                if (raporKisayolGonderildi.TryGetValue(p.Ad, out var son) && (DateTime.Now - son).TotalMinutes < 5) return;
                raporKisayolGonderildi[p.Ad] = DateTime.Now;
            }
            try { if (gonder != null) Baglanti.Gonder(p.Ip, gonder, 5000); } catch { }
            try { if (yedek != null) Baglanti.Gonder(p.Ip, yedek, 5000); } catch { }
            if (kisayol)
            {
                string h;
                try { var c = Baglanti.Gonder(p.Ip, new Mesaj("RAPOR_KISAYOL") { ["hedef"] = hedef }, 8000); h = c.Tamam ? "" : c["aciklama"]; }
                catch (Exception e) { h = e.Message; }
                // Hata Etkinlik'e bir kez yazılır (aynı hata tekrar yazılmaz): neden gelmediği panelden görünsün
                string once; lock (kisayolHatasi) { kisayolHatasi.TryGetValue(p.Ad, out once); kisayolHatasi[p.Ad] = h; }
                if (h != "" && h != once) Kaydet(p.Baslik + ": Raporlar kısayolu konamadı (" + h + "). Rapor bilgisayarı da 10 dakikada bir dener.", 2);
            }
        }

        void SorunRozeti()
        {
            int n = Izleme.Sorunlar().Count;
            menuSorun.Rozet = n > 0 ? n.ToString() : ""; menuSorun.Invalidate();
        }

        /// <summary>Ayarlarda kapatılan özellikleri menülerden kaldırır, yan menüyü ve işlem çubuğunu yeniden dizer.</summary>
        void OzellikleriUygula()
        {
            MenuyuDiz();
            if (!ayarlar.Yazici && sayfaYazici.Visible) SayfaGoster(0);
            if (!ayarlar.Duyurular && sayfaDuyuru.Visible) SayfaGoster(0);

            // Yüzen işlem çubuğu düğmeleri (ızgara görünümü)
            foreach (var b in islemDugmeleri) { islemCubugu.Controls.Remove(b); b.Dispose(); }
            islemDugmeleri.Clear();
            foreach (var (metin, ikon, is_, renk, tut) in IslemListesi(true))
            {
                var b = new Buton(metin, ikon, ButonTuru.Sade) { ForeColorOzel = renk, BasiliTut = tut, Tag = metin, Height = Tema.S(Olcu.Buton) };
                b.BackColor = Color.Transparent;
                islemIpucu.SetToolTip(b, tut ? metin + " (basılı tutun)" : metin);
                if (tut)
                {
                    b.Onaylandi += (s, e) => Guvenli(is_);
                    b.KisaBasildi += (s, e) => TutUyarisi(metin);
                }
                else if (is_ != null) b.Click += (s, e) => Guvenli(is_);
                else b.Click += (s, e) => DigerMenu().Goster(b, true);
                islemCubugu.Controls.Add(b); islemDugmeleri.Add(b);
            }

            gorunumSec.Secili = ayarlar.Liste ? 1 : 0;
            foreach (var k in kartlar.Values) k.OnizlemeGoster = ayarlar.Onizleme;
            GorunumUygula();
            SecimGuncelle();
            if (basladi) ListeyiCiz();
            Yerlestir();
        }

        /// <summary>Yan menü: üstteki bölümler yukarıdan, etkinlik/güncellemeler/ayarlar alttan dizilir. Kısa pencerede satır aralığı daralır, hiçbir öğe dışarıda kalmaz.</summary>
        void MenuyuDiz()
        {
            if (menuAyar == null) return;
            var ust = new List<MenuOgesi> { menuPc }; if (ayarlar.Duyurular) ust.Add(menuDuyuru); ust.Add(menuPaylas); ust.Add(menuIs); ust.Add(menuNot);
            var ogrenci = new[] { menuRapor, menuPolis, menuEvde };
            var bakim = new List<MenuOgesi> { menuSaglik }; if (ayarlar.Yazici) bakim.Add(menuYazici); bakim.AddRange(new[] { menuAg, menuSorun, menuLisans });
            var alt = new[] { menuKayit, menuGuncelle, menuAyar };
            menuDuyuru.Visible = ayarlar.Duyurular; menuYazici.Visible = ayarlar.Yazici;
            int adet = ust.Count + ogrenci.Length + bakim.Count + alt.Length, tepe = Tema.S(60);
            int sabit = tepe + 2 * Tema.S(30) + Tema.S(9 + 8);
            int satir = Math.Max(Tema.S(24), Math.Min(Tema.S(Olcu.Satir + 2), (yan.Height - sabit) / Math.Max(1, adet)));
            int h = Math.Min(Tema.S(Olcu.Satir), satir), y = tepe;
            void Koy(IEnumerable<MenuOgesi> l) { foreach (var m in l) { m.Height = h; m.Top = y; y += satir; } }
            Koy(ust);
            ogrenciBaslik.Location = new Point(Tema.S(20), y + Tema.S(10)); y += Tema.S(30); Koy(ogrenci);
            bakimBaslik.Location = new Point(Tema.S(20), y + Tema.S(10)); y += Tema.S(30); Koy(bakim);
            y = Math.Max(y + Tema.S(9), yan.Height - Tema.S(8) - alt.Length * satir);
            menuCizgi.Top = y - Tema.S(5); Koy(alt);
        }

        /// <summary>Listenin üstündeki tek uyarı satırı: toplantı modu, şifre uyuşmazlığı ya da sağlık sorunu. Sorun yoksa görünmez.</summary>
        void SeridiGuncelle(List<Pc> l)
        {
            var sifre = l.Where(PcBilgi.SifreHata).ToList();
            var saglik = l.Where(p => PcBilgi.Saglik(p) != "").ToList();
            Func<List<Pc>, string> adlar = x => string.Join(", ", x.Take(3).Select(p => p.Baslik)) + (x.Count > 3 ? " ve " + (x.Count - 3) + " bilgisayar daha" : "");
            if (ToplantiAcik) serit.Ayarla(Ik.Duraklat, "Toplantı modu açık, bitiş " + ToplantiSaati + ". Otomatik kapanma, duyurular ve dosya bildirimleri bekliyor.", "Şimdi bitir", () => Guvenli(ToplantiDegistir));
            else if (sifre.Count > 0) serit.Ayarla(Ik.Kilit, (sifre.Count == 1 ? sifre[0].Baslik + ": yönetici şifresi farklı, yönetilemiyor" : sifre.Count + " bilgisayarda yönetici şifresi farklı: " + adlar(sifre)), "Göster", () => { foreach (var x in kartlar.Values) if (x.Secili && !sifre.Contains(x.Pc)) x.Secili = false; ListeTiklandi(sifre[0], Keys.None); if (ayarlar.Liste) liste.Gorunur(sifre[0]); });
            else if (saglik.Count > 0) serit.Ayarla(Ik.Uyari, saglik.Count == 1 ? saglik[0].Baslik + ": " + PcBilgi.Saglik(saglik[0]) : saglik.Count + " bilgisayarda sorun var: " + adlar(saglik), "Sağlık'ta aç", () => SayfaGoster(7));
            else serit.Ayarla("", "", "", null);
        }

        void TutUyarisi(string metin) => Tost("Yanlışlıkla olmasın diye \"" + metin + "\" dolana kadar basılı tutun.");

        /// <summary>Seçili bilgisayarlar için işlemler (yüzen çubuk ve denetçi aynı listeyi kullanır). Eylem null ise "Diğer" menüsü.</summary>
        List<(string metin, string ikon, Action is_, Color renk, bool tut)> IslemListesi(bool duyuruDahil)
        {
            var l = new List<(string, string, Action, Color, bool)>();
            if (duyuruDahil && ayarlar.Duyurular) l.Add(("Duyuru", Ik.Megafon, () => { var h = Hedefler(); if (h != null) DuyuruGonder(h); }, Color.Empty, false));
            if (ayarlar.Dosya)
            {
                l.Add(("Dosya gönder", Ik.Gonder, () => DosyaGonder(null), Color.Empty, false));
                l.Add(("Dosyalar", Ik.Klasor, DosyaAl, Color.Empty, false));
            }
            l.Add(("Kilitle", Ik.Kilit, Kilitle, Color.Empty, false));
            l.Add(("Yeniden başlat", Ik.Geri, () => Kapat(true, 60), Renk.Hata, true));
            l.Add(("Kapat", Ik.Guc, () => Kapat(false, 60), Renk.Hata, true));
            l.Add(("Diğer", Ik.Daha, null, Color.Empty, false));
            return l;
        }

        void GorunumDegistir(bool liste)
        {
            if (ayarlar.Liste == liste) return;
            ayarlar.Liste = liste; ayarlar.Yaz();
            OzellikleriUygula();
            OnizlemeYenile();
        }

        /// <summary>Liste + denetçi ya da kart ızgarası.</summary>
        void GorunumUygula()
        {
            bool l = ayarlar.Liste;
            listeKutu.Visible = denetci.Visible = l;
            izgaraKutu.Visible = !l;
            if (l) islemCubugu.Visible = false;
        }

        Panel aktifSayfa;
        bool PcSayfasi => aktifSayfa == null || aktifSayfa == sayfaPc;

        /// <summary>Araç çubuğu: solda başlık + alt yazı (çizilir), sağdan sola pencere düğmeleri, toplantı, yenile, görünüm, arama, sayfa düğmeleri.</summary>
        void UstDugmeleriDiz()
        {
            if (arac == null || pencereDugmeleri == null) return;
            int h = arac.Height, x = arac.Width - Tema.S(12);
            Func<Control, int, int> koy = (c, bosluk) => { x -= c.Width; c.Location = new Point(x, (h - c.Height) / 2); x -= bosluk; return x; };
            koy(pencereDugmeleri, Tema.S(12));
            bool pc = PcSayfasi;
            araKutu.Visible = gorunumSec.Visible = dahaBtn.Visible = pc;
            // Dar pencerede toplantı düğmesi yalnız ikon olur; arama kutusu başlığın üstüne binmez
            int baslikSonu;
            using (var g = arac.CreateGraphics())
            {
                string bas = aktifSayfa != null && sayfaBilgi.TryGetValue(aktifSayfa, out var sb0) ? sb0.baslik
                    : sayfaPc != null && sayfaBilgi.TryGetValue(sayfaPc, out var sb1) ? sb1.baslik : "Bilgisayarlar";
                baslikSonu = Tema.S(16) + (int)Tema.Olc(g, bas, Tema.YaziKalin(Tema.Pt.Baslik)) + Tema.S(16);
            }
            if (toplantiBtn != null)
            {
                toplantiBtn.Height = Tema.S(Olcu.ButonKucuk);
                int gerekli = (pc ? Tema.S(200 + 10 + 64 + 6 + 30) : Tema.S(200)) + toplantiBtn.Width + Tema.S(6);
                bool dar = x - baslikSonu < gerekli;
                if (dar != (toplantiBtn.Text == "")) { toplantiDar = dar; ToplantiYazisi(); }
                koy(toplantiBtn, Tema.S(6));
            }
            foreach (var b in sayfaBilgi.Values) if (b.eylem != null) b.eylem.Visible = false;
            if (pc)
            {
                koy(dahaBtn, Tema.S(6)); koy(gorunumSec, Tema.S(10));
                int bos = x - Math.Max(baslikSonu, Math.Min(aracYaziSonu, x - Tema.S(200)));
                araKutu.Width = Math.Max(Tema.S(110), Math.Min(Tema.S(240), bos));
                koy(araKutu, 0);
                arac.Invalidate();
            }
            else if (aktifSayfa != null && sayfaBilgi.TryGetValue(aktifSayfa, out var sb) && sb.eylem != null && sb.eylem.Controls.Count > 0)
            {
                sb.eylem.Visible = true; sb.eylem.PerformLayout();
                foreach (Control c in sb.eylem.Controls) c.Margin = Tema.Pd(6, 0, 0, 0);
                koy(sb.eylem, 0);
            }
        }

        int aracYaziSonu;
        void AracCiz(Graphics g)
        {
            Tema.Kaliteli(g);
            var (baslik, alt, _) = aktifSayfa != null && sayfaBilgi.TryGetValue(aktifSayfa, out var b) ? b : sayfaBilgi[sayfaPc];
            if (PcSayfasi) alt = pcAlt;
            var fb = Tema.YaziKalin(Tema.Pt.Baslik);
            float x = Tema.S(20), bw = Tema.Olc(g, baslik, fb);
            Tema.YaziCiz(g, baslik, fb, Renk.Yazi, new RectangleF(x, 0, bw + Tema.S(4), arac.Height));
            var fa = Tema.Yazi(Tema.Pt.Ikincil + 0.4f);
            int sinir = arac.Controls.Cast<Control>().Where(c => Tema.KendiGorunur(c)).Select(c => c.Left).DefaultIfEmpty(arac.Width).Min();
            float bos = sinir - x - bw - Tema.S(28);
            if (PcSayfasi && Tema.Olc(g, alt, fa) > bos)
            {
                int son = alt.LastIndexOf(" · ", StringComparison.Ordinal);
                while (son > 0 && Tema.Olc(g, alt, fa) > bos)
                {
                    alt = alt.Substring(0, son);
                    son = alt.LastIndexOf(" · ", StringComparison.Ordinal);
                }
            }
            float aw = Math.Min(Tema.Olc(g, alt, fa), bos);
            if (aw > Tema.S(90) || aw >= Tema.Olc(g, alt, fa)) Tema.YaziCiz(g, alt, fa, Renk.Yazi2, new RectangleF(x + bw + Tema.S(12), 0, aw, arac.Height));
            aracYaziSonu = (int)(x + bw + Tema.S(12) + Math.Min(Tema.S(160), Math.Max(0, aw)));
            Tema.Ayrac(g, 0, arac.Width, arac.Height - 1);
        }

        int TostHedefY() => (surumKarti != null && surumKarti.Visible ? surumKarti.Top : AltKenar) - tost.Height - Tema.S(12);
        int AltKenar => islemCubugu.Visible && sayfaPc.Visible ? sayfaPc.Top + islemCubugu.Top : ClientSize.Height - Tema.S(8);

        readonly Ipucu islemIpucu = new Ipucu();

        /// <summary>
        /// Yüzen işlem çubuğu sığmazsa önce Duyuru ve Kapat dışındaki yazılar, yine sığmazsa hepsi simgeye iner.
        /// "x seçili" her zaman yazar; "Kapat" ve "Diğer" hiçbir zaman dışarıda kalmaz.
        /// </summary>
        void IslemCubuguSigdir(int gen)
        {
            if (islemDugmeleri.Count == 0) return;
            int ust = (islemCubugu.Height - Tema.S(8) - Tema.S(Olcu.Buton)) / 2 + Tema.S(2);
            for (int kip = 1; kip <= 3; kip++)
            {
                using (var g = secimYazi.CreateGraphics()) secimYazi.Width = (int)Tema.Olc(g, secimYazi.Text, secimYazi.Font) + Tema.S(22);
                secimYazi.SetBounds(Tema.S(14), ust, secimYazi.Width, Tema.S(Olcu.Buton));
                int bx = secimYazi.Right + Tema.S(6);
                foreach (var b in islemDugmeleri)
                {
                    if (kip == 3 || kip == 2 && (string)b.Tag != "Duyuru" && (string)b.Tag != "Kapat") { b.AccessibleName = (string)b.Tag; b.Text = ""; b.Size = Tema.S(Olcu.Buton + 2, Olcu.Buton); }
                    else { b.Text = (string)b.Tag; b.BoyutAyarla(); b.Height = Tema.S(Olcu.Buton); }
                    b.Location = new Point(bx, ust); bx += b.Width + Tema.S(2);
                }
                int w = bx + Tema.S(10);
                if (w <= gen || kip == 3)
                {
                    islemCubugu.Width = w;
                    foreach (var b in islemDugmeleri) b.Invalidate();
                    break;
                }
            }
        }

        void Yerlestir()
        {
            int gen = sayfaPc.ClientSize.Width - Tema.S(48);
            IslemCubuguSigdir(gen);
            islemCubugu.Location = new Point(Math.Max(0, (sayfaPc.ClientSize.Width - islemCubugu.Width) / 2), sayfaPc.ClientSize.Height - islemCubugu.Height - Tema.S(14));
            // Liste görünümünde bildirim ayrıntı panelini örtmesin: liste alanına ortalanır
            tost.Left = PcSayfasi && ayarlar.Liste && listeKutu.Width > tost.Width + Tema.S(24) ? yan.Width + (listeKutu.Width - tost.Width) / 2 : ClientSize.Width - tost.Width - Tema.S(18);
            if (surumKarti != null) surumKarti.Location = new Point(ClientSize.Width - surumKarti.Width - Tema.S(18), AltKenar - surumKarti.Height - Tema.S(8));
            if (!tostAnim.Enabled) tost.Top = TostHedefY();
            bosMesaj.Margin = new Padding(Math.Max(0, (izgara.ClientSize.Width - bosMesaj.Width) / 2), Tema.S(60), 0, 0);
            UstDugmeleriDiz();
        }

        /// <summary>Grup başlıkları ızgaranın tam genişliğinde; kartlar satırı dolduracak kadar genişler (en az 212 px).</summary>
        void GenislikleriAyarla()
        {
            int ara = Tema.S(12);
            // Görünen genişlik: kutu (gizli kaydırma çubuğu payı hariç) − sol pay − sağ pay; her kartın sağında 12 px boşluk
            int alan = (izgaraKutu?.ClientSize.Width ?? izgara.Width) - izgara.Padding.Left - Tema.S(12) - 1;
            if (alan <= 0) return;
            izgara.SuspendLayout();
            foreach (var b in basliklar.Values) b.Width = alan - ara;
            int n = Math.Max(1, alan / (Tema.S(212) + ara));
            int kw = alan / n - ara;
            foreach (var k in kartlar.Values) k.Width = kw;
            izgara.ResumeLayout();
        }

        void Guvenli(Action a) { try { a(); } catch (Exception ex) { Kaydet("Hata: " + ex.Message, 2); Tost("Hata: " + ex.Message); } }

        void MasaustuDuzeni()
        {
            var h = Hedefler(); if (h == null || h.Count == 0) return;
            using (var f = new MasaustuForm(h)) f.ShowDialog(this);
        }

        /// <summary>Bilgisayar sağ tık menüsü (B01): bölüm başlıklı, kısa; Yazıcı işlemleri alt menüde.</summary>
        AcilirMenu DigerMenu()
        {
            var secili = kartlar.Values.Where(k => k.Secili).Select(k => k.Pc).ToList();
            var m = new AcilirMenu();
            if (secili.Count == 1)
            {
                var p = secili[0];
                m.Bolum(p.Baslik);
                if (ayarlar.Onizleme) m.Ekle("Ekranı gör", Ik.Goz, () => Guvenli(() => EkranGoster(p)))
                                       .Ekle("Uzaktan kontrol", Ik.Masaustu, () => Guvenli(() => UzakKontrol(p)));
                m.Ekle("Bilgiler", Ik.Bilgi, () => Guvenli(() => Bilgiler(p)));
                m.Ekle("Teşhis ve hızlandır", Ik.Kalp, () => Guvenli(() => { if (!p.Acik) { MK.Bilgi(this, "Bilgisayar kapalı", p.Baslik + " kapalı. Teşhis için bilgisayar açık olmalı; \"Uyandır\" ile açmayı deneyebilirsiniz.", true); return; } List<Pc> h; lock (pcKilit) h = pcler.ToList(); using (var f = new TeshisForm(p, h, (s, t) => Kaydet(s, t))) f.ShowDialog(this); }));
                m.Ekle("Adı ve grubu düzenle", Ik.Duzenle, () => Guvenli(() => Duzenle(p)));
            }
            else if (secili.Count > 1) m.Bolum(secili.Count + " bilgisayar").Ekle("Grubunu değiştir", Ik.Etiket, () => Guvenli(GrupDegistir));
            m.Ekle("Grupları düzenle", Ik.Etiket, () => Guvenli(GruplariDuzenle));
            m.Ekle("Dosya bul", Ik.Ara, () => Guvenli(DosyaBul));
            m.Bolum("Zamanlama")
             .Ekle("Bugün kapanmasın", Ik.Duraklat, () => Guvenli(BugunKapatma))
             .Ekle("Açılış ve kapanış", Ik.Takvim, () => Guvenli(AcilisKapanis))
             .Ekle("Uyandır", Ik.Gunes, () => Guvenli(Uyandir));
            m.Bolum("Kurulum");
            m.Ekle("Yeni bilgisayarı hazırla", Ik.Parilti, () => Guvenli(BilgisayarHazirla));
            if (ayarlar.Yazici) m.AltMenu("Yazıcı", Ik.YaziciIk, a => a.Ekle("Yazıcı kur", Ik.YaziciIk, () => Guvenli(YaziciKur))
                                                                     .Ekle("Yazıcıyı onar", Ik.Anahtar_, () => Guvenli(YaziciOnar))
                                                                     .Ekle("Yazıcıyı sabitle", Ik.Kalkan, () => Guvenli(YaziciSabitle)));
            if (ayarlar.Program) m.Ekle("Program ekle/kaldır", Ik.ProgramEkle, () => Guvenli(ProgramKur));
            m.Ekle("Masaüstü düzeni", Ik.Firca, () => Guvenli(MasaustuDuzeni));
            if (ayarlar.Duvar) m.Ekle("Duvar kâğıdı", Ik.Resim, () => Guvenli(DuvarKagidi));
            m.Ekle("Dosyadan güncelle", Ik.Indir, () => Guvenli(SemGuncelle)).Ayrac()
             .Ekle("Bekleyen kapatmayı iptal et", Ik.Kapat, () => Guvenli(KapatmayiIptal))
             .Ekle("Hemen kapat", Ik.Guc, () => Guvenli(HemenKapat), true)
             .Ekle("Listeden çıkar", Ik.Sil, () => Guvenli(ListedenCikar), true);
            return m;
        }

        // ------------------------------------------------------------------ İzleme uyarıları
        string sonInternet = null, tonerUyariGunu = "", sonYaziciDurum = null;

        /// <summary>Yazıcı uyarısı: panel gizliyken de köşede bildirim çıkar (Müdür bilgisayarı).</summary>
        void YaziciBildirimi(string baslik, string metin)
        {
            try { BeginInvoke((Action)(() => { try { new Sem.Ajan.BildirimForm(baslik, metin, Ik.YaziciIk, Renk.Turuncu, () => Guvenli(() => { PaneliAc(); SayfaGoster(3); })).Show(); } catch { } })); } catch { }
        }
        readonly HashSet<string> bildirilenCihaz = new HashSet<string>();
        bool radarIlk = true;
        readonly Dictionary<string, string> islemBildirim = new Dictionary<string, string>();
        readonly Dictionary<string, DateTime> perfBildirim = new Dictionary<string, DateTime>();

        void SorunlariAc() { PaneliAc(); SayfaGoster(5); }

        void SorunGeldi(string pc, string not)
        {
            Kaydet(pc + " sorun bildirdi: " + not, 2);
            try
            {
                BeginInvoke((Action)(() =>
                {
                    SorunRozeti();
                    if (sayfaSorun.Visible) SayfaGoster(5);
                    try { new Sem.Ajan.BildirimForm(pc + " sorun bildirdi", not, Ik.Sohbet, Renk.Hata, () => Guvenli(SorunlariAc)).Show(); } catch { }
                    if (!Visible) try { tepsi.ShowBalloonTip(6000, pc + " sorun bildirdi", not, ToolTipIcon.Warning); } catch { }
                }));
            }
            catch { }
        }

        /// <summary>Müdür bilgisayarının DURUM'undaki internet, ağ radarı ve toner bilgileri.</summary>
        void IzlemeUyarilari(Mesaj d)
        {
            var net = d["internet"];
            if (sonInternet != null && net != sonInternet)
            {
                if (net.StartsWith("0")) Kaydet("İnternet kesildi", 2);
                else if (sonInternet.StartsWith("0")) Kaydet("İnternet geri geldi", 1);
            }
            sonInternet = net;
            var yeni = d["radar_yeni"].Split(',').Where(x => x != "").ToList();
            int eklenen = 0;
            lock (bildirilenCihaz) foreach (var m in yeni) if (bildirilenCihaz.Add(m) && !radarIlk) eklenen++;
            if (radarIlk) { radarIlk = false; if (yeni.Count > 0) Kaydet("Ağda tanınmayan " + yeni.Count + " cihaz var (sol menüde İnternet ve ağ)", 0); }
            else if (eklenen > 0) { Kaydet("Ağa yeni bir cihaz bağlandı (sol menüde İnternet ve ağ)"); Tost("Ağa yeni bir cihaz bağlandı. Sol menüdeki İnternet ve ağ sayfasından bakabilirsiniz."); }
            var tu = d["toner_uyari"]; var bugun = DateTime.Today.ToString("yyyy-MM-dd");
            if (tu != "" && tonerUyariGunu != bugun) { tonerUyariGunu = bugun; Kaydet(tu + " (sol menüde Yazıcı)", 2); YaziciBildirimi("Toner azaldı", tu + ". Yedek toner hazırlayın."); }
            // Kâğıt yok / sıkışma / toner bitti (Müdür bilgisayarı 5 dakikada bir yazıcıya sorar): değişince bir kez bildirilir
            if (d.Alan.ContainsKey("yazici_durum"))
            {
                var yd = d["yazici_durum"];
                if (yd != sonYaziciDurum)
                {
                    var onceki = sonYaziciDurum; sonYaziciDurum = yd;
                    if (onceki != null && yd != "" && yd != "ulasilamadi") { Kaydet("Yazıcı: " + yd + " (sol menüde Yazıcı)", 2); YaziciBildirimi("Yazıcı: " + yd, "Yazıcıya bakın. Bildirime tıklayınca Yazıcı sayfası açılır."); }
                    else if (onceki != null && onceki != "" && onceki != "ulasilamadi" && yd == "") Kaydet("Yazıcı yeniden hazır", 1);
                }
            }
        }

        // ------------------------------------------------------------------ Giriş
        bool Giris()
        {
            var bilinen = AjanAyar.PanelAnahtari();
            if (bilinen == null && !File.Exists(AjanAyar.KurulumExe))
            {
                MK.Bilgi(null, "Sem Ajan kurulu değil", "Bu bilgisayarda Sem Ajan kurulu değil. Önce Sem.exe'yi çalıştırıp kurulum yapın.", true);
                return false;
            }
            // Saklı anahtar yoksa şifre bu bilgisayardaki hizmete sorularak doğrulanır
            // Hizmet cevap vermiyorsa bu "şifre yanlış" değildir: istisna giriş penceresine çıkar, orada ayrı yazılır
            byte[] dogrulanan = null;
            Func<string, bool> dogrula = s =>
            {
                var k = Sifreleme.AnahtarUret(s);
                if (bilinen != null)
                {
                    if (!Sifreleme.Esit(k, bilinen)) return false;
                }
                else
                {
                    try { if (!Ag.Gonder("127.0.0.1", k, new Mesaj("DURUM"), 5000).Tamam) return false; }
                    catch (Exception e) when (!(e is TimeoutException || e is System.Net.Sockets.SocketException)) { return false; }
                }
                dogrulanan = k;
                return true;
            };
            bool anaPc = AjanAyar.YonetimBilgisayari();
            using (var f = new GirisFormu(dogrula, anaPc, anaPc && AjanAyar.SifreKayitli, kilitli))
            {
                if (f.ShowDialog() != DialogResult.OK || dogrulanan == null) return false;
                Baglanti.Anahtar = dogrulanan;
                AjanAyar.PanelAnahtariSakla(Baglanti.Anahtar);
                kilitli = false; oturumAcik = true;
                return true;
            }
        }

        // ------------------------------------------------------------------ Liste ve yenileme
        void Yenile()
        {
            if (Interlocked.Exchange(ref yenileniyor, 1) == 1) return;
            Task.Run(() =>
            {
                bool duyuruDegisti = false;
                try
                {
                    Dictionary<string, string> bulunan;
                    try { bulunan = Baglanti.Kesfet(); } catch { bulunan = new Dictionary<string, string>(); }
                    lock (pcKilit)
                    {
                        foreach (var kv in bulunan)
                        {
                            var p = pcler.FirstOrDefault(x => x.Ad.Equals(kv.Value, StringComparison.OrdinalIgnoreCase));
                            if (p == null) { p = new Pc { Ad = kv.Value }; pcler.Add(p); }
                            // Sanal bağdaştırıcı adresi (169.254, Tailscale) kayıtlı gerçek adresin üstüne yazılmaz
                            if (AgArayuz.UygunIp(kv.Key) || !AgArayuz.UygunIp(p.Ip)) p.Ip = kv.Key;
                        }
                        if (!pcler.Any(x => x.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)))
                            pcler.Add(new Pc { Ad = Environment.MachineName, Ip = "127.0.0.1" });
                    }
                    List<Pc> kopya; lock (pcKilit) kopya = pcler.ToList();
                    var acKap = ayarlar; var plan = AcKapPlani(acKap, kopya);
                    var raporPc = RaporIstemci.Bul(kopya, ayarlar.RaporPc);
                    Parallel.ForEach(kopya, new ParallelOptions { MaxDegreeOfParallelism = 16 }, p =>
                    {
                        Mesaj d;
                        try { d = Baglanti.Gonder(p.Ip, new Mesaj("DURUM"), 3000); }
                        catch (Exception e)
                        {
                            p.Acik = false;
                            p.Hata = e.Message.StartsWith("Şifre") ? e.Message : "";
                            return;
                        }
                        // Bilgisayar cevap verdi: sonraki işlerden biri hata verse de "açık" görünür, hata günlüğe yazılır
                        try
                        {
                            bool ilk = p.SonDurum == null;
                            p.SonDurum = d; p.Acik = true; p.Hata = ""; p.SonGorulme = DateTime.Now;
                            if (d["mac"] != "") p.Mac = d["mac"];
                            // Arka planda süren işlerin (yazıcı, program kurulumu) sonucu Etkinlik'e düşsün
                            // Yeni sürümler işleri "isler" alanında kimlikle bildirir; "son" yalnız iş olmayan kayıtlar için (ör. yazıcı sabitleme)
                            bool isListesi = d.Alan.ContainsKey("isler");
                            if (d["son"] != p.SonIslem)
                            {
                                var son = d["son"];
                                bool isKaydi = isListesi && d["isler"].Split('\n').Select(x => x.Split('\t')).Any(x => x.Length > 1 && x[1] != "" && son.Contains(" " + x[1] + ": "));
                                if (!ilk && son != "" && !son.EndsWith("sürüyor") && !son.EndsWith("sırada") && !isKaydi) Kaydet(p.Baslik + ": " + son, son.Contains("HATA") ? 2 : 1);
                                p.SonIslem = son;
                            }
                            if (isListesi) IslerIsle(p, d["isler"]);
                            if (DuyuruGecmisi.OkunanlariIsle(p.Ad, d["okunan"])) duyuruDegisti = true;
                            // Verilen ad, grup ve simge bilgisayara da yazılsın (paylaşımda ve duvar kâğıdında görünür).
                            if (d.Alan.ContainsKey("gorunen") && (d["gorunen"] != p.GorunenAd || d["grup"] != p.Grup || d["simge"] != p.Simge || (d.Alan.ContainsKey("grup_ad") && d["grup_ad"] != Gruplar.Ad(p.Grup))))
                            {
                                var km = new Mesaj("KIMLIK"); km["gorunen"] = p.GorunenAd; km["grup"] = p.Grup; km["grup_ad"] = Gruplar.Ad(p.Grup); km["simge"] = p.Simge;
                                try { Baglanti.Gonder(p.Ip, km, 3000); } catch { }
                            }
                            // Ekran görme anahtarı (Ayarlar) tüm bilgisayarlara uygulanır; kapalıyken bilgisayar da reddeder.
                            if (d.Alan.ContainsKey("ekran_izni") && (d["ekran_izni"] == "1") != ayarlar.Onizleme)
                            {
                                var em = new Mesaj("AYAR"); em["ekran_izni"] = ayarlar.Onizleme ? "1" : "0";
                                try { Baglanti.Gonder(p.Ip, em, 3000); } catch { }
                            }
                            // Mesaja yanıt ve klasik sağ tık menüsü (Ayarlar) tüm bilgisayarlara
                            if ((d.Alan.ContainsKey("mesaj_yanit") && (d["mesaj_yanit"] == "1") != ayarlar.MesajYanit) || (d.Alan.ContainsKey("klasik_menu") && (d["klasik_menu"] == "1") != ayarlar.KlasikMenu)
                                || (d.Alan.ContainsKey("tus_gosterge") && (d["tus_gosterge"] == "1") != ayarlar.TusGosterge))
                            {
                                var ym = new Mesaj("AYAR"); ym["mesaj_yanit"] = ayarlar.MesajYanit ? "1" : "0"; ym["klasik_menu"] = ayarlar.KlasikMenu ? "1" : "0"; ym["tus_gosterge"] = ayarlar.TusGosterge ? "1" : "0";
                                try { Baglanti.Gonder(p.Ip, ym, 3000); } catch { }
                            }
                            // Paylaşım/telefon ve otomatik güncelleme (Ayarlar, Güncellemeler): o an kapalı olan bilgisayarlara açılınca
                            {
                                var am = new Mesaj("AYAR"); bool gerek = false;
                                if (ayarlar.Paylasim != "" && d.Alan.ContainsKey("paylasim") && d["paylasim"] != ayarlar.Paylasim) { am["paylasim"] = ayarlar.Paylasim; gerek = true; }
                                if (ayarlar.Telefon != "" && d.Alan.ContainsKey("telefon") && d["telefon"] != ayarlar.Telefon) { am["telefon"] = ayarlar.Telefon; gerek = true; }
                                if (ayarlar.OtoGuncelle != "" && d.Alan.ContainsKey("oto_guncelle") && d["oto_guncelle"] != ayarlar.OtoGuncelle) { am["oto_guncelle"] = ayarlar.OtoGuncelle; gerek = true; }
                                if (gerek) try { if (Baglanti.Gonder(p.Ip, am, 3000).Tamam) Kaydet(p.Baslik + ": paylaşım/güncelleme ayarları eşitlendi", 1); } catch { }
                            }
                            // Alt+Q bilgisayar bilgisayar (Bilgisayarı düzenle penceresinden); eski sürümler alanı göndermez, dokunulmaz
                            if (d.Alan.ContainsKey("alt_q") && (d["alt_q"] == "1") != ayarlar.AltQAcik(p))
                            {
                                var qm = new Mesaj("AYAR"); qm["alt_q"] = ayarlar.AltQAcik(p) ? "1" : "0";
                                try { Baglanti.Gonder(p.Ip, qm, 3000); } catch { }
                            }
                            // Panelin çalıştığı bilgisayar yönetici işaretli değilse (ve başka yönetici yoksa) işaretlenir:
                            // yoksa internet karnesi, ağ radarı ve yazıcı sayacı hiçbir yerde tutulmaz ("güncellenmeli" / "kapalı" görünür)
                            if (!yoneticiIsaretlendi && d["yonetici"] == "0" && (p.Ip == "127.0.0.1" || p.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase))
                                && !kopya.Any(x => x != p && x.Acik && x.SonDurum != null && x.SonDurum["yonetici"] == "1"))
                            {
                                yoneticiIsaretlendi = true;
                                try { if (Baglanti.Gonder(p.Ip, new Mesaj("AYAR") { ["yonetici"] = "1" }, 3000).Tamam) Kaydet(p.Baslik + ": yönetim bilgisayarı olarak işaretlendi (internet karnesi, ağ ve yazıcı sayacı burada tutulur)", 1); } catch { }
                            }
                            // Açılış ve kapanış ayarları (tek ekrandan) her bilgisayara; kapalı olanlara açılınca
                            if (plan != null) AcKapEsitle(acKap, plan, p, d);
                            // Toplantı modu, bekleyen duyurular (açılan bilgisayarlara)
                            EkDurumIsle(p, d);
                            IsKartEsitle(p, d);
                            NotKartEsitle(p, d);
                            // Öğretmenden gelen sorun bildirimi
                            if (d["sorun"] != "") foreach (var not in Izleme.SorunlariAl(p, d["sorun"])) SorunGeldi(p.Baslik, not);
                            if (d["yonetici"] == "1" && d.Alan.ContainsKey("internet")) IzlemeUyarilari(d);
                            // Rapor arşivi: özet (rozet, Etkinlik, süre bildirimi) ve masaüstü kısayolları
                            if (d["rapor"].StartsWith("1;")) RaporOzeti(p, d["rapor"]);
                            RaporKisayolEsitle(p, d, raporPc);
                            // Teşhis'ten başlatılan işlem bitti: Etkinlik'e (panel kapalıyken bitenler, son 30 dk içindeyse)
                            var isl = d["islem_son"].Split('|');
                            if (isl.Length >= 5)
                            {
                                string onceki; bool yeni;
                                lock (islemBildirim) { yeni = !islemBildirim.TryGetValue(p.Ad, out onceki) || onceki != isl[0]; islemBildirim[p.Ad] = isl[0]; }
                                DateTime bit;
                                if (yeni && DateTime.TryParseExact(isl[1], "yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out bit) && (DateTime.Now - bit).TotalMinutes < 30)
                                {
                                    var ad = IslemKaydi.Adi(isl[2], "");
                                    Kaydet(p.Baslik + ": " + ad.TrimEnd(' ', ':') + (isl[3] == "t" ? " tamamlandı. " : " sorunlu bitti. ") + isl[4], isl[3] == "t" ? 1 : 2);
                                    if (isl[3] != "t") try { BeginInvoke((Action)(() => { try { new Sem.Ajan.BildirimForm(p.Baslik + ": " + ad, isl[4], Ik.Kalp, Renk.Hata, null).Show(); } catch { } })); } catch { }
                                }
                            }
                            // Yavaşlama uyarısı (aynı bilgisayar için en çok 2 saatte bir)
                            var pu = d["perf_uyari"];
                            if (pu != "" && pu.Contains("|"))
                            {
                                DateTime son;
                                lock (perfBildirim) { if (perfBildirim.TryGetValue(p.Baslik, out son) && (DateTime.Now - son).TotalHours < 2) pu = ""; else perfBildirim[p.Baslik] = DateTime.Now; }
                                if (pu != "") Kaydet(p.Baslik + " yavaşladı: " + pu.Substring(pu.IndexOf('|') + 1) + " (Teşhis ve hızlandır ile bakın)", 2);
                            }
                            // Yeni sağlık uyarısı Etkinlik'e düşsün
                            var sg = d["saglik"];
                            if (sg != p.SonSaglik)
                            {
                                foreach (var u in sg.Split(';').Where(x => x != "" && !(";" + p.SonSaglik + ";").Contains(";" + x + ";")))
                                    Kaydet(p.Baslik + ": " + u.Substring(u.IndexOf('|') + 1), 2);
                                p.SonSaglik = sg;
                            }
                        }
                        catch (Exception e) { PanelKaydi("durum işleme (" + p.Ad + "): " + e.GetType().Name + ": " + e.Message + " @ " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim()); }
                    });
                    lock (pcKilit) Depo.ListeYaz(pcler);
                    GorulenKaydet(); TakipTemizle();
                    SabahPlaniTazele(kopya);
                }
                finally
                {
                    PcBilgi.IlkTarama = false;
                    Interlocked.Exchange(ref yenileniyor, 0);
                    try
                    {
                        BeginInvoke((Action)(() =>
                        {
                            // Pencere gizli ya da simge durumundayken kartlar çizilmez (açılınca PaneliAc/OnResize çizer)
                            if (!Gorunur) return;
                            var imza = ListeImzasi();
                            // Değişiklik yoksa yeniden çizilmez; imzada olmayan bir alan eskimesin diye en geç dakikada bir çizilir
                            if (imza != sonListeImza || (DateTime.Now - sonCizim).TotalSeconds >= 60) { sonListeImza = imza; ListeyiCiz(); }
                            if (duyuruDegisti && sayfaDuyuru.Visible) DuyurulariCiz();
                            bool bekleyen;
                            if (ayarlar.Liste)
                            {
                                var sec = kartlar.Values.Where(k => k.Secili).Select(k => k.Pc).ToList();
                                bekleyen = sec.Count == 1 && sec[0].Acik && sec[0].Onizleme == null && sec[0].OnizlemeHata == "";
                            }
                            else
                            {
                                var gorunum = izgara.ClientRectangle;
                                bekleyen = kartlar.Values.Any(k => k.Visible && k.Parent == izgara && gorunum.IntersectsWith(k.Bounds) && k.Pc.Acik && k.Pc.Onizleme == null && k.Pc.OnizlemeHata == "");
                            }
                            if (bekleyen) OnizlemeYenile();
                        }));
                    }
                    catch { }
                }
            });
        }

        string sonListeImza = "";
        DateTime sonCizim = DateTime.MinValue;

        string ListeImzasi()
        {
            List<Pc> kopya;
            lock (pcKilit) kopya = pcler.OrderBy(p => p.Ad, StringComparer.OrdinalIgnoreCase).ToList();
            var sb = new System.Text.StringBuilder();
            sb.Append(ToplantiAcik ? "T:" + ToplantiSaati : "T0").Append('|').Append(araKutu.Text.Trim());
            foreach (var p in kopya)
            {
                var d = p.SonDurum;
                sb.Append('\n').Append(p.Ad).Append('|').Append(p.Baslik).Append('|').Append(p.Grup).Append('|').Append(p.Simge)
                  .Append('|').Append(p.Ip).Append('|').Append(p.Acik ? '1' : '0').Append('|').Append(p.Hata)
                  .Append('|').Append(PcBilgi.Durum(p).metin).Append('|').Append(PcBilgi.Kapanis(p))
                  .Append('|').Append(PcBilgi.AcikSure(p, false))
                  .Append('|').Append(d?["otomatik"]).Append('|').Append(d?["kullanici"]).Append('|').Append(d?["surum"])
                  .Append('|').Append(d?["yazici"]).Append('|').Append(d?["isler"]);
            }
            return sb.ToString();
        }

        /// <summary>Açık bilgisayarların ekranından küçük görüntü alır (kartlardaki canlı önizleme).</summary>
        void OnizlemeYenile()
        {
            if (!ayarlar.Onizleme || !Visible || WindowState == FormWindowState.Minimized || !sayfaPc.Visible) return;
            // Liste görünümünde yalnız denetçide gösterilen (tek seçili), kart görünümünde yalnız ekranda görünen kartların görüntüsü alınır
            List<Pc> hedefler;
            if (ayarlar.Liste)
            {
                hedefler = kartlar.Values.Where(k => k.Secili).Select(k => k.Pc).ToList();
                if (hedefler.Count != 1) return;
            }
            else
            {
                var gorunum = izgara.ClientRectangle;
                hedefler = kartlar.Values.Where(k => k.Visible && k.Parent == izgara && gorunum.IntersectsWith(k.Bounds)).Select(k => k.Pc).ToList();
                if (hedefler.Count == 0) return;
            }
            if (Interlocked.Exchange(ref onizleniyor, 1) == 1) return;
            List<Pc> acik; lock (pcKilit) acik = hedefler.Where(p => p.Acik).ToList();
            if (acik.Count == 0) { Interlocked.Exchange(ref onizleniyor, 0); return; }
            Task.Run(() =>
            {
                try
                {
                    Parallel.ForEach(acik, new ParallelOptions { MaxDegreeOfParallelism = 8 }, p =>
                    {
                        Image img = null; string hata = "";
                        try
                        {
                            var m = new Mesaj("EKRAN_RESMI"); m["genislik"] = Tema.S(480).ToString();
                            var c = Baglanti.Gonder(p.Ip, m, 9000);
                            if (c.Tamam) using (var ms = new MemoryStream(c.Veri)) using (var kaynak = Image.FromStream(ms)) img = new Bitmap(kaynak);
                            else hata = c["aciklama"].StartsWith("Bilinmeyen") ? "Önizleme için güncelleme gerekli" : c["aciklama"];
                        }
                        catch (Exception e) { hata = e.Message; }
                        try
                        {
                            BeginInvoke((Action)(() =>
                            {
                                if (img != null) { var eski = p.Onizleme; p.Onizleme = img; p.OnizlemeZaman = DateTime.Now; eski?.Dispose(); p.OnizlemeHata = ""; }
                                else p.OnizlemeHata = hata;
                                PcKart k; if (kartlar.TryGetValue(p.Ad, out k)) k.Invalidate();
                                if (ayarlar.Liste) denetci.Invalidate();
                            }));
                        }
                        catch { img?.Dispose(); }
                    });
                }
                finally { Interlocked.Exchange(ref onizleniyor, 0); }
            });
        }

        /// <summary>Bilgisayar arama kutusundaki yazıyla eşleşiyor mu (kutu boşsa hepsi eşleşir).</summary>
        bool AramayaUyar(Pc p)
        {
            var ara = araKutu.Text.Trim();
            return ara == "" || new[] { p.Baslik, p.Ad, p.Ip, Gruplar.Ad(p.Grup) }.Any(x => (x ?? "").IndexOf(ara, StringComparison.CurrentCultureIgnoreCase) >= 0);
        }

        /// <summary>Aramada görünen kartlar. "Tümünü seç" ve grup seçimi yalnız bunlara işler.</summary>
        List<PcKart> AramadakiKartlar(string grup = null) =>
            kartlar.Values.Where(k => AramayaUyar(k.Pc) && (grup == null || Gruplar.Liste[Gruplar.Sira(k.Pc.Grup)].Kod == grup)).ToList();

        void ListeyiCiz()
        {
            List<Pc> kopya;
            lock (pcKilit) kopya = pcler.OrderBy(p => Gruplar.Sira(p.Grup)).ThenByDescending(p => p.Acik).ThenBy(p => p.Baslik, StringComparer.CurrentCultureIgnoreCase).ToList();
            int toplam = kopya.Count, acik = kopya.Count(p => p.Acik);
            var ara = araKutu.Text.Trim();
            Func<Pc, bool> uyar = AramayaUyar;
            bool secimDustu = false;
            bool gruplu = kopya.Any(p => p.Grup != Gruplar.Varsayilan);
            izgara.SuspendLayout();
            foreach (var p in kopya)
            {
                PcKart k;
                if (!kartlar.TryGetValue(p.Ad, out k))
                {
                    k = new PcKart(p, false, ayarlar.Onizleme);
                    k.SecimDegisti += (s, e) => SecimGuncelle();
                    k.BuyutIstendi += (s, e) => Guvenli(() => EkranGoster(((PcKart)s).Pc));
                    k.DuzenleIstendi += (s, e) => Guvenli(() => Duzenle(((PcKart)s).Pc));
                    BirakmaHedefi(k);
                    k.MouseUp += (s, e) =>
                    {
                        if (e.Button != MouseButtons.Right) return;
                        // Seçili olmayan karta sağ tık: önceki seçim bırakılır, menü yalnız bu bilgisayar için açılır
                        var kk = (PcKart)s;
                        if (!kk.Secili)
                        {
                            secimDegisiyor = true;
                            try { foreach (var x in kartlar.Values) if (x != kk && x.Secili) x.Secili = false; kk.Secili = true; }
                            finally { secimDegisiyor = false; }
                            SecimGuncelle();
                        }
                        DigerMenu().ImlecteGoster(this);
                    };
                    kartlar[p.Ad] = k; izgara.Controls.Add(k);
                }
                k.Pc = p; k.Visible = uyar(p); k.Invalidate();
                // Aramada görünmeyen bilgisayar seçili kalmaz: komut ekranda görünmeyen bir bilgisayara gitmesin
                if (k.Secili && !uyar(p)) { bool onceki = secimDegisiyor; secimDegisiyor = true; try { k.Secili = false; } finally { secimDegisiyor = onceki; } secimDustu = true; }
            }
            foreach (var ad in kartlar.Keys.ToList())
                if (!kopya.Any(p => p.Ad.Equals(ad, StringComparison.OrdinalIgnoreCase))) { izgara.Controls.Remove(kartlar[ad]); kartlar[ad].Dispose(); kartlar.Remove(ad); }

            // Sıralama: gruplar, her grupta önce açık olanlar, sonra ada göre
            var kullanilan = new HashSet<string>();
            var listeGruplari = new List<PcListesi.Grup>();
            int i = 1;
            foreach (var grup in kopya.GroupBy(p => Gruplar.Liste[Gruplar.Sira(p.Grup)].Kod))
            {
                var uyeler = grup.ToList();
                var gorunen = uyeler.Where(uyar).ToList();
                int acikSayi = uyeler.Count(p => p.Acik);
                var bilgi = acikSayi + "/" + uyeler.Count + " açık";
                if (gorunen.Count > 0) listeGruplari.Add(new PcListesi.Grup { Kod = grup.Key, Ad = Gruplar.Ad(grup.Key), Bilgi = bilgi, Uyeler = gorunen });
                if (gruplu)
                {
                    GrupBaslik b;
                    if (!basliklar.TryGetValue(grup.Key, out b))
                    {
                        b = new GrupBaslik(grup.Key);
                        b.SecTiklandi += (s, e) => GrupSec(((GrupBaslik)s).Kod);
                        b.AdDegisti += (bb, ad) => Guvenli(() => GrupAdiDegistir(bb.Kod, ad));
                        b.SurukleBasladi += bb => { bb.DoDragDrop(new DataObject(GrupVerisi, bb.Kod), DragDropEffects.Move); HedefGrupVurgula(null); };
                        BirakmaHedefi(b);
                        basliklar[grup.Key] = b; izgara.Controls.Add(b);
                    }
                    b.Bilgi = bilgi; b.Visible = gorunen.Count > 0;
                    b.Invalidate();
                    izgara.Controls.SetChildIndex(b, i++); izgara.SetFlowBreak(b, true);
                    kullanilan.Add(grup.Key);
                }
                foreach (var p in uyeler) { var k = kartlar[p.Ad]; izgara.Controls.SetChildIndex(k, i++); izgara.SetFlowBreak(k, false); }
                var sonGorunen = gorunen.Count > 0 ? gorunen[gorunen.Count - 1] : uyeler[uyeler.Count - 1];
                foreach (var p in uyeler) izgara.SetFlowBreak(kartlar[p.Ad], p == sonGorunen); // sonraki grup / boşluk yeni satırda
            }
            foreach (var kod in basliklar.Keys.ToList())
                if (!kullanilan.Contains(kod)) { izgara.Controls.Remove(basliklar[kod]); basliklar[kod].Dispose(); basliklar.Remove(kod); }
            izgara.Controls.SetChildIndex(altBosluk, i);
            bosMesaj.Visible = !kopya.Any(uyar);
            bosMesaj.Text = toplam == 0 ? "Bilgisayarlar aranıyor.\nDiğer bilgisayarlarda Sem Ajan kurulu ve açık olmalı. Birkaç saniye içinde burada görünürler." : "Eşleşen bilgisayar yok.\n\"" + ara + "\" için sonuç bulunamadı.";
            GenislikleriAyarla();
            izgara.ResumeLayout();
            liste.BosBaslik = toplam == 0 ? "Bilgisayarlar aranıyor" : "Eşleşen bilgisayar yok";
            liste.BosAlt = toplam == 0 ? "Diğer bilgisayarlarda Sem Ajan kurulu ve açık olmalı. Birkaç saniye içinde burada görünürler." : "\"" + ara + "\" için sonuç bulunamadı.";
            liste.Ayarla(listeGruplari, gruplu);
            GrupSecimleriniGuncelle();

            var saatler = kopya.Where(p => p.Acik && p.SonDurum != null && p.SonDurum["otomatik"] != "0").Select(p => p.SonDurum["kapanma"]).Where(s => s.Length >= 5 && char.IsDigit(s[0])).Select(s => s.Substring(0, 5)).ToList();
            bugunKapanma = saatler.Count == 0 ? "Plan yok" : saatler.GroupBy(s => s).OrderByDescending(gr => gr.Count()).First().Key;
            pcAlt = toplam == 0 ? "Bilgisayarlar aranıyor…" :
                PcBilgi.IlkTarama && acik == 0 ? "Kontrol ediliyor…" :
                acik == 0 ? "Hepsi kapalı" :
                acik + " açık" + (toplam > acik ? ", " + (toplam - acik) + " kapalı" : "") + (saatler.Count == 0 || ToplantiAcik ? "" : " · " + bugunKapanma + (saatler.Distinct().Count() > 1 ? " civarı" : "") + " kapanır");
            menuPc.Rozet = toplam > 0 ? acik + "/" + toplam : ""; menuPc.Invalidate();
            SeridiGuncelle(kopya);
            arac.Invalidate();
            tepsi.Text = "Sem Ajan  ·  " + acik + " / " + toplam + " açık" + (ToplantiAcik ? " · toplantı" : "");
            DenetciGuncelle();
            Yerlestir();
            sonListeImza = ListeImzasi();
            sonCizim = DateTime.Now;
            if (secimDustu) SecimGuncelle();
        }

        void GrupSec(string kod)
        {
            var uyeler = AramadakiKartlar(kod);
            bool hepsi = uyeler.All(k => k.Secili);
            secimDegisiyor = true;
            try { foreach (var k in uyeler) k.Secili = !hepsi; } finally { secimDegisiyor = false; }
            SecimGuncelle();
        }

        void GrupSecimleriniGuncelle()
        {
            foreach (var b in basliklar.Values)
            {
                var uyeler = AramadakiKartlar(b.Kod);
                bool t = uyeler.Count > 0 && uyeler.All(k => k.Secili);
                if (t != b.TumuSecili) { b.TumuSecili = t; b.Invalidate(); }
            }
        }

        void SecimGuncelle()
        {
            if (secimDegisiyor) return;
            var n = kartlar.Values.Count(k => k.Secili);
            secimYazi.Text = n + " seçili";
            foreach (var b in islemDugmeleri) b.Enabled = n > 0 && !surenIslemler.Contains((string)b.Tag) && ((string)b.Tag != "Dosyalar" || n == 1);
            // Yüzen işlem çubuğu yalnız ızgara görünümünde, seçim varken; görünürken son kart sırası altında kalmasın diye ızgaraya alt boşluk
            bool goster = n > 0 && !ayarlar.Liste;
            if (islemCubugu.Visible != goster)
            {
                islemCubugu.Visible = goster;
                altBosluk.Height = goster ? islemCubugu.Height + Tema.S(24) : Tema.S(8);
            }
            GrupSecimleriniGuncelle();
            liste.Invalidate();
            DenetciGuncelle();
            Yerlestir();
        }

        /// <summary>Listede tıklama: düz tık yalnız bu, Ctrl ekle/çıkar, Shift aralık.</summary>
        void ListeTiklandi(Pc p, Keys tus)
        {
            if (!kartlar.TryGetValue(p.Ad, out var k)) return;
            secimDegisiyor = true;
            try
            {
                if ((tus & Keys.Control) != 0) k.Secili = !k.Secili;
                else if ((tus & Keys.Shift) != 0 && sonTiklanan != null)
                {
                    var l = liste.Sirali; int a = l.IndexOf(sonTiklanan), b = l.IndexOf(p);
                    if (a < 0) a = b;
                    foreach (var x in kartlar.Values) x.Secili = false;
                    for (int i = Math.Min(a, b); i <= Math.Max(a, b); i++) if (kartlar.TryGetValue(l[i].Ad, out var kk)) kk.Secili = true;
                }
                else { foreach (var x in kartlar.Values) if (x != k) x.Secili = false; k.Secili = true; }
            }
            finally { secimDegisiyor = false; }
            if ((tus & Keys.Shift) == 0) sonTiklanan = p;
            SecimGuncelle();
            OnizlemeYenile();
        }
        Pc sonTiklanan; bool secimDegisiyor;

        void Tost(string s)
        {
            if (InvokeRequired) { BeginInvoke((Action)(() => Tost(s))); return; }
            if (!Visible && !onizlemeModu) { try { tepsi.ShowBalloonTip(4000, "Sem Ajan", s, ToolTipIcon.None); } catch { } return; }
            bool yeni = !tost.Visible;
            bool hata = s.StartsWith("Hata") || s.Contains("başarısız") || System.Text.RegularExpressions.Regex.IsMatch(s, "(ama|eme)d[ıi]");
            bool uyari = !hata && (s.StartsWith("Yanlışlıkla") || s.Contains("kapalı") || s.Contains("yok."));
            bool basari = !hata && !uyari && new[] { "gönderildi", "tamamlandı", "kaydedildi", "eklendi", "güncellendi", "açıldı", "başladı", "kuruldu", "ulaştı" }.Any(k => s.IndexOf(k, StringComparison.CurrentCultureIgnoreCase) >= 0);
            tostIkonAd = hata ? Ik.Uyari : basari ? Ik.TikDaire : Ik.Bilgi; tostTon = hata ? Renk.Hata : uyari ? Renk.Turuncu : basari ? Renk.Yesil : Renk.Mavi;
            tostYazi.Text = s;
            // Yükseklik yazıya göre (1-3 satır)
            int yw = tost.Width - Tema.S(76), yh;
            using (var g = tostYazi.CreateGraphics()) yh = TextRenderer.MeasureText(g, s, tostYazi.Font, new Size(yw, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
            yh = Math.Min(yh, Tema.S(60));
            tost.Height = Math.Max(Tema.S(58), yh + Tema.S(34));
            int ic = tost.Height - Tema.S(8);
            tostIkon.Location = new Point(Tema.S(19), Tema.S(2) + (ic - tostIkon.Height) / 2);
            tostYazi.SetBounds(Tema.S(62), Tema.S(2) + (ic - yh) / 2, yw, yh + Tema.S(2));
            tostIkon.Invalidate();
            tost.Visible = true; tost.BringToFront(); tostZaman.Stop(); tostZaman.Interval = hata ? 12000 : 5000; tostZaman.Start();
            tost.AccessibleName = s;
            if (yeni) { tost.Top = TostHedefY() + (Tema.HareketVar ? Tema.S(12) : 0); tostAnim.Start(); }
        }

        void Kaydet(string s, int tur = 0, string detay = "")
        {
            if (InvokeRequired) { BeginInvoke((Action)(() => Kaydet(s, tur, detay))); return; }
            kayit.Ekle(new KayitListesi.Oge { Zaman = DateTime.Now, Metin = s, Tur = tur, Detay = detay ?? "" });
            if (!sayfaKayit.Visible && tur == 2) { menuKayit.Rozet = "!"; menuKayit.Invalidate(); }
        }

        List<Pc> Hedefler(bool sadeceAcik = true, bool tekBilgisayar = false)
        {
            var l = kartlar.Values.Where(k => k.Secili).Select(k => k.Pc).ToList();
            if (l.Count == 0) { MK.Bilgi(this, "Bilgisayar seçin", "Önce listeden işlem yapmak istediğiniz bilgisayarları seçin.", true); return null; }
            if (tekBilgisayar && l.Count != 1) { MK.Bilgi(this, "Tek bilgisayar seçin", "Bu işlem için yalnızca bir bilgisayar seçin.", true); return null; }
            return HedefAyir(l, sadeceAcik);
        }

        /// <summary>Verilen bilgisayarlardan kapalı olanları ayırır; hepsi kapalıysa söyler ve null döner.</summary>
        List<Pc> HedefAyir(List<Pc> l, bool sadeceAcik = true)
        {
            if (sadeceAcik)
            {
                var kapali = l.Where(p => !p.Acik).ToList();
                l = l.Where(p => p.Acik).ToList();
                if (l.Count == 0) { MK.Bilgi(this, "Bilgisayarlar kapalı", "Seçtiğiniz bilgisayarların hepsi kapalı.", true); return null; }
                return HedefKaydet(l, kapali);
            }
            return HedefKaydet(l, null);
        }

        /// <summary>Komutu bilgisayarlara aynı anda gönderir; sonucu tost olarak ve Etkinlik sayfasında gösterir.
        /// Bilgisayar işi arka plana aldıysa ("is" kimliği) "başladı" denir, bitince ayrıca bildirilir.</summary>
        void Uygula(string islem, List<Pc> hedef, Func<Pc, Mesaj> uret, int zamanAsimiMs = 8000, Action<Pc> basarili = null, int paralel = 16, Action bitti = null, Action<string> isBitti = null)
        {
            if (hedef == null || hedef.Count == 0) return;
            var atlanan = Atlananlar(hedef); sonHedefListe = null;
            var atlaNot = AtlananNotu(atlanan.Count);
            Kaydet(islem + ": " + string.Join(", ", hedef.Select(p => p.Baslik)));
            Tost(islem + ": " + hedef.Count + " bilgisayara gönderiliyor…" + atlaNot);
            var grup = new IsGrubu { Islem = islem, PcBitti = isBitti };
            Task.Run(() =>
            {
                int ok = 0, basladi = 0, bekleyen = 0; var hatalar = new List<string>();
                Parallel.ForEach(hedef, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, paralel) }, p =>
                {
                    try
                    {
                        var c = uret(p) is Mesaj m ? Baglanti.Gonder(p.Ip, m, zamanAsimiMs) : null;
                        if (c == null) return;
                        // Eski sürümdeki bilgisayar yeni komutu tanımaz: anlaşılır söylenir
                        var aciklama = !c.Tamam && c["aciklama"].StartsWith("Bilinmeyen komut") ? "Sem güncellenmeli (bu işlem eski sürümde yok)" : c["aciklama"];
                        Kaydet(p.Baslik + ": " + aciklama, c.Tamam ? (c["is"] != "" ? 0 : 1) : 2);
                        if (c.Tamam)
                        {
                            Interlocked.Increment(ref ok);
                            if (c["is"] != "") { Interlocked.Increment(ref basladi); IsTakibeAl(grup, p, c["is"]); }
                            else if (c["bekliyor"] == "1") Interlocked.Increment(ref bekleyen);
                            basarili?.Invoke(p);
                        }
                        else lock (hatalar) hatalar.Add(p.Baslik);
                    }
                    catch (Exception e) { Kaydet(p.Baslik + ": " + e.Message, 2); lock (hatalar) hatalar.Add(p.Baslik); }
                });
                var parca = new List<string>();
                int yapilan = ok - basladi - bekleyen;
                if (basladi > 0) parca.Add("başladı (" + basladi + "), bitince bildirilecek");
                if (yapilan > 0) parca.Add(yapilan + " bilgisayarda yapıldı");
                if (bekleyen > 0) parca.Add(bekleyen + " bilgisayarda oturum açılınca");
                if (hatalar.Count > 0) parca.Add(hatalar.Count + " hata (" + string.Join(", ", hatalar) + ")");
                if (parca.Count == 0) parca.Add("gönderilecek bilgisayar kalmadı");
                Tost(islem + ": " + string.Join(", ", parca) + atlaNot + (hatalar.Count > 0 ? ". Ayrıntı için tıklayın." : ""));
                if (atlanan.Count > 0) Kaydet(islem + ": " + atlanan.Count + " kapalı bilgisayar atlandı (" + string.Join(", ", atlanan.Select(p => p.Baslik)) + ")", 0);
                IsGrubuHazir(grup, basladi);
                try { bitti?.Invoke(); } catch { }
                Thread.Sleep(1500);
                try { BeginInvoke((Action)Yenile); } catch { }
            });
        }

        // ------------------------------------------------------------------ İşlemler
        void TumunuSec()
        {
            var gorunenler = AramadakiKartlar();
            bool hepsi = gorunenler.All(k => k.Secili);
            secimDegisiyor = true;
            try { foreach (var k in gorunenler) k.Secili = !hepsi; } finally { secimDegisiyor = false; }
            SecimGuncelle();
        }

        void DuyuruGonder(List<Pc> h)
        {
            if (surenIslemler.Contains("Duyuru")) { Tost("Önceki duyuru gönderiliyor, biraz bekleyin…"); return; }
            var atlanan = Atlananlar(h);
            // Kapalı bilgisayarlara açılınca (geçerlilik süresi içinde) gönderilir; geçmiş kapalıysa bekletilemez
            var ekNot = atlanan.Count == 0 ? "" : ayarlar.Duyurular ? atlanan.Count + " kapalı bilgisayara açılınca (" + DuyuruGecerlilikMetni + " içinde) gönderilecek." : atlanan.Count + " kapalı bilgisayara gitmeyecek (duyuru geçmişi kapalı).";
            using (var f = new DuyuruYazForm(h.Count, ekNot, h.Select(p => p.Baslik), oturumAcik))
            {
                if (!Visible) { f.StartPosition = FormStartPosition.CenterScreen; f.TopMost = true; f.ShowInTaskbar = true; }
                if ((Visible ? f.ShowDialog(this) : f.ShowDialog()) != DialogResult.OK) return;
                if (f.Tekrar != null) { TekrarEkle(f); Tost("Tekrarlayan duyuru eklendi. \"Tekrarlayan\" düğmesinden görebilirsiniz."); return; }
                var k = new DuyuruKaydi { Baslik = f.Baslik, Metin = f.Metin };
                k.Hedef = h.Concat(atlanan).Select(p => p.Ad).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (ayarlar.Duyurular) DuyuruGecmisi.Ekle(k);
                HedefKaydet(h, atlanan);
                if (h.Count == 0) { Kaydet("Duyuru: bilgisayarlar açılınca gönderilecek (" + string.Join(", ", atlanan.Select(p => p.Baslik)) + ")", 0); Tost("Duyuru: açık bilgisayar yok, " + atlanan.Count + " bilgisayara açılınca gönderilecek."); return; }
                DuyuruYolla(k, h);
            }
        }

        void DuyuruYolla(DuyuruKaydi k, List<Pc> h)
        {
            if (h.Count == 0 || !SurenIslem("Duyuru")) return;
            Uygula("Duyuru", h, p => { var x = new Mesaj("DUYURU"); x["baslik"] = k.Baslik; x["metin"] = k.Metin; x["id"] = k.Id; return x; }, 8000,
                p => { DuyuruGecmisi.Ulasti(k.Id, p.Ad); try { BeginInvoke((Action)(() => { if (sayfaDuyuru.Visible) DuyurulariCiz(); })); } catch { } },
                bitti: () => SurenBitti("Duyuru"));
        }

        // ------------------------------------------------------------------ Süren işlem koruması
        // Kilitle/Duyuru gibi işlemler cevap gelene kadar ikinci kez gönderilmez; varsa ilgili düğme soluk görünür.
        readonly HashSet<string> surenIslemler = new HashSet<string>();

        bool SurenIslem(string ad)
        {
            if (!surenIslemler.Add(ad)) { Tost(ad + " gönderiliyor, cevap bekleniyor…"); return false; }
            foreach (var b in islemDugmeleri) if (Equals(b.Tag, ad)) b.Enabled = false;
            DenetciGuncelle();
            return true;
        }

        void SurenBitti(string ad)
        {
            try { BeginInvoke((Action)(() => { surenIslemler.Remove(ad); foreach (var b in islemDugmeleri) if (Equals(b.Tag, ad)) b.Enabled = true; DenetciGuncelle(); })); } catch { }
        }

        void DuyurulariCiz()
        {
            var l = DuyuruGecmisi.Liste;
            var sec = duyurular.SelectedIndex;
            duyurular.BeginUpdate(); duyurular.Items.Clear();
            foreach (var k in l) duyurular.Items.Add(k);
            duyurular.EndUpdate();
            if (l.Count == 0) duyurular.Invalidate();
        }

        string GorunenAd(string ad) { lock (pcKilit) return pcler.FirstOrDefault(p => p.Ad.Equals(ad, StringComparison.OrdinalIgnoreCase))?.Baslik ?? ad; }

        void DuyuruDetay(DuyuruKaydi k)
        {
            using (var f = new DuyuruDetayForm(k, GorunenAd))
            {
                if (f.ShowDialog(this) != DialogResult.OK || !f.TekrarGonder) return;
                // Okumayanlar: ulaştığı hâlde okumayanlar ve gönderirken kapalı olup ulaşmayanlar
                Func<Pc, bool> hedefte = p => (k.Ulasan.Contains(p.Ad, StringComparer.OrdinalIgnoreCase) || k.Hedef.Contains(p.Ad, StringComparer.OrdinalIgnoreCase)) && !k.Okuyan.ContainsKey(p.Ad);
                List<Pc> h, kapali; lock (pcKilit) { h = pcler.Where(p => p.Acik && hedefte(p)).ToList(); kapali = pcler.Where(p => !p.Acik && hedefte(p)).ToList(); }
                if (h.Count == 0) { Tost("Okumayan bilgisayarların hepsi şu an kapalı."); return; }
                HedefKaydet(h, kapali);
                DuyuruYolla(k, h);
            }
        }

        /// <summary>Dosya ve klasör gönderir. Dosyalar sırayla gider (bir anda tek dosya bellekte; Müdür bilgisayarı zayıf),
        /// her dosya en çok 4 bilgisayara aynı anda; bilgisayarda yalnız son dosyada tek bildirim kartı çıkar.</summary>
        void DosyaGonder(string[] dosyalar, List<Pc> hedef = null)
        {
            var h = hedef == null ? Hedefler() : HedefAyir(hedef); if (h == null) return;
            var atlanan = Atlananlar(h);
            if (dosyalar == null)
            {
                int sec = MK.Secim(this, "Dosya gönder", "Ne gönderilsin?",
                    ("Dosya seç…", "Bir ya da birden çok dosya", Ik.Belge),
                    ("Klasör seç…", "Klasör, içindekilerle birlikte (alt klasörler korunur)", Ik.Klasor));
                if (sec < 0) return;
                if (sec == 0)
                    using (var o = new OpenFileDialog { Multiselect = true, Title = "Gönderilecek dosyaları seçin" })
                        if (o.ShowDialog(this) != DialogResult.OK) return; else dosyalar = o.FileNames;
                else
                    using (var o = new KlasorSecici { Description = "Gönderilecek klasörü seçin" })
                        if (o.ShowDialog(this) != DialogResult.OK) return; else dosyalar = new[] { o.SelectedPath };
            }
            // (tam yol, Sem Dosyalar içindeki alt klasör)
            var liste = new List<(string Yol, string Alt)>();
            try
            {
                foreach (var d in dosyalar)
                {
                    if (File.Exists(d)) liste.Add((d, ""));
                    else if (Directory.Exists(d))
                    {
                        var kok = Path.GetDirectoryName(d.TrimEnd('\\')) ?? "";
                        foreach (var f in Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories))
                        {
                            if ((File.GetAttributes(f) & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                            var dir = Path.GetDirectoryName(f) ?? "";
                            liste.Add((f, dir.Length > kok.Length ? dir.Substring(kok.Length).Trim('\\') : ""));
                            if (liste.Count > 2000) break;
                        }
                    }
                }
            }
            catch (Exception e) { MK.Bilgi(this, "Klasör okunamadı", e.Message, true); return; }
            if (liste.Count == 0) { Tost("Gönderilecek dosya yok."); return; }
            if (liste.Count > 2000) { MK.Bilgi(this, "Çok fazla dosya", "En çok 2000 dosya gönderilebilir. Klasörü küçültün ya da zip yapıp gönderin.", true); return; }
            long toplamBoyut = liste.Sum(x => new FileInfo(x.Yol).Length);
            var buyuk = liste.Where(x => new FileInfo(x.Yol).Length > Sabitler.MaxCerceve - 1024 * 1024).ToList();
            var klasorAdlari = liste.Where(x => x.Alt != "").Select(x => x.Alt.Split('\\')[0]).Distinct().ToList();
            var ozet = liste.Count + " dosya (" + (toplamBoyut / (1024.0 * 1024.0)).ToString("0.#") + " MB)" + (klasorAdlari.Count > 0 ? ", klasör: " + string.Join(", ", klasorAdlari) : "");
            var kime = string.Join(", ", h.Take(6).Select(p => p.Baslik)) + (h.Count > 6 ? " ve " + (h.Count - 6) + " bilgisayar daha" : "");
            if (MK.Sor(this, "Dosya gönderilsin mi?", ozet + "\n\nKime: " + kime + AtlananNotu(atlanan.Count) + "\nYeri: masaüstündeki \"Sem Dosyalar\" klasörü" +
                "\n\n" + string.Join("\n", liste.Take(5).Select(x => Path.Combine(x.Alt, Path.GetFileName(x.Yol)))) + (liste.Count > 5 ? "\n…" : "") +
                (buyuk.Count > 0 ? "\n\n" + buyuk.Count + " dosya 400 MB'tan büyük olduğu için gönderilmeyecek." : ""), "Gönder") != true) return;
            foreach (var b in buyuk) Kaydet(Path.GetFileName(b.Yol) + ": çok büyük (en fazla 400 MB)", 2);
            liste = liste.Except(buyuk).ToList();
            if (liste.Count == 0) return;
            if (!SurenIslem("Dosya gönder")) return;
            Kaydet("Dosya gönder (" + liste.Count + "): " + string.Join(", ", h.Select(p => p.Baslik)));
            Tost("Dosyalar gönderiliyor: " + liste.Count + " dosya, " + h.Count + " bilgisayar…" + AtlananNotu(atlanan.Count));
            Task.Run(() =>
            {
                var hatalar = h.ToDictionary(p => p, p => new List<string>());
                var son = DateTime.Now;
                try
                {
                    for (int i = 0; i < liste.Count; i++)
                    {
                        var (yol, alt) = liste[i];
                        var ad = Path.GetFileName(yol);
                        byte[] veri;
                        try { veri = File.ReadAllBytes(yol); }
                        catch (Exception e) { Kaydet(ad + ": okunamadı (" + e.Message + ")", 2); continue; }
                        bool sonDosya = i == liste.Count - 1;
                        Parallel.ForEach(h, new ParallelOptions { MaxDegreeOfParallelism = 4 }, p =>
                        {
                            try
                            {
                                var m = new Mesaj("DOSYA_GONDER") { Veri = veri }; m["ad"] = ad; m["alt"] = alt;
                                if (sonDosya) m["toplam"] = liste.Count.ToString(); else m["sessiz"] = "1";
                                var c = Baglanti.Gonder(p.Ip, m, 120000);
                                if (!c.Tamam) lock (hatalar) hatalar[p].Add(ad + ": " + c["aciklama"]);
                            }
                            catch (Exception e) { lock (hatalar) hatalar[p].Add(ad + ": " + e.Message); }
                        });
                        // İlerleme en çok 3 saniyede bir
                        if (!sonDosya && liste.Count > 1 && (DateTime.Now - son).TotalSeconds >= 3) { son = DateTime.Now; Tost("Dosyalar gönderiliyor: " + (i + 1) + "/" + liste.Count + " (" + ad + ")"); }
                    }
                }
                finally { SurenBitti("Dosya gönder"); }
                int tamam = 0;
                foreach (var kv in hatalar)
                {
                    if (kv.Value.Count == 0) { tamam++; Kaydet(kv.Key.Baslik + ": " + liste.Count + " dosya Sem Dosyalar'a kondu", 1); }
                    else Kaydet(kv.Key.Baslik + ": " + kv.Value.Count + " dosya gönderilemedi (" + string.Join("; ", kv.Value.Take(3)) + (kv.Value.Count > 3 ? "; …" : "") + ")", 2);
                }
                var hatali = hatalar.Where(x => x.Value.Count > 0).Select(x => x.Key.Baslik).ToList();
                Tost("Dosya gönder: " + tamam + " bilgisayarda yapıldı" + (hatali.Count > 0 ? ", " + hatali.Count + " hata (" + string.Join(", ", hatali) + ")" : "") + AtlananNotu(atlanan.Count) + (hatali.Count > 0 ? ". Ayrıntı için tıklayın." : ""));
            });
        }

        void DosyaAl()
        {
            var h = Hedefler(true, true); if (h == null) return;
            using (var f = new DosyaTarayici(h[0])) f.ShowDialog(this);
        }

        /// <summary>Basılı tutularak onaylanır: ekranda 1 dakikalık geri sayım çıkar, sonra kapanır.</summary>
        /// <summary>Kapat/yeniden başlat hedefleri: "Tümünü seç" yapılınca bu (Müdür) bilgisayar çıkarılır;
        /// yalnız bu bilgisayar seçiliyse ayrıca onay istenir.</summary>
        List<Pc> GucHedefleri(bool yeniden)
        {
            var h = Hedefler(); if (h == null) return null;
            var bu = h.Where(BuPc).ToList();
            if (bu.Count == 0) return h;
            if (bu.Count < h.Count)
            {
                Kaydet("Bu bilgisayar (" + bu[0].Baslik + ") " + (yeniden ? "yeniden başlatılmadı" : "kapatılmadı") + ": yönetim ekranının açık olduğu bilgisayar toplu işlemden çıkarılır", 0);
                return HedefKaydet(h.Where(p => !BuPc(p)).ToList(), Atlananlar(h));
            }
            if (MK.Sor(this, yeniden ? "Bu bilgisayar yeniden başlatılsın mı?" : "Bu bilgisayar kapatılsın mı?",
                "Seçili bilgisayar, şu an kullandığınız bilgisayar (" + bu[0].Baslik + "). Yönetim ekranı da kapanır.", yeniden ? "Yeniden başlat" : "Kapat", true) != true) return null;
            return h;
        }

        void Kapat(bool yeniden, int gecikme)
        {
            var h = GucHedefleri(yeniden); if (h == null) return;
            Uygula(yeniden ? "Yeniden başlat (1 dk sonra)" : "Kapat (1 dk sonra)", h, p => { var m = new Mesaj("KAPAT"); m["tip"] = yeniden ? "yeniden" : "kapat"; m["gecikme"] = gecikme.ToString(); return m; });
        }

        void HemenKapat()
        {
            var h = GucHedefleri(false); if (h == null) return;
            if (MK.Sor(this, "Hemen kapatılsın mı?", string.Join(", ", h.Select(p => p.Baslik)) + "\n\nUyarı gösterilmez, açık dosyalar kaydedilmeden kapanır.", "Hemen kapat", true) != true) return;
            Uygula("Hemen kapat", h, p => { var m = new Mesaj("KAPAT"); m["tip"] = "kapat"; m["gecikme"] = "0"; return m; });
        }

        void KapatmayiIptal()
        {
            var h = Hedefler(); if (h == null) return;
            Uygula("Bekleyen kapatmayı iptal", h, p => new Mesaj("KAPAT_IPTAL"));
        }

        void Kilitle()
        {
            var h = Hedefler(); if (h == null) return;
            if (!SurenIslem("Kilitle")) return;
            Uygula("Kilitle", h, p => new Mesaj("KILITLE"), bitti: () => SurenBitti("Kilitle"));
        }

        void Uyandir()
        {
            var h = Hedefler(false); if (h == null) return;
            var kapali = h.Where(p => !p.Acik).ToList();
            if (kapali.Count == 0) { Tost("Seçili bilgisayarların hepsi zaten açık."); return; }
            Task.Run(() =>
            {
                var gonderilen = new List<Pc>(); var macsiz = new List<string>();
                foreach (var p in kapali)
                {
                    try { Baglanti.Uyandir(p.Mac); gonderilen.Add(p); Kaydet(p.Baslik + ": açma sinyali gönderildi", 0); }
                    catch (Exception e) { macsiz.Add(p.Baslik); Kaydet(p.Baslik + ": " + e.Message + " (bilgisayar bir kez açıkken panelde görünmeli)", 2); }
                }
                if (gonderilen.Count == 0) { Tost("Açma sinyali gönderilemedi: " + string.Join(", ", macsiz) + " için MAC adresi bilinmiyor."); return; }
                Tost("Açma sinyali " + gonderilen.Count + " bilgisayara gönderildi" + (macsiz.Count > 0 ? " · " + macsiz.Count + " için MAC bilinmiyor (" + string.Join(", ", macsiz) + ")" : "") + ". 3 dakika sonra sonucu bildirilecek.");
                // 3 dakika sonra: hangileri açıldı (durum taraması 10 saniyede bir sürüyor)
                Thread.Sleep(TimeSpan.FromMinutes(3));
                var acilan = gonderilen.Where(p => p.Acik).Select(p => p.Baslik).ToList();
                var acilmayan = gonderilen.Where(p => !p.Acik).Select(p => p.Baslik).ToList();
                var metin = "Uyandır: " + (acilan.Count > 0 ? acilan.Count + " açıldı" : "hiçbiri açılmadı") +
                    (acilmayan.Count > 0 ? (acilan.Count > 0 ? ", " + acilmayan.Count + " açılmadı (" : " (") + string.Join(", ", acilmayan) + "; Wake-on-LAN kapalı olabilir)" : "");
                Kaydet(metin, acilmayan.Count > 0 ? 2 : 1); Tost(metin);
            });
        }

        static bool YoneticiPc(Pc p) =>
            p.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase) || p.SonDurum?["yonetici"] == "1";

        /// <summary>Günler, kapanma saatleri, sabah açılma ve her bilgisayarın açılsın/kapansın seçimi tek ekranda.</summary>
        void AcilisKapanis()
        {
            List<Pc> tum; lock (pcKilit) tum = pcler.ToList();
            var liste = tum.Where(p => !YoneticiPc(p)).ToList();
            var a = YonetimAyar.Oku();
            if (!a.AcKapTanimli)
            {
                // İlk açılışta bilgisayarlardaki mevcut ayarlarla doldur
                var ornek = liste.Select(p => p.SonDurum).FirstOrDefault(d => d != null && d.Alan.ContainsKey("kapanma_pzt"));
                if (ornek != null)
                {
                    for (int g = 0; g < 7; g++) a.Kapanma[g] = ornek["kapanma_" + AjanAyar.GunKod[g]];
                    int n;
                    if (int.TryParse(ornek["uyari_dk"], out n)) a.UyariDk = n;
                    if (int.TryParse(ornek["ertele_dk"], out n)) a.ErteleDk = n;
                    if (int.TryParse(ornek["ertele_hak"], out n)) a.ErteleHak = n;
                }
                foreach (var p in liste.Where(p => p.SonDurum != null && p.SonDurum["otomatik"] == "0")) a.Kapanmayan.Add(p.Ad);
                var bu = BuPc()?.SonDurum;
                if (bu != null && bu["sabah_saat"] != "") for (int g = 0; g < 7; g++) a.Acilis[g] = a.Kapanma[g] != "" ? bu["sabah_saat"] : "";
            }
            using (var f = new AcKapForm(a, tum, YoneticiPc))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                // Görünen özellikler (Ayarlar) bu arada değişmiş olabilir; yalnızca açılış/kapanış alanları alınır.
                var y = YonetimAyar.Oku();
                y.AcKapTanimli = true; y.Kapanma = a.Kapanma; y.UyariDk = a.UyariDk; y.ErteleDk = a.ErteleDk; y.ErteleHak = a.ErteleHak;
                y.AcilistaAc = a.AcilistaAc; y.SabahSaat = a.SabahSaat; y.Acilmayan = a.Acilmayan; y.Kapanmayan = a.Kapanmayan; y.Sabah = a.Sabah;
                y.Acilis = a.Acilis; y.AcilisOzel = a.AcilisOzel; y.KapanisOzel = a.KapanisOzel; y.YoneticiAyarli = a.YoneticiAyarli;
                y.Yaz(); ayarlar = y;
                OzellikleriUygula();
                Kaydet("Açılış ve kapanış ayarları kaydedildi", 1);
                Tost("Kaydedildi. Açık bilgisayarlara birkaç saniye içinde, kapalı olanlara açıldıklarında uygulanır.");
                Task.Run(() => { try { Yenile(); } catch { } });
            }
        }

        class AcKapPlan { public Mesaj Sabah; public string Imza; }

        /// <summary>Tüm bilgisayarlara gidecek sabah açılma planı (yalnızca yönetici bilgisayarı açılışta gönderir).</summary>
        static AcKapPlan AcKapPlani(YonetimAyar a, List<Pc> kopya)
        {
            if (!a.AcKapTanimli) return null;
            var m = new Mesaj("SABAH_PLANI");
            m["saat"] = ""; m["gunler"] = a.AcikGunler; m["acilis"] = a.AcilistaAc ? "1" : "0";
            m["saatler"] = string.Join(",", Enumerable.Range(0, 7).Where(g => a.Kapanma[g] != "" && a.Acilis[g] != "").Select(g => g + "=" + a.Acilis[g]));
            bool saatli = m["saatler"] != "" || a.AcilisOzel.Count > 0;
            // Özel saati olan bilgisayar "MAC@08:30" olarak gider; o bilgisayar her açık gün kendi saatinde açılır
            m["macler"] = (a.AcilistaAc || saatli)
                ? string.Join(";", kopya.Where(p => !YoneticiPc(p) && p.Mac != "" && !a.Acilmayan.Contains(p.Ad))
                    .Select(p => p.Mac + (a.AcilisOzel.TryGetValue(p.Ad, out var o) ? "@" + o : "")).Distinct().OrderBy(x => x))
                : "";
            return new AcKapPlan { Sabah = m, Imza = m["saat"] + "|" + m["gunler"] + "|" + m["macler"] + "|" + m["acilis"] + "|" + m["saatler"] };
        }

        void AcKapEsitle(YonetimAyar a, AcKapPlan plan, Pc p, Mesaj d)
        {
            if (d.Alan.ContainsKey("sabah_acilis"))
            {
                var imza = d["sabah_saat"] + "|" + d["sabah_gunler"] + "|" + d["sabah_macler"] + "|" + d["sabah_acilis"] + "|" + d["sabah_saatler"];
                if (imza != plan.Imza) try { Baglanti.Gonder(p.Ip, plan.Sabah, 4000); } catch { }
            }
            if (!d.Alan.ContainsKey("kapanma_pzt")) return;
            // Müdür bilgisayarına, bu ekrandan kapanışı ayarlanmadıysa dokunulmaz (kapanmaz)
            if (YoneticiPc(p) && !a.YoneticiAyarli) return;
            string oto = a.Kapanmayan.Contains(p.Ad) ? "0" : "1";
            // Bilgisayara özel kapanma saati varsa açık günlerin hepsinde o; "Hiç" ise gün ayarı korunur, otomatik kapanma kapalı
            Func<int, string> saat = g => a.Kapanma[g] == "" ? "" : a.KapanisOzel.TryGetValue(p.Ad, out var o) && oto == "1" ? o : a.Kapanma[g];
            bool farkli = d["otomatik"] != oto || d["uyari_dk"] != a.UyariDk.ToString() || d["ertele_dk"] != a.ErteleDk.ToString() || d["ertele_hak"] != a.ErteleHak.ToString();
            for (int g = 0; g < 7; g++) if (d["kapanma_" + AjanAyar.GunKod[g]] != saat(g)) farkli = true;
            if (!farkli) return;
            var m = new Mesaj("AYAR");
            for (int g = 0; g < 7; g++) m["kapanma_" + AjanAyar.GunKod[g]] = saat(g);
            m["uyari_dk"] = a.UyariDk.ToString(); m["ertele_dk"] = a.ErteleDk.ToString(); m["ertele_hak"] = a.ErteleHak.ToString(); m["otomatik"] = oto;
            try { if (Baglanti.Gonder(p.Ip, m, 4000).Tamam) Kaydet(p.Baslik + ": açılış ve kapanış ayarları uygulandı", 1); } catch { }
        }

        void BugunKapatma()
        {
            var h = Hedefler(); if (h == null) return;
            int s = MK.Secim(this, "Bugünkü kapanma", "Seçili " + h.Count + " bilgisayar bugün ne yapsın?",
                ("Bugün kapanmasın", "Yarın normal saatine döner", Ik.Duraklat),
                ("Normal saatinde kapansın", "Daha önce verilen iptali geri alır", Ik.Guc));
            if (s < 0) return;
            if (s == 0) BugunKapanmasin(h);
            else Uygula("Normal saatinde kapansın", h, p => { var m = new Mesaj("BUGUN_KAPATMA"); m["deger"] = "0"; return m; });
        }

        /// <summary>Tek istek: bugünkü otomatik kapanma ve bekleyen yönetici kapatması birlikte iptal edilir.
        /// geriAl: işlem bitince "Geri al" bildirimi çıkar (saatin yanındaki hızlı panelden).</summary>
        void BugunKapanmasin(List<Pc> h, bool geriAl = false)
        {
            if (h.Count == 0) { Tost("Açık bilgisayar yok."); return; }
            var liste = h;
            Uygula("Bugün kapanmasın", h, p => { var m = new Mesaj("BUGUN_KAPATMA"); m["deger"] = "1"; m["iptal"] = "1"; return m; }, bitti: !geriAl ? (Action)null : () =>
            {
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        try
                        {
                            new Sem.Ajan.BildirimForm("Bugün kapanmayacak", liste.Count + " bilgisayar bugün otomatik kapanmayacak. Geri almak için tıklayın.", Ik.Duraklat, Renk.Turuncu,
                                () => Guvenli(() => { HedefKaydet(null, null); Uygula("Kapanma geri açıldı", liste, p => { var m = new Mesaj("BUGUN_KAPATMA"); m["deger"] = "0"; return m; }); })).Show();
                        }
                        catch { }
                    }));
                }
                catch { }
            });
        }

        void DuvarKagidi()
        {
            var h = Hedefler(); if (h == null) return;
            int s = MK.Secim(this, "Duvar kâğıdı", "Seçili bilgisayarların duvar kâğıdı ve kilit ekranı. Biri değiştirirse program geri getirir.",
                ("Otomatik", "Mevsim manzarası; özel günlerde (23 Nisan, 2 Nisan, 24 Kasım…) o güne özel tasarım", Ik.Parilti),
                ("Kurumsal", "Mevsim manzarası, 15 günde bir değişir", Ik.Ev),
                ("Gece", "Çok koyu, neredeyse siyah; yalnızca seçtiğiniz bilgisayarlara", Ik.Yildiz),
                ("Bilgisayardan resim seç…", "JPG, PNG ya da BMP", Ik.Resim));
            if (s < 0) return;
            if (s == 3)
            {
                byte[] veri;
                using (var o = new OpenFileDialog { Filter = "Resimler|*.jpg;*.jpeg;*.png;*.bmp", Title = "Duvar kâğıdı seçin" })
                {
                    if (o.ShowDialog(this) != DialogResult.OK) return;
                    veri = File.ReadAllBytes(o.FileName);
                }
                Uygula("Duvar kâğıdı", h, p => { var m = new Mesaj("DUVAR") { Veri = veri }; m["koru"] = "1"; m["kilit"] = "1"; return m; }, 30000);
                return;
            }
            int o2 = MK.Secim(this, "Bilgisayarın adı", "Tasarımın sağ üst köşesinde bilgisayara verdiğiniz ad (ör. \"Terapi 2\") görünsün mü?",
                ("Adıyla birlikte", "Sorun bildirirken hangi bilgisayar olduğu karışmaz", Ik.Etiket),
                ("Sadece tasarım", "Köşede ad yazmaz", Ik.Resim));
            if (o2 < 0) return;
            if (s == 2)
            {
                Uygula("Duvar kâğıdı: gece", h, p => { var m = new Mesaj("DUVAR_TASARIM"); m["kip"] = "gece"; m["oda"] = o2 == 0 ? "1" : "0"; m["ton"] = "koyu"; m["kilit"] = "1"; m["koru"] = "1"; return m; }, 30000);
                return;
            }
            int o3 = MK.Secim(this, "Renk", "Duvar kâğıdı açık mı koyu mu olsun?",
                ("Otomatik", "Windows koyu temadaysa akşam manzarası, değilse sırayla", Ik.Parilti),
                ("Koyu", "Hep gece ve akşam manzarası, göz yormaz", Ik.Yildiz),
                ("Mevsim sırası", "Gündüz ve akşam manzaraları 15 günde bir döner", Ik.Gunes));
            if (o3 < 0) return;
            string kip = s == 0 ? "otomatik" : "kurumsal", ton = o3 == 0 ? "otomatik" : o3 == 1 ? "koyu" : "";
            Uygula("Duvar kâğıdı: " + (s == 0 ? "otomatik" : "kurumsal") + (ton == "koyu" ? ", koyu" : ton == "otomatik" ? ", tema" : ""), h, p => { var m = new Mesaj("DUVAR_TASARIM"); m["kip"] = kip; m["oda"] = o2 == 0 ? "1" : "0"; m["ton"] = ton; m["kilit"] = "1"; m["koru"] = "1"; return m; }, 30000);
        }

        /// <summary>
        /// Ana bilgisayarda kurulu Canon yazıcının sürücüsünü alır ve seçili bilgisayarlara aynı ad ve IP ile kurar.
        /// Ana bilgisayarda yazıcı yoksa elle sürücü klasörü seçilen eski pencereye düşer.
        /// </summary>
        void DosyaBul()
        {
            if (!Yetki()) return;
            List<Pc> tum; lock (pcKilit) tum = pcler.ToList();
            using (var f = new DosyaBulForm(tum)) f.ShowDialog(this);
        }

        /// <summary>Yeni bilgisayar: seçilen programlar, yazıcı ve duvar kâğıdı tek onayla sıraya girer.</summary>
        void BilgisayarHazirla()
        {
            var h = Hedefler(); if (h == null) return;
            HazirlaForm f;
            using (f = new HazirlaForm(h.Count == 1 ? h[0].Baslik : h.Count + " bilgisayar", ayarlar.HazirlaProgramlar, ayarlar.Yazici)) f.ShowDialog(this);
            if (!f.Onaylandi) return;
            var programlar = f.Programlar; bool yazici = f.Yazici, sabitle = f.Sabitle, duvar = f.Duvar;
            if (programlar.Count > 0) { ayarlar.HazirlaProgramlar = string.Join(",", programlar.Select(x => x.id)); ayarlar.Yaz(); }
            if (duvar)
                Uygula("Duvar kâğıdı: kurumsal", h, p => { var m = new Mesaj("DUVAR_TASARIM"); m["kip"] = "kurumsal"; m["oda"] = "1"; m["ton"] = "otomatik"; m["kilit"] = "1"; m["koru"] = "1"; return m; }, 30000);
            if (programlar.Count > 0)
                Uygula("Programları kur", h, p =>
                {
                    if (programlar.Count == 1) { var w = new Mesaj("PROGRAM_WINGET"); w["id"] = programlar[0].id; w["ad"] = programlar[0].ad; w["islem"] = "kur"; return w; }
                    var m = new Mesaj("PROGRAM_TOPLU"); m["liste"] = string.Join("\n", programlar.Select(x => "kur\t" + x.id + "\t" + x.ad)); return m;
                });
            if (yazici) YaziciKur(h, sabitle);
        }

        void YaziciKur()
        {
            var h = Hedefler(); if (h == null) return;
            YaziciKur(h, false);
        }

        /// <param name="sabitle">Kurulum bilgisayarda bitince yazıcı orada sabitlenir.</param>
        void YaziciKur(List<Pc> h, bool sabitle)
        {
            Tost("Yazıcı sürücüsü bu bilgisayardan alınıyor…");
            Task.Run(() =>
            {
                Mesaj paket = null; string hata = null;
                try { paket = Baglanti.Gonder("127.0.0.1", new Mesaj("YAZICI_PAKET"), 120000); if (!paket.Tamam) hata = paket["aciklama"]; }
                catch (Exception e) { hata = e.Message; }
                BeginInvoke((Action)(() => Guvenli(() => YaziciKurDevam(h, paket, hata, sabitle))));
            });
        }

        void YaziciKurDevam(List<Pc> h, Mesaj paket, string hata, bool sabitle)
        {
            tost.Visible = false;
            if (hata != null || paket?.Veri == null)
            {
                if (!string.IsNullOrEmpty(hata)) Kaydet("Yazıcı sürücüsü alınamadı: " + hata, 2);
                var secim = MK.Sor(this, "Sürücü alınamadı", "Bu bilgisayardaki Canon yazıcının sürücüsü okunamadı (ayrıntı Etkinlik sayfasında).\n\nCanon'un sitesinden indirdiğiniz sürücü klasörünü seçerek de kurabilirsiniz.", "Klasör seç");
                if (secim == true) YaziciKurElle(h, sabitle);
                return;
            }
            string ad = paket["ad"], surucu = paket["surucu"], ip = paket["ip"];
            if (string.IsNullOrWhiteSpace(ip))
            {
                ip = Diyalog.Metin(this, "Yazıcının IP adresi", "Yazıcının IP adresi okunamadı. Doğruysa devam edin; değilse yazıcının ekranında Menü > Ağ ayarları bölümünde yazar.", YaziciForm.VarsayilanIp, "Devam");
                if (string.IsNullOrWhiteSpace(ip)) return;
            }
            var mb = paket.Veri.Length / (1024.0 * 1024.0);
            if (MK.Sor(this, "Yazıcı kurulsun mu?", ad + "\nSürücü: " + surucu + "\nIP: " + ip + "  ·  " + mb.ToString("0.#") + " MB\n\n" +
                h.Count + " bilgisayara bu bilgisayardaki sürücünün aynısı kurulacak.", "Kur") != true) return;
            var veri = paket.Veri;
            Uygula("Yazıcı kur", h, p => { var m = new Mesaj("YAZICI_KUR") { Veri = veri }; m["ip"] = ip; m["ad"] = ad; m["surucu"] = surucu; return m; }, 180000,
                isBitti: sabitle ? KurulunceSabitle(h, ip) : null);
        }

        /// <summary>Sabitleme diğer yazıcıları sildiği için yalnız kurulum hatasız bitince gönderilir.</summary>
        Action<string> KurulunceSabitle(List<Pc> h, string ip) => pcAd =>
        {
            var p = h.FirstOrDefault(x => x.Ad.Equals(pcAd, StringComparison.OrdinalIgnoreCase)); if (p == null) return;
            string sorun = "";
            try { var a = new Mesaj("AYAR"); a["yazici_kilit"] = "1"; a["yazici_ip"] = ip; var c = Baglanti.Gonder(p.Ip, a, 8000); if (!c.Tamam) sorun = c["aciklama"]; }
            catch (Exception e) { sorun = e.Message; }
            Kaydet(p.Baslik + (sorun == "" ? ": yazıcı sabitlendi" : ": yazıcı sabitlenemedi, " + sorun), sorun == "" ? 0 : 2);
        };

        void YaziciSabitle()
        {
            var h = Hedefler(); if (h == null) return;
            int acik = h.Count(p => p.SonDurum?["yazici_kilit"] == "1");
            int s = MK.Secim(this, "Yazıcıyı sabitle",
                h.Count + " bilgisayar" + (acik > 0 ? " (" + acik + " tanesinde şu an açık)" : "") + ".\n\n" +
                "Açıkken yalnız Canon (" + YaziciForm.VarsayilanIp + ") ve Microsoft Print to PDF kalır; yönetici bilgisayarında USB yazıcılar (Brother) da kalır. " +
                "Eklenen diğer yazıcılar ve Canon kopyaları birkaç dakika içinde silinir, \"Yazıcı ekle\" kapanır, Canon sabit IP portuna alınır.",
                ("Sabitle", "Yalnız Canon ve PDF kalsın", Ik.Kalkan),
                ("Serbest bırak", "Yazıcı eklemeye yeniden izin ver", Ik.Kilit));
            if (s < 0) return;
            bool ac = s == 0;
            Uygula(ac ? "Yazıcıyı sabitle" : "Yazıcı serbest", h, p => { var m = new Mesaj("AYAR"); m["yazici_kilit"] = ac ? "1" : "0"; m["yazici_ip"] = YaziciForm.VarsayilanIp; return m; });
        }

        void YaziciKurElle(List<Pc> h, bool sabitle = false)
        {
            using (var f = new YaziciForm(h.Count))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                var veri = f.Paket;
                string ip = f.Ip, ad = f.Ad, surucu = f.Surucu;
                Uygula("Yazıcı kur", h, p => { var m = new Mesaj("YAZICI_KUR") { Veri = veri }; m["ip"] = ip; m["ad"] = ad; m["surucu"] = surucu; return m; }, 180000,
                    isBitti: sabitle ? KurulunceSabitle(h, ip) : null);
            }
        }

        void YaziciOnar()
        {
            var h = Hedefler(); if (h == null) return;
            Uygula("Yazıcıyı onar", h, p => new Mesaj("YAZICI_ONAR"));
        }

        void ProgramKur()
        {
            var h = Hedefler(); if (h == null) return;
            using (var f = new ProgramForm(h))
            {
                f.ShowDialog(this);
                if (f.Sonuc == null) return;
                if (f.Sonuc.Value.dosyadan) { DosyadanKur(h); return; }
                // Bilgisayar başına tek istek (PROGRAM_TOPLU): bilgisayar programları sırayla kurar, panel bekleme yapmaz
                var isler = f.Isler.ToList();
                if (isler.Count == 0) return;
                bool kaldir = f.Kaldir, gn = f.Sonuc.Value.guncelle;
                string kod = kaldir ? "kaldir" : gn ? "guncelle" : "kur";
                var tum = isler.SelectMany(x => x.hedefler).GroupBy(p => p.Ad, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
                HedefKaydet(tum, Atlananlar(h));
                Func<string, string, Mesaj> tekMesaj = (id, ad) =>
                {
                    if (kaldir) { var m = new Mesaj("PROGRAM_KALDIR"); m["ad"] = ad; return m; }
                    var w = new Mesaj("PROGRAM_WINGET"); w["id"] = id; w["ad"] = ad; w["islem"] = gn ? "guncelle" : "kur"; return w;
                };
                Uygula((kaldir ? "Kaldır" : gn ? "Güncelle" : "Kur") + ": " + (isler.Count == 1 ? isler[0].ad : isler.Count + " program"), tum, p =>
                {
                    var l = isler.Where(x => x.hedefler.Any(y => y.Ad.Equals(p.Ad, StringComparison.OrdinalIgnoreCase))).ToList();
                    if (l.Count == 1) return tekMesaj(l[0].id, l[0].ad);
                    if (p.SonDurum != null && p.SonDurum.Alan.ContainsKey("isler"))
                    {
                        var m = new Mesaj("PROGRAM_TOPLU"); m["liste"] = string.Join("\n", l.Select(x => kod + "\t" + x.id + "\t" + x.ad.Replace("\t", " ").Replace("\n", " "))); return m;
                    }
                    // Eski sürüm: komutlar bu bilgisayara sırayla gider (bilgisayar zaten kendi sırasına alır)
                    for (int i = 0; i < l.Count - 1; i++)
                        try { var c = Baglanti.Gonder(p.Ip, tekMesaj(l[i].id, l[i].ad), 8000); Kaydet(p.Baslik + ": " + c["aciklama"], c.Tamam ? 0 : 2); } catch (Exception e) { Kaydet(p.Baslik + ": " + e.Message, 2); }
                    return tekMesaj(l[l.Count - 1].id, l[l.Count - 1].ad);
                });
            }
        }

        void DosyadanKur(List<Pc> h)
        {
            string dosya;
            using (var o = new OpenFileDialog { Filter = "Kurulum dosyaları|*.exe;*.msi", Title = "Kurulacak programı seçin" })
            {
                if (o.ShowDialog(this) != DialogResult.OK) return;
                dosya = o.FileName;
            }
            bool msi = dosya.EndsWith(".msi", StringComparison.OrdinalIgnoreCase);
            var arg = Diyalog.Metin(this, "Program kur",
                msi ? "MSI dosyası sessiz kurulacak. Ek parametre gerekmiyorsa boş bırakın."
                    : "Sessiz kurulum parametresi programın sitesinde yazar. Çoğu için /S, /silent ya da /quiet olur.",
                msi ? "" : "/S", "Kur");
            if (arg == null) return;
            var veri = File.ReadAllBytes(dosya);
            var ad = Path.GetFileName(dosya);
            Uygula("Program kur: " + ad, h, p => { var m = new Mesaj("PROGRAM_KUR") { Veri = veri }; m["ad"] = ad; m["arguman"] = arg; return m; }, 180000);
        }

        void Guncellemeler()
        {
            List<Pc> tum; lock (pcKilit) tum = pcler.ToList();
            var acik = tum.Where(p => p.Acik).ToList();
            using (var f = new GuncellemeForm(tum))
            {
                f.OtoUygula = ac =>
                {
                    // Seçilen değer saklanır: farklı olan açık bilgisayarlara şimdi, kapalı olanlara açılınca uygulanır
                    var v = ac ? "1" : "0";
                    ayarlar.OtoGuncelle = v; ayarlar.Yaz();
                    var fark = acik.Where(p => p.SonDurum?["oto_guncelle"] != v).ToList();
                    if (fark.Count > 0) Uygula(ac ? "Otomatik güncelleme açıldı" : "Otomatik güncelleme kapatıldı", fark, p => { var m = new Mesaj("AYAR"); m["oto_guncelle"] = v; return m; });
                };
                if (f.ShowDialog(this) != DialogResult.OK) return;
                if (f.DosyadanSec) { SemGuncelle(); return; }
                if (f.EskileriGuncelle)
                {
                    // Kaynak: bu bilgisayardaki Sem.exe (panelle aynı sürüm)
                    var bu = GuncellemeForm.SurumOku(Sabitler.Surum);
                    byte[] exe = null;
                    foreach (var yol in new[] { AjanAyar.KurulumExe, Application.ExecutablePath })
                        try
                        {
                            var vi = FileVersionInfo.GetVersionInfo(yol);
                            if (vi.ProductName == "Sem Ajan" && new Version(vi.FileMajorPart, vi.FileMinorPart, vi.FileBuildPart) >= bu) { exe = File.ReadAllBytes(yol); break; }
                        }
                        catch { }
                    if (exe == null) { MK.Bilgi(this, "Sem.exe okunamadı", "Bu bilgisayardaki Sem Ajan dosyası okunamadı. \"Dosyadan güncelle\" ile Sem.exe seçerek deneyin.", true); return; }
                    var eski = acik.Where(p => !BuPc(p) && GuncellemeForm.SurumOku(p.SonDurum?["surum"]) is Version v && v < bu).ToList();
                    if (eski.Count == 0) { Tost("Eski sürümde açık bilgisayar yok."); return; }
                    SemDagit("Sem Ajan " + Sabitler.Surum + " sürümüne güncelleniyor", eski, exe, bu);
                    return;
                }
                if (f.Exe == null) return;
                SemDagit("Sem Ajan " + f.YeniSurum + " sürümüne güncelleniyor", acik, f.Exe, GuncellemeForm.SurumOku(f.YeniSurum));
                menuGuncelle.Rozet = ""; menuGuncelle.Invalidate();
                Kaydet("Güncelleme bitince bu pencere de kendiliğinden yeni sürüme geçer (kapatıp açmanız yeterli).", 0);
            }
        }

        /// <summary>Sem güncellemesini dağıtır: eski sürüme düşürülmez (aynı ya da daha yeni sürümdekiler atlanır);
        /// önce diğer bilgisayarlar (en çok 4'ü aynı anda), hepsi cevap verince bu bilgisayar (panel de yeni sürümle açılır).</summary>
        void SemDagit(string islem, List<Pc> h, byte[] exe, Version yeni)
        {
            var atlanan = Atlananlar(h);
            var gec = h.Where(p => yeni != null && GuncellemeForm.SurumOku(p.SonDurum?["surum"]) is Version v && v >= yeni).ToList();
            var hedef = h.Except(gec).ToList();
            if (gec.Count > 0) Kaydet(islem + ": " + gec.Count + " bilgisayar zaten bu ya da daha yeni sürümde, atlandı (" + string.Join(", ", gec.Select(p => p.Baslik)) + ")", 0);
            if (hedef.Count == 0) { Tost("Güncellenecek bilgisayar yok: hepsi " + yeni + " ya da daha yeni sürümde."); return; }
            var bu = hedef.Where(BuPc).ToList();
            var digerleri = hedef.Where(p => !BuPc(p)).ToList();
            Action buGuncelle = () =>
            {
                if (bu.Count == 0) return;
                try { BeginInvoke((Action)(() => { Uygula(islem + " (bu bilgisayar)", bu, p => new Mesaj("GUNCELLE") { Veri = exe }, 60000); GuncelleninceYenidenAc(); })); } catch { }
            };
            if (digerleri.Count == 0) { buGuncelle(); return; }
            HedefKaydet(digerleri, atlanan);
            Uygula(islem, digerleri, p => new Mesaj("GUNCELLE") { Veri = exe }, 60000, paralel: 4, bitti: buGuncelle);
        }

        bool yenidenAcmaBekleniyor;

        /// <summary>Elle güncellemeden sonra: bu bilgisayardaki Sem.exe yeni sürüme geçince (en çok 3 dk beklenir)
        /// panel birkaç saniye sonra şifre sormadan aynı hâliyle yeni sürümle yeniden açılır.</summary>
        void GuncelleninceYenidenAc()
        {
            if (yenidenAcmaBekleniyor) return;
            yenidenAcmaBekleniyor = true;
            PanelKaydi("elle güncelleme: yeni sürüm bekleniyor");
            new Thread(() =>
            {
                try
                {
                    var bu = Version.Parse(Sabitler.Surum);
                    for (int i = 0; i < 90 && !IsDisposed; i++)
                    {
                        Thread.Sleep(2000);
                        try
                        {
                            if (!File.Exists(AjanAyar.KurulumExe)) continue;
                            var v = Kurulum.KurulumSurumBilgisi(); if (v == null) continue;
                            if (v.ProductName != "Sem Ajan" || new Version(v.FileMajorPart, v.FileMinorPart, v.FileBuildPart) <= bu) continue;
                            PanelKaydi("elle güncelleme: " + v.FileMajorPart + "." + v.FileMinorPart + "." + v.FileBuildPart + " kuruldu, yeniden açılıyor");
                            Thread.Sleep(4000); // hizmet yeni sürümle ayağa kalksın
                            BeginInvoke((Action)(() =>
                            {
                                try { YeniSurumeGec(Visible); }
                                catch (Exception ex) { PanelKaydi("elle güncelleme: açılamadı: " + ex.Message); SurumKartiGoster(""); }
                            }));
                            return;
                        }
                        catch (Exception ex) { PanelKaydi("elle güncelleme: " + ex.Message); }
                    }
                    PanelKaydi("elle güncelleme: 3 dakikada yeni sürüm görülmedi");
                }
                finally { yenidenAcmaBekleniyor = false; }
            }) { IsBackground = true }.Start();
        }

        void SemGuncelle()
        {
            List<Pc> h;
            if (kartlar.Values.Any(k => k.Secili)) h = Hedefler();
            else { h = AcikHedefler(true); }
            if (h == null || h.Count == 0) { Tost("Açık bilgisayar yok."); return; }
            var atlanan = Atlananlar(h);
            string dosya;
            using (var o = new OpenFileDialog { Filter = "Sem Ajan|Sem.exe;*.exe", Title = "Yeni Sem.exe dosyasını seçin" })
            {
                if (o.ShowDialog(this) != DialogResult.OK) return;
                dosya = o.FileName;
            }
            var vi = FileVersionInfo.GetVersionInfo(dosya);
            if (vi.ProductName != "Sem Ajan") { MK.Bilgi(this, "Geçersiz dosya", "Bu dosya Sem Ajan programı değil.", true); return; }
            var yeni = new Version(vi.FileMajorPart, vi.FileMinorPart, vi.FileBuildPart);
            var bu = GuncellemeForm.SurumOku(Sabitler.Surum);
            if (bu != null && yeni < bu)
            {
                MK.Bilgi(this, "Eski sürüm", "Seçtiğiniz dosya (" + yeni + ") bu bilgisayardaki sürümden (" + Sabitler.Surum + ") eski. Eski sürüme geri dönülmez.", true);
                return;
            }
            int guncel = h.Count(p => GuncellemeForm.SurumOku(p.SonDurum?["surum"]) is Version v && v >= yeni);
            if (MK.Sor(this, "Sem Ajan güncellensin mi?", (h.Count - guncel) + " bilgisayardaki Sem Ajan, " + yeni + " sürümüne güncellenecek. Ayarlar korunur." +
                (guncel > 0 ? "\n" + guncel + " bilgisayar zaten bu ya da daha yeni sürümde, atlanacak." : "") +
                (h.Any(BuPc) ? "\nBu bilgisayar en son güncellenir." : ""), "Güncelle") != true) return;
            var veri = File.ReadAllBytes(dosya);
            HedefKaydet(h, atlanan);
            SemDagit("Sem Ajan güncelle (" + yeni + ")", h, veri, yeni);
        }

        void BilgisayarEkle()
        {
            // Pencere, bilgisayar bulunana kadar açık kalır: yazılan adres kaybolmaz, neden eklenemediği alanın altında yazar
            using (var f = new BilgisayarEkleForm(ip =>
            {
                try
                {
                    var d = Baglanti.Gonder(ip, new Mesaj("DURUM"), 4000);
                    lock (pcKilit)
                    {
                        var p = pcler.FirstOrDefault(x => string.Equals(x.Ad, d["ad"], StringComparison.OrdinalIgnoreCase));
                        if (p == null) pcler.Add(p = new Pc { Ad = d["ad"] });
                        p.Ip = ip; p.Mac = d["mac"]; p.SonDurum = d; p.Acik = true; p.SonGorulme = DateTime.Now;
                        Depo.ListeYaz(pcler);
                    }
                    Kaydet(d["ad"] + " eklendi", 1); Tost("" + d["ad"] + " eklendi");
                    BeginInvoke((Action)ListeyiCiz);
                    return "";
                }
                catch (Exception e)
                {
                    Kaydet(ip + ": eklenemedi (" + e.Message + ")", 2);
                    return e.Message.StartsWith("Şifre") ? "Bu bilgisayarın yönetici şifresi farklı." : "Ulaşılamadı. Bilgisayar açık ve Sem Ajan kurulu olmalı.";
                }
            })) f.ShowDialog(this);
        }

        void ListedenCikar()
        {
            var h = Hedefler(false); if (h == null) return;
            if (MK.Sor(this, "Listeden çıkarılsın mı?", string.Join(", ", h.Select(p => p.Baslik)) + "\n\nSem Ajan açık olduğu sürece tekrar görünür. Tamamen kaldırmak için o bilgisayarda Sem.exe'yi çalıştırıp \"Kaldır\" deyin.", "Çıkar", true) != true) return;
            lock (pcKilit) { pcler.RemoveAll(p => h.Contains(p)); Depo.ListeYaz(pcler); }
            foreach (var p in h) { var img = p.Onizleme; p.Onizleme = null; img?.Dispose(); }
            ListeyiCiz(); SecimGuncelle();
        }

        void SifreDegistir()
        {
            using (var f = new SifreDegistirForm(Baglanti.Anahtar))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                List<Pc> hepsi; lock (pcKilit) hepsi = pcler.ToList();
                var yeni = Sifreleme.AnahtarUret(f.YeniSifre);
                var eskiAnahtar = Baglanti.Anahtar;
                Kaydet("Şifre değiştiriliyor");
                Task.Run(() =>
                {
                    // Önce bu bilgisayar: burada değişmezse hiçbir şey değiştirilmez
                    bool Bu(Pc p) => p.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase);
                    var bu = hepsi.FirstOrDefault(Bu); var buIp = bu != null && !string.IsNullOrEmpty(bu.Ip) ? bu.Ip : "127.0.0.1";
                    var neden = Sem.Mantik.SifreGecisi.BuBilgisayar(yokla =>
                    {
                        var c = Ag.Gonder(buIp, yokla ? yeni : eskiAnahtar, yokla ? new Mesaj("DURUM") : new Mesaj("SIFRE") { Veri = yeni }, 8000);
                        return c.Tamam ? null : c["aciklama"];
                    });
                    if (neden != null) { Kaydet("Şifre değiştirilmedi, bu bilgisayar kabul etmedi: " + neden, 2); Tost("Şifre değiştirilmedi. Bu bilgisayar yeni şifreyi kabul etmedi, eski şifre geçerli. Ayrıntı Etkinlik sayfasında."); return; }
                    // Eski anahtar saklanır: ulaşılamayan bilgisayarlar açılınca Baglanti.Gonder onları kendiliğinden yeni şifreye geçirir
                    Depo.EskiAnahtarEkle(eskiAnahtar); Baglanti.Anahtar = yeni; AjanAyar.PanelAnahtariSakla(yeni);
                    if (!AjanAyar.SifreyiUnut()) Kaydet("Eski şifre kaydı silinemedi.", 2);
                    Kaydet((bu?.Ad ?? Environment.MachineName) + ": şifre güncellendi", 1);
                    var olmayan = new List<string>();
                    Parallel.ForEach(hepsi.Where(p => p.Acik && !Bu(p)), p =>
                    {
                        try
                        {
                            var c = Baglanti.Gonder(p.Ip, new Mesaj("SIFRE") { Veri = yeni });
                            Kaydet(p.Ad + ": " + (c.Tamam ? "şifre güncellendi" : c["aciklama"]), c.Tamam ? 1 : 2);
                            if (!c.Tamam) lock (olmayan) olmayan.Add(p.Baslik);
                        }
                        catch (Exception e) { Kaydet(p.Ad + ": " + e.Message, 2); lock (olmayan) olmayan.Add(p.Baslik); }
                    });
                    Tost(olmayan.Count > 0 ? "Yeni şifre geçerli, ama şu bilgisayarlarda henüz değişmedi: " + string.Join(", ", olmayan) + ". Bağlanınca kendiliğinden güncellenir."
                              : "Yeni şifre geçerli. Kapalı bilgisayarlar açılınca otomatik güncellenir.");
                });
            }
        }

        void UzakKontrol(Pc p)
        {
            if (!p.Acik) { Tost(p.Baslik + " kapalı."); return; }
            var f = new UzakForm(p); f.Show(this);
        }

        void Bilgiler(Pc p)
        {
            if (!p.Acik) { Tost(p.Baslik + " kapalı."); return; }
            using (var f = new BilgiForm(p)) f.ShowDialog(this);
        }

        void EkranGoster(Pc p)
        {
            if (!p.Acik) { Tost(p.Baslik + " kapalı."); return; }
            using (var f = new EkranGorForm(p)) f.ShowDialog(this);
        }

        void Duzenle(Pc p)
        {
            bool eskiQ = ayarlar.AltQAcik(p);
            using (var f = new PcDuzenleForm(p, eskiQ))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                lock (pcKilit) { p.GorunenAd = f.GorunenAd; p.Grup = f.Grup; p.Simge = f.Simge ?? ""; Depo.ListeYaz(pcler); }
                ListeyiCiz();
                if (f.AltQ != eskiQ)
                {
                    // İlk değişiklikte varsayılan (yalnız Müdür) listeye dönüştürülür, sonra bu bilgisayar eklenir/çıkarılır
                    if (!ayarlar.AltQTanimli) { List<Pc> h; lock (pcKilit) h = pcler.ToList(); foreach (var x in h) if (ayarlar.AltQAcik(x)) ayarlar.AltQ.Add(x.Ad); ayarlar.AltQTanimli = true; }
                    if (f.AltQ) ayarlar.AltQ.Add(p.Ad); else ayarlar.AltQ.Remove(p.Ad);
                    ayarlar.Yaz();
                    var ad = p.Baslik;
                    if (!p.Acik) { Kaydet(ad + ": Alt+Q " + (f.AltQ ? "açılacak" : "kapatılacak") + " (bilgisayar açılınca uygulanır)", 0); return; }
                    var qm = new Mesaj("AYAR"); qm["alt_q"] = f.AltQ ? "1" : "0";
                    Task.Run(() =>
                    {
                        string sonuc;
                        try { var c = Baglanti.Gonder(p.Ip, qm, 4000); sonuc = c.Tamam ? (f.AltQ ? "Alt+Q açıldı" : "Alt+Q kapatıldı") : "Alt+Q ayarlanamadı: " + c["aciklama"]; }
                        catch (Exception ex) { sonuc = "Alt+Q ayarlanamadı: " + ex.Message; }
                        try { BeginInvoke((Action)(() => { Kaydet(ad + ": " + sonuc, sonuc.Contains("ayarlanamadı") ? 2 : 1); Tost(ad + ": " + sonuc); })); } catch { }
                    });
                }
            }
        }

        void GrupDegistir()
        {
            var h = Hedefler(false); if (h == null) return;
            int s = MK.Secim(this, "Grubunu değiştir", h.Count + " bilgisayar hangi gruba girsin?",
                Gruplar.Liste.Select(g => (g.Ad, "", Gruplar.Ikon(g.Kod))).ToArray());
            if (s < 0) return;
            lock (pcKilit) { foreach (var p in h) p.Grup = Gruplar.Liste[s].Kod; Depo.ListeYaz(pcler); }
            ListeyiCiz();
        }

        // ------------------------------------------------------------------ Sürükle-bırak: dosya gönderme ve grup değiştirme
        static readonly string KartVerisi = typeof(PcKart).FullName;
        volatile bool yoneticiIsaretlendi;
        readonly Dictionary<string, string> kisayolHatasi = new Dictionary<string, string>();
        const string GrupVerisi = "SemGrupSirasi";

        void BirakmaHedefi(Control c)
        {
            c.AllowDrop = true;
            c.DragEnter += (s, e) => SurukleUzerinde(e);
            c.DragOver += (s, e) => SurukleUzerinde(e);
            c.DragLeave += (s, e) => { HedefGrupVurgula(null); DosyaHedefiVurgula(null); };
            c.DragDrop += (s, e) => Guvenli(() => Birak(e));
        }

        void SurukleUzerinde(DragEventArgs e)
        {
            SurukleKaydir(e.Y);
            if (e.Data.GetDataPresent(GrupVerisi))
            {
                var kod = HedefGrup(e.X, e.Y); var tasinan = e.Data.GetData(GrupVerisi) as string;
                bool olur = kod != null && kod != tasinan;
                HedefGrupVurgula(olur ? kod : null);
                e.Effect = olur ? DragDropEffects.Move : DragDropEffects.None;
            }
            else if (e.Data.GetDataPresent(KartVerisi))
            {
                var kod = HedefGrup(e.X, e.Y);
                HedefGrupVurgula(kod);
                e.Effect = kod != null ? DragDropEffects.Move : DragDropEffects.None;
            }
            else if (ayarlar.Dosya && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                var h = DosyaHedefi(e.X, e.Y);
                bool olur = h.Any(p => p.Acik);
                DosyaHedefiVurgula(olur ? h : null);
                e.Effect = olur ? DragDropEffects.Copy : DragDropEffects.None;
            }
            else e.Effect = DragDropEffects.None;
        }

        /// <summary>Bırakılan dosya kime gider: imlecin altındaki bilgisayara; o bilgisayar seçiliyse bütün seçime. Boş yere bırakılırsa seçime.</summary>
        List<Pc> DosyaHedefi(int ekranX, int ekranY)
        {
            var p = BilgisayarNoktada(new Point(ekranX, ekranY));
            var secili = kartlar.Values.Where(k => k.Secili).Select(k => k.Pc).ToList();
            return p == null || secili.Contains(p) ? secili : new List<Pc> { p };
        }

        /// <summary>Ekran noktasındaki bilgisayar (liste satırı ya da kart); yoksa null.</summary>
        Pc BilgisayarNoktada(Point ekran)
        {
            if (ayarlar.Liste) return liste.PcNoktada(ekran);
            var n = izgara.PointToClient(ekran);
            return kartlar.Values.FirstOrDefault(k => Tema.KendiGorunur(k) && k.Bounds.Contains(n))?.Pc;
        }

        /// <summary>Dosya sürüklenirken bırakılınca gideceği bilgisayarları belirginleştirir.</summary>
        void DosyaHedefiVurgula(List<Pc> h)
        {
            foreach (var k in kartlar.Values) k.BirakmaHedefi = h != null && !ayarlar.Liste && h.Contains(k.Pc);
            liste.DosyaHedefi = ayarlar.Liste ? h : null;
        }

        /// <summary>Sürüklerken imleç listenin üst ya da alt kenarına yaklaşınca liste o yöne kayar (kenara yaklaştıkça hızlanır).</summary>
        void SurukleKaydir(int ekranY)
        {
            if (ayarlar.Liste)
            {
                int ly = liste.PointToClient(new Point(0, ekranY)).Y, lh = liste.ClientSize.Height, lb = Tema.S(48);
                int la = ly < lb + Tema.S(42) ? -Tema.S(12) : ly > lh - lb ? Tema.S(12) : 0;
                if (la != 0) { liste.AutoScrollPosition = new Point(0, Math.Max(0, -liste.AutoScrollPosition.Y + la)); liste.Invalidate(); liste.Update(); }
                return;
            }
            var kutu = izgara.Parent;
            if (kutu == null) return;
            int y = kutu.PointToClient(new Point(0, ekranY)).Y, h = kutu.ClientSize.Height, bant = Tema.S(56);
            int adim = y < bant ? -(bant - Math.Max(0, y)) : y > h - bant ? y - (h - bant) : 0;
            if (adim == 0) return;
            adim = Math.Sign(adim) * Math.Max(Tema.S(4), Math.Abs(adim) / 2);
            int simdi = -izgara.AutoScrollPosition.Y;
            int enCok = Math.Max(0, izgara.DisplayRectangle.Height - izgara.ClientSize.Height);
            int yeni = Math.Max(0, Math.Min(enCok, simdi + adim));
            if (yeni != simdi) { izgara.AutoScrollPosition = new Point(0, yeni); izgara.Update(); }
        }

        /// <summary>İmlecin bulunduğu grup: üstündeki en yakın grup başlığı.</summary>
        string HedefGrup(int ekranX, int ekranY)
        {
            if (ayarlar.Liste) return liste.GrupNoktada(new Point(ekranX, ekranY));
            var p = izgara.PointToClient(new Point(ekranX, ekranY));
            var gorunen = basliklar.Values.Where(b => !b.IsDisposed && b.Parent == izgara).OrderBy(b => b.Top).ToList();
            if (gorunen.Count == 0) return null;
            var b0 = gorunen.LastOrDefault(b => b.Top <= p.Y) ?? gorunen[0];
            return b0.Kod;
        }

        void HedefGrupVurgula(string kod)
        {
            foreach (var b in basliklar.Values) b.Hedef = b.Kod == kod;
            liste.Hedef = ayarlar.Liste ? kod : null;
        }

        void Birak(DragEventArgs e)
        {
            HedefGrupVurgula(null); DosyaHedefiVurgula(null);
            if (e.Data.GetDataPresent(GrupVerisi))
            {
                var tasinan = e.Data.GetData(GrupVerisi) as string; var kod = HedefGrup(e.X, e.Y);
                if (tasinan == null || kod == null || !Gruplar.Tasi(tasinan, kod)) return;
                ListeyiCiz();
                Tost(Gruplar.Ad(tasinan) + " grubu taşındı");
                return;
            }
            if (e.Data.GetDataPresent(KartVerisi))
            {
                var kart = e.Data.GetData(KartVerisi) as PcKart;
                var kod = HedefGrup(e.X, e.Y);
                if (kart == null || kod == null) return;
                // Seçili bir kart sürüklendiyse seçili olanların hepsi taşınır.
                var tasinan = kart.Secili ? kartlar.Values.Where(k => k.Secili).Select(k => k.Pc).ToList() : new List<Pc> { kart.Pc };
                tasinan = tasinan.Where(p => p.Grup != kod).ToList();
                if (tasinan.Count == 0) return;
                lock (pcKilit) { foreach (var p in tasinan) p.Grup = kod; Depo.ListeYaz(pcler); }
                ListeyiCiz();
                Tost((tasinan.Count == 1 ? tasinan[0].Baslik : tasinan.Count + " bilgisayar") + " şimdi " + Gruplar.Ad(kod) + " grubunda");
                return;
            }
            if (!ayarlar.Dosya || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            var yollar = (string[])e.Data.GetData(DataFormats.FileDrop);
            var hedef = DosyaHedefi(e.X, e.Y);
            if (hedef.Count == 0) { Tost("Dosyaları göndermek istediğiniz bilgisayarın üzerine bırakın."); return; }
            BeginInvoke((Action)(() => Guvenli(() => DosyaGonder(yollar, hedef)))); // soru açıkken dosyanın geldiği pencere (Gezgin) kilitli kalmasın
        }

        void GrupAdiDegistir(string kod, string ad)
        {
            if (Gruplar.Liste.Any(g => g.Kod != kod && g.Ad.Equals(ad, StringComparison.CurrentCultureIgnoreCase))) { Tost("Bu adda bir grup zaten var."); return; }
            Gruplar.Kaydet(Gruplar.Liste.Select(g => (g.Kod, g.Kod == kod ? ad : g.Ad)).ToList());
            ListeyiCiz();
            foreach (var b in basliklar.Values) b.Invalidate();
            Tost("Grup adı: " + ad);
        }

        void GruplariDuzenle()
        {
            using (var f = new GruplarForm())
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                Gruplar.Kaydet(f.Sonuc);
                // Silinen gruptaki bilgisayarlar genel gruba geçer
                lock (pcKilit)
                {
                    foreach (var p in pcler) if (!Gruplar.Liste.Any(g => g.Kod == p.Grup)) p.Grup = Gruplar.Varsayilan;
                    Depo.ListeYaz(pcler);
                }
                ListeyiCiz();
                Tost("Gruplar kaydedildi.");
            }
        }

        Pc BuPc() { lock (pcKilit) return pcler.FirstOrDefault(p => p.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)); }

        void AyarlariAc()
        {
            var bu = BuPc()?.SonDurum;
            bool eskiPay = bu == null || bu["paylasim"] != "0", eskiTel = bu == null || bu["telefon"] != "0";
            using (var f = new AyarlarForm(YonetimAyar.Oku(), eskiPay, eskiTel, () => Guvenli(AcilisKapanis), () => Guvenli(OtomatikIsler)))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                if (f.Paylasim != eskiPay || f.Telefon != eskiTel)
                    Uygula("Paylaşım ayarı", AcikHedefler(true), p => { var m = new Mesaj("AYAR"); m["paylasim"] = f.Paylasim ? "1" : "0"; m["telefon"] = f.Telefon ? "1" : "0"; return m; });
                // Açılış/kapanış bu arada (alt pencereden) kaydedilmiş olabilir: onları koru
                var y = YonetimAyar.Oku(); var a = f.Ayar;
                if (f.Paylasim != eskiPay || f.Telefon != eskiTel || y.Paylasim != "") { y.Paylasim = f.Paylasim ? "1" : "0"; y.Telefon = f.Telefon ? "1" : "0"; }
                y.Onizleme = a.Onizleme; y.Dosya = a.Dosya; y.Yazici = a.Yazici; y.Program = a.Program; y.Duvar = a.Duvar; y.Duyurular = a.Duyurular; y.MesajYanit = a.MesajYanit; y.KlasikMenu = a.KlasikMenu; y.TusGosterge = a.TusGosterge;
                ayarlar = y; ayarlar.Yaz();
                OzellikleriUygula();
                bool gorunumOldu = f.Gorunum == Gorunus.Secim || Gorunus.Sec(f.Gorunum);
                if (!gorunumOldu) Tost("Görünüm kaydedilemedi, eskisi gibi kaldı.");
                else if (f.Paylasim == eskiPay && f.Telefon == eskiTel) Tost("Ayarlar kaydedildi."); // paylaşım değiştiyse gönderim sonucu yazılır
                if (ayarlar.Onizleme) OnizlemeYenile();
            }
        }

        string sonPlan;

        Mesaj SabahPlani(string saat, string gunler)
        {
            var m = new Mesaj("SABAH_PLANI"); m["saat"] = saat; m["gunler"] = gunler;
            lock (pcKilit) m["macler"] = string.Join(";", pcler.Where(p => p.Mac != "").Select(p => p.Mac).Distinct().OrderBy(x => x));
            return m;
        }

        /// <summary>Sabah açılma açıksa, listeye yeni bilgisayar eklendiğinde planı açık bilgisayarlara sessizce yeniden gönderir.</summary>
        void SabahPlaniTazele(List<Pc> kopya)
        {
            if (ayarlar.AcKapTanimli || !ayarlar.Sabah || !oturumAcik && !tepsiModu) return;
            var bu = kopya.FirstOrDefault(p => p.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase))?.SonDurum;
            if (bu == null || bu["sabah_saat"] == "") return;
            var m = SabahPlani(bu["sabah_saat"], bu["sabah_gunler"]);
            var imza = m["saat"] + "|" + m["gunler"] + "|" + m["macler"];
            if (imza == sonPlan) return;
            sonPlan = imza;
            foreach (var p in kopya.Where(x => x.Acik))
                try { Baglanti.Gonder(p.Ip, m, 4000); } catch { }
        }
    }

    /// <summary>
    /// Çerçevesiz pencerede kenardan boyutlandırma: kenarın birkaç piksel yakınındaki fare olayları hangi denetimin
    /// üstünde olursa olsun yakalanır; imleç değişir, basınca Windows'un kendi boyutlandırması başlar.
    /// </summary>
    class KenarFiltresi : IMessageFilter
    {
        readonly Form f; readonly Func<int> pay;
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ReleaseCapture();
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        public KenarFiltresi(Form f, Func<int> pay) { this.f = f; this.pay = pay; }

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != 0x200 && m.Msg != 0x201) return false; // WM_MOUSEMOVE, WM_LBUTTONDOWN
            if (f.IsDisposed || !f.Visible || f.WindowState != FormWindowState.Normal || Form.ActiveForm != f) return false;
            var c = Control.FromHandle(m.HWnd);
            if (c == null || (c != f && c.FindForm() != f)) return false;
            int ht = Tema.KenarBul(f, Cursor.Position, 1, pay());
            if (ht == 1) return false;
            if (m.Msg == 0x200)
            {
                Cursor.Current = ht == 10 || ht == 11 ? Cursors.SizeWE : ht == 12 || ht == 15 ? Cursors.SizeNS : ht == 13 || ht == 17 ? Cursors.SizeNWSE : Cursors.SizeNESW;
                return true;
            }
            ReleaseCapture();
            SendMessage(f.Handle, 0xA1, (IntPtr)ht, IntPtr.Zero); // WM_NCLBUTTONDOWN
            return true;
        }
    }
}
