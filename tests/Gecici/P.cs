using System; using System.IO; using System.Runtime.InteropServices; using System.Windows.Forms;
namespace Sem.Ajan { static class AjanAyar { public static string KurulumExe => @"C:\Program Files\Sem\Sem.exe"; } static class Gunluk { public static void Yaz(string s) { Console.WriteLine("LOG " + s); P.Hata++; } } }
static class P {
  public static int Hata;
  [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int GetCurrentProcessExplicitAppUserModelID([MarshalAs(UnmanagedType.LPWStr)] out string id);
  static void Bekle(string ne, object v, object b) { bool ok = Equals(v ?? "", b ?? ""); if (!ok) Hata++; Console.WriteLine((ok ? "OK   " : "HATA ") + ne + " = [" + v + "] beklenen [" + b + "]"); }
  static void Yap(string l, string hedef, string arg) { dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); dynamic k = s.CreateShortcut(l); k.TargetPath = hedef; k.Arguments = arg; k.IconLocation = hedef + ",0"; k.Description = "aciklama"; k.Save(); }
  static void Bak(string l, string arg, string kimlik) {
    dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); dynamic k = s.CreateShortcut(l);
    Bekle(Path.GetFileName(l) + " arg", (string)k.Arguments, arg); Bekle("  aciklama", (string)k.Description, "aciklama");
    dynamic a = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
    dynamic o = a.NameSpace(Path.GetDirectoryName(l)).ParseName(Path.GetFileName(l));
    Bekle("  kimlik", (string)(o.ExtendedProperty("System.AppUserModel.ID") as string), kimlik); }
  [STAThread] static int Main() {
    const string id = "SemOzelEgitim.SemAjan.Yonetim", exe = @"C:\Program Files\Sem\Sem.exe";
    var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar"); Directory.CreateDirectory(d);
    Directory.CreateDirectory(Path.GetDirectoryName(exe)); File.Copy(@"C:\Windows\notepad.exe", exe, true);
    string y = Path.Combine(d, "Sem Ajan.lnk"), b = Path.Combine(d, "Sem.lnk"), p = Path.Combine(d, "Sem Paylas.lnk"), n = Path.Combine(d, "Not.lnk");
    Yap(y, exe, "/yonetim"); Yap(b, exe, ""); Yap(p, exe, "/paylas"); Yap(n, @"C:\Windows\notepad.exe", "");
    byte[] p0 = File.ReadAllBytes(p), n0 = File.ReadAllBytes(n);
    Sem.GorevCubugu.PaneliHazirla();
    string s; GetCurrentProcessExplicitAppUserModelID(out s); Bekle("surec kimligi", s, id);
    Bak(y, "/yonetim", id); Bak(b, "/yonetim", id);
    Bekle("paylas degismedi", Convert.ToBase64String(File.ReadAllBytes(p)) == Convert.ToBase64String(p0), true);
    Bekle("baska program degismedi", Convert.ToBase64String(File.ReadAllBytes(n)) == Convert.ToBase64String(n0), true);
    var t = File.GetLastWriteTimeUtc(y); System.Threading.Thread.Sleep(50); Sem.GorevCubugu.PaneliHazirla(); Bekle("ikinci calisma yazmaz", File.GetLastWriteTimeUtc(y), t);
    // MTA (hizmet/guncelleme is parcacigi) 
    Yap(y, exe, "/yonetim"); var th = new System.Threading.Thread(() => Sem.GorevCubugu.KimlikYaz(y)); th.SetApartmentState(System.Threading.ApartmentState.MTA); th.Start(); th.Join(); Bak(y, "/yonetim", id);
    using (var f = new Form()) { var h = f.Handle; Sem.GorevCubugu.PencereyiTanit(h); Bekle("pencere kimlik", Oku(h, 5), id); Bekle("pencere komut", Oku(h, 2), "\"" + exe + "\" /yonetim"); Bekle("pencere ad", Oku(h, 4), "Sem Ajan"); Sem.GorevCubugu.PencereyiBirak(h); Bekle("pencere silindi", Oku(h, 5), null); }
    Console.WriteLine("HATA SAYISI " + Hata); return Hata; }
  static string Oku(IntPtr h, int no) {
    var tur = typeof(Sem.GorevCubugu); var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static; string r = null;
    var it = tur.GetNestedType("IPropertyStore", System.Reflection.BindingFlags.NonPublic); var kt = tur.GetNestedType("PROPERTYKEY", System.Reflection.BindingFlags.NonPublic);
    object[] a = { h, it.GUID, null }; int hr = (int)tur.GetMethod("SHGetPropertyStoreForWindow", bf).Invoke(null, a); if (hr != 0) return "hr" + hr;
    object k = Activator.CreateInstance(kt); kt.GetField("Grup").SetValue(k, new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3")); kt.GetField("No").SetValue(k, (uint)no);
    r = (string)tur.GetMethod("Oku", bf).Invoke(null, new[] { a[2], k }); return r; }
}
