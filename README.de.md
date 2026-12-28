# WinMute / AutoMute

[English](README.md) · **Deutsch**

**Unter Linux?** Für PipeWire und KDE Plasma gibt es eine eigene Fassung: [AutoMute für Linux](linux/README.de.md).

Schaltet unter Windows Lautsprecher und Mikrofone nach frei einstellbaren Regeln stumm – beim Sperren,
im Standby, wenn sich Bluetooth-Kopfhörer trennen und Windows auf die Lautsprecher zurückfällt, und in
allem, was sich aus Auslösern, Bedingungen und Aktionen zusammenstellen lässt. Mit einer Oberfläche im
Windows-11-Stil (Mica, hell/dunkel nach System), auf Deutsch und Englisch.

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

### Sprache

AutoMute folgt der Anzeigesprache von Windows: Deutsch bei deutschem Windows, sonst Englisch. Umstellen unter
**Dienst und Info → Sprache / Language**. `AutoMute.exe --sprache en` (auch `--language en`) stellt nur diesen einen
Start um, `einrichten.ps1 -Sprache en` die Meldungen des Einrichtungsskripts. Dateinamen, Startschalter und die Namen
der Aufgaben sind in jeder Sprache gleich.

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

Angelegt werden die Regeln in der gerade eingestellten Sprache; umbenennen lassen sie sich jederzeit.

Regel 2 greift bei *jedem* Wechsel, also auch, wenn sich Kopfhörer verbinden. Damit die Kopfhörer trotzdem
Ton haben, gibt es die Seite **Kopfhörer** (siehe unten). Alternativ greift die Regel nur beim Rückfall auf
die eingebauten Lautsprecher, wenn man die Bedingung „Standardgerät heißt … Wiedergabe“ mit einem Teil von
deren Namen ergänzt (Seite **Geräte** zeigt alle Namen, mit Knopf zum Kopieren).

### Kopfhörer freigeben (seit 2.1, überarbeitet in 2.2)

Auf der Seite **Kopfhörer** wählt man externe Ausgabegeräte aus – etwa Bluetooth- oder Funk-Kopfhörer –,
die ihren letzten Zustand behalten. Grundsatz: Ein ausgewähltes Gerät hat nach dem Verbinden Ton – außer, man
hat es zuletzt selbst stummgeschaltet. Alle anderen Geräte, etwa die eingebauten Lautsprecher, schalten die
Regeln weiter stumm.

Dafür speichert AutoMute je Kopfhörer die letzte Wahl des Benutzers (`kopfhoerer-status.json`) und welche Geräte
**es selbst** stummgeschaltet hat (`automute-stumm.txt`). AutoMute schaltet mit einer eigenen Kennung, die Windows
bei jeder Änderung mitmeldet; schaltet jemand anders um (Lautstärkemischer, Taste am Headset, Geräteseite), gilt
das als Einstellung des Benutzers. Ausnahme ist der Realtek-Audiodienst (siehe unten).

| Ereignis | Ausgewählte Geräte |
|---|---|
| werden verbunden | gespeicherter Zustand wird hergestellt, ohne eigene Wahl Ton an (nicht bei gesperrtem Rechner) |
| der Realtek-Audiodienst schaltet um | wird zurückgenommen: 3-mal sofort, danach mit wachsendem Abstand |
| werden getrennt | keine Änderung |
| eine Regel schaltet „alle Geräte“, „alle Wiedergabegeräte“ oder das Standard-Wiedergabegerät stumm | bleiben an; das Protokoll nennt sie („freigegeben, bleibt an: …“) |
| Sperren, Standby, Aufruf durch die Aufgabenplanung | werden ebenfalls stummgeschaltet |
| Entsperren, Anmeldung | wieder Ton für das, was AutoMute stummgeschaltet hat, solange der Schalter „Nach dem Entsperren wieder Ton“ an ist (Standard) |
| Regel mit „Gerät mit Namen“ oder „betroffenes Gerät“ | gilt auch für sie – ausdrücklich ist ausdrücklich |

