using System;
using System.Collections.Generic;
using Sem.Mantik;
using Xunit;

public class RaporSorguTests
{
    static readonly DateTime T = new DateTime(2026, 1, 5, 10, 0, 0);
    static readonly string[] Ram = { "RAM" };
    static RaporSecimler Kur()
    {
        var s = new RaporSecimler();
        s.Koy(1, Ram, new List<RaporSecenek> { new RaporSecenek { Anahtar = "a", Ad = "Ada Örnek" }, new RaporSecenek { Anahtar = "b", Ad = "Ada Deneme" } }, T, 100);
        return s;
    }

    [Fact]
    public void Komutlar()
    {
        Assert.Equal(new[] { "RAM", "ÇÖZGER" }, RaporSorgu.Turler("RAPOR"));
        Assert.Equal(new[] { "RAM" }, RaporSorgu.Turler("RAM"));
        Assert.Equal(new[] { "ÇÖZGER" }, RaporSorgu.Turler("COZGER"));
        Assert.Null(RaporSorgu.Turler("RAPORU"));
        Assert.Null(RaporSorgu.Turler(""));
    }

    [Theory]
    [InlineData("2", 2)]
    [InlineData(" 10. ", 10)]
    [InlineData("3)", 3)]
    [InlineData("0", 0)]
    [InlineData("123", 0)]
    [InlineData("2 tane", 0)]
    [InlineData("", 0)]
    public void SecimNo(string metin, int no) => Assert.Equal(no, RaporSorgu.SecimNo(metin));

    [Fact]
    public void SoranSecerBirKez()
    {
        var s = Kur();
        Assert.Null(s.Sec(2, 2, T.AddMinutes(1), 101, out _));   // başkası seçemez
        Assert.Null(s.Sec(1, 3, T.AddMinutes(1), 102, out _));   // listede yok, liste bekler
        Assert.Equal("b", s.Sec(1, 2, T.AddMinutes(1), 103, out var turler).Anahtar);
        Assert.Equal(Ram, turler);
        Assert.Null(s.Sec(1, 1, T.AddMinutes(1), 104, out _));
    }

    [Fact]
    public void SuresiGecenVeListedenOnceYazilan()
    {
        Assert.Null(Kur().Sec(1, 1, T.AddMinutes(11), 101, out _));
        Assert.Null(Kur().Sec(1, 1, T, 99, out _));
    }

    [Fact]
    public void AyniAdlilarAyirtEdilir()
    {
        var l = new List<RaporSecenek> { new RaporSecenek { Ad = "Ada Örnek", Ek = "son rapor 01.02.2026" }, new RaporSecenek { Ad = "Ada Örnek", Ek = "raporu yok" }, new RaporSecenek { Ad = "Can Örnek", Ek = "raporu yok" } };
        Assert.Equal("1. Ada Örnek (son rapor 01.02.2026)\n2. Ada Örnek (raporu yok)\n3. Can Örnek", RaporSecimler.Satirlar(l));
    }
}
