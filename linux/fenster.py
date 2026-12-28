"""Einstellungen von AutoMute: Regeln, Kopfhörer, Geräte, Protokoll."""
import copy
import subprocess

import pulsectl
from PySide6.QtCore import QFileSystemWatcher, QLibraryInfo, Qt, QTimer, QTranslator
from PySide6.QtGui import QIcon
from PySide6.QtWidgets import (QApplication, QCheckBox, QComboBox, QDialog, QDialogButtonBox, QDoubleSpinBox, QFrame, QGridLayout,
                               QHBoxLayout, QLabel, QLineEdit, QMessageBox, QPlainTextEdit, QPushButton, QScrollArea, QTabWidget,
                               QVBoxLayout, QWidget)

import kern
from dienst import lies_geraete
from hilfen import speichere_json
from sprache import DEUTSCH, T


def grau(t):
    l = QLabel(t, wordWrap=True)
    l.setForegroundRole(l.foregroundRole().PlaceholderText)
    return l


def leere(layout):
    while layout.count():
        w = layout.takeAt(0).widget()
        if w:
            w.setParent(None)
            w.deleteLater()


def auswahl(texte, wert, geaendert):
    c = QComboBox()
    for k, t in texte.items():
        c.addItem(t, k)
    c.setCurrentIndex(max(0, c.findData(wert)))
    c.activated.connect(lambda _: geaendert(c.currentData()))
    return c


class Teil(QFrame):
    """Eine Zeile im Regel-Editor: Typ und die Felder, die dieser Typ braucht."""

    def __init__(self, art, d, weg):
        super().__init__()
        self.art, self.d = art, d
        self.setFrameShape(QFrame.Shape.StyledPanel)
        self.z = QHBoxLayout(self)
        self.weg = weg
        self._baue()

    def _baue(self):
        leere(self.z)
        d, texte = self.d, {"Ausloeser": kern.AUSLOESER, "Bedingungen": kern.BEDINGUNG, "Aktionen": kern.AKTION}[self.art]
        self.z.addWidget(auswahl(texte, d["Typ"], lambda w: (d.__setitem__("Typ", w), self._baue())))
        t = d["Typ"]
        if self.art == "Aktionen":
            felder = ("Wert",) if t == "Warten" else ("Ziel",) + (("Geraet",) if d.get("Ziel") == "GeraetMitName" else ()) + (("Wert",) if t == "Lautstaerke" else ())
        else:
            felder = (kern.FELDER if self.art == "Ausloeser" else kern.FELDER_BED).get(t, ())
        for f in felder:
            if f == "Richtung":
                w = auswahl(kern.RICHTUNG, d.setdefault(f, "Beide"), lambda v: d.__setitem__("Richtung", v))
            elif f == "Ziel":
                w = auswahl(kern.ZIEL, d.setdefault(f, "Alle"), lambda v: (d.__setitem__("Ziel", v), self._baue()))
            elif f == "Wert":
                w = QDoubleSpinBox(decimals=0, maximum=100 if t == "Lautstaerke" else 60000)
                w.setSuffix(" %" if t == "Lautstaerke" else " ms")
                w.setValue(d.setdefault(f, 0) or 0)
                w.valueChanged.connect(lambda v: d.__setitem__("Wert", v))
            else:
                w = QLineEdit(d.setdefault(f, {"Von": "22:00", "Bis": "07:00"}.get(f, "")) or "")
                w.setPlaceholderText({"Geraet": T("Teil des Namens, mehrere mit |"), "Programm": T("Programm, mehrere mit |"), "Text": T("beliebiger Text")}.get(f, ""))
                w.textChanged.connect(lambda v, f=f: d.__setitem__(f, v))
            self.z.addWidget(w)
        self.z.addStretch()
        b = QPushButton(T("Entfernen"))
        b.clicked.connect(lambda: self.weg(self))
        self.z.addWidget(b)


