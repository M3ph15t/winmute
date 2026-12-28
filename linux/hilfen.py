"""Helfer: D-Bus-Eigenschaft lesen, Protokolldatei, JSON sicher speichern. Richtet die GLib-Schleife für D-Bus ein."""
import json
import os
import time
from pathlib import Path

import dbus
from dbus.mainloop.glib import DBusGMainLoop

DBusGMainLoop(set_as_default=True)


def eigenschaft(bus, dienst, pfad, schnittstelle, name):
    """Eine D-Bus-Eigenschaft lesen, None wenn es den Dienst nicht gibt."""
    try:
        return dbus.Interface(bus.get_object(dienst, pfad), "org.freedesktop.DBus.Properties").Get(schnittstelle, name)
    except dbus.DBusException:
        return None


class Protokoll:
    def __init__(self, datei, zeilen=2000, groesse=512 * 1024):
        self.datei, self.zeilen, self.groesse = Path(datei), zeilen, groesse

    def schreibe(self, text):
        try:
            self.datei.parent.mkdir(parents=True, exist_ok=True)
            if self.datei.exists() and self.datei.stat().st_size > self.groesse:
                alt = self.datei.read_text(encoding="utf-8").splitlines()[-self.zeilen:]
                self.datei.write_text("\n".join(alt) + "\n", encoding="utf-8")
            with self.datei.open("a", encoding="utf-8") as f:
                f.write(time.strftime("%Y-%m-%d %H:%M:%S  ") + text + "\n")
        except OSError as e:
            print("Protokoll nicht schreibbar:", e, flush=True)


def speichere_json(datei, daten):
    """Erst daneben schreiben, dann tauschen: Ein Absturz hinterlässt nie eine halbe Datei."""
    datei = Path(datei)
    datei.parent.mkdir(parents=True, exist_ok=True)
    neu = datei.with_name(datei.name + ".neu")
    neu.write_text(json.dumps(daten, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    os.replace(neu, datei)
