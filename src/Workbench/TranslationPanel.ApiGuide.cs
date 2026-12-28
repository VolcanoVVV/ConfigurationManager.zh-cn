using System;
using System.Linq;
using UnityEngine;

namespace ConfigurationManagerZhCn
{
    internal static partial class TranslationPanel
    {
        private const int ApiTrialSize = 5;
        private static readonly string[] ApiGuideLabels = { "翻译内容", "翻译平台", "确认任务", "校对结果" };
        private static int _apiGuideStep, _requestedApiGuideStep;
        private static bool _showTrialSource, _trialSourceForLayout;
        private static TranslationWorkItem[] _apiTrialItems = new TranslationWorkItem[0];

        private static void SetApiGuideStep(int step)
        {
            _requestedApiGuideStep = step;
            RequestGuiRefresh();
        }

        private static void DrawApiGuide(ServerWorkbenchSnapshot server)
        {
            var count = server == null ? _batchPlan.TotalItems : server.CountAutomatic(ServerSourceSelection);
            var provider = server == null ? TranslationProviderCatalog.GetAiProvider(_plugin.AiProvider.Value).Name :
                (string)_serverOptions?["provider"] ?? _serverProvider?.AiName ?? "由服务端提供";
            var summaries = new[] { count + " 条待翻译", provider, server == null ? "建议先小批试译" : "服务端执行",
                IsJobRunning() ? "翻译进行中" : "查看译文与保存状态" };

            DrawGuideCards(ApiGuideLabels, summaries, _apiGuideStep, SetApiGuideStep, step =>
            {
                if (step == 0) DrawApiGuideScope(server, count);
                else if (step == 1)
                {
                    if (server == null) DrawAiSettings();
                    else if (!DrawServerProvider("ai")) return;
                    var issue = ApiScopeIssue(server, count) ?? ApiPlatformIssue(server);
                    if (issue != null) GUILayout.Label(issue, TranslationPanelTheme.Muted);
                    SetFooterAction("继续确认任务", () => SetApiGuideStep(2), count > 0 && issue == null);
                }
                else if (step == 2)
                {
                    if (server == null) DrawClientApiReview(count, provider);
                    else DrawServerStart(server, true);
                }
                else DrawApiGuideResult(server, count);
            });

        }

        private static void DrawApiGuideScope(ServerWorkbenchSnapshot server, int count)
        {
            var scopeIssue = ApiScopeIssue(server, count);
            GUILayout.Label(Content(scopeIssue ?? (count > 0 ? "已选范围 " + count + " 条" : "未选择范围"),
                scopeIssue ?? (server == null ? "首次使用建议只选一个插件。试译最多 5 条后再决定是否批量翻译。" :
                    "先选一个来源。确认任务后才会开始翻译。")), TranslationPanelTheme.Caption);
            if (server == null)
            {
                DrawPluginSelector(_snapshots);
                DrawGuideFieldScope();
            }
            else DrawServerRangeSelection(server);
            SetFooterAction("设置翻译平台", () => SetApiGuideStep(1),
                count > 0 && (server != null || _batchPlan.Errors.Count == 0));
        }

        private static string ApiScopeIssue(ServerWorkbenchSnapshot server, int count)
        {
            if (server != null) return count == 0 ? "当前来源没有待译文本。可换一个来源，或使用已有汉化。" : null;
            if (_batchPlan.Errors.Count > 0) return "请在插件列表查看译文文件错误，修复文件或取消勾选对应插件。";
            if (count > 0) return null;
            if (_batchPlan.SelectedPlugins == 0) return "请打开插件列表，勾选一个要汉化的插件。";
            if (_batchPlan.ScopedItems == 0) return "所选插件在当前字段范围内没有文本。请调整字段或更换插件。";
            return "这个范围内的文本都已跳过。可直接回 F12 查看效果，或选择其他插件。";
        }

