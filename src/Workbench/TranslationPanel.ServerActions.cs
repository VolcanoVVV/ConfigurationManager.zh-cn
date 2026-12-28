using System;
using System.Threading.Tasks;
using UnityEngine;

namespace ConfigurationManagerZhCn
{
    internal static partial class TranslationPanel
    {
        private static Vector2 _confirmationScroll;
        private const int ServerPublishWindowId = -726034;
        private static ServerPublishConfirmation _pendingServerPublish, _serverPublishForLayout;
        private static Uri _serverAddressForLayout;

        private sealed class ServerPublishConfirmation
        {
            internal string Status, Details, Destination;
            internal int Generation, KeyRevision;
            internal Func<Task<string>> Action;
            internal Action StartJob;
            internal bool IsCurrent => ServerWorkbenchClient.CanPublishFika(Generation, KeyRevision);
        }

        private static void RequestServerWrite(string status, string details, Func<Task<string>> action)
        {
            var generation = _apiServerGeneration;
            if (IsJobRunning() || !_serverAdminForLayout || !ServerWorkbenchClient.IsAdmin ||
                !ServerTranslationFeature.IsCurrentConnection(generation)) return;
            if (_serverCapabilitiesForLayout.FikaDetected)
            {
                var keyRevision = ServerWorkbenchClient.AdminKeyRevision;
                if (!ServerWorkbenchClient.CanPublishFika(generation, keyRevision)) return;
                _pendingServerPublish = new ServerPublishConfirmation
                {
                    Status = status,
                    Details = details,
                    Destination = ServerTranslationFeature.CurrentServerAddress?.GetComponents(UriComponents.SchemeAndServer, UriFormat.SafeUnescaped),
                    Generation = generation,
                    KeyRevision = keyRevision,
                    Action = action
                };
            }
            else StartServerOperation(status, action);
        }

        private static void SyncServerPublishLayout()
        {
            if (!_drawerVisible || _domain != WorkbenchDomain.ServerGameText || _pendingServerPublish?.IsCurrent != true)
                _pendingServerPublish = null;
            if (_serverPublishForLayout != _pendingServerPublish) _confirmationScroll = Vector2.zero;
            _serverPublishForLayout = _pendingServerPublish;
        }

        private static void DrawServerPublishConfirmation(int id)
        {
            var pending = _serverPublishForLayout;
            DrawDialogHeading("确认发布给全服");
            _confirmationScroll = GUILayout.BeginScrollView(_confirmationScroll, GUILayout.ExpandHeight(true));
            if (!string.IsNullOrEmpty(pending.Destination))
                GUILayout.Label(pending.Destination, TranslationPanelTheme.Caption, GUILayout.MinWidth(0f));
            DrawNotice(pending.Details, false);
            GUILayout.EndScrollView();
            GUILayout.Label("保存后，全服会使用更新后的正式译文。部分文本需重启服务端。", TranslationPanelTheme.Muted);
            GUILayout.BeginHorizontal(TranslationPanelTheme.Toolbar);
            if (GUILayout.Button("取消", TranslationPanelTheme.SecondaryAction))
            {
                _pendingServerPublish = null;
                RequestGuiRefresh();
            }
            GUI.enabled = _pendingServerPublish == pending && pending.IsCurrent && !IsJobRunning();
            if (GUILayout.Button("确认发布", TranslationPanelTheme.Primary))
            {
                _pendingServerPublish = null;
                if (pending.StartJob != null) pending.StartJob();
                else StartServerOperation(pending.Status, () => pending.IsCurrent
                    ? pending.Action()
                    : throw new InvalidOperationException("连接或管理员授权已变更，请重新确认发布。"));
                RequestGuiRefresh();
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        private static void DrawServerUseTranslations(ServerTranslationCapabilities capabilities, string label = null)
        {
            if (!capabilities.SupportsFeature("pull-sync")) return;
            var remaining = ServerWorkbenchClient.PullRemainingSeconds;
            GUI.enabled = !_jobRunningForLayout && remaining == 0;
            if (GUILayout.Button(Content(remaining > 0 ? "请等待 " + remaining + " 秒" :
                label ?? (capabilities.FikaDetected ? "更新我的游戏" : "使用已有汉化"),
                "将服务端已生效的中文应用到当前游戏。"), GUILayout.ExpandWidth(true)))
            {
                if ((ServerWorkbenchClient.CanUseWorkbench || ServerWorkbenchClient.FikaReadOnly) &&
                    ServerTranslationFeature.IsCurrentConnection(_apiServerGeneration))
                    StartServerOperation("正在更新当前游戏的译文", ServerWorkbenchClient.PullAsync);
                RequestGuiRefresh();
            }
            GUI.enabled = true;
        }
    }
}
