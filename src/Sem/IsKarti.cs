// Masaüstündeki hatırlatıcı kart: yaklaşan ve ileri tarihli işler, süresi dolan rapor sayısı.
// Kendi resmini bir kez çizip Windows'a verir (katmanlı pencere): görünürken yeniden çizim ve işlemci kullanımı olmaz.
// Masaüstünün hemen üstünde, programların altında durur (MasaustuKatmani). Sürüklenir; odak almaz.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.Mantik;
using Sem.Yonetici;

namespace Sem.Ajan
{
    class IsKarti : Form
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
        const int AcilmaMs = 180, GeriAlMs = 5000;

        readonly Action ekle;
        /// <summary>Yönetimin gönderdiği iş işaretlenince hizmete bildirilir; gönderilemezse false.</summary>
        readonly Func<string, DateTime, bool> uzakIsaretle;
        readonly KartHali hal = new KartHali();
        readonly ToolTip ipucu = new ToolTip { InitialDelay = 600 };
        readonly List<(string Id, DateTime Gun, bool Gonderilen, DateTime Bitis)> bekleyen = new List<(string, DateTime, bool, DateTime)>();
        readonly Timer geriAl = new Timer { Interval = 500 }, acilma = new Timer { Interval = 15 };
        readonly int gorevCubuguMesaji;
        MasaustuKatmani katman;
        KartVerisi veri = new KartVerisi();
        string damga;
        /// <summary>Tam genişlikteki kartın sol üst köşesi. Küçük hâl, ekranın sağındaysa bunun sağ kenarına hizalanır.</summary>
        Point yer;
        Size boy, bas, son; DateTime acilmaBas;
        Point? tutulan; Point tutulanYer; bool suruklendi;

