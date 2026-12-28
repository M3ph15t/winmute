"""Regeln und ihre Auswertung, ohne Zugriff auf echte Geräte (dadurch prüfbar: tests/selbsttest.py).

regeln.json hat dasselbe Format wie AutoMute 2.4 unter Windows (Typen und Ziele heißen gleich).
Eine Regel greift, wenn einer ihrer Auslöser eintritt und alle Bedingungen erfüllt sind.
"""
import copy
import json
import re
import threading
import time
from dataclasses import dataclass

from sprache import T, Td

AUSLOESER = Td({"Gesperrt": "der Rechner gesperrt wird", "Entsperrt": "der Rechner entsperrt wird",
             "Standby": "Standby oder Ruhezustand beginnt", "Aufgewacht": "der Rechner aus dem Standby aufwacht",
             "StandardGeaendert": "das Standard-Audiogerät wechselt", "GeraetGetrennt": "ein Audiogerät getrennt wird",
             "GeraetVerbunden": "ein Audiogerät verbunden wird", "AufAkku": "das Netzteil getrennt wird",
             "AufNetz": "das Netzteil angeschlossen wird", "WaechterStart": "der Hintergrunddienst startet",
             "Aufruf": "AutoMute von außen aufgerufen wird"})
BEDINGUNG = Td({"StandardIst": "das Standardgerät heißt", "StandardIstNicht": "das Standardgerät nicht heißt",
             "VorherigesStandardWar": "vorher Standard war", "EreignisGeraetIst": "das betroffene Gerät heißt",
             "GeraetVerbunden": "verbunden ist", "GeraetNichtVerbunden": "nicht verbunden ist", "Uhrzeit": "es zwischen (Uhrzeit) ist",
             "AmAkku": "der Rechner am Akku läuft", "AmNetz": "der Rechner am Netzteil hängt", "ProgrammLaeuft": "Programm läuft",
             "ProgrammLaeuftNicht": "Programm läuft nicht", "SitzungGesperrt": "der Rechner gesperrt ist",
             "SitzungEntsperrt": "der Rechner entsperrt ist"})
AKTION = Td({"Stumm": "stummschalten", "StummAufheben": "wieder einschalten", "Lautstaerke": "Lautstärke setzen (%)", "Warten": "warten (ms)"})
RICHTUNG = Td({"Beide": "Wiedergabe und Mikrofon", "Wiedergabe": "Wiedergabe", "Aufnahme": "Mikrofon"})
ZIEL = Td({"Alle": "alle Lautsprecher und Mikrofone", "AlleWiedergabe": "alle Wiedergabegeräte", "AlleAufnahme": "alle Mikrofone",
        "StandardWiedergabe": "das Standard-Wiedergabegerät", "StandardAufnahme": "das Standard-Mikrofon",
        "EreignisGeraet": "das betroffene Gerät", "GeraetMitName": "Gerät mit Namen"})

# Welche Zusatzfelder ein Typ braucht (auch für den Editor)
FELDER = {"StandardGeaendert": ("Richtung",), "GeraetGetrennt": ("Richtung", "Geraet"), "GeraetVerbunden": ("Richtung", "Geraet"),
          "Aufruf": ("Text",)}
FELDER_BED = {"StandardIst": ("Richtung", "Geraet"), "StandardIstNicht": ("Richtung", "Geraet"),
              "VorherigesStandardWar": ("Richtung", "Geraet"), "EreignisGeraetIst": ("Geraet",),
              "GeraetVerbunden": ("Richtung", "Geraet"), "GeraetNichtVerbunden": ("Richtung", "Geraet"),
              "Uhrzeit": ("Von", "Bis"), "ProgrammLaeuft": ("Programm",), "ProgrammLaeuftNicht": ("Programm",)}

STANDARD = {
    "Version": 1,
    "Regeln": [
        {"Name": T("Sperren und Standby"), "Aktiv": True, "VerzoegerungMs": 0,
         "Ausloeser": [{"Typ": "Gesperrt"}, {"Typ": "Standby"}, {"Typ": "Aufruf"}], "Bedingungen": [],
         "Aktionen": [{"Typ": "Stumm", "Ziel": "Alle"}]},
        {"Name": T("Audiogerät wechselt"), "Aktiv": True, "VerzoegerungMs": 0,
         "Ausloeser": [{"Typ": "StandardGeaendert", "Richtung": "Beide"}], "Bedingungen": [],
         "Aktionen": [{"Typ": "Stumm", "Ziel": "Alle"}]}],
    "Freigaben": [], "FreigabeNachEntsperren": True}


def lade(datei):
    try:
        k = json.loads(datei.read_text(encoding="utf-8-sig"))
    except FileNotFoundError:
        return copy.deepcopy(STANDARD)
    if not isinstance(k.get("Regeln"), list):
        raise ValueError(T("regeln.json enthält keine Regeln"))
    k.setdefault("Freigaben", [])
    k.setdefault("FreigabeNachEntsperren", True)
    return k


