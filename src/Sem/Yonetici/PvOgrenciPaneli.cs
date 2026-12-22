// Polis Vakfı > Öğrenciler: öğrenci profilleri (Excel'in yerine). Ekle, düzenle, pasife al / geri al, klasörü aç.
// Veriler POLİS VAKFI klasöründeki OGRENCI-BILGI.xml dosyasında durur; mantık PolisVakfi/PvDepo.cs (testli).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.PolisVakfi;
using MK = Sem.Arayuz.MesajKutusu;

namespace Sem.Yonetici
{
    class PvOgrenciPaneli : Panel
    {
        readonly Func<string> kokAl; readonly Action degisti; readonly Action<string, int> kaydet;
        readonly ListBox liste = new ListBox { BorderStyle = BorderStyle.None, DrawMode = DrawMode.OwnerDrawFixed, IntegralHeight = false, BackColor = Renk.Zemin };
        readonly Buton ekle, aktar, pasifGoster, kaydetDugme, pasifDugme, klasorDugme;
        readonly Label baslik, bilgi;
        readonly Giris ad = new Giris { Ipucu = "Ad Soyad" }, tc = new Giris { Ipucu = "11 haneli TC" }, veli = new Giris { Ipucu = "Veli adı soyadı" },
                       veliTc = new Giris { Ipucu = "Veli TC (isteğe bağlı)" }, sicil = new Giris { Ipucu = "6 haneli sicil (isteğe bağlı)" },
                       telefon = new Giris { Ipucu = "Telefon (isteğe bağlı)" }, not = new Giris(false, true) { Ipucu = "Not (isteğe bağlı)" };
        readonly Label[] etiketler;
        List<PvKisi> tum = new List<PvKisi>();
        PvKisi secili; bool yeniMod;

        public PvOgrenciPaneli(Func<string> kokAl, Action degisti, Action<string, int> kaydet)
        {
            this.kokAl = kokAl; this.degisti = degisti; this.kaydet = kaydet;
            BackColor = Renk.Zemin;
            ekle = new Buton("Öğrenci ekle", Ik.Ekle, ButonTuru.Birincil);
            aktar = new Buton("Excel'den aktar", Ik.Indir, ButonTuru.Ikincil);
            pasifGoster = new Buton("Pasifler", Ik.Goz, ButonTuru.Ikincil);
            kaydetDugme = new Buton("Kaydet", Ik.Tik, ButonTuru.Birincil);
            pasifDugme = new Buton("Pasife al", Ik.Eksi, ButonTuru.Ikincil);
            klasorDugme = new Buton("Klasörü aç", Ik.KlasorAc, ButonTuru.Ikincil);
            baslik = Yazi.Etiket("", Tema.Pt.Baslik, true);
            bilgi = Yazi.Etiket("", Tema.Pt.Ikincil, false, Renk.Yazi2, false); bilgi.AutoEllipsis = true;
            etiketler = new[] { "Ad Soyad", "TC kimlik no", "Veli", "Veli TC", "Sicil no", "Telefon", "Not" }.Select(t => Yazi.Etiket(t, Tema.Pt.Etiket, true, Renk.Yazi3)).ToArray();
            liste.ItemHeight = Tema.S(30); liste.Font = Tema.Yazi(Tema.Pt.Govde);
            liste.DrawItem += ListeCiz;
            liste.SelectedIndexChanged += (s, e) => { if (liste.SelectedItem is PvKisi k) { yeniMod = false; secili = k; Doldur(); } };
            ekle.Click += (s, e) => YeniBaslat();
            aktar.Click += (s, e) => ExceldenAktar();
            pasifGoster.Click += (s, e) => { pasifGoster.Secili = !pasifGoster.Secili; ListeYenile(); };
            kaydetDugme.Click += (s, e) => KaydetTikla();
            pasifDugme.Click += (s, e) => PasifTikla();
            klasorDugme.Click += (s, e) => KlasorAc();
            Controls.AddRange(new Control[] { liste, ekle, aktar, pasifGoster, kaydetDugme, pasifDugme, klasorDugme, baslik, bilgi, ad, tc, veli, veliTc, sicil, telefon, not });
            Controls.AddRange(etiketler);
            Resize += (s, e) => Diz();
            Diz();
            Yukle();
        }

