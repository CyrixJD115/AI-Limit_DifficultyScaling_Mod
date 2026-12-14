using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace DifficultyScaling;

/// <summary>
/// Minimal flat TOML reader/writer. Supports global keys and single-level [sections],
/// string / number / bool values and # comments. Enough for the mod's own files.
/// </summary>
public static class TomlConfig
{
    public static Dictionary<string, string> Parse(string path, string section = null)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(path))
            return result;

        string currentSection = null;
        foreach (var rawLine in File.ReadAllLines(path))
        {
            var line = StripComment(rawLine).Trim();
            if (line.Length == 0)
                continue;

            if (line.StartsWith("[") && line.EndsWith("]"))
            {
                currentSection = line[1..^1].Trim().ToLowerInvariant();
                continue;
            }

            if (section != null)
            {
                if (!string.Equals(currentSection, section, StringComparison.OrdinalIgnoreCase))
                    continue;
            }
            else if (currentSection != null)
            {
                continue;
            }

            var eqIdx = line.IndexOf('=');
            if (eqIdx < 0) continue;

            var key = line[..eqIdx].Trim().Trim('"');
            var val = line[(eqIdx + 1)..].Trim().Trim('"');

            if (key.Length > 0 && val.Length > 0)
                result[key] = val;
        }
        return result;
    }

    /// <summary>Parse every section at once. Global keys are under "".</summary>
    public static Dictionary<string, Dictionary<string, string>> ParseAll(string path)
    {
        var all = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        var current = all[""] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(path)) return all;
        foreach (var rawLine in File.ReadAllLines(path))
        {
            var line = StripComment(rawLine).Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith("[") && line.EndsWith("]"))
            {
                var name = line[1..^1].Trim();
                if (!all.TryGetValue(name, out current))
                    current = all[name] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                continue;
            }
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line[..eq].Trim().Trim('"');
            var val = line[(eq + 1)..].Trim().Trim('"');
            if (key.Length > 0 && val.Length > 0) current[key] = val;
        }
        return all;
    }

    public static Dictionary<string, string> Section(Dictionary<string, Dictionary<string, string>> all, string name) =>
        all.TryGetValue(name, out var s) ? s : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Returns the raw lines (comments included) that belong to [section], without the header.</summary>
    public static List<string> RawSection(string path, string section)
    {
        var lines = new List<string>();
        if (!File.Exists(path)) return lines;
        bool inside = false;
        foreach (var raw in File.ReadAllLines(path))
        {
            var t = raw.Trim();
            if (t.StartsWith("[") && t.EndsWith("]"))
            {
                inside = string.Equals(t[1..^1].Trim(), section, StringComparison.OrdinalIgnoreCase);
                continue;
            }
            if (inside) lines.Add(raw);
        }
        // trim trailing blank lines
        while (lines.Count > 0 && lines[^1].Trim().Length == 0) lines.RemoveAt(lines.Count - 1);
        return lines;
    }

    // '#' inside a quoted string is kept; anything after an unquoted '#' is a comment.
    private static string StripComment(string line)
    {
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            if (line[i] == '"') quoted = !quoted;
            else if (line[i] == '#' && !quoted) return line[..i];
        }
        return line;
    }

    public static string GetString(Dictionary<string, string> cfg, string key, string defaultValue)
    {
        if (cfg.TryGetValue(key, out var raw) && raw.Length > 0)
            return raw;
        return defaultValue;
    }

    public static float GetFloat(Dictionary<string, string> cfg, string key, float defaultValue)
    {
        if (cfg.TryGetValue(key, out var raw) &&
            float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var val) &&
            !float.IsNaN(val) && !float.IsInfinity(val))
            return val;
        return defaultValue;
    }

    public static bool GetBool(Dictionary<string, string> cfg, string key, bool defaultValue)
    {
        if (cfg.TryGetValue(key, out var raw))
        {
            if (raw.Equals("true", StringComparison.OrdinalIgnoreCase)) return true;
            if (raw.Equals("false", StringComparison.OrdinalIgnoreCase)) return false;
        }
        return defaultValue;
    }

    public static string F(float v) => v.ToString("0.0###", CultureInfo.InvariantCulture);
    public static string B(bool v) => v ? "true" : "false";
    public static string Q(string v) => "\"" + (v ?? "").Replace("\"", "") + "\"";

    /// <summary>Write atomically so a crash mid-write never leaves a truncated config.</summary>
    public static void WriteAtomic(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, content.Replace("\r\n", "\n").Replace("\n", Environment.NewLine));
        try
        {
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }
        catch (Exception)
        {
            // Some filesystems (or Wine setups) don't support Replace; fall back to copy.
            File.Copy(tmp, path, true);
            File.Delete(tmp);
        }
    }
}
