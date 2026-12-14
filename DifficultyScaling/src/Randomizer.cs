using System;
using System.Collections.Generic;
using Il2Cpp;
using MelonLoader;
using UnityEngine;

namespace DifficultyScaling;

/// <summary>
/// Enemy Randomizer: every enemy gets its own damage and toughness roll, and some become
/// Champions. Applied through the same hit pipeline as the difficulty multipliers
/// (Scaling): damage multiplies the hits an enemy lands on the player, toughness divides
/// the damage the player deals to it (the same as more HP, without touching its stats).
/// Rolls are kept per enemy object and thrown away when the area resets (rest, death),
/// so respawned enemies roll again.
/// </summary>
internal static class Randomizer
{
    public readonly struct Roll
    {
        public readonly float Damage, Toughness;
        public readonly bool Champion;
        public Roll(float d, float t, bool c) { Damage = d; Toughness = t; Champion = c; }
    }

    private static readonly Roll None = new(1f, 1f, false);
    private static readonly Dictionary<IntPtr, Roll> _rolls = new();
    private static readonly System.Random _rng = new();
    private static readonly HashSet<IntPtr> _announced = new();
    private static float _lastAnnounce = -100f;

    public static int Count => _rolls.Count;

    /// <summary>Roll of <paramref name="mon"/> (identity when the module is off or it is not a valid target).</summary>
    public static Roll Of(Monster mon)
    {
        if (mon == null || !Settings.RandomizerModule.Enabled) return None;
        try
        {
            if (_rolls.TryGetValue(mon.Pointer, out var r)) return r;
            r = Make(mon);
            _rolls[mon.Pointer] = r;
            if (Settings.Debug) MelonLogger.Msg($"{Settings.LOG} randomizer: {mon.name} damage x{r.Damage:0.00} toughness x{r.Toughness:0.00}{(r.Champion ? " CHAMPION" : "")}");
            return r;
        }
        catch { return None; }
    }

    private static Roll Make(Monster mon)
    {
        var def = mon.Define;
        if (def == null) return None;
        var t = def.MyActorType;
        if (t == Il2CppGameDef.ActorType.NPC || t == Il2CppGameDef.ActorType.Assistant || t == Il2CppGameDef.ActorType.Player) return None;
        bool boss = Backstab.IsBoss(def);
        if (boss && !Settings.RandBosses) return None;

        float v = Math.Clamp(Settings.RandVariation.Value, 0f, 0.9f);
        float dmg = 1f + Spread(v), tough = 1f + Spread(v);
        bool champ = !boss && _rng.NextDouble() < Settings.ChampionChance.Value;
        if (champ)
        {
            float p = 1f + Math.Max(0f, Settings.ChampionPower.Value);
            dmg *= p; tough *= p;
        }
        return new Roll(Math.Max(0.1f, dmg), Math.Max(0.1f, tough), champ);
    }

    private static float Spread(float v) => v <= 0f ? 0f : (float)(_rng.NextDouble() * 2.0 - 1.0) * v;

    /// <summary>Damage factor for a hit by <paramref name="attacker"/> on the player.</summary>
    public static float DamageOf(Monster attacker)
    {
        var r = Of(attacker);
        if (r.Champion) Announce(attacker);
        return r.Damage;
    }

    /// <summary>Damage factor for a hit by the player on <paramref name="target"/>.</summary>
    public static float TakenBy(Monster target)
    {
        var r = Of(target);
        if (r.Champion) Announce(target);
        return 1f / r.Toughness;
    }

    private static void Announce(Monster mon)
    {
        if (!_announced.Add(mon.Pointer)) return;
        float now = Time.realtimeSinceStartup;
        if (now - _lastAnnounce < 20f) return;   // a pack of champions: one message
        _lastAnnounce = now;
        Notify.Show("A Champion! This enemy hits harder and takes longer to bring down.");
    }

    /// <summary>Area reset or level change: enemies respawn as new rolls.</summary>
    public static void Clear()
    {
        _rolls.Clear();
        _announced.Clear();
    }

    private static IntPtr _level;
    private static float _nextCheck;

    /// <summary>Forget rolls when the level changes (enemy objects are destroyed, pointers get reused).</summary>
    public static void Tick()
    {
        if (_rolls.Count == 0) return;
        float now = Time.realtimeSinceStartup;
        if (now < _nextCheck) return;
        _nextCheck = now + 1f;
        IntPtr level = IntPtr.Zero;
        try { level = LevelLoadManager.Instance?.CurLevelRoot?.Pointer ?? IntPtr.Zero; } catch { }
        if (level != _level) { _level = level; Clear(); }
    }

    /// <summary>Resolve a hit's attacker from what the game passes around.</summary>
    public static Monster FromActor(IActor actor)
    {
        try { return actor?.TryCast<Monster>(); } catch { return null; }
    }

    public static Monster FromTransform(Transform t)
    {
        try { return t == null ? null : t.GetComponentInParent<Monster>(); } catch { return null; }
    }
}
