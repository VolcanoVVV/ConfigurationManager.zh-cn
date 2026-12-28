using System;
using UnityEngine;

namespace ConfigurationManagerZhCn
{
    internal static partial class TranslationPanel
    {
        // Appearance is a view over the current task. Do not change tab, consent or draft state.
        private static bool _appearanceOpen, _appearanceForLayout, _customOpen, _customForLayout;
        private static Vector2 _appearanceScroll, _sampleScroll;
        private static float _pageStarted, _pageProgress;
        private static int _lastPage = -1;
        private static readonly int[] ThemeOrder = { 0, 3, 4, 5, 1, 2 };

        private static void ToggleAppearance()
        {
            _compactToolsOpen = false;
            _appearanceOpen = !_appearanceOpen;
            if (_appearanceOpen)
            {
                _expanded = true;
                _captureActive = false;
                _appearanceScroll = Vector2.zero;
                _scaleDraft = _plugin.Appearance.GuiScale.Value;
                _showAiKey = _showMachineKey = _showServerApiKey = _showServerAdminKey = false;
            }
            WorkbenchGui.FocusControl(null);
        }

        private static void DrawAppearanceShortcut()
        {
            if (GUILayout.Button(Content("外观", "调整配色、界面缩放与动画，再返回当前任务"),
                _appearanceOpen ? TranslationPanelTheme.Selected : TranslationPanelTheme.Skin.button, GUILayout.Width(54f)))
            { ToggleAppearance(); RequestGuiRefresh(); }
        }

        private static void SyncPageMotion(float now, bool animate)
        {
            _customForLayout = _customOpen;
            var page = !_drawerVisible ? -1 : _appearanceForLayout ? 0 : _startForLayout ? 1 :
                2 + (int)_domain * 1000 + _selectedTab * 100 + _guideStep * 10 + _apiGuideStep;
            if (_lastPage != page)
            {
                _pageStarted = now;
                _lastPage = page;
            }
            _pageProgress = animate ? TranslationDrawerLayout.Ease((now - _pageStarted) / .18f) : 1f;
        }

        private static void DrawMeter(float ratio)
        {
            var rect = GUILayoutUtility.GetRect(1f, 4f, GUILayout.ExpandWidth(true));
            if (Event.current.type != EventType.Repaint) return;
            var old = GUI.color;
            var color = TranslationPanelTheme.PickerOutlineColor;
            GUI.color = new Color(color.r, color.g, color.b, .18f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            rect.width *= Mathf.Clamp01(ratio);
            GUI.color = color;
            if (rect.width > 0f) GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }

        private static void DrawThemePresets(WorkbenchAppearance appearance)
        {
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(Content("主题配色", "点击即保存，自定义颜色可在下方编辑。"), TranslationPanelTheme.Section);
            for (var row = 0; row < 2; row++)
            {
                GUILayout.BeginHorizontal();
                for (var i = row * 3; i < row * 3 + 3; i++)
                {
                    var name = WorkbenchAppearance.Presets[ThemeOrder[i]];
                    if (GUILayout.Button(name, appearance.Preset.Value == name ?
                        TranslationPanelTheme.Selected : TranslationPanelTheme.Nav, GUILayout.MinWidth(0f)))
                    {
                        appearance.Preset.Value = name;
                        _colorDraft = null;
                        _expandedColor = -1;
                        _customOpen = name == WorkbenchAppearance.Presets[2];
                        RequestGuiRefresh();
                    }
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndVertical();
        }

        private static void DrawAppearanceSample()
        {
            var width = _drawerRect.width - MainWidth - 48f;
            GUILayout.BeginVertical(GUILayout.Width(width), GUILayout.ExpandHeight(true));
            _sampleScroll = GUILayout.BeginScrollView(_sampleScroll, false, false, GUILayout.ExpandHeight(true));
            GUILayout.BeginVertical(GUILayout.Width(width - 22f));
            GUILayout.BeginVertical(TranslationPanelTheme.Banner);
            GUILayout.Label(Content("界面预览", "示例仅展示已应用的颜色，点击顶部返回可继续之前的操作。"), TranslationPanelTheme.Title);
            GUILayout.Label(_plugin.Appearance.Preset.Value, TranslationPanelTheme.ConnectionStatus);
            GUILayout.EndVertical();
            DrawPreviewCard("任务与目标", "Find the missing notebook.");
            GUILayout.Label("找到丢失的笔记本。", TranslationPanelTheme.Inset);
            GUILayout.Label("主要操作", TranslationPanelTheme.Primary);
            GUILayout.Label("次要说明与提示", TranslationPanelTheme.Notice);
            GUILayout.EndVertical();
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
        }
    }
}
