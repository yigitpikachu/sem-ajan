$ErrorActionPreference = "Stop"; [Console]::OutputEncoding = [Text.Encoding]::UTF8
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System; using System.Text; using System.Drawing; using System.Drawing.Imaging; using System.Collections.Generic; using System.Runtime.InteropServices; using System.Diagnostics;
public static class F {
  public struct R { public int L, T, Ri, B; }
  delegate bool E(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumWindows(E e, IntPtr l);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int p);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int b, bool c);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, int x, int y, uint d, UIntPtr e);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int RegisterWindowMessage(string s);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessageTimeout(IntPtr h, int m, IntPtr w, string l, int f, int t, out IntPtr r);
  public static List<IntPtr> Pencereler(int pid) { var a = new List<IntPtr>(); EnumWindows((h, l) => { int p; GetWindowThreadProcessId(h, out p); R r; GetWindowRect(h, out r); if (p == pid && IsWindowVisible(h) && r.Ri - r.L > 20 && r.B - r.T > 12) a.Add(h); return true; }, IntPtr.Zero); return a; }
  public static string Ad(IntPtr h) { var s = new StringBuilder(200); GetWindowText(h, s, 200); var c = new StringBuilder(200); GetClassName(h, c, 200); return "[" + s + " | " + c + "]"; }
  public static Bitmap Al(int x, int y, int w, int h) { var b = new Bitmap(w, h, PixelFormat.Format32bppRgb); using (var g = Graphics.FromImage(b)) g.CopyFromScreen(x, y, 0, 0, b.Size); return b; }
  public static double Parlak(Bitmap b, int esik) { var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb); var p = new int[b.Width * b.Height]; Marshal.Copy(d.Scan0, p, 0, p.Length); b.UnlockBits(d); int n = 0; foreach (var c in p) if (((c >> 16 & 255) * 299 + (c >> 8 & 255) * 587 + (c & 255) * 114) / 1000 > esik) n++; return 100.0 * n / p.Length; }
  // Pencere görünür görünmez kareleri ölçer: açılışta beyaz parlama var mı
  public static string Acilis(int pid, int ms) { var s = Stopwatch.StartNew(); double en = 0; long enMs = 0, ilk = -1; int kare = 0; while (s.ElapsedMilliseconds < ms) { var l = Pencereler(pid); if (l.Count == 0) continue; if (ilk < 0) ilk = s.ElapsedMilliseconds; foreach (var h in l) { R r; GetWindowRect(h, out r); if (r.L < 0 || r.T < 0) continue; using (var b = Al(r.L, r.T, r.Ri - r.L, r.B - r.T)) { double o = Parlak(b, 190); kare++; if (o > en) { en = o; enMs = s.ElapsedMilliseconds - ilk; } } } } return string.Format("{0} kare, en parlak an %{1:0.0} ({2} ms)", kare, en, enMs); }
}
"@
$k = "$env:LOCALAPPDATA\Sem"; $exe = (Resolve-Path "src\Sem\bin\Release\net48\Sem.exe").Path; $script:hata = 0
"Windows " + [Environment]::OSVersion.Version + ", ekran " + [Windows.Forms.Screen]::PrimaryScreen.Bounds
function Say($ad, $d) { if (!$d) { $script:hata++ }; $(if ($d) { "TAMAM " } else { "HATA  " }) + $ad }
function Bekle([int]$ms) { Start-Sleep -Milliseconds $ms; [Windows.Forms.Application]::DoEvents() }
function Yer($h) { $r = New-Object F+R; [F]::GetWindowRect($h, [ref]$r) | Out-Null; $r }
$jk = [Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | ? MimeType -eq "image/jpeg"; $jq = New-Object Drawing.Imaging.EncoderParameters 1; $jq.Param[0] = New-Object Drawing.Imaging.EncoderParameter ([Drawing.Imaging.Encoder]::Quality), ([long]82)
function Resim($ad) { $e = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $b = [F]::Al(0, 0, $e.Width, $e.Height); $m = New-Object IO.MemoryStream; $b.Save($m, $jk, $jq); "RESIM-$ad " + [Convert]::ToBase64String($m.ToArray()) }
function Oran($h) { $r = Yer $h; $b = [F]::Al([Math]::Max(0, $r.L), [Math]::Max(0, $r.T), $r.Ri - $r.L, $r.B - $r.T); [F]::Parlak($b, 150) }
function Tik($x, $y, $sag) { [F]::SetCursorPos($x, $y) | Out-Null; Bekle 250; $a = if ($sag) { 8, 16 } else { 2, 4 }; [F]::mouse_event($a[0], 0, 0, 0, [UIntPtr]::Zero); Bekle 60; [F]::mouse_event($a[1], 0, 0, 0, [UIntPtr]::Zero); Bekle 900 }
function Bul($h, $ad) { $e = [Windows.Automation.AutomationElement]::FromHandle($h); $c = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::NameProperty), $ad; $x = $e.FindFirst("Descendants", $c); if ($x) { $x.Current.BoundingRectangle } }
function Sec($s) { [IO.File]::WriteAllText("$k\gorunum.txt", $s); [F]::PostMessage([IntPtr]0xFFFF, [F]::RegisterWindowMessage("SemGorunumDegisti"), 0, 0) | Out-Null; Bekle 1500 }
New-Item -ItemType Directory -Force $k | Out-Null
$ark = New-Object Windows.Forms.Form -Property @{ FormBorderStyle = "None"; WindowState = "Maximized"; BackColor = "Black"; ShowInTaskbar = $false }; $ark.Show(); Bekle 800
$rk = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"; if (!(Test-Path $rk)) { New-Item $rk -Force | Out-Null }
[IO.File]::WriteAllText("$k\gorunum.txt", "Koyu"); Set-ItemProperty $rk AppsUseLightTheme 0 -Type DWord
$q = Start-Process $exe "/yonetim" -PassThru; $s = [F]::Acilis($q.Id, 6000); "panel açılış: $s"; Resim "panel"; if (!$q.HasExited) { $q.Kill() }; Bekle 500
$q = Start-Process $exe "/paylas" -PassThru; Bekle 4500; $h = [F]::Pencereler($q.Id)[0]; [F]::SetForegroundWindow($h) | Out-Null; $r = Yer $h; Tik ([int](($r.L + $r.Ri) / 2)) ($r.T + 58) $false; Bekle 3500; "pencereler: " + (([F]::Pencereler($q.Id) | % { [F]::Ad($_) }) -join " "); $d = [F]::Pencereler($q.Id) | ? { [F]::Ad($_) -match "#32770" } | select -First 1
if ($d) { $o = Oran $d; Say "dosya seçme penceresi koyu (parlak %$([int]$o))" ($o -lt 25) } else { Say "dosya seçme penceresi açılmadı" $false }; Resim "dosya-sec"; $q.Kill(); Bekle 500
$q = Start-Process $exe "/polisvakfi" -PassThru; Bekle 5000; $h = [F]::Pencereler($q.Id)[0]; [F]::SetForegroundWindow($h) | Out-Null; Resim "polisvakfi"; $b = Bul $h "Klasörü seç"
if ($b) { Tik ([int]($b.X + $b.Width / 2)) ([int]($b.Y + $b.Height / 2)) $false; Bekle 3500; $d = [F]::Pencereler($q.Id) | ? { [F]::Ad($_) -match "#32770" } | select -First 1; if ($d) { $o = Oran $d; Say "klasör seçme penceresi koyu (parlak %$([int]$o)) $([F]::Ad($d))" ($o -lt 25) } else { Say "klasör seçme penceresi açılmadı" $false }; Resim "klasor-sec" } else { Say "Klasörü seç düğmesi yok" $false }; $q.Kill(); Bekle 500
"$($script:hata) hata"; exit 0
