// Ayarlar, otomatik işler, açılış ve kapanış, yazıcı kur ve güncellemeler: davranış denetimleri.
using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Sem.Yonetici;
using Sem.Ortak;

namespace Sem.Arayuz
{
    static partial class Onizleme
    {
        static T Hazir<T>(T f) where T : ModernForm
        {
            f.OnizlemeHazirla(); { var h = f.Handle; } foreach (var c in Hepsi(f)) { var h = c.Handle; }
            return f;
        }

        static void DavranisAyar()
        {
            int sorulan = 0; string soru = "", bas = null; var eskiYanit = MesajKutusu.OnizlemeYanit;
            MesajKutusu.OnizlemeYanit = f => { sorulan++; soru = string.Join(" ", Hepsi(f).Select(c => c.Text)); if (bas != null) Bas(f, bas); };
            Giris Alan(Form f, string ad) => Hepsi(f).OfType<Giris>().First(g => g.Kutu.AccessibleName == ad);
            Anahtar Ac(Form f, string ad) => Hepsi(f).OfType<Anahtar>().First(a => a.Text == ad);
            bool Yazar(Form f, string metin) => Hepsi(f).OfType<Label>().Any(l => l.Text.Contains(metin));
            var gecici = Path.Combine(Path.GetTempPath(), "sem_davranis_" + Guid.NewGuid().ToString("N"));
            try
            {
                // Ayarlar
                using (var f = Hazir(new AyarlarForm(new YonetimAyar { Program = true }, true, true, null, null)))
                {
                    Cagir(f, "OnShown", EventArgs.Empty); f.Close();
                    Beklenen("Ayarlar: değişiklik yokken sormadan kapanır", sorulan == 0);
                }
                using (var f = Hazir(new AyarlarForm(new YonetimAyar { Program = true }, true, true, null, null)))
                {
                    Cagir(f, "OnShown", EventArgs.Empty); Ac(f, "Program kur").Acik = false; f.Close();
                    Beklenen("Ayarlar: değişiklik varken kapatınca sorar, ayar yazılmaz", sorulan == 1 && soru.Contains("kaydedilmedi") && f.Ayar.Program);
                    Ac(f, "Bilgisayarlar arasında dosya paylaşımı").Acik = false;
                    Beklenen("Ayarlar: paylaşım kapalıyken telefon anahtarı da kapalı görünür", !Ac(f, "Telefonlardan dosya kabul et").Enabled);
                    Bas(f, "Kaydet");
                    Beklenen("Ayarlar: Kaydet değerleri yazar", f.DialogResult == DialogResult.OK && !f.Ayar.Program && f.Ayar.Dosya && !f.Paylasim && f.Telefon && sorulan == 1);
                }

                // Otomatik işler
                sorulan = 0; int yazildi = 0, bakim = 0;
                using (var f = Hazir(new OtomatikForm(new YonetimAyar { BakimAcik = true, YedekAcik = true, YedekYol = "D:\\Yedek" })))
                {
                    f.Kaydet = () => yazildi++; f.SimdiBakim = () => bakim++; Cagir(f, "OnShown", EventArgs.Empty);
                    Bas(f, "Şimdi başlat"); Beklenen("Otomatik işler: değişiklik yokken bakım doğrudan başlar", bakim == 1 && yazildi == 0 && sorulan == 0);
                    Alan(f, "Yedek klasörü").Text = "Yedekler"; Bas(f, "Kaydet");
                    Beklenen("Otomatik işler: eksik klasör yolu pencerede yazılır, kaydedilmez", yazildi == 0 && Alan(f, "Yedek klasörü").Hatali && Yazar(f, "Tam yol yazın"));
                    Alan(f, "Yedek klasörü").Text = "E:\\Yedek"; Bas(f, "Şimdi başlat");
                    Beklenen("Otomatik işler: değişiklik varken önce kaydetmeyi sorar, vazgeçince başlamaz", sorulan == 1 && bakim == 1 && yazildi == 0);
                    bas = "Kaydet ve sürdür"; Bas(f, "Şimdi başlat"); bas = null;
                    Beklenen("Otomatik işler: onaylanınca kaydedip başlatır", yazildi == 1 && bakim == 2 && f.YedekYol == "E:\\Yedek");
                    Alan(f, "Başlama saati").Text = "9:5x"; Bas(f, "Kaydet"); Beklenen("Otomatik işler: bozuk saat kaydedilmez", yazildi == 1 && Alan(f, "Başlama saati").Hatali);
                    Alan(f, "Başlama saati").Text = "19:30"; Bas(f, "Kaydet"); Beklenen("Otomatik işler: düzeltilince kaydeder", yazildi == 2 && f.BakimSaat == "19:30" && f.DialogResult == DialogResult.OK);
                }

                // Açılış ve kapanış
                var a = new YonetimAyar(); for (int g = 1; g < 6; g++) { a.Kapanma[g] = "18:00"; a.Acilis[g] = "08:30"; }
                a.Kapanma[6] = a.Kapanma[0] = ""; a.AcilisOzel["IDARE-ELA"] = "08:00"; a.Kapanmayan.Add("MUCAHIT");
                using (var f = Hazir(new AcKapForm(a, SahtePcler(), p => p.Ad == "MUDUR")))
                {
                    Alan(f, "Salı kapanış").Text = "08:00"; Bas(f, "Kaydet");
                    Beklenen("Açılış ve kapanış: kapanış açılıştan önceyse kaydedilmez", f.DialogResult != DialogResult.OK && a.Kapanma[2] == "18:00" && Yazar(f, "Salı kapanış saati"));
                    Alan(f, "Salı kapanış").Text = "17:30"; Bas(f, "Kaydet");
                    Beklenen("Açılış ve kapanış: saatler ve özel seçimler aynen yazılır", a.Kapanma[2] == "17:30" && a.Acilis[1] == "08:30" && a.Kapanma[0] == "" && a.AcilisOzel["IDARE-ELA"] == "08:00" && a.Kapanmayan.Contains("MUCAHIT") && a.Sabah && a.AcKapTanimli);
                }

                // Yazıcı kur
                Directory.CreateDirectory(gecici);
                using (var f = Hazir(new YaziciForm(2)))
                {
                    var g = Hepsi(f).OfType<Giris>().First(); Bas(f, "Kur"); Beklenen("Yazıcı kur: klasör seçilmeden başlamaz", g.Hatali);
                    g.Text = gecici; Bas(f, "Kur"); Bekle(() => Yazar(f, ".inf dosyası yok")); Beklenen("Yazıcı kur: sürücüsüz klasör pencerede söylenir", f.Paket == null && f.DialogResult != DialogResult.OK);
                    File.WriteAllText(Path.Combine(gecici, "deneme.inf"), "x"); Bas(f, "Kur"); Bekle(() => f.Paket != null);
                    Beklenen("Yazıcı kur: sürücü paketlenir, adres ve ad korunur", f.Paket != null && f.Ip == YaziciForm.VarsayilanIp && f.Ad == "Canon i-SENSYS X 1643P");
                }

                // Güncellemeler
                sorulan = 0; var pcler = SahtePcler(); foreach (var p in pcler.Where(p => p.SonDurum != null)) { p.SonDurum["surum"] = p.Ad == "MUCAHIT" ? "1.0.0" : Sabitler.Surum; p.SonDurum["oto_guncelle"] = "1"; }
                using (var f = Hazir(new GuncellemeForm(pcler)))
                {
                    bool? oto = null; f.OtoUygula = v => oto = v; f.OnizlemeYeni(Sabitler.Surum, "");
                    Ac(f, "Otomatik güncelleme").Acik = false; Beklenen("Güncellemeler: otomatik güncelleme anahtarı o anda uygulanır", oto == false);
                    Bas(f, "1 bilgisayarı güncelle"); Beklenen("Güncellemeler: güncelleme önce sorar, bilgisayarı adıyla söyler", sorulan == 1 && !f.EskileriGuncelle && soru.Contains("Mücahit"));
                    bas = "Güncelle"; Bas(f, "1 bilgisayarı güncelle"); bas = null; Beklenen("Güncellemeler: onaylanınca eski bilgisayarlar güncellenir", f.EskileriGuncelle && f.DialogResult == DialogResult.OK);
                }
            }
            finally { MesajKutusu.OnizlemeYanit = eskiYanit; try { Directory.Delete(gecici, true); } catch { } }
        }
    }
}
