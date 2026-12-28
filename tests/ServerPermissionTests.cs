using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using ConfigurationManagerZhCn;
using Newtonsoft.Json.Linq;

internal static partial class Program
{
    private static readonly List<string> PermissionRoutes = new List<string>();
    private static bool _fixtureRateLimit;
    private static bool _fixtureRestartRequired;
    private static bool _fixturePullUsedAdminKey;

    private static void CheckServerPermissionWorkflow()
    {
        MainThreadDispatcher.Initialize();
        var feature = typeof(ServerTranslationFeature);
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
        var capabilities = new ServerTranslationCapabilities { WriteAuthRequired = true, PullCooldownSeconds = 180 };
        capabilities.Features.UnionWith(new[] { "admin-access", "pull-sync", "catalog" });
        feature.GetField("_initialized", flags).SetValue(null, true);
        feature.GetField("_capabilities", flags).SetValue(null, capabilities);
        feature.GetField("_postJsonAsync", flags).SetValue(null, typeof(Program).GetMethod("PermissionPost", flags));
        ServerWorkbenchClient.Reset();
        ServerWorkbenchClient.AdminKey = "";
        Check(ServerWorkbenchClient.AdminValidationState == "empty", "empty administrator key has player status");
        PermissionRoutes.Clear();
        try
        {
            Check(ServerWorkbenchClient.RefreshAsync().GetAwaiter().GetResult() == null && !ServerWorkbenchClient.IsAdmin,
                "ordinary player refresh remains outside administrator mode");
            Check(PermissionRoutes.Count == 1 && PermissionRoutes[0] == ServerWorkbenchClient.AccessRoute,
                "capability/access refresh does not automatically pull text or request administrator catalog");
            ServerWorkbenchClient.PullAsync().GetAwaiter().GetResult();
            Check(EFT.LocalizationManager._instance._locales["ch"]["pulled"] == "已同步"
                && ServerWorkbenchClient.PullRemainingSeconds > 0, "manual player pull applies text and starts the UI countdown");
            _fixtureRateLimit = true;
            Reject(() => ServerWorkbenchClient.PullAsync().GetAwaiter().GetResult(), "server cooldown rejection is surfaced");
            Check(ServerWorkbenchClient.PullRemainingSeconds >= 16 && ServerWorkbenchClient.PullRemainingSeconds <= 17,
                "server retryAfter replaces the client countdown");
            _fixtureRateLimit = false;
            ServerWorkbenchClient.AdminKey = "secret";
            Check(!ServerWorkbenchClient.IsAdmin, "entering a key alone does not grant administrator UI privileges");
            Check(ServerWorkbenchClient.AdminValidationState == "unverified", "typed key remains yellow until server verification");
            var paidCount = PermissionRoutes.Count;
            Reject(() => ServerWorkbenchClient.StartJobAsync("ai", "test-revision", new string[0], true, "fixture-key", "").GetAwaiter().GetResult(),
                "unverified administrator key blocks a paid test");
            Check(PermissionRoutes.Count == paidCount, "unverified key is rejected before any paid route or API credential is sent");
            _fixtureRestartRequired = true;
            var update = ServerWorkbenchClient.PullAsync().GetAwaiter().GetResult();
            Check(!_fixturePullUsedAdminKey && PermissionRoutes.Count == paidCount + 1 &&
                PermissionRoutes[paidCount] == ServerWorkbenchClient.PullRoute && update.Contains("需重启"),
                "read-only update sends no unverified secret, never reloads files, and reports restart requirements");
            _fixtureRestartRequired = false;
            var catalog = ServerWorkbenchClient.RefreshAsync().GetAwaiter().GetResult();
            Check(ServerWorkbenchClient.IsAdmin && catalog != null && catalog.Revision == "test-revision"
                && PermissionRoutes[PermissionRoutes.Count - 1] == ServerWorkbenchClient.CatalogRoute,
                "verified administrator fetches authenticated catalog");
            Check(ServerWorkbenchClient.PullRemainingSeconds == 0, "administrator UI bypasses player cooldown");
            Check(ServerWorkbenchClient.AdminValidationState == "verified", "server-confirmed administrator key has green status");
            var reloadCount = PermissionRoutes.Count;
            ServerWorkbenchClient.ReloadAsync().GetAwaiter().GetResult();
            Check(PermissionRoutes.Count == reloadCount + 1 && PermissionRoutes[reloadCount] == ServerWorkbenchClient.ReloadRoute &&
                ServerWorkbenchClient.Snapshot?.Revision == "after-reload",
                "administrator update uses the reload response to refresh the game and catalog in one request");
            ServerWorkbenchClient.AdminKey = "wrong";
            Check(!ServerWorkbenchClient.IsAdmin, "changing a verified key immediately exits administrator UI mode");
            Check(ServerWorkbenchClient.AdminValidationState == "unverified", "editing a verified key resets validation status");
            ServerWorkbenchClient.RefreshAsync().GetAwaiter().GetResult();
            Check(ServerWorkbenchClient.AdminValidationState == "rejected", "invalid administrator key has red status");
            paidCount = PermissionRoutes.Count;
            Reject(() => ServerWorkbenchClient.StartJobAsync("ai", "test-revision", new string[0], false, "fixture-key", "").GetAwaiter().GetResult(),
                "invalid key never falls back to a paid player contribution");
            Check(PermissionRoutes.Count == paidCount, "invalid key is rejected without a network job request");

            capabilities.FikaDetected = true;
            capabilities.Features.UnionWith(new[] { "known-profile-gateway", "contribution-review", "web-player-submit" });
            const string connection = "[\"https://fixture-server:6969\",\"fixture-session\"]";
            feature.GetField("_connectionIdentity", flags).SetValue(null, (Func<string>)(() => connection));
            feature.GetField("_boundConnection", flags).SetValue(null, connection);
            ServerWorkbenchClient.AdminKey = "";
            var lockedCount = PermissionRoutes.Count;
            Check(!ServerWorkbenchClient.CanUseWorkbench && ServerWorkbenchClient.SupportsWebContributions &&
                ServerWorkbenchClient.RefreshAsync().GetAwaiter().GetResult() == null,
                "Fika reports a supported but locked workbench without a key");
            Reject(() => ServerWorkbenchClient.PullAsync().GetAwaiter().GetResult(), "Fika blocks interactive player pull while locked");
            Reject(() => ServerWorkbenchClient.ReadWebContributionCatalogAsync().GetAwaiter().GetResult(),
                "Fika blocks the web catalog while locked");
            Check(PermissionRoutes.Count == lockedCount, "Fika never fetches the contribution catalog with an empty key");
            ServerWorkbenchClient.AdminKey = "wrong";
            Check(ServerWorkbenchClient.RefreshAsync().GetAwaiter().GetResult() == null && !ServerWorkbenchClient.CanUseWorkbench &&
                ServerWorkbenchClient.AdminValidationState == "rejected" && PermissionRoutes.Count == lockedCount + 1 &&
                PermissionRoutes[lockedCount] == ServerWorkbenchClient.AccessRoute, "Fika keeps both workbenches locked after a rejected key");
            ServerWorkbenchClient.AdminKey = "secret";
            Check(!ServerWorkbenchClient.CanUseWorkbench, "Fika does not unlock on key entry alone");
            Check(ServerWorkbenchClient.RefreshAsync().GetAwaiter().GetResult() != null && ServerWorkbenchClient.CanUseWorkbench,
                "a server-verified key unlocks both Fika workbenches");
            var publishGeneration = ServerTranslationFeature.Generation;
            var publishKeyRevision = ServerWorkbenchClient.AdminKeyRevision;
            Check(WebWorkbenchBridge.MatchesExportRole(publishKeyRevision, true) &&
                !WebWorkbenchBridge.MatchesExportRole(publishKeyRevision, false), "web export is bound to the verified role");
            Check(ServerTranslationFeature.CurrentServerAddress.Port == 6969 &&
                ServerWorkbenchClient.CanPublishFika(publishGeneration, publishKeyRevision) &&
                !ServerWorkbenchClient.CanPublishFika(publishGeneration - 1, publishKeyRevision),
                "Fika confirmation is bound to the verified server connection and key");
            var localAuthorizationCount = PermissionRoutes.Count;
            Reject(() => ServerWorkbenchClient.RefreshWithLocalCredentialsAsync().GetAwaiter().GetResult(),
                "Fika rejects automatic authorization even when an administrator is signed in");
            capabilities.FikaDetected = false;
            Reject(() => ServerWorkbenchClient.RefreshWithLocalCredentialsAsync().GetAwaiter().GetResult(),
                "a non-Fika remote server also rejects automatic local authorization");
            capabilities.FikaDetected = true;
            Check(PermissionRoutes.Count == localAuthorizationCount,
                "blocked automatic authorization never sends a request or credential");
            const string capabilitiesJson = "{\"service\":\"SimpleTranslatorCS\",\"enabled\":true,\"protocolVersion\":2,\"domains\":[\"item\"],\"features\":[\"catalog\",\"admin-access\"]";
            var loopback = new Uri("http://127.0.0.1:6969");
            foreach (var extra in new[] { "", ",\"fikaDetected\":true", ",\"fikaDetected\":null", ",\"fikaDetected\":\"false\"" })
            {
                Check(!ServerTranslationCapabilities.TryParse(capabilitiesJson + extra + "}", out var unknown) ||
                    !unknown.IsLocalSolo(loopback), "missing or ambiguous Fika status never triggers automatic local access");
            }
            Check(ServerTranslationCapabilities.TryParse(capabilitiesJson + ",\"fikaDetected\":false}", out var solo) &&
                solo.IsLocalSolo(loopback) && !solo.IsLocalSolo(new Uri("https://example.org")) &&
                !solo.IsLocalSolo(null), "solo shortcut requires explicit non-Fika status and a local address");
            var soloCatalog = new ServerWorkbenchSnapshot();
            soloCatalog.SourceGroups.Add(new ServerWorkbenchSourceGroup { Id = "one", EntryCount = 1 });
            soloCatalog.EntryCountsBySource["one"] = 1;
            soloCatalog.Entries.Add(new ServerWorkbenchEntry { Id = "one.1", SourceGroup = "one", English = "Test" });
            var picked = new[] { "one" };
            Check(TranslationPanel.CanStartSoloEditor(true, true, 0, false, soloCatalog, picked) &&
                !TranslationPanel.CanStartSoloEditor(false, true, 0, false, soloCatalog, picked) &&
                !TranslationPanel.CanStartSoloEditor(true, false, 0, false, soloCatalog, picked) &&
                !TranslationPanel.CanStartSoloEditor(true, true, 0, true, soloCatalog, picked) &&
                !TranslationPanel.CanStartSoloEditor(true, true, 1, false, soloCatalog, picked),
                "only the verified solo manual workflow skips a source selection");
            soloCatalog.SourceGroups.Add(new ServerWorkbenchSourceGroup { Id = "two", EntryCount = 2 });
            Check(!TranslationPanel.CanStartSoloEditor(true, true, 0, false, soloCatalog, picked),
                "multiple sources keep the selection step");
            var updateCount = PermissionRoutes.Count;
            ServerWorkbenchClient.PullAsync().GetAwaiter().GetResult();
            Check(_fixturePullUsedAdminKey && PermissionRoutes.Count == updateCount + 1 &&
                PermissionRoutes[updateCount] == ServerWorkbenchClient.PullRoute,
                "Fika game-only update uses the verified key and never calls the publish route");
            Check(ServerWorkbenchClient.ReadWebContributionCatalogAsync().GetAwaiter().GetResult().Revision == "test-revision" &&
                ServerWorkbenchClient.SubmitWebContributionAsync("test-revision", new JArray()).GetAwaiter().GetResult() == 1,
                "the unlocked web path still submits without passing an administrator key to the player route");
            capabilities.Features.UnionWith(new[] { "fika-workbench-policy", "contribution-receipts" });
            var draftId = Guid.NewGuid().ToString("N");
            var receipt = ServerWorkbenchClient.SubmitWebContributionAsync("test-revision", new JArray(), draftId).GetAwaiter().GetResult();
            Check((string)receipt["submissionId"] == draftId && (bool?)receipt["adminVerified"] == true,
                "the new Fika route receives the key and stable draft identifier through the game connection");
            var refreshed = false;
            var committed = ServerWorkbenchClient.WithFollowupAsync("服务端已保存。",
                () => { refreshed = true; return Task.CompletedTask; },
                () => Task.FromException<string>(new TimeoutException("同步超时"))).GetAwaiter().GetResult();
            Check(refreshed && committed.StartsWith("服务端已保存。") && committed.Contains("同步超时"),
                "a game update failure preserves the confirmed write and still refreshes the catalog");
            ServerWorkbenchClient.AdminKey = "";
            ServerWorkbenchClient.AdminKey = "secret";
            Check(!ServerWorkbenchClient.CanUseWorkbench, "re-entering a cleared key requires verification again");
            ServerWorkbenchClient.RefreshAsync().GetAwaiter().GetResult();
            Check(!ServerWorkbenchClient.CanPublishFika(publishGeneration, publishKeyRevision),
                "clearing and re-verifying the same key invalidates an earlier Fika publish confirmation");
            Check(!WebWorkbenchBridge.MatchesExportRole(publishKeyRevision, true), "old web approval cannot follow a new login");

            ServerWorkbenchClient.AdminKey = "";
            capabilities.Features.Add("fika-player-submissions");
            ServerTranslationCapabilities parsedPolicy;
            Check(ServerTranslationCapabilities.TryParse("{\"service\":\"SimpleTranslatorCS\",\"enabled\":true,\"domains\":[\"item\"],\"protocolVersion\":2,\"playerContributionsAllowed\":false}", out parsedPolicy)
                && !parsedPolicy.PlayerContributionsAllowed, "server can signal that player contributions are disabled");
            capabilities.PlayerContributionsAllowed = false;
            var readCount = PermissionRoutes.Count;
            Check(ServerWorkbenchClient.FikaReadOnly && !ServerWorkbenchClient.FikaPlayer && !ServerWorkbenchClient.CanUseWorkbench,
                "read-only Fika does not offer contribution tools");
            Reject(() => ServerWorkbenchClient.ReadWebContributionCatalogAsync().GetAwaiter().GetResult(), "read-only catalog");
            Reject(() => ServerWorkbenchClient.ReloadAsync().GetAwaiter().GetResult(), "read-only publish");
            Check(PermissionRoutes.Count == readCount, "no catalog or publish request in read-only mode");
            ServerWorkbenchClient.PullAsync().GetAwaiter().GetResult();
            ServerWorkbenchClient.GetContributionReceiptAsync("").GetAwaiter().GetResult();
            Check(PermissionRoutes.Count == readCount + 2 && !_fixturePullUsedAdminKey, "read-only players retain pull and personal receipts");
            _indexResponder = (route, body) => Task.FromResult(route == ServerWorkbenchClient.AccessRoute
                ? "{\"ok\":true,\"playerContributionsAllowed\":true,\"isAdmin\":true}"
                : "{\"ok\":true,\"revision\":\"enabled\",\"entries\":[]}");
            try
            {
                Check(ServerWorkbenchClient.RefreshAsync().GetAwaiter().GetResult()?.Revision == "enabled" &&
                    !ServerWorkbenchClient.IsAdmin, "policy refresh restores submissions without granting admin to an empty key");
                _indexResponder = (route, body) => Task.FromResult("{\"ok\":false,\"playerContributionsAllowed\":false}");
                Reject(() => ServerWorkbenchClient.ReadWebContributionCatalogAsync().GetAwaiter().GetResult(), "policy changed mid-session");
                Check(ServerWorkbenchClient.FikaReadOnly && ServerWorkbenchClient.Snapshot == null, "revocation clears the player catalog");
            }
            finally { _indexResponder = null; capabilities.PlayerContributionsAllowed = true; }
            Check(ServerWorkbenchClient.FikaPlayer && ServerWorkbenchClient.CanUseWorkbench &&
                !ServerWorkbenchClient.CanPublishFika(publishGeneration, ServerWorkbenchClient.AdminKeyRevision),
                "Fika player mode opens submissions but never grants publish authority");
            var playerSnapshot = ServerWorkbenchClient.RefreshAsync().GetAwaiter().GetResult();
            Check(playerSnapshot != null && PermissionRoutes[PermissionRoutes.Count - 1] == ServerWorkbenchClient.ContributionCatalogRoute,
                "Fika player loads the filtered catalog");
            var trial = new ServerWorkbenchSnapshot();
            trial.Entries.Add(new ServerWorkbenchEntry { Id = "excluded", SourceGroup = "other" });
            for (var i = 0; i < 8; ++i)
                trial.Entries.Add(new ServerWorkbenchEntry { Id = "entry" + i, SourceGroup = "selected", Domain = "quest", English = "Task" });
            var ids = TranslationPanel.TrialEntryIds(trial, new[] { "selected" });
            Check(ids.Length == 5 && ids[0] == "entry0" && ids[4] == "entry4" &&
                TranslationPanel.TrialEntryIds(trial, new string[0]).Length == 0, "server trial is restricted to five selected entries");
            Check(TranslationPanel.PlayerItem(trial.Entries[1]).Kind == "ServerGameText" &&
                TranslationPanel.PlayerItem(trial.Entries[1]).GameDomain == "quest", "player API keeps server text rules");
            var deniedCount = PermissionRoutes.Count;
            Reject(() => ServerWorkbenchClient.ReloadAsync().GetAwaiter().GetResult(), "no player reload");
            Reject(() => ServerWorkbenchClient.GetPendingContributionsAsync().GetAwaiter().GetResult(), "no player approval list");
            Reject(() => ServerWorkbenchClient.StartJobAsync("ai", "test-revision", new string[0], false, "local-only", "").GetAwaiter().GetResult(),
                "no player API key goes to a Fika server");
            Check(PermissionRoutes.Count == deniedCount, "player administrative requests blocked before transport");
            var submission = new TranslationExchange { PlayerOnly = true, Generation = publishGeneration, Revision = playerSnapshot.Revision };
            submission.Server.Add(new ServerWorkbenchEntry { Id = "quest", English = "Test" });
            var candidate = new Dictionary<string, string> { ["quest"] = "测试" };
            ServerWorkbenchClient.SubmitManualAsync(submission, candidate, false).GetAwaiter().GetResult();
            Check(PermissionRoutes[deniedCount].EndsWith("/web-player-submit") && !ServerWorkbenchClient.IsAdmin,
                "Fika manual exchange goes to the queue-only route");
            var sent = new JArray(new JObject { ["id"] = "quest" });
            var mismatched = new JObject { ["submissionId"] = "other", ["saved"] = 1, ["results"] = new JArray(
                new JObject { ["id"] = "quest", ["candidateId"] = Guid.NewGuid().ToString("N"), ["state"] = "pending" }) };
            Reject(() => ServerWorkbenchClient.VerifyPlayerReceipt("mine", sent, mismatched), "foreign submission receipt");
            mismatched["submissionId"] = "mine";
            mismatched["results"][0]["id"] = "different";
            Reject(() => ServerWorkbenchClient.VerifyPlayerReceipt("mine", sent, mismatched), "unrelated entry receipt");
            var batch = new JArray("entry");
            Check(submission.SubmissionFor(batch) == submission.SubmissionFor(batch) &&
                submission.SubmissionFor(batch) != submission.SubmissionFor(new JArray("different")), "stable batch IDs for retry");
            ServerWorkbenchClient.AdminKey = "secret";
            ServerWorkbenchClient.RefreshAsync().GetAwaiter().GetResult();
            Reject(() => ServerWorkbenchClient.SubmitManualAsync(submission, candidate, false).GetAwaiter().GetResult(),
                "a player draft cannot silently turn into an admin publish");
            CheckSourceIndexWorkflow(capabilities);
            var count = PermissionRoutes.Count;
            feature.GetField("_connectionIdentity", flags).SetValue(null, (Func<string>)(() => "new-server"));
            feature.GetField("_boundConnection", flags).SetValue(null, "old-server");
            Reject(() => ServerTranslationFeature.PostJsonAsync(ServerWorkbenchClient.AccessRoute, "{\"adminKey\":\"secret\"}"), "connection switch blocks credentials before sending");
            Check(PermissionRoutes.Count == count && ServerWorkbenchClient.AdminKey == "", "switching backend or session clears credentials and sends no request to the new server");
        }
        finally
        {
            ServerTranslationFeature.Dispose();
            ServerWorkbenchClient.AdminKey = "";
            _fixtureRestartRequired = _fixturePullUsedAdminKey = false;
            MainThreadDispatcher.Shutdown();
        }
    }

