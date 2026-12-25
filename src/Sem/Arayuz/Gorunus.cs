// Görünüm seçimi: Açık, Koyu ya da Windows ile aynı. Seçim bu Windows kullanıcısına aittir; ağdan değişmez, güncelleme değiştirmez (dosya yoksa açık).
// Sem Ajan'ın pencereleri birkaç ayrı süreçte çalışır (panel, saatin yanı, Raporlar, Notlar…). Biri görünümü değiştirince ötekilere
// Windows iletisiyle haber verilir; her süreç açık pencerelerini kapatmadan yeni renklere çevirir.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Sem.Arayuz
{
    public enum GorunusSecimi { Acik, Koyu, Windows }

    public static class Gorunus
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string ad);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("uxtheme.dll", EntryPoint = "#135")] static extern int UygulamaKipi(int kip); // SetPreferredAppMode: 0 varsayılan, 2 koyu
        [DllImport("uxtheme.dll", EntryPoint = "#136")] static extern void MenuleriTazele();     // FlushMenuThemes

        static readonly bool windows = Environment.OSVersion.Platform == PlatformID.Win32NT;
        static readonly string onizleme = Environment.GetEnvironmentVariable("SEM_ONIZLEME") == "1" ? Environment.GetEnvironmentVariable("SEM_ONIZLEME_TEMA") ?? "" : null;
        static string Dosya => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sem", "gorunum.txt");

        public static GorunusSecimi Secim { get; private set; }
        /// <summary>Bu süreçte renkler değişti (kendi resmini saklayan kartlar için).</summary>
        public static event Action Degisti;

        /// <summary>Masaüstü kartları: görünüm Koyu seçildiyse koyu, yoksa bugünkü gibi Windows'un görev çubuğu rengine göre.</summary>
        public static bool KartKoyu => Secim == GorunusSecimi.Koyu || Duvar.WindowsKoyu();

        static Dinleyici dinleyici; static int ileti;

        /// <summary>İlk pencere açılmadan bir kez çağrılır. dinle: false ise değişiklikleri izleyen gizli pencere sonra Dinle ile açılır.</summary>
        public static void Baslat(bool dinle = true)
        {
            if (onizleme != null) { if (onizleme == "koyu") { Secim = GorunusSecimi.Koyu; Renk.Takim = RenkTakimi.Koyu; } if (windows) SistemiAyarla(); return; }
            Secim = Oku(); Renk.Takim = Istenen(); SistemiAyarla();
            if (dinle) Dinle();
        }

        /// <summary>
        /// Gizli bir pencere açar. İlk pencereden önce yapılması gereken ayarlar (Application.SetUnhandledExceptionMode, uygulama kimliği)
        /// bundan önce yapılmalıdır; sonraya kalırsa program açılışta hata verip kapanır.
        /// </summary>
        public static void Dinle()
        {
            if (!windows || onizleme != null || dinleyici != null) return;
            try { ileti = RegisterWindowMessage("SemGorunumDegisti"); dinleyici = new Dinleyici(); } catch { }
        }

        static GorunusSecimi Oku()
        {
            try { return File.Exists(Dosya) && Enum.TryParse(File.ReadAllText(Dosya).Trim(), out GorunusSecimi s) && Enum.IsDefined(typeof(GorunusSecimi), s) ? s : GorunusSecimi.Acik; }
            catch { return Secim; } // o an yazılıyor olabilir
        }

        /// <summary>Seçimi saklar, bu süreci çevirir ve açık olan öteki Sem Ajan pencerelerine haber verir. Saklanamazsa false.</summary>
        public static bool Sec(GorunusSecimi s)
        {
            try { Directory.CreateDirectory(Path.GetDirectoryName(Dosya)); File.WriteAllText(Dosya, s.ToString()); } catch { return false; }
            Secim = s; Uygula();
            if (ileti != 0) PostMessage((IntPtr)0xFFFF, ileti, IntPtr.Zero, IntPtr.Zero); // bütün üst pencereler
            return true;
        }

        static bool WindowsKoyuMu()
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) return k?.GetValue("AppsUseLightTheme") is int v && v == 0; }
            catch { return false; }
        }

        static RenkTakimi Istenen() => Secim == GorunusSecimi.Koyu || Secim == GorunusSecimi.Windows && WindowsKoyuMu() ? RenkTakimi.Koyu : RenkTakimi.Acik;
        static void Uygula() { Cevir(Istenen(), Application.OpenForms.Cast<Form>().ToArray()); Degisti?.Invoke(); }

        /// <summary>Windows'un kendi çizdikleri: dosya seçme penceresi, yazı kutusunun sağ tık menüsü (Windows 10 1903 ve sonrası).</summary>
        static void SistemiAyarla()
        {
            if (!windows || Environment.OSVersion.Version.Build < 18362) return;
            if (!Renk.KoyuMu && !kipVerildi) return;
            try { UygulamaKipi(Renk.KoyuMu ? 2 : 0); MenuleriTazele(); kipVerildi = true; } catch { }
        }
        static bool kipVerildi;

        // ---------------------------------------------------------------- Açık pencereleri çevirme
        // Pencereler renkleri kurulurken denetimlere (BackColor, ForeColor) ve alanlara yazar. (Olay işlevinin yakaladığı yerel renge ulaşılmaz:
        // öyle yerlerde renk denetimin ForeColor'ında tutulur.) Çevirirken pencereden ulaşılan her renk,
        // eski takımdaki adının yeni takımdaki değeriyle değiştirilir; çizim sırasında okunan renkler zaten yenidir.
        static readonly List<WeakReference> kayitli = new List<WeakReference>();
        /// <summary>Application.OpenForms içinde olmayan ama yaşayan nesne (tepsi menüsü, ipucu, henüz gösterilmemiş pencere).</summary>
        internal static void Kaydet(object o) { lock (kayitli) { kayitli.RemoveAll(x => !x.IsAlive); kayitli.Add(new WeakReference(o)); } }

        internal static void Cevir(RenkTakimi yeni, params Control[] kokler)
        {
            var eski = Renk.Takim; if (eski == yeni) return;
            Renk.Takim = yeni; SistemiAyarla();
            var harita = new Dictionary<Color, Color>();
            foreach (var f in typeof(RenkTakimi).GetFields().Where(f => !f.IsStatic && f.FieldType == typeof(Color))) { var k = (Color)f.GetValue(eski); if (!harita.ContainsKey(k)) harita[k] = (Color)f.GetValue(yeni); }
            List<object> ek; lock (kayitli) ek = kayitli.Select(x => x.Target).Where(x => x != null).ToList();
            var c = new Cevirici(harita);
            kokler = kokler.Where(k => !(k is Ajan.DuyuruForm)).ToArray(); // yazıları resme basılı: kapanana dek açıldığı renkte kalır
            foreach (var k in kokler) c.Gez(k);
            foreach (var o in ek) { if (o is Ipucu i) i.Ayarla(); else c.Gez(o); }
            foreach (var k in kokler.Concat(ek.OfType<Control>())) if (k.IsHandleCreated && !k.IsDisposed) { if (k is Form f && f.TopLevel) Tema.KoyuCerceve(k.Handle); k.Invalidate(true); }
        }

        sealed class Cevirici
        {
            readonly Dictionary<Color, Color> harita; readonly HashSet<object> gezilen = new HashSet<object>(Kimlik.Tek); readonly Stack<object> sira = new Stack<object>();
            static readonly Assembly biz = typeof(Gorunus).Assembly;
            static readonly Dictionary<Type, FieldInfo[]> alanlar = new Dictionary<Type, FieldInfo[]>();
            public Cevirici(Dictionary<Color, Color> harita) { this.harita = harita; }
            sealed class Kimlik : IEqualityComparer<object>
            {
                public static readonly Kimlik Tek = new Kimlik();
                bool IEqualityComparer<object>.Equals(object a, object b) => ReferenceEquals(a, b);
                int IEqualityComparer<object>.GetHashCode(object o) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o);
            }

            /// <summary>Uygulamanın kendi türlerinin (ve taban türlerinin uygulamadaki bölümünün) örnek alanları.</summary>
            static FieldInfo[] Alanlar(Type t)
            {
                if (alanlar.TryGetValue(t, out var l)) return l;
                var s = new List<FieldInfo>(); bool demet = t.IsValueType && t.FullName.StartsWith("System.ValueTuple`");
                for (var x = t; x != null && x != typeof(object); x = x.BaseType)
                    if (x.Assembly == biz || demet) s.AddRange(x.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Where(f => Ilgili(f.FieldType)));
                return alanlar[t] = s.ToArray();
            }
            static bool Ilgili(Type t) => t == typeof(Color) || t == typeof(Color?) || !t.IsPrimitive && !t.IsEnum && !t.IsPointer && t != typeof(string) && t != typeof(DateTime) && t != typeof(decimal);
            static bool Bizim(Type t) => t.Assembly == biz && t != typeof(RenkTakimi) || t.IsValueType && t.IsGenericType && t.FullName.StartsWith("System.ValueTuple`");

            public void Gez(object kok)
            {
                sira.Push(kok);
                while (sira.Count > 0) { var o = sira.Pop(); if (o != null && !o.GetType().IsValueType && gezilen.Add(o)) try { Isle(o); } catch { } } // başka iş parçacığı listeyi değiştirdi ya da öğe sildi: öteki nesneler yine çevrilir
            }

            void Isle(object o)
            {
                if (o is Control c)
                {
                    if (c.IsDisposed) return;
                    if (harita.TryGetValue(c.BackColor, out var y)) c.BackColor = y;
                    if (harita.TryGetValue(c.ForeColor, out y)) c.ForeColor = y;
                    // Üst denetim önce çevrilir: rengini üstünden alan çocuk o sırada zaten yeni rengi görür
                    foreach (Control k in c.Controls) sira.Push(k);
                    if (c is ListBox lb) foreach (var x in lb.Items) sira.Push(x);
                }
                else if (o is Delegate d) { foreach (var x in d.GetInvocationList()) if (x.Target != null && Bizim(x.Target.GetType())) sira.Push(x.Target); return; }
                else if (o is IDictionary sz) { foreach (var x in sz.Values) if (x != null && !x.GetType().IsValueType) sira.Push(x); return; }
                else if (o is IList l) { Liste(l); return; }
                if (Bizim(o.GetType())) AlanlariCevir(o);
            }

            void Liste(IList l)
            {
                var tur = l.GetType().IsArray ? l.GetType().GetElementType() : l.GetType().IsGenericType ? l.GetType().GetGenericArguments()[0] : typeof(object);
                if (tur.IsPrimitive || tur == typeof(string) || tur.IsValueType && tur != typeof(Color) && !Bizim(tur)) return;
                for (int i = 0; i < l.Count; i++)
                {
                    var x = l[i]; if (x == null) continue;
                    if (!tur.IsValueType) sira.Push(x);
                    else if (Deger(ref x) && !l.IsReadOnly) l[i] = x;
                }
            }

            /// <summary>Renk ya da renk taşıyan değer türü: değiştiyse true (kutulanmış kopya geri yazılmalı).</summary>
            bool Deger(ref object x)
            {
                if (x is Color r) { if (!harita.TryGetValue(r, out var y)) return false; x = y; return true; }
                return Bizim(x.GetType()) && AlanlariCevir(x);
            }

            bool AlanlariCevir(object o)
            {
                bool degisti = false;
                foreach (var f in Alanlar(o.GetType()))
                {
                    var x = f.GetValue(o); if (x == null) continue;
                    if (!x.GetType().IsValueType) sira.Push(x);
                    else if (Deger(ref x)) { f.SetValue(o, x); degisti = true; }
                }
                return degisti;
            }
        }

        /// <summary>Görünmeyen üst pencere: öteki süreçlerin haberini ve Windows'un renk değişimini alır (yalnız ileti pencereleri yayını almaz).</summary>
        sealed class Dinleyici : NativeWindow
        {
            public Dinleyici() => CreateHandle(new CreateParams { Caption = "Sem görünüm", Style = unchecked((int)0x80000000), ExStyle = 0x80 });
            protected override void WndProc(ref Message m)
            {
                base.WndProc(ref m);
                if (m.Msg == ileti) { Secim = Oku(); Uygula(); }
                else if (m.Msg == 0x1A && Secim == GorunusSecimi.Windows && m.LParam != IntPtr.Zero && Marshal.PtrToStringUni(m.LParam) == "ImmersiveColorSet") Uygula();
            }
        }
    }

    /// <summary>İpucu balonu. Açık görünümde Windows'unki olduğu gibi kalır; koyuda kendisi çizer (Windows'un balonu hep açık renktir).</summary>
    class Ipucu : ToolTip
    {
        public Ipucu() { Ayarla(); Draw += Ciz; Gorunus.Kaydet(this); }
        internal void Ayarla() => OwnerDraw = Renk.KoyuMu;
        void Ciz(object s, DrawToolTipEventArgs e)
        {
            var g = e.Graphics; var b = e.Bounds;
            using (var z = new SolidBrush(Renk.Yuzey)) g.FillRectangle(z, b);
            using (var k = new Pen(Renk.CizgiKoyu)) g.DrawRectangle(k, b.X, b.Y, b.Width - 1, b.Height - 1);
            const TextFormatFlags bayrak = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            var o = TextRenderer.MeasureText(g, e.ToolTipText, e.Font, new Size(int.MaxValue, int.MaxValue), bayrak);
            TextRenderer.DrawText(g, e.ToolTipText, e.Font, new Point(b.X + Math.Max(2, (b.Width - o.Width) / 2), b.Y + (b.Height - o.Height) / 2), Renk.Yazi, bayrak);
        }
    }

    /// <summary>Yazı kutusu. Windows soluk ipucunu ve pasif yazıyı sabit bir griyle çizer; koyu zeminde okunmadığı için onları koyuda kendisi çizer.</summary>
    class MetinKutusu : TextBox
    {
        string ipucu = "";
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, string l);
        /// <summary>Boşken görünen soluk yazı (odaktayken de görünür).</summary>
        public string SolukYazi { get => ipucu; set { ipucu = value ?? ""; Bildir(); } }
        public Color SolukRenk = Color.Empty;
        void Bildir() { if (Tema.Mono || !IsHandleCreated) return; SendMessage(Handle, 0x1501, (IntPtr)1, KoyuZemin ? "" : ipucu); Invalidate(); }
        bool KoyuZemin => BackColor.GetBrightness() < 0.5f;
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Bildir(); }
        protected override void OnBackColorChanged(EventArgs e) { base.OnBackColorChanged(e); Bildir(); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); if (KoyuZemin && ipucu != "") Invalidate(); }
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg != 0x000F || Tema.Mono || !KoyuZemin) return;
            bool bos = TextLength == 0; if (bos ? ipucu == "" : Enabled) return;
            using (var g = CreateGraphics())
            {
                var r = ClientRectangle; var b = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | (Multiline ? TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl : TextFormatFlags.SingleLine);
                if (TextAlign == HorizontalAlignment.Center) b |= TextFormatFlags.HorizontalCenter; else { r.X += 1; r.Width -= 1; }
                if (!bos) g.Clear(BackColor);
                TextRenderer.DrawText(g, bos ? ipucu : UseSystemPasswordChar ? new string('●', TextLength) : Text, Font, r, SolukRenk != Color.Empty ? SolukRenk : Renk.Yazi3, b);
            }
        }
    }
}
