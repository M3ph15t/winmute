# einrichten.ps1 – installiert AutoMute für den angemeldeten Benutzer (installs AutoMute for the current user):
#   EXE nach %LOCALAPPDATA%\AutoMute, zwei geplante Aufgaben unter \AutoMute\, Startmenü-Eintrag „AutoMute“.
#
#   powershell -ExecutionPolicy Bypass -File einrichten.ps1                     # bauen (.NET 8 SDK) + einrichten
#   powershell -ExecutionPolicy Bypass -File einrichten.ps1 -Exe .\AutoMute.exe # Release-EXE einrichten, ohne zu bauen
#   powershell -ExecutionPolicy Bypass -File einrichten.ps1 -NurAnzeigen        # nur die Aufgaben-XML zeigen
#   powershell -ExecutionPolicy Bypass -File einrichten.ps1 -Entfernen          # Aufgaben + Startmenü-Eintrag löschen
#
# Meldungen deutsch oder englisch wie Windows, sonst mit -Sprache de|en (messages follow the Windows language).
# Ein vorhandenes AutoMute (auch Version 1) wird abgelöst; Regeln und Protokoll bleiben erhalten.
# Lehnt Windows das Anlegen der Ereignis-Aufgabe ab, das Skript einmal als Administrator starten.
param(
    [string]$Exe,
    [string]$Ziel = (Join-Path $env:LOCALAPPDATA 'AutoMute'),
    [switch]$NurAnzeigen,
    [switch]$Entfernen,
    [ValidateSet('auto', 'de', 'en')][string]$Sprache = 'auto'
)
$ErrorActionPreference = 'Stop'
$zielExe = Join-Path $Ziel 'AutoMute.exe'
$verknuepfung = Join-Path ([Environment]::GetFolderPath('Programs')) 'AutoMute.lnk'

# Die deutschen Texte stehen im Skript, hier die englischen Entsprechungen. Nur einfache Anführungszeichen:
# In "..." beendet PowerShell den Text auch an typografischen Anführungszeichen.
$englisch = @{
    'Aufgaben und Startmenü-Eintrag entfernt. Den Ordner {0} (Regeln, Protokoll) kannst du von Hand löschen.' = 'Tasks and Start menu entry removed. You can delete the folder {0} (rules, log) by hand.'
    'AutoMute-Hintergrunddienst: wertet die Regeln aus (Sperren, Standby, Wechsel des Audiogeräts …).' = 'AutoMute background service: applies the rules (lock, sleep, audio device changes …).'
    'AutoMute-Absicherung: ruft beim Sperren und bei Standby/Ruhezustand „AutoMute.exe Aufgabe“ auf.' = 'AutoMute safety net: runs “AutoMute.exe Aufgabe” on lock and on sleep/hibernation.'
    'Zum Bauen fehlt das .NET 8 SDK. Alternative: AutoMute.exe aus den GitHub-Releases laden und mit -Exe angeben.' = 'Building requires the .NET 8 SDK. Alternative: download AutoMute.exe from the GitHub releases and pass it with -Exe.'
    'Bauen fehlgeschlagen ({0})' = 'Build failed ({0})'
    '{0} ist keine AutoMute-Version 2.' = '{0} is not AutoMute version 2.'
    'Installiert: {0} ({1})' = 'Installed: {0} ({1})'
    'Aufgabe {0} ließ sich nicht anlegen – als Administrator erneut versuchen.' = 'Could not create the task {0} – try again as administrator.'
    'Aufgabe: {0}' = 'Task: {0}'
    'AutoMute – Regeln fürs automatische Stummschalten' = 'AutoMute – rules for automatic muting'
    'Startmenü: AutoMute' = 'Start menu: AutoMute'
    'Dienst läuft.' = 'Service is running.'
    'Dienst läuft nicht – {0} ansehen.' = 'Service is not running – check {0}.'
    'Fertig. Regeln einstellen: Startmenü „AutoMute“. Test: Rechner sperren (Win+L), danach Seite „Protokoll“.' = 'Done. To set up rules, open “AutoMute” from the Start menu. Test: lock the PC (Win+L), then check the “Log” page.'
}
$aufEnglisch = if ($Sprache -eq 'auto') { (Get-UICulture).TwoLetterISOLanguageName -ne 'de' } else { $Sprache -eq 'en' }
function T([string]$deutsch) {
    $text = if ($aufEnglisch -and $englisch.ContainsKey($deutsch)) { $englisch[$deutsch] } else { $deutsch }
    if ($args.Count) { $text -f $args } else { $text }
}

function AutoMute-Beenden {
    # Version 2 beendet den Dienst sauber; Version 1 kennt --beenden nicht (sie würde nur stummschalten)
    if ((Test-Path $zielExe) -and (Get-Item $zielExe).VersionInfo.FileMajorPart -ge 2) {
        Start-Process $zielExe '--beenden' -Wait -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 800
    }
    foreach ($p in Get-Process AutoMute -ErrorAction SilentlyContinue) {
        if ($p.MainWindowHandle -ne 0 -and $p.CloseMainWindow() -and $p.WaitForExit(5000)) { continue }
        $p | Stop-Process -Force
    }
    Start-Sleep -Milliseconds 500
}

