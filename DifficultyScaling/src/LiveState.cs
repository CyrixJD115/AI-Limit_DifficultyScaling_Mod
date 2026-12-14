using System;
using System.Collections.Generic;
using Il2Cpp;
using MelonLoader;

namespace DifficultyScaling;

/// <summary>
/// Things that are cached by the game and must be re-applied when a setting changes
/// mid-game: crystal drop tables and the player's stored max HP.
/// </summary>
internal static class LiveState
{
    // ---------------------------------------------------------------- crystals
    // Il2Cpp native code reads MonsterDrop[i].Money directly (no method to hook), so the
    // table itself is rewritten. Originals are remembered so the multiplier can change freely.
    private static IntPtr _dropListPtr;
    private static readonly List<int> _originalMoney = new();
    private static float _appliedCrystal = 1f;
    private static bool _crystalDirty = true;

    public static void MarkCrystalDirty() => _crystalDirty = true;

    private static void UpdateCrystals()
    {
        try
        {
            var data = GlobalConfig.ConfigData;
            var drops = data?.MonsterDrop;
            if (drops == null || drops.Count == 0) return;

            if (drops.Pointer != _dropListPtr || _originalMoney.Count != drops.Count)
            {
                // First sighting, or the game reloaded its tables: capture the vanilla values.
                _dropListPtr = drops.Pointer;
                _originalMoney.Clear();
                for (int i = 0; i < drops.Count; i++) _originalMoney.Add(drops[i]?.Money ?? 0);
                _appliedCrystal = 1f;
                _crystalDirty = true;
            }

            float mult = Settings.Effective.Crystal;
            if (!_crystalDirty && Math.Abs(mult - _appliedCrystal) < 0.0001f) return;

            for (int i = 0; i < drops.Count; i++)
            {
                var d = drops[i];
                if (d == null) continue;
                d.Money = (int)Math.Round(_originalMoney[i] * mult, MidpointRounding.AwayFromZero);
            }
            _appliedCrystal = mult;
            _crystalDirty = false;
            MelonLogger.Msg($"{Settings.LOG} Crystal x{mult} applied to {drops.Count} drop entries");
        }
        catch (Exception ex)
        {
            if (Settings.Debug) MelonLogger.Msg($"{Settings.LOG} crystal table not ready ({ex.Message})");
        }
    }

    // ---------------------------------------------------------------- max HP
    private static float _appliedHp = float.NaN;
    private static float _hpChangedAt = -1f;

    private static void UpdatePlayerHp()
    {
        float mult = Settings.Effective.PlayerHp * Challenge.HpFactor; // Death Penalty lowers it until the next rest
        if (float.IsNaN(_appliedHp)) { _appliedHp = mult; return; } // values at boot are already in effect
        if (Math.Abs(mult - _appliedHp) < 0.0001f) { _hpChangedAt = -1f; return; }

        // Wait for slider movement to settle before recalculating attributes.
        float now = UnityEngine.Time.realtimeSinceStartup;
        if (_hpChangedAt < 0f) { _hpChangedAt = now; return; }
        if (now - _hpChangedAt < 0.35f) return;
        _hpChangedAt = -1f;

        try
        {
            var player = ProcedureMonoSingleton<LocalPlayerController>.Instance?.MainActor;
            if (player == null) { _appliedHp = mult; return; } // title screen: nothing to refresh

            float hp = player.GetHp();
            if (hp <= 0f) { _hpChangedAt = now; return; } // dead: recalculate once the player is back up
            float oldMax = player.GetHPMax();
            player.CalculateAllAttr();
            float newMax = player.GetHPMax();
            _appliedHp = mult;

            if (oldMax <= 0f || newMax <= 0f || hp <= 0f) return;

            // Keep the same fraction of the bar filled.
            float target = Math.Clamp(hp / oldMax * newMax, 1f, newMax);
            float delta = target - player.GetHp(); // CalculateAllAttr may already have clamped HP
            if (delta > 0.5f) player.IncreaseHp(delta);
            else if (delta < -0.5f)
                Scaling.Unscaled(() => player.DecreaseHp(-delta, ActorDefine.DeadType.PlayDeadAnimation, false, false, false));

            if (Settings.Debug) MelonLogger.Msg($"{Settings.LOG} max HP {oldMax:0} -> {newMax:0}, HP {hp:0} -> {player.GetHp():0}");
        }
        catch (Exception ex)
        {
            _appliedHp = mult;
            if (Settings.Debug) MelonLogger.Warning($"{Settings.LOG} HP refresh failed: {ex.Message}");
        }
    }

    public static void Tick()
    {
        UpdateCrystals();
        UpdatePlayerHp();
    }
}
