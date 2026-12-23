using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

namespace Sem.Ajan
{
    /// <summary>C:\ProgramData\Sem\ajan.ini içinde tutulan ayarlar.</summary>
    public class AjanAyar
    {
        public static readonly string Klasor = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Sem");
        public static string Dosya => Path.Combine(Klasor, "ajan.ini");
        /// <summary>Kullanıcıların okuyabildiği tek alt klasör (duvar kâğıdı, kilit ekranı resmi). Gizli bir şey konmaz.</summary>
        public static string OrtakKlasor => Path.Combine(Klasor, "ortak");
        public static string DuvarKagidi => Path.Combine(OrtakKlasor, "duvar.png");
        public static string OkunanDosya => Path.Combine(Klasor, "okunan.txt");
        public static readonly string KurulumKlasoru = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Sem");
        public static string KurulumExe => Path.Combine(KurulumKlasoru, "Sem.exe");

        // Gün adları: DayOfWeek sırasıyla (Pazar=0)
        public static readonly string[] GunKod = { "paz", "pzt", "sal", "car", "per", "cum", "cmt" };
        public static readonly string[] GunAd = { "Pazar", "Pazartesi", "Salı", "Çarşamba", "Perşembe", "Cuma", "Cumartesi" };

        public byte[] Anahtar;
        public string[] Kapanma = { "18:00", "18:00", "18:00", "18:00", "18:00", "18:00", "17:00" };
        public int UyariDk = 5;
        public int ErteleDk = 15;
        public int ErteleHak = 2;
        public string BugunKapatmaTarihi = ""; // yyyy-MM-dd: o gün otomatik kapanma yapılmaz
        public bool DuvarKoru = true;
        public string DuvarKip = "";        // "" = gönderilen resim, "kurumsal", "otomatik" (mevsim + özel günler)
        public string DuvarTon = "";       // "" açık, "koyu", "otomatik" (Windows temasına göre)
        public bool DuvarOda = true;        // tasarımda bilgisayarın adı görünsün
        public bool DuvarKilit = true;      // kilit ekranına da uygula
        public bool OtomatikKapanma = true; // yönetici bilgisayarında kapalı
        public bool OtoGuncelle = true;     // GitHub'dan doğrulanmış yeni sürümü kendisi kursun

        // Sabah açılma: bu bilgisayar açıksa, belirtilen saatte listedeki bilgisayarlara açma sinyali gönderir.
        public string SabahSaat = "";       // "08:30"; boşsa kapalı
        public string SabahGunler = "2,3,4,5,6"; // DayOfWeek (0 = Pazar)
        public string SabahSaatler = "";    // gün gün saat: "2=08:30,3=08:30"; boşsa SabahSaat her açık gün
        public string SabahMacler = "";     // "AA-BB-..;CC-DD-.."
        public bool SabahAcilis;            // yönetici bilgisayarı: günün ilk açılışında listedekilere açma sinyali
        public string SabahAcilisTarih = ""; // o gün gönderildi mi (yyyy-MM-dd)
        public bool WolHazir;               // ağ kartının uyandırma ayarı açıldı mı
        public bool MesajYanit = true;      // gelen yazı mesajına bildirimden yanıt verilebilsin
        public bool AltQ;                   // sol Alt + Q öndeki programı kapatır (panelden bilgisayar bilgisayar)
        public bool TusGosterge = true;     // Caps Lock / Num Lock basınca ekranda gösterge
        public bool KlasikMenu = true;      // Windows 11'de klasik (tam) sağ tık menüsü

        // Paylaşım (1.4)
        public bool Yonetici;               // kurulumda "Yönetici bilgisayarı" seçildi mi
        public string GorunenAd = "", Grup = "", Simge = "", GrupAd = ""; // yönetim ekranında verilen ad (paylaşımda görünür)
        public bool Paylasim = true;        // bilgisayarlar arası ve telefon paylaşımı
        public bool Telefon = true;         // LocalSend ile telefonlardan dosya kabul et
        public bool EkranIzni = true;       // yönetici ekranı görebilir / uzaktan kontrol edebilir
        public string Parmakizi = "";       // LocalSend cihaz kimliği
        public string YaziciIzinli = "";    // "her zaman izin ver" denen telefonlar (parmak izi;...)
        public bool LocalSendKaldirildi;

        // Yazıcıyı sabitle (1.5.3)
        public bool YaziciKilit;            // yalnız Canon (+ PDF; yöneticide USB yazıcılar da) kalsın
        public string YaziciIp = "192.168.1.50";
        public bool YaziciIlke;             // yazıcı ekleme engelleri uygulandı mı (kaldırırken geri almak için)

