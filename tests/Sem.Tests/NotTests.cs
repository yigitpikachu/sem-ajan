using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Sem.Mantik;
using Xunit;

public class NotTests : IDisposable
{
    readonly string kok = Path.Combine(Path.GetTempPath(), "sem-not-" + Guid.NewGuid().ToString("N"));
    string Gelen => Path.Combine(kok, "gelen.txt");
    string Dosya(string id, string ek = "") => Path.Combine(kok, "notlar", id + ".not" + ek);
    static readonly DateTime Bugun = new DateTime(2026, 12, 25);

    public NotTests() { Directory.CreateDirectory(kok); NotDeposu.AnaKlasor = () => kok; NotDeposu.GelenDosya = () => Gelen; }
    public void Dispose() => Directory.Delete(kok, true);

    [Fact] public void Yazilan_not_aynen_okunur()
    {
        var n = new NotKaydi { Id = "a", Metin = "Başlık\r\n\r\nuzunluk=5\nİkinci", Degisme = DateTime.UtcNow, Masaustu = false, IsGunu = Bugun, Pcler = { "IDARE-ELA", "MUCAHIT" }, Surum = 7 };
        var o = NotMantik.Oku("a", NotMantik.Yaz(n));
        Assert.Equal("Başlık\n\nuzunluk=5\nİkinci", o.Metin); Assert.Equal(n.Degisme, o.Degisme); Assert.False(o.Masaustu); Assert.Equal(Bugun, o.IsGunu); Assert.Equal(n.Pcler, o.Pcler); Assert.Equal(7, o.Surum); Assert.Null(o.Silinme);
    }

    [Fact] public void Yarim_ya_da_bozuk_dosya_saglam_sayilmaz()
    {
        var s = NotMantik.Yaz(new NotKaydi { Id = "a", Metin = "uzun bir metin" });
        for (int i = 0; i < s.Length; i++) Assert.Null(NotMantik.Oku("a", s.Substring(0, i)));
        Assert.Null(NotMantik.Oku("a", new string('\0', 200))); Assert.Null(NotMantik.Oku("a", null));
    }

    [Theory] [InlineData("")] [InlineData("bozuk")] [InlineData(null)]
    public void Asil_dosya_bozulursa_ya_da_yoksa_yedek_okunur(string bozuk)
    {
        NotDeposu.MetinYaz("a", "bir", null); NotDeposu.MetinYaz("a", "bir iki", "bir");
        if (bozuk == null) File.Delete(Dosya("a")); else File.WriteAllText(Dosya("a"), bozuk);
        Assert.Equal("bir", NotDeposu.Liste().Single().Metin);
    }

    [Fact] public void Diske_islenmis_ama_yerine_konmamis_yeni_hal_kaybolmaz()
    {
        NotDeposu.MetinYaz("a", "bir", null);
        File.WriteAllText(Dosya("a", ".yeni"), NotMantik.Yaz(new NotKaydi { Id = "a", Metin = "bir iki", Surum = 2 }));
        Assert.Equal("bir iki", NotDeposu.Getir("a").Metin);
        File.WriteAllText(Dosya("a", ".yeni"), "# sem-not\nyar"); Assert.Equal("bir", NotDeposu.Getir("a").Metin);
        NotDeposu.MetinYaz("a", "bir üç", "bir"); Assert.Equal("bir üç", NotDeposu.Getir("a").Metin); Assert.False(File.Exists(Dosya("a", ".yeni")));
    }

    [Fact] public void Hic_okunamayan_notun_ustune_yazilmaz()
    {
        NotDeposu.MetinYaz("a", "bir", null); File.WriteAllText(Dosya("a"), "bozuk");
        Assert.ThrowsAny<IOException>(() => NotDeposu.MetinYaz("a", "yeni", "bir")); Assert.Equal("bozuk", File.ReadAllText(Dosya("a")));
        NotDeposu.Hepsi(out int n); Assert.Equal(1, n);
    }

