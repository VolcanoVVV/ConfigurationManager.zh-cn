using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace ConfigurationManagerZhCn
{
    internal enum OfflineMode { Off, Dictionary, LocalModel }

    // Display-only fallback for collected F12 labels. Never feed game locale entries,
    // credentials, config values, plugin IDs or authored translations to this worker.
    internal static class OfflineLabels
    {
        private static readonly Dictionary<string, string> Terms = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["General"] = "通用", ["General Settings"] = "通用设置", ["Settings"] = "设置",
            ["Main Settings"] = "主要设置", ["Advanced"] = "高级", ["Advanced Settings"] = "高级设置",
            ["Basic Settings"] = "基础设置", ["Options"] = "选项", ["Controls"] = "控制",
            ["Keyboard Shortcuts"] = "快捷键", ["Keybinds"] = "按键绑定", ["Hotkeys"] = "快捷键",
            ["Keybind"] = "按键绑定", ["Shortcut"] = "快捷键", ["Hotkey"] = "快捷键",
            ["Enable"] = "启用", ["Enabled"] = "已启用", ["Disabled"] = "已禁用",
            ["Enable Mod"] = "启用模组", ["Enable Plugin"] = "启用插件", ["Mod Enabled"] = "启用模组",
            ["Enable or disable this mod."] = "启用或禁用此模组。", ["Debug"] = "调试",
            ["Debug Mode"] = "调试模式", ["Debug Logging"] = "调试日志", ["Logging"] = "日志记录",
            ["Log Level"] = "日志级别", ["Performance"] = "性能", ["Compatibility"] = "兼容性",
            ["Server Settings"] = "服务端设置", ["Client Settings"] = "客户端设置",
            ["Display"] = "显示", ["Display Settings"] = "显示设置", ["Appearance"] = "外观",
            ["Interface"] = "界面", ["User Interface"] = "用户界面", ["UI Scale"] = "界面缩放",
            ["Font"] = "字体", ["Font Size"] = "字号", ["Text Size"] = "文字大小",
            ["Text Color"] = "文字颜色", ["Icon Size"] = "图标大小", ["Icon Color"] = "图标颜色",
            ["Opacity"] = "不透明度", ["Background Color"] = "背景颜色", ["Background Opacity"] = "背景不透明度",
            ["Color"] = "颜色", ["Colors"] = "颜色", ["Scale"] = "缩放", ["Size"] = "大小",
            ["Width"] = "宽度", ["Height"] = "高度", ["Position"] = "位置", ["Offset"] = "偏移",
            ["Horizontal Offset"] = "水平偏移", ["Vertical Offset"] = "垂直偏移",
            ["Notifications"] = "通知", ["Tooltips"] = "提示信息", ["Icons"] = "图标",
            ["Graphics"] = "画面", ["Camera"] = "镜头", ["Field of View"] = "视野范围",
            ["Brightness"] = "亮度", ["Contrast"] = "对比度", ["Saturation"] = "饱和度",
            ["Audio"] = "音频", ["Sound"] = "声音", ["Volume"] = "音量", ["Sound Effects"] = "音效",
            ["Distance"] = "距离", ["Range"] = "范围", ["Speed"] = "速度", ["Duration"] = "持续时间",
            ["Delay"] = "延迟", ["Cooldown"] = "冷却时间", ["Update Interval"] = "更新间隔",
            ["Health"] = "生命值", ["Stamina"] = "耐力", ["Damage"] = "伤害", ["Weight"] = "重量",
            ["Inventory"] = "物品栏", ["Weapons"] = "武器", ["Ammo"] = "弹药", ["Recoil"] = "后坐力",
            ["Crosshair"] = "准星", ["Grenades"] = "手雷", ["Armor"] = "护甲", ["Loot"] = "战利品",
            ["Players"] = "玩家", ["Teammates"] = "队友", ["Bots"] = "人机", ["Traders"] = "商人",
            ["Quests"] = "任务", ["Hideout"] = "藏身处", ["Flea Market"] = "跳蚤市场",
            ["Reset to Defaults"] = "恢复默认设置", ["Language"] = "语言"
        };
        private static readonly Dictionary<string, string> Prefixes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Enable"] = "启用", ["Disable"] = "禁用", ["Show"] = "显示", ["Hide"] = "隐藏",
            ["Max"] = "最大", ["Maximum"] = "最大", ["Min"] = "最小", ["Minimum"] = "最小"
        };
        private static readonly Regex Section = new Regex(@"^(\d{1,3}[.)] +)(.+)$");
        private static readonly Regex Boundary = new Regex(@"(?<=[a-z])(?=[A-Z])");
        private static readonly Regex Plain = new Regex(@"^[A-Za-z][A-Za-z ,.'?!\-]{2,199}$");
        private static readonly Regex Han = new Regex(@"[\u3400-\u9fff]");
        private static readonly object Sync = new object();
        private const int Limit = 2048;
        private static readonly Dictionary<string, string> Cache = new Dictionary<string, string>(StringComparer.Ordinal);
        private static readonly Queue<string> Pending = new Queue<string>();
        private static CancellationTokenSource _session;
        private static int _port;
        private static bool _running, _unavailable, _dirty;
        private static int _translated;
        private static DateTime _nextRefresh;
        private static volatile OfflineMode _mode;

        internal static string Lookup(string source)
        {
            if (string.IsNullOrWhiteSpace(source) || source.Length > 120) return null;
            var text = source.Trim();
            var section = Section.Match(text);
            var label = Boundary.Replace(section.Success ? section.Groups[2].Value : text, " ");
            if (!Terms.TryGetValue(label, out var result))
            {
                var space = label.IndexOf(' ');
                if (space < 1 || !Prefixes.TryGetValue(label.Substring(0, space), out var prefix) ||
                    !Terms.TryGetValue(label.Substring(space + 1), out var noun)) return null;
                result = prefix + noun;
            }
            return section.Groups[1].Value + result;
        }

        internal static void Configure(OfflineMode mode, int port = 5000)
        {
            CancellationTokenSource previous;
            lock (Sync)
            {
                previous = _session;
                _port = port;
                _session = mode == OfflineMode.LocalModel ? new CancellationTokenSource() : null;
                _mode = mode;
                Pending.Clear();
                Cache.Clear();
                _translated = 0;
                _unavailable = _running = _dirty = false;
                _nextRefresh = DateTime.MinValue;
            }
            previous?.Cancel();
            previous?.Dispose();
        }

        internal static string Resolve(string source, bool collect)
        {
            if (_mode == OfflineMode.Off || string.IsNullOrWhiteSpace(source)) return null;
            var known = Lookup(source);
            if (known != null || _mode != OfflineMode.LocalModel || source.Length > 200) return known;
            var text = source.Trim();
            if (!Plain.IsMatch(text)) return null;
            lock (Sync)
            {
                if (Cache.TryGetValue(text, out var value)) return value;
                if (!collect || _session == null || _unavailable || Cache.Count >= Limit) return null;
                Cache.Add(text, null);
                Pending.Enqueue(text);
                if (!_running)
                {
                    _running = true;
                    var token = _session.Token;
                    var port = _port;
                    _ = Task.Run(() => ProcessAsync(token, port));
                }
                return null;
            }
        }

        private static async Task ProcessAsync(CancellationToken token, int port)
        {
            try
            {
                using (var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false, UseCookies = false })
                    { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 16384 })
                {
                    while (true)
                    {
                        string text;
                        lock (Sync)
                        {
                            if (_session == null || _session.Token != token || token.IsCancellationRequested) return;
                            if (Pending.Count == 0) { _running = false; return; }
                            text = Pending.Dequeue();
                        }
                        var body = new JObject { ["q"] = text, ["source"] = "en", ["target"] = "zh", ["format"] = "text" };
                        using (var content = new StringContent(body.ToString(), Encoding.UTF8, "application/json"))
                        using (var response = await client.PostAsync("http://127.0.0.1:" + port + "/translate", content, token).ConfigureAwait(false))
                        {
                            response.EnsureSuccessStatusCode();
                            var json = JObject.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
                            var result = Validate(text, (string)json["translatedText"]);
                            lock (Sync)
                            {
                                if (_session == null || _session.Token != token || token.IsCancellationRequested) return;
                                if (result == null) continue;
                                Cache[text] = result;
                                _translated++;
                                _dirty = true;
                            }
                        }
                    }
                }
            }
            catch (Exception)
            {
                lock (Sync)
                {
                    if (_session == null || _session.Token != token || token.IsCancellationRequested) return;
                    _unavailable = true;
                    _running = false;
                    Pending.Clear();
                }
            }
        }

        internal static string Validate(string text, string translated)
        {
            if (string.IsNullOrWhiteSpace(translated) || translated.Length > 240 || !Han.IsMatch(translated) ||
                translated.IndexOfAny(new[] { '<', '>', '\r', '\n', '\0' }) >= 0) return null;
            try { return TranslationSafety.Validate(translated, TranslationWorkItem.ForSetting("local", "label", "DispName", text, "")); }
            catch (TranslationValidationException) { return null; }
        }

        internal static bool Unavailable { get { lock (Sync) return _unavailable; } }

        internal static string Status
        {
            get
            {
                lock (Sync) return _unavailable ? "模型不可用 · 使用词库" :
                    (_running ? "本机补译中" : "本机补译") + " · " + _translated + " 条" + (Cache.Count >= Limit ? " · 已达上限" : "");
            }
        }

        internal static void Tick()
        {
            if (_mode != OfflineMode.LocalModel) return;
            lock (Sync)
            {
                if (!_dirty || DateTime.UtcNow < _nextRefresh) return;
                _dirty = false;
                _nextRefresh = DateTime.UtcNow.AddSeconds(3);
            }
            TranslationPanel.RequestManagerRefresh();
        }
    }
}