        // Kapanma durumu: hizmet yeniden başlasa da (güncelleme) kaybolmasın
        public string ElleHedef = "";       // yönetici kapatması/yeniden başlatması: "o" biçiminde zaman; boşsa yok
        public bool ElleYeniden;
        public string ToplantiBitis = "";   // toplantı/etkinlik modu bitişi ("o" biçimi); boşsa kapalı
        public string BakimSonuc = "";      // son akşam bakımının özeti (zaman|metin)
        public string ErteleTarih = "";     // erteleme bilgisinin günü (yyyy-MM-dd)
        public int ErteleSayisi, ToplamErteleDk;
        public string Isim => GorunenAd != "" ? GorunenAd : Environment.MachineName;

        public static AjanAyar Oku()
        {
            var a = new AjanAyar();
            if (Ortak.Yalitim.Etkin || !File.Exists(Dosya)) return a;
            var d = new Dictionary<string, string>();
            foreach (var s in File.ReadAllLines(Dosya, Encoding.UTF8))
            {
                int i = s.IndexOf('=');
                if (i > 0) d[s.Substring(0, i).Trim()] = s.Substring(i + 1).Trim();
            }
            string v;
            if (d.TryGetValue("anahtar", out v) && v != "") a.Anahtar = Convert.FromBase64String(v);
            for (int g = 0; g < 7; g++) if (d.TryGetValue("kapanma_" + GunKod[g], out v)) a.Kapanma[g] = v;
            if (d.TryGetValue("uyari_dk", out v)) int.TryParse(v, out a.UyariDk);
            if (d.TryGetValue("ertele_dk", out v)) int.TryParse(v, out a.ErteleDk);
            if (d.TryGetValue("ertele_hak", out v)) int.TryParse(v, out a.ErteleHak);
            if (d.TryGetValue("bugun_kapatma", out v)) a.BugunKapatmaTarihi = v;
            if (d.TryGetValue("duvar_koru", out v)) a.DuvarKoru = v != "0";
            if (d.TryGetValue("duvar_kip", out v)) a.DuvarKip = v;
            if (d.TryGetValue("duvar_oda", out v)) a.DuvarOda = v != "0";
            if (d.TryGetValue("duvar_ton", out v)) a.DuvarTon = v;
            if (d.TryGetValue("duvar_kilit", out v)) a.DuvarKilit = v != "0";
            if (d.TryGetValue("otomatik_kapanma", out v)) a.OtomatikKapanma = v != "0";
            if (d.TryGetValue("oto_guncelle", out v)) a.OtoGuncelle = v != "0";
            if (d.TryGetValue("sabah_saat", out v)) a.SabahSaat = v;
            if (d.TryGetValue("sabah_gunler", out v)) a.SabahGunler = v;
            if (d.TryGetValue("sabah_saatler", out v)) a.SabahSaatler = v;
            if (d.TryGetValue("sabah_macler", out v)) a.SabahMacler = v;
            if (d.TryGetValue("sabah_acilis", out v)) a.SabahAcilis = v == "1";
            if (d.TryGetValue("sabah_acilis_tarih", out v)) a.SabahAcilisTarih = v;
            if (d.TryGetValue("wol_hazir2", out v)) a.WolHazir = v == "1"; // 1.5.3: uyandırma izni de eklendi, eskiler bir kez yeniden hazırlanır
            if (d.TryGetValue("yonetici", out v)) a.Yonetici = v == "1"; else a.Yonetici = !a.OtomatikKapanma;
            if (d.TryGetValue("gorunen_ad", out v)) a.GorunenAd = v;
            if (d.TryGetValue("grup", out v)) a.Grup = v;
            if (d.TryGetValue("grup_ad", out v)) a.GrupAd = v;
            if (d.TryGetValue("simge", out v)) a.Simge = v;
            if (d.TryGetValue("paylasim", out v)) a.Paylasim = v != "0";
            if (d.TryGetValue("mesaj_yanit", out v)) a.MesajYanit = v != "0";
            if (d.TryGetValue("tus_gosterge", out v)) a.TusGosterge = v != "0";
            if (d.TryGetValue("alt_q", out v)) a.AltQ = v == "1";
            if (d.TryGetValue("klasik_menu", out v)) a.KlasikMenu = v != "0";
            if (d.TryGetValue("telefon", out v)) a.Telefon = v != "0";
            if (d.TryGetValue("ekran_izni", out v)) a.EkranIzni = v != "0";
            if (d.TryGetValue("parmakizi", out v)) a.Parmakizi = v;
            if (d.TryGetValue("yazici_izinli", out v)) a.YaziciIzinli = v;
            if (d.TryGetValue("localsend_kaldirildi", out v)) a.LocalSendKaldirildi = v == "1";
            if (d.TryGetValue("yazici_kilit", out v)) a.YaziciKilit = v == "1";
            if (d.TryGetValue("yazici_ip", out v) && v != "") a.YaziciIp = v;
            if (d.TryGetValue("yazici_ilke", out v)) a.YaziciIlke = v == "1";
            if (d.TryGetValue("elle_hedef", out v)) a.ElleHedef = v;
            if (d.TryGetValue("elle_yeniden", out v)) a.ElleYeniden = v == "1";
            if (d.TryGetValue("ertele_tarih", out v)) a.ErteleTarih = v;
            if (d.TryGetValue("toplanti_bitis", out v)) a.ToplantiBitis = v;
            if (d.TryGetValue("bakim_sonuc", out v)) a.BakimSonuc = v;
            if (d.TryGetValue("ertele_sayisi", out v)) int.TryParse(v, out a.ErteleSayisi);
            if (d.TryGetValue("ertele_toplam", out v)) int.TryParse(v, out a.ToplamErteleDk);
            return a;
        }

