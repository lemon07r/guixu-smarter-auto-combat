# Changelog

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
