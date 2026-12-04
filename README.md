# Smarter Auto Combat (智能自动战斗) — Guixu: Mortal Realm (0.15.5)

A lightweight Harmony code mod for **Guixu Cultivation: Mortal Realm** (*归墟行*, AppID `5264930`, targeting `0.15.5`) that upgrades the game's built-in player auto-combat AI (`Brains.Decide`) across all 13 schools without altering manual combat, enemy AI, or underlying skill balance.

---

## Features (Player-Only)

- **Zero-Delay Opening & Sharper Movement**: Removes the 0.5s opening freeze (`OpenMin/Max = 0`), re-picks positions faster against human opponents (`0.35–0.5s`, vanilla `0.9–1.1s`), and keeps vanilla timing against beasts, whose melee lunges punish constant repositioning.
- **Tighter Target Lead**: Leads moving targets by `0.25–0.4s` instead of vanilla's `0.3–0.6s`, which over-leads strafing foes. On its own this adds roughly 3–10 points of win rate across the bench duel suites.
- **Tactical Skill Scoring (`SmartScoring`)**:
  - Prioritizes emergency heals (`HP <= 60%`), guards/shields (`HP <= 55%` or recently struck), and interrupts (`Control` skills when an enemy is winding up/charging/sealing).
  - Evaluates offensive skills by **expected damage + DPS**, **multi-hit** (`Projectile.Count`, `Flurry`, `Salvo`, `Charge`), **AoE hit count**, **combo/reaction priming**, and **fresh DoT/debuff application**.
  - Activates **Domains** early in multi-enemy or Boss encounters and prevents wasting 1/battle **Avatars** or **Talismans** on nearly-dead single targets.
  - Conserves **Focus** when running low (`< 35%`) by favoring Focus-efficient casts.
- **AoE Cluster Aiming**: In multi-enemy fights (`>= 2` foes), `Ground`, `Splash`, `Line`, and piercing `Projectile` skills aim at the predicted cluster center/line that hits the most enemies.
- **School Mechanics Tuning**:
  - **Charge (Metal)**: Strongly favors full-tier charges (`85%` calm / `80%` close / `75%` hurt) and holds through hits (`LetGoWhenHurt = false`).
  - **Beam (Light)**: Longer beam holds (`3.0–4.5s`) with shorter rest (`0.15–0.30s`) and `1.8x` lit scaling.
  - **Beat (Sword)**: `100%` on-beat discipline (`OnBeatPct = 100`) with `0.8s` hurry window.
- **Smarter Survival & Consumables**:
  - Faster dodge reactions (`85%` dodge chance, `0.05–0.12s` reaction) and automatic Dash-evade against hard CC or imminent (`< 0.35s`) threats.
  - Best-fit HP pill selection (avoids wasting large pills on minor scratches) and a Focus pill fallback below `25%` Focus.
  - Disables accidental auto-flee by default (`allowAutoFlee: false`).
- **Runtime Config (`Ctrl+F8`)**: Toggle `Enabled`, `AutoStartInBattle`, `UsePills`, `UseTalismans`, and `AllowAutoFlee` in-game; persisted to `mod/config.json`. With `Enabled` off, combat runs the unmodified vanilla AI.

---

## Headless Battle Bench A/B Results (`v0.2.0` / game `0.15.5`)

`bench/` runs the game's real `CombatWorld` + `BattleBench` simulation headlessly. Every fight is played twice with the same seed: once with the mod disabled (vanilla AI) and once enabled. Opponents always use the unmodified enemy AI. Fighters carry real tier-3 HP and Focus pills.

| Suite | Setup | Vanilla | v0.1.0 | v0.2.0 |
|---|---|---|---|---|
| **mirror** | 金丹5 vs same kit, 13 schools × 24 seeds | Win 51.0%, HP 13.3% | Win 67.3%, HP 21.4% | Win **75.3%**, HP **22.8%** |
| **cross** | 金丹5, all 156 school pairings × 2 seeds | Win 46.8%, HP 18.9% | Win 55.1%, HP 24.2% | Win **61.2%**, HP **27.5%** |
| **underdog** | 金丹5 vs 金丹6, same kit | Win 23.7%, HP 6.4% | Win 30.8%, HP 9.9% | Win **40.4%**, HP **14.0%** |
| **swarm** | 金丹5 vs four 筑基8 of mixed schools | Win 12.8%, HP 4.1% | Win 17.9%, HP 5.6% | Win **21.8%**, HP **8.7%** |
| **group3** | 金丹5 vs three 筑基8 | Win 100%, 15.3s | Win 100%, 14.5s | Win 100%, 14.8s |
| **boss** | 金丹2 vs 4 chief beasts + a 金丹1 human chief | Win 79.5%, 63.9s, HP 42.8% | Win 79.0%, 61.5s, HP 44.5% | Win 77.4%, **60.4s**, HP 43.6% |

