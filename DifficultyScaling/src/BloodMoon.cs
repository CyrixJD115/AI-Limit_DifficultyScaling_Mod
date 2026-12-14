using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Il2Cpp;
using Il2CppArchiveDef;
using Il2CppGameDef;
using MonsterDefine = Il2CppGameDef.MonsterDefine;
using MelonLoader;
using UnityEngine;

namespace DifficultyScaling;

/// <summary>
/// Blood Moon game mode (Breath of the Wild / Tears of the Kingdom style).
///
/// How the game respawns enemies: resting or dying calls LevelRoot.ResetScene ->
/// ResetMonster, and loading an area runs Load_MonsterAsync. Both ask
/// InteractiveManager.GetActorStateModelByID(levelId, actorInstanceId) for every enemy
/// and skip ("keep dead") the ones whose model says IsDead. Normally only bosses
/// (MonsterDefine.NotRelife) are saved as dead.
///
/// This module remembers every normal enemy the player kills (MonsterDeadState.OnEnter)
/// and answers that lookup with "dead" for them, so they stay dead through rests,
/// deaths and area loads. The answer is a separate model object that is never put in the
/// game's dictionary, so nothing of this reaches the game's save file: turning the module
/// off (or removing the mod) brings every enemy back. After the configured play time the
/// Blood Moon rises, the kill list is cleared and fallen enemies return at the next rest.
///
/// Kill lists and the moon timer are kept per save slot in UserData/DifficultyScaling.state.
/// </summary>
internal static class BloodMoon
{
    private sealed class Ledger
    {
        public float Elapsed;                       // seconds of play since the last Blood Moon
        public readonly HashSet<long> Kills = new();
    }

    private static readonly Dictionary<string, Ledger> _ledgers = new();
    private static readonly Dictionary<long, MonsterStateModel> _fakeDead = new();
    private static Ledger _cur;
    private static string _curKey;
    private static string _path;
    private static bool _dirty;
    private static float _nextSave, _nextKey;
    private static bool _pendingReturnNotice;
    private static float _nightLeft; // seconds of empowered night left (play time, not saved)

    /// <summary>Enemy damage factor: above 1 during a Blood Moon Night.</summary>
    public static float EnemyDamageBoost => _nightLeft > 0f && Settings.BloodMoonModule.Enabled ? 1f + Settings.BloodMoonFury : 1f;
    public static bool NightActive => _nightLeft > 0f && Settings.BloodMoonModule.Enabled;

    private static long Id(int level, int actor) => ((long)level << 32) | (uint)actor;

    public static void MarkDirty() => _dirty = true;

    /// <summary>Bring the next Blood Moon closer by <paramref name="seconds"/> of play time (Death Penalty).</summary>
    public static void Advance(float seconds)
    {
        if (!Settings.BloodMoonModule.Enabled || seconds <= 0f) return;
        RefreshKey(force: true);
        if (_cur == null) return;
        _cur.Elapsed += seconds;
        _dirty = true;
    }

    public static int KillCount => _cur?.Kills.Count ?? 0;
    public static float MinutesLeft => _cur == null ? Settings.BloodMoonInterval : Math.Max(0f, Settings.BloodMoonInterval - _cur.Elapsed / 60f);

    public static void Install(string userDataDir)
    {
        _path = Path.Combine(userDataDir, "DifficultyScaling.state");
        Load();

        Patcher.Patch("InteractiveManager.GetActorStateModelByID",
            typeof(InteractiveManager).GetMethod(nameof(InteractiveManager.GetActorStateModelByID)),
            postfix: Patcher.Hook(nameof(StatePostfix)));
        Patcher.Patch("MonsterDeadState.OnEnter (blood moon)",
            typeof(MonsterDeadState).GetMethod("OnEnter", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic),
            postfix: Patcher.Hook(nameof(DeadPostfix)));
        Patcher.Patch("LevelRoot.ResetScene (blood moon)", typeof(LevelRoot).GetMethod(nameof(LevelRoot.ResetScene)),
            postfix: Patcher.Hook(nameof(ResetScenePostfix)), required: false);
    }

