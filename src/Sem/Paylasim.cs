// Dosya paylaşımı (1.4):
//  • Sem bilgisayarları arasında: şifreli TCP kanalı (PAYLAS_SOR / PAYLAS_DOSYA / PAYLAS_BITTI).
//    Yönetici bilgisayarından gelenler sorulmadan kabul edilir, diğerlerinde ekranda Kabul/Reddet çıkar.
//  • Telefonlarla: açık LocalSend protokolü (v2, düz HTTP). Telefondaki LocalSend uygulaması her bilgisayarı
//    bir LocalSend cihazı olarak görür. Yönetici bilgisayarı telefonlarda "Müdür" olarak görünür:
//    gelen dosya için Kaydet / Yazdır / Reddet sorulur.
//  • Ortak klasör: yönetici bilgisayarındaki masaüstü "Sem Ortak" klasörü diğer bilgisayarlara tek yönlü kopyalanır.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;
using Sem.Ortak;

namespace Sem.Ajan
{
    /// <summary>Masaüstündeki "Sem Dosyalar" klasörü: gelen dosyalar doğrudan içine düşer; yalnız eşitlenen "Ortak" alt klasörü var.</summary>
    public static class Klasorler
    {
        static string Masaustu => Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
        public static string Kok => Path.Combine(Masaustu, "Sem Dosyalar");
        public static string OrtakKaynak => Path.Combine(Masaustu, "Sem Ortak");
        public static string Ortak => Path.Combine(Kok, "Ortak");
        /// <summary>Gelen dosyaların klasörü: gönderen fark etmeksizin doğrudan Sem Dosyalar (1.8.6'dan önce Gelen\gönderen idi).</summary>
        public static string Gelen(string kimden) { Directory.CreateDirectory(Kok); return Kok; }

        public static string TemizAd(string s)
        {
            s = (s ?? "").Trim();
            foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            s = s.Trim('.', ' ');
            if (s.Length > 80) s = s.Substring(0, 80);
            return s == "" ? "Bilinmeyen" : s;
        }

        public static string Benzersiz(string klasor, string ad)
        {
            ad = TemizAd(Path.GetFileName(ad ?? ""));
            var yol = Path.Combine(klasor, ad);
            for (int i = 2; File.Exists(yol) || Directory.Exists(yol); i++) yol = Path.Combine(klasor, Path.GetFileNameWithoutExtension(ad) + " (" + i + ")" + Path.GetExtension(ad));
            return yol;
        }

        static readonly string[] calistirilabilir = { ".exe", ".com", ".bat", ".cmd", ".scr", ".pif", ".hta", ".js", ".jse", ".vbs", ".vbe", ".wsf", ".wsh", ".ps1", ".psm1", ".msi", ".msp", ".lnk", ".url", ".reg", ".cpl", ".jar", ".msc", ".appref-ms", ".application", ".gadget", ".inf", ".scf" };

        /// <summary>Çift tıklayınca kod çalıştıran dosya türü mü (program, betik, kısayol).</summary>
        public static bool CalistirilabilirMi(string ad) => Array.IndexOf(calistirilabilir, (Path.GetExtension(ad ?? "") ?? "").ToLowerInvariant()) >= 0;

        /// <summary>Klasör ya da dosya bir bağlantı noktası (junction / sembolik bağlantı) mı: SYSTEM olarak taranan kullanıcı klasörlerinde izlenmez.</summary>
        public static bool BaglantiMi(string yol)
        {
            try { return (File.GetAttributes(yol) & FileAttributes.ReparsePoint) != 0; } catch { return true; }
        }

        /// <summary>Kökün altındaki dosyalar; bağlantı noktası olan klasörlere girilmez (SYSTEM'in başka yere yönlendirilmesini önler).</summary>
        public static List<string> GuvenliDosyalar(string kok, string desen = "*")
        {
            var sonuc = new List<string>();
            if (!Directory.Exists(kok) || BaglantiMi(kok)) return sonuc;
            var bekleyen = new Stack<string>(); bekleyen.Push(kok);
            while (bekleyen.Count > 0)
            {
                var d = bekleyen.Pop();
                try { foreach (var f in Directory.GetFiles(d, desen)) if (!BaglantiMi(f)) sonuc.Add(f); } catch { }
                try { foreach (var a in Directory.GetDirectories(d)) if (!BaglantiMi(a)) bekleyen.Push(a); } catch { }
            }
            return sonuc;
        }

        /// <summary>Yolun hiçbir parçası (kök hariç) bağlantı noktası değil ve tam yol kökün altında.</summary>
        public static bool KokunAltinda(string kok, string yol)
        {
            try
            {
                var k = Path.GetFullPath(kok).TrimEnd('\\') + "\\";
                var t = Path.GetFullPath(yol);
                if (!t.StartsWith(k, StringComparison.OrdinalIgnoreCase)) return false;
                for (var d = Path.GetDirectoryName(t); d != null && d.Length >= k.Length; d = Path.GetDirectoryName(d))
                    if (Directory.Exists(d) && BaglantiMi(d)) return false;
                return !(File.Exists(t) && BaglantiMi(t));
            }
            catch { return false; }
        }

        /// <summary>Klasörde yeni bir dosya açar; aynı adla eş zamanlı gelen başka dosyanın üstüne yazmaz (CreateNew + yeni ad).</summary>
        public static FileStream YeniDosya(string klasor, string ad, out string yol)
        {
            for (int deneme = 0; ; deneme++)
            {
                yol = Benzersiz(klasor, ad);
                try { return new FileStream(yol, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16); }
                catch (IOException) when (deneme < 50 && File.Exists(yol)) { }
            }
        }

        /// <summary>Klasörü oluşturur; ortak hesap yönetici izni istemeden dosyaları silip düzenleyebilsin diye herkese değiştirme izni verir.</summary>
        public static void HerkeseAc(string klasor)
        {
            Directory.CreateDirectory(klasor);
            try
            {
                var di = new DirectoryInfo(klasor);
                var g = di.GetAccessControl();
                g.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.Modify,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
                di.SetAccessControl(g);
            }
            catch { }
        }

        public static void Hazirla()
        {
            HerkeseAc(Kok);
            // 1.8.6: alt klasörler kaldırıldı. Gelen\<gönderen> içindekiler ana klasöre taşınır; Gönderilen yalnız kopya olduğundan silinir.
            var gelen = Path.Combine(Kok, "Gelen");
            if (Directory.Exists(gelen))
            {
                int n = 0;
                foreach (var f in Directory.GetFiles(gelen, "*", SearchOption.AllDirectories))
                    try { File.Move(f, Benzersiz(Kok, Path.GetFileName(f))); n++; } catch { }
                // Taşınamayan (açık) dosya kaldıysa klasör silinmez, bir sonraki açılışta yeniden denenir
                if (Directory.GetFiles(gelen, "*", SearchOption.AllDirectories).Length == 0) try { Directory.Delete(gelen, true); } catch { }
                if (n > 0) Gunluk.Yaz("Sem Dosyalar: Gelen klasöründeki " + n + " dosya ana klasöre taşındı");
            }
            var gonderilen = Path.Combine(Kok, "Gönderilen");
            if (Directory.Exists(gonderilen)) try { Directory.Delete(gonderilen, true); Gunluk.Yaz("Sem Dosyalar: Gönderilen kopyaları silindi"); } catch { }
            // 1.3'teki "Sem Gelen Dosyalar" klasörü yeni yerine taşınır.
            var eski = Path.Combine(Masaustu, "Sem Gelen Dosyalar");
            if (Directory.Exists(eski))
            {
                var hedef = Gelen("Yönetici");
                foreach (var f in Directory.GetFiles(eski, "*", SearchOption.AllDirectories))
                    try { File.Move(f, Benzersiz(hedef, Path.GetFileName(f))); } catch { }
                try { Directory.Delete(eski, true); } catch { }
            }
        }
    }

    public class Paylasim
    {
        readonly AjanServis servis;
        AjanAyar Ayar => servis.Ayar;
        volatile bool calisiyor;

        public Paylasim(AjanServis s) { servis = s; }

        // Süren dosya aktarımları: güncelleme bunları yarıda bırakmasın diye bekler
        static int aktarim;
        static DateTime sonGelen = DateTime.MinValue;
        public static bool AktarimVar => Volatile.Read(ref aktarim) > 0 || (DateTime.Now - sonGelen).TotalMinutes < 2;
        static void AktarimBasla() { Interlocked.Increment(ref aktarim); }
        static void AktarimBitti() { Interlocked.Decrement(ref aktarim); sonGelen = DateTime.Now; }

        // Ortak klasör: yönetici bilgisayarında aynı anda tek dosya verilir (bellek), en çok 200 MB
        const long OrtakSinir = 200L * 1024 * 1024;
        static readonly SemaphoreSlim ortakSira = new SemaphoreSlim(1, 1);

