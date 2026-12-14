using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MelonLoader;

namespace DifficultyScaling;

/// <summary>One-time import of the pre-2.0 Mods/DifficultyScaling_cfg/ folder into the single config file.</summary>
internal static class Migration
{
    public static bool TryImportOldFolder(string oldDir, string newPath)
    {
        var oldConfig = Path.Combine(oldDir, "config.toml");
        if (!File.Exists(oldConfig)) return false;
        try
        {
            var all = TomlConfig.ParseAll(oldConfig);
            var root = TomlConfig.Section(all, "");
            string difficulty = TomlConfig.GetString(root, "difficulty", "normal");
            int idx = Settings.FindPreset(difficulty);
            if (idx < 0) idx = Settings.FindPreset("normal");

            // Old custom preset.
            var custom = new ScalingValues();
            var oldDiffDir = Path.Combine(oldDir, "Difficulty");
            var customFile = Directory.Exists(oldDiffDir)
                ? Directory.GetDirectories(oldDiffDir).Select(d => Path.Combine(d, "scaling.toml"))
                    .FirstOrDefault(f => File.Exists(f) && Path.GetFileName(Path.GetDirectoryName(f))!.EndsWith("custom", StringComparison.OrdinalIgnoreCase))
                : null;
            if (customFile != null) custom = ScalingValues.FromToml(TomlConfig.Parse(customFile));

            // A hand-edited built-in preset becomes the new Custom so nobody loses their tuning.
            var active = Settings.Presets[idx];
            if (!active.IsCustom && Directory.Exists(oldDiffDir))
            {
                var activeFile = Directory.GetDirectories(oldDiffDir).Select(d => Path.Combine(d, "scaling.toml"))
                    .FirstOrDefault(f => File.Exists(f) && Settings.FindPreset(Path.GetFileName(Path.GetDirectoryName(f))) == idx);
                if (activeFile != null)
                {
                    var v = ScalingValues.FromToml(TomlConfig.Parse(activeFile));
                    if (!v.SameAs(active.Values))
                    {
                        MelonLogger.Msg($"{Settings.LOG} Your edited '{active.Key}' preset was imported as Custom");
                        custom = v;
                        idx = Settings.CustomIndex;
                    }
                }
            }

            var sb = new StringBuilder();
            sb.AppendLine($"difficulty = {TomlConfig.Q(Settings.Presets[idx].Key)}");
            sb.AppendLine($"debug = {TomlConfig.B(TomlConfig.GetBool(root, "debug", false))}");
            sb.AppendLine("[custom]");
            custom.AppendToml(sb);
            var bs = TomlConfig.Section(all, "backstab");
            if (bs.Count > 0)
            {
                sb.AppendLine("[backstab]");
                foreach (var kv in bs) sb.AppendLine($"{kv.Key} = {kv.Value}");
            }
            sb.AppendLine("[users]");
            foreach (var line in TomlConfig.RawSection(oldConfig, "users"))
            {
                var t = line.Trim();
                int eq = t.IndexOf('=');
                if (t.StartsWith("#") || eq < 0) { sb.AppendLine(line); continue; }
                var user = t[..eq].Trim().Trim('"');
                var preset = t[(eq + 1)..].Trim().Trim('"');
                int pi = Settings.FindPreset(preset);
                sb.AppendLine($"{TomlConfig.Q(user)} = {TomlConfig.Q(pi >= 0 ? Settings.Presets[pi].Key : preset)}");
            }
            TomlConfig.WriteAtomic(newPath, sb.ToString());

            // Keep the old folder as a backup, but make it obvious it is no longer read.
            var backup = oldDir + ".old";
            try { if (!Directory.Exists(backup)) Directory.Move(oldDir, backup); } catch { }
            MelonLogger.Msg($"{Settings.LOG} Migrated DifficultyScaling_cfg/ to {newPath} (old folder kept as {Path.GetFileName(backup)})");
            return true;
        }
        catch (Exception ex)
        {
            MelonLogger.Warning($"{Settings.LOG} Could not import old config ({ex.Message}); starting fresh");
            return false;
        }
    }
}
