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

public class PvEvrakTaniTests
{
    static string SahteTc(int n)
    {
        var d = (100000000 + n).ToString().Select(c => c - '0').ToList();
        int tek = d[0] + d[2] + d[4] + d[6] + d[8], cift = d[1] + d[3] + d[5] + d[7];
        d.Add(((tek * 7 - cift) % 10 + 10) % 10); d.Add(d.Sum() % 10);
        return string.Concat(d);
    }

    static readonly PvKisi Ali = new PvKisi { Ad = "ALİ DENEME", Tc = SahteTc(1), Veli = "VELİ DENEME", VeliTc = SahteTc(2), Sicil = "111222" };
    static readonly PvKisi Ayse = new PvKisi { Ad = "AYŞE ÖRNEK", Tc = SahteTc(3), Veli = "ANNE ÖRNEK", VeliTc = SahteTc(4), Sicil = "333444" };
    static readonly PvKisi[] Liste = { Ali, Ayse };

    [Fact]
    public void Vakif_faturasi_ogrenci_ay_ders_tutar()
    {
        var m = "SAYIN VELİ DENEME TCKN: " + Ali.VeliTc + "\nFatura No: PVA2026000000999\nFatura Tarihi: 02-11-2026 15:26\n" +
                "SİCİL NO: 111222 POLİS MEMURU VELİ DENEME OĞLU (TCKN: " + Ali.Tc + ") ALİ DENEME'NİN 2026 EKİM AYI İÇERİSİNDE ALMIŞ OLDUĞU\n" +
                "e-Arşiv Fatura\n1 BİREYSEL EĞİTİM 8 Saat 968,5TL %10,00 774,80TL\nÖdenecek Tutar 8.522,80TL";
        var t = PvEvrakTani.Tani(m, Liste);
        Assert.True(t.Otomatik, t.Sorun);
        Assert.Equal(PvTur.FaturaVakif, t.Tur); Assert.Same(Ali, t.Ogrenci); Assert.Equal("2026-10", t.Ay);
        Assert.Equal("8 ders, 8.522,80 TL", t.Bilgi);
    }

    [Fact]
    public void Meb_faturasi()
    {
        var m = "SAYIN AYŞE ÖRNEK TCKN: " + Ayse.Tc + " Fatura No: SEA2026000001111 Fatura Tarihi: 30-06-2026\n2026 Haziran Ayı Eğitim Bedeli\ne-Arşiv Fatura";
        var t = PvEvrakTani.Tani(m, Liste);
        Assert.Equal(PvTur.FaturaMeb, t.Tur); Assert.Same(Ayse, t.Ogrenci); Assert.Equal("2026-06", t.Ay);
    }

    [Theory]
    [InlineData("PERSONEL BORDRO BİLGİLERİ\nAit Olduğu Ay 6\nBütçe Yılı 2026\nKurum Sicil Numarası 111222")]
    [InlineData("PERSONEL BORDRO BİLGİLERİ\nAit Olduğu Ay6 Bütçe Yılı2026 Kurum Sicil Numarası111222")]
    [InlineData("HMB01-9e9de14ea-5347672300-2026-6\nPERSONEL BORDRO BİLGİLERİ\nKurum Sicil Numarası 111222")]
    [InlineData("Personel Bordro Bilgileri\nAit Olduğu Ay\nBütçe Yılı\n6\n2026\nKurum Sicil Numarası 111222")]
    public void Bordro_sicilden_ogrenci_ve_ay(string m)
    {
        var t = PvEvrakTani.Tani(m, Liste);
        Assert.True(t.Otomatik, t.Sorun);
        Assert.Equal(PvTur.Bordro, t.Tur); Assert.Same(Ali, t.Ogrenci); Assert.Equal("2026-06", t.Ay);
    }

    [Fact]
    public void Ayi_okunamayan_bordro_tahmin_edilmez()
    {
        var t = PvEvrakTani.Tani("PERSONEL BORDRO BİLGİLERİ Bütçe Yılı 2026 Kurum Sicil Numarası 111222", Liste);
        Assert.False(t.Tam); Assert.Equal(PvEvrakTani.AyOkunamadi, t.Sorun); Assert.Same(Ali, t.Ogrenci);
    }

    [Fact]
    public void Kardesler_icin_sorulur()
    {
        var kardes = new PvKisi { Ad = "CAN DENEME", Tc = SahteTc(5), VeliTc = Ali.VeliTc, Sicil = "111222" };
        var t = PvEvrakTani.Tani("BORDRO Ait Olduğu Ay 6 Bütçe Yılı 2026 T.C. Kimlik Numarası " + Ali.VeliTc, new[] { Ali, kardes });
        Assert.Null(t.Ogrenci); Assert.Equal(2, t.Adaylar.Count);
    }
}

public class PvGrupTests
{
    static readonly DateTime Bugun = new DateTime(2026, 12, 22);

    static PvOgrenci Klasor(string ay, PvTur tur)
    {
        var o = new PvOgrenci { Ad = "X" };
        var a = new PvAy { Kod = ay }; a.Dosyalar[tur] = new System.Collections.Generic.List<PvDosya> { new PvDosya { Tur = tur } };
        o.Aylar[ay] = a; return o;
    }

    [Fact]
    public void Sicilsiz_ogrenci_evde_destek_sayilir() => Assert.Equal(PvGrup.EvdeDestek, PvMantik.Grup(new PvKisi(), Klasor("2026-08", PvTur.BepMeb), Bugun));

    [Fact]
    public void Sicilsiz_ama_vakif_evragi_olan_kaybolmaz() => Assert.Equal(PvGrup.Aktif, PvMantik.Grup(new PvKisi(), Klasor("2026-08", PvTur.FaturaVakif), Bugun));

    [Fact]
    public void Sicilli_guncel_evraksiz_ayrilan_olur()
    {
        var k = new PvKisi { Sicil = "111222" };
        Assert.Equal(PvGrup.Ayrilan, PvMantik.Grup(k, null, Bugun));
        Assert.Equal(PvGrup.Ayrilan, PvMantik.Grup(k, Klasor("2026-05", PvTur.BepMeb), Bugun));
        Assert.Equal(PvGrup.Aktif, PvMantik.Grup(k, Klasor("2026-06", PvTur.Ram), Bugun));
    }

    [Fact]
    public void Yeni_eklenen_evraksiz_ogrenci_aktiftir() => Assert.Equal(PvGrup.Aktif, PvMantik.Grup(new PvKisi { Sicil = "111222", Eklenme = "2026-12-01" }, null, Bugun));
}

public class PvAdBicimiTests
{
    [Theory]
    [InlineData("DENİZ ÖRNEK YILDIZ", "Deniz Örnek Yıldız")]
    [InlineData("ilke  deneme ışık", "İlke Deneme Işık")]
    [InlineData("Ege DEMO", "Ege Demo")]
    [InlineData("", "")]
    public void Ad_soyad_bicimi(string giris, string beklenen) => Assert.Equal(beklenen, PvMantik.AdBicimi(giris));
}
