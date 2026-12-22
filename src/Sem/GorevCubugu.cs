using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Sem.Ajan;

namespace Sem
{
    /// <summary>
    /// Görev çubuğunda tek simge. Panel çoğunlukla Windows açılışındaki "/yonetim /tepsi" kısayoluyla ya da güncellemeden sonra
    /// kendiliğinden başlar; sabitlenen kısayol ise "/yonetim"dir. Kimlik belirtilmezse Windows ikisini ayrı uygulama sayar ve
    /// pencereyi sabit simgenin yanında ikinci simgeyle gösterir. Bu yüzden panel ve kısayolları aynı kimliği (AppUserModelID) taşır.
    /// </summary>
    static class GorevCubugu
    {
        /// <summary>Değiştirilmemeli: sabitlenmiş simgeler bu kimlikle eşleşir.</summary>
        const string PanelKimligi = "SemOzelEgitim.SemAjan.Yonetim";

        /// <summary>Yönetim paneli başlarken, ilk pencere oluşmadan önce çağrılır.</summary>
        public static void PaneliHazirla()
        {
            try { SetCurrentProcessExplicitAppUserModelID(PanelKimligi); } catch { }
            SabitlenenleriEsle();
        }

        /// <summary>Kullanıcının daha önce sabitlediği Sem Ajan simgesine kimliği yazar (kaldırıp yeniden sabitlemek gerekmesin).</summary>
        static void SabitlenenleriEsle()
        {
            try
            {
                var k = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
                if (!Directory.Exists(k)) return;
                foreach (var lnk in Directory.GetFiles(k, "*.lnk")) KimlikYaz(lnk);
            }
            catch { }
        }

        /// <summary>
        /// Kısayol yönetim panelini açıyorsa kimliği yazar; başka programların ve Sem Paylaş / Raporlar kısayollarına dokunmaz.
        /// Açık pencereden sabitlenmiş simge parametresizdir (kurulum penceresini açar): o da "/yonetim" yapılır.
        /// </summary>
        public static void KimlikYaz(string lnk)
        {
            object nesne = null;
            try
            {
                if (!File.Exists(lnk)) return;
                nesne = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046")));
                var dosya = (IPersistFile)nesne;
                dosya.Load(lnk, 2 /* STGM_READWRITE */);
                var baglanti = (IShellLinkW)nesne;

                var sb = new StringBuilder(1024);
                baglanti.GetPath(sb, sb.Capacity, IntPtr.Zero, 0);
                if (!string.Equals(sb.ToString(), AjanAyar.KurulumExe, StringComparison.OrdinalIgnoreCase)) return;
                sb = new StringBuilder(1024);
                baglanti.GetArguments(sb, sb.Capacity);
                var arg = sb.ToString().Trim();
                bool parametresiz = arg == "";
                if (!parametresiz && !arg.Equals("/yonetim", StringComparison.OrdinalIgnoreCase)) return;

                var depo = (IPropertyStore)nesne;
                if (!parametresiz && Oku(depo, Kimlik) == PanelKimligi) return;
                if (parametresiz) baglanti.SetArguments("/yonetim");
                Yaz(depo, Kimlik, PanelKimligi);
                depo.Commit();
                dosya.Save(lnk, true);
                SHChangeNotify(0x2000 /* SHCNE_UPDATEITEM */, 0x5 /* SHCNF_PATHW */, lnk, IntPtr.Zero);
            }
            catch (Exception e) { try { Gunluk.Yaz("Kısayol kimliği yazılamadı (" + Path.GetFileName(lnk) + "): " + e.Message); } catch { } }
            finally { if (nesne != null) try { Marshal.FinalReleaseComObject(nesne); } catch { } }
        }

        /// <summary>Açık pencereye sağ tıklanıp sabitlenirse simge kurulum penceresini değil paneli açsın.</summary>
        public static void PencereyiTanit(IntPtr pencere) => PencereDeposu(pencere, depo =>
        {
            Yaz(depo, YenidenKomut, "\"" + AjanAyar.KurulumExe + "\" /yonetim");
            Yaz(depo, YenidenAd, "Sem Ajan");
            Yaz(depo, Kimlik, PanelKimligi);
        });

