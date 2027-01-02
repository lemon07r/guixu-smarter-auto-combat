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
game="$(grep -oE '"Xgame/[^"]+"' "$GAME_DIR/data_Xgame_windows_x86_64/Xgame.deps.json" | head -1 | tr -d '"' | cut -d/ -f2)"
echo '{"id":"zz.probe","name":"probe","author":"x","version":"0.0.1","description":"x","gameVersion":"'"$game"'","dependencies":[]}' > "$W/mods/zz.probe/mod.json"
ids='"zz.probe"'
for dir in "$@"; do
  id="$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["id"])' "$dir/mod.json")"
  rsync -a --exclude src --exclude obj "$dir/" "$W/mods/$id/"; ids="$ids,\"$id\""
done
echo "{\"Order\":[],\"Disabled\":[],\"AcceptedCode\":[$ids]}" > "$user/mod_list.json"
rm -f "$user/mods_running.json" "$W/shots/$lang-"*
# GUIXU_UI_SAVE=<copy of a save file>: migrate, reload and compare that instead of opening rooms and fighting.
rm -rf "$user/saves"
if [ -n "${GUIXU_UI_SAVE:-}" ]; then
  mkdir -p "$user/saves/mods"; cp --no-preserve=mode "$GUIXU_UI_SAVE" "$user/saves/mods/manual-1.json"; export PROBE_SAVE=1
fi
# GUIXU_UI_SIZE=2560x1080 tests another screen size.
size="${GUIXU_UI_SIZE:-1920x1080}"; width="${size%x*}"; height="${size#*x}"
[ -n "${GUIXU_UI_SIZE:-}" ] && python3 - "$user/settings.json" "$width" "$height" <<'E'
import json,os,sys
p,w,h=sys.argv[1:]; s=json.load(open(p)) if os.path.exists(p) else {"schemaVersion":1}
s.update(windowMode=0,windowWidth=int(w),windowHeight=int(h)); json.dump(s,open(p,"w"))
E
locale=zh_CN; [ "$lang" = en ] && locale=en
log="$W/run-$lang.log"
timeout -k 10 600 gamescope --backend headless -W "$width" -H "$height" -w "$width" -h "$height" -- "$here/launch.sh" "$W" "$lang" "$locale" > "$log" 2>&1 || true
grep -q 'XGAME_STEAM: suppressed' "$log" || { echo "Steam was not suppressed; see $log" >&2; exit 1; }
grep -E 'PROBE (FAIL|mod buttons|refine buttons|tray|battle|save|DONE)|_ERR:' "$log" | cut -c1-900
grep -q 'PROBE DONE' "$log" && ! grep -qE 'PROBE FAIL|_ERR:' "$log" || { echo "FAILED; see $log" >&2; exit 1; }
echo "OK: look at $W/shots/$lang-*.png"
