# Changelog / Änderungen

## Linux 1.0.0 – 28.12.2026

**English**

- **First release for Linux** in the folder [`linux/`](linux/README.md): background service and settings window
  (Python, PySide6) for PipeWire, developed on KDE Plasma 6. Same rules and `regeln.json` format as Windows 2.4.
- The Windows version stays at 2.4.0.

**Deutsch**

- **Erste Fassung für Linux** im Ordner [`linux/`](linux/README.de.md): Hintergrunddienst und Einstellungsfenster
  (Python, PySide6) für PipeWire, entwickelt unter KDE Plasma 6. Gleiche Regeln und gleiches Format der `regeln.json`
  wie Windows 2.4.
- Die Windows-Fassung bleibt bei 2.4.0.

## 2.4.0 – 27.12.2026

**English**

- **English user interface:** all windows, messages, the log, and the setup script are now available in English and
  German. AutoMute follows the Windows display language; change it under *Service and info → Sprache / Language* or
  with `--sprache auto|de|en` (also `--language`), `einrichten.ps1 -Sprache auto|de|en`.
- Existing `regeln.json` files load unchanged; rule names stay as they are.
- `AutoMute.exe --beispiel` shows the interface with made-up devices without switching anything.
- README in English, German version in `README.de.md`.

**Deutsch**

- **Englische Oberfläche:** Alle Fenster, Meldungen, das Protokoll und das Einrichtungsskript gibt es auf Deutsch und
  Englisch. AutoMute folgt der Anzeigesprache von Windows; umstellen unter „Dienst und Info → Sprache / Language“ oder
  mit `--sprache auto|de|en` (auch `--language`), `einrichten.ps1 -Sprache auto|de|en`.
- Vorhandene `regeln.json` laden unverändert, Namen von Regeln bleiben. Neu darin: `Sprache`.
- `AutoMute.exe --beispiel` zeigt die Oberfläche mit erfundenen Geräten, ohne etwas zu schalten.
- Regel-Editor: Auswahllisten etwas breiter, lange Einträge waren abgeschnitten.
- Echttest `tests/kontext` lässt sich wieder bauen.
- 75 Tests, neu mit Prüfung der Übersetzung.

## 2.3.0 – 24.12.2026

- **Jeder Kopfhörer behält seinen letzten Zustand:** AutoMute speichert für jedes ausgewählte Gerät, ob du es
  zuletzt stumm- oder eingeschaltet hast (`kopfhoerer-status.json`), und stellt das beim Verbinden wieder her.
- **Windows-Nummern sind egal:** „Kopfhörer (X)“, „Kopfhörer (2- X)“ und „Kopfhörer (3- X)“ gelten als derselbe
  Kopfhörer. Vorher verlor ein neu gekoppeltes Gerät seine Freigabe und wurde stummgeschaltet.
- **Realtek-Audiodienst erkannt:** Die fremden Stummschaltungen nach dem Verbinden stammen von
  `RtkAudUService64.exe`, der die Stummschaltung der eingebauten Lautsprecher auf andere Geräte überträgt. Sie
  zählen nie mehr als Einstellung des Benutzers und werden jederzeit zurückgenommen: 3-mal sofort, danach mit
  wachsendem Abstand (0,7 bis 12 s). Vorher gab AutoMute nach 5 Versuchen in 0,2 s auf und merkte sich „stumm“.
- Das 15-s-Schutzfenster entfällt: Wer direkt nach dem Verbinden selbst stummschaltet, behält das.
- 59 Regeltests.

## 2.2.2 – 22.12.2026 (noch ohne Release)

- **Nachkontrolle greift mehrfach:** Manche Headsets bzw. ihre Treiber schalten beim Verbinden nicht einmal,
  sondern zweimal kurz hintereinander stumm (beobachtet: Funk-Headset mit getrennten Spiel-/Chat-Kanälen,
  zweite Stummschaltung direkt nach dem Wechsel des Standardgeräts). 2.2.1 nahm nur die erste zurück und
  hielt die zweite für eine Einstellung des Benutzers – das Headset blieb stumm. Jetzt nimmt AutoMute im
  Schutzfenster (15 s) jede fremde Stummschaltung zurück, höchstens 5-mal je Verbindung, damit es keinen
  Endlos-Wettstreit mit einem anderen Programm gibt. Das Protokoll zählt mit („2. Mal“).
- 51 Regeltests.

