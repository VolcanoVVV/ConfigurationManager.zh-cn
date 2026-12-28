using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using ConfigurationManagerZhCn;
using Newtonsoft.Json.Linq;
using TranslationFoundation;

internal static partial class Program
{
    private static class AudioTest { public enum Mode { Auto } }
    private static class VideoTest { public enum Mode { Auto } }

    private static async Task CheckCheckpointBoundaries()
    {
        var plan = new TranslationBatchPlan();
        foreach (var guid in new[] { "title.one", "title.two" })
            plan.Targets.Add(new TranslationBatchTarget { Guid = guid, Name = guid,
                Items = new[] { TranslationWorkItem.ForPlugin(guid, guid) } });
        using var cancellation = new CancellationTokenSource();
        var saved = new List<string>();
        var report = await TranslationBatchRunner.RunAsync(plan, null, (group, _) => saved.Add(group.Guid),
            null, cancellation.Token, checkpointSize: 1, translateTitles: (titles, token) =>
            {
                if (titles.Single().PluginGuid == "title.two") cancellation.Cancel();
                token.ThrowIfCancellationRequested();
                var result = new TranslationResult();
                result.Values[titles[0].PluginGuid] = "标题一";
                return Task.FromResult(result);
            });
        Check(report.Cancelled && saved.SequenceEqual(new[] { "title.one" }), "cancelled title request preserves previous batch");
        using var server = new MockServer();
        var calls = 0;
        server.Reply = _ => ++calls == 1 ? (200, "{\"translatedText\":\"第一条\"}") : (500, "failed");
        var items = new[] { Item("First", "A"), Item("Second", "B") };
        var partial = await TranslationClients.TranslateMachineAsync(items,
            TranslationProviderCatalog.GetMachineProvider("LibreTranslate"), server.Url, "", "", "", "en", "zh",
            10, 10, null, CancellationToken.None);
        Check(calls == 2 && partial.Values[items[0].Id] == "第一条" && partial.Failures.ContainsKey(items[1].Id) &&
            partial.StopReason != null, "machine keeps completed requests on provider interruption");
    }

