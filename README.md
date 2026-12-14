# AI Limit - Difficulty Scaling

Difficulty scaling mod for AI Limit. Pick a preset or tune every value live from the game's own Settings menu.

A MelonLoader mod for **AI Limit** that lets you customize game difficulty through presets. Choose from 5 difficulty levels plus a custom preset. Scales monster stats, player stats, crystal drops, fall damage and NG+ enemies.

**Looking for Always Backstab, Blood Moon, Master Mode, Death Penalty, Hardcore Lives or the Enemy Randomizer?** Up to v2.x they were part of this mod. From v3.0 they are their own mod, **AI Limit Reforge**, so Difficulty Scaling is only difficulty scaling. Both work together: install either or both. Reforge takes over your 2.x module settings and save data automatically.

## In-Game Menu

Open **Settings** (title screen or pause menu). There is a **Difficulty Scaling** tab above *Quit Game*. It is a native page of the game's menu, so it works with mouse, keyboard and controller like the other tabs:

| Row | What it does |
|---|---|
| Difficulty Scaling | On/off: off = base game values everywhere, whatever preset is selected |
| Difficulty Preset | Story, Easy, Normal, Adept (base game), Hard, Custom |
| Enemy Damage, Enemy Defense, Player Damage, Player Defense, Player Max HP, Crystal Gain, Fall Tolerance, NG+ Enemy Boost | The multipliers (see below) |
| Debug Logging | Verbose logging for bug reports |

- A box under the rows explains whichever row is selected.
- Changes apply **immediately**, mid-fight included, and are saved to `UserData/DifficultyScaling.toml` automatically.
- Moving a slider while a built-in preset is selected copies that preset into **Custom** first, so the built-in presets never change.
- The game's **Restore to Default Settings** button resets the current preset (Custom resets to vanilla values).
- With AI Limit Reforge installed its **Reforge** tab sits right below this one; the tab column is drawn a little tighter so everything fits.
- To hide the tab, set `settings_tab = false` under `[ui]` in `DifficultyScaling.toml`.

## Requirements