    // ------------------------------------------------------------------ hooks

    private static void StatePostfix(int levelID, int monsterID, ref MonsterStateModel __result)
    {
        if (_cur == null || _cur.Kills.Count == 0 || !Settings.BloodMoonModule.Enabled) return;
        try
        {
            long id = Id(levelID, monsterID);
            if (!_cur.Kills.Contains(id)) return;
            if (__result != null && __result.IsDead) return;
            if (!_fakeDead.TryGetValue(id, out var fake) || fake == null)
            {
                fake = new MonsterStateModel { ID = monsterID, LevelID = levelID, IsDead = true };
                _fakeDead[id] = fake;
            }
            fake.IsDead = true;
            __result = fake;
        }
        catch (Exception ex)
        {
            if (Settings.Debug) MelonLogger.Warning($"{Settings.LOG} blood moon lookup: {ex.Message}");
        }
    }

    private static void DeadPostfix(MonsterDeadState __instance)
    {
        try { Challenge.OnMonsterDead(__instance?._Owner); } catch { }   // this hook is shared: one hook per game method
        if (!Settings.BloodMoonModule.Enabled) return;
        try
        {
            var mon = __instance._Owner;
            if (mon == null) return;
            var def = mon.Define;
            if (def == null || def.NotRelife || Backstab.IsBoss(def)) return;   // bosses: the game handles them
            var t = def.MyActorType;
            if (t == ActorType.NPC || t == ActorType.Assistant || t == ActorType.Player) return;
            var setting = mon._ActorSetting;
            if (setting == null || setting.ActorInstanceID == 0 || setting.SummonGroupID != 0) return; // summons respawn with their summoner
            var level = LevelLoadManager.Instance?.CurLevelRoot?.LevelModel;
            if (level == null) return;

            RefreshKey(force: true);
            if (_cur == null) return;
            if (_cur.Kills.Add(Id(level.ID, setting.ActorInstanceID)))
            {
                _dirty = true;
                if (Settings.Debug) MelonLogger.Msg($"{Settings.LOG} blood moon: {mon.name} stays dead ({_cur.Kills.Count} fallen)");
            }
        }
        catch (Exception ex)
        {
            if (Settings.Debug) MelonLogger.Warning($"{Settings.LOG} blood moon kill: {ex.Message}");
        }
    }

    private static void ResetScenePostfix(bool isDead)
    {
        // Shared hook: the area reset (rest or death respawn) also matters to other modules.
        Randomizer.Clear();
        try { Challenge.OnResetScene(isDead); } catch { }
        if (!_pendingReturnNotice || !Settings.BloodMoonModule.Enabled) return;
        _pendingReturnNotice = false;
        Notify.Show("The Blood Moon has passed. Fallen enemies have returned.");
    }

    // ------------------------------------------------------------------ timer

    public static void Tick()
    {
        float now = Time.realtimeSinceStartup;
        if (now >= _nextKey) { _nextKey = now + 2f; RefreshKey(force: false); }

        if (Settings.BloodMoonModule.Enabled && _cur != null && InGame())
        {
            float dt = Time.unscaledDeltaTime;
            _cur.Elapsed += dt;
            if (_nightLeft > 0f)
            {
                _nightLeft -= dt;
                if (_nightLeft <= 0f) { _nightLeft = 0f; Notify.Show("The Blood Moon has set."); }
            }
            if (_cur.Elapsed >= Settings.BloodMoonInterval * 60f) Rise();
        }

        if (now >= _nextSave) { _nextSave = now + 10f; if (_dirty) Save(); }
    }

