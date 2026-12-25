// Polis Vakfı ve Evde Destek pencereleri: öğrenci bilgisi (ekle / düzenle) ve "Evrak ekle" (okuma, gözden geçirme, sonuç tek pencerede).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.PolisVakfi;

namespace Sem.Yonetici
{
    /// <summary>
    /// Öğrenci bilgisi. Kayıt bitene kadar açık kalır; hata ilgili alanın altında yazar, yazılanlar durur.
    /// Kaydedilmemiş değişiklik varken kapatılırsa sorar.
    /// </summary>
    class PvOgrenciForm : ModernForm
    {
        readonly FormAlan ad, tc, veli, veliTc, sicil, telefon, adres, not;
        readonly Label durum; readonly Buton kaydet;
        readonly bool yeni, evde; readonly string ilk; bool kaydedildi, mesgul;
        /// <summary>Kaydeder; hata metni ya da null döner. Arka planda çağrılır.</summary>
        public Func<PvKisi, string> KaydetIs;
        public PvKisi Kisi { get; private set; }

        /// <param name="k">Düzenlenen öğrenci; null: yeni.</param>
        /// <param name="hazirAd">Klasörü olup bilgisi girilmemiş öğrencinin adı.</param>
        public PvOgrenciForm(PvKisi k, bool evde, string hazirAd = "") : base(k != null ? "Öğrenci bilgileri" : hazirAd != "" ? "Öğrencinin bilgilerini gir" : "Öğrenci ekle", 540, 560)
        {
            yeni = k == null; this.evde = evde; AltBaslik = k?.Ad ?? (hazirAd != "" ? hazirAd : evde ? "Evde Destek" : "Polis Vakfı");
            k = k ?? new PvKisi { Ad = hazirAd };
            int ara = Tema.S(16), g = Icerik.Width, yarim = (g - ara) / 2, sag = yarim + ara, y = 0;
            if (yeni)
            {
                var b = Yazi.Etiket(hazirAd != "" ? "Klasörü duruyor. TC ve sicil no girilince evrakı ve RAM raporu eşleşir."
                    : evde ? "Veli, telefon ve adresi boş bırakırsanız RAM raporundan doldurulur." : "Öğrencinin klasörü ve bu yılın klasörü kendiliğinden açılır.", Tema.Pt.Govde, false, Renk.Yazi2, false);
                b.SetBounds(0, 0, g, Tema.S(22)); Icerik.Controls.Add(b); y = Tema.S(34);
            }
            ad = new FormAlan(Icerik, "Ad soyad", k.Ad, "Ör. Deniz Yılmaz", 0, y, yarim);
            tc = new FormAlan(Icerik, "TC kimlik no", k.Tc, "11 hane", sag, y, yarim); y = ad.Son;
            veli = new FormAlan(Icerik, "Veli adı soyadı", k.Veli, "", 0, y, yarim);
            telefon = new FormAlan(Icerik, "Telefon", k.Telefon, "05xx xxx xx xx", sag, y, yarim); telefon.TelefonBicimi(); y = veli.Son;
            if (!evde) sicil = new FormAlan(Icerik, "Sicil no", k.Sicil, "6 hane", 0, y, yarim);
            veliTc = new FormAlan(Icerik, "Veli TC", k.VeliTc, "", evde ? 0 : sag, y, yarim, "İsteğe bağlı"); y = veliTc.Son;
            adres = new FormAlan(Icerik, "Adres", k.Adres, "Mahalle, sokak, no, ilçe", 0, y, g); y = adres.Son;
            not = new FormAlan(Icerik, "Not", k.Not, "", 0, y, g, "", 2); not.Kutu.Kutu.AcceptsReturn = true; y = not.Son;
            durum = Yazi.Etiket("", Tema.Pt.Govde, false, Renk.Yazi2, false); durum.AutoEllipsis = true; durum.TextAlign = ContentAlignment.MiddleLeft;
            kaydet = AltDugmeler(yeni && hazirAd == "" ? "Ekle" : "Kaydet"); kaydet.Click += (s, e) => Kaydet();
            durum.SetBounds(0, kaydet.Top, kaydet.Left - Tema.S(110), kaydet.Height); durum.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right; Icerik.Controls.Add(durum);
            // Enter sıradaki alana geçer; tek satırlık son alanda (adres) kaydeder
            var sira = new[] { ad, tc, veli, telefon, sicil, veliTc, adres }.Where(x => x != null).ToArray();
            for (int i = 0; i < sira.Length; i++)
            {
                int n = i; sira[i].Kutu.TabIndex = i;
                sira[i].Kutu.Kutu.KeyDown += (s, e) => { if (e.KeyCode != Keys.Enter) return; e.SuppressKeyPress = true; if (n + 1 < sira.Length) sira[n + 1].Kutu.Focus(); else Kaydet(); };
            }
            not.Kutu.TabIndex = sira.Length;
            ilk = Ozet();
            Shown += (s, e) => (ad.Metin == "" ? ad : tc.Metin == "" ? tc : ad).Kutu.Focus();
            FormClosing += (s, e) =>
            {
                if (kaydedildi) return;
                if (mesgul) { e.Cancel = true; return; }
                if (Ozet() == ilk) return;
                if (MesajKutusu.Sor(this, "Değişiklikler kaydedilmedi", "Pencereyi kapatırsanız yazdıklarınız silinir.", "Kaydetmeden kapat", true) != true) { e.Cancel = true; DialogResult = DialogResult.None; }
            };
        }

