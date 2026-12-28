using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TranslationFoundation;

namespace SimpleTranslatorCS.Tests;

[TestClass]
[DoNotParallelize]
public sealed class ScopedLocaleTests
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "scoped-" + Guid.NewGuid().ToString("N"));

    [TestInitialize]
    public void Create() => Directory.CreateDirectory(root);

    [TestCleanup]
    public void Cleanup() => Directory.Delete(root, true);

    private static Dictionary<string, Dictionary<string, string>> Table(string text, string ch = "") =>
        new() { ["en"] = new() { ["same"] = text }, ["ch"] = new() { ["same"] = ch } };

    private static void Add(ScopedLocales data, string owner, string domain, Dictionary<string, Dictionary<string, string>> table)
    {
        data.Add(domain, owner, () => table, replacement => table["ch"] = replacement["ch"]);
    }

    private async Task<WorkbenchCatalog> Open(ScopedLocales scoped, Dictionary<string, string>? global = null)
    {
        var empty = new Dictionary<string, string>();
        scoped.Load(root, empty, empty);
        TranslationWorkbench.Initialize(root, empty, global ?? empty, [], [], true, "admin", scoped: scoped);
        await TranslationWorkbench.SourceIndexCompletion;
        return TranslationWorkbench.JobCatalog();
    }

    private static JsonElement Save(WorkbenchCatalog catalog, WorkbenchCatalogEntry row,
        string admin = "admin", string mode = "manual") => JsonSerializer.Deserialize<JsonElement>(
        TranslationWorkbench.SaveBatchJson(new WorkbenchSaveRequest
        {
            AdminKey = admin, Revision = catalog.Revision, Mode = mode,
            Entries = [new() { Id = row.Id, Source = row.English, Translation = "查找物品" }]
        }));

    [TestMethod]
    public async Task LocalKeysAreIsolatedAndNeverPublishedAsGlobal()
    {
        var scopes = new ScopedLocales();
        var first = Table("Find the item");
        var second = Table("Find the item");
        var chat = Table("Найти предмет");
        var global = new Dictionary<string, string>();
        Add(scopes, "one", "quest", first);
        Add(scopes, "two", "quest", second);
        Add(scopes, "one", "dialogue", chat);
        var catalog = await Open(scopes, global);
        Assert.AreEqual(3, catalog.Entries.Select(r => r.Id).Distinct().Count());
        Assert.IsFalse(catalog.Entries.Any(r => r.PlayerVisible));
        var row = catalog.Entries.First(r => r.Domain == "quest");
        Assert.IsFalse(Save(catalog, row, "").GetProperty("ok").GetBoolean());
        Assert.IsFalse(File.Exists(Path.Combine(root, ScopedLocales.FileName)));
        var result = Save(catalog, row);
        Assert.IsTrue(result.GetProperty("ok").GetBoolean());
        Assert.IsTrue(result.GetProperty("restartRequired").GetBoolean());
        Assert.IsFalse(result.GetProperty("liveApplied").GetBoolean());
        Assert.AreEqual(0, global.Count);
        Assert.AreEqual("", first["ch"]["same"]);
        Assert.AreEqual(2, TranslationWorkbench.JobCatalog().Entries.Count);
        Assert.IsFalse(Save(catalog, row).GetProperty("ok").GetBoolean());
        var restarted = new ScopedLocales();
        Add(restarted, "two", "quest", second);
        Add(restarted, "one", "quest", first);
        Add(restarted, "one", "dialogue", chat);
        var reloaded = await Open(restarted);
        Assert.AreEqual(2, reloaded.Entries.Count);
        Assert.AreEqual(1, new[] { first, second }.Count(d => d["ch"]["same"] == "查找物品"));
        Assert.AreEqual("", chat["ch"]["same"]);
        Assert.IsFalse(reloaded.RestartRequired);
        Assert.AreEqual(0, global.Count);
    }

    [TestMethod]
    public async Task AuthorChangeAndDuplicateIdentityFailClosed()
    {
        var data = new ScopedLocales();
        var table = Table("Hand over items");
        Add(data, "one", "quest", table);
        Add(data, "two", "quest", Table("Another task"));
        Add(data, "two", "quest", Table("Conflict"));
        Add(data, "three", "quest", Table("English", "已翻译"));
        var catalog = await Open(data);
        Assert.AreEqual(1, data.Conflicts);
        Assert.AreEqual(1, catalog.Entries.Count);
        table["ch"]["same"] = "新中文";
        Assert.IsFalse(Save(catalog, catalog.Entries.Single()).GetProperty("ok").GetBoolean());
        table["ch"]["same"] = "";
        Assert.IsTrue(Save(catalog, catalog.Entries.Single()).GetProperty("ok").GetBoolean());
        foreach (var version in new[] { Table("Hand over items", "官方中文"), Table("Changed task") })
        {
            var before = version["ch"]["same"];
            var next = new ScopedLocales();
            Add(next, "one", "quest", version);
            await Open(next);
            Assert.AreEqual(before, version["ch"]["same"]);
        }
    }

    [TestMethod]
    public async Task MixedTextAllowsAiOnlyAndPrivateEntriesDeniedToPlayers()
    {
        var data = new ScopedLocales();
        Add(data, "one", "dialogue", Table("联系 Contact the trader"));
        var catalog = await Open(data);
        var row = catalog.Entries.Single();
        Assert.IsFalse(row.ManualOnly);
        Assert.IsTrue(row.Allows("ai"));
        Assert.IsFalse(row.Allows("machine"));
        Assert.IsFalse(Save(catalog, row, mode: "ai").GetProperty("ok").GetBoolean());
        var player = WorkbenchContributions.CatalogJson("guest");
        Assert.IsFalse(player.Contains(row.English) || player.Contains(row.Id));
        var attempted = WorkbenchContributions.QueueBatch("manual",
            [new WorkbenchSaveEntry { Id = row.Id, Source = row.English, Translation = "联系商人" }], "guest", "Guest");
        Assert.IsFalse(attempted.Contains("pending"));
        Assert.IsTrue(Save(catalog, row).GetProperty("ok").GetBoolean());
    }

    [TestMethod]
    public async Task MixedSourceRetainsChineseAndReappliesAfterReload()
    {
        var data = new ScopedLocales();
        var table = Table("联系 Contact the trader");
        Add(data, "one", "dialogue", table);
        var catalog = await Open(data);
        var row = catalog.Entries.Single();
        var request = new WorkbenchSaveRequest
        {
            AdminKey = "admin", Revision = catalog.Revision, Mode = "ai",
            Entries = [new() { Id = row.Id, Source = row.English, Translation = "联系商人" }]
        };
        Assert.IsTrue(JsonSerializer.Deserialize<JsonElement>(TranslationWorkbench.SaveBatchJson(request)).GetProperty("ok").GetBoolean());
        var fresh = new ScopedLocales();
        Add(fresh, "one", "dialogue", table);
        Assert.AreEqual(0, (await Open(fresh)).Entries.Count);
        Assert.AreEqual("联系商人", table["ch"]["same"]);
    }

    [TestMethod]
    public void NativeChineseBlocksAutomaticOverlays()
    {
        var entries = new Dictionary<string, string> { ["a"] = "机器", ["b"] = "机器", ["c"] = "机器" };
        var result = TranslationWorkbench.ProtectExisting(entries,
            new Dictionary<string, string> { ["a"] = "原生中文" }, new Dictionary<string, string> { ["b"] = "中文" });
        Assert.AreEqual("c", result.Single().Key);
    }

    [TestMethod]
    public async Task FallbackAndConflictingGlobalLanguageRequireReview()
    {
        var data = new ScopedLocales();
        Add(data, "fallback", "dialogue", new() { ["ru"] = new() { ["same"] = "Найти предмет" } });
        Add(data, "quest", "quest", Table("Look for the item"));
        var catalog = await Open(data, new() { ["same"] = "已有译文" });
        Assert.AreEqual(2, catalog.Entries.Count);
        Assert.IsTrue(catalog.Entries.All(entry => entry.ManualOnly));
        foreach (var entry in catalog.Entries)
            Assert.IsFalse(Save(catalog, entry, mode: "machine").GetProperty("ok").GetBoolean());
    }

    [TestMethod]
    public async Task MixedSaveAndCorrectionPreserveBothStorageBoundaries()
    {
        var data = new ScopedLocales();
        var dialog = Table("Hand the item over");
        Add(data, "dialog", "dialogue", dialog);
        var english = new Dictionary<string, string> { ["item Name"] = "Test item" };
        var global = new Dictionary<string, string>();
        data.Load(root, global, english);
        TranslationWorkbench.Initialize(root, english, global, ["item"], [], adminKey: "admin", scoped: data);
        await TranslationWorkbench.SourceIndexCompletion;
        var catalog = TranslationWorkbench.JobCatalog();
        var local = catalog.Entries.Single(row => row.Domain == "dialogue");
        var saved = JsonSerializer.Deserialize<JsonElement>(TranslationWorkbench.SaveBatchJson(new()
        {
            Mode = "ai", Revision = catalog.Revision, AdminKey = "admin",
            Entries = [new() { Id = "item Name", Source = "Test item", Translation = "测试物品" },
                       new() { Id = local.Id, Source = local.English, Translation = "交付物品" }]
        }));
        Assert.IsTrue(saved.GetProperty("ok").GetBoolean());
        Assert.IsTrue(saved.GetProperty("restartRequired").GetBoolean());
        Assert.AreEqual(1, global.Count);
        Assert.AreEqual("测试物品", global["item Name"]);
        var review = new WorkbenchReviewRequest { Mode = "ai", Id = local.Id, Source = local.English, AdminKey = "admin",
            ExpectedTranslation = "过期版本", Translation = "移交该物品" };
        Assert.IsFalse(JsonSerializer.Deserialize<JsonElement>(TranslationWorkbench.ReviewSaveJson(review)).GetProperty("ok").GetBoolean());
        review.ExpectedTranslation = "交付物品";
        Assert.IsTrue(JsonSerializer.Deserialize<JsonElement>(TranslationWorkbench.ReviewSaveJson(review)).GetProperty("ok").GetBoolean());
        Assert.AreEqual("", dialog["ch"]["same"]);
        var restart = new ScopedLocales();
        Add(restart, "dialog", "dialogue", dialog);
        await Open(restart);
        Assert.AreEqual("移交该物品", dialog["ch"]["same"]);
    }

    [TestMethod]
    public void OptionalGameDataAudit()
    {
        var db = Environment.GetEnvironmentVariable("CM_AUDIT_DATABASE");
        if (string.IsNullOrEmpty(db)) return;
        var data = new ScopedLocales();
        using var document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(db, "templates", "quests.json")));
        foreach (var quest in document.RootElement.EnumerateObject())
        {
            if (!quest.Value.TryGetProperty("localization", out var loc) || loc.ValueKind != JsonValueKind.Object) continue;
            Add(data, quest.Name, "quest", loc.Deserialize<Dictionary<string, Dictionary<string, string>>>()!);
        }
        using var dialogue = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(db, "templates", "dialogue.json")));
        foreach (var element in dialogue.RootElement.GetProperty("elements").EnumerateArray())
        {
            if (!element.TryGetProperty("localization", out var loc) || loc.ValueKind != JsonValueKind.Object) continue;
            Add(data, element.GetProperty("Id").ToString(), "dialogue", loc.Deserialize<Dictionary<string, Dictionary<string, string>>>()!);
        }
        var global = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllBytes(Path.Combine(db, "locales", "global", "ch.json")))!;
        var byDomain = data.Slots.GroupBy(p => p.Value.Domain);
        foreach (var group in byDomain)
        {
            var candidates = group.Where(p => ScopedLocales.Missing(p.Value.Source(), p.Value.Target())).ToList();
            var decisions = candidates.Where(p => !ScopedLocales.RequiresReview(p.Value, p.Value.Source(), global))
                .Select(p => TextEligibility.Decide(p.Value.Source(), p.Value.Field)).ToArray();
            Console.WriteLine($"{group.Key} total={group.Count()} missing-or-same={candidates.Count} automatic={decisions.Count(d => d.Automatic)} aiCandidates={decisions.Count(d => d.Allows(true))}");
        }
        Assert.IsTrue(data.Count > 0);
    }
}
