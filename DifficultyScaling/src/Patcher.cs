using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using MelonLoader;

namespace DifficultyScaling;

/// <summary>Small wrapper around Harmony that logs every hook and never throws.</summary>
internal static class Patcher
{
    private static HarmonyLib.Harmony _harmony;
    private static int _ok, _failed;

    public static void Init(HarmonyLib.Harmony harmony) => _harmony = harmony;

    public static MethodInfo Hook(string name) =>
        typeof(Patcher).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            .First(m => m.Name == name);

    public static bool Patch(string label, MethodBase target, MethodInfo prefix = null, MethodInfo postfix = null, bool required = true)
    {
        if (target == null)
        {
            if (required) { MelonLogger.Warning($"{Settings.LOG}   x {label} - not found"); _failed++; }
            return false;
        }
        var reason = UnsafeNativeTarget(target);
        if (reason != null)
        {
            Trace.Write($"skipped {label}: {reason}");
            if (Settings.Debug) MelonLogger.Msg($"{Settings.LOG}   - {label} skipped ({reason})");
            return false;
        }
        if (Settings.IsDisabled(label))
        {
            Trace.Write($"skipped (disabled) {label}");
            return false;
        }
        try
        {
            Trace.Write($"patching {label} ({target.DeclaringType?.FullName}.{target.Name})");
            _harmony.Patch(target, prefix: Method(prefix), postfix: Method(postfix));
            if (Settings.Debug)
                _harmony.Patch(target, prefix: new HarmonyMethod(typeof(Trace).GetMethod(nameof(Trace.FirstCallPrefix))) { priority = Priority.First });
            if (Settings.Debug) MelonLogger.Msg($"{Settings.LOG}   + {label}");
            _ok++;
            return true;
        }
        catch (Exception ex)
        {
            MelonLogger.Warning($"{Settings.LOG}   x {label} - {ex.GetType().Name}: {ex.Message}");
            Trace.Write($"patch {label} failed: {ex}");
            _failed++;
            return false;
        }
    }

    /// <summary>Patch method with its [HarmonyPriority], if any (decides the order next to other mods' patches).</summary>
    private static HarmonyMethod Method(MethodInfo m)
    {
        if (m == null) return null;
        var h = new HarmonyMethod(m);
        var p = m.GetCustomAttribute<HarmonyPriority>();
        if (p?.info != null && p.info.priority >= 0) h.priority = p.info.priority;
        return h;
    }

    private static readonly HashSet<IntPtr> _patchedCode = new();

    /// <summary>
    /// IL2CPP builds fold methods with identical machine code into one function: a trivial
    /// override such as "return false;" can be shared by thousands of unrelated methods.
    /// Hooking it hooks all of them, and the first unrelated call (with a different "this"
    /// type) kills the game - which is exactly how v2.0.0-pre crashed on boot.
    /// Tiny stubs and pure jmp-forwarders are refused (they never contain logic worth hooking),
    /// and so is a second hook on code we already hooked through another method.
    /// </summary>
    private static unsafe string UnsafeNativeTarget(MethodBase target)
    {
        try
        {
            var field = Il2CppInterop.Common.Il2CppInteropUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(target);
            if (field == null) return null;
            var methodInfo = (IntPtr)field.GetValue(null);
            if (methodInfo == IntPtr.Zero) return "no native method info";
            var code = *(IntPtr*)methodInfo; // Il2CppMethodInfo.methodPointer is the first field
            if (code == IntPtr.Zero) return "no native code";
            if (!_patchedCode.Add(code)) return "native code already hooked via another method";

            byte* p = (byte*)code;
            if (p[0] == 0xE9 || (p[0] == 0x48 && p[1] == 0xFF && p[2] == 0x25)) return "native forwarder (shared stub)";
            for (int i = 0; i < 12; i++)
                if (p[i] == 0xC3 && (p[i + 1] == 0xCC || p[i + 1] == 0x90))
                    return $"trivial native stub ({i + 1} bytes, shared with other methods)";
            return null;
        }
        catch (Exception ex)
        {
            Trace.Write($"native check failed for {target.Name}: {ex.Message}");
            return null;
        }
    }

    /// <summary>Patch every declared overload named <paramref name="name"/>.</summary>
    public static int PatchAll(Type type, string name, MethodInfo prefix = null, MethodInfo postfix = null, bool required = true)
    {
        var methods = Find(type, m => m.Name == name);
        if (methods.Count == 0) { Patch($"{type?.Name}.{name}", null, required: required); return 0; }
        int n = 0;
        foreach (var m in methods)
            if (Patch($"{type.Name}.{name}({string.Join(",", m.GetParameters().Select(p => p.ParameterType.Name))})", m, prefix, postfix)) n++;
        return n;
    }

    public static List<MethodInfo> Find(Type type, Func<MethodInfo, bool> pred)
    {
        if (type == null) return new List<MethodInfo>();
        return type.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsAbstract && !m.IsGenericMethodDefinition && pred(m)).ToList();
    }

    /// <summary>Compiler-generated lambdas: Il2CppInterop names &lt;Outer&gt;b__N as _Outer_b__N.</summary>
    public static List<MethodInfo> FindLambdas(Type outer, string outerMethod)
    {
        var result = new List<MethodInfo>();
        if (outer == null) return result;
        var types = new List<Type> { outer };
        types.AddRange(outer.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic));
        foreach (var t in types)
            result.AddRange(Find(t, m => m.Name.Contains("_" + outerMethod + "_b__") || m.Name.Contains("<" + outerMethod + ">b__")));
        return result;
    }

    public static void Summary()
    {
        var msg = $"Hooked {_ok} methods" + (_failed > 0 ? $", {_failed} failed (see warnings above)" : "");
        MelonLogger.Msg($"{Settings.LOG} {msg}");
        Trace.Write(msg);
    }
}
