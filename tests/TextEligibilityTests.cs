using System;
using System.Linq;
using System.Collections.Generic;
using ConfigurationManagerZhCn;
using Newtonsoft.Json.Linq;
using TranslationFoundation;

internal static partial class Program
{
    private static void AuditSnapshot(string path)
    {
        var snapshot = Newtonsoft.Json.Linq.JObject.Parse(System.IO.File.ReadAllText(path));
        var decisions = snapshot["rows"].Select(row =>
        {
            var id = (string)row["id"];
            var identity = id.Split('|', 3);
            var item = new TranslationWorkItem
            {
                Source = (string)row["source"], Field = (string)row["field"], PluginName = (string)row["name"],
                RelatedDescription = (string)row["descriptionHint"], Context = (string)row["context"],
                SemanticKey = (string)row["semanticKey"], EntryKey = (string)row["entryKey"], OriginalSection = (string)row["section"],
                EnumType = identity.Length == 3 && identity[0] == "enum" ? identity[1] : null
            };
            if (item.CanRequest()) return "Translate";
            if (item.CanRequest(ai: true)) return "AiOnly";
            return item.Decision.Action == TextAction.Preserve ? "Preserve" : "Exclude";
        }).ToList();
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new {
            rows = decisions.Count, aiCandidates = decisions.Count(d => d == "Translate" || d == "AiOnly"), byDisposition = decisions.GroupBy(d => d).ToDictionary(g => g.Key.ToString(), g => g.Count())
        }));
    }

    private static void CheckEligibility()
    {
        foreach (var text in new[] { "按 F12 打开", "<b>启用</b> FPS {0}", "AK-74M", "HDD", "5.56×45mm", "丢弃物品" })
            Check(TextEligibility.Decide(text).Action == TextAction.Preserve, "preserve native label or model " + text);
        foreach (var text in new[] { "Найти предмет", "3D preview", "Select language", "手紙を読む", "开启 Enable recoil", "EDIT" })
        {
            var expected = text == "EDIT" || TextEligibility.HasHan(text) ? TextAction.Review : TextAction.Translate;
            Check(TextEligibility.Decide(text).Action == expected, "script-aware decision " + text);
        }
        foreach (var text in new[] { "http://example.invalid", "WeaponStand_Stash_2", "0123456789abcdef01234567",
                     "token=example-123456", "C:\\config\\prefs.cfg", "{0}%" })
            Check(TextEligibility.Decide(text).Action == TextAction.Exclude, "skip non-display data " + text);
        Check(TextEligibility.IsDynamic("Ping: 65 ms") && !TextEligibility.IsDynamic("Enable 3D lighting"),
            "dynamic readings do not suppress stable numeric labels");
        Check(TextEligibility.Decide("温度", chinese: false).Automatic, "non-Chinese target may translate Chinese");
        var snap = new LocalizationSnapshot { Guid = "decision.fixture", PluginName = "中文插件" };
        snap.Settings.Add(new SettingSnapshot { StorageKey = "abc", Category = "按 F12 打开",
            DispName = "Enable lighting", Description = "选项 Enable lighting" });
        snap.EnumValues.Add(new EnumValueSnapshot { TypeName = "UnityEngine.KeyCode", MemberName = "Backspace" });
        var selected = new HashSet<string> { snap.Guid };
        var plan = TranslationBatchPlan.Create(new[] { snap }, selected, TranslationScope.All, true, "", true, false);
        Check(plan.TotalItems == 2 && plan.Targets.Single().Items.Any(row => row.Source == "选项 Enable lighting"),
            "only AI may decide mixed text, never native Chinese or keycodes");
        var machine = TranslationBatchPlan.Create(new[] { snap }, selected, TranslationScope.All, false, "", true, false);
        Check(machine.TotalItems == 1, "machine translator still skips mixed-language labels");
        var mixed = plan.Targets.Single().Items.Single(row => row.Source == "选项 Enable lighting");
        var ids = new Dictionary<string, TranslationWorkItem>{{ "t0001", mixed }};
        Check(TranslationSafety.ParsePartialResponse("{\"t0001\":\"修改灯光\"}", ids, "zh").Values.Count == 0, "AI cannot overwrite existing Chinese");
        Check(TranslationSafety.ParsePartialResponse("{\"t0001\":\"选项 启用灯光\"}", ids, "zh").Values.Count == 1, "AI may translate foreign portion");
        Check(!TextEligibility.PreservesChinese("启用 recoil", "启禁用 后坐力") &&
            TextEligibility.PreservesChinese("启用 recoil 模式", "启用后坐力模式"), "preserve contiguous Chinese phrases");
        Check(TextEligibility.Sensitive("{\"api_key\":\"example-123456\"}") &&
            TextEligibility.Sensitive("https://example.invalid/?access_token=example-123456"), "quoted and query credentials");
        var keepRecord = new JObject();
        TranslationTracking.Record(keepRecord, "AI", mixed, mixed.Source, "v10", explicitKeep: true);
        Check(TranslationTracking.CanReuse(keepRecord, mixed, mixed.Source, "v10") &&
            TranslationTracking.CanDisplay(keepRecord, "AI", mixed, mixed.Source) &&
            !TranslationTracking.CanReuse(keepRecord, mixed, mixed.Source, "v11"), "keep bound to source and profile");
        var inventory = JsoncLocalization.GetInventory(snap);
        Check(inventory.Protected == 3 && inventory.Total == 2, "inventory reconciles dispositions");
        JsoncLocalization.SaveLayer(snap.Guid, TranslationLayer.AI, new[] { mixed },
            new Dictionary<string, string> { [mixed.Id] = mixed.Source }, "keep-test");
        var saved = JsoncLocalization.GetInventory(snap);
        Check(saved.Kept == 1 && saved.ValidIds.Contains(mixed.Id) &&
            JsoncLocalization.PendingAiItems(new[] { mixed }, "keep-test", false).Count == 0,
            "persisted AI keep not rebilled on a subsequent job");
        var item = snap.CreateWorkItems().Single(x => x.Kind == "Plugin");
        Check(!TranslationTracking.CanDisplay(null, "Legacy", item, "错误覆盖"), "untracked legacy override blocked");
        var doc = new JObject();
        TranslationTracking.Record(doc, "Manual", item, "本人修订", "");
        Check(TranslationTracking.CanDisplay(doc, "Manual", item, "本人修订"), "source-bound manual revision allowed");
        item.Source = "作者新版中文";
        Check(!TranslationTracking.CanDisplay(doc, "Manual", item, "本人修订"), "new author Chinese revokes previous revision");
        var sketch = TranslationWorkItem.ForSetting("private", "display", "DispName", "Display", "Display");
        sketch.RelatedDescription = "api_key=example-123456";
        Check(!sketch.CanRequest(), "context screened before dispatch");
    }
}
