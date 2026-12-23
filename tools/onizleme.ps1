# Önizleme sahnelerini paralel çeker ve yalıtımı izler (dış bağlantı, Sem veri klasörlerinde değişiklik).
#   powershell -File tools\onizleme.ps1 -Cikti <klasör> [-Olcek 1.25] [-Filtre 01,02] [-Parca 4]
param([Parameter(Mandatory)][string]$Cikti, [string]$Olcek = "1", [string]$Filtre = "", [int]$Parca = 4)
$ErrorActionPreference = "Stop"
$kok = Split-Path $PSScriptRoot
$kaynak = Join-Path $kok "src\Sem\bin\Release\net48\Sem.exe"
New-Item -ItemType Directory -Force $Cikti | Out-Null
$Cikti = (Resolve-Path $Cikti).Path
$exe = Join-Path $env:TEMP ("SemOnizleme-" + [guid]::NewGuid().ToString("N").Substring(0, 8) + ".exe")
Copy-Item $kaynak $exe
$env:SEM_ONIZLEME = "1"; $env:SEM_ONIZLEME_OLCEK = $Olcek
$veri = @("$env:LOCALAPPDATA\Sem", "$env:ProgramData\Sem")
function Damga { $veri | ForEach-Object { Get-ChildItem $_ -Recurse -File -ErrorAction SilentlyContinue } | ForEach-Object { $_.FullName + "|" + $_.LastWriteTimeUtc.Ticks } }
$once = @(Damga)
# Sahne adları koddan gelir: /onizleme --liste
$adlar = @(& { $p = Start-Process $exe -ArgumentList "/onizleme","--liste" -PassThru -Wait -WindowStyle Hidden -RedirectStandardOutput "$Cikti\liste.txt"; Get-Content "$Cikti\liste.txt" -Encoding UTF8 })
if ($Filtre) { $adlar = @($adlar | Where-Object { $a = $_; @($Filtre.Split(",") | Where-Object { $a -like "*$_*" }).Count }) }
$is = @()
for ($i = 0; $i -lt $Parca; $i++) {
  $pay = @(for ($j = $i; $j -lt $adlar.Count; $j += $Parca) { "=" + $adlar[$j] })
  if (!$pay.Count) { continue }
  $gecici = Join-Path $Cikti "_p$i"; New-Item -ItemType Directory -Force $gecici | Out-Null
  $is += [pscustomobject]@{ S = (Start-Process $exe -ArgumentList "/onizleme", "`"$gecici`"", "`"$($pay -join ',')`"" -PassThru -WindowStyle Hidden -RedirectStandardOutput "$Cikti\cikti$i.txt"); K = $gecici }
}
$bag = @{}; $son = (Get-Date).AddSeconds(150)
while (@($is | Where-Object { !$_.S.HasExited }).Count -and (Get-Date) -lt $son) {
  foreach ($x in $is) { Get-NetTCPConnection -OwningProcess $x.S.Id -ErrorAction SilentlyContinue | ForEach-Object { $bag["tcp " + $_.RemoteAddress + ":" + $_.RemotePort] = 1 }; Get-NetUDPEndpoint -OwningProcess $x.S.Id -ErrorAction SilentlyContinue | ForEach-Object { $bag["udp " + $_.LocalPort] = 1 } }
  Start-Sleep -Milliseconds 250
}
foreach ($x in $is) { if (!$x.S.HasExited) { "ZAMAN AŞIMI: $($x.K)"; Stop-Process -Id $x.S.Id -Force }; Get-ChildItem $x.K -Filter *.png | Move-Item -Destination $Cikti -Force; Remove-Item $x.K -Recurse -Force }
$satirlar = Get-Content "$Cikti\cikti*.txt" -Encoding UTF8
"Sahne: $($adlar.Count) istendi, $(@($satirlar | Where-Object { $_ -like 'kaydedildi*' }).Count) çizildi"
$satirlar | Where-Object { $_ -match "^(HATA|KESIK)" }
"Yalıtım: " + $(if ($bag.Count) { "BAĞLANTI GÖRÜLDÜ " + ($bag.Keys -join ", ") } else { "hiç bağlantı açılmadı" }) + "; engellenen deneme: " + @($satirlar | Where-Object { $_ -like "yalıtım:*" }).Count
$sonra = @(Damga); $fark = @(Compare-Object $once $sonra | ForEach-Object { ($_.InputObject -split "\|")[0] } | Select-Object -Unique)
"Sem veri klasörlerinde değişen dosya: $($fark.Count)" + $(if ($fark.Count) { " -> " + ($fark -join "; ") })
Remove-Item $exe -Force -ErrorAction SilentlyContinue
