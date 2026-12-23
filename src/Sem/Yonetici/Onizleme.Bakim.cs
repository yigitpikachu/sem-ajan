// Bakım pencereleri (program, masaüstü, bilgiler, dosyalar, ekran): davranış denetimleri. Bütün cevaplar uydurma kanaldan gelir.
using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Sem.Ortak;
using Sem.Yonetici;

namespace Sem.Arayuz
{
    static partial class Onizleme
    {
        static void DavranisBakim()
        {
            int sorulan = 0; string soru = "", bas = null; var eskiYanit = MesajKutusu.OnizlemeYanit; var eskiCevap = Baglanti.OnizlemeCevap;
            MesajKutusu.OnizlemeYanit = f => { sorulan++; soru = string.Join(" ", Hepsi(f).Select(c => c.Text)); if (bas != null) Bas(f, bas); };
            Baglanti.OnizlemeCevap = SahteCevap; Senaryo = "";
            T Ac<T>(T f) where T : ModernForm { Hazir(f); gosterildi.Invoke(f, new object[] { EventArgs.Empty }); return f; }
            Buton Dugme(Form f, string yazi) => Hepsi(f).OfType<Buton>().FirstOrDefault(b => b.Text == yazi);
            bool Yazar(Form f, string metin) => Hepsi(f).OfType<Label>().Any(l => l.Text.Contains(metin));
            int Gonderi(string komut) { lock (Gonderilen) return Gonderilen.Count(m => m.Komut == komut); }
            var acik = SahtePcler().Where(p => p.Acik).ToList(); var gecici = Path.Combine(Path.GetTempPath(), "sem_davranis_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(gecici);
            try
            {
                lock (Gonderilen) Gonderilen.Clear();
                using (var f = Ac(new ProgramForm(acik.Take(2).ToList())))
                {
                    Bekle(() => Yazar(f, "işaretleyin")); f.OnizlemeSec(0, "Zoom", "7-Zip");
                    Beklenen("Program: kurulu olan güncellenir, olmayan kurulur", Dugme(f, "Kur").Enabled && Dugme(f, "Güncelle").Enabled && Yazar(f, "7-Zip: kurulacak"));
                    f.OnizlemeSec(1, "Zoom Workplace"); Bas(f, "Kaldır…"); Beklenen("Program: kaldırma önce sorar", sorulan == 1 && !f.Kaldir && soru.Contains("Zoom Workplace"));
                    bas = "Kaldır"; Bas(f, "Kaldır…"); bas = null; Beklenen("Program: onaylanınca yalnız işaretli program, kurulu olduğu bilgisayarlardan kaldırılır", f.Kaldir && f.Isler.Count == 1 && f.Isler[0].hedefler.Count == 2);
                }
                Senaryo = "hata";
                using (var f = Ac(new ProgramForm(acik.Take(2).ToList())))
                {
                    Bekle(() => Yazar(f, "ulaşılamadı")); f.OnizlemeSec(0, "Zoom");
                    Beklenen("Program: ulaşılamayan bilgisayar 'kurulu değil' sayılmaz, kurma açılmaz", Hepsi(f).OfType<TabloKutusu>().First().Satirlar.All(s => s.Hucreler[2].Metin == "Bilinmiyor") && !Dugme(f, "Kur").Enabled);
                }

                Senaryo = ""; sorulan = 0;
                using (var f = Ac(new MasaustuForm(acik.Where(p => p.Ad == "OGRETMEN").ToList())))
                {
                    Bekle(() => Dugme(f, "6 dosyayı düzenle…") != null); var t = Hepsi(f).OfType<TabloKutusu>().First(x => x.Liste.Kutulu);
                    Beklenen("Masaüstü: kalacak dosya işaretlenemez", t.Satirlar.Count == 9 && t.Satirlar.Count(s => s.IsaretYok && !s.Isaretli) == 3);
                    t.Satirlar.First(s => s.Hucreler[0].Metin == "veli-izin.pdf").Isaretli = false; t.IsaretBildir();
                    Bas(f, "5 dosyayı düzenle…"); Beklenen("Masaüstü: düzenlemeden önce sorar", sorulan == 1 && Gonderi("MASAUSTU_DUZENLE") == 0 && soru.Contains("Sem Silinenler"));
                    Senaryo = "eksik"; bas = "Düzenle"; Bas(f, "5 dosyayı düzenle…"); bas = null; Bekle(() => Yazar(f, "bazı dosyalar taşınamadı"));
                    Mesaj m; lock (Gonderilen) m = Gonderilen.Last(x => x.Komut == "MASAUSTU_DUZENLE");
                    Beklenen("Masaüstü: işareti kaldırılan ve kalacak dosya gönderilmez", m["plan"].Split('\n').Length == 5 && !m["plan"].Contains("veli-izin") && !m["plan"].Contains("K|"));
                    Beklenen("Masaüstü: taşınamayan dosya varken 'düzenlendi' denmez", Yazar(f, "1 bilgisayarda bazı dosyalar taşınamadı") && !Yazar(f, "bilgisayar düzenlendi"));
                }

                Senaryo = "hata";
                using (var f = Ac(new BilgiForm(acik[0])))
                {
                    Bekle(() => Dugme(f, "Yeniden dene") != null && Tema.KendiGorunur(Dugme(f, "Yeniden dene"))); Beklenen("Bilgiler: veri yokken dışa aktarılamaz", !Dugme(f, "Excel'e aktar…").Enabled);
                    Senaryo = ""; Bas(f, "Yeniden dene"); Bekle(() => Dugme(f, "Excel'e aktar…").Enabled); Beklenen("Bilgiler: yeniden deneyince gelir", Dugme(f, "Excel'e aktar…").Enabled);
                }

                using (var f = Ac(new DosyaTarayici(acik[0])))
                {
                    f.HedefSor = () => gecici; var t = Hepsi(f).OfType<TabloKutusu>().First(); Bekle(() => Yazar(f, "Bir klasör açın"));
                    Beklenen("Dosyalar: kısayollarda gönderme kapalı", !Dugme(f, "Buraya gönder…").Enabled);
                    f.OnizlemeGit(@"C:\bir"); f.OnizlemeGit(@"C:\iki"); Bekle(() => Yazar(f, "3 dosya")); Pompala(150);
                    Beklenen("Dosyalar: art arda açılan klasörlerden sonuncusu gösterilir", (string)Alan(f, "mevcut") == @"C:\iki" && t.Satirlar.Count == 4);
                    t.Liste.SetSelected(0, true); Beklenen("Dosyalar: klasör seçiliyken indirme kapalı", !Dugme(f, "İndir…").Enabled);
                    t.Liste.SetSelected(1, true); t.Liste.SetSelected(2, true); Bas(f, "2 dosyayı indir…"); Bekle(() => Yazar(f, "indirildi"));
                    Beklenen("Dosyalar: inmeyen dosya adıyla söylenir, diğeri iner", Yazar(f, "1 dosya indirildi. Olmayan: ders-plani.docx") && Directory.GetFiles(gecici).Length == 1);
                    f.OnizlemeAktarim(1, 3, "a"); sorulan = 0; f.Close(); Beklenen("Dosyalar: aktarım sürerken kapatmayı sorar", sorulan == 1 && !f.IsDisposed);
                }

                var u = new UzakForm(acik[0]);
                using (u)
                {
                    { var h = u.Handle; } foreach (var c in Hepsi(u)) { var h = c.Handle; }
                    lock (Gonderilen) Gonderilen.Clear(); Cagir(u, "Ekle", "d,0"); var k = (System.Collections.Generic.List<string>)Alan(u, "kuyruk");
                    Beklenen("Uzaktan kontrol: görüntü yokken tıklama gönderilmez", k.Count == 0); Cagir(u, "Ekle", "k,16,0"); Beklenen("Uzaktan kontrol: tuş bırakma her zaman gönderilir", k.Count == 1);
                    Cagir(u, "Bagli"); Cagir(u, "Ekle", "d,0"); Beklenen("Uzaktan kontrol: görüntü gelince tıklama gönderilir", k.Count == 2);
                }
            }
            finally { MesajKutusu.OnizlemeYanit = eskiYanit; Baglanti.OnizlemeCevap = eskiCevap; Senaryo = ""; try { Directory.Delete(gecici, true); } catch { } }
        }
    }
}
