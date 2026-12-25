param([string]$tur, [string]$cikti = "$env:TEMP\kart-iz")
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices;
public static class V {
  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int cx, int cy, uint f);
  [DllImport("user32.dll")] static extern IntPtr GetTopWindow(IntPtr h); [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint c); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
  static string S(IntPtr h) { var s = new System.Text.StringBuilder(99); GetClassName(h, s, 99); var x = s.ToString(); return x.StartsWith("WindowsForms") ? "FORM" : x; }
  public static string On() { return S(GetForegroundWindow()); }
  public static string Sira() { var r = ""; for (var h = GetTopWindow(IntPtr.Zero); h != IntPtr.Zero; h = GetWindow(h, 2)) { var s = S(h); if (IsWindowVisible(h) && (s == "FORM" || s == "Notepad" || s == "Progman" || s == "WorkerW")) r += s + (IsIconic(h) ? "(kucuk)" : "") + " "; } return r; }
}
"@
$k = New-Object -ComObject Shell.Application
$kart = $null
if ($tur -like "*kart*") {
  New-Item -ItemType Directory -Force $cikti | Out-Null
  $asm = [Reflection.Assembly]::LoadFrom((Resolve-Path "src\Sem\bin\Release\net48\Sem.exe").Path); $st = [Reflection.BindingFlags]"Static,NonPublic,Public"
  $d = $asm.GetType("Sem.Yonetici.IslerDeposu"); $d.GetField("Klasor", $st).SetValue($null, $cikti); $d.GetField("UzakKlasor", $st).SetValue($null, "$cikti\yok")
  $t = $asm.GetType("Sem.Ajan.IsKarti"); $kart = [Activator]::CreateInstance($t, [object[]]@($false, $null)); $t.GetMethod("Ac").Invoke($kart, @()) | Out-Null
}
if ($tur -like "*eski*") { $e = New-Object Windows.Forms.Form -Property @{ FormBorderStyle = "None"; ShowInTaskbar = $false; StartPosition = "Manual"; Location = "60,60"; Size = "200,120" }; $e.Show(); [V]::SetWindowPos($e.Handle, [IntPtr]1, 0, 0, 0, 0, 0x13) | Out-Null }
function Iz($ad) { $o = ""; $r = @(); $b = Get-Date; while (((Get-Date) - $b).TotalMilliseconds -lt 2000) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 5; $x = [V]::On() + " [" + [V]::Sira() + "]"; if ($x -ne $o) { $r += "$([int]((Get-Date)-$b).TotalMilliseconds) $x"; $o = $x } }; "IZ $tur ${ad}: " + ($r -join " > ") }
Iz "bas"; $k.ToggleDesktop(); Iz "ilk"
Start-Process notepad -WindowStyle Maximized; Iz "program"
1..3 | % { $k.ToggleDesktop(); Iz "goster $_" }
Get-Process notepad | Stop-Process -Force; Start-Sleep 1
