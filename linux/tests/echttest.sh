#!/bin/bash
# Live test in an isolated session: own D-Bus, own PipeWire, own folders. Real devices, the real service and the
# user's settings are not touched. Runs einrichten.sh, then lock/unlock, headphones, external call and uninstall.
# Needs pipewire, wireplumber, pipewire-pulse, pactl, dbus-run-session.
set -u
if [ "${1:-}" != innen ]; then
    T=$(mktemp -d); trap 'rm -rf "$T"' EXIT
    mkdir -m 700 "$T/run"; mkdir -p "$T/konf/wireplumber/wireplumber.conf.d" "$T/bin"
    # WirePlumber ohne echte Hardware
    echo 'wireplumber.profiles = { main = { hardware.audio = disabled, hardware.bluetooth = disabled, hardware.video-capture = disabled } }' \
        >"$T/konf/wireplumber/wireplumber.conf.d/ohne-hardware.conf"
    # Attrappe: startet den Dienst genau mit der ExecStart-Zeile der erzeugten Unit
    cat >"$T/bin/systemctl" <<'EOF'
#!/bin/bash
U=$XDG_CONFIG_HOME/systemd/user/automute.service; P=$XDG_RUNTIME_DIR/dienst.pid
halt() { [ -f "$P" ] && kill "$(cat "$P")" 2>/dev/null; rm -f "$P"; sleep 0.5; }
case "$*" in
*restart*) halt; eval "$(sed -n 's/^ExecStart=//p' "$U") >>$XDG_RUNTIME_DIR/dienst.txt 2>&1 &"; echo $! >"$P" ;;
*"disable --now"*) halt ;;
esac
EOF
    chmod +x "$T/bin/systemctl"
    env -u PIPEWIRE_REMOTE -u PULSE_SERVER GIO_USE_VFS=local XDG_RUNTIME_DIR="$T/run" XDG_CONFIG_HOME="$T/konf" XDG_DATA_HOME="$T/daten dir" \
        XDG_STATE_HOME="$T/state" AUTOMUTE_SPRACHE=en PATH="$T/bin:$PATH" dbus-run-session -- bash "${BASH_SOURCE[0]}" innen
    exit
fi

HIER=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
LOG=$XDG_CONFIG_HOME/automute/automute.log
F=0
ist() { if [ "$2" = "$3" ]; then echo "ok     $1"; else echo "FEHLER $1: $2, erwartet $3"; F=1; fi; }
ton() { pactl get-sink-mute "$1" 2>/dev/null | sed 's/Mute: //'; }
mik() { pactl get-source-mute "$1" | sed 's/Mute: //'; }
senke() { pactl load-module module-null-sink sink_name="$1" "sink_properties='device.description=\"$2\" priority.session=$3'"; }

pipewire >/dev/null 2>&1 & A=$!
sleep 1; wireplumber >/dev/null 2>&1 & B=$!
pipewire-pulse >/dev/null 2>&1 & C=$!
/usr/bin/python3 - <<'EOF' >/dev/null 2>&1 &
# Bildschirmsperre zum Fernsteuern
import dbus, dbus.service
from dbus.mainloop.glib import DBusGMainLoop
from gi.repository import GLib
DBusGMainLoop(set_as_default=True)
N = "org.freedesktop.ScreenSaver"
class S(dbus.service.Object):
    an = False
    @dbus.service.method(N, out_signature="b")
    def GetActive(self): return self.an
    @dbus.service.method(N, in_signature="b")
    def Setze(self, an): self.an = bool(an); self.ActiveChanged(an)
    @dbus.service.signal(N, signature="b")
    def ActiveChanged(self, an): pass
b = dbus.service.BusName(N, dbus.SessionBus()); s = S(dbus.SessionBus(), "/ScreenSaver"); GLib.MainLoop().run()
EOF
E=$!
trap 'systemctl --user disable --now automute; kill $E $C $B $A 2>/dev/null' EXIT
sleep 2
sperre() { dbus-send --session --print-reply --dest=org.freedesktop.ScreenSaver /ScreenSaver org.freedesktop.ScreenSaver.Setze boolean:"$1" >/dev/null; sleep 1; }

