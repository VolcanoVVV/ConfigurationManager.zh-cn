using System;
using System.Linq;
using System.Threading.Tasks;
using ConfigurationManagerZhCn;
using Newtonsoft.Json.Linq;
using Client = ConfigurationManagerZhCn.ServerWorkbenchClient;

internal static partial class Program
{
    private static Func<string, JObject, Task<string>> _indexResponder;

    private static void CheckSourceIndexWorkflow(ServerTranslationCapabilities capabilities)
    {
        IndexStatusCases.Run();
        PermissionRoutes.Clear();
        var phase = "building";
        var revision = "a";
        bool rejectCatalog = false, conflict = false, submitted = false;
        TaskCompletionSource<string> delayed = null, slowCatalog = null;
        int Count(string route) => PermissionRoutes.Count(r => r == route);
        Task Tick() => Client.CheckIndexAsync(DateTime.UtcNow.AddSeconds(4), false);
        void Poll() => Tick().GetAwaiter().GetResult();
        ServerWorkbenchSnapshot Read() => Client.RefreshAsync().GetAwaiter().GetResult();
        JObject Status() => new JObject
        {
            ["state"] = phase, ["ready"] = phase == "ready" || phase == "refreshing",
            ["processedFiles"] = 37, ["totalFiles"] = 120, ["retryAfterSeconds"] = phase == "failed" ? 30 : 2
        };
        JObject Access(bool admin) => new JObject { ["ok"] = true, ["isAdmin"] = admin, ["sourceIndex"] = Status() };
        Task<string> Reply(JObject value) => Task.FromResult(value.ToString());
        _indexResponder = (route, body) =>
        {
            if (route == Client.AccessRoute)
                return delayed?.Task ?? Reply(Access((string)body["adminKey"] == "secret"));
            if (route == Client.CatalogRoute && slowCatalog != null) return slowCatalog.Task;
            if (route == Client.ReloadRoute)
                return Reply(new JObject { ["ok"] = true, ["catalog"] = null, ["sourceIndex"] = Status(),
                    ["applied"] = 1, ["locale"] = "ch", ["values"] = new JObject { ["indexed"] = "已重载" },
                    ["removedKeys"] = new JArray("pulled"), ["restartRequired"] = true });
            if (route == Client.SaveRoute && conflict)
                return Reply(new JObject { ["ok"] = false, ["conflict"] = true, ["error"] = "原文已变化" });
            if (route == Client.JobStartRoute || route == Client.SaveRoute || route == Client.ReviewSaveRoute || rejectCatalog)
                return Reply(new JObject { ["ok"] = false, ["indexPending"] = phase == "building",
                    ["sourceIndex"] = Status(), ["error"] = "索引不可用" });
            if (route == Client.ReviewRoute)
                return Reply(new JObject { ["ok"] = true, ["sourceIndex"] = Status(), ["entries"] = new JArray() });
            var catalog = new JObject { ["revision"] = revision, ["sourceIndex"] = Status(),
                ["entries"] = new JArray(new JObject { ["id"] = "q", ["english"] = "Name", ["origin"] = "mod", ["sourceGroup"] = "Q" }) };
            if (route == Client.ContributionCatalogRoute)
            {
                catalog["ok"] = true;
                if (submitted) catalog["entries"] = new JArray();
            }
            else if (route != Client.CatalogRoute) throw new Exception("Unexpected index test route " + route);
            return Reply(catalog);
        };
        try
        {
            Client.Reset();
            Check(Read().Revision == "a" && !Client.SourceBlocked, "old server ignores an unadvertised sourceIndex");
            Client.Reset();
            capabilities.Features.UnionWith(new[] { SourceIndexStatus.Feature, "job-request-id", "review-catalog" });
            PermissionRoutes.Clear();
            Check(Read() == null && Client.SourceBlocked && Client.IsAdmin && Client.Error == null &&
                Client.IndexMessage.Contains("37/120"), "admin remains verified while building");
            Client.CheckIndexAsync(DateTime.UtcNow, false).GetAwaiter().GetResult();
            Check(PermissionRoutes.Count == 1, "no immediate retry or catalog request");
            delayed = new TaskCompletionSource<string>();
            var first = Tick();
            Poll();
            Check(!first.IsCompleted && Count(Client.AccessRoute) == 2, "overlapping frames share one check");
            phase = "ready";
            delayed.SetResult(Access(true).ToString());
            first.GetAwaiter().GetResult();
            delayed = null;
            Poll();
            Check(Client.Snapshot?.Revision == "a" && Count(Client.CatalogRoute) == 1, "one bare admin catalog when ready");
            var pack = new TranslationExchange { Revision = "a" };
            pack.Server.Add(Client.Snapshot.Entries.Single());
            phase = "refreshing";
            Client.GetReviewAsync().GetAwaiter().GetResult();
            Check(!Client.SourceBlocked && Client.Snapshot.Revision == "a", "review can start a usable background refresh");
            phase = "ready";
            revision = "b";
            Poll();
            Poll();
            Check(Client.Snapshot.Revision == "b" && Count(Client.CatalogRoute) == 2, "refresh loads one updated revision");
            Check(pack.MatchesCatalog(Client.Snapshot, new[] { "q" }) && !pack.MatchesCatalog(Client.Snapshot, new[] { "gone" }),
                "only eligible entries can be confirmed");
            pack.Server[0].English = "Old";
            Check(!pack.MatchesCatalog(Client.Snapshot, new[] { "q" }), "changed English blocks draft reuse");
            phase = "building";
            var message = Client.ReloadAsync().GetAwaiter().GetResult();
            Check(message.Contains("需重启") && EFT.LocalizationManager._instance._locales["ch"]["indexed"] == "已重载" &&
                !EFT.LocalizationManager._instance._locales["ch"].ContainsKey("pulled") &&
                Client.Snapshot.Revision == "b" && Client.SourceBlocked, "reload applies values and removals before waiting");
            Reject(() => Client.StartJobAsync("ai", "b", new[] { "Q" }, false, "", "").GetAwaiter().GetResult(), "blocked work");
            Check(Count(Client.JobStartRoute) == 0 && Count(Client.CatalogRoute) == 2, "no billing or premature catalog");
            phase = "ready";
            Poll();
            Poll();
            Check(Count(Client.ReloadRoute) == 1 && Count(Client.CatalogRoute) == 3 && !Client.SourceBlocked, "reload is never repeated");
            rejectCatalog = true;
            // Let access succeed, then race a forced rebuild at the catalog route.
            delayed = new TaskCompletionSource<string>();
            phase = "ready";
            delayed.SetResult(Access(true).ToString());
            phase = "building";
            Check(Read() == null && Client.SourceBlocked && Client.IsAdmin && Client.Error == null, "catalog business error starts a wait");
            rejectCatalog = false;
            delayed = null;
            phase = "failed";
            Poll();
            Check(Client.SourceBlocked && Client.IndexMessage.Contains("失败") && Client.AdminKey == "secret", "failed scan keeps key and draft");
            phase = "ready";
            Read();
            phase = "building";
            Reject(() => Client.StartJobAsync("ai", "b", new[] { "Q" }, false, "", "").GetAwaiter().GetResult(), "race at paid route");
            phase = "ready";
            Poll();
            Check(Count(Client.JobStartRoute) == 1 && Client.HasJobId && !Client.SourceBlocked, "waiting preserves request ID and never repeats a job");
            conflict = true;
            Reject(() => Client.SaveBatchAsync("ai", "b", "", Client.Snapshot.Entries,
                new System.Collections.Generic.Dictionary<string, string> { ["q"] = "任务" }).GetAwaiter().GetResult(), "save conflict");
            Poll();
            Check(Count(Client.SaveRoute) == 1 && Client.SourceBlocked && Client.IsAdmin, "conflict requires manual verification");
            slowCatalog = new TaskCompletionSource<string>();
            using (Client.BeginOperation())
            {
                var committed = Client.WithFollowupAsync("已保存。", Client.RefreshAsync);
                Check(Client.Refreshing && !committed.IsCompleted, "read is in flight after confirmed write");
                Client.CloseIndexPanel();
                var late = slowCatalog;
                slowCatalog = null;
                revision = "new";
                Check(Read().Revision == "new", "reopened panel can read immediately");
                late.TrySetResult(new JObject { ["revision"] = "old", ["entries"] = new JArray() }.ToString());
                Check(committed.GetAwaiter().GetResult().StartsWith("已保存。") && Client.Snapshot.Revision == "new",
                    "late catalog cannot replace the reopened view or discard the write receipt");
                Client.CheckOperation();
            }
            revision = "b";
            Client.AdminKey = "";
            phase = "building";
            Check(Read() == null && Client.FikaPlayer && !Client.IsAdmin, "Fika player recognizes access progress");
            phase = "ready";
            Poll();
            Check(Count(Client.ContributionCatalogRoute) == 1 && Client.Snapshot.Revision == "b" && !Client.IsAdmin, "filtered player catalog only");
            var draft = new TranslationExchange { Revision = "b", PlayerOnly = true, Generation = ServerTranslationFeature.Generation };
            draft.Server.Add(Client.Snapshot.Entries.Single());
            submitted = true;
            Check(Read().Entries.Count == 0 && Client.Snapshot.Revision == draft.Revision, "player filtering can change independently");
            var previous = PermissionRoutes.Count;
            Reject(() => Client.SubmitManualAsync(draft, new System.Collections.Generic.Dictionary<string, string>
                { ["q"] = "任务" }, false).GetAwaiter().GetResult(), "already submitted");
            Check(previous == PermissionRoutes.Count && draft.Server.Count == 1, "removed candidate is preserved but never sent");
            phase = "building";
            Read();
            delayed = new TaskCompletionSource<string>();
            var switched = Tick();
            var bound = typeof(ServerTranslationFeature).GetField("_boundConnection",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            var oldConnection = bound.GetValue(null);
            try
            {
                bound.SetValue(null, "[\"https://another-server\",\"other-session\"]");
                phase = "ready";
                delayed.SetResult(Access(true).ToString());
                switched.GetAwaiter().GetResult();
                Check(Client.SourceBlocked && !Client.IsAdmin, "late access from an old server cannot unlock the new session");
            }
            finally { bound.SetValue(null, oldConnection); delayed = null; }
            foreach (var cancel in new Action[] { Client.CloseIndexPanel, () => Client.AdminKey = "secret", Client.Reset })
            {
                phase = "building";
                Read();
                delayed = new TaskCompletionSource<string>();
                var check = Tick();
                var requests = PermissionRoutes.Count;
                cancel();
                phase = "ready";
                delayed.TrySetResult(Access(true).ToString());
                check.GetAwaiter().GetResult();
                delayed = null;
                Check(PermissionRoutes.Count == requests && !Client.IsAdmin, "late response ignored on close, key change or reset");
            }
        }
        finally
        {
            _indexResponder = null;
            capabilities.Features.ExceptWith(new[] { SourceIndexStatus.Feature, "job-request-id", "review-catalog" });
            Client.Reset();
        }
    }
}