        public void Baslat()
        {
            calisiyor = true;
            try { Klasorler.Hazirla(); } catch (Exception e) { Gunluk.Yaz("Sem Dosyalar: " + e.Message); }
            if (Ayar.Parmakizi == "") servis.AyarDegistir(a => a.Parmakizi = Guid.NewGuid().ToString("N"));
            new Thread(() => { try { LocalSendKaldir(); } catch (Exception e) { Gunluk.Yaz("LocalSend kaldırma: " + e.Message); } }) { IsBackground = true }.Start();
            new Thread(HttpDongu) { IsBackground = true }.Start();
            new Thread(CokluYayinDongu) { IsBackground = true }.Start();
            new Thread(PipeDongu) { IsBackground = true }.Start();
        }

        public void Durdur()
        {
            calisiyor = false;
            try { http?.Stop(); } catch { }
            try { coklu?.Close(); } catch { }
        }

        // ================================================================== Ekranda soru (Kabul / Reddet)
        class Soru { public readonly ManualResetEventSlim Olay = new ManualResetEventSlim(); public int Cevap = -1; }
        readonly Dictionary<string, Soru> sorular = new Dictionary<string, Soru>();

        /// <summary>Ekranda soru sorar. 0 = reddet, 1 = kabul, 2 = her zaman izin ver, -1 = cevap yok / ekranda oturum yok.</summary>
        int Sor(string tur, string baslik, string metin, int sn = 90)
        {
            var id = Guid.NewGuid().ToString("N");
            var s = new Soru();
            lock (sorular) sorular[id] = s;
            try
            {
                if (!servis.EkranaGonder("SOR", id, tur, baslik, metin, sn.ToString())) return -1;
                s.Olay.Wait(sn * 1000 + 2000);
                return s.Cevap;
            }
            finally { lock (sorular) sorular.Remove(id); } // Olay dispose edilmez: geç gelen cevap Set() çağırınca hata vermesin
        }

        public void CevapGeldi(string id, string cevap)
        {
            Soru s; lock (sorular) sorular.TryGetValue(id ?? "", out s);
            if (s == null) return;
            int c; int.TryParse(cevap, out c); s.Cevap = c; s.Olay.Set();
        }

        static string Boyut(long b) =>
            b >= 1024L * 1024 * 1024 ? (b / 1024.0 / 1024 / 1024).ToString("0.0") + " GB" :
            b >= 1024 * 1024 ? (b / 1024.0 / 1024).ToString("0.0") + " MB" : Math.Max(1, b / 1024) + " KB";

        static string DosyaOzeti(IList<(string ad, long boyut)> d)
        {
            var sb = new StringBuilder();
            foreach (var x in d.Take(4)) sb.Append("- ").Append(x.ad).Append("  (").Append(Boyut(x.boyut)).Append(")\n");
            if (d.Count > 4) sb.Append("… ve ").Append(d.Count - 4).Append(" dosya daha\n");
            sb.Append("Toplam ").Append(Boyut(d.Sum(x => x.boyut)));
            return sb.ToString();
        }

        // ================================================================== Gelen oturumlar
        class Oturum
        {
            public string Id = Guid.NewGuid().ToString("N"), Kimden = "", Klasor = "";
            public bool Yazdir;
            public DateTime Bitis = DateTime.Now.AddHours(2);
            public Dictionary<string, (string ad, long boyut, string jeton)> Dosyalar = new Dictionary<string, (string, long, string)>();
            public List<string> Gelenler = new List<string>();
            public int Kalan, Hatali;
            public DateTime SonEtkinlik = DateTime.Now;
            public bool Bitti;
        }
        readonly Dictionary<string, Oturum> oturumlar = new Dictionary<string, Oturum>();

        Oturum OturumAc(string kimden, bool yazdir)
        {
            var o = new Oturum { Kimden = kimden, Yazdir = yazdir, Klasor = Klasorler.Gelen(kimden) };
            lock (oturumlar)
            {
                foreach (var eski in oturumlar.Where(x => x.Value.Bitis < DateTime.Now).Select(x => x.Key).ToList()) oturumlar.Remove(eski);
                oturumlar[o.Id] = o;
            }
            return o;
        }

        Oturum OturumBul(string id) { Oturum o; lock (oturumlar) oturumlar.TryGetValue(id ?? "", out o); return o; }

        void DosyaBitti(Oturum o, string yol)
        {
            bool son;
            lock (o) { if (yol != null) o.Gelenler.Add(yol); else o.Hatali++; o.Kalan--; o.SonEtkinlik = DateTime.Now; son = o.Kalan <= 0; }
            if (son) OturumuBitir(o);
        }

        /// <summary>Oturumu kapatır ve gelen dosyaları kullanıcıya bildirir (bir dosya gelmese de gelenler için kart çıkar).</summary>
        void OturumuBitir(Oturum o)
        {
            List<string> gelen;
            lock (o) { if (o.Bitti) return; o.Bitti = true; gelen = o.Gelenler.ToList(); }
            lock (oturumlar) oturumlar.Remove(o.Id);
            if (gelen.Count == 0) { if (o.Hatali > 0 || o.Kalan > 0) Gunluk.Yaz("Dosya gelmedi: " + o.Kimden + " (aktarım yarım kaldı)"); return; }
            if (o.Yazdir)
                foreach (var f in gelen) servis.EkranaGonder("YAZDIR", f, o.Kimden);
            else
                servis.EkranaGonder("GELDI", o.Kimden, gelen.Count.ToString(), o.Klasor, gelen.Count == 1 ? Path.GetFileName(gelen[0]) : "");
            int eksik = Math.Max(0, o.Kalan) + o.Hatali;
            Gunluk.Yaz((o.Yazdir ? "Yazdırma: " : "Dosya geldi: ") + o.Kimden + ", " + gelen.Count + " dosya" + (eksik > 0 ? " (" + eksik + " dosya gelmedi)" : ""));
        }

        /// <summary>3 dakikadır yeni dosya gelmeyen yarım oturumlar kapatılır; gelenler için kart yine çıkar.</summary>
        public void OturumlariDenetle()
        {
            List<Oturum> l;
            lock (oturumlar) l = oturumlar.Values.Where(o => (DateTime.Now - o.SonEtkinlik).TotalMinutes >= 3).ToList();
            foreach (var o in l) { bool var_; lock (o) var_ = o.Gelenler.Count > 0 || o.Hatali > 0; if (var_ || (DateTime.Now - o.SonEtkinlik).TotalHours >= 2) OturumuBitir(o); }
        }