- [MelonLoader](https://melon-loader.com/) 0.7.3+ installed for AI Limit

### Steam Deck / Linux (Proton)

If running on Steam Deck or Linux via Proton, set this launch option in Steam:

```
WINEDLLOVERRIDES="version=n,b" %command%
```

Right-click AI Limit in Steam → Properties → General → Launch Options, paste the command above.

## Installation

1. Download and install MelonLoader for AI Limit if you haven't already
2. Copy `DifficultyScaling.dll` into your game's `Mods/` folder
3. Launch the game once. The mod creates its config file:
   ```
   <game>/Mods/DifficultyScaling.dll
   <game>/UserData/DifficultyScaling.toml   <- created on first launch, the only config file
   ```

**Upgrading from v2.x:** the gameplay modules moved to AI Limit Reforge (see above). Your file keeps working; the first time this version saves it, the old module sections are dropped and a copy of the file is kept as `DifficultyScaling.v2.toml` for Reforge to take them over from. If modules were switched on and Reforge is not installed, the MelonLoader console says so at launch.

**Upgrading from v1.x:** your old `Mods/DifficultyScaling_cfg/` folder is imported automatically on first launch (selected difficulty, custom values, per-user overrides). A built-in preset you had hand-edited is imported as *Custom*. The old folder is renamed to `DifficultyScaling_cfg.old` and can be deleted.

## The Config File

Everything lives in one file, `UserData/DifficultyScaling.toml`. The in-game **Settings > Difficulty Scaling** tab edits the same file, so use whichever you prefer. Hand edits are picked up while the game is running (checked every 2 seconds). See [`DifficultyScaling.toml`](DifficultyScaling.toml) for the full default file.

```toml
difficulty = "normal"   # custom | story | easy | normal | adept | hard
enabled = true          # false = base game values everywhere

[custom]                # values of the "custom" difficulty
monster_attack_multiplier = 1.0
monster_defense_multiplier = 1.0
player_attack_multiplier = 1.0
player_defense_multiplier = 1.0
player_hp_multiplier = 1.0
crystal_multiplier = 1.0
fall_death_height_multiplier = 1.0
ng_plus_step = 0.0

[ui]
settings_tab = true
```

`difficulty` also accepts the old names and numbers (`03`, `03_normal`).

The built-in difficulties are fixed (see *Preset Values* below). Moving any slider in-game while one of them is selected copies its values into `[custom]` and switches to Custom, so you can start from any preset and fine-tune.

### Multi-User (Windows Only)

If multiple people share the same PC, you can set per-user overrides in `DifficultyScaling.toml`:

```toml
difficulty = "normal"

[users]
Alice = "story"
Bob = "hard"
```

The mod detects the Windows username and loads that user's preset. Users not listed fall back to the default. Changes made in-game by a listed user update only that user's entry.

## Preset Values

| Preset | Monster Atk | Monster Def | Player Atk | Player Def | Player HP | Crystal | Fall Height |
|---|---|---|---|---|---|---|---|
| Story | x0.4 | x0.4 | x1.5 | x1.2 | x1.5 | x1.5 | x1.5 |
| Easy | x0.6 | x0.6 | x1.2 | x1.2 | x1.35 | x1.3 | x1.35 |
| Normal | x0.8 | x0.85 | x1.1 | x1.1 | x1.2 | x1.15 | x1.2 |
| Adept | x1.0 | x1.0 | x1.0 | x1.0 | x1.0 | x1.0 | x1.0 |
| Hard | x1.2 | x1.25 | x0.9 | x0.9 | x0.9 | x0.95 | x1.0 |

All multipliers are relative to the base game. **Adept** is identical to vanilla.

### What Each Setting Does

- **Monster Atk** — multiplies damage enemies deal to you
- **Monster Def** — multiplies enemy defense stats (damage reduction, resistances)
- **Player Atk** — multiplies damage you deal to enemies
- **Player Def** — multiplies your defense stats (damage reduction, resistances)
- **Player HP** — multiplies your max HP
- **Crystal** — multiplies crystal drops from enemies
- **Fall Height** — divides fall damage, so higher values survive longer falls (does not affect the 15-second void timer)
- **NG+ step** (`ng_plus_step`) — extra enemy damage and defense per NG+ cycle, e.g. `0.1` = +10% per cycle. `0` = off

Damage scaling is applied inside the game's own hit calculation, so knockdown, stagger and death checks all use the scaled damage. Poise/stagger damage is not scaled. Self-inflicted HP costs (HP-cost spells, self-destruct items), scripted boss HP events and death planes stay vanilla.

## Changelog

**v3.0.0**
- Difficulty Scaling is difficulty scaling again: Always Backstab, Blood Moon and Master Mode moved to the new **AI Limit Reforge** mod (along with its new Death Penalty, Hardcore Lives, Enemy Randomizer and Blood Moon Night). Reforge takes over your settings and save data.
- The Settings tab is a single page again (no sub-menu): switch, preset, the eight multipliers and Debug Logging.
- The on/off switch is now `enabled` at the top of the file (`[modules] difficulty_scaling` from 2.x is still read).
- Works side by side with AI Limit Reforge: both tabs share the Settings column, and both mods' damage changes stack on the same hit.

**v2.0.0**
- One config file: `UserData/DifficultyScaling.toml` replaces the `DifficultyScaling_cfg/` folder (imported automatically). Built-in presets are part of the mod; the file holds your choice, Custom values and options.
- New native **Difficulty Scaling** tab in the game's Settings menu, with sections (sub-pages) and a description of every row: switch presets and edit every value live, saved automatically.
- Modules: every feature can be switched on and off on its own (`[modules]`).
- New **Blood Moon** game mode: kills stay dead until the Blood Moon rises.
- New **Master Mode**: enemies regenerate when left alone.
- On-screen notifications through the game's own HUD banner.
- Merged **AlwaysBackStab** into this mod, now Elden Ring style: any normal enemy, any time, never bosses (respects the game's list of backstab-capable actions, reports a real backstab instead of an execution, faster target search, skips dead and invincible enemies).
- Fixed: dying to a knockdown/launch hit with HP left when enemy damage was scaled. Scaling now happens before the game's lethal-hit check.
- Fixed: player damage multiplier was applied to scripted boss HP changes (phase transitions, companions dying), and enemy damage multiplier to HP-cost spells, self-destruct and death planes.
- Fixed: defense multipliers above 1 could push damage reduction to 100%+ (immunity); weaknesses (negative resistances) now shrink with more defense instead of growing.
- Fixed: crystal multiplier could not change after the first load; now re-applied live with correct rounding.
- Player damage multiplier now also applies to backstabs, executions and poison/infect/puncture you inflict.
- New: optional NG+ enemy scaling (`ng_plus_step`).
- Updated for the current game version.

**v1.2.6** — Fixed quoted TOML keys breaking Windows per-user difficulty overrides.

**v1.2.5** — Fixed fall death height scaling. Removed GetDeadHigh patch.

**v1.2.4** — Migrated to config.toml with Windows multi-user support.

## Debug Logging

Toggle **Debug Logging** in the Difficulty Scaling tab, or set `debug = true` in `DifficultyScaling.toml`, for verbose logging in the MelonLoader console.

The mod also writes `UserData/DifficultyScaling.log` every launch (hooks installed, errors with full stack traces). Attach it to bug reports.

## Building

See `AGENTS.md`. The mod compiles against the Il2Cpp interop assemblies MelonLoader generates on first launch (`<game>/MelonLoader/Il2CppAssemblies`). Right after a game update, before launching, they can be generated from an Il2CppDumper dump with `tools/InteropGen` and passed with `-p:InteropDir=...` (or `INTEROP_DIR=... python3 release.py`).
