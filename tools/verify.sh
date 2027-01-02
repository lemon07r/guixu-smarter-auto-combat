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
# Players on the default branch get this same DLL, so its game members must also exist in an older build.
# The Linux data folder usually holds one; set GUIXU_COMPAT_BIN to use another.
COMPAT_BIN="${GUIXU_COMPAT_BIN:-$GAME_DIR/data_Xgame_linuxbsd_x86_64}"
run --check-refs "$GAME_BIN" "$COMPAT_BIN"
if cmp -s "$GAME_BIN/Xgame.dll" "$COMPAT_BIN/Xgame.dll"; then
  echo "WARNING: $COMPAT_BIN is the same build; older game versions were not checked." >&2
fi
[ $# -eq 0 ] || run --verify-loader "$PWD/mod" "$@"
echo "OK: $(grep -oE '"Xgame/[^"]+"' "$GAME_BIN/Xgame.deps.json" | head -1)"
