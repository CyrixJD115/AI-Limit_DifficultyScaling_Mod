using System;
using System.Collections.Generic;
using Il2Cpp;
using MelonLoader;
using UnityEngine;

namespace DifficultyScaling;

/// <summary>
/// Master Mode module (Breath of the Wild style): enemies regenerate health when they
/// have not been hurt for a while. No hooks: every 0.2 s the level's actor list is
/// scanned, a drop in HP restarts an enemy's timer, and after the delay it heals with
/// Monster.IncreaseHp (the game's own heal, which also updates its health bar).
/// </summary>
internal static class MasterMode
{
    private struct Track { public float Hp; public float LastHurt; }

    private static readonly Dictionary<IntPtr, Track> _track = new();
    private static float _next, _lastTick;
    private static IntPtr _level;

    public static void Tick()
    {
        if (!Settings.MasterModeModule.Enabled) { if (_track.Count > 0) _track.Clear(); return; }
        float now = Time.time; // game time: no healing while paused
        if (now < _next) return;
        float dt = Math.Min(now - _lastTick, 1f);
        _next = now + 0.2f;
        _lastTick = now;
        if (dt <= 0f) return;

        try
        {
            var root = LevelLoadManager.Instance?.CurLevelRoot;
            if (root == null) { _track.Clear(); return; }
            if (root.Pointer != _level) { _track.Clear(); _level = root.Pointer; }
            var actors = root.ActorList;
            if (actors == null) return;

            float delay = Settings.RegenDelay, rate = Settings.RegenRate;
            for (int i = 0; i < actors.Count; i++)
            {
                var mon = actors[i];
                if (mon == null || !mon.gameObject.activeInHierarchy) continue;
                float hp = mon.GetHp();
                if (hp <= 0f) { _track.Remove(mon.Pointer); continue; }
                var def = mon.Define;
                if (!Settings.RegenBosses && Backstab.IsBoss(def)) continue;

                if (!_track.TryGetValue(mon.Pointer, out var t)) { _track[mon.Pointer] = new Track { Hp = hp, LastHurt = now }; continue; }
                if (hp < t.Hp - 0.01f) t.LastHurt = now;   // took damage: restart the timer
                t.Hp = hp;

                float max = mon.GetHPMax();
                if (now - t.LastHurt >= delay && hp < max && mon.GetCurrentStateName() != "MonsterDeadState")
                {
                    float heal = Math.Min(max * rate * dt, max - hp);
                    if (heal > 0f)
                    {
                        mon.IncreaseHp(heal);
                        t.Hp = mon.GetHp();
                    }
                }
                _track[mon.Pointer] = t;
            }
        }
        catch (Exception ex)
        {
            if (Settings.Debug) MelonLogger.Warning($"{Settings.LOG} master mode: {ex.Message}");
            _next = now + 2f;
        }
    }
}
