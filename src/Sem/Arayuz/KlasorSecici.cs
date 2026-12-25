// Klasör seçme penceresi. Açık görünümde eskisi gibi FolderBrowserDialog; onun koyusu olmadığından koyu görünümde
// Windows'un dosya penceresi klasör seçme kipinde açılır (IFileOpenDialog).
using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Sem.Arayuz
{
    sealed class KlasorSecici : IDisposable
    {
        public string Description = "", SelectedPath = ""; public bool ShowNewFolderButton = true;

        public DialogResult ShowDialog(IWin32Window sahip = null)
        {
            if (Renk.KoyuMu && !Tema.Mono) try { return Yeni(sahip?.Handle ?? IntPtr.Zero); } catch (COMException) { } catch (InvalidCastException) { }
            using (var d = new FolderBrowserDialog { Description = Description, SelectedPath = SelectedPath, ShowNewFolderButton = ShowNewFolderButton })
            {
                var s = d.ShowDialog(sahip); if (s == DialogResult.OK) SelectedPath = d.SelectedPath; return s;
            }
        }
        public void Dispose() { }

        DialogResult Yeni(IntPtr sahip)
        {
            var d = (IFileOpenDialog)new FileOpenDialog();
            try
            {
                d.GetOptions(out var o); d.SetOptions(o | 0x20 | 0x40 | 0x800); // PICKFOLDERS, FORCEFILESYSTEM, PATHMUSTEXIST
                if (Description != "") d.SetTitle(Description);
                if (!string.IsNullOrEmpty(SelectedPath)) { var tur = typeof(IShellItem).GUID; if (SHCreateItemFromParsingName(SelectedPath, IntPtr.Zero, ref tur, out var bas) == 0) d.SetFolder(bas); }
                int s = d.Show(sahip); if (s == unchecked((int)0x800704C7)) return DialogResult.Cancel; Marshal.ThrowExceptionForHR(s);
                d.GetResult(out var son); son.GetDisplayName(0x80058000, out var p); // SIGDN_FILESYSPATH
                try { SelectedPath = Marshal.PtrToStringUni(p); } finally { Marshal.FreeCoTaskMem(p); }
                return DialogResult.OK;
            }
            finally { Marshal.FinalReleaseComObject(d); }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string yol, IntPtr bag, ref Guid tur, out IShellItem oge);
        [ComImport, Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")] class FileOpenDialog { }
        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(IntPtr a, ref Guid b, ref Guid c, out IntPtr d); void GetParent(out IShellItem a);
            void GetDisplayName(uint tur, out IntPtr ad); void GetAttributes(uint a, out uint b); void Compare(IShellItem a, uint b, out int c);
        }
        // Yöntemlerin sırası Windows'taki arayüzle aynı olmalı; kullanılmayanlar yalnız yer tutar
        [ComImport, Guid("D57C7288-D4AD-4768-BE02-9D969532D960"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOpenDialog
        {
            [PreserveSig] int Show(IntPtr sahip);
            void SetFileTypes(uint a, IntPtr b); void SetFileTypeIndex(uint a); void GetFileTypeIndex(out uint a); void Advise(IntPtr a, out uint b); void Unadvise(uint a);
            void SetOptions(uint a); void GetOptions(out uint a); void SetDefaultFolder(IShellItem a); void SetFolder(IShellItem a); void GetFolder(out IShellItem a);
            void GetCurrentSelection(out IShellItem a); void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string a); void GetFileName(out IntPtr a);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string a); void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string a); void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string a);
            void GetResult(out IShellItem a);
        }
    }
}
