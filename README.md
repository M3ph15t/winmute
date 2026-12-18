# WinMute / AutoMute

Schaltet unter Windows alle aktiven Lautsprecher und Mikrofone stumm, sobald der Rechner
gesperrt wird oder in Standby/Ruhezustand geht. Die Stummschaltung wird **nie automatisch
aufgehoben** – das macht man selbst, wenn man wieder hören bzw. sprechen will.

Gedacht für Notebooks, die im Rucksack aufwachen oder nach dem Aufklappen laut weiterspielen.

## Bestandteile

| Datei | Zweck |
|---|---|
| `AutoMute.cs` | das Programm (C#, .NET Framework 4, Windows Core Audio per COM, keine Abhängigkeiten) |
| `einrichten.ps1` | baut `AutoMute.exe` und legt die beiden geplanten Aufgaben an |

Betriebsarten von `AutoMute.exe`:

- `AutoMute.exe` – einmal stummschalten und beenden (ein Argument wird nur ins Log geschrieben)
- `AutoMute.exe --watch` – läuft im Hintergrund und reagiert auf Sperren und Standby

## Einrichten

```powershell
powershell -ExecutionPolicy Bypass -File einrichten.ps1
```

Das Skript kompiliert `AutoMute.cs` mit dem in Windows enthaltenen `csc.exe` nach
`%LOCALAPPDATA%\AutoMute\AutoMute.exe` und legt in der Aufgabenplanung unter `\AutoMute\` an:

1. **Watcher** – startet bei der Anmeldung `AutoMute.exe --watch`.
2. **Ereignis ist die Absicherung** – startet `AutoMute.exe` beim Sperren der Sitzung und bei den
   Ereignissen Kernel-Power 42 (Energiesparen/Ruhezustand) und 506 (Modern Standby).

`-NurAnzeigen` baut nur und zeigt die Aufgaben-XML, `-Entfernen` löscht die Aufgaben wieder.
Lehnt Windows das Anlegen ab, das Skript einmal als Administrator ausführen.

## Warum doppelt?

Bei Modern Standby kommt das Standby-Signal nicht zuverlässig bei normalen Programmen an. Die
Ereignis-Aufgabe fängt diesen Fall ab.

## Log

`%LOCALAPPDATA%\AutoMute\automute.log`, wird ab 200 KB neu begonnen.
Erwarteter Eintrag nach dem Sperren: `Gesperrt -> 2 Geraet(e) stummgeschaltet`.

## Lizenz

MIT, siehe [LICENSE](LICENSE).
