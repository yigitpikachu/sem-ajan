using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Sem.Ajan;
using Sem.Ortak;

namespace Sem.Rapor
{
    public class OgrenciDosyasi { public string Zaman = ""; public List<Ogrenci> Ogrenciler = new List<Ogrenci>(); }

    /// <summary>Panelden ve Raporlar pencerelerinden gelen komutlar; yetki, öğrenci listesi, erişim kaydı, bakım işleri.</summary>
    public static partial class RaporArsivi
    {
        // ================================================================== Komutlar
        /// <summary>
        /// Rapor komutu. kimden: isteği gönderen bilgisayarın IP adresi ("" = bu bilgisayarın kendi hizmeti / penceresi).
        /// Yetki gönderenin gerçek adresinden bulunur (mesajdaki "pc" alanına bakılmaz): yönetim paneli tam yetkili,
        /// diğerleri panelde verilen izin kadar. Yönetim komutları yalnız panelden; taşıma ve yedek komutları yalnız ilgili bilgisayardan.
        /// </summary>
        public static Mesaj Isle(Mesaj m, string kimden)
        {
            Yukle();
            var (pc, yonetici) = Kim(kimden);
            // Raporlar penceresinin isteği: gönderen bilgisayarın Sem hizmeti adını okul anahtarıyla imzalı mesaja kendisi yazar
            // (kullanıcı değiştiremez). Şifresiz ağ keşfindeki ad taklit edilebildiği için pencere isteklerinde o kullanılır.
            if (m["pencere"] == "1" && kimden != "") { var mpc = (m["pc"] ?? "").Trim(); if (mpc != "") { pc = mpc; yonetici = false; } }
            if (m["yedekten"] == "1") return YedektenOku(m, pc, yonetici);
            // Yönetim paneli: kurulumda "Yönetici bilgisayarı" seçilen bilgisayar ya da arşivi kuran panel (PanelAd).
            // Arşiv kurulmamışken ilk kurulum komutunu gönderen panel olarak kaydedilir (yönetici işaretli bilgisayar yoksa).
            bool kurulumKomutu = Array.IndexOf(new[] { "RAPOR_KISAYOL", "RAPOR_IZINLER", "RAPOR_GIRIS", "RAPOR_GRUPLAR", "RAPOR_GRUP", "RAPOR_YEDEK_VAR", "RAPOR_TASI_BASLA", "RAPOR_YEDEK", "RAPOR_DEVAM" }, m.Komut) >= 0;
            bool panel = m["pencere"] != "1" && pc != "" && (yonetici || pc.Equals(ayar.PanelAd ?? "", StringComparison.OrdinalIgnoreCase)
                                                            || (string.IsNullOrEmpty(ayar.PanelAd) && !ayar.Acik && kurulumKomutu));
            if (panel && string.IsNullOrEmpty(ayar.PanelAd) && kurulumKomutu) { ayar.PanelAd = pc; AyarKaydet(); }
            string yetki = panel ? "tam" : Yetki(pc);
            string kullanici = (m["kullanici"] ?? "").Replace("|", " ");
            string kim = pc != "" ? pc : (kimden != "" ? kimden : "?");
            const string PanelYok = "Bu işlem yalnız yönetim panelinden yapılabilir.";

            switch (m.Komut)
            {
                // ---- Görüntüleme (izinli bilgisayarlar)
                case "RAPOR_DURUM": return Izinli(yetki, false) ?? Durum(yetki);
                case "RAPOR_DOSYA":
                    {
                        // "Görüntüle" izni yalnız arşivdeki raporları açar (kontrol bekleyen / atlanan dosyalar "Yönet" ister)
                        RaporKayit k; lock (kilit) k = dizin.FirstOrDefault(x => x.Id == m["id"]);
                        bool arsivde = k != null && (k.Durum == "guncel" || k.Durum == "eski");
                        return Izinli(yetki, !arsivde) ?? DosyaVer(m["id"], kim, kullanici, m["amac"]);
                    }
                case "RAPOR_OZET": return Izinli(yetki, false) ?? Ozet(yetki);
                case "RAPOR_FOTO": return Izinli(yetki, false) ?? FotoVer(m["ids"]);
                // ---- Yönetme ("Yönet" izni)
                case "RAPOR_VELI": return Izinli(yetki, true) ?? VeliVer(m["tc"] ?? "", m["ad"] ?? "");
                case "RAPOR_OLAYLAR": return Izinli(yetki, false) ?? Olaylar(m["adet"]);
                case "RAPOR_VELI_EKSIK": return Izinli(yetki, true) ?? VeliEksik();
                case "RAPOR_VELI_YAZ": return Izinli(yetki, true) ?? Kaydet(VeliYaz(m["tc"] ?? "", m["ad"] ?? "", m["veli"], m["tel"], m["adres"]), kim, kullanici, "veli bilgisini düzeltti", m["ad"]);
                case "RAPOR_ICE_AKTAR": return Izinli(yetki, true) ?? IceAktar(m);
                case "RAPOR_KARAR": return Izinli(yetki, true) ?? Kaydet(Karar(m), kim, kullanici, "kontrol / düzeltme", m["islem"] + " " + m["ad"]);
                case "RAPOR_KALDIR": return Izinli(yetki, true) ?? Kaydet(Kaldir(m["id"]), kim, kullanici, "arşivden kaldırdı", m["id"]);
                case "RAPOR_SIMDI": return Izinli(yetki, true) ?? Uyandir();
                case "RAPOR_ATLANAN": return Izinli(yetki, true) ?? Kaydet(Atlanan(m["id"], m["islem"]), kim, kullanici, "atlananlar: " + m["islem"], m["id"]);
                // ---- Yalnız yönetim paneli
                case "RAPOR_IZINLER": if (!panel) return Mesaj.Hata(PanelYok); ayar.Izinler = m["izinler"]; AyarKaydet(); yedekIste = true; uyandir.Set(); return Mesaj.Basari(); // yedek de hemen öğrensin
                case "RAPOR_GIRIS": return !panel ? Mesaj.Hata(PanelYok) : Giris(m);
                case "RAPOR_GRUPLAR": return !panel ? Mesaj.Hata(PanelYok) : Gruplar();
                case "RAPOR_GRUP": if (!panel) return Mesaj.Hata(PanelYok); ayar.PanelAd = pc; return GrupSec(m);
                case "RAPOR_KAPAT": return !panel ? Mesaj.Hata(PanelYok) : Kapat(m["cikis"] == "1");
                // Rapor bilgisayarının kendisi izinli bilgisayarlara kısayolu dağıtır: hedef yalnız gönderenin kendi adresi olabilir
                // (bir bilgisayar başkasını yalnız kendine yönlendirebilir); panelden gelen kısayol isteği ulaşmasa da kısayol gelir.
                case "RAPOR_KISAYOL_HOST":
                    {
                        if (kimden == "" || pc == "" || m["pencere"] == "1") return Mesaj.Hata("Gönderen bilinmiyor");
                        var sev = m["seviye"];
                        if (sev != "gor" && sev != "yonet") return Mesaj.Hata("Geçersiz izin");
                        if (m.Alan.ContainsKey("yedek")) YedekAdiKaydet(m["yedek"]);
                        var hedef = kimden + "|" + pc + "|" + sev;
                        if (KisayolHedef() == hedef) return Mesaj.Basari();
                        try { Kisayol(hedef); } catch (Exception e) { return Mesaj.Hata(e.Message); }
                        Gunluk("Raporlar kısayolu rapor bilgisayarından geldi: " + hedef);
                        return Mesaj.Basari();
                    }
                case "RAPOR_KISAYOL":
                    if (!panel) { Gunluk("Kısayol isteği reddedildi: gönderen " + kim + ", kayıtlı panel " + (ayar.PanelAd ?? "")); return Mesaj.Hata(PanelYok); }
                    try { Kisayol(m["hedef"]); } catch (Exception e) { return Mesaj.Hata(e.Message); }
                    return Mesaj.Basari();
                case "RAPOR_YEDEK":
                    {
                        if (!panel) return Mesaj.Hata(PanelYok);
                        var p = m["hedef"].Split('|');
                        string eskiIp = ayar.YedekIp, eskiAd = ayar.YedekAd ?? "";
                        ayar.YedekIp = p.Length == 2 ? p[0] : ""; ayar.YedekAd = p.Length == 2 ? p[1] : "";
                        // Eski yedek bayat listeyi ve izinleri sunmasın (kopyası silinmez)
                        if (eskiAd != "" && !eskiAd.Equals(ayar.YedekAd, StringComparison.OrdinalIgnoreCase))
                            ThreadPool.QueueUserWorkItem(_ => { try { Ag.Gonder(eskiIp, AjanAyar.Oku().Anahtar, new Mesaj("RAPOR_YEDEK_BIRAK"), 8000); } catch (Exception e) { Gunluk("Eski yedeğe bildirilemedi: " + e.Message); } });
                        if (ayar.YedekAd == "") { ayar.SonYedek = ""; yedekHata = ""; }
                        AyarKaydet(); yedekIste = true; uyandir.Set();
                        return Mesaj.Basari();
                    }
                case "RAPOR_YEDEK_VAR": { if (!panel) return Mesaj.Hata(PanelYok); var r = Mesaj.Basari(); r["var"] = File.Exists(Path.Combine(YedekKopya, "dizin.json")) ? "1" : "0"; r["zaman"] = YedekZamani(); return r; }
                case "RAPOR_TASI_IZIN":
                    if (!panel) return Mesaj.Hata(PanelYok);
                    tasima = m["hedef"]; tasimaBitis = DateTime.Now.AddHours(1);
                    return Mesaj.Basari();
                case "RAPOR_TASI_BASLA": return !panel ? Mesaj.Hata(PanelYok) : TasiBasla(m["kaynak"]);
                case "RAPOR_DEVAM": return !panel ? Mesaj.Hata(PanelYok) : Kaydet(Devam(m["kaynak"]), kim, kullanici, "eski arşive geri döndü", m["kaynak"]);
                case "RAPOR_LISTE": return Izinli(yetki, true) ?? Kaydet(ListeYukle(m.Veri != null && m.Veri.Length > 0 ? Encoding.UTF8.GetString(m.Veri) : m["metin"]), kim, kullanici, "öğrenci listesini güncelledi", "");
                case "RAPOR_ERISIM": return !panel ? Mesaj.Hata(PanelYok) : ErisimListe();
                case "RAPOR_DENETLE": if (!panel) return Mesaj.Hata(PanelYok); denetimIste = true; uyandir.Set(); return Mesaj.Basari();
                case "RAPOR_ONAR": return !panel ? Mesaj.Hata(PanelYok) : Kaydet(Onar(m["id"]), kim, kullanici, "yedekten geri yükledi", m["id"] == "" ? "bütün sorunlu dosyalar" : m["id"]);
                // ---- Taşıma: yalnız panelin izin verdiği yeni bilgisayardan, taşıma sırasında
                case "RAPOR_TASI_LISTE": return TasimaHedefi(pc) ? TasiListe() : Mesaj.Hata("Taşıma başlatılmadı (panelden başlatılmalı).");
                case "RAPOR_TASI_AL": return TasimaHedefi(pc) ? TasiAl(m["yol"]) : Mesaj.Hata("Taşıma başlatılmadı (panelden başlatılmalı).");
                case "RAPOR_BIRAK": return panel || TasimaHedefi(pc) ? Birak(m["kenara"] == "1") : Mesaj.Hata(PanelYok);
                case "RAPOR_SAHIPLIK": { if (m["pencere"] == "1" || pc == "") return Mesaj.Hata("Yetki yok"); int s; int.TryParse(m["sahiplik"], out s); SahiplikGordu(s, pc); return Mesaj.Basari(); }
                // ---- Yedek bilgisayarı: yalnız yedeğini tuttuğu rapor bilgisayarından
                case "RAPOR_YEDEK_LISTE": return m["pencere"] == "1" ? Mesaj.Hata("Yetki yok") : YedekListe(pc, m["sahiplik"]);
                case "RAPOR_YEDEK_YAZ": return !YedekKaynagi(pc, m) ? Mesaj.Hata("Bu bilgisayar başka bir rapor bilgisayarının yedeği.") : YedekYaz(m["yol"], m.Veri, m["zaman"]);
                case "RAPOR_YEDEK_BIRAK": if (!YedekKaynagi(pc, m)) return Mesaj.Hata("Yetki yok"); File.WriteAllText(YedekGecersizDosya, ""); return Mesaj.Basari();
                case "RAPOR_YEDEK_ERISIM": return !YedekKaynagi(pc, m) ? Mesaj.Hata("Yetki yok") : YedekErisimVer();
                case "RAPOR_YEDEK_AL": return !YedekKaynagi(pc, m) ? Mesaj.Hata("Bu bilgisayar başka bir rapor bilgisayarının yedeği.") : YedekAl(m["yol"]);
            }
            return null;
        }

