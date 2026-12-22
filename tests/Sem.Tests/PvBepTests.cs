using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Sem.PolisVakfi;
using Xunit;

public class PvBepTests
{
    static string SahteTc(int n)
    {
        var d = (100000000 + n).ToString().Select(c => c - '0').ToList();
        int tek = d[0] + d[2] + d[4] + d[6] + d[8], cift = d[1] + d[3] + d[5] + d[7];
        d.Add(((tek * 7 - cift) % 10 + 10) % 10); d.Add(d.Sum() % 10);
        return string.Concat(d);
    }

    static readonly List<PvKisi> kisiler = new List<PvKisi>
    {
        new PvKisi { Ad = "ALİ VELİ DEMİR", Tc = SahteTc(11) },
        new PvKisi { Ad = "AYŞE ÖZGÜR KAYA", Tc = SahteTc(22) },
        new PvKisi { Ad = "AYŞE ÖZGÜR YILMAZ", Tc = SahteTc(33) },
    };

    const string MebBaslik = "T.C. MİLLÎ EĞİTİM BAKANLIĞI AYLIK BİREYSELLEŞTİRİLMİŞ EĞİTİM, ÇALIŞMA VE REHABİLİTASYON PLANI Haziran-2026 ";
    const string VakifBaslik = "BİREYSEL ÇALIŞMA PLANI Haz.26 Telafi durumu Vakıf Vakıf Vakıf ";
    static string Dolgu = string.Concat(Enumerable.Repeat("ders hedef kazanım etkinlik değerlendirme ", 6));

    [Fact]
    public void TcSaglamasi()
    {
        Assert.True(PvBilgi.TcGecerli(SahteTc(11)));
        Assert.False(PvBilgi.TcGecerli("12345678901"));
        Assert.False(PvBilgi.TcGecerli("1234567890"));
        Assert.False(PvBilgi.TcGecerli(null));
    }

    [Fact]
    public void Meb_bep_tc_ile_taninir()
    {
        var t = PvBepTani.Tani(MebBaslik + "Kimlik No: " + kisiler[0].Tc + " " + Dolgu, kisiler);
        Assert.Equal(PvTur.BepMeb, t.Tur); Assert.Same(kisiler[0], t.Ogrenci); Assert.Equal("2026-06", t.Ay);
        Assert.True(t.Otomatik);
    }

    [Fact]
    public void Vakif_bep_tanir_ve_kisa_ay_adini_okur()
    {
        var t = PvBepTani.Tani(VakifBaslik + "TC " + kisiler[1].Tc + " " + Dolgu, kisiler);
        Assert.Equal(PvTur.BepVakif, t.Tur); Assert.Same(kisiler[1], t.Ogrenci); Assert.Equal("2026-06", t.Ay);
    }

    [Fact]
    public void Tc_yoksa_ad_ile_bulur_ama_zayif_sayar()
    {
        var t = PvBepTani.Tani(MebBaslik + "Öğrenci: ALİ VELİ DEMİR " + Dolgu, kisiler);
        Assert.Same(kisiler[0], t.Ogrenci); Assert.True(t.Zayif); Assert.False(t.Otomatik); Assert.True(t.Tam);
    }

    [Fact]
    public void Ad_iki_ogrenciye_uyuyorsa_tahmin_etmez()
    {
        var t = PvBepTani.Tani(MebBaslik + "Öğrenci: AYŞE ÖZGÜR " + Dolgu, kisiler);
        Assert.Null(t.Ogrenci); Assert.False(t.Tam);
    }

    [Fact]
    public void Tc_ile_ad_celisirse_durur()
    {
        var t = PvBepTani.Tani(MebBaslik + kisiler[0].Tc + " ayse ozgur kaya " + Dolgu, kisiler);
        Assert.Null(t.Ogrenci); Assert.False(t.Tam); Assert.Contains("farklı", t.Sorun);
    }

    [Fact]
    public void Bozuk_tc_ve_ad_ocr_hatasi_tolere_edilir()
    {
        // tek harf OCR hatası (DEMİR -> DEMIK) kabul, TC bozuk (okunamaz)
        var t = PvBepTani.Tani(MebBaslik + "TC 1234567890O ALI VELI DEMIK " + Dolgu, kisiler);
        Assert.Same(kisiler[0], t.Ogrenci); Assert.True(t.Zayif);
    }

    [Fact]
    public void Baslik_okunamazsa_tur_tahmin_edilmez()
    {
        var t = PvBepTani.Tani("Haziran 2026 " + kisiler[0].Tc + " " + Dolgu, kisiler);
        Assert.Null(t.Tur); Assert.False(t.Tam);
    }

