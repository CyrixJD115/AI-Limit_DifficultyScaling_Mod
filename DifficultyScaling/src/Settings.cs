using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using MelonLoader;

namespace DifficultyScaling;

/// <summary>The tunable multipliers of one difficulty preset. 1.0 = base game.</summary>
public sealed class ScalingValues
{
    public float MonsterAttack = 1f;
    public float MonsterDefense = 1f;
    public float PlayerAttack = 1f;
    public float PlayerDefense = 1f;
    public float PlayerHp = 1f;
    public float Crystal = 1f;
    public float FallHeight = 1f;
    public float NgPlusStep = 0f;

    public ScalingValues Clone() => (ScalingValues)MemberwiseClone();

    public static ScalingValues Of(float monAtk, float monDef, float plAtk, float plDef, float hp, float crystal, float fall) =>
        new() { MonsterAttack = monAtk, MonsterDefense = monDef, PlayerAttack = plAtk, PlayerDefense = plDef, PlayerHp = hp, Crystal = crystal, FallHeight = fall };

    public static ScalingValues FromToml(Dictionary<string, string> t, ScalingValues fallback = null)
    {
        fallback ??= new ScalingValues();
        var v = new ScalingValues
        {
            MonsterAttack = TomlConfig.GetFloat(t, "monster_attack_multiplier", fallback.MonsterAttack),
            MonsterDefense = TomlConfig.GetFloat(t, "monster_defense_multiplier", fallback.MonsterDefense),
            PlayerAttack = TomlConfig.GetFloat(t, "player_attack_multiplier", fallback.PlayerAttack),
            PlayerDefense = TomlConfig.GetFloat(t, "player_defense_multiplier", fallback.PlayerDefense),
            PlayerHp = TomlConfig.GetFloat(t, "player_hp_multiplier", fallback.PlayerHp),
            Crystal = TomlConfig.GetFloat(t, "crystal_multiplier", fallback.Crystal),
            NgPlusStep = TomlConfig.GetFloat(t, "ng_plus_step", fallback.NgPlusStep),
        };
        v.FallHeight = TomlConfig.GetFloat(t, "fall_death_height_multiplier", t.ContainsKey("player_hp_multiplier") ? v.PlayerHp : fallback.FallHeight);
        v.Sanitize();
        return v;
    }

    public void Sanitize()
    {
        static float C(float x, float lo, float hi, float def) => float.IsNaN(x) || float.IsInfinity(x) ? def : Math.Clamp(x, lo, hi);
        MonsterAttack = C(MonsterAttack, 0.01f, 20f, 1f);
        MonsterDefense = C(MonsterDefense, 0.01f, 20f, 1f);
        PlayerAttack = C(PlayerAttack, 0.01f, 20f, 1f);
        PlayerDefense = C(PlayerDefense, 0.01f, 20f, 1f);
        PlayerHp = C(PlayerHp, 0.05f, 20f, 1f);
        Crystal = C(Crystal, 0f, 100f, 1f);
        FallHeight = C(FallHeight, 0.1f, 20f, 1f);
        NgPlusStep = C(NgPlusStep, 0f, 5f, 0f);
    }

    public bool SameAs(ScalingValues o) =>
        Math.Abs(MonsterAttack - o.MonsterAttack) < 1e-4f && Math.Abs(MonsterDefense - o.MonsterDefense) < 1e-4f &&
        Math.Abs(PlayerAttack - o.PlayerAttack) < 1e-4f && Math.Abs(PlayerDefense - o.PlayerDefense) < 1e-4f &&
        Math.Abs(PlayerHp - o.PlayerHp) < 1e-4f && Math.Abs(Crystal - o.Crystal) < 1e-4f &&
        Math.Abs(FallHeight - o.FallHeight) < 1e-4f && Math.Abs(NgPlusStep - o.NgPlusStep) < 1e-4f;

    private static void L(StringBuilder sb, string kv, string comment) => sb.AppendLine(kv.PadRight(40) + "# " + comment);

