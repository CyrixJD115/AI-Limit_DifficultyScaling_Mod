using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Il2Cpp;
using MelonLoader;

namespace DifficultyScaling;

/// <summary>
/// Which save is loaded, and small per-save numbers (deaths, lives, ...) kept by the mod.
///
/// A save is identified by the index of the loaded archive among the save slots plus its
/// NG+ cycle ("slot0_ng1"): a new cycle starts clean. The numbers live in
/// UserData/DifficultyScaling.state next to the Blood Moon kill lists, one per line as
/// "&lt;slot key&gt;.&lt;name&gt; &lt;value&gt;". The game's own save files are never touched.
/// </summary>
internal static class SaveSlot
{
    private static readonly Dictionary<string, Dictionary<string, float>> _values = new();

    /// <summary>Key of the loaded save, or null on the title screen.</summary>
    public static string Compute()
    {
        try
        {
            var archive = PlayerSys.Instance?.Archive;
            if (archive == null) return null;
            int slot = -1;
            var mgr = ArchiveManager.Instance;
            int count = mgr?.GetArchiveDataCount() ?? 0;
            for (int i = 0; i < count; i++)
            {
                var a = mgr.GetArchiveDataByIndex(i);
                if (a != null && a.Pointer == archive.Pointer) { slot = i; break; }
            }
            return $"slot{(slot < 0 ? "?" : slot.ToString(CultureInfo.InvariantCulture))}_ng{archive.NewGameCount}";
        }
        catch { return null; }
    }

    private static string _key;
    private static float _nextRefresh;

    /// <summary>Key of the loaded save (refreshed at most every 2 s unless forced).</summary>
    public static string Key(bool force = false)
    {
        float now = UnityEngine.Time.realtimeSinceStartup;
        if (force || now >= _nextRefresh)
        {
            _nextRefresh = now + 2f;
            _key = Compute();
        }
        return _key;
    }

    public static float Get(string name, float fallback = 0f, bool force = false)
    {
        var key = Key(force);
        if (key == null) return fallback;
        return _values.TryGetValue(key, out var d) && d.TryGetValue(name, out var v) ? v : fallback;
    }

    /// <summary>Store a number for the loaded save. Returns false on the title screen.</summary>
    public static bool Set(string name, float value)
    {
        var key = Key(force: true);
        if (key == null) return false;
        if (!_values.TryGetValue(key, out var d)) _values[key] = d = new Dictionary<string, float>();
        if (d.TryGetValue(name, out var old) && Math.Abs(old - value) < 1e-6f) return true;
        if (Math.Abs(value) < 1e-6f) d.Remove(name); else d[name] = value;
        BloodMoon.MarkDirty();
        return true;
    }

    // ------------------------------------------------------------------ state file (written by BloodMoon)

    /// <summary>Takes a "&lt;slot&gt;.&lt;name&gt; &lt;value&gt;" line; false if the line is something else.</summary>
    public static bool ReadLine(string first, string second)
    {
        int dot = first.IndexOf('.');
        if (dot <= 0 || dot == first.Length - 1) return false;
        if (!float.TryParse(second, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) return true;
        var key = first.Substring(0, dot);
        if (!_values.TryGetValue(key, out var d)) _values[key] = d = new Dictionary<string, float>();
        d[first.Substring(dot + 1)] = v;
        return true;
    }

    public static void Write(StringBuilder sb)
    {
        foreach (var (key, d) in _values)
            foreach (var (name, v) in d)
                sb.AppendLine($"{key}.{name} {v.ToString("0.###", CultureInfo.InvariantCulture)}");
    }
}