    private static Task<string> PermissionPost(string route, string body)
    {
        PermissionRoutes.Add(route);
        var payload = JObject.Parse(body);
        if (_indexResponder != null) return _indexResponder(route, payload);
        var isAdmin = (string)payload["adminKey"] == "secret";
        if (route == "/simpletranslator/v1/workbench/contribution-receipt" && payload["adminKey"] == null)
            return Task.FromResult("{\"ok\":true,\"entries\":[]}");
        if (route == ServerWorkbenchClient.AccessRoute)
            return Task.FromResult(new JObject { ["ok"] = true, ["isAdmin"] = isAdmin }.ToString());
        if (route == ServerWorkbenchClient.CatalogRoute && isAdmin)
            return Task.FromResult("{\"revision\":\"test-revision\",\"entries\":[]}");
        if (route == ServerWorkbenchClient.ContributionCatalogRoute && payload["adminKey"] == null)
            return Task.FromResult("{\"ok\":true,\"revision\":\"test-revision\",\"entries\":[]}");
        if (route == "/simpletranslator/v1/workbench/web-player-submit" && (isAdmin || payload["adminKey"] == null))
            return Task.FromResult(new JObject { ["ok"] = true, ["saved"] = 1,
                ["results"] = new JArray(new JObject { ["id"] = "quest", ["candidateId"] = Guid.NewGuid().ToString("N"), ["state"] = "pending" }),
                ["submissionId"] = (string)payload["submissionId"], ["adminVerified"] = isAdmin }.ToString());
        if (route == ServerWorkbenchClient.PullRoute || route == ServerWorkbenchClient.ReloadRoute && isAdmin)
        {
            if (route == ServerWorkbenchClient.PullRoute)
                _fixturePullUsedAdminKey = !string.IsNullOrEmpty((string)payload["adminKey"]);
            if (_fixtureRateLimit && !isAdmin)
                return Task.FromResult("{\"ok\":false,\"rateLimited\":true,\"retryAfterSeconds\":17}");
            var result = new JObject { ["ok"] = true, ["locale"] = "ch",
                ["values"] = new JObject { ["pulled"] = "已同步" }, ["removedKeys"] = new JArray(),
                ["restartRequired"] = _fixtureRestartRequired,
                ["retryAfterSeconds"] = isAdmin ? 0 : 180 };
            if (route == ServerWorkbenchClient.ReloadRoute)
                result["catalog"] = new JObject { ["revision"] = "after-reload", ["entries"] = new JArray() };
            return Task.FromResult(result.ToString());
        }
        return Task.FromResult("{\"ok\":false,\"unauthorized\":true}");
    }
}
