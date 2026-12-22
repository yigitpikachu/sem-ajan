using System;
using System.IO;
using System.Linq;
using Sem.PolisVakfi;
using Xunit;

// Dosya adı örnekleri gerçek klasörlerdeki yazım biçimlerinden alındı; kişi adları uydurmadır.
public class PvMantikTests
{
    [Theory]
    [InlineData("1 BORDRO.pdf", PvTur.Bordro)]
    [InlineData("2 BEP VAKIF.pdf", PvTur.BepVakif)]
    [InlineData("3 BEP MEB.pdf", PvTur.BepMeb)]
    [InlineData("4 RAM.pdf", PvTur.Ram)]
    [InlineData("5 FATURA MEB.pdf", PvTur.FaturaMeb)]
    [InlineData("6 FATURA VAKIF.pdf", PvTur.FaturaVakif)]
    [InlineData("ALI VELI 05.2024 MEB BEP.pdf", PvTur.BepMeb)]
    [InlineData("ALI VELI 05.2024 VAKIF FATURA.pdf", PvTur.FaturaVakif)]
    [InlineData("ALI VELI 12 FATURA VAKIF.pdf", PvTur.FaturaVakif)]
    [InlineData("ALI VELI 09 MEB FATURA.pdf", PvTur.FaturaMeb)]
    [InlineData("ALI VELI 09 MEP BEP.pdf", PvTur.BepMeb)]          // yazım hatası
    [InlineData("Ali Ağustos MEM Bep.pdf", PvTur.BepMeb)]          // yazım hatası
    [InlineData("Ali Ağustos SEM Bep.pdf", PvTur.BepVakif)]        // SEM = Vakıf
    [InlineData("Ali Mayıs bep meb.pdf", PvTur.BepMeb)]
    [InlineData("Ali Mayıs Bep Sem.jpg", PvTur.BepVakif)]
    [InlineData("AYSE 02.2024 BODRO.pdf", PvTur.Bordro)]           // yazım hatası
    [InlineData("AYSE 12 BORDRO.jpeg", PvTur.Bordro)]
    [InlineData("AYSE 10 BORDRO.xls", PvTur.Bordro)]
    [InlineData("AYSE 10 BORDRO.PNG", PvTur.Bordro)]
    [InlineData("AYSE Nisan Maaş Bordro.pdf", PvTur.Bordro)]
    [InlineData("ALI VELI RAM 14.11.2026.pdf", PvTur.Ram)]
    public void Turu_dogru_bulur(string ad, PvTur beklenen) => Assert.Equal(beklenen, PvMantik.Siniflandir(ad));

    [Theory]
    [InlineData("ALI VELI BEP.pdf")]                    // taraf yok
    [InlineData("ALI VELI FATURA.pdf")]
    [InlineData("ALI VELI MEB VAKIF BEP.pdf")]          // iki taraf
    [InlineData("ALI VELI VAKIF BEP DÜZENLEME.xlsx")]   // çalışma tablosu
    [InlineData("ALI VELI dilekçe.pdf")]
    [InlineData("cd49093b5d6ac98f76793b43b1ec1920.jpg")]
    [InlineData("BORDRO FATURA MEB.pdf")]               // karışık
    public void Emin_olamazsa_tahmin_etmez(string ad) => Assert.Null(PvMantik.Siniflandir(ad));

    [Fact]
    public void Turkce_harfler_kulturden_bagimsiz_sadelesir()
        => Assert.Equal("ISIK GUCLU OZCAN", PvMantik.Sadelestir("ışık güçlü özcan"));

    static string Kur(params string[] yollar)
    {
        var kok = Path.Combine(Path.GetTempPath(), "pv_" + Guid.NewGuid().ToString("N"));
        foreach (var y in yollar)
        {
            var tam = Path.Combine(kok, y.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(tam));
            File.WriteAllBytes(tam, new byte[10]);
        }
        return kok;
    }

    [Fact]
    public void Ogrenci_yalniz_yil_klasoru_olan_klasordur()
    {
        var kok = Kur("ÖĞRENCİ A/2026/2026-06/2 BEP VAKIF.pdf", "CLAUDE/ISLENENLER/x.pdf", "EVRAKLAR/ESKILER/y.pdf", "liste.xlsx");
        try { var s = PvMantik.Tara(kok); Assert.Equal(new[] { "Öğrenci A" }, s.Ogrenciler.Select(o => o.Ad).ToArray()); }
        finally { Directory.Delete(kok, true); }
    }

    [Fact]
    public void Hic_bep_ya_da_fatura_yoksa_ay_gerekmiyor()
    {
        // Yalnız bordro geldi: öğrenci o ay gelmemiş, ay atlanır
        var kok = Kur("O/2026/2026-07/1 BORDRO.pdf");
        try { var a = PvMantik.Tara(kok).Ogrenciler[0].Ay("2026-07"); Assert.Equal(PvAyDurum.Gerekmiyor, a.Durum); }
        finally { Directory.Delete(kok, true); }
    }

