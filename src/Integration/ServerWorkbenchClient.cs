using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ConfigurationManagerZhCn
{
    internal sealed class ServerWorkbenchEntry
    {
        internal string Id;
        internal string Domain;
        internal bool ManualOnly, AiOnly;
        internal string Field;
        internal string Origin;
        internal string SourceGroup;
        internal string SourceGroupName;
        internal string English;
        internal string Chinese;
    }

    internal sealed class ServerWorkbenchSourceGroup
    {
        internal string Id;
        internal string Name;
        internal string Kind;
        internal int EntryCount;
    }

    internal sealed class ServerWorkbenchFile
    {
        internal string Path;
        internal string Kind;
        internal bool Enabled;
        internal int EntryCount;
        internal bool BaselineKnown;
        internal int ChangedCount;
        internal bool RequiresRestart;
    }

    internal sealed class ServerWorkbenchSnapshot
    {
        internal string Revision;
        internal string GeneratedAt;
        internal SourceIndexStatus SourceIndex;
        internal bool RestartRequired;
        internal int ProtectedCount, LocalCount, ManualCount;
        internal readonly List<ServerWorkbenchEntry> Entries = new List<ServerWorkbenchEntry>();
        internal readonly List<ServerWorkbenchFile> Files = new List<ServerWorkbenchFile>();
        internal readonly List<ServerWorkbenchSourceGroup> SourceGroups = new List<ServerWorkbenchSourceGroup>();
        internal readonly Dictionary<string, int> EntryCountsBySource = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        private readonly Dictionary<string, int> _manualCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        internal void CountManual(string group)
        {
            _manualCounts.TryGetValue(group, out var previous);
            _manualCounts[group] = previous + 1;
            ManualCount++;
        }
        private readonly Dictionary<string, int> _aiOnly = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        internal void CountAiOnly(string group)
        {
            _aiOnly.TryGetValue(group, out var count);
            _aiOnly[group] = count + 1;
        }
        internal int CountAutomatic(IEnumerable<string> groups, bool ai = true) =>
            groups.Sum(group => (EntryCountsBySource.TryGetValue(group, out var size) ? size : 0) -
                (_manualCounts.TryGetValue(group, out var reserved) ? reserved : 0) -
                (!ai && _aiOnly.TryGetValue(group, out var mixed) ? mixed : 0));

        internal int CountEntries(IEnumerable<string> sourceGroups)
        {
            var count = 0;
            foreach (var group in sourceGroups)
                if (EntryCountsBySource.TryGetValue(group, out var size)) count += size;
            return count;
        }

        internal int CountOrigin(string origin)
        {
            return Entries.Count(entry => string.Equals(entry.Origin, origin, StringComparison.OrdinalIgnoreCase));
        }
    }

    internal sealed class ServerSaveResult
    {
        internal int Saved;
        internal bool LiveApplied;
        internal bool RestartRequired;
    }

    internal sealed class ServerProviderState
    {
        internal string AiName, AiModel, AiEndpointHost, MachineName, MachineEndpointHost, ConfigFile, SecretsFile, GlossarySource;
        internal bool AiConfigured, MachineConfigured, AiKeyRequired, MachineKeyRequired, MachineAppIdRequired;
        internal JObject AiSettings, MachineSettings;
        internal JArray Profiles, MachineProfiles;
        internal string Revision;
    }

    internal sealed class ServerContributionPage
    {
        internal int Page = 1, Pages = 1, Total;
        internal readonly List<ServerContributionEntry> Entries = new List<ServerContributionEntry>();
    }

    internal sealed class ServerContributionEntry
    {
        internal string SubmissionId, Mode, Id, Source, Translation, Player, SubmittedAt;
        internal bool Stale;
    }

    internal sealed class ServerJobState
    {
        internal string JobId, State, Mode, Error;
        internal bool Contribution;
        internal int Total, Completed, Saved, Rejected;
        internal JObject Diagnostics;
    }

    internal sealed class ServerReviewEntry
    {
        internal string Mode, Id, Domain, Source, PreviousSource, SourceGroup, Translation, SavedAt, CatalogRevision;
        internal bool Stale;
    }

    internal sealed class ServerReviewPage
    {
        internal int Page = 1, PageSize = 40, Total;
        internal string[] Groups = Array.Empty<string>();
        internal readonly List<ServerReviewEntry> Entries = new List<ServerReviewEntry>();
    }

    internal sealed class ServerWorkbenchException : InvalidOperationException
    {
        internal bool Unauthorized { get; private set; }
        internal SourceIndexStatus IndexUnavailable { get; set; }
        internal bool JobMissing { get; private set; }

        internal ServerWorkbenchException(string message, bool unauthorized, bool jobMissing = false) : base(message)
        {
            Unauthorized = unauthorized;
            JobMissing = jobMissing;
        }
    }

    internal static class ServerWorkbenchClient
    {
        internal const string CatalogRoute = "/simpletranslator/v1/workbench/catalog";
        internal const string FileSelectionRoute = "/simpletranslator/v1/workbench/files";
        internal const string BaselineRoute = "/simpletranslator/v1/workbench/baseline";
        internal const string SaveRoute = "/simpletranslator/v1/workbench/save";
        internal const string ReloadRoute = "/simpletranslator/v1/workbench/reload";
        internal const string PullRoute = "/simpletranslator/v1/workbench/pull";
        internal const string AccessRoute = "/simpletranslator/v1/workbench/access";
        internal const string ProviderStatusRoute = "/simpletranslator/v1/workbench/provider-status";
        internal const string ProviderTestRoute = "/simpletranslator/v1/workbench/provider-test";
        internal const string ContributionCatalogRoute = "/simpletranslator/v1/workbench/contribution-catalog";
        internal const string ContributionStartRoute = "/simpletranslator/v1/workbench/contribution-start";
        internal const string ContributionPendingRoute = "/simpletranslator/v1/workbench/contribution-pending";
        internal const string ContributionDecisionRoute = "/simpletranslator/v1/workbench/contribution-decision";
        internal const string JobStartRoute = "/simpletranslator/v1/workbench/job-start";
        internal const string JobStatusRoute = "/simpletranslator/v1/workbench/job-status";
        internal const string JobCancelRoute = "/simpletranslator/v1/workbench/job-cancel";
        internal const string ReviewRoute = "/simpletranslator/v1/workbench/review";
        internal const string ReviewSaveRoute = "/simpletranslator/v1/workbench/review-save";
        private static string _adminKey = string.Empty;
        private static int _adminKeyRevision;
        internal static string AdminKey
        {
            get { lock (Sync) return _adminKey; }
            set
            {
                var key = value ?? string.Empty;
                lock (Sync)
                {
                    if (_adminKey == key) return;
                    _adminKey = key;
                    _adminKeyRevision++;
                    ResetIndex();
                    _snapshot = null;
                    _error = null;
                    _isAdmin = false;
                    _verifiedKey = null;
                }
            }
        }
        private static volatile string _jobId = string.Empty;
        internal static bool HasJobId => !string.IsNullOrWhiteSpace(_jobId);

        private static string ServerJobPrefix() => string.IsNullOrEmpty(ServerTranslationFeature.ConnectionIdentity)
            ? null : TranslationSafety.Hash(ServerTranslationFeature.ConnectionIdentity) + ":";

        internal static string RecoverableJobId()
        {
            var prefix = ServerJobPrefix();
            var value = ConfigurationManagerZhCnPlugin.Instance?.PendingServerJob?.Value;
            if (prefix == null || value?.StartsWith(prefix, StringComparison.Ordinal) != true) return null;
            var id = value.Substring(prefix.Length);
            return Guid.TryParseExact(id, "N", out _) ? id : null;
        }

        internal static void ClearRecoverableJob()
        {
            var entry = ConfigurationManagerZhCnPlugin.Instance?.PendingServerJob;
            if (entry != null && RecoverableJobId() == _jobId) entry.Value = string.Empty;
        }

        private static readonly object Sync = new object();
        private static readonly AsyncLocal<Operation> ActiveOperation = new AsyncLocal<Operation>();
        private static int _resetVersion;
        private static CancellationTokenSource _sessionCancellation = new CancellationTokenSource();
        internal static int RequestTimeoutMilliseconds = 15000;

        private sealed class Operation : IDisposable
        {
            internal readonly int Generation = ServerTranslationFeature.Generation;
            private readonly string Connection = ServerTranslationFeature.ConnectionIdentity;
            internal readonly int ResetVersion = _resetVersion;
            internal int KeyRevision = _adminKeyRevision;
            internal readonly CancellationTokenSource Cancellation;
            private readonly Operation _parent;
            internal Operation(CancellationToken token, Operation parent = null)
            {
                _parent = parent;
                Cancellation = CancellationTokenSource.CreateLinkedTokenSource(token,
                    parent == null ? _sessionCancellation.Token : parent.Cancellation.Token);
            }
            internal bool IsCurrent => !Cancellation.IsCancellationRequested && ResetVersion == _resetVersion && KeyRevision == _adminKeyRevision &&
                Connection == ServerTranslationFeature.ConnectionIdentity && ServerTranslationFeature.IsCurrentConnection(Generation);
            internal void Check()
            {
                if (!IsCurrent) throw new OperationCanceledException("服务端操作已取消或连接已切换，已忽略迟到结果。", Cancellation.Token);
            }
            public void Dispose() { ActiveOperation.Value = _parent; Cancellation.Dispose(); }
        }

        private sealed class NestedOperation : IDisposable { public void Dispose() { } }
        internal static IDisposable BeginOperation(CancellationToken token = default(CancellationToken))
        {
            lock (Sync)
            {
                if (ActiveOperation.Value != null) { ActiveOperation.Value.Check(); return new NestedOperation(); }
                var operation = new Operation(token);
                ActiveOperation.Value = operation;
                try { operation.Check(); return operation; }
                catch { operation.Dispose(); throw; }
            }
        }

        // Only the read is cancelled on close. Its caller may already hold a successful write receipt.
        private static CancellationTokenSource _panelReads;
        private static IDisposable BeginCatalogRead()
        {
            lock (Sync)
            {
                CheckOperation();
                if (_panelReads == null) _panelReads = new CancellationTokenSource();
                var read = new Operation(_panelReads.Token, ActiveOperation.Value);
                ActiveOperation.Value = read;
                try { read.Check(); return read; }
                catch { read.Dispose(); throw; }
            }
        }

        internal static void CheckOperation() { ActiveOperation.Value?.Check(); }
        internal static void PublishOperationState(Action publish)
        {
            lock (Sync) { CheckOperation(); publish(); }
        }

        private static async Task<string> AwaitResponseAsync(Task<string> pending)
        {
            var operation = ActiveOperation.Value;
            operation.Check();
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(operation.Cancellation.Token))
            {
                var delay = Task.Delay(RequestTimeoutMilliseconds, deadline.Token);
                if (await Task.WhenAny(pending, delay).ConfigureAwait(false) != pending)
                {
                    _ = pending.ContinueWith(task => { var ignored = task.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                    operation.Check();
                    throw new TimeoutException("服务端请求等待超时；写入或付费操作的执行结果可能未知，请核对服务端记录，勿直接重复提交。");
                }
                deadline.Cancel();
                var response = await pending.ConfigureAwait(false);
                operation.Check();
                return response;
            }
        }
        private static ServerWorkbenchSnapshot _snapshot;
        private static Operation _refresh;
        private static string _error;
        private static string _verifiedKey;
        private static bool _isAdmin;
        private static DateTime _nextPullUtc;
        internal static string AdminValidationState { get { lock (Sync) return string.IsNullOrWhiteSpace(AdminKey) ? "empty" : _verifiedKey != AdminKey ? "unverified" : _isAdmin ? "verified" : "rejected"; } }
        internal static bool IsAdmin { get { lock (Sync) return _isAdmin && _verifiedKey == AdminKey; } }
        internal static int AdminKeyRevision { get { lock (Sync) return _adminKeyRevision; } }
        private static bool PlayerSession(ServerTranslationCapabilities capabilities) =>
            capabilities?.FikaDetected == true && string.IsNullOrWhiteSpace(AdminKey) &&
            SupportsWebContributions && capabilities.SupportsFeature("fika-player-submissions") &&
            capabilities.SupportsFeature("contribution-receipts");
        internal static bool FikaPlayer => PlayerSession(ServerTranslationFeature.Capabilities) &&
            ServerTranslationFeature.Capabilities?.PlayerContributionsAllowed == true;
        internal static bool FikaReadOnly => PlayerSession(ServerTranslationFeature.Capabilities) &&
            ServerTranslationFeature.Capabilities?.PlayerContributionsAllowed == false;
        internal static bool CanUseWorkbench => FikaPlayer ||
            ServerTranslationFeature.Capabilities?.FikaDetected != true ||
            (ServerTranslationFeature.HasIdentifiableConnection && !string.IsNullOrWhiteSpace(AdminKey) && IsAdmin);
        internal const string WorkbenchLockedMessage = "本服启用了 Fika。使用已发布的译文可以直接进入游戏；管理全服译文需要服主验证密钥。";
        internal static bool CanPublishFika(int generation, int keyRevision) =>
            ServerTranslationFeature.Capabilities?.FikaDetected == true &&
            ServerTranslationFeature.IsCurrentConnection(generation) && IsAdmin && CanUseWorkbench && AdminKeyRevision == keyRevision;
        internal static int PullRemainingSeconds { get { lock (Sync) return IsAdmin ? 0 : Math.Max(0, (int)Math.Ceiling((_nextPullUtc - DateTime.UtcNow).TotalSeconds)); } }

        internal static ServerWorkbenchSnapshot Snapshot
        {
            get { lock (Sync) return _snapshot; }
        }

        internal static bool Refreshing
        {
            get { lock (Sync) return _refresh != null || _indexCheck != null; }
        }

        internal static string Error
        {
            get { lock (Sync) return _error; }
        }

        internal static void Reset()
        {
            CancellationTokenSource previous;
            lock (Sync)
            {
                _resetVersion++;
                ResetIndex();
                previous = _sessionCancellation;
                _sessionCancellation = new CancellationTokenSource();
                _snapshot = null;
                _error = null;
                _verifiedKey = null;
                _isAdmin = false;
                _nextPullUtc = DateTime.MinValue;
                _jobId = string.Empty;
            }
            previous.Cancel();
            previous.Dispose();
        }

        private static readonly SourceIndexWatch Index = new SourceIndexWatch();
        private static CancellationTokenSource _indexCheck;
        private static bool _checkedOnOpen, _catalogDue, _webDue, _staleCatalog;
        private static bool SupportsIndex => ServerTranslationFeature.Capabilities?.SupportsFeature(SourceIndexStatus.Feature) == true;
        internal static bool SourceBlocked { get { lock (Sync) return Index.Blocked || _staleCatalog; } }
        internal static float? IndexProgress { get { lock (Sync) return Index.Status?.Progress; } }
        internal static string IndexMessage
        {
            get
            {
                lock (Sync) return _staleCatalog && !Index.Blocked
                    ? "目录已变化，请刷新并核对原文后再提交。" : Index.Message;
            }
        }
        internal static JObject WebIndex
        {
            get
            {
                lock (Sync)
                {
                    var result = Index.Status?.ToJson();
                    if (result != null)
                    {
                        result["message"] = IndexMessage;
                        result["blocked"] = SourceBlocked;
                    }
                    return result;
                }
            }
        }

        private static void ResetIndex()
        {
            CloseIndexPanel();
            Index.Observe(null, DateTime.UtcNow);
            _catalogDue = _webDue = _staleCatalog = false;
        }

        internal static void CloseIndexPanel()
        {
            lock (Sync)
            {
                _checkedOnOpen = false;
                _indexCheck?.Cancel();
                var reads = _panelReads;
                _panelReads = null;
                _refresh = null;
                reads?.Cancel();
                reads?.Dispose();
            }
        }

        private static void ObserveIndex(SourceIndexStatus status, bool catalog = false, bool web = false)
        {
            if (status == null) return;
            PublishOperationState(() =>
            {
                Index.Observe(status, DateTime.UtcNow);
                if (status.Scanning || !status.Ready)
                {
                    _webDue |= web;
                    _catalogDue |= catalog || _snapshot != null;
                    _staleCatalog |= !status.Ready && _catalogDue;
                }
            });
        }

        // Called on Layout only. The previous refresh has left its finally block before
        // the next check can start. Never attach a read retry to a write or a paid job.
        internal static Task CheckIndexAsync(DateTime now, bool busy)
        {
            lock (Sync)
            {
                if (!SupportsIndex || busy || _refresh != null || _indexCheck != null) return Task.CompletedTask;
                // A different read can observe completion first. A conflicted snapshot
                // still requires an explicit refresh before a deferred web export.
                var finished = (_catalogDue || (_webDue && !_staleCatalog)) && Index.Status?.State == "ready";
                if (_checkedOnOpen && (Index.Expired(now) || (!finished && !Index.Due(now)))) return Task.CompletedTask;
                if (!CanUseWorkbench || (!IsAdmin && !string.IsNullOrEmpty(AdminKey))) return Task.CompletedTask;
                _checkedOnOpen = true;
                _indexCheck = new CancellationTokenSource();
                return PollIndexAsync(_indexCheck);
            }
        }

        private static async Task PollIndexAsync(CancellationTokenSource check)
        {
            try
            {
                using (BeginOperation(check.Token))
                {
                    await RefreshAccessAsync().ConfigureAwait(false);
                    bool read, export, firstCatalog;
                    lock (Sync)
                    {
                        CheckOperation();
                        if (!CanReadCatalog) { _catalogDue = _webDue = false; return; }
                        if (Index.Blocked || Index.Waiting) return;
                        read = _catalogDue;
                        firstCatalog = _snapshot == null;
                        export = _webDue;
                    }
                    var snapshot = read ? await FetchCatalogAsync().ConfigureAwait(false) : null;
                    if (export && !SourceBlocked)
                    {
                        // Never export the administrator catalog as a player snapshot.
                        await WebWorkbenchBridge.ExportServerAsync(IsAdmin ? null : snapshot, check.Token).ConfigureAwait(false);
                        PublishOperationState(() => _webDue = Index.Waiting);
                    }
                    if (firstCatalog && snapshot != null && !FikaPlayer && ServerTranslationFeature.Capabilities.SupportsFeature("provider-status"))
                        await TranslationPanel.LoadServerProviderAsync().ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                lock (Sync)
                    if (!check.IsCancellationRequested)
                    {
                        Index.Stop();
                        _error = ex.Message;
                    }
            }
            finally
            {
                lock (Sync) { if (_indexCheck == check) _indexCheck = null; }
                check.Dispose();
            }
        }

        internal static void RequireSource(string revision = null)
        {
            lock (Sync)
            {
                CheckOperation();
                if (SourceBlocked) throw new InvalidOperationException(IndexMessage);
                if (SupportsIndex && revision != null && _snapshot?.Revision != revision)
                    throw new InvalidOperationException("目录已变化，草稿已保留。请重新核对原文和来源。");
            }
        }

        private static bool CanReadCatalog => CanUseWorkbench && (IsAdmin ||
            (string.IsNullOrWhiteSpace(AdminKey) && ServerTranslationFeature.Capabilities.SupportsFeature("contribution-review")));

        internal static async Task<ServerWorkbenchSnapshot> RefreshAsync()
        {
            using (BeginCatalogRead())
            {
                var operation = ActiveOperation.Value;
                lock (Sync)
                {
                    CheckOperation();
                    if (_refresh != null) return _snapshot;
                    _indexCheck?.Cancel();
                    _refresh = operation;
                    _checkedOnOpen = true;
                    _error = null;
                }
                try
                {
                    await RefreshAccessAsync().ConfigureAwait(false);
                    lock (Sync)
                    {
                        CheckOperation();
                        if (!CanReadCatalog) { _snapshot = null; return null; }
                        if (Index.Blocked) { _catalogDue = _staleCatalog = true; return null; }
                    }
                    return await FetchCatalogAsync().ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    lock (Sync) { if (operation.IsCurrent) _error = ex.Message; }
                    throw;
                }
                finally
                {
                    lock (Sync) { if (_refresh == operation) _refresh = null; }
                }
            }
        }

        private static async Task<ServerWorkbenchSnapshot> FetchCatalogAsync()
        {
            try
            {
                CheckOperation();
                var admin = IsAdmin;
                JObject root;
                if (!admin)
                    root = await PostCheckedAsync(ContributionCatalogRoute, new JObject()).ConfigureAwait(false);
                else if (ServerTranslationFeature.Capabilities.SupportsFeature("admin-access"))
                    root = await PostCheckedAsync(CatalogRoute, Authorized(new JObject())).ConfigureAwait(false);
                else
                    root = JObject.Parse(await AwaitResponseAsync(ServerTranslationFeature.GetJsonAsync(CatalogRoute)).ConfigureAwait(false));
                var snapshot = ParseSnapshot(root);
                PublishOperationState(() =>
                {
                    if (admin != IsAdmin) throw new OperationCanceledException();
                    PublishCatalog(snapshot);
                });
                return snapshot;
            }
            catch (ServerWorkbenchException ex) when (ex.IndexUnavailable != null)
            {
                ObserveIndex(ex.IndexUnavailable, catalog: true);
                return null;
            }
        }

        private static void PublishCatalog(ServerWorkbenchSnapshot snapshot)
        {
            ObserveIndex(snapshot.SourceIndex);
            _catalogDue = Index.Waiting;
            _staleCatalog = false;
            _snapshot = snapshot;
            _error = null;
        }

        internal static async Task<ServerWorkbenchSnapshot> RefreshWithLocalCredentialsAsync()
        {
            using (BeginOperation())
            {
                var capabilities = ServerTranslationFeature.Capabilities;
                var address = ServerTranslationFeature.CurrentServerAddress;
                if (capabilities?.IsLocalSolo(address) != true)
                    throw new InvalidOperationException("本机快捷授权仅适用于未启用 Fika 的本机 SPT，当前连接请手动验证。");
                var key = LocalSptAdmin.ReadKey(address);
                if (key == null)
                    throw new InvalidOperationException("未能从当前 SPT 进程读取本机密钥。请确认服务端与游戏使用同一 Windows 账户，并且可访问服务端模组目录。也可展开“管理员密钥与验证”手动连接。");
                int keyRevision;
                lock (Sync)
                {
                    CheckOperation();
                    AdminKey = key;
                    ActiveOperation.Value.KeyRevision = _adminKeyRevision;
                    keyRevision = _adminKeyRevision;
                }
                try
                {
                    var snapshot = await RefreshAsync().ConfigureAwait(false);
                    if (!IsAdmin) throw new InvalidOperationException("本机密钥未通过验证，请按密钥说明手动验证。");
                    return snapshot;
                }
                finally
                {
                    lock (Sync)
                        if (ActiveOperation.Value.IsCurrent && _adminKeyRevision == keyRevision && !IsAdmin)
                            AdminKey = string.Empty;
                }
            }
        }

        private static async Task RefreshAccessAsync()
        {
            using (BeginOperation())
            {
                string key;
                int keyRevision;
                lock (Sync) { key = _adminKey; keyRevision = _adminKeyRevision; }
                var capabilities = ServerTranslationFeature.Capabilities;
                var admin = !capabilities.WriteAuthRequired && !capabilities.FikaDetected;
                SourceIndexStatus status = null;
                if (capabilities.SupportsFeature("admin-access") && (!capabilities.FikaDetected || (SupportsIndex && FikaPlayer) || FikaReadOnly ||
                    (!string.IsNullOrWhiteSpace(key) && ServerTranslationFeature.HasIdentifiableConnection)))
                {
                    var response = await PostCheckedAsync(AccessRoute, new JObject { ["adminKey"] = key ?? string.Empty }).ConfigureAwait(false);
                    admin = (!capabilities.FikaDetected || !string.IsNullOrWhiteSpace(key)) && (bool?)response["isAdmin"] == true;
                    status = SourceIndexStatus.Read(response, SupportsIndex);
                }
                lock (Sync)
                {
                    CheckOperation();
                    if (keyRevision != _adminKeyRevision) return;
                    if (_isAdmin != admin) _snapshot = null;
                    if (SupportsIndex)
                    {
                        if (status != null) ObserveIndex(status);
                        else Index.Observe(null, DateTime.UtcNow);
                    }
                    _verifiedKey = key;
                    _isAdmin = admin;
                }

            }
        }

        internal static async Task<string> SetFileEnabledAsync(string path, bool enabled)
        {
            using (BeginOperation())
            {
                var request = Authorized(new JObject { ["path"] = path, ["enabled"] = enabled });
                var response = await PostCheckedAsync(FileSelectionRoute, request).ConfigureAwait(false);
                var message = (bool?)response["restartRequired"] == true
                    ? "文件开关已保存；当前运行时无法完整热更新，请重启服务端。"
                    : (bool?)response["changed"] == true ? "文件开关已保存。" : "文件开关未发生变化。";
                var sync = ServerTranslationFeature.Capabilities.SupportsFeature("pull-sync") ? (Func<Task<string>>)PullAsync : null;
                return await WithFollowupAsync(message, RefreshAsync, sync).ConfigureAwait(false);

            }
        }

        internal static async Task<string> UpdateBaselineAsync()
        {
            using (BeginOperation())
            {
                var response = await PostCheckedAsync(BaselineRoute, Authorized(new JObject())).ConfigureAwait(false);
                await RefreshAsync().ConfigureAwait(false);
                return "已更新 " + ((int?)response["files"] ?? 0) + " 个手动文件的英文原文基准。";

            }
        }

        internal static async Task<string[]> GetModelsAsync(string apiKey, string profileId, string revision, bool refresh = false, JObject options = null)
        {
            using (BeginOperation())
            {
                if (!ServerTranslationFeature.Capabilities.SupportsFeature("model-discovery"))
                    throw new InvalidOperationException("服务端未提供模型查询，请手动输入管理员批准的模型 ID。");
                var response = await PostCheckedAsync("/simpletranslator/v1/workbench/models", Authorized(new JObject
                    { ["apiKey"] = apiKey ?? "", ["profileId"] = profileId, ["providerRevision"] = revision, ["refreshModels"] = refresh, ["options"] = options })).ConfigureAwait(false);
                return (response["models"] as JArray ?? new JArray()).Values<string>().ToArray();

            }
        }

        internal static async Task<ServerProviderState> GetProviderStatusAsync()
        {
            using (BeginOperation())
            {
                var response = await PostCheckedAsync(ProviderStatusRoute, Authorized(new JObject())).ConfigureAwait(false);
                return new ServerProviderState
                {
                    AiName = (string)response["ai"]?["provider"] ?? string.Empty,
                    AiSettings = response["ai"]?["settings"] as JObject,
                    Revision = (string)response["providerRevision"] ?? string.Empty,
                    Profiles = response["profiles"] as JArray ?? new JArray(),
                    MachineProfiles = response["machineProfiles"] as JArray ?? new JArray(),
                    MachineSettings = response["machine"]?["settings"] as JObject,
                    AiModel = (string)response["ai"]?["model"] ?? string.Empty,
                    AiEndpointHost = (string)response["ai"]?["endpointHost"] ?? string.Empty,
                    AiConfigured = (bool?)response["ai"]?["configured"] == true,
                    AiKeyRequired = (bool?)response["ai"]?["keyRequired"] != false,
                    MachineName = (string)response["machine"]?["provider"] ?? string.Empty,
                    MachineEndpointHost = (string)response["machine"]?["endpointHost"] ?? string.Empty,
                    MachineConfigured = (bool?)response["machine"]?["configured"] == true,
                    MachineKeyRequired = (bool?)response["machine"]?["keyRequired"] != false,
                    MachineAppIdRequired = (bool?)response["machine"]?["appIdRequired"] == true,
                    ConfigFile = (string)response["configFile"] ?? string.Empty,
                    SecretsFile = (string)response["secretsFile"] ?? string.Empty,
                    GlossarySource = (string)response["glossarySource"] ?? "server"
                };

            }
        }

        internal static async Task<ServerJobState> StartJobAsync(string mode, string revision, IEnumerable<string> sourceGroups,
            bool test, string apiKey, string appId, string profileId = "default", JObject options = null, IEnumerable<string> entryIds = null, string providerRevision = "", JObject machineOptions = null)
        {
            using (BeginOperation())
            {
                if (FikaPlayer) throw new InvalidOperationException("Fika 玩家请使用本机翻译，校对后提交给服主审核。");
                if (!string.IsNullOrWhiteSpace(AdminKey) && !IsAdmin)
                    throw new InvalidOperationException("管理员密钥尚未通过验证。请校验正确密钥，或清空后以玩家身份提交待审译文。");
                var request = Authorized(new JObject { ["mode"] = mode, ["revision"] = revision ?? string.Empty,
                    ["sourceGroups"] = new JArray(sourceGroups ?? Enumerable.Empty<string>()),
                    ["apiKey"] = apiKey ?? string.Empty, ["appId"] = appId ?? string.Empty });
                if (ServerTranslationFeature.Capabilities.SupportsFeature("ai-task-options"))
                {
                    request["profileId"] = profileId;
                    request["providerRevision"] = providerRevision;
                    request["options"] = options;
                    if (ServerTranslationFeature.Capabilities.SupportsFeature("provider-catalog")) request["machineOptions"] = machineOptions;
                    request["entryIds"] = new JArray(entryIds ?? Enumerable.Empty<string>());
                }
                RequireSource(test ? null : revision);
                var route = test ? ProviderTestRoute : IsAdmin ? JobStartRoute : ContributionStartRoute;
                lock (Sync)
                {
                    CheckOperation();
                    _jobId = string.Empty;
                    if (ServerTranslationFeature.Capabilities.SupportsFeature("job-request-id"))
                    {
                        _jobId = Guid.NewGuid().ToString("N");
                        request["requestId"] = _jobId;
                        var entry = ConfigurationManagerZhCnPlugin.Instance?.PendingServerJob;
                        var prefix = ServerJobPrefix();
                        if (prefix != null && entry != null) entry.Value = prefix + _jobId;
                    }
                }
                var started = await PostCheckedAsync(route, request).ConfigureAwait(false);
                lock (Sync) { CheckOperation(); _jobId = (string)started["jobId"] ?? string.Empty; }
                return await GetJobStatusAsync().ConfigureAwait(false);

            }
        }

        internal static async Task<ServerJobState> GetJobStatusAsync(string recoverId = null)
        {
            using (BeginOperation())
            {
                var requested = recoverId ?? _jobId;
                var response = await PostCheckedAsync(JobStatusRoute, Authorized(new JObject { ["jobId"] = requested })).ConfigureAwait(false);
                if (recoverId != null)
                {
                    if ((string)response["jobId"] != recoverId) throw new InvalidOperationException("服务端找不到此任务。");
                    lock (Sync) { CheckOperation(); _jobId = recoverId; }
                }
                return ParseJob(response);

            }
        }

        private static ServerJobState ParseJob(JObject response) => new ServerJobState
        {
            JobId = (string)response["jobId"] ?? string.Empty,
            State = (string)response["state"] ?? "idle",
            Mode = (string)response["mode"] ?? string.Empty,
            Contribution = (bool?)response["contribution"] ?? !IsAdmin,
            Error = (string)response["error"] ?? string.Empty,
            Total = (int?)response["total"] ?? 0,
            Completed = (int?)response["completed"] ?? 0,
            Saved = (int?)response["saved"] ?? 0,
            Rejected = (int?)response["rejected"] ?? 0,
            Diagnostics = response["diagnostics"] as JObject
        };

        internal static async Task<List<ServerJobState>> GetRecentJobsAsync()
        {
            var result = await PostCheckedAsync(JobStatusRoute, Authorized(new JObject { ["history"] = true })).ConfigureAwait(false);
            return ((JArray)result["entries"] ?? new JArray()).OfType<JObject>().Select(ParseJob).ToList();
        }

        internal static async Task<string> CancelJobAsync(string recoverId = null)
        {
            using (BeginOperation())
            {
                var id = recoverId ?? _jobId;
                if (string.IsNullOrWhiteSpace(id)) throw new InvalidOperationException("等待服务端任务 ID。");
                await PostCheckedAsync(JobCancelRoute, Authorized(new JObject { ["jobId"] = id,
                    ["stopPending"] = ServerTranslationFeature.Capabilities.SupportsFeature("job-request-id") })).ConfigureAwait(false);
                if (recoverId != null) lock (Sync) { CheckOperation(); _jobId = recoverId; }
                return "已向服务端发送取消请求。";

            }
        }

        internal static async Task<ServerContributionPage> GetPendingContributionsAsync(int page = 1)
        {
            using (BeginOperation())
            {
                var query = new JObject();
                if (ServerTranslationFeature.Capabilities.SupportsFeature("contribution-pages")) query["page"] = page;
                var response = await PostCheckedAsync(ContributionPendingRoute, Authorized(query)).ConfigureAwait(false);
                var rows = response["entries"] as JArray ?? throw new InvalidOperationException("没有收到待审列表，请重试。");
                var result = new ServerContributionPage { Page = (int?)response["page"] ?? 1,
                    Pages = (int?)response["pages"] ?? 1, Total = (int?)response["total"] ?? rows.Count };
                foreach (var row in rows.OfType<JObject>())
                        result.Entries.Add(new ServerContributionEntry
                        {
                            SubmissionId = (string)row["submissionId"] ?? string.Empty,
                            Mode = (string)row["mode"] ?? string.Empty,
                            Id = (string)row["id"] ?? string.Empty,
                            Source = (string)row["source"] ?? string.Empty,
                            Translation = (string)row["translation"] ?? string.Empty,
                            Player = (string)row["player"] ?? string.Empty,
                            SubmittedAt = (string)row["submittedAt"] ?? string.Empty,
                            Stale = (bool?)row["stale"] == true
                        });
                return result;
            }
        }

        internal static async Task<string> DecideContributionAsync(ServerContributionEntry entry,
            bool approve, string translation)
        {
            using (BeginOperation())
            {
                if (approve)
                {
                    RequireSource();
                    if (SupportsIndex && Snapshot?.Entries.Any(row => row.Id == entry.Id && row.English == entry.Source) != true)
                        throw new InvalidOperationException("候选原文或缺译资格已变化，请刷新待审列表。");
                }
                var receipt = await PostCheckedAsync(ContributionDecisionRoute, Authorized(new JObject
                {
                    ["submissionId"] = entry.SubmissionId, ["approve"] = approve,
                    ["translation"] = translation ?? string.Empty
                })).ConfigureAwait(false);
                if ((bool?)receipt["approved"] != approve || (int?)receipt["saved"] != (approve ? 1 : 0) ||
                    (receipt["submissionId"] != null && (string)receipt["submissionId"] != entry.SubmissionId))
                    throw new InvalidOperationException("服务端回执不完整，请先刷新列表核对。");
                var message = approve ? "服务端已批准候选译文。" : "服务端已拒绝候选译文。";
                if ((bool?)receipt["restartRequired"] == true) message += " 部分文本需重启服务端。";
                return await WithFollowupAsync(message + " 回执 " + entry.SubmissionId,
                    RefreshAsync, approve ? (Func<Task<string>>)PullAsync : null).ConfigureAwait(false);

            }
        }

        internal static async Task<ServerReviewPage> GetReviewAsync(int page = 1, string query = "", string layer = "",
            string sourceGroup = "", bool changedOnly = false)
        {
            using (BeginOperation())
            {
                var request = new JObject();
                if (ServerTranslationFeature.Capabilities.SupportsFeature("review-catalog"))
                {
                    request["page"] = page;
                    request["query"] = query;
                    request["layer"] = layer;
                    request["sourceGroup"] = sourceGroup;
                    request["changedOnly"] = changedOnly;
                }
                var revision = Snapshot?.Revision;
                var response = await PostCheckedAsync(ReviewRoute, Authorized(request)).ConfigureAwait(false);
                ObserveIndex(SourceIndexStatus.Read(response, SupportsIndex));
                var rows = response["entries"] as JArray;
                var result = new ServerReviewPage
                {
                    Page = (int?)response["page"] ?? 1, PageSize = (int?)response["pageSize"] ?? Math.Max(1, rows?.Count ?? 0),
                    Total = (int?)response["total"] ?? rows?.Count ?? 0,
                    Groups = (response["groups"] as JArray ?? new JArray()).Values<string>().ToArray()
                };
                if (rows != null)
                    foreach (var row in rows.OfType<JObject>())
                        result.Entries.Add(new ServerReviewEntry { CatalogRevision = revision, Mode = (string)row["mode"], Id = (string)row["id"],
                            Domain = (string)row["domain"], Source = (string)row["source"],
                            PreviousSource = (string)row["previousSource"], SourceGroup = (string)row["sourceGroup"],
                            Translation = (string)row["translation"], Stale = (bool?)row["stale"] == true,
                            SavedAt = (string)row["savedAt"] });
                return result;

            }
        }

        internal static async Task<string> SaveReviewAsync(ServerReviewEntry entry, string translation)
        {
            using (BeginOperation())
            {
                RequireSource(entry.CatalogRevision);
                var result = await PostCheckedAsync(ReviewSaveRoute, Authorized(new JObject { ["mode"] = entry.Mode,
                    ["id"] = entry.Id, ["source"] = entry.Source, ["translation"] = translation,
                    ["expectedTranslation"] = entry.Translation })).ConfigureAwait(false);
                var message = (bool?)result["restartRequired"] == true ? "服务端已保存校对译文，部分文本需重启生效。" : "服务端已保存校对译文。";
                return await WithFollowupAsync(message, null, PullAsync).ConfigureAwait(false);

            }
        }

        internal static async Task<ServerSaveResult> SaveBatchAsync(string mode, string revision, string profile,
            IList<ServerWorkbenchEntry> entries, IDictionary<string, string> translations)
        {
            using (BeginOperation())
            {
                var values = new JArray();
                foreach (var entry in entries)
                {
                    string translation;
                    if (!translations.TryGetValue(entry.Id, out translation))
                        throw new InvalidOperationException("翻译结果缺少服务端词条：" + entry.Id);
                    values.Add(new JObject
                    {
                        ["id"] = entry.Id,
                        ["source"] = entry.English,
                        ["translation"] = translation
                    });
                }
                RequireSource(revision);
                var response = await PostCheckedAsync(SaveRoute, Authorized(new JObject
                {
                    ["mode"] = mode,
                    ["revision"] = revision,
                    ["profile"] = profile ?? string.Empty,
                    ["entries"] = values
                })).ConfigureAwait(false);
                return new ServerSaveResult
                {
                    Saved = (int?)response["saved"] ?? 0,
                    LiveApplied = (bool?)response["liveApplied"] == true,
                    RestartRequired = (bool?)response["restartRequired"] == true
                };

            }
        }

        internal static async Task<string> SubmitManualAsync(TranslationExchange pack, Dictionary<string, string> values, bool keepOriginal)
        {
            using (BeginOperation())
            {
                var entries = new JArray(pack.Server.Where(item => values.ContainsKey(item.Id)).Select(item => new JObject
                { ["id"] = item.Id, ["source"] = item.English, ["translation"] = values[item.Id],
                    ["keepOriginal"] = keepOriginal && string.Equals(item.English.Trim(), values[item.Id].Trim(), StringComparison.OrdinalIgnoreCase) }));
                var admin = IsAdmin;
                if (pack.PlayerOnly && (!FikaPlayer || !ServerTranslationFeature.IsCurrentConnection(pack.Generation)))
                    throw new InvalidOperationException("服务器或身份已变化，请重新读取投稿目录。");
                RequireSource(pack.Revision);
                // The player list can shrink without a new global revision when another player submits.
                if (SupportsIndex && !pack.MatchesCatalog(Snapshot, values.Keys))
                    throw new InvalidOperationException("原文、来源或缺译资格已变化。已保留译文，请核对最新目录。");
                var request = new JObject { ["mode"] = "manual", ["revision"] = pack.Revision, ["entries"] = entries };
                if (!admin && ServerTranslationFeature.Capabilities.SupportsFeature("contribution-receipts"))
                    request["submissionId"] = pack.SubmissionFor(entries);
                var result = FikaPlayer
                    ? await SubmitWebContributionAsync(pack.Revision, entries, (string)request["submissionId"]).ConfigureAwait(false)
                    : await PostCheckedAsync("/simpletranslator/v1/workbench/manual-submit", Authorized(request)).ConfigureAwait(false);
                var message = (admin ? "服务端已保存人工译文 " : "已提交待审候选 ") + ((int?)result["saved"] ?? 0) + " 条。";
                if (admin && (bool?)result["restartRequired"] == true) message += " 部分任务或对话需重启服务端生效。";
                if (!admin && result["results"] is JArray)
                {
                    message = DescribeContributionReceipt(result, out var detail, out _);
                    if (pack.PlayerOnly && (int?)result["saved"] == 0)
                        throw new InvalidOperationException("本批未入队，译文已保留。" + detail);
                    if (request["submissionId"] != null) message += " 投稿批次 " + (string)request["submissionId"];
                }
                return await WithFollowupAsync(message, RefreshAsync, admin ? (Func<Task<string>>)PullAsync : null).ConfigureAwait(false);

            }
        }

        internal static async Task<string> ReloadAsync()
        {
            using (BeginOperation())
            {
                // An in-flight progress check predates this forced rebuild.
                lock (Sync) _indexCheck?.Cancel();
                var response = await PostCheckedAsync(ReloadRoute, Authorized(new JObject())).ConfigureAwait(false);
                return await WithFollowupAsync("服务端已重新读取译文，处理 " + ((int?)response["applied"] ?? 0) + " 个键值。",
                    () =>
                    {
                        var status = SourceIndexStatus.Read(response, SupportsIndex);
                        ObserveIndex(status, catalog: true);
                        if (!(response["catalog"] is JObject catalog))
                            return status?.Ready == false ? Task.CompletedTask : RefreshAsync();
                        var snapshot = ParseSnapshot(catalog);
                        PublishOperationState(() => PublishCatalog(snapshot));
                        return Task.CompletedTask;
                    }, () => ApplyResponseAsync(response)).ConfigureAwait(false);

            }
        }

        internal static async Task<string> PullAsync()
        {
            using (BeginOperation())
            {
                var response = await PostCheckedAsync(PullRoute, Authorized(new JObject())).ConfigureAwait(false);
                lock (Sync) { CheckOperation(); _nextPullUtc = DateTime.UtcNow.AddSeconds((int?)response["retryAfterSeconds"] ?? 0); }
                return await ApplyResponseAsync(response).ConfigureAwait(false);

            }
        }

        private static async Task<string> ApplyResponseAsync(JObject response)
        {
            using (BeginOperation())
            {
                var operation = ActiveOperation.Value;
                var values = new Dictionary<string, string>(StringComparer.Ordinal);
                var obj = response["values"] as JObject;
                if (obj != null)
                    foreach (var property in obj.Properties())
                        if (property.Value.Type == JTokenType.String)
                            values[property.Name] = (string)property.Value;
                var removed = response["removedKeys"] as JArray;
                var applied = await ClientLocaleRefresher.ApplyCheckedAsync(values,
                    removed == null ? Enumerable.Empty<string>() : removed.Values<string>(),
                    (string)response["locale"] ?? "ch", () => operation.IsCurrent).ConfigureAwait(false);
                return applied.Message + ((bool?)response["restartRequired"] == true ? " 部分译文需重启 SPT 服务端后生效。" : "");

            }
        }

        private static JObject Authorized(JObject request)
        {
            lock (Sync)
                request["adminKey"] = _isAdmin && _verifiedKey == _adminKey ? _adminKey : string.Empty;
            return request;
        }

        internal static bool SupportsWebContributions
        {
            get
            {
                var capabilities = ServerTranslationFeature.Capabilities;
                return capabilities != null && ServerTranslationFeature.HasIdentifiableConnection &&
                    capabilities.SupportsFeature("known-profile-gateway") &&
                    capabilities.SupportsFeature("contribution-review") && capabilities.SupportsFeature("web-player-submit");
            }
        }

        internal static async Task<ServerWorkbenchSnapshot> ReadWebContributionCatalogAsync()
        {
            if (!SupportsWebContributions) throw new InvalidOperationException("当前连接不支持受保护的玩家投稿。");
            using (BeginCatalogRead())
            {
                try
                {
                    var result = await PostCheckedAsync(ContributionCatalogRoute, WebRequest(new JObject())).ConfigureAwait(false);
                    var snapshot = ParseSnapshot(result);
                    ObserveIndex(snapshot.SourceIndex, web: true);
                    PublishOperationState(() => _webDue = Index.Waiting);
                    return snapshot;
                }
                catch (ServerWorkbenchException ex) when (ex.IndexUnavailable != null)
                {
                    ObserveIndex(ex.IndexUnavailable, web: true);
                    return null;
                }
            }
        }

        internal static async Task<int> SubmitWebContributionAsync(string revision, JArray entries)
        {
            return (int?) (await SubmitWebContributionAsync(revision, entries, null).ConfigureAwait(false))["saved"] ?? 0;
        }

        internal static async Task<JObject> SubmitWebContributionAsync(string revision, JArray entries, string submissionId)
        {
            if (!SupportsWebContributions) throw new InvalidOperationException("当前连接不支持受保护的玩家投稿。");
            using (BeginOperation())
            {
                // The verified key stays in the game's server request; this route always queues drafts.
                if (ServerTranslationFeature.Capabilities.FikaDetected)
                {
                    RequireWorkbenchAccess();
                    if (!FikaPlayer)
                    {
                        await RefreshAccessAsync().ConfigureAwait(false);
                        if (!IsAdmin) throw new ServerWorkbenchException(WorkbenchLockedMessage, true);
                    }
                    else if (!Guid.TryParseExact(submissionId, "N", out _))
                        throw new InvalidOperationException("需要有效的投稿批次编号。");
                }
                RequireSource();
                var payload = new JObject { ["revision"] = revision, ["entries"] = entries };
                if (submissionId != null && ServerTranslationFeature.Capabilities.SupportsFeature("contribution-receipts"))
                    payload["submissionId"] = submissionId;
                var checkReceipt = FikaPlayer;
                var result = await PostCheckedAsync("/simpletranslator/v1/workbench/web-player-submit", WebRequest(payload)).ConfigureAwait(false);
                if (checkReceipt) VerifyPlayerReceipt(submissionId, entries, result);
                return result;
            }
        }

        internal static void VerifyPlayerReceipt(string submissionId, JArray submitted, JObject response)
        {
            var rows = response["results"] as JArray;
            if ((string)response["submissionId"] != submissionId || rows == null || rows.Count != submitted.Count ||
                !rows.OfType<JObject>().Select(row => (string)row["id"]).SequenceEqual(submitted.Select(row => (string)row["id"])) ||
                rows.Any(row => !new[] { "pending", "approved", "rejected", "skipped", "stale" }.Contains((string)row["state"]) ||
                    ((string)row["state"] != "skipped" && !Guid.TryParseExact((string)row["candidateId"], "N", out _))) ||
                (int?)response["saved"] != rows.Count(row => (string)row["state"] != "skipped"))
                throw new InvalidOperationException("未收到匹配的投稿回执。请查询我的投稿回执，再确认是否需要重试。");
        }

        internal static Task<JObject> GetContributionReceiptAsync(string submissionId)
        {
            return PostCheckedAsync("/simpletranslator/v1/workbench/contribution-receipt",
                WebRequest(new JObject { ["submissionId"] = submissionId }));
        }

        internal static string DescribeContributionReceipt(JObject result, out string detail, out bool awaitingReview)
        {
            var states = result["results"] as JArray;
            if (states == null)
            {
                detail = "服务端接收 " + ((int?)result["saved"] ?? 0) + " 条候选译文，等待审核。";
                awaitingReview = true;
                return detail;
            }
            var pending = states.Count(row => (string)row["state"] == "pending");
            var approved = states.Count(row => (string)row["state"] == "approved");
            var rejected = states.Count(row => (string)row["state"] == "rejected");
            awaitingReview = pending > 0;
            var summary = "待审 " + pending + " 条 · 已批准 " + approved + " 条 · 已拒绝 " + rejected +
                " 条 · 未入队或已失效 " + (states.Count - pending - approved - rejected) + " 条。";
            detail = summary + "\n" + string.Join("\n", states.Select(row =>
            {
                var status = (string)row["state"];
                var label = status == "pending" ? "待审" : status == "approved" ? "已批准" :
                    status == "rejected" ? "已拒绝" : status == "stale" ? "已失效" : "未入队";
                var reason = (string)row["reason"];
                return (string)row["id"] + " · " + label + (string.IsNullOrEmpty(reason) ? "" : " · " + reason);
            }));
            return summary;
        }

        private static JObject WebRequest(JObject request)
        {
            var capabilities = ServerTranslationFeature.Capabilities;
            return IsAdmin && capabilities?.SupportsFeature("fika-workbench-policy") == true ? Authorized(request) : request;
        }

        internal static async Task<string> WithFollowupAsync(string committed, Func<Task> refresh, Func<Task<string>> sync = null)
        {
            if (sync != null)
                try { committed += " " + await sync().ConfigureAwait(false); }
                catch (Exception ex) { committed += " 更新到当前游戏未完成：" + ex.GetBaseException().Message; }
            if (refresh != null)
                try { await refresh().ConfigureAwait(false); }
                catch (Exception ex) { committed += " 词条列表刷新未完成：" + ex.GetBaseException().Message; }
            return committed;
        }

        private static void RequireWorkbenchAccess()
        {
            if (!CanUseWorkbench) throw new ServerWorkbenchException(WorkbenchLockedMessage, true);
        }

        private static async Task<JObject> PostCheckedAsync(string route, JObject request)
        {
            using (BeginOperation())
            {
                CheckOperation();
                if (route != AccessRoute)
                {
                    if (!(FikaReadOnly && (route == PullRoute || route == "/simpletranslator/v1/workbench/contribution-receipt")))
                        RequireWorkbenchAccess();
                    if (FikaPlayer && route != PullRoute && route != ContributionCatalogRoute &&
                        route != "/simpletranslator/v1/workbench/contribution-receipt" &&
                        route != "/simpletranslator/v1/workbench/web-player-submit")
                        throw new ServerWorkbenchException("当前为玩家投稿模式，管理操作需要服主验证。", true);
                }
                var json = await AwaitResponseAsync(ServerTranslationFeature.PostJsonAsync(route, request.ToString(Formatting.None))).ConfigureAwait(false);
                var response = JObject.Parse(json);
                if (response["playerContributionsAllowed"]?.Type == JTokenType.Boolean &&
                    (route == AccessRoute || route == ContributionCatalogRoute || route == "/simpletranslator/v1/workbench/web-player-submit"))
                {
                    PublishOperationState(() =>
                    {
                        var capabilities = ServerTranslationFeature.Capabilities;
                        if (capabilities?.FikaDetected != true) return;
                        capabilities.PlayerContributionsAllowed = (bool)response["playerContributionsAllowed"];
                        if (!FikaReadOnly) return;
                        _snapshot = null;
                        _catalogDue = _webDue = false;
                    });
                }
                if ((bool?)response["rateLimited"] == true)
                {
                    var remaining = Math.Max(0, (int?)response["retryAfterSeconds"] ?? 0);
                    if (route == PullRoute && remaining > 0)
                    {
                        lock (Sync) { CheckOperation(); _nextPullUtc = DateTime.UtcNow.AddSeconds(remaining); }
                        throw new ServerWorkbenchException("已有译文更新过于频繁，请等待 " + remaining + " 秒。", false);
                    }
                    throw new ServerWorkbenchException((string)response["error"] ?? "请求过于频繁，请稍后重试。", false);
                }
                // Catalog is a plain snapshot; other operations return an explicit ok flag.
                if (route == CatalogRoute && response["revision"] != null && response["ok"] == null) return response;
                if ((bool?)response["ok"] != true)
                {
                    if ((bool?)response["unauthorized"] == true)
                        PublishOperationState(() =>
                        {
                            _isAdmin = false;
                            _snapshot = null;
                            _catalogDue = _webDue = false;
                            Index.Observe(null, DateTime.UtcNow);
                            _staleCatalog = false;
                        });
                    var error = new ServerWorkbenchException((string)response["error"] ?? "SimpleTranslatorCS 拒绝了请求。",
                        (bool?)response["unauthorized"] == true, (bool?)response["jobMissing"] == true);
                    if (!error.Unauthorized && !error.JobMissing && SupportsIndex)
                    {
                        if ((bool?)response["conflict"] == true)
                            PublishOperationState(() => _staleCatalog = true);
                        else if (response["indexPending"]?.Type == JTokenType.Boolean)
                        {
                            var status = SourceIndexStatus.Read(response, true);
                            if (status?.Ready == false)
                            {
                                error.IndexUnavailable = status;
                                ObserveIndex(status);
                            }
                        }
                    }
                    throw error;
                }
                return response;

            }
        }

        internal static ServerWorkbenchSnapshot ParseSnapshot(string json) => ParseSnapshot(JObject.Parse(json));

        private static ServerWorkbenchSnapshot ParseSnapshot(JObject root)
        {
            if ((bool?)root["ok"] == false)
                throw new InvalidOperationException((string)root["error"] ?? "服务端目录读取失败。");
            var revision = (string)root["revision"];
            if (string.IsNullOrWhiteSpace(revision))
                throw new InvalidOperationException("服务端目录缺少修订号。");
            var snapshot = new ServerWorkbenchSnapshot
            {
                Revision = revision,
                SourceIndex = SourceIndexStatus.Read(root, SupportsIndex),
                GeneratedAt = (string)root["generatedAt"] ?? string.Empty,
                ProtectedCount = (int?)root["protectedCount"] ?? 0,
                LocalCount = (int?)root["localCount"] ?? 0,
                RestartRequired = (bool?)root["restartRequired"] == true
            };
            var entries = root["entries"] as JArray;
            if (entries == null) throw new InvalidOperationException("服务端目录缺少 entries。");
            foreach (var token in entries.OfType<JObject>())
            {
                var id = (string)token["id"];
                var english = (string)token["english"];
                var origin = (string)token["origin"];
                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(english)
                    || (origin != "base" && origin != "mod"))
                    continue;
                var group = (string)token["sourceGroup"] ?? (origin == "base" ? "base-game" : "unassigned-mod");
                var field = (string)token["field"] ?? id.Substring(id.LastIndexOf(' ') + 1);
                var decision = TranslationFoundation.TextEligibility.Decide(english, field);
                var manual = (bool?)token["manualOnly"] == true || !decision.Allows(true);
                if (!manual && !decision.Automatic) snapshot.CountAiOnly(group);
                if (manual) snapshot.CountManual(group);
                snapshot.Entries.Add(new ServerWorkbenchEntry
                {
                    Id = id,
                    Domain = (string)token["domain"] ?? "unknown",
                    ManualOnly = manual, AiOnly = !manual && !decision.Automatic, Field = field,
                    Origin = origin,
                    SourceGroup = group,
                    SourceGroupName = (string)token["sourceGroupName"] ?? (origin == "base" ? "原版游戏 / 未归属" : "未归属 Mod"),
                    English = english,
                    Chinese = (string)token["chinese"] ?? string.Empty
                });
                snapshot.EntryCountsBySource.TryGetValue(group, out var count);
                snapshot.EntryCountsBySource[group] = count + 1;
            }
            var groups = root["sourceGroups"] as JArray;
            if (groups != null)
                foreach (var token in groups.OfType<JObject>())
                {
                    var id = (string)token["id"];
                    if (string.IsNullOrWhiteSpace(id)) continue;
                    snapshot.SourceGroups.Add(new ServerWorkbenchSourceGroup
                    {
                        Id = id,
                        Name = (string)token["name"] ?? id,
                        Kind = (string)token["kind"] ?? "mod",
                        EntryCount = (int?)token["entryCount"] ?? 0
                    });
                }
            if (snapshot.SourceGroups.Count == 0)
                snapshot.SourceGroups.AddRange(snapshot.Entries.GroupBy(entry => entry.SourceGroup)
                    .Select(group => new ServerWorkbenchSourceGroup
                    {
                        Id = group.Key, Name = group.First().SourceGroupName,
                        Kind = group.First().Origin, EntryCount = group.Count()
                    }));
            var files = root["files"] as JArray;
            if (files != null)
                foreach (var token in files.OfType<JObject>())
                    snapshot.Files.Add(new ServerWorkbenchFile
                    {
                        Path = (string)token["path"] ?? string.Empty,
                        Kind = (string)token["kind"] ?? "manual",
                        Enabled = (bool?)token["enabled"] == true,
                        EntryCount = (int?)token["entryCount"] ?? 0,
                        BaselineKnown = (bool?)token["baselineKnown"] == true,
                        ChangedCount = (int?)token["changedCount"] ?? 0,
                        RequiresRestart = (bool?)token["requiresRestart"] == true
                    });
            return snapshot;
        }
    }
}
