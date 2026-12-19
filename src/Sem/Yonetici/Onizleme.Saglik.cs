// Önizleme sahneleri: Sağlık sayfası (sahte tarama sonuçları).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Sem.Yonetici;

namespace Sem.Arayuz
{
    static partial class Onizleme
    {
        static void SahteSaglik()
        {
            SaglikTarama.Son.Clear();
            IslemKaydi I(string islem, string durum, int gun, int saat, int ilerleme = -1) => new IslemKaydi
            { Id = islem + gun, Islem = islem, Ad = "", Durum = durum, Asama = "", Sonuc = "", Ek = "", Ilerleme = ilerleme, Bas = DateTime.Today.AddDays(gun).AddHours(saat), Bit = DateTime.Today.AddDays(gun).AddHours(saat).AddMinutes(20) };
            SaglikDurumu D(int cpu, int ram, int disk, params IslemKaydi[] isl) => new SaglikDurumu
            { Zaman = DateTime.Today.AddHours(16).AddMinutes(40), Olcum = new PerfOlcum { Cpu = cpu, Ram = ram, RamMb = ram * 80, Disk = disk, Sicaklik = 48 }, Islemler = isl.ToList() };
            var sumeyye = D(12, 64, 9);
            sumeyye.Bulgular.Add(new Bulgu { Id = "disk", Baslik = "Disk neredeyse dolu", Kanit = "C: %92 dolu, 18 GB boş. Geçici dosyalar 6,1 GB.", Oneri = "Geçici dosyaları temizleyin.", Coz = "temp", CozMetin = "Geçicileri temizle", Olasilik = 1 });
            sumeyye.Etkin["disk"] = 1; sumeyye.Ham["disk"] = 1;
            SaglikTarama.Son["IDARE-SUMEYYE"] = sumeyye;
            SaglikTarama.Son["IDARE-ELA"] = D(35, 58, 40, I("checkup", "s", 0, 16, 40));
            SaglikTarama.Son["OGRETMEN"] = D(8, 41, 3, I("temp", "t", -1, 16));
            SaglikTarama.Son["OGRETMEN-MSI"] = D(6, 37, 2, I("defender", "t", -1, 16));
            SaglikTarama.Son["MUCAHIT"] = D(14, 52, 5, I("saat", "t", -4, 10));
            SaglikTarama.Son["MUDUR"] = D(22, 71, 6);
        }

        static void SaglikSahneleri(List<(string, Func<Bitmap>)> l)
        {
            l.Add(("50-saglik-sayfa", () => { SahteSaglik(); return AnaPencere(true, new string[0], null, Olcu.AnaGenislik, Olcu.AnaYukseklik, 7); }));
            l.Add(("51-saglik-surup-giden-islem", () => { SahteSaglik(); return AnaPencere(true, new string[0], null, Olcu.AnaGenislik, Olcu.AnaYukseklik, 7, f => f.OnizlemeSaglikSec("IDARE-ELA")); }));
            l.Add(("52-saglik-coklu-secim", () => { SahteSaglik(); return AnaPencere(true, new string[0], null, Olcu.AnaGenislik, Olcu.AnaYukseklik, 7, f => f.OnizlemeSaglikSec("IDARE-ELA", "OGRETMEN", "MUDUR")); }));
            l.Add(("53-saglik-kapali-bilgisayar", () => { SahteSaglik(); return AnaPencere(true, new string[0], null, Olcu.AnaGenislik, Olcu.AnaYukseklik, 7, f => f.OnizlemeSaglikSec("KURUCU")); }));
        }
    }
}

