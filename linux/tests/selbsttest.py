#!/usr/bin/env python3
"""Regeltests mit erfundenen Geräten, schaltet nichts. Aufruf: python3 tests/selbsttest.py"""
import ast
import copy
import os
import string
import sys
import time
from pathlib import Path

ORDNER = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ORDNER))
os.environ["AUTOMUTE_SPRACHE"] = "de"      # die Tests vergleichen deutsche Texte

from kern import *

fehler = 0


def ok(was, ist, soll=True):
    global fehler
    fehler += ist != soll
    print(f"{'ok    ' if ist == soll else 'FEHLER'} {was}" + ("" if ist == soll else f": {ist!r}, erwartet {soll!r}"))


class Sys:
    gesperrt = am_akku = False
    laeuft = set()
    def programm(self, n): return n in self.laeuft


class Aud:
    def __init__(self):
        self.g = {x.id: x for x in (Geraet("ls", "Ryzen HD Audio Lautsprecher", "Wiedergabe"), Geraet("mic", "Ryzen HD Audio Mikrofon", "Aufnahme"),
                                    Geraet("bt", "Alpha 100", "Wiedergabe"))}
        self.std = {"Wiedergabe": "ls", "Aufnahme": "mic"}
    def geraete(self): return list(self.g.values())
    def standard(self, f): return self.std[f]
    def stumm(self, i, an): self.g[i].stumm = an; return True
    def laut(self, i, w): self.g[i].laut = w; return True


def neu(frei=("Alpha 100",), regeln=None):
    k = copy.deepcopy(STANDARD)
    k["Freigaben"] = list(frei)
    if regeln is not None:
        k["Regeln"] = regeln
    a, log = Aud(), []
    w = Regelwerk(a, Sys(), k, log.append)
    w.SPERRZEIT = 0
    return a, w, log, lambda: "".join(i[0] for i in a.g if a.g[i].stumm)


a, w, log, st = neu(())
w.verarbeite(Ereignis("Gesperrt")); ok("Sperren: alles stumm", st(), "lmb")
w.verarbeite(Ereignis("Entsperrt")); ok("Entsperren hebt ohne Freigabe nichts auf", st(), "lmb")
a, w, log, st = neu()
w.verarbeite(Ereignis("Gesperrt")); ok("Sperren: auch freigegebene stumm", st(), "lmb")
w.verarbeite(Ereignis("Entsperrt")); ok("Entsperren: Kopfhörer wieder an", st(), "lm")
w.verarbeite(Ereignis("Standby")); ok("Standby: alles stumm", st(), "lmb")
w.verarbeite(Ereignis("Aufgewacht")); ok("Aufwachen: Kopfhörer wieder an", st(), "lm")
a, w, log, st = neu()
w.verarbeite(Ereignis("StandardGeaendert", "Wiedergabe", "bt", "Alpha 100", "Ryzen")); ok("Kopfhörer werden Standard: bleiben an, Rest stumm", st(), "lm")
ok("Protokoll nennt die Ausnahme", "bleibt an: Alpha 100" in log[0])
a.g["ls"].stumm = False
w.verarbeite(Ereignis("StandardGeaendert", "Wiedergabe", "ls", "Ryzen HD Audio Lautsprecher", "Alpha 100")); ok("Rückfall auf Lautsprecher: stumm", a.g["ls"].stumm)
a, w, log, st = neu()
a.g["bt"].stumm = True; w.fremd(a.g["bt"]); ok("selbst stummgeschaltet ist gespeichert", w.status, {"Alpha 100": True})
a.g["bt"].stumm = False
w.verarbeite(Ereignis("GeraetVerbunden", "Wiedergabe", "bt", "Alpha 100")); ok("Verbinden: stumm wie gespeichert", a.g["bt"].stumm)
w.verarbeite(Ereignis("Gesperrt")); w.verarbeite(Ereignis("Entsperrt")); ok("Entsperren respektiert eigene Stummschaltung", a.g["bt"].stumm)
a.g["bt"].stumm = False; w.fremd(a.g["bt"]); a.g["bt"].stumm = True
w.verarbeite(Ereignis("GeraetVerbunden", "Wiedergabe", "bt", "Alpha 100")); ok("Verbinden: Ton an wie gespeichert", a.g["bt"].stumm, False)
w.sys.gesperrt = True; a.g["bt"].stumm = True
w.verarbeite(Ereignis("GeraetVerbunden", "Wiedergabe", "bt", "Alpha 100")); ok("Verbinden bei gesperrtem Rechner: bleibt stumm", a.g["bt"].stumm)
a, w, log, st = neu()
w.verarbeite(Ereignis("Aufruf", text="Aufgabe")); ok("Aufruf von außen: alles stumm", st(), "lmb")
R = lambda aus, bed=(), akt=({"Typ": "Stumm", "Ziel": "AlleWiedergabe"},), **k: [{"Name": "T", "Ausloeser": list(aus), "Bedingungen": list(bed), "Aktionen": list(akt), **k}]


