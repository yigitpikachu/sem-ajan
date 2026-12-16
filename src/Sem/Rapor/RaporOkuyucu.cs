using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Sem.Rapor
{
    /// <summary>Bir raporun metninden çıkarılanlar.</summary>
    public class RaporBilgi
    {
        public string Tur = "";         // "ÇÖZGER", "RAM" ya da "" (rapor değil / anlaşılamadı)
        public string AltTur = "";      // RAM: "Destek Eğitim" gibi
        public string Ad = "";          // "Zehra Özsoy"
        public string Tc = "";
        public string RaporNo = "";
        public bool TcGecerli;
        public DateTime? RaporTarihi;
        public DateTime? Bitis;
        public bool Surekli;
        public string SureMetni = "";   // "Bir Yıl"
        public bool RaporaBenziyor;     // tür çıkmasa da "rapor + T.C. kimlik" gibi izler var
        public bool Ocr;                // metin OCR'dan geldi (ad yazımı PDF metnindekinden zayıf sayılır)
        public string RedNedeni = "";   // rapor değilse neden ("RAM formu (rapor değil)")
        public string Veli = "", VeliTel = "", VeliAdres = ""; // raporda açıkça yazıyorsa; bulunamazsa boş (uydurulmaz)

        /// <summary>Kendiliğinden arşive konabilir mi: tür, isim ve geçerli TC bulundu.</summary>
        public bool Emin => Tur != "" && Ad != "" && TcGecerli;

        /// <summary>Rapor tarihi okunamadı (arşiv tarihi yerine konmaz, kontrole düşer).</summary>
        public bool TarihYok => RaporTarihi == null;

        /// <summary>Bitiş ne yazıyor ne hesaplanabiliyor (süresiz de değil).</summary>
        public bool SureBilinmiyor => !Surekli && Bitis == null;

        /// <summary>Emin değilse nedeni (panelde gösterilir).</summary>
        public string Eksik
        {
            get
            {
                var l = new List<string>();
                if (Tur == "") l.Add("türü anlaşılamadı");
                if (Ad == "") l.Add("ad soyad okunamadı");
                if (!TcGecerli) l.Add("TC kimlik numarası okunamadı");
                return string.Join(", ", l);
            }
        }
    }

    /// <summary>Öğrenci listesinden (e-Okul / RAM dökümü) saklanan bilgiler: yalnız TC, ad, soyad, rapor kayıt no, eğitim türü.</summary>
    public class Ogrenci
    {
        public string Tc = "", Ad = "", Soyad = "", No = "", Egitim = "";
        public string TamAd => (Ad + " " + Soyad).Trim();
    }

    /// <summary>
    /// ÇÖZGER ve RAM (Özel Eğitim Değerlendirme Kurulu) raporlarının metninden tür, ad soyad, TC ve tarihleri çıkarır.
    /// Metin PDF'ten ya da OCR'dan gelebilir: OCR Türkçe harfleri düşürebildiği için desenler harf sınıflarıyla yazılır.
    /// </summary>
    public static class RaporOkuyucu
    {
        static readonly CultureInfo Tr = new CultureInfo("tr-TR");
        const RegexOptions Ro = RegexOptions.Multiline | RegexOptions.CultureInvariant;
        const string Harf = "A-ZÇĞİÖŞÜ";

        /// <summary>NFC'ye çevirir, tek başına kalan birleşik noktayı (U+0307) ve görünmez boşlukları temizler.</summary>
        public static string Normal(string s)
        {
            s = (s ?? "").Normalize(NormalizationForm.FormC);
            var sb = new StringBuilder(s.Length);
            foreach (var c in s)
            {
                if (c == '̇' || c == '​' || c == '﻿') continue;
                sb.Append(c == ' ' ? ' ' : c == '­' ? '-' : c);
            }
            return sb.ToString();
        }

        public static RaporBilgi Coz(string metin, bool ocr = false)
        {
            var r = new RaporBilgi { Ocr = ocr };
            var orj = Normal(metin);
            var b = orj.ToUpper(Tr);                 // harf harf: indeksler orj ile aynı
            if (b.Length != orj.Length) { orj = b; } // (olmaz; yine de güvenli)
            var sik = Katla(b);
            // Kaynak büyük harfle Türkçe "İ" yazmıyorsa (ASCII büyük harf) "I" i de olabilir ı da: adlarda "i" sayılır
            bool belirsizI = orj.IndexOf('İ') < 0;

            // ------------------------------------------------ Tür: başlıkta önce geçen kazanır
            int cz = IlkIndeks(sik, "OZELGEREKSINIMRAPORU", "COZGER", "OZELGEREKSINIMLIRAPORU", "COCUKLARICINOZELGEREKSINIM",
                                    "OZURLUSAGLIKKURULURAPORU", "ENGELLISAGLIKKURULURAPORU", "ENGELLIBIREYLERICINSAGLIKKURULURAPORU", "OZURLUBIREYLERICINSAGLIKKURULURAPORU",
                                    "OZURLULUKSAGLIKKURULURAPORU", "ENGELLILIKSAGLIKKURULURAPORU");
            int rm = IlkIndeks(sik, "REHBERLIKVEARASTIRMA", "DEGERLENDIRMEKURULURAPORU", "OZELEGITIMDEGERLENDIRMEKURULU", "EGITSELDEGERLENDIRME");
            if (cz >= 0 && (rm < 0 || cz <= rm)) r.Tur = "ÇÖZGER";
            else if (rm >= 0) r.Tur = "RAM";

            // RAM'in rapor olmayan formları: Eğitsel Değerlendirme İstek Formu, BEP (bireyselleştirilmiş eğitim programı)
            bool kurulRaporu = sik.Contains("KURULURAPORU") || sik.Contains("OZELGEREKSINIMRAPORU");
            var bas = sik.Length > 700 ? sik.Substring(0, 700) : sik;
            if (!kurulRaporu && (sik.Contains("ISTEKFORMU") || bas.Contains("BIREYSELLESTIRILMISEGITIMPROGRAMI") || bas.Contains("BEPFORMU") || bas.Contains("BEPPLANI")
                                 || Regex.IsMatch(b.Length > 700 ? b.Substring(0, 700) : b, "(?<![" + Harf + "])BEP(?![" + Harf + "])")))
            {
                r.Tur = ""; r.RedNedeni = "RAM formu (rapor değil)";
                r.Tc = TcBul(b); r.TcGecerli = r.Tc != "";
                return r;
            }
            r.RaporaBenziyor = r.Tur != "" || (sik.Contains("RAPOR") && (sik.Contains("KIMLIK") || Regex.IsMatch(b, "(?<![" + Harf + "])T\\s*\\.\\s*C\\s*\\.?(?![" + Harf + "])")));

            // ------------------------------------------------ TC kimlik
            r.Tc = TcBul(b);
            r.TcGecerli = r.Tc != "";

            // ------------------------------------------------ Ad soyad
            r.Ad = AdBul(b, orj, belirsizI);

            // ------------------------------------------------ Rapor numarası
            r.RaporNo = NoBul(b, r.Tur);

            // ------------------------------------------------ Veli (yalnız açık etiketli alanlar)
            if (r.Tur != "") try { VeliBul(b, orj, belirsizI, r); } catch { }

            // ------------------------------------------------ Tarihler
            if (r.Tur == "RAM")
            {
                var alt = Regex.Match(b, D("KURULU RAPORU") + @"\s*\(([^)\n]{3,40})\)");
                if (alt.Success) r.AltTur = AltTurNormal(alt.Groups[1].Value);
                r.RaporTarihi = TarihBul(b, "BAŞLANGIÇ TARİHİ", "KARAR TARİHİ", "RAPOR TARİHİ", "KURUL TARİHİ", "DÜZENLENME TARİHİ");
                r.Bitis = TarihBul(b, "BİTİŞ TARİHİ", "SON GEÇERLİLİK TARİHİ", "GEÇERLİLİK TARİHİ");
                if (r.Bitis == null)
                {
                    SureBul(b, r);
                    // RAM raporunun süresizi olmaz (yalnız ÇÖZGER süresiz olabilir)
                    if (r.Surekli) { r.Surekli = false; r.SureMetni = ""; }
                    if (r.RaporTarihi != null && r.SureMetni != "")
                    {
                        var (yil, ay) = SureCoz(r.SureMetni);
                        if (yil + ay > 0) r.Bitis = r.RaporTarihi.Value.AddYears(yil).AddMonths(ay).AddDays(-1);
                    }
                }
            }
            else if (r.Tur == "ÇÖZGER")
            {
                r.RaporTarihi = TarihBul(b, "RAPOR TARİHİ", "KURUL TARİHİ", "KARAR TARİHİ", "DÜZENLENME TARİHİ", "MÜRACAAT TARİHİ", "BAŞVURU TARİHİ");
                // Açık yazılmış bitiş tarihi her zaman süreden önce gelir
                r.Bitis = TarihBul(b, "GEÇERLİLİK BİTİŞ TARİHİ", "RAPOR BİTİŞ TARİHİ", "BİTİŞ TARİHİ", "SON GEÇERLİLİK TARİHİ", "GEÇERLİLİK TARİHİ");
                SureBul(b, r);
                if (r.Surekli) r.Bitis = null;
                else if (r.Bitis == null && r.RaporTarihi != null && r.SureMetni != "")
                {
                    var (yil, ay) = SureCoz(r.SureMetni);
                    if (yil + ay > 0) r.Bitis = r.RaporTarihi.Value.AddYears(yil).AddMonths(ay).AddDays(-1);
                }
            }
            // Akla yatkınlık: rapor tarihi ileri bir gün olamaz; bitiş rapor tarihinden önce ya da 15 yıldan sonra olamaz
            if (r.RaporTarihi != null && r.RaporTarihi > DateTime.Today.AddDays(60)) r.RaporTarihi = null;
            // bitiş rapor tarihinden önce ya da 15 yıldan sonra olamaz
            if (r.Bitis != null && r.RaporTarihi != null && (r.Bitis < r.RaporTarihi || r.Bitis > r.RaporTarihi.Value.AddYears(15))) r.Bitis = null;
            return r;
        }

        // ------------------------------------------------------------------ Veli adı, telefon, adres
        // Yalnız etiketi açık olan alanlar okunur ("Veli Adı Soyadı", "Veli Telefonu", "İkamet Adresi"). Hastane / RAM kurumunun telefon ve
        // adresi karışmasın diye düz "Telefon" / "Adres" etiketi kullanılmaz; emin olunamayan alan boş kalır.
        static readonly Regex TelDeseni = new Regex(@"(?<!\d)(?:\+?90[\s.\-]*)?\(?0?\s*([2-5]\d{2})\)?[\s.\-]*(\d{3})[\s.\-]*(\d{2})[\s.\-]*(\d{2})(?!\d)", Ro);

        static void VeliBul(string b, string orj, bool belirsizI, RaporBilgi r)
        {
            // Ad: "VELİ ADI SOYADI: ..." / "VELİ AD-SOYAD" / "VELİSİNİN ADI SOYADI" / "VASİ ..."
            foreach (Match m in Regex.Matches(b, "(?<![" + Harf + "])(?:" + D("VELİ") + "(?:" + D("Sİ") + "|" + D("SİNİN") + "|" + D("NİN") + ")?|" + D("VASİ") + "(?:" + D("Sİ") + ")?)\\s*(?:" + D("ADI VE SOYADI") + "|" + D("ADI SOYADI") + "|" + D("AD SOYAD") + "|" + D("AD-SOYAD") + "|" + D("ADI") + @")\s*:\s*([^\n:]+)", Ro))
            {
                var g = m.Groups[1];
                var ad = AdTemizle(g.Value, orj.Substring(g.Index, g.Length), belirsizI);
                if (ad != "") { r.Veli = ad; break; }
            }
            // Telefon: etiket "VELİ/ANNE/BABA/CEP/İLETİŞİM ... TELEFON/TEL/GSM" ve ardından numara (aynı satırda)
            foreach (Match m in Regex.Matches(b, "(?<![" + Harf + "])(?:" + D("VELİ") + "|" + D("ANNE") + "|" + D("BABA") + "|" + D("VASİ") + "|" + D("CEP") + "|" + D("İLETİŞİM") + ")[" + Harf + @" ]{0,14}?(?:" + D("TELEFON") + "|" + D("TEL") + "|" + D("GSM") + "|" + D("CEP") + @")[" + Harf + @" .]{0,16}[:\-]?[ \t]*([^\n]{0,40})", Ro))
            {
                var t = TelDeseni.Match(m.Groups[1].Value);
                if (!t.Success) continue;
                string d = t.Groups[1].Value + t.Groups[2].Value + t.Groups[3].Value + t.Groups[4].Value;
                if (d.Distinct().Count() <= 2) continue; // 5555555555 gibi sahte
                r.VeliTel = "0" + d.Substring(0, 3) + " " + d.Substring(3, 3) + " " + d.Substring(6, 2) + " " + d.Substring(8, 2);
                break;
            }
            // Adres: "İKAMET ADRESİ", "EV ADRESİ", "VELİ ADRESİ", "OTURDUĞU ADRES", "YAZIŞMA ADRESİ" etiketinden sonraki 1-3 satır
            var am = Regex.Match(b, "(?<![" + Harf + "])(?:" + D("İKAMETGAH") + "|" + D("İKAMET") + "|" + D("EV") + "|" + D("VELİ") + "|" + D("YAZIŞMA") + "|" + D("OTURDUĞU") + "|" + D("YAŞADIĞI") + "|" + D("İLETİŞİM") + @")\s*" + D("ADRESİ") + "?" + @"\s*:\s*", Ro);
            if (!am.Success) am = Regex.Match(b, "(?<![" + Harf + "])(?:" + D("İKAMETGAH") + "|" + D("İKAMET") + "|" + D("EV") + "|" + D("VELİ") + "|" + D("YAZIŞMA") + "|" + D("OTURDUĞU") + "|" + D("YAŞADIĞI") + "|" + D("İLETİŞİM") + @")\s*" + D("ADRES") + @"\s*[:\-]?\s*", Ro);
            if (am.Success)
            {
                int bas = am.Index + am.Length;
                // Sonraki etiketli satıra ("DOĞUM TARİHİ: ...") ya da boş satıra kadar, en çok 3 satır
                var satirlar = new List<string>(); int pos = bas;
                for (int i = 0; i < 3 && pos < b.Length; i++)
                {
                    int son = b.IndexOf('\n', pos); if (son < 0) son = b.Length;
                    var sat = b.Substring(pos, son - pos).Trim();
                    if (i > 0 && (sat == "" || Regex.IsMatch(sat, "^[" + Harf + @" ]{2,30}\s*:"))) break;
                    if (sat != "") satirlar.Add(orj.Substring(pos, son - pos).Trim());
                    pos = son + 1;
                }
                var adr = Regex.Replace(string.Join(" ", satirlar), @"\s+", " ").Trim(' ', ',', '-');
                var ust = adr.ToUpper(Tr);
                bool kurum = Regex.IsMatch(Katla(ust), "HASTANE|MUDURLUGU|BAKANLIGI|REHBERLIK|ARASTIRMA|UNIVERSITE|KURUMU");
                if (adr.Length >= 8 && adr.Length <= 220 && (adr.Any(char.IsDigit) || adr.Length >= 20) && !kurum)
                    r.VeliAdres = adr.Any(char.IsLower) ? adr : Baslik(adr, belirsizI);
            }

            // ---- RAM / ÇÖZGER formlarının kendi alanları (gerçek örneklerden): "Anne Adı ELİF", "Baba Adı HÜSEYİN", "Adresi …" (iki satır), "Telefon 5415092248"
            if (r.Veli == "")
            {
                string Ilk(string etiket)
                {
                    var m = Regex.Match(b, "(?<![" + Harf + "])" + D(etiket) + @"\s*:?[ \t]*([" + Harf + @" ]{2,40})", Ro);
                    if (!m.Success) return "";
                    var kelimeler = m.Groups[1].Value.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).TakeWhile(x => !Durak.Contains(Katla(x)) && !Kurum.Contains(Katla(x)) && Katla(x) != "DOGUM").Take(3).Select(x => x.Length >= 4 && x.Length % 2 == 0 && x.Substring(0, x.Length / 2) == x.Substring(x.Length / 2) ? x.Substring(0, x.Length / 2) : x).ToList(); // kalın yazı iki kez basılmış ("ELİFELİF")
                    if (kelimeler.Count >= 2 && kelimeler.Count % 2 == 0 && kelimeler.Take(kelimeler.Count / 2).SequenceEqual(kelimeler.Skip(kelimeler.Count / 2))) kelimeler = kelimeler.Take(kelimeler.Count / 2).ToList();
                    return kelimeler.Count == 0 || kelimeler.Any(x => x.Length < 2) ? "" : Baslik(string.Join(" ", kelimeler), belirsizI);
                }
                var anne = Ilk("ANNE ADI"); var baba = Ilk("BABA ADI");
                r.Veli = string.Join(" · ", new[] { anne != "" ? anne + " (anne)" : "", baba != "" ? baba + " (baba)" : "" }.Where(x => x != ""));
            }
            if (r.Tur == "RAM" || r.Ocr)
            {
                if (r.VeliTel == "")
                {
                    var tm = Regex.Match(b, "(?<![" + Harf + @"])" + D("TELEFON") + @"\s*:?[ \t]*([^\n]{0,30})", Ro);
                    var t = tm.Success ? TelDeseni.Match(tm.Groups[1].Value) : null;
                    if (t != null && t.Success && t.Groups[1].Value[0] == '5')
                    {
                        string d = t.Groups[1].Value + t.Groups[2].Value + t.Groups[3].Value + t.Groups[4].Value;
                        if (d.Distinct().Count() > 2) r.VeliTel = "0" + d.Substring(0, 3) + " " + d.Substring(3, 3) + " " + d.Substring(6, 2) + " " + d.Substring(8, 2);
                    }
                }
                if (r.VeliAdres == "")
                {
                    // Metin sırası PDF'e göre değişir: adres etiketin yanında, bir üstünde ya da altında; 1-3 satır. Adres gibi görünen (mah., sk., no…) satırlar toplanır.
                    var satirlar = b.Split('\n'); var orjSat = orj.Split('\n');
                    string Kes(string x) { var m = Regex.Match(x, @"\s*[İI]L\s*/\s*[İI]L[ÇC]E|\s+" + D("OKULU") + @"|\s+" + D("SINIFI")); return (m.Success ? x.Substring(0, m.Index) : x).Trim(); }
                    var adresGibi = new Regex(@"(?<![" + Harf + "])(MAH|MH|SK|SOK|SOKAK|CAD|CADDE|BULV|NO|BLOK|APT|S[İI]TES[İI]|KAT|DA[İI]RE|D)(?![" + Harf + "])|/|\\d", Ro);
                    var etiketli = new Regex("(?<![" + Harf + "])(T\\.?\\s*C\\.?|AD|ADI|SOYAD|SOYADI|ANNE|BABA|DO[ĞG]UM|OKULU|SINIFI|TELEFON|RAPOR|BA[ŞS]LANGI[ÇC]|B[İI]T[İI][ŞS])(?![" + Harf + "])", Ro);
                    int li = Array.FindIndex(satirlar, x => Regex.IsMatch(x, "^[^\\n]{0,6}?(?<![" + Harf + "])" + D("ADRES") + @"[İIl1!ı]?(?:[ \t:.]|$)"));
                    if (li >= 0)
                    {
                        var parcalar = new List<string>();
                        string Al(int n, int bas, int uz) => Regex.Replace(orjSat[n].Substring(bas, Math.Min(uz, orjSat[n].Length - bas)), @"\s+", " ").Trim();
                        // etiket satırı: etiketten sonrası (İl/İlçe'ye kadar)
                        var lm = Regex.Match(satirlar[li], @"^[^\n]{0,6}?(?<![" + Harf + "])" + D("ADRES") + @"[İIl1!ı]?[ \t:.]*", Ro);
                        var ilk = Kes(satirlar[li].Substring(lm.Length));
                        if (li > 0 && !etiketli.IsMatch(satirlar[li - 1]) && satirlar[li - 1].Trim().Length >= 6 && adresGibi.IsMatch(satirlar[li - 1])) parcalar.Add(Al(li - 1, 0, satirlar[li - 1].Length));
                        if (ilk != "") parcalar.Add(Al(li, lm.Length, ilk.Length));
                        for (int n = li + 1; n <= li + 2 && n < satirlar.Length; n++)
                        {
                            var t = Kes(satirlar[n]);
                            if (t == "" || Regex.IsMatch(t, "^(" + D("OKULU") + "|" + D("TIBBİ") + "|" + D("SINIFI") + "|" + D("TELEFON") + "|" + D("DOĞUM") + "|" + D("ANNE") + "|" + D("BABA") + ")") || etiketli.IsMatch(t) || !(adresGibi.IsMatch(t) || n == li + 1)) break;
                            parcalar.Add(Al(n, 0, t.Length));
                        }
                        var adr = string.Join(" ", parcalar).Trim(' ', ',', '-');
                        if (adr.Length >= 8 && adr.Length <= 220) r.VeliAdres = adr.Any(char.IsLower) ? adr : Baslik(adr, belirsizI);
                    }
                }
            }
        }

        /// <summary>RAM alt türü: "DESTEK EĞİTİM" / "Destek  eğitim" → "Destek Eğitim" (karşılaştırma Katla ile yapılır).</summary>
        public static string AltTurNormal(string s) => Baslik(Regex.Replace(Normal(s ?? ""), @"\s+", " ").Trim(), false);

        // ------------------------------------------------------------------ Ad soyad
        // Ad etiketinden önce bunlardan biri geçiyorsa (ANNE ADI, OKULUN ADI, HASTANENİN ADI) öğrencinin adı değildir
        static readonly string Yakin = @"(?<!(?:ANNE|BABA|VEL[İI]|VAS[İI]|HASTANE|OKUL|KURUM|MERKEZ|HEK[İI]M|DOKTOR|[ÜU]N[İI]VERS[İI]TE|DANI[ŞS]MAN|ÖĞRETMEN|OGRETMEN)[" + Harf + "]{0,6}\\s*)";

        static string AdBul(string b, string orj, bool belirsizI)
        {
            // Her sayfanın üstündeki "Hasta T.C: ..., Ad-Soyad: ZEHRA ÖZSOY, Başvuru..." satırı en temizi
            var desenler = new[]
            {
                Yakin + D("AD-SOYAD") + @"\s*:\s*([^,\n:]+)",
                "(?:" + D("ÖĞRENCİNİN") + "|" + D("ÇOCUĞUN") + "|" + D("HASTANIN") + "|" + D("BİREYİN") + "|" + D("DANIŞANIN") + "|" + D("ÖĞRENCİ") + @")\s*" + D("ADI") + @"\s*(?:" + D("VE") + @")?\s*" + D("SOYADI") + @"\s*:?\s*([^\n:]+)",
                Yakin + D("ADI VE SOYADI") + @"\s*:?\s*([^\n:]+)",
                Yakin + D("ADI SOYADI") + @"\s*:?\s*([^\n:]+)",
                Yakin + D("AD SOYAD") + @"\s*:?\s*([^\n:]+)",
            };
            foreach (var d in desenler)
                foreach (Match m in Regex.Matches(b, d, Ro))
                {
                    var g = m.Groups[1];
                    var ad = AdTemizle(g.Value, orj.Substring(g.Index, g.Length), belirsizI);
                    if (ad != "") return ad;
                }
            // "ADI: ZEHRA" ve altında "SOYADI: ÖZSOY"
            foreach (Match m in Regex.Matches(b, Yakin + "(?<![" + Harf + "])" + D("ADI") + @"\s*:\s*([^\n:]+?)\s*\n?\s*" + D("SOYADI") + @"\s*:\s*([^\n:]+)", Ro))
            {
                var a = m.Groups[1]; var s = m.Groups[2];
                var ad = AdTemizle(a.Value + " " + s.Value, orj.Substring(a.Index, a.Length) + " " + orj.Substring(s.Index, s.Length), belirsizI);
                if (ad != "") return ad;
            }
            foreach (Match m in Regex.Matches(b, Yakin + "(?<![" + Harf + "])" + D("ADI") + @"\s*:\s*([^\n:]+)", Ro))
            {
                var g = m.Groups[1];
                var ad = AdTemizle(g.Value, orj.Substring(g.Index, g.Length), belirsizI);
                if (ad != "") return ad;
            }
            return "";
        }

        /// <summary>Alan etiketinde kesilir (ad soyadın arkasından gelen "BABA ADI", "DOĞUM TARİHİ" gibi).</summary>
        static readonly HashSet<string> Durak = new HashSet<string>
        {
            "BABA", "BABASI", "BABASININ", "ANNE", "ANNESI", "ANNESININ", "VELISI", "VASI", "DOGUM", "DOG", "TARIHI", "TARIH", "YERI", "ADRES", "ADRESI", "TC", "KIMLIK", "NUMARASI", "NO",
            "CINSIYET", "CINSIYETI", "SINIFI", "SINIF", "YAS", "YASI", "TEL", "TELEFON", "BASVURU", "KAN", "GRUBU", "UYRUGU", "ERKEK", "KIZ", "KADIN", "PROTOKOL", "DOSYA", "ADI", "SOYADI", "AD", "SOYAD",
        };
        /// <summary>Bunlardan biri geçiyorsa okunan şey ad değil kurum adıdır (hasta/öğrenci adı yerine "… HASTANESİ").</summary>
        static readonly HashSet<string> Kurum = new HashSet<string>
        {
            "HASTANE", "HASTANESI", "OKUL", "OKULU", "ILKOKULU", "ORTAOKULU", "LISESI", "LISE", "ANAOKULU", "KOLEJI", "MUDURLUGU", "MUDURLUK", "MERKEZ", "MERKEZI", "UNIVERSITESI", "UNIVERSITE",
            "FAKULTESI", "BAKANLIGI", "DEVLET", "EGITIM", "ARASTIRMA", "REHBERLIK", "RAPOR", "RAPORU", "KURUL", "KURULU", "SAGLIK", "VAKFI", "DERNEGI", "BELEDIYESI", "OZEL", "REHABILITASYON",
            "KLINIGI", "KLINIK", "POLIKLINIGI", "SERVISI", "BOLUMU", "IL", "ILCE", "MILLI", "TIP", "HEKIM", "HEKIMI", "DR", "DOKTOR", "UZMAN",
        };

        static string AdTemizle(string s, string o, bool belirsizI)
        {
            // Harf olmayanlar boşluk (iki metinde aynı yerde: s büyük harfli, o asıl yazım)
            var sk = new StringBuilder(s.Length); var ok = new StringBuilder(o.Length);
            for (int i = 0; i < s.Length && i < o.Length; i++)
            {
                bool h = char.IsLetter(s[i]);
                sk.Append(h ? s[i] : ' '); ok.Append(h ? o[i] : ' ');
            }
            var sw = sk.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            var ow = ok.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            if (sw.Count != ow.Count) ow = sw.ToList();
            // Kalın yazı PDF'te iki kez basılmış olabilir: "ZEHRA ÖZSOYZEHRA ÖZSOY" ya da "ZEHRA ÖZSOY ZEHRA ÖZSOY"
            var bit = string.Join(" ", sw);
            if (bit.Length >= 6)
            {
                // "ÖZSOYZEHRA" gibi yapışık tekrar: tam ortadan ikiye bölünen dizi
                var yapisik = string.Join(" ", sw);
                int yarim = yapisik.Length / 2;
                if (yapisik.Length % 2 == 0 && yapisik.Substring(0, yarim) == yapisik.Substring(yarim))
                {
                    var ilkYari = yapisik.Substring(0, yarim).Split(' ').Length;
                    sw = sw.Take(ilkYari).ToList(); ow = ow.Take(ilkYari).ToList();
                    if (sw.Count > 0) { sw[sw.Count - 1] = sw[sw.Count - 1].Substring(0, Math.Min(sw[sw.Count - 1].Length, yapisik.Substring(0, yarim).Split(' ').Last().Length)); ow[ow.Count - 1] = ow[ow.Count - 1].Substring(0, sw[sw.Count - 1].Length); }
                }
            }
            if (sw.Count >= 4 && sw.Count % 2 == 0 && sw.Take(sw.Count / 2).SequenceEqual(sw.Skip(sw.Count / 2))) { sw = sw.Take(sw.Count / 2).ToList(); ow = ow.Take(sw.Count).ToList(); }
            // Etiket gelince kes ("ZEHRA ÖZSOY BABA ADI" → "ZEHRA ÖZSOY")
            int kes = sw.FindIndex(x => Durak.Contains(Katla(x)));
            if (kes >= 0) { sw = sw.Take(kes).ToList(); ow = ow.Take(kes).ToList(); }
            if (sw.Count < 2 || sw.Count > 5 || sw.Any(x => x.Length < 2)) return "";
            if (sw.Any(x => Kurum.Contains(Katla(x)))) return "";
            // Asıl metinde küçük harf varsa (PDF'te "Zehra Özsoy") o yazım korunur; tamamı büyükse başlık yapılır
            var sonuc = new List<string>();
            for (int i = 0; i < sw.Count; i++)
            {
                var w = ow[i];
                bool karisik = w.Any(char.IsLower) && w.Any(char.IsUpper) && char.IsUpper(w[0]);
                sonuc.Add(karisik ? w : Kelime(sw[i], belirsizI));
            }
            return string.Join(" ", sonuc);
        }

        /// <summary>"YUNUS EMRE KILIÇ" → "Yunus Emre Kılıç". belirsizI: kaynak "İ" yazmıyorsa büyük "I" "i" sayılır ("ISMAIL" → "İsmail").</summary>
        public static string Baslik(string s, bool belirsizI = false) =>
            string.Join(" ", Normal(s).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(w => Kelime(w, belirsizI)));

        static string Kelime(string w, bool belirsizI)
        {
            if (w.Length == 0) return w;
            if (belirsizI) w = w.Replace('I', 'İ');
            var k = w.ToLower(Tr);
            return Normal(k.Substring(0, 1).ToUpper(Tr) + k.Substring(1));
        }

        /// <summary>Panelde elle yazılan ad: karışık harfli kelime olduğu gibi (ilk harf büyük), tamamı büyük/küçükse Türkçe başlık.</summary>
        public static string AdDuzelt(string s) =>
            string.Join(" ", Normal(s).Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).Select(w =>
                w.Any(char.IsLower) && w.Any(char.IsUpper) ? w.Substring(0, 1).ToUpper(Tr) + w.Substring(1) : Kelime(w, false)));

        // ------------------------------------------------------------------ Rapor no
        /// <summary>ÇÖZGER: "Rapor Tarihi ve Rapor Numarası : 02.06.2026 / 202662145812368a6737"; RAM: "Rapor Kayıt No 9117904".</summary>
        static string NoBul(string b, string tur)
        {
            Match m;
            if (tur != "RAM")
            {
                m = Regex.Match(b, D("RAPOR NUMARASI") + @"\s*:?\s*(?:\d{1,2}[./-]\d{1,2}[./-]\d{4}\s*/\s*)?([0-9A-Z]{4,40}?)(?=\d{1,2}[./-]\d{1,2}[./-]\d{4}|[^0-9A-Z]|$)");
                if (m.Success) return m.Groups[1].Value;
            }
            m = Regex.Match(b, "(?:" + D("RAPOR KAYIT NO") + "|" + D("RAPOR NO") + "|" + D("KAYIT NO") + @")\s*[:.]?\s*([0-9A-Z/-]{3,40})");
            if (!m.Success) return "";
            var v = m.Groups[1].Value.Trim('-', '/');
            // OCR: rakamların arasındaki O sıfırdır
            if (v.Count(char.IsDigit) >= v.Length - 2) v = v.Replace('O', '0');
            return v;
        }

        // ------------------------------------------------------------------ TC
        static readonly Regex TcEtiket = new Regex("(?<![" + Harf + "])T\\s*\\.?\\s*C\\s*\\.?(?![" + Harf + "])|K[İI]ML[İI]K", Ro);
        static readonly Regex Yakini = new Regex(@"ANNE|BABA|VEL[İI]|VAS[İI]|HEK[İI]M|DOKTOR|DR\s*\.|BA[ŞS]VURAN|DANI[ŞS]MAN", Ro);
        static readonly Regex Kendisi = new Regex(@"[ÖO]ĞRENC[İI]|OGRENC[İI]|HASTA|ÇOCU|COCU|B[İI]REY|AD\s*-?\s*SOYAD", Ro);

        static string TcBul(string b)
        {
            var adaylar = new List<(int yer, string tc)>();
            // OCR sıfırı O okuyabilir: rakam ve O'dan oluşan, harfle bitişik olmayan diziler
            foreach (Match m in Regex.Matches(b, "(?<![" + Harf + "0-9])[0-9O]{11,22}(?![" + Harf + "0-9])"))
            {
                var v = m.Value;
                if (v.Count(c => c == 'O') > 2) continue;
                v = v.Replace('O', '0');
                if (v.Length == 22 && v.Substring(0, 11) == v.Substring(11)) v = v.Substring(0, 11); // iki kez basılmış
                if (v.Length == 11 && TcDogru(v)) adaylar.Add((m.Index, v));
            }
            foreach (Match m in Regex.Matches(b, @"\d+"))
            {
                var v = m.Value;
                if (v.Length == 22 && v.Substring(0, 11) == v.Substring(11)) v = v.Substring(0, 11);
                if (v.Length == 11 && TcDogru(v) && !adaylar.Any(a => a.yer == m.Index)) adaylar.Add((m.Index, v));
            }
            if (adaylar.Count == 0) return "";
            var etiket = TcEtiket.Matches(b).Cast<Match>().Select(m => m.Index).ToList();
            // Puan (küçük iyi): etikete uzaklık; önünde veli/anne/baba/hekim geçiyorsa büyük ceza; öğrenci/hasta etiketi yakınsa ödül; her sayfada tekrar eden (öğrencinin) ödül
            double Puan((int yer, string tc) a)
            {
                double p = etiket.Where(e => e <= a.yer).Select(e => (double)(a.yer - e)).DefaultIfEmpty(5000).Min();
                // Numaranın kime ait olduğu aynı satırdaki etiketten anlaşılır ("Veli T.C.: …", "Öğrenci TC: …");
                // numara tek başına bir satırdaysa (tablo hücresi) bir üst satıra bakılır. Önceki satırdaki "Baba Adı: …" alanı sayılmaz.
                int bas = a.yer > 0 ? b.LastIndexOf('\n', a.yer - 1) + 1 : 0;
                if (b.Substring(bas, a.yer - bas).Count(char.IsLetter) < 2 && bas > 1) bas = b.LastIndexOf('\n', bas - 2) + 1;
                bas = Math.Max(bas, a.yer - 70);
                var once = b.Substring(bas, a.yer - bas);
                var yak = Yakini.Matches(once).Cast<Match>().Select(x => x.Index).DefaultIfEmpty(-1).Max();
                var ken = Kendisi.Matches(once).Cast<Match>().Select(x => x.Index).DefaultIfEmpty(-1).Max();
                if (yak >= 0 && yak > ken) p += 10000;
                else if (ken >= 0) p -= 40;
                p -= 15 * (adaylar.Count(x => x.tc == a.tc) - 1);
                return p;
            }
            return adaylar.OrderBy(Puan).ThenBy(a => a.yer).First().tc;
        }

        /// <summary>T.C. kimlik numarası sağlama kontrolü.</summary>
        public static bool TcDogru(string t)
        {
            if (t == null || t.Length != 11 || t[0] == '0' || !t.All(c => c >= '0' && c <= '9')) return false;
            var d = t.Select(c => c - '0').ToArray();
            int tek = d[0] + d[2] + d[4] + d[6] + d[8], cift = d[1] + d[3] + d[5] + d[7];
            if (((tek * 7 - cift) % 10 + 10) % 10 != d[9]) return false;
            return d.Take(10).Sum() % 10 == d[10];
        }

        // ------------------------------------------------------------------ Tarih ve süre
        static readonly string[] Aylar = { "OCAK", "ŞUBAT", "MART", "NİSAN", "MAYIS", "HAZİRAN", "TEMMUZ", "AĞUSTOS", "EYLÜL", "EKİM", "KASIM", "ARALIK" };
        static readonly string TarihDesen =
            @"(?:(?<g>[0-3O]?[0-9O])\s*[./-]\s*(?<a>[01O]?[0-9O])\s*[./-]\s*(?<y>[12][0-9O]{3})" +
            @"|(?<g>[0-3]?[0-9])\s*[./-]?\s*(?<ay>" + string.Join("|", Aylar.Select(D)) + @")\s*[./-]?\s*(?<y>[12][0-9O]{3}))";

        /// <summary>Etiketlerden ilk bulunanın tarihi. Değer etiketin sağında ya da bir alt satırda (tablo hücresi) olabilir.</summary>
        static DateTime? TarihBul(string b, params string[] etiketler)
        {
            foreach (var etiket in etiketler)
            {
                foreach (Match m in Regex.Matches(b, D(etiket) + @"[^\d\n]{0,40}?(?:\n[^\d\n]{0,40}?)?" + TarihDesen, Ro))
                {
                    var t = TarihCoz(m);
                    if (t != null) return t;
                }
            }
            return null;
        }

        static DateTime? TarihCoz(Match m)
        {
            string R(string s) => s.Replace('O', '0');
            int g, a, y;
            if (!int.TryParse(R(m.Groups["g"].Value), out g) || !int.TryParse(R(m.Groups["y"].Value), out y)) return null;
            if (m.Groups["ay"].Success)
            {
                var k = Katla(m.Groups["ay"].Value);
                a = Array.FindIndex(Aylar, x => Katla(x) == k.Replace('0', 'O')) + 1;
                if (a == 0) a = Array.FindIndex(Aylar, x => Katla(x) == k) + 1;
                if (a == 0) return null;
            }
            else if (!int.TryParse(R(m.Groups["a"].Value), out a)) return null;
            if (y < 2000 || y > DateTime.Today.Year + 15 || a < 1 || a > 12 || g < 1 || g > DateTime.DaysInMonth(y, a)) return null;
            return new DateTime(y, a, g);
        }

        static void SureBul(string b, RaporBilgi r)
        {
            foreach (var etiket in new[] { "RAPORUN SÜRESİ", "RAPOR SÜRESİ", "RAPOR GEÇERLİLİK SÜRESİ", "GEÇERLİLİK SÜRESİ", "GEÇERLİK SÜRESİ" })
            {
                // "Raporun Geçerlilik Süresi %\n-RakamlaSüresiz -Yazıyla- Süresiz": etiketten sonraki işaretler / satır sonu atlanır
                var m = Regex.Match(b, D(etiket) + @"[\s:%\-–]*([^\n]{2,40})", Ro);
                if (!m.Success) continue;
                var s = m.Groups[1].Value.Trim();
                // "Rakamla 2 - Yazıyla İki Yıl": rakamla kısmı yeterli
                s = Regex.Replace(s, @"^\s*RAKAMLA[\s:\-–]*", "", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                var yz = Regex.Match(s, @"\s*[-–]?\s*YAZ[İIıi]YLA", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if (yz.Success && yz.Index > 0)
                {
                    var rak = s.Substring(0, yz.Index).Trim();
                    var yazi = s.Substring(yz.Index + yz.Length).Trim(' ', '-', '–', ':', '.');
                    // Rakamla kısmında birim yoksa ("2") yazıyla kısmı ("İki Yıl") esas alınır
                    s = Regex.IsMatch(Katla(rak.ToUpper(Tr)), "YIL|AY|SENE|SURESIZ|SUREKLI") || yazi.Length < 2 ? rak : yazi;
                }
                r.SureMetni = Baslik(s);
                r.Surekli = SuresizMi(s);
                if (r.Surekli) r.SureMetni = "Süresiz";
                return;
            }
            // Etiketsiz: metinde "SÜRESİZ" / "SÜREKLİ" raporu
            var sik = Katla(b);
            if (sik.Contains("SURESIZ") || sik.Contains("SUREKLIRAPOR") || sik.Contains("RAPORSUREKLI")) { r.Surekli = true; r.SureMetni = "Süresiz"; }
        }

        /// <summary>"Süresiz", "Sürekli", "Daimi", "Ömür boyu" → süresiz rapor.</summary>
        public static bool SuresizMi(string s)
        {
            var k = Katla((s ?? "").ToUpper(Tr));
            // "Rakamla Süresiz - Yazıyla Süresiz" (e-Rapor ÇÖZGER biçimi): önekler atılır
            foreach (var on in new[] { "RAKAMLA", "YAZIYLA", "SAYIYLA" }) if (k.StartsWith(on)) { k = k.Substring(on.Length); break; }
            return k.Contains("SURESIZ") || k.StartsWith("SUREKLI") || k.StartsWith("DAIMI") || k.StartsWith("OMURBOYU") || k.StartsWith("KALICI");
        }

        static readonly Dictionary<string, double> Sayilar = new Dictionary<string, double>
        {
            { "BIR", 1 }, { "IKI", 2 }, { "UC", 3 }, { "DORT", 4 }, { "BES", 5 }, { "ALTI", 6 }, { "YEDI", 7 }, { "SEKIZ", 8 }, { "DOKUZ", 9 },
            { "ON", 10 }, { "YIRMI", 20 }, { "OTUZ", 30 }, { "KIRK", 40 }, { "ELLI", 50 }, { "ALTMIS", 60 }, { "YETMIS", 70 }, { "SEKSEN", 80 }, { "DOKSAN", 90 },
            { "BUCUK", 0.5 }, { "YARIM", 0.5 },
        };

        /// <summary>
        /// "Bir Yıl", "2 YIL", "6 Ay", "İki Yıl Altı Ay", "On İki Ay", "Yirmi Dört Ay", "1,5 Yıl", "2 (İki) Yıl", "Bir buçuk yıl" → (yıl, ay).
        /// Süresiz / anlaşılamayan: (0, 0).
        /// </summary>
        public static (int yil, int ay) SureCoz(string s)
        {
            s = Normal(s).ToUpper(Tr);
            if (SuresizMi(s)) return (0, 0);
            // "2 (İKİ) YIL": rakamdan sonra yazıyla tekrarı atılır
            s = Regex.Replace(s, @"(\d+(?:[.,]\d+)?)\s*\(\s*[" + Harf + @"\s]+\)", "$1");
            // "2 YIL (24 AY)": birimden sonraki parantez aynı sürenin tekrarıdır
            int par = s.IndexOf('(');
            if (par > 0 && Regex.IsMatch(Katla(s.Substring(0, par)), "YIL|AY|SENE")) s = s.Substring(0, par);
            s = s.Replace('(', ' ').Replace(')', ' ');
            double ay = 0, sayi = 0; bool rakam = false, var_ = false;
            foreach (Match t in Regex.Matches(s, @"\d+(?:[.,]\d+)?|[" + Harf + "]+"))
            {
                var k = t.Value;
                if (char.IsDigit(k[0]))
                {
                    double n; if (!double.TryParse(k.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out n)) continue;
                    sayi = n; rakam = true; var_ = true; continue;
                }
                var w = Katla(k);
                if (Sayilar.TryGetValue(w, out var d))
                {
                    if (rakam) { if (d == 0.5) sayi += 0.5; continue; } // "2 iki yıl": rakam esas
                    sayi += d; var_ = true; continue;
                }
                if (w.StartsWith("YIL") || w == "SENE" || w.StartsWith("SENEL")) { ay += (var_ ? sayi : 1) * 12; sayi = 0; rakam = var_ = false; }
                else if (w == "AY" || w.StartsWith("AYL")) { ay += var_ ? sayi : 1; sayi = 0; rakam = var_ = false; }
                else if (var_ && w != "VE") { sayi = 0; rakam = var_ = false; } // birimsiz sayı (tarih, no) unutulur
            }
            int top = (int)Math.Round(ay);
            return (top / 12, top % 12);
        }

        // ------------------------------------------------------------------ Öğrenci listesi
        /// <summary>Listeyi çözer (test edilebilsin diye ayrı): öğrenciler, geçersiz TC'li atlanan satır sayısı, hata.</summary>
        public static (List<Ogrenci> l, int atlanan, string hata) ListeCoz(string metin)
        {
            var satirlar = (metin ?? "").Replace("\r", "").Split('\n').Select(x => x.Split('\t')).ToList();
            bool OgrenciTcBaslik(string k) => k.Contains("KIMLIKNO") && !k.Contains("ANNE") && !k.Contains("BABA") && !k.Contains("VELI");
            int bas = satirlar.FindIndex(s => s.Any(h => OgrenciTcBaslik(Katla(h))) && s.Any(h => Katla(h) == "ADI"));
            if (bas < 0) return (null, 0, "Başlık satırı bulunamadı. Listeyi başlığıyla birlikte (T.C. Kimlik No, Adı, Soyadı …) kopyalayıp yapıştırın.");
            var h = satirlar[bas].Select(x => Katla(x)).ToList();
            int Sutun(Func<string, bool> f) => h.FindIndex(x => f(x));
            int cTc = Sutun(OgrenciTcBaslik), cNo = Sutun(x => x.Contains("RAPORKAYITNO") || x == "RAPORNO"),
                cAd = Sutun(x => x == "ADI"), cSoyad = Sutun(x => x == "SOYADI"), cEgitim = Sutun(x => x.Contains("EGITIMTURU"));
            if (cTc < 0) return (null, 0, "Öğrenci \"T.C. Kimlik No\" sütunu bulunamadı.");
            if (cSoyad < 0) return (null, 0, "\"Soyadı\" sütunu bulunamadı.");
            var l = new Dictionary<string, Ogrenci>(); int atlanan = 0;
            foreach (var s in satirlar.Skip(bas + 1))
            {
                string A(int i) => i >= 0 && i < s.Length ? Normal(s[i]).Trim() : "";
                if (s.All(x => x.Trim() == "")) continue;
                var tc = A(cTc).Replace(" ", "");
                if (!TcDogru(tc) || A(cAd) == "") { atlanan++; continue; }
                l[tc] = new Ogrenci { Tc = tc, Ad = Baslik(A(cAd)), Soyad = Baslik(A(cSoyad)), No = A(cNo), Egitim = A(cEgitim) };
            }
            if (l.Count == 0) return (null, atlanan, "Listede geçerli TC kimlik numaralı öğrenci bulunamadı.");
            return (l.Values.ToList(), atlanan, null);
        }

        // ------------------------------------------------------------------ Yardımcılar
        /// <summary>Türkçe harfleri sadeleştirir, boşluk ve noktalamayı atar: "ÇÖZGER RAPORU" → "COZGERRAPORU".</summary>
        public static string Katla(string s)
        {
            s = s ?? "";
            var sb = new StringBuilder(s.Length);
            foreach (var c in s)
            {
                switch (c)
                {
                    case 'Ç': case 'ç': sb.Append('C'); break;
                    case 'Ğ': case 'ğ': sb.Append('G'); break;
                    case 'İ': case 'ı': case 'i': sb.Append('I'); break;
                    case 'Ö': case 'ö': sb.Append('O'); break;
                    case 'Ş': case 'ş': sb.Append('S'); break;
                    case 'Ü': case 'ü': sb.Append('U'); break;
                    case 'Â': case 'â': sb.Append('A'); break;
                    case 'Î': case 'î': sb.Append('I'); break;
                    case 'Û': case 'û': sb.Append('U'); break;
                    case '̇': break;
                    default: if (char.IsLetterOrDigit(c)) sb.Append(char.ToUpperInvariant(c)); break;
                }
            }
            return sb.ToString();
        }

        /// <summary>Ad karşılaştırma anahtarı: büyük/küçük ve Türkçe harf farkı yok, kelimeler tek boşlukla ("ŞULE  ÖZ" → "SULE OZ").</summary>
        public static string AdAnahtar(string s) =>
            string.Join(" ", Normal(s).ToUpper(Tr).Split(new[] { ' ', '\t', '-', '.', ',' }, StringSplitOptions.RemoveEmptyEntries).Select(Katla).Where(x => x != ""));

        static int IlkIndeks(string s, params string[] l) => l.Select(x => s.IndexOf(x, StringComparison.Ordinal)).Where(i => i >= 0).DefaultIfEmpty(-1).Min();

        /// <summary>Büyük harf Türkçe etiketi OCR'a dayanıklı desene çevirir: harf sınıfları, esnek boşluk.</summary>
        static string D(string etiket)
        {
            var sb = new StringBuilder();
            foreach (var c in etiket)
            {
                switch (c)
                {
                    case 'İ': case 'I': sb.Append("[İI]"); break;
                    case 'Ş': case 'S': sb.Append("[ŞS]"); break;
                    case 'Ç': case 'C': sb.Append("[ÇC]"); break;
                    case 'Ğ': case 'G': sb.Append("[ĞG]"); break;
                    case 'Ö': case 'O': sb.Append("[ÖO0]"); break;
                    case 'Ü': case 'U': sb.Append("[ÜU]"); break;
                    case ' ': sb.Append(@"\s*"); break;
                    case '-': sb.Append(@"\s*[-–]?\s*"); break;
                    default: sb.Append(Regex.Escape(c.ToString())); break;
                }
            }
            return sb.ToString();
        }
    }
}
