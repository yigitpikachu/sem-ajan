using System;
using System.Collections.Generic;
using System.Linq;
using Sem.Mantik;
using Xunit;

namespace Sem.Tests
{
    public class SaglikMantikTests
    {
        static readonly DateTime Bugun = new DateTime(2026, 12, 25);

        [Theory]
        [InlineData("2026-12-01", -1)]
        [InlineData("2026-10-26", -1)] // tam 60 gün
        [InlineData("2026-10-25", 61)]
        [InlineData("", -1)]
        [InlineData("bozuk", -1)]
        public void Guncellik(string son, int beklenen) => Assert.Equal(beklenen, WindowsGuncellik.GecikmeGun(son, Bugun));

        static GuncellemeOlayi O(int gun, bool ok, string baslik, string kod = "0x80073712") =>
            new GuncellemeOlayi { Zaman = Bugun.AddDays(-gun), Basarili = ok, Baslik = baslik, Kod = ok ? "" : kod };

        [Fact]
        public void SonradanKurulanGuncellemeHataSayilmaz()
        {
            var l = GuncellemeHatalari.Coz(new[] { O(5, false, "Güncelleme (KB5001111)"), O(4, false, "Güncelleme (KB5001111)"), O(3, true, "Güncelleme (KB5001111)") });
            Assert.Empty(l);
        }

        [Fact]
        public void HalaKurulamayanAdiVeKoduylaDoner()
        {
            var l = GuncellemeHatalari.Coz(new[] { O(9, true, "Toplu (KB5002222)"), O(5, false, "Toplu (KB5002222)"), O(1, false, "Toplu (KB5002222)", "0x80070070") });
            var x = Assert.Single(l);
            Assert.Equal("KB5002222", x.Ad); Assert.Equal(2, x.Adet); Assert.Equal("0x80070070", x.Kod);
            Assert.Equal("temp", GuncellemeHatalari.Kod(x.Kod).coz);
        }

        [Fact]
        public void TanimGuncellemesiYeniSurumleKurulunca()
        {
            var l = GuncellemeHatalari.Coz(new[] { O(3, false, "Security Intelligence KB2267602 (1.1)"), O(1, true, "Security Intelligence KB2267602 (1.2)") });
            Assert.Empty(l);
        }

        [Theory]
        [InlineData("Intel(R) Core(TM) i5-8400 CPU @ 2.80GHz", Uygunluk.Uygun)]
        [InlineData("Intel(R) Core(TM) i3-4170 CPU @ 3.70GHz", Uygunluk.UygunDegil)]
        [InlineData("Intel(R) Core(TM) i7-7700 CPU", Uygunluk.Bilinmiyor)]
        [InlineData("Intel(R) Core(TM) i5-10400F CPU", Uygunluk.Uygun)]
        [InlineData("11th Gen Intel(R) Core(TM) i5-1135G7", Uygunluk.Uygun)]
        [InlineData("AMD Ryzen 3 2200G with Radeon Vega Graphics", Uygunluk.UygunDegil)]
        [InlineData("AMD Ryzen 5 2600 Six-Core Processor", Uygunluk.Uygun)]
        [InlineData("AMD Ryzen 5 1600 Six-Core Processor", Uygunluk.UygunDegil)]
        [InlineData("AMD Ryzen 3 3200G with Radeon Vega Graphics", Uygunluk.Uygun)]
        [InlineData("AMD Ryzen 5 5600G with Radeon Graphics", Uygunluk.Uygun)]
        [InlineData("Intel(R) Pentium(R) CPU G4400", Uygunluk.Bilinmiyor)]
        [InlineData("", Uygunluk.Bilinmiyor)]
        public void Islemci(string ad, Uygunluk u) => Assert.Equal(u, Win11Islemci.Bak(ad));

        [Fact]
        public void GunOzetiYazilipOkunur()
        {
            var g = new GunOzeti { Gun = Bugun };
            g.Ekle(90, 95, 10, 40); g.Ekle(10, 50, 90, 20);
            var o = GunOzeti.Oku(g.Yaz());
            Assert.Equal(2, o.Olcum); Assert.Equal(1, o.CpuDolu); Assert.Equal(1, o.RamDolu); Assert.Equal(1, o.DiskDolu); Assert.Equal(1, o.DiskYavas); Assert.Equal(30, o.DiskMs);
            Assert.Null(GunOzeti.Oku("bozuk|satır"));
        }

        static GunOzeti Gun(int once, bool yavas) => new GunOzeti { Gun = Bugun.AddDays(-once), Olcum = 100, RamDolu = yavas ? 40 : 0 };

        [Fact]
        public void YavaslikBaslangiciKesintisizDizininIlkGunu()
        {
            var l = new List<GunOzeti> { Gun(0, true), Gun(1, true), Gun(2, true), Gun(3, true), Gun(4, false), Gun(5, true) };
            Assert.Equal(Bugun.AddDays(-3), GunOzeti.Baslangic(l));
            // Bütün kayıtlar yavaşsa ne zaman başladığı bilinmez; 2 günlük dizi de sayılmaz
            Assert.Null(GunOzeti.Baslangic(l.Take(4)));
            Assert.Null(GunOzeti.Baslangic(new[] { Gun(0, true), Gun(1, true), Gun(2, false) }));
        }

        [Fact]
        public void KanitYoksaNedenUydurulmaz() => Assert.Empty(Yavaslik.Nedenler(new YavaslikGirdisi { Olcum = 100, CpuOran = 0.05, RamOran = 0.1, DiskOran = 0.1, DiskMs = 5, RamGb = 16 }));

