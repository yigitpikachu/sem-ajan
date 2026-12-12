using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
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
    /// <summary>Ek özellikler (panel): yazıcı kuyruğu, toplantı modu, bekleyen/tekrarlayan duyurular, sabah kartı, akşam bakımı, gece yedeği.</summary>
    public partial class AnaForm
    {
        static readonly CultureInfo Tr = new CultureInfo("tr-TR");

        // ------------------------------------------------------------------ Yazıcı: tüm bilgisayarlarda kuyruğu temizle
        void KuyruklariTemizle()
        {
            if (!Yetki()) return;
            var h = AcikHedefler(true);
            if (h.Count == 0) { Tost("Açık bilgisayar yok."); return; }
            if (MK.Sor(this, "Yazıcı kuyruğunu temizle", h.Count + " açık bilgisayarda yazdırma kuyruğundaki takılı işler silinir ve yazdırma hizmeti yeniden başlatılır. Basılmayı bekleyen belgeler de silinir.", "Temizle") != true) return;
            if (!SurenIslem("Kuyruk")) return;
            Uygula("Yazıcı kuyruğunu temizle", h, p => new Mesaj("YAZICI_ONAR"), 15000, bitti: () => SurenBitti("Kuyruk"));
        }

        // ------------------------------------------------------------------ Toplantı / etkinlik modu
        // Tek anahtar ve bitiş saati: bütün bilgisayarlarda otomatik kapanma, gelen dosya kartları ve duyurular bekler;
        // bitiş saatinde bilgisayarlar kendiliğinden normale döner. O an kapalı olanlara açılınca uygulanır.
        Buton toplantiBtn;

        DateTime? ToplantiBitisi { get { DateTime b; return ayarlar.ToplantiBitis != "" && DateTime.TryParse(ayarlar.ToplantiBitis, null, DateTimeStyles.RoundtripKind, out b) ? b : (DateTime?)null; } }
        bool ToplantiAcik => ToplantiBitisi is DateTime b && b > DateTime.Now;
        string ToplantiSaati => ToplantiBitisi?.ToString("HH:mm") ?? "";

        void ToplantiDugmesiKur(Control bas)
        {
            toplantiBtn = new Buton("Toplantı modu", Ik.Duraklat, ButonTuru.Sade) { Anchor = AnchorStyles.Top | AnchorStyles.Right };
            toplantiBtn.Click += (s, e) => Guvenli(ToplantiDegistir);
            islemIpucu.SetToolTip(toplantiBtn, "Otomatik kapanma, duyurular ve gelen dosya kartları bitiş saatine kadar bekler");
            bas.Controls.Add(toplantiBtn);
            ToplantiGoster();
        }

        void ToplantiGoster()
        {
            if (toplantiBtn == null) return;
            bool a = ToplantiAcik;
            toplantiBtn.Text = a ? "Toplantı · " + ToplantiSaati + "'e kadar" : "Toplantı modu";
            toplantiBtn.Tur = a ? ButonTuru.Birincil : ButonTuru.Sade;
            toplantiBtn.BoyutAyarla(); toplantiBtn.Invalidate();
            UstDugmeleriDiz();
        }

        void ToplantiDegistir()
        {
            if (!Yetki()) return;
            if (ToplantiAcik)
            {
                if (MK.Sor(this, "Toplantı modunu bitir", "Toplantı modu " + ToplantiSaati + "'e kadar açık. Şimdi bitirilsin mi? Bekleyen duyurular ve dosya bildirimleri ekranlara gelir, otomatik kapanma normale döner.", "Bitir") != true) return;
                ToplantiAyarla(null);
                return;
            }
            var simdi = DateTime.Now;
            int s = MK.Secim(this, "Toplantı / etkinlik modu",
                "Seçilen saate kadar bütün bilgisayarlarda otomatik kapanma bekler, duyurular ve gelen dosya kartları ekrana gelmez (dosyalar Sem Dosyalar'a konur, sonra tek bildirim çıkar). Saat dolunca kendiliğinden biter.",
                ("1 saat", simdi.AddHours(1).ToString("HH:mm") + "'e kadar", Ik.Saat),
                ("2 saat", simdi.AddHours(2).ToString("HH:mm") + "'e kadar", Ik.Saat),
                ("3 saat", simdi.AddHours(3).ToString("HH:mm") + "'e kadar", Ik.Saat),
                ("Saat yaz…", "Bitiş saatini kendiniz girin", Ik.Takvim));
            if (s < 0) return;
            DateTime bitis;
            if (s < 3) bitis = simdi.AddHours(s + 1);
            else
            {
                var t = Diyalog.Metin(this, "Toplantı bitiş saati", "Bitiş saati (ör. 17:30). Bugün içinde olmalı.", simdi.AddHours(2).ToString("HH:mm"));
                TimeSpan ts;
                if (t == null) return;
                if (!TimeSpan.TryParse(t.Trim().Replace('.', ':'), out ts) || simdi.Date + ts <= simdi.AddMinutes(5)) { MK.Bilgi(this, "Geçersiz saat", "Şu andan en az 5 dakika sonrası için bugün içinde bir saat yazın (ör. 17:30).", true); return; }
                bitis = simdi.Date + ts;
            }
            ToplantiAyarla(bitis);
        }

        /// <summary>Toplantı modunu açar (bitis) ya da kapatır (null); açık bilgisayarlara hemen, kapalılara açılınca gönderilir.</summary>
        void ToplantiAyarla(DateTime? bitis)
        {
            ayarlar.ToplantiBitis = bitis?.ToString("o") ?? ""; ayarlar.Yaz();
            ToplantiGoster(); ListeyiCiz();
            var h = AcikHedefler(true);
            var deger = ayarlar.ToplantiBitis;
            Kaydet(bitis != null ? "Toplantı modu açıldı: " + bitis.Value.ToString("HH:mm") + "'e kadar" : "Toplantı modu kapatıldı", 1);
            if (h.Count == 0) { Tost("Açık bilgisayar yok; bilgisayarlar açılınca uygulanacak."); return; }
            Uygula(bitis != null ? "Toplantı modu (" + bitis.Value.ToString("HH:mm") + "'e kadar)" : "Toplantı modu kapatıldı", h, p => new Mesaj("TOPLANTI") { ["bitis"] = deger });
        }

        /// <summary>Yenile'de her açık bilgisayar için (iş parçacığında): toplantı modu ve bekleyen duyurular eşitlenir.</summary>
        void EkDurumIsle(Pc p, Mesaj d)
        {
            if (d.Alan.ContainsKey("ek"))
            {
                // Toplantı modu: panelin istediği ile bilgisayardaki farklıysa gönderilir (açılan ya da erken kapatılan)
                var istenen = ToplantiAcik ? ayarlar.ToplantiBitis : "";
                var bilgisayarda = d["toplanti"];
                bool farkli = istenen == "" ? bilgisayarda != "" : !(DateTime.TryParse(bilgisayarda, null, DateTimeStyles.RoundtripKind, out var bb) && Math.Abs((bb - ToplantiBitisi.Value).TotalSeconds) < 2);
                if (farkli)
                    try { var c = Baglanti.Gonder(p.Ip, new Mesaj("TOPLANTI") { ["bitis"] = istenen }, 4000); if (c.Tamam) Kaydet(p.Baslik + ": " + c["aciklama"], 1); } catch { }
            }
            try { BekleyenDuyurulariGonder(p, d); } catch { }
        }

        /// <summary>Dakikada bir: toplantı bitişi, sabah kartı, akşam bakımı, tekrarlayan duyurular, gece yedeği. Hafif: yalnız saat karşılaştırır.</summary>
        System.Windows.Forms.Timer ozZaman;
        void OzellikZamaniKur()
        {
            ozZaman = new System.Windows.Forms.Timer { Interval = 60 * 1000 };
            ozZaman.Tick += (s, e) => Guvenli(OzellikTik);
            ozZaman.Start();
        }

        void OzellikTik()
        {
            var simdi = DateTime.Now;
            if (ayarlar.ToplantiBitis != "" && !ToplantiAcik)
            {
                ayarlar.ToplantiBitis = ""; ayarlar.Yaz();
                Kaydet("Toplantı modu bitti, bilgisayarlar normale döndü", 1);
                Tost("Toplantı modu bitti.");
                ToplantiGoster(); ListeyiCiz();
            }
            try { SabahKartiZamani(simdi); } catch (Exception ex) { PanelKaydi("sabah kartı: " + ex.Message); }
            try { BakimZamani(simdi); } catch (Exception ex) { PanelKaydi("akşam bakımı: " + ex.Message); }
            try { TekrarlayanDuyurular(simdi); } catch (Exception ex) { PanelKaydi("tekrarlayan duyuru: " + ex.Message); }
            try { YedekZamani(simdi); } catch (Exception ex) { PanelKaydi("gece yedeği: " + ex.Message); }
        }

        // Sonraki adımlarda doldurulur
        void SabahKarti(bool elle) { }
        void SabahKartiZamani(DateTime simdi) { }
        void BakimZamani(DateTime simdi) { }
        void YedekZamani(DateTime simdi) { }

        // ------------------------------------------------------------------ Bekleyen duyurular (kapalı bilgisayarlara açılınca)
        string DuyuruGecerlilikMetni => ayarlar.DuyuruGecerlilikSaat % 24 == 0 ? (ayarlar.DuyuruGecerlilikSaat / 24) + " gün" : ayarlar.DuyuruGecerlilikSaat + " saat";
        readonly HashSet<string> duyuruYolda = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Gönderilirken kapalı olan bilgisayar açıldı: süresi geçmemiş, ona ulaşmamış duyurular gönderilir (Yenile iş parçacığında).</summary>
        void BekleyenDuyurulariGonder(Pc p, Mesaj d)
        {
            if (!ayarlar.Duyurular) return;
            var sinir = DateTime.Now.AddHours(-ayarlar.DuyuruGecerlilikSaat);
            var bekleyen = DuyuruGecmisi.Liste.Where(k => k.Zaman >= sinir && k.Hedef.Contains(p.Ad, StringComparer.OrdinalIgnoreCase) && !k.Ulasan.Contains(p.Ad, StringComparer.OrdinalIgnoreCase)).OrderBy(k => k.Zaman).ToList();
            foreach (var k in bekleyen)
            {
                var anahtar = p.Ad + "|" + k.Id;
                lock (duyuruYolda) if (!duyuruYolda.Add(anahtar)) continue;
                try
                {
                    var x = new Mesaj("DUYURU"); x["baslik"] = k.Baslik; x["metin"] = k.Metin; x["id"] = k.Id;
                    var c = Baglanti.Gonder(p.Ip, x, 8000);
                    if (c.Tamam)
                    {
                        DuyuruGecmisi.Ulasti(k.Id, p.Ad);
                        Kaydet(p.Baslik + ": bekleyen duyuru gönderildi (" + k.Zaman.ToString("HH:mm") + ", " + (k.Baslik == "" ? "Duyuru" : k.Baslik) + ")" + (c["bekliyor"] == "1" ? ", oturum açılınca görünecek" : ""), 1);
                        try { BeginInvoke((Action)(() => { if (sayfaDuyuru.Visible) DuyurulariCiz(); })); } catch { }
                    }
                }
                catch { }
                finally { lock (duyuruYolda) duyuruYolda.Remove(anahtar); }
            }
        }

        // ------------------------------------------------------------------ Tekrarlayan duyurular (haftalık gün/saat, bitiş tarihine kadar)
        class Tekrar { public string Id = Guid.NewGuid().ToString("N").Substring(0, 8), Baslik = "", Metin = "", Saat = "09:00", Bitis = "", Son = ""; public int Gun = 1; }
        static string TekrarDosya => Path.Combine(Depo.Klasor, "duyuru_tekrar.txt");

        static List<Tekrar> TekrarOku() =>
            Depo.GuvenliOku(TekrarDosya).Select(x => x.Split('\t').Select(Uri.UnescapeDataString).ToArray()).Where(a => a.Length >= 7)
                .Select(a => new Tekrar { Id = a[0], Gun = int.TryParse(a[1], out var g) ? g : 1, Saat = a[2], Bitis = a[3], Baslik = a[4], Metin = a[5], Son = a[6] }).ToList();

        static void TekrarYaz(List<Tekrar> l)
        {
            try { Depo.GuvenliYaz(TekrarDosya, l.Select(t => string.Join("\t", new[] { t.Id, t.Gun.ToString(), t.Saat, t.Bitis, t.Baslik, t.Metin, t.Son }.Select(Uri.EscapeDataString)))); } catch { }
        }

        static string TekrarMetni(Tekrar t) => "Her " + AjanAyar.GunAd[t.Gun] + " " + t.Saat + (t.Bitis != "" ? " · " + DateTime.ParseExact(t.Bitis, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("d MMM yyyy", Tr) + "'e kadar" : "");

        /// <summary>Zamanı gelen tekrarlayan duyuruyu gönderir (saatinden sonraki 3 saat içinde, günde bir kez). Kapalı olanlara açılınca.</summary>
        void TekrarlayanDuyurular(DateTime simdi)
        {
            var l = TekrarOku(); if (l.Count == 0) return;
            var bugun = simdi.ToString("yyyy-MM-dd"); bool degisti = false;
            foreach (var t in l)
            {
                TimeSpan ts;
                if (t.Son == bugun || t.Gun != (int)simdi.DayOfWeek || !TimeSpan.TryParse(t.Saat, out ts)) continue;
                if (t.Bitis != "" && string.CompareOrdinal(bugun, t.Bitis) > 0) continue;
                if (simdi < simdi.Date + ts || simdi > simdi.Date + ts + TimeSpan.FromHours(3)) continue;
                t.Son = bugun; degisti = true;
                var h = AcikHedefler(true).Where(p => !BuPc(p)).ToList();
                List<Pc> kapali; lock (pcKilit) kapali = pcler.Where(p => !p.Acik && !BuPc(p)).ToList();
                var k = new DuyuruKaydi { Baslik = t.Baslik, Metin = t.Metin, Hedef = h.Concat(kapali).Select(p => p.Ad).ToList() };
                if (ayarlar.Duyurular) DuyuruGecmisi.Ekle(k);
                Kaydet("Tekrarlayan duyuru: " + (t.Baslik == "" ? "Duyuru" : t.Baslik) + " (" + TekrarMetni(t) + ")", 0);
                HedefKaydet(h, kapali);
                if (h.Count == 0) Kaydet("Tekrarlayan duyuru: açık bilgisayar yok, açılınca gönderilecek", 0);
                else DuyuruYolla(k, h);
            }
            // Süresi dolanlar listeden kalkar
            var kalan = l.Where(t => t.Bitis == "" || string.CompareOrdinal(bugun, t.Bitis) <= 0).ToList();
            if (kalan.Count < l.Count) { Kaydet((l.Count - kalan.Count) + " tekrarlayan duyurunun süresi doldu, kaldırıldı", 0); degisti = true; }
            if (degisti) TekrarYaz(kalan);
        }

        void TekrarlayanDuyuruYonet()
        {
            if (!Yetki()) return;
            using (var f = new ModernForm("Tekrarlayan duyurular", 560, 520))
            {
                var liste = new SatirListesi();
                int g = f.Icerik.Width;
                liste.Kutu.SetBounds(0, 0, g, f.Icerik.Height - Tema.S(56));
                liste.Kutu.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
                f.Icerik.Controls.Add(liste.Kutu);
                Action ciz = null;
                ciz = () =>
                {
                    var l = TekrarOku();
                    liste.Temizle();
                    liste.Metin("Seçilen gün ve saatte bütün bilgisayarlara gönderilir. Kapalı olanlara açılınca (" + DuyuruGecerlilikMetni + " içinde). Silmek için satıra tıklayın.", Renk.Yazi2, 9f, false, 40);
                    if (l.Count == 0) liste.Metin("Henüz tekrarlayan duyuru yok.", Renk.Yazi3);
                    foreach (var t in l)
                    {
                        var tt = t;
                        liste.Ikili((t.Baslik == "" ? "Duyuru" : t.Baslik) + ": " + t.Metin, TekrarMetni(t) + (t.Son != "" ? " · son " + DateTime.ParseExact(t.Son, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("d MMM", Tr) : ""), null, () =>
                        {
                            if (MK.Sor(f, "Tekrarlayan duyuruyu sil", "\"" + tt.Metin + "\" (" + TekrarMetni(tt) + ") silinsin mi?", "Sil", true) != true) return;
                            TekrarYaz(TekrarOku().Where(x => x.Id != tt.Id).ToList());
                            Kaydet("Tekrarlayan duyuru silindi: " + TekrarMetni(tt), 0);
                            ciz();
                        });
                    }
                    liste.Bitir();
                };
                var ekle = Diyalog.AltDugmeler(f, "Yeni ekle", ButonTuru.Birincil, Ik.Ekle);
                ekle.Click += (s, e) =>
                {
                    using (var y = new DuyuruYazForm(0, "Her hafta seçeceğiniz gün ve saatte gönderilir."))
                    {
                        if (y.ShowDialog(f) != DialogResult.OK) return;
                        int gun = MK.Secim(f, "Hangi gün?", "Duyuru her hafta bu gün gönderilir.",
                            Enumerable.Range(1, 6).Concat(new[] { 0 }).Select(i => (AjanAyar.GunAd[i], "", Ik.Takvim)).ToArray());
                        if (gun < 0) return;
                        gun = gun == 6 ? 0 : gun + 1;
                        var saat = Diyalog.Metin(f, "Saat", "Gönderilecek saat (ör. 08:45).", "08:45");
                        TimeSpan ts;
                        if (saat == null) return;
                        if (!TimeSpan.TryParse(saat.Trim().Replace('.', ':'), out ts) || ts.TotalHours >= 24) { MK.Bilgi(f, "Geçersiz saat", "Saati 08:45 biçiminde yazın.", true); return; }
                        var bitis = Diyalog.Metin(f, "Ne zamana kadar?", "Son gönderim tarihi (gg.aa.yyyy). Boş bırakırsanız siz silene kadar sürer.", DateTime.Today.AddMonths(3).ToString("dd.MM.yyyy"));
                        if (bitis == null) return;
                        DateTime bt = DateTime.MinValue;
                        if (bitis.Trim() != "" && !DateTime.TryParseExact(bitis.Trim(), new[] { "dd.MM.yyyy", "d.M.yyyy" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out bt)) { MK.Bilgi(f, "Geçersiz tarih", "Tarihi 31.05.2027 biçiminde yazın.", true); return; }
                        var t = new Tekrar { Baslik = y.Baslik, Metin = y.Metin, Gun = gun, Saat = ts.ToString(@"hh\:mm"), Bitis = bitis.Trim() == "" ? "" : bt.ToString("yyyy-MM-dd") };
                        // Bugün ve saati geçmişse bugün gönderilmez
                        if (t.Gun == (int)DateTime.Now.DayOfWeek && DateTime.Now.TimeOfDay > ts) t.Son = DateTime.Today.ToString("yyyy-MM-dd");
                        var l = TekrarOku(); l.Add(t); TekrarYaz(l);
                        Kaydet("Tekrarlayan duyuru eklendi: " + TekrarMetni(t), 1);
                        ciz();
                    }
                };
                f.Shown += (s, e) => ciz();
                f.ShowDialog(this);
            }
        }
    }
}
