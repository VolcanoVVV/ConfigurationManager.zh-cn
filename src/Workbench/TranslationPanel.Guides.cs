using System;
using UnityEngine;

namespace ConfigurationManagerZhCn
{
    internal static partial class TranslationPanel
    {
        private static readonly string[] ManualSteps = { "定位原文", "编辑与预览", "显示与文件" };
        private static readonly string[] MachineSteps = { "翻译范围", "翻译平台", "确认任务", "结果与显示" };
        private static readonly string[] WebMachineSteps = { "选定原文", "打开翻译网页", "回填译文", "结果与显示" };
        private static readonly string[] ServerManualSteps = { "选择来源", "填写译文", "应用与核查" };
        private static int _guideStep, _requestedGuideStep;
        private static bool? _requestedMachineWeb;
        private static bool _showGuideFields, _guideFieldsForLayout;
        private static bool _showServerConnection, _serverConnectionForLayout;
        private static bool _showServerClipboard, _serverClipboardForLayout;

        private static void SetGuideStep(int step)
        {
            _requestedGuideStep = step;
            RequestGuiRefresh();
        }

        private static void DrawGuideCards(string[] steps, string[] summaries, int activeStep, Action<int> select, Action<int> draw)
        {
            var enabled = GUI.enabled;
            activeStep = Math.Max(0, Math.Min(activeStep, steps.Length - 1));
            _stepStatus = "步骤 " + (activeStep + 1) + " / " + steps.Length;
            if (activeStep > 0)
                _previousStep = () => GuardEditorNavigation(() => select(activeStep - 1));
            var columns = GuideColumns(steps.Length, MainWidth);
            GUI.enabled = enabled && !_jobRunningForLayout;
            for (var first = 0; first < steps.Length; first += columns)
            {
                GUILayout.BeginHorizontal();
                for (var i = first; i < Math.Min(steps.Length, first + columns); i++)
                {
                    var label = _splitForLayout ? (i + 1) + "  " + steps[i] : steps[i];
                    if (GUILayout.Button(Content(label, summaries[i]), i == activeStep ? TranslationPanelTheme.ActiveStep : TranslationPanelTheme.Step,
                        GUILayout.MinWidth(0f), GUILayout.ExpandWidth(true)) && i != activeStep)
                    {
                        var step = i;
                        GuardEditorNavigation(() => select(step));
                    }
                }
                GUILayout.EndHorizontal();
            }
            GUI.enabled = enabled;
            DrawMeter((activeStep + _pageProgress) / steps.Length);
            GUILayout.BeginVertical(TranslationPanelTheme.Inset);
            draw(activeStep);
            GUILayout.EndVertical();
            GUI.enabled = enabled;
        }

        internal static int GuideColumns(int count, float mainWidth) =>
            count == 4 && mainWidth < 328f ? 2 : count;

        private static void DrawGuideNext(string label, int step, bool ready = true)
        {
            SetFooterAction(label, () => SetGuideStep(step), GUI.enabled && ready);
        }

        private static void DrawGuideFieldScope()
        {
            if (GUILayout.Button(_guideFieldsForLayout ? "收起字段范围" : "选择要翻译的字段"))
            {
                _showGuideFields = !_guideFieldsForLayout;
                RequestGuiRefresh();
            }
            if (_guideFieldsForLayout) DrawBatchFieldScope();
        }

        private static void DrawManualGuide()
        {
            var summaries = new[] { _snapshots[_pluginIndex].PluginName, "改一项，先看效果", "显示开关、保存位置" };
            DrawGuideCards(ManualSteps, summaries, _guideStep, SetGuideStep, step =>
            {
                if (step == 0)
                {
                    DrawPluginSelector(_snapshots);
                    DrawManualCapture();
                    DrawGuideNext("开始编辑", 1, _editorItems.Count > 0);
                    DrawExchange(false, null);
                }
                else if (step == 1)
                {
                    DrawManualEditor();
                }
                else
                {
                    GUILayout.Label(Content("人工译文", "保存的人工译文优先用于 F12 界面。开启译文显示后，可在原设置旁核对效果。"), TranslationPanelTheme.Caption);
                    DrawLayerToggle(_plugin.EnableManualTranslation, "显示人工译文", 180f);
                    var autoAdvance = TranslationPanelTheme.Toggle(_plugin.ManualAutoAdvance.Value, "保存后下一项");
                    if (autoAdvance != _plugin.ManualAutoAdvance.Value) _plugin.ManualAutoAdvance.Value = autoAdvance;
                    DrawClientFileButtons(_snapshots[_pluginIndex]);
                    if (GUILayout.Button("检查原文更新")) _requestedTab = 4;
                }
            });
        }

