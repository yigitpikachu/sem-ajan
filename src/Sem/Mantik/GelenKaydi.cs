// Bu bilgisayara gelen dosya, mesaj, duyuru ve bildirimlerin geçmişi (kullanıcının kendi klasöründe). Arayüzsüz, testli.
// Satır biçimi: sekmeyle ayrılmış base64 alanlar: zaman, tür, kimden, metin, klasör, dosya, yanıt adresi. Bozuk satır atlanır.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Sem.Mantik
{
    public enum GelenTur { Dosya, Mesaj, Duyuru, Bildirim }

    public class Gelen
    {
        public DateTime Zaman = DateTime.Now; public GelenTur Tur; public string Kimden = "", Metin = "", Klasor = "", Dosya = "", Yanit = "";
    }

    public class GelenKaydi
    {
        public const int EnCok = 300, Gun = 30;
        readonly string yol; static readonly object kilit = new object();
        public GelenKaydi(string yol) { this.yol = yol; }

        static string Satir(Gelen g) => string.Join("\t", new[] { g.Zaman.ToString("s", CultureInfo.InvariantCulture), ((int)g.Tur).ToString(), g.Kimden, g.Metin, g.Klasor, g.Dosya, g.Yanit }.Select(x => Convert.ToBase64String(Encoding.UTF8.GetBytes(x ?? ""))));
        static Gelen Coz(string s)
        {
            try
            {
                var p = s.Split('\t').Select(x => Encoding.UTF8.GetString(Convert.FromBase64String(x))).ToArray(); if (p.Length < 7) return null;
                return new Gelen { Zaman = DateTime.ParseExact(p[0], "s", CultureInfo.InvariantCulture), Tur = (GelenTur)int.Parse(p[1]), Kimden = p[2], Metin = p[3], Klasor = p[4], Dosya = p[5], Yanit = p[6] };
            }
            catch { return null; }
        }

        /// <summary>En yenisi başta; 30 günden eskiler gelmez.</summary>
        public List<Gelen> Oku(DateTime simdi)
        {
            lock (kilit)
            {
                if (!File.Exists(yol)) return new List<Gelen>();
                string[] l; using (var f = new FileStream(yol, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(f, Encoding.UTF8)) l = r.ReadToEnd().Split('\n');
                return l.Select(x => x.Trim('\r')).Where(x => x != "").Select(Coz).Where(g => g != null && (simdi - g.Zaman).TotalDays <= Gun).Reverse().Take(EnCok).ToList();
            }
        }

        public void Ekle(Gelen g)
        {
            lock (kilit)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(yol));
                if (File.Exists(yol) && File.ReadLines(yol).Count() >= EnCok + 50) // seyrek kısaltma: her kayıtta dosya baştan yazılmaz
                {
                    var kalan = Oku(g.Zaman).AsEnumerable().Reverse().Select(Satir).ToList(); File.WriteAllLines(yol + ".tmp", kalan, new UTF8Encoding(false));
                    File.Delete(yol); File.Move(yol + ".tmp", yol);
                }
                File.AppendAllText(yol, Satir(g) + "\r\n", new UTF8Encoding(false));
            }
        }

        public void Temizle() { lock (kilit) if (File.Exists(yol)) File.Delete(yol); }
    }
}
