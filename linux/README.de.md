# AutoMute für Linux

[English](README.md) · **Deutsch** · [Windows-Fassung](https://github.com/M3ph15t/winmute/blob/main/README.de.md)

Schaltet Lautsprecher und Mikrofone nach frei einstellbaren Regeln stumm – beim Sperren, im Standby, wenn sich
Bluetooth-Kopfhörer trennen und der Ton auf die Lautsprecher zurückfällt, und in allem, was sich aus Auslösern,
Bedingungen und Aktionen zusammenstellen lässt. Gleiche Regeln und gleiches Format der `regeln.json` wie unter
Windows, geschrieben in Python mit PySide6 (Qt), auf Deutsch und Englisch.

![Regeln](docs/regeln.png)

## Voraussetzungen

PipeWire (mit `pipewire-pulse`), systemd, Python 3 und vier Python-Module:

| Distribution | Pakete |
|---|---|
| Arch, CachyOS | `python-dbus python-gobject python-pulsectl pyside6` |
| Debian ab 13 | `python3-dbus python3-gi python3-pulsectl python3-pyside6.qtwidgets` |
| Fedora | `python3-dbus python3-gobject python3-pulsectl python3-pyside6` |

Entwickelt und getestet unter CachyOS (Arch) mit KDE Plasma 6 (Wayland). Andere Distributionen und Oberflächen sind
nicht getestet. Das Sperren erkennt AutoMute über die D-Bus-Schnittstelle `org.freedesktop.ScreenSaver`; meldet eine
Oberfläche es dort nicht, greifen die Auslöser „gesperrt“ und „entsperrt“ nicht.

## Einrichten, aktualisieren, entfernen

`automute-linux-….tar.gz` aus den [Releases](https://github.com/M3ph15t/winmute/releases) laden, dann:

```bash
tar xf automute-linux-*.tar.gz
cd automute-linux-*/
./einrichten.sh              # einrichten oder aktualisieren, ohne root
./einrichten.sh entfernen    # entfernen; Regeln und Protokoll bleiben
```

Das Skript kopiert das Programm nach `~/.local/share/automute`, richtet den Benutzerdienst `automute.service` ein und
legt **AutoMute** ins Startmenü. AutoMute schaltet ab dann stumm: in der Voreinstellung beim Sperren, im Standby und
bei jedem Wechsel des Standard-Audiogeräts.

## Kopfhörer

Wähle deine Kopfhörer einmal auf der Seite **Kopfhörer** aus, während sie verbunden sind. Danach haben sie nach dem
Verbinden Ton, außer du hast sie zuletzt selbst stummgeschaltet. Alle anderen Geräte bleiben stumm. Beim Sperren und
im Standby werden auch die Kopfhörer stumm und bekommen nach dem Entsperren wieder Ton.

![Regel-Editor](docs/regel-editor.png)

## Gut zu wissen

- **„Alles stumm“ in Plasma:** Ist es an und ein Gerät bekommt wieder Ton, schaltet Plasma *alle* Ausgänge ein.
  AutoMute schaltet die übrigen wieder stumm. Nebenwirkung: Schaltest du in den ersten 2 Sekunden nach dem Verbinden
  selbst einen anderen Ausgang ein, wird auch das zurückgenommen.
- **Einschalten:** Außer bei ausgewählten Kopfhörern hebt AutoMute eine Stummschaltung nur auf, wenn eine Regel es
  ausdrücklich sagt.
- **Regeln aus Windows:** Die `regeln.json` lässt sich übernehmen. Geräte heißen unter Linux anders, prüfe also Regeln
  und Kopfhörer mit Namen.

## Aufrufe und Dateien

| Aufruf | Wirkung |
|---|---|
| `automute.py` | Einstellungen öffnen |
| `automute.py --watch` | Hintergrunddienst |
| `automute.py --geraete` | Audiogeräte auflisten |
| `automute.py <Text>` | Auslöser „von außen aufgerufen“, etwa aus einem Skript oder per Tastenkürzel |
| `… --sprache de\|en` | Sprache für diesen Start; sonst Deutsch auf deutschem System, überall sonst Englisch |
| `… --daten <Ordner>` | anderer Datenordner |

Daten in `~/.config/automute`: `regeln.json` (Regeln, Änderungen gelten sofort), `status.json` (letzte Wahl je
Kopfhörer und von AutoMute stummgeschaltete Geräte), `automute.log`. Dienst: `systemctl --user status automute`.

## Quelltext und Tests

`kern.py` enthält die Regeln, `dienst.py` den Hintergrunddienst, `fenster.py` das Einstellungsfenster, `sprache.py` die
englischen Texte.

```bash
python3 tests/selbsttest.py    # Regeln mit erfundenen Geräten, Prüfung der Übersetzung
tests/echttest.sh              # kompletter Lauf in abgeschotteter Sitzung mit eigenem PipeWire, samt einrichten.sh
```

MIT, siehe [LICENSE](https://github.com/M3ph15t/winmute/blob/main/LICENSE).