        /// <summary>Dosyadan okur; liste boşsa ve Excel varsa aktarmayı önerir.</summary>
        public void Yukle()
        {
            try { tum = PvDepo.Yukle(kokAl()); }
            catch (Exception e) { tum = new List<PvKisi>(); bilgi.Text = "Öğrenci dosyası okunamadı: " + e.Message; }
            ListeYenile();
            if (tum.Count == 0 && bilgi.Text == "") bilgi.Text = PvBepAyirici.ListeDosyasi(kokAl()) != null ? "Profil yok. \"Excel'den aktar\" ile mevcut listeyi alabilirsiniz." : "Profil yok. \"Öğrenci ekle\" ile başlayın.";
        }

        void ListeYenile()
        {
            var gorunen = tum.Where(k => pasifGoster.Secili || !k.Pasif).OrderBy(k => k.Pasif).ThenBy(k => k.Ad, StringComparer.CurrentCultureIgnoreCase).ToList();
            var onceki = secili;
            liste.BeginUpdate(); liste.Items.Clear(); foreach (var k in gorunen) liste.Items.Add(k); liste.EndUpdate();
            if (onceki != null && gorunen.Contains(onceki)) liste.SelectedItem = onceki;
            else if (!yeniMod) { secili = null; Doldur(); }
        }

