# 自动战斗AI、隐藏宝箱常显（修复版）、自动收服与闲谈 / Smarter Combat AI & QoL + Treasure Cache Fix

**从「隐藏宝箱常显」切换？** 本模组独立实现了宝箱常显功能，解决搬石扣气血却打不开宝箱、击败守兽后还要重复战斗的问题。先停用旧模组并重启游戏，按 **F8 → 隐藏宝箱常显** 开启，再重新打开郡图。

**Switching from Always Visible Treasure Caches?** This independent replacement fixes the repeated vitality loss and guardian fights. Disable the old mod, restart, enable **F8 → Reveal Treasure Caches**, then reopen the county map.

A lightweight Harmony code mod for **Guixu Cultivation: Mortal Realm** (*归墟行*, AppID `5264930`, only the latest `bugbeta` branch is supported, currently `2.3.0`) that upgrades the game's built-in player auto-combat AI (`Brains.Decide`) across all 14 schools and allied **Spirit Beast AI**, and includes **Cave Auto-Petting & Pet Care QoL**, **Auto-Chat**, **Comms Talisman Gift Tools**, **Economy Mode**, **Auto-Tame**, and optional **Allied Companion/Puppet AI** without altering manual combat, enemy AI, or underlying skill balance.

**Companion Mods:**
- [奇遇选项效果预览与筑基对比｜明示抉择 / Clear Choices](https://steamcommunity.com/sharedfiles/filedetails/?id=3852208722)
- [炼丹炼器一键配料与材料查询｜炼制筹算 / Crafting Optimizer](https://steamcommunity.com/sharedfiles/filedetails/?id=3856119153)

---

## Features (Player-Only)

- **Reveal Treasure Caches (v0.8.0, off by default)**: Press **F8 → Reveal Treasure Caches**, then reopen the county map. This shows the current year's nonempty caches without buying maps. Visit the site and move the stones, use the required craft, or defeat the guardian. Normal costs and rewards apply. Starting a valid action records that cache as discovered; looking at the map or choosing Leave does not. Turning the option off hides undiscovered caches again. This works independently of combat AI (`revealTreasureCaches` in `config.json`). If switching from **Always Visible Treasure Caches**, disable it and restart the game first. You can continue your existing save.
- **Opening & Movement**: Removes the 0.5s opening freeze (`OpenMin/Max = 0`), re-picks positions every `0.2–0.35s` (vanilla `0.9–1.1s`), and melee fighters keep chasing a target that backs away (`RunningBite`).
- **Dodge While Attacking (v0.11.0)**: Keeps dodging during casts that allow walking, and attacks while it dodges or backs away. Keeps its distance when all your free attacks are ranged, except with held Light orbs.
- **Dodging & Guarding (v0.10.0)**: Tries to dodge every hit worth dodging (`DodgePct 100`, vanilla `70`), reacts in `0.05–0.15s` (vanilla `0.2–0.4s`), starts on an enemy windup after `0.05s`, and counts hits of `4%` HP as worth dodging (vanilla `8%`).
- **Tactical Pause During Auto (v0.10.0, off by default)**: The game only allows Tactical Pause under manual control. With this on, press the game's Tactical Pause key during auto, choose one move, pill or talisman, and resume. Auto takes over again once it is done (`tacticalPauseInAuto` in `config.json`).
- **Tighter Target Lead**: Leads moving targets by `0.2–0.3s` instead of vanilla's `0.3–0.6s`, which over-leads strafing foes.
- **School Mechanics Tuning**:
  - **Charge (Metal)**: Strongly favors full-tier charges (`85%` calm / `80%` close / `75%` hurt) and holds through hits (`LetGoWhenHurt = false`).
  - **Beam (Light)**: Longer beam holds (`3.0–4.5s`) with shorter rest (`0.15–0.30s`) and `1.8x` lit scaling.
  - **Beat (Sword)**: `100%` on-beat discipline (`OnBeatPct = 100`) with a `0.8s` hurry window.
  - **Beat Fill**: While a tiered skill's beat gate waits on a skill that is still cooling down, vanilla idles. The mod casts other skills that finish before it is ready.
- **Dash-Evade**: Dashes instead of side-stepping against hard crowd control or hits landing within `0.35s` (projectile arrival time is measured from the projectile's position and speed).
- **Auto-Tame Beasts (opt-in, off by default)**: The game blocks the 收服 seal while Auto is on. With `AutoTame` enabled, auto combat seals a tameable beast once the game's capture hold keeps it at 1 HP (the best odds), as long as the player hasn't been hit in the last second. If the seal fails, the beast is still at 1 HP and dies to the next hit. Capture odds and rules are the game's own.
- **Consumable Economy & Mana Economy (opt-in, off by default)**:
  - **Consumable Economy (`耗材节约`)**: In fights judged easy at the start (`Easy Fights`), or in every fight (`Always`), auto combat skips talismans, pills, and arts with a lasting cost (lifespan, blood, soul, or cultivation).
  - **Mana Economy (`灵力节约`)**: Independently skips Mana-costing skills (including Light-school beams) and Mana-only pills in `Easy Fights` or `Always`, fighting with 0-Mana skills only (auto-ignored if you have no usable 0-Mana attack equipped, and handles Sword Beat gates & range selection cleanly).
  - **Shared Lift Line**: Once HP falls to the lift line (`Lift at HP` in the panel: 75 / 55 / 40 / 25%, default `75%`, the game's light-wound threshold), both economy modes lift for the rest of the fight and your normal settings resume. A fight counts as easy when no foe is from a higher major realm and (total foe HP × total foe power) is at most 30% of yours, so a group counts as a group. Foe puppets (0.16.1 puppet school) count as foes.
- **Auto-Chat on Location Entry (opt-in, off by default)**: Automatically chats (`interaction.chat`, 0 days cost) once per month with all visible, non-hostile NPCs you haven't chatted with yet this month when entering a location (skips secluded or laid-up NPCs, and works independently of the combat AI `Enabled` toggle). Also adds a **Chat All Here Now** button in the `F8` panel when at a location or on the map.
- **Comms Talisman Gifts — Accept All & Sell All**: Adds **Accept All** and **Sell All** buttons directly inside the Comms Talisman and in the `F8` settings panel. **Accept All** collects all pending gifts that fit in your bag (continuing past full-bag items so Spirit Stone gifts and stackable/zero-slot items still get collected), leaves overflowing gifts safely pending, and displays a warning with the remaining count and `used/cap` bag slots. **Sell All** (with two-click confirmation) sells sellable item gifts at your normal market sell rate without needing bag space, collects Spirit Stone gifts, and skips unsellable/bound items.
- **v0.7.4 (V1.1.1)**: Rebuilt and self-tested for game **V1.1.1**. Pet Care Reminders no longer flag hungry/wounded beasts that are away on expeditions or boarded at the sect (the game never feeds or treats them from the cave trough), while their pending awakenings are still reported. Beasts with the trough growth-pill toggle off (`SkipTroughPill`) still get food/medicine alerts, and alert wording now says when the trough has no diet-compatible food or matching medicine instead of calling it empty. Also fixed Auto-Chat's location/orphanage entry callbacks returning a `Task` to Godot, which logged Task-to-Variant conversion errors in the game log.
- **v0.7.3 (V1.1.0)**: Fixed `AutoPet.GetPetCareAlerts` to check per-beast `BeastSatiety.ValueFor` diet compatibility and `BeastMedicine.TroughCures` instead of naive item categories.
- **v0.7.2 Modal & V1.1.0 Update**: Updated and rebuilt for game **V1.1.0**; fixed `AutoPet` basket count/alerts to sum stack quantities against `BeastGardenModel.BasketCap`, and added v1.1.0 `GetSeclusionBreakthroughAsk` and manual busy guards across `AutoPet`, `AutoChat`, and `AutoGifts`.
- **v0.7.1 Modal & V1.0.2 Update**: Verified all combat, Auto-Chat, Auto-Gifts (coexisting cleanly with V1.0.2's native Pending Gifts tab while keeping bagless **Sell All Gifts**), and Auto-Pet hooks against game **V1.0.2**. Upgraded the `F8` panel with a pinned non-scrolling header (`×` button always accessible), dimmed backdrop click-to-close, `Escape` / right-click-back dismissal, and auto-close on navigation.
- **Spirit Beast Combat AI (v0.7.0, enabled by default)**: Tunes player-owned Spirit Beast `BrainSpec` (`LeadMin/Max 0.2–0.3s`, `OpenMin/Max 0s`, `PlantToCast = false`, `DodgePct >= 80`, `React 0.12–0.22s`, `DashAtPct <= 15`, `BigShotPct >= 10`, `TargetingPlay(25%, 3s)`). Enemy wild and NPC beasts remain untouched.
- **Cave Auto-Petting & Pet Care QoL (v0.7.0)**:
  - **Auto-Pet (opt-in, off by default)**: Automatically pets all eligible cave beasts (`0` days, `0` cost; skips affinity `100`, away, dead, or already petted today) on cave arrival and immediately after any time-advancing cave activity (crafting, seclusion, refining, studying, resting). Includes a manual **Pet All** button in `F8`.
  - **Auto-Collect Garden Basket (opt-in, off by default)**: Automatically empties Beast Garden basket drops into inventory on cave arrival / activity completion, plus a manual **Collect Basket** button.
  - **Pet Care Reminders (on by default)**: Displays alerts in `F8` when the basket is nearly full (`>= 30/40`), beasts in the cave are hungry/wounded with no diet-compatible food or matching medicine in the trough (away and sect-boarded beasts are skipped), or awakenings/expeditions are ready.
- **Optional Allied Companion & Puppet AI (v0.7.0, opt-in, off by default)**: Applies tuned AI to allied human companions and player-summoned puppets when `smartAllyAi` is enabled. Off by default.
- **Runtime Config (`F8`)**: Toggle `Enabled`, `AutoStartInBattle`, `UsePills`, `UseTalismans`, `AllowAutoFlee` (off by default), `AutoTame` (off by default), `SmartPetAi` (on by default), `SmartAllyAi` (off by default), `Consumable Economy` (off by default), `Mana Economy` (off by default), `Auto-Chat` (off by default), `Auto-Pet` (off by default), `Auto-Collect Basket` (off by default), and `Pet Care Reminders` (on by default) in-game; persisted to `mod/config.json` (customize `hotkey` there if desired, e.g. `"F8"`, `"Shift+F8"`, `"Ctrl+Shift+A"`). Pill and talisman timing follow the vanilla AI; the toggles turn them off entirely. With `Enabled` off, combat runs the unmodified vanilla AI.

### What v0.5.0 changed, and why

v0.5.0 was tested on a new private bench: Foundation 5 and Golden Core 5 versions, our build plus 8 school kits, self-mirrors, school duels, outnumbered fights and chief beasts. Every candidate was screened, then confirmed on fresh seeds.

- **Target lead `0.25–0.4s` → `0.2–0.3s`**: `+0.97 ± 0.23` score points over v0.4.1 on 25,344 paired fights, with no scenario group worse. Breaking down v0.4.1's gain showed the lead setting was almost all of it. The other brain settings (opening, re-pick, charge, beam, beat) each measured within noise.
- **Dash-evade timing fix**: v0.4.1 read projectile arrival time from a field the game always leaves at `0`, so every dodged projectile looked imminent. It now uses the game's own projectile path check. Dodge dashes are rare (about 5 per 144 fights), so this changes almost nothing in practice. It's a correctness fix.
- **Economy Mode** (new, opt-in): on easy fights with a strong build, talisman use fell from `2.04` to `0.49` per fight, with the same HP left (`98.3%` → `98.2%`) and 100% wins either way. Hard fights were unaffected. `Always` saves more (`2.85` → `1.16` talismans per easy fight) but ends easy fights with less HP (`86%` → `78.5%`).
  - Note: in v0.5.0, an early prototype of "spare Focus" inside Consumable Economy was dropped because it conflicted with saving consumables cleanly; in v0.6.5, Mana Economy was added as its own separate opt-in toggle (`manaEconomyMode`) with full Beat/Beam/range/0-Mana fallback support.
  - Tried and dropped: a looser "easy fight" rule. Weak characters lost ~20% HP in fights it called easy.

### What v0.3.0 removed, and why

v0.3.0 was built from paired-seed ablation runs on a larger private bench (~23,000 fights per variant across 筑基/金丹/元婴, 13 school kits and 15 optimized builds, with duels, underdog duels, swarms and chief beasts). Every feature was switched off on its own and compared on identical seeds. Features that made no measurable difference were removed:

- **Custom skill scoring**, **AoE cluster aiming** and **Domain/Avatar/heal/guard timing**: no measurable effect (the timing hooks never changed a single decision).
- **Custom pill selection**: no gain in wins or HP, and it used ~9% more pills than vanilla timing.
- **Faster dodge, wider orbit and targeting tweaks**: no measurable effect, or identical to vanilla values. (Faster dodging does help since 2.3.0; see below.)

The mod went from ~1,700 to ~900 lines with no loss: on the private bench, v0.3.0 vs v0.2.0 is `-0.09 ± 0.23` score points paired, against a `+5.4` lead over vanilla.

---

## Headless Battle Bench A/B Results

`bench/` runs the game's real `CombatWorld` + `BattleBench` simulation headlessly. Every fight is played on the same seed with the vanilla AI and with the mod. Opponents always use the unmodified enemy AI. Fighters carry real tier-3 HP and Focus pills.

### Game `2.3.0` (v0.11.0, 14 schools, 4 skill loadouts)

`--suite mirror,cross,underdog,swarm,group3,boss,volley --seeds 4 --seed-base 910001` for each `--loadout`, on seeds not used for tuning. Economy Mode, Auto-Tame and Auto-Chat were off.

| Suite | Fights | Vanilla win | v0.10.0 win | v0.11.0 win | Paired wins vs. v0.10.0 (v0.11.0 only / v0.10.0 only) |
|---|---|---|---|---|---|
| **mirror** | 224 | 54.0% | 83.5% | 84.4% | 30 / 28 |
| **cross** | 2,912 | 51.4% | 70.2% | **74.9%** | 421 / 283 |
| **underdog** | 224 | 22.8% | 50.0% | **60.3%** | 54 / 31 |
| **swarm** | 224 | 17.4% | 29.0% | **37.1%** | 36 / 18 |
| **boss** | 896 | 48.2% | 65.2% | **79.6%** | 141 / 12 |
| **all five** | 4,480 | 47.8% | 66.8% | **73.7%** | 682 / 372 |
| **volley** | 896 | 46.8% | 47.9% | **67.7%** | 197 / 19 |

Mirror duels are within noise. Wind (66.9% → 83.1%), Five Elements (65.0% → 80.6%) and Metal (46.9% → 59.1%) gain most. Puppet (60.3% → 59.7%), Ice and Light are about unchanged. All three versions win every `group3` fight.

With a pet or ally (`--pet-bench`, 14 setups of 16 fights), the player AI raises wins from 57.6% to 79.9% (v0.10.0: 69.2%). Beast AI on top of it changes little (77.6% → 78.6%).

### Game `2.3.0` (v0.10.0, 14 schools, 4 skill loadouts)

`--seed-base 730001` with each suite's default seed count, run once after tuning was finished. The loadouts are the school's best book, early, late and mixed skills. Economy Mode, Auto-Tame and Auto-Chat were off.

| Suite | Fights | Vanilla win | v0.9.2 win | v0.10.0 win | Paired wins vs. vanilla (mod only / vanilla only) |
|---|---|---|---|---|---|
| **mirror** | 1,344 | 55.7% | 73.7% | **80.2%** | 469 / 139 |
| **cross** | 1,456 | 53.0% | 68.4% | **71.8%** | 369 / 95 |
| **underdog** | 672 | 27.2% | 42.6% | **55.4%** | 254 / 65 |
| **swarm** | 336 | 21.7% | 28.0% | **30.1%** | 62 / 34 |
| **boss** | 672 | 46.0% | 56.4% | **64.4%** | 146 / 22 |
| **all** | 4,480 | 46.5% | 61.3% | **67.6%** | 1,300 / 355 |

A win is what the game counts as one, including foes who flee and fights it settles on judgment. Tables for earlier versions only counted foes beaten outright, so they read a few points lower.

Every school gains on vanilla, from Thunder (57.2% → 64.4%) to Light (55.0% → 83.4%). Against v0.9.2 the swarm gain is within noise, and Puppet is slightly lower here (62.5% → 60.9%), also within noise. On the earlier holdout (base 50000), Metal and Puppet measured slightly below v0.9.2, also within noise.

**Volley beasts** (`--suite volley`: Quill Boar, Sandspit Lizard, Lantern-Sac Frog and Eyed-Plume Pheasant as chiefs, 1,344 fights per run): v0.10.0 does slightly worse than v0.9.2. It won 58.5% on base 60000 and 59.2% on base 61000, against 61.6% and 60.7% for v0.9.2. Vanilla won 57.1% and 57.4%.

**Pets and allies** (`--pet-bench --seeds 100 --seed-base 50000`, 14 setups, Lethal). Each row adds one layer:

| Layer | Win rate | Pet or ally survival |
|---|---|---|
| Player AI, all 14 setups | 56.6% → **65.3%** | 46.1% → 51.2% |
| plus Spirit Beast AI, 12 pet setups | 60.5% → **65.9%** | 44.4% → 47.9% |
| plus optional companion and puppet AI, 2 setups | 94.0% → 97.5% | 92.0% → 97.0% |

**Correction:** pet and ally numbers in earlier versions of this README were wrong and have been removed. In all but the puppet setup, that bench gave humans only a bare-handed punch, and froze fights that asked whether to finish or spare the loser.

**Cost:** computing a fight takes about 0.8 ms per second of a duel and 1.2–1.3 ms with four foes, with or without the mod.

### Game `2.2.3` (v0.9.0, 14 schools)

`--seeds 12 --seed-base 50000`, seeds not used for tuning. Economy Mode, Auto-Tame and Auto-Chat were off. Gains are totals: a few schools do worse in some suites (Earth lost 4 boss fights and gained 1).

| Suite | Setup (fights) | Vanilla win | v0.9.0 win | Paired wins (mod only / vanilla only) |
|---|---|---|---|---|
| **mirror** | 金丹5 vs same kit, 14 schools (168) | 50.6%, HP 15.1% | **72.6%**, HP 23.4% | 56 / 19 |
| **cross** | 金丹5, all school pairings (2,184) | 49.5%, HP 21.9% | **62.9%**, HP 30.4% | 455 / 163 |
| **underdog** | 金丹5 vs 金丹6 (168) | 26.2%, HP 8.3% | **38.7%**, HP 12.6% | 42 / 21 |
| **swarm** | 金丹5 vs four 筑基8 (168) | 22.6%, HP 8.8% | **35.1%**, HP 15.6% | 33 / 12 |
| **group3** | 金丹5 vs three 筑基8 (168) | 100%, HP 75.0% | 99.4%, HP 74.9% | 0 / 1 |
| **boss** | 金丹2 vs chief beasts and a human chief (840) | 30.7%, HP 10.3% | **36.4%**, HP 13.5% | 102 / 54 |


### Game `0.16.3` (v0.6.2, 14 schools)

Same command and seeds (`--seeds 12 --seed-base 50000`). Game 0.16.3 rebalanced puppets (`0.3×` Attack/Dao, `0.5×` HP, `0.3×` knockback) and capped lifesteal to post-shield HP damage. The brain settings are unchanged from v0.5.0. Economy Mode, Auto-Tame and Auto-Chat were off. Gains are aggregate: a few schools do worse in some suites (for example Earth in cross-school duels).

| Suite | Setup | Vanilla | v0.6.2 | Paired wins (mod only / vanilla only) |
|---|---|---|---|---|
| **mirror** | 金丹5 vs same kit, 14 schools | Win 52.4%, HP 15.8% | Win **70.8%**, HP **24.1%** | 47 / 16 |
| **cross** | 金丹5, all 182 school pairings (2,184 fights) | Win 48.9%, HP 22.0% | Win **62.9%**, HP **30.5%** | 496 / 190 |
| **underdog** | 金丹5 vs 金丹6, same kit | Win 26.8%, HP 9.5% | Win **44.0%**, HP **15.8%** | 51 / 22 |
| **swarm** | 金丹5 vs four 筑基8 of mixed schools | Win 26.8%, HP 9.3% | Win **33.3%**, HP **14.8%** | 27 / 16 |
| **group3** | 金丹5 vs three 筑基8 | Win 99.4%, 14.3s | Win **100.0%**, **14.0s** | 1 / 0 |
| **boss** | 金丹2 vs each of 4 chief beasts and a 金丹1 human chief, one at a time (840 fights) | Win 23.9%, 59.5s, HP 8.5% | Win **33.9%**, **54.1s**, HP **12.0%** | 112 / 28 |

### Game `0.16.1` (v0.6.1, 14 schools)

Same command and seeds (`--seeds 12 --seed-base 50000`). Game 0.16.1 adds the puppet school (`牵丝诀`, fought with its puppets) and rebalances stats and gear, so these numbers aren't comparable with the `0.15.10` table below. The brain settings are unchanged from v0.5.0. Economy Mode, Auto-Tame and Auto-Chat were off. Gains are aggregate: a few schools do worse in some suites (for example Earth in cross-school duels).

| Suite | Setup | Vanilla | v0.6.1 | Paired wins (mod only / vanilla only) |
|---|---|---|---|---|
| **mirror** | 金丹5 vs same kit, 14 schools | Win 53.6%, HP 17.5% | Win **69.6%**, HP **23.1%** | 43 / 16 |
| **cross** | 金丹5, all 182 school pairings (2,184 fights) | Win 48.9%, HP 22.1% | Win **61.6%**, HP **29.5%** | 452 / 175 |
| **underdog** | 金丹5 vs 金丹6, same kit | Win 28.6%, HP 9.8% | Win **45.2%**, HP **16.1%** | 50 / 22 |
| **swarm** | 金丹5 vs four 筑基8 of mixed schools | Win 26.8%, HP 10.9% | Win **37.5%**, HP **17.5%** | 37 / 19 |
| **group3** | 金丹5 vs three 筑基8 | Win 100%, 13.9s | Win 100%, 13.8s | 0 / 0 |
| **boss** | 金丹2 vs each of 4 chief beasts and a 金丹1 human chief, one at a time (840 fights) | Win 27.7%, 55.6s, HP 11.5% | Win **38.6%**, **51.1s**, HP **15.9%** | 123 / 32 |

### Game `0.15.10` (v0.5.0; earlier columns on `0.15.5`)

Results below use **12 seeds on seed base 50000** (`--seeds 12 --seed-base 50000`). Earlier versions were tuned against the default seeds (base 10001), which overstated their gains: v0.2.0 wins 75.3% of mirror duels on the default seeds but 65.4% on these fresh ones.

| Suite | Setup | Vanilla | v0.2.0 | v0.3.0 | v0.5.0 |
|---|---|---|---|---|---|
| **mirror** | 金丹5 vs same kit, 13 schools | Win 55.1%, HP 14.5% | Win 65.4%, HP 23.0% | Win 69.9%, HP 23.0% | Win **72.4%**, HP **24.1%** |
| **cross** | 金丹5, all 156 school pairings (1,872 fights) | Win 50.5%, HP 19.6% | Win 61.2%, HP **28.0%** | Win 59.2%, HP 26.2% | Win **61.4%**, HP 27.0% |
| **underdog** | 金丹5 vs 金丹6, same kit | Win 23.7%, HP 6.3% | Win 41.0%, HP **13.9%** | Win **44.2%**, HP 12.4% | Win 41.0%, HP 13.6% |
| **swarm** | 金丹5 vs four 筑基8 of mixed schools | Win 14.7%, HP 3.9% | Win 21.2%, HP 7.6% | Win **25.0%**, HP 7.5% | Win 23.1%, HP **8.4%** |
| **group3** | 金丹5 vs three 筑基8 | Win 100%, 15.1s | Win 99.4%, 14.5s | Win **100%**, **14.4s** | Win **100%**, 15.0s |
| **boss** | 金丹2 vs 4 chief beasts + a 金丹1 human chief (780 fights) | Win 77.9%, 64.0s, HP 41.3% | Win 79.0%, 60.0s, HP **44.4%** | Win **79.1%**, 60.7s, HP 43.1% | Win 79.0%, **59.5s**, HP 43.3% |

The vanilla column reproduces exactly on `0.15.10`. The small suites (156 fights each) carry about ±4 pp of noise, so the v0.3.0 → v0.5.0 differences in underdog and swarm aren't meaningful. v0.5.0's lead change was validated on 25,344 paired fights (see above). v0.3.0 and later use fewer pills than v0.2.0 (cross: 0.69 and 0.68 vs 0.76 per fight).

**Auto-tame** (private bench with the game's taming rule injected; 金丹2, 13 schools x 4 beast species x 12 fresh seeds, 624 fights per row, AutoTame off -> on):

| Fight | Deaths | Clear time | HP left | Beast tamed |
|---|---|---|---|---|
| One chief beast | 3.7% -> 3.7% | 70.9s -> 64.6s | 47.5% -> 49.6% | 14.1% |
| Two beasts | 9.0% -> 5.9% | 42.1s -> 34.7s | 44.8% -> 47.3% | 51.0% |
| Beast + 筑基8 human | 1.1% -> 1.0% | 32.5s -> 26.3s | 60.6% -> 62.7% | 38.5% |

Without the "not hit in the last second" check, sealing next to a second beast froze the player in a seal/break loop and deaths rose from 4% to 18%.

Run it yourself (about 30 seconds on a desktop CPU):

```bash
dotnet build bench -c Release
GAME_DIR="$HOME/.local/share/Steam/steamapps/common/GuixuMortalRealm"
"$GAME_DIR/dotnet/dotnet" --roll-forward Major bench/bin/Release/net8.0/SmarterAutoBench.dll
# Options: --suite mirror,cross,underdog,swarm,group3,boss  --seeds N  --seed-base N
#          --quick  --smart-only  --csv out.csv  --legacy  --verify-loader  --self-test  --help
```

The game's bundled .NET runtime is used because Harmony 2.4.2 does not support .NET 11.

---

## Installation

1. **Steam Workshop (Recommended)**: Subscribe to [Smarter Combat AI & QoL + Treasure Cache Fix](https://steamcommunity.com/sharedfiles/filedetails/?id=3850344539), then enable it in **Mods → Installed** and click **Apply & Restart**.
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

Not yet implemented:
1. **Per-School Custom Opener Rotations**: Hardcoded or learned optimal opening sequences for specific Dual-Root / Five-Phases builds.
2. **Terrain & Wall Kiting**: Dynamic obstacle-aware kiting paths and choke-point positioning on rough terrain maps.
3. **Companion / Spirit Beast Synergy**: Coordinating player debuffs/priming with allied beast/companion cooldowns.
4. **Exact-Frame Guard/Parry Timing**: Timing `Sword Guard` or parry skills to the exact projectile arrival frame instead of reactive HP/struck heuristics.
5. **In-Game AI Profile Presets**: Multiple selectable presets in the `F8` panel (e.g., *Burst*, *Kite/Sustain*, *Boss*).
6. **Talisman Timing**: During Economy Mode testing, holding talismans until the player was hurt gave mixed results in hard fights: school kits won slightly more and one optimized build won less. Worth a dedicated test.

---

## License

MIT License — see [LICENSE](LICENSE).