        static Mesaj Izinli(string yetki, bool yonet)
        {
            if (yetki == "tam" || yetki == "yonet" || (!yonet && yetki == "gor")) return null;
            return Mesaj.Hata(yetki == "" ? "Bu bilgisayarın raporlara erişim izni yok. İzni yönetim panelinden verilebilir." : "Bu işlem için \"Yönet\" izni gerekiyor.");
        }

        /// <summary>Son olaylar ("zaman|tür|metin"): panel, Etkinlik'teki "N yeni rapor arşivlendi" satırının ayrıntısını (kimler) buradan alır.</summary>
        static Mesaj Olaylar(string adet)
        {
            int n; if (!int.TryParse(adet, out n) || n < 1) n = 20; n = Math.Min(n, 100);
            string[] ol; lock (olaylar) ol = olaylar.Skip(Math.Max(0, olaylar.Count - n)).ToArray();
            var r = Mesaj.Basari(); r.Veri = Encoding.UTF8.GetBytes(string.Join("\n", ol)); return r;
        }

        static Mesaj Uyandir() { uyandir.Set(); return Mesaj.Basari(); }

        /// <summary>Başarılı yönetim işlemini erişim kaydına yazar.</summary>
        static Mesaj Kaydet(Mesaj sonuc, string kim, string kullanici, string islem, string ayrinti)
        {
            if (sonuc != null && sonuc.Tamam) try { ErisimYaz(kim, kullanici, islem, (ayrinti ?? "").Trim()); } catch { }
            return sonuc;
        }