Boss results are noisy at 3 seeds. A larger run (15 seeds, 975 fights, `--suite boss --seeds 15 --seed-base 30000`) gives vanilla 78.3% / 63.9s / HP 40.7%, v0.1.0 78.1% / 61.9s / HP 42.6%, and v0.2.0 **79.5% / 59.8s / HP 44.2%**. v0.2.0 also fixes the v0.1.0 regression against the ember tiger chief: in that 15-seed run the fire kit wins 60% (v0.1.0 27%, vanilla 47%).

Run it yourself (about 30 seconds on a desktop CPU):

```bash
dotnet build bench -c Release
GAME_DIR="$HOME/.local/share/Steam/steamapps/common/GuixuMortalRealm"
"$GAME_DIR/dotnet/dotnet" --roll-forward Major bench/bin/Release/net8.0/SmarterAutoBench.dll
# Options: --suite mirror,cross,underdog,swarm,group3,boss  --seeds N  --seed-base N
#          --quick  --smart-only  --csv out.csv  --legacy  --verify-loader  --help
```

The game's bundled .NET runtime is used because Harmony 2.4.2 does not support .NET 11.

---

## Installation

1. **Steam Workshop (Recommended)**: Subscribe to [Smarter Auto Combat on Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3850344539), then enable it in **Mods → Installed** and click **Apply & Restart**.
2. **From Source / ZIP**:
   - Build `mod/code/smarter.auto_combat.dll` (see [Building from Source](#building-from-source) below; compiled `.dll` files are excluded from git), then either:
     - Pack a `.zip` with `guixu-workshop pack` and drag it into the game's **Mods** screen (or click **Install from File**), or
     - Copy the `mod/` folder into `<GameDir>/mods/smarter.auto_combat/`.

> **Linux Native Note**: The game's bundled `0Harmony.dll` (v2.4.2) supports `.NET 8–10`. If launching natively on Linux via `run-native.sh` with system `.NET 11`, Harmony code mods require `.NET 8–10` (Windows/Proton bundles `.NET 8`).

---

## Building from Source

```bash
# Build the mod DLL (outputs to mod/code/smarter.auto_combat.dll)
# Pass -p:GameDir=/path/to/GuixuMortalRealm if installed in a non-default location
dotnet build mod/src/smarter.auto_combat.csproj -c Release

# Package distributable zip
dotnet run --project tools/workshop-uploader/GuixuWorkshopUploader.csproj -c Release -- \
  pack --mod-dir mod --out dist --json
```

See [tools/workshop-uploader/README.md](tools/workshop-uploader/README.md) for Steam Workshop CLI usage (`validate`, `pack`, `status`, `upload`). The Steam Workshop BBCode description lives in [docs/workshop-description.bbcode](docs/workshop-description.bbcode).

---

## Future Iteration Opportunities

Not in `v0.2.0`:
1. **Per-School Custom Opener Rotations**: Hardcoded or learned optimal opening sequences for specific Dual-Root / Five-Phases builds.
2. **Terrain & Wall Kiting**: Dynamic obstacle-aware kiting paths and choke-point positioning on rough terrain maps.
3. **Companion / Spirit Beast Synergy**: Coordinating player debuffs/priming with allied beast/companion cooldowns.
4. **Exact-Frame Guard/Parry Timing**: Timing `Sword Guard` or parry skills to the exact projectile arrival frame instead of reactive HP/struck heuristics.
5. **In-Game AI Profile Presets**: Multiple selectable presets in the `Ctrl+F8` panel (e.g., *Burst*, *Kite/Sustain*, *Boss*).

---

## License

MIT License — see [LICENSE](LICENSE).
