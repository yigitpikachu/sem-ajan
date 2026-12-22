// Polis Vakfı > Öğrenciler (bölümün ana sayfası): öğrenci listesi ve her öğrencinin profil ekranı.
// Listede satıra tıklayınca profil açılır: bilgiler, Kaydet, Pasife al / Geri al, Klasörü aç. "Öğrenci ekle" boş profil açar.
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
            public string Durum = "";
            public Color DurumRengi = Renk.Yazi3;
        }

        readonly Func<string> kokAl; readonly Action degisti; readonly Action<string, int> kaydet;
        PvSonuc tarama = new PvSonuc();
        List<PvKisi> tum = new List<PvKisi>();

        // liste görünümü
        readonly Panel listeSayfasi = new Panel(), basliklar = new Panel();
        readonly ListBox liste = new ListBox { BorderStyle = BorderStyle.None, DrawMode = DrawMode.OwnerDrawFixed, IntegralHeight = false, BackColor = Renk.Zemin };
        readonly Buton ekle, aktar, pasifGoster;
        readonly Label listeBilgi;

        // profil görünümü
        readonly Panel profilSayfasi = new Panel { Visible = false }, kaydirma = new Panel { AutoScroll = true }, alanKutusu = new Panel();
        readonly Buton geri, kaydetDugme, pasifDugme, klasorDugme;
        readonly Label baslik, bilgi;
        readonly Giris ad = new Giris { Ipucu = "Ad Soyad" }, tc = new Giris { Ipucu = "11 haneli TC" }, veli = new Giris { Ipucu = "Veli adı soyadı" },
                       veliTc = new Giris { Ipucu = "Veli TC (isteğe bağlı)" }, sicil = new Giris { Ipucu = "6 haneli sicil (isteğe bağlı)" },
                       telefon = new Giris { Ipucu = "Telefon (isteğe bağlı)" }, not = new Giris(false, true) { Ipucu = "Not (isteğe bağlı)" };
        readonly Label[] etiketler;
        PvKisi secili; bool yeniMod;

        public PvOgrenciPaneli(Func<string> kokAl, Action degisti, Action<string, int> kaydet)
        {
            this.kokAl = kokAl; this.degisti = degisti; this.kaydet = kaydet;
            BackColor = Renk.Zemin;

            ekle = new Buton("Öğrenci ekle", Ik.Ekle, ButonTuru.Birincil);
            aktar = new Buton("Excel'den aktar", Ik.Indir, ButonTuru.Ikincil);
            pasifGoster = new Buton("Pasifleri göster", Ik.Goz, ButonTuru.Ikincil);
            listeBilgi = Yazi.Etiket("", Tema.Pt.Ikincil, false, Renk.Yazi2, false); listeBilgi.AutoEllipsis = true; listeBilgi.TextAlign = ContentAlignment.MiddleLeft;
            liste.ItemHeight = Tema.S(34); liste.Font = Tema.Yazi(Tema.Pt.Govde);
            liste.DrawItem += SatirCiz;
            liste.MouseClick += (s, e) => { int i = liste.IndexFromPoint(e.Location); if (i >= 0 && liste.GetItemRectangle(i).Contains(e.Location)) ProfilAc((Satir)liste.Items[i]); };
            liste.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter && liste.SelectedItem is Satir x) ProfilAc(x); };
            basliklar.Paint += BaslikCiz; basliklar.Resize += (s, e) => basliklar.Invalidate();
            listeSayfasi.Controls.AddRange(new Control[] { ekle, aktar, pasifGoster, listeBilgi, basliklar, liste });

            geri = new Buton("Listeye dön", Ik.Sol, ButonTuru.Ikincil);
            kaydetDugme = new Buton("Kaydet", Ik.Tik, ButonTuru.Birincil);
            pasifDugme = new Buton("Pasife al", Ik.Eksi, ButonTuru.Ikincil);
            klasorDugme = new Buton("Klasörü aç", Ik.KlasorAc, ButonTuru.Ikincil);
            baslik = Yazi.Etiket("", Tema.Pt.Baslik, true, null, false); baslik.AutoEllipsis = true;
            bilgi = Yazi.Etiket("", Tema.Pt.Ikincil, false, Renk.Yazi2, false); bilgi.AutoEllipsis = true;
            etiketler = new[] { "Ad Soyad", "TC kimlik no", "Veli", "Veli TC", "Sicil no", "Telefon", "Not" }.Select(t => Yazi.Etiket(t, Tema.Pt.Etiket, true, Renk.Yazi3)).ToArray();
            alanKutusu.Controls.AddRange(new Control[] { ad, tc, veli, veliTc, sicil, telefon, not });
            alanKutusu.Controls.AddRange(etiketler);
            kaydirma.Controls.Add(alanKutusu);
            profilSayfasi.Controls.AddRange(new Control[] { geri, kaydetDugme, pasifDugme, klasorDugme, baslik, bilgi, kaydirma });

            ekle.Click += (s, e) => YeniBaslat("");
            aktar.Click += (s, e) => ExceldenAktar();
            pasifGoster.Click += (s, e) => { pasifGoster.Secili = !pasifGoster.Secili; ListeYenile(null); };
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
        public void Tarama(PvSonuc s) { tarama = s; Yukle(); }

        /// <summary>Profilleri dosyadan okuyup listeyi yeniler (profil ekranı açıksa ona dokunmaz).</summary>
        public void Yukle()
        {
            string hata = "";
            try { tum = PvDepo.Yukle(kokAl()); }
            catch (Exception e) { tum = new List<PvKisi>(); hata = "Öğrenci dosyası okunamadı: " + e.Message; }
            ListeYenile(null);
            if (hata != "") listeBilgi.Text = hata;
        }

        static string Normal(string s) => string.Join(" ", PvMantik.Sadelestir(s ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));

        Satir SatirKur(PvKisi k, bool profilsiz)
        {
            var s = new Satir { Kisi = k, Profilsiz = profilsiz };
            if (k.Pasif) { s.Durum = "pasif"; return s; }
            var o = tarama.Ogrenciler.FirstOrDefault(x => Normal(x.Ad) == Normal(k.Ad));
            if (o == null) { s.Durum = "klasör yok"; return s; }
            int eksik = 0, bordro = 0, ay = 0;
            foreach (var a in o.Aylar.Values.Where(a => string.CompareOrdinal(a.Kod, PvMantik.RamBaslangic) >= 0 && a.Durum != PvAyDurum.Gerekmiyor))
            { ay++; if (a.Durum == PvAyDurum.Eksik) eksik++; if (!a.Var(PvTur.Bordro)) bordro++; }
            if (ay == 0) s.Durum = "henüz evrak yok";
            else if (eksik == 0) { s.Durum = "evraklar tam"; s.DurumRengi = Renk.YesilKoyu; }
            else { s.Durum = eksik + " ay eksik" + (bordro > 0 ? " · " + bordro + " bordro" : ""); s.DurumRengi = Renk.HataKoyu; }
            return s;
        }

        void ListeYenile(string seciliAd)
        {
            var satirlar = tum.Where(k => pasifGoster.Secili || !k.Pasif).Select(k => SatirKur(k, false)).ToList();
            // Klasörü olup profili henüz olmayanlar da görünür: tıklayınca bilgileri tamamlanır
            foreach (var o in tarama.Ogrenciler)
                if (!tum.Any(k => Normal(k.Ad) == Normal(o.Ad)))
                    satirlar.Add(SatirKur(new PvKisi { Ad = o.Ad }, true));
            satirlar = satirlar.OrderBy(s => s.Kisi.Pasif).ThenBy(s => s.Kisi.Ad, StringComparer.CurrentCultureIgnoreCase).ToList();
            int ust = liste.TopIndex;
            liste.BeginUpdate(); liste.Items.Clear(); foreach (var s in satirlar) liste.Items.Add(s); liste.EndUpdate();
            if (seciliAd != null)
            {
                var i = satirlar.FindIndex(s => Normal(s.Kisi.Ad) == Normal(seciliAd));
                if (i >= 0) liste.SelectedIndex = i;
            }
            else if (ust >= 0 && ust < liste.Items.Count) liste.TopIndex = ust;
            aktar.Visible = PvBepAyirici.ListeDosyasi(kokAl()) != null;
            int aktif = tum.Count(k => !k.Pasif), pasif = tum.Count - aktif, profilsiz = satirlar.Count(s => s.Profilsiz);
            listeBilgi.Text = tum.Count == 0 && satirlar.Count == 0
                ? (aktar.Visible ? "Kayıt yok. \"Excel'den aktar\" ile mevcut listeyi alın." : "Kayıt yok. \"Öğrenci ekle\" ile başlayın.")
                : aktif + " aktif öğrenci" + (pasif > 0 ? " · " + pasif + " pasif" : "") + (profilsiz > 0 ? " · " + profilsiz + " öğrencinin bilgisi eksik" : "") + " · profil için satıra tıklayın";
            Diz();
        }

        int[] Sutunlar(int w) => new[] { Tema.S(8), (int)(w * 0.34), (int)(w * 0.60), (int)(w * 0.74) };

        void BaslikCiz(object s, PaintEventArgs e)
        {
            var x = Sutunlar(basliklar.Width); var adlar = new[] { "Öğrenci", "Veli", "Telefon", "Evrak durumu" };
            var f = Tema.YaziKalin(Tema.Pt.Ikincil);
            for (int i = 0; i < 4; i++)
                TextRenderer.DrawText(e.Graphics, adlar[i], f, new Rectangle(x[i], 0, (i < 3 ? x[i + 1] : basliklar.Width) - x[i], basliklar.Height), Renk.Yazi2, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            using (var p = new Pen(Renk.Cizgi)) e.Graphics.DrawLine(p, 0, basliklar.Height - 1, basliklar.Width, basliklar.Height - 1);
        }

        void SatirCiz(object s, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= liste.Items.Count) return;
            var r = (Satir)liste.Items[e.Index]; bool sec = (e.State & DrawItemState.Selected) != 0;
            using (var b = new SolidBrush(sec ? Renk.Secili : Renk.Zemin)) e.Graphics.FillRectangle(b, e.Bounds);
            using (var p = new Pen(Renk.Cizgi)) e.Graphics.DrawLine(p, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            var x = Sutunlar(basliklar.Width);
            var degerler = new[] { r.Kisi.Ad, r.Profilsiz ? "bilgi eksik" : r.Kisi.Veli, r.Kisi.Telefon, r.Durum };
            for (int i = 0; i < 4; i++)
            {
                var renk = i == 3 ? r.DurumRengi : r.Kisi.Pasif || (i == 1 && r.Profilsiz) ? Renk.Yazi3 : Renk.Yazi;
                var f = i == 0 ? Tema.YaziKalin(Tema.Pt.Govde) : liste.Font;
                int sag = i < 3 ? x[i + 1] - Tema.S(8) : e.Bounds.Width;
                TextRenderer.DrawText(e.Graphics, degerler[i], f, new Rectangle(e.Bounds.X + x[i], e.Bounds.Y, sag - x[i], e.Bounds.Height), renk, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }

        void Diz()
        {
            int w = ClientSize.Width, h = ClientSize.Height, p = Tema.S(4), bh = Tema.S(Olcu.ButonKucuk);
            listeSayfasi.SetBounds(0, 0, w, h); profilSayfasi.SetBounds(0, 0, w, h);

            ekle.SetBounds(p, p, Tema.S(124), bh);
            int x = p + Tema.S(130);
            if (aktar.Visible) { aktar.SetBounds(x, p, Tema.S(134), bh); x += Tema.S(140); }
            pasifGoster.SetBounds(x, p, Tema.S(140), bh);
            listeBilgi.SetBounds(p, p + bh + Tema.S(6), w - 2 * p, Tema.S(20));
            basliklar.SetBounds(p, p + bh + Tema.S(30), w - 2 * p, Tema.S(26));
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
                alanlar[i].SetBounds(sx, sy + Tema.S(16), yarim, Tema.S(Olcu.Buton));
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

        void ExceldenAktar()
        {
            var kok = kokAl(); var x = PvBepAyirici.ListeDosyasi(kok);
            if (x == null) { MK.Bilgi(Sahip(), "Excel bulunamadı", "POLİS VAKFI klasöründe \"EVDE DESTEK ... BİLGİ.xlsx\" yok.", true); return; }
            try
            {
                int n = PvDepo.ExceldenAktar(kok, x);
                kaydet("Polis Vakfı: Excel'den " + n + " öğrenci aktarıldı", 1);
                Yukle(); listeBilgi.Text = n + " öğrenci aktarıldı (Excel dosyası değiştirilmedi).";
            }
            catch (Exception e) { MK.Bilgi(Sahip(), "Aktarılamadı", e.Message, true); }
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
