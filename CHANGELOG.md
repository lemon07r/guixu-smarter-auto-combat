# Changelog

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