        private static void DrawClientMachineGuide()
        {
            var mode = DrawSelectionButtons(_machineWeb ? 1 : 0, new[]
            {
                Content("官方接口", "批量翻译并保存机翻译文。"),
                Content("网页翻译", "在第三方网页翻译单条原文，再贴回工作台。")
            }, 2, TranslationPanelTheme.Skin.button);
            if ((mode == 1) != _machineWeb)
            {
                _requestedMachineWeb = mode == 1;
                RequestGuiRefresh();
            }
            if (_machineWeb) DrawWebMachineGuide();
            else DrawMachineGuide(null);
        }

        private static void DrawMachineGuide(ServerWorkbenchSnapshot server)
        {
            var count = server == null ? _batchPlan.TotalItems : server.CountAutomatic(ServerSourceSelection, false);
            var platform = server == null ? TranslationProviderCatalog.GetMachineProvider(_plugin.MachineProvider.Value).Name
                : (string)_serverMachineOptions?["provider"] ?? _serverProvider?.MachineName ?? "由服务端提供";
            var summaries = new[] { count + " 条待翻译", platform, "核对范围与保存方式",
                _jobRunningForLayout ? "翻译进行中" : "查看任务状态" };
            DrawGuideCards(MachineSteps, summaries, _guideStep, SetGuideStep, step =>
            {
                if (step == 0)
                {
                    if (server == null)
                    {
                        DrawPluginSelector(_snapshots);
                        DrawGuideFieldScope();
                    }
                    else DrawServerRangeSelection(server);
                    DrawGuideNext("设置翻译平台", 1, count > 0 && (server != null || _batchPlan.Errors.Count == 0));
                }
                else if (step == 1)
                {
                    if (server == null) DrawMachineSettings();
                    else if (!DrawServerProvider("machine")) return;
                    var issue = server == null ? ClientMachineIssue() :
                        ServerCredentialsReady("machine") ? null : "请填写翻译平台要求的密钥或应用 ID。";
                    if (issue != null) GUILayout.Label(issue, TranslationPanelTheme.Muted);
                    DrawGuideNext("继续确认任务", 2, count > 0 && issue == null);
                }
                else if (step == 2)
                {
                    if (server == null) DrawClientMachineReview(count);
                    else DrawServerStart(server, false);
                }
                else
                {
                    if (server == null)
                    {
                        GUILayout.Label(Content("任务状态", "机翻文件保存在 zh-cn/translations，文件名以 _MT.jsonc 结尾。"), TranslationPanelTheme.Caption);
                        DrawLayerToggle(_plugin.EnableMachineTranslation, "显示机翻译文", 180f);
                    }
                    else DrawServerGuideOutcome();
                    DrawGuideNext("调整翻译范围", 0);
                }
            });
        }

