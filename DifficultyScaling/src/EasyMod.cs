using System;
using System.Linq;
using MelonLoader;
using MelonLoader.Utils;

[assembly: MelonInfo(typeof(DifficultyScaling.ModMain), "AI Limit Difficulty Scaling", "3.0.1", "CyrixJD115")]
[assembly: MelonGame("SenseGames", "AILIMIT")]

namespace DifficultyScaling;

/// <summary>
/// Entry point. Difficulty presets and multipliers only; the gameplay modules that were part
/// of 2.x (backstab, Blood Moon, Master Mode, ...) are the separate AI Limit Reforge mod.
///   Settings.cs     - presets + the single config file UserData/DifficultyScaling.toml
///   Scaling.cs      - damage / defense / HP hooks (incl. the knockdown-death fix)
///   LiveState.cs    - re-applies crystal tables and max HP when settings change mid-game
///   SettingsTab.cs  - native "Difficulty Scaling" tab inside the game's Settings menu
///   Migration.cs    - one-time import of the pre-2.0 config folder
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
        Install("settings tab", SettingsTab.Install);
        Patcher.Summary();
        WarnAboutMovedModules();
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
    }

    /// <summary>Features switched on in a 2.x config now need AI Limit Reforge: say so once at boot.</summary>
    private static void WarnAboutMovedModules()
    {
        if (Settings.MovedModulesOn.Count == 0) return;
        bool reforge = MelonBase.RegisteredMelons.Any(m => m?.Info?.Name == "AI Limit Reforge");
        if (reforge) return;
        MelonLogger.Warning($"{Settings.LOG} {string.Join(", ", Settings.MovedModulesOn)} moved to the separate AI Limit Reforge mod. " +
                            "Install it to keep using them; it takes over your settings from this file.");
    }
}
