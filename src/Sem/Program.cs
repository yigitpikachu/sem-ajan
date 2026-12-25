using System;
using System.Diagnostics;
using System.Linq;
using System.Security.Principal;
using System.ServiceProcess;
using System.Threading;
using System.Windows.Forms;
using Sem.Ajan;

namespace Sem
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            GomuluKutuphane.Kur();
            string mod = args.FirstOrDefault()?.ToLowerInvariant() ?? "";
            if (mod == "/sensor") return SensorCalistir();

            if (mod == "/servis") { ServiceBase.Run(new AjanServis()); return 0; }
            if (mod == "/guncelle") return Kurulum.KendiniGuncelle();

            Mantik.NotDeposu.AnaKlasor = () => Yonetici.Depo.Klasor;
            // F8 yalnız yönetim bilgisayarında açık gelir; ötekiler isterse Notlar penceresinden açar
            Mantik.NotDeposu.VarsayilanKisayol = () => Yonetici.NotlarForm.Pcler().Count > 0 ? Mantik.NotKartDurumu.F8 : 0;
            Mantik.NotDeposu.GelenDosya = () => System.IO.Path.Combine(AjanAyar.OrtakKlasor, "notlar.txt");

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Arayuz.Gorunus.Baslat(dinle: mod != "/yonetim"); // panel önce kendi ayarlarını yapar, sonra dinler

            // Geliştirici önizlemesi (Linux'ta ekran görüntüsü): yalnız SEM_ONIZLEME=1 ortam değişkeniyle
            if (mod == "/raporoku" && Environment.GetEnvironmentVariable("SEM_ONIZLEME") == "1")
            {
                // Geliştirme: PDF'i okuyucudan geçirip alanları yazar
                var s = args[1].EndsWith(".txt") ? new Rapor.RaporMetin.PdfSonuc { Metin = System.IO.File.ReadAllText(args[1]) }
                        : Rapor.RaporMetin.PdfOku(System.IO.File.ReadAllBytes(args[1])).GetAwaiter().GetResult();
                if (args.Length > 2) Console.WriteLine(s.Metin);
                var b = Rapor.RaporOkuyucu.Coz(s.Metin, s.Ocr);
                Console.WriteLine("tur=" + b.Tur + " ad=" + b.Ad + " tc=" + b.Tc + " no=" + b.RaporNo + " tarih=" + b.RaporTarihi + " bitis=" + b.Bitis + " surekli=" + b.Surekli + " sure=" + b.SureMetni + " veli=" + b.Veli + " tel=" + b.VeliTel + " adres=" + b.VeliAdres);
                return 0;
            }
            if (mod == "/onizleme" && Environment.GetEnvironmentVariable("SEM_ONIZLEME") == "1") return Arayuz.Onizleme.Calistir(args.Skip(1).ToArray());

            // Polis Vakfı ekranını tek başına açar: kurulum, hizmet, ağ ve şifre kullanmaz, yalnız klasörleri okur.
            // (Kurulu Sem Ajan'ı ve diğer bilgisayarları etkilemez; "PolisVakfi.bat" bu komutu çalıştırır.)
            if (mod == "/polisvakfi")
            {
                var pv = new Yonetici.PolisVakfiForm((m, t) => { });
                pv.StartPosition = FormStartPosition.CenterScreen; pv.ShowInTaskbar = true;
                Application.Run(pv);
                return 0;
            }

            if (mod == "/ekran")
            {
                bool yeni;
                using (var m = new Mutex(true, @"Local\SemEkran", out yeni))
                {
                    if (!yeni) return 0;
                    using (var ekran = new Ekran()) Application.Run(ekran);
                }
                return 0;
            }

            if (mod == "/raporlar")
            {
                bool yeni;
                using (var m = new Mutex(true, @"Local\SemRaporlar", out yeni))
                using (var goster = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\SemRaporlarGoster"))
                {
                    if (!yeni) { goster.Set(); return 0; } // zaten açıksa öne gelsin
                    Application.Run(new Yonetici.RaporPenceresi(goster));
                }
                return 0;
            }

            if (mod == "/paylas")
            {
                Ajan.PaylasForm.Calistir(args.Skip(1));
                return 0;
            }

            if (mod == "/isler") { Yonetici.IslerForm.Calistir(args.Contains("/ekle")); return 0; }

            if (mod == "/notlar") { Yonetici.NotlarForm.Calistir(args.Skip(1).FirstOrDefault() ?? ""); return 0; }

            if (mod == "/gelenler") { Ajan.Gelenler.Calistir(); return 0; }

            if (mod == "/yonetim")
            {
                bool tepsi = args.Skip(1).Any(a => a.Equals("/tepsi", StringComparison.OrdinalIgnoreCase));
                bool yeniden = args.Skip(1).Any(a => a.Equals("/yeniden", StringComparison.OrdinalIgnoreCase));
                // Güncellemeden sonra açık pencereyle yeniden başlarken: /ac:<jeton> (şifre tekrar sorulmaz)
                var jeton = args.Skip(1).Where(a => a.StartsWith("/ac:", StringComparison.OrdinalIgnoreCase)).Select(a => a.Substring(4)).FirstOrDefault() ?? "";
                bool ilk;
                using (var m = new Mutex(false, @"Local\SemYonetim"))
                using (var goster = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\SemYonetimGoster"))
                {
                    // Güncellemeden sonra kendini yeniden açarken eski sürümün kapanmasını bekle.
                    try { ilk = m.WaitOne(yeniden ? 15000 : 0); }
                    catch (AbandonedMutexException) { ilk = true; }
                    // Zaten açıksa (ör. saatin yanında bekliyorsa) o pencereyi öne getir.
                    if (!ilk) { if (!tepsi) goster.Set(); return 0; }
                    GorevCubugu.PaneliHazirla();
                    // Panel sessizce çökmesin: hata panel.log'a yazılır; arka plan iş parçacığında çökerse kendini yeniden açar
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                    Arayuz.Gorunus.Dinle();
                    Application.ThreadException += (s, e) => PanelHatasi("hata (ekran): " + e.Exception);
                    AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                    {
                        PanelHatasi("çöktü: " + e.ExceptionObject);
                        try
                        {
                            if ((DateTime.Now - Process.GetCurrentProcess().StartTime).TotalSeconds > 60)
                            { Process.Start(new ProcessStartInfo(Application.ExecutablePath, "/yonetim /tepsi /yeniden") { UseShellExecute = false }); }
                        }
                        catch { }
                    };
                    try { using (var panel = new Yonetici.AnaForm(tepsi, goster, jeton)) Application.Run(panel); }
                    finally { try { m.ReleaseMutex(); } catch { } }
                }
                return 0;
            }

            // Çift tıklanınca: kurulum / güncelleme / kaldırma penceresi (yönetici yetkisi gerekir)
            if (!YoneticiMi())
            {
                try { Process.Start(new ProcessStartInfo(Application.ExecutablePath) { Verb = "runas", UseShellExecute = true }); }
                catch { Arayuz.MesajKutusu.Bilgi(null, "Sem Ajan", "Kurulum için yönetici izni gerekiyor.", true); }
                return 0;
            }
            Application.Run(new KurulumForm());
            return 0;
        }

        static void PanelHatasi(string s)
        {
            try
            {
                var f = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sem", "panel.log");
                System.IO.File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  [" + Sem.Ortak.Sabitler.Surum + " pid " + Process.GetCurrentProcess().Id + "] " + s + Environment.NewLine, System.Text.Encoding.UTF8);
            }
            catch { }
        }

        // Ayrı metotta: LibreHardwareMonitor türleri yalnızca bu modda yüklenir
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static int SensorCalistir() => Sensor.Calistir();

        public static bool YoneticiMi()
        {
            using (var id = WindowsIdentity.GetCurrent())
                return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }
}
