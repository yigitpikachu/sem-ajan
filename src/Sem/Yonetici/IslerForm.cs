// "Yapılacaklar": işleri ekleme, düzeltme, silme ve yapıldı işaretleme; masaüstü kartını açıp kapama.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.Mantik;

namespace Sem.Yonetici
{
    class IslerForm : ModernForm
    {
        readonly TabloKutusu tablo = new TabloKutusu("Yapılacaklar", ("İş", .31f), ("Son gün", .16f), ("Tekrar", .13f), ("Durum", .17f), ("Kart", .23f));
        readonly Anahtar kart = new Anahtar("Masaüstünde hatırlatıcı kartı göster", "Bu bilgisayarda bütün işler görünür. Öbürlerine işi düzenlerken siz seçersiniz.");
        readonly Buton ekle, duzenle, sil, yapildi;
        static readonly CultureInfo Tr = new CultureInfo("tr-TR");

        readonly List<(string Ad, string Baslik)> pcler;

        /// <summary>pcler: işin kartında görünebileceği öbür bilgisayarlar.</summary>
        public IslerForm(List<(string Ad, string Baslik)> pcler = null) : base("Yapılacaklar", 720, 480)
        {
            this.pcler = pcler ?? new List<(string, string)>();
            SabitBoyut = true;
            ekle = new Buton("İş ekle", Ik.Ekle, ButonTuru.Birincil);
            duzenle = new Buton("Düzenle", Ik.Duzenle, ButonTuru.Ikincil);
            sil = new Buton("Sil", Ik.Sil, ButonTuru.Ikincil);
            yapildi = new Buton("Yapıldı", Ik.Tik, ButonTuru.Ikincil);
            var l = tablo.Liste; l.BosIkon = Ik.Takvim; l.BosBaslik = "Henüz iş yok"; l.BosAlt = "\"İş ekle\" ile adını, son gününü ve kaç gün önce hatırlatılacağını yazın.";
            Icerik.Controls.AddRange(new Control[] { tablo, kart, ekle, duzenle, sil, yapildi });
            Icerik.Layout += (s, e) => Diz();
            kart.Acik = IslerDeposu.Kart().Acik;
            kart.Degisti += (s, e) => { var k = IslerDeposu.Kart(); IslerDeposu.KartYaz(kart.Acik, k.X, k.Y, k.Genis); if (kart.Acik && !IslerDeposu.Var) IslerDeposu.Yaz(new IsKaydi[0]); };
            l.SelectedIndexChanged += (s, e) => Dugmeler();
            l.DoubleClick += (s, e) => Duzenle();
            ekle.Click += (s, e) => { var k = IsDuzenleForm.Sor(this, null, this.pcler); if (k != null) Degistir(x => x.Add(k)); };
            duzenle.Click += (s, e) => Duzenle();
            sil.Click += (s, e) => { var k = Secili; if (k != null && MesajKutusu.Sor(this, "İş silinsin mi?", k.Ad, "Sil", true) == true) Degistir(x => x.RemoveAll(y => y.Id == k.Id)); };
            yapildi.Click += (s, e) => { var k = Secili; if (k != null) Degistir(x => { var y = x.FirstOrDefault(z => z.Id == k.Id); if (y != null) IsMantik.Yapildi(y, DateTime.Today); }); };
            Listele(); Icerik.PerformLayout();
        }

        IsKaydi Secili => tablo.Secili?.Etiket as IsKaydi;

        /// <summary>Dosya yeniden okunup değiştirilir: kart bu arada bir işi işaretlemiş olabilir.</summary>
        void Degistir(Action<List<IsKaydi>> is_)
        {
            try { IslerDeposu.Degistir(is_); }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException) { MesajKutusu.Bilgi(this, "Kaydedilemedi", "Değişiklik kaydedilemedi, yeniden deneyin. " + e.Message, true); }
            Listele();
        }

