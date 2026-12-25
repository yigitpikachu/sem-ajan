$ErrorActionPreference = "Stop"; [Console]::OutputEncoding = [Text.Encoding]::UTF8
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System; using System.Drawing; using System.Drawing.Imaging; using System.Runtime.InteropServices;
public static class T {
  public static int[] Px(string y, out int w, out int h) { using (var a = new Bitmap(y)) using (var b = a.Clone(new Rectangle(0, 0, a.Width, a.Height), PixelFormat.Format32bppArgb)) { w = b.Width; h = b.Height; var d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb); var p = new int[w * h]; Marshal.Copy(d.Scan0, p, 0, p.Length); b.UnlockBits(d); return p; } }
  static int L(int c) { return ((c >> 16 & 255) * 299 + (c >> 8 & 255) * 587 + (c & 255) * 114) / 1000; }
  public static int Parlak(string y, int esik) { int w, h; var p = Px(y, out w, out h); int n = 0; for (int by = 0; by + 6 <= h; by += 6) for (int bx = 0; bx + 6 <= w; bx += 6) { bool ok = true; for (int i = 0; i < 36 && ok; i++) if (L(p[(by + i / 6) * w + bx + i % 6]) <= esik) ok = false; if (ok) n++; } return n; }
  public static string Fark(string a, string b) { int w, h, w2, h2; var p = Px(a, out w, out h); var q = Px(b, out w2, out h2); if (w != w2 || h != h2) return "boyut"; int n = 0, x0 = 9999, y0 = 9999, x1 = 0, y1 = 0; for (int i = 0; i < p.Length; i++) if (p[i] != q[i]) { n++; int x = i % w, y = i / w; if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; } return n == 0 ? "" : n + " piksel " + x0 + "," + y0 + "-" + x1 + "," + y1; }
}
"@
$exe = (Resolve-Path "src\Sem\bin\Release\net48\Sem.exe").Path; $env:SEM_ONIZLEME = "1"
function Ciz($tema, $d) { $env:SEM_ONIZLEME_TEMA = $tema; Start-Process $exe "/onizleme", $d -PassThru -RedirectStandardOutput "$d.txt" }
$env:SEM_ONIZLEME_TEMA = ""; $dv = Start-Process $exe "/onizleme --davranis dv" -PassThru -RedirectStandardOutput "dv.txt"
$s = Ciz "koyu" "koyu"; $s | Wait-Process -Timeout 300; $s = Ciz "koyu-canli" "canli"; $s, $dv | Wait-Process -Timeout 300
"DAVRANIS"; Get-Content dv.txt -Encoding UTF8 | Select-String "KALDI|denetim," | % { "$_" }
"HATALAR"; Get-Content koyu.txt, canli.txt -Encoding UTF8 | Select-String "^HATA" | % { "$_".Substring(0, [Math]::Min(200, "$_".Length)) }
$l = Get-ChildItem koyu\*.png; "resim: $($l.Count)"
"CANLI FARK"; foreach ($f in $l) { $r = [T]::Fark($f.FullName, "canli\$($f.Name)"); if ($r) { "$($f.Name) $r" } }
"PARLAK"; foreach ($f in $l) { $n = [T]::Parlak($f.FullName, 105); if ($n -gt 60) { "$n $($f.Name)" } }
Add-Type -AssemblyName System.Drawing; $k = [Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | ? MimeType -eq "image/jpeg"; $q = New-Object Drawing.Imaging.EncoderParameters 1; $q.Param[0] = New-Object Drawing.Imaging.EncoderParameter ([Drawing.Imaging.Encoder]::Quality), ([long]82)
foreach ($a in "01-ana*", "93-duyuru-ekrani*", "80-tepsi*", "57-duyuru*", "74f-*", "05-bil*") { $f = (Get-ChildItem "koyu\$a.png")[0]; $b = New-Object Drawing.Bitmap $f.FullName; $m = New-Object IO.MemoryStream; $b.Save($m, $k, $q); "RESIM-$($f.BaseName) " + [Convert]::ToBase64String($m.ToArray()) }
