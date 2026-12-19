// Önizleme sahneleri: Raporlar (panel sayfası, "Sem Raporlar" penceresi, menü, kurulum/kontrol pencereleri). Sahte öğrenciler; TC'ler
// algoritmayla üretilmiş geçerli biçimli sahte numaralardır (gerçek kişiye ait değildir).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Sem.Ortak;
using Sem.Yonetici;

namespace Sem.Arayuz
{
    static partial class Onizleme
    {
        /// <summary>Geçerli biçimde sahte TC (ilk 9 hane 100000000 + n; 10. ve 11. hane kurala göre).</summary>
        public static string SahteTc(int n)
        {
            var d = (100000000 + n).ToString().Select(c => c - '0').ToList();
            int tek = d[0] + d[2] + d[4] + d[6] + d[8], cift = d[1] + d[3] + d[5] + d[7];
            int on = ((tek * 7 - cift) % 10 + 10) % 10; d.Add(on);
            d.Add(d.Sum() % 10);
            return string.Concat(d);
        }

        static string Gun(int fark) => DateTime.Today.AddDays(fark).ToString("yyyy-MM-dd");
        static string Zaman(int gun, int saat, int dk = 0) => DateTime.Today.AddDays(gun).AddHours(saat).AddMinutes(dk).ToString("yyyy-MM-dd HH:mm");

        /// <summary>Önizleme: rapora benzeyen bir A4 sayfa resmi (gerçek veri değil).</summary>
        static Image SahteSayfa(bool tutanak = false)
        {
            var b = new Bitmap(1060, 1500);
            using (var g = Graphics.FromImage(b))
            {
                g.Clear(Color.White); g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                using (var fb = new Font("DejaVu Sans", 26, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var f = new Font("DejaVu Sans", 21, GraphicsUnit.Pixel))
                using (var p = new Pen(Color.FromArgb(60, 60, 60), 2))
                {
                    var sf = new StringFormat { Alignment = StringAlignment.Center };
                    if (tutanak)
                    {
                        g.DrawString("ZÜMRE ÖĞRETMENLER TOPLANTI TUTANAĞI", fb, Brushes.Black, new RectangleF(0, 90, 1060, 40), sf);
                        int y0 = 190;
                        foreach (var t in new[] { "Toplantı tarihi: 10.12.2026", "Gündem:", "1. Açılış ve yoklama", "2. BEP'lerin değerlendirilmesi", "3. Dilek ve temenniler" })
                        { g.DrawString(t, f, Brushes.Black, 90, y0); y0 += 46; }
                        for (int i = 0; i < 14; i++) g.FillRectangle(new SolidBrush(Color.FromArgb(220, 220, 224)), 90, y0 + 40 + i * 40, 820 - (i % 3) * 140, 14);
                        return b;
                    }
                    g.DrawString("T.C. SAĞLIK BAKANLIĞI", fb, Brushes.Black, new RectangleF(0, 70, 1060, 40), sf);
                    g.DrawString("ÇOCUKLAR İÇİN ÖZEL GEREKSİNİM RAPORU (ÇÖZGER)", fb, Brushes.Black, new RectangleF(0, 112, 1060, 40), sf);
                    int y = 200;
                    foreach (var (k, v) in new[] { ("Adı Soyadı", "ELİF YILDIRIM"), ("T.C. Kimlik No", ""), ("Doğum Tarihi", "14.03.2017"), ("Rapor Tarihi", "09.12.2026"), ("Raporun Geçerlilik Süresi", "Rakamla 2 - Yazıyla İki Yıl") })
                    {
                        g.DrawRectangle(p, 80, y, 900, 56); g.DrawLine(p, 420, y, 420, y + 56);
                        g.DrawString(k, f, Brushes.Black, 96, y + 16); g.DrawString(v, f, Brushes.Black, 436, y + 16); y += 56;
                    }
                    y += 50;
                    for (int i = 0; i < 16; i++) g.FillRectangle(new SolidBrush(Color.FromArgb(220, 220, 224)), 80, y + i * 42, 900 - (i % 4) * 120, 14);
                }
            }
            return b;
        }

        /// <summary>Çizilmiş, kimseye ait olmayan küçük vesikalık (rapor fotoğrafları gibi 120x150, düşük kalite).</summary>
        static Image SahteFoto()
        {
            var b = new Bitmap(120, 150);
            using (var g = Graphics.FromImage(b))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(Color.FromArgb(196, 214, 232));
                using (var k = new SolidBrush(Color.FromArgb(176, 58, 62))) g.FillEllipse(k, 14, 105, 92, 98);
                using (var k = new SolidBrush(Color.FromArgb(226, 184, 152))) g.FillRectangle(k, 50, 82, 20, 30);
                using (var k = new SolidBrush(Color.FromArgb(236, 196, 164))) g.FillEllipse(k, 31, 27, 58, 72);
                using (var k = new SolidBrush(Color.FromArgb(84, 56, 40))) { g.FillPie(k, 28, 18, 64, 60, 180, 180); g.FillEllipse(k, 26, 39, 12, 27); g.FillEllipse(k, 82, 39, 12, 27); }
                using (var k = new SolidBrush(Color.FromArgb(50, 40, 36))) { g.FillEllipse(k, 46, 59, 6, 6); g.FillEllipse(k, 68, 59, 6, 6); }
                using (var p = new Pen(Color.FromArgb(170, 90, 80), 2)) g.DrawArc(p, 52, 70, 16, 12, 20, 140);
            }
            return b;
        }

