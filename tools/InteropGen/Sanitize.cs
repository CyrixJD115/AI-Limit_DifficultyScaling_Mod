using System; using System.IO; using System.Linq; using AsmResolver.DotNet; using AsmResolver.DotNet.Signatures;
public static class Sanitize {
  static bool Bad(TypeSignature t, int tc, int mc) {
    switch (t) {
      case GenericParameterSignature g: return g.ParameterType == GenericParameterType.Type ? g.Index >= tc : g.Index >= mc;
      case GenericInstanceTypeSignature gi: return Bad(gi.GenericType.ToTypeSignature(), tc, mc) && false || gi.TypeArguments.Any(a => Bad(a, tc, mc));
      case TypeSpecificationSignature s: return Bad(s.BaseType, tc, mc);
      default: return false;
    }
  }
  public static void Run(string inDir, string outDir) {
    Directory.CreateDirectory(outDir); int removed = 0;
    foreach (var f in Directory.GetFiles(inDir, "*.dll")) {
      ModuleDefinition mod; try { mod = ModuleDefinition.FromFile(f); } catch { continue; }
      foreach (var t in mod.GetAllTypes()) {
        int tc = t.GenericParameters.Count;
        foreach (var m in t.Methods.ToList()) {
          var sig = m.Signature; if (sig == null) continue; int mc = m.GenericParameters.Count;
          if (Bad(sig.ReturnType, tc, mc) || sig.ParameterTypes.Any(p => Bad(p, tc, mc))) {
            foreach (var p in t.Properties) { if (p.GetMethod == m) p.GetMethod = null; if (p.SetMethod == m) p.SetMethod = null; }
            foreach (var e in t.Events.ToList()) if (e.AddMethod == m || e.RemoveMethod == m || e.FireMethod == m) t.Events.Remove(e);
            t.Methods.Remove(m); removed++; Console.WriteLine($"  removed {t.FullName}::{m.Name}"); }
        }
        foreach (var p in t.Properties.ToList()) if (p.GetMethod == null && p.SetMethod == null) t.Properties.Remove(p);
        foreach (var fl in t.Fields.ToList()) if (fl.Signature != null && Bad(fl.Signature.FieldType, tc, 0)) { t.Fields.Remove(fl); removed++; }
      }
      mod.Write(Path.Combine(outDir, Path.GetFileName(f)));
    }
    Console.WriteLine($"sanitized, removed {removed} members");
  }
}
