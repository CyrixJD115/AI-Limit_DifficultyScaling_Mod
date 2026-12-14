using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DifficultyScaling;

/// <summary>
/// One setting of a module: stored in DifficultyScaling.toml, shown as a row in the
/// in-game "Difficulty Scaling" tab, and explained in the tab's info box.
/// </summary>
public abstract class Opt
{
    public string Key;      // toml key
    public string Label;    // row label in the menu
    public string Help;     // info-box text
    public abstract void Read(Dictionary<string, string> section);
    public abstract void Reset();
    public abstract void AppendToml(StringBuilder sb);

    protected static void Line(StringBuilder sb, string kv, string comment) =>
        sb.AppendLine(comment == null ? kv : kv.PadRight(40) + "# " + comment);

    /// <summary>First sentence of the help text, used as the toml comment.</summary>
    protected string Comment
    {
        get
        {
            if (string.IsNullOrEmpty(Help)) return null;
            int dot = Help.IndexOf(". ", StringComparison.Ordinal);
            var s = dot > 0 ? Help[..(dot + 1)] : Help;
            return s.Replace('\n', ' ');
        }
    }
}

public sealed class BoolOpt : Opt
{
    public bool Value, Default;
    public BoolOpt(string key, string label, bool def, string help) { Key = key; Label = label; Value = Default = def; Help = help; }
    public override void Read(Dictionary<string, string> s) => Value = TomlConfig.GetBool(s, Key, Default);
    public override void Reset() => Value = Default;
    public override void AppendToml(StringBuilder sb) => Line(sb, $"{Key} = {TomlConfig.B(Value)}", Comment);
    public static implicit operator bool(BoolOpt o) => o.Value;
}

public sealed class FloatOpt : Opt
{
    public float Value, Default, Min, Max, Step;
    public Func<float, string> Format;
    public FloatOpt(string key, string label, float def, float min, float max, float step, Func<float, string> fmt, string help)
    {
        Key = key; Label = label; Value = Default = def; Min = min; Max = max; Step = step; Format = fmt; Help = help;
    }
    public override void Read(Dictionary<string, string> s)
    {
        var v = TomlConfig.GetFloat(s, Key, Default);
        Value = float.IsNaN(v) || float.IsInfinity(v) ? Default : Math.Clamp(v, Min, Max);
    }
    public override void Reset() => Value = Default;
    public override void AppendToml(StringBuilder sb) => Line(sb, $"{Key} = {TomlConfig.F(Value)}", Comment);
    public static implicit operator float(FloatOpt o) => o.Value;

    public static string Pct(float v) => (v * 100f).ToString("0", CultureInfo.InvariantCulture) + "%";
    public static string Num(float v, string unit) => v.ToString("0.##", CultureInfo.InvariantCulture) + unit;
}

/// <summary>
/// A feature that can be switched on and off on its own, like the module list of
/// Elden Ring Reforged: its switch lives in [modules], its options in its own section,
/// and it gets its own page in the in-game tab.
/// </summary>
public sealed class Module
{
    public string Key;          // [modules] key
    public string Section;      // toml section with the options (defaults to Key)
    public string Name;         // display name / page name
    public string Summary;      // info-box text for the on/off row
    public BoolOpt Enabled;
    public readonly List<Opt> Options = new();

    public Module(string key, string name, bool enabledByDefault, string summary)
    {
        Key = key; Section = key; Name = name; Summary = summary;
        Enabled = new BoolOpt(key, name, enabledByDefault, summary);
    }

    public T Add<T>(T opt) where T : Opt { Options.Add(opt); return opt; }

    public void ResetOptions() { foreach (var o in Options) o.Reset(); }
}
