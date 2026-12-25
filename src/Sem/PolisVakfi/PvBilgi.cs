// "EVDE DESTEK , POLİS VAKFI BİLGİ.xlsx" okuyucu: öğrenci, TC, veli, veli TC, sicil. Arayüzsüz, testli.
// Düzen: B=Öğrenci, C=Kimlik No (11 hane), D=Veli, E=Veli kimlik no, F=Sicil No. Başlık ve bölüm satırları (birleşik hücre) atlanır:
// öğrenci satırı = C sütununda geçerli biçimli 11 haneli TC olan satır.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Sem.PolisVakfi
{
    public class PvKisi
    {
        public string Ad = "", Tc = "", Veli = "", VeliTc = "", Sicil = "", Telefon = "", Not = "", Adres = "";
        /// <summary>Pasif öğrencinin klasörü "ESKİ ÖĞRENCİLER" altına taşınır; bilgileri silinmez.</summary>
        public bool Pasif;
        /// <summary>Panelden eklendiği gün (yyyy-MM-dd). Henüz evrağı olmayan yeni öğrenci "ayrılan" sayılmasın diye.</summary>
        public string Eklenme = "";
        /// <summary>Ekranda gösterilen biçim; saklanan yazı olduğu gibi kalır.</summary>
        public string TelefonYazi => Sem.Mantik.Bicim.Telefon(Telefon);
        public string AdresYazi => Sem.Mantik.Bicim.Adres(Adres);
    }

    public static class PvBilgi
    {
        public static bool TcGecerli(string t)
        {
            if (t == null || !Regex.IsMatch(t, @"^\d{11}$") || t[0] == '0') return false;
            var d = t.Select(c => c - '0').ToArray();
            int on = (((d[0] + d[2] + d[4] + d[6] + d[8]) * 7 - (d[1] + d[3] + d[5] + d[7])) % 10 + 10) % 10;
            return d[9] == on && d.Take(10).Sum() % 10 == d[10];
        }

        public static List<PvKisi> Oku(string xlsx)
        {
            using (var fs = new FileStream(xlsx, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                return Oku(fs);
        }

        public static List<PvKisi> Oku(Stream akis)
        {
            var sonuc = new List<PvKisi>();
            using (var z = new ZipArchive(akis, ZipArchiveMode.Read, true))
            {
                var ortak = new List<string>();
                var ssE = z.GetEntry("xl/sharedStrings.xml");
                if (ssE != null)
                    using (var s = ssE.Open())
                        foreach (var si in XDocument.Load(s).Descendants().Where(x => x.Name.LocalName == "si"))
                            ortak.Add(string.Concat(si.Descendants().Where(x => x.Name.LocalName == "t").Select(x => x.Value)));
                var sayfa = z.GetEntry("xl/worksheets/sheet1.xml");
                if (sayfa == null) return sonuc;
                XDocument doc; using (var s = sayfa.Open()) doc = XDocument.Load(s);
                foreach (var satir in doc.Descendants().Where(x => x.Name.LocalName == "row"))
                {
                    var h = new Dictionary<string, string>();
                    foreach (var c in satir.Elements().Where(x => x.Name.LocalName == "c"))
                    {
                        var adres = (string)c.Attribute("r") ?? ""; var sutun = Regex.Match(adres, "^[A-Z]+").Value;
                        if (sutun == "") continue;
                        var tip = (string)c.Attribute("t") ?? "";
                        var v = c.Elements().FirstOrDefault(x => x.Name.LocalName == "v")?.Value ?? "";
                        string deger;
                        if (tip == "s") { int i; deger = int.TryParse(v, out i) && i >= 0 && i < ortak.Count ? ortak[i] : ""; }
                        else if (tip == "inlineStr") deger = string.Concat(c.Descendants().Where(x => x.Name.LocalName == "t").Select(x => x.Value));
                        else deger = SayiMetni(v);
                        h[sutun] = (deger ?? "").Trim();
                    }
                    string tc; h.TryGetValue("C", out tc);
                    tc = Regex.Replace(tc ?? "", @"\s", "");
                    if (!TcGecerli(tc)) continue;
                    Func<string, string> al = k => { string x; return h.TryGetValue(k, out x) ? x : ""; };
                    var vtc = Regex.Replace(al("E"), @"\s", "");
                    sonuc.Add(new PvKisi { Ad = al("B"), Tc = tc, Veli = al("D"), VeliTc = vtc, Sicil = Regex.Replace(al("F"), @"\s", "") });
                }
            }
            return sonuc;
        }

        /// <summary>Excel büyük sayıları 1.2345678901E10 biçiminde de saklayabilir.</summary>
        static string SayiMetni(string v)
        {
            if (string.IsNullOrEmpty(v)) return "";
            if (v.IndexOfAny(new[] { 'E', 'e' }) >= 0)
            {
                decimal d; if (decimal.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d.ToString("0", CultureInfo.InvariantCulture);
            }
            return v;
        }
    }
}
