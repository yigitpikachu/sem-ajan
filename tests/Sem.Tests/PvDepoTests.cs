using System;
using System.IO;
using System.Linq;
using Sem.PolisVakfi;
using Xunit;

public class PvDepoTests
{
    static string SahteTc(int n)
    {
        var d = (100000000 + n).ToString().Select(c => c - '0').ToList();
        int tek = d[0] + d[2] + d[4] + d[6] + d[8], cift = d[1] + d[3] + d[5] + d[7];
        d.Add(((tek * 7 - cift) % 10 + 10) % 10); d.Add(d.Sum() % 10);
        return string.Concat(d);
    }
    static string Kok() { var k = Path.Combine(Path.GetTempPath(), "pvd_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(k); return k; }
    static PvKisi Kisi(string ad, int n) => new PvKisi { Ad = ad, Tc = SahteTc(n), Veli = "VELİ ADI", Sicil = "123456" };

    [Fact]
    public void Ekle_klasoru_ve_yil_klasorunu_acar_ve_kaydeder()
    {
        var kok = Kok();
        try
        {
            Assert.Null(PvDepo.Ekle(kok, Kisi("ali veli demir", 1), new DateTime(2026, 12, 22)));
            Assert.True(Directory.Exists(Path.Combine(kok, "ALİ VELİ DEMİR", "2026")));
            var l = PvDepo.Yukle(kok); Assert.Single(l); Assert.Equal("123456", l[0].Sicil); Assert.False(l[0].Pasif);
            // eklenen öğrenci taramada görünür
            Assert.Single(PvMantik.Tara(kok).Ogrenciler);
        }
        finally { Directory.Delete(kok, true); }
    }

    [Fact]
    public void Ayni_tc_ya_da_ad_ikinci_kez_eklenmez()
    {
        var kok = Kok();
        try
        {
            Assert.Null(PvDepo.Ekle(kok, Kisi("ALİ VELİ DEMİR", 1), DateTime.Today));
            Assert.NotNull(PvDepo.Ekle(kok, Kisi("BAŞKA KİŞİ", 1), DateTime.Today));            // aynı TC
            Assert.NotNull(PvDepo.Ekle(kok, Kisi("ali veli demir", 2), DateTime.Today));        // aynı ad
            Assert.Single(PvDepo.Yukle(kok));
        }
        finally { Directory.Delete(kok, true); }
    }

    [Theory]
    [InlineData("TEK", "1", null)]
    [InlineData("AD SOYAD", "12345678901", null)]       // TC sağlaması geçmez
    public void Gecersiz_kayit_reddedilir(string ad, string tc, string sicil)
    {
        var kok = Kok();
        try { Assert.NotNull(PvDepo.Ekle(kok, new PvKisi { Ad = ad, Tc = tc }, DateTime.Today)); Assert.Empty(PvDepo.Yukle(kok)); }
        finally { Directory.Delete(kok, true); }
    }

    [Fact]
    public void Pasife_alinca_klasor_tasinir_silinmez_ve_listeden_cikar_geri_alinca_doner()
    {
        var kok = Kok();
        try
        {
            var k = Kisi("ALİ VELİ DEMİR", 1);
            Assert.Null(PvDepo.Ekle(kok, k, new DateTime(2026, 1, 1)));
            File.WriteAllText(Path.Combine(kok, "ALİ VELİ DEMİR", "2026", "kalsin.txt"), "x");
            Assert.Null(PvDepo.PasifYap(kok, k.Tc, true));
            Assert.False(Directory.Exists(Path.Combine(kok, "ALİ VELİ DEMİR")));
            Assert.True(File.Exists(Path.Combine(kok, PvDepo.EskiKlasor, "ALİ VELİ DEMİR", "2026", "kalsin.txt")));
            Assert.Empty(PvMantik.Tara(kok).Ogrenciler);          // ekranda görünmez
            Assert.True(PvDepo.Yukle(kok)[0].Pasif);               // bilgileri durur
            Assert.Null(PvDepo.PasifYap(kok, k.Tc, false));
            Assert.True(File.Exists(Path.Combine(kok, "ALİ VELİ DEMİR", "2026", "kalsin.txt")));
            Assert.Single(PvMantik.Tara(kok).Ogrenciler);
        }
        finally { Directory.Delete(kok, true); }
    }

    [Fact]
    public void Ad_degisince_klasor_adi_da_degisir()
    {
        var kok = Kok();
        try
        {
            var k = Kisi("ALİ VELİ DEMİR", 1); Assert.Null(PvDepo.Ekle(kok, k, DateTime.Today));
            var y = Kisi("ALİ VELİ DEMİRCİ", 1);
            Assert.Null(PvDepo.Guncelle(kok, k.Tc, y));
            Assert.True(Directory.Exists(Path.Combine(kok, "ALİ VELİ DEMİRCİ")));
            Assert.False(Directory.Exists(Path.Combine(kok, "ALİ VELİ DEMİR")));
            Assert.Equal("ALİ VELİ DEMİRCİ", PvDepo.Yukle(kok)[0].Ad);
        }
        finally { Directory.Delete(kok, true); }
    }

    [Fact]
    public void Mevcut_klasoru_olan_ogrenci_eklenince_klasore_dokunulmaz()
    {
        var kok = Kok();
        try
        {
            Directory.CreateDirectory(Path.Combine(kok, "ALİ VELİ DEMİR", "2025", "2025-05"));
            File.WriteAllText(Path.Combine(kok, "ALİ VELİ DEMİR", "2025", "2025-05", "a.pdf"), "x");
            Assert.Null(PvDepo.Ekle(kok, Kisi("Ali Veli Demir", 1), new DateTime(2026, 3, 1)));
            Assert.True(File.Exists(Path.Combine(kok, "ALİ VELİ DEMİR", "2025", "2025-05", "a.pdf")));
        }
        finally { Directory.Delete(kok, true); }
    }
}

public class PvYedekTests
{
    [Fact]
    public void Gecici_ve_onceki_dosyalar_yedeklenmez_belgeler_yedeklenir()
    {
        Assert.True(PvYedekMantik.Yedeklenir("ALİ\\2026\\2026-06\\2 BEP VAKIF.pdf"));
        Assert.True(PvYedekMantik.Yedeklenir("OGRENCI-BILGI.xml"));
        Assert.False(PvYedekMantik.Yedeklenir("OGRENCI-BILGI.xml.onceki"));
        Assert.False(PvYedekMantik.Yedeklenir("ALİ\\x.pdf.tmp"));
        Assert.False(PvYedekMantik.Yedeklenir("~$bilgi.xlsx"));
        Assert.False(PvYedekMantik.Yedeklenir("Thumbs.db"));
    }

    [Fact]
    public void Yalniz_yeni_ya_da_degisen_dosya_gider_silinen_dosya_yedekten_silinmez()
    {
        var yerel = new[] { "a.pdf|10|100", "b.pdf|20|200", "c.pdf|30|300" };
        var uzak = new[] { "a.pdf|10|100", "b.pdf|20|150", "eski.pdf|5|1", "" };   // b değişmiş, eski.pdf yerelde yok
        var g = PvYedekMantik.Gidecekler(yerel, uzak);
        Assert.Equal(new[] { "b.pdf|20|200", "c.pdf|30|300" }, g.ToArray());
    }

    [Fact]
    public void Yerel_liste_alt_klasorleri_goreli_yolla_verir()
    {
        var kok = Path.Combine(Path.GetTempPath(), "pvy_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(kok, "A", "2026")); File.WriteAllBytes(Path.Combine(kok, "A", "2026", "x.pdf"), new byte[7]);
        File.WriteAllBytes(Path.Combine(kok, "gecici.tmp"), new byte[1]);
        try
        {
            int atlanan; var l = PvYedekMantik.YerelListe(kok, out atlanan);
            Assert.Single(l); Assert.StartsWith("A" + Path.DirectorySeparatorChar + "2026" + Path.DirectorySeparatorChar + "x.pdf|7|", l[0]);
            Assert.Equal(3, PvYedekMantik.Parcala(l[0]).Length);
        }
        finally { Directory.Delete(kok, true); }
    }
}
