using System.Reflection;
using System.Runtime.Loader;

if (args.Length != 2 || args[1] is not ("cached" or "uncached"))
    throw new ArgumentException("Usage: RuntimeProbe <absolute SPTarkov.Server.Core.dll> <cached|uncached>");

var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[0]));
var lazyType = assembly.GetType("SPTarkov.Server.Core.Utils.Json.LazyLoad`1", true)!.MakeGenericType(typeof(Dictionary<string, string>));
var clear = lazyType.GetMethod("Clear", Type.EmptyTypes);
var cached = args[1] == "cached";
var factoryRuns = 0;
var transformRuns = 0;
var otherRuns = 0;
Func<Dictionary<string, string>> factory = () => { factoryRuns++; return new() { ["key"] = "base", ["untouched"] = "base" }; };
var cacheConstructor = lazyType.GetConstructor(new[] { factory.GetType(), typeof(bool) });
if (cached && (cacheConstructor == null || clear == null)) throw new NotSupportedException("Cached mode requested on a runtime without cache capability.");
var lazy = cacheConstructor != null ? cacheConstructor.Invoke(new object[] { factory, cached }) : Activator.CreateInstance(lazyType, factory)!;
var snapshot = new Dictionary<string, string> { ["key"] = "v1" };
Func<Dictionary<string, string>, Dictionary<string, string>> ours = value =>
{
    transformRuns++;
    foreach (var pair in snapshot) value[pair.Key] = pair.Value;
    return value;
};
void Add(Func<Dictionary<string, string>, Dictionary<string, string>> transform) => lazyType.GetMethod("AddTransformer")!.Invoke(lazy, new object[] { transform });
Dictionary<string, string> Read() => (Dictionary<string, string>)lazyType.GetProperty("Value")!.GetValue(lazy)!;
void Invalidate() { if (cached) clear!.Invoke(lazy, null); }
var checks = 0;
void Check(string label, bool success)
{
    if (!success) throw new Exception("FAIL " + label);
    checks++;
    Console.WriteLine("PASS " + label);
}

Console.WriteLine($"Runtime={Environment.Version}; Core={assembly.GetName().Version}; MVID={assembly.ManifestModule.ModuleVersionId}; cached={cached}; Clear={clear != null}");
Add(ours);
Check("initial overlay", Read()["key"] == "v1");
snapshot = new() { ["key"] = "v2", ["new"] = "added" };
Check("snapshot before invalidation", Read()["key"] == (cached ? "v1" : "v2"));
Invalidate();
var held = Read();
Check("updated snapshot and new key", held["key"] == "v2" && held["new"] == "added");
snapshot = new();
Invalidate();
Check("remove overrides restores base and removes additions", Read()["key"] == "base" && !Read().ContainsKey("new"));
Check("held dictionary reference is not updated", held["key"] == "v2");

Add(value => { otherRuns++; value["third-party"] = "transformer"; value["key"] = "other-wins"; return value; });
Check("later transformer wins collision", Read()["key"] == "other-wins");
snapshot = new() { ["key"] = "v3" };
Invalidate();
Check("third-party transformer replays", Read()["third-party"] == "transformer" && Read()["key"] == "other-wins");
var direct = Read();
direct["direct-write"] = "external mod";
Check("direct write persistence before Clear", Read().ContainsKey("direct-write") == cached);
Invalidate();
Check("direct write lost on rebuild", !Read().ContainsKey("direct-write"));
Check("held direct-write reference retains old content", direct.ContainsKey("direct-write"));
Check("one registered transformer executes once per build", transformRuns == factoryRuns);
Check("other transformer executed", otherRuns > 0);
var oldRuns = factoryRuns;
Add(value => { value["late"] = "registered"; return value; });
Check("AddTransformer invalidates and is observed", Read()["late"] == "registered" && factoryRuns == oldRuns + 1);
Console.WriteLine($"{checks}/{checks} PASS. Isolated native LazyLoad only; no server HTTP or game UI exercised.");
