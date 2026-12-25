using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.ServiceProcess;
using System.Threading;
using System.Windows.Forms;
using Sem.Ajan;
using Sem.Ortak;
using Sem.Arayuz;
using Mesaj = Sem.Arayuz.MesajKutusu;

namespace Sem
{
    static class Kurulum
    {
        public static bool KuruluMu { get { if (Yalitim.Etkin) return false; try { return ServiceController.GetServices().Any(s => s.ServiceName == AjanServis.HizmetAdi); } catch { return false; } } }

        public static string KuruluSurum
        {
            get { try { return KurulumSurumBilgisi()?.ProductVersion ?? ""; } catch { return ""; } }
        }

        static readonly object surumKilit = new object();
        static string surumAnahtar; static FileVersionInfo surumBilgi;

        /// <summary>Program Files'taki Sem.exe'nin GERÇEK sürüm bilgisi.
        /// Windows, çalışan sürecin kendi exe yoluyla sorulan sürümü dosyadan değil bellekteki (eski) kopyadan verir;
        /// bu yüzden açık panel güncellemeden sonra hep kendi eski sürümünü görüyordu. Dosya geçici bir yere kopyalanıp oradan okunur
        /// (yalnız dosya değiştiğinde; yoksa önceki sonuç kullanılır).</summary>
        public static FileVersionInfo KurulumSurumBilgisi()
        {
            var exe = AjanAyar.KurulumExe;
            if (!File.Exists(exe)) return null;
            var fi = new FileInfo(exe);
            var anahtar = fi.LastWriteTimeUtc.Ticks + "|" + fi.Length;
            lock (surumKilit)
            {
                if (anahtar == surumAnahtar && surumBilgi != null) return surumBilgi;
                var tmp = Path.Combine(Path.GetTempPath(), "sem-surum-" + Guid.NewGuid().ToString("N") + ".exe");
                try
                {
                    File.Copy(exe, tmp, true);
                    surumBilgi = FileVersionInfo.GetVersionInfo(tmp);
                    surumAnahtar = anahtar;
                    return surumBilgi;
                }
                finally { try { File.Delete(tmp); } catch { } }
            }
        }

        static void Komut(string exe, string arg)
        {
            using (var p = Process.Start(new ProcessStartInfo(exe, arg) { UseShellExecute = false, CreateNoWindow = true }))
                p.WaitForExit(60000);
        }

        static void HizmetiDurdur()
        {
            try
            {
                using (var sc = new ServiceController(AjanServis.HizmetAdi))
                {
                    if (sc.Status != ServiceControllerStatus.Stopped)
                    {
                        sc.Stop();
                        sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(30));
                    }
                }
            }
            catch { }
        }

        static void DigerSemleriKapat()
        {
            int ben;
            using (var kurulum = Process.GetCurrentProcess()) ben = kurulum.Id;
            foreach (var p in Process.GetProcessesByName("Sem"))
            using (p)
            {
                if (p.Id == ben) continue;
                try
                {
                    // Yalnız kurulu kopya. Aynı adda başka programlara dokunma.
                    if (!string.Equals(p.MainModule.FileName, AjanAyar.KurulumExe, StringComparison.OrdinalIgnoreCase)) continue;
                    if (TepsiSimgesi.CikisIste(p) || p.HasExited) continue;
                    p.Kill();
                    p.WaitForExit(5000);
                }
                catch { }
            }
        }

        /// <summary>Kendini Program Files\Sem\Sem.exe olarak kopyalar. Çalışan eski exe kilitliyse önce adını değiştirir
        /// (Windows çalışan bir exe'nin adının değiştirilmesine izin verir), böylece açık yönetim ekranı kapatılmaz.</summary>
        public static void ExeKopyala()
        {
            var kaynak = Application.ExecutablePath;
            var hedef = AjanAyar.KurulumExe;
            if (string.Equals(Path.GetFullPath(kaynak), Path.GetFullPath(hedef), StringComparison.OrdinalIgnoreCase)) return;
            Directory.CreateDirectory(AjanAyar.KurulumKlasoru);
            for (int i = 0; ; i++)
            {
                try
                {
                    if (File.Exists(hedef))
                    {
                        var eski = hedef + ".eski";
                        try { if (File.Exists(eski)) File.Delete(eski); } catch { eski = hedef + "." + DateTime.Now.Ticks + ".eski"; }
                        File.Move(hedef, eski);
                    }
                    File.Copy(kaynak, hedef, true);
                    return;
                }
                catch when (i < 20) { Thread.Sleep(500); }
            }
        }