Der Realtek-Audiodienst (`RtkAudUService64.exe`) überträgt die Stummschaltung der eingebauten Lautsprecher auf
andere Wiedergabegeräte – typischerweise 0 bis 0,4 s nach dem Verbinden. AutoMute erkennt ihn an seiner Kennung
und wertet ihn nie als Benutzer. Zusätzlich prüft es 2,5, 6 und 12 s nach dem Verbinden nach.

Die Seite zeigt Bluetooth- und USB-Geräte, Kopfhörer und Headsets (Bauform laut Treiber), verbundene und
bereits ausgewählte Geräte; der Schalter „Alle Wiedergabegeräte zeigen“ blendet den Rest ein. Ein Schalter
wirkt sofort: Beim Auswählen hebt er nur eine Stummschaltung durch AutoMute auf, beim Abwählen wird ein
verbundenes Gerät stummgeschaltet.

Windows führt manche Geräte mehrfach – Bluetooth-Kopfhörer z. B. zusätzlich als „… Hands-Free“
(Telefonie-Profil), Funk-Headsets mit getrennten Kanälen für Spiel
und Chat. Freigegeben wird nur, was angehakt ist; in der Regel also den Stereo-Eintrag wählen, nicht
„Hands-Free“. Die Nummer, die Windows beim Neukoppeln vergibt („2- …“, „3- …“), spielt keine Rolle.
Gespeichert wird der Gerätename in `regeln.json` (`Freigaben`, `FreigabeNachEntsperren`).

Von ausgewählten Kopfhörern abgesehen hebt AutoMute eine Stummschaltung nur auf, wenn eine Regel das ausdrücklich sagt – mit den
Standardregeln also nie.

## Aufbau

AutoMute läuft als ein Programm in zwei Rollen:

| Aufruf | Wirkung |
|---|---|
| `AutoMute.exe` | Einstellungen öffnen (Regeln, Geräte, Kopfhörer, Protokoll, Dienst) – nur ein Fenster gleichzeitig |
| `AutoMute.exe --watch` | Hintergrunddienst, wertet die Regeln aus |
| `AutoMute.exe Aufgabe` | Auslöser „Aufruf von außen“ mit dem Text `Aufgabe` |
| `AutoMute.exe --beenden` | Hintergrunddienst sauber beenden |
| `AutoMute.exe --geraete` | Audiogeräte in der Konsole auflisten |
| `AutoMute.exe --einstellungen <Seite>` | Einstellungen direkt auf `Regeln`, `Geraete`, `GeraeteAlle`, `Kopfhoerer`, `Protokoll` oder `Info` öffnen |
| `AutoMute.exe --beispiel [Seite]` | Oberfläche mit erfundenen Geräten zeigen: schaltet nichts, berührt weder Dienst noch eigene Regeln |
| `… --sprache auto\|de\|en` | zusätzlich bei jedem Aufruf: Anzeigesprache für diesen Start |

