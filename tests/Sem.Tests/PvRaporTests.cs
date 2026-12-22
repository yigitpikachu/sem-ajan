using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Sem.PolisVakfi;
using Xunit;

namespace Sem.Tests
{
    public class PvRaporTests
    {
        static readonly DateTime Bugun = new DateTime(2026, 12, 22);
        static PvRapor R(string tarih, string bitis = "", string tc = "10000000146", string ad = "Ada Sınama") =>
            new PvRapor { Id = tarih, Tc = tc, Ad = ad, Tarih = tarih, Bitis = bitis };

        [Fact]
        public void RaporGecerliOlduguAylariKapsar()
        {
            var r = R("2025-08-15", "2026-08-14");
            Assert.True(r.Kapsar("2026-06"));
            Assert.True(r.Kapsar("2026-08"));   // ayın ilk yarısında geçerli
            Assert.False(r.Kapsar("2026-09"));
            Assert.False(r.Kapsar("2025-07"));
            Assert.True(R("2025-08-15").Kapsar("2026-08"));   // bitiş yoksa bir yıl
            Assert.False(R("2025-08-15").Kapsar("2026-09"));
            Assert.False(R("").Kapsar("2026-06"));
        }

        [Fact]
        public void TcIleEslesirTcsizRaporAdlaEslesir()
        {
            var k = new PvKisi { Ad = "Ada Sınama", Tc = "10000000146" };
            var baskaTc = R("2026-01-01", "", "22222222222");
            var tcsiz = R("2026-02-01", "", "", "ADA SINAMA");
            var tcli = R("2026-03-01", "", "10000000146", "Yanlış Okunan");
            Assert.Equal(new[] { tcli, tcsiz }, PvEk.Raporlari(new[] { baskaTc, tcsiz, tcli }, k));
        }

        [Theory]
        [InlineData("2027-03-01", "")]
        [InlineData("2027-01-01", "RAM 10 gün sonra bitiyor")]
        [InlineData("2026-12-22", "RAM bugün bitiyor")]
        [InlineData("2026-12-01", "RAM süresi doldu")]
        public void BitisUyarisi(string bitis, string beklenen) =>
            Assert.Equal(beklenen, PvEk.RamUyarisi(new[] { R("2026-01-01", bitis) }, Bugun));

        [Fact]
        public void YeniRaporVarsaEskisiUyarmaz() =>
            Assert.Equal("", PvEk.RamUyarisi(new[] { R("2025-01-01", "2026-01-01"), R("2026-01-02", "2027-01-30") }, Bugun));

        [Fact]
        public void ArsivdekiRaporRamEksiginiKapatirIkiRaporIkisiDeListelenir()
        {
            var ay = new PvAy { Kod = "2026-08" };
            var o = new PvOgrenci { Ad = "Ada Sınama" };
            o.Aylar[ay.Kod] = ay;
            var s = new PvSonuc(); s.Ogrenciler.Add(o);
            Assert.False(ay.Var(PvTur.Ram));
            PvEk.RamEsle(s, new[] { new PvKisi { Ad = "Ada Sınama", Tc = "10000000146" } },
                new[] { R("2025-08-10", "2026-08-09"), R("2026-08-10", "2027-08-09"), R("2024-01-01", "2024-12-31") });
            Assert.True(ay.Var(PvTur.Ram));
            Assert.Equal(2, ay.ArsivRam.Count);
        }

        [Theory]
        [InlineData("0555 111 22 33", "905551112233")]
        [InlineData("555 111 22 33", "905551112233")]
        [InlineData("+90 555 111 22 33", "905551112233")]
        [InlineData("0312 111 22 33", "")]
        [InlineData("", "")]
        public void WhatsAppNumarasi(string tel, string beklenen) => Assert.Equal(beklenen, PvEk.WaNumarasi(tel));

        [Fact]
        public void BordroMesajiAylariYazar()
        {
            var m = PvEk.BordroMesaji("Ada Sınama", new[] { "2026-06", "2026-07" });
            Assert.Contains("Ada Sınama", m);
            Assert.Contains("Haziran 2026, Temmuz 2026", m);
        }

        [Theory]
        [InlineData("Ödenecek Tutar 8.522,80TL", 8522.80)]
        [InlineData("ÖDENECEK TUTAR : 1.065,35 TL", 1065.35)]
        [InlineData("Ödenecek Tutar\n950,00", 950)]
        public void FaturaTutari(string metin, double beklenen) => Assert.Equal((decimal)beklenen, PvEk.TutarOku(metin));

        [Fact]
        public void TutarYoksaNull() => Assert.Null(PvEk.TutarOku("Vergiler Toplamı 10,00"));

