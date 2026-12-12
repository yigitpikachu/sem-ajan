// Caps Lock / Num Lock göstergesi: klavyelerin çoğunda ışık olmadığı için tuşa basınca ekranın alt ortasında
// Mac tarzı küçük, yarı saydam bir kutu belirir ve kaybolur. Tıklamayı engellemez, odak çalmaz.
// Yalnızca tuşa basıldığında çalışır (düşük seviye klavye kancası); boşta işlemci kullanmaz.
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Sem.Arayuz;

namespace Sem.Ajan
{
    public static class TusGostergesi
    {
        const int WH_KEYBOARD_LL = 13, WM_KEYDOWN = 0x100, WM_SYSKEYDOWN = 0x104, WM_KEYUP = 0x101, WM_SYSKEYUP = 0x105;
        const int VK_CAPITAL = 0x14, VK_NUMLOCK = 0x90;
        delegate IntPtr KancaIsleyici(int kod, IntPtr w, IntPtr l);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, KancaIsleyici f, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int kod, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern short GetKeyState(int vk);
        [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string ad);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        delegate bool PencereSayici(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(PencereSayici f, IntPtr l);
        const int VK_Q = 0x51, VK_LMENU = 0xA4, VK_RMENU = 0xA5, VK_CONTROL = 0x11, VK_SHIFT = 0x10, VK_LWIN = 0x5B, VK_RWIN = 0x5C, WM_CLOSE = 0x10;
        static bool gostergeAcik, altQAcik;

        static IntPtr kanca = IntPtr.Zero;
        static KancaIsleyici isleyici; // çöp toplayıcı silmesin
        static Control ui;
        static bool capsBasili, numBasili;
        static bool? sonCaps, sonNum;
        static Pencere pencere;

        /// <summary>UI iş parçacığından çağrılır. Gösterge ya da Alt+Q açıksa klavye kancası kurulur, ikisi de kapalıysa kaldırılır.</summary>
        public static void Ayarla(Control uiKontrol, bool gosterge, bool altQ = false)
        {
            ui = uiKontrol; gostergeAcik = gosterge; altQAcik = altQ;
            bool ac = gosterge || altQ;
            if (!gosterge) { try { pencere?.Close(); } catch { } pencere = null; }
            if (ac && kanca == IntPtr.Zero)
            {
                isleyici = Kanca;
                using (var p = Process.GetCurrentProcess())
                using (var m = p.MainModule)
                    kanca = SetWindowsHookEx(WH_KEYBOARD_LL, isleyici, GetModuleHandle(m.ModuleName), 0);
                sonCaps = Acik(VK_CAPITAL); sonNum = Acik(VK_NUMLOCK);
            }
            else if (!ac && kanca != IntPtr.Zero)
            {
                UnhookWindowsHookEx(kanca); kanca = IntPtr.Zero;
                try { pencere?.Close(); } catch { }
                pencere = null;
            }
        }

        static bool Acik(int vk) => (GetKeyState(vk) & 1) != 0;

        static IntPtr Kanca(int kod, IntPtr w, IntPtr l)
        {
            // Burada iş yapılmaz (tüm klavyeyi bekletir): yalnızca UI'a haber verilir
            if (kod >= 0)
            {
                int vk = Marshal.ReadInt32(l); int m = w.ToInt32();
                bool asagi = m == WM_KEYDOWN || m == WM_SYSKEYDOWN, yukari = m == WM_KEYUP || m == WM_SYSKEYUP;
                // Sol Alt + Q: öndeki programı kapat. AltGr (Sağ Alt + Ctrl) ile Q = @ olduğundan yalnız sol Alt, Ctrl/Shift/Win basılı değilken.
                if (altQAcik && vk == VK_Q && m == WM_SYSKEYDOWN && Basili(VK_LMENU) && !Basili(VK_RMENU) && !Basili(VK_CONTROL) && !Basili(VK_SHIFT) && !Basili(VK_LWIN) && !Basili(VK_RWIN))
                {
                    var on = GetForegroundWindow();
                    try { ui.BeginInvoke((Action)(() => OndekiniKapat(on))); } catch { }
                    return (IntPtr)1; // tuş programa gitmesin (Office'teki Alt+Q ile çakışmasın)
                }
                if (gostergeAcik && (vk == VK_CAPITAL || vk == VK_NUMLOCK))
                {
                    bool caps = vk == VK_CAPITAL;
                    // Basılı tutunca gelen tekrarlar sayılmaz
                    if (asagi && !(caps ? capsBasili : numBasili)) { if (caps) capsBasili = true; else numBasili = true; Bildir(caps); }
                    else if (yukari) { if (caps) capsBasili = false; else numBasili = false; }
                }
            }
            return CallNextHookEx(kanca, kod, w, l);
        }

        static bool Basili(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

        // Kapatılmayacaklar: masaüstü/görev çubuğu ve Windows kabuğu. Sem paneli kapanabilir (saatin yanına gizlenir); kısayolu dinleyen bu süreç atlanır.
        static readonly string[] Korunan = { "explorer", "shellexperiencehost", "startmenuexperiencehost", "searchhost", "searchapp", "searchui",
            "textinputhost", "lockapp", "dwm", "csrss", "winlogon", "logonui", "systemsettingsadminflows" };

        /// <summary>Öndeki programın bütün pencerelerine WM_CLOSE gönderir: program normal kapanır, kaydedilmemiş belge varsa sorar.</summary>
        static void OndekiniKapat(IntPtr on)
        {
            // Alt bırakılınca programın menü çubuğu seçilmesin: araya etkisiz bir tuş (0xE8) girer
            try { keybd_event(0xE8, 0, 0, UIntPtr.Zero); keybd_event(0xE8, 0, 2, UIntPtr.Zero); } catch { }
            try
            {
                if (on == IntPtr.Zero) return;
                var sinif = new System.Text.StringBuilder(64); GetClassName(on, sinif, 64);
                var sn = sinif.ToString();
                if (sn == "Progman" || sn == "WorkerW" || sn == "Shell_TrayWnd" || sn == "Shell_SecondaryTrayWnd") return;
                GetWindowThreadProcessId(on, out uint pid);
                if (pid == 0 || pid == (uint)Process.GetCurrentProcess().Id) return;
                string ad;
                using (var pr = Process.GetProcessById((int)pid)) ad = pr.ProcessName.ToLowerInvariant();
                if (Array.IndexOf(Korunan, ad) >= 0) return;
                // Mağaza uygulamalarının hepsi aynı çerçeve sürecinde: yalnız öndeki pencere kapatılır
                if (ad == "applicationframehost") { PostMessage(on, WM_CLOSE, IntPtr.Zero, IntPtr.Zero); return; }
                var liste = new System.Collections.Generic.List<IntPtr>();
                EnumWindows((h, l) =>
                {
                    GetWindowThreadProcessId(h, out uint p2);
                    if (p2 == pid && IsWindowVisible(h) && GetWindow(h, 4 /* GW_OWNER */) == IntPtr.Zero) liste.Add(h);
                    return true;
                }, IntPtr.Zero);
                if (!liste.Contains(on)) liste.Insert(0, on);
                foreach (var h in liste) PostMessage(h, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                Gunluk.Yaz("Alt+Q: " + ad + " kapatıldı (" + liste.Count + " pencere)");
            }
            catch (Exception e) { Gunluk.Yaz("Alt+Q: " + e.Message); }
        }

        static void Bildir(bool caps)
        {
            try
            {
                ui.BeginInvoke((Action)(() =>
                {
                    // Tuşun etkisi işlendikten sonra okunur; durum eskimişse beklenen (tersi) kullanılır
                    var t = new Timer { Interval = 60 };
                    t.Tick += (s, e) =>
                    {
                        t.Dispose();
                        bool onceki = caps ? sonCaps ?? false : sonNum ?? false;
                        bool simdi = Acik(caps ? VK_CAPITAL : VK_NUMLOCK);
                        if (simdi == onceki) simdi = !onceki;
                        if (caps) sonCaps = simdi; else sonNum = simdi;
                        Goster(caps, simdi);
                    };
                    t.Start();
                }));
            }
            catch { }
        }

        static void Goster(bool caps, bool acik)
        {
            try
            {
                if (pencere == null || pencere.IsDisposed) pencere = new Pencere();
                pencere.Goster(caps ? "⇪" : "123", (caps ? "Caps Lock" : "Num Lock") + "|" + (caps ? (acik ? "Büyük harf açık" : "Küçük harf") : (acik ? "Sayılar açık" : "Sayılar kapalı")), acik);
            }
            catch { }
        }

        /// <summary>Önizleme: göstergenin resmi.</summary>
        internal static Bitmap OnizlemeResmi(bool caps, bool acik) =>
            Pencere.Ciz(caps ? "⇪" : "123", (caps ? "Caps Lock" : "Num Lock") + "|" + (caps ? (acik ? "Büyük harf açık" : "Küçük harf") : (acik ? "Sayılar açık" : "Sayılar kapalı")), acik);

        /// <summary>Saydam köşeli, tıklanamayan katmanlı pencere (UpdateLayeredWindow ile piksel başına saydamlık).</summary>
        class Pencere : Form
        {
            [StructLayout(LayoutKind.Sequential)] struct NOKTA { public int x, y; public NOKTA(int a, int b) { x = a; y = b; } }
            [StructLayout(LayoutKind.Sequential)] struct BOYUT { public int cx, cy; public BOYUT(int a, int b) { cx = a; cy = b; } }
            [StructLayout(LayoutKind.Sequential, Pack = 1)] struct KARISIM { public byte Op, Flags, Alpha, Format; }
            [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref NOKTA konum, ref BOYUT boyut, IntPtr src, ref NOKTA srcKonum, int renk, ref KARISIM k, int bayrak);
            [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
            [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
            [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
            [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
            [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
            [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
            [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr sonra, int x, int y, int cx, int cy, uint f);

            readonly Timer zaman = new Timer { Interval = 16 };
            Bitmap resim; int adim; NOKTA yer; BOYUT boyut;
            const int Gir = 10, Bekle = 70, Cik = 20; // kare (≈16 ms): 160 ms belirme, ~1,1 sn bekleme, 320 ms kaybolma

            public Pencere()
            {
                FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true;
                zaman.Tick += (s, e) => Kare();
            }

            protected override bool ShowWithoutActivation => true;
            protected override CreateParams CreateParams
            {
                get
                {
                    var c = base.CreateParams;
                    c.ExStyle |= 0x80000 /*LAYERED*/ | 0x20 /*TRANSPARENT*/ | 0x80 /*TOOLWINDOW*/ | 0x8000000 /*NOACTIVATE*/ | 0x8 /*TOPMOST*/;
                    return c;
                }
            }

            public void Goster(string simge, string metin, bool acik)
            {
                resim?.Dispose();
                resim = Ciz(simge, metin, acik);
                var alan = Screen.FromPoint(Cursor.Position).WorkingArea;
                yer = new NOKTA(alan.Left + (alan.Width - resim.Width) / 2, alan.Bottom - resim.Height - Tema.S(72));
                boyut = new BOYUT(resim.Width, resim.Height);
                if (!Visible) { Show(); }
                SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0040);
                // Zaten görünüyorsa yeniden belirmez, bekleme baştan başlar
                adim = adim > 0 && adim <= Gir + Bekle ? Gir : 0;
                Kare(); zaman.Start();
            }

            void Kare()
            {
                adim++;
                double a = adim <= Gir ? adim / (double)Gir : adim <= Gir + Bekle ? 1 : 1 - (adim - Gir - Bekle) / (double)Cik;
                if (a <= 0) { zaman.Stop(); adim = 0; Hide(); return; }
                // Yumuşak giriş/çıkış
                a = a * a * (3 - 2 * a);
                Bas((byte)(255 * a));
            }

            void Bas(byte alfa)
            {
                var ekran = GetDC(IntPtr.Zero); var dc = CreateCompatibleDC(ekran);
                var hb = resim.GetHbitmap(Color.FromArgb(0)); var eski = SelectObject(dc, hb);
                try
                {
                    var src = new NOKTA(0, 0); var k = new KARISIM { Op = 0, Flags = 0, Alpha = alfa, Format = 1 };
                    UpdateLayeredWindow(Handle, ekran, ref yer, ref boyut, dc, ref src, 0, ref k, 2);
                }
                finally { SelectObject(dc, eski); DeleteObject(hb); DeleteDC(dc); ReleaseDC(IntPtr.Zero, ekran); }
            }

            /// <summary>Arayüzün yazı ailesi (Tema), piksel boyutunda: resim DPI'dan bağımsız Tema.S ölçüsüyle çizilir.</summary>
            static Font Yazi(float px, bool kalin)
            {
                var t = kalin ? Tema.YaziKalin(Tema.Pt.Govde) : Tema.Yazi(Tema.Pt.Govde);
                try { return new Font(t.FontFamily, px, t.Style, GraphicsUnit.Pixel); }
                catch { return new Font(FontFamily.GenericSansSerif, px, kalin ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel); }
            }

            /// <summary>macOS tarzı kare HUD: çizgi simge (açıkken dolu), altında ad ve durum.</summary>
            internal static Bitmap Ciz(string simge, string metin, bool acik)
            {
                int w = Tema.S(176), h = Tema.S(176), r = Tema.S(22), golge = Tema.S(18);
                var bmp = new Bitmap(w + 2 * golge, h + 2 * golge, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; // ızgaraya oturan yumuşatma: küçük yazıda net harf
                    g.Clear(Color.Transparent);
                    // Yumuşak, geniş gölge
                    for (int i = golge; i > 0; i -= 2)
                        using (var p = Yuvarlak(new RectangleF(golge - i / 2f, golge - i / 2f + Tema.S(6), w + i, h + i), r + i / 2f))
                        using (var b = new SolidBrush(Color.FromArgb(5, 0, 0, 0))) g.FillPath(b, p);
                    var kutu = new RectangleF(golge, golge, w, h);
                    using (var p = Yuvarlak(kutu, r))
                    {
                        using (var b = new SolidBrush(Color.FromArgb(235, Renk.Yazi))) g.FillPath(b, p);
                        using (var pen = new Pen(Color.FromArgb(34, 255, 255, 255), 1f)) g.DrawPath(pen, p);
                    }
                    var beyaz = Color.FromArgb(245, 255, 255, 255);
                    float cx = kutu.X + w / 2f, ust = kutu.Y + Tema.S(30);
                    float kal = Tema.S(4.5f);
                    using (var pen = new Pen(beyaz, kal) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                    using (var dolgu = new SolidBrush(beyaz))
                    {
                        if (simge == "123")
                        {
                            // Tuş başlığı: yuvarlak kare, içinde "1"; açıkken dolu (yazı oyuk)
                            float k = Tema.S(64);
                            var tus = new RectangleF(cx - k / 2, ust, k, k);
                            using (var tp = Yuvarlak(tus, Tema.S(16)))
                            {
                                if (acik) g.FillPath(dolgu, tp); else g.DrawPath(pen, tp);
                            }
                            using (var f = Yazi(Tema.S(34), true))
                            using (var b = new SolidBrush(acik ? Color.FromArgb(255, 36, 37, 42) : beyaz))
                            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                                g.DrawString("1", f, b, new RectangleF(tus.X, tus.Y + Tema.S(1), tus.Width, tus.Height), sf);
                        }
                        else
                        {
                            // Caps Lock oku: üçgen baş + gövde, altında çubuk; açıkken dolu
                            float bas = Tema.S(56), govde = Tema.S(24), basH = Tema.S(28), govdeH = Tema.S(18);
                            var ok = new GraphicsPath();
                            ok.AddLines(new[]
                            {
                                new PointF(cx, ust), new PointF(cx + bas / 2, ust + basH), new PointF(cx + govde / 2, ust + basH),
                                new PointF(cx + govde / 2, ust + basH + govdeH), new PointF(cx - govde / 2, ust + basH + govdeH),
                                new PointF(cx - govde / 2, ust + basH), new PointF(cx - bas / 2, ust + basH),
                            });
                            ok.CloseFigure();
                            if (acik) { g.FillPath(dolgu, ok); g.DrawPath(new Pen(beyaz, kal) { LineJoin = LineJoin.Round }, ok); }
                            else g.DrawPath(pen, ok);
                            ok.Dispose();
                            var cubuk = new RectangleF(cx - govde / 2, ust + basH + govdeH + Tema.S(9), govde, Tema.S(9));
                            using (var cp = Yuvarlak(cubuk, Tema.S(2.5f))) { if (acik) g.FillPath(dolgu, cp); else g.DrawPath(pen, cp); }
                        }
                    }
                    // Ad ve durum
                    var parca = metin.Split('|');
                    using (var sf = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near })
                    {
                        using (var f = Yazi(Tema.S(15), true)) using (var b = new SolidBrush(beyaz))
                            g.DrawString(parca[0], f, b, new RectangleF(kutu.X, kutu.Y + Tema.S(112), w, Tema.S(22)), sf);
                        using (var f = Yazi(Tema.S(13), false)) using (var b = new SolidBrush(acik ? Renk.Karistir(Renk.Yesil, Color.White, 0.35) : Color.FromArgb(150, 255, 255, 255)))
                            g.DrawString(parca.Length > 1 ? parca[1] : "", f, b, new RectangleF(kutu.X, kutu.Y + Tema.S(134), w, Tema.S(20)), sf);
                    }
                }
                return bmp;
            }

            static GraphicsPath Yuvarlak(RectangleF r, float c)
            {
                var p = new GraphicsPath(); float d = Math.Min(c * 2, Math.Min(r.Width, r.Height));
                p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                p.CloseFigure(); return p;
            }

            protected override void Dispose(bool d) { if (d) { zaman.Dispose(); resim?.Dispose(); } base.Dispose(d); }
        }
    }
}
