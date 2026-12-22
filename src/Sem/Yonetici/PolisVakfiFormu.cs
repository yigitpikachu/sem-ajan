// Merkez > Polis Vakfı: girişte iki bölüm (Polis Vakfı, Evde Destek). Polis Vakfı'nda öğrenci x ay ızgarasında hangi evrakın eksik olduğu ve toplu eksik bordro listesi.
// Klasörler yalnız okunur (yazan tek yer "Evrak ekle"). RAM'ler Raporlar arşivinden eşleşir, kopyalanmaz. Mantık: PolisVakfi/ (testli).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.PolisVakfi;

namespace Sem.Yonetici
{
    class PolisVakfiForm : ModernForm
    {
        readonly Action<string, int> kaydet;
        readonly Func<List<Pc>> pcListesi;
        readonly Func<string> raporPc;
        readonly Buton geri;
        readonly PvSecimKarti kartVakif, kartEvde;
        List<PvKisi> kisiler = new List<PvKisi>();
        List<PvRapor> raporlar = new List<PvRapor>();
        Dictionary<string, PvEk.AyToplami> toplamlar = new Dictionary<string, PvEk.AyToplami>();
        string arsivDurumu = "";
        bool arsivOkunuyor, tarandi;
        int bolum;   // 0: giriş, 1: Polis Vakfı, 2: Evde destek
        readonly System.Windows.Forms.Timer durumZamani = new System.Windows.Forms.Timer { Interval = 15000 };
        readonly Label ozet, durum;
        readonly Buton yenile, klasorSec, onceki, sonraki, kopyala, evrakEkle, yedekDugme, goruntu;
        readonly Hap sekmeEvrak, sekmeBordro, sekmeOgr;
        readonly PvOgrenciPaneli ogrPanel;
        readonly Panel kaydirma;
        readonly PvCizim cizim;
        readonly PvEvrakGorunumu evrak;
        PvSonuc tumu = new PvSonuc();   // evde destek dahil bütün klasörler
        string evrakOgrenci = "", evrakAy = "";
        readonly ToolTip ipucu = new ToolTip { InitialDelay = 250, ReshowDelay = 100, AutoPopDelay = 20000 };
        PvSonuc sonuc = new PvSonuc();
        string baslangicAy = "2026-06";
        const int PencereAy = 7;
        bool bordroSekmesi, taraniyor;

        static string KlasorDosyasi => Path.Combine(Depo.Klasor, "polisvakfi_klasor.txt");

        public static string KokKlasor()
        {
            try { if (File.Exists(KlasorDosyasi)) { var k = File.ReadAllText(KlasorDosyasi).Trim(); if (k != "") return k; } } catch { }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "POLİS VAKFI");
        }

        public PolisVakfiForm(Action<string, int> kaydet, Func<List<Pc>> pcListesi = null, Func<string> raporPc = null) : base("Polis Vakfı", 1000, 600)
        {
            SabitBoyut = true; this.kaydet = kaydet; this.pcListesi = pcListesi; this.raporPc = raporPc;
            geri = new Buton("", Ik.Sol, ButonTuru.Sade);
            kartVakif = new PvSecimKarti(Ik.Belge, "Polis Vakfı", "Evraklar, bordrolar, faturalar");
            kartEvde = new PvSecimKarti(Ik.Ev, "Evde Destek", "Öğrenci, veli ve adres bilgileri");
            ozet = Yazi.Etiket("", Tema.Pt.Govde, true); ozet.AutoSize = false; ozet.TextAlign = ContentAlignment.MiddleLeft;
            durum = Yazi.Etiket("", Tema.Pt.Ikincil, false, Renk.Yazi2, false); durum.AutoEllipsis = true; durum.TextAlign = ContentAlignment.MiddleLeft;
            sekmeEvrak = new Hap("Evrak durumu") { Ikon = Ik.Liste };
            sekmeBordro = new Hap("Eksik bordrolar") { Ikon = Ik.Belge };
            sekmeOgr = new Hap("Öğrenciler") { Ikon = Ik.Kisiler };
            sekmeEvrak.Boyutla(); sekmeBordro.Boyutla(); sekmeOgr.Boyutla();
            onceki = new Buton("", Ik.Sol, ButonTuru.Ikincil); sonraki = new Buton("", Ik.Sag, ButonTuru.Ikincil);
            yenile = new Buton("Yenile", Ik.Yenile, ButonTuru.Ikincil);
            evrakEkle = new Buton("Evrak ekle", Ik.Ekle, ButonTuru.Birincil);
            yedekDugme = new Buton("Yedek", Ik.Kalkan, ButonTuru.Ikincil);
            klasorSec = new Buton("Klasör", Ik.Klasor, ButonTuru.Ikincil);
            kopyala = new Buton("Hatırlatma metnini kopyala", Ik.Kopyala, ButonTuru.Birincil) { Visible = false };
            goruntu = new Buton("Görüntüsünü kopyala", Ik.Fotograf, ButonTuru.Ikincil) { Visible = false };
            kaydirma = new Panel { AutoScroll = true, BackColor = Renk.Zemin };
            cizim = new PvCizim(this);
            ogrPanel = new PvOgrenciPaneli(() => KokKlasor(), () => Tara(), (m, t) => kaydet(m, t)) { Visible = false };
            ogrPanel.RaporAc = RaporAc;
            ogrPanel.EvraklariAc = EvraklariAc;
            evrak = new PvEvrakGorunumu(() => KokKlasor()) { Visible = false };
            evrak.Geri = EvraktanDon; evrak.Degisti = () => Tara(); evrak.Kaydet = (m, t) => kaydet(m, t);
            evrak.RaporAl = id =>
            {
                var pc = this.pcListesi == null ? null : RaporIstemci.Bul(this.pcListesi(), this.raporPc?.Invoke() ?? "");
                if (pc == null) throw new Exception("Rapor bilgisayarına ulaşılamadı");
                return RaporIstemci.Dosya(new PanelKanali(pc), id, "ac");
            };
            Icerik.Controls.Add(evrak);
            kaydirma.Controls.Add(cizim);
            Icerik.Controls.AddRange(new Control[] { ozet, durum, sekmeEvrak, sekmeBordro, sekmeOgr, onceki, sonraki, yenile, klasorSec, kopyala, evrakEkle, yedekDugme, kaydirma, ogrPanel, geri, kartVakif, kartEvde, goruntu });
            goruntu.Click += (s, e) => GoruntuKopyala();
            geri.Click += (s, e) => BolumSec(0);
            kartVakif.Click += (s, e) => BolumSec(1);
            kartEvde.Click += (s, e) => BolumSec(2);

            sekmeEvrak.Click += (s, e) => SekmeSec(false);
            sekmeBordro.Click += (s, e) => SekmeSec(true);
            sekmeOgr.Click += (s, e) => OgrSekmesi();
            yenile.Click += (s, e) => { Tara(); ArsivOku(); };
            evrakEkle.Click += (s, e) => EvrakEkle();
            yedekDugme.Click += (s, e) => YedekSec();
            durumZamani.Tick += (s, e) => DurumYaz();
            durumZamani.Start();
            onceki.Click += (s, e) => { baslangicAy = AyKaydir(baslangicAy, -6); Cizdir(); };
            sonraki.Click += (s, e) => { baslangicAy = AyKaydir(baslangicAy, 6); Cizdir(); };
            klasorSec.Click += (s, e) => KlasorSec();
            kopyala.Click += (s, e) => MetniKopyala();
            kaydirma.MouseEnter += (s, e) => kaydirma.Focus();
            cizim.MouseEnter += (s, e) => kaydirma.Focus();
            Icerik.Resize += (s, e) => Diz();
            Diz();
            Shown += (s, e) => { BolumSec(0); Tara(); ArsivOku(); };
            Disposed += (s, e) => { ipucu.Dispose(); durumZamani.Stop(); durumZamani.Dispose(); };
        }