    public void AppendToml(StringBuilder sb)
    {
        L(sb, $"monster_attack_multiplier = {TomlConfig.F(MonsterAttack)}", "damage enemies deal to you");
        L(sb, $"monster_defense_multiplier = {TomlConfig.F(MonsterDefense)}", "enemy damage reduction (higher = enemies take less damage)");
        L(sb, $"player_attack_multiplier = {TomlConfig.F(PlayerAttack)}", "damage you deal");
        L(sb, $"player_defense_multiplier = {TomlConfig.F(PlayerDefense)}", "your damage reduction");
        L(sb, $"player_hp_multiplier = {TomlConfig.F(PlayerHp)}", "your max HP");
        L(sb, $"crystal_multiplier = {TomlConfig.F(Crystal)}", "crystals dropped by enemies");
        L(sb, $"fall_death_height_multiplier = {TomlConfig.F(FallHeight)}", "higher = survive longer falls (not the void-fall timer)");
        L(sb, $"ng_plus_step = {TomlConfig.F(NgPlusStep)}", "extra enemy damage/defense per NG+ cycle (0.1 = +10%)");
    }
}

public sealed class Preset
{
    public string Key;          // "normal"
    public string Number;       // "03"
    public string DisplayName;  // "Normal"
    public ScalingValues Values;
    public bool IsCustom => Key == "custom";
}

/// <summary>
/// All runtime settings, stored in ONE file: UserData/DifficultyScaling.toml.
/// Built-in presets are defined here in code; the file holds the selected preset, the
/// Custom preset's values, backstab and UI options and Windows per-user overrides.
/// Everything is editable by hand or from the in-game Settings &gt; Difficulty tab, and
/// in-game changes are written back (debounced, atomic).
/// </summary>
public static class Settings
{
    public const string LOG = "[Difficulty Scaling]";
    public const string FileName = "DifficultyScaling.toml";

    public static readonly List<Preset> Presets = new()
    {
        new() { Key = "custom", Number = "00", DisplayName = "Custom", Values = new ScalingValues() },
        new() { Key = "story",  Number = "01", DisplayName = "Story",  Values = ScalingValues.Of(0.4f, 0.4f, 1.5f, 1.2f, 1.5f, 1.5f, 1.5f) },
        new() { Key = "easy",   Number = "02", DisplayName = "Easy",   Values = ScalingValues.Of(0.6f, 0.6f, 1.2f, 1.2f, 1.35f, 1.3f, 1.35f) },
        new() { Key = "normal", Number = "03", DisplayName = "Normal", Values = ScalingValues.Of(0.8f, 0.85f, 1.1f, 1.1f, 1.2f, 1.15f, 1.2f) },
        new() { Key = "adept",  Number = "04", DisplayName = "Adept (base game)", Values = ScalingValues.Of(1f, 1f, 1f, 1f, 1f, 1f, 1f) },
        new() { Key = "hard",   Number = "05", DisplayName = "Hard",   Values = ScalingValues.Of(1.2f, 1.25f, 0.9f, 0.9f, 0.9f, 0.95f, 1f) },
    };
    public const int CustomIndex = 0;

    public static string ConfigPath { get; private set; }
    public static int ActiveIndex { get; private set; } = 4;
    public static Preset Active => Presets[ActiveIndex];

    /// <summary>Live values used by every patch. Never null.</summary>
    public static ScalingValues Current { get; private set; } = new();

    /// <summary>Multipliers actually applied: base game values while the module is off.</summary>
    public static ScalingValues Effective => ScalingModule.Enabled ? Current : Identity;
    private static readonly ScalingValues Identity = new();

    public static bool Debug;
    public static bool Notifications = true;
    public static bool SettingsTabEnabled = true;

    // ------------------------------------------------------------------ modules

    public static readonly Module ScalingModule = new("difficulty_scaling", "Difficulty Scaling", true,
        "Scales damage, defense, max HP, crystals and fall damage with the selected difficulty. " +
        "Off = base game values everywhere, whatever preset is selected.");

