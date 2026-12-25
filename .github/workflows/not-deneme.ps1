$ErrorActionPreference = "Stop"; [Console]::OutputEncoding = [Text.Encoding]::UTF8
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -TypeDefinition @"
using System; using System.Text; using System.Collections.Generic; using System.Runtime.InteropServices;
public static class F {
  public struct R { public int L, T, Ri, B; } public struct P { public int X, Y; }
  delegate bool E(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumWindows(E e, IntPtr l);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int p);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, int x, int y, uint d, UIntPtr e);
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte sc, uint f, UIntPtr e);
  [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(P p);
  [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint f);
  public static IntPtr Bul(int pid, string ad) { IntPtr r = IntPtr.Zero; EnumWindows((h, l) => { int p; GetWindowThreadProcessId(h, out p); var s = new StringBuilder(200); GetWindowText(h, s, 200); if (p == pid && IsWindowVisible(h) && s.ToString() == ad) { r = h; return false; } return true; }, IntPtr.Zero); return r; }
  public static string Hepsi(int pid) { var a = new List<string>(); EnumWindows((h, l) => { int p; GetWindowThreadProcessId(h, out p); var s = new StringBuilder(200); GetWindowText(h, s, 200); if (p == pid && IsWindowVisible(h)) a.Add("[" + s + "]"); return true; }, IntPtr.Zero); return string.Join(" ", a); }
  public static IntPtr Ust(int x, int y) { return GetAncestor(WindowFromPoint(new P { X = x, Y = y }), 2); }
}
"@
$k = "$env:LOCALAPPDATA\Sem"; $script:hata = 0; $exe = (Resolve-Path "src\Sem\bin\Release\net48\Sem.exe").Path
function Say($ad, $d) { if (!$d) { $script:hata++ }; $(if ($d) { "TAMAM " } else { "HATA  " }) + $ad }
function Bekle([int]$ms) { Start-Sleep -Milliseconds $ms }
function Tus([byte]$v) { [F]::keybd_event($v, 0, 0, [UIntPtr]::Zero); Bekle 40; [F]::keybd_event($v, 0, 2, [UIntPtr]::Zero) }
function Tik($x, $y) { [F]::SetCursorPos($x, $y) | Out-Null; Bekle 300; [F]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero); Bekle 80; [F]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero); Bekle 900 }
function Yer($h) { $r = New-Object F+R; [F]::GetWindowRect($h, [ref]$r) | Out-Null; $r }
function Ustte($h) { $r = Yer $h; [F]::Ust([int](($r.L + $r.Ri) / 2), [int](($r.T + $r.B) / 2)) -eq $h }
function Notlar { @(Get-ChildItem "$k\notlar\*.not" -ErrorAction SilentlyContinue | ForEach-Object { Get-Content $_ -Raw -Encoding UTF8 }) }
function Resim($h, $ad) { $r = Yer $h; $b = New-Object Drawing.Bitmap ($r.Ri - $r.L), ($r.B - $r.T); $g = [Drawing.Graphics]::FromImage($b); $g.CopyFromScreen($r.L, $r.T, 0, 0, $b.Size); $m = New-Object IO.MemoryStream; $b.Save($m, [Drawing.Imaging.ImageFormat]::Png); "RESIM-$ad " + [Convert]::ToBase64String($m.ToArray()) }
New-Item -ItemType Directory -Force $k | Out-Null
[IO.File]::WriteAllLines("$k\isler.txt", [string[]]@("# yapilacaklar", ("1`tSGK bildirgesi`t{0:yyyy-MM-dd}`taylik`t3`t" -f (Get-Date)))); [IO.File]::WriteAllLines("$k\isler-kart.txt", [string[]]@("acik=1"))
$np = Start-Process notepad -PassThru; Bekle 2500
$p = Start-Process $exe "/ekran" -PassThru; Bekle 9000; Tus 0x77; Bekle 1500; Say "öbür bilgisayarda F8 kapalı" ([F]::Bul($p.Id, "Yeni not") -eq 0 -and !$p.HasExited); $p.Kill(); Bekle 500
[IO.File]::WriteAllLines("$k\not-kart.txt", [string[]]@("kisayol=119"))
$p = Start-Process $exe "/ekran" -PassThru; Bekle 14000; "pencereler: " + [F]::Hepsi($p.Id)
Say "ekran çalışıyor" (!$p.HasExited)
Tus 0x77; Bekle 1500; $h = [F]::Bul($p.Id, "Yeni not"); Say "F8 başka programdayken not açtı" ($h -ne 0); Say "not önde" ([F]::GetForegroundWindow() -eq $h)
if ($h -ne 0) { Resim $h "bos" }
[Windows.Forms.SendKeys]::SendWait("Servis {(}deneme{)}{ENTER}0532 000 00 11{ENTER}TR00 0000 0000 0000 0000 0000 01{ENTER}wifi şifre: ab12"); Bekle 1500; Say "yazarken kaydedildi" ((Notlar).Count -eq 1)
if ($h -ne 0) { Resim $h "dolu" }
Tus 0x1B; Bekle 1200; Say "Esc kapattı" ([F]::Bul($p.Id, "Yeni not") -eq 0)
Tus 0x77; Bekle 1000; Tus 0x1B; Bekle 800; Say "boş not kaydedilmedi" ((Notlar).Count -eq 1)
Bekle 11000; $n = [F]::Bul($p.Id, "Not kartı"); "pencereler: " + [F]::Hepsi($p.Id); Say "not kartı açıldı" ($n -ne 0)
$y = [F]::Bul($p.Id, "Yapılacaklar"); if ($y -eq 0) { $y = [F]::Bul($p.Id, "Yapılacaklar kartı") }; Say "yapılacaklar kartı açık" ($y -ne 0)
$np.Kill(); Bekle 800; $np = Start-Process notepad -PassThru -WindowStyle Maximized; Bekle 2500
Say "programın altında kaldılar" (!(Ustte $n) -and !(Ustte $y))
$kabuk = New-Object -ComObject Shell.Application; $kabuk.ToggleDesktop(); Bekle 2500; Say "Masaüstünü göster: ikisi de görünüyor (not $(Ustte $n), iş $(Ustte $y))" ((Ustte $n) -and (Ustte $y))
$a = Yer $n; $b = Yer $y; Say "üst üste değiller ($($a.L)-$($a.Ri), $($b.L)-$($b.Ri))" ($a.Ri - 20 -le $b.L + 20)
if ($n -ne 0) { Resim $n "kart" }
$kabuk.ToggleDesktop(); Bekle 2500; Say "program geri gelince altta" (!(Ustte $n) -and !(Ustte $y))
$kabuk.ToggleDesktop(); Bekle 2500
# Karttaki nota tıklama: panel açılır; dışına tıklayınca kaydedip kapanır
Tik ($a.L + 90) ($a.T + 78); $h = [F]::Bul($p.Id, "Notlar"); Say "nota tıklayınca panel açıldı" ($h -ne 0); Say "panel önde" ([F]::GetForegroundWindow() -eq $h)
[Windows.Forms.SendKeys]::SendWait("^{END}{ENTER}eklenen"); Bekle 200; Tik 60 500; Bekle 800
Say "dışına tıklayınca kapandı" ([F]::Bul($p.Id, "Notlar") -eq 0); $b64 = (Notlar) -join "`n"; Say "eklenen yazı kaydedildi" ($b64 -match "eklenen" -or $b64 -match [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("eklenen")).Substring(0, 6)); (Notlar)[0]
# Kilitli dosya: yazı eskiye dönmez, kilit kalkınca kendiliğinden kaydedilir
$d = (Get-ChildItem "$k\notlar\*.not")[0].FullName; Tus 0x77; Bekle 900; [Windows.Forms.SendKeys]::SendWait("kilit"); Bekle 1300; $y2 = (Get-ChildItem "$k\notlar\*.not" | Where-Object { $_.FullName -ne $d })[0].FullName
$kl = [IO.File]::Open($y2, "Open", "ReadWrite", "None"); [Windows.Forms.SendKeys]::SendWait(" sonrasi"); Bekle 2500; $kl.Close(); Bekle 3500; Say "kilit kalkınca kaydedildi" ((Get-Content $y2 -Raw -Encoding UTF8) -match "kilit sonrasi"); Say "fazladan not çıkmadı" ((Notlar).Count -eq 2); Tus 0x1B; Bekle 800; Remove-Item "$y2*"; Bekle 500
# Notlar penceresi
$q = Start-Process $exe "/notlar" -PassThru; Bekle 4000; $q.Refresh(); Say "Notlar penceresi: $($q.MainWindowTitle)" ($q.MainWindowHandle -ne 0); if ($q.MainWindowHandle -ne 0) { Resim $q.MainWindowHandle "pencere" }
$q2 = Start-Process $exe "/notlar /yeni" -PassThru; Bekle 3000; Say "ikinci açılış aynı pencereye gitti" ($q2.HasExited -and !$q.HasExited)
[Windows.Forms.SendKeys]::SendWait("Pencereden not"); Bekle 1500; Say "pencereden yazıldı" ((Notlar).Count -eq 2)
# Ani kapanma: süreç öldürülür, yazı kalır
[Windows.Forms.SendKeys]::SendWait(" devam"); Bekle 900; $q.Kill(); Bekle 500; Say "ani kapanmada yazı duruyor" ((Notlar).Count -eq 2)
$c = $p.TotalProcessorTime; Bekle 30000; $p.Refresh(); "boşta 30 saniyede işlemci: {0:0} ms" -f ($p.TotalProcessorTime - $c).TotalMilliseconds
Get-ChildItem $k -Recurse -File | Select-Object -Expand FullName
if (!$p.HasExited) { $p.Kill() }; if (!$np.HasExited) { $np.Kill() }
"$($script:hata) hata"; exit $script:hata
