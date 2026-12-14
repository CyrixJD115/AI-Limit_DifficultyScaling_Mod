using System;
using Il2Cpp;
using MelonLoader;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DifficultyScaling;

/// <summary>
/// On-screen messages through the game's own HUD banner: UI_HUDCenterTip, the centred
/// text the game shows for GameEvent.ShowMiddleCenterTip (EventDispatcher listener
/// registered in UI_HUDCenterTip.Awake -> ShowMiddleCenterInfo(string)). Calling the
/// handler directly is exactly what the event does, without generic interop calls.
/// </summary>
internal static class Notify
{
    private static UI_HUDCenterTip _tip;
    private static string _queued;
    private static float _queuedAt;

    public static void Show(string text)
    {
        MelonLogger.Msg($"{Settings.LOG} {text}");
        if (!Settings.Notifications) return;
        _queued = text; // shown from Tick, never from inside a game callback
        _queuedAt = Time.realtimeSinceStartup;
    }

    public static void Tick()
    {
        if (_queued == null) return;
        if (Time.realtimeSinceStartup - _queuedAt > 120f) { _queued = null; return; } // HUD never came up
        if (SettingsTab.MenuVisible) return; // the HUD is hidden behind the menu: show it once the menu closes
        var tip = Find();
        if (tip == null) return;
        try
        {
            tip.ShowMiddleCenterInfo(_queued);
            _queued = null;
        }
        catch (Exception ex)
        {
            _queued = null;
            if (Settings.Debug) MelonLogger.Warning($"{Settings.LOG} notification failed: {ex.Message}");
        }
    }

    private static UI_HUDCenterTip Find()
    {
        if (_tip != null && _tip.Pointer != IntPtr.Zero && _tip.WasCollected == false) return _tip;
        _tip = null;
        // Includes inactive objects: the banner hides itself until it has something to show.
        var all = Resources.FindObjectsOfTypeAll<UI_HUDCenterTip>();
        foreach (var t in all)
            if (t != null && t.gameObject.scene.IsValid()) { _tip = t; break; }
        return _tip;
    }
}
