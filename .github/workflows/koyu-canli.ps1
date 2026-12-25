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
  public static Bitmap EnKare; public static string EnAd;
  public static string Acilis(int pid, int ms) { var s = Stopwatch.StartNew(); EnAd = ""; double en = 0; long sure = 0; long enMs = 0, ilk = -1; int kare = 0; while (s.ElapsedMilliseconds < ms) { var l = Pencereler(pid); if (l.Count == 0) continue; if (ilk < 0) ilk = s.ElapsedMilliseconds; foreach (var h in l) { R r; GetWindowRect(h, out r); if (r.L < 0 || r.T < 0) continue; using (var b = Al(r.L, r.T, r.Ri - r.L, r.B - r.T)) { double o = Parlak(b, 190); kare++; if (o > en) { en = o; if (o > 20) { if (EnKare != null) EnKare.Dispose(); EnKare = (Bitmap)b.Clone(); EnAd = Ad(h) + " " + b.Size; } if (o > 20) sure = s.ElapsedMilliseconds; enMs = s.ElapsedMilliseconds - ilk; } } } } return string.Format("{0} kare, en parlak an %{1:0.0} ({2} ms) {3}", kare, en, enMs, EnAd); }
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
Start-Sleep 1
$ark = New-Object Windows.Forms.Form -Property @{ FormBorderStyle = "None"; WindowState = "Maximized"; BackColor = "SteelBlue"; ShowInTaskbar = $false }
$bz = New-Object Windows.Forms.Label -Property @{ BackColor = "White"; Left = 60; Top = 60; Width = 560; Height = 420; Font = (New-Object Drawing.Font "Segoe UI", 22); Text = "Arkada kalan belge yazısı" }; $ark.Controls.Add($bz); $ark.Show(); Bekle 800
$yrd = (Resolve-Path ".github\workflows\koyu-yardimci.ps1").Path; $ps = "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe"
function Yardimci($ne) { Start-Process $ps "-NoProfile -Sta -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$yrd`" `"$exe`" $ne" -PassThru }
$ark.Close()
# Panel: once kurulu degilken ne goruluyor
[IO.File]::WriteAllText("$k\gorunum.txt", "Koyu")
$q = Start-Process $exe "/yonetim" -PassThru; Bekle 6000; "kurulu degilken: cikti=" + $q.HasExited + " pencereler " + (([F]::Pencereler($q.Id) | % { [F]::Ad($_) }) -join " "); if ($q.HasExited) { "cikis kodu " + $q.ExitCode }; Get-WinEvent -FilterHashtable @{ LogName = "Application"; StartTime = (Get-Date).AddMinutes(-1) } -ErrorAction SilentlyContinue | select -First 6 | % { "--- " + $_.ProviderName; $_.Message }; Get-ChildItem "$env:APPDATA\Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar" -ErrorAction SilentlyContinue | % Name; Get-ChildItem $k | % Name; Resim "panel-kurulu-degil"; if (!$q.HasExited) { $q.Kill() }; Bekle 500
Get-Content "$k\panel.log" -Encoding UTF8 -ErrorAction SilentlyContinue | select -Last 12
# Yalniz bu gecici makinede uydurma sifre ve bilgisayar listesi
$asm = [Reflection.Assembly]::LoadFrom($exe); $a = $asm.GetType("Sem.Ortak.Sifreleme").GetMethod("AnahtarUret").Invoke($null, @("deneme1234"))
New-Item -ItemType Directory -Force "$env:ProgramData\Sem" | Out-Null; [IO.File]::WriteAllText("$env:ProgramData\Sem\ajan.ini", "anahtar=" + [Convert]::ToBase64String($a) + "`r`nyonetici=1`r`n")
$dk = $asm.GetType("Sem.Yonetici.Depo").GetProperty("Klasor").GetValue($null); $tab = "`t"
[IO.File]::WriteAllLines("$dk\bilgisayarlar.txt", [string[]]@("PC-1${tab}10.255.0.1${tab}${tab}Öğretmen odası${tab}${tab}", "PC-2${tab}10.255.0.2${tab}${tab}İdare${tab}${tab}", "PC-3${tab}10.255.0.3${tab}${tab}Fizyoterapi${tab}${tab}"))
foreach ($t in "Koyu", "Acik") {
  [IO.File]::WriteAllText("$k\gorunum.txt", $t)
  $q = Start-Process $exe "/yonetim" -PassThru; Bekle 5000; $h = [F]::Pencereler($q.Id) | select -First 1
  if (!$h) { Say "giris penceresi yok $t" $false; Resim "panel-yok-$t"; if (!$q.HasExited) { $q.Kill() }; continue }
  [F]::SetForegroundWindow($h) | Out-Null; Bekle 1500; Resim "giris-$t"; [Windows.Forms.SendKeys]::SendWait("deneme1234{ENTER}")
  $s = [F]::Acilis($q.Id, 6000); "panel acilis ${t}: $s"; $h = [F]::Pencereler($q.Id) | ? { $r = Yer $_; $r.Ri - $r.L -gt 700 } | select -First 1
  if (!$h) { Say "panel yok $t" $false; Resim "panel-yok-$t"; Get-Content "$k\panel.log" -Encoding UTF8 | select -Last 12; if (!$q.HasExited) { $q.Kill() }; continue }
  [F]::SetForegroundWindow($h) | Out-Null; Bekle 6000; Resim "panel-$t"; "parlak panel $t %{0:0.0}" -f (Oran $h)
  foreach ($m in "Duyurular", "Sem Paylaş", "Yapılacaklar", "Notlar", "Raporlar", "Polis Vakfı", "Evde Destek", "Sağlık", "Yazıcı", "İnternet ve ağ", "Sorunlar", "Lisanslar", "Etkinlik", "Güncellemeler", "Ayarlar") {
    if ($t -eq "Acik" -and $m -ne "Sağlık") { continue }
    $b = Bul $h $m; if (!$b) { Say "menü yok: $m" $false; continue }
    Tik ([int]($b.X + 30)) ([int]($b.Y + $b.Height / 2)) $false; $s = [F]::Acilis($q.Id, 1500); "acilirken ${m}: $s"; "parlak $m %{0:0.0}" -f (Oran $h); Resim ("sayfa-" + $m.Replace(" ", "_") + "-$t")
    foreach ($x in [F]::Pencereler($q.Id)) { if ($x -ne $h) { [F]::PostMessage($x, 0x10, 0, 0) | Out-Null; Bekle 600 } }
  }
  if ($t -eq "Koyu") { Sec "Acik"; "canli acik %{0:0.0}" -f (Oran $h); Resim "canli-acik"; Sec "Koyu"; "canli koyu %{0:0.0}" -f (Oran $h); Resim "canli-koyu" }
  if (!$q.HasExited) { $q.Kill() }; Bekle 800
}
[IO.File]::WriteAllText("$k\gorunum.txt", "Koyu"); $q = Start-Process $exe "/yonetim /tepsi" -PassThru; Bekle 5000; "tepside pencere: " + [F]::Pencereler($q.Id).Count; Start-Process $exe "/yonetim" | Out-Null; Bekle 3000
$h = [F]::Pencereler($q.Id) | select -First 1; if ($h) { [F]::SetForegroundWindow($h) | Out-Null; Bekle 1000; [Windows.Forms.SendKeys]::SendWait("deneme1234{ENTER}"); $s = [F]::Acilis($q.Id, 5000); "tepsiden acilis: $s"; Resim "tepsiden" } else { Say "tepsiden giris yok" $false }; if (!$q.HasExited) { $q.Kill() }
Get-Content "$k\panel.log" -Encoding UTF8 -ErrorAction SilentlyContinue | select -Last 20
# Gercek kuruluma en yakin hal: Program Files + Windows hizmeti
"--- hizmetle"
$kd = "$env:ProgramFiles\Sem"; New-Item -ItemType Directory -Force $kd | Out-Null; Copy-Item (Join-Path (Split-Path $exe) "*") $kd -Recurse -Force; $kexe = "$kd\Sem.exe"
New-Service SemAjanDeneme -BinaryPathName "`"$kexe`" /servis" -StartupType Manual | Out-Null; sc.exe start SemAjanDeneme | Out-Null; Bekle 12000
Say "hizmet calisiyor" ((Get-Service SemAjanDeneme).Status -eq "Running")
"Sem surecleri: " + ((Get-CimInstance Win32_Process -Filter "Name='Sem.exe'" | % { $_.CommandLine }) -join " || ")
if (!(Get-CimInstance Win32_Process -Filter "Name='Sem.exe'" | ? CommandLine -match "/ekran")) { "ekran elle aciliyor"; Start-Process $kexe "/ekran" | Out-Null; Bekle 5000 }
Say "/ekran acik kaldi" ([bool](Get-CimInstance Win32_Process -Filter "Name='Sem.exe'" | ? CommandLine -match "/ekran"))
foreach ($m in "raporlar", "isler", "notlar", "gelenler", "paylas") { $q = Start-Process $kexe "/$m" -PassThru; Bekle 4500; $h = if (!$q.HasExited) { [F]::Pencereler($q.Id) | select -First 1 }; Say "/$m acildi" ([bool]$h); if ($h) { [F]::SetForegroundWindow($h) | Out-Null; Bekle 300; "parlak /$m %{0:0.0}" -f (Oran $h) }; Resim "hizmetle-$m"; if (!$q.HasExited) { $q.Kill() }; Bekle 300 }
$q = Start-Process $kexe "/yonetim" -PassThru; Bekle 5000; $h = [F]::Pencereler($q.Id) | select -First 1; [F]::SetForegroundWindow($h) | Out-Null; Bekle 800; [Windows.Forms.SendKeys]::SendWait("deneme1234{ENTER}"); Bekle 16000
$h = [F]::Pencereler($q.Id) | ? { $r = Yer $_; $r.Ri - $r.L -gt 700 } | select -First 1; Say "panel hizmetle acildi" ([bool]$h); if ($h) { [F]::SetForegroundWindow($h) | Out-Null; Bekle 500; Resim "hizmetle-panel"
  foreach ($m in "Sağlık", "Yazıcı", "İnternet ve ağ") { $b = Bul $h $m; if ($b) { Tik ([int]($b.X + 30)) ([int]($b.Y + $b.Height / 2)) $false; Bekle 5000; Resim ("hizmetle-" + $m.Replace(" ", "_")) } } }; if (!$q.HasExited) { $q.Kill() }
Get-Content "$env:ProgramData\Sem\*.log" -Encoding UTF8 -ErrorAction SilentlyContinue | select -Last 15
# Uzaktan baglanti bandi acikken goruntu degisiyor
Sec "Acik"; $q = Start-Process $ps "-NoProfile -Sta -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$yrd`" `"$exe`" bant" -PassThru; Bekle 5000
foreach ($t in "Acik", "Koyu") { Sec $t; foreach ($x in [F]::Pencereler($q.Id)) { $r = Yer $x; if ($r.T -lt 60 -and ($r.B - $r.T) -lt 60) { "bant ${t}: parlak %{0:0.0} genislik {1}" -f (Oran $x), ($r.Ri - $r.L) } }; Resim "bant-$t" }; if (!$q.HasExited) { $q.Kill() }
Get-Content "$env:TEMP\yardimci.log" -ErrorAction SilentlyContinue
sc.exe stop SemAjanDeneme | Out-Null; Get-Process Sem -ErrorAction SilentlyContinue | Stop-Process -Force
"$($script:hata) hata"; exit 0