        private static string ApiPlatformIssue(ServerWorkbenchSnapshot server)
        {
            if (server != null)
            {
                if (!_serverCapabilitiesForLayout.SupportsFeature("client-api-key")) return "此服务端版本不支持自带翻译密钥，请更新 SimpleTranslatorCS。";
                return ServerCredentialsReady("ai") ? null : "请在翻译平台中核对服务端配置和供应商密钥。";
            }
            var provider = TranslationProviderCatalog.GetAiProvider(_plugin.AiProvider.Value);
            if (provider.ApiKeyRequired && string.IsNullOrWhiteSpace(_aiApiKey)) return "请填写翻译平台 API 密钥。";
            if (string.IsNullOrWhiteSpace(_plugin.AiModel.Value)) return "请选择模型或填写模型 ID。";
            if (!Uri.TryCreate(_plugin.AiEndpoint.Value, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                return "请在平台的高级设置中填写完整 HTTP 或 HTTPS 接口地址。";
            return null;
        }

        private static string ClientApiIssue() => ApiScopeIssue(null, _batchPlan.TotalItems) ?? ApiPlatformIssue(null);

        private static void DrawApiReviewHelp(ServerWorkbenchSnapshot server, int count, string readyHint)
        {
            var scope = ApiScopeIssue(server, count);
            var issue = scope ?? ApiPlatformIssue(server);
            GUILayout.Label(Content(issue ?? (_plugin.AiStopped.Value ? "API 已暂停" : "已准备"),
                issue ?? (_plugin.AiStopped.Value ? "API 已暂停。要开始新任务，请先点击“恢复 API”。" : readyHint)),
                TranslationPanelTheme.Caption);
            if (issue != null && (server == null || _serverCapabilitiesForLayout.SupportsFeature("client-api-key")))
            {
                if (GUILayout.Button(scope != null ? "返回选择翻译内容" : "返回设置翻译平台"))
                    SetApiGuideStep(scope != null ? 0 : 1);
            }
        }

        private static void DrawClientApiReview(int count, string provider)
        {
            GUILayout.Label(provider + " · " + _plugin.AiModel.Value, TranslationPanelTheme.Section);
            GUILayout.Label("待翻译 " + count + " 条 · 请求上限 " + ApiLimitLabel(_plugin.AiMaxRequests.Value) +
                " · Token 预算 " + ApiLimitLabel(_plugin.AiMaxReportedTokens.Value), TranslationPanelTheme.Muted);
            DrawApiReviewHelp(null, count, "本机将原文发送给 " + provider + "。试译、混排判断和保留原文也可能计费。");
            if (count > 0 && GUILayout.Button(_trialSourceForLayout ? "收起试译原文" : "预览试译原文"))
            {
                _showTrialSource = !_trialSourceForLayout;
                RequestGuiRefresh();
            }
            if (_trialSourceForLayout)
                foreach (var item in _batchPlan.Targets.SelectMany(target => target.Items).Take(ApiTrialSize))
                    GUILayout.Label(TrimForReview(item.Source), TranslationPanelTheme.Notice);
        }

        private static string ApiLimitLabel(int value) => value > 0 ? value.ToString() : "默认值";

        private static void DrawClientApiAction()
        {
            if (_apiGuideStep != 2) return;
            GUILayout.BeginHorizontal();
            GUI.enabled = !_jobRunningForLayout && !_plugin.AiStopped.Value && ClientApiIssue() == null;
            var count = Math.Min(ApiTrialSize, _batchPlan.TotalItems);
            if (GUILayout.Button(Content("试译 " + count + " 条", "只翻译并保存这一小批，便于先检查用词和效果。"), TranslationPanelTheme.Primary, GUILayout.ExpandWidth(true)))
            {
                StartBatchJob(true, sampleSize: ApiTrialSize);
                RequestGuiRefresh();
            }
            if (GUILayout.Button(Content("批量翻译", "向当前平台发送所选范围内的待译文本，按批保存结果。"), TranslationPanelTheme.SecondaryAction, GUILayout.ExpandWidth(true)))
            {
                StartBatchJob(true);
                RequestGuiRefresh();
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        private static void DrawApiGuideResult(ServerWorkbenchSnapshot server, int count)
        {
            if (server == null)
            {
                DrawLayerToggle(_plugin.EnableAiTranslation, "显示 AI 译文", 180f);
                if (!_jobRunningForLayout)
                {
                    foreach (var item in _apiTrialItems)
                    {
                        var value = JsoncLocalization.GetStoredValue(item, TranslationLayer.AI);
                        GUILayout.Label(TrimForReview(item.Source) + "\n" + (string.IsNullOrWhiteSpace(value) ? "暂无已保存的 API 译文" : TrimForReview(value)),
                            TranslationPanelTheme.Notice);
                        if (GUILayout.Button("精翻此项"))
                            SelectCapturedItem(item, "已定位到试译原文。");
                    }
                    if (GUILayout.Button("去精翻")) _requestedTab = 0;
                }
            }
            else
                DrawServerGuideOutcome();
            GUI.enabled = !_jobRunningForLayout && count > 0;
            if (GUILayout.Button("继续翻译剩余条目", TranslationPanelTheme.Primary)) SetApiGuideStep(2);
            GUI.enabled = true;
        }

        private static string TrimForReview(string value) => string.IsNullOrEmpty(value) || value.Length <= 240 ? value : value.Substring(0, 240) + "…";

    }
}