        [Fact]
        public void AylikToplamOgrenciBasinaTekFaturaSayar()
        {
            var s = new PvSonuc();
            foreach (var yollar in new[] { new[] { "100", "100" }, new[] { "250" }, new[] { "okunmaz" } })
            {
                var ay = new PvAy { Kod = "2026-06" };
                ay.Dosyalar[PvTur.FaturaVakif] = yollar.Select(y => new PvDosya { Yol = y }).ToList();
                var o = new PvOgrenci { Ad = "x" }; o.Aylar[ay.Kod] = ay; s.Ogrenciler.Add(o);
            }
            var t = PvEk.FaturaToplamlari(s, y => decimal.TryParse(y, out var d)
                ? new PvFaturaBilgi { Tutar = d, Seans = 2, SeansHesap = d == 250 ? (int?)null : 2 } : null)["2026-06"];
            Assert.Equal(350m, t.Tutar);
            Assert.Equal(2, t.Adet);
            Assert.Equal(1, t.Okunamayan);
            Assert.Equal(4, t.Seans);
            Assert.Equal(1, t.Supheli);
        }

        [Fact]
        public void SeansIkiYoldanBulunurVeDogrulanir()
        {
            var f = PvEk.FaturaOku("1 BİREYSEL EĞİTİM 5 Saat 968,5TL %10,00 484,25TL 4.842,50TL\nÖdenecek Tutar 5.326,75TL");
            Assert.Equal(5, f.Seans);
            Assert.Equal(1065.35m, f.SeansBedeli);
            Assert.Equal(5, f.SeansHesap);
            Assert.True(f.Dogrulandi);
            var yanlis = PvEk.FaturaOku("1 BİREYSEL EĞİTİM 4 Saat 968,5TL %10,00 387,40TL\nÖdenecek Tutar 5.326,75TL");
            Assert.False(yanlis.Dogrulandi);
            Assert.False(PvEk.FaturaOku("Ödenecek Tutar 100,00TL").Dogrulandi);
        }

        [Fact]
        public void DoldurYalnizBosAlanlaraYazarVeAdresSaklanir()
        {
            var kok = Path.Combine(Path.GetTempPath(), "pv_doldur_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(kok);
            try
            {
                PvDepo.Kaydet(kok, new List<PvKisi> { new PvKisi { Ad = "Ada Sınama", Tc = "10000000146", Telefon = "0555 000 00 00" } });
                Assert.True(PvDepo.Doldur(kok, "10000000146", "ELİF SINAMA", "0555 999 99 99", "Deneme Mah. 1. Sk. No 2"));
                var k = PvDepo.Yukle(kok).Single();
                Assert.Equal("Elif Sınama", k.Veli);
                Assert.Equal("0555 000 00 00", k.Telefon);
                Assert.Equal("Deneme Mah. 1. Sk. No 2", k.Adres);
                Assert.False(PvDepo.Doldur(kok, "10000000146", "Başka", "1", "2"));
            }
            finally { Directory.Delete(kok, true); }
        }

        [Fact]
        public void EvdeBolumuSicilVeVakifEvraginaBakar()
        {
            var k = new PvKisi { Ad = "Ada Sınama" };
            Assert.True(PvEk.EvdeMi(k, null, Bugun));
            Assert.False(PvEk.EvdeMi(new PvKisi { Sicil = "111222" }, null, Bugun));
            var ay = new PvAy { Kod = "2026-11" };
            ay.Dosyalar[PvTur.BepVakif] = new List<PvDosya> { new PvDosya { Yol = "x.pdf" } };
            var o = new PvOgrenci { Ad = k.Ad }; o.Aylar[ay.Kod] = ay;
            Assert.False(PvEk.EvdeMi(k, o, Bugun));
        }
    }
}

namespace Sem.Tests
{
    public class PvExcelBordroTests
    {
        // Excel bordrosunun satır satır yazısı (uydurma veriler). "Bordro" sözcüğü geçmez.
        [Fact]
        public void ExcelBordrosuVeliTcVeAydanTaninir()
        {
            var metin = "Kurumu / Birimi İl Emniyet Müdürlüğü\nAit Olduğu Ay 6 Kesinti Toplamı 10.5\nBütçe Yılı 2026 Net Ödenen 100\n" +
                        "T.C. Kimlik Numarası 10000000146 ADI T U T A R I\nKurum Sicil Numarası 111222 Ek Gösterge 1";
            var t = PvEvrakTani.Tani(metin, new[] { new PvKisi { Ad = "Ada Sınama", Tc = "10000000220", VeliTc = "10000000146" } });
            Assert.Equal(PvTur.Bordro, t.Tur);
            Assert.Equal("Ada Sınama", t.Ogrenci.Ad);
            Assert.Equal("2026-06", t.Ay);
        }

