using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.IO.Pipes;
using System.Media;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Sem.Ortak;
using Sem.Arayuz;

namespace Sem.Ajan
{
    /// <summary>
    /// Oturum açmış kullanıcının masaüstünde görünmeden çalışan kısım: duyuru ve kapanma uyarısı pencereleri,
    /// duvar kâğıdı, ekran kilitleme. Komutları hizmetten yerel bir kanal (named pipe) üzerinden alır.
    /// </summary>
    public class Ekran : ApplicationContext
    {
        readonly Form gizli;
        StreamWriter yaz;
        readonly object yazKilit = new object();
        UyariForm uyari;
        string duvarYolu; bool duvarKoru;
        string duvarKip = "", duvarOda = "", duvarTon = ""; DateTime duvarGunu; bool duvarKoyuCizildi;
        readonly System.Windows.Forms.Timer duvarBekci;
        NotifyIcon tepsi;
        string kokKlasor = "";

        IsKarti kart;
        readonly System.Windows.Forms.Timer kartZaman;
        /// <summary>Yapılacaklar penceresi ayrı süreçte açılır; kapanınca kart hemen yenilenir.</summary>
        void IslerAc(bool ekle)
        {
            try
            {
                var p = Yonetici.IslerForm.Surec(ekle);
                p.Exited += (s, e) => { try { gizli.BeginInvoke((Action)KartDenetle); } catch (InvalidOperationException) { } p.Dispose(); };
                p.Start();
            }
            catch (Exception e) { Gunluk.Yaz("Yapılacaklar penceresi açılamadı: " + e.Message); }
        }

        string kartHatasi;
        void KartDenetle()
        {
            try
            {
                // Kullanıcı kartı açtıysa ya da yönetim bu bilgisayara iş gönderdiyse görünür
                bool acik = Yonetici.IslerDeposu.Kart().Acik || Yonetici.IslerDeposu.UzakVar;
                if (kart != null && (kart.IsDisposed || !acik)) { if (!kart.IsDisposed) kart.Close(); kart.Dispose(); kart = null; }
                if (!acik) return;
                if (kart == null) { kart = new IsKarti(() => IslerAc(true), (id, gun) => { var i = Sem.Mantik.IsMantik.Isaret(id, gun).Split('|'); return Gonder("IS_YAPILDI", i[0], i[1]); }); kart.Ac(); }
                else kart.Denetle();
            }
            catch (Exception e) { if (kartHatasi != e.Message) { kartHatasi = e.Message; Gunluk.Yaz("Yapılacaklar kartı: " + e.Message); } } // bu süreçte yakalanmayan hata pencereleri de düşürür; kart bir sonraki turda yeniden denenir
        }

        // ------------------------------------------------------------------ Notlar: kart, hızlı not, klavye kısayolu
        NotKarti notKarti; string notHatasi, notDamgasi; DateTime notTemizlik; NotKisayolu notKisayol;
        readonly List<IDisposable> notOlaylari = new List<IDisposable>();

        /// <summary>Panel ve Notlar penceresi ayrı süreçtir: "yeni not aç" ve "notlar değişti" bu olaylarla hemen gelir.</summary>
        void NotOlayi(string ad, Action is_)
        {
            var h = new EventWaitHandle(false, EventResetMode.AutoReset, ad);
            var b = ThreadPool.RegisterWaitForSingleObject(h, (s, z) => { try { gizli.BeginInvoke(is_); } catch (InvalidOperationException) { } }, null, -1, false);
            notOlaylari.Add(new NotOlayKaydi(b, h));
        }
        sealed class NotOlayKaydi : IDisposable
        {
            readonly RegisteredWaitHandle b; readonly EventWaitHandle h;
            public NotOlayKaydi(RegisteredWaitHandle b, EventWaitHandle h) { this.b = b; this.h = h; }
            public void Dispose() { b.Unregister(null); h.Dispose(); }
        }

        void HizliNot() { NotPaneli.HizliNot(Gorunus.KartKoyu, NotDenetle); }
        void NotlarAc() { try { Yonetici.NotlarForm.Baslat(""); } catch (Exception e) { Gunluk.Yaz("Notlar penceresi açılamadı: " + e.Message); } }

