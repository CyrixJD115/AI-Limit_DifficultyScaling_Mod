using System; using System.IO; using System.Linq; using AsmResolver.DotNet; using AsmResolver.DotNet.Signatures;
public static class Post {
  public static void Run(string dir) {
    int n = 0;
    foreach (var f in Directory.GetFiles(dir, "*.dll")) {
      var mod = ModuleDefinition.FromFile(f); bool changed = false;
      var f2 = mod.CorLibTypeFactory;
      var attrType = new TypeReference(mod, f2.CorLibScope, "System.Reflection", "DefaultMemberAttribute");
      var ctor = new MemberReference(attrType, ".ctor", MethodSignature.CreateInstance(f2.Void, f2.String));
      foreach (var t in mod.GetAllTypes()) {
        var p = t.Properties.FirstOrDefault(x => x.Name == "Item" && x.GetMethod != null && x.GetMethod.Parameters.Count > 0);
        if (p == null) continue;
        if (t.CustomAttributes.Any(a => a.Constructor?.DeclaringType?.Name == "DefaultMemberAttribute")) continue;
        t.CustomAttributes.Add(new CustomAttribute(ctor, new CustomAttributeSignature(new CustomAttributeArgument(f2.String, "Item"))));
        changed = true; n++;
      }
      if (changed) { var tmp = f + ".new"; mod.Write(tmp); mod = null; File.Move(tmp, f, true); }
    }
    Console.WriteLine($"added DefaultMember to {n} types");
  }
}