        internal static RDurum SahteRaporDurumu()
        {
            int id = 0;
            RKayit K(string ad, string tur, string tarih, string bitis, string no, string eklendi, int tc, string durum = "guncel", string neden = "", string isaret = "") => new RKayit
            {
                Id = "r" + (++id), Durum = durum, Tur = tur, Alt = "", Ad = ad, Tc = tc > 0 ? SahteTc(tc) : "", No = no, Tarih = tarih, Bitis = bitis, Dosya = ad + ".pdf",
                Eklendi = eklendi, Gonderen = "Telegram", Neden = neden, Metin = "", Isaret = isaret, Egitim = "",
            };
            var d = new RDurum
            {
                Acik = true, Bagli = true, GirisVar = true, GecmisBitti = true, Grup = "Sem Rapor Grubu", SonKontrol = Zaman(0, 17), Yetki = "tam",
                YedekAd = "Mücahit", SonYedek = Zaman(0, 3), Imza = "onizleme",
            };
            d.Kayitlar.AddRange(new[]
            {
                K("Elif Yıldırım", "ÇÖZGER", "", "", "", Zaman(0, 11, 20), 0, "kontrol", "TC okunamadı"),
                K("Osman Kaya", "RAM", Gun(-3), Gun(361), "9124417", Zaman(0, 10), 14),
                K("Ece Kaya", "ÇÖZGER", Gun(-700), Gun(8), "", Zaman(-31, 9), 27),
                K("Yunus Emre Kılıç", "RAM", Gun(-9), Gun(356), "9117904", Zaman(-1, 14), 35),
                K("Ali Demir", "RAM", Gun(-377), Gun(-13), "8812030", Zaman(-41, 15), 48),
                K("Zehra Özsoy", "ÇÖZGER", Gun(-300), Gun(171), "", Zaman(-3, 9, 40), 52),
                K("Mert Arslan", "RAM", Gun(-342), Gun(23), "8890145", Zaman(-9, 13), 66),
                K("Defne Şahin", "RAM", Gun(-88), Gun(277), "9001288", Zaman(-14, 8), 71),
                K("Osman Kaya", "ÇÖZGER", Gun(-400), Gun(330), "", Zaman(-400, 10), 14),
                K("Osman Kaya", "RAM", Gun(-368), Gun(-4), "8790113", Zaman(-368, 10), 14, "eski"),
                K("Kerem Aydın", "ÇÖZGER", Gun(-200), Gun(400), "", Zaman(-20, 11), 83, "guncel", "", "Süre bilinmiyor"),
            });
            d.Kayitlar[10].Bitis = "";
            return d;
        }

