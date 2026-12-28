using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace ConfigurationManagerZhCn
{
    internal static partial class TranslationPanel
    {
        private static bool _openServerRequested;
        private static bool _startVisible = true, _startForLayout, _playerForLayout;

        // Keep window geometry and preview rows stable between Layout and Repaint.
        private static bool _wideRequested, _splitForLayout;
        private static float _wideProgress, _wideTick;
        private static float MainWidth => _splitForLayout ? (_drawerRect.width - 48f) * 0.59f : _drawerRect.width - 32f;
        private static Vector2 _sideScroll;
        private static ServerWorkbenchSnapshot _previewSource;
        private static readonly HashSet<string> PreviewGroups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static ServerWorkbenchEntry[] _previewRows = Array.Empty<ServerWorkbenchEntry>();
        private static int _sideIndex;

        private static void SyncSidePreview()
        {
            _sideIndex = _editorIndex;
            var snapshot = _splitForLayout && !_startForLayout && !_serverLockedForLayout ? _serverSnapshotForLayout : null;
            if (ReferenceEquals(snapshot, _previewSource) && (snapshot == null || PreviewGroups.SetEquals(ServerSourceSelection))) return;
            _previewSource = snapshot;
            _sideScroll = Vector2.zero;
            PreviewGroups.Clear();
            PreviewGroups.UnionWith(ServerSourceSelection);
            _previewRows = snapshot == null ? Array.Empty<ServerWorkbenchEntry>() :
                snapshot.Entries.Where(e => PreviewGroups.Contains(e.SourceGroup)).Take(ApiTrialSize).ToArray();
        }

        private static void DrawSidePreview()
        {
            var width = _drawerRect.width - MainWidth - 48f;
            GUILayout.BeginVertical(GUILayout.Width(width), GUILayout.ExpandHeight(true));
            _sideScroll = GUILayout.BeginScrollView(_sideScroll, false, false, GUILayout.ExpandHeight(true));
            GUILayout.BeginVertical(GUILayout.Width(width - 22f));
            if (_startForLayout)
            {
                GUILayout.Label("工作区", TranslationPanelTheme.Section);
                GUILayout.Label(Content("F12 插件设置 · " + _snapshots.Count + " 个插件", "编辑插件设置名、说明、选项和自定义控件"), TranslationPanelTheme.Inset);
                GUILayout.Label(Content("服务端文本 · " + ServerRoleLabel,
                    ServerTranslationFeature.DomainTooltip), TranslationPanelTheme.Inset);
                if (!_toolsForLayout && _snapshots.Count > 0) DrawAuxiliaryTools();
                GUILayout.Label("快捷配色", TranslationPanelTheme.Section);
                GUILayout.BeginHorizontal();
                foreach (var index in new[] { 0, 3, 4 })
                {
                    var name = WorkbenchAppearance.Presets[index];
                    if (GUILayout.Button(name, _plugin.Appearance.Preset.Value == name ?
                        TranslationPanelTheme.Selected : GUI.skin.button, GUILayout.MinWidth(0f)))
                    {
                        _plugin.Appearance.Preset.Value = name;
                        _colorDraft = null;
                        RequestGuiRefresh();
                    }
                }
                GUILayout.EndHorizontal();
            }
            else if (_domain == WorkbenchDomain.ServerGameText)
            {
                GUILayout.Label("服务端游戏文本", TranslationPanelTheme.Title);
                if (_previewSource != null && !_methodForLayout && _serverAdminForLayout &&
                    _selectedTab == 3 && !_reviewPublishedForLayout)
                {
                    GUILayout.Label("玩家投稿  ·  本页 " + _serverPending.Count + " 条", TranslationPanelTheme.Section);
                    foreach (var entry in _serverPending)
                        DrawPreviewCard((entry.Stale ? "过期 · " : "待审 · ") + entry.Player, entry.Source);
                }
                else if (_previewSource != null && !_methodForLayout && _serverAdminForLayout && _selectedTab == 3)
                {
                    GUILayout.Label("已有译文  ·  本页 " + _serverReviewPage.Entries.Count + " 条", TranslationPanelTheme.Section);
                    foreach (var entry in _serverReviewPage.Entries)
                        DrawPreviewCard(entry.Id, entry.Translation);
                }
                else if (_previewSource != null && !_methodForLayout && _serverAdminForLayout && _selectedTab == 4)
                {
                    GUILayout.Label("译文文件    /    " + _previewSource.Files.Count, TranslationPanelTheme.Title);
                    foreach (var file in _previewSource.Files.Take(10))
                        DrawPreviewCard((file.Enabled ? "已启用" : "已停用") + " · " + file.EntryCount + " 条", file.Path);
                }
                else if (_readOnlyPlayerForLayout)
                    DrawPreviewCard("玩家 · 只读", "更新已发布译文  /  查询我的回执");
                else if (_previewSource == null)
                    DrawPreviewCard(_sourceBlockedForLayout ? "来源索引" : "读取游戏文本",
                        _sourceBlockedForLayout ? _indexMessageForLayout : "请先验证权限并读取可用文本。");
                else
                {
                    GUILayout.Label(Content(_serverAdminForLayout ? "管理员 · 正式译文" : "玩家 · 待审草稿",
                        _serverAdminForLayout ? "服务端试译也会保存合格结果，开始前请核对范围。" :
                        "提交后由服主审核，批准后才生效。"), TranslationPanelTheme.Inset);
                    GUILayout.Label("所选范围  ·  " + _previewSource.CountEntries(PreviewGroups) + " 条", TranslationPanelTheme.Section);
                    GUILayout.Label("原文预览 · 最多显示前 5 条", TranslationPanelTheme.Muted);
                    foreach (var entry in _previewRows) DrawPreviewCard(entry.SourceGroupName, entry.English);
                }
            }
            else if (_snapshots.Count == 0)
                GUILayout.Label("等待插件设置加载", TranslationPanelTheme.Muted);
            else if (_selectedTab == 3)
            {
                GUILayout.Label(Content("生效顺序", "关闭某层只影响显示，不删除译文文件。"), TranslationPanelTheme.Title);
                DrawCompactLayerStatus(_plugin.EnableManualTranslation, "人工译文", "优先使用人工覆盖与已有词典。", true);
                DrawCompactLayerStatus(_plugin.EnableAiTranslation, "AI 译文", "补充缺少人工译文的字段。", false);
                DrawCompactLayerStatus(_plugin.EnableMachineTranslation, "机器翻译", "补全其余字段。未命中时保留原文。", false);
            }
            else if (_selectedTab == 4)
            {
                GUILayout.Label("原文变化    /    " + _changes.Count, TranslationPanelTheme.Title);
                if (_changes.Count == 0) DrawPreviewCard(_snapshots[_pluginIndex].PluginName,
                    _hasBaseline ? "与基准一致。" : "尚未建立原文基准。");
                foreach (var change in _changes.Take(8))
                    DrawPreviewCard(change.State + " · " + change.Context, change.NewSource ?? change.OldSource);
            }
            else if (_selectedTab == 1 || _selectedTab == 2 && !_machineWeb)
            {
                GUILayout.Label("所选范围", TranslationPanelTheme.Title);
                GUILayout.Label(Content(_batchPlan.SelectedPlugins + " 个插件 · " + _batchPlan.TotalItems + " 条待译",
                    "只翻译显示文字。实际配置值保持不变。"), TranslationPanelTheme.Inset);
                GUILayout.Label("原文预览 · 最多显示前 5 条", TranslationPanelTheme.Section);
                foreach (var item in _batchPlan.Targets.SelectMany(target => target.Items).Take(ApiTrialSize))
                    DrawPreviewCard(item.Context, item.Source);
            }
            else
            {
                GUILayout.Label(_snapshots[_pluginIndex].PluginName, TranslationPanelTheme.Title);
                var count = _editorItems.Count;
                GUILayout.Label("插件原文  ·  " + count + " 条", TranslationPanelTheme.Section);
                var start = Math.Max(0, Math.Min(_sideIndex - 3, count - 8));
                for (var i = start; i < Math.Min(start + 8, count); i++)
                {
                    var item = _editorItems[i];
                    if (_overviewForLayout || _selectedTab != 0) DrawPreviewCard(item.Context, item.Source);
                    else
                    {
                        GUILayout.Label(item.Context, TranslationPanelTheme.Muted);
                        GUI.enabled = !_jobRunningForLayout;
                        if (GUILayout.Button(TrimForReview(item.Source), i == _sideIndex ?
                            TranslationPanelTheme.SelectedPlugin : TranslationPanelTheme.PluginButton,
                            GUILayout.MinHeight(36f), GUILayout.MinWidth(0f)))
                            QueuePluginPicker(() => GuardEditorNavigation(() =>
                            {
                                ApplyEditorItem(item);
                                SetGuideStep(1);
                            }, () => _editorItems.Any(target => target.Id == item.Id && target.PluginGuid == item.PluginGuid)));
                        GUI.enabled = true;
                    }
                }
            }
            GUILayout.EndVertical();
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
        }

        private static void DrawPreviewCard(string heading, string text)
        {
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(heading ?? "", TranslationPanelTheme.Section);
            GUILayout.Label(TrimForReview(text) ?? "", GUILayout.MinWidth(0f));
            GUILayout.EndVertical();
        }

        private static void DrawStartPage()
        {
            DrawAutomaticLabels();
            if (_snapshots.Count == 0) DrawStartWizardCompact();
            else DrawStartStatusCompact();
        }

        private static void DrawAutomaticLabels()
        {
            var english = _plugin.DisplayMode.Value == LocalizationDisplayMode.English;
            var enabled = _plugin.EnableMachineTranslation.Value && !english;
            var mode = _plugin.OfflineTranslation.Value;
            var next = mode;
            GUILayout.BeginVertical(TranslationPanelTheme.Inset);
            GUILayout.BeginHorizontal();
            GUILayout.Label(Content("F12 自动补译", "仅补充缺少译文的插件设置。不会写入汉化文件、发起付费请求或提交到服务器。"), TranslationPanelTheme.Section);
            var status = english ? "仅英文" : !enabled ? "机翻层已关" : mode == OfflineMode.LocalModel ? OfflineLabels.Status :
                mode == OfflineMode.Dictionary ? "离线词库" : "已关闭";
            GUILayout.Label(Content(status, "本机模型不可用时自动使用内置词库。再次点击本机模型可重新连接。"),
                TranslationPanelTheme.SingleLine, GUILayout.MinWidth(0f));
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUI.enabled = !_jobRunningForLayout && enabled;
            if (NavButton("关闭", "仅显示已有译文。", mode == OfflineMode.Off)) next = OfflineMode.Off;
            if (NavButton("内置词库", "离线匹配常见设置，不访问网络。", mode == OfflineMode.Dictionary)) next = OfflineMode.Dictionary;
            var model = NavButton("本机模型", "需自行运行 LibreTranslate。简短英文将发往 127.0.0.1:5000，结果仅本次游戏有效。", mode == OfflineMode.LocalModel);
            if (model) next = OfflineMode.LocalModel;
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
            if (next != mode) _plugin.OfflineTranslation.Value = next;
            else if (model && OfflineLabels.Unavailable)
            {
                OfflineLabels.Configure(OfflineMode.LocalModel);
                RequestManagerRefresh();
            }
        }

        private static void DrawStartWizardCompact()
        {
            GUILayout.Label(Content("等待插件设置加载", "打开 ConfigurationManager 并展开插件设置，收集可编辑文本。"), TranslationPanelTheme.Inset);
            GUILayout.Label("工作区", TranslationPanelTheme.Caption);
            GUI.enabled = !_jobRunningForLayout;
            if (GUILayout.Button(Content("F12 插件设置", "选择翻译方式和待翻译插件"), TranslationPanelTheme.Primary))
                NavigateClient(0, overview: true);
            GUI.enabled = !_jobRunningForLayout && _serverAvailableForLayout;
            if (GUILayout.Button(Content("服务端游戏文本", ServerTranslationFeature.DomainTooltip), TranslationPanelTheme.SecondaryAction))
                GuardEditorNavigation(OpenServerWorkspace);
            GUI.enabled = true;
            DrawAuxiliaryTools();
        }

        private static void DrawStartStatusCompact()
        {
            var snapshot = _snapshots[Mathf.Clamp(_pluginIndex, 0, _snapshots.Count - 1)];
            TranslationInventory inventory;
            if (!Inventories.TryGetValue(snapshot.Guid, out inventory)) inventory = JsoncLocalization.GetInventory(snapshot);
            DrawCompactCurrentPlugin();
            if (inventory.Error != null) DrawNotice(inventory.Error, true);

            GUILayout.Label("当前译文层", TranslationPanelTheme.Section);
            DrawCompactLayerStatus(_plugin.EnableManualTranslation, "人工译文", "人工译文优先于其他层。点击切换显示。", true);
            DrawCompactLayerStatus(_plugin.EnableAiTranslation, "AI 译文", "保存的 AI 译文用于补充人工层未覆盖的文本。点击切换显示。", false);
            DrawCompactLayerStatus(_plugin.EnableMachineTranslation, "机器翻译", "机翻用于补齐剩余文本。点击切换显示。", false);

            if (_changes.Count > 0)
            {
                GUILayout.BeginVertical(TranslationPanelTheme.Notice);
                GUI.enabled = !_jobRunningForLayout;
                if (GUILayout.Button(Content("检查原文变化 · " + _changes.Count + " 条 ›", "核对原文后再决定是否重翻或确认移除。"), TranslationPanelTheme.SecondaryAction))
                    NavigateClient(4);
                GUI.enabled = true;
                GUILayout.EndVertical();
            }
            if (!_splitForLayout) DrawAuxiliaryTools();
        }

        private static void DrawCompactLayerStatus(BepInEx.Configuration.ConfigEntry<bool> entry, string label, string tooltip, bool primary)
        {
            GUILayout.BeginHorizontal(TranslationPanelTheme.Inset);
            var value = TranslationPanelTheme.Toggle(entry.Value, Content((entry.Value ? "●　" : "○　") + label, tooltip), GUILayout.ExpandWidth(true));
            if (value != entry.Value) { entry.Value = value; RequestGuiRefresh(); }
            GUILayout.Label(entry.Value ? "已启用" : "已关闭", entry.Value && primary ? TranslationPanelTheme.ConnectionStatus : TranslationPanelTheme.Muted,
                GUILayout.Width(64f));
            GUILayout.EndHorizontal();
        }

        private static void DrawIndexProgress()
        {
            DrawNotice(_indexMessageForLayout, _sourceBlockedForLayout);
            if (_indexProgressForLayout.HasValue) DrawMeter(_indexProgressForLayout.Value);
        }

        private static void OpenServerWorkspace()
        {
            if (!_serverAvailableForLayout) return;
            _appearanceOpen = _compactToolsOpen = _startVisible = _overviewRequested = false;
            _openServerRequested = true;
            _sideScroll = _scroll = Vector2.zero;
            SelectDomain(WorkbenchDomain.ServerGameText);
            RequestGuiRefresh();
        }

        private static void SyncServerStart(bool server)
        {
            if (!_openServerRequested) return;
            _openServerRequested = false;
            if (!server) return;
            _requestedApiGuideStep = _requestedGuideStep = 0;
            var local = _localSoloForLayout && !_serverAdminForLayout;
            _quickManualPending = _localSoloForLayout;
            if (!_serverLockedForLayout && (local || _serverAdminForLayout || _playerForLayout || !_serverCapabilitiesForLayout.WriteAuthRequired))
            {
                _chooseServerMethod = !_localSoloForLayout;
                _requestedTab = _serverAdminForLayout ? 0 : 2;
                StartServerRefresh(local);
            }
            else _showServerAdminForm = !_readOnlyPlayerForLayout;
        }

        private static bool _chooseServerMethod, _methodForLayout, _quickManualPending;

        internal static bool CanStartSoloEditor(bool local, bool admin, int tab, bool blocked,
            ServerWorkbenchSnapshot snapshot, IEnumerable<string> selection)
        {
            return local && admin && tab == 0 && !blocked && snapshot != null && snapshot.Entries.Count > 0 &&
                snapshot.SourceGroups.Count(group => group.EntryCount > 0) == 1 &&
                snapshot.CountEntries(selection) > 0;
        }
        private static void ChooseServerMethod(int tab)
        {
            _quickManualPending = false;
            _showServerConnection = false;
            _chooseServerMethod = false;
            _requestedTab = tab;
            _requestedApiGuideStep = _requestedGuideStep = 0;
            _scroll = Vector2.zero;
            RequestGuiRefresh();
        }

        private static void OpenContributionReview()
        {
            _reviewPublished = _showServerConnection = false;
            _chooseServerMethod = false;
            _requestedTab = 3;
            _scroll = Vector2.zero;
            RefreshContributions();
            RequestGuiRefresh();
        }

        internal static string[] TrialEntryIds(ServerWorkbenchSnapshot snapshot, string[] groups, bool ai = true) =>
            snapshot.Entries.Where(entry => !entry.ManualOnly && (ai || !entry.AiOnly) && groups.Contains(entry.SourceGroup, StringComparer.OrdinalIgnoreCase))
                .Take(ApiTrialSize).Select(entry => entry.Id).ToArray();

        private static void ConfirmServerTranslation(ServerWorkbenchSnapshot snapshot, bool ai, bool trial)
        {
            var groups = ServerSourceSelection.ToArray();
            var ids = trial ? TrialEntryIds(snapshot, groups, ai) : null;
            var count = ids?.Length ?? snapshot.CountAutomatic(groups, ai);
            if (count < 1 || IsJobRunning()) return;
            void Start()
            {
                if (!ReferenceEquals(snapshot, ServerWorkbenchClient.Snapshot) || !ServerSourceSelection.SetEquals(groups))
                { SetStatus("翻译范围已变化，请重新确认。"); return; }
                StartServerJob(snapshot, ai ? "ai" : "machine", false, ids);
            }
            if (_serverAdminForLayout && _serverCapabilitiesForLayout.FikaDetected)
            {
                if (!ServerWorkbenchClient.CanPublishFika(_apiServerGeneration, ServerWorkbenchClient.AdminKeyRevision)) return;
                _pendingServerPublish = new ServerPublishConfirmation
                {
                    Generation = _apiServerGeneration, KeyRevision = ServerWorkbenchClient.AdminKeyRevision,
                    Destination = _serverAddressForLayout?.GetLeftPart(UriPartial.Authority),
                    Details = (trial ? "试译" : "翻译") + "最多 " + count + " 条。服务端会调用翻译平台并发布合格译文，可能计费。",
                    StartJob = Start
                };
            }
            else Start();
            RequestGuiRefresh();
        }
    }
}
