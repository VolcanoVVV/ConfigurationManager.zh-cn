using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using ConfigurationManagerZhCn;
using HarmonyLib;
using Mono.Cecil;

internal static partial class Program
{
    private static void Main(string[] args)
    {
        var root = Path.GetFullPath(args[0]);
        var paths = new[] { "core", "plugins/sptushonka/ConfigurationManager", "plugins/sptushonka", "interop" };
        AssemblyLoadContext.Default.Resolving += (context, name) =>
        {
            var file = paths.Select(p => Path.Combine(root, "BepInEx", p, name.Name + ".dll")).FirstOrDefault(File.Exists);
            return file == null ? null : context.LoadFromAssemblyPath(file);
        };
        var path = Path.Combine(root, "BepInEx/plugins/BetterBepInEx.dll");
        var assembly = Assembly.LoadFrom(path);
        Console.WriteLine(assembly.FullName);
        var plugin = assembly.GetType("BetterBepInEx.BetterBepInExPlugin", true);
        Check(BetterBepInExCompatibility.ResolveStart(plugin).Name == "PluginStart", "IL2CPP startup hook");
        Check(!typeof(BetterBepInExCompatibility).Assembly.GetReferencedAssemblies().Any(a => a.Name == "BetterBepInEx"),
            "no hard reference to the optional plugin");
        CheckBetterMenuCompatibility(path, paths.Select(p => Path.Combine(root, "BepInEx", p)).ToArray());
        foreach (var name in new[] { "UseChineseFont", "RefreshMenuLabels", "CaptureBlock", "DrawWorkbenchWindow" })
        {
            var method = typeof(BetterBepInExCompatibility).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
            Check(PatchProcessor.GetOriginalInstructions(method).Count > 0, "resolved runtime references for " + name);
        }
        CheckStockFallback();
        CheckLanguage(assembly);
        CheckPatchInstallation(path, paths.Select(p => Path.Combine(root, "BepInEx", p)).ToArray());
    }

    private static void CheckStockFallback()
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var patch = typeof(ConfigurationManagerGuiCompatibilityPatch);
        var targets = (IEnumerable<MethodBase>)patch.GetMethod("TargetMethods", flags).Invoke(null, null);
        var rewrite = patch.GetMethod("Transpiler", flags);
        var expected = new Dictionary<string, string[]>
        {
            ["OnGUI"] = new[] { "ApplyPosition", "ResetManagerInputAxes" },
            ["SettingsWindow"] = new[] { "LastLayoutRect", "LastLayoutRect", "HandleWindow" },
            ["DrawWindowHeader"] = new[] { "SetNextControlName", "FocusWindow", "FocusControl" },
            ["DrawTooltip"] = new[] { "GetTooltip" }
        };
        foreach (var target in targets)
        {
            var instructions = (IEnumerable<CodeInstruction>)rewrite.Invoke(null,
                new object[] { PatchProcessor.GetOriginalInstructions(target), target });
            var guarded = instructions.Select(i => i.operand).OfType<MethodInfo>()
                .Where(m => m.DeclaringType == typeof(WorkbenchGui) || m.DeclaringType == typeof(ConfigurationManagerWindowDrag))
                .Select(m => m.Name).OrderBy(x => x);
            Check(expected.Remove(target.Name, out var methods) && guarded.SequenceEqual(methods.OrderBy(x => x)),
                "stock fallback guards for " + target.Name);
        }
        Check(expected.Count == 0, "all stock fallback targets available");
    }

    private static void CheckPatchInstallation(string path, string[] dependencies)
    {
        // Unity cannot construct GUIContent outside the game. Remove only MenuWindow's
        // static GUI initializer in a private memory copy, keeping all hook bodies intact.
        using var resolver = new DefaultAssemblyResolver();
        foreach (var dir in dependencies) resolver.AddSearchDirectory(dir);
        using var copy = AssemblyDefinition.ReadAssembly(path, new ReaderParameters { AssemblyResolver = resolver });
        var menu = copy.MainModule.GetType("BetterBepInEx.MenuWindow");
        menu.Methods.Remove(menu.Methods.Single(m => m.Name == ".cctor"));
        var plugin = LoadBetterMenuVariant(copy).GetType("BetterBepInEx.BetterBepInExPlugin", true);
        var harmony = new Harmony("test.configurationmanager.better5");
        try
        {
            var plan = BetterBepInExCompatibility.ResolveHooks(plugin, note => throw new Exception(note), out _);
            foreach (var install in plan) install(harmony);
            Check(harmony.GetPatchedMethods().Count() == plan.Count, "installed " + plan.Count + " managed Harmony hooks");
        }
        finally { harmony.UnpatchSelf(); }
        Check(!harmony.GetPatchedMethods().Any(), "removed all test hooks");
    }

    private static void CheckLanguage(Assembly assembly)
    {
        typeof(BepInEx.Paths).GetProperty("PluginPath").SetValue(null, AppContext.BaseDirectory);
        var lang = assembly.GetType("BetterBepInEx.Core.MenuLang", true);
        string Read(string method, params object[] values) => (string)lang.GetMethod(method).Invoke(null, values);
        BetterMenuLanguage Connect(string selection) => BetterMenuLanguage.Create(assembly, selection,
            UiLocalization.BetterMenuLanguageLines(), message => throw new Exception(message));
        Check(Connect("English") == null, "explicit language stays selected");
        var adapter = Connect("Auto");
        adapter.Apply(LocalizationDisplayMode.Chinese);
        Check(Read("T", "Mod Settings") == "模组设置" && Read("Padded", "MODS  ") == "模组  ", "menu and padded counters");
        Check(Read("F", "Undo {0}  (Ctrl+Z)", new object[] { "X" }) == "撤销 X  (Ctrl+Z)", "formatted tooltip");
        foreach (var n in new[] { 0, 1, 12 })
            Check(Read("Count", n, "{0} setting", "{0} settings") == n + " 项设置", "plural count " + n);
        Check(Connect("Auto") == null, "existing language pack preserved");
        adapter.Apply(LocalizationDisplayMode.English);
        Check(Read("T", "Mod Settings") == "Mod Settings", "English restored");
        adapter.Apply(LocalizationDisplayMode.Bilingual);
        Check(Read("T", "Mod Settings") == "模组设置", "compact bilingual menu");
        adapter.Restore();
        Check(Read("T", "Mod Settings") == "Mod Settings", "language cleanup");
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
        Console.WriteLine("PASS " + message);
    }
}