def bed(b, richtig, vorher=lambda w: None, e=Ereignis("AufAkku")):
    a, w, log, st = neu((), R([{"Typ": e.typ}], [b]))
    vorher(w); w.verarbeite(e); ok(f"Bedingung {b}", st() == "lb", richtig)


bed({"Typ": "StandardIst", "Richtung": "Wiedergabe", "Geraet": "lautsprecher"}, True)
bed({"Typ": "StandardIst", "Richtung": "Wiedergabe", "Geraet": "Alpha"}, False)
bed({"Typ": "StandardIstNicht", "Richtung": "Wiedergabe", "Geraet": "Alpha|Beta"}, True)
bed({"Typ": "GeraetVerbunden", "Geraet": "Alpha"}, True)
bed({"Typ": "GeraetNichtVerbunden", "Geraet": "Alpha"}, False)
bed({"Typ": "Uhrzeit", "Von": "00:00", "Bis": "23:59"}, time.strftime("%H:%M") != "23:59")
bed({"Typ": "Uhrzeit", "Von": "quatsch", "Bis": "23:59"}, False)
bed({"Typ": "AmAkku"}, False); bed({"Typ": "AmNetz"}, True)
bed({"Typ": "ProgrammLaeuft", "Programm": "zoom"}, True, lambda w: setattr(w.sys, "laeuft", {"zoom"}))
bed({"Typ": "SitzungGesperrt"}, False); bed({"Typ": "SitzungEntsperrt"}, True)
bed({"Typ": "VorherigesStandardWar", "Geraet": "Alpha"}, True, e=Ereignis("StandardGeaendert", "Wiedergabe", "ls", "Ryzen", "Alpha"))
bed({"Typ": "Unsinn"}, False)
a, w, log, st = neu((), R([{"Typ": "GeraetGetrennt", "Geraet": "Alpha", "Richtung": "Wiedergabe"}], akt=[{"Typ": "Lautstaerke", "Ziel": "StandardWiedergabe", "Wert": 20}, {"Typ": "Stumm", "Ziel": "GeraetMitName", "Geraet": "Mikro"}]))
w.verarbeite(Ereignis("GeraetGetrennt", "Wiedergabe", "x", "Beta 630")); ok("anderes Gerät löst nicht aus", st(), "")
w.verarbeite(Ereignis("GeraetGetrennt", "Wiedergabe", "bt", "Alpha 100")); ok("Lautstärke und Name", (a.g["ls"].laut, st()), (0.2, "m"))
a, w, log, st = neu((), R([{"Typ": "AufAkku"}], VerzoegerungMs=100))
w.verarbeite(Ereignis("AufAkku")); ok("Verzögerung wartet", st(), ""); time.sleep(0.3); ok("... und greift dann", st(), "lb")
a, w, log, st = neu((), R([{"Typ": "AufAkku"}], Aktiv=False)); w.verarbeite(Ereignis("AufAkku")); ok("inaktive Regel", st(), "")
ok("Zusammenfassung", zusammenfassung(STANDARD["Regeln"][1]), "Wenn das Standard-Audiogerät wechselt: alle Lautsprecher und Mikrofone stummschalten.")

