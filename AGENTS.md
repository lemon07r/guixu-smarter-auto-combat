# AGENTS.md: Smarter Combat (`smarter.auto_combat`)

Harmony code mod for Guixu. Improves the game's own auto-combat AI and adds small conveniences. `F8` opens settings.

## Layout

- `mod/src/SmarterAutoMod.cs`: entry point, hotkey, installs each feature separately.
- `SmartCombatPatches.cs`, `SmartBrainFactory.cs`: player AI. Hooks on `Brains` and `CombatWorld`, and the tuned `BrainSpec`.
- `DodgeCasting.cs`: dodging during casts and attacking while dodging. Binds separately, so it can fail alone.
- `AutoHandoff.cs`: Auto-Start, and Tactical Pause during auto. Both hook `BattleScreen`.
- `GameCompat.cs`: game members whose signature differs between the default branch and `bugbeta`.
- `OldGameNotice.cs`: main-menu note shown while the game is older than the mod.
- `StageAccess.cs`: every reflected combat member. Game updates usually break here first.
- `Economy.cs`, `SmartPetAi.cs`, `SmartTaming.cs`: consumable and mana saving, allied AI, auto-tame.
- `TreasureCaches.cs`: Reveal Treasure Caches (`隐藏宝箱常显`), independent of the combat AI.
- `AutoChat.cs`, `AutoGifts.cs`, `AutoPet.cs`, `SmarterAutoPanel.cs`, `ModConfig.cs`: conveniences, panel, settings.
- `bench/`: `--self-test`, paired fights (vanilla and modded on the same seed), `--pet-bench`, `--verify-loader`.

## Changing the AI

Keep a change only if paired fights show a gain on seeds that were not used for tuning. Tune on `--seed-base 10001` or `20001`, then confirm on `50000`. `730001` was used for the v0.10.0 figures and `910001` for v0.11.0; pick a new base for the next release. Check all four `--loadout`s and `--suite volley`, which is not in the default list. Tried on 2.2.3 and dropped: `HoldGround` for the player (+0.2 points of win rate, within noise).

## Build and verify

```bash
tools/verify.sh                                  # build, tests, loader check
tools/verify.sh ../crafting-optimizer/mod ../clear-choices/mod   # and all three mods together
```

- Benches run on the game's bundled .NET 10 (`$GAME_DIR/dotnet/dotnet`). System .NET 11 breaks Harmony 2.4.2.
- Steam updates `data_Xgame_windows_x86_64/`. The Linux data folder can be several versions old, so never build against it.
- Only the latest `bugbeta` branch is supported, and the Workshop pages say so. Workshop still ships one DLL to every branch, so older branches are best effort: `verify.sh` fails on game members missing from the current build and only warns about an older one (the Linux data folder, or `GUIXU_COMPAT_BIN`). Wrap cheap gaps in `GameCompat.cs`; leave features the old game lacks.
- `OldGameNotice.cs` is the same file in all three mods. It compares the game with `gameVersion` in `mod.json`, so set that to the tested version on each release. When the default branch reaches `bugbeta`, it goes quiet by itself. `GameCompat.cs` can then be replaced with direct calls, but nothing breaks if it stays.
- `mod/config.json` is git-ignored but ships in the package. Keep it byte-identical to the last release; players edit that same file. `verify.sh` checks the hash.
- The headless checks cannot see a UI hook that binds but finds no node to attach to. After UI changes or a game patch, run `tools/ui-smoke/run.sh zh <mod-dir>...` (then `en`) and look at the screenshots.
- After a game patch, read `$GAME_DIR/modding/changes/`, run `verify.sh`, then fix whatever the loader check reports. A hook that binds can still be semantically wrong, so check the decompiled method too.

## Rules

- Mod ID, Workshop ID, hotkeys and opt-in defaults are fixed. Workshop titles are Chinese first.
- All player text is bilingual.
- One failed hook must disable only its own feature.
- Commits carry no AI attribution. Release with `better-auto/tools/workshop-uploader` and always update the existing Workshop item.
