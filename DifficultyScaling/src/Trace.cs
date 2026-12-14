using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;

namespace DifficultyScaling;

/// <summary>
/// Crash-safe diagnostics written to UserData/DifficultyScaling.log (overwritten each launch,
/// flushed on every line). MelonLoader's own log loses the stack trace when the game dies from
/// an unhandled exception; this file keeps it.
/// </summary>
internal static class Trace
{
    private static StreamWriter _w;
    private static readonly object _lock = new();
    private static int _firstChance;
    [ThreadStatic] private static bool _busy;
    private static readonly HashSet<string> _seen = new();

    public static string Path { get; private set; }

    public static void Init(string userDataDir)
    {
        try
        {
            Path = System.IO.Path.Combine(userDataDir, "DifficultyScaling.log");
            _w = new StreamWriter(Path, false) { AutoFlush = true };
            Write($"Difficulty Scaling {typeof(Trace).Assembly.GetName().Version} log started {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            AppDomain.CurrentDomain.UnhandledException += (_, e) => Write("UNHANDLED EXCEPTION (game will close): " + e.ExceptionObject);
            AppDomain.CurrentDomain.FirstChanceException += (_, e) =>
            {
                if (_busy) return;
                var ex = e.Exception;
                if (ex is not (NullReferenceException or AccessViolationException or InvalidCastException or IndexOutOfRangeException)) return;
                if (System.Threading.Interlocked.Increment(ref _firstChance) > 25) return;
                Write($"first-chance {ex.GetType().Name}: {ex.Message}\n{new StackTrace(1, false)}");
            };
        }
        catch { /* diagnostics must never break the mod */ }
    }

    public static void Write(string msg)
    {
        if (_w == null || _busy) return;
        _busy = true;
        try { lock (_lock) _w.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] {msg}"); }
        catch { }
        finally { _busy = false; }
    }

    /// <summary>Universal Harmony prefix used in debug mode: logs the first call of every hooked method.</summary>
    public static void FirstCallPrefix(MethodBase __originalMethod)
    {
        if (__originalMethod == null) return;
        var name = __originalMethod.DeclaringType?.Name + "." + __originalMethod.Name;
        lock (_seen) if (!_seen.Add(name)) return;
        Write("first call: " + name);
    }
}
