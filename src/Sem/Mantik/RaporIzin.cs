// Rapor erişim izni ve yedekten sorulabilen komutlar.
using System;

namespace Sem.Mantik
{
    public static class RaporIzin
    {
        /// <summary>"MUCAHIT=yonet;IDARE=gor" metninden bilgisayarın izni: "", "gor", "yonet".</summary>
        public static string Bul(string izinler, string pc)
        {
            if (string.IsNullOrEmpty(pc)) return "";
            foreach (var x in (izinler ?? "").Split(';'))
            {
                var p = x.Split('=');
                if (p.Length == 2 && p[0].Equals(pc, StringComparison.OrdinalIgnoreCase)) return p[1] == "gor" || p[1] == "yonet" ? p[1] : "";
            }
            return "";
        }

        /// <summary>Yedek bilgisayarına yalnız okuma komutları sorulabilir.</summary>
        public static readonly string[] YedektenKomutlar = { "RAPOR_DURUM", "RAPOR_DOSYA", "RAPOR_FOTO" };
        public static bool YedektenOkunur(string komut) => Array.IndexOf(YedektenKomutlar, komut) >= 0;
    }
}
