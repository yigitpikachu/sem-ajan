using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.IO.Pipes;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Sem.Ortak;

namespace Sem.Ajan
{
    /// <summary>
    /// SYSTEM hesabıyla çalışan Windows hizmeti. Ağdan gelen komutları karşılar, kapanma saatini takip eder
    /// ve ekrandaki kullanıcı tarafını (Sem.exe /ekran) ayakta tutar.
    /// </summary>
    public partial class AjanServis : ServiceBase
    {
        public const string HizmetAdi = "SemAjan";

        readonly object kilit = new object();
        AjanAyar ayar;
        volatile bool calisiyor;
        TcpListener tcp;
        UdpClient udp;
        Timer zamanlayici;
        readonly DateTime baslangic = DateTime.Now;

        // Kapanma durumu
        DateTime gun = DateTime.MinValue;
        int erteleSayisi, toplamErteleDk;
        bool uyariGosterildi;
        DateTime? elleHedef; bool elleYenidenBaslat;
        bool kapaniyor;
        DateTime kapatmaKomutu = DateTime.MinValue;   // shutdown.exe çalıştırıldığı an (3 dk içinde kapanmazsa sıfırlanır)
        int kapatmaKodu = int.MinValue; string kapatmaCikti = "";
        readonly Sem.Mantik.BakimSonrasi bakim = new Sem.Mantik.BakimSonrasi(); // otomatik kapanma süren iş yüzünden bekletiliyor
        DateTime bakimSonraki;
        string gecGelisGunu = "";                        // kapanma saatinden sonra açılış günlüğe bir kez yazılsın

        // Ekran (kullanıcı tarafı) bağlantısı
        StreamWriter ekranYaz;
        readonly object ekranKilit = new object();
        DateTime sonEkranBaslatma = DateTime.MinValue;

        string sonIslem = "";

        // Ekran görüntüsü istekleri: ekran tarafı cevabı gönderene kadar bekler
        class BekleyenResim { public readonly ManualResetEventSlim Olay = new ManualResetEventSlim(); public string Veri = "", Hata = ""; }
        readonly Dictionary<string, BekleyenResim> bekleyenResim = new Dictionary<string, BekleyenResim>();

        // Okunan duyurular: "id|yyyy-MM-ddTHH:mm:ss"
        readonly List<string> okunan = new List<string>();
        DateTime sonSabahSinyal = DateTime.MinValue;
        int iptalHata; DateTime iptalKilitBitis = DateTime.MinValue;
        DateTime sonIzlendi = DateTime.MinValue;
        readonly Dictionary<string, string> sorunlar = new Dictionary<string, string>(); // ekran kimliği → kayıt kimliği

        // ---------------------------------------------------------------- Bekleyen duyurular (oturum yokken gelenler)
        static string BekleyenDuyuruDosya => Path.Combine(AjanAyar.Klasor, "bekleyen_duyuru.txt");
        readonly object duyuruKilit = new object();

        void DuyuruBiriktir(string metin, string baslik, string id)
        {
            lock (duyuruKilit)
            {
                var l = new List<string>();
                try { if (File.Exists(BekleyenDuyuruDosya)) l.AddRange(File.ReadAllLines(BekleyenDuyuruDosya)); } catch { }
                l.Add(DateTime.Now.ToString("s") + "\t" + EkranHatti.Paketle(new[] { metin ?? "", baslik ?? "", id ?? "" }).Replace("\t", " "));
                if (l.Count > 10) l.RemoveRange(0, l.Count - 10);
                File.WriteAllLines(BekleyenDuyuruDosya, l);
            }
            Gunluk.Yaz("Duyuru oturum açılınca gösterilecek" + (baslik != "" ? ": " + baslik : ""));
        }

        /// <summary>Ekran tarafı bağlanınca bekleyen duyuruları gösterir (7 günden eskiler atılır).</summary>
        void BekleyenDuyurular()
        {
            if (ToplantiAktif) return; // toplantı bitince gösterilir
            lock (duyuruKilit)
            {
                if (!File.Exists(BekleyenDuyuruDosya)) return;
                List<string> l;
                try { l = File.ReadAllLines(BekleyenDuyuruDosya).Where(x => x.Contains("\t")).ToList(); } catch { return; }
                var kalan = new List<string>();
                foreach (var x in l)
                {
                    var i = x.IndexOf('\t'); DateTime t;
                    if (!DateTime.TryParse(x.Substring(0, i), out t) || (DateTime.Now - t).TotalDays > 7) continue;
                    var p = x.Substring(i + 1).Split(' ').Select(b => { try { return Encoding.UTF8.GetString(Convert.FromBase64String(b)); } catch { return ""; } }).ToArray();
                    if (p.Length < 3 || !EkranaGonder("DUYURU", p[0], p[1], p[2])) kalan.Add(x);
                }
                try { if (kalan.Count == 0) File.Delete(BekleyenDuyuruDosya); else File.WriteAllLines(BekleyenDuyuruDosya, kalan); } catch { }
                if (kalan.Count < l.Count) Gunluk.Yaz("Bekleyen " + (l.Count - kalan.Count) + " duyuru ekrana geldi");
            }
        }

        Paylasim paylasim;
        public AjanAyar Ayar => ayar;
        public bool EkranVar => EkranBagli;

        /// <summary>Ayarı kilit altında değiştirip kaydeder.</summary>
        public void AyarDegistir(Action<AjanAyar> degis) { lock (kilit) { degis(ayar); ayar.Yaz(); } }

        public AjanServis() { ServiceName = HizmetAdi; CanStop = true; CanShutdown = true; }

        protected override void OnStart(string[] args) { Baslat(); }
        protected override void OnStop() { Durdur(); }
        protected override void OnShutdown() { Durdur(); }

        public void Baslat()
        {
            ayar = AjanAyar.Oku();
            try { if (AjanAyar.KlasoruKoru()) Gunluk.Yaz("ProgramData\\Sem erişimi yalnız SYSTEM ve Yöneticilere kısıtlandı"); }
            catch (Exception e) { Gunluk.Yaz("Klasör izinleri ayarlanamadı: " + e.Message); }
            KapanmaDurumunuYukle();
            Kurulum.EskileriTemizle();
            try { if (File.Exists(AjanAyar.OkunanDosya)) okunan.AddRange(File.ReadAllLines(AjanAyar.OkunanDosya).Where(x => x.Contains("|"))); } catch { }
            calisiyor = true;
            new Thread(TcpDongu) { IsBackground = true }.Start();
            new Thread(KesifDongu) { IsBackground = true }.Start();
            new Thread(EkranDongu) { IsBackground = true }.Start();
            paylasim = new Paylasim(this);
            try { paylasim.Baslat(); } catch (Exception e) { Gunluk.Yaz("Paylaşım: " + e.Message); }
            zamanlayici = new Timer(_ => Tik(), null, 3000, 5000);
            ThreadPool.QueueUserWorkItem(_ => BaskiDefteri.Etkinlestir());
            ThreadPool.QueueUserWorkItem(_ => { try { Rapor.RaporArsivi.Baslat(); } catch (Exception e) { Gunluk.Yaz("Rapor arşivi: " + e.Message); } });
            new Thread(RaporBildirimDongu) { IsBackground = true, Name = "Rapor bildirimi", Priority = ThreadPriority.Lowest }.Start();
            Gunluk.Yaz("Hizmet başladı, sürüm " + Sabitler.Surum);
        }

        public void Durdur()
        {
            calisiyor = false;
            try { zamanlayici?.Dispose(); } catch { }
            try { tcp?.Stop(); } catch { }
            try { udp?.Close(); } catch { }
            try { paylasim?.Durdur(); } catch { }
            try { Rapor.RaporArsivi.Durdur(); } catch { }
        }

        // ---------------------------------------------------------------- Zamanlayıcı
        int tikSuruyor;
        void Tik()
        {
            // Önceki tur bitmeden (ör. takılan bir işlem) yenisi başlamaz: iş parçacıkları kilitte birikmesin
            if (Interlocked.Exchange(ref tikSuruyor, 1) == 1) return;
            try { TikIc(); }
            finally { Interlocked.Exchange(ref tikSuruyor, 0); }
        }

        void TikIc()
        {
            try { KapanmaKontrol(); } catch (Exception e) { Gunluk.Yaz("Tik: " + e.Message); }
            try { EkTik(); } catch (Exception e) { Gunluk.Yaz("Tik (ek): " + e.Message); }
            try { EkranBekci(); } catch (Exception e) { Gunluk.Yaz("Ekran: " + e.Message); }
            try { GuncellemeKontrol(); } catch (Exception e) { Gunluk.Yaz("Güncelleme: " + e.Message); }
            try { SabahKontrol(); } catch (Exception e) { Gunluk.Yaz("Sabah: " + e.Message); }
            if (!wolDenendi && ayar.SabahMacler != "" && !ayar.WolHazir) { wolDenendi = true; WolHazirla(); } // güncellemeden sonra bir kez
            try { MasaustuDuzeni.EskileriTemizle(); } catch { }
            try { YaziciKilitKontrol(); } catch (Exception e) { Gunluk.Yaz("Yazıcı kilidi: " + e.Message); }
            try { paylasim?.OrtakKontrol(); } catch (Exception e) { Gunluk.Yaz("Ortak: " + e.Message); }
            try { KilitTasarimi(); } catch { }
            try { Performans.Tik(); } catch { }
            if (ayar.Yonetici)
            {
                // Yalnızca yönetici bilgisayarı: internet karnesi, ağ radarı, yazıcı sayacı
                try { InternetKarnesi.Tik(); } catch { }
                try { AgRadari.Tik(); } catch { }
                try { TonerIzleme.Denetle(ayar.YaziciIp); TonerIzleme.UyariTazele(ayar.YaziciIp); } catch { }
            }
            lock (kilit) if (uzakSon != DateTime.MinValue && (DateTime.Now - uzakSon).TotalSeconds > 8) { uzakSon = DateTime.MinValue; EkranaGonder("UZAK", "0"); }
            Saglik.Denetle();
        }

        // ---------------------------------------------------------------- Sabah açılma
        DateTime acilisSinyaliBitis = DateTime.MinValue;
        bool acilisDenetlendi;

        /// <summary>
        /// Listedeki bilgisayarlara üç dakika boyunca aralıklı açma sinyali gönderir:
        /// planlanan saatte (bu bilgisayar o saatte açıksa) ve yönetici bilgisayarında günün ilk açılışında.
        /// İkisi de yalnızca seçili (merkezin açık olduğu) günlerde.
        /// </summary>
        void SabahKontrol()
        {
            if (string.IsNullOrWhiteSpace(ayar.SabahMacler)) return;
            var simdi = DateTime.Now;
            // "MAC" ya da "MAC@08:30" (bilgisayara özel saat, bütün açık günlerde)
            var hedefler = ayar.SabahMacler.Split(';').Where(x => x.Trim() != "").Select(x =>
            {
                var p = x.Split('@'); TimeSpan t;
                return (mac: p[0].Trim(), ozel: p.Length > 1 && TimeSpan.TryParse(p[1], out t) ? (TimeSpan?)t : null);
            }).ToList();
            var gunSaat = SabahGunSaati((int)simdi.DayOfWeek);
            bool saatVar = hedefler.Any(h => h.ozel != null) || Enumerable.Range(0, 7).Any(g => SabahGunSaati(g) != null);
            // Otomatik kapanmayan (yönetici) bilgisayar gece uykuya geçmesin ki sabah sinyali gönderebilsin.
            if (saatVar && !ayar.OtomatikKapanma) Yerel.SetThreadExecutionState(Yerel.ES_SYSTEM_REQUIRED);
            bool acikGun = ayar.SabahGunler.Split(',').Contains(((int)simdi.DayOfWeek).ToString());

            // Yönetici bilgisayarı sabah açılınca: Windows açılalı 20 dakikadan az olduysa ve bugün henüz gönderilmediyse
            if (!acilisDenetlendi)
            {
                acilisDenetlendi = true;
                double acikDk = 0; try { acikDk = Yerel.GetTickCount64() / 60000.0; } catch { acikDk = 999; }
                var bugun = simdi.ToString("yyyy-MM-dd");
                if (ayar.SabahAcilis && ayar.Yonetici && acikGun && acikDk < 20 && ayar.SabahAcilisTarih != bugun)
                {
                    acilisSinyaliBitis = simdi.AddMinutes(3);
                    AyarDegistir(a => a.SabahAcilisTarih = bugun);
                    Gunluk.Yaz("Bu bilgisayar açıldı, diğerlerine açma sinyali gönderiliyor");
                }
            }

            if (!acikGun || (simdi - sonSabahSinyal).TotalSeconds < 30) return;
            var gonder = hedefler.Where(h =>
            {
                // Müdür açılınca: özel saati olanlar saatleri gelmişse açılır, gelmemişse kendi saatini bekler
                if (simdi <= acilisSinyaliBitis && (h.ozel == null || simdi >= simdi.Date + h.ozel.Value)) return true;
                var t = h.ozel ?? gunSaat;
                if (t == null) return false;
                var bas = simdi.Date + t.Value;
                return simdi >= bas && simdi <= bas.AddMinutes(3);
            }).ToList();
            if (gonder.Count == 0) return;
            if (sonSabahSinyal.Date != simdi.Date) Gunluk.Yaz("Sabah açılma sinyali gönderiliyor");
            sonSabahSinyal = simdi;
            foreach (var h in gonder)
                try { Uyandirma.Gonder(h.mac); } catch { }
        }

        /// <summary>O günün açılma saati: gün gün ayar varsa ondan, yoksa tek saatten.</summary>
        TimeSpan? SabahGunSaati(int gun)
        {
            TimeSpan t;
            if (!string.IsNullOrEmpty(ayar.SabahSaatler))
            {
                foreach (var x in ayar.SabahSaatler.Split(','))
                {
                    var p = x.Split('='); if (p.Length == 2 && p[0] == gun.ToString() && TimeSpan.TryParse(p[1], out t)) return t;
                }
                return null;
            }
            return !string.IsNullOrEmpty(ayar.SabahSaat) && TimeSpan.TryParse(ayar.SabahSaat, out t) ? (TimeSpan?)t : null;
        }

        /// <summary>Ağ kartının "sihirli paketle uyanma" ayarını açar ve hızlı başlatmayı kapatır (Wake-on-LAN için).</summary>
        bool wolDenendi;