        public void Yaz()
        {
            Directory.CreateDirectory(Klasor);
            var sb = new StringBuilder();
            sb.AppendLine("anahtar=" + (Anahtar == null ? "" : Convert.ToBase64String(Anahtar)));
            for (int g = 0; g < 7; g++) sb.AppendLine("kapanma_" + GunKod[g] + "=" + Kapanma[g]);
            sb.AppendLine("uyari_dk=" + UyariDk);
            sb.AppendLine("ertele_dk=" + ErteleDk);
            sb.AppendLine("ertele_hak=" + ErteleHak);
            sb.AppendLine("bugun_kapatma=" + BugunKapatmaTarihi);
            sb.AppendLine("duvar_koru=" + (DuvarKoru ? "1" : "0"));
            sb.AppendLine("duvar_kip=" + DuvarKip);
            sb.AppendLine("duvar_oda=" + (DuvarOda ? "1" : "0"));
            sb.AppendLine("duvar_ton=" + DuvarTon);
            sb.AppendLine("duvar_kilit=" + (DuvarKilit ? "1" : "0"));
            sb.AppendLine("otomatik_kapanma=" + (OtomatikKapanma ? "1" : "0"));
            sb.AppendLine("oto_guncelle=" + (OtoGuncelle ? "1" : "0"));
            sb.AppendLine("sabah_saat=" + SabahSaat);
            sb.AppendLine("sabah_gunler=" + SabahGunler);
            sb.AppendLine("sabah_saatler=" + SabahSaatler);
            sb.AppendLine("sabah_macler=" + SabahMacler);
            sb.AppendLine("sabah_acilis=" + (SabahAcilis ? "1" : "0"));
            sb.AppendLine("sabah_acilis_tarih=" + SabahAcilisTarih);
            sb.AppendLine("wol_hazir2=" + (WolHazir ? "1" : "0"));
            sb.AppendLine("yonetici=" + (Yonetici ? "1" : "0"));
            sb.AppendLine("gorunen_ad=" + Tek(GorunenAd));
            sb.AppendLine("grup=" + Tek(Grup));
            sb.AppendLine("grup_ad=" + Tek(GrupAd));
            sb.AppendLine("simge=" + Tek(Simge));
            sb.AppendLine("paylasim=" + (Paylasim ? "1" : "0"));
            sb.AppendLine("mesaj_yanit=" + (MesajYanit ? "1" : "0"));
            sb.AppendLine("tus_gosterge=" + (TusGosterge ? "1" : "0"));
            sb.AppendLine("alt_q=" + (AltQ ? "1" : "0"));
            sb.AppendLine("klasik_menu=" + (KlasikMenu ? "1" : "0"));
            sb.AppendLine("telefon=" + (Telefon ? "1" : "0"));
            sb.AppendLine("ekran_izni=" + (EkranIzni ? "1" : "0"));
            sb.AppendLine("yazici_kilit=" + (YaziciKilit ? "1" : "0"));
            sb.AppendLine("yazici_ip=" + Tek(YaziciIp));
            sb.AppendLine("yazici_ilke=" + (YaziciIlke ? "1" : "0"));
            sb.AppendLine("parmakizi=" + Parmakizi);
            sb.AppendLine("yazici_izinli=" + YaziciIzinli);
            sb.AppendLine("localsend_kaldirildi=" + (LocalSendKaldirildi ? "1" : "0"));
            sb.AppendLine("elle_hedef=" + ElleHedef);
            sb.AppendLine("elle_yeniden=" + (ElleYeniden ? "1" : "0"));
            sb.AppendLine("ertele_tarih=" + ErteleTarih);
            sb.AppendLine("toplanti_bitis=" + ToplantiBitis);
            sb.AppendLine("bakim_sonuc=" + Tek(BakimSonuc));
            sb.AppendLine("ertele_sayisi=" + ErteleSayisi);
            sb.AppendLine("ertele_toplam=" + ToplamErteleDk);
            var tmp = Dosya + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
            if (File.Exists(Dosya)) File.Replace(tmp, Dosya, null); else File.Move(tmp, Dosya);
        }

