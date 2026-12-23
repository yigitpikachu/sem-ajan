# Davranış denetimi: sahte veriyle, ağ kapalı. Yalnız geçici klasöre yazar.
#   powershell -File tools\davranis.ps1
$kok = Split-Path $PSScriptRoot
$gecici = Join-Path $env:TEMP ("SemDavranis-" + [guid]::NewGuid().ToString("N").Substring(0, 8))
New-Item -ItemType Directory $gecici | Out-Null
$exe = Join-Path $gecici "SemDavranis.exe"; Copy-Item (Join-Path $kok "src\Sem\bin\Release\net48\Sem.exe") $exe
$env:SEM_ONIZLEME = "1"
$p = Start-Process $exe -ArgumentList "/onizleme", "--davranis", "`"$gecici\veri`"" -PassThru -WindowStyle Hidden -RedirectStandardOutput "$gecici\cikti.txt"
$null = $p.Handle
if (!$p.WaitForExit(90000)) { "ZAMAN AŞIMI"; Stop-Process -Id $p.Id -Force }
[Console]::OutputEncoding = [Text.Encoding]::UTF8
Get-Content "$gecici\cikti.txt" -Encoding UTF8
Start-Sleep -Milliseconds 300; Remove-Item $gecici -Recurse -Force -ErrorAction SilentlyContinue
exit $p.ExitCode
