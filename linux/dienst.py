"""Hintergrunddienst: wartet auf Sperren, Standby, Gerätewechsel und Netzteil. Fragt nichts regelmäßig ab.

Audio läuft über die PulseAudio-Schnittstelle von PipeWire in einem eigenen Faden: Bei jeder Meldung wird die
Geräteliste neu gelesen und mit der vorigen verglichen. Alle Schaltungen passieren in diesem Faden.
"""
import json
import os
import queue
import signal
import threading
import time
from pathlib import Path

import dbus
import dbus.service
import pulsectl
from gi.repository import Gio, GLib

import kern
from kern import Ereignis, Geraet, Regelwerk
from hilfen import Protokoll, eigenschaft, speichere_json
from sprache import T

NAME = "io.github.m3ph15t.AutoMute"
UPOWER = ("org.freedesktop.UPower", "/org/freedesktop/UPower", "org.freedesktop.UPower")


def lies_geraete(pulse):
    """([Geraet], {fluss: standard-id}) ohne Mitschnittquellen und Platzhalter."""
    liste, s = [], pulse.server_info()
    for fluss, art in (("Wiedergabe", pulse.sink_list()), ("Aufnahme", pulse.source_list())):
        for g in art:
            if g.name == "auto_null" or g.name.startswith("easyeffects") or g.name.endswith(".monitor") \
                    or g.proplist.get("device.class") == "monitor":
                continue
            p = g.port_active.description if g.port_active else ""
            liste.append(Geraet(g.name, g.description or g.name, fluss, bool(g.mute), g.volume.value_flat, p))
    return liste, {"Wiedergabe": s.default_sink_name, "Aufnahme": s.default_source_name}