        // ================================================================== Sem bilgisayarları arası (şifreli TCP)
        public Mesaj Isle(Mesaj m, string ip = "")
        {
            switch (m.Komut)
            {
                case "PAYLAS_SOR":
                {
                    if (!Ayar.Paylasim) return Mesaj.Hata("Bu bilgisayarda paylaşım kapalı");
                    var kimden = m["gonderen"] == "" ? "Bilinmeyen" : m["gonderen"];
                    bool yoneticiden = m["yonetici"] == "1";
                    var dosyalar = (m["dosyalar"] ?? "").Split('\n').Select(x => x.Split('|')).Where(x => x.Length == 2 && x[0] != "")
                        .Select(x => { long b; long.TryParse(x[1], out b); return (ad: x[0], boyut: b); }).ToList();
                    // Kimse oturum açmamışken mesaj kaybolmasın: gönderen bilsin
                    bool mesajGitti = m["metin"] == "" || servis.EkranaGonder("METIN", kimden, m["metin"], ip != "" ? "sem:" + ip : "", Ayar.MesajYanit ? "1" : "0");
                    if (dosyalar.Count == 0) return mesajGitti ? Mesaj.Basari("Mesaj iletildi") : Mesaj.Hata("Ekranda açık oturum yok, mesaj gösterilemedi. Oturum açılınca yeniden gönderin.");
                    if (!yoneticiden)
                    {
                        int c = Sor("dosya", kimden + " dosya gönderiyor", DosyaOzeti(dosyalar));
                        if (c == -1) return Mesaj.Hata(servis.EkranVar ? "Cevap verilmedi" : "Ekranda açık oturum yok");
                        if (c == 0) return Mesaj.Hata("Reddedildi");
                    }
                    var o = OturumAc(kimden, false);
                    o.Kalan = dosyalar.Count;
                    var r = Mesaj.Basari(); r["oturum"] = o.Id; r["mesaj"] = mesajGitti ? "1" : "0";
                    return r;
                }
                case "PAYLAS_DOSYA":
                {
                    var o = OturumBul(m["oturum"]);
                    if (o == null) return Mesaj.Hata("Oturum bulunamadı");
                    lock (o) { if (o.Kalan <= 0 || o.Bitti) return Mesaj.Hata("Oturumdaki dosyalar zaten geldi"); o.SonEtkinlik = DateTime.Now; }
                    string yol = null;
                    AktarimBasla();
                    try
                    {
                        using (var fs = Klasorler.YeniDosya(o.Klasor, m["ad"], out yol)) fs.Write(m.Veri, 0, m.Veri.Length);
                        DateTime t; if (DateTime.TryParse(m["degisme"], null, System.Globalization.DateTimeStyles.RoundtripKind, out t)) try { File.SetLastWriteTime(yol, t); } catch { }
                    }
                    catch (Exception e)
                    {
                        if (yol != null) try { File.Delete(yol); } catch { }
                        DosyaBitti(o, null);
                        return Mesaj.Hata("Dosya kaydedilemedi: " + e.Message);
                    }
                    finally { AktarimBitti(); }
                    DosyaBitti(o, yol);
                    return Mesaj.Basari();
                }
                case "PAYLAS_BITTI":
                {
                    // Gönderen yarıda kaldı (bir dosya okunamadı vb.): gelenler için kart yine çıksın
                    var o = OturumBul(m["oturum"]);
                    if (o != null) OturumuBitir(o);
                    return Mesaj.Basari();
                }
                case "ORTAK_LISTE":
                {
                    if (!Ayar.Yonetici || !Directory.Exists(Klasorler.OrtakKaynak)) return Mesaj.Hata("Ortak klasör yok");
                    var kok = Klasorler.OrtakKaynak;
                    var sb = new StringBuilder();
                    // Bağlantı noktası (junction) olan alt klasörler izlenmez: SYSTEM başka klasörün dosyasını dağıtmasın
                    foreach (var f in Klasorler.GuvenliDosyalar(kok).Select(x => new FileInfo(x)))
                    {
                        if ((f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0 || f.Name.StartsWith("~$")) continue;
                        if (f.Length > OrtakSinir) { BuyukOrtakUyar(f.Name); continue; }
                        sb.Append(f.FullName.Substring(kok.Length).TrimStart('\\', '/')).Append('|').Append(f.Length).Append('|').Append(f.LastWriteTimeUtc.Ticks).Append('\n');
                    }
                    var r = Mesaj.Basari(); r["liste"] = sb.ToString(); return r;
                }
                case "ORTAK_AL":
                {
                    if (!Ayar.Yonetici) return Mesaj.Hata("Ortak klasör yok");
                    var kok = Path.GetFullPath(Klasorler.OrtakKaynak) + "\\";
                    var yol = Path.GetFullPath(Path.Combine(kok, m["yol"]));
                    if (!yol.StartsWith(kok, StringComparison.OrdinalIgnoreCase) || !File.Exists(yol) || Klasorler.BaglantiMi(Klasorler.OrtakKaynak) || !Klasorler.KokunAltinda(Klasorler.OrtakKaynak, yol)) return Mesaj.Hata("Dosya bulunamadı");
                    var fi = new FileInfo(yol);
                    if (fi.Length > OrtakSinir) return Mesaj.Hata("Dosya çok büyük (en fazla 200 MB)");
                    // Aynı anda tek dosya: birkaç bilgisayar birden isteyince bellek dolmasın
                    if (!ortakSira.Wait(90000)) return Mesaj.Hata("Meşgul, sonra tekrar denenecek");
                    AktarimBasla();
                    try
                    {
                        var r = Mesaj.Basari();
                        using (var fs = new FileStream(yol, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) r.Veri = Ag.TamOku(fs, (int)fi.Length);
                        return r;
                    }
                    finally { AktarimBitti(); ortakSira.Release(); }
                }
            }
            return null;
        }

        // ================================================================== Ortak klasör eşitleme (yönetici → diğerleri)
        int ortakSuruyor;
        readonly HashSet<string> buyukUyarilan = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void BuyukOrtakUyar(string ad) { lock (buyukUyarilan) if (buyukUyarilan.Add(ad)) Gunluk.Yaz("Ortak klasör: " + ad + " 200 MB'tan büyük, eşitlenmiyor"); }
        DateTime sonrakiOrtak = DateTime.Now.AddSeconds(40);

        public static void OrtakKaynakHazirla()
        {
            Klasorler.HerkeseAc(Klasorler.OrtakKaynak);
            var beni = Path.Combine(Klasorler.OrtakKaynak, "Beni oku.txt");
            if (!File.Exists(beni))
                File.WriteAllText(beni, "Bu klasöre koyduğunuz dosyalar birkaç dakika içinde tüm bilgisayarlarda\r\nMasaüstü > Sem Dosyalar > Ortak klasöründe görünür. Buradan silinen dosya orada da silinir.\r\n", Encoding.UTF8);
        }

        public void OrtakKontrol()
        {
            try { OturumlariDenetle(); } catch { }
            if (Ayar.Yonetici || !Ayar.Paylasim || Ayar.Anahtar == null || DateTime.Now < sonrakiOrtak) return;
            if (Interlocked.Exchange(ref ortakSuruyor, 1) == 1) return;
            sonrakiOrtak = DateTime.Now.AddMinutes(3);
            new Thread(() =>
            {
                AktarimBasla();
                try { OrtakEsitle(); }
                catch (Exception e) { Gunluk.Yaz("Ortak klasör: " + e.Message); }
                finally { AktarimBitti(); Interlocked.Exchange(ref ortakSuruyor, 0); }
            }) { IsBackground = true }.Start();
        }

        void OrtakEsitle()
        {
            var yon = Kesif.Sor(1500).FirstOrDefault(k => k.Yonetici && !k.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase));
            if (yon == null) return;
            var cevap = Ag.Gonder(yon.Ip, Ayar.Anahtar, new Mesaj("ORTAK_LISTE"), 15000);
            if (!cevap.Tamam) return;
            var kaynak = new Dictionary<string, (long boyut, DateTime zaman)>(StringComparer.OrdinalIgnoreCase);
            foreach (var x in cevap["liste"].Split('\n').Select(s => s.Split('|')))
            {
                long b, t;
                if (x.Length == 3 && x[0] != "" && long.TryParse(x[1], out b) && long.TryParse(x[2], out t) && t > 0 && t <= DateTime.MaxValue.Ticks)
                    kaynak[x[0]] = (b, new DateTime(t, DateTimeKind.Utc));
            }
            var kok = Klasorler.Ortak;
            Directory.CreateDirectory(kok);
            // Ortak klasörün kendisi bağlantı noktasına çevrilmişse (öğrenci junction'ı) SYSTEM hiçbir şey yazmaz/silmez
            if (Klasorler.BaglantiMi(kok)) { Gunluk.Yaz("Ortak klasör bir bağlantı noktası, eşitleme yapılmadı: " + kok); return; }
            var tamKok = Path.GetFullPath(kok) + "\\";
            int alinan = 0, silinen = 0, hatali = 0;
            foreach (var kv in kaynak)
            {
                try
                {
                    var yol = Path.GetFullPath(Path.Combine(kok, kv.Key));
                    if (!Klasorler.KokunAltinda(kok, yol)) continue;
                    var fi = new FileInfo(yol);
                    if (fi.Exists && fi.Length == kv.Value.boyut && Math.Abs((fi.LastWriteTimeUtc - kv.Value.zaman).TotalSeconds) < 2) continue;
                    if (kv.Value.boyut > OrtakSinir) continue;
                    var m = new Mesaj("ORTAK_AL"); m["yol"] = kv.Key;
                    var d = Ag.Gonder(yon.Ip, Ayar.Anahtar, m, 120000);
                    if (!d.Tamam) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(yol));
                    // Klasör oluşturulduktan sonra yeniden denetlenir (arada bağlantıya çevrilmiş olabilir)
                    if (!Klasorler.KokunAltinda(kok, yol)) continue;
                    var gecici = yol + ".semtmp";
                    File.WriteAllBytes(gecici, d.Veri ?? new byte[0]);
                    File.SetLastWriteTimeUtc(gecici, kv.Value.zaman);
                    if (File.Exists(yol)) File.Replace(gecici, yol, null, true); else File.Move(gecici, yol);
                    try { File.SetLastWriteTimeUtc(yol, kv.Value.zaman); } catch { }
                    alinan++;
                }
                catch (Exception e) { hatali++; if (hatali <= 3) Gunluk.Yaz("Ortak klasör: " + kv.Key + ": " + e.Message); }
            }
            foreach (var f in Klasorler.GuvenliDosyalar(kok))
            {
                var rel = f.Substring(tamKok.Length);
                if (rel.EndsWith(".semtmp", StringComparison.OrdinalIgnoreCase) || !kaynak.ContainsKey(rel)) { try { File.Delete(f); silinen++; } catch { } }
            }
            // Boş alt klasörler: yalnız gerçek klasörler (bağlantı noktalarına dokunulmaz)
            var klasorler = new List<string>(); var yigin = new Stack<string>(); yigin.Push(kok);
            while (yigin.Count > 0) { try { foreach (var a in Directory.GetDirectories(yigin.Pop())) if (!Klasorler.BaglantiMi(a)) { klasorler.Add(a); yigin.Push(a); } } catch { } }
            foreach (var d in klasorler.OrderByDescending(x => x.Length))
                try { if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d); } catch { }
            if (alinan + silinen > 0) Gunluk.Yaz("Ortak klasör eşitlendi: " + alinan + " yeni/değişen, " + silinen + " silinen");
        }