    private static void CheckUnifiedRules(string root)
    {
        foreach (var pair in new[] {
            ("Wait 250 ms","等待 250 秒"), ("Range -10 to +5","范围 10 到 5"),
            ("Press K","按下 J"), ("Use config/foo.ini","使用 config/bar.ini"),
            ("Speed 3x","速度 3"), ("Delay 2s","延迟 2 分钟")
        }) Reject(() => TranslationSafety.Validate(pair.Item2, Item(pair.Item1)), "protected " + pair.Item1);
        Check(TranslationSafety.Validate("等待 250 毫秒", Item("Wait 250 ms")).Contains("毫秒"), "localized unit");
        Check(TranslationSafety.Validate("按下 K 键", Item("Press K")).Contains("K"), "single key preserved");
        Check(TranslationSafety.Validate("按下一个按钮", Item("Press a button")).Contains("按钮"), "indefinite article");
        var server = TranslationWorkItem.ForServerText("id", "Set {Name}", "text");
        Reject(() => TranslationSafety.Validate("设置 {name}", server), "case-sensitive server placeholder");
        Check(TranslationSafety.Validate("标签", TranslationWorkItem.ForServerText("id", "Label\r\n", "text")) == "标签\r\n", "restore boundary newline");
        Check(!TranslationRequestPolicy.Parameters("https://api.anthropic.com/v1/chat/completions", "claude-haiku-4-5",
            "auto", "off", 512, true).ContainsKey("response_format"), "Claude omits json_object");
        var glossary = TranslationGlossary.Parse("Scav\t拾荒者\nraid\t战局");
        Check(!glossary.Reference(new[] { "Scav raid" }, "zh", gameText: true).Contains("拾荒者") &&
            glossary.Reference(new[] { "Scav raid" }, "zh", gameText: true).Contains("战局") &&
            glossary.Reference(new[] { "Scav raid" }, "zh").Contains("拾荒者"), "domain-specific glossary");
        var item = new SettingSnapshot { StorageKey = "Mode", Category = "Audio", DispName = "Mode", Description = new string('x', 500) };
        TranslationWorkItem Name() => item.WorkItem("context", "DispName", "Mode", "配置项显示名");
        var record = TranslationTracking.Describe(Name());
        item.Description += "!";
        Check(!TranslationTracking.Matches(record, Name()), "full description tracked beyond API hint");
        item.Description = new string('x',500);
        item.Category = "Graphics";
        Check(!TranslationTracking.Matches(record, Name()), "section move invalidates display translation");
        var snapshots = (Dictionary<string, LocalizationSnapshot>)typeof(JsoncLocalization)
            .GetField("Snapshots", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        Directory.CreateDirectory(Path.Combine(root, "zh-cn"));
        foreach (var pair in new[] { (typeof(AudioTest.Mode), "自动播放"), (typeof(VideoTest.Mode), "自动调整") })
        {
            var guid = "enum." + pair.Item1.DeclaringType.Name;
            var snapshot = snapshots[guid] = new LocalizationSnapshot { Guid=guid, PluginName=guid };
            snapshot.EnumValues.Add(new EnumValueSnapshot { TypeName=pair.Item1.FullName, MemberName="Auto" });
            File.WriteAllText(Path.Combine(root,"zh-cn",guid+".jsonc"),"{\"Enum\":{\"Mode\":{\"Auto\":\""+pair.Item2+"\"}}}");
            var member = snapshot.CreateWorkItems().Single(i=>i.Kind=="Enum");
            SetCurrent(member);
            Check(JsoncLocalization.GetEnumLocalizedDescription(pair.Item1, "Auto")==pair.Item2 &&
                JsoncLocalization.GetStoredValue(member, TranslationLayer.Manual)==pair.Item2, "scoped enum and legacy alias");
        }
        var shared = snapshots["enum.shared"] = new LocalizationSnapshot { Guid = "enum.shared", PluginName = "Shared" };
        shared.EnumValues.Add(new EnumValueSnapshot { TypeName = typeof(AudioTest.Mode).FullName, MemberName = "Auto" });
        SetCurrent(shared.CreateWorkItems().ToArray());
        Check(JsoncLocalization.GetEnumLocalizedDescription(typeof(AudioTest.Mode), "Auto") == null,
            "unowned enum shared by multiple plugins cannot borrow an arbitrary translation");
        foreach (var guid in snapshots.Keys.Where(k=>k.StartsWith("enum.")).ToArray()) JsoncLocalization.DiscardPluginCollection(guid);
        CheckDraftContext(snapshots, root);
    }

    private static void CheckDraftContext(Dictionary<string, LocalizationSnapshot> snapshots, string root)
    {
        var snap = snapshots["context.fixture"] = new LocalizationSnapshot { Guid = "context.fixture", PluginName = "Fixture" };
        var setting = new SettingSnapshot { StorageKey = "Mode", DispName = "Mode", Category = "Audio", Description = "Speaker output" };
        snap.Settings.Add(setting);
        var files = new WebWorkbenchFiles(root);
        var export = typeof(WebWorkbenchBridge).GetMethod("ExportLocal", BindingFlags.NonPublic | BindingFlags.Static);
        var apply = typeof(WebWorkbenchBridge).GetMethod("ApplyLocal", BindingFlags.NonPublic | BindingFlags.Static);
        SetCurrent(snap.CreateWorkItems().ToArray());
        export.Invoke(null, null);
        var snapshot = files.Read("f12","snapshot");
        var row = (JObject)snapshot["rows"].Single(r => (string)r["group"] == snap.Guid && (string)r["field"] == "DispName");
        row["base"] = "";
        row["text"] = "扬声器模式";
        files.Write("f12","draft",new JObject { ["id"] = Guid.NewGuid().ToString("N"), ["revision"] = snapshot["revision"],
            ["layer"] = "manual", ["edits"] = new JArray(row) });
        var pending = snap.CreateWorkItems().Single(i => i.Field == "DispName");
        setting.Category = "Graphics";
        SetCurrent(snap.CreateWorkItems().ToArray());
        Reject(() => JsoncLocalization.SaveLayer(snap.Guid, TranslationLayer.AI, new[] { pending }, Values(pending, "扬声器模式")),
            "late API reply cannot overwrite a setting after a section move");
        var blocked = false;
        try { apply.Invoke(null, null); }
        catch (TargetInvocationException ex) when (ex.InnerException is InvalidOperationException && ex.InnerException.Message.Contains("语境")) { blocked = true; }
        Check(blocked && files.Read("f12","receipt") == null, "same name in another section cannot take stale draft");
        setting.Category = "Audio";
        SetCurrent(snap.CreateWorkItems().ToArray());
        apply.Invoke(null, null);
        Check((string)files.Read("f12","receipt")["state"] == "saved" &&
            JsoncLocalization.GetDisplayValue(snap.CreateWorkItems().Single(i => i.Field == "DispName")) == "扬声器模式",
            "unchanged semantic identity accepts draft");
        JsoncLocalization.DiscardPluginCollection(snap.Guid);
    }
}