def passt(name, filter_):
    """„Alpha|Beta“: ein Teil des Namens genügt, Groß-/Kleinschreibung egal, leer = alles."""
    teile = [t.strip().lower() for t in (filter_ or "").split("|") if t.strip()]
    return not teile or any(t in (name or "").lower() for t in teile)


def namen(filter_):
    return T(" oder ").join(T("„{0}“", t.strip()) for t in (filter_ or "").split("|") if t.strip())


def zusammenfassung(r):
    def aus(a):
        t, g = a["Typ"], namen(a.get("Geraet"))
        if t == "StandardGeaendert":
            return {"Wiedergabe": T("das Standard-Wiedergabegerät wechselt"), "Aufnahme": T("das Standard-Mikrofon wechselt")}.get(a.get("Richtung"), AUSLOESER[t])
        if t in ("GeraetGetrennt", "GeraetVerbunden") and g:
            return T("{0} getrennt wird", g) if t == "GeraetGetrennt" else T("{0} verbunden wird", g)
        if t == "Aufruf" and a.get("Text"):
            return T("AutoMute mit „{0}“ aufgerufen wird", a["Text"])
        return AUSLOESER.get(t, t)

    def bed(b):
        t, g = b["Typ"], namen(b.get("Geraet"))
        return {"StandardIst": T("das Standardgerät {0} heißt", g), "StandardIstNicht": T("das Standardgerät nicht {0} heißt", g),
                "VorherigesStandardWar": T("vorher {0} Standard war", g), "EreignisGeraetIst": T("das betroffene Gerät {0} heißt", g),
                "GeraetVerbunden": T("{0} verbunden ist", g), "GeraetNichtVerbunden": T("{0} nicht verbunden ist", g),
                "Uhrzeit": T("es zwischen {0} und {1} Uhr ist", b.get("Von"), b.get("Bis")), "ProgrammLaeuft": T("{0} läuft", namen(b.get("Programm"))),
                "ProgrammLaeuftNicht": T("{0} nicht läuft", namen(b.get("Programm")))}.get(t, BEDINGUNG.get(t, t))

    def akt(a):
        if a["Typ"] == "Warten":
            return T("{0:.0f} ms warten", a.get("Wert") or 0)
        z = namen(a.get("Geraet")) if a.get("Ziel") == "GeraetMitName" else ZIEL.get(a.get("Ziel"), "?")
        if a["Typ"] == "Lautstaerke":
            return T("{0} auf {1:.0f} % Lautstärke stellen", z, a.get("Wert") or 0)
        return T("{0} stummschalten", z) if a["Typ"] == "Stumm" else T("{0} wieder einschalten", z)

    if not r.get("Ausloeser"):
        return T("Ohne Auslöser – greift nie.")
    t = T("Wenn ") + T(" oder ").join(map(aus, r["Ausloeser"]))
    if r.get("Bedingungen"):
        t += T(", sofern ") + T(" und ").join(map(bed, r["Bedingungen"]))
    v = T("nach {0:.0f} ms ", r["VerzoegerungMs"]) if r.get("VerzoegerungMs") else ""
    return f"{t}: {v}{T(', dann ').join(map(akt, r.get('Aktionen', []))) or T('nichts tun')}."


@dataclass
class Geraet:
    id: str                 # PipeWire-Name, bleibt über Neustarts gleich
    name: str               # Beschreibung
    fluss: str              # Wiedergabe oder Aufnahme
    stumm: bool = False
    laut: float = 1.0
    anschluss: str = ""     # z. B. Kopfhörerbuchse


@dataclass
class Ereignis:
    typ: str
    fluss: str = ""
    id: str = ""
    name: str = ""
    vorher: str = ""
    text: str = ""

    def __str__(self):
        return {"Gesperrt": T("Gesperrt"), "Entsperrt": T("Entsperrt"), "Standby": T("Standby/Ruhezustand"), "Aufgewacht": T("Aufgewacht"),
                "StandardGeaendert": (T("Standard-Mikrofon: {0} → {1}", self.vorher or "–", self.name or T("kein Gerät")) if self.fluss == "Aufnahme"
                                      else T("Standard-Wiedergabe: {0} → {1}", self.vorher or "–", self.name or T("kein Gerät"))),
                "GeraetGetrennt": T("getrennt: {0}", self.name), "GeraetVerbunden": T("verbunden: {0}", self.name), "AufAkku": T("Netzteil getrennt"),
                "AufNetz": T("Netzteil angeschlossen"), "WaechterStart": T("Hintergrunddienst gestartet"),
                "Aufruf": T("Aufruf „{0}“", self.text)}.get(self.typ, self.typ)


