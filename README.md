# AI Limit - Difficulty Scaling

Difficulty scaling mod for AI Limit. Pick a preset or tune every value live from the game's own Settings menu.

A MelonLoader mod for **AI Limit** that lets you customize game difficulty through presets. Choose from 5 difficulty levels plus a custom preset. Scales monster stats, player stats, crystal drops, fall damage and NG+ enemies.

It is built from **modules** you switch on and off individually (like Elden Ring Reforged's module list):

| Module | What it does | Default |
|---|---|---|
| **Difficulty Scaling** | Presets and multipliers (damage, defense, HP, crystals, fall damage, NG+) | on |
| **Always Backstab** | Elden Ring style backstabs: any normal enemy, any time, from behind. Never bosses | off |
| **Blood Moon** | Killed enemies stay dead through rests and deaths until the Blood Moon rises (Breath of the Wild / Tears of the Kingdom) | off |
| **Master Mode** | Enemies regenerate health when you leave them alone (Breath of the Wild Master Mode) | off |
| **Death Penalty** | Dying costs extra crystals and max HP until you rest, and brings the Blood Moon closer | off |
| **Hardcore Lives** | A limited number of lives per save; bosses give one back. Out of lives = run over | off |
| **Enemy Randomizer** | Every enemy rolls its own damage and toughness; some are Champions | off |

## In-Game Menu (v2.0)

Open **Settings** (title screen or pause menu). There is a new **Difficulty Scaling** tab above *Quit Game*. It is a native page of the game's menu, so it works with mouse, keyboard and controller like the other tabs.

Clicking it swaps the tab column for the mod's own sections (and a **Back** button to return to the game's tabs). Pick a section to edit its rows:

| Section | Rows |
|---|---|
| Modules | One on/off switch per module |
| Difficulty | Difficulty Scaling on/off, Difficulty Preset, Enemy Damage, Enemy Defense, Player Damage, Player Defense, Player Max HP, Crystal Gain, Fall Tolerance, NG+ Enemy Boost |
| Backstab | Always Backstab on/off, Include Elite Enemies, Ignore No-Backstab Flag, Large Enemies (Experimental), Backstab Range, Backstab Angle |
| Blood Moon | Blood Moon on/off, Blood Moon Interval, Blood Moon Night, Night Enemy Damage, Status (fallen enemies, minutes to the next moon), Raise Blood Moon |
| Master Mode | Master Mode on/off, Regen Delay, Regen Speed, Bosses Regenerate |
| Challenge | Death Penalty on/off, Extra Crystal Loss, Max HP Loss per Death, Blood Moon Closer, Hardcore Lives on/off, Lives, Bosses Grant a Life, Status (lives left, max HP lost), Restore Lives |
| Randomizer | Enemy Randomizer on/off, Stat Variation, Champion Chance, Champion Strength, Randomize Bosses |
| General | Notifications, Test Notification, Debug Logging |

- A box under the rows explains whichever row is selected.
- Changes apply **immediately**, mid-fight included, and are saved to `UserData/DifficultyScaling.toml` automatically.
- Moving a slider while a built-in preset is selected copies that preset into **Custom** first, so the built-in presets never change.
- The game's **Restore to Default Settings** button resets the current section only (on Difficulty: the current preset; Custom resets to vanilla values).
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

**Upgrading from v1.x:** your old `Mods/DifficultyScaling_cfg/` folder is imported automatically on first launch (selected difficulty, custom values, per-user overrides). A built-in preset you had hand-edited is imported as *Custom*. The old folder is renamed to `DifficultyScaling_cfg.old` and can be deleted.

## The Config File

Everything lives in one file, `UserData/DifficultyScaling.toml`. The in-game **Settings > Difficulty Scaling** tab edits the same file, so use whichever you prefer. Hand edits are picked up while the game is running (checked every 2 seconds). See [`DifficultyScaling.toml`](DifficultyScaling.toml) for the full default file.