        /// <summary>Raporlar penceresinin bilgisayarı için yetki: "", "gor", "yonet".</summary>
        static string Yetki(string pc)
        {
            return Mantik.RaporIzin.Bul(ayar.Izinler, pc);
        }

        // ------------------------------------------------------------------ Gönderenin gerçek kimliği (IP → bilgisayar adı)
        static readonly Dictionary<string, (string ad, bool yon, DateTime t)> ipAd = new Dictionary<string, (string, bool, DateTime)>();
        static DateTime sonKesif = DateTime.MinValue;

        /// <summary>IP adresinin Sem bilgisayarı (ad, yönetim paneli mi). Ağdaki keşif cevaplarından; bilinmiyorsa ad boş.</summary>
        static (string ad, bool yonetici) Kim(string ip)
        {
            bool BenimMi(string a)
            {
                if (a == "" || a == "127.0.0.1" || a == "::1") return true;
                try { return AgArayuz.Adresler().Any(x => x.adres.Address.ToString() == a); } catch { return false; }
            }
            if (BenimMi(ip ?? "")) { bool y; try { y = AjanAyar.Oku().Yonetici; } catch { y = false; } return (Environment.MachineName, y); }
            lock (ipAd)
            {
                if (ipAd.TryGetValue(ip, out var v) && (DateTime.Now - v.t).TotalMinutes < 10) return (v.ad, v.yon);
                if ((DateTime.Now - sonKesif).TotalSeconds > 15)
                {
                    sonKesif = DateTime.Now;
                    try { foreach (var k in Kesif.Sor(1200)) ipAd[k.Ip] = (k.Ad, k.Yonetici, DateTime.Now); } catch { }
                    if (ipAd.TryGetValue(ip, out v) && (DateTime.Now - v.t).TotalMinutes < 10) return (v.ad, v.yon);
                }
            }
            // Keşfe cevap vermediyse adı ağdan (DNS / NetBIOS) sorulur; yönetim paneli sayılmaz
            try
            {
                var t = Task.Run(() => Dns.GetHostEntry(ip).HostName);
                if (t.Wait(2000) && !string.IsNullOrEmpty(t.Result)) return (t.Result.Split('.')[0].ToUpperInvariant(), false);
            }
            catch { }
            return ("", false);
        }