        void WolHazirla()
        {
            Arkaplan("Ağdan açılma hazırlığı", () =>
            {
                var ps = "$ErrorActionPreference='SilentlyContinue'\r\n" +
                         "Get-NetAdapter -Physical | ForEach-Object {\r\n" +
                         "  Set-NetAdapterPowerManagement -Name $_.Name -WakeOnMagicPacket Enabled -NoRestart\r\n" +
                         "  foreach ($k in '*WakeOnMagicPacket','EnablePME','S5WakeOnLan','WakeOnLink') { Set-NetAdapterAdvancedProperty -Name $_.Name -RegistryKeyword $k -RegistryValue 1 -NoRestart }\r\n" +
                         // Aygıt Yöneticisi > Güç Yönetimi: "kapatabilsin" ve "bilgisayarı uyandırabilsin" kutuları
                         "  $id = $_.PnPDeviceID\r\n" +
                         "  foreach ($sinif in 'MSPower_DeviceEnable','MSPower_DeviceWakeEnable') { Get-CimInstance -Namespace root/wmi -ClassName $sinif | Where-Object { $_.InstanceName -like ($id + '*') } | Set-CimInstance -Property @{Enable=$true} }\r\n" +
                         "  powercfg /deviceenablewake \"$($_.InterfaceDescription)\"\r\n" +
                         "}\r\n" +
                         "Set-ItemProperty -Path 'HKLM:\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Power' -Name HiberbootEnabled -Value 0\r\n";
                var klasor = Path.Combine(AjanAyar.Klasor, "wol");
                try { if (Directory.Exists(klasor)) Directory.Delete(klasor, true); } catch { }
                Directory.CreateDirectory(klasor);
                var dosya = Path.Combine(klasor, "wol.ps1");
                File.WriteAllText(dosya, ps, new UTF8Encoding(true));
                Calistir("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + dosya + "\"", true);
                try { Directory.Delete(klasor, true); } catch { }
                lock (kilit) { ayar.WolHazir = true; ayar.Yaz(); }
                return "tamamlandı (BIOS'ta Wake-on-LAN da açık olmalı)";
            });
        }

        // ---------------------------------------------------------------- Online güncelleme
        DateTime sonrakiGuncellemeKontrolu = DateTime.Now.AddMinutes(10 + new Random().Next(30));
        int guncellemeSuruyor;

        byte[] bekleyenGuncelleme; string bekleyenEtiket = "";
        DateTime sonGuncellemeBekleme = DateTime.MinValue;

        void GuncellemeKontrol()
        {
            // İndirilmiş ama iş sürdüğü için bekletilen güncelleme: iş bitince kurulur
            if (bekleyenGuncelleme != null)
            {
                var neden = GuncellemeEngeli();
                if (neden != null)
                {
                    if ((DateTime.Now - sonGuncellemeBekleme).TotalMinutes >= 30) { sonGuncellemeBekleme = DateTime.Now; Gunluk.Yaz("Güncelleme (" + bekleyenEtiket + ") bekliyor: " + neden); }
                    return;
                }
                var exe = bekleyenGuncelleme; bekleyenGuncelleme = null;
                Gunluk.Yaz("Güncelleme başlıyor: " + bekleyenEtiket);
                try { GuncellemeBaslat(exe); } catch (Exception e) { Gunluk.Yaz("Güncelleme başlatılamadı: " + e.Message); }
                return;
            }
            if (!ayar.OtoGuncelle || DateTime.Now < sonrakiGuncellemeKontrolu) return;
            if (Interlocked.Exchange(ref guncellemeSuruyor, 1) == 1) return;
            sonrakiGuncellemeKontrolu = DateTime.Now.AddHours(6);
            new Thread(() =>
            {
                try
                {
                    var s = Guncelleme.SonSurum();
                    if (!s.YeniMi) return;
                    var exe = Guncelleme.Indir(s); // özet ve sürüm doğrulanır
                    Gunluk.Yaz("Yeni sürüm bulundu: " + s.Etiket);
                    var neden = GuncellemeEngeli();
                    if (neden != null)
                    {
                        bekleyenEtiket = s.Etiket; sonGuncellemeBekleme = DateTime.Now;
                        Gunluk.Yaz("Güncelleme ertelendi: " + neden + "; iş bitince kurulacak");
                        bekleyenGuncelleme = exe;
                        return;
                    }
                    GuncellemeBaslat(exe);
                }
                catch (Exception e) { Gunluk.Yaz("Güncelleme denetimi: " + e.Message); }
                finally { Interlocked.Exchange(ref guncellemeSuruyor, 0); }
            }) { IsBackground = true }.Start();
        }

        /// <summary>Hizmeti yeniden başlatmak şu an bir işi yarıda bırakır mı; bırakırsa nedeni.</summary>
        string GuncellemeEngeli()
        {
            int n = SurenIs();
            if (n > 0) return n + " iş sürüyor";
            if (Paylasim.AktarimVar) return "dosya aktarımı sürüyor";
            try
            {
                var o = Rapor.RaporArsivi.KisaOzet().Split(';');
                if (o.Length > 5 && o[5] != "") return "rapor işi sürüyor (" + o[5] + ")";
            }
            catch { }
            bool k; lock (kilit) k = kapaniyor;
            if (k) return "bilgisayar kapanıyor";
            return null;
        }

        static void GuncellemeBaslat(byte[] exe)
        {
            var klasor = Path.Combine(AjanAyar.Klasor, "guncelle");
            // Klasör her seferinde sıfırdan kurulur: içine önceden konmuş dosya SYSTEM olarak çalışmasın
            try { if (Directory.Exists(klasor)) Directory.Delete(klasor, true); } catch { }
            Directory.CreateDirectory(klasor);
            var yeni = Path.Combine(klasor, "Sem.exe");
            if (File.Exists(yeni)) File.Delete(yeni);
            using (var f = new FileStream(yeni, FileMode.CreateNew, FileAccess.Write)) f.Write(exe, 0, exe.Length);
            Process.Start(new ProcessStartInfo(yeni, "/guncelle") { UseShellExecute = false, CreateNoWindow = true });
        }

        /// <summary>Yönetici kapatması ve ertelemeler ajan.ini'de tutulur: güncellemeyle hizmet yeniden başlasa da kaybolmaz.</summary>
        void KapanmaDurumunuYukle()
        {
            var simdi = DateTime.Now;
            DateTime h;
            if (ayar.ElleHedef != "" && DateTime.TryParse(ayar.ElleHedef, null, System.Globalization.DateTimeStyles.RoundtripKind, out h))
            {
                // Çoktan geçmişse (bilgisayar o arada kapatılıp açıldıysa) yeniden uygulanmaz
                if (h > simdi.AddMinutes(-10)) { elleHedef = h; elleYenidenBaslat = ayar.ElleYeniden; Gunluk.Yaz("Bekleyen yönetici " + (ayar.ElleYeniden ? "yeniden başlatması" : "kapatması") + " geri yüklendi: " + h.ToString("HH:mm")); }
                else { ayar.ElleHedef = ""; try { ayar.Yaz(); } catch { } }
            }
            if (ayar.ErteleTarih == simdi.ToString("yyyy-MM-dd")) { erteleSayisi = ayar.ErteleSayisi; toplamErteleDk = ayar.ToplamErteleDk; gun = simdi.Date; }
        }

        /// <summary>kilit altında çağrılır</summary>
        void KapanmaDurumunuKaydet()
        {
            ayar.ElleHedef = elleHedef?.ToString("o") ?? ""; ayar.ElleYeniden = elleYenidenBaslat;
            ayar.ErteleTarih = gun == DateTime.MinValue ? "" : gun.ToString("yyyy-MM-dd"); ayar.ErteleSayisi = erteleSayisi; ayar.ToplamErteleDk = toplamErteleDk;
            try { ayar.Yaz(); } catch (Exception e) { Gunluk.Yaz("Kapanma durumu kaydedilemedi: " + e.Message); }
        }

        /// <summary>Şu an süren uzun iş sayısı: bakım/onarım işleri ve buradan başlatılan kurulum, yazıcı işleri.</summary>
        int SurenIs()
        {
            int n = 0;
            try { n = Performans.SurenIsSayisi; } catch { }
            lock (isler) n += isler.Count(k => k.Durum == "başladı" || k.Durum == "sırada" || k.Durum == "sürüyor");
            return n;
        }

        static DateTime AcilisZamani()
        {
            try { return DateTime.Now.AddMilliseconds(-(double)Yerel.GetTickCount64()); } catch { return DateTime.Now.AddMilliseconds(-(uint)Environment.TickCount); }
        }

        DateTime? OtomatikHedef(DateTime simdi)
        {
            if (ayar.BugunKapatmaTarihi == simdi.ToString("yyyy-MM-dd")) return null;
            if (ToplantiAktif) return null; // toplantı/etkinlik modu: otomatik kapanma bekler
            var baz = ayar.BugunkuKapanma(simdi);
            if (baz == null) return null;
            var hedef = baz.Value.AddMinutes(toplamErteleDk);
            // Windows kapanma saatinden sonra açıldıysa (akşam ağdan açma, geç gelen öğretmen) 2 saat kapatılmaz.
            var acilis = AcilisZamani();
            if (acilis > hedef && acilis.Date == simdi.Date)
            {
                if (gecGelisGunu != simdi.ToString("yyyy-MM-dd"))
                {
                    gecGelisGunu = simdi.ToString("yyyy-MM-dd");
                    Gunluk.Yaz("Bilgisayar kapanma saatinden sonra açıldı (" + acilis.ToString("HH:mm") + "): 2 saat otomatik kapanmayacak");
                }
                var enGec = acilis.AddHours(2);
                return hedef < enGec ? enGec : hedef;
            }
            // Hizmet kapanma saatinden sonra başladıysa (güncelleme) hemen kapatmayalım, önce uyarı süresi kadar zaman tanıyalım.
            var enErken = baslangic.AddMinutes(ayar.UyariDk + 1);
            return ToplantiSonrasi(hedef < enErken ? enErken : hedef);
        }

        /// <summary>shutdown.exe'yi çalıştırır; çıkış kodu, 3 dakika içinde kapanmazsa günlüğe yazılsın diye saklanır.</summary>
        void KapatKomutu(bool yeniden)
        {
            lock (kilit) { kapaniyor = true; kapatmaKomutu = DateTime.Now; kapatmaKodu = int.MinValue; kapatmaCikti = ""; }
            new Thread(() =>
            {
                string cikti = ""; int kod;
                try { kod = Calistir("shutdown.exe", (yeniden ? "/r" : "/s") + " /f /t 0", true, out cikti); }
                catch (Exception e) { kod = -1; cikti = e.Message; }
                lock (kilit) { kapatmaKodu = kod; kapatmaCikti = cikti; }
            }) { IsBackground = true }.Start();
        }

        void KapanmaKontrol()
        {
            lock (kilit)
            {
                var simdi = DateTime.Now;
                if (kapaniyor)
                {
                    // Kapatma komutu verildi ama bilgisayar hâlâ açık: 3 dakika sonra tekrar denenebilsin
                    if (kapatmaKomutu != DateTime.MinValue && (simdi - kapatmaKomutu).TotalMinutes >= 3)
                    {
                        kapaniyor = false; kapatmaKomutu = DateTime.MinValue;
                        Gunluk.Yaz("Kapatma komutu 3 dakikada sonuç vermedi (shutdown çıkış kodu: " + (kapatmaKodu == int.MinValue ? "bilinmiyor" : kapatmaKodu.ToString()) + (kapatmaCikti != "" ? ", " + Kisalt(kapatmaCikti, 200) : "") + "); durum sıfırlandı");
                    }
                    return;
                }
                if (gun != simdi.Date) { gun = simdi.Date; erteleSayisi = 0; toplamErteleDk = 0; uyariGosterildi = false; bakim.Sifirla(); }

                DateTime? hedef = elleHedef ?? OtomatikHedef(simdi);
                if (hedef == null) { bakim.Sifirla(); return; }
                bool elle = elleHedef != null;
                var kalan = hedef.Value - simdi;

                if (kalan <= TimeSpan.Zero)
                {
                    if (!elle)
                    {
                        // Uzun iş (bakım, kurulum) sürüyorsa otomatik kapanma en çok 2 saat bekler; iş bitince uyarı süresi baştan verilir
                        int suren = SurenIs(); bool ilk = bakim.Bekleme == null, sayiyordu = bakim.Hedef != null;
                        var adim = bakim.Adim(simdi, suren, ayar.UyariDk);
                        if (adim == Sem.Mantik.BakimAdimi.Bekle)
                        {
                            if (ilk || sayiyordu)
                            {
                                bakimSonraki = simdi.AddMinutes(10);
                                Gunluk.Yaz("Otomatik kapanma ertelendi: " + suren + " iş sürüyor (en çok 2 saat beklenecek)");
                                EkranaGonder("UYARI_KAPAT");
                                EkranaGonder("BILDIRIM", "Bakım sürüyor", "Bakım sürüyor. Bitince yeniden uyarılacak, sonra bilgisayar kapanacak.", "1");
                            }
                            else if (simdi >= bakimSonraki) { bakimSonraki = simdi.AddMinutes(10); Gunluk.Yaz("Otomatik kapanma: " + suren + " iş hâlâ sürüyor"); }
                            return;
                        }
                        if (adim == Sem.Mantik.BakimAdimi.Uyar)
                        {
                            if (!sayiyordu) { uyariGosterildi = false; Gunluk.Yaz((suren > 0 ? "2 saat beklendi, " + suren + " iş sürse de" : "Bakım bitti,") + " bilgisayar " + bakim.Hedef.Value.ToString("HH:mm") + " saatinde kapanacak"); }
                            if (!uyariGosterildi && EkranaGonder("UYARI", Math.Max(1, (int)(bakim.Hedef.Value - simdi).TotalSeconds).ToString(), Math.Max(0, ayar.ErteleHak - erteleSayisi).ToString(), ayar.ErteleDk.ToString(),
                                    suren > 0 ? "Mesai bitti, bilgisayar otomatik olarak kapanacak." : "Bakım bitti, bilgisayar otomatik olarak kapanacak.", "0"))
                                uyariGosterildi = true;
                            return;
                        }
                    }
                    bakim.Sifirla();
                    Gunluk.Yaz(elle ? (elleYenidenBaslat ? "Yöneticiden yeniden başlatma" : "Yöneticiden kapatma") : "Otomatik kapanma");
                    bool yeniden = elle && elleYenidenBaslat;
                    if (elle) { elleHedef = null; KapanmaDurumunuKaydet(); } // açılınca tekrar uygulanmasın
                    KapatKomutu(yeniden);
                    return;
                }
                bakim.Sifirla();
                if (!uyariGosterildi && kalan <= TimeSpan.FromMinutes(elle ? 60 : ayar.UyariDk))
                {
                    int hak = elle ? 0 : Math.Max(0, ayar.ErteleHak - erteleSayisi);
                    string neden = elle ? (elleYenidenBaslat ? "Yönetici bu bilgisayarı yeniden başlatıyor." : "Yönetici bu bilgisayarı kapatıyor.")
                                        : "Mesai bitti, bilgisayar otomatik olarak kapanacak.";
                    // 6. alan: yöneticinin elle verdiği kapatma ("Bugün kapanmasın" düğmesi gösterilmez)
                    if (EkranaGonder("UYARI", ((int)kalan.TotalSeconds).ToString(), hak.ToString(), ayar.ErteleDk.ToString(), neden, elle ? "1" : "0"))
                        uyariGosterildi = true;
                }
            }
        }