        // ================================================================== LocalSend: bilgi
        const int LsPort = 53317;
        static readonly IPAddress LsGrup = IPAddress.Parse("224.0.0.167");
        // Şifreli bağlantıda telefon, kimliğin sertifikayla eşleşmesini bekleyebilir: kimlik = sertifika özeti
        string Parmak => GuvenliHttp.Parmakizi(AjanAyar.Klasor) ?? "sem-" + Ayar.Parmakizi;
        string LsAd => Ayar.Yonetici ? "Müdür" : Ayar.Isim;

        Dictionary<string, object> Bilgi(bool tam = true)
        {
            var d = new Dictionary<string, object>
            {
                ["alias"] = LsAd, ["version"] = "2.0", ["deviceModel"] = "Sem Ajan",
                ["deviceType"] = Ayar.Yonetici ? "server" : "desktop", ["fingerprint"] = Parmak, ["download"] = false,
            };
            if (tam) { d["port"] = LsPort; d["protocol"] = "http"; }
            return d;
        }

        /// <summary>Dışarıya gönderirken (bilgisayardan telefona) görünen bilgi: yöneticide de bilgisayarın kendi adı.</summary>
        Dictionary<string, object> GonderenBilgi()
        {
            var d = Bilgi(); d["alias"] = Ayar.Isim; return d;
        }

        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024 };

        // Ağda görülen LocalSend cihazları (telefonlar)
        public class LsCihaz { public string Parmak = "", Ad = "", Model = "", Tur = "", Ip = "", Protokol = "https"; public int Port = LsPort; public DateTime Goruldu; }
        readonly Dictionary<string, LsCihaz> cihazlar = new Dictionary<string, LsCihaz>();

        void CihazKaydet(Dictionary<string, object> d, string ip)
        {
            var parmak = Str(d, "fingerprint");
            // Diğer Sem bilgisayarları telefon listesine girmez (eskiler "sem-" kimliğiyle, yeniler "Sem Ajan" modeliyle duyurur)
            if (parmak == "" || parmak == Parmak || parmak.StartsWith("sem-") || Str(d, "deviceModel") == "Sem Ajan") return;
            var c = new LsCihaz
            {
                Parmak = parmak, Ad = Str(d, "alias"), Model = Str(d, "deviceModel"), Tur = Str(d, "deviceType"), Ip = ip,
                Protokol = Str(d, "protocol") == "http" ? "http" : "https", Goruldu = DateTime.Now,
            };
            int p; if (int.TryParse(Str(d, "port"), out p) && p > 0) c.Port = p;
            lock (cihazlar) cihazlar[parmak] = c;
        }

        static string Str(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) : ""; }

        // ================================================================== LocalSend: çoklu yayın (keşif)
        UdpClient coklu;

        void CokluYayinDongu()
        {
            while (calisiyor)
            {
                try
                {
                    coklu = new UdpClient();
                    coklu.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                    coklu.Client.Bind(new IPEndPoint(IPAddress.Any, LsPort));
                    foreach (var ip in YerelIpler()) try { coklu.JoinMulticastGroup(LsGrup, ip); } catch { }
                    Duyur(true);
                    while (calisiyor)
                    {
                        var uzak = new IPEndPoint(IPAddress.Any, 0);
                        var b = coklu.Receive(ref uzak);
                        if (!Ayar.Paylasim) continue;
                        Dictionary<string, object> d;
                        try { d = Json.DeserializeObject(Encoding.UTF8.GetString(b)) as Dictionary<string, object>; } catch { continue; }
                        if (d == null || Str(d, "fingerprint") == Parmak) continue;
                        var ip = uzak.Address.ToString();
                        CihazKaydet(d, ip);
                        if (Str(d, "announce").ToLowerInvariant() == "true" || Str(d, "announcement").ToLowerInvariant() == "true")
                        {
                            var hedef = d;
                            ThreadPool.QueueUserWorkItem(_ => KayitCevabi(hedef, ip));
                        }
                    }
                }
                catch (Exception e) { if (calisiyor) { Gunluk.Yaz("LocalSend keşif: " + e.Message); Thread.Sleep(5000); } }
                finally { try { coklu?.Close(); } catch { } }
            }
        }

        static List<IPAddress> YerelIpler() => AgArayuz.Adresler().Select(x => x.adres.Address).Distinct().ToList();

        /// <summary>Duyuru cevabı: önce HTTP ile kayıt, olmazsa çoklu yayınla "announce=false".</summary>
        void KayitCevabi(Dictionary<string, object> d, string ip)
        {
            var proto = Str(d, "protocol") == "http" ? "http" : "https";
            int port; if (!int.TryParse(Str(d, "port"), out port) || port <= 0) port = LsPort;
            try
            {
                var cevap = HttpIstek("POST", proto + "://" + ip + ":" + port + "/api/localsend/v2/register", Json.Serialize(Bilgi()), 4000);
                if (cevap != null) return;
                KayitHatasi(ip, "cevap yok");
            }
            catch (Exception e) { KayitHatasi(ip, e.Message); }
            Duyur(false);
        }

        readonly Dictionary<string, DateTime> kayitHatalari = new Dictionary<string, DateTime>();

        /// <summary>Telefona kayıt cevabı gönderilemezse günlüğe yazılır (aynı telefon için saatte bir).</summary>
        void KayitHatasi(string ip, string neden)
        {
            lock (kayitHatalari)
            {
                DateTime t; if (kayitHatalari.TryGetValue(ip, out t) && (DateTime.Now - t).TotalHours < 1) return;
                kayitHatalari[ip] = DateTime.Now;
            }
            Gunluk.Yaz("Paylaş: telefona (" + ip + ") kayıt cevabı gönderilemedi, çoklu yayınla duyuruluyor: " + neden);
        }

        void Duyur(bool duyuru)
        {
            if (!Ayar.Paylasim || !Ayar.Telefon) return;
            var d = Bilgi(); d["announce"] = duyuru; d["announcement"] = duyuru;
            var b = Encoding.UTF8.GetBytes(Json.Serialize(d));
            foreach (var ip in YerelIpler())
            {
                try
                {
                    using (var u = new UdpClient(new IPEndPoint(ip, 0)))
                    {
                        u.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 2);
                        // Yerel adrese bağlamak Windows'ta çoklu yayının çıkacağı ağ kartını seçmez; açıkça seçilmezse
                        // duyuru en düşük metrikli karttan (ör. Tailscale) çıkar ve telefon bilgisayarı hiç görmez.
                        u.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, ip.GetAddressBytes());
                        u.Send(b, b.Length, new IPEndPoint(LsGrup, LsPort));
                    }
                }
                catch { }
            }
        }

        // ================================================================== LocalSend: HTTP sunucusu (telefondan gelen)
        HttpListener http;

        void HttpDongu()
        {
            while (calisiyor)
            {
                try
                {
                    http = new HttpListener();
                    http.Prefixes.Add("http://+:" + LsPort + "/");
                    http.Start();
                    while (calisiyor)
                    {
                        var ctx = http.GetContext();
                        ThreadPool.QueueUserWorkItem(_ => HttpIsle(ctx));
                    }
                }
                catch (Exception e)
                {
                    if (!calisiyor) break;
                    Gunluk.Yaz("LocalSend sunucu: " + e.Message);
                    LocalSendKapat(); // kapıyı tutan eski LocalSend açıksa kapat
                    Thread.Sleep(30000);
                }
                finally { try { http?.Close(); } catch { } }
            }
        }

        void HttpIsle(HttpListenerContext ctx)
        {
            var q = ctx.Request; var r = ctx.Response;
            try
            {
                var yol = q.Url.AbsolutePath.TrimEnd('/');
                var ip = q.RemoteEndPoint.Address.IsIPv4MappedToIPv6 ? q.RemoteEndPoint.Address.MapToIPv4().ToString() : q.RemoteEndPoint.Address.ToString();
                if (!Ayar.Paylasim || !Ayar.Telefon) { Yanit(r, 403, null); return; }
                var v = yol.Replace("/api/localsend/v1/", "/api/localsend/v2/");
                switch (v)
                {
                    case "/api/localsend/v2/info":
                        Yanit(r, 200, Bilgi(false)); return;
                    case "/api/localsend/v2/register":
                    {
                        var d = JsonOku(q);
                        if (d != null) CihazKaydet(d, ip);
                        Yanit(r, 200, Bilgi(false)); return;
                    }
                    case "/api/localsend/v2/prepare-upload":
                    case "/api/localsend/v2/send-request":
                        HazirlikIsle(q, r, ip); return;
                    case "/api/localsend/v2/upload":
                    case "/api/localsend/v2/send":
                        YuklemeIsle(q, r, ip); return;
                    case "/api/localsend/v2/cancel":
                    {
                        var o = OturumBul(q.QueryString["sessionId"]);
                        if (o != null) lock (oturumlar) oturumlar.Remove(o.Id);
                        Yanit(r, 200, null); return;
                    }
                    default: Yanit(r, 404, null); return;
                }
            }
            catch (Exception e) { Gunluk.Yaz("LocalSend istek: " + e.Message); try { Yanit(r, 500, null); } catch { } }
        }

        /// <summary>İstek gövdesi (JSON) en çok 1 MB okunur: kimliksiz isteklerle bellek doldurulamasın.</summary>
        static Dictionary<string, object> JsonOku(HttpListenerRequest q)
        {
            const int Sinir = 1 << 20;
            if (q.ContentLength64 > Sinir) return null;
            var ms = new MemoryStream(); var buf = new byte[8192]; int n;
            while ((n = q.InputStream.Read(buf, 0, buf.Length)) > 0) { ms.Write(buf, 0, n); if (ms.Length > Sinir) return null; }
            try { return Json.DeserializeObject(Encoding.UTF8.GetString(ms.ToArray())) as Dictionary<string, object>; } catch { return null; }
        }

        readonly Dictionary<string, List<DateTime>> metinZamanlari = new Dictionary<string, List<DateTime>>();

        /// <summary>Aynı adresten dakikada en çok 5 yazı kartı: ekran açılır pencerelerle doldurulamasın.</summary>
        bool MetinIzinli(string ip, int adet)
        {
            lock (metinZamanlari)
            {
                List<DateTime> l;
                if (!metinZamanlari.TryGetValue(ip, out l)) metinZamanlari[ip] = l = new List<DateTime>();
                l.RemoveAll(x => (DateTime.Now - x).TotalSeconds > 60);
                if (l.Count + adet > 5) return false;
                for (int i = 0; i < adet; i++) l.Add(DateTime.Now);
                if (metinZamanlari.Count > 200) foreach (var k in metinZamanlari.Where(x => x.Value.Count == 0).Select(x => x.Key).ToList()) metinZamanlari.Remove(k);
                return true;
            }
        }

        static void Yanit(HttpListenerResponse r, int kod, object govde)
        {
            r.StatusCode = kod;
            if (govde != null)
            {
                var b = Encoding.UTF8.GetBytes(Json.Serialize(govde));
                r.ContentType = "application/json";
                r.ContentLength64 = b.Length;
                r.OutputStream.Write(b, 0, b.Length);
            }
            r.Close();
        }

        static readonly string[] Resimler = { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff" };

        void HazirlikIsle(HttpListenerRequest q, HttpListenerResponse r, string ip)
        {
            var d = JsonOku(q);
            if (d == null) { Yanit(r, 400, null); return; }
            var info = d.ContainsKey("info") ? d["info"] as Dictionary<string, object> : null;
            var files = d.ContainsKey("files") ? d["files"] as Dictionary<string, object> : null;
            if (info == null || files == null) { Yanit(r, 400, null); return; }
            CihazKaydet(info, ip);
            var kimden = Str(info, "alias"); if (kimden == "") kimden = "Telefon";
            var parmak = Str(info, "fingerprint");

            var liste = new List<(string id, string ad, long boyut, string tur, string onizleme)>();
            foreach (var kv in files)
            {
                var f = kv.Value as Dictionary<string, object>; if (f == null) continue;
                long b; long.TryParse(Str(f, "size"), out b);
                liste.Add((Str(f, "id") != "" ? Str(f, "id") : kv.Key, Str(f, "fileName"), b, Str(f, "fileType"), Str(f, "preview")));
            }
            if (liste.Count == 0) { Yanit(r, 204, null); return; }

            // Yazı mesajı: dosya aktarımı gerekmez, ekranda gösterilir.
            if (liste.All(x => x.tur.StartsWith("text/") && x.onizleme != ""))
            {
                if (!MetinIzinli(ip, Math.Min(liste.Count, 5))) { Yanit(r, 429, null); return; }
                foreach (var x in liste.Take(5).Select(y => (y.id, y.ad, y.boyut, y.tur, onizleme: y.onizleme.Length > 5000 ? y.onizleme.Substring(0, 5000) + "…" : y.onizleme))) servis.EkranaGonder("METIN", kimden, x.onizleme, parmak != "" ? "ls:" + parmak : "", Ayar.MesajYanit ? "1" : "0");
                Yanit(r, 204, null); return;
            }
            var dosyalar = liste.Where(x => !(x.tur.StartsWith("text/") && x.onizleme != "")).ToList();
            // Disk dolmasın: duyurulan toplam boyut boş alandan (1 GB pay bırakılarak) büyükse istek reddedilir
            try
            {
                long toplam = dosyalar.Sum(x => Math.Max(0, x.boyut));
                var surucu = new DriveInfo(Path.GetPathRoot(Klasorler.Kok));
                if (toplam > surucu.AvailableFreeSpace - (1L << 30)) { Gunluk.Yaz("Telefondan gelen dosyalar için diskte yer yok (" + kimden + ")"); Yanit(r, 507, null); return; }
            }
            catch { }
            var ozet = DosyaOzeti(dosyalar.Select(x => (x.ad, x.boyut)).ToList());

            bool yazdir = false;
            if (Ayar.Yonetici)
            {
                // Müdür bilgisayarı: Kaydet (1) / her zaman izin ver (2) / Yazdır (3) / Reddet (0).
                bool izinli = parmak != "" && Ayar.YaziciIzinli.Split(';').Contains(parmak);
                if (!izinli)
                {
                    int c = Sor("mudur", kimden + " dosya gönderiyor", ozet, 120);
                    if (c <= 0) { Yanit(r, 403, null); return; }
                    if (c == 2 && parmak != "") servis.AyarDegistir(a => a.YaziciIzinli = string.Join(";", a.YaziciIzinli.Split(';').Where(x => x != "").Concat(new[] { parmak }).Distinct()));
                    yazdir = c == 3;
                }
            }
            else
            {
                int c = Sor("dosya", kimden + " dosya gönderiyor", ozet, 90);
                if (c <= 0) { Yanit(r, 403, null); return; }
            }

            var o = OturumAc(kimden, yazdir);
            var jetonlar = new Dictionary<string, object>();
            lock (o)
            {
                foreach (var x in dosyalar)
                {
                    var j = Guid.NewGuid().ToString("N");
                    o.Dosyalar[x.id] = (x.ad, Math.Max(0, x.boyut), j);
                    jetonlar[x.id] = j;
                }
                o.Kalan = o.Dosyalar.Count;
            }
            Yanit(r, 200, new Dictionary<string, object> { ["sessionId"] = o.Id, ["files"] = jetonlar });
        }

        void YuklemeIsle(HttpListenerRequest q, HttpListenerResponse r, string ip)
        {
            var o = OturumBul(q.QueryString["sessionId"]);
            (string ad, long boyut, string jeton) f = default((string, long, string));
            bool gecerli = false;
            if (o != null)
                lock (o)
                {
                    var fid = q.QueryString["fileId"] ?? "";
                    // aynı jetonla ikinci kez yazılamasın
                    if (o.Dosyalar.TryGetValue(fid, out f) && f.jeton == q.QueryString["token"]) { o.Dosyalar.Remove(fid); gecerli = true; o.SonEtkinlik = DateTime.Now; }
                }
            if (!gecerli) { Yanit(r, 403, null); return; }
            // Duyurulan boyut aşılamaz (telefon bildirdiğinden fazlasını yollarsa kesilir)
            if (q.ContentLength64 > f.boyut) { DosyaBitti(o, null); Yanit(r, 413, null); return; }
            string yol = null; long yazilan = 0;
            AktarimBasla();
            try
            {
                using (var fs = Klasorler.YeniDosya(o.Klasor, f.ad, out yol))
                {
                    var tampon = new byte[1 << 16]; int n;
                    while ((n = q.InputStream.Read(tampon, 0, tampon.Length)) > 0)
                    {
                        yazilan += n;
                        if (yazilan > f.boyut) throw new InvalidDataException("Duyurulandan büyük dosya");
                        fs.Write(tampon, 0, n);
                        lock (o) o.SonEtkinlik = DateTime.Now;
                    }
                }
                if (yazilan != f.boyut) throw new InvalidDataException("Dosya eksik geldi (" + yazilan + "/" + f.boyut + ")");
            }
            catch (Exception e)
            {
                if (yol != null) try { File.Delete(yol); } catch { }
                Gunluk.Yaz("Telefondan dosya alınamadı (" + f.ad + "): " + e.Message);
                DosyaBitti(o, null);
                try { Yanit(r, e is InvalidDataException ? 400 : 500, null); } catch { }
                return;
            }
            finally { AktarimBitti(); }
            Yanit(r, 200, null);
            DosyaBitti(o, yol);
        }

        // ================================================================== Gönderme (yerel "Sem Paylaş" penceresinden)
        void PipeDongu()
        {
            while (calisiyor)
            {
                NamedPipeServerStream p = null;
                try
                {
                    var g = new PipeSecurity();
                    g.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
                    g.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
                    p = new NamedPipeServerStream(Sabitler.PaylasPipe, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 4096, 4096, g);
                    p.WaitForConnection();
                    var baglanti = p; p = null;
                    new Thread(() => PipeIstemci(baglanti)) { IsBackground = true }.Start();
                }
                catch (Exception e) { Gunluk.Yaz("Paylaş kanalı: " + e.Message); Thread.Sleep(2000); }
                finally { p?.Dispose(); }
            }
        }

        void PipeIstemci(NamedPipeServerStream p)
        {
            using (p)
            {
                try
                {
                    // Kanal yalnız Sem'in kendi pencerelerine (Sem Paylaş, Raporlar) açık; başka program komut gönderemez
                    string istemci;
                    if (!AjanServis.BizimSurecMi(p, out istemci)) { Gunluk.Yaz("Paylaş kanalı: tanınmayan süreç reddedildi (" + istemci + ")"); return; }
                    var oku = new StreamReader(p, new UTF8Encoding(false));
                    var yaz = new StreamWriter(p, new UTF8Encoding(false)) { AutoFlush = true };
                    var yazKilit = new object();
                    Action<string[]> gonder = x => { lock (yazKilit) { try { yaz.WriteLine(EkranHatti.Paketle(x)); } catch { } } };
                    string satir;
                    while ((satir = oku.ReadLine()) != null)
                    {
                        var a = EkranHatti.Coz(satir);
                        if (a.Length == 0) continue;
                        if (a[0] == "CIHAZLAR") CihazlariYolla(gonder);
                        else if (a[0] == "RAPOR" && a.Length >= 4)
                        {
                            var id = a[1]; var veri = a[2]; int zaman; int.TryParse(a[3], out zaman);
                            // Aynı anda en çok 8 rapor isteği (sınırsız iş parçacığı açılmasın)
                            if (!raporSira.Wait(0)) { gonder(new[] { "RAPOR_CEVAP", id, Convert.ToBase64String(Mesaj.Hata("Çok fazla istek, biraz sonra tekrar deneyin.").Paketle()) }); continue; }
                            new Thread(() => { try { RaporAktar(id, veri, zaman, gonder); } finally { raporSira.Release(); } }) { IsBackground = true }.Start();
                        }
                        else if (a[0] == "GONDER" && a.Length >= 4)
                        {
                            var hedef = a[1]; var dosyalar = a[2].Split('\n').Where(x => x != "").ToList(); var metin = a[3];
                            // Dosyalar isteyen kullanıcının kimliğiyle açılır: hizmet (SYSTEM) yetkisiyle başkasının dosyası gönderilemez
                            List<Kaynak> kaynaklar; string red;
                            if (!DosyalariAc(p, dosyalar, out kaynaklar, out red)) { gonder(new[] { "BITTI", hedef, "0", red }); continue; }
                            new Thread(() =>
                            {
                                try { Gonder(hedef, kaynaklar, metin, gonder); }
                                finally { foreach (var k in kaynaklar) k.Akis.Dispose(); }
                            }) { IsBackground = true }.Start();
                        }
                    }
                }
                catch { }
            }
        }

        /// <summary>
        /// Raporlar penceresinin (kullanıcı oturumu) isteğini rapor bilgisayarına iletir. Şifre anahtarı yalnız hizmette durur;
        /// istek "pencere" olarak işaretlenir, rapor bilgisayarı bu bilgisayarın iznine göre cevap verir.
        /// </summary>
        /// <summary>Raporlar penceresinin kullandığı komutlar; kanaldan başka komut geçmez.</summary>
        public static readonly string[] PencereKomutlari = { "RAPOR_DURUM", "RAPOR_DOSYA", "RAPOR_OZET", "RAPOR_FOTO", "RAPOR_ICE_AKTAR", "RAPOR_KARAR", "RAPOR_KALDIR", "RAPOR_SIMDI", "RAPOR_ATLANAN", "RAPOR_LISTE", "RAPOR_VELI", "RAPOR_VELI_YAZ", "RAPOR_VELI_EKSIK", "RAPOR_OLAYLAR" };

        static readonly SemaphoreSlim raporSira = new SemaphoreSlim(8, 8);

        void RaporAktar(string id, string veri, int zaman, Action<string[]> gonder)
        {
            Mesaj cevap;
            try
            {
                var m = Mesaj.Coz(Convert.FromBase64String(veri));
                // Kanal oturum açmış her kullanıcıya açık: yalnız Raporlar penceresinin komutları okul anahtarıyla iletilir
                if (Array.IndexOf(PencereKomutlari, m.Komut) < 0) { Gunluk.Yaz("Raporlar kanalı: izinsiz komut reddedildi (" + m.Komut + ")"); throw new Exception("Bu komut Raporlar penceresinden gönderilemez."); }
                m["pencere"] = "1"; m["pc"] = Environment.MachineName;
                var (ip, ad) = Rapor.RaporArsivi.Hedef();
                if (ad == "") cevap = Mesaj.Hata("Bu bilgisayara rapor erişimi verilmemiş.");
                else if (ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)) cevap = Rapor.RaporArsivi.Isle(m, "") ?? Mesaj.Hata("Bilinmeyen komut");
                else
                {
                    zaman = Math.Max(5000, Math.Min(120000, zaman));
                    try { cevap = Ag.Gonder(ip, Ayar.Anahtar, m, zaman); }
                    catch (Exception ilk) when (!(Ayar.Anahtar == null))
                    {
                        bool baglanamadi = ilk is TimeoutException || ilk is System.Net.Sockets.SocketException;
                        // Adres değişmiş olabilir (DHCP): adıyla bulunur
                        var k = Kesif.Sor(1500).FirstOrDefault(x => x.Ad.Equals(ad, StringComparison.OrdinalIgnoreCase));
                        if (k == null)
                        {
                            // Yalnız bağlantı hiç kurulamadıysa ve ağda da yoksa: yedek bilgisayarındaki kopyadan (salt okuma).
                            // Açık ama yavaş bilgisayarda (bağlandıktan sonraki hata) yedeğe geçilmez.
                            cevap = baglanamadi ? Rapor.RaporArsivi.YedektenSor(m, Ayar.Anahtar, zaman) : null;
                            if (cevap == null) throw new Exception(ad + " (rapor bilgisayarı) kapalı ya da ağda görünmüyor.");
                        }
                        else {
                        cevap = Ag.Gonder(k.Ip, Ayar.Anahtar, m, zaman);
                        try { Rapor.RaporArsivi.Kisayol(k.Ip + Rapor.RaporArsivi.KisayolHedef().Substring(ip.Length)); } catch { }
                        }
                    }
                    // Güncel yedek bilgisayarının adı rapor bilgisayarı açıkken öğrenilir
                    if (m.Komut == "RAPOR_DURUM" && cevap.Tamam && cevap["yedekten"] != "1" && cevap.Veri != null)
                    {
                        var y = System.Text.RegularExpressions.Regex.Match(Encoding.UTF8.GetString(cevap.Veri), "\"yedekAd\":\"([^\"\\\\]*)\"");
                        if (y.Success) Rapor.RaporArsivi.YedekAdiKaydet(y.Groups[1].Value);
                    }
                }
            }
            catch (Exception e) { cevap = Mesaj.Hata(e.Message); }
            gonder(new[] { "RAPOR_CEVAP", id, Convert.ToBase64String(cevap.Paketle()) });
        }

        void CihazlariYolla(Action<string[]> gonder)
        {
            Duyur(true); // telefonlar duyuruya kayıtla cevap verir
            var sem = new List<KesifSonucu>();
            try { sem = Kesif.Sor(1500); } catch { }
            gonder(new[] { "AYAR", Ayar.Paylasim ? "1" : "0", Ayar.Yonetici ? "1" : "0" });
            foreach (var k in sem.Where(k => !k.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)).OrderBy(k => k.Grup).ThenBy(k => k.Baslik))
                gonder(new[] { "CIHAZ", "sem:" + k.Ip, k.Baslik, k.Grup, k.Simge, k.Yonetici ? "yonetici" : "pc", k.GrupAd });
            lock (cihazlar)
                foreach (var c in cihazlar.Values.Where(c => (DateTime.Now - c.Goruldu).TotalMinutes < 10).OrderBy(c => c.Ad))
                    gonder(new[] { "CIHAZ", "ls:" + c.Parmak, c.Ad, c.Model, "", c.Tur == "mobile" ? "telefon" : "diger" });
            gonder(new[] { "SON" });
        }

        /// <summary>Gönderilecek dosya: kullanıcının kimliğiyle açılmış akış.</summary>
        class Kaynak
        {
            public string Ad, Yol; public long Length; public DateTime Degisme; public FileStream Akis;
            public string Name => Ad;
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        static extern uint GetFinalPathNameByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, StringBuilder yol, uint boy, uint bayrak);

        static string GercekYol(FileStream fs)
        {
            var sb = new StringBuilder(1024);
            uint n = GetFinalPathNameByHandle(fs.SafeFileHandle, sb, (uint)sb.Capacity, 0);
            if (n == 0 || n >= sb.Capacity) return fs.Name;
            var y = sb.ToString();
            if (y.StartsWith(@"\\?\UNC\")) y = @"\\" + y.Substring(8);
            else if (y.StartsWith(@"\\?\")) y = y.Substring(4);
            return y;
        }

        /// <summary>Hiçbir durumda gönderilmeyen yerler: Sem'in veri klasörü (anahtar, rapor oturumu) ve rapor arşivi.</summary>
        static List<string> YasakKlasorler()
        {
            var l = new List<string> { AjanAyar.Klasor };
            try { if (Rapor.RaporArsivi.Acik) l.Add(Rapor.RaporArsivi.Kok()); } catch { }
            return l.Where(x => !string.IsNullOrEmpty(x)).Select(x => { try { return Path.GetFullPath(x).TrimEnd('\\') + "\\"; } catch { return x; } }).ToList();
        }

        /// <summary>
        /// Pencereden gelen yolları kanalın öbür ucundaki kullanıcının kimliğine bürünerek açar. Kullanıcının okuyamadığı
        /// ya da yasak klasördeki dosya varsa hiçbiri gönderilmez. Bulunamayan dosya atlanır.
        /// </summary>
        bool DosyalariAc(NamedPipeServerStream p, List<string> yollar, out List<Kaynak> kaynaklar, out string red)
        {
            var l = new List<Kaynak>(); kaynaklar = l; red = "";
            var yasak = YasakKlasorler();
            string hata = null;
            try
            {
                foreach (var y in yollar)
                {
                    FileStream fs = null; string h = null;
                    p.RunAsClient(() =>
                    {
                        try { fs = new FileStream(y, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); }
                        catch (FileNotFoundException) { }
                        catch (DirectoryNotFoundException) { }
                        catch (UnauthorizedAccessException) { h = Path.GetFileName(y) + ": bu dosyayı okuma izniniz yok"; }
                        catch (Exception e) { h = Path.GetFileName(y) + ": açılamadı (" + e.Message + ")"; }
                    });
                    if (h != null) { hata = h; break; }
                    if (fs == null) continue;
                    var gercek = GercekYol(fs);
                    if (yasak.Any(k => (gercek.TrimEnd('\\') + "\\").StartsWith(k, StringComparison.OrdinalIgnoreCase)))
                    {
                        fs.Dispose();
                        hata = Path.GetFileName(y) + ": bu klasörden dosya gönderilemez";
                        break;
                    }
                    var fi = new FileInfo(gercek);
                    l.Add(new Kaynak { Ad = Path.GetFileName(y), Yol = gercek, Length = fs.Length, Degisme = fi.Exists ? fi.LastWriteTime : DateTime.Now, Akis = fs });
                }
            }
            catch (Exception e) { hata = "Dosyalar açılamadı: " + e.Message; }
            if (hata == null) return true;
            foreach (var k in l) k.Akis.Dispose();
            l.Clear();
            red = hata;
            Gunluk.Yaz("Paylaş: gönderim reddedildi: " + hata);
            return false;
        }

        void Gonder(string hedef, List<Kaynak> fl, string metin, Action<string[]> gonder)
        {
            string ad = hedef;
            AktarimBasla();
            try
            {
                if (fl.Count == 0 && metin == "") throw new KullaniciHatasi("Gönderilecek dosya yok");
                bool mesajKaldi = false;
                if (hedef.StartsWith("sem:")) ad = SemGonder(hedef.Substring(4), fl, metin, (y) => gonder(new[] { "ILERLEME", hedef, y.ToString() }), out mesajKaldi);
                else if (hedef.StartsWith("ls:")) ad = TelefonaGonder(hedef.Substring(3), fl, metin, (y) => gonder(new[] { "ILERLEME", hedef, y.ToString() }));
                else throw new Exception("Bilinmeyen hedef");
                gonder(new[] { "BITTI", hedef, "1", fl.Count == 0 ? "Mesaj iletildi" : fl.Count + " dosya gönderildi" + (mesajKaldi ? ", mesaj gösterilemedi (oturum açık değil)" : "") });
                Gunluk.Yaz("Gönderildi: " + ad + ", " + fl.Count + " dosya");
            }
            catch (Exception e)
            {
                // Tam ayrıntı günlüğe; pencereye anlaşılır kısa metin
                Gunluk.Yaz("Gönderilemedi (" + ad + "): " + HataDetayi(e));
                gonder(new[] { "BITTI", hedef, "0", e is KullaniciHatasi ? e.Message : "Gönderilemedi: " + HataDetayi(e) });
            }
            finally { AktarimBitti(); }
        }

        /// <summary>Kullanıcıya olduğu gibi gösterilecek, açıklaması hazır hata.</summary>
        class KullaniciHatasi : Exception { public KullaniciHatasi(string m) : base(m) { } }

        static string HataDetayi(Exception e)
        {
            var l = new List<string>();
            for (var x = e; x != null && l.Count < 4; x = x.InnerException) if (!l.Contains(x.Message)) l.Add(x.Message);
            return string.Join(": ", l);
        }

        string SemGonder(string ip, List<Kaynak> fl, string metin, Action<int> ilerleme, out bool mesajKaldi)
        {
            mesajKaldi = false;
            if (Ayar.Anahtar == null) throw new Exception("Sem Ajan kurulu değil");
            var buyuk = fl.FirstOrDefault(f => f.Length > Sabitler.MaxCerceve - 2 * 1024 * 1024);
            if (buyuk != null) throw new Exception(buyuk.Name + " çok büyük (en fazla 400 MB)");
            var ad = ip;
            try { var k = Kesif.Sor(800).FirstOrDefault(x => x.Ip == ip); if (k != null) ad = k.Baslik; } catch { }
            var sor = new Mesaj("PAYLAS_SOR");
            sor["gonderen"] = Ayar.Isim; sor["yonetici"] = Ayar.Yonetici ? "1" : "0"; sor["metin"] = metin;
            sor["dosyalar"] = string.Join("\n", fl.Select(f => f.Name.Replace("|", "_") + "|" + f.Length));
            ilerleme(0);
            var c = Ag.Gonder(ip, Ayar.Anahtar, sor, 100000);
            if (!c.Tamam) throw new Exception(c["aciklama"]);
            mesajKaldi = c["mesaj"] == "0"; // eski sürüm bu alanı göndermez
            if (fl.Count == 0) return ad;
            ilerleme(1); // kabul edildi: pencere "onay bekleniyor" yerine "gönderiliyor" yazar
            long toplam = Math.Max(1, fl.Sum(f => f.Length)), giden = 0;
            try
            {
                foreach (var f in fl)
                {
                    var m = new Mesaj("PAYLAS_DOSYA"); m["oturum"] = c["oturum"]; m["ad"] = f.Name; m["degisme"] = f.Degisme.ToString("o");
                    f.Akis.Position = 0;
                    m.Veri = Ag.TamOku(f.Akis, (int)f.Length);
                    var d = Ag.Gonder(ip, Ayar.Anahtar, m, 300000);
                    m.Veri = null;
                    if (!d.Tamam) throw new Exception(d["aciklama"]);
                    giden += f.Length;
                    ilerleme((int)(giden * 100 / toplam));
                }
            }
            catch
            {
                // Karşı taraf gelen dosyalar için yine kart göstersin (eski sürüm tanımazsa önemsiz)
                try { var b = new Mesaj("PAYLAS_BITTI"); b["oturum"] = c["oturum"]; Ag.Gonder(ip, Ayar.Anahtar, b, 8000); } catch { }
                throw;
            }
            return ad;
        }

        static string Mime(string ad)
        {
            switch (Path.GetExtension(ad).ToLowerInvariant())
            {
                case ".jpg": case ".jpeg": return "image/jpeg";
                case ".png": return "image/png";
                case ".gif": return "image/gif";
                case ".pdf": return "application/pdf";
                case ".mp4": return "video/mp4";
                case ".mp3": return "audio/mpeg";
                case ".txt": return "text/plain";
                case ".docx": return "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
                case ".xlsx": return "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
                case ".pptx": return "application/vnd.openxmlformats-officedocument.presentationml.presentation";
                default: return "application/octet-stream";
            }
        }

        string TelefonaGonder(string parmak, List<Kaynak> fl, string metin, Action<int> ilerleme)
        {
            LsCihaz c; lock (cihazlar) cihazlar.TryGetValue(parmak, out c);
            if (c == null) throw new KullaniciHatasi("Telefon artık görünmüyor. Telefonda LocalSend açık mı?");
            Tazele(c);
            var taban = c.Protokol + "://" + c.Ip + ":" + c.Port + "/api/localsend/v2/";
            var files = new Dictionary<string, object>();
            var idler = new Dictionary<string, Kaynak>();
            foreach (var f in fl)
            {
                var id = Guid.NewGuid().ToString("N");
                idler[id] = f;
                files[id] = new Dictionary<string, object> { ["id"] = id, ["fileName"] = f.Name, ["size"] = f.Length, ["fileType"] = Mime(f.Name), ["sha256"] = null, ["preview"] = null };
            }
            if (metin != "")
            {
                var id = Guid.NewGuid().ToString("N");
                files[id] = new Dictionary<string, object> { ["id"] = id, ["fileName"] = id + ".txt", ["size"] = Encoding.UTF8.GetByteCount(metin), ["fileType"] = "text/plain", ["sha256"] = null, ["preview"] = metin };
            }
            ilerleme(0);
            var govde = Json.Serialize(new Dictionary<string, object> { ["info"] = GonderenBilgi(), ["files"] = files });
            int kod; string cevap;
            try { cevap = HttpIstek("POST", taban + "prepare-upload", govde, 120000, out kod); }
            catch (HttpKodHatasi e)
            {
                throw new KullaniciHatasi(e.Kod == 403 ? "Telefonda reddedildi" : e.Kod == 401 ? "Telefonda PIN açık; LocalSend ayarlarından kapatın" : e.Kod == 409 ? "Telefon başka bir aktarımla meşgul" : "Telefon hata verdi (" + e.Kod + ")");
            }
            if (kod == 204 || idler.Count == 0) return c.Ad;
            var d = Json.DeserializeObject(cevap) as Dictionary<string, object>;
            var oturum = Str(d, "sessionId");
            var jetonlar = d != null && d.ContainsKey("files") ? d["files"] as Dictionary<string, object> : null;
            if (jetonlar == null) throw new Exception("Telefon beklenmeyen cevap verdi: " + (cevap.Length > 200 ? cevap.Substring(0, 200) : cevap));
            long toplam = Math.Max(1, fl.Sum(f => f.Length)), giden = 0;
            foreach (var kv in idler)
            {
                if (!jetonlar.ContainsKey(kv.Key)) continue; // telefon bu dosyayı istemedi
                var url = taban + "upload?sessionId=" + Uri.EscapeDataString(oturum) + "&fileId=" + kv.Key + "&token=" + Uri.EscapeDataString(Str(jetonlar, kv.Key));
                long onceki = giden; int son = -1;
                var fs = kv.Value.Akis; fs.Position = 0;
                {
                    try
                    {
                        int _;
                        GuvenliHttp.Iste("POST", url, "application/octet-stream", fs, kv.Value.Length, 30 * 60 * 1000, out _, n =>
                        {
                            int y = (int)((onceki + n) * 100 / toplam);
                            if (y != son) { son = y; ilerleme(y); }
                        });
                    }
                    catch (HttpKodHatasi e) { throw new KullaniciHatasi(e.Kod == 403 ? "Telefonda aktarım iptal edildi" : "Telefon dosyayı almadı (" + e.Kod + ")"); }
                }
                giden += kv.Value.Length;
            }
            return c.Ad;
        }

        /// <summary>
        /// Gönderimden hemen önce telefonun güncel durumunu sorar: telefonda "Şifreleme" açılıp kapatıldıysa
        /// eski bilgi (http/https) yanlış kalmasın. Önce bilinen yöntem, olmazsa diğeri denenir.
        /// </summary>
        void Tazele(LsCihaz c)
        {
            Exception ilkHata = null;
            foreach (var proto in new[] { c.Protokol, c.Protokol == "https" ? "http" : "https" })
            {
                try
                {
                    var cevap = HttpIstek("POST", proto + "://" + c.Ip + ":" + c.Port + "/api/localsend/v2/register", Json.Serialize(Bilgi()), 5000);
                    var d = Json.DeserializeObject(cevap) as Dictionary<string, object>;
                    if (proto != c.Protokol) Gunluk.Yaz("Telefon " + c.Ad + ": bağlantı " + c.Protokol + " yerine " + proto + " ile kuruldu");
                    c.Protokol = proto; c.Goruldu = DateTime.Now;
                    if (d != null && Str(d, "alias") != "") c.Ad = Str(d, "alias");
                    return;
                }
                catch (HttpKodHatasi) { c.Protokol = proto; return; } // telefon cevap verdi; yöntem doğru
                catch (Exception e) { if (ilkHata == null) ilkHata = e; }
            }
            Gunluk.Yaz("Telefon " + c.Ad + " (" + c.Ip + ") cevap vermedi: " + HataDetayi(ilkHata));
            throw new KullaniciHatasi("Telefon cevap vermedi. Telefonun ekranı açık ve LocalSend açık olsun; aynı Wi-Fi'ye bağlı olduğundan emin olun.");
        }

        static string HttpIstek(string yontem, string url, string json, int zamanAsimi) { int _; return HttpIstek(yontem, url, json, zamanAsimi, out _); }

        /// <summary>LocalSend isteği: şifreli bağlantı gömülü TLS 1.3/1.2 ile (Windows 10'un kendi bileşeni TLS 1.3 bilmez).</summary>
        static string HttpIstek(string yontem, string url, string json, int zamanAsimi, out int kod)
        {
            if (json == null) return GuvenliHttp.Iste(yontem, url, null, null, 0, zamanAsimi, out kod);
            var b = Encoding.UTF8.GetBytes(json);
            using (var ms = new MemoryStream(b)) return GuvenliHttp.Iste(yontem, url, "application/json", ms, b.Length, zamanAsimi, out kod);
        }

        // ================================================================== Eski LocalSend programını kaldırma (Sem onun yerini alır)
        static void LocalSendKapat()
        {
            foreach (var ad in new[] { "localsend_app", "LocalSend", "localsend" })
                foreach (var p in Process.GetProcessesByName(ad)) try { p.Kill(); p.WaitForExit(3000); } catch { }
        }

        void LocalSendKaldir()
        {
            if (Ayar.LocalSendKaldirildi) return;
            LocalSendKapat();
            int bulunan = 0;
            var anahtarlar = new List<RegistryKey>();
            var kullaniciAnahtari = new HashSet<RegistryKey>();
            foreach (var gorunum in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                try { anahtarlar.Add(RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, gorunum).OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")); } catch { }
            try
            {
                foreach (var sid in Registry.Users.GetSubKeyNames().Where(x => x.StartsWith("S-1-5-21-") && !x.EndsWith("_Classes")))
                    try { var u = Registry.Users.OpenSubKey(sid + @"\Software\Microsoft\Windows\CurrentVersion\Uninstall"); if (u != null) { anahtarlar.Add(u); kullaniciAnahtari.Add(u); } } catch { }
            }
            catch { }
            foreach (var kok in anahtarlar.Where(x => x != null))
            {
                foreach (var alt in kok.GetSubKeyNames())
                {
                    try
                    {
                        using (var k = kok.OpenSubKey(alt))
                        {
                            var ad = k?.GetValue("DisplayName") as string ?? "";
                            if (ad.IndexOf("LocalSend", StringComparison.OrdinalIgnoreCase) < 0) continue;
                            var kaldir = (k.GetValue("QuietUninstallString") as string) ?? (k.GetValue("UninstallString") as string) ?? "";
                            if (kaldir == "") continue;
                            bulunan++;
                            string exe, arg;
                            KomutAyir(kaldir, out exe, out arg);
                            if (exe.EndsWith("msiexec.exe", StringComparison.OrdinalIgnoreCase)) arg = arg.Replace("/I", "/X").Replace("/i", "/x") + " /qn /norestart";
                            else if (!arg.ToUpperInvariant().Contains("SILENT")) arg += " /VERYSILENT /SUPPRESSMSGBOXES /NORESTART";
                            // Kullanıcının kendi kaydındaki komut kullanıcı tarafından yazılabilir: SYSTEM olarak değil, oturumdaki kullanıcı olarak çalışır
                            if (kullaniciAnahtari.Contains(kok)) { if (!Yerel.KullanicidaBaslat(exe, arg)) Gunluk.Yaz("LocalSend kullanıcıya kurulu, oturum açılınca kaldırılacak"); continue; }
                            using (var p = Process.Start(new ProcessStartInfo(exe, arg) { UseShellExecute = false, CreateNoWindow = true })) p.WaitForExit(120000);
                        }
                    }
                    catch (Exception e) { Gunluk.Yaz("LocalSend kaldırma: " + e.Message); }
                }
                kok.Dispose();
            }
            // Microsoft Store sürümü
            try
            {
                using (var p = Process.Start(new ProcessStartInfo("powershell.exe",
                    "-NoProfile -ExecutionPolicy Bypass -Command \"Get-AppxPackage -AllUsers *localsend* | Remove-AppxPackage -AllUsers -ErrorAction SilentlyContinue\"")
                    { UseShellExecute = false, CreateNoWindow = true })) p.WaitForExit(120000);
            }
            catch { }
            LocalSendKapat();
            servis.AyarDegistir(a => a.LocalSendKaldirildi = true);
            Gunluk.Yaz(bulunan > 0 ? "Eski LocalSend programı kaldırıldı (yerini Sem aldı)" : "LocalSend kontrolü tamam");
        }

        static void KomutAyir(string s, out string exe, out string arg)
        {
            s = s.Trim();
            if (s.StartsWith("\"")) { int i = s.IndexOf('"', 1); if (i < 0) { exe = s.Trim('"'); arg = ""; return; } exe = s.Substring(1, i - 1); arg = s.Substring(i + 1).Trim(); return; }
            int e = s.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (e > 0) { exe = s.Substring(0, e + 4); arg = s.Substring(e + 4).Trim(); return; }
            exe = s; arg = "";
        }
    }
}