    public static readonly Module BackstabModule = new("always_backstab", "Always Backstab", false,
        "Elden Ring style backstabs: get behind any normal enemy and press attack to backstab it, " +
        "even after it has noticed you. Bosses and mini-bosses can never be backstabbed.")
        { Section = "backstab" };
    public static readonly BoolOpt BackstabElites = BackstabModule.Add(new BoolOpt("elites", "Include Elite Enemies", true,
        "Elite enemies (stronger named variants) can be backstabbed as well. Bosses never can."));
    public static readonly BoolOpt BackstabAnyEnemy = BackstabModule.Add(new BoolOpt("any_enemy", "Ignore No-Backstab Flag", true,
        "Also enemies the game normally never lets you backstab, as long as they have a backstab animation. " +
        "Off = only enemies the game allows, but at any time."));
    public static readonly BoolOpt BackstabForce = BackstabModule.Add(new BoolOpt("force_all", "Large Enemies (Experimental)", false,
        "Experimental: also large enemies and enemies without a backstab animation. Animations may look wrong."));
    public static readonly FloatOpt BackstabRange = BackstabModule.Add(new FloatOpt("range", "Backstab Range", 2.5f, 1f, 5f, 0.25f,
        v => FloatOpt.Num(v, " m"), "How close behind the enemy you must be, in metres. The game's own value is about 2 m."));
    public static readonly FloatOpt BackstabAngle = BackstabModule.Add(new FloatOpt("angle", "Backstab Angle", 40f, 10f, 90f, 5f,
        v => FloatOpt.Num(v, "°"), "How far from straight behind the enemy you may stand, in degrees."));

    public static readonly Module BloodMoonModule = new("blood_moon", "Blood Moon", false,
        "Enemies you kill stay dead when you rest or die, until the Blood Moon rises after a set amount of play time " +
        "and brings every fallen enemy back. Bosses are not affected. The kill list is kept per save slot.");
    public static readonly FloatOpt BloodMoonInterval = BloodMoonModule.Add(new FloatOpt("interval_minutes", "Blood Moon Interval", 60f, 10f, 240f, 5f,
        v => FloatOpt.Num(v, " min"), "Minutes of play time (menus and loading excluded) between two Blood Moons."));

    public static readonly FloatOpt BloodMoonNight = BloodMoonModule.Add(new FloatOpt("night_minutes", "Blood Moon Night", 5f, 0f, 30f, 1f,
        v => v <= 0.0001f ? "Off" : FloatOpt.Num(v, " min"), "Minutes of play after the Blood Moon rises during which enemies hit harder. Off = no empowered night."));
    public static readonly FloatOpt BloodMoonFury = BloodMoonModule.Add(new FloatOpt("night_damage", "Night Enemy Damage", 0.25f, 0f, 1f, 0.05f,
        v => "+" + FloatOpt.Pct(v), "Extra damage enemies deal during a Blood Moon Night, on top of the difficulty."));

    public static readonly Module MasterModeModule = new("master_mode", "Master Mode", false,
        "Enemies slowly regenerate health when they have not been hit for a few seconds, like Master Mode in " +
        "Breath of the Wild. Keep up the pressure or lose your progress.");
    public static readonly FloatOpt RegenDelay = MasterModeModule.Add(new FloatOpt("delay_seconds", "Regen Delay", 6f, 1f, 30f, 1f,
        v => FloatOpt.Num(v, " s"), "Seconds an enemy must go without being hit before it starts to heal."));
    public static readonly FloatOpt RegenRate = MasterModeModule.Add(new FloatOpt("regen_percent", "Regen Speed", 0.02f, 0.005f, 0.1f, 0.005f,
        v => (v * 100f).ToString("0.#", CultureInfo.InvariantCulture) + "% / s", "Share of its max HP an enemy heals per second while regenerating."));
    public static readonly BoolOpt RegenBosses = MasterModeModule.Add(new BoolOpt("bosses", "Bosses Regenerate", false,
        "Bosses and mini-bosses regenerate too. Very hard."));

