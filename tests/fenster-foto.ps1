# Startet AutoMute mit Wegwerf-Datenordner, fotografiert die Fenster des Prozesses (PrintWindow) und beendet ihn wieder.
#   pwsh -File fenster-foto.ps1 -Seite Regeln -Ziel D:\...\bild.png [-Daten <ordner>] [-Exe <pfad>] [-Beispiel] [-Sprache de|en]
# -Beispiel: erfundene Geräte und Regeln (AutoMute.exe --beispiel), so entstehen die Bilder in docs\.
param(
    [string]$Seite = 'Regeln',
    [Parameter(Mandatory)][string]$Ziel,
    [string]$Daten = "$env:TEMP\automute-gui-test",
    [string]$Exe = "$PSScriptRoot\..\bin\Release\net8.0-windows\AutoMute.exe",
    [int]$Warten = 3500,
    [switch]$Beispiel,
    [ValidateSet('auto', 'de', 'en')][string]$Sprache = 'auto'
)
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System; using System.Runtime.InteropServices; using System.Collections.Generic;
public static class Foto {
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint f);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  public struct RECT { public int L, T, R, B; }
  public static List<IntPtr> Fenster(uint pid) {
    var l = new List<IntPtr>();
    EnumWindows((h, x) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid && IsWindowVisible(h)) { RECT r; GetWindowRect(h, out r); if (r.R - r.L > 200) l.Add(h); } return true; }, IntPtr.Zero);
    return l;
  }
}
'@
if ($Beispiel) { $env:AUTOMUTE_DATEN = $null; $modus = '--beispiel' }
else { New-Item -ItemType Directory -Force $Daten | Out-Null; $env:AUTOMUTE_DATEN = $Daten; $modus = '--einstellungen' }
$p = Start-Process -FilePath (Resolve-Path $Exe) -ArgumentList $modus, $Seite, '--sprache', $Sprache -PassThru
Start-Sleep -Milliseconds $Warten
$i = 0
foreach ($h in [Foto]::Fenster($p.Id)) {
    $r = New-Object Foto+RECT; [Foto]::GetWindowRect($h, [ref]$r) | Out-Null
    $bmp = New-Object Drawing.Bitmap ($r.R - $r.L), ($r.B - $r.T)
    $g = [Drawing.Graphics]::FromImage($bmp); $hdc = $g.GetHdc()
    [Foto]::PrintWindow($h, $hdc, 2) | Out-Null
    $g.ReleaseHdc($hdc); $g.Dispose()
    $datei = if ($i -eq 0) { $Ziel } else { $Ziel -replace '\.png$', "-$i.png" }
    $bmp.Save($datei, [Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    "Foto: $datei ($($r.R - $r.L)x$($r.B - $r.T))"
    $i++
}
Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