class Audio(threading.Thread):
    RUHE_START = 5          # nach dem Start erscheinen die Geräte erst nacheinander: kein „Gerätewechsel“
    SCHUTZ = 3              # so lange nach dem Verbinden stellt WirePlumber noch alte Zustände her: nicht der Benutzer
    MITGESCHALTET = 2       # so lange nach eigenem „Ton an“ gelten andere eingeschaltete Geräte als von Plasma mitgeschaltet

    def __init__(self, log):
        super().__init__(daemon=True, name="Audio")
        self.log, self.werk, self.system = log, None, None
        self.auftraege = queue.Queue()
        self.stand, self.std, self._gesetzt, self._neu_seit = {}, {}, {}, {}
        self._ton_an = {}       # fluss: wann AutoMute zuletzt ein Gerät eingeschaltet hat
        self._p = self._wecker = None
        self._ende, self.bereit = False, threading.Event()

    # ---- von anderen Fäden ----
    def auftrag(self, f, warte=0):
        fertig = threading.Event()
        self.auftraege.put((f, fertig))
        try:
            if self._wecker:
                self._wecker.event_listen_stop()
        except Exception:
            pass
        if warte:
            fertig.wait(warte)

    # ---- Schnittstelle für das Regelwerk (nur im Audio-Faden) ----
    def geraete(self):
        return list(self.stand.values())

    def standard(self, fluss):
        return self.std.get(fluss)

    def _obj(self, id_):
        g = self.stand.get(id_)
        return g and (self._p.get_sink_by_name(id_) if g.fluss == "Wiedergabe" else self._p.get_source_by_name(id_))

    def stumm(self, id_, an):
        try:
            self._p.mute(self._obj(id_), an)
        except (pulsectl.PulseError, AttributeError):
            return False
        g, jetzt = self.stand[id_], time.monotonic()
        self._gesetzt[id_] = (an, jetzt, g.stumm != an)
        if not an:
            self._ton_an[g.fluss] = jetzt
        g.stumm = an
        return True

    def laut(self, id_, wert):
        try:
            self._p.volume_set_all_chans(self._obj(id_), wert)
        except (pulsectl.PulseError, AttributeError):
            return False
        return True

    # ---- Faden ----
    def run(self):
        while not self._ende:
            try:
                with pulsectl.Pulse("automute") as p:
                    self._p = self._wecker = p
                    self._sitzung(p)
            except (pulsectl.PulseError, OSError):
                self.bereit.set()
                self._wecker = None
                self._auftraege()               # auch ohne Ton-Dienst nicht liegen lassen
                time.sleep(3)

    def _sitzung(self, p):
        self.start_zeit = time.monotonic()
        erste = not self.stand
        liste, self.std = lies_geraete(p)
        self.stand = {g.id: g for g in liste}
        p.event_mask_set("sink", "source", "server")
        p.event_callback_set(self._ereignis)
        self.bereit.set()
        if erste:
            self.werk.verarbeite(Ereignis("WaechterStart"))
        nachsehen = 0.0
        while not self._ende:
            self._auftraege()
            frist = max(0.05, nachsehen - time.monotonic()) if nachsehen else 3600
            if self.auftraege.empty():
                p.event_listen(timeout=frist)
            time.sleep(0.02)                    # Bündel zusammengehöriger Meldungen abwarten
            nachsehen = time.monotonic() + 1 if self._vergleiche(p) else 0.0

    def _ereignis(self, ev):
        raise pulsectl.PulseLoopStop

    def _auftraege(self):
        while True:
            try:
                f, fertig = self.auftraege.get_nowait()
            except queue.Empty:
                return
            try:
                f()
            except Exception as x:
                self.log(T("Fehler: {0}", x))
            fertig.set()

    def _vergleiche(self, p):
        """Unterschiede zum letzten Stand als Ereignisse verarbeiten. True: kurz darauf noch einmal nachsehen."""
        liste, std = lies_geraete(p)
        alt, alt_std, jetzt, nochmal = self.stand, self.std, time.monotonic(), False
        self.stand, self.std = {g.id: g for g in liste}, std
        zurueck = []
        for g in liste:
            v = alt.get(g.id)
            if v is None:
                self._neu_seit[g.id] = jetzt
            elif v.stumm != g.stumm:
                soll, wann, geaendert = self._gesetzt.get(g.id, (None, -99, False))
                if not g.stumm and jetzt - self._ton_an.get(g.fluss, -99) < self.MITGESCHALTET:
                    # War in Plasma „alles stumm“ an, schaltet Plasma alle Geräte ein, sobald eines Ton bekommt
                    g.stumm = True
                    self.stumm(g.id, True)
                    if not (geaendert and jetzt - wann < 1):    # sonst evtl. nur die eigene Schaltung noch unterwegs
                        zurueck.append(g.name)
                elif jetzt - wann < 1 and soll != g.stumm:
                    g.stumm, nochmal = v.stumm, True    # eigene Schaltung ist noch unterwegs
                elif jetzt - self._neu_seit.get(g.id, -99) < self.SCHUTZ:
                    f = self.werk.freigabe(g.name) if g.fluss == "Wiedergabe" else None
                    if f and not self.system.gesperrt and g.id not in self.werk.merker and g.stumm != self.werk.soll_stumm(g.name):
                        self.stumm(g.id, self.werk.soll_stumm(g.name))
                        self.log(T("{0}: gleich nach dem Verbinden vom System umgeschaltet -> zurück wie gespeichert", g.name))
                else:
                    self.werk.fremd(g)
        if zurueck:
            self.log(T("Plasma hat beim Einschalten andere Geräte mit eingeschaltet -> wieder stumm: {0}", ", ".join(zurueck)))
        for id_, v in alt.items():
            if id_ not in self.stand:
                self._neu_seit.pop(id_, None)
                self.werk.verarbeite(Ereignis("GeraetGetrennt", v.fluss, id_, v.name))
        ruhig = jetzt - self.start_zeit < self.RUHE_START
        for fluss in ("Wiedergabe", "Aufnahme"):
            a, n = alt.get(alt_std.get(fluss)), self.stand.get(std.get(fluss))
            wie = lambda g: g and (g.id, g.anschluss)
            if wie(a) == wie(n) or ruhig:
                continue
            text = lambda g, h: "" if not g else f"{g.name} ({g.anschluss})" if h and g.id == h.id else g.name
            self.werk.verarbeite(Ereignis("StandardGeaendert", fluss, n.id if n else "", text(n, a), text(a, n)))
        for g in liste:
            if g.id not in alt:
                self.werk.verarbeite(Ereignis("GeraetVerbunden", g.fluss, g.id, g.name))
        return nochmal or any(time.monotonic() - w < self.MITGESCHALTET for w in self._ton_an.values())


class System:
    """Zustand, den die Bedingungen brauchen."""
    gesperrt = False
    am_akku = False

    @staticmethod
    def programm(filter_):
        gesucht = {t.strip().lower().removesuffix(".exe")[:15] for t in filter_.split("|") if t.strip()}
        for p in Path("/proc").iterdir():
            if p.name.isdigit():
                try:
                    if (p / "comm").read_text().strip().lower().removesuffix(".exe") in gesucht:
                        return True
                except OSError:
                    pass
        return False


