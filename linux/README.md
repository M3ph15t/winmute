# AutoMute for Linux

**English** · [Deutsch](README.de.md) · [Windows version](https://github.com/M3ph15t/winmute/blob/main/README.md)

Mutes speakers and microphones according to rules you define – when you lock the PC, on sleep, when Bluetooth
headphones disconnect and the sound falls back to the speakers, and in any other case you can put together from
triggers, conditions, and actions. Same rules and same `regeln.json` format as the Windows version, written in
Python with PySide6 (Qt), in English and German.

![Rules](docs/rules.png)

## Requirements

PipeWire (with `pipewire-pulse`), systemd, Python 3, and four Python modules:

| Distribution | Packages |
|---|---|
| Arch, CachyOS | `python-dbus python-gobject python-pulsectl pyside6` |
| Debian 13 or newer | `python3-dbus python3-gi python3-pulsectl python3-pyside6.qtwidgets` |
| Fedora | `python3-dbus python3-gobject python3-pulsectl python3-pyside6` |

Developed and tested on Arch-based CachyOS with KDE Plasma 6 (Wayland). On other distributions and desktops it is
untested. Lock detection uses the D-Bus interface `org.freedesktop.ScreenSaver`; on a desktop that doesn't report
the lock there, the triggers “locked” and “unlocked” don't work.

## Install, update, remove

Download `automute-linux-….tar.gz` from the [releases](https://github.com/M3ph15t/winmute/releases), then:

```bash
tar xf automute-linux-*.tar.gz
cd automute-linux-*/
./einrichten.sh              # install or update, no root needed
./einrichten.sh uninstall    # remove; rules and log are kept
```

The script copies the program to `~/.local/share/automute`, sets up the user service `automute.service`, and adds
**AutoMute** to the application menu. AutoMute starts muting right away: by default when you lock the PC, on sleep,
and whenever the default audio device changes.

## Headphones

Select your headphones once on the **Headphones** page while they are connected. They then have sound after
connecting, unless you last muted them yourself. All other devices stay muted. On lock and sleep, the headphones are
muted as well and come back after unlocking.

![Rule editor](docs/rule-editor.png)

## Good to know

- **Plasma's “mute all”:** when it is on and one device gets its sound back, Plasma unmutes *all* outputs. AutoMute
  mutes the others again. Side effect: if you unmute another output yourself within 2 seconds after the headphones
  connect, that is undone too.
- **Unmuting:** apart from selected headphones, AutoMute only unmutes a device when a rule explicitly says so.
- **Rules from Windows:** `regeln.json` can be copied over. Device names differ between the systems, so check rules
  and headphones that contain names.

## Calls and files

| Call | Effect |
|---|---|
| `automute.py` | open the settings |
| `automute.py --watch` | background service |
| `automute.py --geraete` | list audio devices |
| `automute.py <text>` | trigger “called externally”, for example from a script or a shortcut |
| `… --sprache de\|en` | language for this start; otherwise German on a German system, English everywhere else |
| `… --daten <folder>` | different data folder |

Data in `~/.config/automute`: `regeln.json` (rules, changes take effect immediately), `status.json` (last choice per
headphones and devices muted by AutoMute), `automute.log`. Service: `systemctl --user status automute`.

## Source code and tests

Identifiers and comments are in German. `kern.py` holds the rules, `dienst.py` the background service, `fenster.py`
the settings window, `sprache.py` the English texts.

```bash
python3 tests/selbsttest.py    # rules with made-up devices, translation check
tests/echttest.sh              # full run in an isolated session with its own PipeWire, including einrichten.sh
```

MIT, see [LICENSE](https://github.com/M3ph15t/winmute/blob/main/LICENSE).