        private static string ClientMachineIssue()
        {
            if (!_playerForLayout && _batchPlan.Errors.Count > 0) return "选中插件的 JSONC 异常，请修复或取消勾选。";
            if (!_playerForLayout && _batchPlan.TotalItems == 0) return "请先选择有待译文本的插件和字段。";
            var provider = TranslationProviderCatalog.GetMachineProvider(_plugin.MachineProvider.Value);
            if (provider.AppIdRequired && string.IsNullOrWhiteSpace(_machineAppId)) return "请填写平台应用 ID。";
            if (provider.ApiKeyRequired && string.IsNullOrWhiteSpace(_machineApiKey)) return "请填写翻译平台 API 密钥。";
            if (!Uri.TryCreate(_plugin.MachineEndpoint.Value, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                return "请在高级设置中填写完整 HTTP 或 HTTPS 接口地址。";
            return null;
        }

        private static void DrawClientMachineReview(int count)
        {
            var issue = ClientMachineIssue();
            GUILayout.Label("已选 " + _batchPlan.SelectedPlugins + " 个插件 · 待翻 " + count + " 条", TranslationPanelTheme.Section);
            GUILayout.Label(issue ?? "译文保存到各插件的机翻 JSONC。调用接口可能计费，费用以翻译平台账单为准。",
                TranslationPanelTheme.Muted);
            SetFooterAction("开始机器翻译", () => { StartBatchJob(false); RequestGuiRefresh(); }, issue == null);
        }

        private static void DrawWebMachineGuide()
        {
            var summaries = new[] { _snapshots[_pluginIndex].PluginName, "复制并在网页翻译", "贴回刚才复制的那一条", "临时显示至退出游戏" };
            DrawGuideCards(WebMachineSteps, summaries, _guideStep, SetGuideStep, step =>
            {
                if (step == 0)
                {
                    DrawPluginSelector(_snapshots);
                    DrawWebMachineSource();
                    DrawGuideNext("选择翻译网页", 1, _editorItems.Count > 0);
                }
                else if (step == 1) DrawWebMachineCopy();
                else if (step == 2) DrawWebMachinePaste();
                else
                {
                    GUILayout.Label(Content("网页译文", "网页回填的译文仅保留在本次游戏运行中。需要留存时，可到精翻保存为人工译文。"), TranslationPanelTheme.Caption);
                    DrawLayerToggle(_plugin.EnableMachineTranslation, "显示机翻译文", 180f);
                    var enabled = GUI.enabled;
                    GUI.enabled = enabled && !_jobRunningForLayout && _editorItems.Count > 0;
                    if (GUILayout.Button("选择下一项", TranslationPanelTheme.Primary))
                    {
                        _webItemIndex = (_webItemIndex + 1) % _editorItems.Count;
                        SetGuideStep(0);
                    }
                    GUI.enabled = enabled;
                    DrawClearTemporary();
                }
            });
        }

        private static void DrawServerManualGuide(ServerWorkbenchSnapshot snapshot)
        {
            var capabilities = _serverCapabilitiesForLayout;
            var exchangeSupported = capabilities.SupportsFeature("manual-exchange");
            var admin = _serverAdminForLayout;
            var count = snapshot.CountEntries(ServerSourceSelection);
            var summaries = new[] { count + " 条待补中文", admin ? "回填后保存正式译文" : "回填后提交管理员审核",
                admin ? "管理已安装的译文文件" : "查看审核结果" };
            DrawGuideCards(ServerManualSteps, summaries, _guideStep, SetGuideStep, step =>
            {
                if (step == 0)
                {
                    if (exchangeSupported)
                    {
                        DrawServerRangeSelection(snapshot);
                        DrawGuideNext("继续填写译文", 1, count > 0);
                    }
                    else DrawNotice("当前服务端版本未提供人工回填接口。", false);
                    if ((admin || (capabilities.SupportsFeature("contribution-receipts") && !_serverConnectionForLayout)) &&
                        GUILayout.Button(admin ? "管理已有译文文件" : "查看投稿回执")) SetGuideStep(2);
                }
                else if (step == 1)
                {
                    if (exchangeSupported)
                    {
                        DrawInlineTranslation(snapshot, admin);
                        if (GUILayout.Button(_serverClipboardForLayout ? "收起批量回填" : "用 AI 网页批量翻译 · 复制与回填 JSON"))
                        {
                            _showServerClipboard = !_serverClipboardForLayout;
                            RequestGuiRefresh();
                        }
                        if (_serverClipboardForLayout) DrawExchange(true, snapshot, guided: true);
                    }
                    else DrawNotice("当前服务端版本未提供人工回填接口。", false);
                    DrawGuideNext(admin ? "查看译文文件" : "查看投稿状态", 2);
                }
                else
                {
                    DrawServerGuideOutcome();
                    if (admin) DrawServerManualFiles(snapshot);
                    else if (capabilities.SupportsFeature("contribution-receipts")) DrawServerContributionReceipt(capabilities);
                    else GUILayout.Label("当前服务端不支持查询投稿回执", TranslationPanelTheme.Muted);
                }
            });
        }

        private static void DrawServerGuideOutcome()
        {
            var capabilities = _serverCapabilitiesForLayout;
            if (!_serverAdminForLayout)
            {
                GUILayout.Label(Content("玩家投稿", "服主批准后，你可以将已发布的中文更新到当前游戏。"), TranslationPanelTheme.Caption);
                DrawServerUseTranslations(capabilities, "更新我的游戏");
            }
            else if (capabilities.FikaDetected)
                GUILayout.Label(Content("全服正式译文", "如未显示最新译文，可在服务端操作中选择“更新我的游戏”。"), TranslationPanelTheme.Caption);
            else
            {
                GUILayout.Label(Content("自动更新", "保存后会自动更新到当前游戏。若任务提示游戏未刷新，可以在这里重试。"), TranslationPanelTheme.Caption);
                DrawServerUseTranslations(capabilities, "重新应用到游戏");
            }
        }
    }
}
