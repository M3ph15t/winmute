@echo off
rem Baut AutoMute.exe als eine Datei (framework-abhaengig, .NET 8 Desktop Runtime) nach ausgabe\
cd /d "%~dp0"
dotnet publish AutoMute.csproj -c Release -p:Einzeldatei=true -o ausgabe || exit /b 1
echo.
rem Meldungen deutsch, wenn Windows deutsch ist, sonst englisch
set "FERTIG=Done" & set "EINRICHTEN=Install"
powershell -NoProfile -Command "exit [int]((Get-UICulture).TwoLetterISOLanguageName -eq 'de')"
if errorlevel 1 set "FERTIG=Fertig" & set "EINRICHTEN=Einrichten"
echo %FERTIG%: %~dp0ausgabe\AutoMute.exe
echo %EINRICHTEN%: powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0einrichten.ps1"
