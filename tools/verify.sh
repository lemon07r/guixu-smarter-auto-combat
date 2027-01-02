#!/usr/bin/env bash
# Build, test and loader-check this mod against the installed game. Extra mod folders are loaded together with it.
# Usage: tools/verify.sh [other-mod-dir ...]
set -euo pipefail
cd "$(dirname "$0")/.."
GAME_DIR="${GUIXU_GAME_DIR:-$HOME/.local/share/Steam/steamapps/common/GuixuMortalRealm}"
GAME_BIN="${GUIXU_GAME_BIN:-$GAME_DIR/data_Xgame_windows_x86_64}"
[ "$(sha256sum < mod/config.json | cut -d' ' -f1)" = a751bf5f86791fecaf6bc7baf9a394b41bbb043fa1fb192ddccd24b4e8e0b8a5 ] || {
  echo "mod/config.json differs from the shipped default. Steam would overwrite players' settings." >&2; exit 1; }
props=("-p:GameDir=$GAME_DIR" "-p:GameBin=${GAME_BIN%/}/")
dotnet build mod/src/smarter.auto_combat.csproj -c Release -v q "${props[@]}"
dotnet build bench/SmarterAutoBench.csproj -c Release -v q "${props[@]}"
run() { "$GAME_DIR/dotnet/dotnet" --roll-forward Major bench/bin/Release/net8.0/SmarterAutoBench.dll "$@"; }
run --self-test
run --verify-loader "$PWD/mod"
run --check-refs "$GAME_BIN" "$PWD/mod" "$@"
# Players on an older branch get the same DLLs. Older branches are best effort, so gaps there only warn.
# The Linux data folder usually holds an older build; set GUIXU_COMPAT_BIN to use another.
COMPAT_BIN="${GUIXU_COMPAT_BIN:-$GAME_DIR/data_Xgame_linuxbsd_x86_64}"
if [ -f "$COMPAT_BIN/Xgame.dll" ] && ! cmp -s "$GAME_BIN/Xgame.dll" "$COMPAT_BIN/Xgame.dll"; then
  run --check-refs "$COMPAT_BIN" "$PWD/mod" "$@" || echo "WARNING: some features will not work on the older build in $COMPAT_BIN." >&2
else
  echo "WARNING: no older game build in $COMPAT_BIN, so older versions were not checked." >&2
fi
for dir in "$@"; do
  [ ! -f "$dir/src/OldGameNotice.cs" ] || cmp mod/src/OldGameNotice.cs "$dir/src/OldGameNotice.cs"
done
[ $# -eq 0 ] || run --verify-loader "$PWD/mod" "$@"
echo "OK: $(grep -oE '"Xgame/[^"]+"' "$GAME_BIN/Xgame.deps.json" | head -1)"