        // ------------------------------------------------------------------ Taşıma izni
        static volatile string tasima; static DateTime tasimaBitis;
        static bool TasimaHedefi(string pc) =>
            !string.IsNullOrEmpty(tasima) && DateTime.Now < tasimaBitis && pc.Equals(tasima, StringComparison.OrdinalIgnoreCase);

        /// <summary>Yedek bilgisayarı: istek yedeğini tuttuğu rapor bilgisayarından mı.</summary>
        static bool YedekKaynagi(string pc, Mesaj m)
        {
            if (m["pencere"] == "1" || pc == "") return false;
            // Kaynak, yedek listesi alınırken kaydedilir; kaydedilmemişse yazma/okuma yapılmaz
            return !string.IsNullOrEmpty(ayar.YedekKaynak) && pc.Equals(ayar.YedekKaynak, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Yedek bilgisayarı: elindeki kopyanın listesi. İlk gelen rapor bilgisayarı kaynak olarak kaydedilir; başkası ancak daha büyük sahiplik numarasıyla (taşındı / yedekten kuruldu) geçer.</summary>
        static Mesaj YedekListe(string kaynakPc, string sahiplikMetni)
        {
            // Bu bilgisayar yedekten kurulup rapor bilgisayarı olduysa eski rapor bilgisayarına durmasını söyler
            if (ayar.Acik) return Mesaj.Hata("SAHIPLIK:" + ayar.Sahiplik);
            int s; int.TryParse(sahiplikMetni, out s);
            if (kaynakPc == "") return Mesaj.Hata("Gönderen bilgisayar tanınamadı.");
            if (!string.IsNullOrEmpty(ayar.YedekKaynak) && !kaynakPc.Equals(ayar.YedekKaynak, StringComparison.OrdinalIgnoreCase) && s <= ayar.YedekSahiplik)
                return Mesaj.Hata("Bu bilgisayar " + ayar.YedekKaynak + " bilgisayarının yedeğini tutuyor.");
            if (!kaynakPc.Equals(ayar.YedekKaynak ?? "", StringComparison.OrdinalIgnoreCase) || s != ayar.YedekSahiplik)
            { ayar.YedekKaynak = kaynakPc; ayar.YedekSahiplik = s; AyarKaydet(); }
            try { File.Delete(YedekGecersizDosya); } catch { } // yeniden yedek seçildi
            Directory.CreateDirectory(YedekKopya);
            try { KlasoruKoru(YedekKopya); } catch { }
            // Eski sürümlerin kopyaladığı Telegram oturumu yedekte tutulmaz
            foreach (var f in Directory.GetFiles(YedekKopya, "tg.session*")) try { File.Delete(f); } catch { }
            var r = Mesaj.Basari(); r.Veri = Encoding.UTF8.GetBytes(string.Join("\n", VeriListesi(YedekKopya))); return r;
        }

        // ------------------------------------------------------------------ Sahiplik (elle / yedekten kurulunca eski rapor bilgisayarı durur)
        /// <summary>Daha büyük sahiplik numarası gören rapor bilgisayarı durur: arşiv başka bilgisayara geçmiş.</summary>
        static void SahiplikGordu(int s, string kimden)
        {
            if (!ayar.Acik || s <= ayar.Sahiplik) return;
            Gunluk("Sahiplik " + s + " > " + ayar.Sahiplik + " (" + kimden + "): bu bilgisayar rapor arşivini bırakıyor");
            calisiyor = false; uyandir.Set();
            bool kilitli = tgKilit.Wait(TimeSpan.FromSeconds(30));
            try
            {
                try { tg?.Dispose(); } catch { } tg = null;
                ayar.Acik = false; AyarKaydet();
                try { File.Delete(Oturum); } catch { }
            }
            finally { if (kilitli) tgKilit.Release(); }
            Olay("Rapor arşivi " + (kimden != "" ? kimden : "başka bir") + " bilgisayarında yedekten kurulmuş; bu bilgisayardaki eski kopya durduruldu.", 2);
        }

        /// <summary>Yedekten kurulan rapor bilgisayarı: eski rapor bilgisayarı açıksa durmasını söyler (haber alana kadar 5 dakikada bir).</summary>
        static void SahiplikBildir()
        {
            if (!ayar.Acik || string.IsNullOrEmpty(ayar.EskiRaporPc)) return;
            if (ayar.EskiRaporPc.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)) { ayar.EskiRaporPc = ""; AyarKaydet(); return; }
            var k = Kesif.Sor(1500).FirstOrDefault(x => x.Ad.Equals(ayar.EskiRaporPc, StringComparison.OrdinalIgnoreCase));
            if (k == null) return;
            var c = Ag.Gonder(k.Ip, AjanAyar.Oku().Anahtar, new Mesaj("RAPOR_SAHIPLIK") { ["sahiplik"] = ayar.Sahiplik.ToString() }, 15000);
            if (c.Tamam) { Gunluk("Eski rapor bilgisayarına (" + ayar.EskiRaporPc + ") durması bildirildi"); ayar.EskiRaporPc = ""; AyarKaydet(); }
        }

        // ================================================================== api_hash: bu bilgisayara bağlı şifre (DPAPI)
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct VeriBlogu { public int Boyut; public IntPtr Veri; }

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool CryptProtectData(ref VeriBlogu giris, string aciklama, IntPtr entropi, IntPtr ayrilmis, IntPtr istem, int bayrak, ref VeriBlogu cikis);
        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool CryptUnprotectData(ref VeriBlogu giris, IntPtr aciklama, IntPtr entropi, IntPtr ayrilmis, IntPtr istem, int bayrak, ref VeriBlogu cikis);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr h);