# ---- Dienst: Plasma schaltet nach „alles stumm“ alle Geräte mit ein ----
import dienst


class Pulse:
    """echt = Zustand im Ton-Dienst; lies_geraete liest ihn."""
    def __init__(self): self.echt = {"ls": True, "mic": True, "hdmi": False}
    def get_sink_by_name(self, i): return i
    get_source_by_name = get_sink_by_name
    def mute(self, i, an): self.echt[i] = an


def lies(p):
    return [Geraet(i, {"bt": "Beta 630"}.get(i, i), "Aufnahme" if i == "mic" else "Wiedergabe", s) for i, s in p.echt.items()], {"Wiedergabe": "bt" if "bt" in p.echt else "ls", "Aufnahme": "mic"}


dienst.lies_geraete = lies
p, log = Pulse(), []
k = copy.deepcopy(STANDARD); k["Freigaben"] = ["Beta 630"]
au = dienst.Audio(log.append); au._p, au.system, au.start_zeit = p, Sys(), -99
au.werk = Regelwerk(au, au.system, k, log.append)
liste, au.std = lies(p); au.stand = {g.id: g for g in liste}
p.echt["bt"] = False; au._vergleiche(p)
ok("Kopfhörer verbunden: hat Ton, Rest stumm", p.echt, {"ls": True, "mic": True, "hdmi": True, "bt": False})
p.echt["ls"] = p.echt["hdmi"] = False; nochmal = au._vergleiche(p)
ok("Plasma schaltet alle ein: wieder stumm, Kopfhörer bleibt an", p.echt, {"ls": True, "mic": True, "hdmi": True, "bt": False})
ok("danach wird noch einmal nachgesehen", nochmal)
ok("Protokoll nennt Plasma", any(z.startswith("Plasma hat") and "ls" in z for z in log))
au._ton_an = {f: w - 5 for f, w in au._ton_an.items()}; au._gesetzt.clear()
p.echt["ls"] = False; au._vergleiche(p)
ok("später selbst eingeschaltet: bleibt an", p.echt["ls"], False)

# ---- Übersetzung: jeder Text hat eine englische Fassung mit denselben Platzhaltern, keine ist überzählig ----
import sprache

texte = set()
for datei in ORDNER.glob("*.py"):
    for n in ast.walk(ast.parse(datei.read_text(encoding="utf-8"))):
        if isinstance(n, ast.Call) and isinstance(n.func, ast.Name) and n.args:
            if n.func.id == "T" and isinstance(n.args[0], ast.Constant):
                texte.add(n.args[0].value)
            elif n.func.id == "Td" and isinstance(n.args[0], ast.Dict):
                texte |= {v.value for v in n.args[0].values}
felder = lambda t: sorted(f[1] for f in string.Formatter().parse(t) if f[1] is not None)
ok("Übersetzung: nichts fehlt", sorted(texte - set(sprache.ENGLISCH)), [])
ok("Übersetzung: nichts überzählig", sorted(set(sprache.ENGLISCH) - texte), [])
ok("Übersetzung: gleiche Platzhalter", [d for d, e in sprache.ENGLISCH.items() if felder(d) != felder(e)], [])
for umgebung, soll in (({"LANG": "de_AT.UTF-8"}, True), ({"LANG": "en_US.UTF-8"}, False), ({"LANG": "de_DE.UTF-8", "LANGUAGE": "en"}, False),
                       ({"LANG": "C"}, False), ({}, False), ({"LANG": "en_US.UTF-8", "AUTOMUTE_SPRACHE": "de"}, True)):
    ok(f"Sprache bei {umgebung}", sprache.ist_deutsch(umgebung), soll)
print("ALLES OK" if not fehler else f"{fehler} FEHLER")
sys.exit(bool(fehler))
