using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace ConfigurationManagerZhCn
{
    internal static partial class TranslationPanel
    {
        private static ServerWorkbenchEntry _inlineEntry;
        private static TranslationExchange _inlinePack;
        private static string _inlineText = "", _inlineSearch = "";
        private static int _inlineIndex;
        private static bool _reviewOnly, _lastReviewOnly;
        private static ServerWorkbenchSnapshot _inlineSnapshot;
        private static string _inlineFilter;
        private static HashSet<string> _inlineGroups;
        private static List<ServerWorkbenchEntry> _inlineMatches;

        private static bool ConfirmDraftRevision(TranslationExchange pack, ServerWorkbenchSnapshot snapshot,
            Func<IEnumerable<string>> selected = null)
        {
            if (_sourceBlockedForLayout || pack.PlayerOnly != _playerForLayout || pack.Generation != _apiServerGeneration) return false;
            if (pack.Revision == snapshot.Revision) return true;
            DrawNotice("目录已更新。请重新核对来源与英文，已填写的译文仍保留。", true);
            if (GUILayout.Button("核对缺译资格并确认使用新目录")) RunUiAction(() =>
            {
                if (pack.MatchesCatalog(snapshot, selected?.Invoke() ?? pack.Server.Select(row => row.Id)))
                {
                    pack.AcceptRevision(snapshot.Revision);
                    SetStatus("英文、来源与缺译资格一致。请确认译文后再提交。");
                }
                else SetStatus("有条目已移除、已有中文或来源、原文发生变化。请保留译文并重新选择。");
                RequestGuiRefresh();
            });
            return false;
        }

        private static void DrawInlineTranslation(ServerWorkbenchSnapshot snapshot, bool admin)
        {
            GUILayout.Label("直接填写译文", TranslationPanelTheme.Section);
            var dirty = !string.IsNullOrWhiteSpace(_inlineText);
            GUI.enabled = !_jobRunningForLayout && !dirty;
            _reviewOnly = TranslationPanelTheme.Toggle(_reviewOnly, Content("只看待核对", "查看来源冲突或缺少英文的原文。"));
            GUILayout.Label("搜索原文或编号", TranslationPanelTheme.Muted);
            var search = GUILayout.TextField(_inlineSearch, 120);
            if (search != _inlineSearch) { _inlineSearch = search; _inlineIndex = 0; }
            if (_lastReviewOnly != _reviewOnly || !ReferenceEquals(_inlineSnapshot, snapshot) || _inlineFilter != search || !_inlineGroups.SetEquals(ServerSourceSelection))
            {
                var keepId = _inlineFilter == search && _lastReviewOnly == _reviewOnly ? _inlineEntry?.Id : null;
                if (_lastReviewOnly != _reviewOnly) _inlineIndex = 0;
                _lastReviewOnly = _reviewOnly;
                _inlineSnapshot = snapshot;
                _inlineFilter = search;
                _inlineGroups = new HashSet<string>(ServerSourceSelection, StringComparer.OrdinalIgnoreCase);
                _inlineMatches = snapshot.Entries.Where(entry => _inlineGroups.Contains(entry.SourceGroup) && (!_reviewOnly || entry.ManualOnly) &&
                    (entry.English.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                     entry.Id.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0)).OrderBy(entry => entry.ManualOnly).ToList();
                if (keepId != null) _inlineIndex = Math.Max(0, _inlineMatches.FindIndex(row => row.Id == keepId));
            }
            var entries = _inlineMatches;
            if (entries.Count == 0 && !dirty)
            {
                GUI.enabled = true;
                GUILayout.Label("没有匹配的缺译文本。请调整搜索词或返回选择来源。", TranslationPanelTheme.Muted);
                return;
            }
            _inlineIndex = Math.Max(0, Math.Min(_inlineIndex, entries.Count - 1));
            GUILayout.BeginHorizontal();
            var index = _inlineIndex;
            GUI.enabled = !_jobRunningForLayout && !dirty && index > 0;
            if (GUILayout.Button("上一条")) _inlineIndex--;
            GUILayout.Label(entries.Count == 0 ? "已保留草稿" : (index + 1) + " / " + entries.Count, TranslationPanelTheme.Muted);
            GUI.enabled = !_jobRunningForLayout && !dirty && index + 1 < entries.Count;
            if (GUILayout.Button("下一条")) _inlineIndex++;
            GUILayout.EndHorizontal();
            if (!dirty && (_inlineEntry != entries[index] || _inlinePack?.Revision != snapshot.Revision))
            {
                _inlineEntry = entries[index];
                _inlinePack = new TranslationExchange { Revision = snapshot.Revision, PlayerOnly = _playerForLayout, Generation = _apiServerGeneration };
                _inlinePack.Server.Add(_inlineEntry);
            }
            GUI.enabled = true;
            var pack = _inlinePack;
            var entryToSave = _inlineEntry;
            if (entryToSave == null || pack == null) return;
            GUILayout.Label(Content(entryToSave.SourceGroupName + " · " + (entryToSave.Field ?? "正文") +
                (entryToSave.ManualOnly ? " · 需核对" : ""), entryToSave.Id), TranslationPanelTheme.Muted);
            GUILayout.Label(entryToSave.English, TranslationPanelTheme.Notice);
            var inScope = entries.Any(row => row.Id == entryToSave.Id && row.English == entryToSave.English);
            var current = ConfirmDraftRevision(pack, snapshot) && inScope;
            if (!inScope) DrawNotice("此条已不在所选范围内，请核对来源与原文。", true);
            GUI.enabled = !_jobRunningForLayout;
            _inlineText = GUILayout.TextArea(_inlineText, GUILayout.MinHeight(64f));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("清空草稿")) { _inlineText = ""; _inlineEntry = null; RequestGuiRefresh(); }
            GUI.enabled = current && !_jobRunningForLayout && !string.IsNullOrWhiteSpace(_inlineText);
            var label = admin ? _serverCapabilitiesForLayout.FikaDetected ? "发布给全服" : "保存到游戏" : "提交给服主审核";
            if (GUILayout.Button(label, TranslationPanelTheme.Primary))
                RunUiAction(() =>
                {
                    var text = TranslationSafety.Validate(_inlineText, PlayerItem(entryToSave));
                    var values = new Dictionary<string, string> { [entryToSave.Id] = text };
                    Func<Task<string>> save = async () =>
                    {
                        var result = await ServerWorkbenchClient.SubmitManualAsync(pack, values, false).ConfigureAwait(false);
                        ServerWorkbenchClient.PublishOperationState(() =>
                        {
                            if (_inlinePack == pack) { _inlineText = ""; _inlineEntry = null; }
                        });
                        return result;
                    };
                    if (admin) RequestServerWrite(label, TrimForReview(text), save);
                    else StartServerOperation(label, save);
                });
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        private sealed class PlayerDraft
        {
            internal TranslationExchange Pack;
            internal readonly Dictionary<string, string> Values = new Dictionary<string, string>(StringComparer.Ordinal);
            internal bool Submitted;
        }

        private static PlayerDraft _playerDraft, _playerDraftForLayout;
        private static readonly string[] PlayerSteps = { "选择来源", "本机平台", "确认试译", "校对与投稿" };

        private static void DrawPlayerGuide(ServerWorkbenchSnapshot snapshot, bool ai)
        {
            var count = snapshot.CountAutomatic(ServerSourceSelection, ai);
            var platform = ai ? _plugin.AiProvider.Value : _plugin.MachineProvider.Value;
            var draft = _playerDraftForLayout;
            var issue = ai ? ApiPlatformIssue(null) : ClientMachineIssue();
            var summaries = new[] { count + " 条可投稿", platform, "只在本机生成候选",
                draft == null ? "提交后等待服主审核" : draft.Submitted ? "已收到服务端回执" : "有待校对的候选" };
            DrawGuideCards(PlayerSteps, summaries, ai ? _apiGuideStep : _guideStep,
                step => { if (ai) SetApiGuideStep(step); else SetGuideStep(step); }, step =>
            {
                if (step == 0)
                {
                    DrawServerRangeSelection(snapshot);
                    SetFooterAction("设置本机平台", () => { if (ai) SetApiGuideStep(1); else SetGuideStep(1); }, count > 0);
                }
                else if (step == 1)
                {
                    if (ai) DrawAiSettings(); else DrawMachineSettings();
                    if (issue != null) GUILayout.Label(issue, TranslationPanelTheme.Muted);
                    SetFooterAction("核对原文", () => { if (ai) SetApiGuideStep(2); else SetGuideStep(2); }, count > 0 && issue == null);
                }
                else if (step == 2)
                {
                    GUILayout.Label("将原文发送到 " + platform + "，可能计费。生成的候选需另行确认投稿。", TranslationPanelTheme.Muted);
                    foreach (var entry in snapshot.Entries.Where(e => !e.ManualOnly && (ai || !e.AiOnly) && ServerSourceSelection.Contains(e.SourceGroup)).Take(ApiTrialSize))
                        GUILayout.Label(TrimForReview(entry.English), TranslationPanelTheme.Notice);
                    if (draft != null && !draft.Submitted) DrawNotice("请先到第 4 步处理已生成的候选。", false);
                    if (issue != null) DrawNotice(issue, true);
                    GUI.enabled = !_sourceBlockedForLayout && !_jobRunningForLayout && count > 0 && issue == null &&
                        (draft == null || draft.Submitted) && (!ai || !_plugin.AiStopped.Value);
                    if (GUILayout.Button("在本机试译 " + Math.Min(ApiTrialSize, count) + " 条", TranslationPanelTheme.Primary))
                        StartPlayerTranslation(snapshot, ai, ApiTrialSize);
                    if (count > ApiTrialSize && GUILayout.Button("在本机翻译 " + Math.Min(30, count) + " 条"))
                        StartPlayerTranslation(snapshot, ai, 30);
                    GUI.enabled = true;
                }
                else DrawPlayerDraft(draft);
            });
        }

        private static void DrawPlayerDraft(PlayerDraft draft)
        {
            if (draft == null || draft.Submitted)
            {
                GUILayout.Label(Content(draft == null ? "暂无候选译文" : "已收到回执", "试译后可校对并提交，投稿后可在服务端操作中查询审核进度。"), TranslationPanelTheme.Muted);
                if (draft != null) DrawServerContributionReceipt(_serverCapabilitiesForLayout);
                return;
            }
            GUILayout.Label(Content("校对候选 · 投稿间隔 60 秒", "清空译文即可跳过该条。"), TranslationPanelTheme.Caption);
            GUI.enabled = !_jobRunningForLayout;
            var index = 0;
            foreach (var entry in draft.Pack.Server)
            {
                GUILayout.BeginVertical(TranslationPanelTheme.Inset);
                GUILayout.Label((++index) + " / " + draft.Pack.Server.Count + "    ·    " + entry.SourceGroupName, TranslationPanelTheme.Caption);
                GUILayout.Label(entry.English, GUILayout.MinWidth(0f));
                draft.Values[entry.Id] = GUILayout.TextArea(draft.Values[entry.Id], GUILayout.MinHeight(52f));
                GUILayout.EndVertical();
            }
            var selected = draft.Values.Count(pair => !string.IsNullOrWhiteSpace(pair.Value));
            var ready = !_jobRunningForLayout && selected > 0 && ConfirmDraftRevision(draft.Pack, _serverSnapshotForLayout,
                () => draft.Values.Where(pair => !string.IsNullOrWhiteSpace(pair.Value)).Select(pair => pair.Key));
            SetFooterAction("提交 " + selected + " 条审核", () =>
                StartServerOperation("提交候选译文", async () =>
                {
                    var values = new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach (var entry in draft.Pack.Server)
                        if (!string.IsNullOrWhiteSpace(draft.Values[entry.Id]))
                            values[entry.Id] = TranslationSafety.Validate(draft.Values[entry.Id], PlayerItem(entry), draft.Values[entry.Id] == entry.English);
                    var message = await ServerWorkbenchClient.SubmitManualAsync(draft.Pack, values, true).ConfigureAwait(false);
                    ServerWorkbenchClient.PublishOperationState(() => draft.Submitted = true);
                    return message;
                }), ready);
            GUI.enabled = !_jobRunningForLayout;
            if (GUILayout.Button("放弃这批本机候选")) { _playerDraft = null; RequestGuiRefresh(); }
            GUI.enabled = true;
        }

        internal static TranslationWorkItem PlayerItem(ServerWorkbenchEntry entry) => new TranslationWorkItem
        {
            Id = entry.Id, Kind = "ServerGameText", PluginGuid = entry.SourceGroup, PluginName = entry.SourceGroupName,
            GameDomain = entry.Domain, Field = entry.Field ?? (entry.Id.Contains(" ") ? entry.Id.Substring(entry.Id.LastIndexOf(' ') + 1) : "text"),
            Source = entry.English, Context = entry.Domain + " · " + entry.Id
        };

        private static void StartPlayerTranslation(ServerWorkbenchSnapshot snapshot, bool ai, int limit)
        {
            if (IsJobRunning() || ServerWorkbenchClient.SourceBlocked || !ServerWorkbenchClient.FikaPlayer || (ai && !CanStartApi()) ||
                !ServerTranslationFeature.IsCurrentConnection(_apiServerGeneration) || !ReferenceEquals(snapshot, ServerWorkbenchClient.Snapshot)) return;
            var pack = new TranslationExchange { Revision = snapshot.Revision, PlayerOnly = true, Generation = _apiServerGeneration };
            pack.Server.AddRange(snapshot.Entries.Where(e => ServerSourceSelection.Contains(e.SourceGroup) && !e.ManualOnly && PlayerItem(e).CanRequest(ai: ai)).Take(limit));
            if (pack.Server.Count == 0) return;
            BeginJob("正在本机生成投稿候选", pack.Server.Count, paid: ai, localDeadline: true);
            if (ai) SetApiGuideStep(3); else SetGuideStep(3);
            _playerDraft = null;
            _job = TranslateCandidatesAsync(pack, ai, _cancellation.Token);
        }

        private static async Task TranslateCandidatesAsync(TranslationExchange pack, bool ai, CancellationToken token)
        {
            var lifecycle = _lifecycleGeneration;
            try
            {
                using (ServerWorkbenchClient.BeginOperation(token))
                {
                    var items = pack.Server.Select(PlayerItem).ToList();
                    var result = ai
                        ? await TranslationClients.TranslateAiAsync(items, TranslationProviderCatalog.GetAiProvider(_plugin.AiProvider.Value),
                            _plugin.AiEndpoint.Value, _plugin.AiModel.Value, _aiApiKey, _plugin.TargetLanguage.Value, _plugin.AiExtraPrompt.Value,
                            _plugin.AiBatchSize.Value, _plugin.AiMaxInputCharacters.Value, 0,
                            _plugin.RequestTimeoutSeconds.Value, UpdateProgress, token, ShowTranslationActivity, CurrentAiOptions()).ConfigureAwait(false)
                        : await TranslationClients.TranslateMachineAsync(items, TranslationProviderCatalog.GetMachineProvider(_plugin.MachineProvider.Value),
                            _plugin.MachineEndpoint.Value, _machineApiKey, _machineAppId, _plugin.MachineRegion.Value,
                            _plugin.MachineSourceLanguage.Value, _plugin.MachineTargetLanguage.Value, _plugin.MachineBatchSize.Value,
                            _plugin.RequestTimeoutSeconds.Value, UpdateProgress, token).ConfigureAwait(false);
                    var draft = new PlayerDraft { Pack = pack };
                    foreach (var entry in pack.Server)
                        draft.Values[entry.Id] = result.Values.TryGetValue(entry.Id, out var value) ? value : "";
                    ServerWorkbenchClient.PublishOperationState(() =>
                    {
                        if (lifecycle != _lifecycleGeneration || !ServerWorkbenchClient.FikaPlayer) return;
                        _playerDraft = draft;
                        SetStatus("生成 " + result.Values.Count + " 条候选，待补 " + (items.Count - result.Values.Count) + " 条。尚未投稿。" + result.StopReason);
                    });
                }
            }
            catch (OperationCanceledException) { if (lifecycle == _lifecycleGeneration) SetStatus("本机翻译已停止，尚未投稿。"); }
            catch (Exception ex) { if (lifecycle == _lifecycleGeneration) SetStatus("本机翻译失败，尚未投稿。" + ex.Message); }
        }
    }
}
