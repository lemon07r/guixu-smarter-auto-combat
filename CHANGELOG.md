# Changelog

## v0.11.0 (game 2.3.0, `bugbeta` branch)

- **Dodge and attack at the same time.** The original auto AI stops looking for hits to dodge while it casts, although most moves let you walk, and it stops attacking while it dodges or backs away. Your character now does both.
- **Keeps its distance when it should.** If all your free attacks are ranged, auto fights from range even with a melee move equipped. Held Light orbs are the exception, because they land better up close.
- **Smaller changes:** it stands closer to full reach, lets free attacks compete with Mana skills, and waits up to a second for a combo's setup.
- On 4,480 fights never used for tuning, wins rise from 47.8% (original) and 66.8% (v0.10.0) to **73.7%**. Against the four volley beasts, where v0.10.0 was weak, wins rise from 46.8% and 47.9% to **67.7%**. Puppet (60.3% to 59.7%) and Ice (79.4% to 80.0%) are about unchanged.
- These changes also apply to companions if you turned on Companion AI, except attacking while dodging, which is for your character only.

## v0.10.0 (game 2.3.0, `bugbeta` branch)

- **Stronger player AI**, retuned for 2.3.0's moving casts, aimed volleys and smarter enemies. It tries to dodge every hit worth dodging, reacts in 0.05-0.15 s, repositions every 0.2-0.35 s against every kind of foe, and melee fighters chase a retreating target. On 4,480 fights never used for tuning, wins rise from 46.5% (original) and 61.3% (v0.9.2) to 67.6%. Against the four beasts that gained volleys in 2.3.0 it wins about 2 points less often than v0.9.2 (58.9% vs. 61.2%), still slightly more than the original.
- **Tactical Pause During Auto** (new, off by default): 2.3.0's Tactical Pause needs manual control. With this on, pause during auto, pick one move, and auto takes over again after it.
- **Auto-Start** now begins with the battle screen instead of the combat simulation, so a move planned at the start can't be dropped. It also works in the beast arena and can't be lost to an early pause.
- **Mana Economy** no longer freezes the character when the only free attack is a talisman and "auto uses no items" is ticked before the fight.
- **Auto-Pet** runs again after loading a save from the same day, and waits for the notice the game shows after loading instead of giving up after 3 seconds.
- **Auto-Tame** always gives control back to auto, even if the game throws an error mid-seal.
- The older game notice now warns that saves made by 2.3.0 can't be opened by older versions.
- **Correction**: the pet benchmark had humans fight bare-handed in all but one setup and ended many fights early, so all pet and ally numbers published before this version were wrong. The README has new ones.
- A change in one of the game's internals that only Economy or Tactical Pause needs no longer turns off the whole combat AI.
- Tooling: win rates now follow the game's own rule, so fleeing foes and judged fights count; four skill loadouts, a `volley` suite and `--unpatched` in the bench; the UI smoke test fights a real spar.

## v0.9.2 (game 2.2.4, `bugbeta` branch)

- **Older game notice**: if your game is older than the mod is made for, the main menu says so and explains how to switch to the newest branch. It disappears once the game catches up.
- Tooling: `verify.sh` checks the game members used by every mod it is given. Gaps on an older game build now warn instead of failing.

## v0.9.1 (game 2.2.4 `bugbeta`; older default-branch versions expected to work)

- **Comms Talisman opens again on older game versions** (reported as 「更新靈符打不開」). v0.9.0 was built for 2.2.3 and called a button style method that older game versions don't have, so the talisman and the F8 panel failed to open there. Separately, it needed 2.2.x's new skill slot type, so the smart combat AI turned itself off on older versions. One build now adapts to both.
- **The gift buttons can no longer block the talisman**: if they fail, only the buttons disappear.
- Tooling: `verify.sh` also checks every game member the mod uses against an older game build, and the UI smoke test opens the Comms Talisman with and without a pending gift.
- Checked against game code 2.2.4 and 1.1.2. The default branch was on 2.0.3 at release and was not available to test directly.

## v0.9.0 (game 2.2.3, `bugbeta` branch)

- **Works on 2.2.3 again**: the game changed how it tracks usable skill slots, which stopped v0.8.2's combat AI from loading. The AI now uses the new format.
- **Isolated hooks**: if a future patch breaks one feature, only that feature turns off and the rest keep working.
- **Safer settings**: an unreadable `config.json` is kept as `config.json.bad` instead of being overwritten.
- The Auto-Chat note in the F8 panel is now translated in English.
- **Re-measured on 2.2.3** with seeds not used for tuning. See the README for the full table, including the cases that got worse.
- Tooling: strict loader check, `tools/verify.sh`, and a hidden-display UI smoke test.

## v0.8.2 (game 1.1.1)