        static string AyKaydir(string kod, int ay)
        {
            int y = int.Parse(kod.Substring(0, 4)), m = int.Parse(kod.Substring(5, 2)) - 1 + ay;
            y += (int)Math.Floor(m / 12.0); m = ((m % 12) + 12) % 12;
            return y.ToString("0000") + "-" + (m + 1).ToString("00");
        }

        void Diz()
        {
            int w = Icerik.ClientSize.Width, h = Icerik.ClientSize.Height, p = Tema.S(8), bh = Tema.S(Olcu.ButonKucuk);
            // 1. satır: sekmeler solda, genel düğmeler sağda. 2. satır: yalnız açık sekmenin düğmeleri (çakışmasın diye ayrı satır)
            geri.SetBounds(p, p, Tema.S(34), bh);
            int x = geri.Right + Tema.S(6);
            sekmeOgr.SetBounds(x, p, sekmeOgr.Width, bh); x = sekmeOgr.Right + Tema.S(4);
            sekmeEvrak.SetBounds(x, p, sekmeEvrak.Width, bh); x = sekmeEvrak.Right + Tema.S(4);
            sekmeBordro.SetBounds(x, p, sekmeBordro.Width, bh);
            klasorSec.SetBounds(w - p - Tema.S(90), p, Tema.S(90), bh);
            yenile.SetBounds(w - p - Tema.S(186), p, Tema.S(90), bh);
            yedekDugme.SetBounds(w - p - Tema.S(282), p, Tema.S(90), bh);
            evrakEkle.SetBounds(w - p - Tema.S(402), p, Tema.S(112), bh);
            int y2 = p + bh + Tema.S(6);
            onceki.SetBounds(p, y2, Tema.S(34), bh);
            sonraki.SetBounds(p + Tema.S(40), y2, Tema.S(34), bh);
            kopyala.SetBounds(p, y2, Tema.S(220), bh);
            goruntu.SetBounds(kopyala.Right + Tema.S(6), y2, Tema.S(180), bh);
            int y3 = y2 + bh + Tema.S(6);
            ozet.SetBounds(p, y3, w - 2 * p, Tema.S(24));
            kaydirma.SetBounds(p, y3 + Tema.S(28), w - 2 * p, Math.Max(40, h - (y3 + Tema.S(28)) - Tema.S(28)));
            ogrPanel.SetBounds(p, y2, w - 2 * p, Math.Max(40, h - y2 - Tema.S(28)));
            durum.SetBounds(p, h - Tema.S(24), w - 2 * p, Tema.S(20));
            evrak.SetBounds(p, p, w - 2 * p, Math.Max(40, h - p - Tema.S(30)));
            cizim.AyarlaBoyut();
            int kw = Tema.S(250), kh = Tema.S(118), ara = Tema.S(16), kx = (w - 2 * kw - ara) / 2, ky = Math.Max(y3, (h - kh) / 2 - Tema.S(30));
            kartVakif.SetBounds(kx, ky, kw, kh); kartEvde.SetBounds(kx + kw + ara, ky, kw, kh);
        }

        /// <summary>0: iki seçenekli giriş, 1: Polis Vakfı, 2: Evde destek. İki bölümün öğrencileri ve ayrılanları ayrıdır.</summary>
        void BolumSec(int b)
        {
            evrak.Visible = false; evrakOgrenci = "";
            bolum = b;
            AltBaslik = b == 2 ? "Evde Destek" : "";
            geri.Visible = b != 0;
            kartVakif.Visible = kartEvde.Visible = b == 0;
            sekmeOgr.Visible = sekmeEvrak.Visible = sekmeBordro.Visible = b == 1;
            evrakEkle.Visible = b == 1;
            if (b == 0)
            {
                ogrPanel.Visible = ozet.Visible = kaydirma.Visible = kopyala.Visible = goruntu.Visible = onceki.Visible = sonraki.Visible = false;
                KartlariYaz();
                return;
            }
            ogrPanel.Bolum(b == 2);
            OgrSekmesi();
        }

        void KartlariYaz()
        {
            kartVakif.Sayi = tarandi ? ogrPanel.Sayi(false) + " öğrenci" : "";
            kartEvde.Sayi = tarandi ? ogrPanel.Sayi(true) + " öğrenci" : "";
            kartVakif.Invalidate(); kartEvde.Invalidate();
        }

        bool bepCalisiyor;

