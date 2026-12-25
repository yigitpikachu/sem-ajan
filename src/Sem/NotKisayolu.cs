// Hızlı not klavye kısayolu: Windows'un genel kısayol kaydı (RegisterHotKey). Tuşa basılana kadar hiçbir iş yapmaz.
using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Sem.Mantik;

namespace Sem.Ajan
{
    sealed class NotKisayolu : NativeWindow, IDisposable
    {
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr h, int id, uint degistirici, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ToUnicode(uint vk, uint tarama, byte[] durum, [Out] char[] cikti, int boy, uint bayrak);
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint kod, uint tur);

        readonly Action basildi; int kayitli;
        public NotKisayolu(Action basildi) { this.basildi = basildi; CreateHandle(new CreateParams { Parent = (IntPtr)(-3) }); } // yalnız ileti alan pencere

        static uint Degistirici(Keys k) => ((k & Keys.Alt) != 0 ? 1u : 0) | ((k & Keys.Control) != 0 ? 2u : 0) | ((k & Keys.Shift) != 0 ? 4u : 0) | 0x4000; // basılı tutunca tekrarlanmaz

        /// <summary>Seçilen kısayolu alır. Başka program kullanıyorsa bunu duruma yazar (Notlar penceresi gösterir).</summary>
        public void Ayarla(NotKartDurumu d)
        {
            if (kayitli != d.Kisayol)
            {
                if (kayitli != 0) UnregisterHotKey(Handle, 1); kayitli = 0;
                if (d.Kisayol != 0 && RegisterHotKey(Handle, 1, Degistirici((Keys)d.Kisayol), (uint)(d.Kisayol & 0xFFFF))) kayitli = d.Kisayol;
            }
            bool hata = kayitli != d.Kisayol; if (hata != d.KisayolHata) NotDeposu.KartDegistir(k => k.KisayolHata = hata);
        }

        protected override void WndProc(ref Message m) { if (m.Msg == 0x312) { basildi(); return; } base.WndProc(ref m); }
        public void Dispose() { if (kayitli != 0) UnregisterHotKey(Handle, 1); DestroyHandle(); }

        // ------------------------------------------------------------------ Seçim (Notlar penceresi)
        public static string Metin(Keys k)
        {
            if (k == Keys.None) return "Kapalı"; var t = k & Keys.KeyCode;
            string ad = t >= Keys.D0 && t <= Keys.D9 ? ((char)t).ToString() : t >= Keys.NumPad0 && t <= Keys.NumPad9 ? "Num " + (t - Keys.NumPad0) : t == Keys.Space ? "Boşluk" : t.ToString();
            return ((k & Keys.Control) != 0 ? "Ctrl + " : "") + ((k & Keys.Alt) != 0 ? "Alt + " : "") + ((k & Keys.Shift) != 0 ? "Shift + " : "") + ad;
        }

        /// <summary>Kısayol olarak kullanılabiliyorsa null, yoksa nedeni. Kopyala, yapıştır gibi kısayollar ve @ gibi karakter yazan tuşlar alınmaz.</summary>
        public static string Uygunsuz(Keys k)
        {
            var t = k & Keys.KeyCode; int n = ((k & Keys.Control) != 0 ? 1 : 0) + ((k & Keys.Alt) != 0 ? 1 : 0) + ((k & Keys.Shift) != 0 ? 1 : 0); bool f = t >= Keys.F1 && t <= Keys.F24;
            if (!(f || t >= Keys.A && t <= Keys.Z || t >= Keys.D0 && t <= Keys.D9 || t >= Keys.NumPad0 && t <= Keys.NumPad9 || t == Keys.Space)) return "Harf, rakam ya da F tuşu seçin";
            if (f) return k == Keys.F1 || k == Keys.F2 || k == Keys.F4 || k == Keys.F5 || k == (Keys.Alt | Keys.F4) || k == (Keys.Control | Keys.F4) ? "Bu tuş programlarda çok kullanılıyor, başka seçin" : null;
            // Tek başına harf yazıyı, Ctrl + harf kopyala ve yapıştırı bozar; Alt + harf ya da Ctrl + Boşluk serbesttir
            bool ctrlBosluk = k == (Keys.Control | Keys.Space); if (k == (Keys.Alt | Keys.Space)) return "Bu tuşlar pencere menüsünü açıyor, başka seçin";
            if (n == 0 || !ctrlBosluk && (k & Keys.Alt) == 0 && n < 2) return "F tuşu ya da Alt ile bir harf seçin";
            try { if (!f && (k & Keys.Control) != 0 && (k & Keys.Alt) != 0 && KarakterYazar(k)) return "Bu tuşlar bir karakter yazıyor, başka seçin"; } catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
            return null;
        }

        /// <summary>Ctrl + Alt, AltGr ile aynıdır: Türkçe klavyede Q @, E € yazar.</summary>
        static bool KarakterYazar(Keys k)
        {
            var d = new byte[256]; d[0x11] = d[0x12] = d[0xA2] = d[0xA5] = 0x80; if ((k & Keys.Shift) != 0) d[0x10] = 0x80; var c = new char[8]; uint vk = (uint)(k & Keys.KeyCode);
            int n = ToUnicode(vk, MapVirtualKey(vk, 0), d, c, c.Length, 0); return n < 0 || n > 0 && c[0] >= ' ';
        }

        /// <summary>Başka bir program bu kısayolu kullanıyor mu (kısa bir deneme kaydıyla).</summary>
        public static bool Bos(Keys k, IntPtr pencere)
        {
            try { if (!RegisterHotKey(pencere, 77, Degistirici(k), (uint)(k & Keys.KeyCode))) return false; UnregisterHotKey(pencere, 77); return true; } catch (DllNotFoundException) { return true; } catch (EntryPointNotFoundException) { return true; }
        }
    }
}