        static byte[] Dpapi(byte[] veri, bool koru)
        {
            var giris = new VeriBlogu { Boyut = veri.Length, Veri = Marshal.AllocHGlobal(veri.Length) };
            var cikis = new VeriBlogu();
            try
            {
                Marshal.Copy(veri, 0, giris.Veri, veri.Length);
                const int ArayuzYok = 0x1;
                bool ok = koru ? CryptProtectData(ref giris, "Sem", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, ArayuzYok, ref cikis)
                               : CryptUnprotectData(ref giris, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, ArayuzYok, ref cikis);
                if (!ok) throw new CryptographicException(Marshal.GetLastWin32Error());
                var sonuc = new byte[cikis.Boyut];
                Marshal.Copy(cikis.Veri, sonuc, 0, cikis.Boyut);
                return sonuc;
            }
            finally { Marshal.FreeHGlobal(giris.Veri); if (cikis.Veri != IntPtr.Zero) LocalFree(cikis.Veri); }
        }

        static string Koru(string s) => Convert.ToBase64String(Dpapi(Encoding.UTF8.GetBytes(s), true));
        static string Ac(string s) => Encoding.UTF8.GetString(Dpapi(Convert.FromBase64String(s), false));

        // ================================================================== Öğrenci listesi
        static string ListeDosya => Path.Combine(Veri, "ogrenciler.json");
        static OgrenciDosyasi liste;

        static OgrenciDosyasi ListeAl()
        {
            lock (kilit)
            {
                if (liste == null)
                {
                    liste = Oku<OgrenciDosyasi>(ListeDosya) ?? new OgrenciDosyasi();
                    if (liste.Ogrenciler == null) liste.Ogrenciler = new List<Ogrenci>();
                    foreach (var o in liste.Ogrenciler) { o.Tc = o.Tc ?? ""; o.Ad = o.Ad ?? ""; o.Soyad = o.Soyad ?? ""; o.No = o.No ?? ""; o.Egitim = o.Egitim ?? ""; }
                }
                return liste;
            }
        }

        static List<Ogrenci> OgrenciListesi() => ListeAl().Ogrenciler;
        static string ListeZamani() => ListeAl().Zaman ?? "";
        static Ogrenci OgrenciBul(string tc) => tc == "" ? null : OgrenciListesi().FirstOrDefault(o => o.Tc == tc);

        /// <summary>
        /// Yapıştırılan öğrenci listesi (sekmeyle ayrılmış; başlık satırı: T.C. Kimlik No, Rapor Kayıt No, Adı, Soyadı, …, ÖNERİLEN EĞİTİM TÜRÜ).
        /// Sütunlar başlıktan bulunur; yalnız TC, ad, soyad, rapor kayıt no ve eğitim türü saklanır. Eski liste tamamen değişir.
        /// </summary>
        static Mesaj ListeYukle(string metin)
        {
            var (l, atlanan, hata) = RaporOkuyucu.ListeCoz(metin);
            if (hata != null) return Mesaj.Hata(hata);
            lock (kilit)
            {
                liste = new OgrenciDosyasi { Zaman = Simdi(), Ogrenciler = l };
                Yaz(ListeDosya, liste);
            }
            int degisen = ListeyiUygula();
            Olay("Öğrenci listesi güncellendi: " + l.Count + " öğrenci" + (degisen > 0 ? " · " + degisen + " rapor incelenecek" : ""), 0);
            var r = Mesaj.Basari();
            r["sayi"] = l.Count.ToString(); r["atlanan"] = atlanan.ToString(); r["incelenecek"] = degisen.ToString();
            return r;
        }

        static readonly string[] ListeIsaretleri = { "öğrenci listesinde yok", "ad listedekinden farklı" };

        /// <summary>Rapordaki öğrenciyi listeyle karşılaştırır: ad listedeki yazımla konur; listede yoksa ya da ad tutmuyorsa işaretlenir. Rapor no farkına bakılmaz.</summary>
        static void ListeyleKarsilastir(RaporKayit k, RaporBilgi b)
        {
            var l = OgrenciListesi();
            k.Isaret = string.Join("; ", (k.Isaret ?? "").Split(new[] { "; " }, StringSplitOptions.RemoveEmptyEntries).Where(x => !ListeIsaretleri.Any(x.StartsWith)));
            if (l.Count == 0 || k.Tc == "") return;
            var o = OgrenciBul(k.Tc);
            var ekle = new List<string>();
            if (o == null) { } // listede yok = yeni öğrenci: işaret konmaz, olay olarak bildirilir (Osman)
            else
            {
                bool elle = k.AdKaynak == "elle";
                bool ayni = AdAyni(k.Ad, o.TamAd);
                if (!ayni && k.Ad != "" && !elle) ekle.Add(ListeIsaretleri[1] + " (raporda: " + k.Ad + ")");
                if (ayni || !elle || k.Ad == "") { k.Ad = o.TamAd; k.AdKaynak = "liste"; }
            }
            if (ekle.Count > 0) k.Isaret = string.Join("; ", new[] { k.Isaret }.Where(x => x != "").Concat(ekle));
        }

