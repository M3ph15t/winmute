#!/usr/bin/python3
"""AutoMute for Linux: mutes speakers and microphones according to rules.

automute.py                  open the settings
automute.py --watch          background service (started by automute.service)
automute.py --geraete        list audio devices
automute.py <text>           trigger "external call" with this text
automute.py --version        show the version
        --daten <folder>     different data folder (default: ~/.config/automute)
        --sprache de|en      language for this start (also --language)
"""
import os
import sys
from pathlib import Path

VERSION = "1.0.0"
sys.path.insert(0, str(Path(__file__).resolve().parent))


def main():
    a = sys.argv[1:]

    def schalter(name):
        if name not in a:
            return None
        i = a.index(name)
        if i + 1 >= len(a):
            sys.exit(__doc__)
        wert = a[i + 1]
        del a[i:i + 2]
        return wert

    sprache = schalter("--sprache") or schalter("--language")
    if sprache:
        os.environ["AUTOMUTE_SPRACHE"] = sprache    # vor dem Laden der übrigen Teile
    daten = Path(schalter("--daten") or Path(os.environ.get("XDG_CONFIG_HOME") or Path.home() / ".config") / "automute")

    if a[:1] in (["-h"], ["--help"]):
        print(__doc__)
        return 0
    if a[:1] == ["--version"]:
        print("AutoMute for Linux", VERSION)
        return 0
    if a[:1] == ["--geraete"]:
        import pulsectl
        from dienst import lies_geraete
        from sprache import T
        with pulsectl.Pulse("automute-liste") as p:
            liste, std = lies_geraete(p)
        for g in liste:
            print(f"{T('Wiedergabe') if g.fluss == 'Wiedergabe' else T('Mikrofon'):10} {T('stumm') if g.stumm else T('an'):6} "
                  f"{'*' if g.id == std[g.fluss] else ' '} {g.name}" + (f" [{g.anschluss}]" if g.anschluss else ""))
        return 0
    if a and a != ["--watch"]:
        if a[0].startswith("-"):
            sys.exit(__doc__)
        import dbus
        from dienst import NAME
        from sprache import T
        try:
            dbus.SessionBus().get_object(NAME, "/AutoMute").Aufruf(a[0], dbus_interface=NAME)
        except dbus.DBusException:
            sys.exit(T("Der Hintergrunddienst läuft nicht (systemctl --user start automute)."))
        return 0

    daten.mkdir(parents=True, exist_ok=True)
    if a:
        from dienst import starte
        return starte(daten)
    from fenster import zeige
    return zeige(daten)


if __name__ == "__main__":
    sys.exit(main())
