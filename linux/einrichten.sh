#!/bin/bash
# Sets up AutoMute for the current user (no root needed), or removes it.
#   ./einrichten.sh             install or update
#   ./einrichten.sh entfernen   uninstall (rules and log are kept); "uninstall" works too
set -euo pipefail

QUELLE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
DATEN=${XDG_DATA_HOME:-$HOME/.local/share}
KONF=${XDG_CONFIG_HOME:-$HOME/.config}
ZIEL=$DATEN/automute
DIENST=$KONF/systemd/user/automute.service
MENUE=$DATEN/applications/automute.desktop
TEILE=(automute.py dienst.py fenster.py hilfen.py kern.py sprache.py)

case "${LC_ALL:-${LC_MESSAGES:-${LANG:-}}}" in de*) DE=1 ;; *) DE= ;; esac
sag() { if [ -n "$DE" ]; then echo "$1"; else echo "$2"; fi; }

case "${1:-}" in
"") ;;
entfernen | uninstall)
    systemctl --user disable --now automute.service 2>/dev/null || true
    rm -f "$DIENST" "$MENUE"
    for t in "${TEILE[@]}"; do rm -f "$ZIEL/$t"; done
    rm -rf "$ZIEL/__pycache__"
    rmdir "$ZIEL" 2>/dev/null || true
    systemctl --user daemon-reload
    sag "AutoMute ist entfernt. Regeln und Protokoll bleiben in $KONF/automute." \
        "AutoMute has been removed. Rules and log are kept in $KONF/automute."
    exit 0
    ;;
*)
    sed -n '2,4s/^# \{0,1\}//p' "${BASH_SOURCE[0]}"
    exit 2
    ;;
esac

FEHLT=()
for m in dbus gi pulsectl PySide6.QtWidgets; do
    /usr/bin/python3 -c "import $m" 2>/dev/null || FEHLT+=("$m")
done
if [ ${#FEHLT[@]} -gt 0 ]; then
    sag "Es fehlen Python-Module: ${FEHLT[*]}. Pakete:" "Missing Python modules: ${FEHLT[*]}. Packages:"
    echo "  Arch:   sudo pacman -S python-dbus python-gobject python-pulsectl pyside6"
    echo "  Debian: sudo apt install python3-dbus python3-gi python3-pulsectl python3-pyside6.qtwidgets"
    echo "  Fedora: sudo dnf install python3-dbus python3-gobject python3-pulsectl python3-pyside6"
    exit 1
fi

mkdir -p "$ZIEL" "$(dirname "$DIENST")" "$(dirname "$MENUE")"
for t in "${TEILE[@]}"; do install -m 644 "$QUELLE/$t" "$ZIEL/$t"; done
chmod 755 "$ZIEL/automute.py"

cat >"$DIENST" <<EOF
[Unit]
Description=AutoMute (mutes speakers and microphones by rules)
PartOf=graphical-session.target
After=graphical-session.target

[Service]
ExecStart=/usr/bin/python3 "$ZIEL/automute.py" --watch
Restart=on-failure
RestartSec=5

[Install]
WantedBy=graphical-session.target
EOF

cat >"$MENUE" <<EOF
[Desktop Entry]
Type=Application
Name=AutoMute
Comment=Mute speakers and microphones by rules
Comment[de]=Lautsprecher und Mikrofone nach Regeln stummschalten
Exec=/usr/bin/python3 "$ZIEL/automute.py"
Icon=audio-volume-muted
Categories=AudioVideo;Audio;
StartupWMClass=automute
EOF

systemctl --user daemon-reload
systemctl --user enable automute.service
systemctl --user restart automute.service
sag "AutoMute läuft. Einstellungen: Startmenü > AutoMute. Regeln und Protokoll: $KONF/automute" \
    "AutoMute is running. Settings: application menu > AutoMute. Rules and log: $KONF/automute"
