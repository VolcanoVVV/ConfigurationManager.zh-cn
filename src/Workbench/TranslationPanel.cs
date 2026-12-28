using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Logging;
using ConfigurationManager;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ConfigurationManagerZhCn
{
    internal enum WorkbenchDomain
    {
        F12Settings,
        ServerGameText
    }

    internal static partial class TranslationPanel
    {
        private static readonly object JobSync = new object();
        private static int _lifecycleGeneration;
        private static volatile bool _shutdown;
        private static ConfigurationManagerZhCnPlugin _plugin;
        private static ManualLogSource _log;
        private static object _manager;
        private static bool _expanded;
        private static bool _overviewRequested = true;
        private static bool _compactToolsOpen;
        private static volatile bool _refreshRequested;
        private static Vector2 _scroll;
        private static int _selectedTab;
        // The optional server domain is only drawn after a successful SimpleTranslatorCS
        // capabilities handshake. Other games keep the original F12-only workbench.
        private static WorkbenchDomain _domain = WorkbenchDomain.F12Settings;
        private static WorkbenchDomain? _pendingDomain;
        private static readonly HashSet<string> ServerSourceSelection = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static bool _serverSourcesInitialized;
        private static int _serverSelectionGeneration = -1;
        private static ServerWorkbenchSnapshot _serverSelectionSnapshot;
        private static ServerWorkbenchSnapshot _serverSnapshotForLayout;
        private static string _indexMessageForLayout;
        private static float? _indexProgressForLayout;
        private static bool _sourceBlockedForLayout, _serverReadingForLayout;
        private static string _serverErrorForLayout;
        private static ServerTranslationCapabilities _serverCapabilitiesForLayout;
        private static ServerProviderState _serverProvider;
        private static bool _serverAvailableForLayout, _serverCanDiscoverForLayout, _serverDiscoveryRunningForLayout;
        private static bool _serverLockedForLayout, _serverAdminForLayout, _readOnlyPlayerForLayout;
        private static bool _localSoloForLayout;
        private static string _serverDiscoveryStatusForLayout;
        private static bool _chooseServerAiProvider, _chooseServerMachineProvider;
        private static int _serverNextProvider = -1;
        private static string _serverMachineProfile = "default";
        private static JObject _serverMachineOptions;
        private static string _serverProfile = "default";
        private static JObject _serverOptions;
        private static readonly AiModelSelection AiModels = new AiModelSelection();
        private static AiModelSelection ServerModels = new AiModelSelection();
        private static bool _serverAdvanced, _exchangeOpen, _exchangeKeepOriginal;
        private static TranslationExchange _exchange;
        private static bool _exchangeOpenForLayout;
        private static bool _showServerAdminForm, _serverAdminFormForLayout;
        private static TranslationExchange _exchangeForLayout;
        private static string _exchangeText = string.Empty;
        private static int _aiWebsite;
        private static string _serverAiApiKey = string.Empty;
        private static string _serverMachineApiKey = string.Empty;
        private static string _serverMachineAppId = string.Empty;
        private static bool _showServerApiKey;
        private static ServerContributionPage _pendingPage = new ServerContributionPage(), _pendingPageForLayout;
        private static List<ServerContributionEntry> _serverPending => _pendingPageForLayout.Entries;
        private static int _serverPendingIndex;
        private static string _serverPendingValue = string.Empty;
        private static string _serverPendingLoadedId;
        private static ServerReviewPage _serverReviewPage = new ServerReviewPage();
        private static bool _reviewPublished, _reviewPublishedForLayout;
        private static string _serverReviewQuery = "", _serverReviewGroup = "";
        private static int _serverReviewLayer;
        private static bool _serverReviewChangesOnly;
        private static List<ServerJobState> _serverRecentJobs;
        private static int _serverReviewIndex;
        private static string _serverReviewValue = string.Empty;
        private static string _serverReviewLoadedId;
        private static volatile bool _serverJobActive;
        private static string _serverAdminKey = string.Empty;
        private static bool _showServerAdminKey;
        private static bool _confirmExitAdmin;
        private static int _pluginIndex;
        private static int _editorIndex;
        private static string _manualValue = string.Empty;
        private static Vector2 _manualPreviewScroll;
        private static bool _manualLoaded;
        private static string _machineApiKey = string.Empty;
        private static string _machineAppId = string.Empty;
        private static bool _machineWeb;
        private static int _websiteIndex;
        private static int _webItemIndex;
        private static string _webTranslation = string.Empty;
        private static TranslationWorkItem _webPendingItem;
        private static bool _chooseAiProvider, _chooseMachineProvider, _showBuiltInPrompt, _forceAi;
        private static readonly Dictionary<string, string> AiKeys = new Dictionary<string, string>();
        private static readonly Dictionary<string, string> MachineKeys = new Dictionary<string, string>();
        private static readonly Dictionary<string, string> MachineAppIds = new Dictionary<string, string>();
        private static readonly MachineProviderDefinition[] WebProviders = TranslationProviderCatalog.MachineProviders.Where(p => p.WebsiteUrl != null).ToArray();
        private static IList<TranslationChange> _changes = new List<TranslationChange>();
        private static int _changeIndex;
        private static TranslationLayer _reviewLayer = TranslationLayer.Manual;
        private static string _reviewValue = string.Empty;
        private static string _reviewLoadedId;
        private static bool _hasBaseline;
        private static int _pendingAiCount;
        private static float _nextChangeCheck;
        private static string _changePluginGuid;
        private static string _aiApiKey = string.Empty;
        private static bool _showMachineKey;
        private static bool _showAiKey;
        private static CancellationTokenSource _cancellation;
        private static Task _job;
        private static int? _pendingApiTab;
        private static bool _apiTabAccepted, _paidNoticeForLayout, _paidJob;
        private static ApiUseNotice _apiNotice;
        private static int _apiServerGeneration;
        private static volatile bool _serverStopRequested;
        private static int _serverCancelSending;
        private static float _paidNoticeUntil;
        private static string _recoverableJobForLayout;
        private static string _status = "就绪";
        private static int _progressCompleted;
        private static int _progressTotal;
        private static string _progressDetail = string.Empty;
        private static string _progressItems = string.Empty;
        private static bool _showProgressItems;
        private static Vector2 _progressItemsScroll;
        private static Vector2 _statusScroll;
        private static bool _showStatusDetails, _statusDetailsForLayout;
        private static float _scaleDraft = -1f;
        private static DateTime _progressStarted;
        private static TranslationDiagnostics _activeDiagnostics;
        private const int DrawerWindowId = -726031;
        private const int PaidNoticeWindowId = -726032;
        private static bool _drawerVisible;
        private static Rect _drawerRect;
        private static float _openedAt;
        private static int _requestedTab;
        private static bool _aiAdvanced;
        private static bool _machineAdvanced;
        private static string _selectedPluginGuid;
        private static readonly HashSet<string> BatchSelection = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, TranslationInventory> Inventories = new Dictionary<string, TranslationInventory>(StringComparer.OrdinalIgnoreCase);
        private static bool _selectionInitialized, _onlyMissing = true;
        private static float _nextBatchCheck;
        private static TranslationBatchPlan _batchPlan = new TranslationBatchPlan();
        private static IList<LocalizationSnapshot> _snapshots = new List<LocalizationSnapshot>();
        private static bool _jobRunningForLayout, _paidForLayout;
        private static bool _drawerOwnsPointer;
        private static IList<TranslationWorkItem> _editorItems = new List<TranslationWorkItem>();
        private static int _batchItemCount;
        private static TranslationWorkItem _pendingCapture;
        private static TranslationWorkItem _capturedItem;
        private static readonly PropertyInfo VisibleGuiClip = typeof(GUI).Assembly.GetType("UnityEngine.GUIClip")?
            .GetProperty("visibleRect", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly string[] Tabs = { "人工精翻", "AI 批量", "机器翻译", "显示范围", "翻译更新" };
        private static readonly string[] ServerAdminTabs = { "人工译文", "AI 批量", "机器翻译", "译文校对", "文件检查" };
        private static readonly string[] ServerPlayerTabs = { "AI 批量", "机器翻译", "人工投稿" };
        private static string[] _colorDraft;
        private static int _expandedColor = -1;

        private static bool _captureActive;
        private static bool _insideManagerContent;
        private static string _currentPluginGuid;
        private static SettingEntryBase _currentSetting;
        private static bool _insideCustomControl;
        private static bool _insideSettingValue;

        private static GUIContent Content(string text)
        {
            return new GUIContent(text);
        }

        internal static GUIContent Content(string text, string tooltip)
        {
            return new GUIContent(text, null, tooltip);
        }

        // IL2CPP Unity 2022 can strip the array overload used by GUILayout.Toolbar and
        // SelectionGrid (GUIContent.Temp(Il2CppStringArray)). Drawing the same controls
        // as individual toggles keeps the selected-state styling without that call.
        private static int DrawSelectionButtons(int selected, string[] labels, int columns, GUIStyle style)
        {
            if (labels == null || labels.Length == 0)
                return selected;

            columns = Math.Max(1, columns);
            for (var row = 0; row < labels.Length; row += columns)
            {
                GUILayout.BeginHorizontal();
                var end = Math.Min(row + columns, labels.Length);
                for (var index = row; index < end; index++)
                {
                    if (GUILayout.Toggle(index == selected, labels[index], style,
                        GUILayout.MinWidth(0f), GUILayout.ExpandWidth(true)))
                        selected = index;
                }
                GUILayout.EndHorizontal();
            }
            return selected;
        }

        private static int DrawSelectionButtons(int selected, GUIContent[] labels, int columns, GUIStyle style)
        {
            if (labels == null || labels.Length == 0)
                return selected;

            columns = Math.Max(1, columns);
            for (var row = 0; row < labels.Length; row += columns)
            {
                GUILayout.BeginHorizontal();
                var end = Math.Min(row + columns, labels.Length);
                for (var index = row; index < end; index++)
                {
                    if (GUILayout.Toggle(index == selected, labels[index], style,
                        GUILayout.MinWidth(0f), GUILayout.ExpandWidth(true)))
                        selected = index;
                }
                GUILayout.EndHorizontal();
            }
            return selected;
        }

        internal static void Initialize(ConfigurationManagerZhCnPlugin plugin, ManualLogSource log)
        {
            Interlocked.Increment(ref _lifecycleGeneration);
            _shutdown = false;
            _startVisible = true;
            _appearanceOpen = _appearanceForLayout = _customOpen = false;
            _wideRequested = false;
            _overviewRequested = true;
            _clientDestination = null;
            _compactToolsOpen = false;
            _wideProgress = 0f;
            _plugin = plugin;
            _apiNotice = new ApiUseNotice(new WebWorkbenchFiles(Paths.PluginPath).DirectoryPath);
            _log = log;
            InitializePluginSelection(plugin.Config);
            _serverAdminKey = plugin.ServerAdminKey.Value ?? string.Empty;
            ServerWorkbenchClient.AdminKey = _serverAdminKey;
            TranslationCredentialStore.Initialize(log);
            AiKeys.Clear();
            MachineKeys.Clear();
            MachineAppIds.Clear();
            if (plugin.RememberApiCredentials.Value)
            {
                TranslationCredentialSnapshot saved;
                if (TranslationCredentialStore.TryLoad(out saved))
                {
                    CopyCredentials(saved.AiKeys, AiKeys);
                    CopyCredentials(saved.MachineKeys, MachineKeys);
                    CopyCredentials(saved.MachineAppIds, MachineAppIds);
                }
                else _status = TranslationCredentialStore.LastError;
            }
            AiKeys.TryGetValue(plugin.AiProvider.Value, out _aiApiKey);
            MachineKeys.TryGetValue(plugin.MachineProvider.Value, out _machineApiKey);
            MachineAppIds.TryGetValue(plugin.MachineProvider.Value, out _machineAppId);
        }

        internal static void Shutdown()
        {
            lock (JobSync)
            {
                _shutdown = true;
                Interlocked.Increment(ref _lifecycleGeneration);
                _cancellation?.Cancel();
            }
            ServerWorkbenchClient.Reset();
            GlossaryEditorWindow.Reset();
            ResetPluginPicker();
            if (_plugin != null && _plugin.RememberApiCredentials.Value) PersistCurrentCredentials();
            ClearServerCredentials();
            _plugin = null;
            _manager = null;
            _job = null;
            _serverJobActive = false;
            ResetApiTab();
            _overviewRequested = true;
            _clientDestination = null;
            _compactToolsOpen = false;
            _paidNoticeForLayout = _paidJob = _serverStopRequested = false;
        }

        internal static void RequestManagerRefresh()
        {
            _refreshRequested = true;
            _nextChangeCheck = 0f;
            _nextBatchCheck = 0f;
        }

        internal static bool CapturingMenuText => _captureActive;

        private static bool _betterMenuEscape;

        internal static bool QueueBetterMenuEscape()
        {
            if (!_expanded && !GlossaryEditorWindow.IsVisible && !_pickerVisible) return false;
            _betterMenuEscape = true;
            return true;
        }

        internal static void DrawBetterMenuButtons()
        {
            if (_plugin == null) return;
            // DrawSidebar already uses BetterBepInEx's scaled skin.
            var buttonStyle = GUI.skin.button;
            var enabled = GUI.enabled;
            try
            {
                if (GlossaryEditorWindow.IsVisible || _pickerVisible || _paidNoticeForLayout || _serverPublishForLayout != null)
                    GUI.enabled = false;
                GUILayout.BeginHorizontal();
                var toggleWorkbench = GUILayout.Button(UiLocalization.GetBetterMenuText(_expanded ? "Hide Workbench" : "Workbench"),
                    buttonStyle, GUILayout.ExpandWidth(true));
                var toggleCapture = GUILayout.Button(UiLocalization.GetBetterMenuText(_captureActive ? "Stop Capture" : "Capture Text"),
                    buttonStyle, GUILayout.ExpandWidth(true));
                GUILayout.EndHorizontal();

                GUILayout.BeginHorizontal();
                DrawBetterLayerButton("Manual", "Show manual translations", _plugin.EnableManualTranslation, buttonStyle);
                DrawBetterLayerButton("API", "Show saved API translations", _plugin.EnableAiTranslation, buttonStyle);
                DrawBetterLayerButton("MT", "Show machine translations", _plugin.EnableMachineTranslation, buttonStyle);
                GUILayout.EndHorizontal();
                if (GUILayout.Button(UiLocalization.GetBetterMenuText("Appearance"), buttonStyle, GUILayout.ExpandWidth(true))) ToggleAppearance();
                if (toggleWorkbench)
                {
                    if (_expanded) CloseDrawer();
                    else _expanded = true;
                }
                if (toggleCapture) ToggleCapture();
            }
            finally { GUI.enabled = enabled; }
        }

        private static void DrawBetterLayerButton(string layer, string tooltip, BepInEx.Configuration.ConfigEntry<bool> entry, GUIStyle style)
        {
            var label = UiLocalization.GetBetterMenuText(layer) + " " +
                UiLocalization.GetBetterMenuText(entry.Value ? "On" : "Off");
            if (GUILayout.Button(Content(label, UiLocalization.GetBetterMenuText(tooltip)), style, GUILayout.ExpandWidth(true)))
                entry.Value = !entry.Value;
        }

        internal static void DrawEmbedded(object manager)
        {
            if (_plugin == null || manager == null)
                return;
            _manager = manager;

            try
            {
                var enabledBeforeToolbar = GUI.enabled;
                try { if (GlossaryEditorWindow.IsVisible || _pickerVisible) GUI.enabled = false; DrawEmbeddedToolbar(); }
                finally { GUI.enabled = enabledBeforeToolbar; }
            }
#if IL2CPP
            catch (Il2CppInterop.Runtime.Il2CppException ex) when
                (ex.Message != null && ex.Message.IndexOf("ExitGUIException", StringComparison.Ordinal) >= 0) { throw; }
#else
            catch (ExitGUIException) { throw; }
#endif
            catch (Exception ex)
            {
                if (_log != null)
                    _log.LogError("Embedded translation panel failed: " + ex);
            }
        }

        private static void RequestGuiRefresh()
        {
#if IL2CPP
            // Unity's ExitGUI throws a native ExitGUIException. It cannot cross the
            // managed WindowFunction trampoline, so let this event finish instead.
            // Layout state stays balanced and the next IMGUI pass sees the new state.
            GUI.changed = true;
            var current = Event.current;
            if (current != null && current.type != EventType.Layout && current.type != EventType.Repaint)
                current.Use();
#else
            if (Event.current == null || Event.current.type != EventType.Layout) GUIUtility.ExitGUI();
#endif
        }

        private static void DrawEmbeddedToolbar()
        {
            TranslationPanelTheme.Ensure(GUI.skin, _plugin.Appearance);
            if (!_plugin.Appearance.ToolbarExpanded.Value)
            {
                GUILayout.BeginHorizontal();
                GUILayout.FlexibleSpace();
                DrawAppearanceShortcut();
                if (GUILayout.Button(Content("汉化 ▸", "展开汉化工具栏；译文模块保持当前状态"),
                    TranslationPanelTheme.Skin.button, GUILayout.Width(66f)))
                {
                    _plugin.Appearance.ToolbarExpanded.Value = true;
                    RequestGuiRefresh();
                }
                GUILayout.EndHorizontal();
                return;
            }
            GUILayout.BeginHorizontal(TranslationPanelTheme.Toolbar);
            if (GUILayout.Button(Content("汉化工作台", "从侧边展开翻译工具"),
                _expanded ? TranslationPanelTheme.Selected : TranslationPanelTheme.Skin.button, GUILayout.Width(104f)))
            {
                if (_expanded) CloseDrawer();
                else _expanded = true;
            }
            DrawAppearanceShortcut();
            DrawEntryButton("人工", "应用人工及旧 JSONC 译文，优先级最高", _plugin.EnableManualTranslation);
            DrawEntryButton("AI 翻译", "应用已保存的 AI 译文", _plugin.EnableAiTranslation);
            DrawEntryButton("机翻", "应用已保存的机翻和当前游戏的网页临时译文", _plugin.EnableMachineTranslation);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(_captureActive ? "结束抓取" : "鼠标抓取",
                _captureActive ? TranslationPanelTheme.Selected : TranslationPanelTheme.Skin.button, GUILayout.Width(82f)))
            {
                ToggleCapture();
                RequestGuiRefresh();
            }
            if (GUILayout.Button(Content("▴", "收起顶部工具栏，记住此次选择"), TranslationPanelTheme.Skin.button, GUILayout.Width(30f)))
            {
                _plugin.Appearance.ToolbarExpanded.Value = false;
                CloseDrawer();
                RequestGuiRefresh();
            }
            GUILayout.EndHorizontal();
        }

        private static void DrawEntryButton(string label, string tooltip, BepInEx.Configuration.ConfigEntry<bool> entry)
        {
            if (GUILayout.Button(Content(label + (entry.Value ? " 开" : " 关"), tooltip + "。点击启用或停用；设置和发起翻译请打开汉化工作台。"),
                entry.Value ? TranslationPanelTheme.Selected : TranslationPanelTheme.Skin.button,
                GUILayout.Width(label == "AI 翻译" ? 82f : 64f)))
            {
                entry.Value = !entry.Value;
                RequestGuiRefresh();
            }
        }

        private static void OpenTab(int tab)
        {
            _expanded = true;
            _overviewRequested = false;
            _compactToolsOpen = false;
            _appearanceOpen = false;
            _startVisible = false;
            _requestedTab = tab;
        }

        private static void CloseDrawer()
        {
            ServerWorkbenchClient.CloseIndexPanel();
            _appearanceOpen = false;
            ResetApiTab();
            _pendingServerPublish = null;
            _expanded = false;
            _captureActive = false;
            _pendingCapture = null;
            _capturedItem = null;
            _showAiKey = _showMachineKey = false;
            WorkbenchGui.FocusControl(null);
        }

        private static void ToggleCapture()
        {
            _captureActive = !_captureActive;
            _capturedItem = null;
            if (_captureActive)
            {
                _domain = WorkbenchDomain.F12Settings;
                _pendingDomain = null;
            }
            OpenTab(0);
            SetStatus(_captureActive ? "点击配置列表中的文本，即可定位人工编辑。" : "鼠标抓取已关闭。");
        }

        // Run before the manager's full-screen dismissal button so drawer clicks cannot close it.
        private static string _lastDrawerError;

        internal static int ViewportWidth => _externalViewport ? (int)(Screen.width / _externalScale) : ConfigurationManagerScale.Width;
        internal static int ViewportHeight => _externalViewport ? (int)(Screen.height / _externalScale) : ConfigurationManagerScale.Height;
        private static bool _externalViewport;
        private static float _externalScale = 1f;

        internal static void DrawSidePanel(object manager, Rect? externalRect = null)
        {
            var originalMatrix = default(Matrix4x4);
            var restoreMatrix = false;
            _externalViewport = externalRect.HasValue;
            try
            {
                if (_externalViewport)
                {
                    // Keep each Layout and its following input and Repaint events in the same coordinates.
                    if (Event.current.type == EventType.Layout)
                        _externalScale = ConfigurationManagerScale.RequestedScale;
                    originalMatrix = GUI.matrix;
                    restoreMatrix = true;
                    GUI.matrix = ConfigurationManagerScale.ScaleMatrix(originalMatrix, _externalScale);
                    externalRect = ConfigurationManagerScale.ToLogicalRect(externalRect.Value, _externalScale);
                }
                DrawSidePanelCore(manager, externalRect);
            }
#if IL2CPP
            catch (Il2CppInterop.Runtime.Il2CppException ex) when
                (ex.Message != null && ex.Message.IndexOf("ExitGUIException", StringComparison.Ordinal) >= 0) { throw; }
#else
            catch (ExitGUIException) { throw; }
#endif
            catch (Exception ex)
            {
                EndManagerContent();
                ResetPluginPicker();
                _appearanceOpen = false;
                ServerWorkbenchClient.CloseIndexPanel();
                _expanded = _drawerVisible = _captureActive = false;
                var signature = ex.GetType().FullName + ":" + ex.Message;
                if (_lastDrawerError != signature)
                {
                    _lastDrawerError = signature;
                    _log?.LogError("Translation drawer preparation failed; settings window retained: " + ex);
                }
            }
            finally
            {
                _externalViewport = false;
                if (restoreMatrix) GUI.matrix = originalMatrix;
            }
        }

        internal static void ResetMenuState()
        {
            ServerWorkbenchClient.CloseIndexPanel();
            _appearanceOpen = _appearanceForLayout = false;
            ResetApiTab();
            _pendingServerPublish = _serverPublishForLayout = null;
            _paidNoticeForLayout = false;
            _betterMenuEscape = false;
            GlossaryEditorWindow.Suspend();
            ResetPluginPicker();
            _expanded = _drawerVisible = _captureActive = _drawerOwnsPointer = false;
            _pendingCapture = _capturedItem = null;
            _showAiKey = _showMachineKey = false;
        }

        private static void DrawSidePanelCore(object manager, Rect? externalRect)
        {
            EndManagerContent();
            _drawerOwnsPointer = false;
            var configurationManager = manager as ConfigurationManager.ConfigurationManager;
            if (_plugin == null || configurationManager == null)
                return;
            _manager = manager;
            if (!configurationManager.DisplayingWindow)
            {
                ResetMenuState();
                return;
            }

            var current = Event.current;
            if (current.type == EventType.Layout)
            {
                if (_betterMenuEscape)
                {
                    _betterMenuEscape = false;
                    CloseDrawerOrDialog();
                }
                _statusDetailsForLayout = _showStatusDetails;
                // A confirmed draft switch can queue a domain and a tab together.
                SyncPluginPickerActions();
                var previousDomain = _domain;
                var previousAdmin = _serverAdminForLayout;
                if (_pendingDomain.HasValue)
                {
                    if (_domain != _pendingDomain.Value)
                    {
                        _domain = _pendingDomain.Value;
                        _requestedTab = 0;
                    }
                    _pendingDomain = null;
                }
                GlossaryEditorWindow.SyncLayout();
                RefreshManagerIfRequested();
                if (_expanded && !_drawerVisible)
                {
                    _openedAt = _wideTick = Time.realtimeSinceStartup;
                    _wideProgress = _wideRequested ? 1f : 0f;
                }
                _drawerVisible = _expanded;
                if (!_drawerVisible) _appearanceOpen = false;
                _appearanceForLayout = _appearanceOpen;
                _jobRunningForLayout = IsJobRunning();
                _paidForLayout = _paidJob;
                _recoverableJobForLayout = _drawerVisible && _domain == WorkbenchDomain.ServerGameText ? ServerWorkbenchClient.RecoverableJobId() : null;
                _serverCapabilitiesForLayout = ServerTranslationFeature.Capabilities;
                _serverAvailableForLayout = _serverCapabilitiesForLayout != null;
                _serverLockedForLayout = _serverAvailableForLayout && !ServerWorkbenchClient.CanUseWorkbench;
                _readOnlyPlayerForLayout = _serverLockedForLayout && ServerWorkbenchClient.FikaReadOnly;
                _serverAdminForLayout = ServerWorkbenchClient.IsAdmin;
                _serverCanDiscoverForLayout = ServerTranslationFeature.CanDiscover;
                _serverDiscoveryRunningForLayout = ServerTranslationFeature.DiscoveryRunning;
                _serverDiscoveryStatusForLayout = ServerTranslationFeature.DiscoveryStatus;
                if (_domain == WorkbenchDomain.ServerGameText && !_serverAvailableForLayout)
                {
                    _domain = WorkbenchDomain.F12Settings;
                    _requestedTab = 0;
                }
                var server = _domain == WorkbenchDomain.ServerGameText;
                _serverAddressForLayout = _serverAvailableForLayout ? ServerTranslationFeature.CurrentServerAddress : null;
                _localSoloForLayout = _serverCapabilitiesForLayout?.IsLocalSolo(_serverAddressForLayout) == true;
                if (!server || !_drawerVisible || !_localSoloForLayout) _quickManualPending = false;
                _playerForLayout = server && ServerWorkbenchClient.FikaPlayer;
                _startForLayout = _startVisible;
                if (server && previousAdmin != _serverAdminForLayout)
                {
                    _pendingPage = new ServerContributionPage();
                    if (_exchange?.Server.Count > 0) _exchange = null;
                }
                _playerDraftForLayout = _playerDraft;
                var serverGeneration = ServerTranslationFeature.Generation;
                if (server && _apiServerGeneration != serverGeneration)
                    _pendingPage = new ServerContributionPage();
                _pendingPageForLayout = _pendingPage;
                _reviewPublishedForLayout = _reviewPublished || !(_serverCapabilitiesForLayout?.SupportsFeature("contribution-review") ?? false);
                var blocked = server && _serverLockedForLayout;
                var contextChanged = previousDomain != _domain || (server &&
                    (previousAdmin != _serverAdminForLayout || _apiServerGeneration != serverGeneration));
                _apiServerGeneration = serverGeneration;
                var apiTab = server && !_serverAdminForLayout ? 0 : 1;
                var defaultTab = apiTab == 0 ? ServerPlayerTabs.Length - 1 : 0;
                if (contextChanged || blocked || !_drawerVisible)
                {
                    ResetApiTab();
                    if (contextChanged || blocked)
                    {
                        _requestedGuideStep = 0;
                        _showServerConnection = false;
                    }
                    if (contextChanged || !_drawerVisible) _showServerAdminForm = false;
                    if (contextChanged || _requestedTab == apiTab) _requestedTab = defaultTab;
                }
                if (!server || !_drawerVisible || previousDomain != _domain) _chooseServerMethod = false;
                SyncServerStart(server);
                if (!server && _clientDestination.HasValue) _requestedTab = _clientDestination.Value;
                _clientDestination = null;
                _toolsForLayout = _compactToolsOpen;
                _methodForLayout = _chooseServerMethod && server && !blocked && ServerWorkbenchClient.Snapshot != null;
                _requestedTab = ClampWorkbenchTab(_requestedTab, _domain, _serverAdminForLayout);
                if (_methodForLayout) _requestedTab = defaultTab;
                if (_requestedTab == apiTab && !_apiTabAccepted) _apiTabAccepted = _apiNotice.Accepted;
                if (_requestedTab == apiTab && !_apiTabAccepted)
                {
                    _requestedTab = _selectedTab == apiTab ? defaultTab : ClampWorkbenchTab(_selectedTab, _domain, _serverAdminForLayout);
                    _pendingApiTab = apiTab;
                    _noticeScroll = Vector2.zero;
                    _paidNoticeUntil = Time.realtimeSinceStartup + 5f;
                }
                if (_requestedTab != apiTab) _apiTabAccepted = false;
                _paidNoticeForLayout = _pendingApiTab.HasValue;
                _overviewForLayout = ShowTranslationOverview(_overviewRequested, _domain, _requestedTab, _startForLayout, _appearanceForLayout);
                if (!server && _requestedTab != 0) _overviewRequested = false;
                if (_selectedTab != _requestedTab)
                {
                    _selectedTab = _requestedTab;
                    _sideScroll = Vector2.zero;
                    _requestedApiGuideStep = 0;
                    _requestedGuideStep = 0;
                    if (_domain == WorkbenchDomain.F12Settings) _nextBatchCheck = 0f;
                    _scroll = Vector2.zero;
                    WorkbenchGui.FocusControl(null);
                }
                if (_requestedApiGuideStep != _apiGuideStep)
                {
                    _apiGuideStep = _requestedApiGuideStep;
                    _scroll = Vector2.zero;
                }
                if (_requestedMachineWeb.HasValue)
                {
                    _machineWeb = _requestedMachineWeb.Value;
                    _requestedMachineWeb = null;
                    _requestedGuideStep = 0;
                    _nextBatchCheck = 0f;
                }
                if (_drawerVisible) _ = ServerWorkbenchClient.CheckIndexAsync(DateTime.UtcNow, IsJobRunning());
                _serverReadingForLayout = ServerWorkbenchClient.Refreshing;
                _serverErrorForLayout = ServerWorkbenchClient.Error;
                _indexMessageForLayout = ServerWorkbenchClient.IndexMessage;
                _indexProgressForLayout = ServerWorkbenchClient.IndexProgress;
                _sourceBlockedForLayout = ServerWorkbenchClient.SourceBlocked;
                _serverSnapshotForLayout = _drawerVisible && _domain == WorkbenchDomain.ServerGameText
                    ? ServerWorkbenchClient.Snapshot : null;
                if (_serverSnapshotForLayout != null) UpdateServerSelection(_serverSnapshotForLayout);
                if (_quickManualPending && _serverSnapshotForLayout != null && !_serverReadingForLayout)
                {
                    _quickManualPending = false;
                    if (_serverCapabilitiesForLayout.SupportsFeature("manual-exchange") &&
                        CanStartSoloEditor(_localSoloForLayout, _serverAdminForLayout, _selectedTab, _sourceBlockedForLayout,
                            _serverSnapshotForLayout, ServerSourceSelection))
                        _requestedGuideStep = 1;
                }
                if (_drawerVisible && _domain == WorkbenchDomain.F12Settings)
                {
                    _snapshots = JsoncLocalization.GetSnapshots();
                    if (_pendingCapture != null) _selectedPluginGuid = _pendingCapture.PluginGuid;
                    var selected = _snapshots.ToList().FindIndex(snapshot => snapshot.Guid == _selectedPluginGuid);
                    _pluginIndex = selected >= 0 ? selected : Mathf.Clamp(_pluginIndex, 0, Math.Max(0, _snapshots.Count - 1));
                    if (_snapshots.Count > 0)
                    {
                        var snapshot = _snapshots[_pluginIndex];
                        if (_selectedPluginGuid != snapshot.Guid) ResetEditor();
                        _selectedPluginGuid = snapshot.Guid;
                        if (!_selectionInitialized) { BatchSelection.Add(snapshot.Guid); _selectionInitialized = true; PersistPluginSelection(); }
                        BatchSelection.RemoveWhere(guid => !_snapshots.Any(candidate => candidate.Guid == guid));
                        _editorItems = snapshot.CreateWorkItems();
                        if (Time.realtimeSinceStartup >= _nextBatchCheck)
                        {
                            Inventories.Clear();
                            foreach (var candidate in _snapshots) Inventories[candidate.Guid] = JsoncLocalization.GetInventory(candidate);
                            _batchPlan = CreateBatchPlan(_selectedTab == 1, Inventories);
                            _batchItemCount = _batchPlan.ScopedItems;
                            _pendingAiCount = _batchPlan.TotalItems;
                            _nextBatchCheck = Time.realtimeSinceStartup + 1f;
                        }
                        if (_changePluginGuid != snapshot.Guid || Time.realtimeSinceStartup >= _nextChangeCheck)
                        {
                            _changes = JsoncLocalization.GetChanges(snapshot);
                            _hasBaseline = JsoncLocalization.HasBaseline(snapshot.Guid);
                            _changePluginGuid = snapshot.Guid;
                            _nextChangeCheck = Time.realtimeSinceStartup + 1f;
                        }
                        if (_pendingCapture != null)
                        {
                            var capturedIndex = _editorItems.ToList().FindIndex(item => item.Id == _pendingCapture.Id);
                            if (capturedIndex >= 0)
                            {
                                _editorIndex = capturedIndex;
                                _requestedGuideStep = 1;
                            }
                            _manualLoaded = false;
                            _scroll = Vector2.zero;
                        }
                    }
                    _pendingCapture = null;
                }
                if (_guideStep != _requestedGuideStep)
                {
                    _guideStep = _requestedGuideStep;
                    _scroll = Vector2.zero;
                    WorkbenchGui.FocusControl(null);
                }
                _guideFieldsForLayout = _showGuideFields;
                _trialSourceForLayout = _showTrialSource;
                _serverConnectionForLayout = _showServerConnection;
                _serverClipboardForLayout = _showServerClipboard;
                _serverAdminFormForLayout = _showServerAdminForm;
                if (!_drawerVisible || !server || contextChanged) _showServerAdminKey = false;
                if (!_serverConnectionForLayout || !server || !_serverAdminForLayout || !_drawerVisible) _confirmExitAdmin = false;
                _exchangeOpenForLayout = _exchangeOpen;
                _exchangeForLayout = _exchange;
                SyncServerPublishLayout();
                var dock = TranslationDrawerLayout.Calculate(externalRect ?? GetManagerRect(manager), ViewportWidth, ViewportHeight);
                var now = Time.realtimeSinceStartup;
                var animate = !_plugin.Appearance.ReduceMotion.Value;
                var delta = animate ? Mathf.Clamp01((now - _wideTick) / 0.22f) : 1f;
                _wideTick = now;
                _wideProgress = Mathf.Clamp01(_wideProgress + (_wideRequested ? delta : -delta));
                _drawerRect = TranslationDrawerLayout.Expand(dock, ViewportWidth, ViewportHeight, _wideProgress);
                if (contextChanged || !_drawerVisible) _sideScroll = Vector2.zero;
                _splitForLayout = _drawerRect.width >= TranslationDrawerLayout.SplitWidth;
                SyncSidePreview();
                SyncPageMotion(now, animate);
                SyncPluginPickerLayout();
                // Freeze the animated bounds for all input and paint events until the next Layout.
                var remaining = animate ? 1f - Mathf.Clamp01((now - _openedAt) / 0.16f) : 0f;
                _drawerRect.x += Mathf.Min(28f, ViewportWidth - _drawerRect.xMax) * remaining * remaining;
            }
            if (! _drawerVisible && !GlossaryEditorWindow.IsVisible && !_pickerVisible) return;

            var oldSkin = GUI.skin;
            var oldColor = GUI.color;
            var oldBackground = GUI.backgroundColor;
            var oldContent = GUI.contentColor;
            var oldEnabled = GUI.enabled;
            var oldDepth = WorkbenchGui.GetDepth();
            var pointerInside = _paidNoticeForLayout || _serverPublishForLayout != null || _pickerVisible ||
                GlossaryEditorWindow.IsVisible || _drawerRect.Contains(current.mousePosition);
            _drawerOwnsPointer = pointerInside;
            try
            {
                TranslationPanelTheme.Ensure(oldSkin, _plugin.Appearance);
                GUI.skin = TranslationPanelTheme.Skin;
                GUI.color = GUI.backgroundColor = GUI.contentColor = Color.white;
                GUI.enabled = true;
                WorkbenchGui.SetDepth(oldDepth - 10);
                if (current.type == EventType.KeyDown && current.keyCode == KeyCode.Escape)
                {
                    if (!externalRect.HasValue) CloseDrawerOrDialog();
                    current.Use();
                }
                if (_paidNoticeForLayout)
                {
                    var width = Mathf.Min(_drawerRect.width, 460);
                    const float height = 310f;
                    var rect = new Rect((ViewportWidth - width) * 0.5f, (ViewportHeight - height) * 0.5f, width, height);
                    GUILayout.Window(PaidNoticeWindowId, rect, (GUI.WindowFunction)DrawPaidNotice, GUIContent.none, GUI.skin.window);
                    WorkbenchGui.BringWindowToFront(PaidNoticeWindowId);
                }
                else if (_serverPublishForLayout != null)
                {
                    var width = Mathf.Min(_drawerRect.width, 460);
                    const float height = 320f;
                    var rect = new Rect((ViewportWidth - width) * 0.5f, (ViewportHeight - height) * 0.5f, width, height);
                    GUILayout.Window(ServerPublishWindowId, rect, (GUI.WindowFunction)DrawServerPublishConfirmation, GUIContent.none, GUI.skin.window);
                    WorkbenchGui.BringWindowToFront(ServerPublishWindowId);
                }
                else if (_pickerVisible) DrawPluginPicker();
                else if (GlossaryEditorWindow.IsVisible) GlossaryEditorWindow.Draw();
                else
                {
                    GUILayout.Window(DrawerWindowId, _drawerRect, (GUI.WindowFunction)DrawDrawerWindow, GUIContent.none, GUI.skin.window,
                        GUILayout.Width(_drawerRect.width), GUILayout.Height(_drawerRect.height));
                    WorkbenchGui.BringWindowToFront(DrawerWindowId);
                }
                if (pointerInside)
                {
                    WorkbenchGui.ResetInputAxes();
                    if (current.isMouse || current.type == EventType.ScrollWheel || current.type == EventType.ContextClick)
                        current.Use();
                }
            }
#if IL2CPP
            catch (Il2CppInterop.Runtime.Il2CppException ex) when
                (ex.Message != null && ex.Message.IndexOf("ExitGUIException", StringComparison.Ordinal) >= 0) { throw; }
#else
            catch (ExitGUIException) { throw; }
#endif
            catch (Exception ex)
            {
                ServerWorkbenchClient.CloseIndexPanel();
                _expanded = false;
                _captureActive = false;
                ResetApiTab();
                ResetPluginPicker();
                if (_log != null) _log.LogError("Translation drawer failed: " + ex);
            }
            finally
            {
                GUI.skin = oldSkin;
                GUI.color = oldColor;
                GUI.backgroundColor = oldBackground;
                GUI.contentColor = oldContent;
                GUI.enabled = oldEnabled;
                WorkbenchGui.SetDepth(oldDepth);
            }
        }

        private static void CloseDrawerOrDialog()
        {
            if (_pendingApiTab.HasValue) { ResetApiTab(); RequestGuiRefresh(); }
            else if (_pendingServerPublish != null) { _pendingServerPublish = null; RequestGuiRefresh(); }
            else if (_pickerVisible) QueuePluginPicker(CancelPluginPicker);
            else if (GlossaryEditorWindow.IsVisible) GlossaryEditorWindow.RequestClose();
            else if (_compactToolsOpen) ToggleTools();
            else if (_appearanceOpen) ToggleAppearance();
            else CloseDrawer();
        }

        private static void DrawLayerToggle(BepInEx.Configuration.ConfigEntry<bool> entry, string label, float width)
        {
            var value = TranslationPanelTheme.Toggle(entry.Value, label, GUILayout.Width(width));
            if (value != entry.Value)
                entry.Value = value;
        }

        private static void DrawDrawerWindow(int id)
        {
            GUILayout.BeginVertical(TranslationPanelTheme.Toolbar);
            GUILayout.BeginHorizontal();
            GUILayout.Label(_toolsForLayout ? "工作台工具" : _appearanceForLayout ? "工作台外观" : "汉化工作台",
                TranslationPanelTheme.Title, GUILayout.MinWidth(0f), GUILayout.ExpandWidth(true));
            if (!_appearanceForLayout && GUILayout.Button(Content(_wideRequested ? "还原" : "展开", "在侧栏和宽屏工作区之间切换"),
                TranslationPanelTheme.Nav, GUILayout.Width(54f)))
            {
                _wideRequested = !_wideRequested;
                RequestGuiRefresh();
            }
            var back = _appearanceForLayout || _toolsForLayout;
            if (GUILayout.Button(Content(back ? "返回" : "×", back ? "返回上一页 · Esc" : "关闭工作台 · Esc"),
                back ? TranslationPanelTheme.Selected : TranslationPanelTheme.Nav, GUILayout.Width(back ? 54f : 38f)))
            {
                if (_toolsForLayout) ToggleTools();
                else
                {
                    if (_appearanceForLayout) ToggleAppearance(); else CloseDrawer();
                    RequestGuiRefresh();
                }
            }
            GUILayout.EndHorizontal();
            DrawNavigation();
            GUILayout.EndVertical();
            var oldTint = GUI.color;
            if (Event.current.type == EventType.Repaint)
                GUI.color = new Color(1f, 1f, 1f, .72f + .28f * _pageProgress);
            if (_splitForLayout)
            {
                GUILayout.BeginHorizontal(GUILayout.ExpandHeight(true));
                GUILayout.BeginVertical(GUILayout.Width(MainWidth), GUILayout.ExpandHeight(true));
            }
            DrawWorkspace();
            if (_splitForLayout)
            {
                GUILayout.EndVertical();
                GUILayout.Space(12f);
                if (_appearanceForLayout) DrawAppearanceSample();
                else DrawSidePreview();
                GUILayout.EndHorizontal();
            }
            GUI.color = oldTint;
            DrawTooltip();
        }

        internal static bool ShowTranslationOverview(bool requested, WorkbenchDomain domain, int tab, bool home, bool appearance) =>
            requested && domain == WorkbenchDomain.F12Settings && tab == 0 && !home && !appearance;

        private static bool _overviewForLayout, _toolsForLayout;
        private static int? _clientDestination;
        private static bool Narrow => MainWidth < 328f;
        private static Action _footerAction, _previousStep;
        private static Vector2 _toolsScroll;
        private static string _stepStatus;

        private static void NavigateClient(int tab, bool overview = false, bool web = false, bool home = false)
        {
            GuardEditorNavigation(() =>
            {
                SelectDomain(WorkbenchDomain.F12Settings);
                _startVisible = home;
                _overviewRequested = overview;
                _compactToolsOpen = false;
                _appearanceOpen = _captureActive = false;
                _clientDestination = tab;
                _requestedMachineWeb = tab == 2 ? (bool?)web : null;
                _requestedGuideStep = _overviewForLayout && !overview && !home && tab == 0 && _selectedTab == 0 &&
                    _editorItems.Count > 0 ? 1 : 0;
                _requestedApiGuideStep = 0;
                _sideScroll = _scroll = Vector2.zero;
                RequestGuiRefresh();
            });
        }

        private static void ToggleTools()
        {
            _compactToolsOpen = !_toolsForLayout;
            _toolsScroll = Vector2.zero;
            RequestGuiRefresh();
        }

        private static bool NavButton(string title, string help, bool active)
        {
            return GUILayout.Button(Content(title, help), active ? TranslationPanelTheme.ActiveStep : TranslationPanelTheme.Nav,
                GUILayout.MinWidth(0f), GUILayout.ExpandWidth(true));
        }

        private static void DrawNavigation()
        {
            var home = !_toolsForLayout && _startForLayout && !_appearanceForLayout;
            var update = !_toolsForLayout && !_appearanceForLayout && !_startForLayout && _domain == WorkbenchDomain.F12Settings && _selectedTab == 4;
            GUILayout.BeginHorizontal();
            GUI.enabled = !_jobRunningForLayout;
            if (NavButton("首页", "查看插件状态和快捷操作", home)) NavigateClient(0, home: true);
            if (NavButton("翻译", "选择翻译方式和工作区", !_toolsForLayout && !home && !update && !_appearanceForLayout))
                NavigateClient(0, overview: true);
            if (NavButton("更新", "核对插件原文变化与翻译基准", update)) NavigateClient(4);
            GUI.enabled = true;
            if (NavButton("外观", "调整配色、缩放和动画", !_toolsForLayout && _appearanceForLayout))
            {
                if (_toolsForLayout && _appearanceForLayout) ToggleTools();
                else { ToggleAppearance(); RequestGuiRefresh(); }
            }
            if (NavButton(_toolsForLayout ? "收起" : "更多 ▾", "工作区、网页草稿与维护", _toolsForLayout)) ToggleTools();
            GUILayout.EndHorizontal();
        }

        // Each page owns one scrolling body. Navigation, connection and task controls stay fixed.
        private static void DrawWorkspace()
        {
            DrawCompactServerStatus();
            _footerAction = _previousStep = null;
            _stepStatus = null;
            var position = _toolsForLayout ? _toolsScroll : _appearanceForLayout ? _appearanceScroll : _scroll;
            position = GUILayout.BeginScrollView(position, false, false, GUILayout.ExpandHeight(true));
            if (_toolsForLayout) _toolsScroll = position;
            else if (_appearanceForLayout) _appearanceScroll = position;
            else _scroll = position;
            GUILayout.BeginVertical(GUILayout.Width(Mathf.Max(1f, MainWidth - 22f)));
            if (_toolsForLayout) DrawMoreTools();
            else if (_appearanceForLayout) DrawAppearance();
            else if (_startForLayout) DrawStartPage();
            else DrawTaskPanel();
            GUILayout.EndVertical();
            GUILayout.EndScrollView();
            DrawTaskFooter();
        }

        private static void DrawMoreTools()
        {
            GUILayout.BeginVertical(TranslationPanelTheme.Inset);
            GUILayout.Label("工作区", TranslationPanelTheme.Caption);
            GUILayout.BeginHorizontal();
            GUI.enabled = !_jobRunningForLayout;
            if (NavButton("F12 插件设置", "翻译插件名称、分类、设置和控件", _domain == WorkbenchDomain.F12Settings))
                NavigateClient(0, overview: true);
            GUI.enabled = !_jobRunningForLayout && _serverAvailableForLayout;
            if (NavButton("服务端游戏文本", ServerTranslationFeature.DomainTooltip, _domain == WorkbenchDomain.ServerGameText))
                GuardEditorNavigation(OpenServerWorkspace);
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            DrawAuxiliaryTools();
            GUILayout.BeginHorizontal();
            GUI.enabled = !_jobRunningForLayout;
            if (NavButton("网页回填", "复制单条原文，翻译后贴回本次游戏", false)) NavigateClient(2, web: true);
            GUI.enabled = true;
            WebWorkbenchBridge.DrawDraftToggle();
            GUILayout.EndHorizontal();
            WebWorkbenchBridge.DrawDetails(HasUnsavedManualDraft, _jobRunningForLayout);
            DrawMaintenance();
            GUILayout.EndVertical();
        }

        private static void DrawAuxiliaryTools()
        {
            GUILayout.Label("辅助工具", TranslationPanelTheme.Caption);
            GUILayout.BeginHorizontal();
            if (NavButton("术语表", "编辑本机 F12 和网页 AI 共用的术语表", false))
            {
                _captureActive = false;
                GlossaryEditorWindow.Show();
            }
            if (NavButton("打开网页", "打开独立网页工作台，批量校对、管理任务或编辑 CFG", false))
                SetStatus(WebWorkbenchBridge.OpenFromCompact());
            GUILayout.EndHorizontal();
        }

        private static void DrawMaintenance()
        {
            GUILayout.Label("维护", TranslationPanelTheme.Caption);
            GUILayout.BeginHorizontal();
            GUI.enabled = !_jobRunningForLayout;
            if (NavButton("显示范围", "设置译文层和批量翻译字段", _domain == WorkbenchDomain.F12Settings && _selectedTab == 3))
                NavigateClient(3);
            var updateLabel = !_toolsForLayout && _overviewForLayout && _changes.Count > 0 ? "原文变化 " + _changes.Count + " 条" : "检查更新";
            if (NavButton(updateLabel, "核对新增、变化或移除的原文", _domain == WorkbenchDomain.F12Settings && _selectedTab == 4))
                NavigateClient(4);
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        private static void DrawTaskPanel()
        {
            var server = _domain == WorkbenchDomain.ServerGameText;
            if (server ? !_serverLockedForLayout && _serverSnapshotForLayout != null : _selectedTab < 3)
                DrawMethodBar(server);
            else if (!server) GUILayout.Label(_selectedTab == 3 ? "显示范围" : "翻译更新", TranslationPanelTheme.Section);
            if (server) DrawServerGameTextDomain();
            else if (_overviewForLayout) DrawTranslationOverview();
            else if (_selectedTab == 3) DrawTranslationScope();
            else if (_snapshots.Count == 0) DrawNotice("等待插件设置加载", false);
            else if (_selectedTab == 0) DrawManualGuide();
            else if (_selectedTab == 1) DrawApiGuide(null);
            else if (_selectedTab == 2) DrawClientMachineGuide();
            else
            {
                DrawPluginSelector(_snapshots);
                DrawChangeReview(_snapshots[_pluginIndex]);
            }
        }

        private static void DrawMethodBar(bool server)
        {
            var labels = WorkbenchTabs(_domain, _serverAdminForLayout);
            if (_overviewForLayout || _methodForLayout) GUILayout.Label("翻译方式", TranslationPanelTheme.Caption);
            GUI.enabled = !_jobRunningForLayout;
            GUILayout.BeginHorizontal();
            for (var i = 0; i < 3; i++)
            {
                var tab = MethodTab(i, _domain, _serverAdminForLayout);
                var active = !_methodForLayout && tab == _selectedTab;
                GUI.enabled = !_jobRunningForLayout && (!_methodForLayout || i == 0 ||
                    (!_sourceBlockedForLayout && _serverSnapshotForLayout.Entries.Count > 0));
                if (!NavButton(labels[tab], TabHelp(labels[tab]), active) || active) continue;
                if (server) ChooseServerMethod(tab);
                else NavigateClient(tab, _overviewForLayout);
            }
            GUILayout.EndHorizontal();
            GUI.enabled = !_jobRunningForLayout;
            if (server && _serverAdminForLayout)
            {
                GUILayout.BeginHorizontal();
                for (var tab = 3; tab < labels.Length; tab++)
                    if (NavButton(labels[tab], TabHelp(labels[tab]), tab == _selectedTab) && tab != _selectedTab)
                        ChooseServerMethod(tab);
                GUILayout.EndHorizontal();
            }
            GUI.enabled = true;
        }

        // The player protocol orders AI, machine and submission differently from the admin tabs.
        internal static int MethodTab(int method, WorkbenchDomain domain, bool admin) =>
            domain == WorkbenchDomain.ServerGameText && !admin ? (method + 2) % 3 : method;

        private static void DrawTranslationOverview()
        {
            if (_snapshots.Count == 0) { DrawNotice("等待插件设置加载", false); return; }
            DrawCompactCurrentPlugin();
            DrawAuxiliaryTools();
            DrawMaintenance();
        }

        private static string ServerRoleLabel => !_serverAvailableForLayout ? "未连接" : _serverLockedForLayout ? "只读" :
            _localSoloForLayout ? "本机" :
            _serverAdminForLayout ? "管理" : _serverCapabilitiesForLayout.FikaDetected ? "投稿" : "已连接";

        private static void DrawCompactServerStatus()
        {
            GUILayout.BeginHorizontal(TranslationPanelTheme.Inset);
            var status = ServerRoleLabel;
            var help = _serverAvailableForLayout ? ServerTranslationFeature.DomainTooltip : _serverDiscoveryStatusForLayout;
            var text = !_serverAvailableForLayout && !Narrow ? "未连接 SimpleTranslatorCS" : status;
            GUILayout.Label(Content("● 服务端文本 · " + text, help), TranslationPanelTheme.SingleLine, GUILayout.MinWidth(0f));
            GUI.enabled = !_jobRunningForLayout && !_serverDiscoveryRunningForLayout;
            if (!_serverAvailableForLayout && _serverCanDiscoverForLayout)
            {
                if (GUILayout.Button(Content(_serverDiscoveryRunningForLayout ? "检测中" : "重新检测", help),
                    TranslationPanelTheme.Nav, GUILayout.Width(74f))) ServerTranslationFeature.RetryDiscovery();
            }
            else if (_serverAvailableForLayout)
            {
                var server = _domain == WorkbenchDomain.ServerGameText && !_startForLayout && !_appearanceForLayout;
                var enter = _localSoloForLayout ? "翻译游戏" : "进入 ›";
                if (GUILayout.Button(Content(server ? "返回 F12" : enter,
                    !server && _localSoloForLayout ? "自动验证本机 SPT 并打开待译文本。不会自动提交或调用翻译平台。" : help),
                    TranslationPanelTheme.Nav, GUILayout.Width(82f)))
                {
                    if (server) NavigateClient(0, overview: true);
                    else GuardEditorNavigation(OpenServerWorkspace);
                }
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        private static void DrawCompactCurrentPlugin()
        {
            var snapshot = _snapshots[Mathf.Clamp(_pluginIndex, 0, _snapshots.Count - 1)];
            TranslationInventory inventory;
            if (!Inventories.TryGetValue(snapshot.Guid, out inventory)) inventory = JsoncLocalization.GetInventory(snapshot);
            var total = Math.Max(0, inventory.Total);
            var translated = Math.Max(0, Math.Min(total, inventory.Translated));
            var percent = total == 0 ? 0 : translated * 100 / total;
            GUILayout.BeginVertical(TranslationPanelTheme.Inset);
            GUILayout.BeginHorizontal();
            GUILayout.Label(Content(PluginDisplayName(snapshot), PluginDisplayName(snapshot) + "\n" + snapshot.Guid), TranslationPanelTheme.SingleLine, GUILayout.MinWidth(0f));
            GUILayout.Label(Content(total == 0 ? "无待译" : "已处理 " + percent + "%", inventory.Details), TranslationPanelTheme.ConnectionStatus, GUILayout.ExpandWidth(false));
            GUILayout.EndHorizontal();
            DrawMeter(percent / 100f);
            GUILayout.Label(Content("待译 " + Math.Max(0, total - translated) + "　保护 " + inventory.Protected,
                "已处理 " + translated + " / " + total + "，排除 " + inventory.Excluded + "。保护含原生中文、按键和型号，AI 可判断混排并保留原文，普通机翻跳过疑似项。\n" +
                (snapshot.AuditUnavailable ? "配置定义暂不可核对" : "配置定义 " + snapshot.ConfigDefinitions + "，隐藏 " + snapshot.HiddenDefinitions +
                 "，未匹配 " + snapshot.UnmatchedDefinitions + "。未匹配可能来自菜单过滤或延迟绑定。")), TranslationPanelTheme.Caption);
            GUI.enabled = !_jobRunningForLayout;
            if (GUILayout.Button(Content("更换插件 ▾", "按名称、中文名或 GUID 搜索并选择当前插件。"), TranslationPanelTheme.SecondaryAction))
                QueuePluginPicker(() => OpenPluginPicker(false));
            GUI.enabled = true;
            GUILayout.EndVertical();
        }

        private static void SetFooterAction(string label, Action action, bool ready)
        {
            _footerAction = () =>
            {
                GUI.enabled = ready && !_jobRunningForLayout;
                if (GUILayout.Button(label, TranslationPanelTheme.Primary, GUILayout.MinWidth(0f))) action();
                GUI.enabled = true;
            };
        }

        private static void DrawTaskFooter()
        {
            var client = _domain == WorkbenchDomain.F12Settings;
            var title = _toolsForLayout ? "工具" : _appearanceForLayout ? "外观" : _startForLayout ? "首页" :
                !client && (_methodForLayout || _serverSnapshotForLayout == null || _serverLockedForLayout) ? "服务端游戏文本" :
                client && _selectedTab == 2 && _machineWeb ? "网页回填" : WorkbenchTabs(_domain, _serverAdminForLayout)[_selectedTab];
            var target = client && !_appearanceForLayout && !_startForLayout &&
                UsesBatchPluginSelection(_selectedTab, _machineWeb) ? _batchPlan.SelectedPlugins + " 个插件" :
                client && _snapshots.Count != 0 ? PluginDisplayName(_snapshots[_pluginIndex]) :
                !client ? ServerRoleLabel : "F12";
            GUILayout.BeginVertical(TranslationPanelTheme.Toolbar);
            GUILayout.BeginHorizontal();
            GUILayout.Label(Content(title + " · " + target, "当前任务 · " + title + " · " + target),
                TranslationPanelTheme.SingleLine, GUILayout.MinWidth(0f));
            if (HasUnsavedManualDraft) GUILayout.Label("未保存 1 条", TranslationPanelTheme.Caption, GUILayout.ExpandWidth(false));
            else if (_stepStatus != null) GUILayout.Label(_stepStatus, TranslationPanelTheme.Caption, GUILayout.ExpandWidth(false));
            GUILayout.EndHorizontal();
            if (!_toolsForLayout && !_appearanceForLayout && !_startForLayout && !_overviewForLayout && client && _snapshots.Count > 0 && !_jobRunningForLayout)
                DrawPrimaryAction();
            if (!_jobRunningForLayout) DrawTaskNavigation(client);
            DrawJobStatus();
            GUILayout.EndVertical();
        }

        private static bool OnApiPage =>
                !_toolsForLayout && !_appearanceForLayout && !_startForLayout && !_overviewForLayout &&
                _selectedTab == MethodTab(1, _domain, _serverAdminForLayout) &&
                (_domain == WorkbenchDomain.F12Settings || (!_serverLockedForLayout && !_methodForLayout && _serverSnapshotForLayout != null));

        private static void DrawTaskNavigation(bool client)
        {
            GUILayout.BeginHorizontal();
            if (_toolsForLayout)
            {
                if (NavButton("返回工作台", "收起工具，继续当前任务", false)) ToggleTools();
            }
            else if (_appearanceForLayout)
            {
                if (NavButton("返回工作台", "继续之前的任务", false)) { ToggleAppearance(); RequestGuiRefresh(); }
            }
            else if (_startForLayout)
            {
                if (_snapshots.Count > 0 && NavButton("抓取编辑", "点击设置文字，定位人工编辑。", false)) ToggleCapture();
                if (NavButton("作者工作区 ›", "人工编辑、API 批量翻译、机器翻译及回填", true)) NavigateClient(0, overview: true);
            }
            else
            {
                if (_previousStep != null)
                {
                    if (NavButton("‹ 上一步", "返回当前任务的上一步", false)) _previousStep();
                }
                else if (NavButton("返回首页", "回到插件状态和快捷操作", false)) NavigateClient(0, home: true);
                if (_overviewForLayout && _snapshots.Count > 0)
                {
                    if (GUILayout.Button(Content("开始编辑 ›", "编辑当前插件的人工译文"), TranslationPanelTheme.Primary, GUILayout.MinWidth(0f)))
                        NavigateClient(0);
                }
                else if (_footerAction != null) _footerAction();
                else if (!_overviewForLayout && _stepStatus == null && client && NavButton("翻译工作区", "返回翻译方式选择", false))
                    NavigateClient(0, overview: true);
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        private static void SelectDomain(WorkbenchDomain domain)
        {
            if (domain == WorkbenchDomain.ServerGameText && !ServerTranslationFeature.IsAvailable)
                return;
            if (_domain == domain)
                return;
            _pendingDomain = domain;
            _scroll = Vector2.zero;
            _captureActive = false;
            _pendingCapture = null;
            _capturedItem = null;
            WorkbenchGui.FocusControl(null);
        }

        private static string[] WorkbenchTabs(WorkbenchDomain domain, bool admin) =>
            domain == WorkbenchDomain.F12Settings ? Tabs : admin ? ServerAdminTabs : ServerPlayerTabs;

        private static string TabHelp(string label)
        {
            switch (label)
            {
                case "人工精翻": return "选一项设置，自己修改并预览译文。";
                case "AI 批量": return "选定范围后，使用 AI 翻译平台批量翻译。";
                case "机器翻译": return "使用机器翻译平台翻译所选文本。";
                case "显示范围": return "选择哪些类型的 F12 设置显示汉化。";
                case "翻译更新": return "检查插件更新后新增、改变或移除的原文。";
                case "人工译文": return "导出待译游戏文本，校对后回填。";
                case "人工投稿": return "将人工译文提交给服主审核。";
                case "译文校对": return "核对服务端已有译文，处理待审核的投稿。";
                case "文件检查": return "查看服务端译文文件及原文基准。";
                default: return label;
            }
        }

        internal static int ClampWorkbenchTab(int tab, WorkbenchDomain domain, bool admin) =>
            Math.Max(0, Math.Min(tab, WorkbenchTabs(domain, admin).Length - 1));

        private static void DrawServerGameTextDomain()
        {
            var capabilities = _serverCapabilitiesForLayout;
            if (capabilities == null)
                return;

            GUILayout.BeginVertical(TranslationPanelTheme.Inset);
            GUILayout.BeginHorizontal();
            var snapshot = _serverSnapshotForLayout;
            var compact = snapshot != null && !_serverLockedForLayout && !_methodForLayout;
            var version = string.IsNullOrWhiteSpace(capabilities.ServerVersion) ? "未知版本" : "v" + capabilities.ServerVersion;
            var server = (capabilities.FikaDetected ? "Fika 联机" : "服务端") + " · " + version;
            var role = _playerForLayout ? "玩家投稿 · 本机翻译" : _serverAdminForLayout ?
                (capabilities.FikaDetected ? "全服正式译文" : "自动更新到游戏") : "投稿需服主审核";
            GUILayout.Label(Content(compact ? role : server, server + "\n" + ServerTranslationFeature.DomainTooltip),
                TranslationPanelTheme.SingleLine, GUILayout.MinWidth(0f));
            if (compact) DrawServerToolsToggle();
            GUILayout.EndHorizontal();

            if (!_serverLockedForLayout && !string.IsNullOrEmpty(_indexMessageForLayout))
            {
                DrawIndexProgress();
                if (snapshot != null && !_playerForLayout && !_serverConnectionForLayout)
                    DrawServerReadCatalog("刷新可翻译文本");
            }
            if (_serverLockedForLayout)
            {
                if (_readOnlyPlayerForLayout)
                {
                    GUILayout.Label(Content("玩家 · 只读", "服主未开放投稿。可同步已发布译文、查询本人回执，或重新检查投稿权限。"), TranslationPanelTheme.Caption);
                    DrawServerUseTranslations(capabilities);
                    GUILayout.BeginHorizontal();
                    GUI.enabled = !_jobRunningForLayout && !_serverReadingForLayout;
                    DrawServerContributionReceipt(capabilities);
                    if (GUILayout.Button(Content("刷新权限", "服主重新开放投稿后，点击这里读取可投稿文本。")))
                    {
                        _chooseServerMethod = true;
                        _requestedTab = 2;
                        StartServerRefresh();
                        RequestGuiRefresh();
                    }
                    GUI.enabled = true;
                    GUILayout.EndHorizontal();
                }
                else GUILayout.Label(Content("只读模式", "加入游戏后即可使用服主已发布的中文。通过返回 F12 编辑本机设置。"), TranslationPanelTheme.Caption);
                DrawServerAccessOptions(capabilities);
            }
            else if (_playerForLayout && (!compact || _serverConnectionForLayout))
            {
                if (!compact) GUILayout.Label(Content("玩家投稿 · 本机翻译", "服主审核后全服生效。平台密钥只发给你选择的翻译平台。"), TranslationPanelTheme.Caption);
                DrawServerUseTranslations(capabilities);
                GUILayout.BeginHorizontal();
                DrawServerReadCatalog(snapshot == null ? "查看可投稿文本" : "刷新投稿目录", playerOnly: true);
                DrawServerContributionReceipt(capabilities);
                GUILayout.EndHorizontal();
                DrawServerAccessOptions(capabilities);
            }
            else if (snapshot == null)
            {
                GUILayout.Label(Content("已发布译文", "只想用现成汉化，可以直接更新到当前游戏。"), TranslationPanelTheme.Caption);
                DrawServerUseTranslations(capabilities);
                if (capabilities.WriteAuthRequired && !_serverAdminForLayout && capabilities.SupportsFeature("admin-access"))
                {
                    if (_localSoloForLayout)
                    {
                        GUILayout.Label(Content("本机授权", "要补翻物品、任务等文本，先查看缺哪些中文。工作台会尝试读取本机 SPT 的管理密钥。"), TranslationPanelTheme.Caption);
                        DrawServerReadCatalog("连接本机并翻译", localAuthorization: true);
                        DrawServerAccessOptions(capabilities);
                    }
                    else
                    {
                        GUILayout.Label(Content("需要管理员验证", "要翻译新文本，请验证一次服务端密钥。本次连接内可以继续使用。"), TranslationPanelTheme.Caption);
                        DrawServerAccess(capabilities);
                    }
                }
                else DrawServerReadCatalog("查看待翻译文本");
            }

            if (!_serverLockedForLayout && !_playerForLayout && (!compact || _serverConnectionForLayout))
            {
                if (snapshot != null)
                {
                    if (!compact) GUILayout.Label(Content(_serverAdminForLayout ? (capabilities.FikaDetected ? "管理员 · 全服发布" : "管理员 · 正式译文") : "玩家 · 待审核",
                        _serverAdminForLayout ? "保存或批准后会更新服务端正式译文。" : "服主批准投稿后，其他玩家才能使用。"), TranslationPanelTheme.Caption);
                    GUILayout.BeginHorizontal();
                    if (capabilities.FikaDetected) DrawServerUseTranslations(capabilities);
                    GUI.enabled = !_jobRunningForLayout;
                    if (_serverAdminForLayout && capabilities.SupportsFeature("contribution-review") && _selectedTab != 3 &&
                        GUILayout.Button("审核玩家投稿")) OpenContributionReview();
                    GUI.enabled = true;
                    GUILayout.EndHorizontal();
                }
                if (!compact) DrawServerToolsToggle();
                if (_serverConnectionForLayout)
                {
                    if (snapshot != null) DrawServerReadCatalog("刷新可翻译文本");
                    else if (!_serverAdminForLayout && capabilities.SupportsFeature("contribution-review"))
                        DrawServerReadCatalog("协助服主翻译", playerOnly: true);
                    if (snapshot != null && !capabilities.FikaDetected) DrawServerUseTranslations(capabilities);
                    if (snapshot != null && _serverAdminForLayout && capabilities.SupportsFeature("hot-reload"))
                    {
                        GUI.enabled = !_jobRunningForLayout;
                        if (GUILayout.Button(Content(capabilities.FikaDetected ? "发布服务端已安装的译文" : "应用服务端已安装的译文",
                            "适合刚安装或改过 JSONC 汉化文件的情况。")))
                        {
                            RequestServerWrite("应用已安装的译文", "重新读取服务器上的 JSONC 译文文件并发布。", ServerWorkbenchClient.ReloadAsync);
                            RequestGuiRefresh();
                        }
                        GUI.enabled = true;
                    }
                    if ((snapshot != null || _serverAdminForLayout) && (capabilities.WriteAuthRequired || capabilities.FikaDetected))
                        DrawServerAccessOptions(capabilities);
                    DrawServerHistory(capabilities);
                }
            }
            GUILayout.EndVertical();

            if (_serverLockedForLayout) return;
            if (!_playerForLayout && _recoverableJobForLayout != null && !_jobRunningForLayout)
            {
                if (GUILayout.Button(Content("查询上次任务", "仅查询任务进度，不发送翻译请求。")))
                {
                    BeginJob("正在查询上次服务端任务", 0, paid: true);
                    _serverJobActive = true;
                    _serverStopRequested = _plugin.AiStopped.Value;
                    _job = RunServerJobAsync(null, "ai", false, _recoverableJobForLayout);
                }
            }
            if (snapshot == null)
            {
                if (_sourceBlockedForLayout) return;
                if (_serverReadingForLayout)
                    DrawNotice("正在查找未汉化的游戏文本…", false);
                else if (!string.IsNullOrWhiteSpace(_serverErrorForLayout))
                    DrawNotice("未能读取游戏文本：" + _serverErrorForLayout, true);
                return;
            }
            if (snapshot.RestartRequired)
                DrawNotice("部分任务、对话或文件变更需重启服务端后生效。", true);

            if (_methodForLayout)
            {
                var count = snapshot.Entries.Count;
                GUILayout.Label(Content(_sourceBlockedForLayout ? "等待更新目录" : count == 0 ? "当前没有待译文本" : count + " 条待译",
                    _serverAdminForLayout ? "可先试译最多 5 条，合格译文将保存。" : "核对译文后提交服主审核。"), TranslationPanelTheme.Inset);
                return;
            }
            if (_playerForLayout && _selectedTab != 2)
                DrawPlayerGuide(snapshot, _selectedTab == 0);
            else if (!_serverAdminForLayout)
            {
                if (_selectedTab == 0) DrawApiGuide(snapshot);
                else if (_selectedTab == 1) DrawMachineGuide(snapshot);
                else DrawServerManualGuide(snapshot);
            }
            else if (_selectedTab == 0) DrawServerManualGuide(snapshot);
            else if (_selectedTab == 1) DrawApiGuide(snapshot);
            else if (_selectedTab == 2) DrawMachineGuide(snapshot);
            else if (_selectedTab == 3) DrawServerScope(snapshot);
            else DrawServerBaseline(snapshot);
        }

        private static void DrawServerToolsToggle()
        {
            if (GUILayout.Button(Content(_serverConnectionForLayout ? "收起操作" : "服务端操作",
                "刷新目录、同步译文、查询记录与管理员验证"), TranslationPanelTheme.Nav, GUILayout.Width(92f)))
            {
                _showServerConnection = !_serverConnectionForLayout;
                RequestGuiRefresh();
            }
        }

        private static void DrawServerAccessOptions(ServerTranslationCapabilities capabilities)
        {
            if (_serverAdminForLayout) { DrawServerAccess(capabilities); return; }
            if (GUILayout.Button(_serverAdminFormForLayout ? "收起管理员验证" : "服主验证"))
            {
                _showServerAdminForm = !_serverAdminFormForLayout;
                _showServerAdminKey = false;
                RequestGuiRefresh();
            }
            if (_serverAdminFormForLayout) DrawServerAccess(capabilities);
        }

        private static void DrawServerAccess(ServerTranslationCapabilities capabilities)
        {
            if (_serverAdminForLayout)
            {
                GUI.enabled = !_jobRunningForLayout && !_serverReadingForLayout;
                if (GUILayout.Button(Content(_confirmExitAdmin ? "确认退出并清除未存草稿" : "退出管理",
                    "清除本次授权、未保存的服务端编辑和待确认的发布操作。已发布的译文保持不变。")))
                {
                    if (!_confirmExitAdmin) _confirmExitAdmin = true;
                    else
                    {
                        ClearServerCredentials();
                        _showServerAdminForm = _showServerConnection = false;
                        _requestedTab = 2;
                        SetStatus("已退出管理。");
                    }
                    RequestGuiRefresh();
                }
                GUI.enabled = true;
                return;
            }
            var validation = _serverAdminKey == ServerWorkbenchClient.AdminKey ? ServerWorkbenchClient.AdminValidationState :
                string.IsNullOrWhiteSpace(_serverAdminKey) ? "empty" : "unverified";
            var savedColor = GUI.color;
            GUI.color = validation == "verified" ? new Color(0.65f, 1f, 0.7f) : validation == "rejected" ? new Color(1f, 0.6f, 0.6f) : new Color(1f, 0.9f, 0.55f);
            GUILayout.BeginVertical(GUI.skin.box);
            GUI.color = savedColor;
            var savedContentColor = GUI.contentColor;
            GUI.contentColor = Color.white;
            var statusColor = validation == "verified" ? (TranslationPanelTheme.LightCards ? "#006B2D" : "#79F59A") : validation == "rejected"
                ? (TranslationPanelTheme.LightCards ? "#A01010" : "#FF7777") : (TranslationPanelTheme.LightCards ? "#805600" : "#FFDD66");
            var statusText = validation == "verified" ? "已获得编辑权限" : validation == "rejected" ? "验证失败，请核对服务端密钥"
                : validation == "empty" ? "编辑权限待验证" : "请确认后验证密钥";
            GUILayout.Label("<color=" + statusColor + ">" + statusText + "</color>", TranslationPanelTheme.RichPreview);
            GUI.contentColor = savedContentColor;
            GUILayout.Label(Content("服务端管理员密钥", "在服务端 user/mods/Volcano-SimpleTranslator/workbench-admin.jsonc 查找 adminKey。仅本次连接使用。"),
                TranslationPanelTheme.Muted);
            GUI.enabled = !_jobRunningForLayout;
            GUILayout.BeginHorizontal();
            _serverAdminKey = _showServerAdminKey
                ? GUILayout.TextField(_serverAdminKey ?? string.Empty, 256, GUILayout.MinWidth(0f))
                : GUILayout.PasswordField(_serverAdminKey ?? string.Empty, '●', 256, GUILayout.MinWidth(0f));
            if (GUILayout.Button(_showServerAdminKey ? "隐藏" : "显示", GUILayout.Width(48f)))
                _showServerAdminKey = !_showServerAdminKey;
            if (GUILayout.Button("清空", GUILayout.Width(48f)))
            {
                _serverAdminKey = string.Empty;
                _showServerAdminKey = false;
                ServerWorkbenchClient.AdminKey = string.Empty;
            }
            GUILayout.EndHorizontal();
            if (_serverAddressForLayout?.IsLoopback == true && GUILayout.Button("定位本机密钥文件"))
                RunUiAction(FileLocationOpener.OpenLocalServerKeyLocation);
            var canVerify = !capabilities.FikaDetected || _serverAddressForLayout != null;
            if (!canVerify)
                DrawNotice("暂时无法确认当前服务器与玩家会话。请进入主菜单后再验证。", true);
            GUI.enabled = !_jobRunningForLayout && !_serverReadingForLayout && canVerify &&
                !string.IsNullOrWhiteSpace(_serverAdminKey);
            if (GUILayout.Button("验证并打开翻译", TranslationPanelTheme.Primary))
            {
                _showServerAdminKey = false;
                _serverAdminKey = _serverAdminKey.Trim();
                ServerWorkbenchClient.AdminKey = _serverAdminKey;
                _chooseServerMethod = !_localSoloForLayout;
                StartServerRefresh();
                RequestGuiRefresh();
            }
            GUI.enabled = true;
            GUILayout.EndVertical();
        }

        private static void DrawServerContributionReceipt(ServerTranslationCapabilities capabilities)
        {
            if (capabilities.SupportsFeature("contribution-receipts") && GUILayout.Button(Content("我的回执", "查询本玩家最近五次投稿的审核结果。")))
                StartServerOperation("读取投稿回执", async () =>
                {
                    var response = await ServerWorkbenchClient.GetContributionReceiptAsync(string.Empty).ConfigureAwait(false);
                    var receipts = (response["entries"] as JArray ?? new JArray()).OfType<JObject>().ToArray();
                    if (receipts.Length == 0) return "当前玩家没有可查的投稿。";
                    return string.Join("\n\n", receipts.Select(receipt =>
                    {
                        ServerWorkbenchClient.DescribeContributionReceipt(receipt, out var detail, out _);
                        return "投稿 " + (string)receipt["submissionId"] + "\n" + detail;
                    }));
                });
        }

        private static void DrawServerHistory(ServerTranslationCapabilities capabilities)
        {
            GUILayout.BeginHorizontal();
            DrawServerContributionReceipt(capabilities);
            var showHistory = capabilities.SupportsFeature("job-history");
            var loadHistory = showHistory && GUILayout.Button("最近任务");
            GUILayout.EndHorizontal();
            if (showHistory)
            {
                if (loadHistory)
                    StartServerOperation("读取任务记录", async () =>
                    {
                        var recent = await ServerWorkbenchClient.GetRecentJobsAsync().ConfigureAwait(false);
                        ServerWorkbenchClient.PublishOperationState(() => _serverRecentJobs = recent);
                        return "已读取 " + recent.Count + " 个任务。";
                    });
                if (_serverRecentJobs != null)
                    foreach (var job in _serverRecentJobs.Take(10))
                    {
                        var state = job.State == "running" ? "进行中" : job.State == "completed" ? "已结束" :
                            job.State == "cancelled" ? "已取消" : "失败";
                        GUILayout.Label(state + " · " + (job.Mode == "ai" ? "AI" : "机翻") + " · " +
                            job.Completed + "/" + job.Total + " · 已保存或待审 " + job.Saved + " · 待复核 " +
                            job.Rejected + " · " + job.JobId, TranslationPanelTheme.Muted);
                    }
            }
            if (capabilities.SupportsFeature("live-sync")) GUILayout.Label("同步状态：" + ServerLocaleSynchronizer.Status, TranslationPanelTheme.Muted);
        }

        private static void DrawServerReadCatalog(string label, bool playerOnly = false, bool localAuthorization = false)
        {
            GUI.enabled = !_jobRunningForLayout && !_serverReadingForLayout &&
                (!playerOnly || string.IsNullOrWhiteSpace(ServerWorkbenchClient.AdminKey));
            if (GUILayout.Button(Content(_serverReadingForLayout ? "正在读取…" : label,
                "只读取待译清单。选好来源、平台并确认任务后才会调用翻译接口。"),
                _serverSnapshotForLayout == null ? TranslationPanelTheme.Primary : TranslationPanelTheme.Skin.button, GUILayout.MinWidth(0f)))
            {
                StartServerRefresh(localAuthorization);
                RequestGuiRefresh();
            }
            GUI.enabled = true;
        }

        private static void DrawServerManualFiles(ServerWorkbenchSnapshot snapshot)
        {
            GUILayout.Label(Content("译文文件 · 手动精翻", "列出 translations/ch 和兼容目录 db/locales/ch 中的手写 JSONC。@legacy/ 表示旧路径。开关同步游戏文本；对话文件仍可能需要重启服务端。"), TranslationPanelTheme.Section);
            var files = snapshot.Files.Where(file => file.Kind == "manual").ToList();
            if (files.Count == 0)
            {
                DrawNotice("当前 translations/ch 和 db/locales/ch 中没有可选择的手动 JSONC 文件。", false);
                return;
            }
            foreach (var file in files)
            {
                GUILayout.BeginVertical(GUI.skin.box);
                GUI.enabled = !_jobRunningForLayout;
                GUILayout.BeginHorizontal();
                var shared = _serverCapabilitiesForLayout.FikaDetected;
                var enabled = file.Enabled;
                if (shared)
                    GUILayout.Label((file.Enabled ? "已启用 · " : "已停用 · ") + file.Path, TranslationPanelTheme.Muted);
                else
                    enabled = TranslationPanelTheme.Toggle(file.Enabled, Content(file.Path,
                        file.RequiresRestart
                            ? "此 Dialogue 人工 JSONC 在服务端启动时应用；切换后需重启服务端。"
                            : "启用后此人工 JSONC 参与服务端启动预加载与热加载。"));
                if (GUILayout.Button(Content("打开", FileLocationOpener.ServerPathTooltip(file.Path)), GUILayout.Width(54f)))
                    RunUiAction(() => FileLocationOpener.OpenServerTranslation(file.Path));
                GUILayout.EndHorizontal();
                GUI.enabled = true;
                GUILayout.Label(file.EntryCount + " 个键值 · " +
                    (!file.BaselineKnown ? "尚未建立基准" : file.ChangedCount == 0 ? "原文基准无变化" :
                        "与上次基准不同 " + file.ChangedCount + " 个") +
                    (file.RequiresRestart ? " · Dialogue 需重启生效" : string.Empty), TranslationPanelTheme.Muted);
                GUI.enabled = !_jobRunningForLayout;
                if (shared && GUILayout.Button(file.Enabled ? "停用此文件" : "启用此文件")) enabled = !file.Enabled;
                GUI.enabled = true;
                GUILayout.EndVertical();
                if (enabled != file.Enabled)
                {
                    var path = file.Path;
                    RequestServerWrite("保存译文文件设置", (enabled ? "启用译文文件 " : "停用译文文件 ") + TrimForReview(path) + "。",
                        () => ServerWorkbenchClient.SetFileEnabledAsync(path, enabled));
                    RequestGuiRefresh();
                }
            }
        }

        private static bool DrawServerProvider(string mode)
        {
            if (!ServerTranslationFeature.Capabilities.SupportsFeature("client-api-key"))
            {
                DrawNotice("当前 SimpleTranslatorCS 尚不支持自带 API 密钥，请更新服务端组件。", true);
                return false;
            }
            GUILayout.BeginVertical(GUI.skin.box);
            if (_serverProvider == null)
                GUILayout.Label("尚未校验服务端供应商配置。", TranslationPanelTheme.Muted);
            else if (mode == "ai" || ServerTranslationFeature.Capabilities.SupportsFeature("provider-catalog"))
            {
                DrawServerProviderSelection(mode);
            }
            else GUILayout.Label(_serverProvider.MachineName + " · " + _serverProvider.MachineEndpointHost, TranslationPanelTheme.Muted);
            if (mode == "ai" && _serverProvider != null && ServerTranslationFeature.Capabilities.SupportsFeature("ai-task-options"))
                DrawServerAiOptions();
            if (_serverProvider != null)
            {
                var required = mode == "ai" ? (string)_serverOptions?["provider"] != "Ollama 本地模型" : (string)_serverMachineOptions?["provider"] != "LibreTranslate";
                GUILayout.Label(required ? "翻译平台 API 密钥（必填，本次会话）" : "翻译平台 API 密钥（可选，本次会话）",
                    TranslationPanelTheme.Muted);
                GUILayout.BeginHorizontal();
                var current = mode == "ai" ? _serverAiApiKey : _serverMachineApiKey;
                var changed = _showServerApiKey
                    ? GUILayout.TextField(current ?? string.Empty, GUILayout.MinWidth(0f))
                    : GUILayout.PasswordField(current ?? string.Empty, '●', GUILayout.MinWidth(0f));
                if (mode == "ai") _serverAiApiKey = changed; else _serverMachineApiKey = changed;
                if (GUILayout.Button(_showServerApiKey ? "隐藏" : "显示", GUILayout.Width(48f)))
                    _showServerApiKey = !_showServerApiKey;
                if (GUILayout.Button("清空", GUILayout.Width(48f)))
                { if (mode == "ai") _serverAiApiKey = string.Empty; else _serverMachineApiKey = string.Empty; }
                GUILayout.EndHorizontal();
            }
            if (mode == "machine" && _serverProvider != null && ServerMachineAppIdRequired())
            {
                GUILayout.Label("我的应用 ID", TranslationPanelTheme.Muted);
                _serverMachineAppId = GUILayout.TextField(_serverMachineAppId ?? string.Empty);
            }
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("读取平台配置"))
            {
                StartServerOperation("校验服务端供应商", async () =>
                {
                    await LoadServerProviderAsync().ConfigureAwait(false);
                    return "已读取服务端供应商状态。";
                });
                RequestGuiRefresh();
            }
            GUI.enabled = !_sourceBlockedForLayout && ServerCredentialsReady(mode) && !_jobRunningForLayout;
            if (GUILayout.Button("测试接口（可能计费）"))
            {
                StartServerJob(null, mode, true);
                RequestGuiRefresh();
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.Label("密钥只保留在本次客户端会话；执行时会发给当前服务器，服务器运营者可以接触到它。请仅连接可信服务器。",
                TranslationPanelTheme.Muted);
            GUILayout.EndVertical();
            if (_serverNextProvider >= 0)
            {
                var presets = ServerPresets(mode);
                var next = _serverNextProvider; _serverNextProvider = -1;
                if (mode == "ai") { _serverProfile=(string)presets[next]["id"]; _serverOptions=null; _serverAiApiKey=""; ServerModels=new AiModelSelection(); _chooseServerAiProvider=false; }
                else { _serverMachineProfile=(string)presets[next]["id"]; _serverMachineOptions=null; _serverMachineApiKey=_serverMachineAppId=""; _chooseServerMachineProvider=false; }
                RequestGuiRefresh();
            }
            return true;
        }

        private static JObject[] ServerPresets(string mode)
        {
            return new[] { new JObject { ["id"]="default", ["name"]="服务端默认", ["settings"]=mode == "ai" ? _serverProvider.AiSettings : _serverProvider.MachineSettings } }
                .Concat((mode == "ai" ? _serverProvider.Profiles : _serverProvider.MachineProfiles ?? new JArray()).OfType<JObject>()).ToArray();
        }
        private static bool ServerMachineAppIdRequired()
        {
            var name = (string)_serverMachineOptions?["provider"];
            return name == null ? _serverProvider.MachineAppIdRequired : name == "百度翻译" || name == "有道翻译";
        }
        private static void DrawServerProviderSelection(string mode)
        {
            var ai = mode == "ai";
            var presets = ServerPresets(mode);
            var profile = ai ? _serverProfile : _serverMachineProfile;
            var index = Math.Max(0, Array.FindIndex(presets, p => (string)p["id"] == profile));
            if ((string)presets[index]["id"] != profile)
            {
                if (ai) { _serverProfile="default"; _serverOptions=null; _serverAiApiKey=""; }
                else { _serverMachineProfile="default"; _serverMachineOptions=null; _serverMachineApiKey=_serverMachineAppId=""; }
            }
            var drawExpanded = ai ? _chooseServerAiProvider : _chooseServerMachineProvider;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Content((string)presets[index]["name"] + " ▾", "选择供应商预设；切换后请填写对应 API 密钥"), TranslationPanelTheme.PluginButton, GUILayout.MinHeight(32f)))
            {
                if (ai) _chooseServerAiProvider=!_chooseServerAiProvider; else _chooseServerMachineProvider=!_chooseServerMachineProvider;
                RequestGuiRefresh();
            }
            var presetId = (string)presets[index]["id"];
            var docs = (ai ? TranslationFoundation.TranslationProviderPresets.Ai : TranslationFoundation.TranslationProviderPresets.Machine)
                .FirstOrDefault(p => "builtin:" + p.Id == presetId)?.Documentation;
            if (!string.IsNullOrEmpty(docs) && GUILayout.Button("官方文档", GUILayout.Width(78f))) Application.OpenURL(docs);
            GUILayout.EndHorizontal();
            if (drawExpanded)
            {
                var next = DrawSelectionButtons(-1, presets.Select(p => (string)p["name"]).ToArray(), 2, TranslationPanelTheme.PluginButton);
                if (next >= 0 && next != index) _serverNextProvider=next;
            }
            var settings = presets[index]["settings"] as JObject ?? new JObject();
            if (ai && _serverOptions == null) { _serverOptions=(JObject)settings.DeepClone(); _serverOptions["extraPrompt"]=""; }
            if (!ai && _serverMachineOptions == null) _serverMachineOptions=(JObject)settings.DeepClone();
            var options = ai ? _serverOptions : _serverMachineOptions;
            GUILayout.Label("本次接口：" + (string)options["endpoint"], TranslationPanelTheme.Muted);
            if (!ai)
            {
                if ((string)options["provider"] == "Microsoft Translator")
                {
                    GUILayout.Label("Azure 资源区域（按资源要求填写）", TranslationPanelTheme.Muted);
                    options["region"]=GUILayout.TextField((string)options["region"] ?? "");
                }
                if (ServerWorkbenchClient.IsAdmin)
                {
                    GUILayout.Label("接口地址（可配置 DeepL Pro / 自建 LibreTranslate）", TranslationPanelTheme.Muted);
                    options["endpoint"]=GUILayout.TextField((string)options["endpoint"] ?? "");
                }
            }
        }

        private static void DrawServerAiOptions()
        {
            var provider = _serverProvider;
            if (provider == null) return;
            var presets = ServerPresets("ai");
            var index = Math.Max(0, Array.FindIndex(presets, item => (string)item["id"] == _serverProfile));
            var next = index;
            var active = presets[index]["settings"] as JObject;
            GUILayout.Label("本次接口：" + (string)active?["endpoint"] + " · " + (string)_serverOptions["model"], TranslationPanelTheme.Muted);
            var drawAdvanced = _serverAdvanced;
            _serverAdvanced = TranslationPanelTheme.Toggle(_serverAdvanced, "本次任务高级选项");
            if (ServerWorkbenchClient.IsAdmin)
            {
                GUILayout.Label("模型 ID（支持手动输入）", TranslationPanelTheme.Muted);
                _serverOptions["model"] = GUILayout.TextField((string)_serverOptions["model"] ?? "");
                if (drawAdvanced)
                {
                    GUILayout.Label("本次接口地址（仅管理员可更改）", TranslationPanelTheme.Muted);
                    _serverOptions["endpoint"] = GUILayout.TextField((string)_serverOptions["endpoint"] ?? "");
                    GUILayout.Label("参数适配器（代理接口可手动指定）", TranslationPanelTheme.Muted);
                    var adapters = new[] { "auto", "generic", "openai", "deepseek", "qwen", "gemini" };
                    var adapter = Math.Max(0, Array.IndexOf(adapters, (string)_serverOptions["adapter"]));
                    _serverOptions["adapter"] = adapters[DrawSelectionButtons(adapter, adapters, Narrow ? 1 : 2, TranslationPanelTheme.PluginButton)];
                }
            }
            if (!drawAdvanced) { ApplyServerProfileSelection(presets, index, next); return; }
            var models = new[] { (string)active?["model"] }.Concat((active?["allowedModels"] as JArray ?? new JArray()).Values<string>()).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToArray();
            var key = _serverAiApiKey; var profileId = _serverProfile; var revision = provider.Revision;
            var modelOptions = (JObject)_serverOptions.DeepClone();
            var ready = ServerTranslationFeature.Capabilities.SupportsFeature("model-discovery") &&
                (string.IsNullOrWhiteSpace(ServerWorkbenchClient.AdminKey) || ServerWorkbenchClient.IsAdmin) &&
                ((string)active?["provider"] == "Ollama 本地模型" || !string.IsNullOrWhiteSpace(key));
            var context = TranslationFoundation.AiModelCatalog.Context((string)modelOptions["endpoint"] + profileId + revision + ServerWorkbenchClient.IsAdmin, key, false);
            _serverOptions["model"] = DrawModelSelection(ServerModels, context, ready,
                refresh => ServerWorkbenchClient.GetModelsAsync(key, profileId, revision, refresh, modelOptions),
                (string)_serverOptions["model"], models);
            GUILayout.Label(Content("模型范围", ServerWorkbenchClient.IsAdmin ? "管理员可选择查询到的模型或手动输入 ID。" : "玩家查询和手动输入均限管理员批准的模型范围。"), TranslationPanelTheme.Caption);
            GUILayout.Label(Content("思考强度", "能否关闭思考取决于接口和模型。预算只能收紧管理员上限。"), TranslationPanelTheme.Muted);
            var levels = new[] { "default", "off", "low", "medium", "high" };
            var reasoning = Math.Max(0, Array.IndexOf(levels, (string)_serverOptions["reasoning"]));
            _serverOptions["reasoning"] = levels[DrawSelectionButtons(reasoning, levels, Narrow ? 2 : 3, TranslationPanelTheme.Nav)];
            ServerOptionSlider("每批条数", "batchSize", 1, 60, 40);
            ServerOptionSlider("输入字符预算", "maxInputCharacters", 1000, 60000, 12000);
            ServerOptionSlider("输出 token 上限", "maxOutputTokens", 256, 32768, 8192);
            ServerOptionSlider("请求超时（秒）", "timeoutSeconds", 10, 600, 90);
            ServerOptionSlider("请求次数上限", "maxRequests", 0, 1000, 100);
            ServerOptionSlider("任务 token 预算", "maxReportedTokens", 0, 1000000, 0);
            if (TranslationFoundation.TranslationRequestPolicy.SupportsJsonObject((string)_serverOptions["endpoint"]))
                _serverOptions["jsonOutput"] = TranslationPanelTheme.Toggle((bool?)_serverOptions["jsonOutput"] != false, "JSON 输出模式");
            else GUILayout.Label(Content("Claude · 自动适配 JSON", "Claude 兼容接口自动省略 json_object，返回内容仍按 JSON 校验。"), TranslationPanelTheme.Caption);
            GUILayout.Label(Content("附加术语要求", "保留管理员术语。服务端读取 Mod/glossary/eft.zh-CN.tsv，只发送当前批次匹配词条。"), TranslationPanelTheme.Muted);
            _serverOptions["extraPrompt"] = GUILayout.TextArea((string)_serverOptions["extraPrompt"] ?? string.Empty, GUILayout.MinHeight(40f));
            ApplyServerProfileSelection(presets, index, next);
        }

        private static void ApplyServerProfileSelection(JObject[] presets, int previous, int next)
        {
            if (previous == next) return;
            _serverProfile = (string)presets[next]["id"];
            _serverOptions = null;
            RequestGuiRefresh();
        }

        private static void ServerOptionSlider(string label, string name, int min, int max, int fallback)
        {
            var value = Math.Max(min, Math.Min(max, (int?)_serverOptions[name] ?? fallback));
            GUILayout.Label(label + "：" + value, TranslationPanelTheme.Muted);
            _serverOptions[name] = (int)GUILayout.HorizontalSlider(value, min, max);
        }

        private static void DrawExchange(bool server, ServerWorkbenchSnapshot snapshot, bool guided = false)
        {
            var packForLayout = _exchangeForLayout;
            if (!guided)
            {
                _exchangeOpen = TranslationPanelTheme.Toggle(_exchangeOpen, "AI 网页 / 离线手动回填（无需 API 密钥）");
                if (!_exchangeOpenForLayout) return;
            }
            GUILayout.BeginVertical(GUI.skin.box);
            var names = new[] { "DeepSeek", "ChatGPT", "Gemini", "通义" };
            var urls = new[] { "https://chat.deepseek.com/", "https://chatgpt.com/", "https://gemini.google.com/", "https://www.qianwen.com/" };
            _aiWebsite = DrawSelectionButtons(_aiWebsite, names, Narrow ? 2 : 4, TranslationPanelTheme.Nav);
            GUILayout.Label(Content("导出与回填", server ? "按当前来源导出待译文本；管理员可保存，玩家可提交待审核。" : "导出当前插件所选范围内的缺失文本，回填后保存为人工译文。"), TranslationPanelTheme.Caption);
            GUI.enabled = !_jobRunningForLayout && (!server || !_sourceBlockedForLayout);
            if (GUILayout.Button(Content("复制并打开网页", "将待译 JSON 和提示词复制到剪贴板，打开所选翻译网页。")))
            {
                RunUiAction(() =>
                {
                    _exchange = new TranslationExchange();
                    if (server)
                    {
                        _exchange.Revision = snapshot.Revision;
                        _exchange.PlayerOnly = _playerForLayout;
                        _exchange.Generation = _apiServerGeneration;
                        _exchange.Server.AddRange(snapshot.Entries.Where(item => !item.ManualOnly && PlayerItem(item).CanRequest() && (!_serverSourcesInitialized || ServerSourceSelection.Contains(item.SourceGroup)))
                            .Take(ServerWorkbenchClient.IsAdmin ? 100 : 30));
                    }
                    else
                    {
                        var inventory = JsoncLocalization.GetInventory(_snapshots[_pluginIndex]);
                        if (inventory.Error != null) throw new InvalidOperationException(inventory.Error);
                        _exchange.Local.AddRange(_snapshots[_pluginIndex].CreateWorkItems(GetTranslationScope()).Where(item => item.CanRequest() && !inventory.ValidIds.Contains(item.Id)).Take(100));
                    }
                    if (_exchange.Local.Count + _exchange.Server.Count == 0) throw new InvalidOperationException("当前范围没有待译文本。");
                    GUIUtility.systemCopyBuffer = _exchange.Prompt();
                    _exchangeText = string.Empty;
                    Application.OpenURL(urls[_aiWebsite]);
                    SetStatus("提示词已复制，请在网页粘贴并翻译。网站登录和额度由平台决定。");
                });
            }
            if (packForLayout != null && server == (packForLayout.Server.Count > 0))
            {
                GUI.enabled = !_jobRunningForLayout;
                GUILayout.Label(Content("已导出 " + (_exchange.Local.Count + _exchange.Server.Count) + " 条", "贴回 JSON 译文，校验后确认保存。"), TranslationPanelTheme.Caption);
                _exchangeText = GUILayout.TextArea(_exchangeText, GUILayout.MinHeight(80f), GUILayout.MinWidth(0f));
                _exchangeKeepOriginal = TranslationPanelTheme.Toggle(_exchangeKeepOriginal, "明确保留与原文相同的词条（专有名词）");
                if (GUILayout.Button("校验回填 JSON")) RunUiAction(() => SetStatus("校验通过 " + _exchange.Parse(_exchangeText, _exchangeKeepOriginal).Count + " 条；请确认内容后保存。"));
                if (server) GUI.enabled = ConfirmDraftRevision(packForLayout, snapshot,
                    () => packForLayout.Parse(_exchangeText, _exchangeKeepOriginal).Keys) && !_jobRunningForLayout;
                if (GUILayout.Button(!server ? "校验并保存人工译文" : !_serverAdminForLayout ? "提交给服主审核" :
                    _serverCapabilitiesForLayout.FikaDetected ? "校验并发布人工译文" : "校验并保存到游戏", TranslationPanelTheme.Primary))
                {
                    RunUiAction(() =>
                    {
                        var values = _exchange.Parse(_exchangeText, _exchangeKeepOriginal);
                        if (server)
                        {
                            var pack = _exchange; var keep = _exchangeKeepOriginal;
                            if (_serverAdminForLayout)
                                RequestServerWrite("保存人工译文", "将这次校验通过的 " + values.Count + " 条人工译文保存到当前服务器。",
                                    () => ServerWorkbenchClient.SubmitManualAsync(pack, values, keep));
                            else StartServerOperation("提交给服主审核", () => ServerWorkbenchClient.SubmitManualAsync(pack, values, keep));
                        }
                        else
                        {
                            var selected = _snapshots.FirstOrDefault(item => item.Guid == _exchange.Local[0].PluginGuid);
                            if (selected == null) throw new InvalidOperationException("插件已变化，请重新导出。");
                            var current = TranslationWorkItem.Index(selected.CreateWorkItems());
                            if (_exchange.Local.Any(item => !current.TryGetValue(item.Id, out var now) || !item.SameRevision(now)))
                                throw new InvalidOperationException("插件原文或语境已变化，请重新导出。");
                            foreach (var group in _exchange.Local.Where(item => values.ContainsKey(item.Id)).GroupBy(item => item.PluginGuid))
                                JsoncLocalization.SaveLayer(group.Key, TranslationLayer.Manual, group, values);
                            RequestManagerRefresh(); SetStatus("人工回填已保存 " + values.Count + " 条。");
                        }
                    });
                    RequestGuiRefresh();
                }
            }
            GUI.enabled = true;
            GUILayout.EndVertical();
        }

        private static bool ServerCredentialsReady(string mode)
        {
            if (_serverProvider == null || (!string.IsNullOrWhiteSpace(ServerWorkbenchClient.AdminKey) && !ServerWorkbenchClient.IsAdmin)) return false;
            if (mode == "ai")
            {
                var preset = _serverOptions;
                if (preset == null) return _serverProvider.AiConfigured && (!_serverProvider.AiKeyRequired || !string.IsNullOrWhiteSpace(_serverAiApiKey));
                Uri destination;
                return !string.IsNullOrWhiteSpace((string)preset["model"]) && Uri.TryCreate((string)preset["endpoint"], UriKind.Absolute, out destination) &&
                    (destination.Scheme == "https" || destination.Scheme == "http" && (string)preset["provider"] == "Ollama 本地模型") &&
                    ((string)preset["provider"] == "Ollama 本地模型" || !string.IsNullOrWhiteSpace(_serverAiApiKey));
            }
            var machine = _serverMachineOptions ?? _serverProvider.MachineSettings;
            if (machine == null) return _serverProvider.MachineConfigured && (!_serverProvider.MachineKeyRequired || !string.IsNullOrWhiteSpace(_serverMachineApiKey)) && (!_serverProvider.MachineAppIdRequired || !string.IsNullOrWhiteSpace(_serverMachineAppId));
            Uri endpoint;
            return machine != null && Uri.TryCreate((string)machine["endpoint"], UriKind.Absolute, out endpoint) &&
                (endpoint.Scheme == "https" || endpoint.Scheme == "http" && (string)machine["provider"] == "LibreTranslate" && string.IsNullOrWhiteSpace(_serverMachineApiKey)) &&
                ((string)machine["provider"] == "LibreTranslate" || !string.IsNullOrWhiteSpace(_serverMachineApiKey)) &&
                (!ServerMachineAppIdRequired() || !string.IsNullOrWhiteSpace(_serverMachineAppId));
        }

        internal static void ClearServerCredentials()
        {
            _confirmExitAdmin = false;
            _serverPendingValue = _serverReviewValue = _serverReviewQuery = _serverReviewGroup = "";
            _serverPendingLoadedId = null;
            _showServerAdminKey = false;
            _pendingServerPublish = null;
            _serverAdminKey = _serverAiApiKey = _serverMachineApiKey = _serverMachineAppId = string.Empty;
            ServerWorkbenchClient.AdminKey = string.Empty;
            _serverProvider = null;
            _serverOptions = null;
            _serverProfile = _serverMachineProfile = "default";
            _serverMachineOptions = null;
            _chooseServerAiProvider = _chooseServerMachineProvider = false; _serverNextProvider = -1;
            ServerModels = new AiModelSelection();
            _serverReviewPage = new ServerReviewPage();
            _reviewPublished = false;
            _serverReviewIndex = 0;
            _serverReviewLoadedId = null;
            _serverRecentJobs = null;
            _pendingPage = new ServerContributionPage();
            _inlineEntry = null;
            _inlinePack = null;
            _inlineSnapshot = null;
            _inlineMatches = null;
            _inlineText = _inlineSearch = "";
            _inlineIndex = 0;
            _playerDraft = null;
            _openServerRequested = false;
            _quickManualPending = false;
            _chooseServerMethod = false;
            _exchange = null;
        }

        private static void UpdateServerSelection(ServerWorkbenchSnapshot snapshot)
        {
            if (_serverSelectionGeneration != ServerTranslationFeature.Generation)
            {
                _serverSelectionGeneration = ServerTranslationFeature.Generation;
                _serverSelectionSnapshot = null;
                _serverSourcesInitialized = false;
                ServerSourceSelection.Clear();
            }
            if (ReferenceEquals(_serverSelectionSnapshot, snapshot)) return;
            _serverSelectionSnapshot = snapshot;
            if (!_serverSourcesInitialized)
            {
                var first = snapshot.SourceGroups.FirstOrDefault(group => group.EntryCount > 0);
                if (first != null) ServerSourceSelection.Add(first.Id);
                _serverSourcesInitialized = first != null;
            }
            var known = new HashSet<string>(snapshot.SourceGroups.Select(group => group.Id), StringComparer.OrdinalIgnoreCase);
            ServerSourceSelection.IntersectWith(known);
        }

        private static void DrawServerRangeSelection(ServerWorkbenchSnapshot snapshot)
        {
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label("选择文本来源", TranslationPanelTheme.Section);
            var autoCount = snapshot.CountAutomatic(ServerSourceSelection);
            GUILayout.Label(Content("AI 可处理 " + autoCount + "　需核对 " + (snapshot.CountEntries(ServerSourceSelection) - autoCount),
                "已选来源的条目。人工编辑可查看全部。目录排除或保护 " + snapshot.ProtectedCount +
                " 条，已检查局部任务和对话 " + snapshot.LocalCount + " 条。"), TranslationPanelTheme.Caption);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Content("全选", "选择原版/未归属分组以及扫描到的所有 Mod 文件夹。")))
            {
                ServerSourceSelection.Clear();
                ServerSourceSelection.UnionWith(snapshot.SourceGroups.Select(group => group.Id));
                RequestGuiRefresh();
            }
            if (GUILayout.Button(Content("清空", "取消所有来源；开始翻译按钮会保持不可用。")))
            {
                ServerSourceSelection.Clear();
                RequestGuiRefresh();
            }
            GUILayout.EndHorizontal();
            foreach (var group in snapshot.SourceGroups)
            {
                var selectedBefore = ServerSourceSelection.Contains(group.Id);
                var selectedAfter = TranslationPanelTheme.Toggle(selectedBefore, Content(
                    group.Name + " · 待补 " + group.EntryCount + " 条",
                    group.Kind == "base"
                        ? "未在 SPT_Runtime/user/mods 的 Mod 文件中可靠定位到来源的内容，通常包含原版游戏文本。"
                        : "按 SPT_Runtime/user/mods 一级文件夹扫描推断的来源。引用同一 ID 的多个 Mod 可能导致归属近似。"));
                if (selectedAfter) ServerSourceSelection.Add(group.Id); else ServerSourceSelection.Remove(group.Id);
            }
            var selected = snapshot.CountEntries(ServerSourceSelection);
            DrawMeter(snapshot.Entries.Count == 0 ? 0f : (float)selected / snapshot.Entries.Count);
            GUILayout.EndVertical();
            if (_playerForLayout) GUILayout.Label(Content("每批最多 30 条", "先在本机校对，再提交给服主。"), TranslationPanelTheme.Caption);
            else if (selected >= 1000)
                DrawNotice("本次文本数量较大。任务会在服务端后台分批执行；可按来源文件夹缩小范围。", true);
            else
                GUILayout.Label(Content("仅补齐缺译项", "AI 可判断短名与混排，普通机翻跳过。已有中文默认保护。"), TranslationPanelTheme.Caption);
        }

        private static void DrawServerStart(ServerWorkbenchSnapshot snapshot, bool ai)
        {
            var count = snapshot.CountAutomatic(ServerSourceSelection, ai);
            var ready = !_sourceBlockedForLayout && ServerCredentialsReady(ai ? "ai" : "machine");
            var supported = ServerTranslationFeature.Capabilities.SupportsFeature("client-api-key");
            var shared = _serverCapabilitiesForLayout.FikaDetected;
            GUILayout.Label(_serverAdminForLayout
                ? "将处理 " + count + " 条缺失中文的游戏文本。" + (shared
                    ? "译文按批保存为全服正式译文，并更新到当前游戏。"
                    : "译文按批保存，完成后自动更新到游戏。")
                : "本次最多处理 " + Math.Min(30, count) + " / " + count + " 条，译文等待服主审核。",
                TranslationPanelTheme.Muted);
            var destination = _serverAddressForLayout?.GetComponents(UriComponents.SchemeAndServer, UriFormat.SafeUnescaped) ?? "当前 SPT 服务端";
            GUILayout.Label("执行位置：" + destination + "。填写的翻译平台密钥将交给这台服务器调用，费用由供应商结算。", TranslationPanelTheme.Muted);
            if (!supported)
            {
                DrawNotice("当前 SimpleTranslatorCS 尚不支持自带 API 密钥，请更新服务端组件。", true);
                return;
            }
            if (ai) DrawApiReviewHelp(snapshot, count, "确认所选来源和条数后再开始。");
            else if (!ready) GUILayout.Label("请先回到翻译平台，确认服务端配置与翻译平台密钥。", TranslationPanelTheme.Muted);
            var offerTrial = ai && _serverAdminForLayout && _serverCapabilitiesForLayout.SupportsFeature("ai-task-options");
            GUI.enabled = !_jobRunningForLayout && ready && count > 0 && !_plugin.AiStopped.Value;
            if (offerTrial &&
                GUILayout.Button(shared ? "试译并发布 " + Math.Min(count, ApiTrialSize) + " 条" : "试译 " + Math.Min(count, ApiTrialSize) + " 条",
                    TranslationPanelTheme.Primary))
                ConfirmServerTranslation(snapshot, true, true);
            GUI.enabled = !_jobRunningForLayout && ready && count > 0 && (!ai || !_plugin.AiStopped.Value);
            if (GUILayout.Button(Content(_jobRunningForLayout ? "翻译进行中…" : _serverAdminForLayout
                    ? shared ? "开始翻译并发布" : "开始翻译" : "自费翻译并提交审核",
                "由 SimpleTranslatorCS 在服务端扫描、调用 API 和校验；普通玩家的结果等待管理员审核。"),
                offerTrial ? TranslationPanelTheme.SecondaryAction : TranslationPanelTheme.Primary, GUILayout.ExpandWidth(true)))
            {
                ConfirmServerTranslation(snapshot, ai, false);
                RequestGuiRefresh();
            }
            GUI.enabled = true;
        }

        private static void DrawServerScope(ServerWorkbenchSnapshot snapshot)
        {
            if (_serverCapabilitiesForLayout.SupportsFeature("contribution-review"))
            {
                GUILayout.BeginHorizontal();
                var submissions = NavButton("投稿审核", "审核玩家提交的候选译文", !_reviewPublishedForLayout);
                var published = NavButton("已有译文", "按来源、原文和译文层筛选校对", _reviewPublishedForLayout);
                GUILayout.EndHorizontal();
                if ((submissions && _reviewPublishedForLayout) || (published && !_reviewPublishedForLayout))
                {
                    _reviewPublished = published;
                    _scroll = _sideScroll = Vector2.zero;
                    RequestGuiRefresh();
                }
                if (!_reviewPublishedForLayout) { DrawServerContributions(); return; }
            }
            GUILayout.BeginVertical(GUI.skin.box);
            var modern = ServerTranslationFeature.Capabilities.SupportsFeature("review-catalog");
            GUILayout.Label(Content("筛选译文", modern ? "查看已有译文和已知原文版本。点击查询应用筛选。" :
                "显示服务端生成记录。修改后由服务端校验原文、占位符与富文本。"), TranslationPanelTheme.Caption);
            if (modern)
            {
                GUILayout.Label("搜索编号、原文、译文或来源", TranslationPanelTheme.Muted);
                _serverReviewQuery = GUILayout.TextField(_serverReviewQuery, 120);
                GUILayout.Label("来源（留空为全部，填写来源名称）", TranslationPanelTheme.Muted);
                _serverReviewGroup = GUILayout.TextField(_serverReviewGroup, 256);
                foreach (var group in _serverReviewPage.Groups.Where(name =>
                    name.IndexOf(_serverReviewGroup, StringComparison.OrdinalIgnoreCase) >= 0).Take(3))
                    if (GUILayout.Button(group)) _serverReviewGroup = group;
                _serverReviewLayer = DrawSelectionButtons(_serverReviewLayer,
                    new[] { "全部", "人工", "AI", "机翻", "已有中文" }, Narrow ? 3 : 5, TranslationPanelTheme.Tab);
                _serverReviewChangesOnly = TranslationPanelTheme.Toggle(_serverReviewChangesOnly, "仅原文已变化");
            }
            GUI.enabled = !_jobRunningForLayout && !_sourceBlockedForLayout;
            if (GUILayout.Button("刷新校对列表"))
            {
                ReadServerReviewPage(1);
                RequestGuiRefresh();
            }
            var page = _serverReviewPage;
            if (modern && page.Total > page.PageSize)
            {
                var totalPages = (page.Total + page.PageSize - 1) / page.PageSize;
                GUILayout.BeginHorizontal();
                if (page.Page > 1 && GUILayout.Button("上一页")) ReadServerReviewPage(page.Page - 1);
                GUILayout.Label("第 " + page.Page + "/" + totalPages + " 页 · " + page.Total + " 条");
                if (page.Page < totalPages && GUILayout.Button("下一页")) ReadServerReviewPage(page.Page + 1);
                GUILayout.EndHorizontal();
            }
            GUI.enabled = true;
            var entries = page.Entries;
            if (entries.Count == 0 && _sourceBlockedForLayout) { GUILayout.EndVertical(); return; }
            if (entries.Count == 0) DrawNotice("当前筛选范围没有可校对译文。", false);
            else
            {
                _serverReviewIndex = Math.Max(0, Math.Min(_serverReviewIndex, entries.Count - 1));
                var entry = entries[_serverReviewIndex];
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("上一条", GUILayout.Width(72f))) { _serverReviewIndex = Math.Max(0, _serverReviewIndex - 1); RequestGuiRefresh(); }
                GUILayout.Label((_serverReviewIndex + 1) + " / " + entries.Count, TranslationPanelTheme.Muted);
                if (GUILayout.Button("下一条", GUILayout.Width(72f))) { _serverReviewIndex = Math.Min(entries.Count - 1, _serverReviewIndex + 1); RequestGuiRefresh(); }
                GUILayout.EndHorizontal();
                var loadedId = entry.Mode + ":" + entry.Id;
                if (_serverReviewLoadedId != loadedId) { _serverReviewLoadedId = loadedId; _serverReviewValue = entry.Translation ?? string.Empty; }
                GUILayout.Label(entry.Id + " · " + ServerDomainLabel(entry.Domain) + " · " +
                    (entry.Mode == "ai" ? "AI" : entry.Mode == "machine" ? "机翻" : entry.Mode == "manual" ? "人工" : "已有中文") +
                    (string.IsNullOrEmpty(entry.SourceGroup) ? "" : " · " + entry.SourceGroup),
                    TranslationPanelTheme.Muted);
                if (entry.Stale)
                {
                    DrawNotice("英文原文已变化，请对照后确认译文是否仍适用。", true);
                    GUILayout.Label("之前    /    基准原文", TranslationPanelTheme.Muted);
                    GUILayout.TextArea(entry.PreviousSource ?? string.Empty, GUILayout.MinHeight(45f));
                }
                if (entry.Mode == "published") GUILayout.Label(Content("新建人工覆盖", "保存后建立一条人工译文覆盖。"), TranslationPanelTheme.Caption);
                GUILayout.Label("英文原文", TranslationPanelTheme.Muted);
                GUILayout.Label(entry.Source ?? string.Empty, TranslationPanelTheme.Inset, GUILayout.MinHeight(52f));
                GUILayout.Label("校对后的中文", TranslationPanelTheme.Muted);
                _serverReviewValue = GUILayout.TextArea(_serverReviewValue ?? string.Empty, GUILayout.MinHeight(84f));
                var changed = _serverCapabilitiesForLayout.SupportsFeature(SourceIndexStatus.Feature) &&
                    entry.CatalogRevision != _serverSnapshotForLayout.Revision;
                GUI.enabled = !_sourceBlockedForLayout && !_jobRunningForLayout;
                if (changed)
                {
                    DrawNotice("目录已经更新。请先核对当前词条，校对框中的内容会保留。", true);
                    if (GUILayout.Button("核对当前词条")) RecheckReview(entry, page.Page);
                }
                GUI.enabled = GUI.enabled && !changed && (modern || !entry.Stale) && !string.IsNullOrWhiteSpace(_serverReviewValue);
                if (GUILayout.Button(_serverCapabilitiesForLayout.FikaDetected ? "发布校对译文" : "保存校对译文", TranslationPanelTheme.Primary))
                {
                    var selected = entry;
                    var value = _serverReviewValue;
                    var read = ServerReviewQuery(page.Page);
                    RequestServerWrite("保存校对译文", "发布这条校对译文。\n" + TrimForReview(value), async () =>
                    {
                        var result = await ServerWorkbenchClient.SaveReviewAsync(selected, value).ConfigureAwait(false);
                        return await ServerWorkbenchClient.WithFollowupAsync(result, async () =>
                        {
                            var refreshed = await read().ConfigureAwait(false);
                            SetServerReviewPage(refreshed);
                            await ServerWorkbenchClient.RefreshAsync().ConfigureAwait(false);
                        }).ConfigureAwait(false);
                    });
                    RequestGuiRefresh();
                }
                GUI.enabled = true;
            }
            GUILayout.EndVertical();
        }

        private static Func<Task<ServerReviewPage>> ServerReviewQuery(int page)
        {
            var text = _serverReviewQuery.Trim();
            var group = _serverReviewGroup.Trim();
            var layer = new[] { "", "manual", "ai", "machine", "published" }[_serverReviewLayer];
            var changedOnly = _serverReviewChangesOnly;
            return () => ServerWorkbenchClient.GetReviewAsync(page, text, layer, group, changedOnly);
        }

        private static void RecheckReview(ServerReviewEntry entry, int page)
        {
            var read = ServerReviewQuery(page);
            StartServerOperation("正在核对校对原文", async () =>
            {
                var current = await read().ConfigureAwait(false);
                var match = current.Entries.FirstOrDefault(row => row.Id == entry.Id && row.Mode == entry.Mode);
                if (match == null || match.Source != entry.Source || match.SourceGroup != entry.SourceGroup ||
                    match.Translation != entry.Translation || match.Stale != entry.Stale)
                    return "词条已变化或不在当前页，请保留编辑内容后重新查询。";
                ServerWorkbenchClient.PublishOperationState(() => entry.CatalogRevision = match.CatalogRevision);
                return "当前词条未变化，请确认校对内容后保存。";
            });
        }

        private static void ReadServerReviewPage(int page)
        {
            var read = ServerReviewQuery(page);
            StartServerOperation("读取校对列表", async () =>
            {
                ServerReviewPage result;
                try { result = await read().ConfigureAwait(false); }
                catch (ServerWorkbenchException ex) when (ex.IndexUnavailable != null)
                {
                    return "已保留校对内容，请在索引就绪后重新查询。";
                }
                SetServerReviewPage(result);
                return "已读取 " + result.Entries.Count + " 条译文。";
            });
            RequestGuiRefresh();
        }

        private static void SetServerReviewPage(ServerReviewPage page)
        {
            ServerWorkbenchClient.PublishOperationState(() =>
            {
                _serverReviewPage = page;
                _serverReviewIndex = 0;
                _serverReviewLoadedId = null;
            });
        }

        private static void DrawServerContributions()
        {
            if (!ServerTranslationFeature.Capabilities.SupportsFeature("contribution-review")) return;
            GUILayout.BeginVertical(GUI.skin.box);
            var page = _pendingPageForLayout;
            GUILayout.BeginHorizontal();
            GUILayout.Label("共 " + page.Total + " 条  ·  本页待审 " + page.Entries.Count(row => !row.Stale) +
                "  ·  过期 " + page.Entries.Count(row => row.Stale), TranslationPanelTheme.Caption, GUILayout.MinWidth(0f));
            GUI.enabled = !_jobRunningForLayout;
            if (GUILayout.Button(Content("刷新", "刷新待审列表"), GUILayout.Width(62f))) RefreshContributions(page.Page);
            GUILayout.EndHorizontal();
            if (page.Pages > 1)
            {
                GUILayout.BeginHorizontal();
                GUI.enabled = !_jobRunningForLayout && page.Page > 1;
                if (GUILayout.Button("上一页")) RefreshContributions(page.Page - 1);
                GUILayout.Label(page.Page + " / " + page.Pages, TranslationPanelTheme.Muted);
                GUI.enabled = !_jobRunningForLayout && page.Page < page.Pages;
                if (GUILayout.Button("下一页")) RefreshContributions(page.Page + 1);
                GUILayout.EndHorizontal();
            }
            GUI.enabled = true;
            DrawPendingEntry();
            GUILayout.EndVertical();
        }

        private static void RefreshContributions(int page = 1)
        {
            StartServerOperation("读取玩家候选译文", async () =>
            {
                var received = await ServerWorkbenchClient.GetPendingContributionsAsync(page).ConfigureAwait(false);
                ServerWorkbenchClient.PublishOperationState(() =>
                {
                    _pendingPage = received;
                    _serverPendingIndex = 0;
                    _serverPendingLoadedId = null;
                });
                return "共 " + received.Total + " 条候选译文。";
            });
            RequestGuiRefresh();
        }

        private static void DrawPendingEntry()
        {
            if (_serverPending.Count == 0)
                GUILayout.Label("目前没有待审核的玩家译文。", TranslationPanelTheme.Muted);
            else
            {
                _serverPendingIndex = Math.Max(0, Math.Min(_serverPendingIndex, _serverPending.Count - 1));
                var entry = _serverPending[_serverPendingIndex];
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("上一条", GUILayout.Width(72f)))
                { _serverPendingIndex = Math.Max(0, _serverPendingIndex - 1); RequestGuiRefresh(); }
                GUILayout.Label((_serverPendingIndex + 1) + " / " + _serverPending.Count, TranslationPanelTheme.Muted);
                if (GUILayout.Button("下一条", GUILayout.Width(72f)))
                { _serverPendingIndex = Math.Min(_serverPending.Count - 1, _serverPendingIndex + 1); RequestGuiRefresh(); }
                GUILayout.EndHorizontal();
                if (_serverPendingLoadedId != entry.SubmissionId)
                { _serverPendingLoadedId = entry.SubmissionId; _serverPendingValue = entry.Translation; }
                GUILayout.Label((entry.Mode == "ai" ? "AI" : entry.Mode == "manual" ? "人工" : "机翻") + " · " + entry.Player + " · " + entry.Id,
                    TranslationPanelTheme.Muted);
                if (entry.Stale) DrawNotice("原文或缺失状态已变化；此条只能拒绝。", true);
                GUILayout.Label("英文原文", TranslationPanelTheme.Muted);
                GUILayout.Label(entry.Source ?? string.Empty, TranslationPanelTheme.Inset, GUILayout.MinHeight(52f));
                GUILayout.Label("候选译文（批准前可修改）", TranslationPanelTheme.Muted);
                _serverPendingValue = GUILayout.TextArea(_serverPendingValue ?? string.Empty, GUILayout.MinHeight(84f));
                GUILayout.BeginHorizontal();
                GUI.enabled = !_sourceBlockedForLayout && !_jobRunningForLayout && !entry.Stale && !string.IsNullOrWhiteSpace(_serverPendingValue);
                if (GUILayout.Button(_serverCapabilitiesForLayout.FikaDetected ? "批准并发布" : "批准并生效", TranslationPanelTheme.Primary))
                    DecideServerContribution(entry, true, _serverPendingValue);
                GUI.enabled = !_jobRunningForLayout;
                if (GUILayout.Button("拒绝")) DecideServerContribution(entry, false, string.Empty);
                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }
        }

        private static void DecideServerContribution(ServerContributionEntry entry, bool approve, string translation)
        {
            var page = _pendingPageForLayout.Page;
            Func<Task<string>> decide = async () =>
            {
                var result = await ServerWorkbenchClient.DecideContributionAsync(entry, approve, translation).ConfigureAwait(false);
                return await ServerWorkbenchClient.WithFollowupAsync(result, async () =>
                {
                    var receivedState = await ServerWorkbenchClient.GetPendingContributionsAsync(page).ConfigureAwait(false);
                    ServerWorkbenchClient.PublishOperationState(() => _pendingPage = receivedState);
                }).ConfigureAwait(false);
            };
            if (approve) RequestServerWrite("批准候选译文", "发布这条玩家提交的译文。\n" + TrimForReview(translation), decide);
            else StartServerOperation("拒绝候选译文", decide);
            RequestGuiRefresh();
        }

        private static void DrawServerBaseline(ServerWorkbenchSnapshot snapshot)
        {
            GUILayout.Label(Content("文件原文基准", "基准记录每个译文键上次对应的英文原文。游戏或 Mod 更新后，变化数量会按文件显示；更新基准不会删除译文。"), TranslationPanelTheme.Section);
            foreach (var file in snapshot.Files)
            {
                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.Label((file.Kind == "manual" ? "人工" : file.Kind == "ai" ? "AI" : "机翻") + " · " + file.Path);
                GUILayout.Label(file.EntryCount + " 个键值 · " + (!file.BaselineKnown ? "尚无基准" :
                    file.ChangedCount == 0 ? "无变化" : "变化 " + file.ChangedCount + " 个"), TranslationPanelTheme.Muted);
                if (GUILayout.Button(Content("打开文件位置", FileLocationOpener.ServerPathTooltip(file.Path))))
                    RunUiAction(() => FileLocationOpener.OpenServerTranslation(file.Path));
                GUILayout.EndVertical();
            }
            GUI.enabled = !_jobRunningForLayout;
            if (GUILayout.Button("以当前英文原文更新手动文件基准", TranslationPanelTheme.Primary))
            {
                StartServerOperation("更新服务端原文基准", ServerWorkbenchClient.UpdateBaselineAsync);
                RequestGuiRefresh();
            }
            GUI.enabled = true;
        }

        internal static async Task LoadServerProviderAsync()
        {
            var receivedState = await ServerWorkbenchClient.GetProviderStatusAsync().ConfigureAwait(false);
            ServerWorkbenchClient.PublishOperationState(() => _serverProvider = receivedState);
        }

        private static void StartServerRefresh(bool localAuthorization = false)
        {
            if (!ServerTranslationFeature.IsCurrentConnection(_apiServerGeneration)) return;
            StartServerOperation("读取可翻译的游戏文本", () => Task.Run(async () =>
            {
                var snapshot = await (localAuthorization ? ServerWorkbenchClient.RefreshWithLocalCredentialsAsync() :
                    ServerWorkbenchClient.RefreshAsync()).ConfigureAwait(false);
                if (snapshot != null && !ServerWorkbenchClient.FikaPlayer && ServerTranslationFeature.Capabilities?.SupportsFeature("provider-status") == true)
                    await LoadServerProviderAsync().ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(ServerWorkbenchClient.AdminKey) && !ServerWorkbenchClient.IsAdmin)
                    return "管理员密钥未通过验证。请填写服务端 workbench-admin.jsonc 当前的 adminKey，并重新验证。";
                if (ServerWorkbenchClient.FikaReadOnly) return "玩家投稿未开放，仍可更新译文和查询回执。";
                if (!ServerWorkbenchClient.CanUseWorkbench) return ServerWorkbenchClient.WorkbenchLockedMessage;
                if (snapshot == null && ServerWorkbenchClient.SourceBlocked)
                    return "已连接。来源索引进度见上方，现有译文仍可使用。";
                return snapshot == null ? "可以使用已有汉化。编辑游戏文本需要验证服务端密钥。"
                    : "发现 " + snapshot.Entries.Count + " 条待翻译文本。";
            }));
        }

        private static void StartServerJob(ServerWorkbenchSnapshot snapshot, string mode, bool test, string[] entryIds = null)
        {
            if (IsJobRunning()) return;
            if (ServerWorkbenchClient.SourceBlocked) { SetStatus(ServerWorkbenchClient.IndexMessage); return; }
            if (ServerWorkbenchClient.RecoverableJobId() != null)
            {
                SetStatus("请先查询上次服务端任务，确认任务结束后再开始新的翻译。");
                return;
            }
            if (!ServerTranslationFeature.IsCurrentConnection(_apiServerGeneration) ||
                !ServerWorkbenchClient.CanUseWorkbench || ServerWorkbenchClient.IsAdmin != _serverAdminForLayout ||
                (mode == "ai" && !CanStartApi())) return;
            BeginJob(test ? "服务端 API 校验" : "服务端翻译任务", test ? 1 : entryIds?.Length ?? snapshot.CountAutomatic(ServerSourceSelection, mode == "ai"), paid: mode == "ai");
            if (mode == "ai" && !test) _requestedApiGuideStep = 3;
            if (mode == "machine" && !test) _requestedGuideStep = 3;
            _serverJobActive = true;
            _job = RunServerJobAsync(snapshot, mode, test, entryIds: entryIds);
        }

        private static async Task RunServerJobAsync(ServerWorkbenchSnapshot snapshot, string mode, bool test, string recoverId = null, string[] entryIds = null)
        {
            var lifecycle = _lifecycleGeneration;
            var token = _cancellation.Token;
            var canUpdateGame = _serverCapabilitiesForLayout?.SupportsFeature("pull-sync") == true;
            var diagnostics = new TranslationDiagnostics("服务端 " + mode + (test ? " API 测试" : " 翻译"),
                Enumerable.Empty<TranslationWorkItem>(), new[] { _serverAiApiKey, _serverMachineApiKey, _serverMachineAppId, _serverAdminKey });
            _activeDiagnostics = diagnostics;
            var serverFinished = false;
            try
            {
                using (ServerWorkbenchClient.BeginOperation(token))
                {
                    var groups = test || snapshot == null ? Enumerable.Empty<string>() : ServerSourceSelection.ToArray();
                    var apiKey = mode == "ai" ? _serverAiApiKey : _serverMachineApiKey;
                    var appId = mode == "machine" && _serverProvider != null && ServerMachineAppIdRequired()
                        ? _serverMachineAppId : string.Empty;
                    var job = recoverId != null ? await ServerWorkbenchClient.GetJobStatusAsync(recoverId).ConfigureAwait(false) :
                        await ServerWorkbenchClient.StartJobAsync(mode, snapshot == null ? string.Empty : snapshot.Revision,
                        groups, test, apiKey, appId, mode == "ai" ? _serverProfile : _serverMachineProfile, mode == "ai" ? _serverOptions : null, entryIds: entryIds, providerRevision: _serverProvider?.Revision ?? string.Empty, machineOptions: _serverMachineOptions).ConfigureAwait(false);
                    var jobId = job.JobId;
                    diagnostics.Write("server-job", new JObject { ["jobId"] = jobId });
                    if (_serverStopRequested && job.State == "running") _ = RequestServerCancelAsync();
                    while (job.State == "running")
                    {
                        diagnostics.ServerProgress(job);
                        lock (JobSync)
                        {
                            _progressDetail = (string)job.Diagnostics?["detail"] ?? "服务端正在处理当前批次";
                            _progressItems = string.Join("\n", ((JArray)job.Diagnostics?["currentItems"] ?? new JArray()).Values<string>().ToArray());
                        }
                        UpdateProgress(job.Completed, job.Total);
                        SetStatus((test ? "接口校验" : !job.Contribution ? "服务端翻译" : "候选译文") +
                            (!job.Contribution ? " · 已保存 " : " · 待审 ") + job.Saved +
                            " · 待人工复核 " + job.Rejected);
                        await Task.Delay(1000, token).ConfigureAwait(false);
                        job = await ServerWorkbenchClient.GetJobStatusAsync().ConfigureAwait(false);
                        if (job.JobId != jobId) throw new InvalidOperationException("服务端当前任务已切换；请按日志中的任务 ID 查看服务端诊断记录。");
                    }
                    diagnostics.ServerProgress(job);
                    ServerWorkbenchClient.ClearRecoverableJob();
                    diagnostics.Finish(job.State == "completed" && job.Rejected > 0 ? "partial" : job.State, job.Error);
                    UpdateProgress(job.Completed, job.Total);
                    if (job.State == "failed") throw new InvalidOperationException(job.Error);
                    serverFinished = true;
                    var message = test ? "API 校验" + (job.State == "cancelled" ? "已取消" : "完成") :
                        (!job.Contribution ? "服务端翻译" : "候选译文提交") +
                        (job.State == "cancelled" ? "已取消" : "完成") + "：" +
                        (!job.Contribution ? "已保存 " : "待服主审核 ") + job.Saved +
                        " 条，待人工复核 " + job.Rejected + " 条。";
                    SetStatus(test ? message : await ServerWorkbenchClient.WithFollowupAsync(message,
                        ServerWorkbenchClient.RefreshAsync, !job.Contribution && canUpdateGame && ServerWorkbenchClient.IsAdmin ?
                            (Func<Task<string>>)ServerWorkbenchClient.PullAsync : null).ConfigureAwait(false));
                }
            }
            catch (OperationCanceledException)
            {
                if (lifecycle == _lifecycleGeneration)
                {
                    if (!serverFinished) diagnostics.Finish("client_cancelled_or_disconnected");
                    SetStatus("已停止等待服务端任务；已受理的任务是否取消，请核对服务端记录。");
                }
            }
            catch (ServerWorkbenchException ex) when (recoverId != null && ex.JobMissing && lifecycle == _lifecycleGeneration)
            {
                try
                {
                    await ServerWorkbenchClient.CancelJobAsync(recoverId).ConfigureAwait(false);
                    ServerWorkbenchClient.ClearRecoverableJob();
                    diagnostics.Finish("not_found", ex.Message);
                    SetStatus("服务端未找到旧任务，已阻止迟到的启动请求。重新翻译时会跳过已保存的译文。");
                }
                catch (Exception stopError)
                {
                    diagnostics.Finish("unknown", stopError.Message);
                    SetStatus("无法确认旧任务，保留任务 ID，可稍后再查。");
                }
            }
            catch (Exception ex)
            {
                if (lifecycle != _lifecycleGeneration) return;
                if (!serverFinished) diagnostics.Finish("client_failed_or_disconnected", ex.Message);
                else diagnostics.Write("client-followup-error", new JObject { ["error"] = ex.Message });
                SetStatus(serverFinished ? "服务端任务已结束。客户端刷新或同步未完成：" + ex.Message :
                    "服务端任务失败：" + ex.Message);
                if (_log != null) _log.LogError("SimpleTranslatorCS server task failed: " + ex);
            }
            finally { if (lifecycle == _lifecycleGeneration) _serverJobActive = false; }
        }

        private static void StartServerOperation(string status, Func<Task<string>> action)
        {
            if (IsJobRunning()) return;
            BeginJob(status, 1);
            _job = RunServerOperationAsync(action);
        }

        private static async Task RunServerOperationAsync(Func<Task<string>> action)
        {
            var lifecycle = _lifecycleGeneration;
            try
            {
                using (ServerWorkbenchClient.BeginOperation(_cancellation == null ? CancellationToken.None : _cancellation.Token))
                {
                    var message = await action().ConfigureAwait(false);
                    ServerWorkbenchClient.CheckOperation();
                    if (lifecycle != _lifecycleGeneration) return;
                    UpdateProgress(1, 1);
                    SetStatus(message);
                }
            }
            catch (OperationCanceledException) { if (lifecycle == _lifecycleGeneration) SetStatus("操作已取消或连接已切换；服务端已受理的写入请核对执行记录。"); }
            catch (Exception ex)
            {
                if (lifecycle != _lifecycleGeneration) return;
                SetStatus("失败：" + ex.Message);
                var workbench = ex as ServerWorkbenchException;
                if (_log != null)
                {
                    if (workbench != null && workbench.Unauthorized)
                        _log.LogWarning("Server workbench write was rejected: " + ex.Message);
                    else
                        _log.LogError("Server workbench operation failed: " + ex);
                }
            }
        }

        private static string ServerDomainLabel(string domain)
        {
            if (string.Equals(domain, "item", StringComparison.OrdinalIgnoreCase)) return "物品";
            if (string.Equals(domain, "quest", StringComparison.OrdinalIgnoreCase)) return "任务";
            if (string.Equals(domain, "achievement", StringComparison.OrdinalIgnoreCase)) return "成就";
            if (string.Equals(domain, "trader", StringComparison.OrdinalIgnoreCase)) return "商人";
            if (domain == "customization") return "外观";
            if (domain == "handbook") return "手册";
            if (domain == "locale") return "其他语言表文本";
            return domain;
        }

        private static string PluginDisplayName(LocalizationSnapshot snapshot)
        {
            var item = JsoncLocalization.GetPluginWorkItem(snapshot.Guid);
            return item == null ? snapshot.PluginName : JsoncLocalization.GetDisplayValue(item);
        }

        private static void DrawInventory(string guid)
        {
            TranslationInventory inventory;
            if (!Inventories.TryGetValue(guid, out inventory)) return;
            var previous = GUI.contentColor;
            var light = TranslationPanelTheme.LightCards;
            GUI.contentColor = inventory.Error != null ? (light ? new Color(0.7f, 0.12f, 0.12f) : new Color(1f, 0.5f, 0.5f)) :
                !inventory.HasFiles ? (light ? new Color(0.3f, 0.35f, 0.4f) : new Color(0.75f, 0.8f, 0.85f)) :
                inventory.Stale == 0 && inventory.Total > 0 && inventory.Translated == inventory.Total ?
                    (light ? new Color(0f, 0.4f, 0.18f) : new Color(0.5f, 1f, 0.7f)) :
                    (light ? new Color(0.5f, 0.28f, 0f) : new Color(1f, 0.8f, 0.4f));
            GUILayout.Label(Content(inventory.Label, inventory.Details), TranslationPanelTheme.StatusLabel);
            GUI.contentColor = previous;
        }

        private static TranslationBatchPlan CreateBatchPlan(bool ai, IDictionary<string, TranslationInventory> inventories = null)
        {
            return TranslationBatchPlan.Create(_snapshots, BatchSelection, GetTranslationScope(), ai, CurrentAiProfile(), _forceAi, _onlyMissing, inventories,
                TranslationSafety.IsChineseTarget(ai ? _plugin.TargetLanguage.Value : _plugin.MachineTargetLanguage.Value));
        }

        private static void DrawAppearance()
        {
            var appearance = _plugin.Appearance;
            DrawThemePresets(appearance);
            GUILayout.BeginVertical(GUI.skin.box);
            if (_scaleDraft < 1f) _scaleDraft = appearance.GuiScale.Value;
            GUILayout.Label(Content("F12 缩放 · " + (_scaleDraft * 100f).ToString("F0") + "%",
                _externalViewport ? "仅缩放工作台和弹窗，BetterBepInEx 菜单单独设置。" : "同时缩放设置窗口、文字和工作台。"),
                TranslationPanelTheme.Section);
            _scaleDraft = (float)Math.Round(GUILayout.HorizontalSlider(_scaleDraft, 1f, 3f) * 20f) / 20f;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("应用缩放")) appearance.GuiScale.Value = _scaleDraft;
            if (GUILayout.Button("恢复 100%")) { _scaleDraft = 1f; appearance.GuiScale.Value = 1f; }
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label("交互与动效", TranslationPanelTheme.Section);
            DrawBooleanSetting(appearance.ReduceMotion, "减少动态效果");
            if (!_externalViewport)
                DrawBooleanSetting(appearance.ToolbarExpanded, "展开顶部工具栏");
            GUILayout.EndVertical();
            if (GUILayout.Button(_customForLayout ? "收起自定义调色" : "自定义调色   ·   HEX / RGB", TranslationPanelTheme.SecondaryAction))
            {
                _customOpen = !_customOpen;
                RequestGuiRefresh();
            }
            if (!_customForLayout) return;
            GUILayout.BeginVertical(GUI.skin.box);
            var drawExpandedColor = _expandedColor;
            if (_colorDraft == null) _colorDraft = appearance.GetPalette();
            GUILayout.Space(6f);
            var valid = true;
            for (var index = 0; index < _colorDraft.Length; index++)
            {
                Color color;
                var parsed = WorkbenchAppearance.TryParse(_colorDraft[index], out color);
                GUILayout.BeginHorizontal();
                GUILayout.Label(WorkbenchAppearance.ColorNames[index], GUILayout.Width(74f));
                var edited = GUILayout.TextField(_colorDraft[index], 7, GUILayout.MinWidth(0f));
                if (edited != _colorDraft[index]) { _colorDraft[index] = edited; RequestGuiRefresh(); }
                var swatch = GUILayoutUtility.GetRect(18f, 24f, GUILayout.Width(18f));
                if (Event.current.type == EventType.Repaint)
                {
                    var previousColor = GUI.color;
                    GUI.color = parsed ? color : Color.white;
                    GUI.DrawTexture(swatch, Texture2D.whiteTexture);
                    GUI.color = previousColor;
                }
                var oldBackground = GUI.backgroundColor;
                GUI.backgroundColor = parsed ? color : Color.white;
                if (GUILayout.Button(Content(_expandedColor == index ? "−" : "+", "展开 / 收起 RGB 调色滑块"), GUILayout.Width(36f)))
                {
                    _expandedColor = _expandedColor == index ? -1 : index;
                    GUI.backgroundColor = oldBackground;
                    RequestGuiRefresh();
                }
                GUI.backgroundColor = oldBackground;
                GUILayout.EndHorizontal();
                if (drawExpandedColor == index)
                {
                    var red = DrawColorChannel("R", color.r);
                    var green = DrawColorChannel("G", color.g);
                    var blue = DrawColorChannel("B", color.b);
                    if (red != color.r || green != color.g || blue != color.b)
                    {
                        _colorDraft[index] = WorkbenchAppearance.ToHex(new Color(red, green, blue));
                        RequestGuiRefresh();
                    }
                }
                if (!WorkbenchAppearance.TryParse(_colorDraft[index], out color)) valid = false;
            }
            if (!valid) GUILayout.Label("请输入六位十六进制颜色，例如 #2E6EA8。", TranslationPanelTheme.Muted);
            GUI.enabled = valid;
            if (GUILayout.Button("应用并保存自定义配色", TranslationPanelTheme.Primary))
            {
                appearance.ApplyCustom(_colorDraft);
                SetStatus("自定义配色已保存，重启游戏后仍保留。");
                RequestGuiRefresh();
            }
            GUI.enabled = true;
            if (GUILayout.Button("撤销未应用的颜色")) { _colorDraft = null; RequestGuiRefresh(); }
            GUILayout.EndVertical();
        }

        private static float DrawColorChannel(string label, float value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(16f));
            var channel = GUILayout.HorizontalSlider(value, 0f, 1f);
            GUILayout.Label(Mathf.RoundToInt(channel * 255).ToString(), GUILayout.Width(28f));
            GUILayout.EndHorizontal();
            return channel;
        }

        private static void DrawManualCapture()
        {
            if (GUILayout.Button(Content(_captureActive ? "结束抓取" : "鼠标抓取",
                "悬停预览范围，点击插件名、分类、设置名或自定义控件进入编辑。抓取时不会执行按钮或开关原操作。"),
                _captureActive ? TranslationPanelTheme.Selected : GUI.skin.button))
            {
                ToggleCapture();
                RequestGuiRefresh();
            }
        }

        private static void DrawManualEditor()
        {
            var items = _editorItems;
            if (items.Count == 0)
            {
                DrawNotice("当前插件没有可编辑的文本，请返回定位原文选择其他插件。", false);
                return;
            }
            _editorIndex = Mathf.Clamp(_editorIndex, 0, items.Count - 1);
            var item = items[_editorIndex];
            if (!_manualLoaded)
            {
                _manualValue = JsoncLocalization.GetStoredValue(item, TranslationLayer.Manual);
                _manualOriginalValue = _manualValue;
                _manualDraftItem = item;
                _manualLoaded = true;
            }

            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.BeginHorizontal();
            GUILayout.Label("文本 " + (_editorIndex + 1) + " / " + items.Count, TranslationPanelTheme.Section);
            if (GUILayout.Button("上一项", GUILayout.Width(62f)))
            {
                MoveEditor(items, -1);
                RequestGuiRefresh();
            }
            if (GUILayout.Button("下一项", GUILayout.Width(62f)))
            {
                MoveEditor(items, 1);
                RequestGuiRefresh();
            }
            GUILayout.EndHorizontal();

            DrawRelatedFields(item, items);
            GUILayout.Label(Content(item.Context, item.Decision.Reason), TranslationPanelTheme.Muted);
            GUILayout.Label("原文", TranslationPanelTheme.Caption);
            GUILayout.Label(item.Source ?? string.Empty, TranslationPanelTheme.Inset, GUILayout.MinHeight(38f), GUILayout.MinWidth(0f));
            GUILayout.Label("人工译文 · 本机草稿", TranslationPanelTheme.Caption);
            _manualValue = GUILayout.TextArea(_manualValue ?? string.Empty, GUILayout.MinHeight(84f), GUILayout.MinWidth(0f));
            var formatted = TranslationSafety.PreserveOuterFormatting(item.Source, _manualValue);
            GUILayout.BeginHorizontal();
            GUILayout.Label(Content("富文本预览", "实时预览，点击保存后生效。"), TranslationPanelTheme.Section);
            if (formatted != _manualValue) GUILayout.Label("沿用原格式", TranslationPanelTheme.Caption);
            GUILayout.EndHorizontal();
            GUILayout.BeginVertical(GUI.skin.box);
            _manualPreviewScroll = GUILayout.BeginScrollView(_manualPreviewScroll, false, true,
                GUILayout.MinHeight(56f), GUILayout.MaxHeight(132f));
            if (string.IsNullOrWhiteSpace(_manualValue))
                GUILayout.Label("等待输入译文", TranslationPanelTheme.Muted,
                    GUILayout.MinHeight(38f), GUILayout.ExpandWidth(true));
            else
                GUILayout.Label(PrepareRichTextPreview(formatted), TranslationPanelTheme.RichPreview,
                    GUILayout.MinHeight(38f), GUILayout.ExpandWidth(true));
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUILayout.EndVertical();
        }

        private static void DrawRelatedFields(TranslationWorkItem current, IList<TranslationWorkItem> items)
        {
            if (current.Kind != "Setting")
                return;
            GUILayout.BeginHorizontal();
            GUILayout.Label("当前字段", GUILayout.Width(58f));
            DrawFieldButton("名称", "DispName", current, items);
            DrawFieldButton("分类", "Category", current, items);
            DrawFieldButton("说明", "Description", current, items);
            GUILayout.EndHorizontal();
        }

        private static void DrawFieldButton(string label, string field, TranslationWorkItem current, IList<TranslationWorkItem> items)
        {
            var target = items.FirstOrDefault(item => item.Kind == "Setting" && item.EntryKey == current.EntryKey && item.Field == field);
            GUI.enabled = target != null;
            var oldColor = GUI.color;
            if (current.Field == field)
                GUI.color = new Color(0.68f, 0.88f, 1f, 1f);
            var clicked = GUILayout.Button(label) && target != null;
            GUI.color = oldColor;
            GUI.enabled = true;
            if (clicked)
            {
                SelectEditorItem(items, target);
                RequestGuiRefresh();
            }
        }

        private static void DrawAiSettings()
        {
            var provider = TranslationProviderCatalog.GetAiProvider(_plugin.AiProvider.Value);
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(Content("平台与模型", "选择你已开通的平台，填写它提供的密钥。首次试译可先用预设模型和默认预算。"), TranslationPanelTheme.Section);
            DrawAiProviderSelector(provider);
            if (DrawSecretSetting(provider.ApiKeyRequired ? "翻译平台 API 密钥" : "翻译平台 API 密钥（可选）", ref _aiApiKey, ref _showAiKey))
                PersistCurrentCredentials();
            DrawTextSetting("模型 ID（可用平台预设）", _plugin.AiModel);
            var endpoint = _plugin.AiEndpoint.Value; var key = _aiApiKey;
            var context = TranslationFoundation.AiModelCatalog.Context(endpoint, key, provider.AnthropicAuthentication);
            var model = DrawModelSelection(AiModels, context, !string.IsNullOrWhiteSpace(endpoint) && (!provider.ApiKeyRequired || !string.IsNullOrWhiteSpace(key)),
                refresh => TranslationClients.GetModelsAsync(provider, endpoint, key, CancellationToken.None, refresh), _plugin.AiModel.Value, new string[0]);
            if (model != _plugin.AiModel.Value) _plugin.AiModel.Value = model;
            GUILayout.EndVertical();
            var drawAdvanced = _aiAdvanced;
            DrawAdvancedToggle(ref _aiAdvanced);
            if (!drawAdvanced) return;
            DrawAiAdvancedSettings(provider);
        }

        private static void DrawAiAdvancedSettings(TranslationProviderDefinition provider)
        {
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label("翻译偏好", TranslationPanelTheme.Section);
            DrawCredentialPersistenceToggle();
            DrawTextSetting("译成", _plugin.TargetLanguage);
            GUILayout.Label(Content("术语与风格要求（可选）", "术语表按本批原文匹配，仅发送相关条目；编辑后下一次任务读取。已有译文不会自动付费重翻。"), TranslationPanelTheme.Muted);
            if (GUILayout.Button("编辑本地 AI 术语表")) { _captureActive = false; GlossaryEditorWindow.Show(); }
            var prompt = GUILayout.TextArea(_plugin.AiExtraPrompt.Value ?? string.Empty, GUILayout.MinHeight(60f), GUILayout.MinWidth(0f));
            if (prompt != _plugin.AiExtraPrompt.Value) _plugin.AiExtraPrompt.Value = prompt;
            GUILayout.EndVertical();
            if (!_playerForLayout)
            {
                var forceAi = TranslationPanelTheme.Toggle(_forceAi, Content("强制重新翻译", "重新请求相同 API 已完成的文本。若要更新有效译文，还需关闭上方的“跳过已有有效汉化”。"));
                if (forceAi != _forceAi) { _forceAi = forceAi; _nextBatchCheck = 0f; RequestGuiRefresh(); }
                GUILayout.Label(Content("待处理 " + _pendingAiCount + " / " + _batchItemCount + " 条", "缓存与相同语境文本自动复用。设置名、说明和选项分别计条；按条数与字符预算分批保存。漏译仅记录失败，不自动花费 token 重翻。"), TranslationPanelTheme.Muted);
            }
            GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.Label("接口与请求预算", TranslationPanelTheme.Section);
                DrawTextSetting("接口地址", _plugin.AiEndpoint);
                var drawPrompt = _showBuiltInPrompt;
                if (GUILayout.Button(_showBuiltInPrompt ? "收起内置提示词" : "查看自动提示词"))
                {
                    _showBuiltInPrompt = !_showBuiltInPrompt;
                    RequestGuiRefresh();
                }
                if (drawPrompt)
                    GUILayout.Label(_playerForLayout ? TranslationSafety.BuildGameTextPrompt(_plugin.TargetLanguage.Value, _plugin.AiExtraPrompt.Value)
                        : TranslationSafety.BuildPrompt(_plugin.TargetLanguage.Value, _plugin.AiExtraPrompt.Value), GUI.skin.textArea);
                DrawSliderSetting("每批文本", _plugin.AiBatchSize, 1, 60, " 条");
                DrawSliderSetting("字符预算", _plugin.AiMaxInputCharacters, 1000, 60000, " 字符");
                DrawSliderSetting("请求超时", _plugin.RequestTimeoutSeconds, 10, 600, " 秒");
                DrawTextSetting("参数适配器", _plugin.AiAdapter);
                DrawTextSetting("思考强度", _plugin.AiReasoning);
                DrawSliderSetting("输出 token 上限", _plugin.AiMaxOutputTokens, 256, 32768, " token");
                if (TranslationFoundation.TranslationRequestPolicy.SupportsJsonObject(_plugin.AiEndpoint.Value))
                    DrawBooleanSetting(_plugin.AiJsonOutput, "结构化 JSON 输出（接口支持时）");
                else GUILayout.Label(Content("Claude · 自动适配 JSON", "Claude 兼容接口自动省略 json_object，返回内容仍按 JSON 校验。"), TranslationPanelTheme.Caption);
                DrawSliderSetting("任务 token 预算（0 为默认）", _plugin.AiMaxReportedTokens, 0, 1000000, " token", "按已报告用量停止新请求，不撤回已发出的调用。不报告用量的接口仍受请求上限约束。");
                DrawSliderSetting("任务请求上限（0 为默认）", _plugin.AiMaxRequests, 0, 1000, " 次");
                DrawSliderSetting("请求间隔", _plugin.AiRequestDelayMs, 0, 10000, " ms");
            GUILayout.EndVertical();
            if (_playerForLayout) return;
            GUILayout.Label(Content("发送范围", "仅发送所选文本与字段上下文，不包含配置当前值和默认值。"), TranslationPanelTheme.Caption);
            var missingTitles = BatchSelection.Count(guid => Inventories.TryGetValue(guid, out var inventory) &&
                inventory.Error == null && JsoncLocalization.GetPluginWorkItem(guid)?.CanRequest(ai: true) == true && !inventory.ValidIds.Contains("plugin-name"));
            if (missingTitles > 0)
            {
                var enabled = GUI.enabled;
                GUI.enabled = enabled && !_jobRunningForLayout && !string.IsNullOrWhiteSpace(_plugin.AiModel.Value) &&
                    (!provider.ApiKeyRequired || !string.IsNullOrWhiteSpace(_aiApiKey));
                if (GUILayout.Button(Content("仅补译已选插件标题（" + missingTitles + "）",
                    "按批发送已勾选插件的缺译标题，可能计费。")))
                    StartBatchJob(true, true);
                GUI.enabled = enabled;
            }
            if (!_playerForLayout && GUILayout.Button("检查插件更新")) NavigateClient(4);
        }

        private static void DrawMachineSettings()
        {
            var provider = TranslationProviderCatalog.GetMachineProvider(_plugin.MachineProvider.Value);
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(Content("平台与凭据", "选择预设可填入接口与语言，需要自行开通平台服务。"), TranslationPanelTheme.Section);
            DrawMachineProviderSelector(provider);
            if (provider.AppIdRequired)
            {
                GUILayout.Label(provider.Name == "百度翻译" ? "APP ID" : "应用 ID / appKey", TranslationPanelTheme.Muted);
                var appId = GUILayout.TextField(_machineAppId, GUILayout.MinWidth(0f));
                if (appId != _machineAppId) { _machineAppId = appId; PersistCurrentCredentials(); }
            }
            if (DrawSecretSetting(provider.ApiKeyRequired ? "API 密钥" : "API 密钥（可选）", ref _machineApiKey, ref _showMachineKey))
                PersistCurrentCredentials();
            DrawCredentialPersistenceToggle();
            GUILayout.EndVertical();
            GUILayout.BeginVertical(TranslationPanelTheme.Inset);
            GUILayout.Label("语言与区域", TranslationPanelTheme.Caption);
            DrawTextSetting("源语言", _plugin.MachineSourceLanguage);
            DrawTextSetting("目标语言", _plugin.MachineTargetLanguage);
            if (provider.Name == "Microsoft Translator")
                DrawTextSetting("资源区域", _plugin.MachineRegion);
            GUILayout.EndVertical();
            var drawAdvanced = _machineAdvanced;
            DrawAdvancedToggle(ref _machineAdvanced);
            if (drawAdvanced)
            {
                GUILayout.BeginVertical(GUI.skin.box);
                DrawTextSetting("接口地址", _plugin.MachineEndpoint);
                DrawSliderSetting("每批文本", _plugin.MachineBatchSize, 1, 50, " 条");
                DrawSliderSetting("请求超时", _plugin.RequestTimeoutSeconds, 10, 600, " 秒");
                GUILayout.EndVertical();
            }
        }

        private static void DrawTranslationScope()
        {
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label("显示方式", TranslationPanelTheme.Section);
            var display = DrawSelectionButtons((int)_plugin.DisplayMode.Value,
                new[] { "中文", "英文", "双语换行" }, 3, TranslationPanelTheme.Skin.button);
            if (display != (int)_plugin.DisplayMode.Value)
                _plugin.DisplayMode.Value = (LocalizationDisplayMode)display;
            GUILayout.EndVertical();
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(Content("译文优先级", "人工优先，AI 补充，机翻兜底。关闭显示不删除已有译文。"), TranslationPanelTheme.Section);
            DrawBooleanSetting(_plugin.EnableManualTranslation, "人工译文");
            DrawBooleanSetting(_plugin.EnableAiTranslation, "AI 译文");
            DrawBooleanSetting(_plugin.EnableMachineTranslation, "机器翻译");
            GUILayout.EndVertical();
            DrawBatchFieldScope();
        }

        private static void DrawBatchFieldScope()
        {
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(Content("批量翻译字段", "适用于 AI 和机翻，人工抓取不受限制。自定义控件绘制后才能进入批量列表。"), TranslationPanelTheme.Section);
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
            DrawBooleanSetting(_plugin.TranslatePluginNames, "插件名称");
            DrawBooleanSetting(_plugin.TranslateSettingNames, "设置名称");
            DrawBooleanSetting(_plugin.TranslateCategories, "分类");
            GUILayout.EndVertical();
            GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
            DrawBooleanSetting(_plugin.TranslateDescriptions, "说明");
            DrawBooleanSetting(_plugin.TranslateEnums, "枚举值");
            DrawBooleanSetting(_plugin.TranslateCustomControls, "自定义控件");
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
        }

        private static void DrawAdvancedToggle(ref bool expanded)
        {
            if (GUILayout.Button(expanded ? "高级设置  −" : "高级设置  +"))
            {
                expanded = !expanded;
                RequestGuiRefresh();
            }
        }

        private static TranslationWorkItem CurrentWebMachineItem()
        {
            if (_editorItems.Count == 0) return null;
            _webItemIndex = Mathf.Clamp(_webItemIndex, 0, _editorItems.Count - 1);
            return _editorItems[_webItemIndex];
        }

        private static void DrawWebMachineSource()
        {
            var item = CurrentWebMachineItem();
            if (item == null)
            {
                DrawNotice("当前插件没有可翻译的文本。", false);
                return;
            }
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("上一条")) { _webItemIndex = (_webItemIndex - 1 + _editorItems.Count) % _editorItems.Count; RequestGuiRefresh(); }
            GUILayout.Label((_webItemIndex + 1) + " / " + _editorItems.Count);
            if (GUILayout.Button("下一条")) { _webItemIndex = (_webItemIndex + 1) % _editorItems.Count; RequestGuiRefresh(); }
            GUILayout.EndHorizontal();
            GUILayout.Label(item.Context, TranslationPanelTheme.Muted);
            GUILayout.Label(item.Source, GUI.skin.textArea, GUILayout.MinHeight(55f), GUILayout.MinWidth(0f));
        }

        private static void DrawWebMachineCopy()
        {
            var item = CurrentWebMachineItem();
            if (item == null)
            {
                DrawNotice("请先选定一条原文。", false);
                return;
            }
            var selected = DrawSelectionButtons(_websiteIndex, WebProviders.Select(p => p.Name).ToArray(), Narrow ? 2 : 3,
                TranslationPanelTheme.Nav);
            if (selected != _websiteIndex) { _websiteIndex = selected; RequestGuiRefresh(); }
            GUILayout.Label(Content(item.Source, "将原文复制到剪贴板，打开所选网站。翻译后把结果贴回工作台。"), GUI.skin.textArea, GUILayout.MinHeight(55f), GUILayout.MinWidth(0f));
            SetFooterAction("复制并打开网页", () =>
            {
                GUIUtility.systemCopyBuffer = item.Source;
                _webPendingItem = item;
                _webTranslation = string.Empty;
                Application.OpenURL(WebProviders[_websiteIndex].WebsiteUrl);
                SetGuideStep(2);
            }, true);
        }

        private static void DrawWebMachinePaste()
        {
            var item = _webPendingItem;
            if (item == null)
            {
                DrawNotice("请先打开翻译网页并复制原文，工作台会记住这次要回填的文本。", false);
                DrawGuideNext("选择翻译网页", 1);
                return;
            }
            DrawNotice("待回填：" + (item.PluginName ?? item.PluginGuid) + "\n" + item.Context + "\n" + item.Source, false);
            _webTranslation = GUILayout.TextArea(_webTranslation, GUILayout.MinHeight(80f), GUILayout.MinWidth(0f));
            SetFooterAction("应用临时译文", () =>
            {
                RunUiAction(() =>
                {
                    JsoncLocalization.StoreTemporary(item.PluginGuid, new[] { item },
                        new Dictionary<string, string> { [item.Id] = _webTranslation });
                    RequestManagerRefresh();
                    SetStatus("网页译文已临时应用，退出游戏后清空。");
                    _requestedGuideStep = 3;
                });
                RequestGuiRefresh();
            }, !string.IsNullOrWhiteSpace(_webTranslation));
        }

        private static void DrawClearTemporary()
        {
            GUI.enabled = !_jobRunningForLayout;
            if (GUILayout.Button("清空当前插件的临时机翻"))
            {
                JsoncLocalization.ClearTemporary(_snapshots[_pluginIndex].Guid);
                RequestManagerRefresh();
                SetStatus("当前插件的临时机翻已清空。");
            }
            GUI.enabled = true;
        }

        private static void DrawChangeReview(LocalizationSnapshot snapshot)
        {
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label("原文基准", TranslationPanelTheme.Section);
            GUILayout.Label("当前插件版本：" + snapshot.PluginVersion, TranslationPanelTheme.Muted);
            DrawClientFileButtons(snapshot);
            GUILayout.EndVertical();
            if (!_hasBaseline)
            {
                GUILayout.Label(Content("尚未建立原文基准", "旧译文没有记录翻译时的原文，无法推断历史变化。检查现有译文后，以当前插件文本建立起点；之后的变化会自动提示。"), TranslationPanelTheme.Caption);
                GUI.enabled = !_jobRunningForLayout;
                if (GUILayout.Button("以当前原文建立基准", TranslationPanelTheme.Primary))
                {
                    RunUiAction(() => { JsoncLocalization.EstablishBaseline(snapshot); RequestManagerRefresh(); SetStatus("已建立当前原文基准。"); });
                    RequestGuiRefresh();
                }
                GUI.enabled = true;
                return;
            }
            GUILayout.Label("待核对 " + _changes.Count + " 条 · 已知过期译文暂停显示", TranslationPanelTheme.Muted);
            if (_changes.Count == 0) { DrawNotice("原文与基准一致，无需处理。", false); return; }
            _changeIndex = Mathf.Clamp(_changeIndex, 0, _changes.Count - 1);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("上一条")) { _changeIndex = (_changeIndex - 1 + _changes.Count) % _changes.Count; _reviewLoadedId = null; RequestGuiRefresh(); }
            GUILayout.Label((_changeIndex + 1) + " / " + _changes.Count);
            if (GUILayout.Button("下一条")) { _changeIndex = (_changeIndex + 1) % _changes.Count; _reviewLoadedId = null; RequestGuiRefresh(); }
            GUILayout.EndHorizontal();
            var change = _changes[_changeIndex];
            GUILayout.Label(change.State + " · " + change.Context, TranslationPanelTheme.Section);
            GUILayout.Label("基准版本 " + (change.OldVersion ?? "未记录") + " → 当前 " + snapshot.PluginVersion, TranslationPanelTheme.Muted);
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label("之前    /    基准原文", TranslationPanelTheme.Muted);
            GUILayout.Label(change.OldSource ?? "（无）", GUI.skin.textArea, GUILayout.MinWidth(0f));
            GUILayout.Label("现在    /    当前原文", TranslationPanelTheme.Caption);
            GUILayout.Label(change.NewSource ?? "（当前未发现）", GUI.skin.textArea, GUILayout.MinWidth(0f));
            GUILayout.EndVertical();
            if (change.Current == null)
            {
                DrawNotice(change.State == "未观测" ? "自定义控件可能尚未绘制，请先展开对应插件，不能据此认定已移除。"
                    : "字段可能被删除或重命名。旧译文保留在 JSONC 与历史记录中，不会自动迁移到新键。", false);
                GUI.enabled = !_jobRunningForLayout;
                if (GUILayout.Button("确认移除并归档此基准"))
                {
                    RunUiAction(() => { JsoncLocalization.AcknowledgeRemoved(snapshot.Guid, change.Id); _reviewLoadedId = null; RequestManagerRefresh(); });
                    RequestGuiRefresh();
                }
                GUI.enabled = true;
                return;
            }
            var layer = DrawSelectionButtons(_reviewLayer == TranslationLayer.Manual ? 0 : 1,
                new[] { "人工译文", "API / AI 译文" }, 2, TranslationPanelTheme.Skin.button);
            var nextLayer = layer == 0 ? TranslationLayer.Manual : TranslationLayer.AI;
            if (nextLayer != _reviewLayer) { _reviewLayer = nextLayer; _reviewLoadedId = null; RequestGuiRefresh(); }
            var identity = snapshot.Guid + "|" + change.Id + "|" + _reviewLayer;
            if (_reviewLoadedId != identity)
            {
                _reviewValue = JsoncLocalization.GetStoredValue(change.Current, _reviewLayer);
                _reviewLoadedId = identity;
            }
            GUILayout.Label(Content("适用性确认", "检查或修改译文，然后确认适用于当前原文。"), TranslationPanelTheme.Caption);
            _reviewValue = GUILayout.TextArea(_reviewValue, GUILayout.MinHeight(90f), GUILayout.MinWidth(0f));
            GUI.enabled = !_jobRunningForLayout && !string.IsNullOrWhiteSpace(_reviewValue);
            if (GUILayout.Button("保存并确认此译文", TranslationPanelTheme.Primary))
            {
                RunUiAction(() =>
                {
                    JsoncLocalization.SaveLayer(snapshot.Guid, _reviewLayer, new[] { change.Current },
                        new Dictionary<string, string> { [change.Id] = _reviewValue });
                    _reviewLoadedId = null;
                    RequestManagerRefresh();
                    SetStatus("已保存此层译文，并确认当前原文；其他层仍独立检查。");
                });
                RequestGuiRefresh();
            }
            GUI.enabled = true;
            if (GUILayout.Button("AI 翻译新增与变化项")) _requestedTab = 1;
        }

        private static void DrawClientFileButtons(LocalizationSnapshot snapshot)
        {
            var columns = Narrow ? 2 : 3;
            var count = 0;
            void FileButton(string label, string path)
            {
                if (count % columns == 0) GUILayout.BeginHorizontal();
                if (NavButton(label, "在资源管理器中定位：" + path, false)) RunUiAction(() => FileLocationOpener.Open(path));
                if (++count % columns == 0) GUILayout.EndHorizontal();
            }
            var legacyPath = JsoncLocalization.GetLegacyTranslationPath(snapshot.Guid);
            if (File.Exists(legacyPath)) FileButton("旧版译文", legacyPath);
            foreach (var layer in new[] { TranslationLayer.Manual, TranslationLayer.AI, TranslationLayer.Machine })
            {
                var path = JsoncLocalization.GetTranslationPath(snapshot.Guid, layer);
                if (File.Exists(path)) FileButton(layer == TranslationLayer.Manual ? "人工译文" : layer == TranslationLayer.AI ? "AI 译文" : "机翻译文", path);
            }
            var history = JsoncLocalization.GetHistoryFolder(snapshot.Guid);
            if (Directory.Exists(history)) FileButton("历史备份", history);
            if (count % columns != 0) GUILayout.EndHorizontal();
        }

        private static void RunUiAction(Action action)
        {
            try { action(); }
            catch (Exception ex) { SetStatus("操作失败：" + ex.Message); }
        }

        internal static void DrawDialogHeading(string title, string help = "")
        {
            GUILayout.BeginHorizontal(TranslationPanelTheme.Toolbar);
            GUILayout.Label(Content(title, help), TranslationPanelTheme.Section, GUILayout.MinWidth(0f));
            GUILayout.EndHorizontal();
        }

        private static void DrawTooltip() => DrawTooltip(_drawerRect);

        internal static void DrawTooltip(Rect window)
        {
            var tooltip = WorkbenchGui.GetTooltip();
            if (string.IsNullOrWhiteSpace(tooltip) || Event.current.type != EventType.Repaint) return;
            var width = Mathf.Max(1f, Mathf.Min(340f, window.width - 28f));
            var content = Content(tooltip);
            var height = TranslationPanelTheme.Notice.CalcHeight(content, width);
            var pointer = Event.current.mousePosition;
            var x = Mathf.Clamp(pointer.x, 10f, window.width - width - 10f);
            var y = pointer.y + 24f + height < window.height ? pointer.y + 24f : Mathf.Max(8f, pointer.y - height - 8f);
            GUI.Label(new Rect(x, y, width, height), content, TranslationPanelTheme.Notice);
            WorkbenchGui.ClearTooltip();
        }

        private static string CurrentAiProfile()
        {
            return TranslationSafety.Profile(_plugin.AiProvider.Value, _plugin.AiEndpoint.Value, _plugin.AiModel.Value,
                _plugin.TargetLanguage.Value, _plugin.AiExtraPrompt.Value) + CurrentAiOptions().ProfileTag;
        }

        private static AiExecutionOptions CurrentAiOptions() => new AiExecutionOptions
        {
            Adapter = _plugin.AiAdapter.Value, Reasoning = _plugin.AiReasoning.Value,
            MaxOutputTokens = _plugin.AiMaxOutputTokens.Value, JsonOutput = _plugin.AiJsonOutput.Value,
            MaxReportedTokens = _plugin.AiMaxReportedTokens.Value, MaxRequests = _plugin.AiMaxRequests.Value,
            RequestDelayMs = _plugin.AiRequestDelayMs.Value
        };

        private static void DrawSliderSetting(string label, BepInEx.Configuration.ConfigEntry<int> entry, int min, int max, string unit, string help = null)
        {
            GUILayout.Label(Content(label + "  " + entry.Value + unit, help ?? entry.Description.Description), TranslationPanelTheme.Muted);
            var value = Mathf.RoundToInt(GUILayout.HorizontalSlider(entry.Value, min, max));
            if (value != entry.Value) entry.Value = value;
        }

        private static void DrawPrimaryAction()
        {
            if (_selectedTab == 1) { DrawClientApiAction(); return; }
            if (_selectedTab != 0 || _guideStep != 1 || _editorItems.Count == 0 || _snapshots.Count == 0) return;
            GUILayout.Space(6f);
            var items = _editorItems;
            var item = items[Mathf.Clamp(_editorIndex, 0, items.Count - 1)];
            GUILayout.BeginHorizontal();
            GUI.enabled = !_jobRunningForLayout && !string.IsNullOrWhiteSpace(_manualValue);
            if (GUILayout.Button(_plugin.ManualAutoAdvance.Value ? "保存并下一项" : "保存译文", TranslationPanelTheme.Primary))
            {
                SaveManual(item, items);
                RequestGuiRefresh();
            }
            GUI.enabled = !_jobRunningForLayout;
            if (GUILayout.Button(Content("清除覆盖", "仅清除工作台人工译文，保留旧 JSONC 译文"), GUILayout.Width(86f)))
            {
                _manualValue = string.Empty;
                SaveManual(item, items);
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        private static void DrawBooleanSetting(BepInEx.Configuration.ConfigEntry<bool> entry, string label)
        {
            var value = TranslationPanelTheme.Toggle(entry.Value, Content(label, entry.Description.Description));
            if (value != entry.Value)
                entry.Value = value;
        }

        private static void DrawTextSetting(string label, BepInEx.Configuration.ConfigEntry<string> entry)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(Content(label, entry.Description.Description), GUILayout.Width(78f));
            var value = GUILayout.TextField(entry.Value ?? string.Empty, GUILayout.MinWidth(0f));
            if (value != entry.Value) entry.Value = value;
            GUILayout.EndHorizontal();
        }

        private static bool DrawSecretSetting(string label, ref string value, ref bool show, bool persisted = false)
        {
            var before = value;
            GUILayout.Label(label, TranslationPanelTheme.Muted);
            GUILayout.BeginHorizontal();
            value = show ? GUILayout.TextField(value ?? string.Empty, GUILayout.MinWidth(0f))
                : GUILayout.PasswordField(value ?? string.Empty, '●', GUILayout.MinWidth(0f));
            if (GUILayout.Button(show ? "隐藏" : "显示", GUILayout.Width(48f)))
                show = !show;
            if (GUILayout.Button("清空", GUILayout.Width(48f)))
                value = string.Empty;
            GUILayout.EndHorizontal();
            GUILayout.Label(persisted ? "保存在本机 BepInEx 配置中；只应由服务器管理员填写。" :
                (_plugin != null && _plugin.RememberApiCredentials.Value ? "已选择加密记忆；凭据会绑定当前 Windows 用户。" : "仅本次游戏有效，不保存密钥。"), TranslationPanelTheme.Muted);
            return !string.Equals(before, value, StringComparison.Ordinal);
        }

        private static void DrawCredentialPersistenceToggle()
        {
            if (_plugin == null) return;
            var tooltip = _plugin.RememberApiCredentials.Description.Description;
            var enabled = TranslationPanelTheme.Toggle(_plugin.RememberApiCredentials.Value,
                Content("记住 API 凭据", tooltip));
            if (enabled != _plugin.RememberApiCredentials.Value)
            {
                _plugin.RememberApiCredentials.Value = enabled;
                RequestGuiRefresh();
            }
        }

        private static void DrawMachineProviderSelector(MachineProviderDefinition current)
        {
            var providers = TranslationProviderCatalog.MachineProviders;
            var drawExpanded = _chooseMachineProvider;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Content(current.Name + " ▾", "一键选择平台，自动填写接口与默认语言"), TranslationPanelTheme.PluginButton, GUILayout.MinHeight(32f)))
            { _chooseMachineProvider = !_chooseMachineProvider; RequestGuiRefresh(); }
            if (GUILayout.Button(Content("官方文档", "查看应用开通、密钥、语言代码与额度说明"), GUILayout.Width(78f))) Application.OpenURL(current.DocumentationUrl);
            GUILayout.EndHorizontal();
            if (drawExpanded)
            {
                var selected = DrawSelectionButtons(-1, providers.Select(p => p.Name).ToArray(), Narrow ? 1 : 2,
                    TranslationPanelTheme.PluginButton);
                if (selected >= 0) SelectMachineProvider(providers[selected]);
            }
        }

        private static void DrawAiProviderSelector(TranslationProviderDefinition current)
        {
            var providers = TranslationProviderCatalog.AiProviders;
            var drawExpanded = _chooseAiProvider;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Content(current.Name + " ▾", "选择 API 服务商，自动填入接口与模型预设；模型可自行修改"), TranslationPanelTheme.PluginButton, GUILayout.MinHeight(32f)))
            { _chooseAiProvider = !_chooseAiProvider; RequestGuiRefresh(); }
            if (GUILayout.Button(Content("密钥说明", current.Name == "自定义兼容接口" ? "查看兼容协议，密钥和模型由你使用的服务提供" : "查看此服务商的官方接入说明"), GUILayout.Width(78f)))
                Application.OpenURL(current.DocumentationUrl);
            GUILayout.EndHorizontal();
            if (drawExpanded)
            {
                var selected = DrawSelectionButtons(-1, providers.Select(p => p.Name).ToArray(), Narrow ? 1 : 2,
                    TranslationPanelTheme.PluginButton);
                if (selected >= 0) SelectAiProvider(providers[selected]);
            }
        }

        private static string DrawModelSelection(AiModelSelection selection, string context, bool ready,
            Func<bool, Task<string[]>> fetch, string model, string[] presets)
        {
            DrawBooleanSetting(_plugin.AutoFetchAiModels, "自动获取模型列表");
            selection.Ensure(context, ready, _plugin.AutoFetchAiModels.Value, fetch);
            GUILayout.BeginHorizontal();
            var expanded = selection.Expanded;
            selection.Expanded = GUILayout.Toggle(selection.Expanded, "选择模型 ▾", GUI.skin.button);
            GUI.enabled = ready && !selection.Busy;
            if (GUILayout.Button("刷新模型", GUILayout.Width(90f))) selection.Fetch(fetch, true);
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.Label(selection.Status, TranslationPanelTheme.Muted);
            if (presets.Length > 0) model = GUILayout.TextField(model ?? "", GUILayout.MinWidth(0f));
            if (!expanded) return model;
            selection.Filter = GUILayout.TextField(selection.Filter, GUILayout.MinWidth(0f));
            // Async metadata must not change the control count between Layout and Repaint.
            if (Event.current.type == EventType.Layout)
            {
                var all = presets.Concat(selection.Models).Distinct().Where(id => id.IndexOf(selection.Filter, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
                selection.VisibleTotal = all.Length;
                selection.VisibleModels = all.Take(20).ToArray();
            }
            var visible = selection.VisibleModels;
            if (selection.VisibleTotal > 20) GUILayout.Label("显示前 20 项，共 " + selection.VisibleTotal + " 项；输入关键词筛选。", TranslationPanelTheme.Muted);
            if (visible.Length > 0)
            {
                var selected = DrawSelectionButtons(Array.IndexOf(visible, model), visible, Narrow ? 1 : 2, TranslationPanelTheme.PluginButton);
                if (selected >= 0) model = visible[selected];
            }
            return model;
        }

        private static void SelectMachineProvider(MachineProviderDefinition provider)
        {
            MachineKeys[_plugin.MachineProvider.Value] = _machineApiKey;
            MachineAppIds[_plugin.MachineProvider.Value] = _machineAppId;
            SaveCredentialMapsIfEnabled();
            _plugin.MachineProvider.Value = provider.Name;
            _plugin.MachineEndpoint.Value = provider.Endpoint;
            _plugin.MachineSourceLanguage.Value = "en";
            _plugin.MachineTargetLanguage.Value = provider.TargetLanguage;
            string key;
            _machineApiKey = MachineKeys.TryGetValue(provider.Name, out key) ? key : string.Empty;
            _machineAppId = MachineAppIds.TryGetValue(provider.Name, out key) ? key : string.Empty;
            _showMachineKey = _chooseMachineProvider = false;
            RequestGuiRefresh();
        }

        private static void SelectAiProvider(TranslationProviderDefinition provider)
        {
            AiKeys[_plugin.AiProvider.Value] = _aiApiKey;
            SaveCredentialMapsIfEnabled();
            _plugin.AiProvider.Value = provider.Name;
            _plugin.AiEndpoint.Value = provider.Endpoint;
            _plugin.AiModel.Value = provider.DefaultModel;
            string key;
            _aiApiKey = AiKeys.TryGetValue(provider.Name, out key) ? key : string.Empty;
            _showAiKey = _chooseAiProvider = false;
            RequestGuiRefresh();
        }

        internal static void SetRememberApiCredentials(bool enabled)
        {
            if (enabled) PersistCurrentCredentials();
            else if (!TranslationCredentialStore.TryClear()) SetStatus(TranslationCredentialStore.LastError);
            else SetStatus("已停止记住 API 凭据，并删除本机加密凭据文件；当前输入保留到本次游戏结束。");
        }

        private static void PersistCurrentCredentials()
        {
            if (_plugin == null) return;
            AiKeys[_plugin.AiProvider.Value] = _aiApiKey ?? string.Empty;
            MachineKeys[_plugin.MachineProvider.Value] = _machineApiKey ?? string.Empty;
            MachineAppIds[_plugin.MachineProvider.Value] = _machineAppId ?? string.Empty;
            SaveCredentialMapsIfEnabled();
        }

        private static void SaveCredentialMapsIfEnabled()
        {
            if (_plugin == null || !_plugin.RememberApiCredentials.Value) return;
            if (!TranslationCredentialStore.TrySave(AiKeys, MachineKeys, MachineAppIds))
                SetStatus(TranslationCredentialStore.LastError);
        }

        private static void CopyCredentials(IDictionary<string, string> source, IDictionary<string, string> target)
        {
            foreach (var pair in source) target[pair.Key] = pair.Value;
        }

        private static void StartBatchJob(bool ai, bool titleOnly = false, int sampleSize = 0)
        {
            if (IsJobRunning()) return;
            if (ai && !CanStartApi()) return;
            var plan = !titleOnly ? CreateBatchPlan(ai) : TranslationBatchPlan.Create(_snapshots,
                BatchSelection, new TranslationScope { PluginNames = true },
                true, CurrentAiProfile(), false, true, chinese: TranslationSafety.IsChineseTarget(_plugin.TargetLanguage.Value));
            if (plan.Errors.Count > 0)
            {
                var failure = string.Join("\n", plan.Errors.ToArray());
                _activeDiagnostics = new TranslationDiagnostics(ai ? "F12 AI" : "F12 机翻",
                    plan.Targets.SelectMany(target => target.Items), new[] { _aiApiKey, _machineApiKey, _machineAppId });
                _activeDiagnostics.Finish("preflight_failed", failure);
                SetStatus(failure);
                return;
            }
            if (plan.TotalItems == 0) { SetStatus("没有待翻文本，请检查勾选插件、翻译范围和已有译文保护。"); return; }
            if (sampleSize > 0) plan.LimitItems(sampleSize);
            // Freeze settings and credentials before the first await; editing the UI only affects the next job.
            var profile = CurrentAiProfile();
            var endpoint = ai ? _plugin.AiEndpoint.Value : _plugin.MachineEndpoint.Value;
            var key = ai ? _aiApiKey : _machineApiKey;
            var timeout = _plugin.RequestTimeoutSeconds.Value;
            var diagnostics = new TranslationDiagnostics(ai ? "F12 AI" : "F12 机翻",
                plan.Targets.SelectMany(target => target.Items), new[] { key, _machineAppId, _serverAdminKey });
            diagnostics.Write("configuration", new JObject
            {
                ["provider"] = ai ? _plugin.AiProvider.Value : _plugin.MachineProvider.Value,
                ["model"] = ai ? _plugin.AiModel.Value : string.Empty,
                ["batchSize"] = ai ? _plugin.AiBatchSize.Value : _plugin.MachineBatchSize.Value,
                ["maxInputCharacters"] = ai ? _plugin.AiMaxInputCharacters.Value : 0,
                ["retryCount"] = 0,
                ["timeoutSeconds"] = timeout
            });
            var checkpointSize = ai ? Math.Max(1, Math.Min(60, _plugin.AiBatchSize.Value)) :
                Math.Max(1, Math.Min(50, _plugin.MachineBatchSize.Value));
            Func<TranslationBatchTarget, Action<int, int>, CancellationToken, Task<TranslationResult>> translate;
            Func<IList<TranslationWorkItem>, CancellationToken, Task<TranslationResult>> translateTitles = null;
            if (ai)
            {
                var provider = TranslationProviderCatalog.GetAiProvider(_plugin.AiProvider.Value);
                var model = _plugin.AiModel.Value;
                var language = _plugin.TargetLanguage.Value;
                var prompt = _plugin.AiExtraPrompt.Value;
                diagnostics.Write("input", new JObject { ["prompt"] = TranslationSafety.BuildPrompt(language, prompt) });
                var size = _plugin.AiBatchSize.Value;
                var characterLimit = _plugin.AiMaxInputCharacters.Value;
                const int retries = 0;
                var executionOptions = CurrentAiOptions();
                if (_forceAi) TranslationClients.ClearAiRequestCache();
                Action<TranslationActivity> activity = update => { diagnostics.Observe(update); ShowTranslationActivity(update); };
                translateTitles = (titles, token) => TranslationClients.TranslatePluginTitlesAsync(titles, provider,
                    endpoint, model, key, language, prompt, size, characterLimit, retries, timeout, token, activity, executionOptions);
                translate = (target, progress, token) => TranslationClients.TranslateAiAsync(target.Items, provider,
                    endpoint, model, key, language, prompt, size, characterLimit, retries, timeout, progress, token,
                    activity, executionOptions);
            }
            else
            {
                var provider = TranslationProviderCatalog.GetMachineProvider(_plugin.MachineProvider.Value);
                var appId = _machineAppId;
                var region = _plugin.MachineRegion.Value;
                var source = _plugin.MachineSourceLanguage.Value;
                var language = _plugin.MachineTargetLanguage.Value;
                var size = _plugin.MachineBatchSize.Value;
                if (provider.Name == "百度翻译" || provider.Name == "有道翻译" || provider.Name == "LibreTranslate")
                    checkpointSize = 1;
                translate = (target, progress, token) =>
                {
                    var activity = new TranslationActivity { Items = target.Items, Phase = "等待机翻接口返回" };
                    diagnostics.Observe(activity);
                    ShowTranslationActivity(activity);
                    return TranslationClients.TranslateMachineAsync(target.Items, provider,
                        endpoint, key, appId, region, source, language, size, timeout, progress, token);
                };
            }
            BeginJob("开始批量翻译 · " + plan.Targets.Count + " 个插件", plan.TotalItems, paid: ai, localDeadline: ai);
            if (ai)
            {
                _apiTrialItems = sampleSize > 0 ? plan.Targets.SelectMany(target => target.Items).ToArray() : new TranslationWorkItem[0];
                _requestedApiGuideStep = 3;
            }
            else _requestedGuideStep = 3;
            _activeDiagnostics = diagnostics;
            _job = RunBatchAsync(plan, ai ? TranslationLayer.AI : TranslationLayer.Machine, profile, translate,
                _cancellation.Token, checkpointSize, diagnostics,
                ai ? TranslationClients.AiInputBudget(_plugin.AiMaxInputCharacters.Value, _plugin.TargetLanguage.Value, _plugin.AiExtraPrompt.Value) : 0,
                translateTitles);
        }

        private static TranslationScope GetTranslationScope()
        {
            return new TranslationScope
            {
                PluginNames = _plugin.TranslatePluginNames.Value,
                Categories = _plugin.TranslateCategories.Value,
                SettingNames = _plugin.TranslateSettingNames.Value,
                Descriptions = _plugin.TranslateDescriptions.Value,
                Enums = _plugin.TranslateEnums.Value,
                CustomControls = _plugin.TranslateCustomControls.Value
            };
        }

        private static async Task RunBatchAsync(TranslationBatchPlan plan, TranslationLayer layer, string profile,
            Func<TranslationBatchTarget, Action<int, int>, CancellationToken, Task<TranslationResult>> translate,
            CancellationToken token, int checkpointSize, TranslationDiagnostics diagnostics, int checkpointCharacters,
            Func<IList<TranslationWorkItem>, CancellationToken, Task<TranslationResult>> translateTitles = null)
        {
            var lifecycle = _lifecycleGeneration;
            try
            {
                var result = await TranslationBatchRunner.RunAsync(plan, translate, (target, translated) =>
                {
                    lock (JobSync)
                    {
                        token.ThrowIfCancellationRequested();
                        if (_shutdown || lifecycle != _lifecycleGeneration) throw new OperationCanceledException(token);
                        JsoncLocalization.SaveLayer(target.Guid, layer, target.Items, translated.Values, profile, plan.Chinese);
                        _refreshRequested = true;
                    }
                }, (name, done, total) =>
                {
                    if (lifecycle != _lifecycleGeneration) return;
                    SetStatus("批量翻译 · " + name);
                    UpdateProgress(done, total);
                }, token, checkpointSize, diagnostics, checkpointCharacters, translateTitles).ConfigureAwait(false);
                if (lifecycle != _lifecycleGeneration) return;
                SetStatus((result.Cancelled ? "已取消" : result.Failures.Count > 0 ? "部分失败" : "完成") +
                    "：已完成 " + result.CompletedPlugins + " / " + plan.Targets.Count + " 个插件，" + result.SavedItems + " 条。" +
                    (layer == TranslationLayer.AI ? "已完成的译文已保存。" : "机翻译文已保存到 zh-cn/translations/MT。") +
                    (result.Failures.Count > 0 ? "\n" + string.Join("\n", result.Failures.ToArray()) : string.Empty));
                if (result.Failures.Count > 0 && _log != null) _log.LogWarning("Batch translation: " + string.Join("; ", result.Failures.ToArray()));
                _refreshRequested = true;
            }
            catch (Exception ex)
            {
                if (lifecycle != _lifecycleGeneration) return;
                diagnostics.Finish("failed", ex.Message);
                SetStatus("失败：" + ex.Message);
                if (_log != null)
                    _log.LogError("Translation failed: " + ex);
            }
        }

        private static void BeginJob(string status, int total, bool paid = false, bool localDeadline = false)
        {
            if (_cancellation != null) _cancellation.Dispose();
            _cancellation = new CancellationTokenSource();
            _paidJob = paid;
            _serverStopRequested = false;
            if (localDeadline) _cancellation.CancelAfter(TimeSpan.FromMinutes(10));
            lock (JobSync)
            {
                _status = status;
                _progressCompleted = 0;
                _progressTotal = total;
                _progressDetail = string.Empty;
                _progressItems = string.Empty;
                _showProgressItems = false;
                _progressItemsScroll = Vector2.zero;
                _progressStarted = DateTime.UtcNow;
                _activeDiagnostics = null;
            }
        }

        private static void ShowTranslationActivity(TranslationActivity activity)
        {
            var items = activity.Items ?? new List<TranslationWorkItem>();
            var labels = items.Select(item => (item.PluginName ?? item.PluginGuid) + " · " +
                (item.EntryKey ?? item.EnumMember ?? item.Kind) + " · " + (item.Field ?? item.Kind));
            lock (JobSync)
            {
                _progressItems = string.Join("\n", labels.ToArray());
                _progressDetail = activity.Phase + "（本批 " + items.Count + " 条）\n" +
                    string.Join("\n", labels.Take(3).ToArray());
            }
        }

        private static void UpdateProgress(int completed, int total)
        {
            lock (JobSync)
            {
                _progressCompleted = completed;
                _progressTotal = total;
            }
        }

        private static void DrawJobStatus()
        {
            string status;
            int completed;
            int total;
            lock (JobSync)
            {
                status = _status;
                completed = _progressCompleted;
                total = _progressTotal;
            }
            GUILayout.BeginHorizontal();
            // Never pass the full error as a tooltip: the tooltip itself can cover the drawer.
            GUILayout.Label(JobStatusSummary(status), TranslationPanelTheme.SingleLine, GUILayout.MinWidth(0f));
            if (_jobRunningForLayout ? _paidForLayout : OnApiPage) DrawPaidStopButton();
            if (GUILayout.Button(Content(_statusDetailsForLayout ? "收起" : "详情", "任务进度与错误日志"), TranslationPanelTheme.Nav, GUILayout.Width(50f)))
                _showStatusDetails = !_statusDetailsForLayout;
            if (_jobRunningForLayout && GUILayout.Button("取消", TranslationPanelTheme.Nav, GUILayout.Width(52f)))
            {
                if (_serverJobActive)
                {
                    _ = RequestServerCancelAsync();
                    SetStatus("正在请求服务端取消任务…");
                }
                else _cancellation.Cancel();
            }
            GUILayout.EndHorizontal();
            var fraction = total > 0 ? Mathf.Clamp01((float)completed / total) : 0f;
            if (_jobRunningForLayout)
            {
                DrawMeter(fraction);
                GUILayout.Label(total > 0 ? completed + " / " + total + " 条    ·    " +
                    (fraction * 100f).ToString("F0") + "%" : "正在处理请求…", TranslationPanelTheme.Caption);
            }
            if (!_statusDetailsForLayout) return;
            _statusScroll = GUILayout.BeginScrollView(_statusScroll, GUILayout.Height(Mathf.Clamp(_drawerRect.height - 500f, 64f, 120f)));
            GUILayout.Label(JobStatusDetails(status), TranslationPanelTheme.Muted);
            if (_jobRunningForLayout)
            {
                string detail;
                lock (JobSync) detail = _progressDetail;
                GUILayout.Label("已处理 " + (fraction * 100f).ToString("F0") + "% · 用时 " +
                    Math.Max(0, (int)(DateTime.UtcNow - _progressStarted).TotalSeconds) + " 秒", TranslationPanelTheme.Muted);
                if (!string.IsNullOrEmpty(detail)) GUILayout.Label(detail, TranslationPanelTheme.Muted);
                var drawProgressItems = _showProgressItems;
                _showProgressItems = TranslationPanelTheme.Toggle(_showProgressItems, "展开本批全部词条 / 设置");
                if (drawProgressItems)
                {
                    string allItems;
                    lock (JobSync) allItems = _progressItems;
                    _progressItemsScroll = GUILayout.BeginScrollView(_progressItemsScroll, GUILayout.Height(120f));
                    GUILayout.Label(allItems, TranslationPanelTheme.Muted);
                    GUILayout.EndScrollView();
                }
            }
            var diagnostics = _activeDiagnostics;
            if (diagnostics != null)
            {
                GUILayout.Label("AI 请求 " + diagnostics.Requests + " 次 · " + (diagnostics.UsageResponses == 0
                    ? "供应商尚未返回 token 用量" : "已报告输入/输出 token：" + diagnostics.InputTokens + " / " + diagnostics.OutputTokens),
                    TranslationPanelTheme.Muted);
                GUILayout.Label(diagnostics.WriteError ?? "诊断日志：游戏根目录/API翻译日志/ConfigurationManager.zh-cn", TranslationPanelTheme.Muted);
                if (GUILayout.Button("定位本次翻译总览")) RunUiAction(() => FileLocationOpener.Open(diagnostics.ReportPath));
            }
            GUILayout.EndScrollView();
        }

        internal static string JobStatusSummary(string status)
        {
            var text = status ?? string.Empty;
            var end = text.IndexOfAny(new[] { '\r', '\n' });
            if (end >= 0) text = text.Substring(0, Math.Min(end, 100));
            return text.Length <= 100 ? text : text.Substring(0, 100) + "…";
        }

        internal static string JobStatusDetails(string status)
        {
            var text = status ?? string.Empty;
            return text.Length <= 8000 ? text : text.Substring(0, 8000) + "\n…界面详情已截断，完整记录请查看 API翻译日志。";
        }

        private static void ResetApiTab()
        {
            _pendingApiTab = null;
            _apiTabAccepted = false;
            _requestedApiGuideStep = 0;
            _showTrialSource = false;
            _apiTrialItems = Array.Empty<TranslationWorkItem>();
        }

        private static bool CanStartApi()
        {
            if (!_apiTabAccepted) { SetStatus("请先阅读并同意 API 使用声明。"); return false; }
            if (_plugin.AiStopped.Value) { SetStatus("API 翻译已暂停，请先点击恢复 API。"); return false; }
            return true;
        }

        private static Vector2 _noticeScroll;
        private static void DrawPaidNotice(int id)
        {
            DrawDialogHeading("API 自费与免责声明");
            _noticeScroll = GUILayout.BeginScrollView(_noticeScroll, GUILayout.ExpandHeight(true));
            GUILayout.Label(ApiUseNotice.Text, TranslationPanelTheme.Notice, GUILayout.MinWidth(0f));
            GUILayout.EndScrollView();
            GUILayout.BeginVertical(TranslationPanelTheme.Toolbar);
            var seconds = Mathf.Max(0, Mathf.CeilToInt(_paidNoticeUntil - Time.realtimeSinceStartup));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("取消", TranslationPanelTheme.SecondaryAction)) { ResetApiTab(); RequestGuiRefresh(); }
            GUI.enabled = seconds == 0 && _pendingApiTab.HasValue;
            if (GUILayout.Button(seconds > 0 ? "同意（" + seconds + " 秒）" : "同意并进入", TranslationPanelTheme.Primary))
            {
                _requestedTab = _pendingApiTab.Value;
                _pendingApiTab = null;
                _apiTabAccepted = true;
                if (!_apiNotice.Remember()) SetStatus("已同意。本机未能保存记录，重启后需要再次确认。");
                RequestGuiRefresh();
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            if (GUILayout.Button("紧急停止 API", TranslationPanelTheme.DangerAction)) TogglePaidStop();
            GUILayout.EndVertical();
        }

        private static void DrawPaidStopButton()
        {
            var canResume = _plugin.AiStopped.Value && !(_paidJob && IsJobRunning());
            var emergency = _jobRunningForLayout && _paidForLayout;
            var label = canResume ? "恢复 API" : emergency ? "紧急停止 API" : "暂停 API";
            if (GUILayout.Button(Content(label, canResume ? "允许发起新的 API 请求" : "停止后续 API 请求，已发送的请求仍可能计费"),
                emergency ? TranslationPanelTheme.DangerAction : TranslationPanelTheme.Nav, GUILayout.ExpandWidth(false))) TogglePaidStop();
        }

        private static void TogglePaidStop()
        {
            if (_plugin.AiStopped.Value && !(_paidJob && IsJobRunning()) && !_pendingApiTab.HasValue)
            {
                _plugin.AiStopped.Value = false;
                SetStatus("已恢复 API 翻译，可以发起新任务。");
                return;
            }
            _plugin.AiStopped.Value = true;
            if (_pendingApiTab.HasValue) ResetApiTab();
            if (_paidJob && IsJobRunning())
            {
                if (_serverJobActive) _ = RequestServerCancelAsync();
                else _cancellation?.Cancel();
            }
            else if (!IsJobRunning() && ServerWorkbenchClient.RecoverableJobId() is string recoverId && ServerWorkbenchClient.CanUseWorkbench)
            {
                BeginJob("正在停止上次服务端任务", 0, paid: true);
                _serverJobActive = true;
                _serverStopRequested = true;
                _job = RunServerJobAsync(null, "ai", false, recoverId);
            }
            SetStatus("已暂停新的 API 翻译请求。已经送达供应商的请求可能计费。");
            RequestGuiRefresh();
        }

        private static async Task RequestServerCancelAsync()
        {
            _serverStopRequested = true;
            if (!ServerWorkbenchClient.HasJobId || Interlocked.CompareExchange(ref _serverCancelSending, 1, 0) != 0) return;
            var lifecycle = _lifecycleGeneration;
            try { await ServerWorkbenchClient.CancelJobAsync().ConfigureAwait(false); }
            catch (Exception ex) { if (lifecycle == _lifecycleGeneration) SetStatus("取消未确认，继续查询服务端状态，可再次按停止：" + ex.Message); }
            finally { Interlocked.Exchange(ref _serverCancelSending, 0); }
        }

        private static void SaveManual(TranslationWorkItem item, IList<TranslationWorkItem> items)
        {
            try
            {
                if (_manualDraftItem != null && !_manualDraftItem.SameRevision(item))
                    throw new InvalidOperationException("原文或语境已变化，请保留草稿并重新核对。");
                var formatted = TranslationSafety.PreserveOuterFormatting(item.Source, _manualValue);
                JsoncLocalization.SaveLayer(item.PluginGuid, TranslationLayer.Manual, new[] { item },
                    new Dictionary<string, string> { [item.Id] = formatted });
                _manualValue = formatted;
                SetStatus(string.IsNullOrWhiteSpace(_manualValue)
                    ? "已清除工作台人工覆盖；旧版 JSONC 译文仍会保留。"
                    : "已保存当前人工精翻译文。");
                _manualOriginalValue = _manualValue;
                RequestManagerRefresh();
                if (_plugin.ManualAutoAdvance.Value && !string.IsNullOrWhiteSpace(_manualValue))
                    MoveEditor(items, 1);
            }
            catch (Exception ex)
            {
                SetStatus("保存失败：" + ex.Message);
                if (_log != null)
                    _log.LogError("Failed to save manual translation: " + ex);
            }
        }

        private static void MoveEditor(IList<TranslationWorkItem> items, int offset)
        {
            if (items.Count == 0) return;
            var target = items[(_editorIndex + offset + items.Count) % items.Count];
            QueuePluginPicker(() => GuardEditorNavigation(() => ApplyEditorItem(target),
                () => _editorItems.Any(item => item.Id == target.Id && item.PluginGuid == target.PluginGuid)));
        }

        private static void SelectEditorItem(IList<TranslationWorkItem> items, TranslationWorkItem target)
        {
            QueuePluginPicker(() => GuardEditorNavigation(() => ApplyEditorItem(target),
                () => _editorItems.Any(item => item.Id == target.Id && item.PluginGuid == target.PluginGuid)));
        }

        private static void ResetEditor()
        {
            _editorIndex = 0;
            _manualLoaded = false;
            _manualPreviewScroll = Vector2.zero;
        }

        internal static string PrepareRichTextPreview(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            // TextMeshPro commonly writes <size=16px>; IMGUI expects <size=16>.
            return System.Text.RegularExpressions.Regex.Replace(value,
                @"(?i)<size\s*=\s*([0-9]+(?:\.[0-9]+)?)px\s*>", "<size=$1>");
        }

        private static string FormatCooldown(int seconds)
        {
            if (seconds <= 0) return "无限制";
            if (seconds % 60 == 0) return seconds / 60 + " 分钟";
            return seconds + " 秒";
        }

        private static bool IsJobRunning()
        {
            return _job != null && !_job.IsCompleted;
        }

        private static void SetStatus(string value)
        {
            lock (JobSync)
                _status = value;
        }

        private static void DrawNotice(string text, bool capture)
        {
            var oldColor = GUI.color;
            if (capture)
                GUI.color = new Color(1f, 0.9f, 0.58f, 1f);
            GUILayout.Label(text, TranslationPanelTheme.Notice);
            GUI.color = oldColor;
        }

        internal static void WebTranslationsSaved()
        {
            _manualLoaded = false;
            _nextChangeCheck = _nextBatchCheck = 0f;
            RequestManagerRefresh();
        }

        private static void RefreshManagerIfRequested()
        {
            if (!_refreshRequested || _manager == null)
                return;
            _refreshRequested = false;
            if (BetterBepInExCompatibility.TryRefresh()) return;
            var build = _manager.GetType().GetMethod("BuildSettingList", BindingFlags.Instance | BindingFlags.Public);
            if (build != null)
                build.Invoke(_manager, null);
        }

        private static Rect GetManagerRect(object manager)
        {
            var property = manager.GetType().GetProperty("SettingWindowRect", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            return property != null ? (Rect)property.GetValue(manager, null) : new Rect(100f, 100f, 650f, 600f);
        }

        // Capture context ----------------------------------------------------

        private static bool _editorDisabledManager, _managerEnabledBeforeEditor;
        internal static void BeginManagerContent()
        {
            _insideManagerContent = true;
            if (GlossaryEditorWindow.IsVisible || _pickerVisible || _paidNoticeForLayout)
            { _managerEnabledBeforeEditor = GUI.enabled; _editorDisabledManager = true; GUI.enabled = false; }
        }

        internal static void EndManagerContent()
        {
            if (_editorDisabledManager) { GUI.enabled = _managerEnabledBeforeEditor; _editorDisabledManager = false; }
            _insideManagerContent = false;
            _currentPluginGuid = null;
            _currentSetting = null;
            _insideCustomControl = false;
        }

        internal static void BeginPlugin(object pluginData)
        {
            _currentPluginGuid = ReadPluginGuid(pluginData);
        }

        internal static void BeginBetterMenuPlugin(string guid)
        {
            _currentPluginGuid = guid;
        }

        internal static void EndPlugin()
        {
            _currentPluginGuid = null;
            _currentSetting = null;
            _insideSettingValue = false;
            _insideCustomControl = false;
        }

        internal static void BeginSetting(SettingEntryBase setting)
        {
            _currentSetting = setting;
        }

        internal static void EndSetting()
        {
            _currentSetting = null;
            _insideSettingValue = false;
            _insideCustomControl = false;
        }

        internal static void BeginSettingValue(SettingEntryBase setting)
        {
            _currentSetting = setting;
            _insideSettingValue = setting != null;
            _insideCustomControl = setting != null && (setting.CustomDrawer != null || setting.CustomHotkeyDrawer != null);
        }

        internal static void EndSettingValue()
        {
            _insideSettingValue = false;
            _insideCustomControl = false;
        }

        internal static bool ShouldInterceptCustomButton
        {
            get { return _insideManagerContent && _insideCustomControl && _currentSetting != null && _captureActive; }
        }

        internal static string LocalizeCustomButton(string originalText)
        {
            if (!_insideManagerContent || !_insideCustomControl || _currentSetting == null)
                return originalText;
            return JsoncLocalization.GetCustomControlDisplay(_currentSetting, originalText);
        }

        internal static SettingEntryBase CurrentSetting => _currentSetting;

        internal static string LocalizeSettingChoice(object value)
        {
            var originalText = value != null ? value.ToString() : null;
            if (!_insideManagerContent || !_insideSettingValue || _currentSetting == null || string.IsNullOrWhiteSpace(originalText))
                return originalText;
            return JsoncLocalization.GetCustomControlDisplay(_currentSetting, originalText);
        }

        internal static bool CanLocalizeCustomControl
        {
            get { return _insideManagerContent && _insideCustomControl && _currentSetting != null; }
        }

        internal static void CaptureCustomButton(string originalText)
        {
            if (!ShouldInterceptCustomButton)
                return;
            SelectCapturedItem(JsoncLocalization.RegisterCustomControl(_currentSetting, originalText, true), "已抓取自定义控件：" + originalText);
        }

        internal static void CaptureCustomLabel(string originalText, Rect rect)
        {
            if (!ShouldInterceptCustomButton)
                return;
            var item = JsoncLocalization.RegisterCustomControl(_currentSetting, originalText, true);
            DrawCaptureHighlight(item, rect);
            if (WasLeftClicked(rect)) SelectCapturedItem(item, "已抓取自定义文本：" + originalText);
        }

        internal static void HighlightCustomControl(string originalText, Rect rect)
        {
            if (ShouldInterceptCustomButton && Event.current.type == EventType.Repaint)
                DrawCaptureHighlight(JsoncLocalization.RegisterCustomControl(_currentSetting, originalText, true), rect);
        }

        internal static bool CapturePluginHeader(bool clicked, Rect rect)
        {
            if (!_captureActive || string.IsNullOrWhiteSpace(_currentPluginGuid))
                return clicked;
            var item = JsoncLocalization.GetPluginWorkItem(_currentPluginGuid);
            DrawCaptureHighlight(item, rect);
            if (clicked && !_drawerOwnsPointer) SelectCapturedItem(item, "已抓取插件名称。");
            return false;
        }

        internal static void CaptureCategory(string displayedText, Rect rect)
        {
            if (!_captureActive || string.IsNullOrWhiteSpace(_currentPluginGuid))
                return;
            var item = JsoncLocalization.FindCategoryWorkItem(_currentPluginGuid, displayedText);
            DrawCaptureHighlight(item, rect);
            if (WasLeftClicked(rect)) SelectCapturedItem(item, "已抓取配置分类。");
        }

        internal static void CaptureSettingName(SettingEntryBase setting, Rect rect)
        {
            if (!_captureActive || setting == null || setting.HideSettingName)
                return;
            var item = JsoncLocalization.GetSettingWorkItem(setting, "DispName");
            DrawCaptureHighlight(item, rect);
            if (WasLeftClicked(rect)) SelectCapturedItem(item, "已抓取配置项；可切换名称、分类和说明。");
        }

        internal static void CaptureBetterMenuCategory(SettingEntryBase setting, Rect rect)
        {
            var item = JsoncLocalization.GetSettingWorkItem(setting, "Category");
            DrawCaptureHighlight(item, rect);
            if (WasLeftClicked(rect)) SelectCapturedItem(item, "已抓取配置分类。");
        }

        private static void DrawCaptureHighlight(TranslationWorkItem item, Rect rect)
        {
            if (item == null || !_captureActive || Event.current.type != EventType.Repaint || rect.width <= 0 || rect.height <= 0) return;
            var selected = _capturedItem != null && _capturedItem.PluginGuid == item.PluginGuid && _capturedItem.Id == item.Id;
            var hover = IsCapturePointerOver(rect);
            if (!hover && !selected) return;
            var previous = GUI.color;
            var previousEnabled = GUI.enabled;
            try
            {
                GUI.enabled = true;
                var color = TranslationPanelTheme.CaptureColor;
                color.a = selected ? 0.18f : 0.1f;
                GUI.color = color;
                GUI.DrawTexture(rect, Texture2D.whiteTexture);
                color.a = 1f;
                GUI.color = color;
                // Immediate-mode drawing shares the control's clip and coordinates, including scroll offsets.
                var thickness = Mathf.Min(selected ? 3f : 2f, rect.width / 2f, rect.height / 2f);
                GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, thickness), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(rect.x, rect.y, thickness, rect.height), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), Texture2D.whiteTexture);
            }
            finally { GUI.color = previous; GUI.enabled = previousEnabled; }
        }

        private static void SelectCapturedItem(TranslationWorkItem item, string status)
        {
            if (HasUnsavedManualDraft)
            {
                QueuePluginPicker(() => GuardEditorNavigation(() => ApplyCapturedItem(item, status),
                    () => item != null && _snapshots.Any(snapshot => snapshot.Guid == item.PluginGuid &&
                        snapshot.CreateWorkItems().Any(candidate => candidate.Id == item.Id))));
                return;
            }
            ApplyCapturedItem(item, status);
        }

        private static void ApplyCapturedItem(TranslationWorkItem item, string status)
        {
            if (item == null)
            {
                SetStatus("此文本无法收集：可能无法识别所属设置，或已达到自定义文本的长度/数量上限。");
                return;
            }
            // Apply selection on Layout; manager capture happens after the drawer has drawn.
            _pendingCapture = item;
            _capturedItem = item;
            _domain = WorkbenchDomain.F12Settings;
            _pendingDomain = null;
            _captureActive = false;
            OpenTab(0);
            SetStatus(status + " 已打开对应的人工精翻编辑项。");
            if (Event.current != null && Event.current.isMouse) Event.current.Use();
        }

        private static bool WasLeftClicked(Rect rect)
        {
            var current = Event.current;
            return current != null && current.type == EventType.MouseDown && current.button == 0 && IsCapturePointerOver(rect);
        }

        private static bool IsCapturePointerOver(Rect rect)
        {
            if (_drawerOwnsPointer || Event.current == null || !rect.Contains(Event.current.mousePosition)) return false;
            // A row scrolled behind the header must not be selectable through the clipped area.
            return VisibleGuiClip == null || ((Rect)VisibleGuiClip.GetValue(null, null)).Contains(Event.current.mousePosition);
        }

        private static string ReadPluginGuid(object pluginData)
        {
            if (pluginData == null)
                return null;
            var field = pluginData.GetType().GetField("Info", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            var info = field != null ? field.GetValue(pluginData) as BepInPlugin : null;
            return info != null ? info.GUID : null;
        }
    }
}
