using Sem.Mantik;
using Xunit;

public class BicimTests
{
    [Theory]
    [InlineData("5321234567", "0532 123 45 67")]
    [InlineData("+90 (532) 123-45-67", "0532 123 45 67")]
    [InlineData("05321234567 / 0312 123 45 67", "0532 123 45 67 / 0312 123 45 67")]
    [InlineData("anne 0532 123 45 67", "anne 0532 123 45 67")]
    [InlineData("123 45", "123 45")]
    [InlineData(null, "")]
    public void Telefon(string girdi, string cikti) => Assert.Equal(cikti, Bicim.Telefon(girdi));

    [Theory]
    [InlineData("ATATÜRK MAHALLESİ  CUMHURİYET CADDESİ NO : 12/a SİNCAN/ANKARA", "Atatürk Mah. Cumhuriyet Cad. No:12/A Sincan/Ankara")]
    [InlineData("istiklal mh.gül sokak no5, etimesgut", "İstiklal Mah. Gül Sk. No:5, Etimesgut")]
    [InlineData("TOKİ Konutları McKenzie Sk. D:4", "TOKİ Konutları McKenzie Sk. D:4")]
    [InlineData("Nohutlu Mah. Norm Sk.", "Nohutlu Mah. Norm Sk.")]
    [InlineData("Kat:2 Daire:3", "Kat:2 Daire:3")]
    [InlineData("5.sokak", "5. Sk.")]
    [InlineData("Mah.1234. Sokak", "Mah. 1234. Sk.")]
    [InlineData("Gül Sk.,No:5", "Gül Sk., No:5")]
    [InlineData("II. CADDE", "II. Cad.")]
    [InlineData("5b blok 5'inci kat", "5B Blok 5'inci Kat")]
    [InlineData("", "")]
    public void Adres(string girdi, string cikti) => Assert.Equal(cikti, Bicim.Adres(girdi));

    [Fact]
    public void RaporNo()
    {
        Assert.Equal("AB123", Bicim.RaporNo(" ab 123 "));
        Assert.Equal("RI5", Bicim.RaporNo("ri5"));
    }
}
