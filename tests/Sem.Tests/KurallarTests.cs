using System;
using System.Collections.Generic;
using Sem.Mantik;
using Xunit;

public class KurallarTests
{
    static readonly DateTime T = new DateTime(2026, 12, 22, 18, 0, 0);

    [Fact]
    public void Is_yoksa_hemen_kapanir() => Assert.Equal(BakimAdimi.Kapat, new BakimSonrasi().Adim(T, 0, 5));

    [Fact]
    public void Bakim_bitince_uyari_suresi_bastan_verilir()
    {
        var b = new BakimSonrasi();
        Assert.Equal(BakimAdimi.Bekle, b.Adim(T, 1, 5)); Assert.Equal(BakimAdimi.Bekle, b.Adim(T.AddMinutes(40), 1, 5));
        Assert.Equal(BakimAdimi.Uyar, b.Adim(T.AddMinutes(41), 0, 5)); Assert.Equal(T.AddMinutes(46), b.Hedef);
        Assert.Equal(BakimAdimi.Uyar, b.Adim(T.AddMinutes(45.9), 0, 5)); Assert.Equal(BakimAdimi.Kapat, b.Adim(T.AddMinutes(46), 0, 5));
    }

    [Fact]
    public void Geri_sayarken_yeni_is_baslarsa_beklenir_2_saatte_yine_uyarir()
    {
        var b = new BakimSonrasi(); b.Adim(T, 1, 5); b.Adim(T.AddMinutes(10), 0, 5);
        Assert.Equal(BakimAdimi.Bekle, b.Adim(T.AddMinutes(12), 1, 5)); Assert.Null(b.Hedef);
        Assert.Equal(BakimAdimi.Uyar, b.Adim(T.AddMinutes(120), 1, 5)); Assert.Equal(BakimAdimi.Kapat, b.Adim(T.AddMinutes(125), 1, 5));
        b.Sifirla(); Assert.Equal(BakimAdimi.Kapat, b.Adim(T.AddMinutes(126), 0, 5));
    }

    [Fact]
    public void Bakimdan_sonra_ertele_simdiden_sayar()
    {
        Assert.Equal(56, BakimSonrasi.ErteleToplami(T, T.AddMinutes(41), 0, 15));
        Assert.Equal(75, BakimSonrasi.ErteleToplami(T, T.AddMinutes(41), 60, 15));
    }

    [Fact]
    public void Yedekte_gunun_ilk_hali_silinmez()
    {
        var var_ = new HashSet<string>(); var k = System.IO.Path.Combine("Eski", "liste.xlsx");
        string Ekle() { var y = YedekSurum.Yol(k, T.AddMinutes(32), var_.Contains); Assert.True(var_.Add(y)); return System.IO.Path.GetFileName(y); }
        Assert.Equal("liste.xlsx", Ekle()); Assert.Equal("liste (18.32).xlsx", Ekle()); Assert.Equal("liste (18.32, 2).xlsx", Ekle());
    }

    [Fact]
    public void Sifre_bu_bilgisayarda_degismezse_neden_doner()
    {
        Assert.Null(SifreGecisi.BuBilgisayar(y => y ? throw new Exception("gerekmez") : (string)null));
        Assert.Equal("Geçersiz", SifreGecisi.BuBilgisayar(y => y ? "olmadı" : "Geçersiz"));
        Assert.Equal("kapalı", SifreGecisi.BuBilgisayar(y => throw new Exception("kapalı")));
        Assert.Null(SifreGecisi.BuBilgisayar(y => y ? null : throw new TimeoutException())); // cevap kayboldu ama değişti
    }
}
