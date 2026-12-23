// Polis Vakfı ve Evde Destek önizlemesi ve davranış denetimi (tamamı uydurma verilerle): SEM_ONIZLEME=1 Sem.exe /onizleme <klasör> polis
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sem.PolisVakfi;
using Sem.Yonetici;

namespace Sem.Arayuz
{
    static partial class Onizleme
    {
        static void PolisVakfiSahneleri(List<(string, Func<Bitmap>)> l)
        {
            l.Add(("80-polisvakfi-ogrenciler", () => PolisSayfa(9)));
            l.Add(("80b-polisvakfi-okunuyor", () => PolisSayfa(9, f => { Alan(f, "tarandi", false); Alan(f, "taraniyor", true); Cagir(f, "SatirlariKur"); })));
            l.Add(("80c-polisvakfi-ayrilanlar", () => PolisSayfa(9, f => Cagir(f, "SekmeSec", 3))));
            l.Add(("80d-polisvakfi-bos", () => PolisSayfa(9, null, "bos")));
            l.Add(("80e-polisvakfi-klasor-yok", () => PolisSayfa(9, null, "yok")));
            l.Add(("80f-polisvakfi-dosya-bozuk", () => PolisSayfa(9, null, "bozuk")));
            l.Add(("80g-polisvakfi-arama-bos", () => PolisSayfa(9, f => PolisAra(f, "zeynep"))));
            l.Add(("80h-polisvakfi-profilsiz", () => PolisSayfa(9, f => Cagir(f, "Listele", "Uras Bilgisiz"))));
            l.Add(("80i-polisvakfi-eksik-secili", () => PolisSayfa(9, f => Cagir(f, "Listele", "Bora Taslak"))));
            l.Add(("80j-polisvakfi-tek-basina", () => PolisTekBasina(false)));
            l.Add(("81-polisvakfi-evrak-durumu", () => PolisSayfa(9, f => Cagir(f, "SekmeSec", 1))));
            l.Add(("81b-polisvakfi-evrak-durumu-onceki", () => PolisSayfa(9, f => { Cagir(f, "SekmeSec", 1); Cagir(Alan(f, "onceki"), "OnClick", EventArgs.Empty); })));
            l.Add(("82-polisvakfi-bordro", () => PolisSayfa(9, f => Cagir(f, "SekmeSec", 2))));
            l.Add(("82b-polisvakfi-bordro-bos", () => PolisSayfa(9, f => Cagir(f, "SekmeSec", 2), "tam")));
            l.Add(("82c-polisvakfi-bordro-resmi", PolisBordroResmi));
            l.Add(("83-polisvakfi-evrak", () => PolisSayfa(9, f => { f.EvraklariAc("Bora Taslak"); PolisOnizlemeBekle(f); })));
            l.Add(("83b-polisvakfi-evrak-eksik", () => PolisSayfa(9, f => { f.EvraklariAc("Bora Taslak"); ((PvEvrakGorunumu)Alan(f, "evrak")).Tus(Keys.Up); })));
            l.Add(("84-polisvakfi-ogrenci-ekle", () => PolisForm(f => f.OgrenciFormu(null))));
            l.Add(("84b-polisvakfi-ogrenci-duzenle", () => PolisForm(f => f.OgrenciFormu(PolisSatir(f, "Ada Örnek")))));
            l.Add(("84c-polisvakfi-ogrenci-hata", () => PolisForm(f => { var x = f.OgrenciFormu(null); var _ = x.Handle; PolisYaz(x, "Ad soyad", "Ada Örnek"); PolisYaz(x, "TC kimlik no", "12345678901"); PolisYaz(x, "Sicil no", "123456"); Bas(x, "Ekle"); Pompala(500); return x; })));
            l.Add(("84d-polisvakfi-ogrenci-profilsiz", () => PolisForm(f => f.OgrenciFormu(PolisSatir(f, "Uras Bilgisiz")))));
            l.Add(("85a-polisvakfi-evrak-ekle", () => Pencere(PolisInceleme(false, null))));
            l.Add(("85b-polisvakfi-evrak-ekle-okuma", PolisOkuma));
            l.Add(("85c-polisvakfi-evrak-ekle-yok", () => Pencere(PolisInceleme(true, null))));
            l.Add(("85d-polisvakfi-evrak-ekle-sonuc", () => Pencere(PolisInceleme(false, f => Bekle(f.YerlestirIs())))));
            l.Add(("86-evdedestek-ogrenciler", () => PolisSayfa(10)));
            l.Add(("86b-evdedestek-ayrilanlar", () => PolisSayfa(10, f => Cagir(f, "SekmeSec", 3))));
            l.Add(("86c-evdedestek-bos", () => PolisSayfa(10, null, "bos")));
            l.Add(("86e-evdedestek-denetim", () => PolisSayfa(10, f => DenetimKur(f, true))));
            l.Add(("86f-evdedestek-denetim-bos", () => PolisSayfa(10, f => DenetimKur(f, false))));
            l.Add(("86d-evdedestek-ekle", () => PolisForm(f => { f.Bolum(true); return f.OgrenciFormu(null); })));
        }