    static FileStream Kilitle(string yol) => new FileStream(yol, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

    [Fact] public void Dosya_kilitliyken_degistirince_eski_yaziya_donulmez()
    {
        NotDeposu.MetinYaz("a", "eski", null); NotDeposu.MetinYaz("a", "eski + eklenen", "eski");
        using (Kilitle(Dosya("a")))
        {
            Assert.ThrowsAny<IOException>(() => NotDeposu.MasaustuYaz("a", false)); Assert.ThrowsAny<IOException>(() => NotDeposu.Getir("a")); Assert.ThrowsAny<IOException>(() => NotDeposu.Liste());
            NotDeposu.Hepsi(out int n); Assert.Equal(1, n); Assert.Null(NotDeposu.HepsiBellekten());
        }
        NotDeposu.MasaustuYaz("a", false); Assert.Equal("eski + eklenen", NotDeposu.Getir("a").Metin); Assert.False(NotDeposu.Getir("a").Masaustu);
    }

    [Fact] public void Kisa_sureli_kilitte_beklenir()
    {
        NotDeposu.MetinYaz("a", "eski", null); NotDeposu.MetinYaz("a", "son", "eski"); var k = Kilitle(Dosya("a"));
        var t = Task.Run(async () => { await Task.Delay(60); k.Dispose(); }); NotDeposu.MasaustuYaz("a", false); t.Wait(); Assert.Equal("son", NotDeposu.Getir("a").Metin);
    }

    [Fact] public void Kart_secimleri_kilitliyken_sifirlanmaz()
    {
        NotDeposu.KartDegistir(k => { k.Kisayol = 5; k.Kaldirilan.Add("x"); });
        using (Kilitle(Path.Combine(kok, "not-kart.txt"))) Assert.ThrowsAny<IOException>(() => NotDeposu.KartDegistir(k => k.Acik = true));
        NotDeposu.KartDegistir(k => k.Acik = true); var d = NotDeposu.Kart(); Assert.Equal(5, d.Kisayol); Assert.Contains("x", d.Kaldirilan);
    }

    [Fact] public void Yarim_kalan_yazis_yeniden_denenince_kopya_not_cikmaz()
    {
        NotDeposu.MetinYaz("a", "bir", null); Directory.CreateDirectory(Dosya("a", ".yedek")); // yerine koyma başarısız olsun
        Assert.ThrowsAny<Exception>(() => NotDeposu.MetinYaz("a", "bir iki", "bir")); Directory.Delete(Dosya("a", ".yedek"));
        NotDeposu.MetinYaz("a", "bir iki üç", "bir"); Assert.Equal("bir iki üç", NotDeposu.Liste().Single().Metin);
    }

    [Fact] public void Panel_degismeyen_notlari_bellekten_okur()
    {
        NotDeposu.MetinYaz("a", "bir", null); var l = NotDeposu.HepsiBellekten(); Assert.Same(l, NotDeposu.HepsiBellekten());
        System.Threading.Thread.Sleep(20); NotDeposu.MetinYaz("a", "iki", "bir"); Assert.Equal("iki", NotDeposu.HepsiBellekten().Single().Metin);
    }

    [Fact] public void Iki_panelin_notlari_birbirini_silmez()
    {
        System.Collections.Generic.List<string> S(string id) => NotMantik.GonderSatirlari(new[] { new NotKaydi { Id = id, Metin = "not " + id, Degisme = Bugun, Pcler = { "PC" } } }, "PC");
        var d = NotMantik.GelenBirlestir(new string[0], "MUDUR", "o1", S("a")); d = NotMantik.GelenBirlestir(d, "ELA", "o2", S("b"));
        Assert.Equal("o1", NotMantik.GelenOzeti(d[0], "mudur")); Assert.Equal("o2", NotMantik.GelenOzeti(d[0], "ELA")); Assert.Equal(new[] { "a", "b" }, NotMantik.GonderilenOku(d.Skip(1)).Select(n => n.Id));
        d = NotMantik.GelenBirlestir(d, "MUDUR", "o3", S("c")); Assert.Equal(new[] { "b", "c" }, NotMantik.GonderilenOku(d.Skip(1)).Select(n => n.Id));
        d = NotMantik.GelenBirlestir(d, "MUDUR", "", new string[0]); Assert.Equal("", NotMantik.GelenOzeti(d[0], "MUDUR")); Assert.Equal("b", NotMantik.GonderilenOku(d.Skip(1)).Single().Id);
        Assert.Empty(NotMantik.GelenBirlestir(d, "ELA", "", new string[0]));
    }

    [Fact] public void Iki_pencerede_degisen_notun_iki_hali_de_kalir()
    {
        NotDeposu.MetinYaz("a", "ilk", null); NotDeposu.MetinYaz("a", "pencerede", "ilk"); NotDeposu.MetinYaz("a", "kartta", "ilk");
        Assert.Equal(new[] { "kartta", "pencerede" }, NotDeposu.Liste().Select(n => n.Metin).OrderBy(x => x)); Assert.Equal("kartta", NotDeposu.Getir("a").Metin);
        NotDeposu.MetinYaz("a", "kartta 2", "kartta"); Assert.Equal(2, NotDeposu.Liste().Count);
    }

    [Fact] public void Ayni_anda_yazan_isler_birbirini_bozmaz()
    {
        Parallel.For(0, 40, i => NotDeposu.MetinYaz("n" + i % 8, "metin " + i, null));
        Assert.Equal(8, NotDeposu.Liste().Count); Assert.All(NotDeposu.Liste(), n => Assert.StartsWith("metin ", n.Metin));
    }

    [Fact] public void Silinen_30_gun_geri_alinir_sonra_kalkar()
    {
        NotDeposu.MetinYaz("a", "bir", null); NotDeposu.MetinYaz("a", "bir iki", "bir"); NotDeposu.Sil("a");
        Assert.Empty(NotDeposu.Liste()); Assert.Equal("bir iki", NotDeposu.Silinenler().Single().Metin);
        NotDeposu.GeriAl("a"); Assert.Equal("bir iki", NotDeposu.Liste().Single().Metin);
        NotDeposu.Sil("a"); NotDeposu.Temizle(DateTime.UtcNow.AddDays(29.9)); Assert.Single(NotDeposu.Silinenler());
        NotDeposu.Temizle(DateTime.UtcNow.AddDays(30.1)); Assert.Empty(NotDeposu.Silinenler()); Assert.Empty(Directory.GetFiles(Path.Combine(kok, "notlar")));
    }

    [Fact] public void Ici_bosaltilan_not_eski_metniyle_silinenlere_gider()
    {
        NotDeposu.MetinYaz("a", "önemli", null); NotDeposu.MetinYaz("a", "ö", "önemli"); NotDeposu.Sil("a", "önemli");
        Assert.Equal("önemli", NotDeposu.Silinenler().Single().Metin);
    }

    [Fact] public void Masaustu_secimi_ve_gonderme_degisme_anini_bozmaz()
    {
        NotDeposu.MetinYaz("a", "bir", null); var t = NotDeposu.Getir("a").Degisme;
        NotDeposu.MasaustuYaz("a", false); NotDeposu.PclerYaz("a", new[] { "ELA" }); var n = NotDeposu.Getir("a");
        Assert.Equal(t, n.Degisme); Assert.False(n.Masaustu); Assert.Equal(new[] { "ELA" }, n.Pcler);
    }

    void GelenYaz(params NotKaydi[] l) => File.WriteAllLines(Gelen, new[] { "# damga" }.Concat(NotMantik.GonderSatirlari(l, "ELA")));
    static NotKaydi G(string id, string m) => new NotKaydi { Id = id, Metin = m, Degisme = Bugun, Pcler = { "Ela" } };

    [Fact] public void Yonetimden_gelen_not_bir_kez_haber_verilir_gizlenir_kaldirilir()
    {
        Assert.Empty(NotDeposu.YeniGelenler());
        GelenYaz(G("w", "Wi-Fi\nşifre: 1234")); Assert.Equal("w", NotDeposu.YeniGelenler().Single().Id); Assert.Empty(NotDeposu.YeniGelenler());
        Assert.True(NotDeposu.Kart().Acik); var n = NotDeposu.Liste().Single(); Assert.True(n.Gonderilen); Assert.True(n.Masaustu); Assert.Equal("Wi-Fi\nşifre: 1234", n.Metin);
        NotDeposu.MasaustuYaz("w", false); Assert.False(NotDeposu.Liste().Single().Masaustu);
        NotDeposu.Sil("w"); Assert.Empty(NotDeposu.Liste()); NotDeposu.GeriAl("w"); Assert.Single(NotDeposu.Liste());
        NotDeposu.Sil("w"); GelenYaz(G("w", "Wi-Fi 2"), G("y", "Yazıcı")); Assert.Equal("y", NotDeposu.YeniGelenler().Single().Id); Assert.Single(NotDeposu.Liste());
        File.Delete(Gelen); NotDeposu.YeniGelenler(); Assert.Empty(NotDeposu.Kart().Kaldirilan);
    }

    [Fact] public void Gonderme_yalniz_secilen_bilgisayara_ve_silinmemis_nota()
    {
        var l = new[] { G("a", "bir"), new NotKaydi { Id = "b", Metin = "kendi" }, new NotKaydi { Id = "c", Metin = "silik", Pcler = { "ELA" }, Silinme = Bugun } };
        Assert.Equal("bir", NotMantik.GonderilenOku(NotMantik.GonderSatirlari(l, "ela")).Single().Metin); Assert.Empty(NotMantik.GonderSatirlari(l, "MUCAHIT"));
        Assert.Empty(NotMantik.GonderilenOku(new[] { "..\\x\t\tQQ==", "a\tb", "a\t\t!!" }));
    }

    [Fact] public void Teslim_durumu_metin_degisince_yeniden_beklenir()
    {
        var n = G("a", "bir"); NotDeposu.TeslimYaz("ELA", new[] { n }); Assert.Contains(NotDeposu.TeslimAnahtari(n), NotDeposu.Teslim()["ela"]);
        n.Degisme = n.Degisme.AddSeconds(1); Assert.DoesNotContain(NotDeposu.TeslimAnahtari(n), NotDeposu.Teslim()["ELA"]);
        NotDeposu.TeslimYaz("ELA", new NotKaydi[0]); Assert.Empty(NotDeposu.Teslim());
    }

    [Fact] public void Kart_durumu_ve_damga()
    {
        var d = NotDeposu.Damga(); NotDeposu.KartDegistir(k => { k.X = -1200; k.Y = 40; k.Acik = true; }); var o = NotDeposu.Kart();
        Assert.Equal((-1200, 40, true), (o.X.Value, o.Y.Value, o.Acik)); Assert.NotEqual(d, d = NotDeposu.Damga());
        NotDeposu.MetinYaz("a", "x", null); Assert.NotEqual(d, d = NotDeposu.Damga()); Assert.Equal(d, NotDeposu.Damga());
    }

    [Theory]
    [InlineData("servis sofor", 1)] [InlineData("ŞOFÖR", 1)] [InlineData("0532123", 1)] [InlineData("532 123 45", 1)] [InlineData("servis wifi", 0)] [InlineData("", 2)] [InlineData("çilek", 1)]
    public void Arama(string aranan, int kac)
    {
        var l = new[] { new NotKaydi { Id = "a", Metin = "Servis şoförü\nAhmet Bey 0532 123 45 67" }, new NotKaydi { Id = "b", Metin = "Wifi: Çilek 5" } };
        Assert.Equal(kac, NotMantik.Ara(l, aranan).Count);
    }

    [Fact] public void Baslik_ozet_ve_tarih()
    {
        Assert.Equal("Servis", NotMantik.Baslik("\n  Servis \n\nAhmet  Bey\nplaka")); Assert.Equal("Ahmet Bey plaka", NotMantik.Devam("\n  Servis \n\nAhmet  Bey\nplaka")); Assert.Equal("Boş not", NotMantik.Baslik(" \n"));
        Assert.StartsWith("…", NotMantik.Ozet("Servis\n" + new string('a', 60) + " telefon numarası", "telefon")); Assert.Contains("telefon", NotMantik.Ozet("Servis\n" + new string('a', 60) + " telefon numarası", "telefon"));
        var s = new DateTime(2026, 12, 25, 14, 5, 0, DateTimeKind.Local);
        Assert.Equal("14:05", NotMantik.Tarih(s.ToUniversalTime(), s)); Assert.Equal("Dün", NotMantik.Tarih(s.AddDays(-1).ToUniversalTime(), s)); Assert.Equal("12 Kas", NotMantik.Tarih(new DateTime(2026, 11, 12, 12, 0, 0, DateTimeKind.Local).ToUniversalTime(), s));
        Assert.Equal(30, NotMantik.KalanGun(Bugun, Bugun)); Assert.Equal(1, NotMantik.KalanGun(Bugun, Bugun.AddDays(29.5)));
    }

    [Fact] public void Kopyalanacak_bilgiler()
    {
        var b = NotMantik.Bilgiler("Ahmet 0532 123 45 67 / +90 (212) 555-44-33\nIBAN: TR33 0006 1005 1978 6457 8413 26\nWi-Fi şifresi: Cilek 2026\nmuhasebe@ornek.com.tr\nTC 12345678901 sipariş 20261225");
        Assert.Equal(new[] { "05321234567", "02125554433", "TR330006100519786457841326", "Cilek 2026", "muhasebe@ornek.com.tr" }, b.Select(x => x.Kopya));
        Assert.Equal("0532 123 45 67", b[0].Goster); Assert.Equal("TR33 0006 1005 1978 6457 8413 26", b[2].Goster); Assert.Equal("sifre", b[3].Tur);
        Assert.Empty(NotMantik.Bilgiler("Toplantı 15:00, 25.12.2026, 1.250,00 TL"));
        Assert.Single(NotMantik.Bilgiler("0532 123 45 67\n05321234567"));
    }

    [Theory]
    [InlineData("SGK 12.01.2027 son", "2027-01-12")] [InlineData("12.01 gel", "2027-01-12")] [InlineData("28 Aralık toplantı", "2026-12-28")] [InlineData("3 şubat 2027", "2027-02-03")]
    [InlineData("31.02.2027", null)] [InlineData("yarın", null)] [InlineData("12.01.2020", null)] [InlineData("ip 192.168.1.10", null)] [InlineData("0212.555.44.33", null)]
    public void Tarih_bulma(string m, string bek) => Assert.Equal(bek, NotMantik.TarihBul(m, Bugun)?.ToString("yyyy-MM-dd"));
}