        /// <summary>Seçilen klasördeki ya da dosyalardaki evrakı tanıyıp yerleştirir. Önce okur ve sonucu gösterir; yazmadan önce sorar.</summary>
        async void EvrakEkle()
        {
            if (bepCalisiyor) return;
            var kok = KokKlasor();
            try
            {
                var kisiler = PvDepo.Yukle(kok);
                if (kisiler.Count == 0) { MesajKutusu.Bilgi(UstPencere(this), "Öğrenci listesi boş", "Önce Öğrenciler ekranından öğrencileri ekleyin.", true); return; }
                var gelen = Path.Combine(kok, "CLAUDE");
                var baslangic = Directory.Exists(gelen) ? gelen : kok;
                int nasil = MesajKutusu.Secim(UstPencere(this), "Evrak ekle", "BEP, bordro ve faturaları tanır, dosyaları adlandırır, öğrenci ve ay klasörüne yerleştirir. Yerleştirmeden önce sonucu gösterir.",
                    ("Klasör seç", "Klasördeki bütün PDF, fotoğraf ve .xls bordrolar tek tek okunur", Ik.Klasor),
                    ("Dosya seç", "Yalnız seçtiğiniz dosyalar", Ik.Belge));
                if (nasil < 0) return;
                List<string> dosyalar;
                if (nasil == 0)
                    using (var d = new FolderBrowserDialog { Description = "Evrakların bulunduğu klasörü seçin", SelectedPath = baslangic })
                    {
                        if (d.ShowDialog(UstPencere(this)) != DialogResult.OK) return;
                        dosyalar = PvEvrakAyirici.Dosyalar(kok, d.SelectedPath);
                    }
                else
                    using (var d = new OpenFileDialog { Title = "Evrakları seçin", Filter = "PDF, fotoğraf ve Excel bordrosu|*.pdf;*.jpg;*.jpeg;*.png;*.xls", Multiselect = true, InitialDirectory = baslangic })
                    {
                        if (d.ShowDialog(UstPencere(this)) != DialogResult.OK) return;
                        dosyalar = d.FileNames.ToList();
                    }
                if (dosyalar.Count == 0) { MesajKutusu.Bilgi(UstPencere(this), "Evrak bulunamadı", "Klasörde PDF, fotoğraf ya da .xls bordro yok.", true); return; }
                if (dosyalar.Count > PvEvrakAyirici.EnCokDosya) { MesajKutusu.Bilgi(UstPencere(this), "Çok fazla dosya", PvEvrakAyirici.EnCokDosya + " dosyadan fazlası var. Daha dar bir klasör seçin.", true); return; }

                bepCalisiyor = true; evrakEkle.Enabled = false;
                var sayfalar = await Task.Run(() => PvEvrakAyirici.Oku(dosyalar, kisiler, (i, n, ad) =>
                {
                    try { BeginInvoke(new Action(() => { if (!IsDisposed) durum.Text = "Okunuyor " + i + "/" + n + ": " + ad; })); } catch { }
                }));
                if (IsDisposed) return;
                if (!EksikleriSor(sayfalar)) return;

                // Seçilen klasördeki dosyalar kime ait ve ne olduğuna göre adlandırılır, gözle kontrol edilebilsin
                var adlandirma = await Task.Run(() => PvEvrakAyirici.Adlandir(kok, sayfalar));
                if (IsDisposed) return;
                var adOzeti = dosyalar.Count + " dosya okundu, " + adlandirma.Adlanan + " dosyanın adı kime ait ve ne olduğuna göre değişti."
                    + (adlandirma.Ayrilan > 0 ? " Birden fazla belge olan dosyalardan " + adlandirma.Ayrilan + " ayrı kopya KONTROL klasörüne çıkarıldı." : "")
                    + (adlandirma.Sorun.Count > 0 ? "\n" + Satirlar(adlandirma.Sorun, 8) : "");

                var net = sayfalar.Where(s => s.Hata == "" && s.Tani.Otomatik).ToList();
                var zayif = sayfalar.Where(s => s.Hata == "" && s.Tani.Tam && s.Tani.Zayif).ToList();
                var sorunlu = sayfalar.Where(s => !s.Tani.Tam || s.Hata != "").ToList();
                if (net.Count + zayif.Count == 0)
                {
                    MesajKutusu.Bilgi(UstPencere(this), "Yerleştirilecek evrak yok", adOzeti + "\n\n" + Satirlar(sorunlu.Select(s => s.Yer + ": " + (s.Hata != "" ? s.Hata : s.Tani.Sorun)), 20), true);
                    return;
                }
                var sb = new StringBuilder();
                sb.AppendLine(adOzeti + "\n\nYerleşecek:");
                sb.AppendLine(Satirlar(net.GroupBy(s => s.Etiket).Select(g => g.Key + (g.First().Tani.Bilgi != "" ? " (" + g.First().Tani.Bilgi + ")" : "")).OrderBy(x => x), 20));
                if (sorunlu.Count > 0) { sb.AppendLine("\nTanınamadı, yerleşmeyecek:"); sb.AppendLine(Satirlar(sorunlu.Select(s => s.Yer + ": " + (s.Hata != "" ? s.Hata : s.Tani.Sorun)), 8)); }
                sb.AppendLine("\nVar olan dosyaların üzerine yazılmaz.");
                if (MesajKutusu.Sor(UstPencere(this), "Evrak ekle", sb.ToString(), "Yerleştir") != true) { durum.Text = "İptal edildi, klasörlere hiçbir şey yazılmadı."; return; }
                if (zayif.Count > 0)
                {
                    var onay = MesajKutusu.Sor(UstPencere(this), "Ad ile bulunan sayfalar", "Bu sayfalar yalnız ad soyada bakılarak eşleşti (TC okunamadı). Doğruysa bunlar da yazılsın mı?\n\n" + Satirlar(zayif.Select(s => s.Etiket + "  (" + s.Yer + ")"), 15), "Bunları da yaz");
                    if (onay == true) foreach (var s in zayif) s.Onayli = true;
                }
                durum.Text = "Yerleştiriliyor…";
                var r = await Task.Run(() => PvEvrakAyirici.Yaz(kok, sayfalar));
                if (IsDisposed) return;
                var ozet = new StringBuilder();
                ozet.AppendLine(r.Yazilan.Count + " belge yerleşti. Asıl dosyalar yeni adlarıyla seçtiğiniz klasörde duruyor.");
                if (r.Atlanan.Count > 0) { ozet.AppendLine("\nYazılmayanlar:"); ozet.AppendLine(Satirlar(r.Atlanan, 20)); }
                MesajKutusu.Bilgi(UstPencere(this), "Evrak ekleme bitti", ozet.ToString(), r.Atlanan.Count > 0 || sorunlu.Count > 0);
                kaydet("Polis Vakfı: evrak ekle: " + r.Yazilan.Count + " belge yerleşti", r.Atlanan.Count == 0 ? 1 : 2);
            }
            catch (Exception e) { MesajKutusu.Bilgi(UstPencere(this), "Evrak eklenemedi", e.Message, true); }
            finally { bepCalisiyor = false; if (!IsDisposed) { evrakEkle.Enabled = true; Tara(); } }
        }

        static string Satirlar(IEnumerable<string> satirlar, int enCok)
        {
            var l = satirlar.ToList();
            return string.Join("\n", l.Take(enCok).Select(x => "• " + x)) + (l.Count > enCok ? "\n… ve " + (l.Count - enCok) + " satır daha" : "");
        }

