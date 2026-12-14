using System;
using Il2Cpp;
using MelonLoader;
using UnityEngine;

namespace DifficultyScaling;

/// <summary>
/// Death Penalty and Hardcore Lives: everything that happens when the player dies.
///
/// Game flow on death: PlayerDeadState.OnEnter (the game saves here) -> death screen ->
/// DeadView.BackToHUD, which takes (1 - KeepRate) of the carried crystals with
/// PlayerSys.ChangeCash(-n) and saves again -> LevelRoot.ResetScene(isDead: true).
/// Resting at a save point is LevelRoot.ResetScene(isDead: false).
///
/// Deaths are counted in PlayerDeadState.OnEnter, so quitting from the death screen does
/// not undo them. Counts live per save slot in the mod's state file (SaveSlot).
/// </summary>
internal static class Challenge
{
    private const string Deaths = "deaths";          // Hardcore: lives lost
    private const string HpPenalty = "hp_deaths";    // Death Penalty: deaths since the last rest

    private static float _lastDeath = -100f;
    private static float _quitAt = -1f;               // pending return to the title screen
    private static string _endedNoticeFor;            // locked save we already reacted to

    public static void Install()
    {
        Patcher.Patch("PlayerDeadState.OnEnter",
            typeof(PlayerDeadState).GetMethod("OnEnter", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic),
            postfix: Patcher.Hook(nameof(PlayerDeadPostfix)));
        Patcher.Patch("DeadView.BackToHUD", typeof(DeadView).GetMethod(nameof(DeadView.BackToHUD)),
            prefix: Patcher.Hook(nameof(BackToHudPrefix)));
    }

    private static bool Roguelike()
    {
        try { return PlayerSys.Instance?.RoguelikeModeRunning ?? false; } catch { return false; }
    }

    // ------------------------------------------------------------------ hooks

    private static void PlayerDeadPostfix(PlayerDeadState __instance)
    {
        try
        {
            if (__instance == null || __instance._FakeDead || Roguelike()) return;
            float now = Time.realtimeSinceStartup;
            if (now - _lastDeath < 3f) return;     // one death, however many times the state is entered
            _lastDeath = now;

            if (Settings.DeathPenaltyModule.Enabled)
            {
                if (Settings.PenaltyMaxHp > 0.0001f && HpFactorFor(Count(HpPenalty) + 1) < HpFactorFor(Count(HpPenalty)))
                    SaveSlot.Set(HpPenalty, Count(HpPenalty) + 1);   // applied by LiveState once the player is back up
                if (Settings.PenaltyMoon > 0.0001f) BloodMoon.Advance(Settings.PenaltyMoon * 60f);
            }

            if (Settings.HardcoreModule.Enabled)
            {
                int deaths = Count(Deaths) + 1;
                SaveSlot.Set(Deaths, deaths);
                BloodMoon.Save();                   // a death must survive a crash or a quit right now
                int left = LivesTotal - deaths;
                MelonLogger.Msg($"{Settings.LOG} hardcore: death {deaths} of {LivesTotal}");
                if (left > 0) Notify.Show(left == 1 ? "Last life! One more death ends the run." : $"{left} lives left.");
                else
                {
                    Notify.Show("No lives left. Your run is over.");
                    _quitAt = now + 7f;             // let the death play out, then back to the title screen
                    _endedNoticeFor = SaveSlot.Key();
                }
            }
        }
        catch (Exception ex)
        {
            if (Settings.Debug) MelonLogger.Warning($"{Settings.LOG} player death: {ex.Message}");
        }
    }

    /// <summary>Extra crystal loss, taken just before the game's own so both are saved together.</summary>
    private static void BackToHudPrefix()
    {
        if (!Settings.DeathPenaltyModule.Enabled || Settings.PenaltyCrystals <= 0.0001f || Roguelike()) return;
        try
        {
            var sys = PlayerSys.Instance;
            if (sys == null) return;
            int cash = sys.GetCash();
            int lost = (int)Math.Round(cash * Math.Clamp(Settings.PenaltyCrystals.Value, 0f, 1f), MidpointRounding.AwayFromZero);
            if (lost <= 0) return;
            sys.ChangeCash(-lost);
            MelonLogger.Msg($"{Settings.LOG} death penalty: {lost} of {cash} crystals lost");
        }
        catch (Exception ex)
        {
            if (Settings.Debug) MelonLogger.Warning($"{Settings.LOG} crystal penalty: {ex.Message}");
        }
    }