class Editor(QDialog):
    def __init__(self, eltern, regel):
        super().__init__(eltern)
        self.r = r = copy.deepcopy(regel)
        self.setWindowTitle(T("Regel bearbeiten"))
        self.resize(820, 560)
        v, innen = QVBoxLayout(self), QWidget()
        name = QLineEdit(r["Name"], placeholderText=T("Name der Regel"))
        name.textChanged.connect(lambda t: r.__setitem__("Name", t))
        v.addWidget(name)
        rolle = QScrollArea(widgetResizable=True)
        rolle.setWidget(innen)
        v.addWidget(rolle)
        k = QVBoxLayout(innen)
        for art, titel, neu in (("Ausloeser", T("Wenn (einer genügt)"), {"Typ": "Gesperrt"}), ("Bedingungen", T("Sofern (alle müssen zutreffen)"), {"Typ": "SitzungEntsperrt"}),
                                ("Aktionen", T("Dann (der Reihe nach)"), {"Typ": "Stumm", "Ziel": "Alle"})):
            k.addWidget(QLabel(f"<b>{titel}</b>"))
            kasten = QVBoxLayout()
            k.addLayout(kasten)
            for d in r.setdefault(art, []):
                self._teil(kasten, art, d)
            b = QPushButton(T("Hinzufügen"))
            b.clicked.connect(lambda _=0, a=art, n=neu, ka=kasten: (r[a].append(d := dict(n)), self._teil(ka, a, d)))
            k.addWidget(b, alignment=Qt.AlignmentFlag.AlignLeft)
        z = QHBoxLayout()
        z.addWidget(QLabel(T("Verzögerung (danach werden die Bedingungen erneut geprüft):")))
        s = QDoubleSpinBox(decimals=0, maximum=600000, singleStep=100, suffix=" ms", value=r.get("VerzoegerungMs") or 0)
        s.valueChanged.connect(lambda w: r.__setitem__("VerzoegerungMs", w))
        z.addWidget(s)
        z.addStretch()
        k.addLayout(z)
        k.addStretch()
        kn = QDialogButtonBox(QDialogButtonBox.StandardButton.Save | QDialogButtonBox.StandardButton.Cancel)
        kn.button(QDialogButtonBox.StandardButton.Save).setText(T("Speichern"))
        kn.button(QDialogButtonBox.StandardButton.Cancel).setText(T("Abbrechen"))
        kn.accepted.connect(self.accept)
        kn.rejected.connect(self.reject)
        v.addWidget(kn)

    def _teil(self, kasten, art, d):
        def weg(t):
            self.r[art][:] = [x for x in self.r[art] if x is not t.d]
            t.setParent(None)
            t.deleteLater()
        kasten.addWidget(Teil(art, d, weg))