        void Duzenle()
        {
            var k = Secili; if (k == null) return;
            var yeni = IsDuzenleForm.Sor(this, k, pcler); if (yeni == null) return;
            Degistir(x => { int i = x.FindIndex(y => y.Id == k.Id); if (i >= 0) x[i] = yeni; else x.Add(yeni); });
        }

        void Listele()
        {
            var bugun = DateTime.Today;
            tablo.Doldur(IslerDeposu.Oku().Select(k => (k, s: IsMantik.Sonraki(k))).OrderBy(x => x.s ?? DateTime.MaxValue).Select(x =>
            {
                var k = x.k;
                var durum = x.s == null ? new Hucre("Yapıldı", Renk.Yazi2) : new Hucre(IsMantik.Kalan(x.s.Value, bugun), x.s < bugun ? Renk.HataKoyu : (x.s.Value - bugun).TotalDays <= k.UyariGun ? Renk.TuruncuKoyu : Renk.Yazi2);
                return new TabloSatiri(k, k.Ad, new Hucre(x.s?.ToString("d MMM yyyy", Tr) ?? ""), new Hucre(k.Tekrar == "aylik" ? "Aylık" : k.Tekrar == "yillik" ? "Yıllık" : "Tek sefer"), durum, new Hucre(Yer(k), Renk.Yazi2)) { Soluk = x.s == null };
            }).ToList());
            Dugmeler();
        }

        string Yer(IsKaydi k)
        {
            var l = k.Pcler.Select(a => pcler.Where(p => p.Ad.Equals(a, StringComparison.OrdinalIgnoreCase)).Select(p => p.Baslik).FirstOrDefault() ?? a).ToList();
            return l.Count == 0 ? "Yalnız burada" : l.Count == 1 ? "Burada, " + l[0] : "Burada ve " + l.Count + " yerde";
        }

        void Dugmeler()
        {
            var k = Secili; duzenle.Enabled = sil.Enabled = k != null; yapildi.Enabled = k != null && IsMantik.Sonraki(k) != null;
        }

        void Diz()
        {
            if (yapildi == null) return;
            int g = Icerik.Width, h = Icerik.Height;
            kart.SetBounds(0, h - kart.Height, g, kart.Height);
            int y = kart.Top - ekle.Height - Tema.S(10);
            ekle.Location = new Point(g - ekle.Width, y);
            yapildi.Location = new Point(0, y); duzenle.Location = new Point(yapildi.Right + Tema.S(8), y); sil.Location = new Point(duzenle.Right + Tema.S(8), y);
            tablo.SetBounds(0, 0, g, y - Tema.S(10));
        }

