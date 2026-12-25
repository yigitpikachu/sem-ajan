// Masaüstündeki not kartı: seçilen notlar, tek tıkla kopyalanan bilgiler. Nota tıklayınca aynı yerde yazma paneli açılır (NotPaneli).
using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Sem.Yonetici;
using Sem.Arayuz;
using Sem.Mantik;

namespace Sem.Ajan
{
    class NotKarti : KatmanliKart
    {
        readonly Action degisti;
        NotKartHali hal = new NotKartHali(); string damga; Size boy;
        /// <summary>Tam genişlikteki kartın sol üst köşesi. Küçük hâl, ekranın sağındaysa bunun sağ kenarına hizalanır.</summary>
        Point yer;
        readonly ToolTip ipucu = new ToolTip { InitialDelay = 600 };
        readonly Timer kopyaZaman = new Timer { Interval = 1600 };

        /// <summary>degisti: kart kapatılınca ya da panel kapanınca çağrılır.</summary>
        public NotKarti(Action degisti)
        {
            this.degisti = degisti; Text = AccessibleName = "Not kartı";
            kopyaZaman.Tick += (s, e) => { kopyaZaman.Stop(); hal.Kopyalanan = ""; Bas(); };
        }

        public void Ac()
        {
            var k = NotDeposu.Kart(); var alan = Screen.PrimaryScreen.WorkingArea; int tam = IsKartiCizim.TamGenislik;
            // İlk yeri Yapılacaklar kartının solu: üst üste gelmesinler
            yer = new Point(k.X ?? alan.Right - 2 * tam - Tema.S(36), k.Y ?? alan.Top + Tema.S(20));
            Yukle(); Bas(); Goster();
        }

        /// <summary>10 saniyede bir: not ya da tema değiştiyse yeniden çizer; masaüstü sırasını denetler.</summary>
        public void Denetle() { if (Yukle()) Bas(); Katman?.Denetle(); }
        protected override void EkranDegisti() { try { Yukle(); } catch (System.IO.IOException) { } Bas(); Katman?.Yakinda(); }

        bool Yukle()
        {
            bool koyu = Duvar.WindowsKoyu(); var yeni = koyu + "|" + NotDeposu.Damga(); if (yeni == damga) return false;
            var h = NotKartHali.Kur(NotDeposu.Liste(), koyu); h.FareUstunde = hal.FareUstunde; h.Uzerinde = hal.Uzerinde; h.Kopyalanan = hal.Kopyalanan;
            hal = h; damga = yeni; return true;
        }

        /// <summary>Kartın ekrandaki yeri (gölgesiz).</summary>
        public Rectangle KartAlani => new Rectangle(Kose(boy), boy);

        Point Kose(Size b)
        {
            int tam = IsKartiCizim.TamGenislik, kenar = Tema.S(8); var a = Screen.FromRectangle(new Rectangle(yer, new Size(tam, Tema.S(60)))).WorkingArea;
            int x = yer.X + tam / 2 > a.Left + a.Width / 2 ? yer.X + tam - b.Width : yer.X;
            return new Point(Math.Max(a.Left + kenar, Math.Min(x, a.Right - b.Width - kenar)), Math.Max(a.Top + kenar, Math.Min(yer.Y, a.Bottom - b.Height - kenar)));
        }

        void Bas()
        {
            if (IsDisposed) return;
            int pay = IsKartiCizim.Pay, enCok = Screen.FromPoint(yer).WorkingArea.Height - Tema.S(16);
            using (var resim = NotKartiCizim.Ciz(hal, enCok, out boy))
            {
                var k = Kose(boy); AccessibleDescription = hal.Masa.Count == 0 ? "Masaüstünde not yok" : string.Join(", ", hal.Masa.Select(n => NotMantik.Baslik(n.Metin)));
                ResmiVer(resim, new Point(k.X - pay, k.Y - pay));
            }
        }

        (NotBolge Tur, string Id, string Kopya) Bul(Point p)
        {
            var n = new PointF(p.X - IsKartiCizim.Pay, p.Y - IsKartiCizim.Pay);
            for (int i = hal.Bolgeler.Count - 1; i >= 0; i--) if (hal.Bolgeler[i].Alan.Contains(n)) return (hal.Bolgeler[i].Tur, hal.Bolgeler[i].Id, hal.Bolgeler[i].Kopya);
            return (NotBolge.Yok, "", "");
        }

        protected override void FareUstunde(Point? p)
        {
            var b = p == null ? (NotBolge.Yok, "", "") : Bul(p.Value); if (hal.FareUstunde == (p != null) && b == hal.Uzerinde) return;
            hal.FareUstunde = p != null; hal.Uzerinde = b;
            Cursor = b.Item1 == NotBolge.Yok || b.Item1 == NotBolge.Govde ? Cursors.Default : Cursors.Hand;
            ipucu.SetToolTip(this, b.Item1 == NotBolge.Kopya ? "Kopyala" : b.Item1 == NotBolge.Ekle ? "Yeni not" : b.Item1 == NotBolge.Kapat ? "Kapat (Notlar penceresinden yeniden açılır)" : "");
            Bas();
        }

        protected override void Birakildi()
        {
            int pay = IsKartiCizim.Pay, tam = IsKartiCizim.TamGenislik; var kose = new Point(Left + pay, Top + pay);
            var a = Screen.FromRectangle(new Rectangle(kose, boy)).WorkingArea; int sagdan = kose.X + boy.Width - tam;
            yer = new Point(boy.Width < tam && sagdan + tam / 2 > a.Left + a.Width / 2 ? sagdan : kose.X, kose.Y); yer = Kose(new Size(tam, boy.Height));
            Dene(() => NotDeposu.KartDegistir(k => { k.X = yer.X; k.Y = yer.Y; })); Bas(); Katman?.Yakinda();
        }

        static void Dene(Action a) { try { a(); } catch (System.IO.IOException) { } catch (UnauthorizedAccessException) { } }

        protected override void Tiklandi(Point p)
        {
            var b = Bul(p); var k = KartAlani;
            switch (b.Tur)
            {
                case NotBolge.Not: NotPaneli.Goster(k, b.Id, hal.Koyu, degisti); break;
                case NotBolge.Ekle: NotPaneli.Goster(k, "", hal.Koyu, degisti); break;
                case NotBolge.Liste: NotPaneli.Goster(k, null, hal.Koyu, degisti); break;
                case NotBolge.Kopya: if (Pano.Kopyala(b.Kopya)) { hal.Kopyalanan = b.Kopya; kopyaZaman.Stop(); kopyaZaman.Start(); Bas(); } break;
                case NotBolge.Kapat: Dene(() => NotDeposu.KartDegistir(d => d.Acik = false)); BeginInvoke(degisti); break;
            }
        }

        protected override void Dispose(bool disposing) { if (disposing) { kopyaZaman.Dispose(); ipucu.Dispose(); } base.Dispose(disposing); }
    }
}