        static Bitmap UzunRaporProfili(bool altta)
        {
            var d = RaporGorunumu.OnizlemeDurum = SahteRaporDurumu();
            var ogrenci = d.Kayitlar.First(k => k.Id == "r2");
            for (int i = 2; i <= 7; i++)
            {
                int gun = -365 * i - 3;
                d.Kayitlar.Add(new RKayit
                {
                    Id = "eski" + i, Ad = ogrenci.Ad, Tc = ogrenci.Tc, Durum = "eski", Tur = "RAM", Alt = "",
                    Tarih = Gun(gun), Bitis = Gun(gun + 364), Eklendi = Zaman(gun, 10), No = (9000000 - i).ToString(),
                    Dosya = "ornek.pdf", Gonderen = "Telegram", Neden = "", Metin = ""
                });
            }
            var f = new RaporPenceresi(null);
            f.CreateControl();
            f.Gorunum.OnizlemeSec(ogrenci.Id);
            f.Gorunum.OnizlemeVeli("Ayşe Kaya (anne)\nMehmet Kaya (baba)\nElif Kaya (yakını)",
                "0532 000 00 00\n0532 000 00 01\n0532 000 00 02",
                "Örnek Mahallesi, Deneme Sokak, Çınar Sitesi, B Blok, Kat 3, Daire 12, Kadıköy / İstanbul");
            f.ClientSize = Tema.S(1040, 624);
            if (altta) f.Gorunum.OnizlemeProfilAltaKaydir();
            return Pencere(f);
        }