        [Fact]
        public void XlsYaninaPdfGelinceUyariVeCiftKalkar()
        {
            var ay = new PvAy { Kod = "2026-06" };
            ay.Dosyalar[PvTur.Bordro] = new List<PvDosya> { new PvDosya { Yol = "a.xls", Tur = PvTur.Bordro }, new PvDosya { Yol = "1 BORDRO.pdf", Tur = PvTur.Bordro, Pdf = true } };
            Assert.Empty(ay.Cift);
            Assert.Empty(ay.Sorunlu);
        }
    }
}

namespace Sem.Tests
{
    public class PvDosyaAdiTests
    {
        [Fact]
        public void KontrolAdiKimAyVeTuruYazar()
        {
            var t = new PvSayfaTani { Tur = PvTur.Bordro, Ay = "2026-06", Ogrenci = new PvKisi { Ad = "Ada Sınama" } };
            Assert.Equal("ADA SINAMA - HAZİRAN 2026 - BORDRO", PvEk.DosyaAdi(t));
            t.Ogrenci = null; t.Ay = "";
            Assert.Equal("ÖĞRENCİ BELİRSİZ - AY BELİRSİZ - BORDRO", PvEk.DosyaAdi(t));
            t.Tur = null;
            Assert.Equal("", PvEk.DosyaAdi(t));
        }

        [Theory]
        [InlineData("/v/ADA/2026/2026-06/1 BORDRO.pdf", true)]
        [InlineData("/v/CLAUDE/tarama.pdf", false)]
        [InlineData("/v/CLAUDE/2026.pdf", false)]
        [InlineData("/baska/2026/x.pdf", false)]
        public void YerlesmisDosyaAdlandirilmaz(string yol, bool beklenen) => Assert.Equal(beklenen, PvEk.Yerlesmis("/v", yol));
    }
}

namespace Sem.Tests
{
    public class PvBelgeTests
    {
        [Fact]
        public void AyinBelgeleriSiraylaEksiklerArsivRamVeTaninmayanDahil()
        {
            var a = new PvAy { Kod = "2026-08", Klasor = "k" };
            a.Dosyalar[PvTur.Bordro] = new List<PvDosya> { new PvDosya { Yol = "1 BORDRO.pdf", Tur = PvTur.Bordro, Pdf = true } };
            a.ArsivRam.Add(new PvRapor { Id = "r1", Tarih = "2026-01-05" });
            a.Taninmayan.Add("x.pdf");
            var l = PvBelgeler.Listele(a, a.Kod);
            Assert.Equal(new PvTur?[] { PvTur.Bordro, PvTur.BepVakif, PvTur.BepMeb, PvTur.Ram, PvTur.FaturaMeb, PvTur.FaturaVakif, null }, l.Select(x => x.Tur).ToArray());
            Assert.Equal("r1", l[3].RaporId);
            Assert.True(l[1].Eksik);
            Assert.False(l[0].Eksik);
            Assert.All(PvBelgeler.Listele(null, "2026-08"), x => Assert.True(x.Eksik));
        }

        [Fact]
        public void KaldirSilmezTasirDisariyaDokunmaz()
        {
            var kok = Path.Combine(Path.GetTempPath(), "pv_kaldir_" + Guid.NewGuid().ToString("N"));
            var ay = Path.Combine(kok, "ADA SINAMA", "2026", "2026-08"); Directory.CreateDirectory(ay);
            var dis = Path.GetTempFileName();
            try
            {
                var yol = Path.Combine(ay, "1 BORDRO.pdf"); File.WriteAllText(yol, "a");
                var yeni = PvBelgeler.Kaldir(kok, yol, "Ada Sınama", "2026-08");
                Assert.False(File.Exists(yol));
                Assert.True(File.Exists(yeni));
                File.WriteAllText(yol, "b");
                Assert.NotEqual(yeni, PvBelgeler.Kaldir(kok, yol, "Ada Sınama", "2026-08"));
                Assert.Empty(PvMantik.Tara(kok).Ogrenciler[0].Ay("2026-08").Dosyalar);
                Assert.Single(PvMantik.Tara(kok).Ogrenciler);
                Assert.Throws<Exception>(() => PvBelgeler.Kaldir(kok, dis, "Ada Sınama", "2026-08"));
                Assert.True(File.Exists(dis));
            }
            finally { Directory.Delete(kok, true); File.Delete(dis); }
        }
    }
}
