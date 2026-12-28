using System.Diagnostics;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SimpleTranslatorCS.Tests;

[TestClass]
[DoNotParallelize]
public class SourceIndexTests
{
    private const string Item = "aabbaa1234567890aabbccdd";
    private const string Other = "bbccdd1234567890aabbccdd";
    private const string Key = Item + " Name";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "st-index-" + Guid.NewGuid().ToString("N"));
    private string Mod => Path.Combine(_root, "mods", "SimpleTranslatorCS");
    private readonly List<string> _warnings = [];
    private SourceIndexProgress _progress = new();

    [TestInitialize]
    public void Setup() => Directory.CreateDirectory(Mod);

    [TestCleanup]
    public void Cleanup()
    {
        Assert.IsTrue(TranslationWorkbench.SourceIndexCompletion.Wait(TimeSpan.FromSeconds(10)));
        Directory.Delete(_root, true);
    }

    private string Write(string relative, string text)
    {
        var path = Path.Combine(_root, "mods", relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private WorkbenchSourceIndex Scan(string[]? keys = null, string[]? excluded = null,
        bool rebuild = false, SourceScanLimits? limits = null) => WorkbenchSourceIndex.Build(
            Mod, keys ?? [Key, Other], excluded ?? [], p => _progress = p, _warnings.Add, default, rebuild, limits);

    [TestMethod]
    public void SingleLineAndIndentedJsonHaveTheSameOwnerAndStreamingCrossesBlockBoundaries()
    {
        var refs = Enumerable.Repeat($"\"{Item}\"", 32_000);
        Write("Z-owner/items.jsonc", "\uFEFF{/*" + new string('x', 65_518) +
            "*/\"_ID\": \"" + Item.ToUpperInvariant() + "\", // ignored " + Other + "\n}");
        foreach (var separator in new[] { ", ", ",\n" })
        {
            Write("A-refs/items.json", "[" + string.Join(separator, refs) + "]");
            var index = Scan(rebuild: true);
            Assert.AreEqual("Z-owner", index.GroupFor(Key));
            Assert.AreEqual("base-game", index.GroupFor(Other));
            Assert.AreEqual(0, _progress.SkippedFiles);
        }
    }

    [TestMethod]
    public void LargeSingleLineOfDistinctIdsIsFullyIndexed()
    {
        var ids = Enumerable.Range(1, 32_000).Select(i => i.ToString("x24")).ToArray();
        Write("Reference-Pack/refs.json", JsonSerializer.Serialize(ids));
        var timer = Stopwatch.StartNew();
        var index = Scan(ids);
        Console.WriteLine($"32k references, cold {timer.ElapsedMilliseconds} ms");
        foreach (var id in ids) Assert.AreEqual("Reference-Pack", index.GroupFor(id));
        Assert.AreEqual(0, _progress.SkippedFiles);
        timer.Restart();
        index = Scan(ids);
        Console.WriteLine($"32k references, cached {timer.ElapsedMilliseconds} ms");
        Assert.AreEqual(1, _progress.CachedFiles);
        Assert.AreEqual("Reference-Pack", index.GroupFor(ids[^1]));
    }

    [TestMethod]
    public void StructuralEvidenceDistinguishesKeysIdsAndEmbeddedReferences()
    {
        Write("A-refs/r.json", $$"""{"_id":"{{Other}}","items":["{{Item}}","{{Item}}"],"text":"{{Item}} Name"}""");
        Write("B-keys/k.json", $$"""{"{{Item}}":{},"{{Other}}":{} }""");
        Write("C-embedded/k.json", $$"""{"id":["{{Item}}","{{Item}}"]}""");
        var index = Scan();
        Assert.AreEqual("B-keys", index.GroupFor(Key));
        Assert.AreEqual("A-refs", index.GroupFor(Other));
        Write("Z-escaped/owner.json", "{\"\\u0069d\":\"\\u0061" + Item[1..] + "\"}");
        Assert.AreEqual("Z-escaped", Scan().GroupFor(Key));
    }

    [TestMethod]
    public void BrokenOversizedAndTimedOutFilesNeverLeavePartialEvidence()
    {
        Write("A-broken/invalid.json", "{\"_id\":\"" + Item + "\",");
        Write("B-large/file.json", "[\"" + Item + "\",\"" + new string('x', 800) + "\"]");
        Write("C-large-token/file.json", "[\"" + Item + "\",\"" + new string('q', 220) + "\"]");
        Write("D-good/ok.json", "[\"" + Item + "\"]");
        var index = Scan(limits: new(MaxBytes: 400, MaxBuffer: 128));
        Assert.AreEqual("D-good", index.GroupFor(Key));
        Assert.AreEqual(3, _progress.SkippedFiles);
        Assert.IsTrue(_warnings.Any(s => s.Contains("A-broken/invalid.json")));
        Assert.IsTrue(_warnings.All(s => !s.Contains(_root)));
        index = Scan(rebuild: true, limits: new(Milliseconds: 0));
        Assert.AreEqual("base-game", index.GroupFor(Key));
        Assert.AreEqual(4, _progress.SkippedFiles);
        Assert.IsTrue(_warnings.Any(s => s.Contains("时间预算")));
        Assert.AreEqual(0, Directory.GetFiles(Mod, "*.tmp", SearchOption.AllDirectories).Length);
    }

    [TestMethod]
    public void CacheTracksChangedAddedDeletedFilesCandidateSetAndExplicitRebuild()
    {
        var owner = Write("Owner/owner.json", "{\"id\":\"" + Item + "\"}");
        Write("Refs/refs.json", $"[\"{Item}\",\"{Other}\"]");
        Assert.AreEqual("Owner", Scan([Item]).GroupFor(Item));
        Assert.AreEqual(0, _progress.CachedFiles);
        Assert.AreEqual("Owner", Scan([Item]).GroupFor(Item));
        Assert.AreEqual(2, _progress.CachedFiles);
        Assert.AreEqual("Refs", Scan().GroupFor(Other));
        Assert.AreEqual(0, _progress.CachedFiles);
        var previousTime = File.GetLastWriteTimeUtc(owner);
        Write("Owner/owner.json", "{\"id\":\"" + Other + "\"}");
        File.SetLastWriteTimeUtc(owner, previousTime.AddMinutes(1));
        Write("NewMod/new.json", "{}");
        Assert.AreEqual("Owner", Scan().GroupFor(Other));
        Assert.AreEqual(1, _progress.CachedFiles);
        File.Delete(owner);
        Assert.AreEqual("Refs", Scan().GroupFor(Other));
        Assert.AreEqual(2, _progress.CachedFiles);
        Scan(rebuild: true);
        Assert.AreEqual(0, _progress.CachedFiles);
        File.WriteAllText(SourceIndexCache.PathFor(Mod), "{broken");
        Assert.AreEqual("Refs", Scan().GroupFor(Item));
        Assert.AreEqual(0, _progress.CachedFiles);
        Assert.IsTrue(_warnings.Any(s => s.Contains("缓存读取失败")));
    }

    [TestMethod]
    public void ExclusionsApplyToExactSiblingFoldersAndInvalidateCachedOwnership()
    {
        Write("SimpleTranslatorCS/config.jsonc", """
            {"sourceIndexExcludedMods":[" Example ", "example", 5, "../A", "*", ""]}
            """);
        var excluded = ModConfig.Load(Mod, null).SourceIndexExcludedMods;
        CollectionAssert.AreEqual(new[] { "Example" }, excluded);
        Write("Example/definition.json", "{\"id\":\"" + Item + "\"}");
        Write("Example-Two/refs.jsonc", $"[\"{Item}\",]");
        Write("Example-Two/Cache/bad.json", "{");
        Write("Example-Two/a/logs/bad.json", "{");
        Assert.AreEqual("Example", Scan().GroupFor(Key));
        Assert.AreEqual("Example-Two", Scan(excluded: excluded).GroupFor(Key));
        Assert.AreEqual(1, _progress.TotalFiles);
        Assert.AreEqual(1, _progress.CachedFiles);
        Assert.AreEqual(0, _progress.SkippedFiles);
        Assert.AreEqual("Example", Scan().GroupFor(Key));
        Assert.AreEqual(1, _progress.CachedFiles);
    }

    [TestMethod]
    public void ColdIndexDoesNotHoldWorkbenchLockOrAllowMisfiledWrites()
    {
        using var started = new ManualResetEventSlim();
        using var resume = new ManualResetEventSlim();
        Write("A/broken.json", "{");
        Write("Owners/good.json", $"[\"{Item}\"]");
        try
        {
            TranslationWorkbench.Initialize(Mod, new Dictionary<string,string> { [Key] = "Example" },
                new Dictionary<string,string>(), [Item], [], adminKey: "admin",
                sourceIndexWarning: _ => { started.Set(); resume.Wait(TimeSpan.FromSeconds(10)); });
            Assert.IsTrue(started.Wait(TimeSpan.FromSeconds(5)));
            var work = TranslationWorkbench.SourceIndexCompletion;
            Assert.IsFalse(work.IsCompleted);
            var access = Json(TranslationWorkbench.AccessJson(new() { AdminKey = "admin" }));
            Assert.AreEqual("building", access.GetProperty("sourceIndex").GetProperty("state").GetString());
            Assert.IsTrue(Json(TranslationWorkbench.LiveJson(new())).GetProperty("ok").GetBoolean());
            Assert.IsTrue(Json(TranslationWorkbench.PullJson(new() { AdminKey = "admin" }, "user")).GetProperty("ok").GetBoolean());
            Assert.IsTrue(Json(TranslationWorkbench.BuildCatalogJson(new())).GetProperty("unauthorized").GetBoolean());
            foreach (var response in new[]
            {
                TranslationWorkbench.BuildCatalogJson(),
                TranslationWorkbench.SaveBatchJson(new() { Mode = "ai", AdminKey = "admin" }),
                TranslationWorkbench.ReviewJson(new WorkbenchReviewQuery { Page = 1, AdminKey = "admin" }),
                TranslationWorkbench.ReviewSaveJson(new() { AdminKey = "admin" }),
                WorkbenchContributions.CatalogJson("user", admin: true)
            })
            {
                var error = Json(response);
                Assert.IsFalse(error.GetProperty("ok").GetBoolean());
                Assert.IsTrue(error.GetProperty("indexPending").GetBoolean());
                Assert.IsFalse(error.TryGetProperty("revision", out _));
            }
            Assert.AreSame(work, TranslationWorkbench.SourceIndexCompletion);
            Assert.IsFalse(File.Exists(Path.Combine(Mod, "translations/ch/原版游戏_API.jsonc")));
            Assert.IsFalse(work.IsCompleted);
        }
        finally { resume.Set(); }
        Assert.IsTrue(TranslationWorkbench.SourceIndexCompletion.Wait(TimeSpan.FromSeconds(10)));
        var catalog = Json(TranslationWorkbench.BuildCatalogJson());
        Assert.AreEqual("Owners", catalog.GetProperty("entries")[0].GetProperty("sourceGroup").GetString());
        Assert.AreEqual(1, catalog.GetProperty("sourceIndex").GetProperty("skippedFiles").GetInt32());
    }

    [TestMethod]
    public void SupersededWorkerCannotReplaceAnotherInstall()
    {
        using var started = new ManualResetEventSlim();
        using var resume = new ManualResetEventSlim();
        Write("A/broken.json", "{");
        Write("Owner/good.json", $"[\"{Item}\"]");
        var english = new Dictionary<string, string> { [Key] = "Example" };
        TranslationWorkbench.Initialize(Mod, english, new Dictionary<string, string>(), [Item], [],
            sourceIndexWarning: _ => { started.Set(); resume.Wait(TimeSpan.FromSeconds(10)); });
        var old = TranslationWorkbench.SourceIndexCompletion;
        try
        {
            Assert.IsTrue(started.Wait(TimeSpan.FromSeconds(5)));
            TranslationWorkbench.Initialize(_root, english, new Dictionary<string, string>(), [Item], []);
        }
        finally { resume.Set(); }
        Assert.IsTrue(old.Wait(TimeSpan.FromSeconds(10)));
        Assert.AreEqual("base-game", TranslationWorkbench.JobCatalog().Entries.Single().SourceGroup);
        Assert.IsFalse(File.Exists(SourceIndexCache.PathFor(Mod)));
    }

    [TestMethod]
    public void LargeSingleLineReferenceTableUsesBoundedChunks()
    {
        var block = string.Join(',', Enumerable.Range(1, 8000).Select(n => "\"" + n.ToString("x24") + "\""));
        var path = Write("LargeTable/items.json", "[" + string.Join(',', Enumerable.Repeat(block, 40)) + "]");
        var ids = Enumerable.Range(1, 8000).Select(n => n.ToString("x24")).ToArray();
        var clock = Stopwatch.StartNew();
        var index = Scan(ids);
        Console.WriteLine($"{new FileInfo(path).Length} bytes / 320000 references / cold {clock.ElapsedMilliseconds} ms");
        Assert.AreEqual(0, _progress.SkippedFiles);
        Assert.AreEqual("LargeTable", index.GroupFor(ids[^1]));
        clock.Restart();
        Assert.AreEqual("LargeTable", Scan(ids).GroupFor(ids[0]));
        Console.WriteLine($"cached {clock.ElapsedMilliseconds} ms");
        Assert.AreEqual(1, _progress.CachedFiles);
    }

    [TestMethod]
    public void CacheWriteFailureDoesNotPreventPublication()
    {
        Write("Owner/def.json", "{\"id\":\"" + Item + "\"}");
        File.WriteAllText(Path.Combine(Mod, "cache"), "blocks the directory");
        Assert.AreEqual("Owner", Scan().GroupFor(Key));
        Assert.IsTrue(_warnings.Any(s => s.Contains("缓存写入失败")));
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [TestMethod]
    public void AutomaticRefreshServesLastCompleteSnapshotAndCoalescesRequests()
    {
        var clock = new Clock();
        var sync = new object();
        using var started = new ManualResetEventSlim();
        using var resume = new ManualResetEventSlim();
        Write("Ref/refs.json", $"[\"{Item}\"]");
        var session = new SourceIndexSession(sync, Mod, new LocaleDomainIndex([Item]), [],
            message => { if (message.Contains("bad.json")) { started.Set(); resume.Wait(TimeSpan.FromSeconds(10)); } }, clock);
        Task first;
        lock (sync) first = session.Refresh();
        Assert.IsTrue(first.Wait(TimeSpan.FromSeconds(10)));
        Write("Owner/def.json", "{\"_id\":\"" + Item + "\"}");
        Write("Owner/bad.json", "{");
        Task next;
        lock (sync)
        {
            clock.Now = clock.Now.AddSeconds(29);
            Assert.AreSame(first, session.Refresh());
            clock.Now = clock.Now.AddSeconds(1);
            next = session.Refresh();
        }
        try
        {
            Assert.IsTrue(started.Wait(TimeSpan.FromSeconds(5)));
            lock (sync)
            {
                Assert.IsTrue(session.Ready);
                Assert.AreEqual("refreshing", session.Status.State);
                Assert.AreSame(next, session.Refresh());
                Assert.AreEqual("Ref", session.Current.GroupFor(Key));
            }
        }
        finally { resume.Set(); }
        Assert.IsTrue(next.Wait(TimeSpan.FromSeconds(10)));
        Assert.AreEqual("Owner", session.Current.GroupFor(Key));
        Assert.AreEqual(1, session.Status.CachedFiles);
        Assert.AreEqual("ready", session.Status.State);
    }

    [TestMethod]
    public async Task ManualReloadCanReturnBeforeIndexAndRejectsOldRevisionAfterSwap()
    {
        using var started = new ManualResetEventSlim();
        using var resume = new ManualResetEventSlim();
        Write("Refs/refs.json", $"[\"{Item}\"]");
        TranslationWorkbench.Initialize(Mod, new Dictionary<string,string> { [Key] = "Example" },
            new Dictionary<string,string>(), [Item], [], adminKey: "admin",
            sourceIndexWarning: message => { if (message.Contains("bad.json")) { started.Set(); resume.Wait(TimeSpan.FromSeconds(10)); } });
        await TranslationWorkbench.SourceIndexCompletion.WaitAsync(TimeSpan.FromSeconds(10));
        var request = new WorkbenchSaveRequest { AdminKey = "admin", Mode = "manual",
            Revision = TranslationWorkbench.JobCatalog().Revision,
            Entries = [new() { Id = Key, Source = "Example", Translation = "示例" }] };
        Write("Owner/def.json", "{\"_id\":\"" + Item + "\"}");
        Write("Owner/bad.json", "{");
        Task<WorkbenchCatalog> waiting;
        try
        {
            var response = Json(TranslationWorkbench.ReloadJson(new() { AdminKey = "admin" }));
            Assert.IsTrue(started.Wait(TimeSpan.FromSeconds(5)));
            Assert.IsTrue(response.GetProperty("ok").GetBoolean());
            Assert.AreEqual(JsonValueKind.Null, response.GetProperty("catalog").ValueKind);
            Assert.IsFalse(response.GetProperty("sourceIndex").GetProperty("ready").GetBoolean());
            Assert.IsTrue(Json(TranslationWorkbench.SaveBatchJson(request)).GetProperty("indexPending").GetBoolean());
            waiting = TranslationWorkbench.ReadyJobCatalogAsync(default);
            Assert.IsFalse(waiting.IsCompleted);
        }
        finally { resume.Set(); }
        var updated = await waiting.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual("Owner", updated.Entries.Single().SourceGroup);
        Assert.IsTrue(Json(TranslationWorkbench.SaveBatchJson(request)).GetProperty("conflict").GetBoolean());
        request.Revision = updated.Revision;
        Assert.AreEqual("Owner_Manual.jsonc", Json(TranslationWorkbench.SaveBatchJson(request)).GetProperty("activeFile").GetString());
    }

    private static JsonElement Json(string text) => JsonSerializer.Deserialize<JsonElement>(text);
}
