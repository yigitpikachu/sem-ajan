// Merkez sayfaları (Yazıcı, İnternet ve ağ, Sorunlar, Lisanslar), yedek ve tekrarlayan duyuru: sahneler ve davranış denetimleri. Veriler uydurma.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Sem.Ortak;
using Sem.Yonetici;

namespace Sem.Arayuz
{
    static partial class Onizleme
    {
        static List<Izleme.Sorun> SahteSorunlar(string klasor)
        {
            string Resim(string ad, int no) { var y = Path.Combine(klasor, ad + ".jpg"); using (var b = SahteEkran(no)) b.Save(y, System.Drawing.Imaging.ImageFormat.Jpeg); return y; }
            string Dosya(string ad) { var y = Path.Combine(klasor, ad + ".txt"); File.WriteAllText(y, "pc=" + ad); return y; }
            var uzun = "Sabah bilgisayarı açtığımda Word belgelerim açılmadı. Önce \"bu dosya başka bir kullanıcı tarafından kullanılıyor\" dedi, sonra program kendiliğinden kapandı. Bilgisayarı iki kez yeniden başlattım, aynı şey oldu. Bireysel eğitim programlarını yarın veliye vermem gerekiyor, o yüzden acil bakabilirseniz sevinirim. Dosyalar Belgeler klasöründe, 2026-2027 klasörünün içinde.";
            return new List<Izleme.Sorun>
            {
                new Izleme.Sorun { Dosya = Dosya("a"), Pc = "Öğretmen", PcAd = "OGRETMEN", Zaman = Z(DateTime.Now.AddMinutes(-25)), Kullanici = "ogretmen", Not = "Yazıcı kâğıt sıkıştı diyor, çıktı alamıyorum.", Yazici = "Canon LBP6030: kâğıt sıkışması", Saglik = "Disk %71 dolu", Resim = Resim("a", 7), Durum = "" },
                new Izleme.Sorun { Dosya = Dosya("b"), Pc = "Duyu Bütünleme ve Fizik Tedavi Uygulama Odası", PcAd = "DUYU", Zaman = Z(DateTime.Now.AddHours(-3)), Kullanici = "duyu", Not = uzun, Yazici = "", Saglik = "Disk %93 dolu, bellek %88 dolu", Resim = "", Durum = "" },
                new Izleme.Sorun { Dosya = Dosya("c"), Pc = "İdare (Ela)", PcAd = "IDARE-ELA", Zaman = Z(DateTime.Today.AddDays(-2).AddHours(10)), Kullanici = "idare", Not = "", Yazici = "", Saglik = "", Resim = Resim("c", 3), Durum = "goruldu" },
            };
        }

        static void MerkezSahneleri(List<(string, Func<Bitmap>)> l)
        {
            T Form<T>(AnaForm f) where T : Control => Hepsi(f).OfType<T>().First();
            void MudurKapali(List<Pc> pl) { var m = pl.First(p => p.Ad == "MUDUR"); m.Acik = false; }
            l.Add(("76-yazici-sayfa", () => CanliSayfa(3)));
            l.Add(("76b-yazici-son-baskilar", () => CanliSayfa(3, "", null, f => Form<BaskiForm>(f).OnizlemeSekme(2))));
            l.Add(("76c-yazici-okunamadi", () => CanliSayfa(3, "hata")));
            l.Add(("76d-yazici-kucuk-ekran", () => CanliSayfa(3, "", null, f => Form<BaskiForm>(f).OnizlemeSekme(1), 1092, 580)));
            l.Add(("77-internet-ve-ag-sayfa", () => CanliSayfa(4)));
            l.Add(("77b-agdaki-cihazlar", () => CanliSayfa(4, "", null, f => Form<AgForm>(f).OnizlemeSekme(1))));
            l.Add(("77c-internet-mudur-kapali", () => CanliSayfa(4, "", MudurKapali)));
            l.Add(("77d-internet-okunamadi", () => CanliSayfa(4, "hata")));
            l.Add(("77e-internet-kucuk-ekran", () => CanliSayfa(4, "", null, null, 1092, 580)));
            Bitmap Sorun(int sec, int en = Olcu.AnaGenislik, int boy = Olcu.AnaYukseklik)
            {
                var k = Path.Combine(Path.GetTempPath(), "sem-onizleme-sorunlar"); Directory.CreateDirectory(k); var s = sec < 0 ? new List<Izleme.Sorun>() : SahteSorunlar(k); Izleme.OnizlemeSorunlar = () => s;
                try { return CanliSayfa(5, "", null, f => { if (sec > 0) Form<SorunlarForm>(f).Controls.Cast<Control>().SelectMany(Hepsi).OfType<TabloKutusu>().First().Liste.SelectedIndex = sec; }, en, boy); } finally { Izleme.OnizlemeSorunlar = null; }
            }
            l.Add(("78-sorunlar-sayfa", () => Sorun(-1)));
            l.Add(("78b-sorunlar-liste", () => Sorun(0)));
            l.Add(("78c-sorunlar-uzun-not", () => Sorun(1, 1092, 580)));
            l.Add(("79-lisanslar-sayfa", () => CanliSayfa(6)));
            l.Add(("79b-lisanslar-okunamadi", () => CanliSayfa(6, "hata")));
            l.Add(("79c-lisanslar-acik-yok", () => CanliSayfa(6, "", pl => pl.ForEach(p => p.Acik = false))));
        }