class Fenster(QTabWidget):
    def __init__(self, daten):
        super().__init__()
        self.daten, self.datei = daten, daten / "regeln.json"
        try:
            self.k = kern.lade(self.datei)
        except (OSError, ValueError) as x:
            QMessageBox.warning(None, "AutoMute", T("regeln.json ist nicht lesbar, es werden die Standardregeln gezeigt:") + f"\n{x}")
            self.k = copy.deepcopy(kern.STANDARD)
        self.setWindowTitle("AutoMute")
        self.setWindowIcon(QIcon.fromTheme("audio-volume-muted"))
        self.resize(760, 620)
        self.seiten = {n: self._seite(t) for n, t in (("Regeln", T("Regeln")), ("Kopfhörer", T("Kopfhörer")), ("Geräte", T("Geräte")))}
        self.log = QPlainTextEdit(readOnly=True)
        self.addTab(self.log, T("Protokoll"))
        self.regeln()
        self.audio()
        self.protokoll()
        self._wacht = QFileSystemWatcher([str(daten)], self)
        self._wacht.directoryChanged.connect(self.protokoll)
        self._uhr = QTimer(self, interval=2000, timeout=lambda: (self.audio(), self.protokoll()))
        self._uhr.start()

    def _seite(self, titel):
        innen, rolle = QWidget(), QScrollArea(widgetResizable=True)
        rolle.setFrameShape(QFrame.Shape.NoFrame)
        rolle.setWidget(innen)
        self.addTab(rolle, titel)
        v = QVBoxLayout(innen)
        v.setAlignment(Qt.AlignmentFlag.AlignTop)
        return v

    def speichern(self):
        speichere_json(self.datei, self.k)      # der Dienst lädt die Datei sofort neu

    # ---- Regeln ----
    def regeln(self):
        v = self.seiten["Regeln"]
        leere(v)
        an = subprocess.run(["systemctl", "--user", "is-active", "automute.service"], capture_output=True, text=True).stdout.strip() == "active"
        v.addWidget(grau(T("Hintergrunddienst läuft.") if an else T("Hintergrunddienst läuft nicht (systemctl --user start automute).")))
        for r in self.k["Regeln"]:
            f = QFrame()
            f.setFrameShape(QFrame.Shape.StyledPanel)
            g = QGridLayout(f)
            c = QCheckBox(r["Name"], checked=r.get("Aktiv", True))
            c.toggled.connect(lambda an, r=r: (r.__setitem__("Aktiv", an), self.speichern()))
            b, x = QPushButton(T("Bearbeiten")), QPushButton(T("Löschen"))
            b.clicked.connect(lambda _=0, r=r: self._bearbeite(r))
            x.clicked.connect(lambda _=0, r=r: self._loesche(r))
            g.addWidget(c, 0, 0)
            g.addWidget(b, 0, 1)
            g.addWidget(x, 0, 2)
            g.addWidget(grau(kern.zusammenfassung(r)), 1, 0, 1, 3)
            g.setColumnStretch(0, 1)
            v.addWidget(f)
        b = QPushButton(T("Neue Regel"))
        b.clicked.connect(lambda: self._bearbeite(None))
        v.addWidget(b, alignment=Qt.AlignmentFlag.AlignLeft)

    def _bearbeite(self, r):
        d = Editor(self, r or {"Name": T("Neue Regel"), "Aktiv": True, "VerzoegerungMs": 0, "Ausloeser": [], "Bedingungen": [], "Aktionen": []})
        if d.exec():
            if r is None:
                self.k["Regeln"].append(d.r)
            else:
                r.clear()
                r.update(d.r)
            self.speichern()
            self.regeln()

    def _loesche(self, r):
        if QMessageBox.question(self, "AutoMute", T("Regel „{0}“ löschen?", r["Name"])) == QMessageBox.StandardButton.Yes:
            self.k["Regeln"] = [x for x in self.k["Regeln"] if x is not r]
            self.speichern()
            self.regeln()

    # ---- Geräte und Kopfhörer ----
    def audio(self):
        try:
            with pulsectl.Pulse("automute-fenster") as p:
                liste, std = lies_geraete(p)
        except pulsectl.PulseError:
            liste, std = [], {}
        bild = ([(g.id, g.name, g.stumm, g.id == std.get(g.fluss)) for g in liste], list(self.k["Freigaben"]))
        if bild == getattr(self, "_bild", None):
            return
        self._bild = bild
        v = self.seiten["Geräte"]
        leere(v)
        v.addWidget(grau(T("Häkchen = Ton an. Was du hier umschaltest, gilt als deine Einstellung. In Regeln genügt ein Teil des Namens.")))
        for g in liste:
            c = QCheckBox(g.name + (T("   (Standard)") if g.id == std.get(g.fluss) else "") + ("" if g.fluss == "Wiedergabe" else T("   – Mikrofon")), checked=not g.stumm)
            c.toggled.connect(lambda an, g=g: self._schalte(g, not an))
            v.addWidget(c)
        v = self.seiten["Kopfhörer"]
        leere(v)
        v.addWidget(grau(T("Ausgewählte Kopfhörer behalten ihren letzten Zustand: Nach dem Verbinden haben sie Ton, außer du hast sie zuletzt selbst "
                         "stummgeschaltet. Regeln für „alle Geräte“ lassen sie an. Beim Sperren und im Standby werden auch sie stumm.")))
        frei = self.k["Freigaben"]
        for f in frei:
            da = any(g.fluss == "Wiedergabe" and f.lower() in g.name.lower() for g in liste)
            c = QCheckBox(f + (T("   (verbunden)") if da else ""), checked=True)
            c.toggled.connect(lambda an, f=f: self._frei(f, an))
            v.addWidget(c)
        for g in liste:
            if g.fluss == "Wiedergabe" and not any(f.lower() in g.name.lower() for f in frei):
                c = QCheckBox(g.name)
                c.toggled.connect(lambda an, n=g.name: self._frei(n, an))
                v.addWidget(c)
        c = QCheckBox(T("Nach dem Entsperren und Anmelden wieder Ton"), checked=self.k["FreigabeNachEntsperren"])
        c.toggled.connect(lambda an: (self.k.__setitem__("FreigabeNachEntsperren", an), self.speichern()))
        v.addSpacing(12)
        v.addWidget(c)

    def _frei(self, name, an):
        self.k["Freigaben"] = [f for f in self.k["Freigaben"] if f != name] + ([name] if an else [])
        self.speichern()
        QTimer.singleShot(0, self.audio)

    @staticmethod
    def _schalte(g, stumm):
        try:
            with pulsectl.Pulse("automute-fenster") as p:
                p.mute(p.get_sink_by_name(g.id) if g.fluss == "Wiedergabe" else p.get_source_by_name(g.id), stumm)
        except pulsectl.PulseError:
            pass

    def protokoll(self, *_):
        try:
            t = "\n".join(reversed((self.daten / "automute.log").read_text(encoding="utf-8").splitlines()[-300:]))
        except OSError:
            t = T("Noch keine Einträge.")
        if t != self.log.toPlainText():
            self.log.setPlainText(t)


def zeige(daten):
    app = QApplication([])
    t = QTranslator(app)                    # Ja/Nein in Rückfragen auf Deutsch
    if DEUTSCH and t.load("qtbase_de", QLibraryInfo.path(QLibraryInfo.LibraryPath.TranslationsPath)):
        app.installTranslator(t)
    app.setApplicationName("AutoMute")
    app.setDesktopFileName("automute")
    f = Fenster(daten)
    f.show()
    return app.exec()
