using System;
using System.Linq;
using Il2Cpp;
using MelonLoader;

namespace DifficultyScaling;

/// <summary>
/// Damage, defense and HP scaling.
///
/// How the game applies a hit (BaseGetHit.CommomGethit and friends):
///     damage = totalDamage * this.DamageRate * hostileRatio
///     if (HP + shield - damage &lt;= 0 &amp;&amp; heavy hit)  -> BaseGetHitDeadAndFlyHandle: DecreaseHp(damage, enterDeadState:false) + force DeadState
///     else                                      -> DecreaseHp(damage)
///
/// Up to v1.2.x the mod only scaled inside DecreaseHp, *after* that lethal check. With
/// enemy damage below 100% a heavy hit that the scaled HP survived still sent the player
/// into the dead state ("knocked down with health left = dead"). Now the multiplier is
/// applied to DamageRate for the duration of the hit, so the game's own lethal check,
/// knockdown/death decision and DecreaseHp all see the same, scaled number.
/// </summary>
internal static class Scaling
{
    // >0 while a hit on the player / on a monster is being processed.
    private static int _playerHitDepth, _monsterHitDepth;
    // >0 while a game routine runs whose player HP loss must stay vanilla (HP-cost magic, death planes, ...).
    private static int _noScaleDepth;
    // >0 while player backstab / execution damage is being applied to a monster.
    private static int _monsterScaleDepth;

    // Bookkeeping for the outermost scaled hit so OnUpdate can recover if a native exception skipped a postfix.
    private static BaseGetHit _scaledHit;
    private static float _scaledHitOriginalRate;

    public struct HitState
    {
        public byte Side;      // 0 none, 1 player, 2 monster
        public bool Scaled;
        public float Original;
    }

