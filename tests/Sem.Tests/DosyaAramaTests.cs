using System;
using System.IO;
using System.Linq;
using Sem.Ortak;
using Xunit;

public class DosyaAramaTests
{
    [Theory]
    [InlineData("Veli İzin Dilekçesi.pdf", "veli izin", true)]
    [InlineData("ŞİİR.DOCX", "siir", true)]
    [InlineData("FILE.txt", "file", true)]
    [InlineData("izin-veli.pdf", "veli izin", true)]
    [InlineData("veli.pdf", "veli izin", false)]
    [InlineData("veli.pdf", "  ", false)]
    public void Uyuyor(string ad, string aranan, bool beklenen) => Assert.Equal(beklenen, DosyaAramaMantik.Uyuyor(ad, DosyaAramaMantik.Kelimeler(aranan)));

    [Fact]
    public void AltKlasorlerdeBulurSistemKlasorunuAtlarSinirdaDurur()
    {
        var kok = Path.Combine(Path.GetTempPath(), "ara_" + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (var k in new[] { "a/b", "AppData" }) { Directory.CreateDirectory(Path.Combine(kok, k)); File.WriteAllText(Path.Combine(kok, k, "plan.txt"), "x"); }
            File.WriteAllText(Path.Combine(kok, "plan2.txt"), "x"); File.WriteAllText(Path.Combine(kok, "~$plan.txt"), "x");
            var l = DosyaAramaMantik.Ara(new[] { kok, kok }, "plan", out bool yarim);
            Assert.Equal(new[] { "plan2.txt", "plan.txt" }, l.Select(f => f.Name).ToArray());
            Assert.False(yarim);
            Assert.Single(DosyaAramaMantik.Ara(new[] { kok }, "plan", out yarim, 20000, 1)); Assert.True(yarim);
        }
        finally { Directory.Delete(kok, true); }
    }
}
