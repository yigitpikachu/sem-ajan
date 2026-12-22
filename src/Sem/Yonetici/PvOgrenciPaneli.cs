// Polis Vakfı > Öğrenciler (bölümün ana sayfası): öğrenci listesi ve her öğrencinin profil ekranı.
// İki bölüm (Polis Vakfı, Evde destek), her birinde Öğrenciler ve Ayrılanlar. Satıra tıklayınca profil açılır: bilgiler, Kaydet, Pasife al / Geri al, Klasörü aç.
// Veriler POLİS VAKFI klasöründeki OGRENCI-BILGI.xml dosyasında durur; mantık PolisVakfi/PvDepo.cs (testli).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.PolisVakfi;
using MK = Sem.Arayuz.MesajKutusu;

namespace Sem.Yonetici
{
    class PvOgrenciPaneli : Panel
    {
        class Satir
        {
            public PvKisi Kisi;          // profili olmayan (yalnız klasörü olan) öğrencide boş TC'li taslak
            public bool Profilsiz;
            public PvGrup Grup;
            public string Durum = "", SonAy = "", Ram = "", RamBitis = "";
            public bool Evde;
            public Color DurumRengi = Renk.Yazi3;
            public int EksikAy, EksikBordro;
        }

        readonly Func<string> kokAl; readonly Action degisti; readonly Action<string, int> kaydet;
        PvSonuc tarama = new PvSonuc(); bool taramaVar;
        List<PvKisi> tum = new List<PvKisi>();
        List<Satir> hepsi = new List<Satir>();
        bool evde, ayrilan;                 // hangi bölüm, hangi liste
        List<PvRapor> raporlar = new List<PvRapor>();
        /// <summary>Profildeki "Evrakları gör": öğrencinin ay ekranı.</summary>
        public Action<string> EvraklariAc;
        /// <summary>Arşivden bir raporu açar (yalnız Sem Ajan panelinde).</summary>
        public Action<PvRapor> RaporAc;

        // liste görünümü
        readonly Panel listeSayfasi = new Panel(), basliklar = new Panel();
        readonly PvListe liste = new PvListe();
        readonly Buton ekle;
        readonly Hap grupAktif, grupAyrilan;
        readonly Label listeBilgi, ozet;
        // kopyalanabilir hücre: üzerine gelinen sütun ve kısa süre "Kopyalandı" yazan hücre ("ad|sütun")
        int uzerindeSutun = -1, kopyaSatir = -1; string kopyalandi = "";
        readonly Timer kopyaZaman = new Timer { Interval = 1400 };

        // profil görünümü
        readonly Panel profilSayfasi = new Panel { Visible = false }, kaydirma = new Panel { AutoScroll = true }, alanKutusu = new Panel();
        readonly Buton geri, kaydetDugme, pasifDugme, klasorDugme, evrakDugme, sicilKopyala, telefonKopyala, adresKopyala;
        readonly Label baslik, bilgi;
        readonly Panel ramKutusu = new Panel { BackColor = Color.Transparent };
        readonly Giris ad = new Giris { Ipucu = "Ad Soyad" }, tc = new Giris { Ipucu = "11 haneli TC" }, veli = new Giris { Ipucu = "Veli adı soyadı" },
                       veliTc = new Giris { Ipucu = "Veli TC (isteğe bağlı)" }, sicil = new Giris { Ipucu = "6 haneli sicil" }, adres = new Giris { Ipucu = "Adres (isteğe bağlı)" },
                       telefon = new Giris { Ipucu = "Telefon (isteğe bağlı)" }, not = new Giris(false, true) { Ipucu = "Not (isteğe bağlı)" };
        readonly Label[] etiketler;
        PvKisi secili; bool yeniMod;

        public PvOgrenciPaneli(Func<string> kokAl, Action degisti, Action<string, int> kaydet)
        {
            this.kokAl = kokAl; this.degisti = degisti; this.kaydet = kaydet;
            BackColor = Renk.Zemin;

            ekle = new Buton("Öğrenci ekle", Ik.Ekle, ButonTuru.Ikincil);
            grupAktif = new Hap("Öğrenciler") { Secili = true };
            grupAyrilan = new Hap("Ayrılanlar");
            ozet = Yazi.Etiket("", Tema.Pt.Ikincil, false, Renk.Yazi3, false); ozet.AutoEllipsis = true; ozet.TextAlign = ContentAlignment.MiddleRight;
            listeBilgi = Yazi.Etiket("", Tema.Pt.Ikincil, false, Renk.Yazi3, false); listeBilgi.AutoEllipsis = true; listeBilgi.TextAlign = ContentAlignment.MiddleLeft;
            liste.ItemHeight = Tema.S(44);
            liste.Bos = () => ayrilan ? ("Ayrılan yok", "") : ("Öğrenci yok", "\"Öğrenci ekle\" ile başlayın.");
            liste.DrawItem += SatirCiz;
            liste.MouseClick += ListeTikla;
            liste.MouseMove += ListeUzerinde;
            liste.MouseLeave += (s, e) => uzerindeSutun = -1;
            liste.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter && liste.SelectedItem is Satir x) ProfilAc(x); };
            kopyaZaman.Tick += (s, e) => { kopyaZaman.Stop(); kopyalandi = ""; liste.SatirYenile(kopyaSatir); };
            basliklar.Paint += BaslikCiz; basliklar.Resize += (s, e) => basliklar.Invalidate();
            listeSayfasi.Controls.AddRange(new Control[] { ekle, grupAktif, grupAyrilan, ozet, listeBilgi, basliklar, liste });
            Disposed += (s, e) => kopyaZaman.Dispose();