        /// <summary>Windows, pencereye yazılan bu bilgilerin pencere kapanmadan silinmesini ister.</summary>
        public static void PencereyiBirak(IntPtr pencere) => PencereDeposu(pencere, depo =>
        {
            Yaz(depo, YenidenKomut, null); Yaz(depo, YenidenAd, null); Yaz(depo, Kimlik, null);
        });

        static void PencereDeposu(IntPtr pencere, Action<IPropertyStore> is_)
        {
            IPropertyStore depo = null;
            try
            {
                var iid = typeof(IPropertyStore).GUID;
                if (SHGetPropertyStoreForWindow(pencere, ref iid, out depo) == 0) is_(depo);
            }
            catch { }
            finally { if (depo != null) try { Marshal.ReleaseComObject(depo); } catch { } }
        }

        // ------------------------------------------------------------------ Windows arayüzleri
        // System.AppUserModel.* özellikleri (propkey.h)
        static readonly Guid aum = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");
        static PROPERTYKEY YenidenKomut => new PROPERTYKEY { Grup = aum, No = 2 };
        static PROPERTYKEY YenidenAd => new PROPERTYKEY { Grup = aum, No = 4 };
        static PROPERTYKEY Kimlik => new PROPERTYKEY { Grup = aum, No = 5 };

        /// <summary>deger null ise özellik silinir.</summary>
        static void Yaz(IPropertyStore depo, PROPERTYKEY k, string deger)
        {
            var v = new PROPVARIANT();
            if (deger != null) { v.Tur = 31 /* VT_LPWSTR */; v.Deger = Marshal.StringToCoTaskMemUni(deger); }
            try { depo.SetValue(ref k, ref v); } finally { PropVariantClear(ref v); }
        }

        static string Oku(IPropertyStore depo, PROPERTYKEY k)
        {
            PROPVARIANT v;
            depo.GetValue(ref k, out v);
            try { return v.Tur == 31 ? Marshal.PtrToStringUni(v.Deger) : null; } finally { PropVariantClear(ref v); }
        }

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        struct PROPERTYKEY { public Guid Grup; public uint No; }

        [StructLayout(LayoutKind.Sequential)]
        struct PROPVARIANT { public ushort Tur, a, b, c; public IntPtr Deger, Deger2; }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            void GetCount(out uint adet);
            void GetAt(uint sira, out PROPERTYKEY k);
            void GetValue(ref PROPERTYKEY k, out PROPVARIANT v);
            void SetValue(ref PROPERTYKEY k, ref PROPVARIANT v);
            void Commit();
        }

        [ComImport, Guid("0000010B-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPersistFile
        {
            void GetClassID(out Guid id);
            [PreserveSig] int IsDirty();
            void Load([MarshalAs(UnmanagedType.LPWStr)] string dosya, uint mod);
            void Save([MarshalAs(UnmanagedType.LPWStr)] string dosya, [MarshalAs(UnmanagedType.Bool)] bool hatirla);
            void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string dosya);
            void GetCurFile(out IntPtr dosya);
        }

        // Yöntem sırası shobjidl_core.h ile aynı olmalı; kullanılmayanlar yalnız yer tutar
        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder yol, int boy, IntPtr bilgi, uint bayrak);
            void GetIDList(out IntPtr pidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder ad, int boy);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string ad);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder yol, int boy);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string yol);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder arg, int boy);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arg);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SetCurrentProcessExplicitAppUserModelID(string kimlik);
        [DllImport("shell32.dll")]
        static extern int SHGetPropertyStoreForWindow(IntPtr pencere, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore depo);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern void SHChangeNotify(int olay, uint bayrak, [MarshalAs(UnmanagedType.LPWStr)] string yol, IntPtr bos);
        [DllImport("ole32.dll")]
        static extern int PropVariantClear(ref PROPVARIANT v);
    }
}
