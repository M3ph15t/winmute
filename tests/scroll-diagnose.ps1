# Listet alle scrollbaren Bereiche (UI Automation) eines AutoMute-Testfensters mit Sichtanteil und Position.
param([string]$Seite = 'GeraeteAlle', [string]$Exe = "$PSScriptRoot\..\bin\Release\net8.0-windows\AutoMute.exe")
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$env:AUTOMUTE_DATEN = Join-Path $env:TEMP 'automute-scrolldiag'; New-Item -ItemType Directory -Force $env:AUTOMUTE_DATEN | Out-Null
$p = Start-Process (Resolve-Path $Exe) -ArgumentList '--einstellungen', $Seite -PassThru
Start-Sleep 4; $p.Refresh()
$fenster = [Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle)
$bed = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::IsScrollPatternAvailableProperty), $true
foreach ($e in $fenster.FindAll([Windows.Automation.TreeScope]::Descendants, $bed)) {
    $s = $e.GetCurrentPattern([Windows.Automation.ScrollPattern]::Pattern).Current
    $r = $e.Current.BoundingRectangle
    "{0,-22} {1,-28} senkrecht scrollbar={2,-5} sichtbar={3,6:0.0}%  Position={4,6:0.0}  Höhe={5}" -f $e.Current.ClassName, $e.Current.AutomationId, $s.VerticallyScrollable, $s.VerticalViewSize, $s.VerticalScrollPercent, [int]$r.Height
}
Stop-Process -Id $p.Id -Force
Remove-Item $env:AUTOMUTE_DATEN -Recurse -Force -ErrorAction SilentlyContinue