    public static readonly Module DeathPenaltyModule = new("death_penalty", "Death Penalty", false,
        "Dying costs more: extra crystals, a share of your max HP until you rest at a save point, " +
        "and (with Blood Moon on) the next Blood Moon comes sooner.");
    public static readonly FloatOpt PenaltyCrystals = DeathPenaltyModule.Add(new FloatOpt("crystal_loss", "Extra Crystal Loss", 0.25f, 0f, 1f, 0.05f,
        v => v <= 0.0001f ? "Off" : FloatOpt.Pct(v), "Share of the crystals you carry that is lost on death, on top of what the game itself takes."));
    public static readonly FloatOpt PenaltyMaxHp = DeathPenaltyModule.Add(new FloatOpt("max_hp_loss", "Max HP Loss per Death", 0.1f, 0f, 0.25f, 0.05f,
        v => v <= 0.0001f ? "Off" : "-" + FloatOpt.Pct(v), "Every death lowers your max HP by this much (down to half). Resting at a save point restores it."));
    public static readonly FloatOpt PenaltyMoon = DeathPenaltyModule.Add(new FloatOpt("blood_moon_minutes", "Blood Moon Closer", 5f, 0f, 30f, 1f,
        v => v <= 0.0001f ? "Off" : "-" + FloatOpt.Num(v, " min"), "With the Blood Moon module on, every death brings the next Blood Moon this many minutes closer."));

    public static readonly Module HardcoreModule = new("hardcore", "Hardcore Lives", false,
        "Each save has a limited number of lives. When the last one is lost the run is over and you return to the " +
        "title screen; the save then stays locked while this module is on. Nothing is deleted: raise Lives or turn " +
        "the module off to continue.");
    public static readonly FloatOpt Lives = HardcoreModule.Add(new FloatOpt("lives", "Lives", 3f, 1f, 20f, 1f,
        v => FloatOpt.Num(v, ""), "How many deaths a save can take. The run ends on the last one."));
    public static readonly BoolOpt BossLives = HardcoreModule.Add(new BoolOpt("boss_lives", "Bosses Grant a Life", true,
        "Defeating a boss or mini-boss gives back one lost life."));

    public static readonly Module RandomizerModule = new("randomizer", "Enemy Randomizer", false,
        "Every enemy rolls its own damage and toughness, so no two fights are the same. Some become Champions: much " +
        "stronger, announced with a message. Enemies roll again when they respawn.");
    public static readonly FloatOpt RandVariation = RandomizerModule.Add(new FloatOpt("variation", "Stat Variation", 0.25f, 0f, 0.5f, 0.05f,
        v => v <= 0.0001f ? "Off" : "±" + FloatOpt.Pct(v), "How far an enemy's damage and toughness may differ from normal, either way."));
    public static readonly FloatOpt ChampionChance = RandomizerModule.Add(new FloatOpt("champion_chance", "Champion Chance", 0.1f, 0f, 0.5f, 0.05f,
        v => v <= 0.0001f ? "Off" : FloatOpt.Pct(v), "Chance that an enemy is a Champion."));
    public static readonly FloatOpt ChampionPower = RandomizerModule.Add(new FloatOpt("champion_power", "Champion Strength", 0.5f, 0.25f, 2f, 0.25f,
        v => "+" + FloatOpt.Pct(v), "Extra damage and toughness of a Champion."));
    public static readonly BoolOpt RandBosses = RandomizerModule.Add(new BoolOpt("bosses", "Randomize Bosses", false,
        "Bosses and mini-bosses roll too (they never become Champions)."));

    public static readonly List<Module> Modules = new()
        { ScalingModule, BackstabModule, BloodMoonModule, MasterModeModule, DeathPenaltyModule, HardcoreModule, RandomizerModule };

    public static bool BackstabEnabled => BackstabModule.Enabled;

    /// <summary>
    /// Troubleshooting only (not written unless present): [advanced] disable = "token,token".
    /// A hook whose label contains a token is skipped; "*" skips all hooks, "update" the per-frame work.
    /// </summary>
    public static string[] DisabledTokens = Array.Empty<string>();
    public static bool IsDisabled(string label) =>
        DisabledTokens.Any(t => t == "*" || label.Contains(t, StringComparison.OrdinalIgnoreCase));

