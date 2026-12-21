# Änderungen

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
