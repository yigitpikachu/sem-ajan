param($exe, $ne)
try {
Add-Type -AssemblyName System.Windows.Forms, System.Drawing; $fl = [Reflection.BindingFlags]"Static,Instance,Public,NonPublic"
$asm = [Reflection.Assembly]::LoadFrom($exe); [Windows.Forms.Application]::EnableVisualStyles(); [Windows.Forms.Application]::SetCompatibleTextRenderingDefault($false)
$asm.GetType("Sem.Arayuz.Gorunus").GetMethod("Baslat", $fl).Invoke($null, @($true))
if ($ne -eq "tepsi") {
  $m = [Activator]::CreateInstance($asm.GetType("Sem.Arayuz.TepsiMenusu")); $d = $asm.GetType("Sem.Ajan.Ekran").GetMethod("TepsiDoldur", $fl); $p = New-Object object[] $d.GetParameters().Count; $p[0] = $m; [void]$d.Invoke($null, $p)
  $f = New-Object Windows.Forms.Form -Property @{ ShowInTaskbar = $false; FormBorderStyle = "None"; Width = 1; Height = 1; TopMost = $true }
  $z = New-Object Windows.Forms.Timer -Property @{ Interval = 500 }; $z.Add_Tick({ $z.Stop(); $f.Activate(); $m.Show((New-Object Drawing.Point 400, 300)) }); $f.Add_Shown({ $z.Start() }); [Windows.Forms.Application]::Run($f)
} elseif ($ne -eq "bant") {
  $f = New-Object Windows.Forms.Form -Property @{ ShowInTaskbar = $false; FormBorderStyle = "None"; Width = 1; Height = 1 }
  $f.Add_Shown({ [void]$asm.GetType("Sem.Ajan.UzakBandi").GetMethod("Goster", $fl).Invoke($null, @($true)) }); [Windows.Forms.Application]::Run($f)
} else {
  if ($ne -eq "duyuru") { $mt = "Cuma günü yapılacak veli toplantısı gelecek haftaya alındı. Yeni tarih için idareyle görüşebilirsiniz."; $b = "Veli toplantısı ertelendi" }
  else { $mt = (1..12 | % { "$_. madde: Servis saatleri, veli görüşmeleri ve rapor teslimleriyle ilgili bu haftaki düzenlemeler aşağıdadır. Lütfen okuyup ekibinize de iletin." }) -join "`r`n`r`n"; $b = "Bu haftanın düzenlemeleri" }
  $c = $asm.GetType("Sem.Ajan.DuyuruForm").GetConstructors($fl) | ? { $_.GetParameters().Count -eq 3 }; [Windows.Forms.Application]::Run($c.Invoke(@($mt, $b, $null)))
} } catch { $_ | Out-String | Add-Content "$env:TEMP\yardimci.log"; $_.Exception.InnerException | Out-String | Add-Content "$env:TEMP\yardimci.log" }
