$ErrorActionPreference = "Stop"; [Console]::OutputEncoding = [Text.Encoding]::UTF8
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type 'using System; using System.Runtime.InteropServices; public static class F { [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow(); }'
$exe = (Resolve-Path "src\Sem\bin\Release\net48\Sem.exe").Path; $k = "$env:LOCALAPPDATA\Sem"; $script:hata = 0
function Say($ad, $d) { if (!$d) { $script:hata++ }; $(if ($d) { "TAMAM " } else { "HATA  " }) + $ad }
"klasör önceden var mı: $(Test-Path $k)"
$p = Start-Process $exe "/isler /ekle" -PassThru; Start-Sleep 5; $p.Refresh()
Say "pencere açıldı: $($p.MainWindowTitle)" ($p.MainWindowHandle -ne 0)
$p2 = Start-Process $exe "/isler /ekle" -PassThru; Say "ikincisi açılmıyor" ($p2.WaitForExit(8000)); Start-Sleep 1
[F]::SetForegroundWindow($p.MainWindowHandle) | Out-Null; Start-Sleep 1; Say "öne geldi" ([F]::GetForegroundWindow() -eq $p.MainWindowHandle)
[Windows.Forms.SendKeys]::SendWait("Deneme"); Start-Sleep 1; [Windows.Forms.SendKeys]::SendWait("{ENTER}"); Say "kaydedince kapandı" ($p.WaitForExit(8000))
if (Test-Path "$k\isler.txt") { Get-Content "$k\isler.txt" -Encoding UTF8 }
Say "iş yazıldı" ((Test-Path "$k\isler.txt") -and (Get-Content "$k\isler.txt" -Raw -Encoding UTF8) -match "Deneme"); Say "kart açıldı" ((Test-Path "$k\isler-kart.txt") -and (Get-Content "$k\isler-kart.txt" -Raw) -match "acik=1")
$p = Start-Process $exe "/isler" -PassThru; Start-Sleep 5; $p.Refresh(); Say "liste açıldı: $($p.MainWindowTitle)" ($p.MainWindowHandle -ne 0)
$p.CloseMainWindow() | Out-Null; Say "liste kapandı" ($p.WaitForExit(8000)); if (!$p.HasExited) { $p.Kill() }
exit $script:hata