    public static void Install()
    {
        var self = typeof(Scaling);

        // --- hit pipeline: scale DamageRate (fixes the knockdown death) -------------------
        var hitPost = Patcher.Hook(nameof(HitPostfix));
        foreach (var m in Patcher.Find(typeof(BaseGetHit), m => m.Name is "GetHit" or "CommomGethit" or "BaseGetHitThroughShield" or "SpecialGetHit" or "SpecialGetHitByDefinedAttacker"))
            Patcher.Patch($"BaseGetHit.{m.Name}", m, HitPrefixFor(m), hitPost);
        Type[] all;
        try { all = typeof(BaseGetHit).Assembly.GetTypes(); }
        catch (System.Reflection.ReflectionTypeLoadException e) { all = e.Types; }
        // Shields / special bosses override GetHit (some never call the base version).
        foreach (var t in all)
        {
            if (t == null || t == typeof(BaseGetHit)) continue;
            try { if (!typeof(BaseGetHit).IsAssignableFrom(t)) continue; } catch { continue; }
            foreach (var m in Patcher.Find(t, m => m.Name is "GetHit" or "SpecialGetHit" or "SpecialGetHitByDefinedAttacker"))
                Patcher.Patch($"{t.Name}.{m.Name}", m, HitPrefixFor(m), hitPost);
        }

        // --- direct HP changes ----------------------------------------------------------
        var dt = new[] { typeof(float), typeof(ActorDefine.DeadType), typeof(bool), typeof(bool), typeof(bool) };
        Patcher.Patch("Player.DecreaseHp", typeof(Player).GetMethod("DecreaseHp", dt), Patcher.Hook(nameof(PlayerDecreaseHpPrefix)));
        Patcher.Patch("Monster.DecreaseHp", typeof(Monster).GetMethod("DecreaseHp", dt), Patcher.Hook(nameof(MonsterDecreaseHpPrefix)));

        // Player HP loss that is not enemy damage and must not be scaled.
        var noPre = Patcher.Hook(nameof(NoScalePrefix));
        var noPost = Patcher.Hook(nameof(NoScalePostfix));
        foreach (var m in Patcher.FindLambdas(typeof(MagicBase), "FixConfidenceConsume"))   // HP-cost spells
            Patcher.Patch("MagicBase HP cost", m, noPre, noPost);
        Patcher.PatchAll(typeof(SelfExplosion), "UseSuccess", noPre, noPost, required: false); // self-destruct item
        Patcher.PatchAll(typeof(PlayerMachine), "OnTriggerEnter", noPre, noPost);            // death planes / lava
        Patcher.PatchAll(typeof(LockHPMPConfidenceMax), "OnLateUpdate", noPre, noPost, required: false);

        // Monster HP loss that IS player damage but bypasses the hit pipeline.
        var mPre = Patcher.Hook(nameof(MonsterScalePrefix));
        var mPost = Patcher.Hook(nameof(MonsterScalePostfix));
        int extra = 0;
        foreach (var t in all)
        {
            if (t == null) continue;
            bool isGroup;
            try { isGroup = typeof(MonsterActionGroupParent).IsAssignableFrom(t); } catch { continue; }
            if (isGroup)
            {
                foreach (var m in Patcher.Find(t, m => m.Name is "ChangeBeBackStabHpHP" or "ChangeBeExecutedHP"))
                    if (Patcher.Patch($"{t.Name}.{m.Name}", m, mPre, mPost)) extra++;
                foreach (var m in Patcher.FindLambdas(t, "PlayerExcuteAction"))
                    if (Patcher.Patch($"{t.Name} execute", m, mPre, mPost)) extra++;
            }
        }
        // Status effect ticks (poison / infect ticks, puncture burst) call IActor.DecreaseHp through an
        // interface, outside the hit pipeline. On a monster they are the player's damage.
        foreach (var t in new[] { typeof(BuffPoison), typeof(BuffPuncture), typeof(BuffInfect) })
            foreach (var m in Patcher.Find(t, m => m.Name is "OnFixedRefresh" or "OnEnter")) // puncture bursts on enter
                if (Patcher.Patch($"{t.Name}.{m.Name}", m, mPre, mPost)) extra++;
        if (Settings.Debug) MelonLogger.Msg($"{Settings.LOG} {extra} backstab/execute/status damage hooks");

        // --- stats ------------------------------------------------------------------------
        Patcher.Patch("Player.GetHpMaxAttribute",
            typeof(Player).GetMethod("GetHpMaxAttribute", Type.EmptyTypes), postfix: Patcher.Hook(nameof(HpMaxPostfix)));
        var pDef = Patcher.Hook(nameof(PlayerDefensePostfix));
        Patcher.Patch("Player.GetDefenseInfo", typeof(Player).GetMethod("GetDefenseInfo", new[] { typeof(bool) }), postfix: pDef);
        var rogue = typeof(PlayerRogueLike).GetMethod("GetDefenseInfo", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly, null, new[] { typeof(bool) }, null);
        Patcher.Patch("PlayerRogueLike.GetDefenseInfo", rogue, postfix: pDef, required: false);
        Patcher.Patch("Monster.GetDefenseInfo", typeof(Monster).GetMethod("GetDefenseInfo", new[] { typeof(bool) }), postfix: Patcher.Hook(nameof(MonsterDefensePostfix)));
    }

    // ------------------------------------------------------------------ multipliers

    private static float NgPlusFactor()
    {
        float step = Settings.Effective.NgPlusStep;
        if (step <= 0f) return 1f;
        try
        {
            var archive = PlayerSys.Instance?.Archive;
            return archive == null ? 1f : 1f + step * Math.Max(0, archive.NewGameCount);
        }
        catch { return 1f; }
    }

    private static float EnemyDamage => Settings.Effective.MonsterAttack * NgPlusFactor() * BloodMoon.EnemyDamageBoost;
    private static float EnemyDefense => Settings.Effective.MonsterDefense * NgPlusFactor();

    // ------------------------------------------------------------------ hit pipeline

    /// <summary>
    /// The prefix variant that can see the attacker: GetHit gets it as an IActor, CommomGethit and
    /// SpecialGetHitByDefinedAttacker as a Transform (first parameter in all of them).
    /// </summary>
    private static System.Reflection.MethodInfo HitPrefixFor(System.Reflection.MethodInfo m)
    {
        var p = m.GetParameters();
        if (p.Length > 0 && p[0].ParameterType == typeof(IActor)) return Patcher.Hook(nameof(HitPrefixActor));
        if (p.Length > 0 && p[0].ParameterType == typeof(UnityEngine.Transform)) return Patcher.Hook(nameof(HitPrefixTransform));
        return Patcher.Hook(nameof(HitPrefix));
    }