        void NotDenetle()
        {
            try
            {
                var damga = Sem.Mantik.NotDeposu.Damga();
                if (damga != notDamgasi)
                {
                    // Yönetimden yeni not: kart açılır, bir kez haber verilir
                    foreach (var n in Sem.Mantik.NotDeposu.YeniGelenler())
                    {
                        var id = n.Id; new BildirimForm("Yeni not", "Yönetimden: " + Sem.Mantik.NotMantik.Baslik(n.Metin), Ik.Not, Renk.Mavi, () => NotPaneli.Goster(notKarti?.KartAlani ?? NotPaneli.TepsiYani(), id, Gorunus.KartKoyu, NotDenetle)).Show();
                    }
                    notKisayol.Ayarla(Sem.Mantik.NotDeposu.Kart());
                    notDamgasi = Sem.Mantik.NotDeposu.Damga();
                }
                if (notTemizlik != DateTime.Today) { notTemizlik = DateTime.Today; Sem.Mantik.NotDeposu.Temizle(DateTime.UtcNow); }
                bool acik = Sem.Mantik.NotDeposu.Kart().Acik;
                if (notKarti != null && (notKarti.IsDisposed || !acik)) { if (!notKarti.IsDisposed) notKarti.Close(); notKarti.Dispose(); notKarti = null; }
                if (!acik) return;
                if (notKarti == null) { var k = new NotKarti(NotDenetle); try { k.Ac(); } catch { k.Dispose(); throw; } notKarti = k; } else notKarti.Denetle();
            }
            catch (Exception e) { if (notHatasi != e.Message) { notHatasi = e.Message; Gunluk.Yaz("Not kartı: " + e.Message); } }
        }

        /// <summary>Güncelleme ve çıkışta açık not kaybolmasın.</summary>
        protected override void ExitThreadCore() { NotPaneli.HepsiniKaydet(); base.ExitThreadCore(); }

        public Ekran()
        {
            gizli = new Form { ShowInTaskbar = false, WindowState = FormWindowState.Minimized, Opacity = 0 };
            var _ = gizli.Handle; // pencere kolu oluşsun ki başka iş parçacığından BeginInvoke yapılabilsin
            duvarBekci = new System.Windows.Forms.Timer { Interval = 60000 };
            duvarBekci.Tick += (s, e) => { if (duvarKip != "" && (duvarGunu != DateTime.Today || (duvarTon == "otomatik" && Duvar.WindowsKoyu() != duvarKoyuCizildi))) DuvarCiz(); DuvarKontrol(false); };
            duvarBekci.Start();
            // Yapılacaklar kartı: kullanıcı açtıysa ya da yönetim bu bilgisayara iş gönderdiyse
            // İlk bakış oturum açılır açılmaz, sonra 10 saniyede bir (yalnız dosya zamanlarına bakılır)
            kartZaman = new System.Windows.Forms.Timer { Interval = 1500 };
            kartZaman.Tick += (s, e) => { kartZaman.Interval = 10000; KartDenetle(); NotDenetle(); };
            kartZaman.Start();
            notKisayol = new NotKisayolu(HizliNot);
            Gorunus.Degisti += () => { KartDenetle(); NotDenetle(); };
            try { NotOlayi(Yonetici.NotlarForm.YeniNotOlayi, HizliNot); NotOlayi(Yonetici.NotlarForm.DegistiOlayi, NotDenetle); } catch (Exception e) { Gunluk.Yaz("Not olayları: " + e.Message); }
            new Thread(Dongu) { IsBackground = true }.Start();
            try { GonderMenusu(); } catch { }
            try { SagTikMenusu(); } catch { }
            // Açık yönetim paneli varsa yeni sürüme geçsin (güncellemeden sonra bu taraf yeni sürümle açılır)
            try { EventWaitHandle ys; if (EventWaitHandle.TryOpenExisting(@"Local\SemYeniSurum", out ys)) using (ys) ys.Set(); } catch { }
            try { PaneliGeriGetir(); } catch { }
            // Ana bilgisayarda Sem Ajan simgesi varken ayrı "Sem Paylaş" simgesi gösterilmez (ikisi tek simgede)
            TepsiAyarla(false);
            TepsiSimgesi.Goster(tepsi, ExitThread, PanelAcik);
        }

        /// <summary>Dosyaya sağ tık > Gönder > "Sem Paylaş".</summary>
        static void GonderMenusu()
        {
            var k = Environment.GetFolderPath(Environment.SpecialFolder.SendTo);
            if (string.IsNullOrEmpty(k)) return;
            var lnk = Path.Combine(k, "Sem Paylaş.lnk");
            if (!File.Exists(lnk)) Kurulum.KisayolOlustur(lnk, Application.ExecutablePath, "/paylas", "Dosyaları bilgisayarlara ve telefonlara gönder");
        }