        internal void OnizlemeSec(int i) { tablo.Liste.SelectedIndex = i; Dugmeler(); }
    }

    class IsDuzenleForm : ModernForm
    {
        readonly FormAlan ad, tarih, uyari; readonly Segmentli tekrar;
        readonly HapSecici yerler; readonly List<(string Ad, string Baslik)> pcler;
        IsKaydi sonuc;

        public static IsKaydi Sor(IWin32Window sahip, IsKaydi eski, List<(string Ad, string Baslik)> pcler)
        {
            using (var f = new IsDuzenleForm(eski, pcler)) { f.ShowDialog(sahip); return f.sonuc; }
        }

        public IsDuzenleForm(IsKaydi eski, List<(string Ad, string Baslik)> pcler = null) : base(eski == null ? "İş ekle" : "İşi düzenle", 420, 390)
        {
            SabitBoyut = true;
            ad = new FormAlan(Icerik, "İşin adı", eski?.Ad ?? "", "ör. SGK bildirgesi", 0, 0, Icerik.Width);
            var e1 = Yazi.Etiket("Tekrar", Tema.Pt.Ikincil, true, Renk.Yazi2); e1.Location = new Point(0, ad.Son);
            tekrar = new Segmentli(("Aylık", ""), ("Yıllık", ""), ("Tek sefer", "")) { Location = new Point(0, ad.Son + Tema.S(20)) };
            tekrar.Secili = eski?.Tekrar == "yillik" ? 1 : eski?.Tekrar == "tek" ? 2 : 0;
            Icerik.Controls.AddRange(new Control[] { e1, tekrar });
            int y = tekrar.Bottom + Tema.S(14), yari = (Icerik.Width - Tema.S(12)) / 2;
            tarih = new FormAlan(Icerik, "Son gün", (eski?.Tarih ?? DateTime.Today).ToString("dd.MM.yyyy", CultureInfo.InvariantCulture), "gg.aa.yyyy", 0, y, yari, "Tekrar eden işte ilk son gün");
            uyari = new FormAlan(Icerik, "Kaç gün önce hatırlatılsın", (eski?.UyariGun ?? 3).ToString(), "3", yari + Tema.S(12), y, yari);
            // Seçilmiş ama listeden çıkmış bilgisayar da görünür ki seçimi kaldırılabilsin
            this.pcler = (pcler ?? new List<(string, string)>()).ToList();
            foreach (var a in eski?.Pcler ?? new List<string>()) if (!this.pcler.Any(p => p.Ad.Equals(a, StringComparison.OrdinalIgnoreCase))) this.pcler.Add((a, a));
            if (this.pcler.Count > 0)
            {
                var e2 = Yazi.Etiket("Bu iş başka hangi bilgisayarların masaüstünde görünsün", Tema.Pt.Ikincil, true, Renk.Yazi2); e2.Location = new Point(0, uyari.Son + Tema.S(6));
                yerler = new HapSecici(true, this.pcler.Select(p => (p.Baslik, Color.Empty)).ToArray()) { Location = new Point(0, e2.Top + Tema.S(22)), Width = Icerik.Width, AccessibleName = "Görüneceği bilgisayarlar" };
                for (int i = 0; i < this.pcler.Count; i++) if (eski != null && eski.Pcler.Contains(this.pcler[i].Ad, StringComparer.OrdinalIgnoreCase)) yerler.Secililer.Add(i);
                Icerik.Controls.AddRange(new Control[] { e2, yerler });
                Height += Tema.S(8) + yerler.Height;
            }
            var tamam = Diyalog.AltDugmeler(this, "Kaydet");
            tamam.Click += (s, e) => Kaydet(eski);
            foreach (var a in new[] { ad, tarih, uyari }) a.Kutu.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Kaydet(eski); } };
            Shown += (s, e) => ad.Kutu.Focus();
        }

        void Kaydet(IsKaydi eski)
        {
            if (ad.Metin == "") { ad.Hata("Adını yazın"); return; }
            var t = SaatTarih.Tarih(tarih.Metin); if (t == null) { tarih.Hata("Tarih gg.aa.yyyy olmalı"); return; }
            int u; if (!int.TryParse(uyari.Metin, out u) || u < 0 || u > 365) { uyari.Hata("0 ile 365 arasında"); return; }
            var gun = DateTime.ParseExact(t, "dd.MM.yyyy", CultureInfo.InvariantCulture);
            var tur = tekrar.Secili == 1 ? "yillik" : tekrar.Secili == 2 ? "tek" : "aylik";
            // Gün ya da tekrar değiştiyse eski "yapıldı" işareti geçersizdir
            var yapilan = eski != null && eski.Tarih == gun && eski.Tekrar == tur ? eski.Yapilan : DateTime.MinValue;
            sonuc = new IsKaydi { Id = eski?.Id ?? Guid.NewGuid().ToString("N"), Ad = ad.Metin, Tarih = gun, Tekrar = tur, UyariGun = u, Yapilan = yapilan, Pcler = yerler == null ? new List<string>() : yerler.Secililer.OrderBy(i => i).Select(i => pcler[i].Ad).ToList() };
            Close();
        }
    }
}