        /// <summary>İki ad aynı kişi mi: kelimeler (Türkçe harf / büyük-küçük farkı yok) aynı küme.</summary>
        static bool AdAyni(string a, string b)
        {
            var x = new HashSet<string>(RaporOkuyucu.AdAnahtar(a).Split(' ').Where(s => s != ""));
            return x.SetEquals(RaporOkuyucu.AdAnahtar(b).Split(' ').Where(s => s != ""));
        }

        /// <summary>Liste değişince arşivdeki raporların liste işaretleri yeniden bakılır (dosya adları değişmez). İncelendi denenlere yeni işaret konmaz.</summary>
        static int ListeyiUygula()
        {
            int n = 0;
            lock (kilit)
            {
                foreach (var k in dizin.Where(x => x.Durum == "guncel" || x.Durum == "eski"))
                {
                    var once = k.Isaret; var ad = k.Ad; var kaynak = k.AdKaynak;
                    ListeyleKarsilastir(k, null);
                    k.Ad = ad; k.AdKaynak = kaynak; // arşivdeki dosya adı ile kayıt aynı kalsın
                    if (k.Incelendi && k.Isaret.Length > (once ?? "").Length) k.Isaret = once;
                    if (k.Isaret != once && k.Isaret != "" && k.Durum == "guncel") n++;
                }
            }
            DizinKaydet();
            return n;
        }

        // ================================================================== Erişim kaydı (yalnız eklenir; yalnız yönetim panelinde görünür)
        static string ErisimDosya(DateTime t) => Path.Combine(Veri, "erisim-" + t.ToString("yyyy") + ".txt");
        static readonly object erisimKilit = new object();

        /// <summary>Kim (bilgisayar + Windows kullanıcısı / Telegram kullanıcısı) ne zaman hangi raporla ne yaptı.</summary>
        static void ErisimYaz(string kim, string kullanici, string islem, string ayrinti)
        {
            string T(string s) => (s ?? "").Replace("|", "/").Replace("\r", " ").Replace("\n", " ");
            var satir = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "|" + T(kim) + "|" + T(kullanici) + "|" + T(islem) + "|" + T(ayrinti) + "\r\n";
            lock (erisimKilit)
                try { File.AppendAllText(ErisimDosya(DateTime.Now), satir, new UTF8Encoding(false)); }
                catch (Exception e) { Gunluk("Erişim kaydı yazılamadı: " + e.Message); }
        }

        /// <summary>Son erişimler (en fazla 5000 satır, en yenisi sonda): "zaman|bilgisayar|kullanıcı|işlem|ayrıntı".</summary>
        static Mesaj ErisimListe()
        {
            var l = new List<string>();
            lock (erisimKilit)
                foreach (var f in Directory.GetFiles(Veri, "erisim-*.txt").OrderByDescending(x => x))
                {
                    try { l.InsertRange(0, File.ReadAllLines(f, Encoding.UTF8)); } catch { }
                    if (l.Count >= 5000) break;
                }
            var r = Mesaj.Basari();
            r.Veri = Encoding.UTF8.GetBytes(string.Join("\n", l.Skip(Math.Max(0, l.Count - 5000))));
            return r;
        }

        // ================================================================== Atlananlar: kontrole al / yok say / geri al
        static Mesaj Atlanan(string id, string islem)
        {
            RaporKayit k; lock (kilit) k = dizin.FirstOrDefault(x => x.Id == id && x.Atlanan);
            if (k == null) return Mesaj.Hata("Kayıt bulunamadı.");
            if (islem == "yoksay" || islem == "geri")
            {
                lock (kilit) k.YokSay = islem == "yoksay";
                DizinKaydet();
                return Mesaj.Basari();
            }
            if (islem != "kontrol") return Mesaj.Hata("Bilinmeyen işlem");
            // Dosyası saklanmışsa (okunamayan, yok sayılan) Telegram'a gerek kalmadan kontrole geçer
            var yerel = k.Dosya != "" && k.Dosya.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? Path.Combine(AtlananKlasor, k.Dosya) : "";
            if (yerel != "" && File.Exists(yerel))
            {
                lock (kilit)
                {
                    Directory.CreateDirectory(Bekleyen);
                    var hedef = Path.Combine(Bekleyen, k.Id + ".pdf");
                    if (File.Exists(hedef)) File.Delete(hedef);
                    File.Move(yerel, hedef);
                    k.Dosya = k.Id + ".pdf"; k.Durum = "kontrol"; k.Atlanan = false; k.YokSay = false; k.Silindi = "";
                    k.Neden = "elle kontrole alındı" + (k.Neden != "" ? " (" + k.Neden + ")" : "");
                }
                DizinKaydet();
                Olay("Kontrole alındı: " + (k.DosyaAdi != "" ? k.DosyaAdi : "dosya"), 0);
                var r0 = Mesaj.Basari(); r0["sonuc"] = "kontrolde"; return r0;
            }
            if (k.Mesaj <= 0) return Mesaj.Hata("Dosya saklanmamış ve Telegram mesajı bilinmiyor.");
            kontroleAl.Enqueue(k.Id); uyandir.Set();
            var r = Mesaj.Basari(); r["sonuc"] = "sirada"; return r;
        }

