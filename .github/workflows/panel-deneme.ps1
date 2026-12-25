$ErrorActionPreference = "Continue"; [Console]::OutputEncoding = [Text.Encoding]::UTF8
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -TypeDefinition @"
using System; using System.Text; using System.Collections.Generic; using System.Runtime.InteropServices;
public static class F {
  delegate bool E(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumWindows(E e, IntPtr l);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int p);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  public static string Pencereler(int pid) { var a = new List<string>(); EnumWindows((h, l) => { int p; GetWindowThreadProcessId(h, out p); if (p == pid && IsWindowVisible(h)) { var s = new StringBuilder(200); GetWindowText(h, s, 200); a.Add("[" + s + "]"); } return true; }, IntPtr.Zero); return string.Join(" ", a.ToArray()); }
}
"@
$jk = [Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | ? MimeType -eq "image/jpeg"; $jq = New-Object Drawing.Imaging.EncoderParameters 1; $jq.Param[0] = New-Object Drawing.Imaging.EncoderParameter ([Drawing.Imaging.Encoder]::Quality), ([long]80)
function Yaz($b, $ad) { $m = New-Object IO.MemoryStream; $b.Save($m, $jk, $jq); "RESIM-$ad " + [Convert]::ToBase64String($m.ToArray()) }
function Ekran($ad) { $e = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $b = New-Object Drawing.Bitmap $e.Width, $e.Height; $g = [Drawing.Graphics]::FromImage($b); $g.CopyFromScreen(0, 0, 0, 0, $b.Size); Yaz $b $ad }
$k = "$env:LOCALAPPDATA\Sem"; New-Item -ItemType Directory -Force $k | Out-Null
foreach ($d in "eski", "yeni", "duzelt") { foreach ($t in "yok", "Koyu") {
  if ($t -eq "yok") { Remove-Item "$k\gorunum.txt" -ErrorAction SilentlyContinue } else { [IO.File]::WriteAllText("$k\gorunum.txt", $t) }
  $exe = (Resolve-Path "$d\src\Sem\bin\Release\net48\Sem.exe").Path; $bas = Get-Date
  $q = Start-Process $exe "/yonetim" -PassThru; $null = $q.Handle; Start-Sleep 9
  if ($q.HasExited) { "SONUC $d gorunum=$t : KAPANDI kod=$($q.ExitCode)" } else { "SONUC $d gorunum=$t : ACIK pencereler: $([F]::Pencereler($q.Id))" }
  Get-WinEvent -FilterHashtable @{ LogName = "Application"; ProviderName = ".NET Runtime"; StartTime = $bas } -ErrorAction SilentlyContinue | select -First 1 | % { "OLAY " + ($_.Message -replace "\s+", " ") }
  if ($d -ne "eski") { Ekran "$d-$t" }
  if (!$q.HasExited) { Stop-Process -Id $q.Id -Force }; Start-Sleep 1
  Get-ChildItem "$env:LOCALAPPDATA\Sem", "$env:ProgramData\Sem", "$env:APPDATA\Sem" -Filter "panel.log" -Recurse -ErrorAction SilentlyContinue | % { "LOG " + $_.FullName; Get-Content $_.FullName -Encoding UTF8 | select -Last 6 }
} }
Remove-Item "$k\gorunum.txt" -ErrorAction SilentlyContinue
"HAP"; try {
  $a = [Reflection.Assembly]::LoadFrom((Resolve-Path "yeni\src\Sem\bin\Release\net48\Sem.exe").Path); $bf = [Reflection.BindingFlags]"Instance,Static,Public,NonPublic"
  $tip = $a.GetType("Sem.Ajan.UzakBandi"); $h = $tip.GetConstructors($bf)[0]; if (!$h) { $h = $tip.GetConstructor($bf, $null, [Type[]]@(), $null) }; $f = $h.Invoke(@())
  "once " + $f.BackColor; $koyu = $a.GetType("Sem.Arayuz.RenkTakimi").GetField("Koyu").GetValue($null)
  $a.GetType("Sem.Arayuz.Gorunus").GetMethod("Cevir", $bf).Invoke($null, @($koyu, [Windows.Forms.Control[]]@($f))) | Out-Null; "sonra " + $f.BackColor
} catch { "HAP HATA " + $_.Exception }
$env:SEM_ONIZLEME = "1"; $env:SEM_ONIZLEME_TEMA = "koyu"; $exe = (Resolve-Path "yeni\src\Sem\bin\Release\net48\Sem.exe").Path
Start-Process $exe "/onizleme", "koyu", "75-,80-tepsi,80b-tepsi,86e-,93-,94-,88-,73f-" -Wait -RedirectStandardOutput koyu.txt; Get-Content koyu.txt -Encoding UTF8 | select -Last 12
Get-ChildItem koyu\*.png | % { Yaz (New-Object Drawing.Bitmap $_.FullName) $_.BaseName }
exit 0
