#!/usr/bin/python3
"""Renders the settings with made-up devices into PNG files, without a visible window and without switching anything.

QT_QPA_PLATFORM=offscreen python3 tests/fenster-foto.py <target folder> [de|en]
"""
import os
import sys
import tempfile
from pathlib import Path

ZIEL = Path(sys.argv[1])
os.environ["AUTOMUTE_SPRACHE"] = SPRACHE = sys.argv[2] if len(sys.argv) > 2 else "en"
sys.path.insert(0, str(Path(__file__).resolve().parent.parent))
sys.dont_write_bytecode = True

from PySide6.QtWidgets import QApplication

import fenster
import kern
from hilfen import speichere_json

DE = SPRACHE == "de"
GERAETE = [kern.Geraet("ls", "Eingebaute Lautsprecher" if DE else "Built-in Speakers", "Wiedergabe", True),
           kern.Geraet("hdmi", "Monitor (HDMI)", "Wiedergabe", True),
           kern.Geraet("bt", "Bluetooth-Kopfhörer" if DE else "Bluetooth Headphones", "Wiedergabe", False),
           kern.Geraet("mic", "Eingebautes Mikrofon" if DE else "Built-in Microphone", "Aufnahme", True)]
fenster.lies_geraete = lambda p: (GERAETE, {"Wiedergabe": "bt", "Aufnahme": "mic"})
fenster.pulsectl.Pulse = lambda name: tempfile.TemporaryDirectory()      # irgendein Kontext, keine Verbindung
fenster.subprocess.run = lambda *a, **k: type("R", (), {"stdout": "active"})

with tempfile.TemporaryDirectory() as t:
    k = kern.copy.deepcopy(kern.STANDARD)
    k["Freigaben"] = [GERAETE[2].name]
    k["Regeln"].append({"Name": "Nachts leise" if DE else "Quiet at night", "Aktiv": True, "VerzoegerungMs": 500,
                        "Ausloeser": [{"Typ": "GeraetGetrennt", "Richtung": "Wiedergabe", "Geraet": "Bluetooth"}],
                        "Bedingungen": [{"Typ": "Uhrzeit", "Von": "22:00", "Bis": "07:00"}],
                        "Aktionen": [{"Typ": "Lautstaerke", "Ziel": "StandardWiedergabe", "Wert": 20}]})
    speichere_json(Path(t) / "regeln.json", k)
    app = QApplication([])
    app.setStyle("Breeze")
    f = fenster.Fenster(Path(t))
    f.resize(760, 420)
    f.show()
    for nr, name in ((0, "rules"), (1, "headphones"), (2, "devices")):
        f.setCurrentIndex(nr)
        app.processEvents()
        print(name, f.grab().save(str(ZIEL / f"{name}.png")))
    e = fenster.Editor(f, f.k["Regeln"][2])
    e.show()
    app.processEvents()
    print("rule-editor", e.grab().save(str(ZIEL / "rule-editor.png")))
