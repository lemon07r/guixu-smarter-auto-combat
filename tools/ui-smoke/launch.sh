#!/usr/bin/env bash
# Called by run.sh inside gamescope: <work dir> <zh|en> <locale>
W=$1
exec env -i PATH=/usr/bin LANG=C.UTF-8 DISPLAY="$DISPLAY" XDG_RUNTIME_DIR="$XDG_RUNTIME_DIR" \
  HOME="$W/home" XDG_DATA_HOME="$W/home/data" XDG_CONFIG_HOME="$W/home/config" XDG_CACHE_HOME="$W/home/cache" \
  XGAME_STEAM_DISABLED=1 XGAME_MODS_DIR="$W/mods" XGAME_WORKSHOP_DISK_DIR="$W/ws" XGAME_CAPTURE_LOCALE="$3" \
  DOTNET_ROOT="$W/game/dotnet" LD_PRELOAD=libgcc_s.so.1 PROBE_DIR="$W/shots" PROBE_LANG="$2" PROBE_SAVE="${PROBE_SAVE:-}" \
  "$W/game/GuixuMortalRealm.x86_64" --display-driver x11 --rendering-driver vulkan --audio-driver Dummy --resolution "${GUIXU_UI_SIZE:-1920x1080}"