        string KapanmaMetni()
        {
            lock (kilit)
            {
                var simdi = DateTime.Now;
                if (elleHedef != null) return (elleYenidenBaslat ? "Yeniden başlatma " : "Kapatma ") + elleHedef.Value.ToString("HH:mm");
                if (ayar.BugunKapatmaTarihi == simdi.ToString("yyyy-MM-dd")) return "Bugün kapanmayacak";
                if (bakim.Hedef != null) return bakim.Hedef.Value.ToString("HH:mm");
                if (bakim.Bekleme != null) return "Bakım bitince (en geç " + bakim.Bekleme.Value.AddHours(Sem.Mantik.BakimSonrasi.EnCokSaat).AddMinutes(Math.Max(1, ayar.UyariDk)).ToString("HH:mm") + ")";
                var h = OtomatikHedef(simdi);
                if (h == null) return ayar.OtomatikKapanma ? "Bugün kapanma yok" : "Kapanmaz";
                return h.Value.ToString("HH:mm") + (erteleSayisi > 0 ? " (" + erteleSayisi + " kez ertelendi)" : "");
            }
        }

        // ---------------------------------------------------------------- Ekran (kullanıcı oturumu) tarafı
        bool EkranBagli { get { lock (ekranKilit) return ekranYaz != null; } }

        void EkranBekci()
        {
            if (EkranBagli || (DateTime.Now - sonEkranBaslatma).TotalSeconds < 30) return;
            sonEkranBaslatma = DateTime.Now;
            var exe = Process.GetCurrentProcess().MainModule.FileName;
            Yerel.KullanicidaBaslat(exe, "/ekran");
        }

        void EkranDongu()
        {
            // Birden çok örnek: tanınmayan bir sürecin sürekli bağlanması gerçek ekran sürecinin bağlanmasını engelleyemez
            while (calisiyor)
            {
                NamedPipeServerStream p = null;
                try
                {
                    var g = new PipeSecurity();
                    g.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
                    g.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
                    p = new NamedPipeServerStream(Sabitler.PipeAdi, PipeDirection.InOut, 4, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 4096, 4096, g);
                    p.WaitForConnection();
                    string istemci;
                    if (!BizimSurecMi(p, out istemci))
                    {
                        Gunluk.Yaz("Ekran kanalı: tanınmayan süreç bağlandı, reddedildi (" + istemci + ")");
                        EskiEkraniKapat(p, istemci);
                        p.Dispose(); p = null;
                        Thread.Sleep(200);
                        continue;
                    }
                    var baglanti = p; p = null;
                    new Thread(() => EkranIstemci(baglanti)) { IsBackground = true, Name = "Ekran kanalı" }.Start();
                }
                catch (Exception e) { Gunluk.Yaz("Pipe: " + e.Message); Thread.Sleep(1000); }
                finally { p?.Dispose(); }
            }
        }

        void EkranIstemci(NamedPipeServerStream p)
        {
            StreamWriter yaz = null;
            try
            {
                using (p)
                {
                    var oku = new StreamReader(p, new UTF8Encoding(false));
                    yaz = new StreamWriter(p, new UTF8Encoding(false)) { AutoFlush = true };
                    lock (ekranKilit) ekranYaz = yaz;
                    lock (kilit) uyariGosterildi = false; // yeni açılan ekrana bekleyen uyarıyı tekrar göster
                    DuvarGonder();
                    EkranaGonder("PAYLASIM", ayar.Paylasim ? "1" : "0", Klasorler.Kok);
                    EkranaGonder("KABUK", ayar.KlasikMenu ? "1" : "0");
                    EkranaGonder("TUS_GOSTERGE", ayar.TusGosterge ? "1" : "0", ayar.AltQ ? "1" : "0");
                    ThreadPool.QueueUserWorkItem(_ => { Thread.Sleep(3000); try { BekleyenDuyurular(); } catch { } });
                    string satir;
                    while ((satir = oku.ReadLine()) != null) EkrandanGelen(EkranHatti.Coz(satir));
                }
            }
            catch (Exception e) { Gunluk.Yaz("Pipe: " + e.Message); }
            finally { lock (ekranKilit) if (ekranYaz == yaz) ekranYaz = null; }
        }

        /// <summary>
        /// "Yönet" izinli bilgisayarda (Raporlar kısayolu yonet): dakikada bir rapor bilgisayarına sorar, okunamayan yeni rapor
        /// varsa ekranın köşesinde bildirim çıkar. İzni olmayan bilgisayarda hiçbir şey yapmaz (yalnız dosya okur).
        /// </summary>
        void RaporBildirimDongu()
        {
            var bilinen = new HashSet<string>();
            bool ilk = true;
            while (calisiyor)
            {
                Thread.Sleep(ilk ? 90000 : 60000);
                try
                {
                    var h = Rapor.RaporArsivi.KisayolHedef().Split('|');
                    if (h.Length < 3 || h[2] != "yonet" || ayar.Anahtar == null) { bilinen.Clear(); ilk = true; continue; }
                    var m = new Mesaj("RAPOR_OZET") { ["pencere"] = "1", ["pc"] = Environment.MachineName };
                    var c = h[1].Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase) ? Rapor.RaporArsivi.Isle(m, "") : Ag.Gonder(h[0], ayar.Anahtar, m, 8000);
                    if (c == null || !c.Tamam) continue;
                    var ids = c["ids"].Split(',').Where(x => x != "").ToList();
                    var yeni = ids.Where(x => !bilinen.Contains(x)).ToList();
                    // Açılışta bekleyen varsa bir kez; sonra yalnız yeni gelenler
                    if (yeni.Count > 0)
                    {
                        var metin = ilk ? ids.Count + " rapor kontrol bekliyor" : yeni.Count == 1 ? c["son"] : yeni.Count + " yeni rapor kontrol bekliyor";
                        if (!EkranaGonder("RAPOR_KONTROL", metin, ids.Count.ToString())) continue; // oturum yoksa sonra tekrar
                    }
                    bilinen = new HashSet<string>(ids); ilk = false;
                }
                catch { }
            }
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetNamedPipeClientProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle boru, out uint pid);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(uint erisim, bool miras, uint pid);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern bool QueryFullProcessImageName(IntPtr surec, uint bayrak, StringBuilder ad, ref uint boy);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        /// <summary>Kanala bağlanan sürecin yolu: hizmetle aynı Sem.exe mi.</summary>
        /// <summary>
        /// Güncellemede çalışan exe "Sem.exe.eski" adını alır; güncellemeden önce açılmış ekran süreci o adla bağlanmaya çalışır,
        /// reddedilir ama "tek ekran" kilidini tuttuğu için yenisi de açılamaz ("Ekranda açık oturum yok", telefondan gelen dosya reddedilir).
        /// Kurulum klasöründeki eski Sem sürecini kapatır; bekçi 30 sn içinde yenisini açar.
        /// </summary>
        void EskiEkraniKapat(PipeStream p, string yol)
        {
            try
            {
                if (string.IsNullOrEmpty(yol) || !Path.IsPathRooted(yol)) return;
                var ad = Path.GetFileName(yol);
                bool eski = string.Equals(Path.GetDirectoryName(Path.GetFullPath(yol)), Path.GetFullPath(AjanAyar.KurulumKlasoru).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)
                            && ad.StartsWith("Sem.exe", StringComparison.OrdinalIgnoreCase) && ad.EndsWith(".eski", StringComparison.OrdinalIgnoreCase);
                if (!eski) return;
                uint pid; if (!GetNamedPipeClientProcessId(p.SafePipeHandle, out pid)) return;
                using (var sur = Process.GetProcessById((int)pid))
                {
                    // Yalnız doğrulanan eski ekran bağlantısına çıkış isteği gönder.
                    // Böylece NotifyIcon, süreç ve tek örnek kilidi kapanmadan kaldırılır.
                    try
                    {
                        var cik = Encoding.UTF8.GetBytes(EkranHatti.Paketle(new[] { "CIK" }) + "\n");
                        p.WriteAsync(cik, 0, cik.Length).Wait(500);
                    }
                    catch (IOException) { }
                    catch (AggregateException) { }
                    if (!sur.WaitForExit(3000))
                    {
                        Gunluk.Yaz("Eski ekran çıkış isteğine yanıt vermedi, zorla kapatılıyor");
                        sur.Kill();
                        sur.WaitForExit(5000);
                    }
                }
                sonEkranBaslatma = DateTime.MinValue;
                Gunluk.Yaz("Ekran kanalı: güncellemeden kalan eski ekran süreci kapatıldı, yenisi açılıyor");
            }
            catch (Exception e) { Gunluk.Yaz("Eski ekran süreci kapatılamadı: " + e.Message); }
        }

