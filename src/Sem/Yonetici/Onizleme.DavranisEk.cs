// Davranış denetimi: giriş, bilgisayar ekleme ve ana pencerede klavye. Çalıştırma: Onizleme.Davranis.cs başındaki komut.
using System;
using System.Drawing;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Sem.Ortak;
using Sem.Yonetici;

namespace Sem.Arayuz
{
    static partial class Onizleme
    {
        static partial void EkDavranislar(List<(string, Action)> l, string klasor)
        {
            l.Add(("görünüm", DavranisGorunum));
            l.Add(("giriş", DavranisGiris));
            l.Add(("notlar", DavranisNot));
            l.Add(("bilgisayar ekleme", DavranisEkle));
            l.Add(("ana pencere, klavye", AnaForm.DavranisKlavye));
            l.Add(("sem paylaş", DavranisPaylas));
            l.Add(("dosya kabulü", DavranisKabul));
            l.Add(("raporlar", DavranisRaporlar));
            l.Add(("polis vakfı, evde destek", DavranisPolis));
            l.Add(("sağlık, teşhis", DavranisSaglik));
            l.Add(("ayarlar, otomatik işler, güncellemeler", DavranisAyar));
            l.Add(("program, masaüstü, dosyalar, ekran", DavranisBakim));
            l.Add(("yazıcı, ağ, sorunlar, lisanslar, yedek", DavranisMerkez));
        }

        static string HataYazisi(Form f) => string.Join("|", Hepsi(f).OfType<Label>().Where(x => x.ForeColor == Renk.HataKoyu && x.Text != "").Select(x => x.Text));

