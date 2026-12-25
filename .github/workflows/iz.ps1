# Kart yokken kabuk aynı sırada nasıl davranıyor
Add-Type -TypeDefinition 'using System; using System.Runtime.InteropServices; public static class V { [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n); public static string On() { var s = new System.Text.StringBuilder(99); GetClassName(GetForegroundWindow(), s, 99); return s.ToString(); } }'
$k = New-Object -ComObject Shell.Application
function Iz($ad) { $o = ""; $r = @(); 1..25 | % { Start-Sleep -Milliseconds 100; $x = [V]::On(); if ($x -ne $o) { $r += "$($_)00ms $x"; $o = $x } }; "KARTSIZ ${ad}: " + ($r -join " > ") }
$k.ToggleDesktop(); Iz "ilk"
Start-Process notepad -WindowStyle Maximized; Iz "program"
1..4 | % { $k.ToggleDesktop(); Iz "goster $_" }
Get-Process notepad | Stop-Process -Force