        public IsKarti(Action ekle = null, Func<string, DateTime, bool> uzakIsaretle = null)
        {
            this.ekle = ekle; this.uzakIsaretle = uzakIsaretle;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None;
            Text = AccessibleName = "Yapılacaklar kartı";
            geriAl.Tick += (s, e) => Kaydet(false);
            acilma.Tick += (s, e) => AcilmaAdimi();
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
                if (IsHandleCreated && !IsDisposed) BeginInvoke((Action)(() => { if (IsDisposed || tutulan != null) return; Yukle(); Boyutla(false); katman?.Yakinda(); }));
            }
        }

        /// <summary>Kaydedilen yerde, programların altında açılır.</summary>
        public void Ac()
        {
            var k = IslerDeposu.Kart(); var alan = Screen.PrimaryScreen.WorkingArea;
            hal.Genis = k.Genis;
            yer = new Point(k.X ?? alan.Right - IsKartiCizim.TamGenislik - Tema.S(20), k.Y ?? alan.Top + Tema.S(20));
            Yukle(); Boyutla(false);
            Show();
            katman = new MasaustuKatmani(this); katman.Denetle(); katman.Yakinda();
        }

        /// <summary>10 saniyede bir: dosyalar, gün ya da tema değiştiyse yeniden çizer; masaüstü sırasını denetler.</summary>
        public void Denetle() { if (Yukle()) Boyutla(false); katman?.Denetle(); }

        /// <summary>Değişen bir şey varsa okur ve true döner.</summary>
        public bool Yukle()
        {
            bool koyu = Duvar.WindowsKoyu();
            var yeni = DateTime.Today.Ticks + "|" + koyu + "|" + IslerDeposu.KartDamgasi();
            if (yeni == damga) return false;
            // Kullanıcının kendi işleri ile yönetimin gönderdikleri tek listede; gönderilen iş varken kart kapatılamaz
            var gonderilen = IslerDeposu.UzakOku();
            veri = KartVerisi.Kur(IslerDeposu.OkuKesin().Concat(gonderilen).ToList(), IslerDeposu.Rapor(), !IslerDeposu.UzakVar, koyu);
            damga = yeni;
            hal.Isaretli.IntersectWith(bekleyen.Select(x => x.Id)); // hizmetin yazdığı liste geldiyse işaret artık listededir
            return true;
        }

        // ------------------------------------------------------------------ Yer, boy, çizim
        Rectangle Alan() => Screen.FromRectangle(new Rectangle(yer, new Size(IsKartiCizim.TamGenislik, Tema.S(60)))).WorkingArea;

        /// <summary>Kartın ekrandaki yeri: kaydedilen yer değişmeden, ekrana sığacak biçimde.</summary>
        Point Kose(Size b)
        {
            var a = Alan(); int tam = IsKartiCizim.TamGenislik, kenar = Tema.S(8);
            int x = yer.X + tam / 2 > a.Left + a.Width / 2 ? yer.X + tam - b.Width : yer.X;
            return new Point(Math.Max(a.Left + kenar, Math.Min(x, a.Right - b.Width - kenar)), Math.Max(a.Top + kenar, Math.Min(yer.Y, a.Bottom - b.Height - kenar)));
        }

        void Boyutla(bool canli)
        {
            son = IsKartiCizim.Olc(veri, hal, Alan().Height - Tema.S(16));
            acilma.Stop();
            if (canli && boy != son && Visible && SystemInformation.UIEffectsEnabled) { bas = boy; acilmaBas = DateTime.UtcNow; acilma.Start(); return; }
            boy = son; Bas();
        }

        void AcilmaAdimi()
        {
            double t = Math.Min(1, (DateTime.UtcNow - acilmaBas).TotalMilliseconds / AcilmaMs), e = 1 - Math.Pow(1 - t, 4);
            boy = t >= 1 ? son : new Size((int)Math.Round(bas.Width + (son.Width - bas.Width) * e), (int)Math.Round(bas.Height + (son.Height - bas.Height) * e));
            if (t >= 1) acilma.Stop();
            Bas();
        }

        /// <summary>Resmi çizer ve pencereye verir. Windows resmi saklar: bir sonraki değişikliğe kadar iş yapılmaz.</summary>
        void Bas()
        {
            if (IsDisposed) return;
            int pay = IsKartiCizim.Pay; var k = Kose(boy);
            using (var resim = IsKartiCizim.Ciz(veri, hal, boy))
            {
                SetBounds(k.X - pay, k.Y - pay, resim.Width, resim.Height);
                AccessibleDescription = veri.Yakin.Count == 0 ? "Yaklaşan iş yok" : string.Join(", ", veri.Yakin.Select(x => x.Is.Ad + " " + IsMantik.Kalan(x.Gun, veri.Bugun)));
                try
                {
                    var ekran = GetDC(IntPtr.Zero); var dc = CreateCompatibleDC(ekran);
                    var hb = resim.GetHbitmap(Color.FromArgb(0)); var eski = SelectObject(dc, hb);
                    try
                    {
                        var konum = new NOKTA { x = k.X - pay, y = k.Y - pay }; var boyut = new NOKTA { x = resim.Width, y = resim.Height }; var sifir = new NOKTA();
                        var kar = new KARISIM { Alpha = 255, Format = 1 };
                        UpdateLayeredWindow(Handle, ekran, ref konum, ref boyut, dc, ref sifir, 0, ref kar, 2);
                    }
                    finally { SelectObject(dc, eski); DeleteObject(hb); DeleteDC(dc); ReleaseDC(IntPtr.Zero, ekran); }
                }
                catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
            }
        }

        // ------------------------------------------------------------------ Fare
        (KartBolge Tur, string Id) Bul(Point p)
        {
            int pay = IsKartiCizim.Pay; var n = new PointF(p.X - pay, p.Y - pay);
            for (int i = hal.Bolgeler.Count - 1; i >= 0; i--) if (hal.Bolgeler[i].Alan.Contains(n)) return (hal.Bolgeler[i].Tur, hal.Bolgeler[i].Id);
            return (KartBolge.Yok, "");
        }

        void Uzerinde(bool ustunde, (KartBolge Tur, string Id) b)
        {
            if (ustunde == hal.FareUstunde && b == hal.Uzerinde) return;
            hal.FareUstunde = ustunde; hal.Uzerinde = b;
            Cursor = b.Tur == KartBolge.Yok || b.Tur == KartBolge.Govde ? Cursors.Default : Cursors.Hand;
            ipucu.SetToolTip(this, b.Tur == KartBolge.Isaret ? "Yapıldı olarak işaretle" : b.Tur == KartBolge.Kapat ? "Kapat (Yapılacaklar'dan yeniden açılır)" : b.Tur == KartBolge.Ekle ? "İş ekle" : "");
            if (!acilma.Enabled) Bas();
        }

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
            Uzerinde(true, Bul(e.Location));
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (tutulan == null) Uzerinde(false, (KartBolge.Yok, "")); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button != MouseButtons.Left || acilma.Enabled) return; tutulan = Cursor.Position; tutulanYer = Location; suruklendi = false; }
        protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture && tutulan != null && !suruklendi) tutulan = null; }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (tutulan == null || e.Button != MouseButtons.Left) { base.OnMouseUp(e); return; }
            bool birak = suruklendi; tutulan = null; suruklendi = false;
            if (birak) { Birak(); return; }
            Tikla(Bul(e.Location));
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int yeni = Math.Max(0, Math.Min(hal.KaydirmaSiniri, hal.Kaydirma - Math.Sign(e.Delta) * Tema.S(48)));
            if (yeni != hal.Kaydirma && !acilma.Enabled) { hal.Kaydirma = yeni; Bas(); }
        }

        void Birak()
        {
            int pay = IsKartiCizim.Pay, tam = IsKartiCizim.TamGenislik; var kose = new Point(Left + pay, Top + pay);
            var a = Screen.FromRectangle(new Rectangle(kose, boy)).WorkingArea;
            // Küçük hâl sürüklendiyse tam kartın yeri: ekranın sağ yarısında sağ kenarlar, solda sol kenarlar aynıdır
            int sagdan = kose.X + boy.Width - tam;
            yer = new Point(boy.Width < tam && sagdan + tam / 2 > a.Left + a.Width / 2 ? sagdan : kose.X, kose.Y);
            yer = Kose(new Size(tam, boy.Height));
            DurumYaz(IslerDeposu.Kart().Acik); Boyutla(false); katman?.Yakinda();
        }

        void DurumYaz(bool acik) { IslerDeposu.KartYaz(acik, yer.X, yer.Y, hal.Genis); }

        internal void Tikla((KartBolge Tur, string Id) b)
        {
            switch (b.Tur)
            {
                case KartBolge.Ac: hal.Genis = !hal.Genis; hal.Kaydirma = 0; DurumYaz(IslerDeposu.Kart().Acik); Boyutla(true); break;
                case KartBolge.Ekle: ekle?.Invoke(); break;
                case KartBolge.Isaret:
                    var x = veri.Yakin.FirstOrDefault(y => y.Is.Id == b.Id); if (x.Is == null) break;
                    hal.Isaretli.Add(b.Id); bekleyen.Add((b.Id, x.Gun, x.Is.Gonderilen, DateTime.UtcNow.AddMilliseconds(GeriAlMs))); geriAl.Start(); Bas(); break;
                case KartBolge.GeriAl: hal.Isaretli.Remove(b.Id); bekleyen.RemoveAll(y => y.Id == b.Id); Bas(); break;
                case KartBolge.Kapat: DurumYaz(false); Close(); break;
            }
        }

        /// <summary>"Geri al" süresi dolan işaretleri kaydeder. Kaydedilemeyen (liste kilitli, hizmet yeniden başlıyor) işaretli kalır, 10 saniye sonra yeniden denenir.</summary>
        internal void Kaydet(bool hepsi)
        {
            var biten = bekleyen.Where(x => hepsi || x.Bitis <= DateTime.UtcNow).ToList();
            if (biten.Count == 0) { if (bekleyen.Count == 0) geriAl.Stop(); return; }
            bekleyen.RemoveAll(biten.Contains);
            // Hizmet dosyayı yenileyene kadar gönderilen iş işaretli görünür
            var kalan = biten.Where(x => x.Gonderilen && (uzakIsaretle == null || !uzakIsaretle(x.Id, x.Gun))).ToList();
            var kendi = biten.Where(x => !x.Gonderilen).ToList(); bool yazildi = false;
            if (kendi.Count > 0)
                try { IslerDeposu.Degistir(l => { foreach (var x in kendi) IsMantik.YapildiGun(l, x.Id, x.Gun, DateTime.Today); }); yazildi = true; }
                catch (IOException) { kalan.AddRange(kendi); } catch (UnauthorizedAccessException) { kalan.AddRange(kendi); }
            bekleyen.AddRange(kalan.Select(x => (x.Id, x.Gun, x.Gonderilen, DateTime.UtcNow.AddSeconds(10))));
            if (bekleyen.Count == 0) geriAl.Stop();
            if (IsDisposed || Disposing || !yazildi) return;
            foreach (var x in kendi) hal.Isaretli.Remove(x.Id);
            damga = null; try { Yukle(); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            Boyutla(true);
        }

        protected override void OnFormClosing(FormClosingEventArgs e) { Kaydet(true); base.OnFormClosing(e); }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { katman?.Dispose(); geriAl.Dispose(); acilma.Dispose(); ipucu.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
