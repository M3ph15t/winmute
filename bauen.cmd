@echo off
rem Baut AutoMute.exe als eine Datei (framework-abhaengig, .NET 8 Desktop Runtime) nach ausgabe\
cd /d "%~dp0"
dotnet publish AutoMute.csproj -c Release -p:Einzeldatei=true -o ausgabe || exit /b 1
echo.
echo Fertig: %~dp0ausgabe\AutoMute.exe
echo Einrichten: powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0einrichten.ps1"
