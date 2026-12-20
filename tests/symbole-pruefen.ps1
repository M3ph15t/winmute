# Prüft, ob alle in XAML/C# verwendeten SymbolRegular-Namen in Wpf.Ui existieren (XAML löst sie erst zur Laufzeit auf).
param([string]$Bin = "$PSScriptRoot\..\bin\Release\net8.0-windows")
$asm = [Reflection.Assembly]::LoadFrom((Resolve-Path "$Bin\Wpf.Ui.dll"))
$namen = [Enum]::GetNames($asm.GetType('Wpf.Ui.Controls.SymbolRegular'))
$genutzt = Get-ChildItem "$PSScriptRoot\..\Gui" -Include *.xaml,*.cs -Recurse |
    Select-String -Pattern 'SymbolIcon (\w+)\}|Symbol="(\w+)"|SymbolRegular\.(\w+)' -AllMatches |
    ForEach-Object { $_.Matches } | ForEach-Object { ($_.Groups | Select-Object -Skip 1 | Where-Object Success).Value } |
    Where-Object { $_ -notmatch '^\{' -and $_ -ne 'Symbol' } | Sort-Object -Unique
$fehlt = $genutzt | Where-Object { $_ -notin $namen }
"Genutzt: $($genutzt.Count)  Fehlend: $(@($fehlt).Count)"
$fehlt
if ($fehlt) { exit 1 }
