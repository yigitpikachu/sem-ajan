using System;
using System.IO;
using System.Linq;
using Sem.Mantik;
using Xunit;

public class GelenKaydiTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "gelen_" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(dir, true); } catch { } }
    static readonly DateTime T = new DateTime(2026, 12, 22, 10, 0, 0);

    [Fact]
    public void Yazilan_aynen_okunur_en_yenisi_basta_eskiler_gelmez()
    {
        var k = new GelenKaydi(Path.Combine(dir, "g.txt")); Assert.Empty(k.Oku(T));
        k.Ekle(new Gelen { Zaman = T.AddDays(-31), Metin = "eski" });
        k.Ekle(new Gelen { Zaman = T.AddHours(-1), Tur = GelenTur.Dosya, Kimden = "İdare", Metin = "a.pdf", Klasor = @"C:\K", Dosya = "a.pdf" });
        k.Ekle(new Gelen { Zaman = T, Tur = GelenTur.Mesaj, Kimden = "Müdür", Metin = "iki\nsatır\tsekme", Yanit = "sem:1" });
        File.AppendAllText(Path.Combine(dir, "g.txt"), "bozuk satır\r\n");
        var l = k.Oku(T); Assert.Equal(2, l.Count); Assert.Equal("iki\nsatır\tsekme", l[0].Metin); Assert.Equal("sem:1", l[0].Yanit); Assert.Equal(GelenTur.Dosya, l[1].Tur); Assert.Equal("a.pdf", l[1].Dosya);
        k.Temizle(); Assert.Empty(k.Oku(T));
    }

    [Fact]
    public void Dosya_sinirsiz_buyumez()
    {
        var y = Path.Combine(dir, "g.txt"); var k = new GelenKaydi(y);
        for (int i = 0; i < GelenKaydi.EnCok + 60; i++) k.Ekle(new Gelen { Zaman = T.AddMinutes(i), Metin = i.ToString() });
        Assert.True(File.ReadAllLines(y).Length <= GelenKaydi.EnCok + 50); var l = k.Oku(T.AddHours(8)); Assert.Equal(GelenKaydi.EnCok, l.Count); Assert.Equal((GelenKaydi.EnCok + 59).ToString(), l[0].Metin);
    }
}