        internal static bool BizimSurecMi(PipeStream p, out string yol)
        {
            yol = "?";
            try
            {
                uint pid;
                if (!GetNamedPipeClientProcessId(p.SafePipeHandle, out pid)) return false;
                yol = "pid " + pid;
                var h = OpenProcess(0x1000 /*PROCESS_QUERY_LIMITED_INFORMATION*/, false, pid);
                if (h == IntPtr.Zero) return false;
                try
                {
                    var sb = new StringBuilder(1024); uint n = (uint)sb.Capacity;
                    if (!QueryFullProcessImageName(h, 0, sb, ref n)) return false;
                    yol = sb.ToString();
                }
                finally { CloseHandle(h); }
                string ben; using (var b = Process.GetCurrentProcess()) ben = b.MainModule.FileName;
                return string.Equals(Path.GetFullPath(yol), Path.GetFullPath(ben), StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        public bool EkranaGonder(params string[] parcalar)
        {
            // Toplantı modu: gelen dosya kartı çıkmaz, dosya Sem Dosyalar'a sessizce konur; toplantı bitince tek özet
            if (parcalar.Length > 2 && parcalar[0] == "GELDI" && ToplantiAktif) { ToplantiDosyaSay(parcalar[1], parcalar[2]); return true; }
            lock (ekranKilit)
            {
                if (ekranYaz == null) return false;
                try
                {
                    // Ekran süreci askıda kalırsa (boru tamponu dolu) yazma sonsuza dek beklemesin: 5 sn sonra bağlantı kesilir,
                    // bekçi ekranı yeniden açar. Böylece kapanma denetimi ve TCP komutları kilitlenmez.
                    var t = ekranYaz.WriteLineAsync(EkranHatti.Paketle(parcalar));
                    if (t.Wait(5000)) return true;
                    Gunluk.Yaz("Ekran kanalı: ekran süreci cevap vermiyor, bağlantı kesildi");
                    try { ekranYaz.BaseStream.Dispose(); } catch { }
                    ekranYaz = null; return false;
                }
                catch { ekranYaz = null; return false; }
            }
        }

        readonly List<DateTime> sorunZamanlari = new List<DateTime>();

        void EkrandanGelen(string[] p)
        {
            if (p.Length == 0) return;
            switch (p[0])
            {
                case "MERHABA":
                    // Güncellemeden sonra eski sürümde kalan ekran tarafı kapansın, bekçi yenisini açar.
                    if (p.Length < 2 || p[1] != Sabitler.Surum) { sonEkranBaslatma = DateTime.MinValue; EkranaGonder("CIK"); }
                    break;
                case "RESIM":
                {
                    BekleyenResim b;
                    lock (bekleyenResim) bekleyenResim.TryGetValue(p.Length > 1 ? p[1] : "", out b);
                    if (b != null) { b.Veri = p.Length > 2 ? p[2] : ""; b.Hata = p.Length > 3 ? p[3] : ""; b.Olay.Set(); }
                    break;
                }
                case "CEVAP":
                    paylasim?.CevapGeldi(p.Length > 1 ? p[1] : "", p.Length > 2 ? p[2] : "0");
                    break;
                case "OKUNDU":
                    if (p.Length < 2 || p[1] == "") break;
                    lock (okunan)
                    {
                        okunan.Add(p[1] + "|" + DateTime.Now.ToString("s"));
                        if (okunan.Count > 100) okunan.RemoveRange(0, okunan.Count - 100);
                        try { Directory.CreateDirectory(AjanAyar.Klasor); File.WriteAllLines(AjanAyar.OkunanDosya, okunan); } catch { }
                    }
                    break;
                case "ERTELE":
                    lock (kilit)
                    {
                        if (elleHedef == null && erteleSayisi < ayar.ErteleHak)
                        {
                            var baz = ayar.BugunkuKapanma(DateTime.Now);
                            toplamErteleDk = bakim.Hedef != null && baz != null ? Sem.Mantik.BakimSonrasi.ErteleToplami(baz.Value, DateTime.Now, toplamErteleDk, ayar.ErteleDk) : toplamErteleDk + ayar.ErteleDk;
                            erteleSayisi++; uyariGosterildi = false; bakim.Sifirla();
                            KapanmaDurumunuKaydet();
                            Gunluk.Yaz("Kapanma ertelendi (" + erteleSayisi + ")");
                        }
                    }
                    break;
                case "SORUN":
                {
                    // 5. alan: ekranın verdiği kimlik; aynı bildirim tekrar gelirse (yeniden deneme) ikinci kez kaydedilmez
                    string not = p.Length > 1 ? p[1] : "", resim = p.Length > 2 ? p[2] : "", kim = p.Length > 3 ? p[3] : "", istemciId = p.Length > 4 ? p[4] : "", ip;
                    // Sınır: not 4000 karakter, ekran görüntüsü ~6 MB; saatte en çok 20 bildirim (disk dolmasın)
                    if (not.Length > 4000) not = not.Substring(0, 4000);
                    if (resim.Length > 8000000) resim = "";
                    lock (sorunZamanlari)
                    {
                        sorunZamanlari.RemoveAll(x => (DateTime.Now - x).TotalHours > 1);
                        bool tekrar; lock (sorunlar) tekrar = istemciId != "" && sorunlar.ContainsKey(istemciId);
                        if (!tekrar && sorunZamanlari.Count >= 20) { EkranaGonder("SORUN_SONUC", "0", istemciId); break; }
                        if (!tekrar) sorunZamanlari.Add(DateTime.Now);
                    }
                    lock (kilit) ip = ayar.YaziciIp;
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        string id = null;
                        lock (sorunlar)
                        {
                            if (istemciId != "" && sorunlar.TryGetValue(istemciId, out id)) { EkranaGonder("SORUN_SONUC", "1", istemciId); return; }
                            try { id = SorunBildir.Kaydet(not, resim, kim); if (istemciId != "") { sorunlar[istemciId] = id; if (sorunlar.Count > 50) sorunlar.Remove(sorunlar.Keys.First()); } }
                            catch (Exception e) { Gunluk.Yaz("Sorun bildir: " + e.Message); }
                        }
                        EkranaGonder("SORUN_SONUC", id != null ? "1" : "0", istemciId);
                        if (id != null) try { SorunBildir.Ekle(id, ip); } catch (Exception e) { Gunluk.Yaz("Sorun bildir (ek bilgi): " + e.Message); }
                        // "Yavaş" bildirimi önce kaydedilir (yeniden başlatılsa da kaybolmaz), ölçüm sonra eklenir
                        if (id != null && not == SorunBildir.YavasNotu) try { SorunBildir.OlcumEkle(id, Performans.SuAnOlc(30), kim); } catch (Exception e) { Gunluk.Yaz("Yavaşlık ölçümü: " + e.Message); }
                    });
                    break;
                }
                case "IS_YAPILDI":
                    IsYapildi(p.Length > 1 ? p[1] : "", p.Length > 2 ? p[2] : "");
                    break;
                case "IPTAL":
                {
                    // Şifre denemesi sınırlı: 5 yanlış → 5 dakika kilit
                    if (DateTime.Now < iptalKilitBitis)
                    {
                        EkranaGonder("IPTAL_SONUC", "2", Math.Max(1, (int)Math.Ceiling((iptalKilitBitis - DateTime.Now).TotalMinutes)).ToString());
                        break;
                    }
                    bool dogru = p.Length > 1 && ayar.Anahtar != null && Sifreleme.Esit(Sifreleme.AnahtarUret(p[1]), ayar.Anahtar);
                    if (!dogru && ++iptalHata >= 5)
                    {
                        iptalHata = 0; iptalKilitBitis = DateTime.Now.AddMinutes(5);
                        Gunluk.Yaz("Kapanma iptali: 5 kez yanlış şifre girildi, 5 dakika kilitlendi");
                        EkranaGonder("IPTAL_SONUC", "2", "5");
                        break;
                    }
                    if (dogru) iptalHata = 0;
                    if (dogru)
                    {
                        lock (kilit)
                        {
                            ayar.BugunKapatmaTarihi = DateTime.Now.ToString("yyyy-MM-dd");
                            elleHedef = null; uyariGosterildi = false; bakim.Sifirla();
                            KapanmaDurumunuKaydet();
                        }
                        Gunluk.Yaz("Kapanma yönetici şifresiyle bugün için iptal edildi");
                    }
                    EkranaGonder("IPTAL_SONUC", dogru ? "1" : "0");
                    break;
                }
            }
        }

        // ---------------------------------------------------------------- Ağ keşfi (UDP)
        void KesifDongu()
        {
            while (calisiyor)
            {
                try
                {
                    udp = new UdpClient();
                    // Bağlantı noktası yalnız bu hizmete ait: bir kullanıcı programı aynı noktayı açıp keşfe sahte cevap veremesin
                    udp.ExclusiveAddressUse = true;
                    udp.Client.Bind(new IPEndPoint(IPAddress.Any, Sabitler.KesifPort));
                    while (calisiyor)
                    {
                        var uzak = new IPEndPoint(IPAddress.Any, 0);
                        var b = udp.Receive(ref uzak);
                        if (Encoding.UTF8.GetString(b) != Sabitler.KesifSoru) continue;
                        var cevap = Encoding.UTF8.GetBytes(Kesif.Cevap(Environment.MachineName, ayar.Isim, ayar.Grup, ayar.Yonetici, ayar.Simge, ayar.GrupAd));
                        udp.Send(cevap, cevap.Length, uzak);
                    }
                }
                catch (Exception e) { if (calisiyor) { Gunluk.Yaz("UDP: " + e.Message); Thread.Sleep(3000); } }
                finally { try { udp?.Close(); } catch { } }
            }
        }

        // ---------------------------------------------------------------- Komutlar (TCP)
        void TcpDongu()
        {
            int mesgul = 0;
            while (calisiyor)
            {
                try
                {
                    tcp = new TcpListener(IPAddress.Any, Sabitler.TcpPort);
                    tcp.Start();
                    if (mesgul > 0) Gunluk.Yaz("TCP: bağlantı noktası açıldı");
                    mesgul = 0;
                    while (calisiyor)
                    {
                        var c = tcp.AcceptTcpClient();
                        new Thread(() => Karsila(c)) { IsBackground = true }.Start();
                    }
                }
                catch (SocketException e) when (e.SocketErrorCode == SocketError.AddressAlreadyInUse && calisiyor)
                {
                    // Güncellemeden sonra eski hizmet süreci kapanamayıp bağlantı noktasını tutuyorsa panel bilgisayarı
                    // kapalı görür. 10 saniye beklenir, hâlâ meşgulse eski Sem hizmet süreci kapatılır.
                    if (mesgul == 0) Gunluk.Yaz("TCP: bağlantı noktası meşgul, eski süreç bekleniyor");
                    if (++mesgul == 4) EskiHizmetleriKapat();
                    Thread.Sleep(3000);
                }
                catch (Exception e) { if (calisiyor) { Gunluk.Yaz("TCP: " + e.Message); Thread.Sleep(3000); } }
            }
        }

        static void EskiHizmetleriKapat()
        {
            var ben = Process.GetCurrentProcess();
            foreach (var p in Process.GetProcessesByName("Sem"))
            {
                try
                {
                    // Hizmetler 0. oturumda çalışır; ekran ve panel kullanıcının oturumundadır, onlara dokunulmaz
                    if (p.Id == ben.Id || p.SessionId != ben.SessionId) continue;
                    // Güncelleyici (ProgramData\Sem\guncelle\Sem.exe) ayrı yoldan çalışır; yalnız aynı dosyadan çalışan eski hizmet
                    string yol; try { yol = p.MainModule.FileName; } catch { continue; }
                    if (!string.Equals(yol, ben.MainModule.FileName, StringComparison.OrdinalIgnoreCase)) continue;
                    p.Kill(); p.WaitForExit(5000);
                    Gunluk.Yaz("TCP: bağlantı noktasını tutan eski Sem süreci kapatıldı (" + p.Id + ")");
                }
                catch (Exception e) { Gunluk.Yaz("TCP: eski süreç kapatılamadı: " + e.Message); }
            }
        }

        int baglantiSayisi;
        const int IpBasinaBaglanti = 12;
        readonly Dictionary<string, int> ipBaglanti = new Dictionary<string, int>();
        DateTime sonBuyukUyari = DateTime.MinValue;

        void Karsila(TcpClient c)
        {
            using (c)
            {
                if (Interlocked.Increment(ref baglantiSayisi) > Sabitler.EnFazlaBaglanti)
                {
                    Interlocked.Decrement(ref baglantiSayisi);
                    return; // çok fazla eş zamanlı bağlantı: yenisi hemen kapatılır
                }
                string uzakIp = "";
                try { uzakIp = ((IPEndPoint)c.Client.RemoteEndPoint).Address.ToString(); } catch { }
                // Tek adres bütün bağlantı yuvalarını tutup paneli dışarıda bırakamasın
                bool ipSiniri;
                lock (ipBaglanti) { int n; ipBaglanti.TryGetValue(uzakIp, out n); ipSiniri = n >= IpBasinaBaglanti; if (!ipSiniri) ipBaglanti[uzakIp] = n + 1; }
                if (ipSiniri) { Interlocked.Decrement(ref baglantiSayisi); return; }
                try
                {
                    // Şifre doğrulanana kadar kısa süre ve küçük çerçeve
                    c.ReceiveTimeout = 15000; c.SendTimeout = 120000;
                    var s = c.GetStream();
                    var nonce = new byte[16];
                    using (var r = new RNGCryptoServiceProvider()) r.GetBytes(nonce);
                    s.Write(nonce, 0, 16);
                    byte[] paket;
                    try { paket = Ag.CerceveOku(s, Sabitler.OnCerceve); }
                    catch (InvalidDataException)
                    {
                        if ((DateTime.Now - sonBuyukUyari).TotalMinutes > 10) { sonBuyukUyari = DateTime.Now; Gunluk.Yaz("Bağlantı: şifre doğrulanmadan büyük veri geldi, kapatıldı (" + uzakIp + ")"); }
                        return;
                    }
                    // Cevap, isteği açan anahtarla şifrelenir (SIFRE komutu anahtarı değiştirse de yönetici cevabı okuyabilsin)
                    var anahtar = ayar.Anahtar;
                    Mesaj istek;
                    try
                    {
                        if (anahtar == null) throw new CryptographicException();
                        istek = Mesaj.Coz(Sifreleme.Ac(anahtar, nonce, "Y", paket));
                    }
                    catch (CryptographicException)
                    {
                        Thread.Sleep(300); // ağdan şifre denemesi yavaşlasın
                        Ag.CerceveYaz(s, new byte[] { 0 }); // yönetici "şifre uyuşmuyor" anlasın
                        return;
                    }
                    c.ReceiveTimeout = 120000;
                    if (istek.Komut == "_BUYUK")
                    {
                        // Büyük veri ancak şifre doğrulandıktan sonra okunur
                        int boyut;
                        if (!int.TryParse(istek["boyut"], out boyut) || boyut < 64 || boyut > Sabitler.MaxCerceve) return;
                        Ag.CerceveYaz(s, Sifreleme.Kilitle(anahtar, nonce, "AB", Mesaj.Basari().Paketle()));
                        var govde = Ag.CerceveOku(s, boyut);
                        if (govde.Length != boyut) return;
                        try { istek = Mesaj.Coz(Sifreleme.Ac(anahtar, nonce, "YB", govde)); }
                        catch (CryptographicException) { return; }
                        govde = null;
                    }
                    paket = null;
                    Mesaj cevap;
                    try { cevap = Isle(istek, c); }
                    catch (Exception e) { cevap = Mesaj.Hata(e.Message); }
                    Ag.CerceveYaz(s, Sifreleme.Kilitle(anahtar, nonce, "A", cevap.Paketle()));
                }
                catch (IOException e) { AgHatasi(e); }
                catch (SocketException e) { AgHatasi(e); }
                catch (Exception e) { Gunluk.Yaz("Bağlantı: " + e.Message); }
                finally
                {
                    Interlocked.Decrement(ref baglantiSayisi);
                    lock (ipBaglanti) { int n; if (ipBaglanti.TryGetValue(uzakIp, out n)) { if (n <= 1) ipBaglanti.Remove(uzakIp); else ipBaglanti[uzakIp] = n - 1; } }
                }
            }
        }

        // Ağ hataları (bağlantı koptu, zaman aşımı) çok tekrarlanır: yalnız kısa metin, aynısı 10 dakikada bir
        string sonAgHatasi = ""; DateTime sonAgHatasiZaman = DateTime.MinValue;
        void AgHatasi(Exception e)
        {
            var m = e.Message;
            if (m == sonAgHatasi && (DateTime.Now - sonAgHatasiZaman).TotalMinutes < 10) return;
            sonAgHatasi = m; sonAgHatasiZaman = DateTime.Now;
            Gunluk.Yaz("Bağlantı: " + m);
        }

        Mesaj Isle(Mesaj m, TcpClient c)
        {
            // Raporlar penceresinden (kullanıcı oturumundan) iletilen istek yalnız rapor komutu olabilir; yönetim komutu çalıştırılmaz
            if (m["pencere"] == "1" && Array.IndexOf(Paylasim.PencereKomutlari, m.Komut) < 0)
            {
                Gunluk.Yaz("Pencereden gelen izinsiz komut reddedildi: " + m.Komut);
                return Mesaj.Hata("Yetki yok");
            }
            try { Denetim.Yaz(m, c); } catch { }
            if (m.Komut.StartsWith("PAYLAS_") || m.Komut.StartsWith("ORTAK_"))
            {
                string ip = "";
                try { var ep = (IPEndPoint)c.Client.RemoteEndPoint; ip = (ep.Address.IsIPv4MappedToIPv6 ? ep.Address.MapToIPv4() : ep.Address).ToString(); } catch { }
                return paylasim.Isle(m, ip) ?? Mesaj.Hata("Bilinmeyen komut: " + m.Komut);
            }
            if (m.Komut.StartsWith("RAPOR_"))
            {
                // Rapor yetkisi gönderenin gerçek adresinden bulunur
                string rip = "?";
                try { var ep = (IPEndPoint)c.Client.RemoteEndPoint; rip = (ep.Address.IsIPv4MappedToIPv6 ? ep.Address.MapToIPv4() : ep.Address).ToString(); } catch { }
                return Rapor.RaporArsivi.Isle(m, rip) ?? Mesaj.Hata("Bilinmeyen komut: " + m.Komut);
            }
            switch (m.Komut)
            {
                case "DURUM": return Durum(c);

                case "KIMLIK":
                    AyarDegistir(a => { a.GorunenAd = m["gorunen"]; a.Grup = m["grup"]; a.Simge = m["simge"]; if (m.Alan.ContainsKey("grup_ad")) a.GrupAd = m["grup_ad"]; });
                    if (ayar.DuvarKip != "") { DuvarGonder(); kilitGunu = DateTime.MinValue; }
                    return Mesaj.Basari("Ad kaydedildi");

                case "DUYURU":
                {
                    if (ToplantiAktif)
                    {
                        DuyuruBiriktir(m["metin"], m["baslik"], m["id"]);
                        var tr = Mesaj.Basari("Toplantı modu: bitince gösterilecek"); tr["bekliyor"] = "1";
                        return tr;
                    }
                    if (EkranaGonder("DUYURU", m["metin"], m["baslik"], m["id"])) return Mesaj.Basari("Duyuru ekrana geldi");
                    // Oturum yok (ya da ekran tarafı henüz bağlanmadı): diske yazılır, ekran bağlanınca gösterilir
                    DuyuruBiriktir(m["metin"], m["baslik"], m["id"]);
                    var r = Mesaj.Basari("Oturum açılınca gösterilecek"); r["bekliyor"] = "1";
                    return r;
                }

                case "EKRAN_RESMI":
                {
                    if (!ayar.EkranIzni) return Mesaj.Hata("Ekran görme kapalı");
                    var r = EkranResmi(m["genislik"], "72", false);
                    // "goster=1": yönetici ekranı açıkça büyüttü (arka plandaki küçük önizlemeler değil). Kullanıcıya köşede kısa
                    // bir işaret çıkar; en çok 10 dakikada bir.
                    if (r.Tamam && m["goster"] == "1")
                    {
                        bool goster; lock (kilit) { goster = (DateTime.Now - sonIzlendi).TotalMinutes >= 10; if (goster) sonIzlendi = DateTime.Now; }
                        if (goster) EkranaGonder("IZLENDI", "Yönetici ekranı görüntüledi");
                    }
                    return r;
                }

                case "UZAK_KARE":
                {
                    if (!ayar.EkranIzni) return Mesaj.Hata("Ekran görme kapalı");
                    bool yeni; lock (kilit) { yeni = uzakSon == DateTime.MinValue; uzakSon = DateTime.Now; }
                    if (yeni) EkranaGonder("UZAK", "1");
                    return EkranResmi(m["genislik"], m["kalite"] != "" ? m["kalite"] : "60", true, m["temel"]);
                }

                case "UZAK_GIRDI":
                    if (!ayar.EkranIzni) return Mesaj.Hata("Ekran görme kapalı");
                    lock (kilit) uzakSon = DateTime.Now;
                    return EkranaGonder("GIRDI", m["olaylar"]) ? Mesaj.Basari() : Mesaj.Hata("Ekranda açık oturum yok");

                case "UZAK_BITTI":
                    lock (kilit) uzakSon = DateTime.MinValue;
                    EkranaGonder("UZAK", "0");
                    return Mesaj.Basari();

                case "ENVANTER": return Envanter.Topla();

                case "PROGRAM_DURUM": return Programlar.Durum(m["adlar"]);

                case "PROGRAM_KALDIR":
                {
                    var ad = m["ad"];
                    if (string.IsNullOrWhiteSpace(ad)) return Mesaj.Hata("Program adı yok");
                    var isId = Arkaplan("Kaldır: " + ad, () => Programlar.Kaldir(ad), wingetSirasi);
                    return Basladi("Kaldırma başladı, sonucu Etkinlik sayfasında görünecek", isId);
                }

                case "PROGRAM_WINGET":
                {
                    var id = m["id"]; var ad = m["ad"]; var islem = m["islem"] == "guncelle" ? "upgrade" : "install";
                    if (!System.Text.RegularExpressions.Regex.IsMatch(id, @"^[A-Za-z0-9.\-_+]+$")) return Mesaj.Hata("Geçersiz paket");
                    if (Programlar.Winget() == null) return Mesaj.Hata("Bu bilgisayarda winget (Uygulama Yükleyicisi) yok");
                    bool sirada = wingetSirasi.CurrentCount == 0;
                    var isId = Arkaplan((islem == "upgrade" ? "Güncelleme: " : "Kurulum: ") + ad, () => Programlar.WingetCalistir(islem, id), wingetSirasi);
                    return Basladi((islem == "upgrade" ? "Güncelleme" : "Kurulum") + (sirada ? " sıraya alındı (önceki iş bitince başlayacak)" : " başladı") + ", sonucu Etkinlik sayfasında görünecek", isId);
                }

                case "PROGRAM_TOPLU":
                {
                    // Birden çok kurma/güncelleme/kaldırma tek istekte: tek iş olarak sırayla yapılır.
                    // Satır: islem (kur/guncelle/kaldir) \t paket kimliği \t ad
                    var liste = m["liste"].Split('\n').Select(x => x.Split('\t')).Where(x => x.Length >= 3 && x[2].Trim() != "").ToList();
                    if (liste.Count == 0) return Mesaj.Hata("Program listesi boş");
                    if (liste.Any(x => x[0] != "kaldir" && !System.Text.RegularExpressions.Regex.IsMatch(x[1], @"^[A-Za-z0-9.\-_+]+$"))) return Mesaj.Hata("Geçersiz paket");
                    if (liste.Any(x => x[0] != "kaldir") && Programlar.Winget() == null) return Mesaj.Hata("Bu bilgisayarda winget (Uygulama Yükleyicisi) yok");
                    bool sirada = wingetSirasi.CurrentCount == 0;
                    var isId = Arkaplan("Programlar (" + liste.Count + ")", () =>
                    {
                        var sonuclar = new List<string>(); int hata = 0;
                        foreach (var x in liste)
                        {
                            string s;
                            try { s = x[0] == "kaldir" ? Programlar.Kaldir(x[2]) : Programlar.WingetCalistir(x[0] == "guncelle" ? "upgrade" : "install", x[1]); }
                            catch (Exception e) { s = "HATA: " + e.Message; }
                            if ((s ?? "").StartsWith("HATA")) { hata++; s = s.Substring(4).TrimStart(':', ' '); sonuclar.Add(x[2] + ": hata, " + s); }
                            else sonuclar.Add(x[2] + ": " + s);
                        }
                        return (hata == liste.Count ? "HATA: " : "") + string.Join("; ", sonuclar);
                    }, wingetSirasi);
                    return Basladi(liste.Count + " program işlemi " + (sirada ? "sıraya alındı" : "başladı") + ", sonucu Etkinlik sayfasında görünecek", isId);
                }

                case "SORUN_COZULDU":
                {
                    // Yönetici bildirilen sorunu gördü ya da çözdü: bildiren öğretmenin ekranında kısa bildirim
                    bool goruldu = m["durum"] == "goruldu";
                    var metin = goruldu ? "Bildirdiğiniz sorun görüldü, ilgileniliyor" : "Bildirdiğiniz sorun çözüldü";
                    if (m["not"] != "") metin += ": " + Kisalt(m["not"], 120);
                    if (EkranaGonder("DUYURU", metin, "Sorun bildirimi", "sorun" + DateTime.Now.Ticks)) return Mesaj.Basari("Bildirim ekrana geldi");
                    DuyuruBiriktir(metin, "Sorun bildirimi", "sorun" + DateTime.Now.Ticks);
                    var r = Mesaj.Basari("Oturum açılınca gösterilecek"); r["bekliyor"] = "1";
                    return r;
                }

                case "SABAH_PLANI":
                    lock (kilit)
                    {
                        ayar.SabahSaat = m["saat"]; ayar.SabahGunler = m["gunler"]; ayar.SabahMacler = m["macler"];
                        if (m.Alan.ContainsKey("saatler")) ayar.SabahSaatler = m["saatler"];
                        if (m.Alan.ContainsKey("acilis")) ayar.SabahAcilis = m["acilis"] == "1";
                        ayar.Yaz();
                    }
                    if (ayar.SabahMacler != "" && !ayar.WolHazir) WolHazirla();
                    return Mesaj.Basari(ayar.SabahMacler == "" ? "Sabah açılma kapatıldı" : "Sabah açılma kaydedildi");

                case "KILITLE":
                    if (EkranaGonder("KILITLE")) return Mesaj.Basari("Kilitlendi");
                    return OturumVar() ? Mesaj.Hata("Ekran tarafı bağlı değil, biraz sonra tekrar deneyin") : Mesaj.Basari("Oturum açık değil, zaten kilitli");

                case "KAPAT":
                {
                    int gecikme; int.TryParse(m["gecikme"], out gecikme);
                    bool yeniden = m["tip"] == "yeniden";
                    int suren = SurenIs();
                    var isNotu = suren > 0 ? " (dikkat: " + suren + " iş sürüyordu, yarıda kaldı)" : "";
                    if (gecikme <= 0)
                    {
                        lock (kilit) { kapaniyor = true; elleHedef = null; KapanmaDurumunuKaydet(); }
                        Gunluk.Yaz("Yönetici hemen " + (yeniden ? "yeniden başlattı" : "kapattı") + (suren > 0 ? ", " + suren + " iş sürüyordu" : ""));
                        new Thread(() => { Thread.Sleep(1500); KapatKomutu(yeniden); }) { IsBackground = true }.Start();
                        return Mesaj.Basari((yeniden ? "Yeniden başlatılıyor" : "Kapatılıyor") + isNotu);
                    }
                    lock (kilit) { elleHedef = DateTime.Now.AddSeconds(gecikme); elleYenidenBaslat = yeniden; uyariGosterildi = false; KapanmaDurumunuKaydet(); }
                    EkranaGonder("UYARI_KAPAT");
                    KapanmaKontrol();
                    bool gosterildi; lock (kilit) gosterildi = uyariGosterildi;
                    string uyariMetni = gosterildi ? "ekranda uyarı gösterildi"
                        : gecikme > 3600 ? "uyarı kapanmadan 1 saat önce çıkacak"
                        : OturumVar() ? "uyarı gösterilemedi (ekran tarafı bağlı değil)" : "oturum açık değil, uyarı gösterilmedi";
                    return Mesaj.Basari((yeniden ? "Yeniden başlatma " : "Kapatma ") + SureMetni(gecikme) + " sonra, " + uyariMetni + (suren > 0 ? " (şu an " + suren + " iş sürüyor)" : ""));
                }

                case "KAPAT_IPTAL":
                {
                    var iptal = new List<string>();
                    lock (kilit)
                    {
                        var simdi = DateTime.Now;
                        if (elleHedef != null) { iptal.Add(elleYenidenBaslat ? "yönetici yeniden başlatması" : "yönetici kapatması"); elleHedef = null; }
                        // Bugünkü otomatik kapanma: uyarısı çıktıysa, yaklaştıysa ya da bakım yüzünden bekliyorsa o da iptal
                        var oto = OtomatikHedef(simdi);
                        if (oto != null && (bakim.Bekleme != null || (uyariGosterildi && iptal.Count == 0) || oto.Value - simdi <= TimeSpan.FromMinutes(Math.Max(15, ayar.UyariDk + 1))))
                        {
                            ayar.BugunKapatmaTarihi = simdi.ToString("yyyy-MM-dd");
                            iptal.Add("bugünkü otomatik kapanma (" + oto.Value.ToString("HH:mm") + ")");
                            bakim.Sifirla();
                        }
                        uyariGosterildi = false;
                        KapanmaDurumunuKaydet();
                    }
                    EkranaGonder("UYARI_KAPAT");
                    if (iptal.Count == 0) { var o = KapanmaMetni(); return Mesaj.Basari("Bekleyen kapatma yoktu (" + o + ")"); }
                    Gunluk.Yaz("İptal edildi: " + string.Join(", ", iptal));
                    var r = Mesaj.Basari("İptal edildi: " + string.Join(" ve ", iptal));
                    r["iptal"] = string.Join(";", iptal);
                    return r;
                }

                case "BUGUN_KAPATMA":
                {
                    // "iptal=1": yöneticinin verdiği bekleyen kapatma da iptal edilir (tek istekte; önceden ayrı KAPAT_IPTAL gidiyordu)
                    bool elleIptal = false;
                    lock (kilit)
                    {
                        ayar.BugunKapatmaTarihi = m["deger"] == "1" ? DateTime.Now.ToString("yyyy-MM-dd") : "";
                        if (m["deger"] == "1" && m["iptal"] == "1") { elleIptal = elleHedef != null; elleHedef = null; bakim.Sifirla(); }
                        ayar.Yaz(); uyariGosterildi = false;
                        if (elleIptal) KapanmaDurumunuKaydet();
                    }
                    EkranaGonder("UYARI_KAPAT");
                    return Mesaj.Basari(m["deger"] == "1" ? "Bugün otomatik kapanmayacak" + (elleIptal ? ", bekleyen kapatma da iptal edildi" : "") : "Bugün normal saatinde kapanacak");
                }

                case "AYAR":
                    lock (kilit)
                    {
                        for (int g = 0; g < 7; g++) if (m.Alan.ContainsKey("kapanma_" + AjanAyar.GunKod[g])) ayar.Kapanma[g] = m["kapanma_" + AjanAyar.GunKod[g]];
                        int v;
                        if (int.TryParse(m["uyari_dk"], out v) && v >= 1 && v <= 30) ayar.UyariDk = v;
                        if (int.TryParse(m["ertele_dk"], out v) && v >= 1 && v <= 120) ayar.ErteleDk = v;
                        if (int.TryParse(m["ertele_hak"], out v) && v >= 0 && v <= 10) ayar.ErteleHak = v;
                        if (m.Alan.ContainsKey("otomatik")) ayar.OtomatikKapanma = m["otomatik"] == "1";
                        if (m.Alan.ContainsKey("oto_guncelle")) ayar.OtoGuncelle = m["oto_guncelle"] == "1";
                        if (m.Alan.ContainsKey("paylasim")) ayar.Paylasim = m["paylasim"] == "1";
                        if (m.Alan.ContainsKey("telefon")) ayar.Telefon = m["telefon"] == "1";
                        if (m.Alan.ContainsKey("ekran_izni")) ayar.EkranIzni = m["ekran_izni"] == "1";
                        if (m.Alan.ContainsKey("mesaj_yanit")) ayar.MesajYanit = m["mesaj_yanit"] == "1";
                        if (m.Alan.ContainsKey("klasik_menu")) ayar.KlasikMenu = m["klasik_menu"] == "1";
                        if (m.Alan.ContainsKey("tus_gosterge")) ayar.TusGosterge = m["tus_gosterge"] == "1";
                        if (m.Alan.ContainsKey("alt_q")) ayar.AltQ = m["alt_q"] == "1";
                        // Panelin çalıştığı bilgisayar (Müdür): internet karnesi, ağ radarı, yazıcı sayacı burada tutulur
                        if (m.Alan.ContainsKey("yonetici")) ayar.Yonetici = m["yonetici"] == "1";
                        if (m.Alan.ContainsKey("yazici_kilit")) { ayar.YaziciKilit = m["yazici_kilit"] == "1"; sonYaziciKontrol = DateTime.MinValue; }
                        if (m["yazici_ip"] != "" && IPAddress.TryParse(m["yazici_ip"], out _)) ayar.YaziciIp = m["yazici_ip"];
                        ayar.Yaz(); uyariGosterildi = false;
                    }
                    EkranaGonder("UYARI_KAPAT");
                    EkranaGonder("PAYLASIM", ayar.Paylasim ? "1" : "0", Klasorler.Kok);
                    EkranaGonder("KABUK", ayar.KlasikMenu ? "1" : "0");
                    EkranaGonder("TUS_GOSTERGE", ayar.TusGosterge ? "1" : "0", ayar.AltQ ? "1" : "0");
                    return Mesaj.Basari("Ayarlar kaydedildi");

                case "DUVAR":
                {
                    Directory.CreateDirectory(AjanAyar.OrtakKlasor);
                    using (var ms = new MemoryStream(m.Veri))
                    using (var img = Image.FromStream(ms))
                        img.Save(AjanAyar.DuvarKagidi, ImageFormat.Png);
                    AyarDegistir(a => { if (m.Alan.ContainsKey("koru")) a.DuvarKoru = m["koru"] == "1"; a.DuvarKip = ""; });
                    DuvarGonder();
                    if (m["kilit"] == "1") KilitEkrani(AjanAyar.DuvarKagidi);
                    return Mesaj.Basari("Duvar kâğıdı değişti");
                }

                case "DUVAR_TASARIM":
                    AyarDegistir(a => { a.DuvarKip = m["kip"]; a.DuvarOda = m["oda"] == "1"; if (m.Alan.ContainsKey("ton")) a.DuvarTon = m["ton"]; a.DuvarKilit = m["kilit"] != "0"; a.DuvarKoru = m["koru"] != "0"; });
                    DuvarGonder();
                    kilitGunu = DateTime.MinValue; KilitTasarimi();
                    return Mesaj.Basari(ayar.DuvarKip == "otomatik" ? "Duvar kâğıdı: mevsime ve özel günlere göre" : ayar.DuvarKip == "gece" ? "Duvar kâğıdı: gece" : "Duvar kâğıdı: kurumsal");

                case "DOSYA_GONDER":
                {
                    if (string.IsNullOrWhiteSpace(Path.GetFileName(m["ad"]))) return Mesaj.Hata("Dosya adı yok");
                    if (m["klasor"] != "")
                    {
                        if (!Directory.Exists(m["klasor"])) return Mesaj.Hata("Klasör bulunamadı");
                        var yer = Klasorler.Benzersiz(m["klasor"], Path.GetFileName(m["ad"]));
                        File.WriteAllBytes(yer, m.Veri);
                        return Mesaj.Basari(Path.GetFileName(yer) + " kondu");
                    }
                    var klasor = Klasorler.Gelen("Yönetici");
                    // "alt": klasör gönderiminde göreli alt klasör (ör. "Etkinlikler\\Nisan"); her parça temizlenir, Sem Dosyalar dışına çıkamaz
                    var alt = string.Join("\\", m["alt"].Split('\\', '/').Where(x => x.Trim() != "" && x.Trim() != "." && x.Trim() != "..").Select(Klasorler.TemizAd));
                    var yer2 = alt != "" ? Path.Combine(klasor, alt) : klasor;
                    Directory.CreateDirectory(yer2);
                    var hedef = Klasorler.Benzersiz(yer2, m["ad"]);
                    File.WriteAllBytes(hedef, m.Veri);
                    // Çok dosyalı gönderimde yalnız son dosyada tek kart çıkar ("sessiz=1" olanlarda çıkmaz)
                    if (m["sessiz"] != "1")
                    {
                        int toplam; if (!int.TryParse(m["toplam"], out toplam) || toplam < 1) toplam = 1;
                        var kartKlasor = alt != "" ? Path.Combine(klasor, alt.Split('\\')[0]) : klasor;
                        EkranaGonder("GELDI", "Yönetici", toplam.ToString(), kartKlasor, toplam == 1 ? Path.GetFileName(hedef) : "");
                    }
                    return Mesaj.Basari("Dosya masaüstündeki Sem Dosyalar klasörüne kondu");
                }

                case "DOSYA_LISTE": return DosyaListe(m["yol"]);
                case "BASKI_DEFTERI": { int g; if (!int.TryParse(m["gun"], out g)) g = 62; return BaskiDefteri.Oku(g); }
                case "PERF_VERI": return Performans.Veri(m["hafif"] != "1");
                case "PERF_COZ": return Performans.Coz(m["islem"], m["ad"]);
                case "ISLEMLER": return Performans.Islemler();
                case "ISLEM_DETAY": return Performans.IslemDetay(m["id"]);
                case "TONER_DURUM": return TonerIzleme.Ozet(ayar.YaziciIp);
                case "TONER_DEGISTI": return TonerIzleme.Degisti(ayar.YaziciIp);
                case "INTERNET_KARNE": return InternetKarnesi.Karne(m["ay"]);
                case "RADAR_LISTE": return AgRadari.Liste();
                case "RADAR_DEGISTIR": return AgRadari.Degistir(m["islem"], m["mac"], m["ad"]);
                case "SORUN_AL": return SorunBildir.Al(m["id"]);
                case "SORUN_SIL": return SorunBildir.Sil(m["id"]);

                case "MASAUSTU_TARA":
                {
                    int gun; if (!int.TryParse(m["gun"], out gun)) gun = 2;
                    var r = Mesaj.Basari(); r["plan"] = MasaustuDuzeni.Planla(gun);
                    return r;
                }

                case "MASAUSTU_DUZENLE":
                {
                    int t, s, h;
                    var hatalar = MasaustuDuzeni.Uygula(m["plan"], out t, out s, out h);
                    Gunluk.Yaz("Masaüstü düzeni: " + t + " toplandı, " + s + " Sem Silinenler'e, " + h + " hata");
                    var r = Mesaj.Basari(t + " dosya toplandı, " + s + " dosya silindi" + (h > 0 ? ", " + h + " dosya taşınamadı" : ""));
                    r["toplanan"] = t.ToString(); r["silinen"] = s.ToString(); r["hata"] = h.ToString(); r["hatalar"] = hatalar;
                    return r;
                }

                case "DOSYA_ARA": return DosyaAra(m["ad"]);

                case "DOSYA_AL":
                {
                    var f = new FileInfo(m["yol"]);
                    if (!f.Exists) return Mesaj.Hata("Dosya bulunamadı");
                    if (f.Length > Sabitler.MaxCerceve - 1024 * 1024) return Mesaj.Hata("Dosya çok büyük (en fazla 400 MB)");
                    var r = Mesaj.Basari(); r["ad"] = f.Name;
                    using (var fs = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        r.Veri = Ag.TamOku(fs, (int)f.Length);
                    return r;
                }

                case "PROGRAM_KUR":
                {
                    var klasor = Path.Combine(AjanAyar.Klasor, "kurulum");
                    Directory.CreateDirectory(klasor);
                    var dosya = Path.Combine(klasor, Path.GetFileName(m["ad"]));
                    if (File.Exists(dosya)) File.Delete(dosya); // önceden konmuş dosyanın yerine yenisi
                    File.WriteAllBytes(dosya, m.Veri);
                    return Performans.Kurulum(dosya, m["arguman"]);
                }

                case "YAZICI_KUR":
                {
                    var klasor = Path.Combine(AjanAyar.Klasor, "yazici");
                    try { if (Directory.Exists(klasor)) Directory.Delete(klasor, true); } catch { }
                    Directory.CreateDirectory(klasor);
                    using (var ms = new MemoryStream(m.Veri))
                    using (var z = new ZipArchive(ms))
                        z.ExtractToDirectory(klasor);
                    string ip = m["ip"], ad = m["ad"], surucu = m["surucu"];
                    var isId = Arkaplan("Yazıcı kurulumu", () => YaziciKur(klasor, ip, ad, surucu));
                    return Basladi("Yazıcı kurulumu başladı, sonucu Etkinlik sayfasında görünecek", isId);
                }

                case "YAZICI_PAKET": return YaziciPaketi();

                case "YAZICI_ONAR":
                {
                    var isId = Arkaplan("Yazıcı onarımı", () =>
                    {
                        Calistir("net.exe", "stop spooler /y", true);
                        int silinen = 0;
                        try
                        {
                            foreach (var f in Directory.GetFiles(Path.Combine(Environment.SystemDirectory, "spool", "PRINTERS")))
                                try { File.Delete(f); silinen++; } catch { }
                        }
                        catch { }
                        Calistir("net.exe", "start spooler", true);
                        return "tamamlandı, " + (silinen / 2) + " takılı iş temizlendi";
                    });
                    return Basladi("Yazıcı onarımı başladı, sonucu Etkinlik sayfasında görünecek", isId);
                }

                case "SIFRE":
                    if (m.Veri.Length != 32) return Mesaj.Hata("Geçersiz anahtar");
                    lock (kilit) { ayar.Anahtar = m.Veri; ayar.Yaz(); }
                    return Mesaj.Basari("Şifre güncellendi");

                case "GUNCELLE":
                {
                    var engel = GuncellemeEngeli();
                    GuncellemeBaslat(m.Veri);
                    return Mesaj.Basari("Güncelleme başladı, birkaç saniye içinde yeni sürümle açılacak" + (engel != null ? " (dikkat: " + engel + ", yarıda kalabilir)" : ""));
                }

                default: return EkKomut(m) ?? Mesaj.Hata("Bilinmeyen komut: " + m.Komut);
            }
        }

        Mesaj Durum(TcpClient c)
        {
            var r = Mesaj.Basari();
            var yerelIp = ((IPEndPoint)c.Client.LocalEndPoint).Address;
            if (yerelIp.IsIPv4MappedToIPv6) yerelIp = yerelIp.MapToIPv4();
            r["ad"] = Environment.MachineName;
            r["ip"] = yerelIp.ToString();
            r["mac"] = MacBul(yerelIp);
            r["surum"] = Sabitler.Surum;
            try { r["acik_sure"] = (Yerel.GetTickCount64() / 1000).ToString(); } catch { r["acik_sure"] = ((uint)Environment.TickCount / 1000).ToString(); }
            r["kapanma"] = KapanmaMetni();
            r["ekran"] = EkranBagli ? "1" : "0";
            r["son"] = sonIslem;
            r["isler"] = IsListesi();
            try { r["yazicilar"] = string.Join(";", System.Drawing.Printing.PrinterSettings.InstalledPrinters.Cast<string>()); } catch { }
            for (int g = 0; g < 7; g++) r["kapanma_" + AjanAyar.GunKod[g]] = ayar.Kapanma[g];
            r["uyari_dk"] = ayar.UyariDk.ToString(); r["ertele_dk"] = ayar.ErteleDk.ToString(); r["ertele_hak"] = ayar.ErteleHak.ToString();
            r["otomatik"] = ayar.OtomatikKapanma ? "1" : "0";
            r["oto_guncelle"] = ayar.OtoGuncelle ? "1" : "0";
            r["sabah_saat"] = ayar.SabahSaat; r["sabah_gunler"] = ayar.SabahGunler; r["sabah_saatler"] = ayar.SabahSaatler;
            r["sabah_macler"] = ayar.SabahMacler; r["sabah_acilis"] = ayar.SabahAcilis ? "1" : "0";
            r["gorunen"] = ayar.GorunenAd; r["grup"] = ayar.Grup; r["grup_ad"] = ayar.GrupAd; r["simge"] = ayar.Simge;
            r["duvar_kip"] = ayar.DuvarKip;
            r["ekran_izni"] = ayar.EkranIzni ? "1" : "0";
            r["mesaj_yanit"] = ayar.MesajYanit ? "1" : "0"; r["klasik_menu"] = ayar.KlasikMenu ? "1" : "0"; r["tus_gosterge"] = ayar.TusGosterge ? "1" : "0"; r["alt_q"] = ayar.AltQ ? "1" : "0";
            r["yazici_kilit"] = ayar.YaziciKilit ? "1" : "0";
            r["saglik"] = Saglik.Ozet();
            r["paylasim"] = ayar.Paylasim ? "1" : "0"; r["telefon"] = ayar.Telefon ? "1" : "0"; r["yonetici"] = ayar.Yonetici ? "1" : "0";
            r["sorun"] = SorunBildir.Bekleyenler();
            // Her alan ayrı: biri hata verirse (arşivi olmayan bilgisayarda) kısayol bilgisi yine gider, panel eşitleyebilir
            try { r["rapor"] = Rapor.RaporArsivi.KisaOzet(); } catch { r["rapor"] = ""; }
            r["rapor_kisayol"] = Rapor.RaporArsivi.KisayolHedef(); r["rapor_izin"] = Rapor.RaporArsivi.IzinMetni(); r["rapor_yedek"] = Rapor.RaporArsivi.YedekMetni(); r["rapor_arsiv"] = Rapor.RaporArsivi.ArsivOzeti();
            r["perf_uyari"] = Performans.Uyari;
            r["islem_son"] = Performans.SonBiten();
            if (ayar.Yonetici)
            {
                r["radar_yeni"] = AgRadari.YeniOzet(); r["toner_uyari"] = TonerIzleme.Uyari;
                r["internet"] = InternetKarnesi.Acik ? "1" : "0|" + Satir.Zaman(InternetKarnesi.KesikSince);
                r["internet_olcum"] = InternetKarnesi.SonOlcum == DateTime.MinValue ? "" : Satir.Zaman(InternetKarnesi.SonOlcum); // panel ölçülmeden "bağlı" demesin
            }
            lock (okunan) r["okunan"] = string.Join(";", okunan.Skip(Math.Max(0, okunan.Count - 50)));
            try { EkDurum(r); } catch { }
            return r;
        }

        /// <summary>Ekran tarafından ekranın küçük bir JPEG görüntüsünü ister.</summary>
        DateTime uzakSon = DateTime.MinValue;

        Mesaj EkranResmi(string genislik, string kalite, bool imlec, string temel = "")
        {
            var id = Guid.NewGuid().ToString("N");
            var b = new BekleyenResim();
            lock (bekleyenResim) bekleyenResim[id] = b;
            try
            {
                if (!(temel == "" ? EkranaGonder("RESIM", id, genislik, kalite, imlec ? "1" : "0") : EkranaGonder("RESIM", id, genislik, kalite, imlec ? "1" : "0", temel))) return Mesaj.Hata("Ekranda açık oturum yok");
                if (!b.Olay.Wait(6000)) return Mesaj.Hata("Ekran cevap vermedi");
                if (b.Veri == "") return Mesaj.Hata(b.Hata != "" ? b.Hata : "Ekran görüntüsü alınamadı");
                var r = Mesaj.Basari(); r.Veri = Convert.FromBase64String(b.Veri);
                return r;
            }
            finally { lock (bekleyenResim) bekleyenResim.Remove(id); } // Olay dispose edilmez: geç gelen cevap Set() çağırınca hata vermesin (çekirdek nesnesi yok)
        }

        static string MacBul(IPAddress ip)
        {
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                    if (ni.GetIPProperties().UnicastAddresses.Any(u => u.Address.Equals(ip)))
                        return string.Join("-", ni.GetPhysicalAddress().GetAddressBytes().Select(b => b.ToString("X2")));
            }
            catch { }
            return "";
        }

        void DuvarGonder()
        {
            if (ayar.DuvarKip == "") EkranaGonder("DUVAR", AjanAyar.DuvarKagidi, ayar.DuvarKoru ? "1" : "0");
            else EkranaGonder("DUVAR_CIZ", ayar.DuvarKip, ayar.DuvarOda ? ayar.GorunenAd : "", ayar.DuvarKoru ? "1" : "0", ayar.DuvarTon);
        }

        DateTime kilitGunu = DateTime.MinValue;

        /// <summary>Oturum açmış kullanıcılardan biri Windows'u koyu temada kullanıyor mu (kilit ekranı otomatik tonu için).</summary>
        static bool KullaniciKoyuTemada()
        {
            try
            {
                foreach (var sid in Microsoft.Win32.Registry.Users.GetSubKeyNames().Where(x => x.StartsWith("S-1-5-21-") && !x.EndsWith("_Classes")))
                    using (var k = Microsoft.Win32.Registry.Users.OpenSubKey(sid + @"\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                        if (k?.GetValue("SystemUsesLightTheme") is int v && v == 0) return true;
            }
            catch { }
            return false;
        }

        /// <summary>Tasarım kipinde kilit ekranını her gün yeniden çizer (özel günler için).</summary>
        void KilitTasarimi()
        {
            if (ayar.DuvarKip == "" || !ayar.DuvarKilit || kilitGunu == DateTime.Today) return;
            kilitGunu = DateTime.Today;
            try
            {
                var t = Sem.Arayuz.Duvar.Sec(ayar.DuvarKip, DateTime.Now, ayar.DuvarTon, KullaniciKoyuTemada());
                Directory.CreateDirectory(AjanAyar.OrtakKlasor);
                var yol = Path.Combine(AjanAyar.OrtakKlasor, "kilit_" + DateTime.Now.ToString("yyyyMMdd") + ".png");
                using (var logo = Sem.Arayuz.Tema.Logo())
                using (var b = Sem.Arayuz.Duvar.Ciz(t, 1920, 1080, ayar.DuvarOda ? ayar.GorunenAd : "", logo)) b.Save(yol, ImageFormat.Png);
                KilitEkrani(yol, false);
                foreach (var k in new[] { AjanAyar.Klasor, AjanAyar.OrtakKlasor })
                    foreach (var f in Directory.GetFiles(k, "kilit_*.png")) if (!f.Equals(yol, StringComparison.OrdinalIgnoreCase)) try { File.Delete(f); } catch { }
            }
            catch (Exception e) { Gunluk.Yaz("Kilit ekranı: " + e.Message); }
        }

        /// <summary>Kilit ekranı resmini ayarlar (Windows 10/11 PersonalizationCSP; bazı sürümlerde etkisiz olabilir).</summary>
        static void KilitEkrani(string resim, bool kopyala = true)
        {
            try
            {
                var hedef = resim;
                if (kopyala) { Directory.CreateDirectory(AjanAyar.OrtakKlasor); hedef = Path.Combine(AjanAyar.OrtakKlasor, "kilit.png"); File.Copy(resim, hedef, true); }
                using (var k = Microsoft.Win32.Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\PersonalizationCSP"))
                {
                    k.SetValue("LockScreenImagePath", hedef);
                    k.SetValue("LockScreenImageUrl", hedef);
                    k.SetValue("LockScreenImageStatus", 1, Microsoft.Win32.RegistryValueKind.DWord);
                }
            }
            catch (Exception e) { Gunluk.Yaz("Kilit ekranı: " + e.Message); }
        }

        static int aramaSuruyor;

        /// <summary>Kullanıcı klasörleri önce, sonra bütün sürücüler; adı uyan dosyalar.</summary>
        static Mesaj DosyaAra(string aranan)
        {
            if (DosyaAramaMantik.Kelimeler(aranan).Sum(x => x.Length) < 2) return Mesaj.Hata("En az iki harf yazın");
            var kokler = new List<string>();
            var kullanicilar = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory), "Users");
            try
            {
                if (Directory.Exists(kullanicilar))
                    foreach (var k in Directory.GetDirectories(kullanicilar))
                    {
                        var ad = Path.GetFileName(k);
                        if (ad == "Default" || ad == "Default User" || ad == "All Users") continue;
                        if ((File.GetAttributes(k) & FileAttributes.ReparsePoint) == 0) kokler.Add(k);
                    }
            }
            catch { }
            foreach (var d in DriveInfo.GetDrives())
                if (d.IsReady && (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable)) kokler.Add(d.RootDirectory.FullName);
            // Zayıf bilgisayarda aynı anda tek tarama
            if (Interlocked.Exchange(ref aramaSuruyor, 1) != 0) return Mesaj.Hata("Bu bilgisayarda bir arama zaten sürüyor");
            List<FileInfo> bulunan; bool yarim;
            try { bulunan = DosyaAramaMantik.Ara(kokler, aranan, out yarim); }
            finally { Interlocked.Exchange(ref aramaSuruyor, 0); }
            var sb = new StringBuilder();
            foreach (var f in bulunan.OrderByDescending(x => x.LastWriteTime))
                try { sb.Append("F|" + f.FullName + "|" + f.Length + "|" + f.LastWriteTime.ToString("dd.MM.yyyy HH:mm") + "\n"); } catch (IOException) { }
            var r = Mesaj.Basari(); r.Veri = Encoding.UTF8.GetBytes(sb.ToString()); r["yarim"] = yarim ? "1" : "0"; // uzun liste alan sınırına takılmasın
            return r;
        }

        static Mesaj DosyaListe(string yol)
        {
            var r = Mesaj.Basari();
            var sb = new StringBuilder();
            if (string.IsNullOrEmpty(yol))
            {
                sb.Append("D|" + Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory) + "\n");
                var kullanicilar = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory), "Users");
                if (Directory.Exists(kullanicilar))
                    foreach (var k in Directory.GetDirectories(kullanicilar))
                    {
                        var ad = Path.GetFileName(k);
                        if (ad == "Public" || ad == "Default" || ad == "Default User" || ad == "All Users") continue;
                        foreach (var alt in new[] { "Desktop", "Documents", "Downloads", Path.Combine("OneDrive", "Desktop"), Path.Combine("OneDrive", "Masaüstü") })
                            if (Directory.Exists(Path.Combine(k, alt))) sb.Append("D|" + Path.Combine(k, alt) + "\n");
                    }
                foreach (var d in DriveInfo.GetDrives())
                    if (d.IsReady && (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable)) sb.Append("D|" + d.RootDirectory.FullName + "\n");
            }
            else
            {
                var di = new DirectoryInfo(yol);
                if (!di.Exists) return Mesaj.Hata("Klasör bulunamadı");
                foreach (var d in di.GetDirectories().OrderBy(x => x.Name))
                    if ((d.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0) sb.Append("D|" + d.FullName + "\n");
                foreach (var f in di.GetFiles().OrderBy(x => x.Name))
                    if ((f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0) sb.Append("F|" + f.FullName + "|" + f.Length + "|" + f.LastWriteTime.ToString("dd.MM.yyyy HH:mm") + "\n");
            }
            r["liste"] = sb.ToString();
            return r;
        }

        // ---------------------------------------------------------------- Yazıcı
        DateTime sonYaziciKontrol = DateTime.MinValue;
        int yaziciCalisiyor;

        /// <summary>Yazıcıyı sabitle: 5 dakikada bir Canon dışındaki yazıcıları siler, Canon'u sabit IP portuna alır, yazıcı eklemeyi kapatır.</summary>
        void YaziciKilitKontrol()
        {
            bool kilitli, ilke, yonetici; string ip;
            lock (kilit) { kilitli = ayar.YaziciKilit; ilke = ayar.YaziciIlke; ip = ayar.YaziciIp; yonetici = ayar.Yonetici; }
            if (!kilitli)
            {
                if (ilke) { YaziciIlkeleri(false); lock (kilit) { ayar.YaziciIlke = false; ayar.Yaz(); } Gunluk.Yaz("Yazıcı sabitleme kapatıldı"); }
                return;
            }
            if ((DateTime.Now - sonYaziciKontrol).TotalMinutes < 5) return;
            if (Interlocked.Exchange(ref yaziciCalisiyor, 1) == 1) return;
            sonYaziciKontrol = DateTime.Now;
            new Thread(() =>
            {
                try
                {
                    YaziciIlkeleri(true); // yeni oturum açan kullanıcıya da uygulansın diye her seferinde
                    if (!ilke) lock (kilit) { ayar.YaziciIlke = true; ayar.Yaz(); }
                    string canon;
                    var sonuc = YaziciTemizle(ip, yonetici, out canon);
                    if (canon != "" && !yonetici) EkranaGonder("VARSAYILAN_YAZICI", canon);
                    if (sonuc != "") { sonIslem = DateTime.Now.ToString("HH:mm") + " Yazıcıyı sabitle: " + sonuc; Gunluk.Yaz(sonIslem); }
                }
                catch (Exception e) { Gunluk.Yaz("Yazıcı kilidi: " + e.Message); }
                finally { Interlocked.Exchange(ref yaziciCalisiyor, 0); }
            }) { IsBackground = true }.Start();
        }

        /// <summary>Windows'un ağdaki yazıcıları kendiliğinden eklemesini ve "Yazıcı ekle"yi kapatır (ac=false: geri alır).</summary>
        static void YaziciIlkeleri(bool ac)
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\NcdAutoSetup\Private"))
                    if (ac) k.SetValue("AutoSetup", 0, Microsoft.Win32.RegistryValueKind.DWord); else k.DeleteValue("AutoSetup", false);
            }
            catch { }
            // Kullanıcı ilkesi: açık olan her kullanıcı hesabına (ortak hesap yönetici olsa da ilke geçerli)
            try
            {
                foreach (var sid in Microsoft.Win32.Registry.Users.GetSubKeyNames().Where(x => x.StartsWith("S-1-5-21-") && !x.EndsWith("_Classes")))
                    try
                    {
                        using (var k = Microsoft.Win32.Registry.Users.CreateSubKey(sid + @"\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer"))
                            if (ac) k.SetValue("NoAddPrinter", 1, Microsoft.Win32.RegistryValueKind.DWord); else k.DeleteValue("NoAddPrinter", false);
                        // Windows varsayılan yazıcıyı kendisi değiştirmesin
                        if (ac) using (var k = Microsoft.Win32.Registry.Users.CreateSubKey(sid + @"\Software\Microsoft\Windows NT\CurrentVersion\Windows"))
                            k.SetValue("LegacyDefaultPrinterMode", 1, Microsoft.Win32.RegistryValueKind.DWord);
                    }
                    catch { }
            }
            catch { }
        }

        /// <summary>Canon'un tek bir kaydını tutar (kopyaları siler), sabit IP portuna alır; PDF ve yönetici bilgisayarında USB yazıcılar dışındaki her yazıcıyı siler.</summary>
        static string YaziciTemizle(string ip, bool yonetici, out string canon)
        {
            canon = "";
            Func<string, string> t = x => x.Replace("'", "''");
            var klasor = Path.Combine(AjanAyar.Klasor, "yazici_kilit");
            Directory.CreateDirectory(klasor);
            var dosya = Path.Combine(klasor, "temizle.ps1");
            var cikis = Path.Combine(klasor, "sonuc.txt");
            try { File.Delete(cikis); } catch { }
            File.Delete(dosya);
            // Türkçe yazıcı adları bozulmasın diye sonuç UTF-8 dosyaya yazılır
            var ps = "$ErrorActionPreference='SilentlyContinue'\r\n" +
                     $"$ip='{t(ip)}'; $port='IP_' + $ip; $yonetici=${(yonetici ? "true" : "false")}\r\n" +
                     "& {\r\n" +
                     "if ((Get-Service Spooler).Status -ne 'Running') { exit }\r\n" +
                     "$hepsi = @(Get-Printer)\r\n" +
                     // Tutulacak Canon: önce adında 1643 geçen, kopya olmayan, zaten sabit portta olan
                     "$tut = $hepsi | Where-Object { $_.DriverName -like 'Canon*' } | Sort-Object " +
                     "@{e={ if ($_.Name -like '*1643*' -or $_.DriverName -like '*1643*') {0} else {1} }}, " +
                     "@{e={ if ($_.Name -match 'Kopya|Copy|\\(\\d+\\)') {1} else {0} }}, " +
                     "@{e={ if ($_.PortName -eq $port) {0} else {1} }}, Name | Select-Object -First 1\r\n" +
                     "if ($tut) {\r\n" +
                     "  if (-not (Get-PrinterPort -Name $port)) { Add-PrinterPort -Name $port -PrinterHostAddress $ip }\r\n" +
                     "  if ($tut.PortName -ne $port) { Set-Printer -Name $tut.Name -PortName $port; if ($?) { 'PORT' } }\r\n" +
                     "  'CANON=' + $tut.Name\r\n" +
                     "} else { 'CANON_YOK' }\r\n" +
                     "foreach ($p in $hepsi) {\r\n" +
                     "  if ($tut -and $p.Name -eq $tut.Name) { continue }\r\n" +
                     "  if ($p.Name -eq 'Microsoft Print to PDF' -or $p.DriverName -eq 'Microsoft Print To PDF') { continue }\r\n" +
                     "  if ($yonetici -and $p.PortName -like 'USB*') { continue }\r\n" +
                     "  Get-PrintJob -PrinterName $p.Name | Remove-PrintJob\r\n" +
                     "  Remove-Printer -Name $p.Name\r\n" +
                     "  if ($?) { 'SIL=' + $p.Name }\r\n" +
                     "}\r\n" +
                     $"}} | Set-Content -Path '{t(cikis)}' -Encoding UTF8\r\n";
            File.WriteAllText(dosya, ps, new UTF8Encoding(true));
            Calistir("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + dosya + "\"", true);
            var satirlar = File.Exists(cikis) ? File.ReadAllLines(cikis, Encoding.UTF8).Select(x => x.Trim()).Where(x => x != "").ToList() : new List<string>();
            var c = satirlar.FirstOrDefault(x => x.StartsWith("CANON="));
            if (c != null) canon = c.Substring(6);
            // Yalnızca bir şey değiştiyse Etkinlik'e yazılır
            var degisen = satirlar.Where(x => x.StartsWith("SIL=")).Select(x => x.Substring(4) + " silindi").ToList();
            if (satirlar.Contains("PORT")) degisen.Insert(0, "Canon sabit IP portuna alındı");
            if (degisen.Count == 0 && satirlar.Contains("CANON_YOK")) return sonYaziciUyarisi++ == 0 ? "Canon bulunamadı, Yazıcı kur ile kurun" : "";
            return string.Join(", ", degisen);
        }
        static int sonYaziciUyarisi;

        static string YaziciKur(string klasor, string ip, string ad, string surucu)
        {
            var inf = Directory.GetFiles(klasor, "*.inf", SearchOption.AllDirectories);
            if (inf.Length == 0) return "HATA: pakette .inf dosyası yok";
            var pnp = Path.Combine(Environment.SystemDirectory, "pnputil.exe");
            Calistir(pnp, "/add-driver \"" + Path.Combine(klasor, "*.inf") + "\" /subdirs /install", true);

            if (string.IsNullOrWhiteSpace(surucu)) surucu = SurucuAdiBul(inf);
            if (string.IsNullOrWhiteSpace(surucu)) return "HATA: sürücü adı bulunamadı, yöneticide sürücü adını elle yazın";
            if (string.IsNullOrWhiteSpace(ad)) ad = surucu;
            IPAddress ipAdres;
            if (!IPAddress.TryParse((ip ?? "").Trim(), out ipAdres) || ipAdres.AddressFamily != AddressFamily.InterNetwork) return "HATA: yazıcı IP adresi geçersiz";
            ip = ipAdres.ToString();
            var port = "IP_" + ip;
            // PowerShell tek tırnaklı metin: düz ve Unicode tek tırnaklar (‘ ’ ‚ ‛ de tırnak sayılır) ikilenir, denetim karakterleri atılır
            Func<string, string> t = x => new string((x ?? "").Where(c => !char.IsControl(c)).ToArray())
                .Replace("'", "''").Replace("‘", "‘‘").Replace("’", "’’").Replace("‚", "‚‚").Replace("‛", "‛‛");
            var ps = "$ErrorActionPreference='Stop'\r\n" +
                     $"Add-PrinterDriver -Name '{t(surucu)}'\r\n" +
                     $"if (-not (Get-PrinterPort -Name '{t(port)}' -ErrorAction SilentlyContinue)) {{ Add-PrinterPort -Name '{t(port)}' -PrinterHostAddress '{t(ip)}' }}\r\n" +
                     $"$p = Get-Printer -Name '{t(ad)}' -ErrorAction SilentlyContinue\r\n" +
                     $"if ($p) {{ Set-Printer -Name '{t(ad)}' -DriverName '{t(surucu)}' -PortName '{t(port)}' }} else {{ Add-Printer -Name '{t(ad)}' -DriverName '{t(surucu)}' -PortName '{t(port)}' }}\r\n";
            var dosya = Path.Combine(klasor, "kur.ps1");
            File.WriteAllText(dosya, ps, new UTF8Encoding(true));
            string cikti;
            int kod = Calistir("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + dosya + "\"", true, out cikti);
            return kod == 0 ? "tamamlandı: " + ad + " (" + surucu + ")" : "HATA: " + Kisalt(cikti, 300);
        }

        /// <summary>
        /// Bu bilgisayarda kurulu Canon yazıcının sürücü paketini (DriverStore klasörü) zip olarak döndürür;
        /// yazıcının adı, sürücü adı ve IP adresi de eklenir. Yönetim ekranı bunu diğer bilgisayarlara kurar.
        /// </summary>
        static Mesaj YaziciPaketi()
        {
            var klasor = Path.Combine(AjanAyar.Klasor, "yazici_paket");
            try { if (Directory.Exists(klasor)) Directory.Delete(klasor, true); } catch { }
            Directory.CreateDirectory(klasor);
            var surucuKlasor = Path.Combine(klasor, "surucu");
            var bilgi = Path.Combine(klasor, "bilgi.txt");
            Func<string, string> t = x => x.Replace("'", "''");
            var ps = "$ErrorActionPreference='Stop'\r\n" +
                     "$y = Get-Printer | Where-Object { $_.Name -like '*1643*' -or $_.DriverName -like '*1643*' } | Select-Object -First 1\r\n" +
                     "if (-not $y) { $y = Get-Printer | Where-Object { $_.DriverName -like 'Canon*' } | Select-Object -First 1 }\r\n" +
                     "if (-not $y) { throw 'Bu bilgisayarda kurulu Canon yazıcı bulunamadı' }\r\n" +
                     "$d = Get-PrinterDriver -Name $y.DriverName\r\n" +
                     "$kaynak = Split-Path -Parent $d.InfPath\r\n" +
                     $"Copy-Item -Path $kaynak -Destination '{t(surucuKlasor)}' -Recurse\r\n" +
                     "$ip = ''\r\n" +
                     "try { $ip = (Get-PrinterPort -Name $y.PortName).PrinterHostAddress } catch { }\r\n" +
                     "if (-not $ip -and $y.PortName -match '(\\d{1,3}\\.){3}\\d{1,3}') { $ip = $Matches[0] }\r\n" +
                     $"Set-Content -Path '{t(bilgi)}' -Encoding UTF8 -Value @(('ad=' + $y.Name), ('surucu=' + $y.DriverName), ('ip=' + $ip))\r\n";
            var dosya = Path.Combine(klasor, "paket.ps1");
            File.WriteAllText(dosya, ps, new UTF8Encoding(true));
            string cikti;
            int kod = Calistir("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + dosya + "\"", true, out cikti);
            if (kod != 0 || !File.Exists(bilgi)) return Mesaj.Hata(Kisalt(cikti, 300));
            var r = Mesaj.Basari();
            foreach (var satir in File.ReadAllLines(bilgi, Encoding.UTF8))
            {
                int i = satir.IndexOf('='); if (i > 0) r[satir.Substring(0, i).Trim().TrimStart('\uFEFF')] = satir.Substring(i + 1).Trim();
            }
            var zip = Path.Combine(klasor, "surucu.zip");
            ZipFile.CreateFromDirectory(surucuKlasor, zip, CompressionLevel.Optimal, false);
            r.Veri = File.ReadAllBytes(zip);
            try { Directory.Delete(klasor, true); } catch { }
            return r;
        }

        /// <summary>INF dosyalarındaki model adlarından en uygununu seçer (önce 1643, sonra Generic Plus UFR II).</summary>
        static string SurucuAdiBul(string[] infler)
        {
            var adlar = new List<string>();
            var re = new Regex("^\\s*\"([^\"]+)\"\\s*=", RegexOptions.Multiline);
            foreach (var f in infler)
            {
                string metin;
                try { metin = File.ReadAllText(f); } catch { continue; }
                foreach (Match mm in re.Matches(metin)) adlar.Add(mm.Groups[1].Value);
            }
            return adlar.FirstOrDefault(a => a.Contains("1643"))
                ?? adlar.FirstOrDefault(a => a.IndexOf("Generic Plus UFR II", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? adlar.FirstOrDefault(a => a.IndexOf("Canon", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? adlar.FirstOrDefault();
        }

        // ---------------------------------------------------------------- Yardımcılar
        // ---------------------------------------------------------------- Arka plan işleri
        // Her iş bir kimlik ("is") alır; panel DURUM'daki "isler" alanından durumunu izler.
        // Satır: id \t ad \t durum (başladı/sırada/sürüyor/bitti/hata) \t sonuç \t zaman (yyyy-MM-ddTHH:mm:ss)
        class ArkaIs { public string Id, Ad, Durum = "başladı", Sonuc = ""; public DateTime Zaman = DateTime.Now; }
        readonly List<ArkaIs> isler = new List<ArkaIs>();
        static readonly SemaphoreSlim wingetSirasi = new SemaphoreSlim(1, 1);

        string Arkaplan(string ad, Func<string> is_, SemaphoreSlim sira = null)
        {
            var k = new ArkaIs { Id = DateTime.Now.ToString("HHmmss") + Guid.NewGuid().ToString("N").Substring(0, 6), Ad = ad };
            bool bekler = sira != null && sira.CurrentCount == 0;
            if (bekler) k.Durum = "sırada";
            lock (isler)
            {
                isler.Add(k);
                // En çok 20 iş tutulur; önce bitmiş olanlar atılır
                while (isler.Count > 20) { var eski = isler.FirstOrDefault(x => x.Durum == "bitti" || x.Durum == "hata") ?? isler[0]; isler.Remove(eski); }
            }
            sonIslem = DateTime.Now.ToString("HH:mm") + " " + ad + ": " + (bekler ? "sırada" : "sürüyor");
            new Thread(() =>
            {
                string sonuc;
                bool sirada = false;
                try
                {
                    if (sira != null) { sira.Wait(); sirada = true; }
                    lock (isler) { k.Durum = "sürüyor"; k.Zaman = DateTime.Now; }
                    sonIslem = DateTime.Now.ToString("HH:mm") + " " + ad + ": sürüyor";
                    sonuc = is_();
                }
                catch (Exception e) { sonuc = "HATA: " + e.Message; }
                finally { if (sirada) sira.Release(); }
                lock (isler) { k.Durum = (sonuc ?? "").StartsWith("HATA") ? "hata" : "bitti"; k.Sonuc = sonuc ?? ""; k.Zaman = DateTime.Now; }
                sonIslem = DateTime.Now.ToString("HH:mm") + " " + ad + ": " + sonuc;
                Gunluk.Yaz(sonIslem);
            }) { IsBackground = true }.Start();
            return k.Id;
        }

        string IsListesi()
        {
            Func<string, string> t = x => (x ?? "").Replace("\t", " ").Replace("\r", " ").Replace("\n", " ");
            lock (isler) return string.Join("\n", isler.Select(k => k.Id + "\t" + t(k.Ad) + "\t" + k.Durum + "\t" + t(Kisalt(k.Sonuc, 300)) + "\t" + k.Zaman.ToString("s")));
        }

        static Mesaj Basladi(string metin, string id) { var r = Mesaj.Basari(metin); r["is"] = id; return r; }

        static int Calistir(string exe, string arg, bool bekle) { string _; return Calistir(exe, arg, bekle, out _); }

        static int Calistir(string exe, string arg, bool bekle, out string cikti)
        {
            cikti = "";
            var psi = new ProcessStartInfo(exe, arg) { UseShellExecute = false, CreateNoWindow = true };
            if (bekle) { psi.RedirectStandardOutput = true; psi.RedirectStandardError = true; }
            using (var p = Process.Start(psi))
            {
                if (!bekle) return 0;
                // Çıktılar arka planda okunur: süreç takılırsa (ya da çıktıyı tutan alt süreç bırakırsa) zaman aşımı yine çalışır
                var hata = p.StandardError.ReadToEndAsync();
                var o = p.StandardOutput.ReadToEndAsync();
                if (!p.WaitForExit(30 * 60 * 1000)) { try { p.Kill(); } catch { } return -1; }
                // Süreç bitti; çıktıyı devralan bir alt süreç borucuğu açık tutuyorsa en çok 10 sn beklenir
                try { System.Threading.Tasks.Task.WaitAll(new System.Threading.Tasks.Task[] { o, hata }, 10000); } catch { }
                cikti = ((o.IsCompleted ? o.Result : "") + "\n" + (hata.IsCompleted ? hata.Result : "")).Trim();
                return p.ExitCode;
            }
        }

        static string SureMetni(int sn) => sn < 60 ? sn + " sn" : sn % 60 == 0 ? (sn / 60) + " dk" : (sn / 60) + " dk " + (sn % 60) + " sn";

        /// <summary>Konsolda oturum açmış bir kullanıcı var mı (ekran tarafı bağlı olmasa da).</summary>
        static bool OturumVar()
        {
            try
            {
                uint o = WTSGetActiveConsoleSessionId();
                if (o == 0xFFFFFFFF) return false;
                return Process.GetProcessesByName("explorer").Any(p => { try { return p.SessionId == o; } finally { p.Dispose(); } });
            }
            catch { return true; }
        }
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern uint WTSGetActiveConsoleSessionId();

        static string Kisalt(string s, int n) => s == null ? "" : (s.Length <= n ? s : s.Substring(0, n) + "…");
    }

    /// <summary>Hizmet ile ekran tarafı arasındaki satır biçimi: base64 parçalar, sekmeyle ayrılmış.</summary>
    public static class EkranHatti
    {
        public static string Paketle(string[] p) => string.Join("\t", p.Select(x => Convert.ToBase64String(Encoding.UTF8.GetBytes(x ?? ""))));
        public static string[] Coz(string s) => s.Split('\t').Select(x => { try { return Encoding.UTF8.GetString(Convert.FromBase64String(x)); } catch { return ""; } }).ToArray();
    }

    /// <summary>
    /// Denetim kaydı: uzaktan dosya alma/gönderme, program kurma, güncelleme, şifre, ekran izleme ve uzaktan kontrol
    /// kimden ve ne zaman geldi (ProgramData\Sem\denetim.log; yalnız SYSTEM ve Yöneticiler okur). 2 MB'ı geçince eski yarısı .1'e taşınır.
    /// Ekran izleme ve uzaktan kontrol çok sık geldiği için aynı adresten 10 dakikada bir yazılır.
    /// </summary>
    public static class Denetim
    {
        static readonly string[] Onemli = { "DOSYA_ARA", "DOSYA_AL", "DOSYA_GONDER", "DOSYA_LISTE", "PROGRAM_KUR", "PROGRAM_KALDIR", "PROGRAM_TOPLU", "PROGRAM_WINGET", "GUNCELLE", "SIFRE", "YAZICI_KUR", "MASAUSTU_DUZENLE", "BAKIM", "KAPAT", "EKRAN_RESMI", "UZAK_KARE", "UZAK_GIRDI" };
        static readonly string[] Sik = { "EKRAN_RESMI", "UZAK_KARE", "UZAK_GIRDI" };
        static readonly Dictionary<string, DateTime> son = new Dictionary<string, DateTime>();
        static readonly object k = new object();
        static string Dosya => Path.Combine(AjanAyar.Klasor, "denetim.log");

        public static void Yaz(Mesaj m, TcpClient c)
        {
            if (Array.IndexOf(Onemli, m.Komut) < 0) return;
            string ip = "?";
            try { var ep = (IPEndPoint)c.Client.RemoteEndPoint; ip = (ep.Address.IsIPv4MappedToIPv6 ? ep.Address.MapToIPv4() : ep.Address).ToString(); } catch { }
            lock (k)
            {
                if (Array.IndexOf(Sik, m.Komut) >= 0)
                {
                    DateTime t; var anah = ip + "|" + m.Komut;
                    if (son.TryGetValue(anah, out t) && (DateTime.Now - t).TotalMinutes < 10) return;
                    son[anah] = DateTime.Now;
                }
                var ayrinti = (m["yol"] ?? "") != "" ? m["yol"] : (m["ad"] ?? "") != "" ? m["ad"] : (m["paket"] ?? "");
                ayrinti = ayrinti.Replace("\r", " ").Replace("\n", " ");
                if (ayrinti.Length > 200) ayrinti = ayrinti.Substring(0, 200);
                var satir = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\t" + ip + "\t" + m.Komut + "\t" + ayrinti + "\r\n";
                try
                {
                    var f = new FileInfo(Dosya);
                    if (f.Exists && f.Length > 2 * 1024 * 1024) { var eski = Dosya + ".1"; if (File.Exists(eski)) File.Delete(eski); File.Move(Dosya, eski); }
                    File.AppendAllText(Dosya, satir, Encoding.UTF8);
                }
                catch { }
            }
        }
    }

    public static class Gunluk
    {
        static readonly object k = new object();
        public static void Yaz(string s)
        {
            try
            {
                lock (k)
                {
                    var satir = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + s + Environment.NewLine;
                    try { Ekle(AjanAyar.Klasor, satir); }
                    catch (UnauthorizedAccessException)
                    {
                        // Kullanıcı oturumundaki süreçler (ekran, panel) ProgramData\Sem'e yazamaz: kendi klasörlerine yazar
                        Ekle(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sem"), satir);
                    }
                }
            }
            catch { }
        }

        /// <summary>1 MB'ı geçen günlük gunluk.1.txt olarak saklanır (bir önceki silinir), yenisi baştan başlar.</summary>
        static void Ekle(string klasor, string satir)
        {
            Directory.CreateDirectory(klasor);
            var f = Path.Combine(klasor, "gunluk.txt");
            var fi = new FileInfo(f);
            if (fi.Exists && fi.Length > 1024 * 1024)
            {
                var eski = Path.Combine(klasor, "gunluk.1.txt");
                try { File.Delete(eski); File.Move(f, eski); } catch { }
            }
            File.AppendAllText(f, satir);
        }
    }
}