    /// <summary>From LevelRoot.ResetScene: a rest (not a death) lifts the max HP penalty.</summary>
    public static void OnResetScene(bool isDead)
    {
        if (isDead || Count(HpPenalty) == 0) return;
        SaveSlot.Set(HpPenalty, 0);
        if (Settings.DeathPenaltyModule.Enabled) Notify.Show("Rested. Your max HP is restored.");
    }

    /// <summary>From MonsterDeadState.OnEnter: a defeated boss gives a life back.</summary>
    public static void OnMonsterDead(Monster mon)
    {
        if (!Settings.HardcoreModule.Enabled || !Settings.BossLives || mon == null) return;
        try
        {
            var def = mon.Define;
            if (def == null || !Backstab.IsBoss(def)) return;
            if (_rewarded == mon.Pointer) return;   // multi-phase bosses can enter the dead state more than once
            _rewarded = mon.Pointer;
            int deaths = Count(Deaths);
            if (deaths <= 0) return;
            SaveSlot.Set(Deaths, deaths - 1);
            Notify.Show($"Boss defeated: a life is restored. {LivesTotal - deaths + 1} lives left.");
        }
        catch { }
    }
    private static IntPtr _rewarded;

    // ------------------------------------------------------------------ values

    private static int Count(string name) => (int)Math.Round(SaveSlot.Get(name));

    public static int LivesTotal => Math.Max(1, (int)Math.Round(Settings.Lives.Value));
    public static int LivesLeft => Math.Max(0, LivesTotal - Count(Deaths));
    public static bool HasSave => SaveSlot.Key() != null;
    public static int HpDeaths => Count(HpPenalty);

    private static float HpFactorFor(int deaths) =>
        Math.Max(0.5f, 1f - Math.Clamp(Settings.PenaltyMaxHp.Value, 0f, 0.5f) * deaths);

    /// <summary>Max HP factor from deaths since the last rest (1 when the module is off).</summary>
    public static float HpFactor => Settings.DeathPenaltyModule.Enabled ? HpFactorFor(Count(HpPenalty)) : 1f;

    public static void RestoreLives()
    {
        if (!SaveSlot.Set(Deaths, 0)) { Notify.Show("Load a save to restore its lives."); return; }
        _endedNoticeFor = null;
        BloodMoon.Save();
        Notify.Show($"Lives restored: {LivesTotal}.");
    }

    // ------------------------------------------------------------------ per frame

    public static void Tick()
    {
        if (_quitAt > 0f)
        {
            if (!Settings.HardcoreModule.Enabled) { _quitAt = -1f; return; }
            if (Time.realtimeSinceStartup >= _quitAt) { _quitAt = -1f; QuitToTitle(); }
            return;
        }
        if (!Settings.HardcoreModule.Enabled) return;

        // Loading a save whose run is over: say so and go back to the title screen.
        var key = SaveSlot.Key();
        if (key == null) { _endedNoticeFor = null; return; }
        if (LivesLeft > 0 || key == _endedNoticeFor || !Playing()) return;
        _endedNoticeFor = key;
        MelonLogger.Msg($"{Settings.LOG} hardcore: {key} has no lives left");
        Notify.Show("This run is over: no lives left. Raise Lives or turn Hardcore Lives off to continue.");
        _quitAt = Time.realtimeSinceStartup + 6f;
    }

    private static bool Playing()
    {
        if (Time.timeScale <= 0f) return false;
        try
        {
            if (LevelLoadManager.Instance?.CurLevelRoot == null) return false;
            var player = ProcedureMonoSingleton<LocalPlayerController>.Instance?.MainActor;
            return player != null && player.GetHp() > 0f;
        }
        catch { return false; }
    }

    private static void QuitToTitle()
    {
        try
        {
            if (LevelLoadManager.Instance?.CurLevelRoot == null) return; // already left the game
            if (SettingsTab.MenuVisible) { _quitAt = Time.realtimeSinceStartup + 1f; return; }
            MelonLogger.Msg($"{Settings.LOG} hardcore: returning to the title screen");
            AILimitGameManager.Instance?.StopGame();
        }
        catch (Exception ex)
        {
            MelonLogger.Warning($"{Settings.LOG} hardcore: could not return to the title screen: {ex.Message}");
        }
    }
}
