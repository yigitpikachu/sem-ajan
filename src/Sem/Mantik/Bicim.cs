// Telefon, adres ve rapor numarasının her yerde aynı yazılması.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Sem.Mantik
{
    public static class Bicim
    {
        static readonly CultureInfo Tr = new CultureInfo("tr-TR");

        /// <summary>"05xx xxx xx xx". Telefon olduğu anlaşılmayan yazıya (harfli not, eksik hane) dokunulmaz.</summary>
        public static string Telefon(string s)
        {
            s = (s ?? "").Trim();
            if (s == "") return "";
            var parcalar = s.Split(new[] { '/', ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x != "").ToList();
            var yeni = parcalar.Select(Tek).ToList();
            return yeni.SequenceEqual(parcalar) ? s : string.Join(" / ", yeni);

            string Tek(string p)
            {
                if (!Regex.IsMatch(p, @"^[\d\s()+.\-]+$")) return p;
                var r = new string(p.Where(c => c >= '0' && c <= '9').ToArray());
                if (r.Length == 12 && r.StartsWith("90")) r = r.Substring(2);
                else if (r.Length == 11 && r[0] == '0') r = r.Substring(1);
                if (r.Length != 10 || r[0] < '2' || r[0] > '5') return p;
                return "0" + r.Substring(0, 3) + " " + r.Substring(3, 3) + " " + r.Substring(6, 2) + " " + r.Substring(8, 2);
            }
        }

        static readonly Dictionary<string, string> Kisaltmalar = new Dictionary<string, string>
        {
            ["MAHALLESİ"] = "Mah.", ["MAHALLE"] = "Mah.", ["MAH"] = "Mah.", ["MH"] = "Mah.",
            ["SOKAĞI"] = "Sk.", ["SOKAK"] = "Sk.", ["SOK"] = "Sk.", ["SK"] = "Sk.",
            ["CADDESİ"] = "Cad.", ["CADDE"] = "Cad.", ["CAD"] = "Cad.", ["CD"] = "Cad.",
        };
        static readonly string[] BuyukKalan = { "TOKİ", "PTT", "OSB" };

        /// <summary>Baş harfler büyük, tek boşluk, "Mah.", "Sk.", "Cad.", "No:". Karışık yazılmış sözcüğe dokunulmaz.</summary>
        public static string Adres(string s)
        {
            s = Regex.Replace((s ?? "").Trim(), @"\s+", " ");
            if (s == "") return "";
            s = Regex.Replace(s, @"(?<=\p{L}{2})\.(?=\p{L}{2}|\d)", ". ");       // "Mah.Atatürk", "Mah.1234"
            s = Regex.Replace(s, @"(?<=\d)\.(?=\p{L}{2})", ". ");                 // "5.sokak"
            s = Regex.Replace(s, @",(?=\p{L})", ", ");                             // "Sk.,No:5"
            s = Regex.Replace(s, @"(?<![\p{L}])[Nn][Oo](?:\s*[:.]+\s*|\s+)(?=\d)|(?<![\p{L}])[Nn][Oo](?=\d)", "No:");
            return string.Join(" ", s.Split(' ').Select(Sozcuk));
        }

        static string Sozcuk(string w)
        {
            if (w.StartsWith("No:")) return "No:" + KapiNo(w.Substring(3));
            var son = w.EndsWith(",") ? "," : "";
            var govde = w.Substring(0, w.Length - son.Length);
            if (Kisaltmalar.TryGetValue(govde.TrimEnd('.').ToUpper(Tr), out var k)) return k + son;
            if (Roma.IsMatch(govde)) return w;
            bool rakamli = govde.Any(char.IsDigit);
            if (rakamli && Kapi.IsMatch(govde)) return KapiNo(govde) + son;
            return Regex.Replace(govde, @"\p{L}+", m =>
            {
                var x = m.Value;
                // Rakama yapışık ek ("5inci", "5'inci") olduğu gibi kalır
                if (rakamli && (x.Length < 2 || m.Index > 0 && (char.IsDigit(govde[m.Index - 1]) || govde[m.Index - 1] == '\'' || govde[m.Index - 1] == '’'))) return x;
                if (BuyukKalan.Contains(x.ToUpper(Tr))) return x.ToUpper(Tr);
                if (x != x.ToUpper(Tr) && x != x.ToLower(Tr)) return x;
                return x.Substring(0, 1).ToUpper(Tr) + x.Substring(1).ToLower(Tr);
            }) + son;
        }

        /// <summary>Kapı numarasındaki tek harf büyük: "12/a" → "12/A".</summary>
        static string KapiNo(string s) => Kapi.IsMatch(s) ? s.ToUpper(Tr) : s;
        static readonly Regex Kapi = new Regex(@"^\d+[/\-]?\p{L}?$");
        static readonly Regex Roma = new Regex(@"^(?=[IVX])X{0,3}(IX|IV|V?I{0,3})\.?$");

        public static string RaporNo(string s) => Regex.Replace(s ?? "", @"\s+", "").ToUpperInvariant();
    }
}