    private static void HitPrefixActor(BaseGetHit __instance, IActor __0, out HitState __state) =>
        HitCore(__instance, __0, null, out __state);

    private static void HitPrefixTransform(BaseGetHit __instance, UnityEngine.Transform __0, out HitState __state) =>
        HitCore(__instance, null, __0, out __state);

    private static void HitPrefix(BaseGetHit __instance, out HitState __state) =>
        HitCore(__instance, null, null, out __state);

    private static void HitCore(BaseGetHit __instance, IActor attacker, UnityEngine.Transform attackerTransform, out HitState __state)
    {
        __state = default;
        try
        {
            var owner = __instance?.GetOwner();
            if (owner == null) return;
            if (owner.TryCast<Player>() != null) __state.Side = 1;
            else if (owner.TryCast<Monster>() != null) __state.Side = 2;
            else return;

            int depth = __state.Side == 1 ? _playerHitDepth++ : _monsterHitDepth++;
            if (depth != 0) return; // nested call (GetHit -> CommomGethit); already scaled

            float mult = __state.Side == 1 ? EnemyDamage : Settings.Effective.PlayerAttack;
            if (Settings.RandomizerModule.Enabled)
            {
                if (__state.Side == 1)
                {
                    var mon = Randomizer.FromActor(attacker) ?? Randomizer.FromTransform(attackerTransform);
                    if (mon != null && mon.TryCast<Player>() == null) mult *= Randomizer.DamageOf(mon);
                }
                else mult *= Randomizer.TakenBy(owner.TryCast<Monster>());
            }
            if (Math.Abs(mult - 1f) < 0.0001f) return;

            __state.Original = __instance.DamageRate;
            __state.Scaled = true;
            __instance.DamageRate = __state.Original * mult;
            _scaledHit = __instance;
            _scaledHitOriginalRate = __state.Original;
            if (Settings.Debug)
                MelonLogger.Msg($"{Settings.LOG} hit on {(__state.Side == 1 ? "player" : "monster")}: DamageRate {__state.Original} -> {__instance.DamageRate}");
        }
        catch (Exception ex)
        {
            if (Settings.Debug) MelonLogger.Warning($"{Settings.LOG} HitPrefix: {ex.Message}");
        }
    }

    private static void HitPostfix(BaseGetHit __instance, HitState __state)
    {
        if (__state.Side == 1) _playerHitDepth = Math.Max(0, _playerHitDepth - 1);
        else if (__state.Side == 2) _monsterHitDepth = Math.Max(0, _monsterHitDepth - 1);
        if (!__state.Scaled) return;
        try { __instance.DamageRate = __state.Original; } catch { }
        if (_scaledHit != null && __instance != null && _scaledHit.Pointer == __instance.Pointer) _scaledHit = null;
    }

    /// <summary>Safety net, called once per frame: no hit can still be in flight here.</summary>
    public static void FrameReset()
    {
        if (_playerHitDepth == 0 && _monsterHitDepth == 0 && _noScaleDepth == 0 && _monsterScaleDepth == 0 && _scaledHit == null) return;
        if (_scaledHit != null)
        {
            try { _scaledHit.DamageRate = _scaledHitOriginalRate; } catch { }
            _scaledHit = null;
        }
        if (Settings.Debug) MelonLogger.Warning($"{Settings.LOG} Recovered unbalanced hit state ({_playerHitDepth}/{_monsterHitDepth}/{_noScaleDepth}/{_monsterScaleDepth})");
        _playerHitDepth = _monsterHitDepth = _noScaleDepth = _monsterScaleDepth = 0;
    }

    // ------------------------------------------------------------------ DecreaseHp

    private static void NoScalePrefix() => _noScaleDepth++;
    private static void NoScalePostfix() => _noScaleDepth = Math.Max(0, _noScaleDepth - 1);
    private static void MonsterScalePrefix() => _monsterScaleDepth++;
    private static void MonsterScalePostfix() => _monsterScaleDepth = Math.Max(0, _monsterScaleDepth - 1);