class Dienst(dbus.service.Object):
    def __init__(self, daten):
        self.daten, self.schleife = daten, GLib.MainLoop()
        self.p = Protokoll(daten / "automute.log")
        log, self.sys = self.p.schreibe, System()
        self.ses, self.bus = dbus.SessionBus(), dbus.SystemBus()
        self._busname = dbus.service.BusName(NAME, self.ses, do_not_queue=True)
        super().__init__(self.ses, "/AutoMute")
        try:
            konf = kern.lade(daten / "regeln.json")
        except (OSError, ValueError) as x:
            log(T("regeln.json fehlerhaft, Standardregeln aktiv: {0}", x))
            konf = kern.copy.deepcopy(kern.STANDARD)
        st = self._json("status.json", {})
        self.audio = Audio(log)
        self.werk = Regelwerk(self.audio, self.sys, konf, log, st.get("kopfhoerer", {}), set(st.get("von_automute", [])), self._speichern)
        self.audio.werk, self.audio.system = self.werk, self.sys
        self.log = log

        # Sperren: Plasma meldet es auf dem Sitzungsbus
        try:
            o = self.ses.get_object("org.freedesktop.ScreenSaver", "/ScreenSaver")
            self.sys.gesperrt = bool(o.GetActive(dbus_interface="org.freedesktop.ScreenSaver"))
        except dbus.DBusException as x:
            log(T("Bildschirmsperre nicht erreichbar: {0}", x.get_dbus_message()))
        self.ses.add_signal_receiver(self._gesperrt, "ActiveChanged", "org.freedesktop.ScreenSaver")
        # Standby: logind wartet per Verzögerungssperre, bis stummgeschaltet ist
        self._fd = None
        self.bus.add_signal_receiver(self._schlaf, "PrepareForSleep", "org.freedesktop.login1.Manager")
        self._halte()
        self.sys.am_akku = bool(eigenschaft(self.bus, *UPOWER, "OnBattery"))
        self.bus.add_signal_receiver(self._strom, "PropertiesChanged", "org.freedesktop.DBus.Properties", UPOWER[0], UPOWER[1])
        # Regeldatei: gilt sofort nach dem Speichern
        self._wacht = Gio.File.new_for_path(str(daten)).monitor_directory(Gio.FileMonitorFlags.WATCH_MOVES, None)
        self._wacht.connect("changed", self._datei)
        self._lade_nr = 0
        for s in (signal.SIGTERM, signal.SIGINT):
            GLib.unix_signal_add(GLib.PRIORITY_DEFAULT, s, self.schleife.quit)
        log(T("Watcher gestartet – {0} Regeln aktiv", self._zahl()))

    def _zahl(self):
        r = self.werk.konf["Regeln"]
        return T("{0} von {1}", sum(x.get("Aktiv", True) for x in r), len(r))

    def _json(self, name, sonst):
        try:
            return json.loads((self.daten / name).read_text(encoding="utf-8"))
        except (OSError, ValueError):
            return sonst

    def _speichern(self):
        speichere_json(self.daten / "status.json", {"kopfhoerer": self.werk.status, "von_automute": sorted(self.werk.merker)})

    def _ereignis(self, e, warte=0):
        self.audio.auftrag(lambda: self.werk.verarbeite(e), warte)

    def _gesperrt(self, an):
        if bool(an) != self.sys.gesperrt:       # Plasma meldet auf zwei Pfaden
            self.sys.gesperrt = bool(an)
            self._ereignis(Ereignis("Gesperrt" if an else "Entsperrt"))

    def _halte(self):
        try:
            m = dbus.Interface(self.bus.get_object("org.freedesktop.login1", "/org/freedesktop/login1"), "org.freedesktop.login1.Manager")
            self._fd = m.Inhibit("sleep", "AutoMute", T("vor dem Standby stummschalten"), "delay").take()
        except dbus.DBusException as x:
            self.log(T("Standby-Verzögerung nicht möglich: {0}", x.get_dbus_message()))

    def _schlaf(self, geht):
        if geht:
            self._ereignis(Ereignis("Standby"), warte=2)
            if self._fd is not None:
                os.close(self._fd)
                self._fd = None
        else:
            self._halte()
            self._ereignis(Ereignis("Aufgewacht"))

    def _strom(self, _art, neu, _weg):
        if "OnBattery" in neu and bool(neu["OnBattery"]) != self.sys.am_akku:
            self.sys.am_akku = bool(neu["OnBattery"])
            self._ereignis(Ereignis("AufAkku" if self.sys.am_akku else "AufNetz"))

    def _datei(self, _w, a, b, _art):
        if "regeln.json" in {f.get_basename() for f in (a, b) if f}:
            if self._lade_nr:
                GLib.source_remove(self._lade_nr)
            self._lade_nr = GLib.timeout_add(400, self._neu_laden)

    def _neu_laden(self):
        self._lade_nr = 0
        try:
            k = kern.lade(self.daten / "regeln.json")
        except (OSError, ValueError) as x:
            self.log(T("regeln.json fehlerhaft, bisherige Regeln bleiben aktiv: {0}", x))
            return False
        if k != self.werk.konf:
            self.werk.konf = k
            self.log(T("Regeln neu geladen – {0} aktiv", self._zahl()))
        return False

    @dbus.service.method(NAME, in_signature="s")
    def Aufruf(self, text):
        self._ereignis(Ereignis("Aufruf", text=str(text)))

    def laufe(self):
        self.audio.start()
        self.schleife.run()
        self.log(T("Watcher beendet"))


def starte(daten):
    bus = dbus.SessionBus()
    if bus.name_has_owner(NAME):
        print(T("AutoMute läuft schon"))
        return 0
    Dienst(daten).laufe()
    return 0