            geri = new Buton("Listeye dön", Ik.Sol, ButonTuru.Ikincil);
            kaydetDugme = new Buton("Kaydet", Ik.Tik, ButonTuru.Birincil);
            pasifDugme = new Buton("Pasife al", Ik.Eksi, ButonTuru.Ikincil);
            klasorDugme = new Buton("Klasörü aç", Ik.KlasorAc, ButonTuru.Ikincil);
            evrakDugme = new Buton("Evrakları gör", Ik.Belge, ButonTuru.Ikincil);
            baslik = Yazi.Etiket("", Tema.Pt.Baslik, true, null, false); baslik.AutoEllipsis = true;
            bilgi = Yazi.Etiket("", Tema.Pt.Ikincil, false, Renk.Yazi2, false); bilgi.AutoEllipsis = true;
            etiketler = new[] { "Ad Soyad", "TC kimlik no", "Veli", "Veli TC", "Sicil no", "Telefon", "Adres", "Not", "RAM raporları" }.Select(t => Yazi.Etiket(t, Tema.Pt.Etiket, true, Renk.Yazi3)).ToArray();
            alanKutusu.Controls.AddRange(new Control[] { ad, tc, veli, veliTc, sicil, telefon, adres, not, ramKutusu });
            alanKutusu.Controls.AddRange(etiketler);
            sicilKopyala = new Buton("", Ik.Kopyala, ButonTuru.Sade); telefonKopyala = new Buton("", Ik.Kopyala, ButonTuru.Sade);
            alanKutusu.Controls.Add(sicilKopyala); alanKutusu.Controls.Add(telefonKopyala);
            adresKopyala = new Buton("", Ik.Kopyala, ButonTuru.Sade); alanKutusu.Controls.Add(adresKopyala);
            kaydirma.Controls.Add(alanKutusu);
            profilSayfasi.Controls.AddRange(new Control[] { geri, kaydetDugme, pasifDugme, klasorDugme, evrakDugme, baslik, bilgi, kaydirma });
            evrakDugme.Click += (s, e) => { if (secili != null) EvraklariAc?.Invoke(secili.Ad); };

            ekle.Click += (s, e) => YeniBaslat("");
            grupAktif.Click += (s, e) => { ayrilan = false; ListeYenile(null); };
            grupAyrilan.Click += (s, e) => { ayrilan = true; ListeYenile(null); };
            adresKopyala.Click += (s, e) => Kopyala(adres.Text, "Adres", bilgi);
            sicilKopyala.Click += (s, e) => Kopyala(sicil.Text, "Sicil no", bilgi);
            telefonKopyala.Click += (s, e) => Kopyala(telefon.Text, "Telefon", bilgi);
            geri.Click += (s, e) => ListeyeDon(null);
            kaydetDugme.Click += (s, e) => KaydetTikla();
            pasifDugme.Click += (s, e) => PasifTikla();
            klasorDugme.Click += (s, e) => KlasorAc();