    /// <summary>Run <paramref name="a"/> with player damage scaling suspended (used by our own HP adjustments).</summary>
    public static void Unscaled(Action a)
    {
        _noScaleDepth++;
        try { a(); } finally { _noScaleDepth = Math.Max(0, _noScaleDepth - 1); }
    }

    private static void PlayerDecreaseHpPrefix(ref float value, ActorDefine.DeadType deadType)
    {
        if (deadType == ActorDefine.DeadType.FallDead)
            return; // void-fall timer: always lethal, never scaled

        if (deadType == ActorDefine.DeadType.TouchGroundDead)
        {
            float h = Settings.Effective.FallHeight;
            if (h > 0f && Math.Abs(h - 1f) > 0.0001f)
            {
                if (Settings.Debug) MelonLogger.Msg($"{Settings.LOG} fall damage {value} -> {value / h}");
                value /= h;
            }
            return;
        }

        if (_playerHitDepth > 0 || _noScaleDepth > 0)
            return; // already scaled through DamageRate, or not enemy damage

        float mult = EnemyDamage;
        if (Settings.Debug) MelonLogger.Msg($"{Settings.LOG} player damage {value} -> {value * mult} (direct)");
        value *= mult;
    }

    private static void MonsterDecreaseHpPrefix(Monster __instance, ref float value)
    {
        // Monsters lose HP from many scripted sources (boss phases, companions dying, ...).
        // Only scale damage that actually comes from the player.
        if (_monsterScaleDepth <= 0 || _monsterHitDepth > 0) return;
        float mult = Settings.Effective.PlayerAttack * Randomizer.TakenBy(__instance);
        if (Settings.Debug) MelonLogger.Msg($"{Settings.LOG} monster damage {value} -> {value * mult} (backstab/execute)");
        value *= mult;
    }

    // ------------------------------------------------------------------ stats

    private static void HpMaxPostfix(ref float __result)
    {
        __result *= Settings.Effective.PlayerHp * Challenge.HpFactor;
    }

    /// <summary>
    /// Scale a damage reduction rate. damage = raw * (1 - rate), so a rate &gt;= 1 means
    /// immunity (or healing when above 1). Scaled rates are capped at 90% unless the
    /// game itself already grants more, so high multipliers can't make anyone invulnerable.
    /// </summary>
    private static float Rate(float rate, float mult)
    {
        if (mult <= 0f) return rate;
        // A negative rate is a weakness (extra damage): more defense should shrink it, not grow it.
        float scaled = rate >= 0f ? rate * mult : rate / mult;
        float cap = Math.Max(rate, 0.9f);
        return Math.Min(scaled, cap);
    }

    private static void ScaleDefense(ref DefenseInfo d, float mult)
    {
        d.nPhysicsDamageReductionRate = Rate(d.nPhysicsDamageReductionRate, mult);
        d.nElectricDamageReductionRate = Rate(d.nElectricDamageReductionRate, mult);
        d.nPsychoDamageReductionRate = Rate(d.nPsychoDamageReductionRate, mult);
        d.nFireDamageReductionRate = Rate(d.nFireDamageReductionRate, mult);
        d.nPoisonsDamageReductionRate = Rate(d.nPoisonsDamageReductionRate, mult);
        d.nPunctureDamageReductionRate = Rate(d.nPunctureDamageReductionRate, mult);
        d.nInfectDamageReductionRate = Rate(d.nInfectDamageReductionRate, mult);
        // nGetHitConfidenceReductionRate (poise) and MaxHp intentionally untouched here.
    }

    private static void PlayerDefensePostfix(ref DefenseInfo __result)
    {
        float def = Settings.Effective.PlayerDefense;
        if (Math.Abs(def - 1f) > 0.0001f) ScaleDefense(ref __result, def);
        // Keep the internal HP cap in step with the scaled max HP attribute (v1.2.7 fix).
        __result.MaxHp *= Settings.Effective.PlayerHp;
    }

    private static void MonsterDefensePostfix(ref DefenseInfo __result)
    {
        float def = EnemyDefense;
        if (Math.Abs(def - 1f) > 0.0001f) ScaleDefense(ref __result, def);
    }
}
