using System;
using MelonLoader;
using MelonLoader.Utils;

[assembly: MelonInfo(typeof(DifficultyScaling.ModMain), "AI Limit Difficulty Scaling", "2.0.0", "CyrixJD115")]
[assembly: MelonGame("SenseGames", "AILIMIT")]

namespace DifficultyScaling;

/// <summary>
/// Entry point. Features live in their own files:
///   Settings.cs     - presets, modules + the single config file UserData/DifficultyScaling.toml
///   Options.cs      - module / option definitions (config keys, menu rows, help texts)
///   Scaling.cs      - damage / defense / HP hooks (incl. the knockdown-death fix)
///   Backstab.cs     - "Always Backstab" module: Elden Ring style backstabs, never on bosses
///   BloodMoon.cs    - "Blood Moon" module: kills stay dead until the Blood Moon rises
///   MasterMode.cs   - "Master Mode" module: enemies regenerate when left alone
///   Notify.cs       - on-screen messages through the game's HUD banner
///   LiveState.cs    - re-applies crystal tables and max HP when settings change mid-game
///   SettingsTab.cs  - native "Difficulty Scaling" tab inside the game's Settings menu
///   Trace.cs        - crash-safe diagnostics log (UserData/DifficultyScaling.log)
/// </summary>
public class ModMain : MelonMod
{
    private bool _updateFailed;
    private int _frames;
    private bool _noUpdate;

    public override void OnInitializeMelon()
    {
        Trace.Init(MelonEnvironment.UserDataDirectory);
        try
        {
            Settings.Load(MelonEnvironment.UserDataDirectory, MelonEnvironment.ModsDirectory);
        }
        catch (Exception ex)
        {
            MelonLogger.Error($"{Settings.LOG} Failed to load settings, using base game values: {ex}");
            Trace.Write("settings load failed: " + ex);
        }
    }

    public override void OnLateInitializeMelon()
    {
        Patcher.Init(HarmonyInstance);
        Install("damage scaling", Scaling.Install);
        Install("backstab", Backstab.Install);
        Install("blood moon", () => BloodMoon.Install(MelonEnvironment.UserDataDirectory));
        Install("challenge", Challenge.Install);
        Install("settings tab", SettingsTab.Install);
        Patcher.Summary();
        _noUpdate = Settings.IsDisabled("update");
        Trace.Write("late init done");
    }

    private static void Install(string what, Action install)
    {
        Trace.Write("installing " + what);
        try { install(); }
        catch (Exception ex)
        {
            MelonLogger.Error($"{Settings.LOG} Failed to install {what}: {ex}");
            Trace.Write($"install {what} failed: {ex}");
        }
    }

    public override void OnUpdate()
    {
        if (_frames < 3) Trace.Write($"OnUpdate frame {_frames} begin");
        try
        {
            if (!_noUpdate)
            {
                Scaling.FrameReset();
                LiveState.Tick();
                BloodMoon.Tick();
                MasterMode.Tick();
                Challenge.Tick();
                Randomizer.Tick();
                Notify.Tick();
                SettingsTab.Tick();
            }
            Settings.Tick();
        }
        catch (Exception ex)
        {
            if (_updateFailed) return; // report once, keep the game running
            _updateFailed = true;
            MelonLogger.Error($"{Settings.LOG} Update error: {ex}");
            Trace.Write("update error: " + ex);
        }
        if (_frames < 3) Trace.Write($"OnUpdate frame {_frames++} end");
    }

    public override void OnApplicationQuit()
    {
        Settings.Flush();
        BloodMoon.Save();
    }
}