        static void DavranisMerkez()
        {
            int sorulan = 0; string soru = "", bas = null; var eskiYanit = MesajKutusu.OnizlemeYanit; var eskiCevap = Baglanti.OnizlemeCevap;
            MesajKutusu.OnizlemeYanit = f => { sorulan++; soru = string.Join(" ", Hepsi(f).Select(c => c.Text)); if (bas != null) Bas(f, bas); };
            Baglanti.OnizlemeCevap = SahteCevap; Senaryo = "";
            T Ac<T>(T f) where T : ModernForm { Hazir(f); gosterildi.Invoke(f, new object[] { EventArgs.Empty }); return f; }
            int Gonderi(string komut) { lock (Gonderilen) return Gonderilen.Count(m => m.Komut == komut); }
            Mesaj Son(string komut) { lock (Gonderilen) return Gonderilen.LastOrDefault(m => m.Komut == komut); }
            string Yazan(Control c) => c.AccessibleName ?? "";
            var pl = SahtePcler(); var mudur = pl.First(p => p.Ad == "MUDUR"); mudur.SonDurum["yonetici"] = "1"; mudur.SonDurum["internet_olcum"] = Z(DateTime.Now.AddMinutes(-2));
            var gecici = Path.Combine(Path.GetTempPath(), "sem_davranis_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(gecici);
            Beklenen("Denetim gerçek Sem klasörüne yazmaz", Depo.OnizlemeKlasoru != null);
            try
            {
                lock (Gonderilen) Gonderilen.Clear();
                using (var f = Ac(new BaskiForm(pl.Where(p => p.Acik).ToList(), mudur)))
                {
                    Bekle(() => f.BaslikBilgi != "" && Tema.KendiGorunur(((TonerSeridi)Alan(f, "toner")).Degisti)); var t = (TabloKutusu)Alan(f, "yazicilar"); var b = (TabloKutusu)Alan(f, "bilgisayarlar");
                    int Topla(TabloKutusu k) => k.Satirlar.Sum(s => Convert.ToInt32(s.Hucreler[1].Sira));
                    Beklenen("Yazıcı: yazıcı ve bilgisayar toplamları aynı", Topla(t) > 0 && Topla(t) == Topla(b) && f.BaslikBilgi.Contains(Izleme.Sayi(Topla(t))));
                    Bas(f, "Toner değişti…"); Beklenen("Yazıcı: toner değişimi önce sorar", sorulan == 1 && Gonderi("TONER_DEGISTI") == 0);
                    bas = "Toner değişti"; Bas(f, "Toner değişti…"); bas = null; Bekle(() => Gonderi("TONER_DEGISTI") == 1); Beklenen("Yazıcı: onaylanınca bir kez gönderilir", Gonderi("TONER_DEGISTI") == 1);
                }
                using (var f = Ac(new BaskiForm(pl.Where(p => p.Acik).ToList(), null)))
                { Bekle(() => ((TonerSeridi)Alan(f, "toner")).Ad.Contains("yok")); Beklenen("Yazıcı: Müdür kapalıyken toner düğmesi yok", !Tema.KendiGorunur(((TonerSeridi)Alan(f, "toner")).Degisti)); }

                using (var f = Ac(new AgForm(null, pl))) { Pompala(50); Beklenen("Ağ: Müdür kapalıyken aylık rapor kapalı", !((Buton)Alan(f, "rapor")).Enabled); }
                using (var f = Ac(new AgForm(mudur, pl)))
                {
                    Bekle(() => f.BaslikBilgi != ""); var s = (SonucBasligi)Alan(f, "sonuc"); Beklenen("Ağ: yeni ölçümde bağlı yazar", Yazan(s).StartsWith("İnternet bağlı"));
                    f.OnizlemeSekme(1); var t = (TabloKutusu)Alan(f, "liste"); Beklenen("Ağ: yeni cihaz en üstte ve seçili", ((string[])t.Secili.Etiket)[6] == "y");
                    Bas(f, "Tanıdık say"); Bekle(() => Gonderi("RADAR_DEGISTIR") == 1); var m = Son("RADAR_DEGISTIR"); Beklenen("Ağ: yalnız seçili cihaz tanıdık sayılır", m != null && m["islem"] == "tamam" && m["mac"] == "aa:bb:cc:00:00:03");
                    Pompala(200); sorulan = 0; Cagir(f, "HepsiTanidik"); Beklenen("Ağ: hepsini tanıdık saymadan önce sorar", sorulan == 1 && Gonderi("RADAR_DEGISTIR") == 1);
                }
                mudur.SonDurum["internet_olcum"] = Z(DateTime.Now.AddHours(-3));
                using (var f = Ac(new AgForm(mudur, pl))) { Bekle(() => f.BaslikBilgi != ""); Beklenen("Ağ: ölçüm eskiyse 'bağlı' denmez", Yazan((Control)Alan(f, "sonuc")).StartsWith("Ölçüm güncel değil")); }

                var sorunlar = SahteSorunlar(gecici); Izleme.OnizlemeSorunlar = () => sorunlar.Where(x => File.Exists(x.Dosya)).ToList(); var kayit = new List<string>();
                using (var f = Ac(new SorunlarForm { Kaydet = (a, b) => kayit.Add(a), PcBul = ad => null }))
                {
                    var t = Hepsi(f).OfType<TabloKutusu>().First(); Beklenen("Sorunlar: ilk bildirim seçili gelir", t.Satirlar.Count == 3 && t.Liste.SelectedIndex == 0 && f.BaslikBilgi == "2 yeni, 1 görüldü");
                    t.Liste.SelectedIndex = 1; Beklenen("Sorunlar: uzun notun tamamı yazılır", Hepsi(f).Any(c => c.AccessibleName == sorunlar[1].Not)); t.Liste.SelectedIndex = 0;
                    sorulan = 0; Bas(f, "Çözüldü…"); Beklenen("Sorunlar: çözüldü demeden önce sorar, dosya durur", sorulan == 1 && File.Exists(sorunlar[0].Dosya) && File.Exists(sorunlar[0].Resim));
                    bas = "Çözüldü"; Bas(f, "Çözüldü…"); bas = null; Beklenen("Sorunlar: onaylanınca yalnız o bildirim kalkar", !File.Exists(sorunlar[0].Dosya) && File.Exists(sorunlar[1].Dosya) && t.Satirlar.Count == 2 && kayit.Count == 1);
                }
                Izleme.OnizlemeSorunlar = null;

                using (var f = Ac(new LisansForm(pl)))
                {
                    var s = (Control)Alan(f, "sonuc"); Bekle(() => Yazan(s).Contains("sorunu var")); int kapali = pl.Count(p => !p.Acik);
                    Beklenen("Lisanslar: sorunlu ve kapalı ayrı sayılır", Yazan(s).StartsWith("1 bilgisayarda lisans sorunu var") && Yazan(s).Contains(kapali + " kapalı"));
                }
                Beklenen("Lisanslar: Office kurulu değilse sorun değil, okunamayan sorun sayılmaz", LisansForm.OfficeHali("Kurulu değil") == LisansForm.Hal.Yok && LisansForm.OfficeHali("") == LisansForm.Hal.Okunamadi && LisansForm.WindowsHali("Etkin değil (deneme süresi)") == LisansForm.Hal.Sorun);
                Senaryo = "hata"; using (var f = Ac(new LisansForm(pl))) { var s = (Control)Alan(f, "sonuc"); Bekle(() => Yazan(s).StartsWith("Lisanslar okunamadı")); Beklenen("Lisanslar: ulaşılamayan 'sorunlu' sayılmaz", Yazan(s).StartsWith("Lisanslar okunamadı") && !Yazan(s).Contains("sorunlu")); }
                Senaryo = "";

                Directory.CreateDirectory(Path.Combine(gecici, "Güncel", "Belgeler")); Directory.CreateDirectory(Path.Combine(gecici, "Eski", "2026-12-01", "Belgeler"));
                File.WriteAllText(Path.Combine(gecici, "Güncel", "Belgeler", "İzin.txt"), "x"); File.WriteAllText(Path.Combine(gecici, "Eski", "2026-12-01", "Belgeler", "İzin.txt"), "x"); File.WriteAllText(Path.Combine(gecici, "Güncel", "Belgeler", "liste.txt"), "x");
                string gonderilen = ""; var yf = new YedekForm(gecici, "PC", (y, r) => gonderilen = r);
                using (yf)
                {
                    Hazir(yf); yf.Doldur(); var t = Hepsi(yf).OfType<TabloKutusu>().First(); Bekle(() => t.Satirlar.Count == 3); var geri = Hepsi(yf).OfType<Buton>().First(b => b.Text == "Geri gönder…");
                    Beklenen("Yedek: son hâl ve eski sürüm birlikte, seçim yokken düğmeler kapalı", t.Satirlar.Count == 3 && !geri.Enabled);
                    Hepsi(yf).OfType<Giris>().First().Text = "izin"; Bekle(() => t.Satirlar.Count == 2); Beklenen("Yedek: arama İ/i ayırmaz", t.Satirlar.Count == 2);
                    t.Liste.SelectedIndex = 0; Bas(yf, "Geri gönder…"); Beklenen("Yedek: seçili dosya gönderilir", gonderilen == @"Belgeler\İzin.txt");
                }
                using (var z = new DuyuruYazForm(2, "", new[] { "A", "B" }, true))
                {
                    Hazir(z); var zaman = Hepsi(z).OfType<Segmentli>().First(x => x.AccessibleName == "Ne zaman"); var ta = Hepsi(z).OfType<TekrarAlani>().First();
                    Beklenen("Duyuru: açılışta hemen gönderilir, hafta alanı gizli", z.Tekrar == null && !Tema.KendiGorunur(ta)); int kisaY = z.Height;
                    Hepsi(z).OfType<Giris>().ElementAt(1).Text = "Deneme"; zaman.Secili = 1;
                    Beklenen("Duyuru: her hafta seçilince gün ve saat görünür, düğme Ekle olur", z.Tekrar == ta && Tema.KendiGorunur(ta) && z.Height != kisaY && Hepsi(z).OfType<Buton>().Any(x => x.Text == "Ekle"));
                    var g = Hepsi(ta).OfType<Giris>().ToList(); g[0].Text = "25:99"; g[1].Text = "01.01.2020"; Bas(z, "Ekle"); Beklenen("Tekrarlayan duyuru: hatalı saat ve geçmiş tarih kabul edilmez", z.DialogResult != DialogResult.OK && g[0].Hatali && g[1].Hatali);
                    g[0].Text = "9:05"; g[1].Text = ""; Hepsi(ta).OfType<Segmentli>().First().Secili = 6; Bas(z, "Ekle"); Beklenen("Tekrarlayan duyuru: pazar, 09:05, süresiz", z.DialogResult == DialogResult.OK && z.Tekrar.Gun == 0 && z.Tekrar.Saat == new TimeSpan(9, 5, 0) && z.Tekrar.Bitis == null);
                }
                var gelen = Sem.Arayuz.Onizleme.SahteGelenler();
                using (var gf = new Sem.Ajan.GelenlerForm(() => gelen, () => gelen = new System.Collections.Generic.List<Sem.Mantik.Gelen>()))
                {
                    var _ = gf.Handle; Beklenen("Gelenler: hepsi, en yenisi üstte", gf.Liste.Items.Count == 6 && gf.Liste.Items[0].ToString().StartsWith("Bugün, Müdür"));
                    Hepsi(gf).OfType<Segmentli>().First().Secili = 1; Beklenen("Gelenler: yalnız dosyalar", gf.Liste.Items.Count == 3);
                    MesajKutusu.OnizlemeYanit = k => Bas(k, "Vazgeç"); Bas(gf, "Temizle…"); Beklenen("Gelenler: vazgeçince silinmez", gelen.Count == 6);
                    MesajKutusu.OnizlemeYanit = k => Bas(k, "Temizle"); Bas(gf, "Temizle…"); Beklenen("Gelenler: temizlenir", gelen.Count == 0 && gf.Liste.Items.Count == 0);
                }
                using (var kl = new KayitListesi { Size = new System.Drawing.Size(400, 300) })
                {
                    var _ = kl.Handle; foreach (var (gg, tur) in new[] { (-2, 0), (-1, 2), (-1, 1), (0, 0), (0, 2) }) kl.Ekle(new KayitListesi.Oge { Zaman = DateTime.Today.AddDays(gg), Metin = "x" + gg, Tur = tur });
                    Beklenen("Etkinlik: günlere ayrılır, en yeni üstte", kl.Items.Count == 8 && kl.Items[0].ToString() == "Bugün" && kl.Items[3].ToString() == "Dün");
                    kl.YalnizSorun = true; Beklenen("Etkinlik: yalnız sorunlar", kl.Items.Count == 4); kl.Ekle(new KayitListesi.Oge { Zaman = DateTime.Now, Metin = "y", Tur = 1 }); kl.YalnizSorun = false; Beklenen("Etkinlik: süzgeç kalkınca gelen kayıt da var", kl.Items.Count == 9);
                }
            }
            finally { MesajKutusu.OnizlemeYanit = eskiYanit; Baglanti.OnizlemeCevap = eskiCevap; Senaryo = ""; Izleme.OnizlemeSorunlar = null; try { Directory.Delete(gecici, true); } catch { } }
        }
    }
}