        void ListeCiz(object s, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= liste.Items.Count) return;
            var k = (PvKisi)liste.Items[e.Index]; bool sec = (e.State & DrawItemState.Selected) != 0;
            using (var b = new SolidBrush(sec ? Renk.Secili : Renk.Zemin)) e.Graphics.FillRectangle(b, e.Bounds);
            TextRenderer.DrawText(e.Graphics, k.Ad + (k.Pasif ? "  (pasif)" : ""), liste.Font, new Rectangle(e.Bounds.X + Tema.S(8), e.Bounds.Y, e.Bounds.Width - Tema.S(8), e.Bounds.Height), k.Pasif ? Renk.Yazi3 : Renk.Yazi, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        void Diz()
        {
            int w = ClientSize.Width, h = ClientSize.Height, p = Tema.S(8), bh = Tema.S(Olcu.ButonKucuk), sol = Tema.S(250);
            ekle.SetBounds(p, p, Tema.S(112), bh); aktar.SetBounds(p + Tema.S(118), p, Tema.S(124), bh);
            pasifGoster.SetBounds(p, p + bh + Tema.S(6), Tema.S(90), bh);
            liste.SetBounds(p, p + 2 * bh + Tema.S(14), sol - p, Math.Max(40, h - (p + 2 * bh + Tema.S(14)) - p));
            int x = sol + Tema.S(24), gw = Math.Max(Tema.S(200), Math.Min(Tema.S(420), w - x - p)), y = p;
            baslik.SetBounds(x, y, gw, Tema.S(26)); y += Tema.S(28);
            bilgi.SetBounds(x, y, Math.Max(100, w - x - p), Tema.S(20)); y += Tema.S(26);
            var alanlar = new Control[] { ad, tc, veli, veliTc, sicil, telefon };
            for (int i = 0; i < alanlar.Length; i++)
            {
                etiketler[i].Location = new Point(x, y); y += Tema.S(16);
                alanlar[i].SetBounds(x, y, gw, Tema.S(Olcu.Buton)); y += Tema.S(Olcu.Buton) + Tema.S(6);
            }
            etiketler[6].Location = new Point(x, y); y += Tema.S(16);
            not.SetBounds(x, y, gw, Tema.S(70)); y += Tema.S(70) + Tema.S(10);
            kaydetDugme.SetBounds(x, y, Tema.S(96), bh); pasifDugme.SetBounds(x + Tema.S(102), y, Tema.S(100), bh); klasorDugme.SetBounds(x + Tema.S(208), y, Tema.S(110), bh);
        }

        void Doldur()
        {
            bool acik = secili != null || yeniMod;
            foreach (var c in new Control[] { ad, tc, veli, veliTc, sicil, telefon, not, kaydetDugme }) c.Enabled = acik;
            pasifDugme.Visible = klasorDugme.Visible = secili != null && !yeniMod;
            if (yeniMod) { baslik.Text = "Yeni öğrenci"; ad.Text = tc.Text = veli.Text = veliTc.Text = sicil.Text = telefon.Text = not.Text = ""; kaydetDugme.Text = "Ekle"; return; }
            kaydetDugme.Text = "Kaydet";
            if (secili == null) { baslik.Text = "Öğrenci seçin"; ad.Text = tc.Text = veli.Text = veliTc.Text = sicil.Text = telefon.Text = not.Text = ""; return; }
            baslik.Text = secili.Ad + (secili.Pasif ? " (pasif)" : "");
            ad.Text = secili.Ad; tc.Text = secili.Tc; veli.Text = secili.Veli; veliTc.Text = secili.VeliTc; sicil.Text = secili.Sicil; telefon.Text = secili.Telefon; not.Text = secili.Not;
            pasifDugme.Text = secili.Pasif ? "Geri al" : "Pasife al";
        }

        PvKisi Formdan() => new PvKisi { Ad = ad.Text.Trim(), Tc = tc.Text.Trim(), Veli = veli.Text.Trim(), VeliTc = veliTc.Text.Trim(), Sicil = sicil.Text.Trim(), Telefon = telefon.Text.Trim(), Not = not.Text };

        void YeniBaslat() { yeniMod = true; secili = null; liste.ClearSelected(); Doldur(); bilgi.Text = "Klasörü ve bu yılın klasörünü kendisi açar."; ad.Focus(); }

        void KaydetTikla()
        {
            var kok = kokAl(); var f = Formdan(); string hata;
            if (yeniMod) hata = PvDepo.Ekle(kok, f, DateTime.Today);
            else if (secili != null) hata = PvDepo.Guncelle(kok, secili.Tc, f);
            else return;
            if (hata != null) { MK.Bilgi(MK_Sahip(), "Kaydedilemedi", hata, true); return; }
            kaydet("Polis Vakfı: öğrenci " + (yeniMod ? "eklendi: " : "güncellendi: ") + f.Ad, 1);
            string tcSon = f.Tc; yeniMod = false; Yukle();
            secili = tum.FirstOrDefault(k => k.Tc == tcSon); if (secili != null) liste.SelectedItem = secili; Doldur();
            bilgi.Text = "Kaydedildi."; degisti();
        }

        void PasifTikla()
        {
            if (secili == null) return;
            bool yap = !secili.Pasif;
            var onay = MK.Sor(MK_Sahip(), yap ? "Pasife al" : "Geri al",
                yap ? secili.Ad + " listeden çıkarılsın mı? Klasörü silinmez, \"" + PvDepo.EskiKlasor + "\" klasörüne taşınır; istediğiniz zaman geri alabilirsiniz." : secili.Ad + " yeniden aktif edilsin mi? Klasörü geri taşınır.", yap ? "Pasife al" : "Geri al");
            if (onay != true) return;
            var hata = PvDepo.PasifYap(kokAl(), secili.Tc, yap);
            if (hata != null) { MK.Bilgi(MK_Sahip(), "İşlem yapılamadı", hata, true); return; }
            kaydet("Polis Vakfı: " + secili.Ad + (yap ? " pasife alındı" : " yeniden aktif"), 1);
            var tcSon = secili.Tc; Yukle(); secili = tum.FirstOrDefault(k => k.Tc == tcSon); Doldur(); degisti();
        }

        void ExceldenAktar()
        {
            var kok = kokAl(); var x = PvBepAyirici.ListeDosyasi(kok);
            if (x == null) { MK.Bilgi(MK_Sahip(), "Excel bulunamadı", "POLİS VAKFI klasöründe \"EVDE DESTEK ... BİLGİ.xlsx\" yok.", true); return; }
            try
            {
                int n = PvDepo.ExceldenAktar(kok, x);
                kaydet("Polis Vakfı: Excel'den " + n + " öğrenci aktarıldı", 1);
                Yukle(); bilgi.Text = n + " öğrenci aktarıldı (Excel dosyası değiştirilmedi).";
            }
            catch (Exception e) { MK.Bilgi(MK_Sahip(), "Aktarılamadı", e.Message, true); }
        }

        void KlasorAc()
        {
            if (secili == null) return;
            var k = PvDepo.KlasorBul(kokAl(), secili);
            if (k == null) { MK.Bilgi(MK_Sahip(), "Klasör yok", "Bu öğrencinin klasörü bulunamadı.", true); return; }
            try { Process.Start("explorer.exe", "\"" + k + "\""); } catch { }
        }

        IWin32Window MK_Sahip() => ModernForm.UstPencere(FindForm());
    }
}