    /// <summary>When a Windows [users] entry selected the preset, saves go to that entry.</summary>
    public static string UserKey { get; private set; }
    private static List<string> _userLines = new();
    private static List<string> _advanced = new();

    /// <summary>Raised after any value changes (from the menu or a reload).</summary>
    public static event Action Changed;
    /// <summary>Raised after the file was (re)read; every displayed value may differ.</summary>
    public static event Action Reloaded;

    private static bool _dirty;
    private static float _dirtyAt = -1f;

    // ------------------------------------------------------------------ load

    public static void Load(string userDataDir, string modsDir)
    {
        ConfigPath = Path.Combine(userDataDir, FileName);
        if (File.Exists(ConfigPath)) { Reload(); return; }

        if (Migration.TryImportOldFolder(Path.Combine(modsDir, "DifficultyScaling_cfg"), ConfigPath))
        {
            Reload();
            Write(); // re-save with comments
            return;
        }

        MelonLogger.Msg($"{LOG} Creating {ConfigPath}");
        ActiveIndex = FindPreset("normal");
        Presets[CustomIndex].Values = new ScalingValues();
        Current = Active.Values.Clone();
        Debug = false; Notifications = true; SettingsTabEnabled = true;
        foreach (var m in Modules) { m.Enabled.Reset(); m.ResetOptions(); }
        _userLines = new List<string>();
        Write();
        Reload();
    }