        /// <summary>
        /// ProgramData\Sem'e yalnız SYSTEM ve Yöneticiler erişir (ajan.ini'deki anahtar, hizmetin çalıştırdığı betikler).
        /// Kullanıcılar yalnız "ortak" alt klasörünü okuyabilir. Dosya sahipliği yazma izni vermesin diye OWNER RIGHTS kısıtlanır.
        /// Değişiklik yapıldıysa true döner.
        /// </summary>
        public static bool KlasoruKoru()
        {
            Directory.CreateDirectory(Klasor);
            Directory.CreateDirectory(OrtakKlasor);
            bool degisti = false;
            var di = new DirectoryInfo(Klasor);
            var mevcut = di.GetAccessControl();
            var sistem = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            var yoneticiler = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            var sahip = new SecurityIdentifier("S-1-3-4"); // OWNER RIGHTS
            var kurallar = mevcut.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().ToList();
            bool dogru = mevcut.AreAccessRulesProtected
                && kurallar.All(r => r.IdentityReference.Equals(sistem) || r.IdentityReference.Equals(yoneticiler) || r.IdentityReference.Equals(sahip))
                && kurallar.Any(r => r.IdentityReference.Equals(sahip));
            if (!dogru)
            {
                var acl = new DirectorySecurity();
                acl.SetAccessRuleProtection(true, false);
                const InheritanceFlags miras = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
                acl.AddAccessRule(new FileSystemAccessRule(sistem, FileSystemRights.FullControl, miras, PropagationFlags.None, AccessControlType.Allow));
                acl.AddAccessRule(new FileSystemAccessRule(yoneticiler, FileSystemRights.FullControl, miras, PropagationFlags.None, AccessControlType.Allow));
                acl.AddAccessRule(new FileSystemAccessRule(sahip, FileSystemRights.ReadPermissions, miras, PropagationFlags.None, AccessControlType.Allow));
                di.SetAccessControl(acl);
                degisti = true;
            }
            // ortak: kullanıcılar okur, yazamaz
            var od = new DirectoryInfo(OrtakKlasor);
            var oacl = od.GetAccessControl();
            var kullanicilar = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
            bool okur = oacl.GetAccessRules(true, false, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
                .Any(r => r.IdentityReference.Equals(kullanicilar) && r.AccessControlType == AccessControlType.Allow);
            if (!okur)
            {
                oacl.AddAccessRule(new FileSystemAccessRule(kullanicilar, FileSystemRights.ReadAndExecute, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
                od.SetAccessControl(oacl);
                degisti = true;
            }
            // Eski yerdeki duvar kâğıdı ortak klasöre taşınır
            var eskiDuvar = Path.Combine(Klasor, "duvar.png");
            if (File.Exists(eskiDuvar))
            {
                try { if (!File.Exists(DuvarKagidi)) File.Copy(eskiDuvar, DuvarKagidi); File.Delete(eskiDuvar); } catch { }
            }
            return degisti;
        }

        // ---------------------------------------------------------------- Yönetim paneli anahtarı
        // Panel kullanıcı oturumunda çalışır ve ajan.ini'yi okuyamaz. Şifre bir kez doğru girilince anahtar
        // bu kullanıcının hesabına bağlı olarak (DPAPI) %LocalAppData%\Sem içinde saklanır.
        static string PanelAnahtarDosya => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sem", "panel.anahtar");
        static readonly byte[] PanelEk = Encoding.UTF8.GetBytes("Sem-Panel-Anahtar-v1");

        /// <summary>Panelin kullanacağı anahtar: ajan.ini okunabiliyorsa oradan, yoksa kullanıcının sakladığı kopyadan; yoksa null.</summary>
        public static byte[] PanelAnahtari()
        {
            try { var a = Oku(); if (a.Anahtar != null) return a.Anahtar; } catch { }
            try { if (File.Exists(PanelAnahtarDosya)) return Dpapi(File.ReadAllBytes(PanelAnahtarDosya), false); } catch { }
            return null;
        }

        public static void PanelAnahtariSakla(byte[] anahtar)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(PanelAnahtarDosya));
                File.WriteAllBytes(PanelAnahtarDosya, Dpapi(anahtar, true));
            }
            catch { }
        }