        static double Karsitlik(Color a, Color b)
        {
            double K(int v) { double x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
            double P(Color c) => 0.2126 * K(c.R) + 0.7152 * K(c.G) + 0.0722 * K(c.B);
            double x1 = P(a), x2 = P(b); return (Math.Max(x1, x2) + 0.05) / (Math.Min(x1, x2) + 0.05);
        }

        static void DavranisGorunum()
        {
            var t = RenkTakimi.Koyu; var dusuk = new List<string>();
            void Olc(string ne, Color on, Color arka, double en) { var k = Karsitlik(on, arka); if (k < en) dusuk.Add(ne + " " + k.ToString("0.00")); }
            var zeminler = new[] { ("sayfa", t.Zemin), ("yüzey", t.Yuzey), ("yan menü", t.YanMenu), ("pasif alan", t.Alan), ("seçili satır", t.VurguZemin) };
            foreach (var (z, arka) in zeminler)
            {
                foreach (var (y, on) in new[] { ("yazı", t.Yazi), ("ikincil", t.Yazi2), ("mavi", t.Vurgu), ("yeşil", t.YesilKoyu), ("turuncu", t.TuruncuKoyu), ("kırmızı", t.HataKoyu) }) Olc(y + "/" + z, on, arka, 4.5);
                Olc("soluk/" + z, t.Yazi3, arka, z == "seçili satır" ? 4 : 4.5);
            }
            Olc("turuncu uyarı", t.TuruncuKoyu, t.TuruncuZemin, 4.5); Olc("kırmızı uyarı", t.HataKoyu, t.HataZemin, 4.5); Olc("hata kutusu", t.HataKoyu, t.HataKutu, 4.5); Olc("yeşil uyarı", t.YesilKoyu, t.YesilZemin, 4.5);
            var once = Renk.Takim; Renk.Takim = t; Olc("ana düğme", Color.White, Renk.Dolgu(t.Mavi), 4.5); Olc("sil düğmesi", Color.White, Renk.Dolgu(t.Hata), 4.5); Renk.Takim = once;
            foreach (var (n, c) in new[] { ("yeşil", t.Yesil), ("turuncu", t.Turuncu), ("kırmızı", t.Hata), ("mavi", t.Mavi) }) Olc("nokta " + n, c, t.Zemin, 3);
            Olc("yazı alanı kenarı", t.AlanKenar, t.Zemin, 3);
            Beklenen("koyu görünümde yazılar okunaklı " + string.Join(", ", dusuk), dusuk.Count == 0);

            // Açık pencereler değer eşleyerek çevrilir: aynı değerde iki renk olursa geri dönüşte karışır
            foreach (var x in new[] { RenkTakimi.Acik, t })
            {
                var ayni = typeof(RenkTakimi).GetFields().Where(f => !f.IsStatic && f.FieldType == typeof(Color) && f.Name != "Hover").GroupBy(f => (Color)f.GetValue(x)).Where(g => g.Count() > 1).Select(g => string.Join("=", g.Select(f => f.Name))).ToList();
                Beklenen((x.KoyuMu ? "koyu" : "açık") + " renkler birbirinden farklı " + string.Join(", ", ayni), ayni.Count == 0);
            }
            using (var f = new AyarlarForm(new YonetimAyar(), true, true, null))
            {
                var _ = f.Handle; string Renkler() => string.Join(",", Hepsi(f).Select(c => c.BackColor.ToArgb().ToString("X") + c.ForeColor.ToArgb().ToString("X")));
                Gorunus.Cevir(RenkTakimi.Acik, f); var acik = Renkler(); Gorunus.Cevir(t, f); var koyu = Renkler();
                Beklenen("açık pencere kapanmadan koyuya döner", f.BackColor == t.Zemin && koyu != acik && !Hepsi(f).Any(c => c.BackColor.A == 255 && c.BackColor.GetBrightness() > 0.6f));
                Gorunus.Cevir(RenkTakimi.Acik, f); Beklenen("açığa dönünce ilk hâlinin aynısı", Renkler() == acik);
            }
            Gorunus.Cevir(once);
        }

        static void DavranisGiris()
        {
            int kutu = 0; string yazi = "";
            MesajKutusu.OnizlemeYanit = k => { kutu++; yazi = string.Join(" ", Hepsi(k).OfType<Label>().Select(x => x.Text)); };
            using (var f = new GirisFormu(s => { throw new TimeoutException(); }, false))
            {
                for (int i = 0; i < 4; i++) { Yaz(f, "abc"); Calistir(f, "Giriş yap"); }
                Beklenen("hizmet cevap vermeyince 'şifre yanlış' denmiyor, deneme sayılmıyor", HataYazisi(f).Contains("cevap vermiyor") && f.DialogResult == DialogResult.None && kutu == 0);
            }
            using (var f = new GirisFormu(s => s == "doğru", false))
            {
                Calistir(f, "Giriş yap"); Beklenen("boş şifrede alan uyarısı", HataYazisi(f).Contains("Şifrenizi yazın"));
                Yaz(f, "a"); Calistir(f, "Giriş yap"); Beklenen("yanlış şifre alanın altında yazıyor, alan boşaldı", HataYazisi(f).Contains("Şifre yanlış") && Hepsi(f).OfType<Giris>().First().Text == "");
                Yaz(f, "b"); Beklenen("yazmaya başlayınca hata kalkıyor", HataYazisi(f) == "");
                Calistir(f, "Giriş yap"); Beklenen("ikinci yanlışta kalan hak yazıyor", HataYazisi(f).Contains("Bir hakkınız kaldı"));
                Yaz(f, "c"); Calistir(f, "Giriş yap"); Beklenen("üçüncü yanlışta neden kapandığı söyleniyor ve giriş verilmiyor", kutu == 1 && yazi.Contains("üç kez") && f.DialogResult == DialogResult.Cancel);
            }
            using (var f = new GirisFormu(s => s == "doğru", false)) { Yaz(f, "doğru"); Calistir(f, "Giriş yap"); Beklenen("doğru şifre girişi açıyor", f.DialogResult == DialogResult.OK); }
        }

        static void DavranisPaylas()
        {
            var giden = new List<string[]>(); bool hizmet = true;
            Sem.Ajan.PaylasForm Yeni(int d, int k) { giden.Clear(); hizmet = true; var x = Paylas(d, k); x.OnizlemeKanali = a => { if (hizmet) giden.Add(a); return hizmet; }; var _ = x.Handle; return x; }
            Buton Gonder(Form x) => Hepsi(x).OfType<Buton>().OrderByDescending(b => b.Width).First();
            using (var f = Yeni(0, 4))
            {
                Beklenen("boşken gönderilemiyor, nedeni yazıyor", !Gonder(f).Enabled && f.OnizlemeDurum.Contains("Dosya ekleyin"));
                f.OnizlemeNot("merhaba"); Beklenen("not yazınca sıradaki eksik: kişi", !Gonder(f).Enabled && f.OnizlemeDurum.Contains("Kime"));
                Tus(f.OnizlemeKutu("2"), Keys.Space); Beklenen("Boşluk tuşu kişiyi seçiyor, düğme açılıyor", f.OnizlemeSecili == "2" && Gonder(f).Enabled);
                Tus(f.OnizlemeKutu("2"), Keys.Enter); Beklenen("ikinci basış seçimi kaldırıyor", f.OnizlemeSecili == "" && !Gonder(f).Enabled);
            }
            using (var f = Yeni(3, 5))
            {
                Tus(f.OnizlemeDosyalar, Keys.Delete); f.OnizlemeTikla("1"); f.OnizlemeTikla("2");
                Bas(f, "Gönder (2 kişi)");
                Beklenen("seçilen iki kişiye, kalan iki dosyayla gidiyor", giden.Count == 2 && giden[0][0] == "GONDER" && giden[0][1] == "1" && giden[1][1] == "2" && giden[0][2].Split('\n').Length == 2);
                f.OnizlemeTikla("3"); Beklenen("gönderirken seçim değişmiyor", f.OnizlemeSecili == "1,2");
                Beklenen("kabul beklenirken öyle yazıyor", f.OnizlemeKisi("1").Contains("Onay") && f.OnizlemeDurum.Contains("kabul"));
                f.OnizlemeKanal("ILERLEME", "1", "1"); Beklenen("kabul edilince gönderiliyor yazıyor", f.OnizlemeKisi("1").StartsWith("Gönderiliyor"));
                f.OnizlemeKanal("BITTI", "1", "1", "2 dosya gönderildi"); f.OnizlemeKanal("BITTI", "2", "0", "Karşı tarafta reddedildi");
                Beklenen("ulaşmayan seçili kalıyor, yeniden gönder çıkıyor", f.OnizlemeSecili == "2" && Gonder(f).Text == "Yeniden gönder" && f.OnizlemeKisi("2") == "Reddetti");
                giden.Clear(); Bas(f, "Yeniden gönder"); Beklenen("yeniden gönderince yalnız ulaşmayana gidiyor", giden.Count == 1 && giden[0][1] == "2");
                f.OnizlemeKanal("BITTI", "2", "1", "2 dosya gönderildi"); Beklenen("bitince düğme Kapat oluyor", Gonder(f).Text == "Kapat" && f.OnizlemeDurum.Contains("2 dosya gönderildi"));
                f.OnizlemeTikla("3"); Beklenen("yeni kişi seçince yeniden Gönder oluyor", Gonder(f).Text == "Gönder" && Gonder(f).Enabled);
            }
            using (var f = Yeni(2, 3))
            {
                f.OnizlemeTikla("1"); Bas(f, "Gönder"); f.OnizlemeKanal("BITTI", "1", "1", "1 dosya gönderildi");
                Beklenen("eksik giden dosya gizlenmiyor", f.OnizlemeDurum.Contains("2 dosyadan 1"));
            }
            using (var f = Yeni(2, 3))
            {
                f.OnizlemeTikla("1"); Bas(f, "Gönder"); f.OnizlemeKanal("KOPTU");
                Beklenen("bağlantı kopunca beklemede kalmıyor", f.OnizlemeKisi("1") == "Bağlantı koptu" && f.OnizlemeDurum.Contains("koptu") && Gonder(f).Enabled);
                hizmet = false; Bas(f, "Gönder"); Beklenen("hizmet yoksa söylüyor", f.OnizlemeDurum.Contains("koptu") || f.OnizlemeDurum.Contains("ulaşılamadı"));
            }
            var gecici = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sem-onizleme-paylas", "silinecek.txt"); System.IO.File.WriteAllText(gecici, "x");
            using (var f = Yeni(1, 2))
            {
                f.OnizlemeEkle(gecici); f.OnizlemeTikla("1"); System.IO.File.Delete(gecici); Bas(f, "Gönder");
                Beklenen("silinmiş dosyayla gönderim başlamıyor, adı yazıyor", giden.Count == 0 && f.OnizlemeDurum.Contains("silinecek.txt yerinde değil"));
            }
        }

        static void DavranisKabul()
        {
            foreach (var (dugme, yanit, ac) in new[] { ("Kabul et ve aç", 1, true), ("Yalnız kaydet", 1, false), ("Reddet", 0, false), ("Yazdır", 3, false), ("Bu telefona her zaman izin ver", 2, false) })
            {
                int c = -9; bool acildi = false; Sem.Ajan.SoruKarti s = null;
                s = new Sem.Ajan.SoruKarti("mudur", "Galaxy A54 dosya gönderiyor", "- a.pdf  (10 KB)\nToplam 10 KB", 60, x => { c = x; acildi = s.AcIstendi; });
                using (s) { var _ = s.Handle; Bas(s, dugme); Beklenen("'" + dugme + "' doğru yanıtı veriyor", c == yanit && acildi == ac && s.Kimden == "Galaxy A54"); }
            }
            // Mesaj kartı: yanıt alanı, hata sonrası yazının korunması, gönderim
            var giden = new List<string[]>(); bool ulasir = true;
            using (var f = new Sem.Ajan.MetinKarti("Müdür", "Toplantı 15:00'te.", "ls:1", true) { OnizlemeKanali = a => { giden.Add(a); return ulasir; } })
            {
                var _ = f.Handle; Func<string, bool> var_ = m => Hepsi(f).OfType<Buton>().Any(b => b.Text == m && Tema.KendiGorunur(b)); Func<Giris> g = () => Hepsi(f).OfType<Giris>().First();
                int boy = f.Height; Bas(f, "Yanıtla"); Beklenen("mesajda Yanıtla yazma alanını açıyor", Tema.KendiGorunur(g()) && var_("Gönder") && f.Height > boy);
                Bas(f, "Gönder"); Beklenen("boş yanıt gönderilmiyor", giden.Count == 0);
                g().Text = "Geliyorum"; Bas(f, "Gönder"); Beklenen("yanıt gönderene gidiyor", giden.Count == 1 && giden[0].SequenceEqual(new[] { "GONDER", "ls:1", "", "Geliyorum" }) && var_("Gönderiliyor…"));
                Bas(f, "Gönderiliyor…"); Beklenen("ikinci basış yeniden göndermiyor", giden.Count == 1);
                f.KanalGeldi("KOPTU"); Beklenen("kopunca yazılan kalıyor, yeniden gönderilebiliyor", g().Text == "Geliyorum" && g().Enabled && var_("Gönder"));
                ulasir = false; Bas(f, "Gönder"); Beklenen("hizmet yoksa yazılan kalıyor", giden.Count == 2 && g().Text == "Geliyorum" && var_("Gönder"));
                ulasir = true; Bas(f, "Gönder"); f.KanalGeldi("BITTI", "ls:1", "1", ""); Beklenen("yanıt gidince yalnız sonuç kalıyor", !var_("Gönder") && !var_("Kapat") && Hepsi(f).OfType<Label>().Any(l => l.Text == "Yanıt gönderildi"));
            }
            using (var f = new Sem.Ajan.MetinKarti("Mücahit", "Servis 08:15'te.")) { var _ = f.Handle; Beklenen("yanıtlanamayan mesajda Yanıtla yok", !Hepsi(f).OfType<Buton>().Any(b => b.Text == "Yanıtla" && Tema.KendiGorunur(b)) && Hepsi(f).OfType<Buton>().Count(b => b.Text == "Kopyala" && Tema.KendiGorunur(b)) == 1); }
            // Uzun mesaj: ince çubuklu kutuda metnin tamamı durur
            var uzun = string.Concat(Enumerable.Repeat("Yarın sabah servis 08:15'te kalkıyor. ", 30));
            using (var f = new Sem.Ajan.MetinKarti("Müdür", uzun)) { var _ = f.Handle; Beklenen("uzun mesajın tamamı kartta, kaydırma çubuğu var", Hepsi(f).OfType<TextBox>().Any(t => t.Text == uzun && t.ReadOnly) && Hepsi(f).OfType<InceKaydirma>().Any()); }

            // Sem Paylaş: hata nedenine klavyeyle de ulaşılır
            using (var f = Paylas(1, 3))
            {
                f.OnizlemeKanali = a => true; var _ = f.Handle; Func<Buton> neden = () => Hepsi(f).OfType<Buton>().First(b => b.Text == "Neden?");
                f.OnizlemeTikla("2"); Beklenen("hata yokken 'Neden?' görünmüyor", !Tema.KendiGorunur(neden()));
                Bas(f, "Gönder"); f.OnizlemeKanal("BITTI", "2", "0", "Karşı taraf reddetti"); Beklenen("gönderilemeyince 'Neden?' klavyeyle ulaşılabilir", Tema.KendiGorunur(neden()) && neden().TabStop && neden().Enabled);
                Bas(f, "Yeniden gönder"); Beklenen("yeniden gönderirken 'Neden?' kalkıyor", !Tema.KendiGorunur(neden()));
            }
            using (var f = Paylas(1, 0)) { var _ = f.Handle; Beklenen("kimse yokken 'seçin' denmiyor", f.OnizlemeDurum == "Gönderilecek kimse bulunamadı."); }

            // Sorun bildir: hizmete ulaşılamazsa not kalır, yeniden gönderilebilir
            giden.Clear(); ulasir = false;
            using (var f = new Sem.Ajan.SorunForm(null, "") { OnizlemeKanali = a => { giden.Add(a); return ulasir; } })
            {
                var _ = f.Handle; Func<Buton> gonder = () => Hepsi(f).OfType<Buton>().First(b => b.Text == "Gönder");
                Bas(f, "Gönder"); Beklenen("boş sorun gönderilmiyor", giden.Count == 0 && f.OnizlemeDurum == "Ne olduğunu kısaca yazın.");
                f.OnizlemeNot("Yazıcı çalışmıyor"); Bas(f, "Gönder"); Beklenen("sorun gönderilemeyince not kalıyor", giden.Count == 1 && giden[0][0] == "SORUN" && giden[0][1] == "Yazıcı çalışmıyor" && gonder().Enabled && Hepsi(f).OfType<Giris>().First().Text == "Yazıcı çalışmıyor");
                ulasir = true; Bas(f, "Gönder"); Beklenen("yeniden denemede aynı bildirim kimliği gidiyor", giden.Count == 2 && giden[0].Last() == giden[1].Last() && !gonder().Enabled);
                f.Sonuc(false, giden[1].Last()); Beklenen("kaydedilemeyen sorun yeniden gönderilebiliyor", gonder().Enabled);
                f.OnizlemeNot("");
            }

            // Tepsi menüsü: her öğe kendi işini açar; paylaşım kapalıyken gönderme gizlenir, Gelenler kalır
            using (var m = new TepsiMenusu())
            {
                var acilan = new List<string>(); ToolStripItem rapor;
                var paylasim = Sem.Ajan.Ekran.TepsiDoldur(m, () => acilan.Add("p"), () => acilan.Add("k"), () => acilan.Add("g"), () => acilan.Add("r"), () => acilan.Add("s"), out rapor, null, () => acilan.Add("i"));
                foreach (ToolStripItem o in m.Items) o.PerformClick();
                Beklenen("tepsi menüsünde her öğe kendi işini açıyor", string.Concat(acilan) == "pkgirs" && rapor.Text == "Raporlar");
                Beklenen("paylaşım kapanınca yalnız gönderme ve klasör gizleniyor", paylasim.Select(o => o.Text).SequenceEqual(new[] { "Dosya gönder…", "Sem Dosyalar" }));
            }

            // Yapılacaklar listesi: dosya kilitliyken eski yedek asıl listenin üstüne yazılmaz
            var eskiKlasor = IslerDeposu.Klasor; var isKlasor = Path.Combine(Path.GetTempPath(), "sem_davranis_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(isKlasor);
            try
            {
                IslerDeposu.Klasor = isKlasor; var dosya = Path.Combine(isKlasor, "isler.txt");
                Action<int> ekle = n => IslerDeposu.Ekle(new Sem.Mantik.IsKaydi { Id = n.ToString(), Ad = "iş " + n, Tarih = DateTime.Today }, false);
                Func<string> idler = () => string.Join(",", IslerDeposu.OkuKesin().Select(k => k.Id));
                ekle(1); ekle(2); ekle(3);
                bool hata = false; using (new FileStream(dosya, FileMode.Open, FileAccess.Read, FileShare.None)) try { ekle(4); } catch (IOException) { hata = true; }
                Beklenen("liste kilitliyken ekleme hata veriyor, iş kaybolmuyor", hata && idler() == "1,2,3");
                var kilit = new FileStream(dosya, FileMode.Open, FileAccess.Read, FileShare.None);
                using (new System.Threading.Timer(z => kilit.Dispose(), null, 60, -1)) ekle(4);
                Beklenen("kısa kilitte yeniden deneyip ekliyor", idler() == "1,2,3,4");
                File.WriteAllText(dosya, ""); Beklenen("yarım kalan dosyada yedek okunuyor", idler() == "1,2,3");
                File.Delete(dosya); ekle(5); Beklenen("dosya yoksa yedekten sürüyor", idler() == "1,2,3,5");
            }
            finally { IslerDeposu.Klasor = eskiKlasor; Directory.Delete(isKlasor, true); }
        }

        /// <summary>Rapor pencereleri için ağa çıkmayan kanal.</summary>
        class SahteKanal : IRaporKanal
        {
            public readonly List<Mesaj> Giden = new List<Mesaj>(); public Func<Mesaj, Mesaj> Cevap = m => Mesaj.Basari();
            public Mesaj Gonder(Mesaj m, int zaman) { lock (Giden) Giden.Add(m); return Cevap(m); }
            public string Ad => "sahte";
        }

        static void Bekle(Func<bool> oldu) { for (int i = 0; i < 400 && !oldu(); i++) { Application.DoEvents(); System.Threading.Thread.Sleep(5); } }

        static void DavranisRaporlar()
        {
            RaporGorunumu.OnizlemeDurum = SahteRaporDurumu();
            using (var p = new RaporPenceresi(null))
            {
                p.CreateControl(); var _ = p.Handle; var g = p.Gorunum; g.OnizlemeSec("r4"); var t = g.OnizlemeTablo; int hepsi = t.Items.Count;
                var bas = Hepsi(p).OfType<TabloBaslik>().First();
                Tus(bas, Keys.Right); Tus(bas, Keys.Right); Tus(bas, Keys.Enter);
                var b = t.Items.Cast<RKayit>().Where(k => k.Bitis != "").Select(k => k.Bitis).ToList();
                Beklenen("başlıkta oklar ve Enter bitişe göre sıralıyor, seçim korunuyor", b.SequenceEqual(b.OrderBy(x => x, StringComparer.Ordinal)) && t.Secili?.Id == "r4");
                Tus(bas, Keys.Enter); Beklenen("ikinci basış sırayı ters çeviriyor", bas.SiraTers);
                g.AraKutusu.Text = "zehra"; Bekle(() => t.Items.Count < hepsi); Beklenen("arama süzüyor", t.Items.Count > 0 && t.Items.Cast<RKayit>().All(k => k.Ad.StartsWith("Zehra")));
                g.AraKutusu.Text = "olmayan biri"; Bekle(() => t.Items.Count == 0); Beklenen("sonuç yoksa liste boş, nedeni yazıyor", t.Items.Count == 0 && t.BosBaslik != "");
                g.AraKutusu.Text = ""; Bekle(() => t.Items.Count == hepsi); Beklenen("arama silinince liste geri geliyor", t.Items.Count == hepsi);
                Beklenen("görünmeyen sekmeler odak almıyor", g.OnizlemeSekmeler.Count > 0 && Hepsi(p).OfType<Hap>().Where(h => h.Tag is string && !g.OnizlemeSekmeler.Contains(h)).All(h => !Tema.KendiGorunur(h)));
                g.OnizlemeDurumGeldi(null, "Rapor bilgisayarı ağda görünmüyor.", false);
                Beklenen("bağlantı kopunca son liste duruyor ve alt satırda söyleniyor", t.Items.Count == hepsi && g.OnizlemeAltYazi.Contains("listesi gösteriliyor"));
                g.OnizlemeDurumGeldi(null, "Bu bilgisayarın raporları açma izni yok.", true);
                Beklenen("izin kaldırılınca liste ve ayrıntılar boşalıyor", t.Items.Count == 0 && t.BosAlt.Contains("izni yok"));
            }
            var kayit = SahteRaporDurumu().Kayitlar.First(k => k.Id == "r4");
            using (var f = new VeliForm(null, kayit, "Ayşe Kılıç", "0532 000 00 00", "", ""))
            {
                int cagri = 0; string adres = ""; f.KaydetIs = (v, tl, a) => { cagri++; adres = a; return cagri == 1 ? "Rapor bilgisayarı cevap vermedi" : ""; };
                Hepsi(f).OfType<Giris>().Last().Text = "Örnek Mah.\r\nDeneme Sok. 5"; Calistir(f, "Kaydet");
                Beklenen("veli bilgisi kaydedilemezse pencere açık, yazılanlar duruyor", f.DialogResult == DialogResult.None && HataYazisi(f).Contains("cevap vermedi") && f.Adres != "");
                Calistir(f, "Kaydet"); Beklenen("yeniden kaydedince kapanıyor, adres tek satır gidiyor", f.DialogResult == DialogResult.OK && adres == "Örnek Mah. Deneme Sok. 5");
            }
            var kontrol = SahteRaporDurumu().Kayitlar.First(k => k.Durum == "kontrol"); var kanal = new SahteKanal();
            using (var f = new RaporKontrolForm(kanal, kontrol, new List<(string, string)>(), true))
            {
                var _ = f.Handle; var alan = Hepsi(f).OfType<Giris>().ToDictionary(x => x.Kutu.AccessibleName);
                int Karar() { lock (kanal.Giden) return kanal.Giden.Count(m => m.Komut == "RAPOR_KARAR"); }
                Hepsi(f).OfType<Segmentli>().First().Secili = 0; alan["Ad soyad"].Text = "Elif"; Bas(f, "Arşivle");
                Beklenen("soyadı eksikken alanın altında yazıyor, gönderilmiyor", HataYazisi(f).Contains("Ad ve soyadı") && alan["Ad soyad"].Hatali && Karar() == 0);
                alan["Ad soyad"].Text = "Elif Yıldırım"; Beklenen("yazınca hata kalkıyor", HataYazisi(f) == "");
                alan["TC kimlik no"].Text = "12345678901"; Bas(f, "Arşivle"); Beklenen("geçersiz TC gönderilmiyor", HataYazisi(f).Contains("TC kimlik no") && Karar() == 0);
                alan["TC kimlik no"].Text = ""; alan["Rapor tarihi"].Text = "35.13.2026"; Bas(f, "Arşivle"); Beklenen("bozuk tarih gönderilmiyor", HataYazisi(f).Contains("gg.aa.yyyy") && Karar() == 0);
                alan["Rapor tarihi"].Text = "02.06.2026"; alan["Bitiş tarihi"].Text = "";
                Beklenen("ÇÖZGER'de boş bitişin ne olacağı önceden yazıyor", Hepsi(f).OfType<Label>().Any(x => x.Text.Contains("01.06.2027")));
                kanal.Cevap = m => Mesaj.Hata("Disk dolu"); Calistir(f, "Arşivle"); Beklenen("kayıt hatasında pencere açık kalıyor", f.DialogResult == DialogResult.None && HataYazisi(f).Contains("Disk dolu"));
                kanal.Cevap = m => Mesaj.Basari(); Calistir(f, "Arşivle ve sonraki"); Mesaj son; lock (kanal.Giden) son = kanal.Giden.Last(m => m.Komut == "RAPOR_KARAR");
                Beklenen("arşivle ve sonrakine geç: bitiş bir yıl, tür ve ad doğru gidiyor", f.DialogResult == DialogResult.OK && f.Sonraki && son["bitis"] == "2027-06-01" && son["tarih"] == "2026-06-02" && son["tur"] == "ÇÖZGER" && son["ad"] == "Elif Yıldırım" && son["islem"] == "kaydet");
            }
            var ds = SahteRaporDurumu(); ds.Atlananlar.Add(new RAtlanan { Id = "a1", Neden = "Rapor değil", Dosya = "a.pdf", Tarih = Zaman(-1, 15), Gonderen = "Ela" }); ds.Atlananlar.Add(new RAtlanan { Id = "a2", Neden = "Okunamadı", Dosya = "b.pdf", Tarih = Zaman(-1, 14), Gonderen = "Ela" });
            var ka = new SahteKanal { Cevap = m => Mesaj.Hata("Bağlantı koptu") };
            using (var f = new RaporAtlananForm(ka, ds, (a, b) => { }))
            {
                var _ = f.Handle; var satirlar = Hepsi(f).OfType<RaporSatiri>().OrderBy(s => s.Top).ToList();
                Tus(satirlar[1], Keys.Enter); Beklenen("atlananlarda klavyeyle seçiliyor", satirlar[1].Secili && !satirlar[0].Secili);
                Bas(f, "Yok say"); Bekle(() => HataYazisi(f) != ""); Beklenen("işlem olmazsa dosya listede ve seçili kalıyor", HataYazisi(f).Contains("Bağlantı koptu") && Hepsi(f).OfType<RaporSatiri>().Count() == 2 && ka.Giden.Last()["id"] == "a2");
            }
            bool iptal; using (var f = new RaporAktarimForm("İçe aktar")) { var _ = f.Handle; f.Ilerle(3, 10, "2 eklendi"); f.Close(); iptal = f.Iptal.IsCancellationRequested && !f.IsDisposed; f.Bitir(); }
            Beklenen("içe aktarırken pencereyi kapatmak işi yarıda bırakmıyor, düzgün durduruyor", iptal);
            Beklenen("belirgin kısa öğrenci listesi soruluyor, benzer uzunluk sorulmuyor", OgrenciListesiGovdesi.Kisa(112, 40) && !OgrenciListesiGovdesi.Kisa(112, 108) && !OgrenciListesiGovdesi.Kisa(0, 5));
            var pcler = RaporPcleri(); var sec = new RaporKurulumForm(pcler, new YonetimAyar(), null, null, (a, b) => { });
            using (sec)
            {
                var _ = sec.Handle; var sat = Hepsi(sec).OfType<RaporSatiri>().ToList(); var ileri = Hepsi(sec).OfType<Buton>().First(x => x.Text == "İleri");
                Beklenen("eski sürümdeki bilgisayar seçilemiyor, uygun olan ilk bilgisayar seçili geliyor", sat.Count(s => !s.Enabled) == 1 && sat.Count(s => s.Secili) == 1 && ileri.Enabled);
                var iki = sat.Where(s => s.Enabled).ElementAt(1); Tus(iki, Keys.Space); Beklenen("Boşluk tuşu başka bilgisayarı seçiyor", iki.Secili && sat.Count(s => s.Secili) == 1);
            }
            RaporGorunumu.OnizlemeDurum = null;
        }

        static void DavranisEkle()
        {
            int cagri = 0;
            using (var f = new BilgisayarEkleForm(ip => { cagri++; return ip.EndsWith(".5") ? "" : "Ulaşılamadı."; }))
            {
                Yaz(f, "192.168"); Calistir(f, "Ekle"); Beklenen("bozuk adres ağa hiç sorulmuyor", cagri == 0 && HataYazisi(f) != "");
                Yaz(f, "192.168.1.9"); Calistir(f, "Ekle"); Beklenen("ulaşılamayınca pencere açık, adres duruyor", cagri == 1 && f.DialogResult == DialogResult.None && Hepsi(f).OfType<Giris>().First().Text == "192.168.1.9");
                Yaz(f, "192.168.1.5"); Calistir(f, "Ekle"); Beklenen("bulununca pencere kapanıyor", cagri == 2 && f.DialogResult == DialogResult.OK);
            }
        }
    }
}

namespace Sem.Yonetici
{
    public partial class AnaForm
    {
        internal static void DavranisKlavye()
        {
            Action<string, bool> bak = (n, t) => Sem.Arayuz.Onizleme.Denetle(n, t);
            using (var f = DavranisFormu(true))
            {
                var sira = f.liste.Sirali.Select(p => p.Ad).ToList(); Action<Keys> tus = k => Sem.Arayuz.Onizleme.Tus(f.liste, k);
                tus(Keys.Home); bak("Home ilk bilgisayarı seçer", f.SeciliAdlar == sira[0]);
                tus(Keys.Down); bak("aşağı ok sonrakini seçer", f.SeciliAdlar == sira[1]);
                tus(Keys.Down | Keys.Shift); tus(Keys.Down | Keys.Shift); bak("Shift ile aralık büyür", f.kartlar.Values.Count(k => k.Secili) == 3);
                tus(Keys.End); bak("End yalnız son bilgisayarı seçer", f.SeciliAdlar == sira.Last());
                tus(Keys.Up | Keys.Control); tus(Keys.Space); bak("Ctrl+ok ve boşluk seçime ekler", f.kartlar.Values.Count(k => k.Secili) == 2);
                tus(Keys.A | Keys.Control); bak("Ctrl+A hepsini seçer", f.kartlar.Values.All(k => k.Secili));
                Message m = default(Message);
                f.ProcessCmdKey(ref m, Keys.Escape); bak("Esc seçimi kaldırır", f.SeciliAdlar == "");
                bak("Tab ile listeye girilebilir", f.liste.TabStop && f.liste.CanSelect || !f.Visible && f.liste.TabStop);
            }
            using (var f = DavranisFormu(true))
            {
                f.kartlar["KURUCU"].Secili = true; f.SecimGuncelle();
                var ic = Sem.Arayuz.Onizleme.Hepsi(f.denetci).OfType<Sem.Arayuz.Buton>().Select(b => b.Text).ToList();
                bak("kapalı bilgisayarda yalnız yapılabilen işler var", ic.Contains("Uyandır") && !ic.Contains("Ekranı gör") && !ic.Contains("Dosya gönder"));
            }
        }
    }
}
