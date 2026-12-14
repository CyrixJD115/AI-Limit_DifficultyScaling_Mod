using System; using System.IO; using System.Linq; using System.Collections.Generic;
using AsmResolver.DotNet; using Il2CppInterop.Generator; using Il2CppInterop.Generator.Runners; using Il2CppInterop.Common;
using Microsoft.Extensions.Logging;
var input = args[0]; var output = args[1];
if (input == "--post-only") { Post.Run(output); return; }
if (args.Length > 2) { Sanitize.Run(input, args[2]); input = args[2]; }
Directory.CreateDirectory(output);
var asms = Directory.GetFiles(input, "*.dll").Select(f => { try { return AssemblyDefinition.FromFile(f); } catch (Exception e) { Console.WriteLine($"skip {f}: {e.Message}"); return null; } }).Where(a => a != null).ToList();
var opts = new GeneratorOptions { Source = asms, OutputDir = output, Parallel = true, Il2CppPrefixMode = GeneratorOptions.PrefixMode.OptOut };
foreach (var n in new[]{"Assembly-CSharp","Assembly-CSharp-firstpass","Assembly-UnityScript","Assembly-UnityScript-firstpass","UnityEngine","Unity","UnityEngine.UI","Unity.TextMeshPro"}) opts.NamespacesAndAssembliesToNotPrefix.Add(n);
Il2CppInteropGenerator.Create(opts).AddLogger(new L()).AddInteropAssemblyGenerator().Run();
Post.Run(output);
Console.WriteLine("done");
class L : ILogger { public IDisposable BeginScope<T>(T s) => null; public bool IsEnabled(LogLevel l) => l >= LogLevel.Information; public void Log<T>(LogLevel l, EventId e, T s, Exception ex, Func<T, Exception, string> f) { if (l >= LogLevel.Information) Console.WriteLine($"[{l}] {f(s, ex)}"); } }