if ($Entfernen) {
    foreach ($n in 'Watcher', 'Ereignis ist die Absicherung') { schtasks /delete /tn "AutoMute\$n" /f 2>$null | Out-Null }
    AutoMute-Beenden
    Remove-Item $verknuepfung -ErrorAction SilentlyContinue
    Write-Host (T 'Aufgaben und Startmenü-Eintrag entfernt. Den Ordner {0} (Regeln, Protokoll) kannst du von Hand löschen.' $Ziel)
    return
}

# 1. Aufgaben-XML für den aktuellen Benutzer
$benutzer = [Security.Principal.WindowsIdentity]::GetCurrent().Name
$b = [Security.SecurityElement]::Escape($benutzer)
$e = [Security.SecurityElement]::Escape($zielExe)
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
  <RegistrationInfo><Description>$(T 'AutoMute-Hintergrunddienst: wertet die Regeln aus (Sperren, Standby, Wechsel des Audiogeräts …).')</Description></RegistrationInfo>
  <Triggers><LogonTrigger><UserId>$b</UserId></LogonTrigger></Triggers>
  $principal
$(Einstellungen 'IgnoreNew')
  <Actions Context="Author"><Exec><Command>$e</Command><Arguments>--watch</Arguments></Exec></Actions>
</Task>
"@
$abfrage = [Security.SecurityElement]::Escape("<QueryList><Query Id=`"0`" Path=`"System`"><Select Path=`"System`">*[System[Provider[@Name='Microsoft-Windows-Kernel-Power'] and (EventID=42 or EventID=506)]]</Select></Query></QueryList>")
$ereignis = @"
$kopf
  <RegistrationInfo><Description>$(T 'AutoMute-Absicherung: ruft beim Sperren und bei Standby/Ruhezustand „AutoMute.exe Aufgabe“ auf.')</Description></RegistrationInfo>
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

# 2. EXE beschaffen: vorgegeben oder bauen
if (-not $Exe) {
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        throw (T 'Zum Bauen fehlt das .NET 8 SDK. Alternative: AutoMute.exe aus den GitHub-Releases laden und mit -Exe angeben.')
    }
    & dotnet publish (Join-Path $PSScriptRoot 'AutoMute.csproj') -c Release -p:Einzeldatei=true -o (Join-Path $PSScriptRoot 'ausgabe') --nologo
    if ($LASTEXITCODE -ne 0) { throw (T 'Bauen fehlgeschlagen ({0})' $LASTEXITCODE) }
    $Exe = Join-Path $PSScriptRoot 'ausgabe\AutoMute.exe'
}
$Exe = (Resolve-Path $Exe).Path
if ((Get-Item $Exe).VersionInfo.FileMajorPart -lt 2) { throw (T '{0} ist keine AutoMute-Version 2.' $Exe) }

# 3. Altes AutoMute beenden, kopieren
AutoMute-Beenden
New-Item -ItemType Directory -Force -Path $Ziel | Out-Null
Copy-Item $Exe $zielExe -Force
Write-Host (T 'Installiert: {0} ({1})' $zielExe (Get-Item $zielExe).VersionInfo.FileVersion)

# 4. Aufgaben anlegen (schtasks liest die XML-Datei als UTF-16)
$tmp = Join-Path ([IO.Path]::GetTempPath()) ('automute-' + [guid]::NewGuid())
New-Item -ItemType Directory -Path $tmp | Out-Null
try {
    foreach ($a in @(@{ Name = 'Watcher'; Xml = $watcher }, @{ Name = 'Ereignis ist die Absicherung'; Xml = $ereignis })) {
        $datei = Join-Path $tmp 'aufgabe.xml'
        [IO.File]::WriteAllText($datei, $a.Xml, [Text.Encoding]::Unicode)
        schtasks /create /tn "AutoMute\$($a.Name)" /xml $datei /f | Out-Null
        if ($LASTEXITCODE -ne 0) { throw (T 'Aufgabe {0} ließ sich nicht anlegen – als Administrator erneut versuchen.' "'$($a.Name)'") }
        Write-Host (T 'Aufgabe: {0}' "\AutoMute\$($a.Name)")
    }
} finally { Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue }

# 5. Startmenü-Eintrag (öffnet die Einstellungen)
$sh = New-Object -ComObject WScript.Shell
$v = $sh.CreateShortcut($verknuepfung)
$v.TargetPath = $zielExe; $v.WorkingDirectory = $Ziel
$v.Description = T 'AutoMute – Regeln fürs automatische Stummschalten'
$v.Save()
Write-Host (T 'Startmenü: AutoMute')

# 6. Dienst starten
schtasks /run /tn 'AutoMute\Watcher' | Out-Null
Start-Sleep -Seconds 2
if (Get-Process AutoMute -ErrorAction SilentlyContinue) { Write-Host (T 'Dienst läuft.') } else { Write-Warning (T 'Dienst läuft nicht – {0} ansehen.' (Join-Path $Ziel 'automute.log')) }
Write-Host (T 'Fertig. Regeln einstellen: Startmenü „AutoMute“. Test: Rechner sperren (Win+L), danach Seite „Protokoll“.')
