using System;
using System.IO;
using System.Linq;
using Sem.PolisVakfi;
using Xunit;

public class PvDenetimTests : IDisposable
{
    readonly string ust = Path.Combine(Path.GetTempPath(), "pvden_" + Guid.NewGuid().ToString("N"));
    readonly string kok, kaynak;
    public PvDenetimTests() { kok = Path.Combine(ust, "kok"); kaynak = Path.Combine(ust, "kaynak"); Directory.CreateDirectory(kok); Directory.CreateDirectory(kaynak); }
    public void Dispose() { try { Directory.Delete(ust, true); } catch { } }
    string Dosya(string ad, string icerik) { var y = Path.Combine(kaynak, ad); File.WriteAllText(y, icerik); return y; }

    [Fact]
    public void Yukleme_kopyalar_aslina_dokunmaz_ustune_yazmaz()
    {
        var f = Dosya("ruhsat.pdf", "bir");
        var s = PvDenetim.Yukle(kok, "Kurum", new[] { f }); Assert.Equal(1, s.Eklenen); Assert.Empty(s.Hatalar); Assert.True(File.Exists(f));
        Assert.Equal(1, PvDenetim.Yukle(kok, "Kurum", new[] { f }).ZatenVar);
        File.WriteAllText(f, "iki"); Assert.Equal(1, PvDenetim.Yukle(kok, "Kurum", new[] { f }).Eklenen);
        var b = PvDenetim.Listele(kok).Single(); Assert.Equal("Kurum", b.Ad);
        Assert.Equal(new[] { "ruhsat (2).pdf", "ruhsat.pdf" }, b.Evraklar.Select(e => e.Ad).OrderBy(x => x, StringComparer.Ordinal));
        Assert.Equal("bir", File.ReadAllText(Path.Combine(PvDenetim.Yol(kok), "Kurum", "ruhsat.pdf")));
        Assert.Equal(1, PvDenetim.Yukle(kok, "Kurum", new[] { f }).ZatenVar); // "(2)" ile aynı içerik
    }

    [Fact]
    public void Okunamayan_dosya_digerlerini_durdurmaz()
    {
        var s = PvDenetim.Yukle(kok, "", new[] { Path.Combine(kaynak, "yok.pdf"), Dosya("a.pdf", "a"), kaynak });
        Assert.Equal(1, s.Eklenen); Assert.Equal(2, s.Hatalar.Count); Assert.Equal("", PvDenetim.Listele(kok).Single().Ad);
        Assert.Single(Directory.GetFiles(PvDenetim.Yol(kok)));
    }

    [Fact]
    public void Basliklar_eklenir_adi_degisir_yalniz_bosken_kalkar()
    {
        var ad = "  Personel: listesi? "; Assert.Null(PvDenetim.BaslikEkle(kok, ref ad)); Assert.Equal("Personel listesi", ad);
        Assert.NotNull(PvDenetim.BaslikEkle(kok, ref ad)); var bos = " .. "; Assert.NotNull(PvDenetim.BaslikEkle(kok, ref bos)); var con = "con"; Assert.NotNull(PvDenetim.BaslikEkle(kok, ref con));
        PvDenetim.Yukle(kok, ad, new[] { Dosya("p.xlsx", "p") }); Assert.NotNull(PvDenetim.BaslikKaldir(kok, ad));
        var yeni = "PERSONEL LİSTESİ"; Assert.Null(PvDenetim.BaslikAdDegistir(kok, ad, ref yeni)); Assert.Equal(yeni, PvDenetim.Listele(kok).Single().Ad);
        PvDenetim.Kaldir(kok, PvDenetim.Listele(kok).Single().Evraklar.Single().Yol); Assert.Null(PvDenetim.BaslikKaldir(kok, yeni)); Assert.Empty(PvDenetim.Listele(kok));
        Assert.Single(Directory.GetFiles(Path.Combine(kok, PvBelgeler.KaldirilanKlasor)));
    }

    [Fact]
    public void Tasima_ve_ad_degistirme_uzerine_yazmaz()
    {
        PvDenetim.Yukle(kok, "A", new[] { Dosya("x.pdf", "1") }); PvDenetim.Yukle(kok, "B", new[] { Dosya("x.pdf", "2") });
        var a = PvDenetim.Listele(kok)[0].Evraklar[0].Yol; var yeni = PvDenetim.Tasi(kok, a, "B"); Assert.EndsWith("x (2).pdf", yeni);
        string y; Assert.NotNull(PvDenetim.AdDegistir(kok, yeni, "x", out y)); Assert.Null(PvDenetim.AdDegistir(kok, yeni, "yangın raporu.pdf", out y)); Assert.EndsWith("yangın raporu.pdf", y);
        Assert.Throws<Exception>(() => PvDenetim.Kaldir(kok, Dosya("dis.pdf", "d"))); Assert.Throws<Exception>(() => PvDenetim.Tasi(kok, y, @"..\DISARI"));
    }

    [Fact]
    public void Denetim_klasoru_ogrenci_sayilmaz()
    {
        PvDenetim.Yukle(kok, "2026", new[] { Dosya("x.pdf", "1") });
        Assert.Empty(PvMantik.Tara(kok).Ogrenciler);
        Assert.NotNull(PvDepo.Dogrula(new PvKisi { Ad = "Denetim Evrakları", Tc = "10000000146" }, new System.Collections.Generic.List<PvKisi>()));
    }
}
