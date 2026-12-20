# Prüft, ob das Mausrad eine Seite scrollt: Geräte (mit getrennten Geräten) oder Protokoll (mit 300 Testzeilen).
# Startet AutoMute, fotografiert, dreht das Mausrad über dem Inhalt, fotografiert erneut, vergleicht. Mauszeiger wird zurückgesetzt.
param([ValidateSet('GeraeteAlle','Protokoll','Regeln')][string]$Seite = 'GeraeteAlle', [int]$YProzent = 60, [string]$Exe = "$PSScriptRoot\..\bin\Release\net8.0-windows\AutoMute.exe", [string]$Ziel = "$env:TMPDIR")
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class M {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint f);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, int x, int y, int d, IntPtr e);
  public struct RECT { public int L, T, R, B; } public struct POINT { public int X, Y; }
}
'@
[M]::SetProcessDPIAware() | Out-Null
function Foto($h, $datei) {
  $r = New-Object M+RECT; [M]::GetWindowRect($h, [ref]$r) | Out-Null
  $b = New-Object Drawing.Bitmap ($r.R-$r.L), ($r.B-$r.T); $g = [Drawing.Graphics]::FromImage($b); $hdc = $g.GetHdc()
  [M]::PrintWindow($h, $hdc, 2) | Out-Null; $g.ReleaseHdc($hdc); $g.Dispose(); $b.Save($datei); $b
}
$env:AUTOMUTE_DATEN = Join-Path $Ziel 'automute-scrolltest'; New-Item -ItemType Directory -Force $env:AUTOMUTE_DATEN | Out-Null
if ($Seite -eq 'Protokoll') { 1..300 | ForEach-Object { "2026-12-20 12:00:00  Testzeile $_" } | Set-Content -Encoding UTF8 "$env:AUTOMUTE_DATEN\automute.log" }
if ($Seite -eq 'Regeln') { $r = Get-Content "$PSScriptRoot\..\tests\viele-regeln.json" -Raw -ErrorAction SilentlyContinue; if ($r) { Set-Content -Encoding UTF8 "$env:AUTOMUTE_DATEN\regeln.json" $r } }
$p = Start-Process (Resolve-Path $Exe) -ArgumentList '--einstellungen',$Seite -PassThru
Start-Sleep 4; $p.Refresh(); $h = $p.MainWindowHandle
$r = New-Object M+RECT; [M]::GetWindowRect($h, [ref]$r) | Out-Null
$vorher = Foto $h "$Ziel\scroll-$Seite-vorher.png"
$alt = New-Object M+POINT; [M]::GetCursorPos([ref]$alt) | Out-Null
[M]::SetForegroundWindow($h) | Out-Null; Start-Sleep -Milliseconds 300
[M]::SetCursorPos($r.L + [int](($r.R-$r.L)*0.6), $r.T + [int](($r.B-$r.T)*$YProzent/100)) | Out-Null; Start-Sleep -Milliseconds 200
1..6 | ForEach-Object { [M]::mouse_event(0x0800, 0, 0, -120, [IntPtr]::Zero); Start-Sleep -Milliseconds 80 }
[M]::SetCursorPos($alt.X, $alt.Y) | Out-Null
Start-Sleep -Milliseconds 800
$nachher = Foto $h "$Ziel\scroll-$Seite-nachher.png"
$diff = 0; for ($y = 100; $y -lt $vorher.Height; $y += 7) { for ($x = [int]($vorher.Width*0.3); $x -lt $vorher.Width; $x += 7) { if ($vorher.GetPixel($x,$y) -ne $nachher.GetPixel($x,$y)) { $diff++ } } }
Stop-Process -Id $p.Id -Force
Remove-Item $env:AUTOMUTE_DATEN -Recurse -Force -ErrorAction SilentlyContinue
"$Seite (Maus bei $YProzent % Höhe) - geänderte Stichproben im Inhalt: $diff  ->  $(if ($diff -gt 50) { 'SCROLLT' } else { 'SCROLLT NICHT' })"