`einrichten.ps1` legt zwei geplante Aufgaben unter `\AutoMute\` an:

1. **Watcher** – startet bei der Anmeldung `AutoMute.exe --watch`.
2. **Ereignis ist die Absicherung** – startet `AutoMute.exe Aufgabe` beim Sperren und bei den Ereignissen
   Kernel-Power 42 (Energiesparen/Ruhezustand) und 506 (Modern Standby). Bei Modern Standby kommt das
   Standby-Signal nicht zuverlässig bei normalen Programmen an; diese Aufgabe fängt das ab. Deshalb stehen
   pro Ereignis oft zwei oder drei Einträge im Protokoll – gewollt.

Daten in `%LOCALAPPDATA%\AutoMute\`: `regeln.json` (der Dienst lädt Änderungen sofort, eine defekte
Datei lässt die bisherigen Regeln aktiv), `automute.log` (ab 200 KB → `automute.log.alt`),
`kopfhoerer-status.json` (letzte Wahl je Kopfhörer: `true` = stumm) und
`automute-stumm.txt` (Geräte, die AutoMute selbst stummgeschaltet hat; eine Geräte-ID pro Zeile).

Speicherbedarf: Hintergrunddienst etwa 50 MB, Einstellungsfenster etwa 190 MB, solange es offen ist.

### Quelltext

| Ordner/Datei | Inhalt |
|---|---|
| `Kern/Audio.cs` | Windows Core Audio per COM (MMDevice, IAudioEndpointVolume, IMMNotificationClient, Bauform und Anschluss aus dem Property Store) – ohne Fremdbibliothek |
| `Kern/Regeln.cs` | Regelmodell, Texte, JSON (System.Text.Json), Pfade, Protokoll |
| `Kern/Regelwerk.cs` | Auswertung und Kopfhörer-Freigabe; über `IAudioZugriff`/`ISystemZustand` ohne echte Geräte testbar |
| `Kern/Waechter.cs` | Hintergrunddienst: Gerätebenachrichtigungen, Sperren/Standby (SystemEvents), Netzteil, Dateibeobachtung |
| `Kern/Sprachen.cs`, `Kern/Englisch.cs` | Sprachwahl und englische Texte (die deutschen stehen im Quelltext) |
| `Gui/` | WPF mit [WPF-UI](https://github.com/lepoco/wpfui) 4.3 (MIT) |
| `Program.cs` | Kommandozeile |

C#, .NET 8 (`net8.0-windows`), x64. Benachrichtigungen von Core Audio laufen über eine Warteschlange auf
einem eigenen Thread; Sperren und Standby werden direkt im Ereignis verarbeitet, damit die Stummschaltung
fertig ist, bevor der Rechner schläft.

**Falle:** Die `NavigationView` von WPF-UI legt um jede Seite einen eigenen Scrollbereich. Zusammen mit
dem Scrollbereich der Seite wird der innere so hoch wie der Inhalt und schluckt das Mausrad, ohne zu
scrollen. `HauptFenster` schaltet deshalb `IsDynamicScrollViewerEnabled` nach jeder Navigation ab.

**Texte ändern:** Deutschen Text in `T("…")` (C#) bzw. `{local:T '…'}` (XAML) setzen und den englischen in
`Kern/Englisch.cs` eintragen. Die Tests melden fehlende, überzählige und nicht übersetzte Texte.

## Bauen und testen

```
bauen.cmd                                         -> ausgabe\AutoMute.exe (eine Datei, braucht .NET 8 Desktop Runtime)
dotnet run --project tests -c Release             -> Regeltests mit simulierten Geräten, Prüfung der Übersetzung
pwsh -File tests\symbole-pruefen.ps1              -> alle Symbolnamen gibt es in WPF-UI (XAML prüft das erst zur Laufzeit)
dotnet run --project tests\wechsel -- 3           -> Echttest: Standard-Mikrofon kurz umschalten, AutoMute muss es stummschalten;
                                                     der ursprüngliche Zustand wird wiederhergestellt (braucht zwei Mikrofone)
dotnet run --project tests\kontext -- <Name>      -> Echttest: meldet Windows, ob AutoMute oder jemand anders ein Gerät
                                                     umgeschaltet hat? Stellt den Zustand wieder her
pwsh -File tests\fenster-foto.ps1 -Seite Regeln -Ziel x.png   -> Bildschirmfoto mit Wegwerf-Datenordner
                                                     (-Beispiel: erfundene Geräte, -Sprache de|en)
pwsh -File tests\scroll-test.ps1 -Seite GeraeteAlle           -> Mausrad-Test (Vorher/Nachher-Foto)
pwsh -File tests\scroll-diagnose.ps1 -Seite GeraeteAlle       -> Scrollbereiche per UI Automation
```

Ist die Umgebungsvariable `AUTOMUTE_DATEN` gesetzt, nutzt AutoMute diesen Ordner statt
`%LOCALAPPDATA%\AutoMute` und eine eigene Einzelinstanz-Sperre – Tests stören eine laufende Installation
nicht. Der Mausrad-Test ist unzuverlässig, solange jemand am Rechner arbeitet (künstliche Mauseingaben
kommen dann nicht an); maßgeblich ist in dem Fall `scroll-diagnose.ps1` (Seite scrollbar, sichtbarer
Anteil unter 100 %).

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