        // panel.anahtar tepsi durum sorgularında da kullanılır. İsteğe bağlı giriş kaydı ayrıdır.
        static string SifreDosya => Path.ChangeExtension(PanelAnahtarDosya, "sifre");
        static readonly byte[] SifreEk = Encoding.UTF8.GetBytes("Sem-Panel-Sifre-v1");

        internal static bool YonetimBilgisayari()
        {
            try
            {
                var a = Oku();
                if (a.Anahtar != null) return a.Yonetici;
            }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
            catch (FormatException) { return false; }
            // ajan.ini normal kullanıcıya kapalıdır. Kurulum bu kısayolu yalnız yöneticiye ekler.
            return File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), "Sem Ajan.lnk"));
        }

        internal static bool SifreKayitli => File.Exists(SifreDosya);

        internal static string HatirlananSifre()
        {
            var acik = Dpapi(File.ReadAllBytes(SifreDosya), false, SifreEk);
            try { return Encoding.UTF8.GetString(acik); }
            finally { Array.Clear(acik, 0, acik.Length); }
        }

        internal static void SifreHatirla(string sifre)
        {
            var acik = Encoding.UTF8.GetBytes(sifre);
            try
            {
                var kapali = Dpapi(acik, true, SifreEk);
                Directory.CreateDirectory(Path.GetDirectoryName(SifreDosya));
                File.WriteAllBytes(SifreDosya, kapali);
            }
            finally { Array.Clear(acik, 0, acik.Length); }
        }

        internal static bool SifreyiUnut()
        {
            try { File.Delete(SifreDosya); return true; }
            catch (DirectoryNotFoundException) { return true; }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct VeriBlogu { public int Boy; public IntPtr Veri; }
        [System.Runtime.InteropServices.DllImport("crypt32.dll", SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern bool CryptProtectData(ref VeriBlogu giris, string ad, ref VeriBlogu ek, IntPtr r, IntPtr p, int bayrak, ref VeriBlogu cikis);
        [System.Runtime.InteropServices.DllImport("crypt32.dll", SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern bool CryptUnprotectData(ref VeriBlogu giris, IntPtr ad, ref VeriBlogu ek, IntPtr r, IntPtr p, int bayrak, ref VeriBlogu cikis);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);

        /// <summary>Windows veri koruması (DPAPI, geçerli kullanıcı): yalnız bu kullanıcı hesabı açabilir.</summary>
        internal static byte[] Dpapi(byte[] veri, bool kilitle, byte[] ek = null)
        {
            ek = ek ?? PanelEk;
            var h1 = System.Runtime.InteropServices.GCHandle.Alloc(veri, System.Runtime.InteropServices.GCHandleType.Pinned);
            var h2 = System.Runtime.InteropServices.GCHandle.Alloc(ek, System.Runtime.InteropServices.GCHandleType.Pinned);
            try
            {
                var g = new VeriBlogu { Boy = veri.Length, Veri = h1.AddrOfPinnedObject() };
                var e = new VeriBlogu { Boy = ek.Length, Veri = h2.AddrOfPinnedObject() };
                var c = new VeriBlogu();
                const int UI_YOK = 1;
                bool ok = kilitle ? CryptProtectData(ref g, "Sem", ref e, IntPtr.Zero, IntPtr.Zero, UI_YOK, ref c)
                                  : CryptUnprotectData(ref g, IntPtr.Zero, ref e, IntPtr.Zero, IntPtr.Zero, UI_YOK, ref c);
                if (!ok) throw new CryptographicException("Veri koruması başarısız");
                try { var b = new byte[c.Boy]; System.Runtime.InteropServices.Marshal.Copy(c.Veri, b, 0, c.Boy); return b; }
                finally { LocalFree(c.Veri); }
            }
            finally { h1.Free(); h2.Free(); }
        }

        static string Tek(string s) => (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim();

        /// <summary>"18:00" → bugünün o saati; boş ya da "yok" → null (o gün otomatik kapanma yok).</summary>
        public DateTime? BugunkuKapanma(DateTime simdi)
        {
            if (!OtomatikKapanma) return null;
            var s = Kapanma[(int)simdi.DayOfWeek];
            TimeSpan t;
            if (string.IsNullOrWhiteSpace(s) || !TimeSpan.TryParse(s, out t)) return null;
            return simdi.Date + t;
        }
    }
}
