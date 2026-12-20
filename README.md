# WinMute / AutoMute

Schaltet unter Windows Lautsprecher und Mikrofone nach frei einstellbaren Regeln stumm – beim Sperren,
im Standby, wenn sich Bluetooth-Kopfhörer trennen und Windows auf die Lautsprecher zurückfällt, und in
allem, was sich aus Auslösern, Bedingungen und Aktionen zusammenstellen lässt. Mit einer Oberfläche im
Windows-11-Stil (Mica, hell/dunkel nach System).

Gedacht für Notebooks, die im Rucksack aufwachen, nach dem Aufklappen laut weiterspielen oder plötzlich
über die Lautsprecher tönen, weil der Kopfhörer-Akku leer ist.

![Regeln](docs/regeln.png)

## Schnellstart

1. **.NET 8 Desktop Runtime** installieren, falls nicht vorhanden
   ([Download](https://dotnet.microsoft.com/download/dotnet/8.0), „.NET Desktop Runtime“ x64).
2. `AutoMute.exe` aus den [Releases](https://github.com/M3ph15t/winmute/releases/latest) laden und
   zusammen mit diesem Repository (für `einrichten.ps1`) in einen Ordner legen.
3. Einrichten:
   ```powershell
   powershell -ExecutionPolicy Bypass -File einrichten.ps1 -Exe .\AutoMute.exe
   ```
4. Startmenü → **AutoMute** öffnet die Einstellungen. Test: Rechner sperren (Win+L), danach Seite „Protokoll“.

Wer selbst bauen will, braucht das .NET 8 SDK und lässt `-Exe` weg – dann baut `einrichten.ps1` vorher.

## Was es kann

Eine Regel greift, wenn **einer** ihrer Auslöser eintritt und **alle** Bedingungen erfüllt sind. Dann
laufen ihre Aktionen der Reihe nach – auf Wunsch nach einer Verzögerung, nach der die Bedingungen noch
einmal geprüft werden.

| | |
|---|---|
| **Auslöser** | Rechner gesperrt / entsperrt · Standby oder Ruhezustand · Aufwachen · Standard-Audiogerät wechselt (Wiedergabe, Mikrofon oder beides) · Audiogerät getrennt / verbunden · Netzteil getrennt / angeschlossen · Dienst startet · Aufruf von außen (`AutoMute.exe <Text>`) |
| **Bedingungen** | Standardgerät heißt / heißt nicht … · vorheriges Standardgerät hieß … · betroffenes Gerät heißt … · Gerät verbunden / nicht verbunden · Uhrzeit von–bis (auch über Mitternacht) · am Akku / am Netzteil · Programm läuft / läuft nicht · Rechner gesperrt / entsperrt |
| **Aktionen** | stummschalten · wieder einschalten · Lautstärke in % · warten |
| **Ziele** | alle Geräte · alle Wiedergabegeräte · alle Mikrofone · Standard-Wiedergabegerät · Standard-Mikrofon · das betroffene Gerät · Gerät mit Namen |

Gerätenamen: Ein Teil des Namens genügt, Groß-/Kleinschreibung egal, mehrere mit `|` trennen
(`Kopfhörer|Headset`). Programme ohne `.exe` (`ms-teams|Zoom`).

![Regel-Editor](docs/regel-editor.png)

### Standardregeln

1. **Sperren und Standby** – Rechner gesperrt, Standby/Ruhezustand oder Aufruf durch die Aufgabenplanung
   → alle Lautsprecher und Mikrofone stumm.
2. **Audiogerät wechselt** – das Standard-Wiedergabegerät oder -Mikrofon wechselt → alles stumm.

Regel 2 greift bei *jedem* Wechsel, also auch, wenn sich Kopfhörer verbinden. Soll sie nur beim Rückfall
auf die eingebauten Lautsprecher greifen, die Bedingung „Standardgerät heißt … Wiedergabe“ mit einem Teil
von deren Namen ergänzen (Seite **Geräte** zeigt alle Namen, mit Knopf zum Kopieren).

AutoMute hebt eine Stummschaltung nur auf, wenn eine Regel das ausdrücklich sagt – mit den
Standardregeln also nie.

## Aufbau

AutoMute läuft als ein Programm in zwei Rollen:

| Aufruf | Wirkung |
|---|---|
| `AutoMute.exe` | Einstellungen öffnen (Regeln, Geräte, Protokoll, Dienst) – nur ein Fenster gleichzeitig |
| `AutoMute.exe --watch` | Hintergrunddienst, wertet die Regeln aus |
| `AutoMute.exe Aufgabe` | Auslöser „Aufruf von außen“ mit dem Text `Aufgabe` |
| `AutoMute.exe --beenden` | Hintergrunddienst sauber beenden |
| `AutoMute.exe --geraete` | Audiogeräte in der Konsole auflisten |

`einrichten.ps1` legt zwei geplante Aufgaben unter `\AutoMute\` an:

1. **Watcher** – startet bei der Anmeldung `AutoMute.exe --watch`.
2. **Ereignis ist die Absicherung** – startet `AutoMute.exe Aufgabe` beim Sperren und bei den Ereignissen
   Kernel-Power 42 (Energiesparen/Ruhezustand) und 506 (Modern Standby). Bei Modern Standby kommt das
   Standby-Signal nicht zuverlässig bei normalen Programmen an; diese Aufgabe fängt das ab. Deshalb stehen
   pro Ereignis oft zwei oder drei Einträge im Protokoll – gewollt.

Daten in `%LOCALAPPDATA%\AutoMute\`: `regeln.json` (der Dienst lädt Änderungen sofort, eine defekte
Datei lässt die bisherigen Regeln aktiv) und `automute.log` (ab 200 KB → `automute.log.alt`).

### Quelltext

| Ordner/Datei | Inhalt |
|---|---|
| `Kern/Audio.cs` | Windows Core Audio per COM (MMDevice, IAudioEndpointVolume, IMMNotificationClient) – ohne Fremdbibliothek |
| `Kern/Regeln.cs` | Regelmodell, Texte, JSON (System.Text.Json), Pfade, Protokoll |
| `Kern/Regelwerk.cs` | Auswertung; über `IAudioZugriff`/`ISystemZustand` ohne echte Geräte testbar |
| `Kern/Waechter.cs` | Hintergrunddienst: Gerätebenachrichtigungen, Sperren/Standby (SystemEvents), Netzteil, Dateibeobachtung |
| `Gui/` | WPF mit [WPF-UI](https://github.com/lepoco/wpfui) 4.3 (MIT) |
| `Program.cs` | Kommandozeile |

C#, .NET 8 (`net8.0-windows`), x64. Benachrichtigungen von Core Audio laufen über eine Warteschlange auf
einem eigenen Thread; Sperren und Standby werden direkt im Ereignis verarbeitet, damit die Stummschaltung
fertig ist, bevor der Rechner schläft.

**Falle:** Die `NavigationView` von WPF-UI legt um jede Seite einen eigenen Scrollbereich. Zusammen mit
dem Scrollbereich der Seite wird der innere so hoch wie der Inhalt und schluckt das Mausrad, ohne zu
scrollen. `HauptFenster` schaltet deshalb `IsDynamicScrollViewerEnabled` nach jeder Navigation ab.

## Bauen und testen

```
bauen.cmd                                         -> ausgabe\AutoMute.exe (eine Datei, braucht .NET 8 Desktop Runtime)
dotnet run --project tests -c Release             -> Regeltests mit simulierten Geräten
pwsh -File tests\symbole-pruefen.ps1              -> alle Symbolnamen gibt es in WPF-UI (XAML prüft das erst zur Laufzeit)
dotnet run --project tests\wechsel -- 3           -> Echttest: Standard-Mikrofon kurz umschalten, AutoMute muss es stummschalten;
                                                     der ursprüngliche Zustand wird wiederhergestellt (braucht zwei Mikrofone)
pwsh -File tests\fenster-foto.ps1 -Seite Regeln -Ziel x.png   -> Bildschirmfoto mit Wegwerf-Datenordner
pwsh -File tests\scroll-test.ps1 -Seite GeraeteAlle           -> Mausrad-Test (Vorher/Nachher-Foto)
pwsh -File tests\scroll-diagnose.ps1 -Seite GeraeteAlle       -> Scrollbereiche per UI Automation
```

Ist die Umgebungsvariable `AUTOMUTE_DATEN` gesetzt, nutzt AutoMute diesen Ordner statt
`%LOCALAPPDATA%\AutoMute` und eine eigene Einzelinstanz-Sperre – Tests stören eine laufende Installation
nicht.

## Entfernen

```powershell
powershell -ExecutionPolicy Bypass -File einrichten.ps1 -Entfernen
```

Löscht die Aufgaben und den Startmenü-Eintrag und beendet AutoMute. `%LOCALAPPDATA%\AutoMute` bleibt
liegen und kann von Hand gelöscht werden.

## Version 1

Die erste Fassung (ein C#-Datei-Programm für .NET Framework 4, nur „alles stumm bei Sperren/Standby“)
liegt unter dem Tag [`v1.0`](https://github.com/M3ph15t/winmute/tree/v1.0). `einrichten.ps1` von
Version 2 löst sie ab; Aufgaben und Ordner bleiben dieselben.

## Lizenz

MIT, siehe [LICENSE](LICENSE). WPF-UI steht ebenfalls unter MIT.
