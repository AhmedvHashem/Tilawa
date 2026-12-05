#!/usr/bin/env bash
set -euo pipefail
command -v gdbus >/dev/null

name=org.mpris.MediaPlayer2.com.hashem.Tilawa
player=org.mpris.MediaPlayer2.Player
log=$(mktemp)
"$@" >"$log" 2>&1 &
app=$!
cleanup() {
    kill "$app" 2>/dev/null || true
    wait "$app" 2>/dev/null || true
    cat "$log"
    rm -f "$log"
}
trap cleanup EXIT

call() {
    gdbus call --session --dest "$name" --object-path /org/mpris/MediaPlayer2 --method "$@"
}
ready=false
for attempt in {1..30}; do
    kill -0 "$app"
    if result=$(call org.freedesktop.DBus.Properties.Get "$player" PlaybackStatus 2>/dev/null); then
        [[ "$result" == *Stopped* ]]
        ready=true
        break
    fi
    sleep 1
done
[[ "$ready" == true ]]
call org.freedesktop.DBus.Properties.Set "$player" Volume '<0.5>'
result=$(call org.freedesktop.DBus.Properties.Get "$player" Volume)
[[ "$result" == *0.5* ]]
call org.mpris.MediaPlayer2.Raise
call org.mpris.MediaPlayer2.Quit
wait "$app"