namespace Sem.Yonetici
{
    public partial class AnaForm
    {
        internal T OnizlemeSayfaFormu<T>() where T : Control
        {
            IEnumerable<Control> Hepsi(Control c) => c.Controls.Cast<Control>().SelectMany(x => new[] { x }.Concat(Hepsi(x)));
            return Hepsi(this).OfType<T>().FirstOrDefault();
        }
        internal void OnizlemeDuyurular()
        {
            DuyuruKaydi K(string b, string m, int dk, params string[] okuyan)
            {
                var k = new DuyuruKaydi { Baslik = b, Metin = m, Zaman = DateTime.Now.AddMinutes(-dk) };
                k.Hedef.AddRange(new[] { "OGRETMEN", "OGRETMEN-MSI", "IDARE-ELA", "IDARE-SUMEYYE", "KURUCU", "MUCAHIT" });
                k.Ulasan.AddRange(k.Hedef.Where(h => h != "KURUCU"));
                foreach (var o in okuyan) k.Okuyan[o] = k.Zaman.AddMinutes(2);
                return k;
            }
            duyurular.Items.Clear();
            duyurular.Items.Add(K("Toplantı", "Öğretmenler odasında 10 dakika sonra kısa bir toplantı yapılacaktır.", 12, "OGRETMEN", "IDARE-ELA", "IDARE-SUMEYYE"));
            duyurular.Items.Add(K("Mesai bitiyor", "Mesai bitiyor. Bilgisayarlar birazdan kapanacak, lütfen işlerinizi kaydedin.", 60 * 20, "OGRETMEN", "OGRETMEN-MSI", "IDARE-ELA", "IDARE-SUMEYYE", "MUCAHIT"));
            duyurular.Items.Add(K("Duyuru", "Yemek hazır, afiyet olsun!", 60 * 26, "MUCAHIT"));
            if (duyurular.Items.Count > 0) duyurular.SelectedIndex = 0;
        }
        internal void OnizlemeKayitlar()
        {
            Kaydet("Duyuru gönderildi: Toplantı · 5 bilgisayara ulaştı", 1);
            Kaydet("İdare (Sümeyye): Disk neredeyse dolu (Bilgisayar sağlığı)", 2);
            Kaydet("Raporlar: Osman Kaya · RAM arşive eklendi", 0);
            Kaydet("Öğretmen: geçici dosyalar temizlendi (6,1 GB)", 1);
            Kaydet("Kurucu kapalı: duyuru açılınca gönderilecek", 0);
        }

        internal void OnizlemeSaglikSec(params string[] adlar) => OnizlemeSayfaFormu<SaglikForm>()?.OnizlemeSec(adlar);

        internal static Sem.Arayuz.ModernForm OnizlemeSabah()
        {
            var o = new SabahOzeti();
            o.Satirlar.Add(("7 bilgisayardan 6'sı açık; Kurucu açılmadı", 2));
            o.Satirlar.Add(("Yazıcı hazır · toner %38", 1));
            o.Satirlar.Add(("İnternet bağlı", 1));
            o.Satirlar.Add(("Son hız testi 11 Ara 09:05: indirme 48,2 · yükleme 9,6 Mbit/sn", 0));
            o.Satirlar.Add(("Bilgisayar sağlığı: 1 bilgisayarda sorun var", 2));
            o.Satirlar.Add(("Akşam bakımı: 6 bilgisayarda yapıldı", 1));
            o.Satirlar.Add(("   İdare (Ela): temizlik 1,2 GB, virüs taraması temiz, 2 güncelleme", 0));
            o.Satirlar.Add(("   Öğretmen: temizlik 640 MB, virüs taraması temiz", 0));
            o.Satirlar.Add(("Gece yedeği (12 Ara 02:00): 6 bilgisayar, 214 dosya, 1,8 GB", 1));
            return SabahFormu(o);
        }

        internal Sem.Arayuz.ModernForm OnizlemeTekrar()
        {
            var l = new List<Tekrar>
            {
                new Tekrar { Baslik = "Haftalık toplantı", Metin = "Pazartesi 08:45'te öğretmenler odasında haftalık toplantı var.", Gun = 1, Saat = "08:30", Bitis = DateTime.Today.AddMonths(3).ToString("yyyy-MM-dd"), Son = DateTime.Today.AddDays(-4).ToString("yyyy-MM-dd") },
                new Tekrar { Baslik = "", Metin = "Cuma: rapor dosyalarını idareye teslim etmeyi unutmayın.", Gun = 5, Saat = "15:00" },
            };
            var f = TekrarFormu(() => l, out var ciz); ciz(); return f;
        }

        internal Sem.Arayuz.ModernForm OnizlemeYedek()
        {
            var kok = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sem-onizleme-yedek", "IDARE-ELA");
            void D(string rel, int gunOnce, int kb)
            {
                var y = System.IO.Path.Combine(kok, rel.Replace('\\', System.IO.Path.DirectorySeparatorChar));
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(y));
                if (!System.IO.File.Exists(y)) System.IO.File.WriteAllBytes(y, new byte[kb * 1024]);
                System.IO.File.SetLastWriteTime(y, DateTime.Today.AddDays(-gunOnce).AddHours(14));
            }
            D("Güncel\\Sem Dosyalar\\veli-izin.pdf", 0, 240); D("Güncel\\Sem Dosyalar\\ders-plani.docx", 1, 88); D("Güncel\\Masaüstü\\liste.xlsx", 2, 48);
            D("Eski\\" + DateTime.Today.AddDays(-3).ToString("yyyy-MM-dd") + "\\Masaüstü\\liste.xlsx", 4, 44);
            var f = YedekFormu(kok, "İdare (Ela)", out var doldur); doldur(); return f;
        }
    }
}
