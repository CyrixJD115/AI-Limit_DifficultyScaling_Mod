using System;
using System.Linq;
using Il2Cpp;
using Il2CppGameDef;
using MonsterDefine = Il2CppGameDef.MonsterDefine;
using MelonLoader;
using UnityEngine;

namespace DifficultyScaling;

/// <summary>
/// "Always Backstab" module: Elden Ring style backstabs (merged from the AlwaysBackStab mod).
///
/// The game's PlayerUtility.IsExecute only offers a backstab when the enemy is not
/// targeting the player. When the game finds nothing, this postfix looks for an enemy
/// the player is standing behind and offers it as a backstab target anyway.
///
/// Elden Ring rules: any normal enemy, at any time, from behind. Bosses and mini-bosses
/// (ActorType Boss / LittleBoss, or enemies on a big boss) never; elites optionally; large
/// enemies and enemies without a backstab animation only with the experimental switch.
///
/// Fixes over AlwaysBackStab 1.0:
///  - respects the game's list of actions that may start a backstab/execution, so it
///    no longer fires for actions that can't backstab;
///  - reports a backstab (isExecute = false) instead of an execution;
///  - uses the level's actor list instead of FindObjectsOfType on every call;
///  - skips dead, inactive and invincible enemies, and enemies the game never allows to
///    be backstabbed unless "any enemy" is turned on.
/// </summary>
internal static class Backstab
{
    private static bool _conflict;
    private static IntPtr _lastLogged;

    public static void Install()
    {
        _conflict = MelonBase.RegisteredMelons.Any(m =>
            m != null && m.Info != null &&
            (m.Info.Name.Equals("Always BackStab", StringComparison.OrdinalIgnoreCase) ||
             m.Info.Name.Equals("AlwaysBackStab", StringComparison.OrdinalIgnoreCase)));
        if (_conflict)
        {
            MelonLogger.Warning($"{Settings.LOG} The separate AlwaysBackStab mod is installed. Its feature is now part of " +
                                "Difficulty Scaling; remove AlwaysBackStab.dll from Mods/. The built-in backstab option stays off until then.");
            return;
        }

        var m = Patcher.Find(typeof(PlayerUtility), x => x.Name == "IsExecute" && x.GetParameters().Length == 3 &&
                                                         x.GetParameters()[0].ParameterType == typeof(Player))
                       .FirstOrDefault();
        Patcher.Patch("PlayerUtility.IsExecute", m, postfix: Patcher.Hook(nameof(IsExecutePostfix)));
    }

    public static bool Available => !_conflict;

    /// <summary>True for bosses and mini-bosses (never backstabbable; excluded from Blood Moon / regen by default).</summary>
    public static bool IsBoss(MonsterDefine def)
    {
        if (def == null) return false;
        var t = def.MyActorType;
        return def.IsOnBigBoss || t == ActorType.Boss || t == ActorType.LittleBoss;
    }

    public static bool IsElite(MonsterDefine def) => def != null && def.MyActorType == ActorType.Elite;

    private static bool Eligible(Monster mon, MonsterDefine def)
    {
        if (IsBoss(def)) return false;
        var type = def.MyActorType;
        if (type == ActorType.NPC || type == ActorType.Assistant || type == ActorType.Player) return false;
        if (type == ActorType.Elite && !Settings.BackstabElites) return false;
        if (def.CanBeBackStab) return true;                 // the game allows it, just not while aware
        if (Settings.BackstabForce) return true;            // experimental: everything but bosses
        if (!Settings.BackstabAnyEnemy) return false;
        if (def.MyMonsterTypeB == MonsterTypeB.Big) return false;  // large enemies: stance-break only
        return !string.IsNullOrEmpty(def.BackStabAnim);     // needs a victim animation
    }

    private static void IsExecutePostfix(ref Monster __result, Player __0, ActionType __1, ref bool __2)
    {
        if (!Settings.BackstabEnabled || _conflict) return;
        if (__result != null || __0 == null) return;
        try
        {
            var allowed = PlayerUtility._CanExcuteActionTypes;
            if (allowed != null && !allowed.Contains((int)__1)) return;

            var root = LevelLoadManager.Instance?.CurLevelRoot;
            var actors = root?.ActorList;
            if (actors == null || actors.Count == 0) return;

            var playerPos = __0.GetCenterPosition();
            float range = Settings.BackstabRange;
            float maxAngle = Settings.BackstabAngle;

            Monster best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < actors.Count; i++)
            {
                var mon = actors[i];
                if (mon == null || !mon.gameObject.activeInHierarchy) continue;
                if (mon.GetHp() <= 0f || mon.IsInvincible()) continue;

                var def = mon.Define;
                if (def == null || !Eligible(mon, def)) continue;

                var monPos = mon.GetCenterPosition();
                var offset = playerPos - monPos;
                offset.y = 0f;
                float dist = offset.magnitude;
                if (dist > range || dist < 0.3f || dist >= bestDist) continue;

                var t = mon.GetRootTransform();
                if (t == null) continue;
                var back = -t.forward;
                back.y = 0f;
                if (Vector3.Angle(back, offset) > maxAngle) continue;

                if (mon.GetCurrentStateName() == "MonsterDeadState") continue;

                best = mon;
                bestDist = dist;
            }

            if (best != null)
            {
                __result = best;
                __2 = false; // false = backstab, true = execution of a staggered enemy
                // The game asks every frame while an attack is possible: log each new target once.
                if (Settings.Debug && best.Pointer != _lastLogged)
                {
                    _lastLogged = best.Pointer;
                    MelonLogger.Msg($"{Settings.LOG} backstab target: {best.name} at {bestDist:0.00}m");
                }
            }
        }
        catch (Exception ex)
        {
            if (Settings.Debug) MelonLogger.Warning($"{Settings.LOG} backstab: {ex.Message}");
        }
    }
}
