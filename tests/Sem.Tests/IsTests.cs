using System;
using Sem.Mantik;
using Xunit;

public class IsTests
{
    static DateTime G(int y, int a, int g) => new DateTime(y, a, g);

    [Fact]
    public void AylikKisaAydaSonGuneInerVeGeriDoner()
    {
        var k = new IsKaydi { Id = "1", Ad = "SGK", Tarih = G(2027, 1, 31), Tekrar = "aylik" };
        Assert.Equal(G(2027, 1, 31), IsMantik.Sonraki(k));
        IsMantik.Yapildi(k, G(2027, 1, 30)); Assert.Equal(G(2027, 2, 28), IsMantik.Sonraki(k));
        IsMantik.Yapildi(k, G(2027, 2, 28)); Assert.Equal(G(2027, 3, 31), IsMantik.Sonraki(k));
    }

    [Fact]
    public void BirikenDonemlerTekTiklaKapanirTekSeferlikBiter()
    {
        var k = new IsKaydi { Id = "1", Ad = "Kira", Tarih = G(2026, 1, 5), Tekrar = "aylik" };
        IsMantik.Yapildi(k, G(2026, 4, 10)); Assert.Equal(G(2026, 5, 5), IsMantik.Sonraki(k));
        var t = new IsKaydi { Id = "2", Ad = "Ruhsat", Tarih = G(2027, 3, 1), Tekrar = "tek" };
        IsMantik.Yapildi(t, G(2027, 2, 1)); Assert.Null(IsMantik.Sonraki(t));
    }

    [Fact]
    public void YaklasanVeGecikenSiralanirSatirGidipGelir()
    {
        var a = new IsKaydi { Id = "a", Ad = "Uzak", Tarih = G(2027, 3, 1), UyariGun = 3 };
        var b = new IsKaydi { Id = "b", Ad = "Yakın\tsekmeli", Tarih = G(2027, 1, 12), UyariGun = 3, Tekrar = "yillik" };
        var c = new IsKaydi { Id = "c", Ad = "Geciken", Tarih = G(2027, 1, 1), UyariGun = 0, Tekrar = "tek" };
        var l = IsMantik.Yaklasanlar(new[] { a, b, c }, G(2027, 1, 10));
        Assert.Equal(new[] { "c", "b" }, new[] { l[0].Is.Id, l[1].Is.Id }); Assert.Equal(2, l.Count);
        Assert.Equal("9 gün gecikti", IsMantik.Kalan(l[0].Gun, G(2027, 1, 10)));
        var geri = IsMantik.Oku(new[] { IsMantik.Satir(b), "bozuk satır" });
        Assert.Single(geri); Assert.Equal("Yakın sekmeli", geri[0].Ad); Assert.Equal("yillik", geri[0].Tekrar);
    }
}