        internal static void DenetimKur(PolisVakfiForm f, bool dolu)
        {
            var kok = PolisVakfiForm.KokKlasor(); var kaynak = Path.Combine(Path.GetTempPath(), "pvden_onizleme_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(kaynak);
            if (dolu)
            {
                foreach (var (b, l) in new[] { ("Kurum açma izni", new[] { "kurum açma izin belgesi.pdf" }), ("Personel listesi", new[] { "personel listesi 2026-2027.xlsx", "görevlendirme yazıları.pdf" }), ("Araç ruhsatı", new string[0]), ("Yangın ve tahliye", new[] { "yangın tüpü kontrol.jpg" }), ("", new[] { "denetim için gelen üst yazı ve ekleri, imzalı taranmış son hâli (2).pdf" }) })
                {
                    var ad = b; if (ad != "") PvDenetim.BaslikEkle(kok, ref ad);
                    PvDenetim.Yukle(kok, ad, l.Select((x, i) => { var y = Path.Combine(kaynak, x); File.WriteAllBytes(y, new byte[180000 + 90000 * i + 7000 * x.Length]); return y; }).ToList());
                }
            }
            Directory.Delete(kaynak, true); Cagir(f, "SekmeSec", 4); var g = (PvDenetimGorunumu)Alan(f, "denetim"); g.Yerlestir(PvDenetim.Listele(kok)); if (dolu) g.Liste.SelectedIndex = 1;
        }

        // ------------------------------------------------------------------ uydurma klasör
        static string TcUret(int sira)
        {
            var d = ("1" + (sira * 7919 % 100000000).ToString("00000000")).Select(c => c - '0').ToArray();
            int tek = d[0] + d[2] + d[4] + d[6] + d[8], cift = d[1] + d[3] + d[5] + d[7], on = ((tek * 7 - cift) % 10 + 10) % 10;
            return string.Concat(d) + on + (d.Sum() + on) % 10;
        }

        /// <summary>Tek sayfalık, yazılı en küçük PDF (belge önizlemesi görünsün diye).</summary>
        static byte[] KucukPdf(string metin)
        {
            var akis = "BT /F1 20 Tf 60 760 Td (" + metin + ") Tj ET BT /F1 11 Tf 60 725 Td (Uydurma belge, yalniz onizleme icindir) Tj ET 0.8 w " + string.Join(" ", Enumerable.Range(0, 14).Select(i => "60 " + (690 - i * 32) + " m " + (i % 3 == 2 ? 380 : 535) + " " + (690 - i * 32) + " l S"));
            var nesneler = new[] { "<</Type/Catalog/Pages 2 0 R>>", "<</Type/Pages/Kids[3 0 R]/Count 1>>", "<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Contents 4 0 R/Resources<</Font<</F1 5 0 R>>>>>>", "<</Length " + akis.Length + ">>stream\n" + akis + "\nendstream", "<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>" };
            var sb = new StringBuilder("%PDF-1.4\n"); var yer = new List<int>();
            for (int i = 0; i < nesneler.Length; i++) { yer.Add(sb.Length); sb.Append(i + 1).Append(" 0 obj").Append(nesneler[i]).Append("endobj\n"); }
            int x = sb.Length; sb.Append("xref\n0 6\n0000000000 65535 f \n"); foreach (var y in yer) sb.Append(y.ToString("0000000000")).Append(" 00000 n \n");
            return Encoding.ASCII.GetBytes(sb.Append("trailer<</Size 6/Root 1 0 R>>\nstartxref\n").Append(x).Append("\n%%EOF").ToString());
        }

        /// <summary>Polis Vakfı klasörünü geçici yere kurar: tam, eksik, klasörsüz, bilgisiz, ayrılan ve evde destek öğrencileri.</summary>
        internal static string PolisKlasoru(string tur = "")
        {
            var kok = Path.Combine(Path.GetTempPath(), "pv_onizleme_" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(Path.Combine(Depo.Klasor, "polisvakfi_klasor.txt"), kok);
            if (tur == "yok") return kok;
            Directory.CreateDirectory(kok);
            if (tur == "bos") return kok;
            var bugun = DateTime.Today; var eklenme = bugun.AddMonths(-3).ToString("yyyy-MM-dd"); int no = 0;
            var l = new List<PvKisi>();
            PvKisi Ekle(string ad, string veli, string sicil, string tel, string adres = "", bool pasif = false, string ek = null)
            { var k = new PvKisi { Ad = ad, Tc = TcUret(++no), Veli = veli, Sicil = sicil, Telefon = tel, Adres = adres, Pasif = pasif, Eklenme = ek ?? eklenme }; l.Add(k); return k; }
            var ada = Ekle("Ada Örnek", "Selin Örnek", "100001", "0555 000 00 01", "Deneme Mah. Örnek Sok. No 4 D 2, Merkez"); ada.VeliTc = TcUret(90); ada.Not = "Salı ve perşembe öğleden sonra geliyor.";
            Ekle("Bora Taslak", "Hakan Taslak", "100002", "0555 000 00 02");
            Ekle("Can Deneme", "Okan Deneme", "100003", "");
            Ekle("Defne Naz Uzunsoyadlıoğlu Örnekgiller", "Mehmet Kemalettin Uzunsoyadlıoğlu", "100004", "0555 000 00 04 / 0555 000 00 44");
            Ekle("Ege Prova", "Ayşe Prova", "", "0555 000 00 05");
            Ekle("Işık Sınama", "", "100006", "0555 000 00 06");
            Ekle("Kaan Şablon", "Derya Şablon", "100007", "0555 000 00 07");
            Ekle("Lina Yeni", "Ceren Yeni", "100008", "0555 000 00 08");
            Ekle("Mert Kurgu", "Sibel Kurgu", "100009", "0555 000 00 09");
            Ekle("Nehir Varsayım", "Tuna Varsayım", "100010", "0555 000 00 10");
            if (tur != "tam")
            {
                Ekle("Oya Ayrılan", "Lale Ayrılan", "100011", "0555 000 00 11", "", true, "2025-01-10");
                Ekle("Poyraz Eski", "Ali Eski", "100012", "0555 000 00 12", "", false, "2025-01-10");
                Ekle("Rüzgar Evde", "Naz Evde", "", "0555 000 00 21", "Uydurma Mah. 12. Sok. No 8, Merkez");
                Ekle("Su Evde", "Emre Evde", "", "0555 000 00 22", "Hayali Cad. Uzun Apartmanı B Blok Kat 5 Daire 17, Merkez / Örnek ili");
                Ekle("Toprak Evde", "", "", "");
                Ekle("Umay Evde Ayrılan", "Işıl Evde", "", "0555 000 00 24", "", true);
            }
            PvDepo.Kaydet(kok, l);
            if (tur == "bozuk") { File.WriteAllText(Directory.GetFiles(kok, "OGRENCI-BILGI*").First(), "<bozuk"); }
            var aylar = PvMantik.AyAraligi(bugun.AddMonths(-6).ToString("yyyy-MM"), bugun.ToString("yyyy-MM"));
            void Yaz(string ust, string ad, int ay, params PvTur[] eksik)
            {
                var kod = aylar[ay]; var d = Path.Combine(ust, PvDepo.KlasorAdi(ad), kod.Substring(0, 4), kod); Directory.CreateDirectory(d);
                foreach (var t in PvMantik.GerekliTurler(kod)) if (!eksik.Contains(t)) File.WriteAllBytes(Path.Combine(d, (int)t + " " + PvMantik.TurAdi(t) + ".pdf"), KucukPdf(PvMantik.Sadelestir(PvMantik.TurAdi(t)) + " " + kod));
            }
            foreach (var k in l.Take(10))
            {
                if (k.Ad == "Lina Yeni") continue; // klasörü yok
                for (int a = k.Ad == "Işık Sınama" ? 3 : 0; a < aylar.Count; a++)
                {
                    if (tur != "tam" && k.Ad == "Bora Taslak" && a == 2) continue; // gelmediği ay
                    var eksik = tur == "tam" || k.Ad == "Ada Örnek" || k.Ad == "Kaan Şablon" && a < 6 ? new PvTur[0]
                        : a == aylar.Count - 1 ? k.Ad == "Mert Kurgu" ? new[] { PvTur.FaturaMeb, PvTur.FaturaVakif, PvTur.Bordro, PvTur.BepMeb } : new[] { PvTur.Bordro }
                        : k.Ad == "Bora Taslak" && a >= 3 ? new[] { PvTur.Bordro, PvTur.Ram } : k.Ad == "Can Deneme" && a % 2 == 1 ? new[] { PvTur.Bordro } : k.Ad == "Işık Sınama" && a == 4 ? new[] { PvTur.BepVakif } : new PvTur[0];
                    Yaz(kok, k.Ad, a, eksik);
                }
            }
            if (tur == "tam") return kok;
            var can = Path.Combine(kok, PvDepo.KlasorAdi("Can Deneme"), aylar[4].Substring(0, 4), aylar[4]);
            File.WriteAllText(Path.Combine(can, "taranan sayfa.pdf"), "x"); File.WriteAllText(Path.Combine(can, "1 BORDRO (2).pdf"), "x");
            Yaz(kok, "Uras Bilgisiz", 5); Yaz(kok, "Uras Bilgisiz", 6, PvTur.Bordro);
            Yaz(Path.Combine(kok, PvDepo.EskiKlasor), "Oya Ayrılan", 0);
            Directory.CreateDirectory(Path.Combine(kok, PvDepo.KlasorAdi("Poyraz Eski"), "2025", "2025-03")); File.WriteAllText(Path.Combine(kok, PvDepo.KlasorAdi("Poyraz Eski"), "2025", "2025-03", "1 BORDRO.pdf"), "x");
            return kok;
        }

        // ------------------------------------------------------------------ yardımcılar
        const BindingFlags hepsi = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        internal static object Alan(object o, string ad) => o.GetType().GetField(ad, hepsi).GetValue(o);
        internal static void Alan(object o, string ad, object deger) => o.GetType().GetField(ad, hepsi).SetValue(o, deger);
        internal static void Cagir(object o, string ad, params object[] p) => o.GetType().GetMethod(ad, hepsi).Invoke(o, p);

        static PvSatir PolisSatir(PolisVakfiForm f, string ad) => ((List<PvSatir>)Alan(f, "satirlar")).First(s => s.Kisi.Ad == ad);
        static void PolisAra(PolisVakfiForm f, string s) { f.UstDenetimler.OfType<Giris>().First().Text = s; Cagir(f, "AramayiUygula"); }
        static void PolisYaz(Form f, string alan, string deger) => Hepsi(f).OfType<Giris>().First(g => g.Kutu.AccessibleName == alan).Text = deger;

        /// <summary>Klasör okunana kadar bekler; arşivden gelmiş gibi RAM raporları ve fatura toplamları koyar.</summary>
        static void PolisHazirla(PolisVakfiForm f, bool veri = true)
        {
            var _ = f.Handle; if (!(bool)Alan(f, "tarandi") && !(bool)Alan(f, "taraniyor")) Cagir(f, "Tara");
            for (int i = 0; i < 400 && (!(bool)Alan(f, "tarandi") || (bool)Alan(f, "taraniyor")); i++) { Pompala(25); if (i == 200) Cagir(f, "Tara"); }
            if (!veri) return;
            var b = DateTime.Today; string G(int gun) => b.AddDays(gun).ToString("yyyy-MM-dd");
            var l = (List<PvKisi>)Alan(f, "kisiler"); var r = new List<PvRapor>();
            void Ram(string ad, int bas, int bit, bool surekli = false) { var k = l.FirstOrDefault(x => x.Ad == ad); if (k != null) r.Add(new PvRapor { Id = "r" + r.Count, Tc = k.Tc, Ad = k.Ad, Tarih = G(bas), Bitis = surekli ? "" : G(bit), Surekli = surekli }); }
            Ram("Ada Örnek", -300, 430); Ram("Ada Örnek", -1030, -300); Ram("Can Deneme", -720, 12); Ram("Kaan Şablon", -760, -8); Ram("Mert Kurgu", -200, 0, true); Ram("Nehir Varsayım", -100, 265);
            Ram("Rüzgar Evde", -350, 21); Ram("Su Evde", -90, 640);
            Alan(f, "raporlar", r); Alan(f, "arsivDurumu", "Rapor arşivi bağlı, " + r.Count + " RAM raporu"); Alan(f, "arsivSorunu", false);
            var t = new Dictionary<string, PvEk.AyToplami>(); int n = 0;
            foreach (var kod in PvMantik.AyAraligi(b.AddMonths(-6).ToString("yyyy-MM"), b.ToString("yyyy-MM"))) { n++; t[kod] = new PvEk.AyToplami { Adet = 8, Tutar = 48250.5m + n * 1310, Seans = 62 + n, SeansHesap = 62 + n, SeansBedeli = 778.25m, Okunamayan = n == 5 ? 1 : 0 }; }
            if (((PvSonuc)Alan(f, "sonuc")).Ogrenciler.Count > 0) Alan(f, "toplamlar", t);
            Cagir(f, "SatirlariKur");
        }

        static Bitmap PolisSayfa(int sayfa, Action<PolisVakfiForm> hazirla = null, string tur = "")
        {
            PolisKlasoru(tur);
            return AnaPencere(true, new string[0], null, Olcu.AnaGenislik, Olcu.AnaYukseklik, sayfa, a =>
            {
                var _ = a.Handle; var f = a.OnizlemePolis; PolisHazirla(f); hazirla?.Invoke(f); Pompala(80); Cagir(f, "Diz");
            });
        }

        /// <summary>Belgenin sayfası çizilene kadar bekler (gizli pencerede denetimin tutamacı elle açılır).</summary>
        static void PolisOnizlemeBekle(PolisVakfiForm f)
        {
            var e = (PvEvrakGorunumu)Alan(f, "evrak"); var o = (RaporOnizleme)Alan(e, "onizleme"); void Kollar(Control c) { var _ = c.Handle; foreach (Control k in c.Controls) Kollar(k); }
            Kollar(e); e.Tus(Keys.Down); for (int i = 0; i < 400 && Alan(o, "durum").ToString() != ""; i++) Pompala(25);
            Console.WriteLine("belge önizlemesi: " + (Alan(o, "durum").ToString() == "" ? "çizildi" : Alan(o, "durum")));
        }

        static Bitmap PolisTekBasina(bool evde)
        {
            PolisKlasoru(); var f = new PolisVakfiForm((m, t) => { }, null, null, evde); f.OnizlemeHazirla(); PolisHazirla(f); Cagir(f, "Diz"); return Pencere(f);
        }

        static Bitmap PolisForm(Func<PolisVakfiForm, Form> ac)
        {
            PolisKlasoru(); using (var f = new PolisVakfiForm((m, t) => { })) { f.OnizlemeHazirla(); PolisHazirla(f); return Pencere(ac(f)); }
        }

        static Bitmap PolisBordroResmi()
        {
            PolisKlasoru(); using (var f = new PolisVakfiForm((m, t) => { })) { f.OnizlemeHazirla(); PolisHazirla(f); Cagir(f, "SekmeSec", 2); return ((PvBordroListesi)Alan(f, "bordro")).Resim(); }
        }

        static PvEvrakForm PolisInceleme(bool yok, Action<PvEvrakForm> sonra)
        {
            var kok = PolisKlasoru(); var l = PvDepo.Yukle(kok); var gelen = Path.Combine(kok, "CLAUDE"); Directory.CreateDirectory(gelen); var s = new List<PvSayfaSonuc>();
            var bu = DateTime.Today.ToString("yyyy-MM");
            PvSayfaSonuc Yeni(string dosya, PvSayfaTani t, string hata = "", int no = 1, int toplam = 1) { var y = Path.Combine(gelen, dosya); if (!File.Exists(y)) File.WriteAllBytes(y, KucukPdf(dosya)); var x = new PvSayfaSonuc { Kaynak = y, Tani = t, Hata = hata, No = no, Toplam = toplam }; s.Add(x); return x; }
            if (!yok)
            {
                Yeni("bordro_kardesler.pdf", new PvSayfaTani { Tur = PvTur.Bordro, Ay = bu, Sorun = "bu velinin birden fazla öğrencisi var", Adaylar = l.Skip(1).Take(2).ToList() });
                Yeni("WhatsApp Image 2026-12-14 at 10.22.31 (1).pdf", new PvSayfaTani { Tur = PvTur.Bordro, Ogrenci = l[8], Sorun = PvEvrakTani.AyOkunamadi });
                Yeni("tarama 0007.pdf", new PvSayfaTani { Tur = PvTur.BepMeb, Ogrenci = l[3], Ay = bu, Zayif = true });
                foreach (var i in new[] { 1, 2, 5, 9 }) Yeni("bordro " + i + ".pdf", new PvSayfaTani { Tur = PvTur.Bordro, Ogrenci = l[i], Ay = bu });
                Yeni("fatura_vakif.pdf", new PvSayfaTani { Tur = PvTur.FaturaVakif, Ogrenci = l[8], Ay = bu, Bilgi = "8 ders, 6.226,00 TL" });
            }
            Yeni("servis listesi.pdf", new PvSayfaTani { Sorun = "tanınamadı" });
            Yeni("ram_raporu.pdf", new PvSayfaTani { Tur = PvTur.Ram, Sorun = "RAM raporu: bu düğme RAM yerleştirmiyor" });
            Yeni("bozuk.pdf", new PvSayfaTani(), "Dosya açılamadı, bozuk olabilir");
            var f = new PvEvrakForm(kok, yok ? 3 : 11, s, (m, t) => { }); var _ = f.Handle; sonra?.Invoke(f); return f;
        }

        static Bitmap PolisOkuma()
        {
            var f = new PvEvrakForm(PolisKlasoru(), new List<PvKisi>(), Enumerable.Range(1, 40).Select(i => i + ".pdf").ToList(), null); f.OnizlemeHazirla();
            ((Label)Alan(f, "durum")).Text = "Okunuyor, 13 / 40"; ((Label)Alan(f, "dosya")).Text = "WhatsApp Image 2026-12-14 at 10.22.31 (1).jpg"; ((InceCubuk)Alan(f, "cubuk")).Oran = .3f; return Pencere(f);
        }

        // ------------------------------------------------------------------ davranış
        static void DavranisPolis()
        {
            var kok = PolisKlasoru(); var kayit = new List<string>();
            using (var f = new PolisVakfiForm((m, t) => kayit.Add(m)))
            {
                f.OnizlemeHazirla(); PolisHazirla(f);
                var tablo = (PvTablosu)Alan(f, "tablo"); var haplar = (Hap[])Alan(f, "haplar"); var denetci = (PvDenetci)Alan(f, "denetci");
                List<string> Adlar() => tablo.Items.Cast<PvSatir>().Select(s => s.Kisi.Ad).ToList();
                Beklenen("Polis Vakfı'nda evde destek ve ayrılan öğrenci yok, bilgisi girilmemiş klasör var", Adlar().Contains("Uras Bilgisiz") && !Adlar().Any(a => a.Contains("Evde") || a == "Oya Ayrılan" || a == "Poyraz Eski"));
                Beklenen("sekme sayısı listeyle aynı", haplar[0].Sayi == tablo.Items.Count.ToString() && haplar[3].Sayi == "2");
                Beklenen("ilk öğrenci seçili, ayrıntısı açık", tablo.SelectedIndex == 0 && ((PvSatir)Alan(denetci, "s")).Kisi.Ad == "Ada Örnek");
                PolisAra(f, "0555 000 00 02"); Beklenen("telefonla arama", Adlar().SequenceEqual(new[] { "Bora Taslak" }));
                PolisAra(f, "sablon derya"); Beklenen("ad ve veli birlikte, Türkçe harfsiz arama", Adlar().SequenceEqual(new[] { "Kaan Şablon" }));
                PolisAra(f, ""); Cagir(f, "Listele", "Bora Taslak"); Cagir(f, "SatirlariKur"); Beklenen("yenilenince seçim korunuyor", tablo.Secili.Kisi.Ad == "Bora Taslak");
                Tus(tablo, Keys.Enter); var evrak = (PvEvrakGorunumu)Alan(f, "evrak");
                Beklenen("Enter öğrencinin en son evraklı ayını açıyor", Tema.KendiGorunur(evrak) && evrak.Kod == DateTime.Today.ToString("yyyy-MM"));
                evrak.Tus(Keys.Left); Beklenen("sol ok önceki aya geçiyor", evrak.Kod == DateTime.Today.AddMonths(-1).ToString("yyyy-MM"));
                evrak.Tus(Keys.Escape); Beklenen("Esc aynı satıra dönüyor", !Tema.KendiGorunur(evrak) && tablo.Secili.Kisi.Ad == "Bora Taslak");
                Cagir(f, "SekmeSec", 1); var izgara = (PvIzgara)Alan(f, "izgara");
                Beklenen("evrak durumunda bu ay görünüyor", izgara.Aylar.Last() == DateTime.Today.ToString("yyyy-MM") && izgara.Items.Count == 11);
                izgara.SelectedIndex = 1; Tus(izgara, Keys.Right); Beklenen("sağ ok ay değiştiriyor, satır aynı", izgara.Sutun == 1 && izgara.SelectedIndex == 1);
                Tus(izgara, Keys.Enter); Beklenen("Enter o ayı açıyor", evrak.Kod == izgara.Aylar[1]); evrak.Tus(Keys.Escape);
                Beklenen("dönünce yine evrak durumu", Tema.KendiGorunur(izgara.Parent) && izgara.SelectedIndex == 1);
                Cagir(f, "SekmeSec", 2); var bordro = (PvBordroListesi)Alan(f, "bordro");
                Beklenen("bordro sekmesi sayısı satır sayısı", haplar[2].Sayi == bordro.Items.Count.ToString() && bordro.Items.Count > 3);
                int once = kayit.Count; typeof(Control).GetMethod("OnMouseClick", hepsi).Invoke(bordro, new object[] { new MouseEventArgs(MouseButtons.Left, 1, Tema.S(30), Tema.S(10), 0) });
                Beklenen("bordro satırında ada tıklamak mesaj açmıyor", kayit.Count == once);
                f.Bolum(true); Beklenen("Evde Destek ayrı liste", Adlar().Count == 3 && Adlar().All(a => a.Contains("Evde")) && haplar[3].Sayi == "1");
                Beklenen("denetim sekmesi yalnız Evde Destek'te", Tema.KendiGorunur(haplar[4]));
                DenetimKur(f, true); var den = (PvDenetimGorunumu)Alan(f, "denetim"); string Den() => string.Join("|", den.Liste.Items.Cast<object>());
                Beklenen("denetim evrakları: başlıklar ve evrak listede, sekmede sayı", Tema.KendiGorunur(den) && !Tema.KendiGorunur(tablo.Parent) && haplar[4].Sayi == "5" && Den().Contains("Araç ruhsatı, evrak yok") && Den().Contains("kurum açma izin belgesi.pdf"));
                PolisAra(f, "yangın"); Beklenen("denetimde arama başlığı ve evrakı süzüyor", den.Liste.Items.Count == 2); PolisAra(f, "");
                var yeniEvrak = Path.Combine(Path.GetTempPath(), "pvden_" + Guid.NewGuid().ToString("N") + ".pdf"); File.WriteAllText(yeniEvrak, "x");
                den.Yukle("Araç ruhsatı", new[] { yeniEvrak }); for (int i = 0; i < 200 && !Den().Contains(Path.GetFileName(yeniEvrak)); i++) { Application.DoEvents(); System.Threading.Thread.Sleep(20); }
                Beklenen("evrak yüklenince listede ve seçili, aslı yerinde, işlem kaydedildi", (den.Liste.SelectedItem as DenetimSatiri)?.Evrak?.Baslik == "Araç ruhsatı" && File.Exists(yeniEvrak) && kayit.Last().Contains("1 denetim evrakı yüklendi")); File.Delete(yeniEvrak);
                f.Bolum(false); Beklenen("Polis Vakfı'na dönünce denetim sekmesi kalkıyor", !Tema.KendiGorunur(haplar[4]) && !Tema.KendiGorunur(den) && Adlar().Count > 5);

                // öğrenci penceresi: hata alanın altında, pencere açık
                using (var x = f.OgrenciFormu(null))
                {
                    var _ = x.Handle; PolisYaz(x, "Ad soyad", "Yaz Yeni"); PolisYaz(x, "TC kimlik no", "11111111111"); Bas(x, "Ekle");
                    Beklenen("sicilsiz Vakıf öğrencisi eklenmiyor", HataYazisi(x).Contains("Evde Destek"));
                    PolisYaz(x, "Sicil no", "654321"); Bas(x, "Ekle"); Pompala(400);
                    Beklenen("geçersiz TC alanın altında yazıyor, yazılanlar duruyor", HataYazisi(x).Contains("TC") && x.DialogResult == DialogResult.None && PvDepo.Yukle(kok).All(k => k.Ad != "Yaz Yeni"));
                    PolisYaz(x, "TC kimlik no", TcUret(77)); Bas(x, "Ekle"); Pompala(600);
                    Beklenen("doğru bilgiyle ekleniyor, klasörü açılıyor", x.DialogResult == DialogResult.OK && PvDepo.Yukle(kok).Any(k => k.Ad == "Yaz Yeni") && Directory.Exists(Path.Combine(kok, PvDepo.KlasorAdi("Yaz Yeni"))));
                }
                using (var x = f.OgrenciFormu(PolisSatir(f, "Can Deneme")))
                {
                    var _ = x.Handle; int soru = 0; MesajKutusu.OnizlemeYanit = k => { soru++; Bas(k, "Vazgeç"); };
                    PolisYaz(x, "Telefon", "0555 000 00 03"); x.Show(); x.Close();
                    Beklenen("kaydedilmemiş değişiklik varken kapatınca soruyor, Vazgeç pencereyi açık tutuyor", soru == 1 && x.Visible);
                    MesajKutusu.OnizlemeYanit = null; Bas(x, "Kaydet"); Pompala(600);
                    Beklenen("düzenleme kaydediliyor", PvDepo.Yukle(kok).First(k => k.Ad == "Can Deneme").Telefon == "0555 000 00 03");
                }
                var kaan = PolisSatir(f, "Kaan Şablon").Kisi; f.PasifYap(kaan.Ad, kaan.Tc, true); PolisBekle(f);
                Beklenen("pasife alınan Ayrılanlar'da seçili, klasörü taşındı", (int)Alan(f, "sekme") == 3 && tablo.Secili?.Kisi.Ad == "Kaan Şablon" && Directory.Exists(Path.Combine(kok, PvDepo.EskiKlasor, PvDepo.KlasorAdi("Kaan Şablon"))));
                f.PasifYap(kaan.Ad, kaan.Tc, false); PolisBekle(f);
                Beklenen("geri alınan Öğrenciler'de, klasörü yerinde", (int)Alan(f, "sekme") == 0 && tablo.Secili?.Kisi.Ad == "Kaan Şablon" && Directory.Exists(Path.Combine(kok, PvDepo.KlasorAdi("Kaan Şablon"))));
            }
            using (var f = PolisInceleme(false, null))
            {
                var liste = (PvIncelemeListesi)Alan(f, "liste"); string Dugme() => ((Buton)Alan(f, "ana")).Text; var ss = (List<PvSayfaSonuc>)Alan(f, "sayfalar");
                Beklenen("işaretlenmeyen ve seçilmeyen sayılmıyor", Dugme() == "5 belgeyi yerleştir");
                liste.SelectedIndex = liste.Satirlar.ToList().FindIndex(s => s.Onay); Tus(liste, Keys.Space); Beklenen("Boşluk adından bulunanı işaretliyor", Dugme() == "6 belgeyi yerleştir");
                f.OgrenciSec(ss[0], ss[0].Tani.Adaylar[1]); f.AySec(ss[1], DateTime.Today.ToString("yyyy-MM")); Beklenen("öğrencisi ve ayı seçilenler yerleşeceklere geçiyor", Dugme() == "8 belgeyi yerleştir" && !liste.Satirlar.Any(s => s.Baslik.StartsWith("Seçmeniz")));
            }
        }
        static void PolisBekle(PolisVakfiForm f) { Pompala(200); for (int i = 0; i < 300 && ((bool)Alan(f, "mesgul") || (bool)Alan(f, "taraniyor")); i++) Pompala(25); }

        static void DavranisEvrak(string kok)
        {
            var kisiler = new List<PvKisi> { new PvKisi { Ad = "Deniz Örnek", Tc = "10000000146", Veli = "Kemal Örnek" } };
            var gelen = Path.Combine(kok, "CLAUDE");
            Directory.CreateDirectory(gelen); Directory.CreateDirectory(Path.Combine(kok, PvDepo.KlasorAdi(kisiler[0].Ad), "2026"));
            PvDepo.Kaydet(kok, kisiler);
            File.WriteAllText(Path.Combine(gelen, "tarama1.pdf"), "sahte bordro"); File.WriteAllText(Path.Combine(gelen, "tarama2.pdf"), "tanınmayan");
            PvSayfaSonuc iyi() => new PvSayfaSonuc { Kaynak = Path.Combine(gelen, "tarama1.pdf"), Tani = new PvSayfaTani { Ogrenci = kisiler[0], Ay = "2026-11", Tur = PvTur.Bordro } };
            PvSayfaSonuc kotu() => new PvSayfaSonuc { Kaynak = Path.Combine(gelen, "tarama2.pdf"), Tani = new PvSayfaTani { Sorun = "tanınamadı" } };
            string durum() => string.Join("|", Directory.GetFiles(kok, "*", SearchOption.AllDirectories).Where(x => !x.EndsWith(".txt") && !x.EndsWith(".json")).Select(x => x.Substring(kok.Length)).OrderBy(x => x, StringComparer.Ordinal));
            string Yazi(Form f) => string.Join(" ", Hepsi(f).OfType<Label>().Select(x => x.Text)) + " " + string.Join(" ", Hepsi(f).OfType<PvIncelemeListesi>().SelectMany(x => x.Satirlar));
            var once = durum();
            using (var f = new PvEvrakForm(kok, 2, new List<PvSayfaSonuc> { iyi(), kotu() }, null))
            {
                var _ = f.Handle; var yazi = Yazi(f); f.Show(); Bas(f, "Vazgeç");
                Beklenen("Vazgeç denince hiçbir dosyanın adı değişmedi, kopya çıkmadı", durum() == once && !File.Exists(Path.Combine(gelen, "ADLANDIRMA.txt")) && !f.Degisti);
                Beklenen("Onaydan önce ne olacağı yazıyor", yazi.Contains("yeniden adlandırılır") && yazi.Contains("Henüz hiçbir dosyaya dokunulmadı"));
            }
            using (var f = new PvEvrakForm(kok, 1, new List<PvSayfaSonuc> { kotu() }, null))
                Beklenen("Yerleşecek evrak yoksa hiçbir dosyaya dokunulmadı, düğme kapalı", durum() == once && Yazi(f).Contains("Hiçbir dosyaya dokunulmadı") && !((Buton)Alan(f, "ana")).Enabled);
            using (var f = new PvEvrakForm(kok, 2, new List<PvSayfaSonuc> { iyi(), kotu() }, null))
            {
                var _ = f.Handle; Bekle(f.YerlestirIs()); var son = durum(); var yazi = Yazi(f);
                Beklenen("Yerleştir denince belge öğrencinin ay klasörüne yazıldı", son.Contains(@"\2026-11\") && yazi.Contains("1 belge yerleşti")); if (!yazi.Contains("1 belge yerleşti")) Console.WriteLine(yazi + "\n" + son);
                Beklenen("Yerleştir denince asıl dosyalar adlandırıldı, eski adlar kayıtta", !son.Contains("tarama1.pdf") && File.ReadAllText(Path.Combine(gelen, "ADLANDIRMA.txt")).Contains("tarama1.pdf"));
            }
            // Okuma durdurulunca hiçbir şeye dokunulmaz
            using (var f = new PvEvrakForm(kok, kisiler, Enumerable.Repeat(Path.Combine(gelen, "yok.pdf"), 150).ToList(), null))
            {
                once = durum(); f.Show(); Application.DoEvents(); f.Close(); for (int i = 0; i < 200 && f.Visible; i++) Pompala(25);
                Beklenen("okuma durdurulabiliyor, hiçbir dosyaya dokunulmuyor", !f.Visible && durum() == once && !f.Degisti);
            }
        }
    }
}
