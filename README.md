# AI Limit - Difficulty Scaling

![AI Limit Difficulty Scaling](assets/ail_banner_1920x1080.jpg)

Make **AI Limit** as easy or as hard as you want. Pick a difficulty preset, or fine-tune every value yourself, right from the game's own Settings menu.

## In-Game Settings

![The Difficulty Scaling tab in the game's Settings menu](assets/settings_menu.jpg)

Open **Settings** from the title screen **or in the middle of gameplay** and choose the **Difficulty Scaling** tab. It works with mouse, keyboard and controller like every other tab, and the box at the bottom explains whatever row you have selected.

**Every change applies instantly**, even mid-fight, and is saved automatically. So go ahead and experiment until you find the scaling that feels right for you. Boss too much right now? Turn it down, beat it, and turn it back up. Want more of a challenge? Crank it up.

> My number one rule: **play it fair.** But of course, it's your game. Do what you want.

## What You Can Change

| Setting | What it does |
|---|---|
| **Difficulty Scaling** | Master switch. Off = the normal game, whatever is set below |
| **Difficulty Preset** | Story, Easy, Normal, Adept (the base game), Hard or Custom |
| **Enemy Damage** | How hard enemies hit you |
| **Enemy Defense** | How much damage enemies shrug off |
| **Player Damage** | How hard you hit, including backstabs, executions and status effects |
| **Player Defense** | How much damage you shrug off |
| **Player Max HP** | Your health (your bar keeps the same fill when you change it) |
| **Crystal Gain** | Crystals dropped by enemies |
| **Fall Tolerance** | How far you can fall without dying |
| **NG+ Enemy Boost** | Extra enemy damage and defense for every NG+ cycle |

Moving a slider while a preset is selected switches you to **Custom**, starting from that preset's values, so the built-in presets always stay the same. **Restore to Default Settings** resets the current preset.

### The Presets

| Preset | Enemy Damage | Enemy Defense | Player Damage | Player Defense | Max HP | Crystals | Fall Tolerance |
|---|---|---|---|---|---|---|---|
| Story | 40% | 40% | 150% | 120% | 150% | 150% | 150% |
| Easy | 60% | 60% | 120% | 120% | 135% | 130% | 135% |
| Normal | 80% | 85% | 110% | 110% | 120% | 115% | 120% |
| **Adept** | 100% | 100% | 100% | 100% | 100% | 100% | 100% |
| Hard | 120% | 125% | 90% | 90% | 90% | 95% | 100% |

**Adept** is the base game.

## Want More? AI Limit Reforge

Looking for **Always Backstab**, **Blood Moon** or **Master Mode**? Since v3.0 they live in their own mod, **[AI Limit Reforge](https://github.com/CyrixJD115/AI-Limit_Reforge_Mod)**, along with Death Penalty, Hardcore Lives and the Enemy Randomizer. Use it together with Difficulty Scaling or on its own. It picks up your old settings automatically.

## Installation

1. Install [MelonLoader](https://melon-loader.com/) (0.7.3 or newer) for AI Limit.
2. Put `DifficultyScaling.dll` in the game's `Mods` folder.
3. Start the game and open **Settings > Difficulty Scaling**.

**Steam Deck / Linux:** in Steam, right-click AI Limit > Properties > General > Launch Options, and paste:

```
WINEDLLOVERRIDES="version=n,b" %command%
```

**Updating:** just replace the DLL. Your settings are kept.

## Config File (optional)

Everything you set in-game is saved to `UserData/DifficultyScaling.toml`. You can also edit it by hand; changes are picked up while the game is running.

```toml
difficulty = "normal"   # custom | story | easy | normal | adept | hard
enabled = true          # false = the normal game

[custom]                # your Custom values (1.0 = 100%)
monster_attack_multiplier = 1.0
monster_defense_multiplier = 1.0
player_attack_multiplier = 1.0
player_defense_multiplier = 1.0
player_hp_multiplier = 1.0
crystal_multiplier = 1.0
fall_death_height_multiplier = 1.0
ng_plus_step = 0.0      # 0.1 = +10% per NG+ cycle
```

**Sharing a Windows PC?** Give everyone their own difficulty:

```toml
[users]
Alice = "story"
Bob = "hard"
```

## Found a Bug?

Turn on **Debug Logging** in the Difficulty Scaling tab, play until it happens, and attach `UserData/DifficultyScaling.log` to your report.

## Changelog

See [CHANGELOG.md](CHANGELOG.md).