senke ls "Built-in Speakers" 1000 >/dev/null
pactl load-module module-null-sink media.class=Audio/Source/Virtual sink_name=mic "sink_properties='device.description=\"Microphone\"'" >/dev/null
sleep 1
ist "abgeschottet: nur Testgeräte" "$(pactl list sinks short | cut -f2 | paste -sd,)" ls

"$HIER/../einrichten.sh"; ist "einrichten.sh" $? 0
AM="$XDG_DATA_HOME/automute/automute.py"
sed -n 's/^Exec=//p' "$XDG_DATA_HOME/applications/automute.desktop"
desktop-file-validate "$XDG_DATA_HOME/applications/automute.desktop"; ist "Menüeintrag gültig" $? 0
systemd-analyze --user verify "$XDG_CONFIG_HOME/systemd/user/automute.service" 2>&1 | grep -i automute; ist "Unit gültig" "${PIPESTATUS[0]}" 0
sleep 7     # Ruhezeit nach dem Start
ist "Start schaltet nichts" "$(ton ls)$(mik mic)" nono

/usr/bin/python3 - "$HIER/.." "$XDG_CONFIG_HOME/automute/regeln.json" <<'EOF'
import sys; sys.path.insert(0, sys.argv[1]); sys.dont_write_bytecode = True
import kern, hilfen
k = kern.lade(__import__("pathlib").Path(sys.argv[2])); k["Freigaben"] = ["Test Headphones"]; hilfen.speichere_json(sys.argv[2], k)
EOF
sleep 1.5
ist "Regeldatei sofort neu geladen" "$(grep -c 'Rules reloaded' "$LOG")" 1

sperre true;  ist "Sperren: alles stumm" "$(ton ls)$(mik mic)" yesyes
sperre false; ist "Entsperren: bleibt stumm" "$(ton ls)$(mik mic)" yesyes
pactl set-sink-mute ls 0; sleep 1.5
M=$(senke hp "Test Headphones" 9000); sleep 3
ist "Kopfhörer sind Standard" "$(pactl get-default-sink)" hp
ist "Kopfhörer verbunden: Ton, Lautsprecher stumm" "$(ton hp)$(ton ls)" noyes
sperre true;  ist "Sperren: auch Kopfhörer stumm" "$(ton hp)" yes
sperre false; ist "Entsperren: Kopfhörer wieder an" "$(ton hp)$(ton ls)" noyes
sleep 2.5; pactl set-sink-mute hp 1; sleep 1.5
pactl unload-module "$M"; sleep 2; ist "Kopfhörer getrennt: Lautsprecher stumm" "$(ton ls)" yes
M=$(senke hp "Test Headphones" 9000); sleep 3; ist "neu verbunden: selbst stummgeschaltet bleibt stumm" "$(ton hp)" yes
pactl unload-module "$M"; sleep 2
pactl set-sink-mute ls 0; sleep 1.5
/usr/bin/python3 "$AM" Test; ist "Aufruf von außen" $? 0; sleep 1; ist "... schaltet stumm" "$(ton ls)" yes
QT_QPA_PLATFORM=offscreen timeout 4 /usr/bin/python3 "$AM"; ist "Fenster läuft" $? 124
"$HIER/../einrichten.sh"; sleep 2; ist "Aktualisieren behält Regeln" "$(grep -c 'Test Headphones' "$XDG_CONFIG_HOME/automute/regeln.json")" 1
ist "Dienst läuft wieder" "$(busctl --user list 2>/dev/null | grep -c 'io.github.m3ph15t.AutoMute')" 1
"$HIER/../einrichten.sh" entfernen
ist "entfernt" "$(find "$XDG_DATA_HOME" "$XDG_CONFIG_HOME/systemd" -name "*automute*" | wc -l)" 0
ist "Regeln bleiben" "$([ -f "$XDG_CONFIG_HOME/automute/regeln.json" ] && echo ja)" ja
echo "--- Fehlerausgabe des Dienstes:"; cat "$XDG_RUNTIME_DIR/dienst.txt"
echo "--- Log:"; cat "$LOG"
[ $F = 0 ] && echo "ALLES OK" || echo "ES GAB FEHLER"
exit $F