        public static void EskileriTemizle()
        {
            try { foreach (var f in Directory.GetFiles(AjanAyar.KurulumKlasoru, "*.eski")) try { File.Delete(f); } catch { } } catch { }
        }

        static void HizmetiBaslat()
        {
            using (var sc = new ServiceController(AjanServis.HizmetAdi))
            {
                sc.Refresh();
                if (sc.Status != ServiceControllerStatus.Running) { sc.Start(); sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(30)); }
            }
        }

        public static void Kur(string sifre, bool yoneticiBilgisayari)
        {
            bool vardi = KuruluMu;
            if (vardi) HizmetiDurdur();
            DigerSemleriKapat();
            ExeKopyala();

            // Anahtar yazılmadan önce klasör kilitlenir (hizmet başlayana kadar ajan.ini kullanıcılara açık kalmasın)
            try { AjanAyar.KlasoruKoru(); } catch (Exception e) { Gunluk.Yaz("Kurulum: klasör izni ayarlanamadı: " + e.Message); }
            var ayar = AjanAyar.Oku();
            ayar.Anahtar = Sifreleme.AnahtarUret(sifre);
            ayar.OtomatikKapanma = !yoneticiBilgisayari;
            ayar.Yonetici = yoneticiBilgisayari;
            ayar.Yaz();
            DefenderIstisnasi();
            PaylasimPortlari(true);

            Directory.CreateDirectory(AjanAyar.OrtakKlasor);
            if (!File.Exists(AjanAyar.DuvarKagidi) && !File.Exists(Path.Combine(AjanAyar.Klasor, "duvar.png")))
                using (var s = typeof(Kurulum).Assembly.GetManifestResourceStream("duvar.png"))
                using (var f = File.Create(AjanAyar.DuvarKagidi)) s.CopyTo(f);

            var exe = AjanAyar.KurulumExe;
            if (!vardi)
                Komut("sc.exe", "create " + AjanServis.HizmetAdi + " binPath= \"\\\"" + exe + "\\\" /servis\" start= auto DisplayName= \"Sem Ajan\"");
            else
                Komut("sc.exe", "config " + AjanServis.HizmetAdi + " binPath= \"\\\"" + exe + "\\\" /servis\" start= auto");
            Komut("sc.exe", "description " + AjanServis.HizmetAdi + " \"Sem Ozel Egitim bilgisayar yonetimi\"");
            Komut("sc.exe", "failure " + AjanServis.HizmetAdi + " reset= 86400 actions= restart/5000/restart/5000/restart/5000");

            Komut("netsh.exe", "advfirewall firewall delete rule name=\"Sem Ajan\"");
            Komut("netsh.exe", "advfirewall firewall add rule name=\"Sem Ajan\" dir=in action=allow program=\"" + exe + "\" enable=yes profile=any");

            KisayolOlustur(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "Sem Ajan.lnk"), exe, "/yonetim");
            // Yönetici bilgisayarında masaüstü kısayolu ve Windows açılınca saatin yanında hızlı panel.
            foreach (var (yer, arg) in new[] { (Environment.SpecialFolder.CommonDesktopDirectory, "/yonetim"), (Environment.SpecialFolder.CommonStartup, "/yonetim /tepsi") })
            {
                var lnk = Path.Combine(Environment.GetFolderPath(yer), "Sem Ajan.lnk");
                if (yoneticiBilgisayari) KisayolOlustur(lnk, exe, arg);
                else try { File.Delete(lnk); } catch { }
            }

            PanelKisayolKimlikleri();

            // Her bilgisayarda: üstüne dosya bırakınca gönderme penceresini açan "Sem Paylaş" kısayolu.
            KisayolOlustur(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "Sem Paylaş.lnk"), exe, "/paylas", "Dosyaları bilgisayarlara ve telefonlara gönder");
            if (yoneticiBilgisayari) try { Paylasim.OrtakKaynakHazirla(); } catch { }

            HizmetiBaslat();
        }

        /// <summary>Başlat menüsü ve masaüstündeki "Sem Ajan" kısayolları panelle aynı kimliği taşır: buradan sabitlenen simge pencereyle birleşir.</summary>
        static void PanelKisayolKimlikleri()
        {
            foreach (var yer in new[] { Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.CommonDesktopDirectory })
                GorevCubugu.KimlikYaz(Path.Combine(Environment.GetFolderPath(yer), "Sem Ajan.lnk"));
        }

        /// <summary>Program ve veri klasörlerini Windows Defender taramasının dışında tutar (yanlış alarmla silinmesin).</summary>
        /// <summary>LocalSend (telefon) paylaşımı http.sys üzerinden çalıştığı için program kuralı yetmez; port kuralı gerekir.</summary>
        public static void PaylasimPortlari(bool ekle)
        {
            try
            {
                Komut("netsh.exe", "advfirewall firewall delete rule name=\"Sem Paylas\"");
                if (!ekle) return;
                Komut("netsh.exe", "advfirewall firewall add rule name=\"Sem Paylas\" dir=in action=allow protocol=TCP localport=53317 profile=any");
                Komut("netsh.exe", "advfirewall firewall add rule name=\"Sem Paylas\" dir=in action=allow protocol=UDP localport=53317 profile=any");
            }
            catch { }
        }

        public static void DefenderIstisnasi()
        {
            try
            {
                var yollar = "'" + AjanAyar.KurulumKlasoru.Replace("'", "''") + "','" + AjanAyar.Klasor.Replace("'", "''") + "'";
                Komut("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"Add-MpPreference -ExclusionPath " + yollar + " -ErrorAction SilentlyContinue\"");
            }
            catch { }
        }

        public static void Kaldir()
        {
            HizmetiDurdur();
            Komut("sc.exe", "delete " + AjanServis.HizmetAdi);
            DigerSemleriKapat();
            Komut("netsh.exe", "advfirewall firewall delete rule name=\"Sem Ajan\"");
            PaylasimPortlari(false);
            foreach (var yer in new[] { Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.CommonDesktopDirectory, Environment.SpecialFolder.CommonStartup })
                try { File.Delete(Path.Combine(Environment.GetFolderPath(yer), "Sem Ajan.lnk")); } catch { }
            try { File.Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "Sem Paylaş.lnk")); } catch { }
            try
            {
                var yollar = "'" + AjanAyar.KurulumKlasoru.Replace("'", "''") + "','" + AjanAyar.Klasor.Replace("'", "''") + "'";
                Komut("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"Remove-MpPreference -ExclusionPath " + yollar + " -ErrorAction SilentlyContinue\"");
            }
            catch { }
            try { Directory.Delete(AjanAyar.Klasor, true); } catch { }
            // Çalışan exe kendini silemez; kısa bir bekleyişten sonra cmd silsin.
            Process.Start(new ProcessStartInfo("cmd.exe", "/c ping 127.0.0.1 -n 3 >nul & rmdir /s /q \"" + AjanAyar.KurulumKlasoru + "\"") { CreateNoWindow = true, UseShellExecute = false });
        }

        public static void KisayolOlustur(string lnk, string hedef, string arg, string aciklama = "Sem Ajan bilgisayar yönetimi")
        {
            try
            {
                var t = Type.GetTypeFromProgID("WScript.Shell");
                dynamic sh = Activator.CreateInstance(t);
                dynamic k = sh.CreateShortcut(lnk);
                k.TargetPath = hedef; k.Arguments = arg; k.IconLocation = hedef + ",0"; k.Description = aciklama;
                k.Save();
            }
            catch (Exception e) { try { Ajan.Gunluk.Yaz("Kısayol (COM): " + e.Message); } catch { } }
            if (File.Exists(lnk)) return;
            // Yedek yol: PowerShell üzerinden (hizmette COM bağlanamazsa)
            try
            {
                string Q(string x) => "'" + (x ?? "").Replace("'", "''") + "'";
                var ps = "$s=(New-Object -ComObject WScript.Shell).CreateShortcut(" + Q(lnk) + ");$s.TargetPath=" + Q(hedef) + ";$s.Arguments=" + Q(arg)
                         + ";$s.IconLocation=" + Q(hedef + ",0") + ";$s.Description=" + Q(aciklama) + ";$s.Save()";
                var enc = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(ps));
                using (var p = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -EncodedCommand " + enc) { CreateNoWindow = true, UseShellExecute = false }))
                    p?.WaitForExit(20000);
            }
            catch (Exception e) { try { Ajan.Gunluk.Yaz("Kısayol (PowerShell): " + e.Message); } catch { } }
        }

        /// <summary>Yeni sürüm: hizmet tarafından ProgramData\Sem\guncelle\Sem.exe /guncelle olarak başlatılır.</summary>
        /// <summary>Durdurulan hizmetin süreci gerçekten kapanana kadar bekler (15 sn), kapanmazsa kapatır;
        /// yoksa yeni hizmet bağlantı noktasını açamaz ve bilgisayar panelde kapalı görünür.</summary>
        static void EskiSureciBekle()
        {
            var ben = System.Diagnostics.Process.GetCurrentProcess();
            for (int i = 0; i < 30; i++)
            {
                var eski = System.Diagnostics.Process.GetProcessesByName("Sem").Where(p =>
                {
                    try { return p.Id != ben.Id && p.SessionId == ben.SessionId && string.Equals(p.MainModule.FileName, AjanAyar.KurulumExe, StringComparison.OrdinalIgnoreCase); }
                    catch { return false; }
                }).ToList();
                if (eski.Count == 0) return;
                if (i == 29) foreach (var p in eski) try { p.Kill(); p.WaitForExit(5000); Gunluk.Yaz("Güncelleme: kapanmayan eski hizmet süreci kapatıldı"); } catch { }
                else Thread.Sleep(500);
            }
        }

        public static int KendiniGuncelle()
        {
            try
            {
                Thread.Sleep(2000);
                HizmetiDurdur();
                EskiSureciBekle();
                DefenderIstisnasi();
                PaylasimPortlari(true);
                ExeKopyala();
                try
                {
                    // 1.4: her bilgisayara "Sem Paylaş" kısayolu
                    var lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "Sem Paylaş.lnk");
                    if (!File.Exists(lnk)) KisayolOlustur(lnk, AjanAyar.KurulumExe, "/paylas", "Dosyaları bilgisayarlara ve telefonlara gönder");
                    if (AjanAyar.Oku().Yonetici) Paylasim.OrtakKaynakHazirla();
                }
                catch { }
                PanelKisayolKimlikleri();
                Gunluk.Yaz("Güncellendi: " + Sabitler.Surum);
                HizmetiBaslat();
                return 0;
            }
            catch (Exception e)
            {
                Gunluk.Yaz("Güncelleme hatası: " + e.Message);
                try { HizmetiBaslat(); } catch { }
                return 1;
            }
        }
    }

    class KurulumForm : ModernForm
    {
        readonly Giris sifre1, sifre2;
        readonly Anahtar yonetici;
        readonly Buton kur, kaldir;
        readonly Label durum;

        public KurulumForm() : this(Kurulum.KuruluMu, AjanAyar.Oku(), null) { }

        /// <summary>Önizleme kurulu ve kurulu değil hâllerini, bilgisayara bakmadan bu kurucuyla gösterir.</summary>
        internal KurulumForm(bool kurulu, AjanAyar ayar, string kuruluSurum) : base(null, 340, 520)
        {
            bool anahtarVar = kurulu && ayar.Anahtar != null;
            Text = "Sem Ajan Kurulum"; ShowInTaskbar = true; StartPosition = FormStartPosition.CenterScreen;
            int g = Icerik.Width;

            // Üstte cam ışığı içinde logo; altında kısa form. Pencere içindekiler kadar yer kaplar
            Icerik.SetBounds(Tema.S(24), Tema.S(24), ClientSize.Width - Tema.S(48), ClientSize.Height - Tema.S(44)); g = Icerik.Width; CamBoyu = Tema.S(170);
            var logo = new LogoKaro { Size = Tema.S(72, 72) }; logo.Location = new Point((g - logo.Width) / 2, 0);
            var bas = Yazi.Etiket("Sem Ajan", Tema.Pt.Buyuk, true, Renk.Yazi, false);
            bas.TextAlign = ContentAlignment.MiddleCenter; bas.SetBounds(0, Tema.S(74), g, Tema.S(30));
            var slogan = Yazi.Etiket("Her adım bir başarı, her çocuk bir dünya.", Tema.Pt.Ikincil, false, Renk.Yazi2, false);
            slogan.TextAlign = ContentAlignment.MiddleCenter; slogan.SetBounds(0, Tema.S(103), g, Tema.S(18));
            durum = Yazi.Etiket(kurulu ? "Kurulu " + (kuruluSurum ?? Kurulum.KuruluSurum) + ", yeni " + Sabitler.Surum : "Bu bilgisayarda kurulu değil", Tema.Pt.Ikincil, true, kurulu ? Renk.YesilKoyu : Renk.Vurgu, false);
            durum.TextAlign = ContentAlignment.MiddleCenter; durum.SetBounds(0, Tema.S(125), g, Tema.S(20));
            Icerik.Controls.AddRange(new Control[] { logo, bas, slogan, durum });

            int y = Tema.S(156);
            Giris Sifre(string etiket, string aciklama, string ipucu, bool gorunsun)
            {
                var l = Yazi.Etiket(etiket, Tema.Pt.Ikincil, true, Renk.Yazi); l.Location = new Point(0, y); l.Visible = gorunsun; Icerik.Controls.Add(l);
                var k = new Giris(true) { Location = new Point(0, y + Tema.S(19)), Width = g, GozVar = true, Bicim = GirisBicimi.Yok, Ipucu = ipucu, Visible = gorunsun }; k.Kutu.AccessibleName = etiket; Icerik.Controls.Add(k);
                if (!gorunsun) return k;
                y = k.Bottom + Tema.S(3);
                if (aciklama != "") { var a = Yazi.Etiket(aciklama, Tema.Pt.Ikincil, false, Renk.Yazi2, false); a.SetBounds(0, y, g, Tema.S(17)); Icerik.Controls.Add(a); y = a.Bottom; }
                y += Tema.S(8); return k;
            }
            sifre1 = Sifre("Yönetici şifresi", anahtarVar ? "" : "Bütün bilgisayarlarda aynı olmalı", anahtarVar ? "" : "En az 4 karakter", true);
            sifre2 = Sifre("Şifre tekrar", "", "", !anahtarVar);

            yonetici = new Anahtar("Yönetici bilgisayarı", "Otomatik kapanmaz, yönetim ekranı masaüstüne ve saatin yanına eklenir.") { Location = new Point(0, y), Width = g, Acik = kurulu && !ayar.OtomatikKapanma };
            Icerik.Controls.Add(yonetici);
            // Pencere içindekiler kadar yer kaplar: tek şifre sorulan güncellemede ortada boşluk kalmasın
            int ih = yonetici.Bottom + Tema.S(18) + Tema.S(kurulu ? 32 + Olcu.Buton + 6 : 32);
            ClientSize = new Size(ClientSize.Width, ih + Tema.S(44)); Icerik.Height = ih;

            kur = new Buton(kurulu ? "Güncelle" : "Kur", kurulu ? Ik.Esitle : Ik.Indir, ButonTuru.Birincil) { Width = g, Height = Tema.S(32), Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom };
            kur.Location = new Point(0, Icerik.Height - Tema.S(kurulu ? 32 + Olcu.Buton + 6 : 32));
            kur.Click += (s, e) => KurTikla(anahtarVar, ayar);
            Icerik.Controls.Add(kur);
            kaldir = new Buton("Bu bilgisayardan kaldır", Ik.Sil, ButonTuru.Sade) { Visible = kurulu, Anchor = AnchorStyles.Bottom, ForeColorOzel = Renk.Hata };
            kaldir.BoyutAyarla(); kaldir.Location = new Point((g - kaldir.Width) / 2, Icerik.Height - kaldir.Height);
            kaldir.Click += (s, e) => KaldirTikla(ayar);
            Icerik.Controls.Add(kaldir);
            AcceptButton = null;
            sifre1.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter && !sifre2.Visible) { e.SuppressKeyPress = true; KurTikla(anahtarVar, ayar); } };
            sifre2.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; KurTikla(anahtarVar, ayar); } };
            Shown += (s, e) => sifre1.Focus();
            // Kurulum yarıda kalmasın: iş bitene kadar pencere kapanmaz
            FormClosing += (s, e) => { if (suruyor && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; DialogResult = DialogResult.None; } };
        }
        /// <summary>Logonun oturduğu beyaz cam karo.</summary>
        class LogoKaro : Control
        {
            readonly Image logo = Tema.Logo();
            public LogoKaro() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true); BackColor = Color.Transparent; }
            protected override void Dispose(bool d) { if (d) logo?.Dispose(); base.Dispose(d); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; Tema.Kaliteli(g); int p = Tema.S(4);
                Tema.YuzenKart(g, new RectangleF(p, p - 1, Width - 2 * p, Height - 2 * p), Tema.S(16), Renk.KoyuMu ? Renk.Yuzey : Color.FromArgb(235, 255, 255, 255), 0.6f, Renk.KoyuMu ? Renk.CizgiKoyu : Color.FromArgb(200, 255, 255, 255));
                if (logo == null) return; float b = Tema.S(46), o = Math.Min(b / logo.Width, b / logo.Height);
                g.DrawImage(logo, (Width - logo.Width * o) / 2f, (Height - logo.Height * o) / 2f - 1, logo.Width * o, logo.Height * o);
            }
        }
        bool suruyor;
        void Kilitle(bool v) { suruyor = v; UseWaitCursor = v; kur.Enabled = kaldir.Enabled = sifre1.Enabled = sifre2.Enabled = yonetici.Enabled = !v; if (KapatDugmesi != null) KapatDugmesi.Enabled = !v; }

        void KurTikla(bool anahtarVar, AjanAyar ayar)
        {
            if (sifre1.Text.Length < 4) { Uyar("Şifre en az 4 karakter olmalı."); return; }
            if (anahtarVar)
            {
                if (!Sifreleme.Esit(Sifreleme.AnahtarUret(sifre1.Text), ayar.Anahtar)) { Uyar("Şifre yanlış. Bu bilgisayara daha önce kurulurken kullanılan yönetici şifresini girin."); return; }
            }
            else if (sifre1.Text != sifre2.Text) { Uyar("İki şifre aynı değil."); return; }

            Calis(() => Kurulum.Kur(sifre1.Text, yonetici.Acik),
                  "Kurulum tamamlandı",
                  "Sem Ajan bu bilgisayarda arka planda çalışıyor. Bu pencereyi kapatabilirsiniz." +
                  (yonetici.Acik ? "\n\nYönetim ekranını masaüstündeki \"Sem Ajan\" kısayolundan açabilirsiniz." : ""));
        }

        void KaldirTikla(AjanAyar ayar)
        {
            if (ayar.Anahtar != null && !Sifreleme.Esit(Sifreleme.AnahtarUret(sifre1.Text), ayar.Anahtar)) { Uyar("Kaldırmak için yönetici şifresini yukarıya yazın."); return; }
            if (Mesaj.Sor(this, "Sem Ajan kaldırılsın mı?", "Bu bilgisayar artık yönetim ekranında görünmeyecek ve otomatik kapanmayacak.", "Kaldır", true) != true) return;
            Calis(Kurulum.Kaldir, "Kaldırıldı", "Sem Ajan bu bilgisayardan kaldırıldı.");
        }

        void Calis(Action is_, string baslik, string basariMetni)
        {
            Kilitle(true); durum.Text = "Kuruluyor, pencereyi kapatmayın…"; if (is_ == Kurulum.Kaldir) durum.Text = "Kaldırılıyor, pencereyi kapatmayın…"; durum.ForeColor = Renk.Vurgu;
            var t = new Thread(() =>
            {
                string hata = null;
                try { is_(); } catch (Exception e) { hata = e.Message; }
                BeginInvoke((Action)(() =>
                {
                    Kilitle(false);
                    if (hata == null) { Mesaj.Bilgi(this, baslik, basariMetni); Close(); }
                    else { durum.Text = "İşlem tamamlanamadı"; durum.ForeColor = Renk.HataKoyu; Uyar("İşlem tamamlanamadı:\n" + hata); }
                }));
            }) { IsBackground = true };
            t.Start();
        }

        /// <summary>Önizleme: sürüyor (hata null) ya da yarıda kaldı.</summary>
        internal void OnizlemeDurum(bool suruyorMu, string yazi) { Kilitle(suruyorMu); durum.Text = yazi; durum.ForeColor = suruyorMu ? Renk.Vurgu : Renk.HataKoyu; }

        void Uyar(string s) => Mesaj.Bilgi(this, "Dikkat", s, true);
    }
}
