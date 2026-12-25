$ErrorActionPreference = "Stop"; [Console]::OutputEncoding = [Text.Encoding]::UTF8
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type 'using System; using System.Runtime.InteropServices; public static class F { [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y); [DllImport("user32.dll")] public static extern void mouse_event(uint f, int x, int y, uint d, UIntPtr e); }'
$k = "$env:LOCALAPPDATA\Sem"; $script:hata = 0; $i = [Reflection.BindingFlags]"Instance,NonPublic,Public"; $st = [Reflection.BindingFlags]"Static,NonPublic,Public"
function Say($ad, $d) { if (!$d) { $script:hata++ }; $(if ($d) { "TAMAM " } else { "HATA  " }) + $ad }
function Bekle([int]$ms) { $s = (Get-Date).AddMilliseconds($ms); while ((Get-Date) -lt $s) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 10 } }
function Cik($p) { $s = (Get-Date).AddSeconds(8); while (!$p.HasExited -and (Get-Date) -lt $s) { Bekle 100 }; $p.HasExited }
"klasör önceden var mı: $(Test-Path $k)"
$asm = [Reflection.Assembly]::LoadFrom((Resolve-Path "src\Sem\bin\Release\net48\Sem.exe").Path); $form = $asm.GetType("Sem.Yonetici.IslerForm"); $script:s = @()
$tur = $asm.GetType("Sem.Ajan.IsKarti"); $kart = [Activator]::CreateInstance($tur, [object[]]@([Action]{ $p = $form.GetMethod("Surec", $st).Invoke($null, @($true)); $p.Start() | Out-Null; $script:s += $p }, $null)); $tur.GetMethod("Ac").Invoke($kart, @()) | Out-Null; Bekle 1000
(New-Object -ComObject Shell.Application).MinimizeAll(); Bekle 1500
$hal = $tur.GetField("hal", $i).GetValue($kart); $alan = $null
foreach ($b in $hal.GetType().GetField("Bolgeler", $i).GetValue($hal)) { if ("$($b.Item2)" -eq "Ekle") { $alan = $b.Item1 } }
$pay = $asm.GetType("Sem.Ajan.IsKartiCizim").GetMember("Pay", $st)[0]; $pay = if ($pay -is [Reflection.PropertyInfo]) { $pay.GetValue($null) } else { $pay.GetValue($null) }
function Tikla { [F]::SetCursorPos($kart.Left + $pay + [int]($alan.X + $alan.Width / 2), $kart.Top + $pay + [int]($alan.Y + $alan.Height / 2)) | Out-Null; Bekle 300; [F]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero); Bekle 80; [F]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero); Bekle 5000 }
Tikla; Say "artıya tıklayınca açıldı" ($script:s.Count -eq 1); $p = $script:s[0]; $p.Refresh()
Say "pencere önde: $($p.MainWindowTitle)" ($p.MainWindowHandle -ne 0 -and [F]::GetForegroundWindow() -eq $p.MainWindowHandle)
(New-Object -ComObject Shell.Application).MinimizeAll(); Bekle 1500
Tikla; Say "ikinci tıklama yeni pencere açmıyor" ($script:s.Count -eq 2 -and $script:s[1].HasExited)
$p.Refresh(); Say "açık olan öne geliyor" ([F]::GetForegroundWindow() -eq $p.MainWindowHandle)
[Windows.Forms.SendKeys]::SendWait("Deneme"); Bekle 800; [Windows.Forms.SendKeys]::SendWait("{ENTER}"); Say "kaydedince kapandı" (Cik $p)
Say "iş yazıldı" ((Test-Path "$k\isler.txt") -and (Get-Content "$k\isler.txt" -Raw -Encoding UTF8) -match "Deneme"); Say "kart açıldı" ((Test-Path "$k\isler-kart.txt") -and (Get-Content "$k\isler-kart.txt" -Raw) -match "acik=1")
$p = $form.GetMethod("Surec", $st).Invoke($null, @($false)); $p.Start() | Out-Null; Bekle 5000; $p.Refresh(); Say "liste açıldı: $($p.MainWindowTitle)" ($p.MainWindowHandle -ne 0)
$p.CloseMainWindow() | Out-Null; Say "liste kapandı" (Cik $p); if (!$p.HasExited) { $p.Kill() }
exit $script:hata