- The Chinese title now names auto-combat, treasure caches, auto-tame and auto-chat. Workshop titles default to Chinese first, followed by English. Gameplay and settings are unchanged.

## v0.8.1 (game 1.1.1)

- Renamed the Workshop listing and in-game mod to **智能战斗AI与便捷功能 + 隐藏宝箱常显（修复版） / Smarter Combat AI & QoL + Treasure Cache Fix**. The Chinese F8 toggle now reads **隐藏宝箱常显**. The Workshop ID, settings and gameplay are unchanged.

## v0.8.0 (game 1.1.1)

- **Reveal Treasure Caches** is a new F8 option, off by default and independent of combat AI. It shows this year's nonempty caches on the county map and at their locations. You can skip buying maps at the Listening Tower.
- Starting an eligible action at a cache records its location through the game's discovery system. This satisfies the 1.1.1 discovery check when moving stones, breaking a craft seal or winning a guardian fight. The game still handles costs, combat and loot. Browsing the map or leaving a cache alone records nothing.
- If switching from Always Visible Treasure Caches, disable it and restart before enabling this option. Existing saves work.

## v0.7.4 (game 1.1.1)

- **v1.1.1 Compatibility**: Rebuilt and self-tested against game **v1.1.1**; bumped `gameVersion` to `1.1.1`.
- **Pet Care Alerts Skip Away & Sect-Boarded Beasts**: `AutoPet.GetPetCareAlerts` no longer counts beasts on expeditions (`IsBeastAway`) or boarded at the sect (`IsSectBoarded`) toward hungry/medicine alerts, matching the game's `BeastCareService` feed loop and `BeastMedicine.Treat`, which never use the cave trough for them. Pending awakenings for those beasts are still reported.
- **`SkipTroughPill` Does Not Suppress Food/Medicine Alerts**: The per-beast growth-pill toggle only gates trough growth pills, so cave beasts with it set still raise hungry/medicine alerts (covered by a new self-test with away, sect-boarded, and `SkipTroughPill` cases).
- **Auto-Chat Deferred Callback Fix**: The `LocationScreen` and `OrphanageScreen` entry hooks deferred `RunForScreenAsync` through expression-bodied lambdas that returned the `Task` to Godot, logging Task-to-Variant conversion errors in the game log. Both callbacks are now `void` (fire-and-forget), so Auto-Chat on location/orphanage entry runs without those errors.
- **Clearer Alert Wording**: Hungry/medicine alerts now state that the trough has no diet-compatible food or no matching medicine, instead of implying it is empty when it holds incompatible supplies.

## v0.7.3 (game 1.1.0)

- **AutoPet Trough Diet & Medicine Accuracy**: Updated `AutoPet.GetPetCareAlerts` to validate trough food per beast using `BeastSatiety.ValueFor` (respecting carnivore/herbivore/universal diets) and trough medicine using `BeastMedicine.TroughCures` instead of naive `Category != "pill"` / `== "pill"` checks.
- **v1.1.0 Re-Benchmark & Doc Cleanup**: Re-verified all 6 `SmarterAutoBench` combat suites on game v1.1.0 (`mirror` `48.8% -> 69.0%`, `cross` `50.0% -> 62.9%`, `boss` `29.9% -> 39.5%`) and `PetBench` (`42.0% -> 51.3%` pet survival); corrected `README.md` `SmartPetAi` parameter notes.

## v0.7.2 (game 1.1.0)

- **v1.1.0 Compatibility & Rebuild**: Rebuilt against game **v1.1.0** (`WorldCharacter`/`WorldSnapshot` constructor ABI update, `CombatSetup.CritBase`, Demon Beast & method balance changes) and bumped `gameVersion` to `1.1.0`.
- **AutoPet Basket Quantity & Busy Guards**: Fixed `AutoPet` basket count/alerts to sum item stack quantities (`BasketItems.Sum(s => s.Quantity)`) against `BeastGardenModel.BasketCap` rather than counting stacks against hardcoded `40`; added v1.1.0 `GetSeclusionBreakthroughAsk` and manual busy/recollection guards across `AutoPet`, `AutoChat`, and `AutoGifts`.

## v0.7.1 (game 1.0.2)