    /// <summary>Playing: a level and player exist and the game isn't paused or loading.</summary>
    private static bool InGame()
    {
        if (Time.timeScale <= 0f) return false;
        try
        {
            var root = LevelLoadManager.Instance?.CurLevelRoot;
            if (root == null) return false;
            var player = ProcedureMonoSingleton<LocalPlayerController>.Instance?.MainActor;
            return player != null && player.GetHp() > 0f;
        }
        catch { return false; }
    }

    public static void Rise()
    {
        RefreshKey(force: true);
        if (_cur == null) { Notify.Show("Load a save to raise the Blood Moon."); return; }
        int n = _cur.Kills.Count;
        _cur.Kills.Clear();
        _cur.Elapsed = 0f;
        _fakeDead.Clear();
        _dirty = true;
        Save();
        _pendingReturnNotice = n > 0;
        float night = Settings.BloodMoonNight;
        _nightLeft = Settings.BloodMoonFury > 0.0001f ? night * 60f : 0f;
        string empowered = _nightLeft > 0f ? $" Enemies are empowered for {night:0} min." : "";
        Notify.Show(n > 0
            ? $"The Blood Moon rises... {n} fallen enem{(n == 1 ? "y" : "ies")} will return when you next rest.{empowered}"
            : $"The Blood Moon rises...{empowered}");
    }

    // ------------------------------------------------------------------ save slot

    /// <summary>
    /// Kill lists belong to one save slot: index of the loaded archive among the save
    /// slots, plus its NG+ cycle (a new cycle starts with a clean list).
    /// </summary>
    private static void RefreshKey(bool force)
    {
        string key = SaveSlot.Key(force: true);
        if (key == null) { if (force) { _cur = null; _curKey = null; } return; }
        if (key == _curKey && _cur != null) return;
        _curKey = key;
        if (!_ledgers.TryGetValue(key, out _cur)) { _cur = new Ledger(); _ledgers[key] = _cur; }
        _fakeDead.Clear();
        if (Settings.Debug) MelonLogger.Msg($"{Settings.LOG} blood moon: save {key}, {_cur.Kills.Count} fallen, {MinutesLeft:0} min to the next moon");
    }

    // Format, one save slot per line:  <key> <elapsed seconds> <level:actor,level:actor,...>
    private static void Load()
    {
        try
        {
            if (!File.Exists(_path)) return;
            foreach (var raw in File.ReadAllLines(_path))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                var parts = line.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2) continue;
                if (SaveSlot.ReadLine(parts[0], parts[1])) continue; // per-save numbers (lives, deaths, ...)
                var l = new Ledger();
                float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out l.Elapsed);
                if (parts.Length > 2)
                    foreach (var pair in parts[2].Split(',', StringSplitOptions.RemoveEmptyEntries))
                    {
                        var kv = pair.Split(':');
                        if (kv.Length == 2 && int.TryParse(kv[0], out var lv) && int.TryParse(kv[1], out var id)) l.Kills.Add(Id(lv, id));
                    }
                _ledgers[parts[0]] = l;
            }
        }
        catch (Exception ex) { MelonLogger.Warning($"{Settings.LOG} Could not read {_path}: {ex.Message}"); }
    }

    public static void Save()
    {
        if (_path == null) return;
        _dirty = false;
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Difficulty Scaling mod data (not settings), per save slot: Blood Moon kill lists,");
            sb.AppendLine("# Hardcore deaths and Death Penalty state. Safe to delete: everything starts fresh.");
            foreach (var (key, l) in _ledgers)
                sb.AppendLine($"{key} {l.Elapsed.ToString("0", CultureInfo.InvariantCulture)} " +
                              string.Join(",", l.Kills.Select(k => $"{(int)(k >> 32)}:{(int)(k & 0xffffffff)}")));
            SaveSlot.Write(sb);
            TomlConfig.WriteAtomic(_path, sb.ToString());
        }
        catch (Exception ex) { MelonLogger.Warning($"{Settings.LOG} Could not save {_path}: {ex.Message}"); }
    }
}
