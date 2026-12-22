// Polis Vakfı yedeği (yedek bilgisayarı tarafı): ana bilgisayardaki panelin gönderdiği dosyaları kendi veri klasöründe tutar.
// Yalnız SYSTEM ve Yöneticiler okuyabilir (TC ve fatura içerir). Hiçbir dosya silinmez; yol dışına yazılamaz.
using System;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Sem.Ortak;

namespace Sem.Ajan
{
    public partial class AjanServis
    {
        public static string PvYedekKlasoru => Path.Combine(AjanAyar.Klasor, "polisvakfi-yedek");

        static string PvYedekTamYol(string g)
        {
            var kok = Path.GetFullPath(PvYedekKlasoru) + Path.DirectorySeparatorChar;
            var tam = Path.GetFullPath(Path.Combine(PvYedekKlasoru, g ?? ""));
            return tam.StartsWith(kok, StringComparison.OrdinalIgnoreCase) ? tam : null;
        }

        /// <summary>Yedekteki dosyalar: "göreli yol|boyut|değişme (UTC saniye)" satırları.</summary>
        Mesaj PvYedekListe()
        {
            var sb = new StringBuilder();
            if (Directory.Exists(PvYedekKlasoru))
            {
                var kok = Path.GetFullPath(PvYedekKlasoru).TrimEnd('\\') + "\\";
                foreach (var f in Directory.GetFiles(PvYedekKlasoru, "*", SearchOption.AllDirectories))
                {
                    if (f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
                    var fi = new FileInfo(f);
                    sb.Append(f.Substring(kok.Length)).Append('|').Append(fi.Length).Append('|').Append(fi.LastWriteTimeUtc.Ticks / TimeSpan.TicksPerSecond).Append('\n');
                }
            }
            var r = Mesaj.Basari(); r.Veri = Encoding.UTF8.GetBytes(sb.ToString()); return r;
        }

        Mesaj PvYedekYaz(Mesaj m)
        {
            var tam = PvYedekTamYol(m["yol"]);
            if (tam == null || m.Veri == null || (m["yol"] ?? "").Trim() == "") return Mesaj.Hata("Geçersiz yol");
            if (tam.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) return Mesaj.Hata("Geçersiz dosya");
            Directory.CreateDirectory(PvYedekKlasoru); PvYedekKoru();
            Directory.CreateDirectory(Path.GetDirectoryName(tam));
            File.WriteAllBytes(tam + ".tmp", m.Veri);
            if (File.Exists(tam)) File.Replace(tam + ".tmp", tam, null, true); else File.Move(tam + ".tmp", tam);
            long t; if (long.TryParse(m["zaman"], out t)) File.SetLastWriteTimeUtc(tam, new DateTime(t * TimeSpan.TicksPerSecond, DateTimeKind.Utc));
            return Mesaj.Basari();
        }

        /// <summary>Geri yükleme: yedekteki bir dosyayı ana bilgisayara verir.</summary>
        Mesaj PvYedekAl(Mesaj m)
        {
            var tam = PvYedekTamYol(m["yol"]);
            if (tam == null || !File.Exists(tam)) return Mesaj.Hata("Yedekte yok");
            var r = Mesaj.Basari(); r.Veri = File.ReadAllBytes(tam); return r;
        }

        static void PvYedekKoru()
        {
            try
            {
                var di = new DirectoryInfo(PvYedekKlasoru);
                var acl = new DirectorySecurity();
                acl.SetAccessRuleProtection(true, false);
                foreach (var sid in new[] { WellKnownSidType.LocalSystemSid, WellKnownSidType.BuiltinAdministratorsSid })
                    acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid, null), FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
                di.SetAccessControl(acl);
            }
            catch { }
        }
    }
}