```toml
difficulty = "normal"   # custom | story | easy | normal | adept | hard

[custom]                # values of the "custom" difficulty
monster_attack_multiplier = 1.0
monster_defense_multiplier = 1.0
player_attack_multiplier = 1.0
player_defense_multiplier = 1.0
player_hp_multiplier = 1.0
crystal_multiplier = 1.0
fall_death_height_multiplier = 1.0
ng_plus_step = 0.0

[modules]               # switch whole features on or off
difficulty_scaling = true
always_backstab = false
blood_moon = false
master_mode = false

[backstab]              # options of each module in its own section
elites = true
any_enemy = true
force_all = false
range = 2.5
angle = 40.0

[blood_moon]
interval_minutes = 60.0
night_minutes = 5.0
night_damage = 0.25

[master_mode]
delay_seconds = 6.0
regen_percent = 0.02
bosses = false

[death_penalty]
crystal_loss = 0.25
max_hp_loss = 0.1
blood_moon_minutes = 5.0

[hardcore]
lives = 3.0
boss_lives = true

[randomizer]
variation = 0.25
champion_chance = 0.1
champion_power = 0.5
bosses = false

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

## Always Backstab (Elden Ring style)

Formerly the separate **AlwaysBackStab** mod; it is now built in, so **delete `AlwaysBackStab.dll`** from `Mods/` if you have it (the built-in module stays disabled while it is installed).

Get behind a normal enemy and attack: you backstab it, even if it is already fighting you, the way Elden Ring works. The game itself only allows backstabs on enemies that haven't noticed you.

- **Bosses and mini-bosses can never be backstabbed** (the game marks them as Boss / LittleBoss, or as part of a big boss).
- **Include Elite Enemies** (`elites`, on): elite variants count as normal enemies.
- **Ignore No-Backstab Flag** (`any_enemy`, on): also enemies the game never lets you backstab, as long as they have a backstab animation and aren't large.
- **Large Enemies (Experimental)** (`force_all`, off): everything except bosses, including large enemies and enemies without a backstab animation. Animations may look wrong.
- **Backstab Range / Angle**: how close behind the enemy you must stand (metres) and how far off its back (degrees).

## Blood Moon (game mode)

Like Breath of the Wild / Tears of the Kingdom: enemies you kill **stay dead** when you rest at a save point, die or reload the area. After **Blood Moon Interval** minutes of play time (menus and loading screens don't count) the Blood Moon rises with an on-screen message, and every fallen enemy returns at your next rest.

- Bosses aren't affected; the game already keeps them dead. Summoned enemies return with their summoner.
- **Blood Moon Night** (5 min, `night_minutes`): after the moon rises, enemies deal **Night Enemy Damage** (+25%, `night_damage`) extra until it sets. 0 minutes = off.
- **Raise Blood Moon > Raise Now** brings everything back right away; **Status** shows how many enemies are down and the time left.
- Kills are tracked per save slot (and per NG+ cycle) in `UserData/DifficultyScaling.state`. The game's own save files are **never modified**: turn the module off or delete that file and every enemy is back.

## Master Mode (regeneration)

Like Breath of the Wild's Master Mode: an enemy that hasn't been hurt for **Regen Delay** seconds heals **Regen Speed** percent of its max HP per second until it is full again. Keep up the pressure. Bosses only regenerate with **Bosses Regenerate** on.

## Death Penalty

Dying hurts more. All three parts can be set to Off on their own:

- **Extra Crystal Loss** (25%): this share of the crystals you carry is lost on death, on top of what the game itself takes.
- **Max HP Loss per Death** (10%): every death lowers your max HP, down to half. **Resting at a save point** restores it (a message says so).
- **Blood Moon Closer** (5 min): with Blood Moon on, every death brings the next Blood Moon this much closer.

## Hardcore Lives

Each save gets **Lives** (3). Every death costs one, and a message tells you how many are left. When the last one goes, the run is over: you're returned to the title screen, and loading that save sends you back again while the module is on.

- **Bosses Grant a Life**: defeating a boss or mini-boss gives one lost life back.
- **Nothing is ever deleted.** To keep playing a finished run, raise **Lives**, turn the module off, or use **Challenge > Restore Lives** in game.
- Deaths are counted the moment you die (quitting from the death screen doesn't undo them), per save slot and NG+ cycle, in `UserData/DifficultyScaling.state`.

## Enemy Randomizer

Every enemy rolls its own **damage** (how hard it hits you) and **toughness** (how much damage it takes to bring down), up to **Stat Variation** (±25%) either way. **Champion Chance** (10%) of enemies become Champions with **Champion Strength** (+50%) more of both, announced with a message the first time you trade blows. Enemies roll again when they respawn (rest, death, area change). Bosses only roll with **Randomize Bosses**, and never become Champions.

## Changelog

**Unreleased**
- New **Death Penalty** module: extra crystal loss, max HP loss until you rest, deaths bring the Blood Moon closer.
- New **Hardcore Lives** module: limited lives per save, bosses restore one, the run ends when they're gone (nothing is deleted).
- New **Enemy Randomizer** module: per-enemy damage and toughness, Champions.
- New **Blood Moon Night**: enemies hit harder for a few minutes after the Blood Moon rises.
- Menu: new **Challenge** and **Randomizer** sections.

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

Toggle **Debug Logging** in Difficulty Scaling > General, or set `debug = true` in `DifficultyScaling.toml`, for verbose logging in the MelonLoader console.

The mod also writes `UserData/DifficultyScaling.log` every launch (hooks installed, errors with full stack traces). Attach it to bug reports.

## Building

See `AGENTS.md`. The mod compiles against the Il2Cpp interop assemblies MelonLoader generates on first launch (`<game>/MelonLoader/Il2CppAssemblies`). Right after a game update, before launching, they can be generated from an Il2CppDumper dump with `tools/InteropGen` and passed with `-p:InteropDir=...` (or `INTEROP_DIR=... python3 release.py`).
