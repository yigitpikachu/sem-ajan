# Masaüstü kartının gerçek Windows'ta sırasını dener: Masaüstünü göster, Win+D, explorer yeniden başlatma. Yalnız geçici klasöre yazar.
# DİKKAT: açık pencereleri küçültür ve explorer'ı yeniden başlatır; çalışılan bilgisayarda değil, deneme makinesinde çalıştırın.
#   powershell -File tools\kart-katman.ps1 -Cikti <klasör>
param([Parameter(Mandatory)][string]$Cikti)
$ErrorActionPreference = "Stop"; [Console]::OutputEncoding = [Text.Encoding]::UTF8
New-Item -ItemType Directory -Force $Cikti | Out-Null; $Cikti = (Resolve-Path $Cikti).Path
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices;
public static class W {
  [StructLayout(LayoutKind.Sequential)] public struct P { public int X, Y; }
  [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(P p);
  [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint f);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int cx, int cy, uint f);
  [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte sc, uint f, UIntPtr e);
  public static IntPtr Ust(int x, int y) { return GetAncestor(WindowFromPoint(new P { X = x, Y = y }), 2); }
  public static string Sinif(IntPtr h) { var s = new System.Text.StringBuilder(99); GetClassName(h, s, 99); return s.ToString(); }
}
"@
$veri = Join-Path $Cikti "veri"; New-Item -ItemType Directory -Force $veri | Out-Null
$asm = [Reflection.Assembly]::LoadFrom((Resolve-Path (Join-Path (Split-Path $PSScriptRoot) "src\Sem\bin\Release\net48\Sem.exe")).Path)
$st = [Reflection.BindingFlags]"Static,NonPublic,Public"
$depo = $asm.GetType("Sem.Yonetici.IslerDeposu"); $depo.GetField("Klasor", $st).SetValue($null, $veri); $depo.GetField("UzakKlasor", $st).SetValue($null, $veri + "\yok")
$b = Get-Date
[IO.File]::WriteAllLines("$veri\isler.txt", [string[]]@("# yapilacaklar", ("1`tSGK bildirgesi`t{0:yyyy-MM-dd}`taylik`t3`t" -f $b), ("2`tServis muayenesi`t{0:yyyy-MM-dd}`tyillik`t3`t" -f $b.AddDays(40))))
[IO.File]::WriteAllLines("$veri\isler-kart.txt", [string[]]@("acik=1"))
$script:ekle = 0; $script:giden = ""; $tur = $asm.GetType("Sem.Ajan.IsKarti")
$kart = [Activator]::CreateInstance($tur, [object[]]@([Action]{ $script:ekle++ }, [Func[string,DateTime,bool]]{ param($i, $g) $script:giden += $i; $true })); $tur.GetMethod("Ac").Invoke($kart, @()) | Out-Null
function Bekle([int]$ms) { $s = (Get-Date).AddMilliseconds($ms); while ((Get-Date) -lt $s) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 10 } }
$script:hata = 0; $script:no = 0
function Bak([string]$ad, [bool]$gorunmeli) {
  $script:no++; $o = $kart.Left + [int]($kart.Width / 2); $y = $kart.Top + [int]($kart.Height / 2)
  $u = [W]::Ust($o, $y); $var = $u -eq $kart.Handle
  $on = [W]::GetForegroundWindow(); $ht = ([W]::GetWindowLong($kart.Handle, -20) -band 8) -ne 0
  if ($var -ne $gorunmeli) { $script:hata++ }
  "{0} {1}: kart {2} (üstte: {3}, önde: {4}, hep üstte: {5})" -f $(if ($var -eq $gorunmeli) { "TAMAM" } else { "HATA " }), $ad, $(if ($var) { "görünüyor" } else { "görünmüyor" }), [W]::Sinif($u), [W]::Sinif($on), $ht
  $s = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $r = New-Object Drawing.Bitmap $s.Width, $s.Height
  try { $g = [Drawing.Graphics]::FromImage($r); $g.CopyFromScreen(0, 0, 0, 0, $r.Size); $g.Dispose(); $r.Save("$Cikti\$($script:no).png") } catch { "  (ekran resmi alınamadı)" } finally { $r.Dispose() }
}
function WinD { foreach ($t in @(@(0x5B, 0), @(0x44, 0), @(0x44, 2), @(0x5B, 2))) { [W]::keybd_event($t[0], 0, $t[1], [UIntPtr]::Zero) } }
$kabuk = New-Object -ComObject Shell.Application
"Windows " + [Environment]::OSVersion.Version + ", explorer: " + @(Get-Process explorer -ErrorAction SilentlyContinue).Count
$kabuk.ToggleDesktop(); Bekle 2500; Bak "masaüstü boş" $true
$np = Start-Process notepad -PassThru -WindowStyle Maximized; Bekle 3000; Bak "program açık" $false
$kabuk.ToggleDesktop(); Bekle 2500; Bak "Masaüstünü göster" $true
$kabuk.ToggleDesktop(); Bekle 2500; Bak "program geri geldi" $false
WinD; Bekle 2500; Bak "Win+D" $true
WinD; Bekle 2500; Bak "Win+D ile geri" $false
$kabuk.ToggleDesktop(); Bekle 1500; $np2 = Start-Process notepad -PassThru -WindowStyle Maximized; Bekle 3000; Bak "masaüstündeyken yeni program" $false
$kabuk.ToggleDesktop(); Bekle 2500; Bak "yeniden Masaüstünü göster" $true
Get-Process explorer | Stop-Process -Force; Bekle 4000; if (!(Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer }; Bekle 10000
Get-Process notepad -ErrorAction SilentlyContinue | Stop-Process -Force; Bekle 1000
$tur.GetMethod("Denetle").Invoke($kart, @()) | Out-Null; Bekle 1500; Bak "explorer yeniden başladı" $true
$np3 = Start-Process notepad -PassThru -WindowStyle Maximized; Bekle 3000; Bak "sonra program açık" $false
$kabuk = New-Object -ComObject Shell.Application; $kabuk.ToggleDesktop(); Bekle 2500; Bak "sonra Masaüstünü göster" $true
$cpu = (Get-Process -Id $PID).TotalProcessorTime; 1..6 | ForEach-Object { $tur.GetMethod("Denetle").Invoke($kart, @()) | Out-Null }; "6 denetim (1 dakikalık iş): {0:0} ms işlemci" -f ((Get-Process -Id $PID).TotalProcessorTime - $cpu).TotalMilliseconds
Get-Process notepad -ErrorAction SilentlyContinue | Stop-Process -Force
Bekle 800
# Genişletme ve "yapıldı": 5 saniye "Geri al" süresi, sonra listeye yazılır
$bolge = $asm.GetType("Sem.Ajan.KartBolge"); $tikla = $tur.GetMethod("Tikla", [Reflection.BindingFlags]"Instance,NonPublic")
function Tikla([string]$b, [string]$id) { $t = $tikla.GetParameters()[0].ParameterType; $tikla.Invoke($kart, @([Activator]::CreateInstance($t, @([Enum]::Parse($bolge, $b), $id)))) | Out-Null }
function Yapildi { (Get-Content "$veri\isler.txt" -Encoding UTF8 | Where-Object { $_ -like "1`t*" }).Split("`t")[5] -ne "" }
function Say([string]$ad, [bool]$dogru) { if (!$dogru) { $script:hata++ }; $(if ($dogru) { "TAMAM " } else { "HATA  " }) + $ad }
$h = $kart.Height; Tikla "Ac" ""; Bekle 600; Say "genişledi ($h -> $($kart.Height))" ($kart.Height -gt $h); Bak "geniş kart" $true
Tikla "Isaret" "1"; Bekle 1500; Say "geri al süresinde yazılmadı" (!(Yapildi)); Bak "işaretli" $true
Tikla "GeriAl" "1"; Bekle 5500; Say "geri alındı" (!(Yapildi))
Tikla "Isaret" "1"; Bekle 6200; Say "yapıldı listeye yazıldı" (Yapildi); Bak "yapıldıktan sonra" $true
# Yönetimin gönderdiği iş, kendi işlerinin yanında
New-Item -ItemType Directory -Force "$veri\yok" | Out-Null; [IO.File]::WriteAllLines("$veri\yok\isler.txt", [string[]]@("# P:1", ("u`tGönderilen iş`t{0:yyyy-MM-dd}`ttek`t3`t`t" -f $b.AddDays(2))))
$tur.GetMethod("Denetle").Invoke($kart, @()) | Out-Null; Bekle 1000; Bak "gönderilen iş" $true; Say "gönderilen iş varken kapatılamaz" (!($tur.GetField("veri", [Reflection.BindingFlags]"Instance,NonPublic").GetValue($kart).Kapanir))
$once = [IO.File]::ReadAllText("$veri\isler.txt"); Tikla "Isaret" "u"; Bekle 6200; Say "gönderilen iş hizmete bildirildi: $($script:giden)" ($script:giden -eq "u"); Say "kendi listesine dokunulmadı" ([IO.File]::ReadAllText("$veri\isler.txt") -eq $once)
# Liste başka programda kilitliyken işaret kaybolmaz, kilit kalkınca yazılır
[IO.File]::WriteAllLines("$veri\isler.txt", [string[]]@("# yapilacaklar", ("1`tSGK bildirgesi`t{0:yyyy-MM-dd}`taylik`t3`t" -f $b))); $tur.GetMethod("Denetle").Invoke($kart, @()) | Out-Null
$kilit = [IO.File]::Open("$veri\isler.txt", "Open", "Read", "None"); Tikla "Isaret" "1"; Bekle 6500; $isaretli = $tur.GetField("hal", [Reflection.BindingFlags]"Instance,NonPublic").GetValue($kart); $isaretli = $isaretli.GetType().GetField("Isaretli", [Reflection.BindingFlags]"Instance,NonPublic,Public").GetValue($isaretli).Contains("1"); $kilit.Dispose()
Say "kilitliyken işaret duruyor, yazılmadı" ($isaretli -and !(Yapildi)); Bekle 11000; Say "kilit kalkınca yazıldı" (Yapildi)
Tikla "Ekle" ""; Say "artı düğmesi" ($script:ekle -eq 1)
$kart.Close()
if ($script:hata) { "$($script:hata) HATA"; exit 1 } else { "Hepsi tamam" }