        /// <summary>Dosya ve klasöre sağ tık > "Sem ile gönder" (çok seçimde her dosya aynı Sem Paylaş penceresine eklenir).</summary>
        static void SagTikMenusu()
        {
            var exe = Application.ExecutablePath;
            foreach (var tur in new[] { "*", "Directory" })
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + tur + @"\shell\SemIleGonder"))
                {
                    k.SetValue("", "Sem ile gönder");
                    k.SetValue("Icon", "\"" + exe + "\",0");
                    k.SetValue("MultiSelectModel", "Player");
                    using (var c = k.CreateSubKey("command")) c.SetValue("", "\"" + exe + "\" /paylas \"%1\"");
                }
        }

        /// <summary>Windows 11'de klasik (tam) sağ tık menüsü; Windows 10'a dokunulmaz. Bir sonraki oturum açılışında etkinleşir.</summary>
        static void KlasikMenu(bool ac)
        {
            if (Environment.OSVersion.Version.Build < 22000) return;
            const string yol = @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}";
            if (ac) using (var k = Registry.CurrentUser.CreateSubKey(yol + @"\InprocServer32")) k.SetValue("", "");
            else Registry.CurrentUser.DeleteSubKeyTree(yol, false);
        }

        static void PaylasAc() { try { System.Diagnostics.Process.Start(Application.ExecutablePath, "/paylas"); } catch { } }

        void KlasorAc(string k)
        {
            if (string.IsNullOrEmpty(k) || !Directory.Exists(k)) k = Klasorler.Kok; // hizmetten bilgi gelmediyse ya da klasör taşındıysa o an bulunur
            try
            {
                if (Directory.Exists(k)) System.Diagnostics.Process.Start("explorer.exe", "\"" + k + "\"");
                else new BildirimForm("Klasör bulunamadı", "Sem Dosyalar klasörü yerinde değil. İlk dosya gelince yeniden oluşur.", Ik.Klasor, Renk.Turuncu).Show();
            }
            catch { }
        }

        /// <summary>Gelen dosyanın klasörünü açar; tek dosyaysa o dosya seçili gelir (dosyanın kendisi açılmaz).</summary>
        void GeleniAc(string klasor, string ad)
        {
            try { var y = ad == "" ? "" : Path.Combine(klasor, ad); if (y != "" && File.Exists(y)) { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + y + "\""); return; } } catch { }
            KlasorAc(klasor);
        }

        // Kabul edilen, henüz gelmemiş dosyalar: "alınıyor" kartı ve gelince klasör açılsın mı
        readonly List<(string kimden, bool ac, DateTime an, BildirimForm kart)> alinan = new List<(string, bool, DateTime, BildirimForm)>();

        void AlimBasladi(string kimden, bool ac)
        {
            var kart = new BildirimForm("Dosya alınıyor", kimden + " gönderiyor. Bitince " + (ac ? "klasör açılacak." : "burada haber verilecek."), Ik.Indir, Renk.Mavi, kalici: true);
            alinan.RemoveAll(x => (DateTime.Now - x.an).TotalHours > 2);
            alinan.Add((kimden, ac, DateTime.Now, kart));
            var t = new System.Windows.Forms.Timer { Interval = 5 * 60 * 1000 };
            t.Tick += (s, e) => { t.Dispose(); if (kart.IsDisposed) return; kart.Close(); new BildirimForm("Dosya henüz gelmedi", kimden + " tarafından gönderilen dosya 5 dakikadır tamamlanmadı. Gelirse haber verilir.", Ik.Uyari, Renk.Turuncu).Show(); };
            kart.FormClosed += (s, e) => t.Dispose();
            t.Start(); kart.Show();
        }

        bool paylasimAcik;

        /// <summary>Ana bilgisayarda güncellemeden sonra yönetim paneli (saatin yanındaki simge) kapanmış kaldıysa
        /// yeni sürümle yeniden açar. Yalnız Windows açılışında paneli başlatan kısayol varsa ve bu açılış bir sürüm değişikliğiyse.</summary>
        static void PaneliGeriGetir()
        {
            var lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), "Sem Ajan.lnk");
            if (!File.Exists(lnk)) return;
            var k = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sem");
            Directory.CreateDirectory(k);
            var f = Path.Combine(k, "ekran_surum.txt");
            var eski = File.Exists(f) ? File.ReadAllText(f).Trim() : "";
            File.WriteAllText(f, Sabitler.Surum);
            if (eski == "" || eski == Sabitler.Surum) return;
            new Thread(() =>
            {
                // Açık panel kendisi geçer (en geç ~1 dk). 2 dakika sonra hiç panel yoksa saatin yanına yeni sürümle açılır.
                Thread.Sleep(120000);
                if (PanelAcik()) return;
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Application.ExecutablePath, "/yonetim /tepsi") { UseShellExecute = false }); Gunluk.Yaz("Güncelleme: yönetim paneli yeni sürümle açıldı"); } catch { }
            }) { IsBackground = true }.Start();
        }

        static bool PanelAcik()
        {
            try { Mutex m; if (Mutex.TryOpenExisting(@"Local\SemYonetim", out m)) { m.Dispose(); return true; } } catch (UnauthorizedAccessException) { return true; } catch { }
            return false;
        }

        ToolStripItem[] paylasimOgeleri = new ToolStripItem[0];

        /// <summary>Tepsi menüsünün öğeleri (önizleme de bunu kullanır). Döndürdükleri paylaşım kapalıyken gizlenir.</summary>
        internal static ToolStripItem[] TepsiDoldur(TepsiMenusu m, Action paylas, Action klasorAc, Action gelenler, Action raporAc, Action sorun, out ToolStripItem raporlar, Action yavas = null, Action isler = null, Action yeniNot = null, Action notlar = null, Action gorunum = null)
        {
            var gonder = m.Ekle("Dosya gönder…", Ik.GonderOk, (s, e) => paylas());
            var klasor = m.Ekle("Sem Dosyalar", Ik.Klasor, (s, e) => klasorAc());
            m.Ekle("Gelenler", Ik.Indir, (s, e) => gelenler());
            m.Ayrac();
            m.Ekle("Yeni not", Ik.Ekle, (s, e) => yeniNot?.Invoke());
            m.Ekle("Notlar", Ik.Not, (s, e) => notlar?.Invoke());
            m.Ekle("Yapılacaklar", Ik.Takvim, (s, e) => isler?.Invoke());
            // Raporlar erişimi verilen bilgisayarlarda masaüstü kısayolunun yanında burada da (kısayol silinse de bulunur)
            raporlar = m.Ekle("Raporlar", Ik.Belge, (s, e) => raporAc());
            m.Ekle("Sorun bildir…", Ik.Uyari, (s, e) => sorun());
            m.Ekle("Bilgisayarım yavaş", Ik.Aktivite, (s, e) => yavas?.Invoke());
            m.Ekle("Görünüm…", Ik.Gunes, (s, e) => gorunum?.Invoke());
            return new ToolStripItem[] { gonder, klasor };
        }

        /// <summary>
        /// Saatin yanındaki simge her zaman vardır ("Sorun bildir" için); paylaşım kapalıysa yalnız paylaşım öğeleri gizlenir.
        /// Ana bilgisayarda yönetim paneli açıkken simge onun simgesinde birleşir.
        /// </summary>
        void TepsiAyarla(bool acik)
        {
            paylasimAcik = acik;
            if (tepsi == null)
            {
                tepsi = new NotifyIcon { Icon = ModernForm.UygulamaIkonu };
                var m = new TepsiMenusu(); ToolStripItem raporlar;
                paylasimOgeleri = TepsiDoldur(m, PaylasAc, () => KlasorAc(kokKlasor), Gelenler.Ac,
                    () => { try { System.Diagnostics.Process.Start(Application.ExecutablePath, "/raporlar"); } catch { } }, SorunAc, out raporlar, YavasBildir, () => IslerAc(false), HizliNot, NotlarAc, GorunumSor);
                raporlar.Visible = RaporErisimiVar();
                m.Opening += (s, e) => raporlar.Visible = RaporErisimiVar();
                tepsi.ContextMenuStrip = m;
                tepsi.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) { if (paylasimAcik) PaylasAc(); else SorunAc(); } };
            }
            foreach (var o in paylasimOgeleri) o.Visible = acik;
            tepsi.Text = acik ? "Sem Paylaş: dosya gönder" : "Sem: sorun bildir";
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && tepsi != null)
            {
                var menu = tepsi.ContextMenuStrip;
                tepsi.Dispose();
                tepsi = null;
                menu?.Dispose();
                duvarBekci.Dispose();
                kartZaman.Dispose();
                // Güncellemede pencere kapanış olayı gelmez: "geri al" süresindeki işaret yitmesin
                if (kart != null) { if (!kart.IsDisposed) try { kart.Kaydet(true); } catch (Exception e) { Gunluk.Yaz("Yapılacaklar kartı: " + e.Message); } kart.Dispose(); }
                NotPaneli.HepsiniKaydet(); notKarti?.Dispose(); notKisayol.Dispose(); foreach (var o in notOlaylari) o.Dispose();
                gizli.Dispose();
            }
            base.Dispose(disposing);
        }

        static bool RaporErisimiVar()
        {
            try { var f = Rapor.RaporArsivi.KisayolDosya; return File.Exists(f) && File.ReadAllText(f).Trim() != ""; } catch { return false; }
        }

        ModernForm gorunumFormu;
        /// <summary>Bu bilgisayarın görünümünü seçtirir. Yönetim panelinde aynı seçim Ayarlar'dadır.</summary>
        void GorunumSor()
        {
            if (gorunumFormu != null && !gorunumFormu.IsDisposed) { gorunumFormu.Activate(); return; }
            gorunumFormu = GorunumFormu(s => { if (!Gorunus.Sec(s)) MesajKutusu.Bilgi(null, "Görünüm", "Seçiminiz kaydedilemedi, görünüm değişmedi.", true); });
            gorunumFormu.FormClosed += (s, e) => { gorunumFormu.Dispose(); gorunumFormu = null; };
            gorunumFormu.StartPosition = FormStartPosition.CenterScreen; gorunumFormu.TopMost = true; gorunumFormu.Show(); gorunumFormu.Activate();
        }

        internal static ModernForm GorunumFormu(Action<GorunusSecimi> secildi)
        {
            string A(GorunusSecimi s, string aciklama) => Gorunus.Secim == s ? "Şu an seçili" : aciklama;
            return MesajKutusu.SecimFormu("Görünüm", "Sem Ajan pencerelerinin rengi. Yalnız bu bilgisayarda değişir.", n => secildi((GorunusSecimi)n),
                ("Açık", A(GorunusSecimi.Acik, "Beyaz zemin, koyu yazı"), Ik.Gunes),
                ("Koyu", A(GorunusSecimi.Koyu, "Koyu gri zemin, açık yazı"), Ik.Ay),
                ("Windows ile aynı", A(GorunusSecimi.Windows, "Windows koyuysa koyu, açıksa açık olur"), Ik.Masaustu));
        }

        DateTime yavasBildirildi;
        /// <summary>Tek tıkla "yavaş" bildirimi: hizmet 30 saniye ölçer ve sonucu yöneticiye gönderir.</summary>
        void YavasBildir()
        {
            string mesaj;
            if ((DateTime.Now - yavasBildirildi).TotalMinutes < 2) mesaj = "Bildirildi, ölçüm sürüyor olabilir.";
            else if (Gonder("SORUN", Ajan.SorunBildir.YavasNotu, "", Environment.UserName, Guid.NewGuid().ToString("N"))) { yavasBildirildi = DateTime.Now; mesaj = "Yöneticiye bildirildi. Yarım dakika kadar ölçülecek, çalışmaya devam edebilirsiniz."; }
            else mesaj = "Gönderilemedi. Sem hizmetine ulaşılamıyor.";
            tepsi?.ShowBalloonTip(5000, "Sem", mesaj, ToolTipIcon.Info);
        }

        /// <summary>Ekran görüntüsü pencere açılmadan önce alınır (pencerenin kendisi görünmesin).</summary>
        void SorunAc()
        {
            if (SorunForm.Acik != null) { SorunForm.Acik.Activate(); return; }
            string resim = "";
            try
            {
                var b = Screen.PrimaryScreen.Bounds;
                int w = Math.Min(1600, b.Width), h = (int)Math.Round(b.Height * (double)w / b.Width);
                using (var ham = new Bitmap(b.Width, b.Height))
                using (var kucuk = new Bitmap(w, h))
                using (var ms = new MemoryStream())
                {
                    using (var g = Graphics.FromImage(ham)) g.CopyFromScreen(b.Location, Point.Empty, b.Size);
                    using (var g = Graphics.FromImage(kucuk)) { g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.DrawImage(ham, new Rectangle(0, 0, w, h)); }
                    var jpeg = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
                    using (var ep = new EncoderParameters(1)) { ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 70L); kucuk.Save(ms, jpeg, ep); }
                    resim = Convert.ToBase64String(ms.ToArray());
                }
            }
            catch { }
            new SorunForm(this, resim).Show();
        }

        void Dongu()
        {
            while (true)
            {
                try
                {
                    using (var p = new NamedPipeClientStream(".", Sabitler.PipeAdi, PipeDirection.InOut, PipeOptions.Asynchronous))
                    {
                        p.Connect(5000);
                        // Sahte boru (hizmet dururken başkasının açtığı) ile konuşulmaz: kapanma şifresi vb. gitmesin
                        if (!Yerel.BoruSunucusuHizmetMi(p)) throw new Exception("Boru sunucusu Sem hizmeti değil");
                        var oku = new StreamReader(p, new UTF8Encoding(false));
                        lock (yazKilit) yaz = new StreamWriter(p, new UTF8Encoding(false)) { AutoFlush = true };
                        Gonder("MERHABA", Sabitler.Surum);
                        string satir;
                        while ((satir = oku.ReadLine()) != null)
                        {
                            var parca = EkranHatti.Coz(satir);
                            if (parca[0] == "RESIM") { ThreadPool.QueueUserWorkItem(_ => ResimGonder(parca)); continue; }
                            if (parca[0] == "GIRDI") { if (parca.Length > 1) Girdi.Uygula(parca[1]); continue; }
                            gizli.BeginInvoke((Action)(() => { try { Isle(parca); } catch { } }));
                        }
                    }
                }
                catch { }
                lock (yazKilit) yaz = null;
                Thread.Sleep(3000);
            }
        }

        /// <summary>Hizmete satır gönderir; hizmete bağlı değilse false.</summary>
        public bool Gonder(params string[] p)
        {
            lock (yazKilit)
            {
                if (yaz == null) return false;
                try { yaz.WriteLine(EkranHatti.Paketle(p)); return true; } catch { return false; }
            }
        }

        void Isle(string[] p)
        {
            switch (p[0])
            {
                case "DUYURU":
                {
                    var id = p.Length > 3 ? p[3] : ""; Gelenler.Ekle(Sem.Mantik.GelenTur.Duyuru, p[1], p.Length > 2 ? p[2] : "");
                    new DuyuruForm(p[1], p.Length > 2 ? p[2] : "", () => { if (id != "") Gonder("OKUNDU", id); }).Show();
                    break;
                }
                case "UYARI":
                    uyari?.Close();
                    uyari = new UyariForm(this, int.Parse(p[1]), int.Parse(p[2]), int.Parse(p[3]), p[4], p.Length > 5 && p[5] == "1");
                    uyari.FormClosed += (s, e) => { if (s == uyari) uyari = null; };
                    uyari.Show();
                    break;
                case "UZAK":
                    UzakBandi.Goster(p.Length > 1 && p[1] == "1");
                    break;
                case "UYARI_KAPAT":
                    uyari?.Close();
                    break;
                case "VARSAYILAN_YAZICI":
                    // Yazıcıyı sabitle: Canon bu kullanıcının varsayılan yazıcısı olsun
                    try { if (p.Length > 1 && p[1] != "" && VarsayilanYazici() != p[1]) SetDefaultPrinter(p[1]); } catch { }
                    break;
                case "SORUN_SONUC":
                    SorunForm.Acik?.Sonuc(p.Length > 1 && p[1] == "1", p.Length > 2 ? p[2] : "");
                    break;
                case "IPTAL_SONUC":
                    uyari?.IptalSonucu(p[1], p.Length > 2 ? p[2] : "");
                    break;
                case "BILDIRIM":
                    Gelenler.Ekle(Sem.Mantik.GelenTur.Bildirim, p[1], p.Length > 2 ? p[2] : "");
                    new BildirimForm(p[1], p.Length > 2 ? p[2] : "", p.Length > 3 && p[3] == "1" ? Ik.Saat : Ik.Zil, Renk.Mavi).Show();
                    break;
                case "IZLENDI":
                    IzlemeIsareti.Goster(p.Length > 1 && p[1] != "" ? p[1] : "Yönetici ekranı görüntüledi");
                    break;
                case "DUVAR":
                    duvarKip = "";
                    duvarYolu = p[1]; duvarKoru = p.Length > 2 && p[2] == "1";
                    DuvarKontrol(true);
                    break;
                case "DUVAR_CIZ":
                    duvarKip = p[1]; duvarOda = p.Length > 2 ? p[2] : ""; duvarKoru = p.Length > 3 && p[3] == "1"; duvarTon = p.Length > 4 ? p[4] : "";
                    DuvarCiz();
                    break;
                case "DOSYA":
                    Gelenler.Ekle(Sem.Mantik.GelenTur.Dosya, "Yönetici", p[1], Klasorler.Kok);
                    new BildirimForm("Yeni dosya geldi", p[1], Ik.Klasor, Renk.Mavi).Show();
                    break;
                case "RAPOR_KONTROL":
                    // Okunamayan rapor: tıklayınca Sem Raporlar penceresi açılır (Mücahit onaylar)
                    new BildirimForm("Rapor kontrol bekliyor", p[1], Ik.Goz, Renk.Turuncu,
                        () => { try { System.Diagnostics.Process.Start(Application.ExecutablePath, "/raporlar"); } catch { } }, "Raporu kontrol et", true).Show();
                    break;
                case "PAYLASIM":
                    kokKlasor = p.Length > 2 ? p[2] : "";
                    TepsiAyarla(p[1] == "1");
                    break;
                case "SOR":
                {
                    var id = p[1]; int sn; int.TryParse(p.Length > 5 ? p[5] : "90", out sn);
                    SoruKarti soru = null;
                    soru = new SoruKarti(p[2], p[3], p[4], sn, c =>
                    {
                        Gonder("CEVAP", id, c.ToString());
                        if (c == 1 || c == 2) AlimBasladi(soru.Kimden, soru.AcIstendi);
                    });
                    soru.Show();
                    break;
                }
                case "TUS_GOSTERGE":
                    try { TusGostergesi.Ayarla(gizli, p.Length > 1 && p[1] == "1", p.Length > 2 && p[2] == "1"); } catch (Exception e) { Gunluk.Yaz("Tuş göstergesi: " + e.Message); }
                    break;
                case "IS_KART":
                    KartDenetle();
                    break;
                case "NOT_KART":
                    NotDenetle();
                    break;
                case "KABUK":
                    try { KlasikMenu(p.Length > 1 && p[1] == "1"); } catch (Exception e) { Gunluk.Yaz("Klasik menü: " + e.Message); }
                    break;
                case "METIN":
                    Gelenler.Ekle(Sem.Mantik.GelenTur.Mesaj, p[1], p[2], "", "", p.Length > 4 && p[4] == "1" && p.Length > 3 ? p[3] : "");
                    new MetinKarti(p[1], p[2], p.Length > 3 ? p[3] : "", p.Length > 4 && p[4] == "1").Show();
                    break;
                case "GELDI":
                {
                    string kimden = p[1], adet = p[2], klasor = p[3], ad = p.Length > 4 ? p[4] : "";
                    Gelenler.Ekle(Sem.Mantik.GelenTur.Dosya, kimden, ad != "" ? ad : adet + " dosya", klasor, ad);
                    int s = alinan.FindIndex(x => x.kimden == kimden); bool ac = false;
                    if (s >= 0) { var x = alinan[s]; alinan.RemoveAt(s); ac = x.ac && (DateTime.Now - x.an).TotalMinutes < 10; if (!x.kart.IsDisposed) x.kart.Close(); }
                    if (ac) GeleniAc(klasor, ad);
                    else new BildirimForm(kimden + " dosya gönderdi", ad != "" ? ad : adet + " dosya, Sem Dosyalar klasöründe", Ik.KlasorAc, Renk.Mavi, () => GeleniAc(klasor, ad), "Klasörü aç", true).Show();
                    break;
                }
                case "YAZDIR":
                {
                    string yol = p[1], kimden = p.Length > 2 ? p[2] : "";
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        var hata = Yazdirici.Yazdir(yol);
                        gizli.BeginInvoke((Action)(() =>
                        {
                            if (hata == null) new BildirimForm("Yazdırılıyor", kimden + ": " + Path.GetFileName(yol), Ik.YaziciIk, Renk.Mavi).Show();
                            else new BildirimForm("Yazdırılamadı", Path.GetFileName(yol) + "\n" + hata, Ik.Uyari, Renk.Hata, () => GeleniAc(Path.GetDirectoryName(yol), Path.GetFileName(yol)), "Klasörü aç", true).Show();
                        }));
                    });
                    break;
                }
                case "CIK":
                    ExitThread();
                    break;
                case "KILITLE":
                    Yerel.LockWorkStation();
                    break;
            }
        }

        /// <summary>Ekranın küçültülmüş JPEG görüntüsünü hizmete gönderir (yönetim ekranındaki önizleme için).</summary>
        readonly FarkKodlayici fark = new FarkKodlayici();

        [System.Runtime.InteropServices.DllImport("winspool.drv", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        static extern bool SetDefaultPrinter(string ad);
        [System.Runtime.InteropServices.DllImport("winspool.drv", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        static extern bool GetDefaultPrinter(StringBuilder ad, ref int boyut);
        static string VarsayilanYazici() { int n = 512; var sb = new StringBuilder(n); return GetDefaultPrinter(sb, ref n) ? sb.ToString() : ""; }

        void ResimGonder(string[] p)
        {
            string id = p.Length > 1 ? p[1] : "";
            try
            {
                int w; if (p.Length < 3 || !int.TryParse(p[2], out w)) w = 480;
                // Uzaktan kontrol: yalnızca değişen bölgeler gönderilir (6. alan = yönetim ekranındaki son kare sırası).
                int temel;
                if (p.Length > 5 && int.TryParse(p[5], out temel))
                {
                    long k = 60; if (p.Length > 3) long.TryParse(p[3], out k);
                    Gonder("RESIM", id, Convert.ToBase64String(fark.EkranPaketi(w, k, temel, p.Length > 4 && p[4] == "1")), "");
                    return;
                }
                var b = Screen.PrimaryScreen.Bounds;
                w = Math.Max(160, Math.Min(Math.Min(1920, b.Width), w));
                int h = Math.Max(1, (int)Math.Round(b.Height * (double)w / b.Width));
                using (var ham = new Bitmap(b.Width, b.Height))
                using (var kucuk = new Bitmap(w, h))
                using (var ms = new MemoryStream())
                {
                    using (var g = Graphics.FromImage(ham)) { g.CopyFromScreen(b.Location, Point.Empty, b.Size); if (p.Length > 4 && p[4] == "1") Girdi.ImlecCiz(g, b); }
                    using (var g = Graphics.FromImage(kucuk))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawImage(ham, new Rectangle(0, 0, w, h));
                    }
                    var jpeg = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
                    using (var ep = new EncoderParameters(1))
                    {
                        long kalite = 72; if (id.Length > 0 && p.Length > 3) long.TryParse(p[3], out kalite);
                        ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, Math.Max(30L, Math.Min(90L, kalite)));
                        kucuk.Save(ms, jpeg, ep);
                    }
                    Gonder("RESIM", id, Convert.ToBase64String(ms.ToArray()), "");
                }
            }
            catch { Gonder("RESIM", id, "", "Ekran kilitli ya da görüntü alınamadı"); }
        }

        /// <summary>Tasarımı bu ekranın çözünürlüğünde çizer ve uygular (otomatik kipte her gün yenilenir).</summary>
        void DuvarCiz()
        {
            try
            {
                duvarGunu = DateTime.Today;
                var k = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sem");
                Directory.CreateDirectory(k);
                bool koyuWin = Duvar.WindowsKoyu();
                var t = Duvar.Sec(duvarKip, DateTime.Now, duvarTon, koyuWin);
                duvarKoyuCizildi = koyuWin;
                var yol = Path.Combine(k, "duvar_" + duvarKip + (t.Koyu ? "_koyu_" : "_") + DateTime.Now.ToString("yyyyMMdd") + ".png");
                var b = Screen.PrimaryScreen.Bounds;
                using (var logo = Tema.Logo())
                using (var bmp = Duvar.Ciz(t, Math.Max(800, b.Width), Math.Max(600, b.Height), duvarOda, logo))
                    bmp.Save(yol, ImageFormat.Png);
                foreach (var f in Directory.GetFiles(k, "duvar_*.png")) if (!f.Equals(yol, StringComparison.OrdinalIgnoreCase)) try { File.Delete(f); } catch { }
                duvarYolu = yol;
                DuvarKontrol(true);
            }
            catch { }
        }

        void DuvarKontrol(bool zorla)
        {
            if (string.IsNullOrEmpty(duvarYolu) || !File.Exists(duvarYolu)) return;
            if (!zorla)
            {
                if (!duvarKoru) return;
                var sb = new StringBuilder(520);
                Yerel.SystemParametersInfo(Yerel.SPI_GETDESKWALLPAPER, (uint)sb.Capacity, sb, 0);
                if (string.Equals(sb.ToString(), duvarYolu, StringComparison.OrdinalIgnoreCase)) return;
            }
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(@"Control Panel\Desktop"))
                {
                    k.SetValue("WallpaperStyle", "10"); // Doldur
                    k.SetValue("TileWallpaper", "0");
                }
            }
            catch { }
            Yerel.SystemParametersInfo(Yerel.SPI_SETDESKWALLPAPER, 0, duvarYolu, Yerel.SPIF_UPDATEINIFILE | Yerel.SPIF_SENDCHANGE);
        }

        public static Image Logo() => Sem.Arayuz.Tema.Logo();
    }
}
