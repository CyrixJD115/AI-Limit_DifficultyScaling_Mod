# Changelog

## v3.0.1
- No gameplay changes: plays exactly like 3.0.0.
- New mod page and README, with a screenshot of the in-game Difficulty Scaling tab.
- The full changelog now lives in CHANGELOG.md.

## v3.0.0
- **Difficulty Scaling is difficulty scaling again.** Always Backstab, Blood Moon and Master Mode moved to their own mod, [AI Limit Reforge](https://github.com/CyrixJD115/AI-Limit_Reforge_Mod), together with its new Death Penalty, Hardcore Lives, Enemy Randomizer and Blood Moon Night. Reforge takes over your settings and save data automatically.
- The Difficulty Scaling tab in Settings is a single page again: on/off, preset, the eight sliders and Debug Logging.
- The on/off switch is now `enabled` at the top of `DifficultyScaling.toml` (the 2.x setting is still read).
- A copy of your 2.x config is kept as `DifficultyScaling.v2.toml`, so Reforge can still pick up your old module settings.
- Works side by side with AI Limit Reforge: both tabs fit in the Settings menu, and both mods' damage changes stack correctly.

## v2.0.0
- One config file, `UserData/DifficultyScaling.toml`, replaces the old `DifficultyScaling_cfg/` folder (imported automatically).
- New **Difficulty Scaling** tab in the game's own Settings menu: switch presets and change every value live, with a description of every row. Saved automatically.
- Modules: every feature can be switched on and off on its own.
- New **Blood Moon** game mode: kills stay dead until the Blood Moon rises.
- New **Master Mode**: enemies regenerate when left alone.
- On-screen notifications through the game's own HUD banner.
- Merged **AlwaysBackStab** into this mod, now Elden Ring style: any normal enemy, any time, never bosses.
- Fixed: dying to a knockdown hit with HP left when enemy damage was lowered.
- Fixed: player damage was applied to scripted boss HP changes, and enemy damage to HP-cost spells, self-destruct items and death planes.
- Fixed: high defense could make anyone immune; weaknesses now shrink with more defense instead of growing.
- Fixed: the crystal multiplier could not change after the first load.
- Player damage now also applies to backstabs, executions and the poison/infect/puncture you inflict.
- New: optional NG+ enemy scaling.
- Updated for the current game version.

## v1.2.6
- Fixed quoted names breaking Windows per-user difficulty settings.

## v1.2.5
- Fixed fall death height scaling.

## v1.2.4
- New `config.toml` with Windows multi-user support.
