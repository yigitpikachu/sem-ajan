using System;
using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

namespace Sem
{
    // /ekran ve /yonetim ayrı tekil süreçlerdir. Simgeyi aynı oturumda
    // yalnız biri gösterebilir. Kilit hep simgenin UI iş parçacığında alınır ve bırakılır.
    internal static class TepsiSimgesi
    {
        static string CikisAdi(int pid) => @"Local\SemKurulumCik_" + pid;

        // Kurulum/kaldırma sırasında simgeyi UI iş parçacığında silmeye zaman tanı.
        internal static bool CikisIste(Process p)
        {
            if (!EventWaitHandle.TryOpenExisting(CikisAdi(p.Id), EventWaitHandleRights.Modify, out var istek)) return false;
            using (istek) istek.Set();
            return p.WaitForExit(3000);
        }

        internal static void Goster(NotifyIcon simge, Action cik, Func<bool> panelAcik = null)
        {
            var izin = new EventWaitHandleSecurity();
            izin.AddAccessRule(new EventWaitHandleAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
                EventWaitHandleRights.Modify, AccessControlType.Allow));
            EventWaitHandle istek = null;
            try
            {
                using (var p = Process.GetCurrentProcess())
                {
                    var h = new EventWaitHandle(false, EventResetMode.AutoReset, CikisAdi(p.Id), out bool yeni, izin);
                    if (yeni) istek = h; else h.Dispose();
                }
            }
            catch (UnauthorizedAccessException) { }
            catch (WaitHandleCannotBeOpenedException) { }

            Mutex kilit = null;
            var saat = new System.Windows.Forms.Timer { Interval = panelAcik == null ? 250 : 1000 };
            bool sahip = false, kapandi = false;
            void Guncelle()
            {
                if (kapandi) return;
                if (istek != null && istek.WaitOne(0)) { cik(); return; }
                if (panelAcik != null && panelAcik())
                {
                    if (!sahip) return;
                    simge.Visible = false;
                    kilit.ReleaseMutex();
                    sahip = false;
                    return;
                }
                if (sahip) return;
                try
                {
                    if (kilit == null) kilit = new Mutex(false, @"Local\SemTepsiSimgesi");
                    sahip = kilit.WaitOne(0);
                }
                catch (AbandonedMutexException) { sahip = true; }
                catch (UnauthorizedAccessException) { return; }
                if (!sahip) return;
                simge.Visible = true;
                saat.Interval = 1000;
            }

            simge.Disposed += (s, e) =>
            {
                if (kapandi) return;
                kapandi = true;
                saat.Dispose();
                istek?.Dispose();
                if (sahip) kilit.ReleaseMutex();
                kilit?.Dispose();
            };
            saat.Tick += (s, e) => Guncelle();
            saat.Start();
            Guncelle();
        }
    }
}