        /// <summary>Motor turunda: panelden "kontrole al" denen atlananlar Telegram'dan yeniden alınıp kontrol listesine konur.</summary>
        static async Task ElleIstenenler()
        {
            while (calisiyor && kontroleAl.TryDequeue(out var id))
            {
                RaporKayit k; lock (kilit) k = dizin.FirstOrDefault(x => x.Id == id && x.Atlanan);
                if (k == null) continue;
                asama = "Atlanan dosya kontrole alınıyor";
                var ids = (k.Mesajlar != "" ? k.Mesajlar : k.Mesaj.ToString()).Split(',').Select(s => { int.TryParse(s, out var i); return i; }).Where(i => i > 0).ToList();
                try
                {
                    var l = await tg.MesajlarAl(ids, true);
                    if (l.Count == 0) { Olay("Kontrole alınamadı: mesaj Telegram'da silinmiş (" + (k.DosyaAdi != "" ? k.DosyaAdi : "dosya") + ")", 2); continue; }
                    await PaketIsle(l, false, true);
                    lock (kilit) if (dizin.Contains(k) && k.Durum == "yok") dizin.Remove(k);
                    DizinKaydet();
                }
                catch (Exception e) when (!(Ic(e) is OperationCanceledException))
                {
                    Gunluk("Kontrole alma: " + e);
                    Olay("Kontrole alınamadı: " + Kisa(e), 2);
                }
            }
        }