        /// <summary>Ayı okunamayan ya da kardeşlerden hangisi olduğu belli olmayan sayfalar sorulur. Pencere kapatılırsa o sayfa atlanır.</summary>
        bool EksikleriSor(List<PvSayfaSonuc> sayfalar)
        {
            var aylar = Enumerable.Range(0, 7).Select(i => DateTime.Today.AddMonths(-i)).Select(d => d.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture)).ToList();
            foreach (var s in sayfalar.Where(x => x.Hata == "").ToList())
            {
                var t = s.Tani;
                if (t.Ogrenci == null && t.Adaylar.Count > 1)
                {
                    int i = MesajKutusu.Secim(UstPencere(this), "Hangi öğrenci?", s.Yer + ": " + t.Sorun + ".", t.Adaylar.Take(6).Select(k => (k.Ad, "Veli: " + k.Veli, Ik.Kisiler)).ToArray());
                    if (i < 0) continue;
                    t.Ogrenci = t.Adaylar[i]; t.Sorun = t.Ay == "" ? PvEvrakTani.AyOkunamadi : "";
                }
                if (t.Ogrenci != null && t.Tur != null && t.Ay == "" && t.Sorun == PvEvrakTani.AyOkunamadi)
                {
                    int i = MesajKutusu.Secim(UstPencere(this), "Hangi ay?", s.Yer + ": " + t.Ogrenci.Ad + " · " + PvMantik.TurAdi(t.Tur.Value) + ". Ayı okunamadı.", aylar.Select(a => (PvMantik.AyAdi(a), "", Ik.Takvim)).ToArray());
                    if (i < 0) continue;
                    t.Ay = aylar[i]; t.Sorun = "";
                }
            }
            return !IsDisposed;
        }

        void SekmeSec(bool bordro)
        {
            PvEk.RamEsle(sonuc, kisiler, raporlar);
            bordroSekmesi = bordro; sekmeEvrak.Secili = !bordro; sekmeBordro.Secili = bordro; sekmeOgr.Secili = false;
            sekmeEvrak.Invalidate(); sekmeBordro.Invalidate(); sekmeOgr.Invalidate();
            ogrPanel.Visible = false; ozet.Visible = kaydirma.Visible = true;
            kopyala.Visible = goruntu.Visible = bordro; onceki.Visible = sonraki.Visible = !bordro;
            Cizdir();
        }

        void OgrSekmesi()
        {
            sekmeEvrak.Secili = sekmeBordro.Secili = false; sekmeOgr.Secili = true;
            sekmeEvrak.Invalidate(); sekmeBordro.Invalidate(); sekmeOgr.Invalidate();
            kopyala.Visible = goruntu.Visible = onceki.Visible = sonraki.Visible = false;
            ozet.Visible = kaydirma.Visible = false; ogrPanel.Visible = true; ogrPanel.BringToFront();
            ogrPanel.Yukle();
        }

        void KlasorSec()
        {
            using (var d = new FolderBrowserDialog { Description = "Öğrenci klasörlerinin bulunduğu Polis Vakfı klasörünü seçin", SelectedPath = KokKlasor() })
            {
                if (d.ShowDialog(UstPencere(this)) != DialogResult.OK) return;
                try { File.WriteAllText(KlasorDosyasi, d.SelectedPath); } catch (Exception e) { kaydet("Polis Vakfı klasörü kaydedilemedi: " + e.Message, 2); }
                Tara();
            }
        }

        /// <summary>Klasörler ve Vakıf fatura tutarları arka planda okunur (ağ ya da yavaş disk olsa da pencere donmaz).</summary>
        void Tara()
        {
            if (taraniyor) return;
            taraniyor = true; durum.Text = "Klasörler okunuyor…";
            var kok = KokKlasor();
            Task.Run(() =>
            {
                PvSonuc s;
                try { s = PvMantik.Tara(kok); } catch (Exception e) { s = new PvSonuc { Kok = kok }; s.Uyarilar.Add("Tarama başarısız: " + e.Message); }
                var liste = new List<PvKisi>();
                try { liste = PvDepo.Yukle(kok); } catch (Exception e) { s.Uyarilar.Add("Öğrenci bilgileri okunamadı: " + e.Message); }
                // Evde destek öğrencileri Vakıf evrak ızgarasında, bordro listesinde ve fatura toplamında yer almaz
                var takip = new PvSonuc { Kok = s.Kok, Uyarilar = s.Uyarilar };
                var evde = new HashSet<string>(liste.Where(k => PvEk.EvdeMi(k, s.Ogrenciler.FirstOrDefault(o => PvMantik.AdAnahtari(o.Ad) == PvMantik.AdAnahtari(k.Ad)), DateTime.Today)).Select(k => PvMantik.AdAnahtari(k.Ad)));
                takip.Ogrenciler = s.Ogrenciler.Where(o => !evde.Contains(PvMantik.AdAnahtari(o.Ad))).ToList();
                var tutarlar = new Dictionary<string, PvEk.AyToplami>();
                try { tutarlar = PvEk.FaturaToplamlari(takip, PvFatura.Oku); } catch (Exception e) { s.Uyarilar.Add("Fatura tutarları okunamadı: " + e.Message); }
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        taraniyor = false; tarandi = true; if (IsDisposed) return;
                        sonuc = takip; tumu = s; kisiler = liste; toplamlar = tutarlar;
                        ogrPanel.Tarama(s); Guncelle();
                    }));
                }
                catch { taraniyor = false; }
            });
        }

        /// <summary>Arşiv ya da klasör verisi değişince açık görünümü tazeler.</summary>
        void Guncelle()
        {
            PvEk.RamEsle(sonuc, kisiler, raporlar);
            if (evrak.Visible) { DurumYaz(); EvrakYenile(); return; }
            if (bolum == 0) { KartlariYaz(); DurumYaz(); }
            else if (ogrPanel.Visible) DurumYaz();
            else Cizdir();
        }

        /// <summary>
        /// RAM raporlarını Raporlar arşivinden alır (dosya kopyalanmaz) ve RAM raporundaki veli, telefon, adres bilgisini
        /// profillerin boş alanlarına yazar.
        /// </summary>
        void ArsivOku()
        {
            if (arsivOkunuyor) return;
            if (pcListesi == null) { arsivDurumu = "Raporlar arşivi yalnız Sem Ajan panelinde okunur"; DurumYaz(); return; }
            var pc = RaporIstemci.Bul(pcListesi(), raporPc?.Invoke() ?? "");
            if (pc == null) { arsivDurumu = "Raporlar arşivine ulaşılamadı (rapor bilgisayarı kapalı olabilir); RAM yalnız klasörden sayılıyor"; DurumYaz(); return; }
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
                        if (bulunan.Count > 0 || hata == "") { raporlar = bulunan; ogrPanel.Raporlar(raporlar); }
                        arsivDurumu = hata != "" ? "Raporlar arşivi okunamadı: " + hata : "Arşivden " + raporlar.Count + " RAM raporu";
                        if (dolan > 0) { kaydet("Polis Vakfı: " + dolan + " öğrencinin boş bilgisi RAM raporundan dolduruldu", 1); Tara(); }
                        Guncelle();
                    }));
                }
                catch { arsivOkunuyor = false; }
            });
        }

        void RaporAc(PvRapor r)
        {
            var pc = pcListesi == null ? null : RaporIstemci.Bul(pcListesi(), raporPc?.Invoke() ?? "");
            if (pc == null) { MesajKutusu.Bilgi(UstPencere(this), "Rapor açılamadı", "Rapor bilgisayarına ulaşılamadı.", true); return; }
            durum.Text = "Rapor açılıyor…";
            Task.Run(() =>
            {
                string hata = "";
                try { RaporIstemci.AcDosya(RaporIstemci.Dosya(new PanelKanali(pc), r.Id, "ac")); } catch (Exception e) { hata = e.Message; }
                try { BeginInvoke(new Action(() => { if (IsDisposed) return; DurumYaz(); if (hata != "") MesajKutusu.Bilgi(UstPencere(this), "Rapor açılamadı", hata, true); })); } catch { }
            });
        }

        /// <summary>Veliye WhatsApp'ta hazır bordro mesajını açar. Mesaj gönderilmez: Gönder'e kullanıcı basar.</summary>
        internal void BordroHatirlat(PvMantik.BordroSatiri s)
        {
            var k = VeliKaydi(s.Ogrenci);
            var metin = PvEk.BordroMesaji(s.Ogrenci, s.Aylar);
            var no = PvEk.WaNumarasi(k?.Telefon);
            try
            {
                if (no == "")
                {
                    Clipboard.SetText(metin);
                    MesajKutusu.Bilgi(UstPencere(this), "Cep numarası yok", "Profilde geçerli bir cep numarası yok. Hazır mesaj kopyalandı; numarayı profile eklerseniz WhatsApp doğrudan açılır.", false);
                    return;
                }
                Process.Start(new ProcessStartInfo("https://wa.me/" + no + "?text=" + Uri.EscapeDataString(metin)) { UseShellExecute = true });
                kaydet("Polis Vakfı: " + s.Ogrenci + " için bordro mesajı WhatsApp'ta açıldı", 0);
            }
            catch (Exception e) { kaydet("WhatsApp açılamadı: " + e.Message, 2); }
        }

        internal PvKisi VeliKaydi(string ogrenci) => kisiler.FirstOrDefault(x => PvMantik.AdAnahtari(x.Ad) == PvMantik.AdAnahtari(ogrenci));

        static string Para(decimal d) => d.ToString("N2", System.Globalization.CultureInfo.GetCultureInfo("tr-TR"));

        List<string> Aylar()
        {
            return PvMantik.AyAraligi(baslangicAy, AyKaydir(baslangicAy, PencereAy - 1));
        }

        void Cizdir()
        {
            var aylar = bordroSekmesi ? BordroAylari() : Aylar();
            int tam = 0, eksikAy = 0, eksikBelge = 0, sorun = 0;
            foreach (var o in sonuc.Ogrenciler)
                foreach (var k in aylar)
                {
                    var a = o.Ay(k); if (a == null) continue;
                    var d = a.Durum;
                    if (d == PvAyDurum.Tam) tam++;
                    else if (d == PvAyDurum.Eksik) { eksikAy++; eksikBelge += a.Eksikler.Count; }
                    if (d != PvAyDurum.Gerekmiyor) sorun += a.Sorunlu.Count() + a.Cift.Count;
                }
            var bordro = PvMantik.EksikBordrolar(sonuc, aylar);
            ozet.Text = sonuc.Ogrenciler.Count + " öğrenci   ·   " + tam + " ay tam   ·   " + eksikAy + " ay eksik (" + eksikBelge + " belge)   ·   " + bordro.Sum(b => b.Aylar.Count) + " bordro bekliyor"
                        + (sorun > 0 ? "   ·   " + sorun + " uyarı (uygun olmayan ya da çift dosya)" : "");
            if (!bordroSekmesi)
            {
                var gorunen = aylar.Where(toplamlar.ContainsKey).ToList();
                if (gorunen.Count > 0) ozet.Text += "   ·   Vakıf faturası " + Para(gorunen.Sum(a => toplamlar[a].Tutar)) + " TL, " + gorunen.Sum(a => toplamlar[a].Seans) + " seans";
            }
            DurumYaz();
            cizim.Guncelle(sonuc, aylar, bordro, bordroSekmesi, toplamlar);
            kaydirma.AutoScrollPosition = new Point(0, 0);
        }

        void DurumYaz()
        {
            if (taraniyor || bepCalisiyor) return;
            var arsiv = arsivDurumu == "" ? "" : "   ·   " + arsivDurumu;
            string yad, yip; PvYedek.Oku(out yad, out yip);
            var yedek = pcListesi == null ? "" : yad == "" ? "   ·   yedek bilgisayarı seçilmedi" : "   ·   " + (PvYedek.Durum != "" ? PvYedek.Durum : "Yedek: " + yad + " (ilk kopyalama birkaç dakika içinde)");
            durum.Text = (sonuc.Uyarilar.Count > 0 ? "Uyarı: " + string.Join("; ", sonuc.Uyarilar.Take(3)) : "Klasör: " + sonuc.Kok) + arsiv + yedek;
        }

        /// <summary>Yedek bilgisayarı seçimi: Polis Vakfı klasörü 10 dakikada bir yalnız yeni ya da değişen dosyalarla oraya kopyalanır.</summary>
        void YedekSec()
        {
            if (pcListesi == null) { MesajKutusu.Bilgi(UstPencere(this), "Yedek", "Yedekleme yalnız Sem Ajan panelinde kullanılabilir (bu deneme penceresinde ağa bağlanılmaz).", false); return; }
            var h = pcListesi(); var yon = Izleme.YoneticiBul(h);
            var adaylar = h.Where(x => yon == null || !x.Ad.Equals(yon.Ad, StringComparison.OrdinalIgnoreCase)).OrderBy(x => x.Baslik).ToList();
            string yad, yip; PvYedek.Oku(out yad, out yip);
            var secenekler = adaylar.Select(x => (x.Baslik + (x.Acik ? "" : " (kapalı)") + (x.Ad.Equals(yad, StringComparison.OrdinalIgnoreCase) ? " · seçili" : ""), x.Ip, Ik.Masaustu)).ToList();
            secenekler.Add(("Yedeklemeyi kapat", "Seçili yedek bilgisayarı kaldırılır; var olan yedek dosyaları yerinde kalır", Ik.Kapat));
            int i = MesajKutusu.Secim(UstPencere(this), "Yedek bilgisayarı", "Polis Vakfı klasörü (evraklar ve öğrenci bilgileri) seçtiğiniz bilgisayara kopyalanır. Yedek bilgisayarında Sem'in güncel sürümü olmalı. Dosyalar şifreli bağlantıyla gider ve orada yalnız yöneticiler görebilir.", secenekler.ToArray());
            if (i < 0) return;
            if (i >= adaylar.Count) { PvYedek.Sec("", ""); kaydet("Polis Vakfı: yedekleme kapatıldı", 0); DurumYaz(); return; }
            PvYedek.Sec(adaylar[i].Ad, adaylar[i].Ip);
            kaydet("Polis Vakfı: yedek bilgisayarı " + adaylar[i].Baslik + " seçildi", 1);
            PvYedek.Durum = "Yedek: " + adaylar[i].Baslik + ", kopyalama başlıyor…";
            PvYedek.Simdi(() => KokKlasor()); DurumYaz();
        }

        /// <summary>Bordro sekmesi: 2026-06'dan, en son BEP ya da fatura olan aya kadar.</summary>
        List<string> BordroAylari()
        {
            string son = "2026-06";
            foreach (var o in sonuc.Ogrenciler)
                foreach (var a in o.Aylar.Values)
                    if (a.Durum != PvAyDurum.Gerekmiyor && string.CompareOrdinal(a.Kod, son) > 0) son = a.Kod;
            return PvMantik.AyAraligi("2026-06", son);
        }

        void MetniKopyala()
        {
            var b = PvMantik.EksikBordrolar(sonuc, BordroAylari());
            if (b.Count == 0) { MesajKutusu.Bilgi(this, "Eksik bordro yok", "Bütün öğrencilerin bordroları tam.", false); return; }
            var sb = new StringBuilder();
            foreach (var s in b) sb.AppendLine(s.Ogrenci + ": " + string.Join(", ", s.Aylar.Select(PvMantik.AyAdi)) + " bordrosu eksik");
            try { Clipboard.SetText(sb.ToString()); kaydet("Polis Vakfı: eksik bordro listesi kopyalandı", 1); }
            catch (Exception e) { kaydet("Kopyalanamadı: " + e.Message, 2); }
        }

        /// <summary>Eksik bordro tablosunun tamamını (kaydırma gerekse de) resim olarak panoya kopyalar.</summary>
        void GoruntuKopyala()
        {
            if (cizim.BordroSayisi == 0) { MesajKutusu.Bilgi(UstPencere(this), "Eksik bordro yok", "Bütün öğrencilerin bordroları tam.", false); return; }
            try
            {
                using (var resim = cizim.BordroResmi()) Clipboard.SetImage(resim);
                durum.Text = "Görüntü kopyalandı. WhatsApp'ta ya da e-postada Ctrl+V ile yapıştırın.";
                kaydet("Polis Vakfı: eksik bordro tablosunun görüntüsü kopyalandı", 1);
            }
            catch (Exception e) { MesajKutusu.Bilgi(UstPencere(this), "Kopyalanamadı", e.Message, true); }
        }

        /// <summary>Öğrencinin bir ayının belge listesi ve önizlemesi; sekmelerin yerini alır.</summary>
        internal void EvrakGoster(string ogrenci, string ay)
        {
            evraktanOnce = kaydirma.Visible ? 1 : 0;
            evrakOgrenci = ogrenci; evrakAy = ay;
            foreach (Control c in Icerik.Controls) if (c != evrak && c != durum) c.Visible = false;
            evrak.Visible = true; EvrakYenile();
            evrak.Focus();
        }

        void EvrakYenile()
        {
            var o = sonuc.Ogrenciler.FirstOrDefault(x => PvMantik.AdAnahtari(x.Ad) == PvMantik.AdAnahtari(evrakOgrenci));
            if (o == null) { EvraktanDon(); return; }
            evrak.Goster(o, evrakAy);
        }

        /// <summary>Profilden: öğrencinin en son evraklı ayı.</summary>
        void EvraklariAc(string ogrenci)
        {
            var o = sonuc.Ogrenciler.FirstOrDefault(x => PvMantik.AdAnahtari(x.Ad) == PvMantik.AdAnahtari(ogrenci));
            if (o == null) { MesajKutusu.Bilgi(UstPencere(this), "Evrak yok", "Bu öğrencinin henüz klasörü yok.", false); return; }
            var ay = o.Aylar.Values.Where(a => a.Dosyalar.Count > 0).Select(a => a.Kod).LastOrDefault() ?? DateTime.Today.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
            EvrakGoster(o.Ad, ay);
        }

        int evraktanOnce;   // 0: öğrenciler, 1: ızgara
        void EvraktanDon()
        {
            evrak.Visible = false; evrakOgrenci = "";
            int geldigi = evraktanOnce;
            BolumSec(1);
            if (geldigi == 1) SekmeSec(false);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (evrak != null && evrak.Visible && evrak.Tus(keyData)) return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }

        internal void KlasorAc(string yol)
        {
            try { if (Directory.Exists(yol)) Process.Start("explorer.exe", "\"" + yol + "\""); }
            catch (Exception e) { kaydet("Klasör açılamadı: " + e.Message, 2); }
        }

        internal void IpucuYaz(Control c, string metin) { ipucu.SetToolTip(c, metin); }

        // ------------------------------------------------------------------ çizim
        class PvCizim : Control
        {
            readonly PolisVakfiForm ust;
            PvSonuc sonuc = new PvSonuc(); List<string> aylar = new List<string>(); List<PvMantik.BordroSatiri> bordro = new List<PvMantik.BordroSatiri>(); bool bordroModu;
            string sonIpucu = "";
            bool resimIcin;
            public int BordroSayisi => bordro.Count;

            /// <summary>Başlıklı, beyaz zeminli tablo resmi ("WhatsApp'ta hatırlat" bağlantıları olmadan).</summary>
            public Bitmap BordroResmi()
            {
                int bas = Tema.S(44), yuk = bas + BaslikYuksekligi + bordro.Sum(x => BordroYuksekligi(x, Width)) + Tema.S(10);
                int gen = Width - BagGenisligi;
                var resim = new Bitmap(gen, yuk);
                using (var g = Graphics.FromImage(resim))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                    g.Clear(Color.White);
                    Metin(g, "Polis Vakfı · Bordrosu eksik öğrenciler · " + DateTime.Today.ToString("dd.MM.yyyy"),
                        new Rectangle(Tema.S(6), 0, gen - Tema.S(12), bas), Tema.YaziKalin(Tema.Pt.Govde), Renk.Yazi, StringAlignment.Near);
                    g.TranslateTransform(0, bas);
                    resimIcin = true;
                    try { BordroCiz(g); } finally { resimIcin = false; }
                }
                return resim;
            }
            Dictionary<string, PvEk.AyToplami> toplamlar = new Dictionary<string, PvEk.AyToplami>();

            public PvCizim(PolisVakfiForm ust)
            {
                this.ust = ust; DoubleBuffered = true; ResizeRedraw = true; BackColor = Renk.Zemin;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            }

            int AdGenisligi => Tema.S(220);
            int ToplamYuksekligi => Tema.S(66);
            int HucreGenislik => Tema.S(86);
            int SatirYuksekligi => Tema.S(46);
            int BaslikYuksekligi => Tema.S(32);

            public void Guncelle(PvSonuc s, List<string> a, List<PvMantik.BordroSatiri> b, bool bordroModu, Dictionary<string, PvEk.AyToplami> t)
            {
                sonuc = s; aylar = a; bordro = b; this.bordroModu = bordroModu; toplamlar = t; AyarlaBoyut(); Invalidate();
            }

            public void AyarlaBoyut()
            {
                var kap = Parent as Panel; int w = kap != null ? kap.ClientSize.Width : 800;
                int satir = bordroModu ? Math.Max(1, bordro.Count) : Math.Max(1, sonuc.Ogrenciler.Count);
                int gen = bordroModu ? w : Math.Max(w, AdGenisligi + aylar.Count * HucreGenislik + Tema.S(8));
                Size = new Size(gen, BaslikYuksekligi + (bordroModu && bordro.Count > 0 ? Enumerable.Range(0, bordro.Count).Sum(i => BordroYuksekligi(bordro[i], gen)) : satir * SatirYuksekligi) + Tema.S(bordroModu ? 60 : 130));
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Renk.Zemin);
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                if (sonuc.Ogrenciler.Count == 0)
                {
                    Metin(g, "Öğrenci klasörü bulunamadı. Sağ üstteki \"Klasör\" düğmesiyle Polis Vakfı klasörünü seçin.", new Rectangle(0, Tema.S(20), Width, Tema.S(30)), Tema.Yazi(Tema.Pt.Govde), Renk.Yazi2, StringAlignment.Near);
                    return;
                }
                if (bordroModu) BordroCiz(g); else IzgaraCiz(g);
            }

            static void Metin(Graphics g, string t, Rectangle r, Font f, Color c, StringAlignment h)
            {
                using (var sf = new StringFormat { Alignment = h, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                using (var b = new SolidBrush(c)) g.DrawString(t, f, b, r, sf);
            }

            static GraphicsPath Yuvarlak(Rectangle r, int yaricap)
            {
                var p = new GraphicsPath(); int d = Math.Max(1, yaricap * 2);
                p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure(); return p;
            }

            void IzgaraCiz(Graphics g)
            {
                var yazi = Tema.Yazi(Tema.Pt.Govde); var kalin = Tema.YaziKalin(Tema.Pt.Govde); var kucuk = Tema.Yazi(Tema.Pt.Etiket);
                for (int i = 0; i < aylar.Count; i++)
                    Metin(g, PvMantik.KisaAyAdi(aylar[i]), new Rectangle(AdGenisligi + i * HucreGenislik, 0, HucreGenislik, BaslikYuksekligi), Tema.YaziKalin(Tema.Pt.Ikincil), Renk.Yazi2, StringAlignment.Center);
                using (var p = new Pen(Renk.Cizgi)) g.DrawLine(p, 0, BaslikYuksekligi, Width, BaslikYuksekligi);
                int y = BaslikYuksekligi;
                foreach (var o in sonuc.Ogrenciler)
                {
                    Metin(g, o.Ad, new Rectangle(Tema.S(6), y, AdGenisligi - Tema.S(10), SatirYuksekligi), kalin, Renk.Yazi, StringAlignment.Near);
                    for (int i = 0; i < aylar.Count; i++)
                        HucreCiz(g, o.Ay(aylar[i]), new Rectangle(AdGenisligi + i * HucreGenislik + Tema.S(4), y + Tema.S(4), HucreGenislik - Tema.S(8), SatirYuksekligi - Tema.S(8)), kucuk);
                    using (var p = new Pen(Renk.Cizgi)) g.DrawLine(p, 0, y + SatirYuksekligi, Width, y + SatirYuksekligi);
                    y += SatirYuksekligi;
                }
                // Ayın Vakıf faturası toplamı (klasördeki faturalardan)
                Metin(g, "Vakıf faturası (TL)", new Rectangle(Tema.S(6), y, AdGenisligi - Tema.S(10), SatirYuksekligi), Tema.YaziKalin(Tema.Pt.Ikincil), Renk.Yazi2, StringAlignment.Near);
                for (int i = 0; i < aylar.Count; i++)
                {
                    PvEk.AyToplami t; var r = new Rectangle(AdGenisligi + i * HucreGenislik, y + Tema.S(5), HucreGenislik, Tema.S(20));
                    if (!toplamlar.TryGetValue(aylar[i], out t)) { Metin(g, "—", r, kucuk, Renk.Yazi3, StringAlignment.Center); continue; }
                    Metin(g, Para(t.Tutar), r, kalin, Renk.Yazi, StringAlignment.Center);
                    r.Y += Tema.S(19);
                    bool supheli = t.Supheli > 0;
                    Metin(g, t.Adet == 0 ? "" : t.Seans + " seans" + (supheli ? " ?" : " ✓"), r, kalin, supheli ? Renk.TuruncuKoyu : Renk.YesilKoyu, StringAlignment.Center);
                    r.Y += Tema.S(19);
                    Metin(g, t.Okunamayan > 0 ? t.Okunamayan + " okunamadı" : t.Adet + " fatura", r, kucuk, t.Okunamayan > 0 ? Renk.TuruncuKoyu : Renk.Yazi3, StringAlignment.Center);
                }
                using (var p = new Pen(Renk.Cizgi)) g.DrawLine(p, 0, y + ToplamYuksekligi, Width, y + ToplamYuksekligi);
                y += ToplamYuksekligi;
                // Gösterge
                int ly = y + Tema.S(14), lx = Tema.S(6);
                lx = Gosterge(g, lx, ly, Renk.Yesil, "var", kucuk); lx = Gosterge(g, lx, ly, Renk.Hata, "eksik", kucuk);
                lx = Gosterge(g, lx, ly, Renk.Turuncu, "uyarı: PDF değil, 2 MB üstü ya da aynı belgeden iki dosya", kucuk);
                Metin(g, "Gri: o ay BEP ya da fatura yok, atlanır.   Sıra: Bordro, BEP Vakıf, BEP MEB / RAM, Fatura MEB, Fatura Vakıf.   Hücreye tıklayınca evraklar açılır.",
                    new Rectangle(Tema.S(6), ly + Tema.S(20), Width - Tema.S(12), Tema.S(20)), kucuk, Renk.Yazi3, StringAlignment.Near);
            }

            int Gosterge(Graphics g, int x, int y, Color c, string t, Font f)
            {
                int d = Tema.S(10);
                using (var b = new SolidBrush(c)) g.FillEllipse(b, x, y + Tema.S(5), d, d);
                var olcu = TextRenderer.MeasureText(t, f);
                Metin(g, t, new Rectangle(x + d + Tema.S(6), y, olcu.Width + Tema.S(10), Tema.S(20)), f, Renk.Yazi2, StringAlignment.Near);
                return x + d + Tema.S(6) + olcu.Width + Tema.S(26);
            }

            void HucreCiz(Graphics g, PvAy a, Rectangle r, Font f)
            {
                if (a == null || a.Durum == PvAyDurum.Gerekmiyor)
                {
                    using (var yol = Yuvarlak(r, Tema.S(6))) using (var b = new SolidBrush(Renk.Alan)) g.FillPath(b, yol);
                    Metin(g, "—", r, f, Renk.Yazi3, StringAlignment.Center);
                    return;
                }
                var zemin = a.Durum == PvAyDurum.Tam ? Renk.Ton(Renk.Yesil, 0.10) : Renk.Ton(Renk.Hata, 0.07);
                using (var yol = Yuvarlak(r, Tema.S(6))) using (var b = new SolidBrush(zemin)) g.FillPath(b, yol);
                var turler = a.Gerekli; int d = Tema.S(10), bosluk = Tema.S(6);
                int satirSayisi = (turler.Length + 2) / 3, toplamW = 3 * d + 2 * bosluk, toplamH = satirSayisi * d + (satirSayisi - 1) * bosluk;
                int x0 = r.X + (r.Width - toplamW) / 2, y0 = r.Y + (r.Height - toplamH) / 2;
                for (int i = 0; i < turler.Length; i++)
                {
                    int cx = x0 + (i % 3) * (d + bosluk), cy = y0 + (i / 3) * (d + bosluk);
                    Color c = Renk.Hata;
                    if (a.Var(turler[i])) c = a.Sorunlu.Any(x => x.Tur == turler[i]) || a.Cift.Contains(turler[i]) ? Renk.Turuncu : Renk.Yesil;
                    using (var b = new SolidBrush(c)) g.FillEllipse(b, cx, cy, d, d);
                }
            }

            void BordroCiz(Graphics g)
            {
                var kalin = Tema.YaziKalin(Tema.Pt.Govde); var yazi = Tema.Yazi(Tema.Pt.Govde);
                Metin(g, "Öğrenci", new Rectangle(Tema.S(6), 0, BordroAdGenisligi, BaslikYuksekligi), Tema.YaziKalin(Tema.Pt.Ikincil), Renk.Yazi2, StringAlignment.Near);
                Metin(g, "Veli", new Rectangle(BordroAdGenisligi, 0, VeliGenisligi, BaslikYuksekligi), Tema.YaziKalin(Tema.Pt.Ikincil), Renk.Yazi2, StringAlignment.Near);
                Metin(g, "Bordrosu eksik aylar (o ay BEP ya da faturası olanlar)", new Rectangle(BordroAdGenisligi + VeliGenisligi, 0, Width - BordroAdGenisligi - VeliGenisligi, BaslikYuksekligi), Tema.YaziKalin(Tema.Pt.Ikincil), Renk.Yazi2, StringAlignment.Near);
                using (var p = new Pen(Renk.Cizgi)) g.DrawLine(p, 0, BaslikYuksekligi, Width, BaslikYuksekligi);
                int y = BaslikYuksekligi;
                if (bordro.Count == 0)
                {
                    Metin(g, "Eksik bordro yok. Bütün öğrencilerin bordroları tam.", new Rectangle(Tema.S(6), y, Width, SatirYuksekligi), yazi, Renk.YesilKoyu, StringAlignment.Near);
                    return;
                }
                foreach (var s in bordro)
                {
                    Metin(g, s.Ogrenci, new Rectangle(Tema.S(6), y, BordroAdGenisligi - Tema.S(10), SatirYuksekligi), kalin, Renk.Yazi, StringAlignment.Near);
                    var veli = ust.VeliKaydi(s.Ogrenci);
                    Metin(g, veli == null || veli.Veli == "" ? "—" : veli.Veli, new Rectangle(BordroAdGenisligi, y + Tema.S(4), VeliGenisligi - Tema.S(8), Tema.S(20)), yazi, Renk.Yazi, StringAlignment.Near);
                    Metin(g, veli == null || veli.Telefon == "" ? "telefon yok" : veli.Telefon, new Rectangle(BordroAdGenisligi, y + Tema.S(23), VeliGenisligi - Tema.S(8), Tema.S(18)), Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi3, StringAlignment.Near);
                    if (!resimIcin) Metin(g, "WhatsApp'ta hatırlat", new Rectangle(Width - BagGenisligi, y, BagGenisligi - Tema.S(8), SatirYuksekligi), Tema.YaziKalin(Tema.Pt.Ikincil), Renk.YesilKoyu, StringAlignment.Far);
                    foreach (var (kod, r) in Kutular(s, Width))
                    {
                        var rr = r; rr.Offset(0, y);
                        using (var yol = Yuvarlak(rr, Tema.S(6))) using (var b = new SolidBrush(Renk.Ton(Renk.Hata, 0.10))) g.FillPath(b, yol);
                        Metin(g, PvMantik.KisaAyAdi(kod), rr, Tema.Yazi(Tema.Pt.Ikincil), Renk.HataKoyu, StringAlignment.Center);
                    }
                    int h = BordroYuksekligi(s, Width);
                    using (var p = new Pen(Renk.Cizgi)) g.DrawLine(p, 0, y + h, Width, y + h);
                    y += h;
                }
            }

            /// <summary>Bir öğrencinin ay kutuları (satır başına göre). Sığmayan ay alt satıra geçer, hiçbiri gizlenmez.</summary>
            List<(string kod, Rectangle r)> Kutular(PvMantik.BordroSatiri s, int genislik)
            {
                var sonuc = new List<(string, Rectangle)>();
                var yazi = Tema.Yazi(Tema.Pt.Ikincil);
                int ilk = BordroAdGenisligi + VeliGenisligi, son = genislik - BagGenisligi - Tema.S(8), x = ilk, y = Tema.S(10), yuk = SatirYuksekligi - Tema.S(20);
                foreach (var k in s.Aylar)
                {
                    int w = TextRenderer.MeasureText(PvMantik.KisaAyAdi(k), yazi).Width + Tema.S(8);
                    if (x > ilk && x + w > son) { x = ilk; y += yuk + Tema.S(4); }
                    sonuc.Add((k, new Rectangle(x, y, w, yuk)));
                    x += w + Tema.S(4);
                }
                return sonuc;
            }

            int BordroYuksekligi(PvMantik.BordroSatiri s, int genislik)
            {
                var k = Kutular(s, genislik);
                return k.Count == 0 ? SatirYuksekligi : Math.Max(SatirYuksekligi, k[k.Count - 1].r.Bottom + Tema.S(10));
            }

            // Bordro sekmesinin sütunları: aylar tek satıra sığsın diye dar
            int BordroAdGenisligi => Tema.S(180);
            int VeliGenisligi => Tema.S(160);
            int BagGenisligi => Tema.S(140);

            /// <summary>Bordro sekmesinde farenin üstündeki satır: veli adı ya da "WhatsApp'ta hatırlat".</summary>
            PvMantik.BordroSatiri Hatirlat(Point p)
            {
                if (!bordroModu || p.Y < BaslikYuksekligi) return null;
                if (!((p.X >= BordroAdGenisligi && p.X < BordroAdGenisligi + VeliGenisligi) || p.X >= Width - BagGenisligi)) return null;
                int y = BaslikYuksekligi;
                foreach (var s in bordro)
                {
                    y += BordroYuksekligi(s, Width);
                    if (p.Y < y) return s;
                }
                return null;
            }

            protected override void OnMouseClick(MouseEventArgs e)
            {
                base.OnMouseClick(e);
                if (e.Button != MouseButtons.Left) return;
                var s = Hatirlat(e.Location);
                if (s != null) { ust.BordroHatirlat(s); return; }
                PvOgrenci o; PvAy a;
                if (Hucre(e.Location, out o, out a)) ust.EvrakGoster(o.Ad, aylar[(e.X - AdGenisligi) / HucreGenislik]);
            }

            /// <summary>Toplam satırında seans doğrulamasının ayrıntısı.</summary>
            string ToplamIpucu(Point p)
            {
                int y = BaslikYuksekligi + sonuc.Ogrenciler.Count * SatirYuksekligi, sut = (p.X - AdGenisligi) / HucreGenislik;
                PvEk.AyToplami t;
                if (p.Y < y || p.Y >= y + ToplamYuksekligi || p.X < AdGenisligi || sut >= aylar.Count || !toplamlar.TryGetValue(aylar[sut], out t)) return "";
                var m = PvMantik.AyAdi(aylar[sut]) + " · " + t.Adet + " Vakıf faturası"
                      + "\nFaturalardaki derslerin toplamı: " + t.Seans + " seans"
                      + (t.SeansBedeli > 0 ? "\nTutar ÷ seans bedeli (" + Para(t.SeansBedeli) + " TL, KDV dahil): " + t.SeansHesap + " seans" : "\nSeans bedeli faturadan okunamadı");
                m += t.Supheli == 0 ? "\nİki hesap tutuyor." : "\n" + t.Supheli + " faturada iki hesap doğrulanamadı, faturayı kontrol edin.";
                return t.Okunamayan > 0 ? m + "\n" + t.Okunamayan + " fatura okunamadı, toplama girmedi." : m;
            }

            // ---- fare: ipucu ve çift tıkla klasör aç
            bool Hucre(Point p, out PvOgrenci o, out PvAy a)
            {
                o = null; a = null;
                if (bordroModu || p.Y < BaslikYuksekligi || p.X < AdGenisligi) return false;
                int sat = (p.Y - BaslikYuksekligi) / SatirYuksekligi, sut = (p.X - AdGenisligi) / HucreGenislik;
                if (sat < 0 || sat >= sonuc.Ogrenciler.Count || sut < 0 || sut >= aylar.Count) return false;
                o = sonuc.Ogrenciler[sat]; a = o.Ay(aylar[sut]); return true;
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                string t = "";
                PvOgrenci o; PvAy a;
                Cursor = Hatirlat(e.Location) != null || Hucre(e.Location, out o, out a) ? Cursors.Hand : Cursors.Default;
                if (Hucre(e.Location, out o, out a))
                {
                    int sut = (e.X - AdGenisligi) / HucreGenislik; var kod = aylar[sut];
                    t = o.Ad + " · " + PvMantik.AyAdi(kod);
                    if (a == null || a.Durum == PvAyDurum.Gerekmiyor) t += "\nBu ay BEP ya da fatura yok, atlanır.";
                    else
                    {
                        if (a.Eksikler.Count == 0) t += "\nBütün belgeler tam.";
                        else t += "\nEksik: " + string.Join(", ", a.Eksikler.Select(PvMantik.TurAdi));
                        foreach (var d in a.Sorunlu) t += "\n" + Path.GetFileName(d.Yol) + (d.Pdf ? "" : " (PDF değil)") + (d.Buyuk ? " (2 MB üstü)" : "");
                        foreach (var c in a.Cift) t += "\nÇift dosya: " + PvMantik.TurAdi(c) + " için " + a.Dosyalar[c].Count + " dosya var";
                        foreach (var n in a.Taninmayan) t += "\nTanınmayan dosya: " + n;
                        foreach (var r in a.ArsivRam) t += "\nRAM arşivde: " + (r.Baslangic?.ToString("dd.MM.yyyy") ?? "?") + " – " + (r.Surekli ? "süresiz" : r.SonGun?.ToString("dd.MM.yyyy") ?? "?");
                        t += "\nTıklayınca evraklar açılır.";
                    }
                }
                else if (!bordroModu) t = ToplamIpucu(e.Location);
                if (t != sonIpucu) { sonIpucu = t; ust.IpucuYaz(this, t); }
            }

        }
    }
}
