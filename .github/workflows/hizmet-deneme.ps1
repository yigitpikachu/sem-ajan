$ErrorActionPreference = "Stop"; [Console]::OutputEncoding = [Text.Encoding]::UTF8
$asm = [Reflection.Assembly]::LoadFrom((Resolve-Path "src\Sem\bin\Release\net48\Sem.exe").Path)
$i = [Reflection.BindingFlags]"Instance,NonPublic,Public"; $t = $asm.GetType("Sem.Ajan.AjanServis"); $M = $asm.GetType("Sem.Ortak.Mesaj")
function Yeni { [Activator]::CreateInstance($t) }
$s = Yeni; $hata = 0
function Say($ad, $d) { if (!$d) { $script:hata++ }; $(if ($d) { "TAMAM " } else { "HATA  " }) + $ad }
function Gonder($satirlar, $damga, $onay) { $m = [Activator]::CreateInstance($M, @("IS_KART")); $m.Alan["damga"] = $damga; $m.Alan["onay"] = $onay; $m.Veri = [Text.Encoding]::UTF8.GetBytes($satirlar -join "`n"); $t.GetMethod("IsKart", $i).Invoke($s, @($m)) | Out-Null }
function Durum { $m = [Activator]::CreateInstance($M); $t.GetMethod("IsKartDurum", $i).Invoke($s, @($m)) | Out-Null; $m.Alan }
$f = "$env:ProgramData\Sem\ortak\isler.txt"; $l = @("a`tŞubat işi`t2026-12-20`taylik`t3`t`t", "b`tTek`t2027-03-01`ttek`t3`t`t")
Gonder $l "P:1" ""; Say "liste yazıldı" ((Get-Content $f -Encoding UTF8).Count -eq 3 -and (Durum)["is_kart"] -eq "P:1")
$y = $t.GetMethod("IsYapildi", $i); $y.Invoke($s, @("a", "2026-12-20")) | Out-Null; $y.Invoke($s, @("a", "2026-12-20")) | Out-Null; $y.Invoke($s, @("yok", "2026-12-20")) | Out-Null
Say "işaret bir kez bekliyor: $((Durum)['is_yapilan'])" ((Durum)["is_yapilan"] -eq "a|2026-12-20")
$s = Yeni; Say "hizmet yeniden başlayınca işaret duruyor" ((Durum)["is_yapilan"] -eq "a|2026-12-20" -and (Durum)["is_kart"] -eq "P:1")
Gonder $l "P:2" ""; Say "eski liste gelince işaret korunuyor" ((Get-Content $f -Encoding UTF8 | ? { $_ -like "a`t*" }).Split("`t")[5] -ne "")
Gonder $l "P:3" "a|2026-12-20"; Say "onaylanınca siliniyor" ((Durum)["is_yapilan"] -eq "")
Gonder @() "" ""; Say "iş kalmayınca kart kalkıyor" (!(Test-Path $f) -and (Durum)["is_kart"] -eq "")
exit $hata