    public static void Reload()
    {
        var all = TomlConfig.ParseAll(ConfigPath);
        var root = TomlConfig.Section(all, "");
        var presetKey = TomlConfig.GetString(root, "difficulty", "normal");
        Debug = TomlConfig.GetBool(root, "debug", false);

        Presets[CustomIndex].Values = ScalingValues.FromToml(TomlConfig.Section(all, "custom"));

        Notifications = TomlConfig.GetBool(root, "notifications", true);
        var mods = TomlConfig.Section(all, "modules");
        foreach (var m in Modules)
        {
            var sec = TomlConfig.Section(all, m.Section);
            m.Enabled.Read(mods);
            // v2.0 pre-release files kept the switch inside the module's own section.
            if (!mods.ContainsKey(m.Key) && sec.ContainsKey("enabled")) m.Enabled.Value = TomlConfig.GetBool(sec, "enabled", m.Enabled.Default);
            foreach (var o in m.Options) o.Read(sec);
        }

        SettingsTabEnabled = TomlConfig.GetBool(TomlConfig.Section(all, "ui"), "settings_tab", true);
        _advanced = TomlConfig.RawSection(ConfigPath, "advanced");
        DisabledTokens = TomlConfig.GetString(TomlConfig.Section(all, "advanced"), "disable", "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (DisabledTokens.Length > 0) MelonLogger.Warning($"{LOG} Troubleshooting: disabled = {string.Join(", ", DisabledTokens)}");

        _userLines = TomlConfig.RawSection(ConfigPath, "users");
        UserKey = null;
        if (OperatingSystem.IsWindows())
        {
            var users = TomlConfig.Section(all, "users");
            var current = Environment.UserName;
            var key = users.Keys.FirstOrDefault(k => k.Equals(current, StringComparison.OrdinalIgnoreCase));
            if (key != null)
            {
                UserKey = key;
                presetKey = users[key];
                MelonLogger.Msg($"{LOG} Windows user '{current}' -> preset {presetKey}");
            }
        }

        int idx = FindPreset(presetKey);
        if (idx < 0)
        {
            MelonLogger.Warning($"{LOG} Unknown difficulty '{presetKey}', using Adept (base game). Valid: {string.Join(", ", Presets.Select(p => p.Key))}");
            idx = FindPreset("adept");
        }
        ActiveIndex = idx;
        Current = Active.Values.Clone();
        Changed?.Invoke();
        Reloaded?.Invoke();

        MelonLogger.Msg($"{LOG} Config: {ConfigPath}");
        MelonLogger.Msg($"{LOG} Preset: {Active.DisplayName} | {Describe()}");
    }

    /// <summary>Accepts "normal", "03", "3", "03_normal" (old folder names), case-insensitive.</summary>
    public static int FindPreset(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return -1;
        key = key.Trim().ToLowerInvariant();
        int us = key.IndexOf('_');
        if (us > 0) key = key[(us + 1)..];
        return Presets.FindIndex(p => p.Key == key || p.Number == key || p.Number.TrimStart('0') == key.TrimStart('0') && key.Length <= 2);
    }

    public static string Describe()
    {
        var c = Current;
        return $"EnemyAtk x{c.MonsterAttack} | EnemyDef x{c.MonsterDefense} | PlayerAtk x{c.PlayerAttack} | " +
               $"PlayerDef x{c.PlayerDefense} | PlayerHP x{c.PlayerHp} | Crystal x{c.Crystal} | " +
               $"FallHeight x{c.FallHeight} | NG+Step {c.NgPlusStep} | Modules: " +
               string.Join(", ", Modules.Select(m => m.Name + (m.Enabled ? " on" : " off")));
    }

    // ------------------------------------------------------------------ mutate

    public static void ActivatePreset(int index)
    {
        if (index < 0 || index >= Presets.Count) return;
        ActiveIndex = index;
        Current = Active.Values.Clone();
        MarkDirty();
    }

    /// <summary>
    /// Change multipliers. Built-in presets are never changed: editing while one is selected
    /// copies its values into Custom first and switches to Custom.
    /// </summary>
    public static void Edit(Action<ScalingValues> mutate)
    {
        if (!Active.IsCustom) ActiveIndex = CustomIndex;
        mutate(Current);
        Current.Sanitize();
        Presets[CustomIndex].Values = Current.Clone();
        MarkDirty();
    }

    public static void Set(BoolOpt o, bool v)
    {
        if (o.Value == v) return;
        o.Value = v;
        MelonLogger.Msg($"{LOG} {o.Label} -> {(v ? "on" : "off")}");
        MarkDirty();
    }

    public static void Set(FloatOpt o, float v)
    {
        if (Math.Abs(o.Value - v) < 1e-5f) return;
        o.Value = v;
        if (Debug) MelonLogger.Msg($"{LOG} {o.Label} -> {o.Format(v)}");
        MarkDirty();
    }
    public static void SetDebug(bool value) { Debug = value; MarkDirty(); }
    public static void SetNotifications(bool value) { Notifications = value; MarkDirty(); }

    /// <summary>Reset a module page: its options back to defaults (the on/off switch is kept).</summary>
    public static void ResetModule(Module m) { m.ResetOptions(); MarkDirty(); }

    /// <summary>The menu's Reset button: Custom goes back to base game values, a built-in preset to its defaults.</summary>
    public static void ResetActive()
    {
        if (Active.IsCustom) Presets[CustomIndex].Values = new ScalingValues();
        Current = Active.Values.Clone();
        MarkDirty();
    }

    public static void MarkDirty()
    {
        _dirty = true;
        _dirtyAt = UnityEngine.Time.realtimeSinceStartup;
        Changed?.Invoke();
    }

    // ------------------------------------------------------------------ save

    /// <summary>Called every frame; writes pending changes once edits settle.</summary>
    public static void Tick()
    {
        if (!_dirty) { WatchFile(); return; }
        if (UnityEngine.Time.realtimeSinceStartup - _dirtyAt < 0.75f) return;
        Flush();
    }

    public static void Flush()
    {
        if (!_dirty) return;
        _dirty = false;
        try
        {
            Write();
            if (Debug) MelonLogger.Msg($"{LOG} Saved {ConfigPath}");
        }
        catch (Exception ex)
        {
            MelonLogger.Error($"{LOG} Failed to save settings: {ex.Message}");
        }
    }

    private static DateTime _knownWrite;
    private static float _nextWatch;

    /// <summary>Pick up hand edits to the file while the game is running.</summary>
    private static void WatchFile()
    {
        float now = UnityEngine.Time.realtimeSinceStartup;
        if (now < _nextWatch || ConfigPath == null) return;
        _nextWatch = now + 2f;
        try
        {
            var t = File.GetLastWriteTimeUtc(ConfigPath);
            if (_knownWrite == default) { _knownWrite = t; return; }
            if (t == _knownWrite) return;
            _knownWrite = t;
            MelonLogger.Msg($"{LOG} {FileName} changed on disk, reloading");
            Reload();
        }
        catch { }
    }

    private static void Write()
    {
        var users = new List<string>(_userLines);
        string globalDifficulty = Active.Key;
        if (UserKey != null)
        {
            // Update this Windows user's entry and leave the global default alone.
            globalDifficulty = TomlConfig.GetString(TomlConfig.Parse(ConfigPath), "difficulty", "normal");
            bool replaced = false;
            for (int i = 0; i < users.Count; i++)
            {
                var t = users[i].Trim();
                int eq = t.IndexOf('=');
                if (t.StartsWith("#") || eq < 0) continue;
                if (t[..eq].Trim().Trim('"').Equals(UserKey, StringComparison.OrdinalIgnoreCase))
                {
                    users[i] = $"{TomlConfig.Q(UserKey)} = {TomlConfig.Q(Active.Key)}";
                    replaced = true;
                }
            }
            if (!replaced) users.Add($"{TomlConfig.Q(UserKey)} = {TomlConfig.Q(Active.Key)}");
        }
        if (users.Count == 0)
        {
            users.Add("# Alice = \"story\"");
            users.Add("# Bob = \"hard\"");
        }

        var sb = new StringBuilder();
        sb.AppendLine("# AI Limit Difficulty Scaling");
        sb.AppendLine("# Edit this file, or change everything in-game: Settings > Difficulty Scaling.");
        sb.AppendLine("# Changes made in-game are saved here automatically. All multipliers: 1.0 = base game.");
        sb.AppendLine();
        sb.AppendLine("# custom | story | easy | normal | adept (= base game) | hard");
        sb.AppendLine($"difficulty = {TomlConfig.Q(globalDifficulty)}");
        sb.AppendLine();
        sb.AppendLine("# Verbose logging in the MelonLoader console");
        sb.AppendLine($"debug = {TomlConfig.B(Debug)}");
        sb.AppendLine("# On-screen messages (e.g. \"The Blood Moon rises\")");
        sb.AppendLine($"notifications = {TomlConfig.B(Notifications)}");
        sb.AppendLine();
        sb.AppendLine("# Switch whole features on or off. Each one's options are in its own section below.");
        sb.AppendLine("[modules]");
        foreach (var m in Modules) Line(sb, $"{m.Key} = {TomlConfig.B(m.Enabled)}", m.Name);
        sb.AppendLine();
        sb.AppendLine("# Values of the \"custom\" difficulty. Moving a slider in-game while another");
        sb.AppendLine("# difficulty is selected copies that difficulty here and switches to custom.");
        sb.AppendLine("[custom]");
        Presets[CustomIndex].Values.AppendToml(sb);
        sb.AppendLine();
        foreach (var m in Modules)
        {
            if (m.Options.Count == 0) continue;
            sb.AppendLine($"# {m.Name}");
            sb.AppendLine($"[{m.Section}]");
            foreach (var o in m.Options) o.AppendToml(sb);
            sb.AppendLine();
        }
        sb.AppendLine("[ui]");
        Line(sb, $"settings_tab = {TomlConfig.B(SettingsTabEnabled)}", "Difficulty Scaling tab in the game's Settings menu");
        sb.AppendLine();
        sb.AppendLine("# Windows only: per-user difficulty, <Windows user name> = \"<difficulty>\".");
        sb.AppendLine("[users]");
        foreach (var l in users) sb.AppendLine(l);
        if (_advanced.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("[advanced]");
            foreach (var l in _advanced) sb.AppendLine(l);
        }
        TomlConfig.WriteAtomic(ConfigPath, sb.ToString());
        try { _knownWrite = File.GetLastWriteTimeUtc(ConfigPath); } catch { }
    }

    private static void Line(StringBuilder sb, string kv, string comment) => sb.AppendLine(kv.PadRight(40) + "# " + comment);

    public static string Pct(float v) => (v * 100f).ToString("0", CultureInfo.InvariantCulture) + "%";
}
