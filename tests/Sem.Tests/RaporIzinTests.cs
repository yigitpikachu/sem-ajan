using Sem.Mantik;
using Xunit;

public class RaporIzinTests
{
    [Theory]
    [InlineData("MUD=yonet;IDARE=gor", "idare", "gor")]
    [InlineData("MUD=yonet;IDARE=gor", "MUD", "yonet")]
    [InlineData("MUD=yonet", "YABANCI", "")]
    [InlineData("MUD=tam", "MUD", "")]
    [InlineData("MUD=yonet", "", "")]
    [InlineData(null, "MUD", "")]
    public void Izin(string izinler, string pc, string sonuc) => Assert.Equal(sonuc, RaporIzin.Bul(izinler, pc));

    [Theory]
    [InlineData("RAPOR_DOSYA", true)]
    [InlineData("RAPOR_DURUM", true)]
    [InlineData("RAPOR_KALDIR", false)]
    [InlineData("RAPOR_VELI", false)]
    [InlineData("RAPOR_IZINLER", false)]
    public void Komut(string komut, bool olur) => Assert.Equal(olur, RaporIzin.YedektenOkunur(komut));
}
