# einrichten.ps1 – baut AutoMute.exe und richtet die beiden geplanten Aufgaben für den
# angemeldeten Benutzer ein (Ordner \AutoMute\ in der Aufgabenplanung).
#
#   powershell -ExecutionPolicy Bypass -File einrichten.ps1               # bauen + einrichten
#   powershell -ExecutionPolicy Bypass -File einrichten.ps1 -NurAnzeigen  # nur bauen, XML zeigen
#   powershell -ExecutionPolicy Bypass -File einrichten.ps1 -Entfernen    # Aufgaben löschen
#
# Ziel der EXE: %LOCALAPPDATA%\AutoMute (änderbar mit -Ziel). Lehnt Windows das Anlegen der
# Ereignis-Aufgabe ab, das Skript einmal als Administrator starten.
param(
    [string]$Ziel = (Join-Path $env:LOCALAPPDATA 'AutoMute'),
    [switch]$NurAnzeigen,
    [switch]$Entfernen
)
$ErrorActionPreference = 'Stop'

if ($Entfernen) {
    foreach ($n in 'Watcher', 'Ereignis ist die Absicherung') {
        schtasks /delete /tn "AutoMute\$n" /f 2>$null | Out-Null
    }
    Write-Host "Aufgaben entfernt. Den Ordner $Ziel kannst du von Hand löschen."
    return
}

# 1. Bauen (csc.exe aus .NET Framework 4 ist in Windows enthalten)
New-Item -ItemType Directory -Force -Path $Ziel | Out-Null
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $Ziel 'AutoMute.exe'
& $csc /nologo /target:winexe /codepage:65001 "/out:$exe" (Join-Path $PSScriptRoot 'AutoMute.cs')
if ($LASTEXITCODE -ne 0) { throw "Bauen fehlgeschlagen ($LASTEXITCODE)" }
Write-Host "Gebaut: $exe"

# 2. Aufgaben-XML für den aktuellen Benutzer
$benutzer = [Security.Principal.WindowsIdentity]::GetCurrent().Name
$b = [Security.SecurityElement]::Escape($benutzer)
$e = [Security.SecurityElement]::Escape($exe)
$kopf = '<?xml version="1.0" encoding="UTF-16"?>' + "`n" + '<Task version="1.4" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">'
$principal = "<Principals><Principal id=`"Author`"><UserId>$b</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>"
function Einstellungen([string]$mehrfach) {
@"
  <Settings>
    <MultipleInstancesPolicy>$mehrfach</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
    <StartWhenAvailable>true</StartWhenAvailable>
    <Priority>4</Priority>
  </Settings>
"@
}
$watcher = @"
$kopf
  <RegistrationInfo><Description>Schaltet Lautsprecher und Mikrofon bei Sperren/Standby/Ruhezustand stumm (Hintergrundprozess).</Description></RegistrationInfo>
  <Triggers><LogonTrigger><UserId>$b</UserId></LogonTrigger></Triggers>
  $principal
$(Einstellungen 'IgnoreNew')
  <Actions Context="Author"><Exec><Command>$e</Command><Arguments>--watch</Arguments></Exec></Actions>
</Task>
"@
$abfrage = [Security.SecurityElement]::Escape("<QueryList><Query Id=`"0`" Path=`"System`"><Select Path=`"System`">*[System[Provider[@Name='Microsoft-Windows-Kernel-Power'] and (EventID=42 or EventID=506)]]</Select></Query></QueryList>")
$ereignis = @"
$kopf
  <RegistrationInfo><Description>Schaltet Lautsprecher und Mikrofon bei Sperren/Standby/Ruhezustand stumm (Absicherung per Ereignis).</Description></RegistrationInfo>
  <Triggers>
    <SessionStateChangeTrigger><StateChange>SessionLock</StateChange><UserId>$b</UserId></SessionStateChangeTrigger>
    <EventTrigger><Subscription>$abfrage</Subscription></EventTrigger>
  </Triggers>
  $principal
$(Einstellungen 'Parallel')
  <Actions Context="Author"><Exec><Command>$e</Command><Arguments>Aufgabe</Arguments></Exec></Actions>
</Task>
"@

if ($NurAnzeigen) { $watcher; ''; $ereignis; return }

# 3. Anlegen (schtasks liest die XML-Datei als UTF-16)
$tmp = Join-Path ([IO.Path]::GetTempPath()) ('automute-' + [guid]::NewGuid())
New-Item -ItemType Directory -Path $tmp | Out-Null
try {
    foreach ($a in @(@{ Name = 'Watcher'; Xml = $watcher }, @{ Name = 'Ereignis ist die Absicherung'; Xml = $ereignis })) {
        $datei = Join-Path $tmp 'aufgabe.xml'
        [IO.File]::WriteAllText($datei, $a.Xml, [Text.Encoding]::Unicode)
        schtasks /create /tn "AutoMute\$($a.Name)" /xml $datei /f
        if ($LASTEXITCODE -ne 0) { throw "Aufgabe '$($a.Name)' ließ sich nicht anlegen – als Administrator erneut versuchen." }
    }
} finally { Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue }
schtasks /run /tn 'AutoMute\Watcher' | Out-Null
Write-Host "Fertig. Test: Rechner sperren (Win+L), danach $Ziel\automute.log ansehen."
