# Smarter Auto Combat (智能自动战斗) — Guixu: Mortal Realm (0.15.5)

A lightweight Harmony code mod for **Guixu Cultivation: Mortal Realm** (*归墟行*, AppID `5264930`, targeting `0.15.5`) that upgrades the game's built-in player auto-combat AI (`Brains.Decide`) across all 13 schools without altering manual combat, enemy AI, or underlying skill balance.

---

## Features (Player-Only)

- **Zero-Delay Opening & Faster Decisions**: Removes the 0.5s opening freeze (`OpenMin/Max = 0`) and tightens target/position repicking (`0.45–0.65s`).
- **Tactical Skill Scoring (`SmartScoring`)**:
  - Prioritizes emergency heals (`HP <= 60%`), guards/shields (`HP <= 55%` or recently struck), and interrupts (`Control` skills when an enemy is winding up/charging/sealing).
  - Evaluates offensive skills by **expected damage + DPS**, **multi-hit** (`Projectile.Count`, `Flurry`, `Salvo`, `Charge`), **AoE hit count**, **combo/reaction priming**, and **fresh DoT/debuff application**.
  - Activates **Domains** early in multi-enemy or Boss encounters and prevents wasting 1/battle **Avatars** or **Talismans** on nearly-dead single targets.
  - Conserves **Focus** when running low (`< 35%`) by favoring Focus-efficient casts.
- **AoE Cluster Aiming**: In multi-enemy fights (`>= 2` foes), `Ground`, `Splash`, `Line`, and piercing `Projectile` skills aim at the predicted cluster center/line that hits the most enemies.
- **School Mechanics Optimization**:
  - **Charge (Metal)**: Strongly favors full-tier charges (`85%` calm / `80%` close / `75%` hurt) and holds through hits (`LetGoWhenHurt = false`).
  - **Beam (Light)**: Longer beam holds (`3.0–4.5s`) with shorter rest (`0.15–0.30s`) and `1.8x` lit scaling.
  - **Beat (Sword)**: `100%` on-beat discipline (`OnBeatPct = 100`) with `0.8s` hurry window.
- **Smarter Survival & Consumables**:
  - Faster dodge reactions (`85%` dodge chance, `0.05–0.12s` reaction) and automatic Dash-evade against hard CC or imminent (`< 0.35s`) threats.
  - Dynamic best-fit HP pill selection (avoids wasting large pills on minor scratches) and Focus pill fallback when `< 25%` Focus.
  - Disables accidental auto-flee by default (`allowAutoFlee: false`).
- **Runtime Config (`Ctrl+F8`)**: Toggle `Enabled`, `AutoStartInBattle`, `UsePills`, `UseTalismans`, and `AllowAutoFlee` in-game; persisted to `mod/config.json`.

---

## Headless Battle Bench A/B Results (`v0.6.0-dev` / `0.15.5`)

Evaluated via `bench/SmarterAutoBench.csproj` using the game's real `CombatWorld` + `BattleBench` simulation with identical seeds (`ModConfig.Enabled = false` vs `true`):

| Encounter Suite | Vanilla Auto | Smarter Auto | Delta |
|---|---:|---:|---:|
| **Suite 1: 1v1 Mirror Duels** (All 13 schools × 5 seeds = 65 fights) | Win **46.2%**, Time 17.0s, HP 11.2%, MP 73.2% | Win **56.9%**, Time 17.0s, HP **18.6%**, MP 72.0% | **+10.7% Win**, **+7.4% HP** |
| **Suite 2: 1v3 Group Encounters** (6 schools × 3 seeds = 18 fights) | Win 100.0%, Time 16.6s, HP 66.3%, MP 73.0% | Win 100.0%, Time **15.4s**, HP **67.2%**, MP **74.3%** | **-7.2% Clear Time**, **+0.9% HP**, **+1.3% MP** |
| **Suite 3: 1v1 Chief Boss** (6 schools × 3 seeds = 18 fights) | Win 100.0%, Time 45.3s, HP 72.3%, MP 29.4% | Win 100.0%, Time **44.8s**, HP 67.4%, MP 29.3% | **-0.5s Clear Time** |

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

Skipped in `v0.1.0` to keep the implementation lightweight and reliable:
1. **Per-School Custom Opener Rotations**: Hardcoded or learned optimal opening sequences for specific Dual-Root / Five-Phases builds.
2. **Terrain & Wall Kiting**: Dynamic obstacle-aware kiting paths and choke-point positioning on rough terrain maps.
3. **Companion / Spirit Beast Synergy**: Coordinating player debuffs/priming with allied beast/companion cooldowns.
4. **Exact-Frame Guard/Parry Timing**: Timing `Sword Guard` or parry skills to the exact projectile arrival frame instead of reactive HP/struck heuristics.
5. **In-Game AI Profile Presets**: Multiple selectable presets in the `Ctrl+F8` panel (e.g., *Burst*, *Kite/Sustain*, *Boss*).

---

## License

MIT License — see [LICENSE](LICENSE).