            Controls.Add(listeSayfasi); Controls.Add(profilSayfasi);
            Resize += (s, e) => Diz();
            Diz();
            Yukle();
        }

        /// <summary>Klasör taraması bitince çağrılır: listedeki evrak durumu güncellenir.</summary>
        public void Tarama(PvSonuc s) { tarama = s; taramaVar = true; Yukle(); }

        /// <summary>Bölümdeki (ayrılanlar hariç) öğrenci sayısı.</summary>
        public int Sayi(bool evdeDestek) => hepsi.Count(s => s.Evde == evdeDestek && s.Grup != PvGrup.Ayrilan);

        /// <summary>Hangi bölümün listesi gösterilecek.</summary>
        public void Bolum(bool evdeDestek)
        {
            evde = evdeDestek; ayrilan = false; yeniMod = false; secili = null;
            profilSayfasi.Visible = false; listeSayfasi.Visible = true;
            Yukle();
        }

        /// <summary>Raporlar arşivinden gelen RAM raporları.</summary>
        public void Raporlar(List<PvRapor> r) { raporlar = r ?? new List<PvRapor>(); ListeYenile(null); }

        /// <summary>Profilleri dosyadan okuyup listeyi yeniler (profil ekranı açıksa ona dokunmaz).</summary>
        public void Yukle()
        {
            string hata = "";
            try { tum = PvDepo.Yukle(kokAl()); }
            catch (Exception e) { tum = new List<PvKisi>(); hata = "Öğrenci dosyası okunamadı: " + e.Message; }
            ListeYenile(null);
            if (hata != "") listeBilgi.Text = hata;
        }

        static string Normal(string s) => PvMantik.AdAnahtari(s);

        Satir SatirKur(PvKisi k, bool profilsiz)
        {
            var s = new Satir { Kisi = k, Profilsiz = profilsiz };
            var o = tarama.Ogrenciler.FirstOrDefault(x => Normal(x.Ad) == Normal(k.Ad));
            s.Evde = !profilsiz && PvEk.EvdeMi(k, o, DateTime.Today);
            // Klasör taraması bitmeden kimse "ayrılan" gösterilmez
            s.Grup = profilsiz || !taramaVar ? (k.Pasif ? PvGrup.Ayrilan : PvGrup.Aktif)
                   : s.Evde ? (k.Pasif ? PvGrup.Ayrilan : PvGrup.Aktif) : PvMantik.Grup(k, o, DateTime.Today);
            var onun = PvEk.Raporlari(raporlar, k);
            s.Ram = PvEk.RamUyarisi(onun, DateTime.Today);
            var son = onun.Where(r => r.SonGun != null).Select(r => r.SonGun.Value).DefaultIfEmpty().Max();
            s.RamBitis = onun.Any(r => r.Surekli) ? "Süresiz" : son == default(DateTime) ? "" : son.ToString("dd.MM.yyyy");
            var sonAy = o?.Aylar.Values.Where(a => a.Dosyalar.Count > 0).Select(a => a.Kod).LastOrDefault();
            s.SonAy = sonAy == null ? "yok" : PvMantik.AyAdi(sonAy);
            if (s.Grup == PvGrup.Ayrilan) { s.Durum = k.Pasif ? "pasife alındı" : "güncel evrak yok"; s.Ram = ""; return s; }
            if (s.Evde) return s;
            if (!taramaVar) { s.Durum = "okunuyor…"; return s; }
            if (o == null) { s.Durum = "klasör yok"; return s; }
            int ay = 0;
            foreach (var a in o.Aylar.Values.Where(a => string.CompareOrdinal(a.Kod, PvMantik.RamBaslangic) >= 0 && a.Durum != PvAyDurum.Gerekmiyor))
            {
                // Arşivdeki RAM de sayılır
                a.ArsivRam = onun.Where(r => r.Kapsar(a.Kod)).ToList();
                ay++; if (a.Durum == PvAyDurum.Eksik) s.EksikAy++; if (!a.Var(PvTur.Bordro)) s.EksikBordro++;
            }
            if (k.Sicil == "") { s.Durum = "sicil no eksik"; s.DurumRengi = Renk.HataKoyu; }
            else if (ay == 0) s.Durum = "henüz evrak yok";
            else if (s.EksikAy == 0) { s.Durum = "evraklar tam"; s.DurumRengi = Renk.YesilKoyu; }
            else { s.Durum = s.EksikAy + " ay eksik" + (s.EksikBordro > 0 ? " · " + s.EksikBordro + " bordro" : ""); s.DurumRengi = Renk.HataKoyu; }
            return s;
        }

        void ListeYenile(string seciliAd)
        {
            hepsi = tum.Select(k => SatirKur(k, false)).ToList();
            // Klasörü olup profili henüz olmayanlar Polis Vakfı bölümünde görünür: tıklayınca bilgileri tamamlanır
            foreach (var o in tarama.Ogrenciler)
                if (!tum.Any(k => Normal(k.Ad) == Normal(o.Ad)))
                    hepsi.Add(SatirKur(new PvKisi { Ad = o.Ad }, true));
            var bolum = hepsi.Where(s => s.Evde == evde).ToList();
            if (seciliAd != null) { var x = bolum.FirstOrDefault(s => Normal(s.Kisi.Ad) == Normal(seciliAd)); if (x != null) ayrilan = x.Grup == PvGrup.Ayrilan; }
            var satirlar = bolum.Where(s => (s.Grup == PvGrup.Ayrilan) == ayrilan).OrderBy(s => s.Kisi.Ad, StringComparer.CurrentCultureIgnoreCase).ToList();
            foreach (var (hap, ay) in new[] { (grupAktif, false), (grupAyrilan, true) })
            { hap.Sayi = bolum.Count(s => (s.Grup == PvGrup.Ayrilan) == ay).ToString(); hap.Secili = ayrilan == ay; hap.Boyutla(); hap.Invalidate(); }
            var aktif = bolum.Where(s => s.Grup != PvGrup.Ayrilan).ToList();
            int eksikAy = aktif.Sum(s => s.EksikAy), bordro = aktif.Sum(s => s.EksikBordro), ram = aktif.Count(s => s.Ram != "");
            ozet.Text = !taramaVar ? "Klasörler okunuyor…" : ayrilan ? "" : string.Join(" · ", new[] {
                evde || eksikAy == 0 ? "" : eksikAy + " ay eksik",
                evde || bordro == 0 ? "" : bordro + " bordro bekliyor",
                ram == 0 ? "" : ram + " öğrencinin RAM'i bitiyor ya da bitti" }.Where(x => x != ""));
            int ust = liste.TopIndex;
            liste.BeginUpdate(); liste.Items.Clear(); foreach (var s in satirlar) liste.Items.Add(s); liste.EndUpdate();
            if (seciliAd != null)
            {
                var i = satirlar.FindIndex(s => Normal(s.Kisi.Ad) == Normal(seciliAd));
                if (i >= 0) liste.SelectedIndex = i;
            }
            else if (ust >= 0 && ust < liste.Items.Count) liste.TopIndex = ust;
            listeBilgi.Text = ayrilan ? (evde ? "Pasife alınanlar." : "Sicili olup son 6 ayda evrağı olmayanlar ve pasife alınanlar. Evrağı gelirse kendiliğinden geri döner.")
                : "Profil için satıra tıklayın. " + (evde ? "Telefon ya da adrese" : "Sicil no ya da telefona") + " tıklayınca kopyalanır.";
            basliklar.Invalidate();
            Diz();
        }

        // Sütunlar. Polis Vakfı: Ad soyad, Sicil no, Veli, Telefon, Son evrak, Evrak durumu. Evde destek: Ad soyad, Veli, Telefon, Adres, RAM bitişi.
        static readonly float[] VakifOran = { 0.24f, 0.12f, 0.19f, 0.14f, 0.13f, 0.18f }, EvdeOran = { 0.22f, 0.17f, 0.14f, 0.31f, 0.16f };
        static readonly string[] VakifAdi = { "Ad soyad", "Sicil no", "Veli", "Telefon", "Son evrak", "Evrak durumu" }, EvdeAdi = { "Ad soyad", "Veli", "Telefon", "Adres", "RAM bitişi" };

        RectangleF[] Sutunlar(int genislik)
        {
            var oran = evde ? EvdeOran : VakifOran;
            float x = Tema.S(14), w = genislik - Tema.S(24);
            var r = new RectangleF[oran.Length];
            for (int i = 0; i < oran.Length; i++) { r[i] = new RectangleF(x, 0, w * oran[i] - Tema.S(10), 0); x += w * oran[i]; }
            return r;
        }

        /// <summary>Kopyalanabilir sütunlar: Polis Vakfı'nda sicil no ve telefon, Evde destek'te telefon ve adres.</summary>
        int[] KopyaSutunlari => evde ? new[] { 2, 3 } : new[] { 1, 3 };
        string Deger(PvKisi k, int sutun) => evde ? (sutun == 2 ? k.Telefon : k.Adres) : (sutun == 1 ? k.Sicil : k.Telefon);

        /// <summary>Fare kopyalanabilir bir hücrede mi: 1 = sicil no, 3 = telefon; değilse -1.</summary>
        int KopyaSutunu(int i, Point p)
        {
            if (i < 0 || i >= liste.Items.Count || !liste.GetItemRectangle(i).Contains(p)) return -1;
            var k = ((Satir)liste.Items[i]).Kisi; var s = Sutunlar(liste.ClientSize.Width);
            foreach (var c in KopyaSutunlari)
                if (p.X >= s[c].X - Tema.S(6) && p.X <= s[c].Right && Deger(k, c) != "") return c;
            return -1;
        }

        void ListeUzerinde(object s, MouseEventArgs e)
        {
            int i = liste.IndexFromPoint(e.Location), c = KopyaSutunu(i, e.Location);
            if (c != uzerindeSutun) { uzerindeSutun = c; liste.SatirYenile(i); }
            var imlec = i >= 0 && liste.GetItemRectangle(i).Contains(e.Location) ? Cursors.Hand : Cursors.Default;
            if (liste.Cursor != imlec) liste.Cursor = imlec;
        }

        void ListeTikla(object s, MouseEventArgs e)
        {
            int i = liste.IndexFromPoint(e.Location);
            if (e.Button != MouseButtons.Left || i < 0 || !liste.GetItemRectangle(i).Contains(e.Location)) return;
            var r = (Satir)liste.Items[i]; int c = KopyaSutunu(i, e.Location);
            if (c < 0) { ProfilAc(r); return; }
            var deger = Deger(r.Kisi, c);
            try { Clipboard.SetText(deger); } catch (Exception ex) { listeBilgi.Text = "Kopyalanamadı: " + ex.Message; return; }
            kopyalandi = r.Kisi.Ad + "|" + c; kopyaSatir = i; kopyaZaman.Stop(); kopyaZaman.Start(); liste.SatirYenile(i);
        }

        void Kopyala(string deger, string ne, Label nereye)
        {
            if (string.IsNullOrWhiteSpace(deger)) { nereye.Text = ne + " boş."; return; }
            try { Clipboard.SetText(deger.Trim()); nereye.Text = ne + " kopyalandı: " + deger.Trim(); }
            catch (Exception e) { nereye.Text = "Kopyalanamadı: " + e.Message; }
        }

        void BaslikCiz(object s, PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            var x = Sutunlar(liste.ClientSize.Width);
            var f = Tema.Yazi(Tema.Pt.Ikincil);
            for (int i = 0; i < x.Length; i++) Tema.YaziCiz(g, (evde ? EvdeAdi : VakifAdi)[i], f, Renk.Yazi3, new RectangleF(x[i].X, 0, x[i].Width, basliklar.Height));
            Tema.Ayrac(g, 0, basliklar.Width, basliklar.Height - 1);
        }

        // Raporlar tablosuyla aynı görünüm: 44 px satır, dönüşümlü açık zemin, yuvarlak köşe, kopyalanan hücrede "Kopyalandı"
        void SatirCiz(object s, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= liste.Items.Count) return;
            if (Tema.Mono) { SatirBoya(e.Graphics, e); return; }
            using (var bg = BufferedGraphicsManager.Current.Allocate(e.Graphics, e.Bounds)) { SatirBoya(bg.Graphics, e); bg.Render(e.Graphics); }
        }

        void SatirBoya(Graphics g, DrawItemEventArgs e)
        {
            var r = (Satir)liste.Items[e.Index]; var k = r.Kisi; var b = e.Bounds;
            Tema.Kaliteli(g);
            using (var z = new SolidBrush(Renk.Zemin)) g.FillRectangle(z, b);
            bool uzerinde = e.Index == liste.UzerindeSatir, sec = (e.State & DrawItemState.Selected) != 0;
            var sat = new RectangleF(b.X, b.Y + Tema.S(1), b.Width - Tema.S(4), b.Height - Tema.S(2));
            if (sec) Tema.Doldur(g, sat, Tema.S(Olcu.Yaricap), Renk.VurguZemin);
            else if (uzerinde) Tema.Doldur(g, sat, Tema.S(Olcu.Yaricap), Renk.Hover);
            else if (e.Index % 2 == 0) Tema.Doldur(g, sat, Tema.S(Olcu.Yaricap), Color.FromArgb(0xF7, 0xF7, 0xF8));

            var x = Sutunlar(liste.ClientSize.Width);
            float ust = b.Y + Tema.S(4), alt = b.Y + Tema.S(22), sh = Tema.S(18);
            var fGovde = Tema.Yazi(Tema.Pt.Govde); var fKucuk = Tema.Yazi(Tema.Pt.Ikincil);
            var ana = r.Grup == PvGrup.Ayrilan ? Renk.Yazi2 : Renk.Yazi;
            Func<int, RectangleF> hucre = i => new RectangleF(x[i].X, b.Y, x[i].Width, b.Height);
            var ramRengi = r.Ram == "RAM süresi doldu" ? Renk.HataKoyu : Renk.TuruncuKoyu;

            Tema.YaziCiz(g, k.Ad, Tema.YaziKalin(Tema.Pt.Govde), ana, new RectangleF(x[0].X, ust, x[0].Width, sh));
            Tema.YaziCiz(g, r.Profilsiz ? "Bilgisi girilmemiş" : "TC " + k.Tc, fKucuk, r.Profilsiz ? Renk.TuruncuKoyu : Renk.Yazi3, new RectangleF(x[0].X, alt, x[0].Width, sh));

            int veliSutunu = evde ? 1 : 2;
            if (k.Veli == "") Tema.YaziCiz(g, "—", fGovde, Renk.Yazi3, hucre(veliSutunu));
            else if (k.VeliTc == "") Tema.YaziCiz(g, k.Veli, fGovde, ana, hucre(veliSutunu));
            else
            {
                Tema.YaziCiz(g, k.Veli, fGovde, ana, new RectangleF(x[veliSutunu].X, ust, x[veliSutunu].Width, sh));
                Tema.YaziCiz(g, "TC " + k.VeliTc, fKucuk, Renk.Yazi3, new RectangleF(x[veliSutunu].X, alt, x[veliSutunu].Width, sh));
            }

            foreach (var c in KopyaSutunlari) KopyaHucresi(g, r, c, Deger(k, c), hucre(c), ana, uzerinde);

            if (evde)
            {
                var bitis = r.RamBitis == "" ? "—" : r.RamBitis;
                if (r.Ram == "") Tema.YaziCiz(g, bitis, fGovde, r.RamBitis == "" ? Renk.Yazi3 : ana, hucre(4));
                else
                {
                    Tema.YaziCiz(g, bitis, fGovde, ramRengi, new RectangleF(x[4].X, ust, x[4].Width, sh));
                    Tema.YaziCiz(g, r.Ram, fKucuk, ramRengi, new RectangleF(x[4].X, alt, x[4].Width, sh));
                }
                return;
            }
            Tema.YaziCiz(g, r.SonAy == "yok" ? "—" : r.SonAy, fGovde, r.SonAy == "yok" ? Renk.Yazi3 : ana, hucre(4));
            var ton = r.DurumRengi == Renk.HataKoyu ? Renk.Hata : r.DurumRengi == Renk.YesilKoyu ? Renk.Yesil : Renk.Yazi3;
            if (r.Ram == "") Tema.Hap(g, r.Durum, x[5].X, b.Y + (b.Height - Tema.S(20)) / 2f, ton);
            else
            {
                Tema.Hap(g, r.Durum, x[5].X, b.Y + Tema.S(3), ton);
                Tema.YaziCiz(g, r.Ram, fKucuk, ramRengi, new RectangleF(x[5].X, b.Y + Tema.S(25), x[5].Width, sh));
            }
        }

        /// <summary>Raporlar'daki rapor no hücresi gibi: üzerine gelince kopya simgesi, tıklanınca kısa süre "Kopyalandı".</summary>
        void KopyaHucresi(Graphics g, Satir r, int sutun, string deger, RectangleF h, Color ana, bool uzerinde)
        {
            var f = Tema.Yazi(Tema.Pt.Govde);
            if (deger == "") { Tema.YaziCiz(g, "—", f, Renk.Yazi3, h); return; }
            if (kopyalandi == r.Kisi.Ad + "|" + sutun)
            {
                Tema.Ikon(g, Ik.Tik, new RectangleF(h.X, h.Y, Tema.S(16), h.Height), 13, Renk.YesilKoyu);
                Tema.YaziCiz(g, "Kopyalandı", Tema.YaziKalin(Tema.Pt.Ikincil), Renk.YesilKoyu, new RectangleF(h.X + Tema.S(20), h.Y, h.Width - Tema.S(20), h.Height));
                return;
            }
            bool ustunde = uzerinde && uzerindeSutun == sutun;
            Tema.YaziCiz(g, deger, f, ustunde ? Renk.MaviKoyu : ana, h);
            if (!uzerinde) return;
            float w = Tema.Olc(g, deger, f);
            if (w + Tema.S(22) < h.Width + Tema.S(8))
                Tema.Ikon(g, Ik.Kopyala, new RectangleF(h.X + w + Tema.S(6), h.Y, Tema.S(16), h.Height), 13, ustunde ? Renk.MaviKoyu : Renk.Yazi3);
        }

        void Diz()
        {
            int w = ClientSize.Width, h = ClientSize.Height, p = Tema.S(4), bh = Tema.S(Olcu.ButonKucuk);
            listeSayfasi.SetBounds(0, 0, w, h); profilSayfasi.SetBounds(0, 0, w, h);

            grupAktif.Location = new Point(p, p);
            grupAyrilan.Location = new Point(grupAktif.Right + Tema.S(4), p);
                        ekle.SetBounds(w - p - Tema.S(128), p, Tema.S(128), bh);
            ozet.SetBounds(grupAyrilan.Right + Tema.S(8), p, Math.Max(0, ekle.Left - grupAyrilan.Right - Tema.S(20)), bh);
            basliklar.SetBounds(p, p + bh + Tema.S(10), w - 2 * p, Tema.S(30));
            liste.SetBounds(p, basliklar.Bottom + Tema.S(4), w - 2 * p, Math.Max(40, h - basliklar.Bottom - Tema.S(4) - Tema.S(22)));
            listeBilgi.SetBounds(p + Tema.S(14), h - Tema.S(20), w - 2 * p - Tema.S(14), Tema.S(18));

            geri.SetBounds(p, p, Tema.S(120), bh);
            kaydetDugme.SetBounds(p + Tema.S(126), p, Tema.S(96), bh);
            pasifDugme.SetBounds(p + Tema.S(228), p, Tema.S(104), bh);
            klasorDugme.SetBounds(p + Tema.S(338), p, Tema.S(112), bh);
            evrakDugme.SetBounds(p + Tema.S(456), p, Tema.S(130), bh);
            baslik.SetBounds(p, p + bh + Tema.S(8), w - 2 * p, Tema.S(26));
            bilgi.SetBounds(p, baslik.Bottom, w - 2 * p, Tema.S(20));
            int ust = bilgi.Bottom + Tema.S(6);
            kaydirma.SetBounds(p, ust, w - 2 * p, Math.Max(40, h - ust - p));

            // Alanlar iki sütun; kutu yüksekliği sabit, sığmazsa kaydırılır
            kaydirma.AutoScrollPosition = new Point(0, 0);
            int gw = Math.Max(Tema.S(360), Math.Min(Tema.S(720), kaydirma.ClientSize.Width - Tema.S(20)));
            int yarim = (gw - Tema.S(12)) / 2, satirY = Tema.S(16) + Tema.S(Olcu.Buton) + Tema.S(10);
            // Evde destek'te sicil no yoktur; adres telefonun altında tam genişliktedir
            etiketler[4].Visible = sicil.Visible = sicilKopyala.Visible = !evde;
            var alanlar = evde ? new Control[] { ad, tc, veli, veliTc, telefon } : new Control[] { ad, tc, veli, veliTc, sicil, telefon };
            var alanEtiketi = evde ? new[] { 0, 1, 2, 3, 5 } : new[] { 0, 1, 2, 3, 4, 5 };
            for (int i = 0; i < alanlar.Length; i++)
            {
                int sx = (i % 2) * (yarim + Tema.S(12)), sy = (i / 2) * satirY;
                etiketler[alanEtiketi[i]].Location = new Point(sx, sy);
                var kopya = alanlar[i] == sicil ? sicilKopyala : alanlar[i] == telefon ? telefonKopyala : null;
                int pay = kopya == null ? 0 : Tema.S(40);
                alanlar[i].SetBounds(sx, sy + Tema.S(16), yarim - pay, Tema.S(Olcu.Buton));
                kopya?.SetBounds(sx + yarim - Tema.S(34), sy + Tema.S(16), Tema.S(34), Tema.S(Olcu.Buton));
            }
            int y = 3 * satirY;
            etiketler[6].Location = new Point(0, y);
            adres.SetBounds(0, y + Tema.S(16), gw - Tema.S(40), Tema.S(Olcu.Buton));
            adresKopyala.SetBounds(gw - Tema.S(34), y + Tema.S(16), Tema.S(34), Tema.S(Olcu.Buton));
            y += satirY;
            etiketler[7].Location = new Point(0, y);
            not.SetBounds(0, y + Tema.S(16), gw, Tema.S(64));
            y += Tema.S(90);
            etiketler[8].Location = new Point(0, y); etiketler[8].Visible = ramKutusu.Visible = ramKutusu.Controls.Count > 0;
            ramKutusu.SetBounds(0, y + Tema.S(18), gw, ramKutusu.Controls.Count / 2 * Tema.S(32));
            alanKutusu.SetBounds(0, 0, gw, ramKutusu.Visible ? ramKutusu.Bottom + Tema.S(6) : y);
        }

        /// <summary>Profildeki RAM raporları (arşivden; en yeni 4). "Aç" arşivdeki dosyayı açar.</summary>
        void RamListesi(PvKisi k)
        {
            foreach (Control c in ramKutusu.Controls.Cast<Control>().ToList()) c.Dispose();
            ramKutusu.Controls.Clear();
            if (k == null) return;
            int i = 0;
            foreach (var r in PvEk.Raporlari(raporlar, k).Take(4))
            {
                var bitis = r.Surekli ? "süresiz" : r.SonGun?.ToString("dd.MM.yyyy") ?? "bitiş bilinmiyor";
                var yazi = Yazi.Etiket((r.Baslangic?.ToString("dd.MM.yyyy") ?? "?") + "  –  " + bitis, Tema.Pt.Govde, false, null, false);
                yazi.TextAlign = ContentAlignment.MiddleLeft; yazi.SetBounds(0, i * Tema.S(32), Tema.S(200), Tema.S(28));
                var ac = new Buton("Aç", Ik.Belge, ButonTuru.Sade); ac.SetBounds(Tema.S(206), i * Tema.S(32), Tema.S(70), Tema.S(28));
                var rapor = r; ac.Click += (s, e) => RaporAc?.Invoke(rapor);
                ramKutusu.Controls.Add(yazi); ramKutusu.Controls.Add(ac); i++;
            }
        }

        void ListeyeDon(string seciliAd)
        {
            yeniMod = false; secili = null;
            profilSayfasi.Visible = false; listeSayfasi.Visible = true;
            ListeYenile(seciliAd);
        }

        void ProfilGoster()
        {
            listeSayfasi.Visible = false; profilSayfasi.Visible = true; profilSayfasi.BringToFront();
            kaydirma.AutoScrollPosition = new Point(0, 0);
        }

        void ProfilAc(Satir s)
        {
            if (s.Profilsiz) { YeniBaslat(s.Kisi.Ad); return; }
            yeniMod = false; secili = s.Kisi;
            Doldur(secili); RamListesi(secili);
            baslik.Text = secili.Ad + (secili.Pasif ? " (pasif)" : "");
            bilgi.Text = s.Evde ? s.Ram : "Evrak durumu: " + s.Durum + (s.Ram != "" ? " · " + s.Ram : "");
            kaydetDugme.Text = "Kaydet";
            pasifDugme.Visible = klasorDugme.Visible = true; evrakDugme.Visible = !evde;
            pasifDugme.Text = secili.Pasif ? "Geri al" : "Pasife al";
            ProfilGoster(); Diz();
        }

        void YeniBaslat(string hazirAd)
        {
            yeniMod = true; secili = null;
            Doldur(new PvKisi { Ad = hazirAd }); RamListesi(null);
            baslik.Text = hazirAd == "" ? "Yeni öğrenci" : hazirAd;
            bilgi.Text = hazirAd == "" ? (evde ? "Ad Soyad ve TC zorunlu. Veli, telefon ve adres RAM raporu varsa kendiliğinden dolar." : "Ad Soyad, TC ve sicil no zorunlu. Klasörü ve bu yılın klasörünü kendisi açar.") : "Klasörü var, bilgileri henüz girilmemiş. TC'yi yazıp Ekle'ye basın.";
            kaydetDugme.Text = "Ekle";
            pasifDugme.Visible = klasorDugme.Visible = evrakDugme.Visible = false;
            ProfilGoster(); Diz();
        }

        void Doldur(PvKisi k)
        {
            ad.Text = k.Ad; tc.Text = k.Tc; veli.Text = k.Veli; veliTc.Text = k.VeliTc; sicil.Text = k.Sicil; telefon.Text = k.Telefon; not.Text = k.Not; adres.Text = k.Adres;
        }

        PvKisi Formdan() => new PvKisi { Ad = ad.Text.Trim(), Tc = tc.Text.Trim(), Veli = veli.Text.Trim(), VeliTc = veliTc.Text.Trim(), Sicil = sicil.Text.Trim(), Telefon = telefon.Text.Trim(), Not = not.Text, Adres = adres.Text.Trim() };

        void KaydetTikla()
        {
            var kok = kokAl(); var f = Formdan(); string hata;
            if (evde) f.Sicil = "";
            else if (yeniMod && f.Sicil == "") { MK.Bilgi(Sahip(), "Kaydedilemedi", "Polis Vakfı öğrencisi için sicil numarası gerekli. Sicili yoksa Evde Destek bölümünden ekleyin.", true); return; }
            if (yeniMod) hata = PvDepo.Ekle(kok, f, DateTime.Today);
            else if (secili != null) hata = PvDepo.Guncelle(kok, secili.Tc, f);
            else return;
            if (hata != null) { MK.Bilgi(Sahip(), "Kaydedilemedi", hata, true); return; }
            bool eklendi = yeniMod;
            kaydet("Polis Vakfı: öğrenci " + (eklendi ? "eklendi: " : "güncellendi: ") + f.Ad, 1);
            try { tum = PvDepo.Yukle(kok); } catch { }
            ListeyeDon(f.Ad);
            listeBilgi.Text = PvMantik.AdBicimi(f.Ad) + (eklendi ? " eklendi (listede seçili)." : " kaydedildi.");
            degisti();
        }

        void PasifTikla()
        {
            if (secili == null) return;
            bool yap = !secili.Pasif; var adi = secili.Ad; var tcNo = secili.Tc;
            var onay = MK.Sor(Sahip(), yap ? "Pasife al" : "Geri al",
                yap ? adi + " listeden çıkarılsın mı? Klasörü silinmez, \"" + PvDepo.EskiKlasor + "\" klasörüne taşınır; istediğiniz zaman geri alabilirsiniz." : adi + " yeniden aktif edilsin mi? Klasörü geri taşınır.", yap ? "Pasife al" : "Geri al");
            if (onay != true) return;
            var kok = kokAl();
            var hata = PvDepo.PasifYap(kok, tcNo, yap);
            if (hata != null) { MK.Bilgi(Sahip(), "İşlem yapılamadı", hata, true); return; }
            kaydet("Polis Vakfı: " + adi + (yap ? " pasife alındı" : " yeniden aktif"), 1);
            try { tum = PvDepo.Yukle(kok); } catch { }
            tarama = PvMantik.Tara(kok); // klasör taşındı: eski tarama "profilsiz öğrenci" göstermesin
            ListeyeDon(adi);
            listeBilgi.Text = adi + (yap ? " pasife alındı. Görmek için \"Pasifleri göster\"." : " yeniden aktif.");
            degisti();
        }

        void KlasorAc()
        {
            if (secili == null) return;
            var k = PvDepo.KlasorBul(kokAl(), secili);
            if (k == null) { MK.Bilgi(Sahip(), "Klasör yok", "Bu öğrencinin klasörü bulunamadı.", true); return; }
            try { Process.Start("explorer.exe", "\"" + k + "\""); } catch { }
        }

        IWin32Window Sahip() => ModernForm.UstPencere(FindForm());

        /// <summary>Raporlar'daki liste tabanı (yanıp sönmeyen, ince kaydırmalı), boşken ortada yazı.</summary>
        class PvListe : CizimListesi
        {
            public Func<(string, string)> Bos;
            public int UzerindeSatir => Uzerinde;
            protected override void BosCiz(Graphics g)
            {
                if (Bos == null) return;
                var (b, a) = Bos(); Tema.BosCiz(g, ClientRectangle, Ik.Kisiler, b, a);
            }
        }
    }
}
