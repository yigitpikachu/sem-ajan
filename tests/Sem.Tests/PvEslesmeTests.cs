using Sem.PolisVakfi;
using Xunit;

public class PvEslesmeTests
{
    static readonly PvKisi[] liste = { new PvKisi { Ad = "Ali Veli", Tc = "11111111111" }, new PvKisi { Ad = "Ayşe Kaya" } };

    [Theory]
    [InlineData("11111111111", "Başka Ad", "Ali Veli")]
    [InlineData("22222222222", "Ali Veli", "")]        // adaş, TC farklı
    [InlineData("AD:ALI VELI", "Ali Veli", "Ali Veli")]
    [InlineData("33333333333", "Ayşe Kaya", "Ayşe Kaya")]
    [InlineData("", "Yok Kimse", null)]
    public void AdiBul(string tc, string ad, string beklenen) => Assert.Equal(beklenen, PvDepo.AdiBul(liste, tc, ad));
}