        // ================================================================== Temizlik (günde bir)
        /// <summary>Kaldırılan / atlanan raporların dosyaları 30 gün sonra silinir (yedek\, silinen\, atlanan\).</summary>
        static void Temizle()
        {
            if (ayar.SonTemizlik == DateTime.Today.ToString("yyyy-MM-dd")) return;
            var sinir = DateTime.Today.AddDays(-30);
            bool Eski(string gun) => DateTime.TryParseExact(gun ?? "", "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out var t) && t < sinir;
            int n = 0;
            lock (kilit)
            {
                // Arşivde ya da kontrolde kullanılmayan yedekler
                var kullanilan = new HashSet<string>(dizin.Where(x => x.Durum != "yok").Select(x => x.Hash));
                if (Directory.Exists(Yedek))
                    foreach (var f in Directory.GetFiles(Yedek, "*.pdf"))
                    {
                        var h = Path.GetFileNameWithoutExtension(f);
                        if (kullanilan.Contains(h)) continue;
                        var gun = dizin.Where(x => x.Hash == h && x.Silindi != "").Select(x => x.Silindi).DefaultIfEmpty("").Max();
                        if (gun != "" ? Eski(gun) : File.GetLastWriteTime(f) < sinir) { try { File.Delete(f); n++; } catch { } }
                    }
                foreach (var k in dizin.Where(x => x.Durum == "yok" && x.Atlanan && x.Dosya != "" && Eski(x.Silindi)))
                {
                    try { File.Delete(Path.Combine(AtlananKlasor, k.Dosya)); n++; } catch { }
                    k.Dosya = "";
                }
            }
            foreach (var f in Directory.Exists(Silinen) ? Directory.GetFiles(Silinen) : new string[0])
                if (File.GetLastWriteTime(f) < sinir && File.GetCreationTime(f) < sinir) { try { File.Delete(f); n++; } catch { } }
            DizinKaydet();
            ayar.SonTemizlik = DateTime.Today.ToString("yyyy-MM-dd"); AyarKaydet();
            if (n > 0) Gunluk("Temizlik: 30 günden eski " + n + " kaldırılmış dosya silindi");
        }

        // ================================================================== Haftalık bütünlük denetimi
        static volatile bool denetimIste;

        static void HaftalikDenetim()
        {
            DateTime son;
            bool zamani = !DateTime.TryParseExact(ayar.SonDenetim ?? "", "yyyy-MM-dd HH:mm", null, System.Globalization.DateTimeStyles.None, out son) || (DateTime.Now - son).TotalDays >= 7;
            if (!zamani && !denetimIste) return;
            denetimIste = false;
            Denetle();
        }

        /// <summary>
        /// Arşivdeki her PDF'in özeti dizindekiyle, gizli yedeğiyle ve yedek bilgisayarındaki kopyasıyla karşılaştırılır.
        /// Sorunlar panelde listelenir ("Yedekten geri yükle"). Bilgisayarı yormamak için dosyalar arasında kısa mola verilir.
        /// </summary>
        static void Denetle()
        {
            List<RaporKayit> l; lock (kilit) l = dizin.Where(x => x.Durum == "guncel" || x.Durum == "eski").ToList();
            var kok = Kok();
            // Yedek bilgisayarındaki dosyalar (yol|boyut|zaman); ulaşılamazsa o karşılaştırma atlanır
            Dictionary<string, long> uzak = null; string uzakHata = "";
            if (!string.IsNullOrEmpty(ayar.YedekAd))
                try
                {
                    var c = Ag.Gonder(ayar.YedekIp, AjanAyar.Oku().Anahtar, new Mesaj("RAPOR_YEDEK_LISTE") { ["sahiplik"] = ayar.Sahiplik.ToString() }, 15000);
                    if (c.Tamam)
                    {
                        uzak = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                        foreach (var x in Encoding.UTF8.GetString(c.Veri ?? new byte[0]).Split('\n'))
                        { var p = x.Split('|'); long b; if (p.Length >= 2 && long.TryParse(p[1], out b)) uzak[p[0].Replace('/', '\\')] = b; }
                    }
                    else uzakHata = c["aciklama"];
                }
                catch (Exception e) { uzakHata = Kisa(e); }
            var sorun = new List<string>();
            asama = "Bütünlük denetimi"; toplam = l.Count; ilerleme = 0;
            bool degisti = false;
            try
            {
                foreach (var k in l)
                {
                    if (!calisiyor && is_ != null && Thread.CurrentThread == is_) break;
                    ilerleme++;
                    var tam = Path.Combine(kok, k.Dosya); var y = Path.Combine(Yedek, k.Hash + ".pdf");
                    string yh = File.Exists(y) ? DosyaOzet(File.ReadAllBytes(y)) : "";
                    if (k.DosyaHash == "" && yh != "") { lock (kilit) k.DosyaHash = yh; degisti = true; }
                    var l2 = new List<string>();
                    if (!File.Exists(tam)) l2.Add("arşivde yok");
                    else if (k.DosyaHash != "" && DosyaOzet(File.ReadAllBytes(tam)) != k.DosyaHash) l2.Add("arşivdeki dosya değişmiş");
                    if (yh == "") l2.Add("gizli yedek yok");
                    else if (k.DosyaHash != "" && yh != k.DosyaHash) l2.Add("gizli yedek bozuk");
                    if (uzak != null && !uzak.ContainsKey(Path.Combine("yedek", k.Hash + ".pdf"))) l2.Add("yedek bilgisayarında yok");
                    else if (uzak != null && File.Exists(y) && uzak[Path.Combine("yedek", k.Hash + ".pdf")] != new FileInfo(y).Length) l2.Add("yedek bilgisayarındaki kopya farklı");
                    if (l2.Count > 0) sorun.Add(k.Id + "|" + string.Join(", ", l2));
                    Thread.Sleep(15);
                }
            }
            finally { if (asama == "Bütünlük denetimi") { asama = ""; toplam = ilerleme = 0; } }
            if (degisti) DizinKaydet();
            if (uzakHata != "") sorun.Add("|yedek bilgisayarına ulaşılamadı: " + uzakHata);
            ayar.DenetimSorun = sorun; ayar.SonDenetim = Simdi(); AyarKaydet();
            int n = sorun.Count(x => !x.StartsWith("|"));
            Olay("Bütünlük denetimi: " + l.Count + " rapor denetlendi" + (n == 0 ? ", sorun yok" : ", " + n + " raporda sorun var (Raporlar > Ayarlar > Bütünlük denetimi)") + (uzakHata != "" ? " · yedek bilgisayarına ulaşılamadı" : ""), n > 0 ? 2 : 1);
        }

        /// <summary>Sorunlu raporu (id boşsa hepsini) gizli yedekten, o da bozuksa yedek bilgisayarından geri yükler.</summary>
        static Mesaj Onar(string id)
        {
            var hedefler = ayar.DenetimSorun.Select(x => x.Split('|')[0]).Where(x => x != "" && (string.IsNullOrEmpty(id) || x == id)).ToList();
            if (hedefler.Count == 0) return Mesaj.Hata("Geri yüklenecek sorunlu rapor yok.");
            int tamam = 0; var hatalar = new List<string>();
            var kok = Kok();
            foreach (var hid in hedefler)
            {
                RaporKayit k; lock (kilit) k = dizin.FirstOrDefault(x => x.Id == hid);
                if (k == null || (k.Durum != "guncel" && k.Durum != "eski")) { tamam++; continue; }
                try
                {
                    var y = Path.Combine(Yedek, k.Hash + ".pdf");
                    byte[] b = File.Exists(y) ? File.ReadAllBytes(y) : null;
                    if (b == null || (k.DosyaHash != "" && DosyaOzet(b) != k.DosyaHash))
                    {
                        if (string.IsNullOrEmpty(ayar.YedekAd)) throw new Exception("gizli yedek bozuk, yedek bilgisayarı yok");
                        var c = Ag.Gonder(ayar.YedekIp, AjanAyar.Oku().Anahtar, new Mesaj("RAPOR_YEDEK_AL") { ["yol"] = Path.Combine("yedek", k.Hash + ".pdf") }, 60000);
                        if (!c.Tamam) throw new Exception("yedek bilgisayarı: " + c["aciklama"]);
                        b = c.Veri;
                        if (k.DosyaHash != "" && DosyaOzet(b) != k.DosyaHash) throw new Exception("yedek bilgisayarındaki kopya da farklı");
                        lock (kilit) { File.WriteAllBytes(y + ".tmp", b); if (File.Exists(y)) File.Delete(y); File.Move(y + ".tmp", y); }
                    }
                    var tam = Path.Combine(kok, k.Dosya);
                    lock (kilit)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(tam));
                        File.WriteAllBytes(tam + ".tmp", b); if (File.Exists(tam)) File.Delete(tam); File.Move(tam + ".tmp", tam);
                        if (k.DosyaHash == "") k.DosyaHash = DosyaOzet(b);
                    }
                    lock (kilit) ayar.DenetimSorun.RemoveAll(x => x.StartsWith(hid + "|"));
                    tamam++;
                }
                catch (Exception e) { hatalar.Add((k.Ad != "" ? k.Ad : k.Id) + ": " + e.Message); }
            }
            AyarKaydet(); DizinKaydet(); yedekIste = true;
            Olay("Yedekten geri yüklendi: " + tamam + " rapor" + (hatalar.Count > 0 ? " · " + hatalar.Count + " yüklenemedi" : ""), hatalar.Count > 0 ? 2 : 1);
            var r = hatalar.Count == 0 ? Mesaj.Basari() : Mesaj.Hata(tamam + " rapor geri yüklendi; yüklenemeyen: " + string.Join("; ", hatalar.Take(3)));
            r["sayi"] = tamam.ToString();
            return r;
        }
    }
}