        PvKisi Oku() => new PvKisi { Ad = ad.Metin, Tc = tc.Metin, Veli = veli.Metin, VeliTc = veliTc.Metin, Sicil = evde ? "" : sicil.Metin, Telefon = telefon.Metin, Adres = adres.Metin, Not = not.Kutu.Text };
        string Ozet() { var k = Oku(); return string.Join("\n", k.Ad, k.Tc, k.Veli, k.VeliTc, k.Sicil, k.Telefon, k.Adres, k.Not); }

        /// <summary>Kaydın verdiği hata hangi alana aitse onun altına yazılır.</summary>
        void HataYaz(string h)
        {
            var d = PvMantik.Sadelestir(h);
            var alan = d.StartsWith("VELI TC") ? veliTc : d.Contains("TC") ? tc : d.Contains("SICIL") ? sicil : d.StartsWith("AD ") || d.StartsWith("BU AD") ? ad : null;
            if (alan != null) { durum.Text = ""; int p = h.IndexOf(" ("); alan.Hata(p > 0 && alan == tc ? h.Substring(0, p) + "." : h); } else { durum.ForeColor = Renk.HataKoyu; durum.Text = h; }
        }

        void Kaydet()
        {
            if (mesgul) return;
            var k = Oku();
            if (k.Ad == "") { ad.Hata("Ad ve soyadı yazın."); return; }
            if (k.Tc == "") { tc.Hata("TC kimlik no gerekli."); return; }
            if (yeni && !evde && k.Sicil == "") { sicil.Hata("Gerekli. Sicili yoksa Evde Destek'e ekleyin."); return; }
            Mesgul(true); durum.ForeColor = Renk.Yazi2; durum.Text = "Kaydediliyor…";
            var is_ = KaydetIs;
            Task.Run(() =>
            {
                string h; try { h = is_?.Invoke(k); } catch (Exception e) { h = e.Message; }
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        Mesgul(false);
                        if (!string.IsNullOrEmpty(h)) { HataYaz(h); return; }
                        Kisi = k; kaydedildi = true; DialogResult = DialogResult.OK; Close();
                    }));
                }
                catch { }
            });
        }
        void Mesgul(bool m) { mesgul = m; kaydet.Enabled = !m; foreach (var a in new[] { ad, tc, veli, veliTc, sicil, telefon, adres, not }) if (a != null) a.Etkin = !m; }
    }

    // ================================================================== Evrak ekle
    /// <summary>
    /// Seçilen dosyaları okur, neyin nereye yerleşeceğini tek listede gösterir, onaydan sonra yerleştirir. "Yerleştir"e basılana kadar
    /// hiçbir dosyaya dokunulmaz; okuma her an durdurulabilir. Kime ya da hangi aya ait olduğu belli olmayanlar listede seçilir.
    /// </summary>
    class PvEvrakForm : ModernForm
    {
        enum Asama { Okuma, Inceleme, Yazma, Sonuc }
        readonly string kok; readonly Action<string, int> kaydet; readonly int dosyaSayisi;
        List<PvSayfaSonuc> sayfalar = new List<PvSayfaSonuc>();
        readonly HashSet<PvSayfaSonuc> ogrenciSorulan = new HashSet<PvSayfaSonuc>(), aySorulan = new HashSet<PvSayfaSonuc>();
        readonly Label ust, alt, durum, dosya; readonly InceCubuk cubuk; readonly Buton ana, vazgec; readonly PvIncelemeListesi liste; readonly Panel kutu;
        Asama asama; volatile bool durdur;
        /// <summary>En az bir belge yazıldı ya da dosya adlandırıldı: klasörler yeniden okunmalı.</summary>
        public bool Degisti { get; private set; }

        /// <summary>Dosyaları okuyarak başlar.</summary>
        public PvEvrakForm(string kok, List<PvKisi> kisiler, List<string> dosyalar, Action<string, int> kaydet) : this(kok, dosyalar.Count, kaydet)
        {
            AsamaSec(Asama.Okuma); durum.Text = dosyalar.Count + " dosya okunacak";
            Shown += (s, e) => Oku(dosyalar, kisiler);
        }

        /// <summary>Okunmuş sayfalarla, gözden geçirmeden başlar.</summary>
        internal PvEvrakForm(string kok, int dosyaSayisi, List<PvSayfaSonuc> sayfalar, Action<string, int> kaydet) : this(kok, dosyaSayisi, kaydet) { Incele(sayfalar); }

        PvEvrakForm(string kok, int dosyaSayisi, Action<string, int> kaydet) : base("Evrak ekle", 680, 520)
        {
            SabitBoyut = true; this.kok = kok; this.kaydet = kaydet; this.dosyaSayisi = dosyaSayisi;
            int g = Icerik.Width, bh = Tema.S(Olcu.Buton);
            const AnchorStyles hepsi = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right, altYan = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            ust = Yazi.Etiket("", Tema.Pt.Govde, false, Renk.Yazi2, false); ust.SetBounds(0, 0, g, Tema.S(22)); ust.AutoEllipsis = true;
            ana = new Buton("Yerleştir", "", ButonTuru.Birincil) { Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            vazgec = new Buton("Vazgeç", "", ButonTuru.Ikincil) { Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            alt = Yazi.Etiket("Dosyalarınız kime ait ve ne olduğuna göre yeniden adlandırılır, eski adları ADLANDIRMA.txt dosyasına yazılır. Birden fazla belge içeren PDF'e dokunulmaz, ayrı kopyaları KONTROL klasörüne çıkar. Var olan dosyanın üzerine yazılmaz.", Tema.Pt.Ikincil, false, Renk.Yazi2, false);
            alt.SetBounds(0, Icerik.Height - bh - Tema.S(52), g, Tema.S(40)); alt.Anchor = altYan;
            liste = new PvIncelemeListesi { Dock = DockStyle.None };
            kutu = InceKaydirma.Sar(liste); kutu.SetBounds(0, Tema.S(32), g, alt.Top - Tema.S(40)); kutu.Anchor = hepsi;
            int orta = Icerik.Height / 2 - Tema.S(40), cw = Tema.S(420), cx = (g - cw) / 2;
            durum = Yazi.Etiket("", Tema.Pt.Baslik, true, Renk.Yazi, false); durum.TextAlign = ContentAlignment.MiddleCenter; durum.SetBounds(0, orta - Tema.S(36), g, Tema.S(26));
            cubuk = new InceCubuk(); cubuk.SetBounds(cx, orta, cw, Tema.S(4));
            dosya = Yazi.Etiket("", Tema.Pt.Govde, false, Renk.Yazi2, false); dosya.TextAlign = ContentAlignment.MiddleCenter; dosya.AutoEllipsis = true; dosya.SetBounds(cx, orta + Tema.S(14), cw, Tema.S(22));
            Icerik.Controls.AddRange(new Control[] { ust, kutu, alt, durum, cubuk, dosya, ana, vazgec });
            ana.Click += (s, e) => { if (asama == Asama.Sonuc) Close(); else if (asama == Asama.Inceleme) Yerlestir(); };
            vazgec.Click += (s, e) => Close();
            liste.Isaret += s => { s.Onayli = !s.Onayli; Listele(); };
            liste.Sec += SecimMenusu;
            FormClosing += (s, e) =>
            {
                if (asama == Asama.Yazma) { e.Cancel = true; return; }
                if (asama != Asama.Okuma || !okunuyor) return;
                e.Cancel = true; durdur = true; vazgec.Enabled = false; durum.Text = "Durduruluyor…"; dosya.Text = "Hiçbir dosyaya dokunulmadı.";
            };
        }

        void AsamaSec(Asama a)
        {
            asama = a; bool ilerleme = a == Asama.Okuma || a == Asama.Yazma;
            durum.Visible = cubuk.Visible = dosya.Visible = ilerleme; ust.Visible = kutu.Visible = !ilerleme; alt.Visible = a == Asama.Inceleme;
            ana.Visible = !ilerleme; vazgec.Visible = a != Asama.Sonuc && a != Asama.Yazma;
            vazgec.Text = a == Asama.Okuma ? "Durdur" : "Vazgeç";
            kutu.Height = (a == Asama.Sonuc ? ana.Top - Tema.S(12) : alt.Top - Tema.S(8)) - kutu.Top;
            if (KapatDugmesi != null) KapatDugmesi.Enabled = a != Asama.Yazma;
            Dugmeler();
        }
        void Dugmeler()
        {
            ana.BoyutAyarla(); ana.Width = Math.Max(ana.Width, Tema.S(96)); vazgec.BoyutAyarla(); vazgec.Width = Math.Max(vazgec.Width, Tema.S(84));
            ana.Location = new Point(Icerik.Width - ana.Width, Icerik.Height - ana.Height);
            vazgec.Location = new Point((ana.Visible || Tema.KendiGorunur(ana) ? ana.Left - Tema.S(8) : Icerik.Width) - vazgec.Width, ana.Top);
        }

        bool okunuyor;
        async void Oku(List<string> dosyalar, List<PvKisi> kisiler)
        {
            okunuyor = true;
            try
            {
                var s = await Task.Run(() => PvEvrakAyirici.Oku(dosyalar, kisiler, (i, n, adi) =>
                {
                    if (durdur) throw new OperationCanceledException();
                    try { BeginInvoke((Action)(() => { if (durdur || IsDisposed) return; durum.Text = "Okunuyor, " + i + " / " + n; dosya.Text = adi; cubuk.Oran = (i - 1f) / Math.Max(1, n); cubuk.Invalidate(); })); } catch { }
                }));
                okunuyor = false;
                if (IsDisposed) return;
                if (durdur) { Close(); return; }
                Incele(s);
            }
            catch (OperationCanceledException) { okunuyor = false; Close(); }
            catch (Exception e)
            {
                okunuyor = false; if (IsDisposed) return;
                asama = Asama.Sonuc; MesajKutusu.Bilgi(this, "Dosyalar okunamadı", e.Message + "\n\nHiçbir dosyaya dokunulmadı.", true); Close();
            }
        }

        void Incele(List<PvSayfaSonuc> s)
        {
            sayfalar = s;
            foreach (var x in s.Where(x => x.Hata == ""))
            {
                if (x.Tani.Ogrenci == null && x.Tani.Adaylar.Count > 1) { ogrenciSorulan.Add(x); if (x.Tani.Tur != null && x.Tani.Ay == "") aySorulan.Add(x); }
                else if (x.Tani.Ogrenci != null && x.Tani.Tur != null && x.Tani.Ay == "" && x.Tani.Sorun == PvEvrakTani.AyOkunamadi) aySorulan.Add(x);
            }
            Listele(); AsamaSec(Asama.Inceleme);
        }

        static string Tanim(PvSayfaSonuc s) => (s.Tani.Tur == null ? "Belge" : PvYazi.Tur(s.Tani.Tur.Value)) + (s.Tani.Ay != "" ? ", " + PvMantik.AyAdi(s.Tani.Ay) : "");

        void Listele()
        {
            var l = new List<PvIncelemeSatiri>();
            bool Sorulan(PvSayfaSonuc s) => ogrenciSorulan.Contains(s) || aySorulan.Contains(s);
            void Bolum(string ad, IEnumerable<PvIncelemeSatiri> satirlar)
            {
                var x = satirlar.ToList(); if (x.Count == 0) return;
                l.Add(new PvIncelemeSatiri { Baslik = ad + " (" + x.Count + ")" }); l.AddRange(x);
            }
            Bolum("Seçmeniz gerekiyor", sayfalar.Where(s => Sorulan(s) && !s.Tani.Tam).Select(s => new PvIncelemeSatiri
            {
                Sayfa = s, Ad = s.Tani.Ogrenci?.Ad ?? "Hangi öğrenci?", Bilgi = Tanim(s) + (s.Tani.Ogrenci != null ? ", ayı okunamadı" : ""), Sag = s.Yer, Ikon = Ik.Uyari, Renk_ = Renk.TuruncuKoyu,
                Eylem = s.Tani.Ogrenci == null ? "Öğrenciyi seç" : "Ayı seç"
            }));
            Bolum("Yalnız adından bulundu, doğruysa işaretleyin", sayfalar.Where(s => s.Hata == "" && s.Tani.Tam && s.Tani.Zayif).Select(s => new PvIncelemeSatiri { Sayfa = s, Ad = s.Tani.Ogrenci.Ad, Bilgi = Tanim(s), Sag = s.Yer, Onay = true }));
            Bolum("Yerleşecek", sayfalar.Where(s => s.Hata == "" && s.Tani.Otomatik).OrderBy(s => s.Tani.Ogrenci.Ad, StringComparer.CurrentCultureIgnoreCase).ThenBy(s => s.Tani.Ay, StringComparer.Ordinal).ThenBy(s => s.Tani.Tur)
                .Select(s => new PvIncelemeSatiri { Sayfa = s, Ad = s.Tani.Ogrenci.Ad, Bilgi = Tanim(s) + (s.Tani.Bilgi != "" ? ", " + s.Tani.Bilgi : ""), Sag = s.Yer, Ikon = Ik.Tik, Renk_ = Renk.YesilKoyu, Eylem = Sorulan(s) ? "Değiştir" : "" }));
            Bolum("Tanınamadı, yerleşmeyecek", sayfalar.Where(s => s.Hata != "" || !s.Tani.Tam && !Sorulan(s)).Select(s => new PvIncelemeSatiri { Sayfa = s, Ad = s.Yer, Bilgi = Cumle(s.Hata != "" ? s.Hata : s.Tani.Sorun), Ikon = Ik.Eksi, Renk_ = Renk.Yazi2 }));
            liste.Doldur(l);
            int n = sayfalar.Count(s => s.Yazilabilir), sec = sayfalar.Count(s => Sorulan(s) && !s.Tani.Tam);
            ust.Text = n + sec + sayfalar.Count(s => s.Hata == "" && s.Tani.Tam && s.Tani.Zayif) == 0 ? dosyaSayisi + " dosya okundu, yerleştirilecek evrak bulunamadı. Hiçbir dosyaya dokunulmadı."
                : dosyaSayisi + " dosya okundu. Henüz hiçbir dosyaya dokunulmadı.";
            ana.Text = n > 0 ? n + " belgeyi yerleştir" : "Yerleştir"; ana.Enabled = n > 0; Dugmeler();
        }
        static string Cumle(string s) => string.IsNullOrEmpty(s) ? "Tanınamadı" : char.ToUpper(s[0], CultureInfo.GetCultureInfo("tr-TR")) + s.Substring(1);

        void SecimMenusu(PvSayfaSonuc s, Rectangle yer)
        {
            var m = new AcilirMenu(); var t = s.Tani;
            if (ogrenciSorulan.Contains(s))
            {
                m.Bolum("Hangi öğrenci?");
                foreach (var k in t.Adaylar) { var kk = k; m.Ekle(k.Ad, t.Ogrenci == k ? Ik.Tik : "", () => OgrenciSec(s, kk), false, k.Tc.Length == 11 ? "TC …" + k.Tc.Substring(7) : ""); }
            }
            if (aySorulan.Contains(s) && t.Ogrenci != null)
            {
                m.Bolum("Hangi ay?");
                for (int i = 0; i < 7; i++) { var kod = DateTime.Today.AddMonths(-i).ToString("yyyy-MM", CultureInfo.InvariantCulture); m.Ekle(PvMantik.AyAdi(kod), t.Ay == kod ? Ik.Tik : "", () => AySec(s, kod)); }
            }
            m.IlkiSec(); m.NoktadaGoster(this, liste.PointToScreen(new Point(yer.Left, yer.Bottom + Tema.S(2))));
        }
        internal void OgrenciSec(PvSayfaSonuc s, PvKisi k) { s.Tani.Ogrenci = k; s.Tani.Sorun = s.Tani.Ay == "" ? PvEvrakTani.AyOkunamadi : ""; if (s.Tani.Ay == "" && s.Tani.Tur != null) aySorulan.Add(s); Listele(); }
        internal void AySec(PvSayfaSonuc s, string kod) { s.Tani.Ay = kod; s.Tani.Sorun = ""; Listele(); }

        internal async void Yerlestir() { try { await YerlestirIs(); } catch (Exception e) { asama = Asama.Sonuc; if (!IsDisposed) { MesajKutusu.Bilgi(this, "Evrak eklenemedi", e.Message, true); Close(); } } }

        internal async Task YerlestirIs()
        {
            AsamaSec(Asama.Yazma); durum.Text = "Yerleştiriliyor…"; dosya.Text = "Bu sırada pencere kapatılamaz."; cubuk.Oran = -1;
            Degisti = true;
            // Önce asıl dosyalar adlandırılır (gözle kontrol edilebilsin), sonra belgeler öğrenci klasörlerine yazılır
            var adlandirma = await Task.Run(() => PvEvrakAyirici.Adlandir(kok, sayfalar));
            var r = await Task.Run(() => PvEvrakAyirici.Yaz(kok, sayfalar));
            kaydet?.Invoke("Polis Vakfı: evrak ekle: " + r.Yazilan.Count + " belge yerleşti", r.Atlanan.Count == 0 ? 1 : 2);
            if (IsDisposed) return;
            var l = new List<PvIncelemeSatiri>();
            void Bolum(string ad, IEnumerable<string> satirlar, string ikon, Color renk)
            {
                var x = satirlar.ToList(); if (x.Count == 0) return;
                l.Add(new PvIncelemeSatiri { Baslik = ad + " (" + x.Count + ")" }); l.AddRange(x.Select(m => new PvIncelemeSatiri { Bilgi = m, Ikon = ikon, Renk_ = renk }));
            }
            Bolum("Yazılmayanlar", r.Atlanan, Ik.Uyari, Renk.TuruncuKoyu);
            Bolum("Adlandırılamayanlar", adlandirma.Sorun, Ik.Uyari, Renk.TuruncuKoyu);
            Bolum("Tanınamayan dosyalar", sayfalar.Where(s => s.Hata != "" || !s.Tani.Tam).Select(s => s.Yer + ": " + (s.Hata != "" ? s.Hata : s.Tani.Sorun)), Ik.Eksi, Renk.Yazi2);
            Bolum("İşaretlemedikleriniz", sayfalar.Where(s => s.Hata == "" && s.Tani.Tam && s.Tani.Zayif && !s.Onayli).Select(s => s.Yer + ": " + s.Tani.Ogrenci.Ad + ", " + Tanim(s)), Ik.Eksi, Renk.Yazi2);
            Bolum("Yerleşenler", r.Yazilan, Ik.Tik, Renk.YesilKoyu);
            liste.Doldur(l);
            ust.Text = r.Yazilan.Count + " belge yerleşti." + (adlandirma.Adlanan > 0 ? " " + adlandirma.Adlanan + " dosyanın adı değişti." : "") + (adlandirma.Ayrilan > 0 ? " " + adlandirma.Ayrilan + " kopya KONTROL klasöründe." : "");
            ust.ForeColor = Renk.Yazi; ana.Text = "Kapat"; ana.Enabled = true; AsamaSec(Asama.Sonuc);
        }
    }

    class PvIncelemeSatiri
    {
        /// <summary>Dolu ise satır bir bölüm başlığıdır.</summary>
        public string Baslik = "";
        public PvSayfaSonuc Sayfa; public string Ad = "", Bilgi = "", Sag = "", Eylem = "", Ikon = ""; public Color Renk_ = Renk.Yazi2;
        /// <summary>Onay kutulu satır.</summary>
        public bool Onay;
        public override string ToString() => Baslik != "" ? Baslik : (Ad + ", " + Bilgi + " " + Sag).Trim(' ', ',');
    }

    /// <summary>Gözden geçirme listesi: bölüm başlıkları ve belgeler. Boşluk işaretler, Enter seçim menüsünü açar.</summary>
    class PvIncelemeListesi : CizimListesi
    {
        public event Action<PvSayfaSonuc> Isaret; public event Action<PvSayfaSonuc, Rectangle> Sec;
        readonly ToolTip ipucu = new ToolTip { ShowAlways = true, InitialDelay = 300, AutoPopDelay = 20000 }; string sonIpucu = "";
        public PvIncelemeListesi() { ItemHeight = Tema.S(Olcu.ListeSatiri); AccessibleName = "Okunan evrak"; }
        protected override void Dispose(bool d) { if (d) ipucu.Dispose(); base.Dispose(d); }
        int Gen => Math.Min(Width, Parent?.Width ?? Width) - Tema.S(12);
        internal IEnumerable<PvIncelemeSatiri> Satirlar => Items.Cast<PvIncelemeSatiri>();

        public void Doldur(List<PvIncelemeSatiri> l)
        {
            var s = (SelectedItem as PvIncelemeSatiri)?.Sayfa; int ust = TopIndex;
            BeginUpdate(); Items.Clear(); Items.AddRange(l.ToArray());
            int i = s == null ? -1 : l.FindIndex(x => x.Sayfa == s); if (i >= 0) SelectedIndex = i;
            if (ust > 0 && ust < Items.Count) TopIndex = ust;
            EndUpdate();
        }
        PvIncelemeSatiri Bul(Point p, out Rectangle r) { int i = IndexFromPoint(p); r = i >= 0 && i < Items.Count ? GetItemRectangle(i) : Rectangle.Empty; return r.Contains(p) ? (PvIncelemeSatiri)Items[i] : null; }
        static Rectangle EylemYeri(PvIncelemeSatiri s, Rectangle r, int gen)
        {
            int w = TextRenderer.MeasureText(s.Eylem, Tema.YaziKalin(Tema.Pt.Govde), new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding).Width + Tema.S(24);
            return new Rectangle(r.X + gen - w - Tema.S(4), r.Y, w, r.Height);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            var s = Bul(e.Location, out var r); bool el = s != null && (s.Onay || s.Eylem != "" && EylemYeri(s, r, Gen).Contains(e.Location));
            var im = el ? Cursors.Hand : Cursors.Default; if (Cursor != im) Cursor = im;
            var t = s == null || s.Baslik != "" ? "" : s.ToString(); if (t != sonIpucu) { sonIpucu = t; ipucu.SetToolTip(this, t); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e); if (e.Button != MouseButtons.Left) return;
            var s = Bul(e.Location, out var r); if (s == null) return;
            if (s.Onay) Isaret?.Invoke(s.Sayfa); else if (s.Eylem != "" && EylemYeri(s, r, Gen).Contains(e.Location)) Sec?.Invoke(s.Sayfa, EylemYeri(s, r, Gen));
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (SelectedItem is PvIncelemeSatiri s && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
            {
                if (s.Onay) { e.Handled = true; Isaret?.Invoke(s.Sayfa); }
                else if (s.Eylem != "") { e.Handled = true; Sec?.Invoke(s.Sayfa, EylemYeri(s, GetItemRectangle(SelectedIndex), Gen)); }
            }
            base.OnKeyDown(e);
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); SatirYenile(SelectedIndex); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); SatirYenile(SelectedIndex); }
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            if (Tema.Mono) { SatirCiz(e.Graphics, e); return; }
            using (var bg = BufferedGraphicsManager.Current.Allocate(e.Graphics, e.Bounds)) { SatirCiz(bg.Graphics, e); bg.Render(e.Graphics); }
        }
        void SatirCiz(Graphics g, DrawItemEventArgs e)
        {
            var s = (PvIncelemeSatiri)Items[e.Index]; var b = e.Bounds; Tema.Kaliteli(g);
            using (var z = new SolidBrush(BackColor)) g.FillRectangle(z, b);
            var r = new RectangleF(b.X, b.Y, Gen, b.Height); var fg = Tema.Yazi(Tema.Pt.Govde); var fi = Tema.Yazi(Tema.Pt.Ikincil);
            if (s.Baslik != "") { Tema.YaziCiz(g, s.Baslik, Tema.YaziKalin(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(r.X + Tema.S(8), r.Y + Tema.S(6), r.Width, r.Height - Tema.S(6))); Tema.Ayrac(g, r.X, r.Right, b.Bottom - 1); return; }
            bool sec = (e.State & DrawItemState.Selected) != 0;
            if (sec && Focused) Tema.SeciliSatir(g, r); else if (e.Index == Uzerinde) Tema.Doldur(g, r, Tema.S(4), Renk.Hover);
            if (sec && Focused && ShowFocusCues) Tema.OdakCiz(g, r, Tema.S(4));
            float x = r.X + Tema.S(10), son = r.Right - Tema.S(10);
            if (s.Onay)
            {
                var k = new RectangleF(x, r.Y + (r.Height - Tema.S(16)) / 2f, Tema.S(16), Tema.S(16)); bool on = s.Sayfa.Onayli;
                Tema.Doldur(g, k, Tema.S(3), on ? Renk.Mavi : Renk.Yuzey, on ? Renk.Mavi : Renk.AlanKenar);
                if (on) Tema.Ikon(g, Ik.Tik, k, 12, Color.White, 2f);
            }
            else Tema.Ikon(g, s.Ikon, new RectangleF(x, r.Y, Tema.S(16), r.Height), 15, s.Renk_);
            x += Tema.S(26);
            if (s.Eylem != "") { var ey = EylemYeri(s, b, Gen); Tema.YaziCiz(g, s.Eylem, Tema.YaziKalin(Tema.Pt.Govde), Renk.Vurgu, ey, StringAlignment.Center); son = ey.Left - Tema.S(8); }
            float sw = s.Sag == "" ? 0 : Math.Min((son - x) * .34f, Tema.Olc(g, s.Sag, fi) + 4);
            if (sw > 0) { Tema.YaziCiz(g, s.Sag, fi, Renk.Yazi2, new RectangleF(son - sw, r.Y, sw, r.Height), StringAlignment.Far); son -= sw + Tema.S(12); }
            float w = son - x, aw = s.Ad == "" ? 0 : Math.Min(w * .58f, Tema.Olc(g, s.Ad, Tema.YaziKalin(Tema.Pt.Govde)) + Tema.S(12));
            if (aw > 0) Tema.YaziCiz(g, s.Ad, Tema.YaziKalin(Tema.Pt.Govde), Renk.Yazi, new RectangleF(x, r.Y, aw - Tema.S(8), r.Height));
            Tema.YaziCiz(g, s.Bilgi, fg, s.Ad == "" ? Renk.Yazi : Renk.Yazi2, new RectangleF(x + aw, r.Y, w - aw, r.Height));
        }
    }
}
