// Polis Vakfı > Öğrenciler (bölümün ana sayfası): öğrenci listesi ve her öğrencinin profil ekranı.
// Liste üç gruptur: Polis Vakfı, Ayrılanlar, Evde destek. Satıra tıklayınca profil açılır: bilgiler, Kaydet, Pasife al / Geri al, Klasörü aç.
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
            public string Durum = "", SonAy = "";
            public Color DurumRengi = Renk.Yazi3;
            public int EksikAy, EksikBordro;
        }

        readonly Func<string> kokAl; readonly Action degisti; readonly Action<string, int> kaydet;
        PvSonuc tarama = new PvSonuc(); bool taramaVar;
        List<PvKisi> tum = new List<PvKisi>();
        List<Satir> hepsi = new List<Satir>();
        PvGrup grup = PvGrup.Aktif;

        // liste görünümü
        readonly Panel listeSayfasi = new Panel(), basliklar = new Panel(), ozetKutulari = new Panel();
        readonly ListBox liste = new ListBox { BorderStyle = BorderStyle.None, DrawMode = DrawMode.OwnerDrawFixed, IntegralHeight = false, BackColor = Renk.Zemin };
        readonly Buton ekle, grupAktif, grupAyrilan, grupEvde;
        readonly Label listeBilgi;

        // profil görünümü
        readonly Panel profilSayfasi = new Panel { Visible = false }, kaydirma = new Panel { AutoScroll = true }, alanKutusu = new Panel();
        readonly Buton geri, kaydetDugme, pasifDugme, klasorDugme, sicilKopyala, telefonKopyala;
        readonly Label baslik, bilgi;
        readonly Giris ad = new Giris { Ipucu = "Ad Soyad" }, tc = new Giris { Ipucu = "11 haneli TC" }, veli = new Giris { Ipucu = "Veli adı soyadı" },
                       veliTc = new Giris { Ipucu = "Veli TC (isteğe bağlı)" }, sicil = new Giris { Ipucu = "6 haneli sicil (boşsa evde destek sayılır)" },
                       telefon = new Giris { Ipucu = "Telefon (isteğe bağlı)" }, not = new Giris(false, true) { Ipucu = "Not (isteğe bağlı)" };
        readonly Label[] etiketler;
        PvKisi secili; bool yeniMod;

        public PvOgrenciPaneli(Func<string> kokAl, Action degisti, Action<string, int> kaydet)
        {
            this.kokAl = kokAl; this.degisti = degisti; this.kaydet = kaydet;
            BackColor = Renk.Zemin;

            ekle = new Buton("Öğrenci ekle", Ik.Ekle, ButonTuru.Birincil);
            grupAktif = new Buton("Polis Vakfı", Ik.Kisiler, ButonTuru.Ikincil) { Secili = true };
            grupAyrilan = new Buton("Ayrılanlar", Ik.Eksi, ButonTuru.Ikincil);
            grupEvde = new Buton("Evde destek", Ik.Liste, ButonTuru.Ikincil);
            listeBilgi = Yazi.Etiket("", Tema.Pt.Ikincil, false, Renk.Yazi2, false); listeBilgi.AutoEllipsis = true; listeBilgi.TextAlign = ContentAlignment.MiddleLeft;
            liste.ItemHeight = Tema.S(48); liste.Font = Tema.Yazi(Tema.Pt.Govde);
            liste.DrawItem += SatirCiz;
            liste.MouseClick += ListeTikla;
            liste.MouseMove += (s, e) => { int i = liste.IndexFromPoint(e.Location); liste.Cursor = i >= 0 && liste.GetItemRectangle(i).Contains(e.Location) ? Cursors.Hand : Cursors.Default; };
            liste.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter && liste.SelectedItem is Satir x) ProfilAc(x); };
            basliklar.Paint += BaslikCiz; basliklar.Resize += (s, e) => basliklar.Invalidate();
            ozetKutulari.Paint += OzetCiz; ozetKutulari.Resize += (s, e) => ozetKutulari.Invalidate();
            listeSayfasi.Controls.AddRange(new Control[] { ekle, grupAktif, grupAyrilan, grupEvde, ozetKutulari, listeBilgi, basliklar, liste });

            geri = new Buton("Listeye dön", Ik.Sol, ButonTuru.Ikincil);
            kaydetDugme = new Buton("Kaydet", Ik.Tik, ButonTuru.Birincil);
            pasifDugme = new Buton("Pasife al", Ik.Eksi, ButonTuru.Ikincil);
            klasorDugme = new Buton("Klasörü aç", Ik.KlasorAc, ButonTuru.Ikincil);
            baslik = Yazi.Etiket("", Tema.Pt.Baslik, true, null, false); baslik.AutoEllipsis = true;
            bilgi = Yazi.Etiket("", Tema.Pt.Ikincil, false, Renk.Yazi2, false); bilgi.AutoEllipsis = true;
            etiketler = new[] { "Ad Soyad", "TC kimlik no", "Veli", "Veli TC", "Sicil no", "Telefon", "Not" }.Select(t => Yazi.Etiket(t, Tema.Pt.Etiket, true, Renk.Yazi3)).ToArray();
            alanKutusu.Controls.AddRange(new Control[] { ad, tc, veli, veliTc, sicil, telefon, not });
            alanKutusu.Controls.AddRange(etiketler);
            sicilKopyala = new Buton("", Ik.Kopyala, ButonTuru.Ikincil); telefonKopyala = new Buton("", Ik.Kopyala, ButonTuru.Ikincil);
            alanKutusu.Controls.Add(sicilKopyala); alanKutusu.Controls.Add(telefonKopyala);
            kaydirma.Controls.Add(alanKutusu);
            profilSayfasi.Controls.AddRange(new Control[] { geri, kaydetDugme, pasifDugme, klasorDugme, baslik, bilgi, kaydirma });

            ekle.Click += (s, e) => YeniBaslat("");
            grupAktif.Click += (s, e) => GrupSec(PvGrup.Aktif);
            grupAyrilan.Click += (s, e) => GrupSec(PvGrup.Ayrilan);
            grupEvde.Click += (s, e) => GrupSec(PvGrup.EvdeDestek);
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
            // Klasör taraması bitmeden kimse "ayrılan" gösterilmez
            s.Grup = profilsiz || !taramaVar ? (k.Pasif ? PvGrup.Ayrilan : PvGrup.Aktif) : PvMantik.Grup(k, o, DateTime.Today);
            var son = o?.Aylar.Values.Where(a => a.Dosyalar.Count > 0).Select(a => a.Kod).LastOrDefault();
            s.SonAy = son == null ? "yok" : PvMantik.AyAdi(son);
            if (s.Grup == PvGrup.Ayrilan) { s.Durum = k.Pasif ? "pasife alındı" : "güncel evrak yok"; return s; }
            if (s.Grup == PvGrup.EvdeDestek) { s.Durum = "takip edilmiyor"; return s; }
            if (!taramaVar) { s.Durum = "okunuyor…"; return s; }
            if (o == null) { s.Durum = "klasör yok"; return s; }
            int ay = 0;
            foreach (var a in o.Aylar.Values.Where(a => string.CompareOrdinal(a.Kod, PvMantik.RamBaslangic) >= 0 && a.Durum != PvAyDurum.Gerekmiyor))
            { ay++; if (a.Durum == PvAyDurum.Eksik) s.EksikAy++; if (!a.Var(PvTur.Bordro)) s.EksikBordro++; }
            if (k.Sicil == "") { s.Durum = "sicil no eksik"; s.DurumRengi = Renk.HataKoyu; }
            else if (ay == 0) s.Durum = "henüz evrak yok";
            else if (s.EksikAy == 0) { s.Durum = "evraklar tam"; s.DurumRengi = Renk.YesilKoyu; }
            else { s.Durum = s.EksikAy + " ay eksik" + (s.EksikBordro > 0 ? " · " + s.EksikBordro + " bordro" : ""); s.DurumRengi = Renk.HataKoyu; }
            return s;
        }

        void GrupSec(PvGrup g) { grup = g; ListeYenile(null); }

        void ListeYenile(string seciliAd)
        {
            hepsi = tum.Select(k => SatirKur(k, false)).ToList();
            // Klasörü olup profili henüz olmayanlar da görünür: tıklayınca bilgileri tamamlanır
            foreach (var o in tarama.Ogrenciler)
                if (!tum.Any(k => Normal(k.Ad) == Normal(o.Ad)))
                    hepsi.Add(SatirKur(new PvKisi { Ad = o.Ad }, true));
            if (seciliAd != null) { var x = hepsi.FirstOrDefault(s => Normal(s.Kisi.Ad) == Normal(seciliAd)); if (x != null) grup = x.Grup; }
            var satirlar = hepsi.Where(s => s.Grup == grup).OrderBy(s => s.Kisi.Ad, StringComparer.CurrentCultureIgnoreCase).ToList();
            grupAktif.Text = "Polis Vakfı (" + hepsi.Count(s => s.Grup == PvGrup.Aktif) + ")";
            grupAyrilan.Text = "Ayrılanlar (" + hepsi.Count(s => s.Grup == PvGrup.Ayrilan) + ")";
            grupEvde.Text = "Evde destek (" + hepsi.Count(s => s.Grup == PvGrup.EvdeDestek) + ")";
            grupAktif.Secili = grup == PvGrup.Aktif; grupAyrilan.Secili = grup == PvGrup.Ayrilan; grupEvde.Secili = grup == PvGrup.EvdeDestek;
            int ust = liste.TopIndex;
            liste.BeginUpdate(); liste.Items.Clear(); foreach (var s in satirlar) liste.Items.Add(s); liste.EndUpdate();
            if (seciliAd != null)
            {
                var i = satirlar.FindIndex(s => Normal(s.Kisi.Ad) == Normal(seciliAd));
                if (i >= 0) liste.SelectedIndex = i;
            }
            else if (ust >= 0 && ust < liste.Items.Count) liste.TopIndex = ust;
            listeBilgi.Text = hepsi.Count == 0 ? "Kayıt yok. \"Öğrenci ekle\" ile başlayın."
                : grup == PvGrup.Aktif ? "Profil için satıra, kopyalamak için \"kopyala\" yazısına tıklayın."
                : grup == PvGrup.Ayrilan ? "Sicili olup son 6 ayda evrağı olmayanlar ve pasife alınanlar. Evrağı gelirse kendiliğinden geri döner."
                : "Sicil numarası olmayanlar. Profiline sicil yazarsanız Polis Vakfı listesine geçer.";
            ozetKutulari.Invalidate(); basliklar.Invalidate();
            Diz();
        }

        void OzetCiz(object s, PaintEventArgs e)
        {
            var aktif = hepsi.Where(x => x.Grup == PvGrup.Aktif).ToList();
            var kutular = new[]
            {
                ("Polis Vakfı öğrencisi", aktif.Count.ToString(), Renk.Yazi),
                ("Evrağı tam öğrenci", taramaVar ? aktif.Count(x => x.Durum == "evraklar tam").ToString() : "…", Renk.YesilKoyu),
                ("Eksik ay (Haziran 2026'dan)", taramaVar ? aktif.Sum(x => x.EksikAy).ToString() : "…", Renk.HataKoyu),
                ("Velilerden beklenen bordro", taramaVar ? aktif.Sum(x => x.EksikBordro).ToString() : "…", Renk.HataKoyu)
            };
            int bos = Tema.S(8), w = (ozetKutulari.Width - 3 * bos) / 4;
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            for (int i = 0; i < 4; i++)
            {
                var r = new Rectangle(i * (w + bos), 0, w, ozetKutulari.Height - 1);
                using (var b = new SolidBrush(Renk.Alan)) e.Graphics.FillRectangle(b, r);
                TextRenderer.DrawText(e.Graphics, kutular[i].Item2, Tema.YaziKalin(Tema.Pt.Baslik), new Rectangle(r.X + Tema.S(10), r.Y + Tema.S(4), r.Width - Tema.S(12), Tema.S(28)), kutular[i].Item3, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(e.Graphics, kutular[i].Item1, Tema.Yazi(Tema.Pt.Ikincil), new Rectangle(r.X + Tema.S(10), r.Y + Tema.S(32), r.Width - Tema.S(12), Tema.S(18)), Renk.Yazi2, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }

        // Sütunlar: Öğrenci, Sicil no, Veli, Telefon, Son evrak, Evrak durumu
        static int[] Sutunlar(int w) => new[] { Tema.S(8), (int)(w * 0.25), (int)(w * 0.39), (int)(w * 0.55), (int)(w * 0.71), (int)(w * 0.83) };

        Rectangle KopyaKutusu(Rectangle satir, int sutun)
        {
            var x = Sutunlar(basliklar.Width);
            return new Rectangle(satir.X + x[sutun + 1] - Tema.S(62), satir.Y + (satir.Height - Tema.S(24)) / 2, Tema.S(56), Tema.S(24));
        }

        void ListeTikla(object s, MouseEventArgs e)
        {
            int i = liste.IndexFromPoint(e.Location);
            if (i < 0 || !liste.GetItemRectangle(i).Contains(e.Location)) return;
            var r = (Satir)liste.Items[i]; var kutu = liste.GetItemRectangle(i);
            if (r.Kisi.Sicil != "" && KopyaKutusu(kutu, 1).Contains(e.Location)) { Kopyala(r.Kisi.Sicil, r.Kisi.Ad + " sicil no", listeBilgi); return; }
            if (r.Kisi.Telefon != "" && KopyaKutusu(kutu, 3).Contains(e.Location)) { Kopyala(r.Kisi.Telefon, r.Kisi.Ad + " telefon", listeBilgi); return; }
            ProfilAc(r);
        }

        void Kopyala(string deger, string ne, Label nereye)
        {
            if (string.IsNullOrWhiteSpace(deger)) { nereye.Text = ne + " boş."; return; }
            try { Clipboard.SetText(deger.Trim()); nereye.Text = ne + " kopyalandı: " + deger.Trim(); }
            catch (Exception e) { nereye.Text = "Kopyalanamadı: " + e.Message; }
        }

        void BaslikCiz(object s, PaintEventArgs e)
        {
            var x = Sutunlar(basliklar.Width); var adlar = new[] { "Öğrenci", "Sicil no", "Veli", "Telefon", "Son evrak", "Evrak durumu" };
            var f = Tema.YaziKalin(Tema.Pt.Ikincil);
            for (int i = 0; i < adlar.Length; i++)
                TextRenderer.DrawText(e.Graphics, adlar[i], f, new Rectangle(x[i], 0, (i + 1 < x.Length ? x[i + 1] : basliklar.Width) - x[i], basliklar.Height), Renk.Yazi2, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            using (var p = new Pen(Renk.Cizgi)) e.Graphics.DrawLine(p, 0, basliklar.Height - 1, basliklar.Width, basliklar.Height - 1);
        }

        void SatirCiz(object s, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= liste.Items.Count) return;
            var r = (Satir)liste.Items[e.Index]; bool sec = (e.State & DrawItemState.Selected) != 0;
            using (var b = new SolidBrush(sec ? Renk.Secili : Renk.Zemin)) e.Graphics.FillRectangle(b, e.Bounds);
            using (var p = new Pen(Renk.Cizgi)) e.Graphics.DrawLine(p, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            var x = Sutunlar(basliklar.Width); var k = r.Kisi;
            var kucuk = Tema.Yazi(Tema.Pt.Ikincil);
            Action<int, string, string, Color, Font, int> yaz = (i, ust, alt, renk, f, pay) =>
            {
                int gen = (i + 1 < x.Length ? x[i + 1] : e.Bounds.Width) - x[i] - Tema.S(8) - pay;
                var bayrak = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter;
                if (alt == "") TextRenderer.DrawText(e.Graphics, ust, f, new Rectangle(e.Bounds.X + x[i], e.Bounds.Y, gen, e.Bounds.Height), renk, bayrak);
                else
                {
                    TextRenderer.DrawText(e.Graphics, ust, f, new Rectangle(e.Bounds.X + x[i], e.Bounds.Y + Tema.S(5), gen, Tema.S(20)), renk, bayrak);
                    TextRenderer.DrawText(e.Graphics, alt, kucuk, new Rectangle(e.Bounds.X + x[i], e.Bounds.Y + Tema.S(25), gen, Tema.S(18)), Renk.Yazi3, bayrak);
                }
            };
            var soluk = r.Grup == PvGrup.Aktif ? Renk.Yazi : Renk.Yazi2;
            yaz(0, k.Ad, r.Profilsiz ? "bilgisi girilmemiş" : "TC " + k.Tc, soluk, Tema.YaziKalin(Tema.Pt.Govde), 0);
            yaz(1, k.Sicil == "" ? "yok" : k.Sicil, "", k.Sicil == "" ? Renk.Yazi3 : soluk, liste.Font, k.Sicil == "" ? 0 : Tema.S(58));
            yaz(2, k.Veli == "" ? "yok" : k.Veli, k.VeliTc == "" ? "" : "TC " + k.VeliTc, k.Veli == "" ? Renk.Yazi3 : soluk, liste.Font, 0);
            yaz(3, k.Telefon == "" ? "eklenmedi" : k.Telefon, "", k.Telefon == "" ? Renk.Yazi3 : soluk, liste.Font, k.Telefon == "" ? 0 : Tema.S(58));
            yaz(4, r.SonAy, "", soluk, liste.Font, 0);
            yaz(5, r.Durum, "", r.DurumRengi, liste.Font, 0);
            foreach (var sutun in new[] { 1, 3 })
            {
                if ((sutun == 1 ? k.Sicil : k.Telefon) == "") continue;
                var kutu = KopyaKutusu(e.Bounds, sutun);
                using (var b = new SolidBrush(Renk.Alan)) e.Graphics.FillRectangle(b, kutu);
                TextRenderer.DrawText(e.Graphics, "kopyala", kucuk, kutu, Renk.Yazi2, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }

        void Diz()
        {
            int w = ClientSize.Width, h = ClientSize.Height, p = Tema.S(4), bh = Tema.S(Olcu.ButonKucuk);
            listeSayfasi.SetBounds(0, 0, w, h); profilSayfasi.SetBounds(0, 0, w, h);

            grupAktif.SetBounds(p, p, Tema.S(150), bh);
            grupAyrilan.SetBounds(p + Tema.S(156), p, Tema.S(140), bh);
            grupEvde.SetBounds(p + Tema.S(302), p, Tema.S(146), bh);
            ekle.SetBounds(w - p - Tema.S(128), p, Tema.S(128), bh);
            ozetKutulari.SetBounds(p, p + bh + Tema.S(8), w - 2 * p, Tema.S(56));
            listeBilgi.SetBounds(p, ozetKutulari.Bottom + Tema.S(4), w - 2 * p, Tema.S(20));
            basliklar.SetBounds(p, listeBilgi.Bottom + Tema.S(2), w - 2 * p, Tema.S(26));
            liste.SetBounds(p, basliklar.Bottom, w - 2 * p, Math.Max(40, h - basliklar.Bottom - p));

            geri.SetBounds(p, p, Tema.S(120), bh);
            kaydetDugme.SetBounds(p + Tema.S(126), p, Tema.S(96), bh);
            pasifDugme.SetBounds(p + Tema.S(228), p, Tema.S(104), bh);
            klasorDugme.SetBounds(p + Tema.S(338), p, Tema.S(112), bh);
            baslik.SetBounds(p, p + bh + Tema.S(8), w - 2 * p, Tema.S(26));
            bilgi.SetBounds(p, baslik.Bottom, w - 2 * p, Tema.S(20));
            int ust = bilgi.Bottom + Tema.S(6);
            kaydirma.SetBounds(p, ust, w - 2 * p, Math.Max(40, h - ust - p));

            // Alanlar iki sütun; kutu yüksekliği sabit, sığmazsa kaydırılır
            kaydirma.AutoScrollPosition = new Point(0, 0);
            int gw = Math.Max(Tema.S(360), Math.Min(Tema.S(720), kaydirma.ClientSize.Width - Tema.S(20)));
            int yarim = (gw - Tema.S(12)) / 2, satirY = Tema.S(16) + Tema.S(Olcu.Buton) + Tema.S(10);
            var alanlar = new Control[] { ad, tc, veli, veliTc, sicil, telefon };
            for (int i = 0; i < alanlar.Length; i++)
            {
                int sx = (i % 2) * (yarim + Tema.S(12)), sy = (i / 2) * satirY;
                etiketler[i].Location = new Point(sx, sy);
                var kopya = alanlar[i] == sicil ? sicilKopyala : alanlar[i] == telefon ? telefonKopyala : null;
                int pay = kopya == null ? 0 : Tema.S(40);
                alanlar[i].SetBounds(sx, sy + Tema.S(16), yarim - pay, Tema.S(Olcu.Buton));
                kopya?.SetBounds(sx + yarim - Tema.S(34), sy + Tema.S(16), Tema.S(34), Tema.S(Olcu.Buton));
            }
            etiketler[6].Location = new Point(0, 3 * satirY);
            not.SetBounds(0, 3 * satirY + Tema.S(16), gw, Tema.S(90));
            alanKutusu.SetBounds(0, 0, gw, 3 * satirY + Tema.S(16) + Tema.S(96));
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
            Doldur(secili);
            baslik.Text = secili.Ad + (secili.Pasif ? " (pasif)" : "");
            bilgi.Text = "Evrak durumu: " + s.Durum;
            kaydetDugme.Text = "Kaydet";
            pasifDugme.Visible = klasorDugme.Visible = true;
            pasifDugme.Text = secili.Pasif ? "Geri al" : "Pasife al";
            ProfilGoster();
        }

        void YeniBaslat(string hazirAd)
        {
            yeniMod = true; secili = null;
            Doldur(new PvKisi { Ad = hazirAd });
            baslik.Text = hazirAd == "" ? "Yeni öğrenci" : hazirAd;
            bilgi.Text = hazirAd == "" ? "Ad Soyad ve TC zorunlu. Klasörü ve bu yılın klasörünü kendisi açar." : "Klasörü var, bilgileri henüz girilmemiş. TC'yi yazıp Ekle'ye basın.";
            kaydetDugme.Text = "Ekle";
            pasifDugme.Visible = klasorDugme.Visible = false;
            ProfilGoster();
        }

        void Doldur(PvKisi k)
        {
            ad.Text = k.Ad; tc.Text = k.Tc; veli.Text = k.Veli; veliTc.Text = k.VeliTc; sicil.Text = k.Sicil; telefon.Text = k.Telefon; not.Text = k.Not;
        }

        PvKisi Formdan() => new PvKisi { Ad = ad.Text.Trim(), Tc = tc.Text.Trim(), Veli = veli.Text.Trim(), VeliTc = veliTc.Text.Trim(), Sicil = sicil.Text.Trim(), Telefon = telefon.Text.Trim(), Not = not.Text };

        void KaydetTikla()
        {
            var kok = kokAl(); var f = Formdan(); string hata;
            if (yeniMod) hata = PvDepo.Ekle(kok, f, DateTime.Today);
            else if (secili != null) hata = PvDepo.Guncelle(kok, secili.Tc, f);
            else return;
            if (hata != null) { MK.Bilgi(Sahip(), "Kaydedilemedi", hata, true); return; }
            bool eklendi = yeniMod;
            kaydet("Polis Vakfı: öğrenci " + (eklendi ? "eklendi: " : "güncellendi: ") + f.Ad, 1);
            try { tum = PvDepo.Yukle(kok); } catch { }
            ListeyeDon(f.Ad);
            listeBilgi.Text = f.Ad + (eklendi ? " eklendi (listede seçili)." : " kaydedildi.");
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
    }
}
