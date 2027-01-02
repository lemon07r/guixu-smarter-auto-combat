#!/usr/bin/env bash
# Boots a throwaway copy of the game on a hidden display with the given mods, opens the settings panels
# and every crafting room, and saves screenshots. Steam is off and the profile is isolated, so real saves are never touched.
# Usage: tools/ui-smoke/run.sh <zh|en> <mod-dir>...     Needs gamescope, rsync and a GPU.
set -euo pipefail
lang=$1; shift
here="$(cd "$(dirname "$0")" && pwd)"
GAME_DIR="${GUIXU_GAME_DIR:-$HOME/.local/share/Steam/steamapps/common/GuixuMortalRealm}"
W="${GUIXU_UI_SMOKE_DIR:-$HOME/.local/tmp/guixu-ui-smoke}"
user="$W/home/data/Godot/app_userdata/Xgame"
rm -rf "$W/mods" "$W/build"; mkdir -p "$W/game" "$W/mods/zz.probe/code" "$W/ws" "$W/shots" "$user"
ln -sfn "$GAME_DIR/GuixuMortalRealm.pck" "$W/game/GuixuMortalRealm.pck"
ln -sfn "$GAME_DIR/data_Xgame_windows_x86_64" "$W/game/data_Xgame_windows_x86_64"
ln -sfn "$GAME_DIR/dotnet" "$W/game/dotnet"
cp "$GAME_DIR/GuixuMortalRealm.x86_64" "$W/game/"
rsync -a --delete "$GAME_DIR/data_Xgame_linuxbsd_x86_64/" "$W/game/data_Xgame_linuxbsd_x86_64/"
python3 "$GAME_DIR/sync-native-data.py" "$W/game"
rsync -a --exclude bin --exclude obj "$here/" "$W/build/"
dotnet build "$W/build/zz.probe.csproj" -c Release -v q "-p:GameBin=$GAME_DIR/data_Xgame_windows_x86_64" "-p:OutputPath=$W/mods/zz.probe/code/"
echo '{"id":"zz.probe","name":"probe","author":"x","version":"0.0.1","description":"x","gameVersion":"2.2.4","dependencies":[]}' > "$W/mods/zz.probe/mod.json"
ids='"zz.probe"'
for dir in "$@"; do
  id="$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["id"])' "$dir/mod.json")"
  rsync -a --exclude src --exclude obj "$dir/" "$W/mods/$id/"; ids="$ids,\"$id\""
done
echo "{\"Order\":[],\"Disabled\":[],\"AcceptedCode\":[$ids]}" > "$user/mod_list.json"
rm -f "$user/mods_running.json" "$W/shots/$lang-"*
locale=zh_CN; [ "$lang" = en ] && locale=en
log="$W/run-$lang.log"
timeout -k 10 300 gamescope --backend headless -W 1920 -H 1080 -w 1920 -h 1080 -- "$here/launch.sh" "$W" "$lang" "$locale" > "$log" 2>&1 || true
grep -q 'XGAME_STEAM: suppressed' "$log" || { echo "Steam was not suppressed; see $log" >&2; exit 1; }
grep -E 'PROBE (FAIL|mod buttons|refine buttons|tray|DONE)|_ERR:' "$log" | cut -c1-300
grep -q 'PROBE DONE' "$log" && ! grep -qE 'PROBE FAIL|_ERR:' "$log" || { echo "FAILED; see $log" >&2; exit 1; }
echo "OK: look at $W/shots/$lang-*.png"