    [Fact]
    public void Biri_bile_varsa_alti_belge_beklenir()
    {
        var kok = Kur("O/2026/2026-06/5 FATURA MEB.pdf", "O/2026/2026-06/6 FATURA VAKIF.pdf");
        try
        {
            var a = PvMantik.Tara(kok).Ogrenciler[0].Ay("2026-06");
            Assert.Equal(PvAyDurum.Eksik, a.Durum);
            Assert.Equal(new[] { PvTur.Bordro, PvTur.BepVakif, PvTur.BepMeb, PvTur.Ram }, a.Eksikler.ToArray());
        }
        finally { Directory.Delete(kok, true); }
    }

    [Fact]
    public void Tam_ay_tam_sayilir()
    {
        var kok = Kur("O/2026/2026-06/1 BORDRO.pdf", "O/2026/2026-06/2 BEP VAKIF.pdf", "O/2026/2026-06/3 BEP MEB.pdf",
                      "O/2026/2026-06/4 RAM.pdf", "O/2026/2026-06/5 FATURA MEB.pdf", "O/2026/2026-06/6 FATURA VAKIF.pdf");
        try { Assert.Equal(PvAyDurum.Tam, PvMantik.Tara(kok).Ogrenciler[0].Ay("2026-06").Durum); }
        finally { Directory.Delete(kok, true); }
    }

    [Fact]
    public void Eski_aylarda_ram_ayri_belge_sayilmaz()
    {
        var kok = Kur("O/2026/2026-05/V 05 BORDRO.pdf", "O/2026/2026-05/O 05 BEP VAKIF.pdf", "O/2026/2026-05/O 05 BEP MEB.pdf",
                      "O/2026/2026-05/O 05 FATURA MEB.pdf", "O/2026/2026-05/O 05 FATURA VAKIF.pdf");
        try { Assert.Equal(PvAyDurum.Tam, PvMantik.Tara(kok).Ogrenciler[0].Ay("2026-05").Durum); }
        finally { Directory.Delete(kok, true); }
    }

    [Fact]
    public void Pdf_olmayan_ve_buyuk_dosya_sorunlu_sayilir_ama_var_sayilir()
    {
        var kok = Kur("O/2026/2026-06/AYSE 06 BORDRO.jpeg", "O/2026/2026-06/3 BEP MEB.pdf");
        File.WriteAllBytes(Path.Combine(kok, "O", "2026", "2026-06", "3 BEP MEB.pdf"), new byte[3 * 1024 * 1024]);
        try
        {
            var a = PvMantik.Tara(kok).Ogrenciler[0].Ay("2026-06");
            Assert.True(a.Var(PvTur.Bordro));
            Assert.Equal(2, a.Sorunlu.Count());
        }
        finally { Directory.Delete(kok, true); }
    }

    [Fact]
    public void Taninmayan_dosya_listelenir()
    {
        var kok = Kur("O/2026/2026-06/rastgele.pdf");
        try { Assert.Equal(new[] { "rastgele.pdf" }, PvMantik.Tara(kok).Ogrenciler[0].Ay("2026-06").Taninmayan.ToArray()); }
        finally { Directory.Delete(kok, true); }
    }

    [Fact]
    public void Eksik_bordro_listesi_yalniz_baslamis_aylari_sayar()
    {
        var kok = Kur("O/2026/2026-06/5 FATURA MEB.pdf",        // başlamış, bordro yok
                      "O/2026/2026-07/1 BORDRO.pdf",            // yalnız bordro: ay gerekmiyor
                      "O/2026/2026-08/5 FATURA MEB.pdf", "O/2026/2026-08/1 BORDRO.pdf"); // başlamış, bordro var
        try
        {
            var s = PvMantik.Tara(kok);
            var l = PvMantik.EksikBordrolar(s, PvMantik.AyAraligi("2026-06", "2026-08"));
            Assert.Single(l); Assert.Equal(new[] { "2026-06" }, l[0].Aylar.ToArray());
        }
        finally { Directory.Delete(kok, true); }
    }

    [Fact]
    public void Ay_araligi_yil_sonunu_asar()
        => Assert.Equal(new[] { "2026-11", "2026-12", "2027-01" }, PvMantik.AyAraligi("2026-11", "2027-01").ToArray());

    [Fact]
    public void Olmayan_klasor_uyari_verir_hata_vermez()
        => Assert.Single(PvMantik.Tara(Path.Combine(Path.GetTempPath(), "yok_" + Guid.NewGuid().ToString("N"))).Uyarilar);
}

public class PvCiftTests
{
    [Fact]
    public void Ayni_belgeden_iki_dosya_cift_diye_isaretlenir()
    {
        var kok = Path.Combine(Path.GetTempPath(), "pv_" + Guid.NewGuid().ToString("N"));
        var ay = Path.Combine(kok, "O", "2026", "2026-06"); Directory.CreateDirectory(ay);
        File.WriteAllBytes(Path.Combine(ay, "5 FATURA MEB.pdf"), new byte[5]);
        File.WriteAllBytes(Path.Combine(ay, "O 06 FATURA MEB.pdf"), new byte[5]);
        try
        {
            var a = PvMantik.Tara(kok).Ogrenciler[0].Ay("2026-06");
            Assert.Equal(new[] { PvTur.FaturaMeb }, a.Cift.ToArray());
        }
        finally { Directory.Delete(kok, true); }
    }
}
