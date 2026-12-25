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
    public void IleridekilerYaklasanlariTamamlarVeKisaYazilir()
    {
        var a = new IsKaydi { Id = "a", Ad = "Yakın", Tarih = G(2027, 1, 12), UyariGun = 3 };
        var b = new IsKaydi { Id = "b", Ad = "Uzak", Tarih = G(2027, 6, 1), Tekrar = "yillik" };
        var c = new IsKaydi { Id = "c", Ad = "Sınırda", Tarih = G(2027, 1, 14), UyariGun = 3 };
        var biten = new IsKaydi { Id = "d", Ad = "Biten", Tarih = G(2027, 2, 1), Tekrar = "tek", Yapilan = G(2027, 2, 1) };
        var l = IsMantik.Ileridekiler(new[] { b, a, c, biten }, G(2027, 1, 10));
        Assert.Equal(new[] { "c", "b" }, new[] { l[0].Is.Id, l[1].Is.Id }); Assert.Equal(2, l.Count);
        Assert.Equal("4 gün", IsMantik.KisaKalan(l[0].Gun, G(2027, 1, 10))); Assert.Equal("5 ay", IsMantik.KisaKalan(l[1].Gun, G(2027, 1, 10)));
    }

    [Fact]
    public void KartaYalnizSecilenBilgisayarinIsleriGider()
    {
        var a = new IsKaydi { Id = "a", Ad = "Ortak", Tarih = G(2027, 1, 12), Pcler = { "IDARE-1", "OGRETMEN" } };
        var b = new IsKaydi { Id = "b", Ad = "Müdür", Tarih = G(2027, 1, 12) };
        var c = new IsKaydi { Id = "c", Ad = "Biten", Tarih = G(2027, 1, 1), Tekrar = "tek", Yapilan = G(2027, 1, 1), Pcler = { "IDARE-1" } };
        var liste = new[] { a, b, c };
        Assert.Equal(new[] { "IDARE-1", "OGRETMEN" }, IsMantik.Oku(new[] { IsMantik.Satir(a) })[0].Pcler);
        var kart = IsMantik.Oku(IsMantik.KartSatirlari(liste, "idare-1"));
        Assert.Equal("a", Assert.Single(kart).Id); Assert.Empty(kart[0].Pcler); // öbür bilgisayarların adı gitmez
        Assert.Empty(IsMantik.KartSatirlari(liste, "KURUCU"));
    }

    [Fact]
    public void KarttakiIsaretBirKezIslenir()
    {
        var k = new IsKaydi { Id = "a", Ad = "Kira", Tarih = G(2027, 1, 5) };
        var i = IsMantik.IsaretOku(IsMantik.Isaret("a", G(2027, 1, 5))).Value;
        Assert.True(IsMantik.YapildiGun(new[] { k }, i.Id, i.Gun, G(2027, 1, 5)));
        Assert.False(IsMantik.YapildiGun(new[] { k }, i.Id, i.Gun, G(2027, 1, 5))); // aynı işaret ikinci kez gelirse sonraki ay kapanmaz
        Assert.Equal(G(2027, 2, 5), IsMantik.Sonraki(k));
        Assert.Null(IsMantik.IsaretOku("a")); Assert.Null(IsMantik.IsaretOku("|2027-01-05")); Assert.Null(IsMantik.IsaretOku("a|bozuk"));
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
        Assert.Empty(geri[0].Pcler);
        Assert.Single(geri); Assert.Equal("Yakın sekmeli", geri[0].Ad); Assert.Equal("yillik", geri[0].Tekrar);
    }
}
