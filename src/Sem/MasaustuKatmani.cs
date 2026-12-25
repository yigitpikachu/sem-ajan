// Bir pencereyi "masaüstünün hemen üstünde, bütün programların altında" tutar.
// Neden gerekli: "Masaüstünü göster" düğmesi ve Win+D, masaüstü penceresini (Progman ya da WorkerW) öbür pencerelerin üstüne çıkarır.
// En alta konmuş bir pencere o an masaüstünün arkasında kalır ve ancak başka bir program öne gelince yeniden görünür.
using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Sem.Ajan
{
    sealed class MasaustuKatmani : IDisposable
    {
        delegate void OlayIsleyici(IntPtr kanca, uint olay, IntPtr h, int nesne, int cocuk, uint is_, uint zaman);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint ilk, uint son, IntPtr mod, OlayIsleyici f, uint pid, uint tid, uint bayrak);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr sonra, int x, int y, int cx, int cy, uint bayrak);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint yon);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int komut);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out DIKDORTGEN r);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int sira);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int oz, out int deger, int boy);
        [StructLayout(LayoutKind.Sequential)] struct DIKDORTGEN { public int Sol, Ust, Sag, Alt; }

        const uint ONCEKI = 3, SONRAKI = 2; // GW_HWNDPREV (bir üstteki), GW_HWNDNEXT (bir alttaki)
        const uint BAYRAK = 0x1 | 0x2 | 0x10 | 0x200; // NOSIZE | NOMOVE | NOACTIVATE | NOOWNERZORDER
        static readonly IntPtr EnAlt = new IntPtr(1), HepUst = new IntPtr(-1);

        readonly Form pencere; IntPtr kol;
        /// <summary>Bu süreçteki masaüstü kartları: üst üste gelirlerse birbirini "program" sanıp sırayı değiştirip durmasınlar.</summary>
        static readonly System.Collections.Generic.HashSet<IntPtr> kartlar = new System.Collections.Generic.HashSet<IntPtr>();
        readonly OlayIsleyici isleyici; // çöp toplayıcı silmesin
        readonly IntPtr kancaOn, kancaKucult;
        // Kabuk sırayı olaydan biraz sonra değiştirir: olaydan sonra dört kez bakılır, sonra durur
        static readonly int[] Araliklar = { 15, 100, 400, 1200 };
        readonly Timer zaman = new Timer(); int adim;

        public MasaustuKatmani(Form f)
        {
            pencere = f;
            zaman.Tick += (s, e) => { Denetle(); if (++adim >= Araliklar.Length) zaman.Stop(); else zaman.Interval = Araliklar[adim]; };
            isleyici = (k, o, h, n, c, i, z) => Yakinda();
            try
            {
                kancaOn = SetWinEventHook(0x3, 0x3, IntPtr.Zero, isleyici, 0, 0, 0);        // öndeki pencere değişti
                kancaKucult = SetWinEventHook(0x16, 0x17, IntPtr.Zero, isleyici, 0, 0, 0);  // pencere küçültüldü / geri geldi (Win+D)
            }
            catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
        }

        /// <summary>Kısa süre içinde yeniden bakılır.</summary>
        public void Yakinda() { adim = 0; zaman.Stop(); zaman.Interval = Araliklar[0]; zaman.Start(); }

        /// <summary>Sırayı denetler, bozuksa düzeltir. Bozuk değilse yalnız pencere sırasını okur.</summary>
        public void Denetle()
        {
            if (pencere.IsDisposed || !pencere.IsHandleCreated) return;
            try
            {
                var h = kol = pencere.Handle; kartlar.Add(h);
                if (IsIconic(h) || !IsWindowVisible(h)) ShowWindow(h, 4 /* SHOWNOACTIVATE */);
                var on = GetForegroundWindow();
                bool programOnde = on != IntPtr.Zero && !KabukMu(on);
                if (programOnde && (HepUstte(h) || AltindaProgramVar(h))) SetWindowPos(h, EnAlt, 0, 0, 0, 0, BAYRAK);
                var orten = Orten(h);
                if (orten == IntPtr.Zero) return;
                // Masaüstünün hemen üstü: açık programlar yine kartın üstünde kalır
                SetWindowPos(h, GetWindow(orten, ONCEKI), 0, 0, 0, 0, BAYRAK);
                // Windows buna izin vermediyse, yalnız masaüstü öndeyken "hep üstte"; bir program öne gelince geri alınır
                if (!programOnde && Orten(h) != IntPtr.Zero) SetWindowPos(h, HepUst, 0, 0, 0, 0, BAYRAK);
            }
            catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
        }

        static bool HepUstte(IntPtr h) => (GetWindowLong(h, -20) & 0x8) != 0;
        static string Sinif(IntPtr h) { var s = new StringBuilder(64); GetClassName(h, s, 64); return s.ToString(); }

        /// <summary>Masaüstü ya da görev çubuğu (program değil).</summary>
        static bool KabukMu(IntPtr h) { var s = Sinif(h); return MasaustuSinifi(s) || s == "Shell_TrayWnd" || s == "Shell_SecondaryTrayWnd"; }
        static bool MasaustuSinifi(string s) => s == "Progman" || s == "WorkerW";

        static bool Kesisir(IntPtr a, IntPtr b)
        {
            DIKDORTGEN x, y; if (!GetWindowRect(a, out x) || !GetWindowRect(b, out y)) return false;
            return x.Sol < y.Sag && y.Sol < x.Sag && x.Ust < y.Alt && y.Ust < x.Alt;
        }

        /// <summary>Pencerenin üstünde kalan, en üstteki masaüstü penceresi; yoksa sıfır.</summary>
        static IntPtr Orten(IntPtr h)
        {
            uint kabuk; GetWindowThreadProcessId(GetShellWindow(), out kabuk);
            var son = IntPtr.Zero; int n = 0;
            for (var p = GetWindow(h, ONCEKI); p != IntPtr.Zero && n < 5000; p = GetWindow(p, ONCEKI), n++)
            {
                if (!IsWindowVisible(p) || !MasaustuSinifi(Sinif(p)) || !Kesisir(p, h)) continue;
                uint pid; GetWindowThreadProcessId(p, out pid);
                if (kabuk == 0 || pid == kabuk) son = p;
            }
            return son;
        }

        /// <summary>Askıdaki mağaza uygulaması ya da başka sanal masaüstündeki pencere: "görünür" sayılır ama ekranda yoktur (DWMWA_CLOAKED).</summary>
        static bool Gizli(IntPtr h) { int g; return DwmGetWindowAttribute(h, 14, out g, 4) == 0 && g != 0; }

        /// <summary>Altında görünen bir program penceresi var mı (kart onun üstüne çıkmış demektir).</summary>
        static bool AltindaProgramVar(IntPtr h)
        {
            int n = 0;
            for (var p = GetWindow(h, SONRAKI); p != IntPtr.Zero && n < 5000; p = GetWindow(p, SONRAKI), n++)
                if (!kartlar.Contains(p) && IsWindowVisible(p) && !IsIconic(p) && !KabukMu(p) && Kesisir(p, h) && !Gizli(p)) return true;
            return false;
        }

        public void Dispose()
        {
            zaman.Dispose(); kartlar.Remove(kol);
            try { if (kancaOn != IntPtr.Zero) UnhookWinEvent(kancaOn); if (kancaKucult != IntPtr.Zero) UnhookWinEvent(kancaKucult); } catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
        }
    }
}
