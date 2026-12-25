// Masaüstü kartlarının ortak penceresi: resmi bir kez Windows'a verilir (katmanlı pencere), görünürken çizim ve işlemci kullanımı olmaz.
// Programların altında, masaüstünün üstünde durur (MasaustuKatmani); sürüklenir, odak almaz.
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Sem.Arayuz;

namespace Sem.Ajan
{
    abstract class KatmanliKart : Form
    {
        [StructLayout(LayoutKind.Sequential)] struct NOKTA { public int x, y; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct KARISIM { public byte Op, Flags, Alpha, Format; }
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref NOKTA konum, ref NOKTA boyut, IntPtr src, ref NOKTA srcKonum, int renk, ref KARISIM k, int bayrak);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string ad);
        const int WM_MOUSEACTIVATE = 0x21, WM_DISPLAYCHANGE = 0x7E, WM_SETTINGCHANGE = 0x1A;

        readonly int gorevCubuguMesaji;
        protected MasaustuKatmani Katman { get; private set; }
        Point? tutulan; Point tutulanYer; bool suruklendi;

        protected KatmanliKart()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None;
            try { gorevCubuguMesaji = RegisterWindowMessage("TaskbarCreated"); } catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
        }

        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams
        {
            get { var p = base.CreateParams; p.ExStyle |= 0x80000 /*LAYERED*/ | 0x80 /*TOOLWINDOW: Alt+Tab'da yok*/ | 0x8000000 /*NOACTIVATE*/; return p; }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_MOUSEACTIVATE) { m.Result = (IntPtr)3; return; } // MA_NOACTIVATE: tıklayınca öne gelmesin, çalışılan program odağını yitirmesin
            base.WndProc(ref m);
            // Explorer yeniden başladı, ekran ya da görev çubuğu değişti: yer ve sıra yeniden kurulur
            if (m.Msg == WM_DISPLAYCHANGE || m.Msg == WM_SETTINGCHANGE || (gorevCubuguMesaji != 0 && m.Msg == gorevCubuguMesaji))
            {
                if (IsHandleCreated && !IsDisposed) BeginInvoke((Action)(() => { if (!IsDisposed && tutulan == null) EkranDegisti(); }));
            }
        }

        /// <summary>Pencereyi programların altında gösterir.</summary>
        protected void Goster()
        {
            Show();
            Katman = new MasaustuKatmani(this); Katman.Denetle(); Katman.Yakinda();
        }

        /// <summary>Resmi verilen yere koyar. Windows resmi saklar: bir sonraki değişikliğe kadar iş yapılmaz.</summary>
        protected void ResmiVer(Bitmap resim, Point yer)
        {
            SetBounds(yer.X, yer.Y, resim.Width, resim.Height);
            try
            {
                var ekran = GetDC(IntPtr.Zero); var dc = CreateCompatibleDC(ekran);
                var hb = resim.GetHbitmap(Color.FromArgb(0)); var eski = SelectObject(dc, hb);
                try
                {
                    var konum = new NOKTA { x = yer.X, y = yer.Y }; var boyut = new NOKTA { x = resim.Width, y = resim.Height }; var sifir = new NOKTA();
                    var kar = new KARISIM { Alpha = 255, Format = 1 };
                    UpdateLayeredWindow(Handle, ekran, ref konum, ref boyut, dc, ref sifir, 0, ref kar, 2);
                }
                finally { SelectObject(dc, eski); DeleteObject(hb); DeleteDC(dc); ReleaseDC(IntPtr.Zero, ekran); }
            }
            catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
        }

        // ------------------------------------------------------------------ Fare: tıklama ve sürükleme
        protected virtual bool TutmaKapali => false;
        /// <summary>Fare kartın üstünde (null: ayrıldı).</summary>
        protected abstract void FareUstunde(Point? p);
        protected abstract void Tiklandi(Point p);
        /// <summary>Kart sürüklenip bırakıldı; yeni yeri Left/Top.</summary>
        protected abstract void Birakildi();
        protected abstract void EkranDegisti();

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (tutulan != null)
            {
                var i = Cursor.Position; int dx = i.X - tutulan.Value.X, dy = i.Y - tutulan.Value.Y;
                if (!suruklendi && Math.Abs(dx) + Math.Abs(dy) < Tema.S(5)) return;
                suruklendi = true;
                Location = new Point(tutulanYer.X + dx, tutulanYer.Y + dy);
                return;
            }
            FareUstunde(e.Location);
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (tutulan == null) FareUstunde(null); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button != MouseButtons.Left || TutmaKapali) return; tutulan = Cursor.Position; tutulanYer = Location; suruklendi = false; }
        protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture && tutulan != null && !suruklendi) tutulan = null; }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (tutulan == null || e.Button != MouseButtons.Left) { base.OnMouseUp(e); return; }
            bool birak = suruklendi; tutulan = null; suruklendi = false;
            if (birak) Birakildi(); else Tiklandi(e.Location);
        }

        protected override void Dispose(bool disposing) { if (disposing) Katman?.Dispose(); base.Dispose(disposing); }
    }
}
