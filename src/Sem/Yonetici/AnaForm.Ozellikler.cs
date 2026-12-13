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
            ToplantiYazisi();
            UstDugmeleriDiz();
        }

        bool toplantiDar;
        /// <summary>Toplantı düğmesinin yazısı ve rengi; dar pencerede yalnız ikon (ipucu yine açıklar).</summary>
        void ToplantiYazisi()
        {
            bool a = ToplantiAcik;
            toplantiBtn.Text = toplantiDar ? "" : a ? "Toplantı · " + ToplantiSaati + "'e kadar" : "Toplantı modu";
            toplantiBtn.Tur = a ? ButonTuru.Birincil : ButonTuru.Sade;
            toplantiBtn.BoyutAyarla(); toplantiBtn.Invalidate();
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
                if (!Diyalog.SaatCoz(t, out ts) || simdi.Date + ts <= simdi.AddMinutes(5)) { MK.Bilgi(this, "Geçersiz saat", "Şu andan en az 5 dakika sonrası için bugün içinde bir saat yazın (ör. 17:30).", true); return; }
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

        // ------------------------------------------------------------------ Bekleyen duyurular (kapalı bilgisayarlara açılınca)
        string DuyuruGecerlilikMetni => ayarlar.DuyuruGecerlilikSaat % 24 == 0 ? (ayarlar.DuyuruGecerlilikSaat / 24) + " gün" : ayarlar.DuyuruGecerlilikSaat + " saat";
        readonly HashSet<string> duyuruYolda = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, DateTime> duyuruDeneme = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Gönderilirken kapalı olan bilgisayar açıldı: süresi geçmemiş, ona ulaşmamış duyurular gönderilir (Yenile iş parçacığında).</summary>
        void BekleyenDuyurulariGonder(Pc p, Mesaj d)
        {
            if (!ayarlar.Duyurular) return;
            var sinir = DateTime.Now.AddHours(-ayarlar.DuyuruGecerlilikSaat);
            // Az önce gönderilenler (cevabı beklenen) karışmasın: en az 2 dakikalık duyurular
            var yeni = DateTime.Now.AddMinutes(-2);
            var bekleyen = DuyuruGecmisi.Liste.Where(k => k.Zaman >= sinir && k.Zaman <= yeni && k.Hedef.Contains(p.Ad, StringComparer.OrdinalIgnoreCase) && !k.Ulasan.Contains(p.Ad, StringComparer.OrdinalIgnoreCase)).OrderBy(k => k.Zaman).ToList();
            foreach (var k in bekleyen)
            {
                var anahtar = p.Ad + "|" + k.Id;
                lock (duyuruYolda)
                {
                    // Gönderilemeyen bilgisayar her taramada değil, 5 dakikada bir yeniden denenir
                    if (duyuruDeneme.TryGetValue(anahtar, out var son) && (DateTime.Now - son).TotalMinutes < 5) continue;
                    if (!duyuruYolda.Add(anahtar)) continue;
                    duyuruDeneme[anahtar] = DateTime.Now;
                }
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
                if (t.Son == bugun || t.Gun != (int)simdi.DayOfWeek || !Diyalog.SaatCoz(t.Saat, out ts)) continue;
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
            using (var f = TekrarFormu(TekrarOku, out var ciz))
            {
                f.Shown += (s, e) => ciz();
                f.ShowDialog(this);
            }
        }

        /// <summary>Tekrarlayan duyurular penceresi (oku: liste kaynağı; önizlemede sahte). ciz: listeyi doldurur (pencere açılınca).</summary>
        ModernForm TekrarFormu(Func<List<Tekrar>> oku, out Action cizDis)
        {
            var f = new ModernForm("Tekrarlayan duyurular", 560, 520);
            {
                var liste = new SatirListesi();
                int g = f.Icerik.Width;
                liste.Kutu.SetBounds(0, 0, g, f.Icerik.Height - Tema.S(56));
                liste.Kutu.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
                f.Icerik.Controls.Add(liste.Kutu);
                Action ciz = null;
                ciz = () =>
                {
                    var l = oku();
                    liste.Temizle();
                    liste.Metin("Seçilen gün ve saatte bütün bilgisayarlara gönderilir. Kapalı olanlara açılınca (" + DuyuruGecerlilikMetni + " içinde). Silmek için satıra tıklayın.", Renk.Yazi2, 9f, false, 40);
                    if (l.Count == 0) liste.Metin("Henüz tekrarlayan duyuru yok.", Renk.Yazi3);
                    foreach (var t in l)
                    {
                        var tt = t;
                        liste.Oge(t.Baslik == "" ? "Duyuru" : t.Baslik, t.Metin, TekrarMetni(t) + (t.Son != "" ? " · son " + DateTime.ParseExact(t.Son, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("d MMM", Tr) : ""), Ik.Sil, () =>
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
                        if (!Diyalog.SaatCoz(saat, out ts)) { MK.Bilgi(f, "Geçersiz saat", "Saati 08:45 biçiminde yazın.", true); return; }
                        var bitis = Diyalog.Metin(f, "Ne zamana kadar?", "Son gönderim tarihi (gg.aa.yyyy). Boş bırakırsanız siz silene kadar sürer.", DateTime.Today.AddMonths(3).ToString("dd.MM.yyyy"));
                        if (bitis == null) return;
                        DateTime bt = DateTime.MinValue;
                        if (bitis.Trim() != "" && !DateTime.TryParseExact(Arayuz.SaatTarih.Tarih(bitis) ?? "", "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out bt)) { MK.Bilgi(f, "Geçersiz tarih", "Tarihi 31.05.2027 biçiminde yazın.", true); return; }
                        var t = new Tekrar { Baslik = y.Baslik, Metin = y.Metin, Gun = gun, Saat = ts.ToString(@"hh\:mm"), Bitis = bitis.Trim() == "" ? "" : bt.ToString("yyyy-MM-dd") };
                        // Bugün ve saati geçmişse bugün gönderilmez
                        if (t.Gun == (int)DateTime.Now.DayOfWeek && DateTime.Now.TimeOfDay > ts) t.Son = DateTime.Today.ToString("yyyy-MM-dd");
                        var l = TekrarOku(); l.Add(t); TekrarYaz(l);
                        Kaydet("Tekrarlayan duyuru eklendi: " + TekrarMetni(t), 1);
                        ciz();
                    }
                };
                cizDis = ciz;
            }
            return f;
        }

        // ------------------------------------------------------------------ Sabah durum kartı
        // Açık günlerde ayarlanan saatte (varsayılan 09:15) bir kez: açılmayan bilgisayarlar, yazıcı, internet ve son hız testi,
        // bekleyen sağlık sorunları ve sorun bildirimleri, akşam bakımı ve gece yedeği sonucu. Saatin yanındaki menüden her an istenebilir.
        readonly DateTime panelBasladi = DateTime.Now;
        int sabahHazirlaniyor;

        void SabahKartiZamani(DateTime simdi)
        {
            if (!ayarlar.SabahKart || ayarlar.Kapanma[(int)simdi.DayOfWeek] == "") return;
            var bugun = simdi.ToString("yyyy-MM-dd");
            TimeSpan ts;
            if (ayarlar.SabahKartGun == bugun || !Diyalog.SaatCoz(ayarlar.SabahKartSaat, out ts)) return;
            if (simdi < simdi.Date + ts || simdi > simdi.Date + ts + TimeSpan.FromHours(3)) return;
            if ((simdi - panelBasladi).TotalMinutes < 2) return; // önce bilgisayarların durumu bir kez alınsın
            ayarlar.SabahKartGun = bugun; ayarlar.Yaz();
            SabahKarti(false);
        }

        class SabahOzeti { public List<(string Metin, int Tur)> Satirlar = new List<(string, int)>(); public string Kisa = ""; public int Tur; }

        void SabahKarti(bool elle)
        {
            if (Interlocked.Exchange(ref sabahHazirlaniyor, 1) == 1) { if (elle) Tost("Sabah durumu hazırlanıyor…"); return; }
            if (elle) Tost("Sabah durumu hazırlanıyor…");
            List<Pc> h; lock (pcKilit) h = pcler.ToList();
            var a = ayarlar;
            Task.Run(() =>
            {
                try
                {
                    var o = SabahOzetiHazirla(h, a);
                    Kaydet("Sabah durumu: " + o.Kisa, o.Tur);
                    BeginInvoke((Action)(() =>
                    {
                        try { new BildirimForm("Sabah durumu · " + DateTime.Now.ToString("d MMMM dddd", Tr), o.Kisa + "\nAyrıntı için tıklayın", Ik.Gunes, o.Tur == 2 ? Renk.Turuncu : Renk.Yesil, () => Guvenli(() => SabahDetay(o))).Show(); } catch { }
                    }));
                }
                catch (Exception ex) { Kaydet("Sabah durumu hazırlanamadı: " + ex.Message, 2); }
                finally { Interlocked.Exchange(ref sabahHazirlaniyor, 0); }
            });
        }

        SabahOzeti SabahOzetiHazirla(List<Pc> h, YonetimAyar a)
        {
            var o = new SabahOzeti(); var kisa = new List<string>(); bool sorun = false;
            int gun = (int)DateTime.Now.DayOfWeek;
            // Bilgisayarlar: bugün açılması beklenip açılmayanlar (sabah açılma listesinde olmayanlar hariç)
            var acik = h.Where(p => p.Acik).ToList();
            var acilmayan = h.Where(p => !p.Acik && !a.Acilmayan.Contains(p.Ad) && !BuPc(p)).ToList();
            o.Satirlar.Add((acik.Count + "/" + h.Count + " bilgisayar açık", 1));
            if (acilmayan.Count > 0)
            {
                sorun = true;
                o.Satirlar.Add(("Açılmayan: " + string.Join(", ", acilmayan.Select(p => p.Baslik)) + (a.Acilis[gun] != "" ? " (sabah açılma " + a.Acilis[gun] + "; Wake-on-LAN kapalı ya da elektrik kesik olabilir)" : ""), 2));
                kisa.Add(acilmayan.Count + " bilgisayar açılmadı");
            }
            else kisa.Add("bilgisayarlar açık");
            // Yazıcı ve internet: Müdür bilgisayarından
            var yon = Izleme.YoneticiBul(h);
            if (yon == null) o.Satirlar.Add(("Yazıcı ve internet bilgisi için Müdür bilgisayarı açık olmalı", 0));
            else
            {
                var d = yon.SonDurum;
                var yd = d?["yazici_durum"] ?? "";
                try
                {
                    var t = Baglanti.Gonder(yon.Ip, new Mesaj("TONER_DURUM"), 15000);
                    if (!t.Tamam) o.Satirlar.Add(("Yazıcı: " + t["aciklama"], 0));
                    else if (t["ulasti"] != "1") { o.Satirlar.Add(("Yazıcıya ulaşılamıyor (kapalı ya da ağda değil)", 2)); kisa.Add("yazıcıya ulaşılamıyor"); sorun = true; }
                    else
                    {
                        var parca = new List<string> { yd != "" && yd != "ulasilamadi" ? yd : "hazır" };
                        int yz; if (int.TryParse(t["yuzde"], out yz) && yz >= 0) parca.Add("toner %" + yz);
                        if (t["kalan_gun"] != "") parca.Add("toner tahminen " + t["kalan_gun"] + " gün");
                        bool yu = (yd != "" && yd != "ulasilamadi") || t["uyari"] != "";
                        o.Satirlar.Add(("Yazıcı: " + string.Join(", ", parca) + (t["uyari"] != "" ? " · " + t["uyari"] : ""), yu ? 2 : 1));
                        kisa.Add(yu ? "yazıcı: " + (yd != "" && yd != "ulasilamadi" ? yd : t["uyari"]) : "yazıcı hazır");
                        sorun |= yu;
                    }
                }
                catch (Exception ex) { o.Satirlar.Add(("Yazıcı okunamadı: " + ex.Message, 0)); }
                try
                {
                    var k = Baglanti.Gonder(yon.Ip, new Mesaj("INTERNET_KARNE") { ["ay"] = DateTime.Today.ToString("yyyy-MM") }, 15000);
                    var satirlar = Izleme.Satirlar(k.Veri);
                    var kes = satirlar.FirstOrDefault(x => x[0] == "S");
                    var hiz = satirlar.Where(x => x[0] == "H" && x.Length >= 5).OrderByDescending(x => x[1]).FirstOrDefault();
                    DateTime z;
                    if (kes != null && Izleme.Zaman(kes[1], out z)) { o.Satirlar.Add(("İnternet kesik (" + z.ToString("HH:mm") + "'den beri)", 2)); kisa.Add("internet kesik"); sorun = true; }
                    else if (d != null && Izleme.Zaman(d["internet_olcum"], out z) && (DateTime.Now - z).TotalMinutes < 10) { o.Satirlar.Add(("İnternet bağlı", 1)); kisa.Add("internet bağlı"); }
                    else o.Satirlar.Add(("İnternet henüz ölçülmedi", 0));
                    if (hiz != null && Izleme.Zaman(hiz[1], out z))
                        o.Satirlar.Add(("Son hız testi " + z.ToString("d MMM HH:mm", Tr) + ": indirme " + Izleme.Ondalik(Izleme.Ciftle(hiz[2])) + " · yükleme " + Izleme.Ondalik(Izleme.Ciftle(hiz[3])) + " Mbit/sn", 0));
                    var dun = satirlar.Where(x => x[0] == "K" && x.Length >= 4 && x[1].StartsWith(DateTime.Today.AddDays(-1).ToString("yyyy-MM-dd"))).Count();
                    if (dun > 0) o.Satirlar.Add(("Dün " + dun + " internet kesintisi oldu", 2));
                }
                catch (Exception ex) { o.Satirlar.Add(("İnternet bilgisi alınamadı: " + ex.Message, 0)); }
            }
            // Bilgisayar sağlığı ve sorun bildirimleri
            int saglik = SaglikTarama.SorunluSayisi(h);
            if (saglik > 0) { o.Satirlar.Add(("Bilgisayar sağlığı: " + saglik + " bilgisayarda sorun var", 2)); kisa.Add(saglik + " sağlık sorunu"); sorun = true; }
            int bildirim = Izleme.Sorunlar().Count(x => x.Durum != "goruldu");
            if (bildirim > 0) { o.Satirlar.Add(("Öğretmenlerden " + bildirim + " yeni sorun bildirimi", 2)); kisa.Add(bildirim + " sorun bildirimi"); sorun = true; }
            // Akşam bakımı sonuçları (son 3 gün)
            var bakim = h.Where(p => p.SonDurum != null && p.SonDurum["bakim_sonuc"] != "").Select(p => (p, x: p.SonDurum["bakim_sonuc"].Split(new[] { '|' }, 3))).Where(t => t.x.Length == 3 && DateTime.TryParse(t.x[0], out var bz) && (DateTime.Now - bz).TotalDays < 3).ToList();
            if (bakim.Count > 0)
            {
                int hatali = bakim.Count(t => t.x[1] == "h");
                o.Satirlar.Add(("Akşam bakımı: " + bakim.Count + " bilgisayarda yapıldı" + (hatali > 0 ? ", " + hatali + " tanesinde sorun" : ""), hatali > 0 ? 2 : 1));
                foreach (var t in bakim) o.Satirlar.Add(("   " + t.p.Baslik + ": " + t.x[2], t.x[1] == "h" ? 2 : 0));
                if (hatali > 0) { kisa.Add("bakımda " + hatali + " sorun"); sorun = true; }
            }
            else if (a.BakimAcik && a.BakimSon != "" && DateTime.TryParse(a.BakimSon.Split('|')[0], out var bs) && (DateTime.Now - bs).TotalDays < 3)
                o.Satirlar.Add(("Akşam bakımı: " + a.BakimSon.Substring(a.BakimSon.IndexOf('|') + 1), 0));
            // Gece yedeği
            if (a.YedekAcik && a.YedekSon != "")
            {
                var y = a.YedekSon.Split(new[] { '|' }, 3);
                if (y.Length == 3 && DateTime.TryParse(y[0], out var yz) && (DateTime.Now - yz).TotalDays < 3)
                {
                    o.Satirlar.Add(("Gece yedeği (" + yz.ToString("d MMM HH:mm", Tr) + "): " + y[2], y[1] == "h" ? 2 : 1));
                    if (y[1] == "h") { kisa.Add("yedekte sorun"); sorun = true; }
                }
            }
            o.Tur = sorun ? 2 : 1;
            o.Kisa = string.Join(", ", kisa);
            if (o.Kisa != "") o.Kisa = char.ToUpper(o.Kisa[0], Tr) + o.Kisa.Substring(1);
            return o;
        }

        void SabahDetay(SabahOzeti o)
        {
            PaneliAc();
            using (var f = SabahFormu(o)) f.ShowDialog(this);
        }

        /// <summary>Sabah durumu: her satır durum noktasıyla (yeşil iyi, turuncu dikkat, gri bilgi); girintili satırlar ayrıntı.</summary>
        static ModernForm SabahFormu(SabahOzeti o)
        {
            var f = new ModernForm("Sabah durumu", 620, 480) { AltBaslik = DateTime.Now.ToString("d MMMM dddd", Tr) };
            var liste = new SatirListesi();
            liste.Kutu.SetBounds(0, 0, f.Icerik.Width, f.Icerik.Height - Tema.S(52));
            liste.Kutu.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            f.Icerik.Controls.Add(liste.Kutu);
            liste.Temizle();
            int h = 0;
            foreach (var x in o.Satirlar) h += liste.Durum(x.Metin, x.Tur).Height;
            liste.Bitir();
            var ok = new Buton("Tamam", "", ButonTuru.Birincil) { Anchor = AnchorStyles.Bottom | AnchorStyles.Right, Width = Tema.S(96) };
            ok.Location = new System.Drawing.Point(f.Icerik.Width - ok.Width, f.Icerik.Height - ok.Height);
            ok.Click += (s, e) => f.Close();
            f.Icerik.Controls.Add(ok);
            // Pencere içerik kadar (en çok 480 px; fazlası kayar)
            int fazla = liste.Kutu.Height - Math.Max(Tema.S(120), h + Tema.S(8));
            if (fazla > 0) f.ClientSize = new System.Drawing.Size(f.ClientSize.Width, f.ClientSize.Height - fazla);
            return f;
        }

        // ------------------------------------------------------------------ Akşam bakım penceresi
        // Ayarlanan gün ve saatte (varsayılan kapalı; ör. Cuma 18:00): kapalı bilgisayarlar ağdan açılır, eski Sem güncellenir,
        // sonra her bilgisayara tek BAKIM işi gider (temizlik, hızlı virüs taraması, Windows Update). İş sürerken otomatik kapanma bekler;
        // bitince oturum açık değilse bilgisayar kendini kapatır. Sonuç ertesi sabah kartında görünür. Müdür bilgisayarı ve panel açık olmalı.
        int bakimSuruyor;

        void BakimZamani(DateTime simdi)
        {
            if (!ayarlar.BakimAcik || (int)simdi.DayOfWeek != ayarlar.BakimGun) return;
            TimeSpan ts;
            if (!Diyalog.SaatCoz(ayarlar.BakimSaat, out ts) || simdi < simdi.Date + ts || simdi > simdi.Date + ts + TimeSpan.FromHours(2)) return;
            if (ayarlar.BakimSon.StartsWith(simdi.ToString("yyyy-MM-dd"))) return;
            BakimBaslat(false);
        }

        void BakimBaslat(bool elle)
        {
            if (Interlocked.Exchange(ref bakimSuruyor, 1) == 1) { if (elle) Tost("Akşam bakımı zaten sürüyor."); return; }
            var a = ayarlar;
            a.BakimSon = DateTime.Now.ToString("s") + "|s|başladı"; a.Yaz();
            Kaydet("Akşam bakımı başladı" + (elle ? " (elle)" : ""), 0);
            Tost("Akşam bakımı başladı: kapalı bilgisayarlar açılıyor…");
            Task.Run(() =>
            {
                try
                {
                    List<Pc> tum; lock (pcKilit) tum = pcler.Where(p => !BuPc(p)).ToList();
                    // 1) Kapalı olanları ağdan aç (sabah açılmayacaklar listesindekiler hariç)
                    var kapali = tum.Where(p => !p.Acik && !a.Acilmayan.Contains(p.Ad)).ToList();
                    int sinyal = 0;
                    foreach (var p in kapali) try { Baglanti.Uyandir(p.Mac); sinyal++; } catch { }
                    if (sinyal > 0)
                    {
                        Kaydet("Akşam bakımı: " + sinyal + " bilgisayara açma sinyali gönderildi, 4 dakika beklenecek", 0);
                        for (int i = 0; i < 8 && kapali.Any(p => !p.Acik); i++) { Thread.Sleep(30000); try { BeginInvoke((Action)Yenile); } catch { } }
                        Thread.Sleep(5000);
                    }
                    var acik = tum.Where(p => p.Acik).ToList();
                    var acilmayan = kapali.Where(p => !p.Acik).Select(p => p.Baslik).ToList();
                    if (acilmayan.Count > 0) Kaydet("Akşam bakımı: açılmayan bilgisayarlar: " + string.Join(", ", acilmayan) + " (Wake-on-LAN kapalı olabilir)", 2);
                    if (acik.Count == 0) { BakimBitir(a, "h", "açık bilgisayar yok" + (acilmayan.Count > 0 ? ", " + acilmayan.Count + " açılmadı" : "")); return; }
                    // 2) Eski Sem'leri güncelle (bu bilgisayardaki sürümle); hizmet yeniden başlayınca bakım gönderilir
                    var bu = GuncellemeForm.SurumOku(Sabitler.Surum);
                    var eski = acik.Where(p => GuncellemeForm.SurumOku(p.SonDurum?["surum"]) is Version v && bu != null && v < bu).ToList();
                    if (eski.Count > 0)
                    {
                        byte[] exe = null;
                        try { var vi = System.Diagnostics.FileVersionInfo.GetVersionInfo(AjanAyar.KurulumExe); if (vi.ProductName == "Sem Ajan" && new Version(vi.FileMajorPart, vi.FileMinorPart, vi.FileBuildPart) >= bu) exe = File.ReadAllBytes(AjanAyar.KurulumExe); } catch { }
                        if (exe != null)
                        {
                            int ok = 0;
                            foreach (var p in eski) try { if (Baglanti.Gonder(p.Ip, new Mesaj("GUNCELLE") { Veri = exe }, 60000).Tamam) ok++; } catch { }
                            exe = null;
                            Kaydet("Akşam bakımı: " + ok + "/" + eski.Count + " bilgisayarda Sem güncellemesi başladı", ok == eski.Count ? 1 : 2);
                            Thread.Sleep(TimeSpan.FromSeconds(90));
                            try { BeginInvoke((Action)Yenile); } catch { }
                            Thread.Sleep(10000);
                        }
                    }
                    // 3) Bakım işi (tek istek; sonucu iş takibiyle Etkinlik'e düşer)
                    var hedef = tum.Where(p => p.Acik).ToList();
                    int gonderilen = 0, eskiSem = 0; var hatalar = new List<string>();
                    var grup = new IsGrubu { Islem = "Akşam bakımı" };
                    Parallel.ForEach(hedef, new ParallelOptions { MaxDegreeOfParallelism = 4 }, p =>
                    {
                        try
                        {
                            var m = new Mesaj("BAKIM"); m["wu"] = a.BakimWu ? "1" : "0"; m["kapat"] = a.BakimKapat ? "1" : "0";
                            var c = Baglanti.Gonder(p.Ip, m, 15000);
                            if (c.Tamam && c["is"] != "") { Interlocked.Increment(ref gonderilen); IsTakibeAl(grup, p, c["is"]); Kaydet(p.Baslik + ": " + c["aciklama"], 0); }
                            else if (!c.Tamam && c["aciklama"].StartsWith("Bilinmeyen")) { Interlocked.Increment(ref eskiSem); Kaydet(p.Baslik + ": akşam bakımı yapılamadı, Sem güncellenmeli", 2); }
                            else { lock (hatalar) hatalar.Add(p.Baslik); Kaydet(p.Baslik + ": akşam bakımı: " + c["aciklama"], 2); }
                        }
                        catch (Exception ex) { lock (hatalar) hatalar.Add(p.Baslik); Kaydet(p.Baslik + ": akşam bakımı: " + ex.Message, 2); }
                    });
                    IsGrubuHazir(grup, gonderilen);
                    var ozet = gonderilen + " bilgisayarda başladı" + (acilmayan.Count > 0 ? ", " + acilmayan.Count + " açılmadı" : "") + (eskiSem > 0 ? ", " + eskiSem + " eski Sem" : "") + (hatalar.Count > 0 ? ", " + hatalar.Count + " hata" : "");
                    BakimBitir(a, acilmayan.Count + eskiSem + hatalar.Count > 0 ? "h" : "t", ozet);
                }
                catch (Exception ex) { BakimBitir(a, "h", "hata: " + ex.Message); }
            });
        }

        void BakimBitir(YonetimAyar a, string tur, string ozet)
        {
            try { BeginInvoke((Action)(() => { ayarlar.BakimSon = DateTime.Now.ToString("s") + "|" + tur + "|" + ozet; ayarlar.Yaz(); })); } catch { }
            Kaydet("Akşam bakımı: " + ozet + (tur == "t" ? "; bilgisayarlar işi bitirince kapanacak" : ""), tur == "h" ? 2 : 1);
            Tost("Akşam bakımı: " + ozet);
            Interlocked.Exchange(ref bakimSuruyor, 0);
        }

        // ------------------------------------------------------------------ Gece yedeği
        // Her açık gün ayarlanan saatte: her bilgisayarın "Sem Dosyalar" klasörü (ve istenirse ek bir klasör) Müdür bilgisayarına.
        // Yalnız değişen dosyalar çekilir, bilgisayar bilgisayar ve dosya dosya (bellekte tek dosya). Düzen:
        //   <yedek>\<PC>\Güncel\...          son hâl
        //   <yedek>\<PC>\Eski\<yyyy-MM-dd>\... o gün değişen/silinen dosyanın önceki hâli (30 gün tutulur)
        int yedekSuruyor;
        const string YedekListeAdi = ".sem-yedek.txt";

        void YedekZamani(DateTime simdi)
        {
            if (!ayarlar.YedekAcik || ayarlar.Kapanma[(int)simdi.DayOfWeek] == "") return;
            TimeSpan ts;
            if (!Diyalog.SaatCoz(ayarlar.YedekSaat, out ts) || simdi < simdi.Date + ts || simdi > simdi.Date + ts + TimeSpan.FromHours(3)) return;
            if (ayarlar.YedekSon.StartsWith(simdi.ToString("yyyy-MM-dd"))) return;
            YedekAl(false);
        }

        static string PcKlasorAdi(string ad) => string.Concat((ad ?? "").Split(Path.GetInvalidFileNameChars())).Trim().TrimEnd('.');

        void YedekAl(bool elle)
        {
            if (Interlocked.Exchange(ref yedekSuruyor, 1) == 1) { if (elle) Tost("Gece yedeği zaten sürüyor."); return; }
            var a = ayarlar;
            a.YedekSon = DateTime.Now.ToString("s") + "|s|başladı"; a.Yaz();
            string kok = a.YedekYol, ek = a.YedekEk; int sinirMb = a.YedekSinirMb, gun = a.YedekGun;
            List<Pc> tum; lock (pcKilit) tum = pcler.ToList();
            Kaydet("Gece yedeği başladı: " + kok, 0);
            if (elle) Tost("Gece yedeği başladı. İlerleme Etkinlik sayfasında.");
            Task.Run(() =>
            {
                int pcOk = 0, toplamDosya = 0, hataDosya = 0; long toplamBayt = 0;
                var atlanan = new List<string>(); var eskiSem = new List<string>(); var hataPc = new List<string>();
                try
                {
                    try { Directory.CreateDirectory(kok); }
                    catch (Exception ex) { YedekBitir("h", "yedek klasörü açılamadı (" + kok + "): " + ex.Message + ". USB disk takılı mı?"); return; }
                    var acik = tum.Where(p => p.Acik).ToList();
                    atlanan.AddRange(tum.Where(p => !p.Acik).Select(p => p.Baslik));
                    int sira = 0;
                    foreach (var p in acik)
                    {
                        sira++;
                        if (elle) Tost("Gece yedeği: " + p.Baslik + " (" + sira + "/" + acik.Count + ")");
                        Mesaj c;
                        try { var m = new Mesaj("YEDEK_LISTE"); m["ek"] = ek; m["sinir_mb"] = sinirMb.ToString(); c = Baglanti.Gonder(p.Ip, m, 60000); }
                        catch (Exception ex) { hataPc.Add(p.Baslik); Kaydet(p.Baslik + ": yedek listesi alınamadı: " + ex.Message, 2); continue; }
                        if (!c.Tamam) { if (c["aciklama"].StartsWith("Bilinmeyen")) eskiSem.Add(p.Baslik); else hataPc.Add(p.Baslik); Kaydet(p.Baslik + ": yedek alınamadı: " + (c["aciklama"].StartsWith("Bilinmeyen") ? "Sem güncellenmeli" : c["aciklama"]), 2); continue; }
                        var r = YedekPc(p, c, Path.Combine(kok, PcKlasorAdi(p.Ad)), gun);
                        pcOk++; toplamDosya += r.Dosya; hataDosya += r.Hata; toplamBayt += r.Bayt;
                        Kaydet(p.Baslik + ": yedek " + (r.Dosya == 0 ? "güncel, değişen dosya yok" : r.Dosya + " dosya (" + (r.Bayt / 1048576.0).ToString("0.#") + " MB)") + (r.Hata > 0 ? ", " + r.Hata + " dosya alınamadı" : "") + (c["buyuk"] != "0" && c["buyuk"] != "" ? ", " + c["buyuk"] + " büyük dosya atlandı (" + sinirMb + " MB üstü)" : ""), r.Hata > 0 ? 2 : 1);
                    }
                    var ozet = pcOk + " bilgisayar, " + toplamDosya + " değişen dosya (" + (toplamBayt / 1048576.0).ToString("0.#") + " MB)" +
                        (hataDosya > 0 ? ", " + hataDosya + " dosya alınamadı" : "") + (atlanan.Count > 0 ? " · " + atlanan.Count + " kapalı, atlandı" : "") +
                        (eskiSem.Count > 0 ? " · " + eskiSem.Count + " eski Sem" : "") + (hataPc.Count > 0 ? " · " + hataPc.Count + " bilgisayarda hata" : "");
                    YedekBitir(hataDosya + hataPc.Count + eskiSem.Count > 0 ? "h" : "t", ozet);
                }
                catch (Exception ex) { YedekBitir("h", "hata: " + ex.Message); }
            });
        }

        void YedekBitir(string tur, string ozet)
        {
            try { BeginInvoke((Action)(() => { ayarlar.YedekSon = DateTime.Now.ToString("s") + "|" + tur + "|" + ozet; ayarlar.Yaz(); })); } catch { }
            Kaydet("Gece yedeği: " + ozet, tur == "h" ? 2 : 1);
            Tost("Gece yedeği bitti: " + ozet);
            Interlocked.Exchange(ref yedekSuruyor, 0);
        }

        (int Dosya, int Hata, long Bayt) YedekPc(Pc p, Mesaj liste, string pcKok, int gun)
        {
            var guncel = Path.Combine(pcKok, "Güncel");
            var eskiKok = Path.Combine(pcKok, "Eski", DateTime.Today.ToString("yyyy-MM-dd"));
            Directory.CreateDirectory(guncel);
            var kayitYol = Path.Combine(pcKok, YedekListeAdi);
            // Önceki yedek: göreli yol → boyut|zaman
            var onceki = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try { if (File.Exists(kayitYol)) foreach (var x in File.ReadAllLines(kayitYol)) { var q = x.Split('\t'); if (q.Length == 3) onceki[q[0]] = q[1] + "|" + q[2]; } } catch { }
            var simdiki = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            int dosya = 0, hata = 0; long bayt = 0;
            string Guvenli(string rel) => string.Join("\\", rel.Split('\\').Where(x => x != "" && x != "." && x != "..").Select(x => string.Concat(x.Split(Path.GetInvalidFileNameChars()))));
            void EskiyeTasi(string rel)
            {
                var g = Path.Combine(guncel, rel);
                if (!File.Exists(g)) return;
                var e = Path.Combine(eskiKok, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(e));
                if (File.Exists(e)) File.Delete(e); // aynı gün ikinci değişiklik: günün ilk hâli kalır yerine son önceki hâl
                File.Move(g, e);
            }
            foreach (var satir in System.Text.Encoding.UTF8.GetString(liste.Veri ?? new byte[0]).Split('\n'))
            {
                var q = satir.Split('\t');
                if (q.Length < 4) continue;
                var rel = Guvenli(q[1]); if (rel == "") continue;
                var imza = q[2] + "|" + q[3];
                string eski;
                if (onceki.TryGetValue(rel, out eski) && eski == imza && File.Exists(Path.Combine(guncel, rel))) { simdiki[rel] = imza; continue; }
                try
                {
                    var c = Baglanti.Gonder(p.Ip, new Mesaj("DOSYA_AL") { ["yol"] = q[0] }, 120000);
                    if (!c.Tamam) { hata++; if (onceki.TryGetValue(rel, out eski)) simdiki[rel] = eski; continue; }
                    // Yeni kopya önce geçici ada yazılır; yazılamazsa eski yedek yerinde kalır
                    var hedef = Path.Combine(guncel, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(hedef));
                    var gecici = hedef + ".semtmp";
                    File.WriteAllBytes(gecici, c.Veri ?? new byte[0]);
                    try { EskiyeTasi(rel); File.Move(gecici, hedef); }
                    catch { try { File.Delete(gecici); } catch { } throw; }
                    long ticks; if (long.TryParse(q[3], out ticks)) try { File.SetLastWriteTimeUtc(hedef, new DateTime(ticks, DateTimeKind.Utc)); } catch { }
                    simdiki[rel] = imza; dosya++; bayt += c.Veri.Length;
                }
                catch { hata++; if (onceki.TryGetValue(rel, out eski)) simdiki[rel] = eski; }
            }
            // Bilgisayardan silinen dosyalar: Güncel'den Eski'ye (30 gün geri alınabilir)
            // Boş liste geçici bir hata da olabilir: o zaman hiçbir yedek Eski'ye taşınmaz
            if (liste.Tamam && liste.Veri != null && liste.Veri.Length > 0)
                foreach (var rel in onceki.Keys.Where(k => !simdiki.ContainsKey(k)).ToList()) try { EskiyeTasi(rel); } catch { }
            if (simdiki.Count > 0 || onceki.Count == 0 || (liste.Tamam && liste.Veri != null && liste.Veri.Length > 0))
                try { File.WriteAllLines(kayitYol, simdiki.Select(x => x.Key + "\t" + x.Value.Replace('|', '\t'))); } catch { }
            // Eski sürümler: gün sınırını aşanlar silinir
            try
            {
                var sinir = DateTime.Today.AddDays(-gun).ToString("yyyy-MM-dd");
                var ek = Path.Combine(pcKok, "Eski");
                if (Directory.Exists(ek)) foreach (var d in Directory.GetDirectories(ek)) if (string.CompareOrdinal(Path.GetFileName(d), sinir) < 0) try { Directory.Delete(d, true); } catch { }
            }
            catch { }
            return (dosya, hata, bayt);
        }

        /// <summary>Yedekten geri yükleme: bilgisayar seçilir, dosyalar tarihe göre (Güncel ve eski sürümler) listelenir.</summary>
        void YedekGozat()
        {
            var kok = ayarlar.YedekYol;
            if (!Directory.Exists(kok)) { MK.Bilgi(this, "Yedek yok", "Yedek klasörü bulunamadı: " + kok + (ayarlar.YedekAcik ? "" : "\nGece yedeği kapalı."), true); return; }
            var pcKlasor = Directory.GetDirectories(kok).Where(d => Directory.Exists(Path.Combine(d, "Güncel"))).OrderBy(d => d).ToList();
            if (pcKlasor.Count == 0) { MK.Bilgi(this, "Yedek yok", "Henüz yedek alınmadı.", true); return; }
            int sec = pcKlasor.Count == 1 ? 0 : MK.Secim(this, "Yedekten geri yükle", "Hangi bilgisayarın yedeği?", pcKlasor.Take(8).Select(d => (Path.GetFileName(d), "", Ik.Masaustu)).ToArray());
            if (sec < 0) return;
            var pcKok = pcKlasor[sec]; var pcAd = Path.GetFileName(pcKok);
            using (var f = YedekFormu(pcKok, pcAd, out var doldur))
            {
                f.Shown += (s, e) => doldur();
                f.ShowDialog(this);
            }
        }

        /// <summary>Bir bilgisayarın yedek penceresi; doldur: dosyaları listeler (pencere açılınca, diske dokunur).</summary>
        ModernForm YedekFormu(string pcKok, string pcAd, out Action doldurDis)
        {
            var f = new ModernForm("Yedek", 720, 600) { AltBaslik = pcAd };
            {
                var liste = new SatirListesi();
                liste.Kutu.SetBounds(0, 0, f.Icerik.Width, f.Icerik.Height - Tema.S(52));
                liste.Kutu.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
                f.Icerik.Controls.Add(liste.Kutu);
                Action doldur = () =>
                {
                    liste.Temizle();
                    liste.Metin("Bir dosyaya tıklayın: açın, klasörde gösterin ya da bilgisayarın Sem Dosyalar klasörüne geri gönderin.", Renk.Yazi2, 9f);
                    void Bolum(string baslik, string klasor)
                    {
                        if (!Directory.Exists(klasor)) return;
                        var dosyalar = Directory.EnumerateFiles(klasor, "*", SearchOption.AllDirectories).Select(x => new FileInfo(x)).OrderByDescending(x => x.LastWriteTime).Take(300).ToList();
                        if (dosyalar.Count == 0) return;
                        liste.Baslik(baslik);
                        foreach (var fi in dosyalar)
                        {
                            var rel = fi.FullName.Substring(klasor.Length).TrimStart('\\');
                            liste.Ikili(rel, fi.LastWriteTime.ToString("d MMM yyyy HH:mm", Tr) + " · " + (fi.Length < 1048576 ? (fi.Length / 1024 + 1) + " KB" : (fi.Length / 1048576.0).ToString("0.#") + " MB"), null, () => Guvenli(() => YedekDosyasi(f, pcAd, fi.FullName, rel)));
                        }
                    }
                    Bolum("Güncel hâl", Path.Combine(pcKok, "Güncel"));
                    var eski = Path.Combine(pcKok, "Eski");
                    if (Directory.Exists(eski))
                        foreach (var d in Directory.GetDirectories(eski).OrderByDescending(x => x))
                        {
                            DateTime t; var ad = Path.GetFileName(d);
                            Bolum("Eski sürümler · " + (DateTime.TryParseExact(ad, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t.ToString("d MMMM yyyy dddd", Tr) + " öncesi" : ad), d);
                        }
                    liste.Bitir();
                };
                var ok = Diyalog.AltDugmeler(f, "Yedek klasörünü aç", ButonTuru.Ikincil, Ik.Klasor);
                ok.Click += (s, e) => { try { System.Diagnostics.Process.Start("explorer.exe", "\"" + pcKok + "\""); } catch { } };
                doldurDis = doldur;
            }
            return f;
        }

        void YedekDosyasi(IWin32Window sahip, string pcAd, string yol, string rel)
        {
            int s = MK.Secim(sahip, Path.GetFileName(yol), rel,
                ("Aç", "Bu bilgisayarda açılır", Ik.Ac),
                ("Klasörde göster", "", Ik.Klasor),
                ("Bilgisayarına geri gönder", pcAd + " · Sem Dosyalar\\Geri yüklenen", Ik.Gonder));
            if (s == 0 && Ajan.Klasorler.CalistirilabilirMi(yol)) { MK.Bilgi(sahip, "Açılmadı", "Bu dosya bir program ya da betik (" + Path.GetExtension(yol) + "). Güvenlik için buradan açılmaz; gerekiyorsa klasörde gösterip kontrol edin.", true); return; }
            if (s == 0) { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(yol) { UseShellExecute = true }); } catch (Exception ex) { MK.Bilgi(sahip, "Açılamadı", ex.Message, true); } }
            else if (s == 1) { try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + yol + "\""); } catch { } }
            else if (s == 2)
            {
                Pc p; lock (pcKilit) p = pcler.FirstOrDefault(x => PcKlasorAdi(x.Ad).Equals(pcAd, StringComparison.OrdinalIgnoreCase));
                if (p == null || !p.Acik) { MK.Bilgi(sahip, "Bilgisayar kapalı", pcAd + " şu an kapalı. Açıkken tekrar deneyin.", true); return; }
                var fi = new FileInfo(yol);
                if (fi.Length > 300L * 1048576) { MK.Bilgi(sahip, "Dosya çok büyük", "300 MB üstü dosyalar geri gönderilemez; klasörde gösterip elle kopyalayın.", true); return; }
                // Göreli yolun ilk parçası kaynak klasördür ("Sem Dosyalar" ya da ek klasör): alt klasörler korunur
                var ic = rel.Contains("\\") ? rel.Substring(rel.IndexOf('\\') + 1) : rel;
                var alt = "Geri yüklenen" + (Path.GetDirectoryName(ic) is string d && d != "" ? "\\" + d : "");
                Uygula("Yedekten geri gönder: " + fi.Name, new List<Pc> { p }, x => { var m = new Mesaj("DOSYA_GONDER") { Veri = File.ReadAllBytes(yol) }; m["ad"] = fi.Name; m["alt"] = alt; return m; }, 120000);
            }
        }

        // ------------------------------------------------------------------ Ayarlar > Otomatik işler
        void OtomatikIsler()
        {
            using (var f = new OtomatikForm(ayarlar))
            {
                f.SimdiBakim = () => { if (MK.Sor(f, "Akşam bakımı", "Bakım şimdi başlasın mı? Kapalı bilgisayarlar açılır; bakım bitince oturum açık olmayan bilgisayarlar " + (ayarlar.BakimKapat ? "kapanır." : "açık kalır."), "Başlat") == true) BakimBaslat(true); };
                f.SimdiYedek = () => YedekAl(true);
                f.GeriYukle = () => Guvenli(YedekGozat);
                f.SabahGoster = () => SabahKarti(true);
                if (f.ShowDialog(this) != DialogResult.OK) return;
                var a = ayarlar;
                a.SabahKart = f.SabahKart; a.SabahKartSaat = f.SabahSaat;
                a.BakimAcik = f.BakimAcik; a.BakimGun = f.BakimGun; a.BakimSaat = f.BakimSaat; a.BakimWu = f.BakimWu; a.BakimKapat = f.BakimKapat;
                a.YedekAcik = f.YedekAcik; a.YedekSaat = f.YedekSaat; a.YedekYol = f.YedekYol; a.YedekEk = f.YedekEk; a.YedekGun = f.YedekGun;
                a.DuyuruGecerlilikSaat = f.DuyuruSaat;
                a.Yaz();
                Kaydet("Otomatik işler kaydedildi: sabah kartı " + (a.SabahKart ? a.SabahKartSaat : "kapalı") +
                    " · akşam bakımı " + (a.BakimAcik ? AjanAyar.GunAd[a.BakimGun] + " " + a.BakimSaat : "kapalı") +
                    " · gece yedeği " + (a.YedekAcik ? a.YedekSaat + ", " + a.YedekYol : "kapalı"), 1);
            }
        }
    }

    /// <summary>Sabah durum kartı, akşam bakımı, gece yedeği ve bekleyen duyuru süresi ayarları.</summary>
    class OtomatikForm : ModernForm
    {
        public Action SimdiBakim, SimdiYedek, GeriYukle, SabahGoster;
        public bool SabahKart, BakimAcik, BakimWu, BakimKapat, YedekAcik;
        public string SabahSaat, BakimSaat, YedekSaat, YedekYol, YedekEk;
        public int BakimGun, YedekGun, DuyuruSaat;

        public OtomatikForm(YonetimAyar a) : base("Otomatik işler", 560, 700)
        {
            SabitBoyut = true;
            var govde = new Panel { AutoScroll = true, BackColor = Renk.Zemin };
            var kutu = InceKaydirma.Sar(govde);
            kutu.SetBounds(0, 0, Icerik.Width, Icerik.Height - Tema.S(56));
            kutu.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Icerik.Controls.Add(kutu);
            int g = Icerik.Width - Tema.S(14), y = 0;
            AyarGrubu grup = null;
            void Bolum(string m)
            {
                if (y > 0) y += Tema.S(18);
                var l = Yazi.Bolum(m); l.Location = new System.Drawing.Point(Tema.S(4), y); govde.Controls.Add(l); y += Tema.S(22);
                grup = new AyarGrubu { Location = new System.Drawing.Point(0, y), Width = g }; govde.Controls.Add(grup);
            }
            T Ekle<T>(T c) where T : Control { grup.Ekle(c); y = grup.Bottom; return c; }
            Anahtar Ac(string m, string acik, bool deger) => Ekle(new Anahtar(m, acik) { Acik = deger, Height = Tema.S(acik == "" ? 40 : 54) });
            void Not(string m)
            {
                var l = Yazi.Etiket(m, Tema.Pt.Ikincil, false, Renk.Yazi2, false);
                using (var gr = CreateGraphics()) l.SetBounds(Tema.S(4), y + Tema.S(8), g - Tema.S(8), (int)Math.Ceiling(gr.MeasureString(m, l.Font, g - Tema.S(8)).Height) + Tema.S(4));
                govde.Controls.Add(l); y = l.Bottom;
            }
            Giris Alan(string etiket, string deger, int gen = 90, string ipucu = "") => (Giris)Ekle(new AyarSatiri(etiket, "", new Giris { Text = deger, Width = Tema.S(gen), Ipucu = ipucu })).Sag;
            Buton Dugme(string m, string ik) { var b = new Buton(m, ik, ButonTuru.Ikincil) { Height = Tema.S(Olcu.ButonKucuk) }; b.BoyutAyarla(); return b; }

            // Sabah kartı
            Bolum("Sabah durum kartı");
            var sabah = Ac("Her açık gün sabah özet göster", "Açılmayanlar, yazıcı, internet, sorunlar, bakım ve yedek", a.SabahKart);
            var sabahSaat = Alan("Saat", a.SabahKartSaat);
            var sg = Dugme("Şimdi göster", Ik.Gunes);
            Ekle(new AyarSatiri("Bugünün özeti", "", sg));
            sg.Click += (s, e) => SabahGoster?.Invoke();

            // Akşam bakımı
            Bolum("Akşam bakımı");
            var bakim = Ac("Haftada bir akşam bakımı yap", "Kapalılar ağdan açılır, eski Sem güncellenir", a.BakimAcik);
            var gunler = new[] { 1, 2, 3, 4, 5, 6, 0 };
            var kisa = new[] { "Paz", "Pzt", "Sal", "Çar", "Per", "Cum", "Cmt" };
            var gunSec = new Segmentli(gunler.Select(i => (kisa[i], "")).ToArray()) { Secili = Math.Max(0, Array.IndexOf(gunler, a.BakimGun)) };
            Ekle(new AyarSatiri("Gün", "", gunSec));
            var bakimSaat = Alan("Başlama saati", a.BakimSaat);
            var wu = Ac("Windows güncellemelerini kur", "", a.BakimWu);
            var kapat = Ac("Bitince bilgisayarları kapat", "Oturum açık olan kapatılmaz; kapanma saatine bırakılır", a.BakimKapat);
            var bs = Dugme("Şimdi başlat", Ik.Yenile);
            Ekle(new AyarSatiri("Bakımı şimdi yap", a.BakimSon != "" ? "Son: " + BakimMetni(a.BakimSon) : "", bs));
            bs.Click += (s, e) => SimdiBakim?.Invoke();
            Not("Temizlik, hızlı virüs taraması ve Windows güncellemeleri yapılır. Müdür bilgisayarı ve Sem Ajan (saatin yanında) açık olmalı; bakım sürerken bilgisayarlar otomatik kapanmaz.");

            // Gece yedeği
            Bolum("Gece yedeği");
            var yedek = Ac("Her açık gün Sem Dosyalar'ı yedekle", "Yalnız değişen dosyalar Müdür bilgisayarına kopyalanır", a.YedekAcik);
            var yedekSaat = Alan("Saat (kapanmadan önce)", a.YedekSaat);
            var yolKutu = new Panel { BackColor = Renk.Yuzey, Size = new System.Drawing.Size(Tema.S(260), Tema.S(Olcu.Buton)) };
            var yol = new Giris { Text = a.YedekYol, Width = Tema.S(196), Ipucu = "D:\\Sem Yedek" };
            var gozat = new Buton("Seç…", "", ButonTuru.Ikincil) { Height = yol.Height }; gozat.BoyutAyarla();
            yolKutu.Height = yol.Height; yol.Width = yolKutu.Width - gozat.Width - Tema.S(6); gozat.Location = new System.Drawing.Point(yolKutu.Width - gozat.Width, 0);
            yolKutu.Controls.Add(yol); yolKutu.Controls.Add(gozat);
            Ekle(new AyarSatiri("Yedek klasörü", "D:\\ ya da USB disk", yolKutu));
            gozat.Click += (s, e) => { using (var d = new FolderBrowserDialog { SelectedPath = yol.Text }) if (d.ShowDialog(this) == DialogResult.OK) yol.Text = d.SelectedPath; };
            var ek = Alan("Ek klasör", a.YedekEk, 260, "ör. C:\\Users\\Public\\Documents");
            var yedekGun = Alan("Eski sürümleri sakla (gün)", a.YedekGun.ToString(), 70);
            var dugmeler = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, BackColor = Renk.Yuzey, Margin = Padding.Empty, Padding = Padding.Empty };
            var ys = Dugme("Şimdi yedekle", Ik.BulutYukle); var gy = Dugme("Geri yükle…", Ik.Gecmis);
            ys.Margin = Padding.Empty; gy.Margin = Tema.Pd(6, 0, 0, 0);
            dugmeler.Controls.Add(ys); dugmeler.Controls.Add(gy);
            dugmeler.Size = new System.Drawing.Size(ys.Width + gy.Width + Tema.S(6), ys.Height);
            Ekle(new AyarSatiri("Yedek", a.YedekSon != "" ? "Son: " + BakimMetni(a.YedekSon) : "", dugmeler));
            ys.Click += (s, e) => SimdiYedek?.Invoke();
            gy.Click += (s, e) => GeriYukle?.Invoke();
            Not("Her bilgisayarda aynı ek klasör yedeklenir (boş bırakılabilir). Dosya başına en çok " + a.YedekSinirMb + " MB; büyükler atlanır.");

            // Duyurular
            Bolum("Duyurular");
            var duyuru = Alan("Kapalı bilgisayara gönderme süresi (saat)", a.DuyuruGecerlilikSaat.ToString(), 70);
            Not("Gönderirken kapalı olan bilgisayar bu süre içinde açılırsa duyuru ona da gider.");
            var son = new Panel { BackColor = Renk.Zemin, Location = new System.Drawing.Point(0, y), Size = new System.Drawing.Size(1, Tema.S(8)) }; govde.Controls.Add(son);

            var ok = Diyalog.AltDugmeler(this, "Kaydet", ButonTuru.Birincil);
            ok.Click += (s, e) =>
            {
                TimeSpan t; int n;
                string SaatOku(Giris gi, string ad) { if (!Diyalog.SaatCoz(gi.Text, out t)) { MK.Bilgi(this, "Geçersiz saat", ad + " saatini 18:00 biçiminde yazın.", true); gi.Focus(); return null; } return t.ToString(@"hh\:mm"); }
                SabahSaat = SaatOku(sabahSaat, "Sabah kartı"); if (SabahSaat == null) return;
                BakimSaat = SaatOku(bakimSaat, "Akşam bakımı"); if (BakimSaat == null) return;
                YedekSaat = SaatOku(yedekSaat, "Gece yedeği"); if (YedekSaat == null) return;
                if (!int.TryParse(yedekGun.Text.Trim(), out n) || n < 1 || n > 365) { MK.Bilgi(this, "Geçersiz gün", "Saklama süresi 1 ile 365 gün arasında olmalı.", true); return; }
                YedekGun = n;
                if (!int.TryParse(duyuru.Text.Trim(), out n) || n < 1 || n > 336) { MK.Bilgi(this, "Geçersiz süre", "Duyuru süresi 1 ile 336 saat arasında olmalı.", true); return; }
                DuyuruSaat = n;
                YedekYol = yol.Text.Trim(); YedekEk = ek.Text.Trim();
                if (yedek.Acik && (YedekYol == "" || !Path.IsPathRooted(YedekYol))) { MK.Bilgi(this, "Yedek klasörü", "Yedek klasörünü tam yol olarak yazın (ör. D:\\Sem Yedek).", true); return; }
                if (YedekEk != "" && !Path.IsPathRooted(YedekEk)) { MK.Bilgi(this, "Ek klasör", "Ek klasörü tam yol olarak yazın ya da boş bırakın.", true); return; }
                SabahKart = sabah.Acik; BakimAcik = bakim.Acik; BakimWu = wu.Acik; BakimKapat = kapat.Acik; YedekAcik = yedek.Acik;
                BakimGun = gunler[Math.Max(0, gunSec.Secili)];
                DialogResult = DialogResult.OK; Close();
            };
        }

        static string BakimMetni(string kayit)
        {
            var x = kayit.Split(new[] { '|' }, 3); DateTime z;
            if (x.Length < 3 || !DateTime.TryParse(x[0], out z)) return kayit;
            return z.ToString("d MMM HH:mm", new CultureInfo("tr-TR")) + " · " + x[2];
        }
    }
}