    [Fact]
    public void Ay_okunamazsa_tam_degil()
    {
        var t = PvBepTani.Tani(MebBaslik.Replace("Haziran-2026", "") + kisiler[0].Tc + " " + Dolgu, kisiler);
        Assert.Equal("", t.Ay); Assert.False(t.Tam);
    }

    [Fact]
    public void Bos_ya_da_cok_kisa_metin_sorun_verir()
        => Assert.False(PvBepTani.Tani("   ", kisiler).Tam);

    [Theory]
    [InlineData("HAZIRAN 2026", "2026-06")]
    [InlineData("HAZ 26", "2026-06")]
    [InlineData("TEMMUZ 2026", "2026-07")]
    [InlineData("ARALIK 2026", "2026-12")]
    [InlineData("MAYIS 25", "2025-05")]
    [InlineData("SUBAT 2027", "2027-02")]
    public void Ay_bulur(string metin, string beklenen) => Assert.Equal(beklenen, PvBepTani.AyBul(metin));

    [Fact]
    public void Excel_okur_bolum_basliklarini_atlar()
    {
        var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            Yaz(z, "xl/sharedStrings.xml", "<sst xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><si><t>BASLIK SATIRI</t></si><si><t>ALİ VELİ DEMİR</t></si><si><t>VELİ ADI</t></si></sst>");
            Yaz(z, "xl/worksheets/sheet1.xml",
                "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>" +
                "<row r=\"1\"><c r=\"B1\" t=\"s\"><v>0</v></c></row>" +
                "<row r=\"2\"><c r=\"B2\" t=\"s\"><v>1</v></c><c r=\"C2\"><v>" + SahteTc(11) + "</v></c><c r=\"D2\" t=\"s\"><v>2</v></c><c r=\"E2\"><v>" + SahteTc(22) + "</v></c><c r=\"F2\"><v>123456</v></c></row>" +
                "<row r=\"3\"><c r=\"B3\" t=\"s\"><v>1</v></c><c r=\"C3\"><v>12345</v></c></row>" +   // geçersiz TC: öğrenci sayılmaz
                "</sheetData></worksheet>");
        }
        ms.Position = 0;
        var l = PvBilgi.Oku(ms);
        Assert.Single(l);
        Assert.Equal("ALİ VELİ DEMİR", l[0].Ad); Assert.Equal(SahteTc(11), l[0].Tc); Assert.Equal("VELİ ADI", l[0].Veli); Assert.Equal("123456", l[0].Sicil);
    }

    [Fact]
    public void Excel_bilimsel_gosterimli_tc_okunur()
    {
        var ms = new MemoryStream();
        var tc = SahteTc(11);
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
            Yaz(z, "xl/worksheets/sheet1.xml", "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData><row r=\"2\"><c r=\"B2\" t=\"inlineStr\"><is><t>ALİ VELİ DEMİR</t></is></c><c r=\"C2\"><v>" + (decimal.Parse(tc) / 1000000000m).ToString(System.Globalization.CultureInfo.InvariantCulture) + "E9</v></c></row></sheetData></worksheet>");
        ms.Position = 0;
        var l = PvBilgi.Oku(ms);
        Assert.Single(l); Assert.Equal(tc, l[0].Tc);
    }

    static void Yaz(ZipArchive z, string ad, string icerik)
    {
        var e = z.CreateEntry(ad);
        using (var w = new StreamWriter(e.Open(), new UTF8Encoding(false))) w.Write(icerik);
    }
}

public class PvBepTarihTests
{
    [Fact]
    public void Baslikta_ay_okunamazsa_ders_tarihlerinden_bulur()
    {
        // imza tarihi (12 09) ve doğum tarihi (2015) sonucu bozmaz
        var m = "13 12 2015 22 08 2026 10 00 29 08 2026 11 00 28 08 2026 13 00 12 09 2026";
        Assert.Equal("2026-08", PvBepTani.AyTarihlerden(m));
    }

    [Theory]
    [InlineData("12 09 2026")]                                   // tek tarih: yetmez
    [InlineData("22 08 2026 29 08 2026 05 09 2026 12 09 2026")]   // iki ay eşit: tahmin edilmez
    [InlineData("12 09 2026 12 09 2026 12 09 2026")]               // aynı imza tarihi tekrar tekrar: ders günü değil
    [InlineData("hic tarih yok")]
    public void Emin_degilse_ay_uretmez(string m) => Assert.Null(PvBepTani.AyTarihlerden(m));
}