## 2.2.1 – 21.12.2026

- **Kopfhörer-Freigabe respektiert die eigene Stummschaltung:** Ein ausgewähltes Gerät bekommt beim
  Verbinden nur dann Ton, wenn AutoMute es stummgeschaltet hatte. Wer es selbst stummgeschaltet hat,
  findet es stumm wieder. 2.1 schaltete beim Trennen zwangsweise stumm und beim Verbinden immer ein.
- AutoMute schaltet mit eigener Kennung (Ereignis-Kontext von `SetMute`) und merkt sich seine
  Stummschaltungen in `automute-stumm.txt`; der Dienst beobachtet jedes verbundene Wiedergabegerät.
- Beim Trennen wird nichts mehr geschaltet.
- **Nachkontrolle:** Schaltet ein Headset oder sein Treiber kurz nach dem Verbinden selbst stumm, nimmt
  AutoMute das innerhalb von 15 s einmal zurück; dazu Rückfall-Prüfungen nach 2,5, 6 und 12 s. Fremde
  Schaltungen stehen mit ihrer Kennung im Protokoll. Doppelte, überholte Meldungen von Windows werden ignoriert.
- Seite „Kopfhörer“: Auswählen hebt nur eine Stummschaltung durch AutoMute auf; Texte angepasst.
  Geräteseite schaltet als „von Hand“.
- Umstieg von 2.1: Freigegebene Geräte, die 2.1 beim Trennen stummgeschaltet hatte, werden beim ersten
  Start einmalig als „von AutoMute stummgeschaltet“ übernommen.
- 50 Regeltests (23 zur Freigabe), neuer Echttest `tests/kontext` (unterscheidet Windows die Kennungen?).

## 2.1.0 – 21.12.2026

- **Kopfhörer freigeben:** neue Seite „Kopfhörer“. Ausgewählte Ausgabegeräte bekommen beim Verbinden Ton
  und werden beim Trennen wieder stumm. Regeln, die alle Geräte oder das Standard-Wiedergabegerät
  stummschalten, lassen sie aus – außer beim Sperren, im Standby und beim Aufruf durch die
  Aufgabenplanung. Nach dem Entsperren und bei der Anmeldung bekommen sie wieder Ton (abschaltbar).
- Geräteliste kennt Bauform (Kopfhörer, Headset) und Anschluss (Bluetooth, USB).
- 15 neue Regeltests.
- `regeln.json` aus 2.0 lädt unverändert; neu sind `Freigaben` und `FreigabeNachEntsperren`.

## 2.0.0 – 20.12.2026

Neu geschrieben für .NET 8 mit Oberfläche.

- **Regeln** statt festem Verhalten: Auslöser, Bedingungen und Aktionen frei kombinierbar, mit
  Verzögerung und erneuter Prüfung. Gespeichert in `regeln.json`, der Dienst lädt Änderungen sofort.
- **Neue Auslöser:** Standard-Audiogerät wechselt (z. B. Bluetooth-Kopfhörer trennen sich), Gerät
  getrennt/verbunden, entsperrt, Aufwachen, Netzteil, Dienststart.
- **Neue Aktionen:** Stummschaltung aufheben, Lautstärke setzen, warten.
- **Oberfläche** im Windows-11-Stil (WPF-UI, Mica, hell/dunkel): Regeln mit Editor und Testknopf,
  Geräteliste mit Stumm-Schaltern, Protokoll, Dienst starten/beenden.
- Standardregel „Sperren und Standby“ entspricht Version 1; neu ist „Audiogerät wechselt“.
- `einrichten.ps1` baut oder übernimmt eine fertige EXE, löst Version 1 ab, legt den Startmenü-Eintrag
  an; `-Entfernen` räumt auch den wieder ab.
- Protokoll wird ab 200 KB nach `automute.log.alt` verschoben statt gelöscht.
- Kommandozeile kompatibel: `--watch` und `AutoMute.exe Aufgabe` aus den bestehenden Aufgaben
  funktionieren weiter.

Braucht die .NET 8 Desktop Runtime (x64). Version 1 lief mit dem in Windows enthaltenen .NET Framework.

## 1.0 – 18.12.2026

Erste Veröffentlichung: alle aktiven Lautsprecher und Mikrofone beim Sperren und bei
Standby/Ruhezustand stummschalten (C#, .NET Framework 4, `einrichten.ps1` mit `csc.exe`).