- **v1.0.2 Compatibility Verified**: Verified all combat AI (`Brains.cs`, `CombatWorld.cs`, `Lifesaver.cs`), Auto-Chat, Auto-Gifts (`CommsPanel` coexists cleanly with v1.0.2's native Pending Gifts tab while preserving unique bagless **Sell All Gifts**), and Auto-Pet hooks against game **v1.0.2** (`30/30` self-tests and `ModCode.Load` pass with `0` problems).
- **Responsive `F8` Panel & Reliable Dismissal**:
  - Upgraded `SmarterAutoPanel` to a viewport-anchored modal with a pinned non-scrolling header (`×` close button always accessible), dimmed backdrop (click outside to close), `ScrollMode.Auto`, `Escape` / `RightClickBack` closing, and auto-hide on `ScreenRouter.Navigate`.

## v0.7.0 (game 1.0.1)

- **Renamed Mod**: Updated display title to **Smarter Combat AI & QoL / 智能战斗AI与便捷功能** (`id: "smarter.auto_combat"` and `workshopId: "3850344539"` unchanged for seamless updates).
- **Spirit Beast Combat AI (`smartPetAi`, default `true`)**:
  - Empirically tuned player-owned Spirit Beast `BrainSpec` via `BeastCombatRules.CompanionSide` + `CombatService.Begin` benchmarks (`LeadMin/Max: 0.2..0.3`, `OpenMin/Max: 0.0`, `PlantToCast: false`, `RepickMin/Max: 0.6..0.9`, `DodgeCDMin/Max: 0.8..1.2`, `AimJitter: 0.04`).
  - Training sweep (12 seeds): Pet survival `34.7% -> 52.8% (+18.1pp)`, Player survival `27.1% -> 41.7% (+14.6pp)`, Pet remaining HP `18.1% -> 27.9% (+9.8pp)`, Pet damage `1386 -> 1639 (+18.3%)`.
  - Independent 24-seed validation: strong gains across melee, ranged, no-dodge, group (`37.5% -> 72.9%`, `+35.4pp`), and decisive-stance (`37.5% -> 83.3%`, `+45.8pp`) scenarios. Strictly isolated from enemy wild beasts and enemy NPC beasts.
- **Cave Auto-Petting & Pet Care QoL (`F8` panel + `config.json`)**:
  - **Auto-Pet (`autoPet`, opt-in, default `false`)**: Automatically pets all eligible garden beasts (`0` days, `0` cost, skips maxed affinity `100`, away, dead, or already petted today) on cave entry and after any time-advancing cave activity (crafting, seclusion, refining, studying, resting) via `LocationScreen._Ready` + `GameBootstrap.AdoptSim` + `AdoptWorld`.
  - **Auto-Collect Garden Basket (`autoCollectBeastBasket`, opt-in, default `false`)**: Automatically collects Beast Garden basket items into inventory on cave arrival / activity completion, plus a manual **Collect Basket** button.
  - **Pet Care Reminders (`petCareReminders`, default `true`)**: Surfaces alerts in `F8` for near-full baskets (`>= 30/40`), hungry beasts without trough food, wounded beasts without trough medicine, pending awakenings, and ready expeditions, plus a manual **Pet All** button.
- **Optional Allied Companion & Puppet AI (`smartAllyAi`, opt-in, default `false`)**: Applies tuned AI (`Repick` / `Lead` / `Beat` / `Dash` for human companions; `TuneForPuppet` for player summons) when enabled; kept opt-in after benchmarking showed lower companion/puppet survival in exchange for higher puppet damage.

## v0.6.5 (game 1.0.1)

- **Mana Economy Mode (`灵力节约`, opt-in, off by default)**: Added an independent **Mana Economy** toggle (`manaEconomyMode`: `OFF` / `Easy Fights` / `Always`) in the `F8` panel and `config.json`.
  - When active, skips Mana-costing skills (including Light-school beam channels) and Mana-only pills (`Restore <= 0 && FocusRestore > 0`), using only 0-Mana skills while keeping HP pills and other consumables governed by their own toggles.
  - Handles Sword-school Beat gates and positioning (`StandSlot`) cleanly so 0-Mana attacks never deadlock or kite at the wrong range.
  - Safety guard: automatically ignored if the player has no usable 0-Mana damaging attack equipped.
- **Consumable Economy Clarification (`耗材节约`)**: Renamed the existing `Economy Mode` toggle label to **Consumable Economy / 耗材节约** (keeping `economyMode` in `config.json` unchanged) and updated the `F8` description to clearly distinguish consumable saving (talismans, pills, lasting-cost arts) from Mana saving. Both share the **Lift at HP** threshold (`economyLiftHpPct`, default `75%`).

## v0.6.4 (game 1.0.1)

- **Comms Talisman Gifts — Accept All & Sell All**: Added **Accept All** (`一键收礼`) and **Sell All** (`一键出售`) buttons directly inside the Comms Talisman (`CommsPanel`) and in the `F8` settings panel.
  - **Accept All**: Collects all pending gifts that fit in your bag (continuing past full-bag items so Spirit Stone gifts and stackable/zero-slot items still get collected), leaves overflowing gifts pending, and shows an overflow warning with remaining count and `used/cap` bag slots.
  - **Sell All**: Two-click confirmed batch sell of uncollected sellable gifts at the player's normal market sell rate (`MarketRules`) without requiring bag space, while collecting Spirit Stone gifts and skipping unsellable/bound items.
- **Display Name Update**: Renamed display title to **Smarter Auto Combat, Chat & Gifts / 智能自动战斗·闲谈·收礼** (mod ID `smarter.auto_combat` unchanged).

## v0.6.3 (game 1.0.1)

- Targets game **V1.0.1**. Built and checked against V1.0.1: all hooks bind, all 17 self-tests pass (`problems: 0`).
- **Flying & scaled human detection fix**: `IsBeastsOnly` now checks `u.Spec.Actor != UnitActor.Static` instead of `u.Body == StageSpace.Human`, so cultivators with flight gear, scaled puppets, and Jie keep fast human repositioning.
- **Spent-slot guard**: `FitsPostfix` skips spent/exhausted skill slots (`Skills.IsSpent`) matching V1.0.1 `Brains.cs`.
- **Bench hardening**: `SmarterAutoBench` now surfaces `JsonContentCatalog` parse problems during `--self-test`.

## v0.6.2 (game 0.16.3)

- Targets game 0.16.3 (bugbeta branch). Built and checked against 0.16.3: all hooks bind, all 16 self-tests pass, and the 14-school bench passes.
- **Auto-Start in Battle HUD sync**: also sets `BattleScreen._autoEdge` on battle start so the HUD Auto button reflects active auto-combat (`接手` / jade) and a single press takes manual control. Also prevents the one-shot auto-start from being consumed while `CombatWorld` is paused or waiting.
- **Hotkey focus guard**: plain custom hotkeys (without `Ctrl`/`Alt`) no longer trigger while typing in a `LineEdit` or `TextEdit`.
- **Auto-Chat safety**: verifies `OrphanageScreen` site matches `PlayerLocationId` and pauses the chat loop if a panel or popup opens mid-run.
- **Reliability cleanup**: pruned 46 unused reflection bindings from `StageAccess` to reduce breakage risk on future game updates, and added `GUIXU_GAME_BIN` / Windows fallback to `SmarterAutoBench --verify-loader`.

## v0.6.1 (game 0.16.1)

- Targets game 0.16.1 (bugbeta branch). Built and checked against 0.16.1: all hooks bind, the self-test passes, and the bench covers 14 schools, including the new puppet school.
- **Economy Mode**: foe puppets now count toward foe strength when judging whether a fight is easy. In 0.16.1, puppets join mid-fight and weren't counted, so a fight against a puppeteer could be judged easy when it wasn't. Your own puppets still don't count, which keeps the check on the cautious side.

## v0.6.0 (game 0.15.10)

- **Auto-Chat on Location Entry** (new, opt-in, off by default). Toggle `Auto-Chat on Location Entry` in the `F8` panel (or set `autoChat: true` in `config.json`). When enabled, entering a location automatically chats (`interaction.chat`, 0 days) once per month with all visible, non-hostile NPCs you haven't chatted with yet this month (skips secluded or laid-up NPCs). Independent of the combat AI `Enabled` toggle.
- **Chat All Here Now**: manual button in the `F8` panel when at a location or on the map to immediately chat with all eligible NPCs at your current site.
- New config key: `autoChat` (`false` by default).

## v0.5.0 (game 0.15.10)

- **Economy Mode** (new, opt-in, off by default). Set it in the `F8` panel to `Easy Fights` or `Always`. While it's active, auto combat skips talismans, pills and arts with a lasting cost (lifespan, blood, soul or cultivation). Once HP falls to the lift line (`Lift at HP` in the panel, default 75%), the rest of the fight uses the normal settings. Changing the mode mid-fight takes effect immediately. Easy fights: no higher-realm foe, and (total foe HP × total foe power) ≤ 30% of the player's.
- **Tighter target lead**: 0.2–0.3 s, down from 0.25–0.4 s. +0.97 ± 0.23 score points over v0.4.1 on 25,344 paired fights.
- **Dash-evade fix**: projectile arrival time now comes from the projectile's path. Before, every dodged projectile counted as imminent.
- The settings panel scrolls when content doesn't fit.
- New config keys: `economyMode` (`off` | `trash` | `always`) and `economyLiftHpPct`.

## v0.4.1

- Default hotkey changed to `F8` (set `hotkey` in `config.json`); targets game 0.15.10.

## v0.4.0

- Optional auto-taming of beasts (off by default).

## v0.3.0

- Kept only measured gains after paired ablations (~23,000 fights per variant). Added beat fill. The `Use Talismans` toggle now works.

## v0.2.0

- Tighter target lead and opponent-aware repositioning.

## v0.1.0

- Initial release.
