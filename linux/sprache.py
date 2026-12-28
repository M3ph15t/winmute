"""Zweisprachigkeit: Die deutschen Texte stehen im Quelltext, ENGLISCH enthält die Entsprechungen.

T("Fehler: {0}", x) liefert den Text in der Sprache der Umgebung (Deutsch oder sonst Englisch).
AUTOMUTE_SPRACHE=de|en bzw. automute.py --sprache de|en geht vor. tests/selbsttest.py meldet fehlende und überzählige Texte.
"""
import os

ENGLISCH = {
    # ----- Auslöser, Bedingungen, Aktionen -----
    "der Rechner gesperrt wird": "the PC is locked",
    "der Rechner entsperrt wird": "the PC is unlocked",
    "Standby oder Ruhezustand beginnt": "sleep or hibernation begins",
    "der Rechner aus dem Standby aufwacht": "the PC wakes from sleep",
    "das Standard-Audiogerät wechselt": "the default audio device changes",
    "ein Audiogerät getrennt wird": "an audio device is disconnected",
    "ein Audiogerät verbunden wird": "an audio device is connected",
    "das Netzteil getrennt wird": "power is unplugged",
    "das Netzteil angeschlossen wird": "power is plugged in",
    "der Hintergrunddienst startet": "the background service starts",
    "AutoMute von außen aufgerufen wird": "AutoMute is called externally",
    "das Standardgerät heißt": "the default device is named",
    "das Standardgerät nicht heißt": "the default device is not named",
    "vorher Standard war": "the previous default was",
    "das betroffene Gerät heißt": "the affected device is named",
    "verbunden ist": "this device is connected",
    "nicht verbunden ist": "this device is not connected",
    "es zwischen (Uhrzeit) ist": "the time is between",
    "der Rechner am Akku läuft": "the PC is running on battery",
    "der Rechner am Netzteil hängt": "the PC is plugged in",
    "Programm läuft": "this app is running",
    "Programm läuft nicht": "this app is not running",
    "der Rechner gesperrt ist": "the PC is locked",
    "der Rechner entsperrt ist": "the PC is unlocked",
    "stummschalten": "mute",
    "wieder einschalten": "unmute",
    "Lautstärke setzen (%)": "set volume (%)",
    "warten (ms)": "wait (ms)",
    "Wiedergabe und Mikrofon": "playback and microphone",
    "Wiedergabe": "playback",
    "Mikrofon": "microphone",
    "alle Lautsprecher und Mikrofone": "all speakers and microphones",
    "alle Wiedergabegeräte": "all playback devices",
    "alle Mikrofone": "all microphones",
    "das Standard-Wiedergabegerät": "the default playback device",
    "das Standard-Mikrofon": "the default microphone",
    "das betroffene Gerät": "the affected device",
    "Gerät mit Namen": "device named",

    # ----- Zusammenfassung einer Regel -----
    "Wenn ": "When ",
    " oder ": " or ",
    " und ": " and ",
    ", sofern ": ", if ",
    ", dann ": ", then ",
    "nach {0:.0f} ms ": "after {0:.0f} ms, ",
    "nichts tun": "do nothing",
    "Ohne Auslöser – greift nie.": "No trigger – never applies.",
    "„{0}“": "“{0}”",
    "das Standard-Wiedergabegerät wechselt": "the default playback device changes",
    "das Standard-Mikrofon wechselt": "the default microphone changes",
    "{0} getrennt wird": "{0} is disconnected",
    "{0} verbunden wird": "{0} is connected",
    "AutoMute mit „{0}“ aufgerufen wird": "AutoMute is called with “{0}”",
    "das Standardgerät {0} heißt": "the default device is named {0}",
    "das Standardgerät nicht {0} heißt": "the default device is not named {0}",
    "vorher {0} Standard war": "{0} was the default before",
    "das betroffene Gerät {0} heißt": "the affected device is named {0}",
    "{0} verbunden ist": "{0} is connected",
    "{0} nicht verbunden ist": "{0} is not connected",
    "es zwischen {0} und {1} Uhr ist": "the time is between {0} and {1}",
    "{0} läuft": "{0} is running",
    "{0} nicht läuft": "{0} is not running",
    "{0:.0f} ms warten": "wait {0:.0f} ms",
    "{0} auf {1:.0f} % Lautstärke stellen": "set {0} to {1:.0f}% volume",
    "{0} stummschalten": "mute {0}",
    "{0} wieder einschalten": "unmute {0}",

    # ----- mitgelieferte Regeln (Name bei der Anlage) -----
    "Sperren und Standby": "Lock and sleep",
    "Audiogerät wechselt": "Audio device changes",
    "Neue Regel": "New rule",

    # ----- Protokoll: Ereignisse und Regeln -----
    "Gesperrt": "Locked",
    "Entsperrt": "Unlocked",
    "Standby/Ruhezustand": "Sleep/hibernation",
    "Aufgewacht": "Woke up",
    "Standard-Wiedergabe: {0} → {1}": "Default playback: {0} → {1}",
    "Standard-Mikrofon: {0} → {1}": "Default microphone: {0} → {1}",
    "kein Gerät": "no device",
    "getrennt: {0}": "disconnected: {0}",
    "verbunden: {0}": "connected: {0}",
    "Netzteil getrennt": "Power unplugged",
    "Netzteil angeschlossen": "Power plugged in",
    "Hintergrunddienst gestartet": "Background service started",
    "Aufruf „{0}“": "Call “{0}”",
    "{0}: {1} -> übersprungen ({2})": "{0}: {1} -> skipped ({2})",
    "nach Verzögerung übersprungen ({0})": "skipped after delay ({0})",
    "Bedingung nicht erfüllt: ": "condition not met: ",
    "{0} Gerät(e) stummgeschaltet": "{0} device(s) muted",
    "Stummschaltung bei {0} Gerät(en) aufgehoben": "{0} device(s) unmuted",
    "Lautstärke {0:.0f} % bei {1} Gerät(en)": "volume {0:.0f}% on {1} device(s)",
    " (freigegeben, bleibt an: {0})": " (selected headphones, stays on: {0})",
    "{0:.0f} ms gewartet": "waited {0:.0f} ms",
    "keine Aktion": "no action",

    # ----- Protokoll: Kopfhörer -----
    "{0}: von außen stummgeschaltet – gilt als deine Einstellung": "{0}: muted externally – treated as your setting",
    "{0}: von außen eingeschaltet – gilt als deine Einstellung": "{0}: unmuted externally – treated as your setting",
    " und ist gespeichert": " and saved",
    "Freigabe: {0} -> ": "Headphones: {0} -> ",
    "Freigabe: {0} -> Rechner ist gesperrt, bleibt stumm": "Headphones: {0} -> PC is locked, stays muted",
    "wie gespeichert": "as saved",
    "noch nichts gespeichert": "nothing saved yet",
    "stumm": "muted",
    "Ton an": "sound on",
    "ließ sich nicht umschalten": "could not be switched",
    "{0}: gleich nach dem Verbinden vom System umgeschaltet -> zurück wie gespeichert": "{0}: switched by the system right after connecting -> reverted to the saved state",
    "Plasma hat beim Einschalten andere Geräte mit eingeschaltet -> wieder stumm: {0}": "Plasma unmuted other devices along with it -> muted again: {0}",

    # ----- Protokoll: Dienst -----
    "Watcher gestartet – {0} Regeln aktiv": "Watcher started – {0} rules on",
    "Watcher beendet": "Watcher stopped",
    "{0} von {1}": "{0} of {1}",
    "Regeln neu geladen – {0} aktiv": "Rules reloaded – {0} on",
    "regeln.json enthält keine Regeln": "regeln.json contains no rules",
    "regeln.json fehlerhaft, bisherige Regeln bleiben aktiv: {0}": "regeln.json is invalid, keeping the previous rules: {0}",
    "regeln.json fehlerhaft, Standardregeln aktiv: {0}": "regeln.json is invalid, using the default rules: {0}",
    "Fehler: {0}": "Error: {0}",
    "Bildschirmsperre nicht erreichbar: {0}": "Screen lock not available: {0}",
    "vor dem Standby stummschalten": "mute before sleep",
    "Standby-Verzögerung nicht möglich: {0}": "Could not delay sleep: {0}",
    "AutoMute läuft schon": "AutoMute is already running",
    "Der Hintergrunddienst läuft nicht (systemctl --user start automute).": "The background service is not running (systemctl --user start automute).",
    "an": "on",

    # ----- Oberfläche -----
    "Regeln": "Rules",
    "Kopfhörer": "Headphones",
    "Geräte": "Devices",
    "Protokoll": "Log",
    "Speichern": "Save",
    "Abbrechen": "Cancel",
    "Entfernen": "Remove",
    "Hinzufügen": "Add",
    "Bearbeiten": "Edit",
    "Löschen": "Delete",
    "Regel „{0}“ löschen?": "Delete rule “{0}”?",
    "Regel bearbeiten": "Edit rule",
    "Name der Regel": "Rule name",
    "Wenn (einer genügt)": "When (any of these)",
    "Sofern (alle müssen zutreffen)": "If (all must be true)",
    "Dann (der Reihe nach)": "Then (in order)",
    "Teil des Namens, mehrere mit |": "part of the name, separate several with |",
    "Programm, mehrere mit |": "app, separate several with |",
    "beliebiger Text": "any text",
    "Verzögerung (danach werden die Bedingungen erneut geprüft):": "Delay (conditions are checked again afterwards):",
    "regeln.json ist nicht lesbar, es werden die Standardregeln gezeigt:": "regeln.json could not be read, showing the default rules:",
    "Hintergrunddienst läuft.": "Background service is running.",
    "Hintergrunddienst läuft nicht (systemctl --user start automute).": "Background service is not running (systemctl --user start automute).",
    "Häkchen = Ton an. Was du hier umschaltest, gilt als deine Einstellung. In Regeln genügt ein Teil des Namens.":
        "Checked = sound on. Whatever you switch here counts as your setting. In rules, part of the name is enough.",
    "   (Standard)": "   (default)",
    "   – Mikrofon": "   – microphone",
    "   (verbunden)": "   (connected)",
    "Ausgewählte Kopfhörer behalten ihren letzten Zustand: Nach dem Verbinden haben sie Ton, außer du hast sie zuletzt selbst "
    "stummgeschaltet. Regeln für „alle Geräte“ lassen sie an. Beim Sperren und im Standby werden auch sie stumm.":
        "Selected headphones keep their last state: they have sound after connecting, unless you last muted them yourself. "
        "Rules for “all devices” leave them on. On lock and sleep they are muted as well.",
    "Nach dem Entsperren und Anmelden wieder Ton": "Sound back on after unlocking and signing in",
    "Noch keine Einträge.": "No entries yet.",
}


def ist_deutsch(umgebung):
    """Reihenfolge wie bei gettext; ohne Angabe Englisch."""
    for name in ("AUTOMUTE_SPRACHE", "LANGUAGE", "LC_ALL", "LC_MESSAGES", "LANG"):
        if umgebung.get(name):
            return umgebung[name].lower().startswith("de")
    return False


DEUTSCH = ist_deutsch(os.environ)


def T(deutsch, *werte):
    text = deutsch if DEUTSCH else ENGLISCH.get(deutsch, deutsch)
    return text.format(*werte) if werte else text


def Td(texte):
    """Auswahlliste {Schlüssel: Text} übersetzen."""
    return {k: T(t) for k, t in texte.items()}