        [Fact]
        public void EnGucluNedenOnce()
        {
            var l = Yavaslik.Nedenler(new YavaslikGirdisi { Olcum = 100, DiskOran = 0.7, DiskMs = 60, Hdd = true, RamOran = 0.25, RamGb = 16, CpuOran = 0.3, CpuProgram = "chrome" });
            Assert.Equal("Klasik disk (HDD) yetişemiyor", l[0].Baslik);
            Assert.True(l[0].Donanim); Assert.Equal("Büyük olasılık", l[0].Guven);
            Assert.Equal(3, l.Count);
        }

        [Fact]
        public void IsinmaYavaslatmasi()
        {
            var l = Yavaslik.Nedenler(new YavaslikGirdisi { Olcum = 30, Sicaklik = 97, HizYuzde = 40 });
            Assert.Equal("İşlemci ısınıp yavaşlıyor", l[0].Baslik);
        }

        [Fact]
        public void OnarimSirasiHafiftenAgira()
        {
            Assert.Equal("dism", OnarimSirasi.Sonraki("wuonar").islem);
            Assert.Equal("agtam", OnarimSirasi.Sonraki("aghafif").islem);
            Assert.Equal("", OnarimSirasi.Sonraki("temp").islem);
        }

    static GuncellemeOlayi T(int gunOnce, bool ok, string baslik) => new GuncellemeOlayi { Zaman = DateTime.Today.AddDays(-gunOnce), Basarili = ok, Baslik = baslik };

    [Fact]
    public void SonrakiTopluGuncellemeOncekininYerineGecer() => Assert.Empty(GuncellemeHatalari.Coz(new[] {
        T(30, false, "2026-11 x64 tabanlı Sistemler için Windows 10 Toplu Güncelleştirme (KB5000001)"), T(29, false, "2026-11 x64 tabanlı Sistemler için Windows 10 Toplu Güncelleştirme (KB5000001)"),
        T(2, true, "2026-12 x64 tabanlı Sistemler için Windows 10 Toplu Güncelleştirme (KB5000002)") }));

    [Fact]
    public void DotNetToplusuWindowsToplusununYerineGecmez() => Assert.Single(GuncellemeHatalari.Coz(new[] {
        T(30, false, "Cumulative Update for Windows 11 (KB5000001)"), T(2, true, "Cumulative Update for .NET Framework (KB5000003)") }));

    [Theory]
    [InlineData("2025-10 Security Update (KB5066835) (26200.6899)", "2025-11 Security Update (KB5068861) (26200.7171)", true)]
    [InlineData("2025-10 Güvenlik Güncelleştirmesi (KB5066835) (26200.6899)", "2025-11 Güvenlik Güncelleştirmesi (KB5068861) (26200.7171)", true)]
    [InlineData("2025-10 Preview Update (KB5067036) (26200.7019)", "2025-11 Security Update (KB5068861) (26200.7171)", true)]
    [InlineData("2025-10 Security Update (KB5066835) (26200.6899)", "2025-11 Preview Update (KB5070311) (26200.7200)", false)]
    [InlineData("2025-10 .NET Framework Security Update (KB5066000)", "2025-11 .NET Framework Security Update (KB5068000)", true)]
    [InlineData("2025-10 .NET Framework Preview Update (KB5066001)", "2025-11 .NET Framework Security Update (KB5068000)", true)]
    [InlineData("2025-10 Security Update (KB5066835) (26200.6899)", "2025-11 .NET Framework Security Update (KB5068000)", false)]
    [InlineData("2025-10 Security Update (KB5066835) (26200.6899)", "Security Intelligence Update for Microsoft Defender Antivirus - KB2267602 (1.441.1.0)", false)]
    public void KisaBasliklardaYerineGecme(string kalan, string kurulan, bool temizlenir) =>
        Assert.Equal(temizlenir ? 0 : 1, GuncellemeHatalari.Coz(new[] { T(30, false, kalan), T(29, false, kalan), T(2, true, kurulan) }).Count);

    [Fact]
    public void MagazaUygulamasiSayilmaz() => Assert.Empty(GuncellemeHatalari.Coz(new[] { T(3, false, "9NBLGGH4NNS1-Microsoft.DesktopAppInstaller") }));

    [Theory]
    [InlineData("12th Gen Intel(R) Core(TM) i5-1235U")]
    [InlineData("13th Gen Intel(R) Core(TM) i5-1335U")]
    [InlineData("Intel(R) Core(TM) i5-1035G1 CPU")]
    public void DortHaneliYeniNesilUygun(string ad) => Assert.Equal(Uygunluk.Uygun, Win11Islemci.Bak(ad));

    [Fact]
    public void DiskYanitiOrtalamasiTakilmaz()
    {
        var g = new GunOzeti { Gun = DateTime.Today };
        for (int i = 0; i < 60; i++) g.Ekle(0, 0, 0, 10);
        for (int i = 0; i < 60; i++) g.Ekle(0, 0, 0, 60);
        Assert.Equal(35, GunOzeti.Oku(g.Yaz()).DiskMs);
    }

    [Fact]
    public void BostaDiskinGecYanitiSsdOnermez() => Assert.Empty(Yavaslik.Nedenler(new YavaslikGirdisi { Olcum = 100, DiskOran = 0, DiskMs = 26, Hdd = true, RamGb = 16 }));
    }
}