        static void RaporSahneleri(List<(string, Func<Bitmap>)> l)
        {
            l.Add(("29-raporlar-kurulmamis", () => { RaporGorunumu.OnizlemeDurum = null; return AnaPencere(true, new string[0], null, Olcu.AnaGenislik, Olcu.AnaYukseklik, 8, null); }));
            l.Add(("30-raporlar-sayfa", () => { RaporGorunumu.OnizlemeDurum = SahteRaporDurumu(); return AnaPencere(true, new string[0], null, Olcu.AnaGenislik, Olcu.AnaYukseklik, 8, f => f.OnizlemeRaporSec("r2")); }));
            l.Add(("31-raporlar-penceresi", () =>
            {
                RaporGorunumu.OnizlemeDurum = SahteRaporDurumu();
                var f = new RaporPenceresi(null);
                f.CreateControl(); f.Gorunum.OnizlemeSec("r2");
                return Pencere(f);
            }));
            l.Add(("31b-raporlar-siralama-veli", () =>
            {
                RaporGorunumu.OnizlemeDurum = SahteRaporDurumu();
                var f = new RaporPenceresi(null);
                f.CreateControl(); f.Gorunum.OnizlemeSira(2, false); f.Gorunum.OnizlemeSec("r4");
                f.Gorunum.OnizlemeVeli("Ayşe Kılıç", "0532 000 00 00", "Örnek Mah. Deneme Sok. No:5 D:3 Kadıköy / İstanbul");
                return Pencere(f);
            }));
            l.Add(("31c-raporlar-siralama-ters-veli-bos", () =>
            {
                RaporGorunumu.OnizlemeDurum = SahteRaporDurumu();
                var f = new RaporPenceresi(null);
                f.CreateControl(); f.Gorunum.OnizlemeSira(0, true); f.Gorunum.OnizlemeSec("r6");
                f.Gorunum.OnizlemeVeli("", "", "");
                return Pencere(f);
            }));
            l.Add(("31d-raporlar-adres-eksik", () =>
            {
                RaporGorunumu.OnizlemeDurum = SahteRaporDurumu();
                var f = new RaporPenceresi(null);
                f.CreateControl(); f.Gorunum.OnizlemeAdresEksik("r2|adres yok, telefon yok", "r4|adres şüpheli", "r6|telefon şüpheli", "r7|adres yok"); f.Gorunum.OnizlemeSec("r4");
                f.Gorunum.OnizlemeVeli("Ayşe Kılıç (anne)", "0532 000 00 00", "");
                return Pencere(f);
            }));
            l.Add(("31e-raporlar-adres-duzelt", () =>
            {
                var d = SahteRaporDurumu(); var k = d.Kayitlar[3]; k.VeliNeden = "adres şüpheli";
                var f = new VeliForm(null, k, "Ayşe Kılıç (anne)", "0532 000 00", "Örnek Mah.", "Mert Arslan");
                return Pencere(f);
            }));
            l.Add(("31f-raporlar-profil-ust", () => UzunRaporProfili(false)));
            l.Add(("31g-raporlar-profil-alt", () => UzunRaporProfili(true)));
            l.Add(("32-raporlar-kontrol-bekleyen", () =>
            {
                RaporGorunumu.OnizlemeDurum = SahteRaporDurumu();
                var f = new RaporPenceresi(null);
                f.CreateControl(); f.Gorunum.OnizlemeSec("r1");
                return Pencere(f);
            }));
            l.Add(("33-raporlar-ogrenci-gecmisi", () =>
            {
                RaporGorunumu.OnizlemeDurum = SahteRaporDurumu();
                var f = new RaporPenceresi(null);
                f.CreateControl(); f.Gorunum.OnizlemeOgrenci("r2"); f.Gorunum.OnizlemeFoto(SahteFoto());
                return Pencere(f);
            }));
            l.Add(("34-raporlar-suresi-yaklasan", () =>
            {
                RaporGorunumu.OnizlemeDurum = SahteRaporDurumu();
                var f = new RaporPenceresi(null);
                f.CreateControl(); f.Gorunum.OnizlemeSec("r5", "sure");
                return Pencere(f);
            }));
            var adimlar = new[] { ("36", "yonet", "Yonet"), ("37", "bilgisayar", "BilgisayarAdimi"), ("38", "anahtar", "AnahtarAdimi"), ("39", "grup", "GrupAdimi"),
                ("40", "erisim", "ErisimAdimi"), ("41", "yedek", "YedekAdimi"), ("42", "ogrenci-listesi", "ListeAdimi"), ("43", "erisim-kaydi", "ErisimKaydiAdimi"),
                ("44", "butunluk", "DenetimAdimi"), ("45", "tasima", "TasimaAdimi") };
            foreach (var (no, ad, yontem) in adimlar)
                l.Add((no + "-raporlar-kurulum-" + ad, () =>
                {
                    var pcler = SahtePcler(); var d = SahteRaporDurumu();
                    d.Olaylar.Add(new[] { Zaman(0, 10), "erisim", "İdare (Ela) raporu açtı: Osman Kaya · RAM" });
                    d.Olaylar.Add(new[] { Zaman(0, 9, 12), "erisim", "Öğretmen raporu yazdırdı: Defne Şahin · RAM" });
                    d.Olaylar.Add(new[] { Zaman(-1, 16, 40), "erisim", "Müdür raporu kaydetti: Ece Kaya · ÇÖZGER" });
                    d.DenetimSorun.Add(("r7", "Dosya değişmiş (özet tutmuyor)")); d.SonDenetim = Zaman(0, 3);
                    d.Ogrenciler.Add((SahteTc(14), "Osman Kaya", "9124417", "Özel eğitim")); d.Ogrenciler.Add((SahteTc(91), "Selin Koç", "", "Kaynaştırma"));
                    d.ListeSayisi = 2; d.ListeZaman = Zaman(-2, 11);
                    var ay = new YonetimAyar { RaporPc = "MUCAHIT" };
                    var f = new RaporKurulumForm(pcler, ay, pcler[5], d, (a, b) => { });
                    if (yontem != "Yonet") typeof(RaporKurulumForm).GetMethod(yontem, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(f, yontem == "TelefonAdimi" ? new object[] { "1", "2" } : null);
                    return Pencere(f);
                }));
            l.Add(("46-raporlar-kontrol-penceresi", () =>
            {
                var d = SahteRaporDurumu();
                var f = new RaporKontrolForm(null, d.Kayitlar[0], d.Kayitlar.Select(k => (k.Ad, k.Tc)).Distinct().ToList());
                f.Onizleme.Goster(SahteSayfa());
                return Pencere(f);
            }));
            l.Add(("46b-raporlar-kontrol-yakinlastirma", () =>
            {
                var d = SahteRaporDurumu();
                var f = new RaporKontrolForm(null, d.Kayitlar[0], d.Kayitlar.Select(k => (k.Ad, k.Tc)).Distinct().ToList());
                f.Onizleme.Goster(SahteSayfa());
                f.Onizleme.OnizlemeYakinlastir(2.5f, Tema.S(260), Tema.S(120));
                return Pencere(f);
            }));
            l.Add(("48-raporlar-eksik-raporlar", () =>
            {
                var d = SahteRaporDurumu(); d.Yetki = "yonet";
                foreach (var (tc, ad, no, eg) in new[] { (14, "Osman Kaya", "9124417", "Özel eğitim"), (27, "Ece Kaya", "", "Özel eğitim"), (35, "Yunus Emre Kılıç", "9117904", "Kaynaştırma"),
                    (52, "Zehra Özsoy", "", "Özel eğitim"), (83, "Kerem Aydın", "", "Özel eğitim"), (91, "Selin Koç", "", "Kaynaştırma"), (95, "Ahmet Yılmaz", "8977120", "Özel eğitim"), (71, "Defne Şahin", "9001288", "Özel eğitim") })
                    d.Ogrenciler.Add((SahteTc(tc), ad, no, eg));
                d.ListeSayisi = d.Ogrenciler.Count; d.ListeZaman = Zaman(-2, 11);
                d.Kayitlar.Add(new RKayit { Id = "r99", Durum = "guncel", Tur = "RAM", Alt = "", Ad = "Ahmet Yılmz", Tc = SahteTc(96), No = "9134502", Tarih = Gun(-20), Bitis = Gun(345), Dosya = "a.pdf", Eklendi = Zaman(-20, 10), Gonderen = "Telegram", Neden = "", Metin = "" }); // TC ve ad yanlış okunmuş: benzer
                RaporGorunumu.OnizlemeDurum = d;
                var f = new RaporPenceresi(null);
                f.CreateControl(); f.Gorunum.OnizlemeSec("liste:" + SahteTc(95), "yok");
                return Pencere(f);
            }));
            l.Add(("49-raporlar-ogrenci-listesi-yapistir", () =>
            {
                var f = new OgrenciListesiForm(null, 112, Zaman(-2, 11));
                return Pencere(f);
            }));
            l.Add(("47-raporlar-atlananlar", () =>
            {
                var d = SahteRaporDurumu();
                d.Atlananlar.Add(new RAtlanan { Id = "a1", Neden = "Rapor değil", Gonderen = "Ela", Dosya = "toplanti-tutanagi.pdf", Tarih = Zaman(-1, 15), Var = true,
                    Metin = "ÖZEL EĞİTİM UYGULAMA MERKEZİ ZÜMRE ÖĞRETMENLER TOPLANTI TUTANAĞI Toplantı tarihi: 10.12.2026 Gündem: 1. Açılış ve yoklama 2. Bireyselleştirilmiş eğitim programlarının değerlendirilmesi 3. Dilek ve temenniler" });
                d.Atlananlar.Add(new RAtlanan { Id = "a4", Neden = "Rapor değil: RAM formu (rapor değil)", Gonderen = "Ela", Dosya = "ram-istek.pdf", Tarih = Zaman(-1, 11), Var = true,
                    Metin = "T.C. MİLLİ EĞİTİM BAKANLIĞI REHBERLİK VE ARAŞTIRMA MERKEZİ EĞİTSEL DEĞERLENDİRME İSTEK FORMU Öğrencinin Adı Soyadı: Yusuf Çelik Okulu: …" });
                d.Atlananlar.Add(new RAtlanan { Id = "a2", Neden = "Okunamadı", Gonderen = "Sümeyye", Dosya = "IMG_2041.jpg", Tarih = Zaman(-2, 9), Foto = true, Var = true });
                d.Atlananlar.Add(new RAtlanan { Id = "a3", Neden = "Çok büyük (42 MB)", Gonderen = "Mücahit", Dosya = "tarama.pdf", Tarih = Zaman(-6, 11), Var = true });
                var af = new RaporAtlananForm(null, d, (a, b) => { });
                af.Onizleme.Goster(SahteSayfa(true));
                return Pencere(af);
            }));
            l.Add(("35-raporlar-sag-tik-menusu", () =>
            {
                var m = new AcilirMenu();
                m.Ekle("Aç", Ik.Goz, null).Ekle("Yazdır", Ik.Yazdir, null).Ekle("Masaüstüne kaydet", Ik.Indir, null).Ekle("Öğrencinin bütün raporları", Ik.Belge, null)
                 .Ayrac().Ekle("TC kimlik no kopyala", Ik.Kopyala, null).Ekle("Rapor no kopyala", Ik.Kopyala, null)
                 .Ayrac().Ekle("Düzelt…", Ik.Duzenle, null).Ekle("Arşivden kaldır", Ik.Sil, null, true);
                m.Yerlestir();
                return Pencere(m);
            }));
        }
    }
}

namespace Sem.Yonetici
{
    public partial class AnaForm
    {
        internal void OnizlemeRaporSec(string id)
        {
            var g = sayfaRapor.Controls.Cast<Control>().SelectMany(c => c.Controls.Cast<Control>()).OfType<RaporlarForm>().FirstOrDefault();
            g?.Gorunum.OnizlemeSec(id);
        }
    }
}