class Regelwerk:
    """audio: geraete() -> [Geraet], standard(fluss) -> id, stumm(id, bool) -> bool, laut(id, 0..1) -> bool
    system: gesperrt (bool), am_akku (bool), programm(name) -> bool
    status: {Freigabe: stumm?} letzte Wahl des Benutzers; merker: ids, die AutoMute selbst stummgeschaltet hat."""
    SPERRZEIT = 1.5

    def __init__(self, audio, system, konf, log, status=None, merker=None, gemerkt=lambda: None):
        self.audio, self.sys, self.konf, self.log = audio, system, konf, log
        self.status, self.merker, self._gemerkt = status if status is not None else {}, merker if merker is not None else set(), gemerkt
        self._zuletzt = {}

    # ---- Kopfhörer-Freigabe ----
    def freigabe(self, name):
        """Eintrag der Freigabeliste, der zu diesem Gerät passt, sonst None. Ein Teil des Namens genügt."""
        return next((f for f in self.konf["Freigaben"] if f.strip() and f.strip().lower() in (name or "").lower()), None)

    def soll_stumm(self, name):
        return self.status.get(self.freigabe(name), False)

    def _merke(self, id_, an):
        if an != (id_ in self.merker):
            (self.merker.add if an else self.merker.discard)(id_)
            self._gemerkt()

    def fremd(self, g):
        """Jemand anders als AutoMute hat umgeschaltet: gilt als Einstellung des Benutzers."""
        f, war = self.freigabe(g.name) if g.fluss == "Wiedergabe" else None, g.id in self.merker
        self._merke(g.id, False)
        if f:
            self.status[f] = g.stumm
            self._gemerkt()
        if f or war:
            self.log((T("{0}: von außen stummgeschaltet – gilt als deine Einstellung", g.name) if g.stumm
                      else T("{0}: von außen eingeschaltet – gilt als deine Einstellung", g.name)) + (T(" und ist gespeichert") if f else ""))

    def _freigabe_anwenden(self, e):
        k = self.konf
        if not k["Freigaben"]:
            return
        if e.typ == "GeraetVerbunden" and e.fluss == "Wiedergabe" and self.freigabe(e.name):
            if self.sys.gesperrt:
                self.log(T("Freigabe: {0} -> Rechner ist gesperrt, bleibt stumm", e))
                return
            soll = self.soll_stumm(e.name)
            woher = T("wie gespeichert") if self.freigabe(e.name) in self.status else T("noch nichts gespeichert")
            self._merke(e.id, False)
            ok = self.audio.stumm(e.id, soll)
            self.log(T("Freigabe: {0} -> ", e) + (f"{T('stumm') if soll else T('Ton an')} ({woher})" if ok else T("ließ sich nicht umschalten")))
        elif e.typ in ("Entsperrt", "Aufgewacht", "WaechterStart") and k["FreigabeNachEntsperren"] and not self.sys.gesperrt:
            an = []
            for g in self.audio.geraete():
                if g.fluss == "Wiedergabe" and g.stumm and self.freigabe(g.name) and not self.soll_stumm(g.name):
                    self._merke(g.id, False)
                    if self.audio.stumm(g.id, False):
                        an.append(g.name)
            if an:
                self.log(T("Freigabe: {0} -> ", e) + T("Ton an") + ": " + ", ".join(an))

    # ---- Regeln ----
    def verarbeite(self, e):
        for r in self.konf["Regeln"]:
            if not r.get("Aktiv", True) or not any(self._ausloeser(a, e) for a in r.get("Ausloeser", [])):
                continue
            nein = self._bedingungen(r, e)
            if nein:
                self.log(T("{0}: {1} -> übersprungen ({2})", r["Name"], e, nein))
                continue
            schluessel, jetzt = (r["Name"], e.typ, e.fluss), time.monotonic()
            if jetzt - self._zuletzt.get(schluessel, -9) < self.SPERRZEIT:
                continue
            self._zuletzt[schluessel] = jetzt
            if r.get("VerzoegerungMs"):
                t = threading.Timer(r["VerzoegerungMs"] / 1000, self._spaeter, (r, e))
                t.daemon = True
                t.start()
            else:
                self.log(f"{r['Name']}: {e} -> {self.fuehre_aus(r, e)}")
        self._freigabe_anwenden(e)

    def _spaeter(self, r, e):
        nein = self._bedingungen(r, e)
        self.log(f"{r['Name']}: {e} -> " + (T("nach Verzögerung übersprungen ({0})", nein) if nein else self.fuehre_aus(r, e)))

    @staticmethod
    def _richtung(r, fluss):
        return (r or "Beide") == "Beide" or not fluss or r == fluss

    def _ausloeser(self, a, e):
        if a["Typ"] != e.typ:
            return False
        if e.typ == "StandardGeaendert":
            return self._richtung(a.get("Richtung"), e.fluss)
        if e.typ in ("GeraetGetrennt", "GeraetVerbunden"):
            return self._richtung(a.get("Richtung"), e.fluss) and passt(e.name, a.get("Geraet"))
        if e.typ == "Aufruf":
            return not (a.get("Text") or "").strip() or a["Text"].strip().lower() == e.text.lower()
        return True

    def _bedingungen(self, r, e):
        for b in r.get("Bedingungen", []):
            if not self._bedingung(b, e):
                return T("Bedingung nicht erfüllt: ") + BEDINGUNG.get(b["Typ"], b["Typ"]) + (f" {namen(b.get('Geraet') or b.get('Programm'))}").rstrip()
        return None

    def _bedingung(self, b, e):
        t, ger = b["Typ"], b.get("Geraet")
        fluesse = [f for f in ("Wiedergabe", "Aufnahme") if self._richtung(b.get("Richtung"), f)]
        if t in ("StandardIst", "StandardIstNicht"):
            alle = {g.id: g.name for g in self.audio.geraete()}
            da = any(passt(alle.get(self.audio.standard(f)), ger) for f in fluesse)
            return da == (t == "StandardIst")
        if t == "VorherigesStandardWar":
            return e.typ == "StandardGeaendert" and self._richtung(b.get("Richtung"), e.fluss) and passt(e.vorher, ger)
        if t == "EreignisGeraetIst":
            return passt(e.name, ger)
        if t in ("GeraetVerbunden", "GeraetNichtVerbunden"):
            return any(g.fluss in fluesse and passt(g.name, ger) for g in self.audio.geraete()) == (t == "GeraetVerbunden")
        if t == "Uhrzeit":
            if not all(re.fullmatch(r"\d?\d:\d\d", b.get(x) or "") for x in ("Von", "Bis")):
                return False
            von, bis, j = b["Von"].zfill(5), b["Bis"].zfill(5), time.strftime("%H:%M")
            return von <= j < bis if von <= bis else j >= von or j < bis
        if t in ("AmAkku", "AmNetz"):
            return self.sys.am_akku == (t == "AmAkku")
        if t in ("ProgrammLaeuft", "ProgrammLaeuftNicht"):
            return self.sys.programm(b.get("Programm") or "") == (t == "ProgrammLaeuft")
        return t in ("SitzungGesperrt", "SitzungEntsperrt") and self.sys.gesperrt == (t == "SitzungGesperrt")

    def _ziele(self, a, e):
        alle, z = self.audio.geraete(), a.get("Ziel", "Alle")
        return [g for g in alle if z == "Alle" or z == "Alle" + g.fluss or (z == "Standard" + g.fluss and g.id == self.audio.standard(g.fluss))
                or (z == "EreignisGeraet" and g.id == e.id) or (z == "GeraetMitName" and a.get("Geraet") and passt(g.name, a["Geraet"]))]

    def fuehre_aus(self, r, e):
        teile = []
        # Freigegebene Kopfhörer bleiben bei Sammelzielen an, außer beim Sperren, Standby und Aufruf von außen
        schuetzen = e.typ not in ("Gesperrt", "Standby", "Aufruf") and not self.sys.gesperrt
        for a in r.get("Aktionen", []):
            t, wert = a["Typ"], a.get("Wert") or 0
            if t == "Warten":
                time.sleep(min(max(wert, 0), 60000) / 1000)
                teile.append(T("{0:.0f} ms gewartet", wert))
                continue
            n, gelassen = 0, []
            for g in self._ziele(a, e):
                if t == "Stumm":
                    if schuetzen and g.fluss == "Wiedergabe" and a.get("Ziel") in ("Alle", "AlleWiedergabe", "StandardWiedergabe") and self.freigabe(g.name):
                        gelassen.append(g.name)
                        continue
                    if not g.stumm:
                        self._merke(g.id, True)     # nur, wenn AutoMute den Ton weggenommen hat
                    n += self.audio.stumm(g.id, True)
                elif t == "StummAufheben":
                    self._merke(g.id, False)
                    n += self.audio.stumm(g.id, False)
                elif t == "Lautstaerke":
                    n += self.audio.laut(g.id, min(max(wert, 0), 100) / 100)
            teile.append({"Stumm": T("{0} Gerät(e) stummgeschaltet", n), "StummAufheben": T("Stummschaltung bei {0} Gerät(en) aufgehoben", n),
                          "Lautstaerke": T("Lautstärke {0:.0f} % bei {1} Gerät(en)", wert, n)}.get(t, t)
                         + (T(" (freigegeben, bleibt an: {0})", ", ".join(gelassen)) if gelassen else ""))
        return "; ".join(teile) or T("keine Aktion")
