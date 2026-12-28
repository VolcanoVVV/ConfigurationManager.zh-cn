using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using Newtonsoft.Json;
using UnityEngine;

namespace SimpleTranslator.ClientProbe
{
    // Diagnostic only: no Harmony patch, HTTP, file translation writes or startup mutation.
    [BepInPlugin("com.simpletranslator.clientprobe", "SimpleTranslator Client Probe", "0.1.0")]
    public sealed class Probe : BaseUnityPlugin
    {
        private ConfigEntry<KeyboardShortcut> _toggle;
        private bool _visible;
        private Rect _rect = new Rect(30, 30, 620, 370);
        private string _status = "Open the main menu, then Scan visible labels.";
        private string _key = "";
        private List<string> _keys = new List<string>();
        private int _selected;
        private Binding _binding;
        private UndoEntry _undo;

        private void Awake()
        {
            _toggle = Config.Bind("Probe", "Toggle", new KeyboardShortcut(KeyCode.F8, KeyCode.LeftControl), "Toggle the diagnostic panel in the main menu.");
            Logger.LogInfo("SP-001 client probe loaded; Ctrl+F8. No locale was modified.");
            RunDtoCheck();
        }

        private void Update()
        {
            if (_toggle.Value.IsDown()) _visible = !_visible;
            if (_undo != null && (_binding == null || !_binding.IsMainMenu() || !_binding.IsSameLocale(_undo.Locale)))
                Guard(() => Restore());
        }

        private void OnGUI()
        {
            if (_visible) _rect = GUI.Window(GetInstanceID(), _rect, Draw, "SimpleTranslator / SP-001 (diagnostic only)");
        }

        private void Draw(int id)
        {
            GUILayout.Label("Ctrl+F8: show/hide. Main menu only. One reversible marker at a time.");
            if (GUILayout.Button("1. Scan visible LocalizedText labels")) Guard(Scan);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Previous") && _keys.Count > 0) Select(-1);
            if (GUILayout.Button("Next") && _keys.Count > 0) Select(1);
            GUILayout.Label(_keys.Count == 0 ? "No candidates" : (_selected + 1) + " / " + _keys.Count);
            GUILayout.EndHorizontal();
            GUILayout.Label("Locale key (you may enter another existing key):");
            _key = GUILayout.TextField(_key, 512);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("2. Apply [ST-PROBE] marker")) Guard(Apply);
            if (GUILayout.Button("3. Restore original value")) Guard(() => Restore());
            GUILayout.EndHorizontal();
            GUILayout.Label(_undo == null ? "No active marker." : "Active marker: " + _undo.Key);
            GUILayout.Label(_status);
            GUILayout.Label("Readback/event success is NOT proof that all game screens refreshed.");
            GUI.DragWindow(new Rect(0, 0, _rect.width, 22));
        }

        private void Select(int offset)
        {
            _selected = (_selected + offset + _keys.Count) % _keys.Count;
            _key = _keys[_selected];
        }

        private void Scan()
        {
            if (_undo != null) throw new InvalidOperationException("Restore the active marker before scanning again.");
            _binding = Binding.Create();
            if (!_binding.IsMainMenu()) throw new InvalidOperationException("Requires an active EFT.UI.MenuScreen and no GameWorld.");
            var locale = _binding.GetLocale();
            _keys = _binding.VisibleKeys().Where(locale.ContainsKey).Distinct().OrderBy(k => k, StringComparer.Ordinal).ToList();
            _selected = 0;
            if (_keys.Count > 0) _key = _keys[0];
            SetStatus("BOUND " + _binding.Description + "; candidates=" + _keys.Count + "; culture=" + _binding.Culture);
        }

        private void Apply()
        {
            if (_undo != null) throw new InvalidOperationException("Restore the active marker first.");
            if (_binding == null || !_binding.IsMainMenu()) throw new InvalidOperationException("Scan from the main menu first.");
            var locale = _binding.GetLocale();
            string original;
            if (!locale.TryGetValue(_key, out original)) throw new InvalidOperationException("Key is absent in the current locale. Select an existing key.");
            var marker = "[ST-PROBE] " + original;
            _undo = new UndoEntry { Locale = locale, Key = _key, Original = original, Written = marker };
            try
            {
                // Uses the game's public merge path. No new keys, so restoration has no deletion ambiguity.
                _binding.Merge(new Dictionary<string, string> { [_key] = marker });
                if (locale[_key] != marker) throw new InvalidOperationException("Locale readback differs from marker.");
                _binding.Notify();
                SetStatus("READBACK PASS; locale event invoked. Check the visible game label for [ST-PROBE]. key=" + _key);
            }
            catch
            {
                Restore();
                throw;
            }
        }

        private void Restore()
        {
            var undo = _undo;
            if (undo == null) return;
            string current;
            // Keep a later third-party edit instead of restoring an obsolete original over it.
            if (undo.Locale.TryGetValue(undo.Key, out current) && current == undo.Written)
            {
                undo.Locale[undo.Key] = undo.Original;
                _undo = null;
                if (_binding != null && _binding.IsSameLocale(undo.Locale)) _binding.Notify();
                SetStatus("RESTORED original value: " + undo.Key);
            }
            else
            {
                _undo = null;
                SetStatus("RESTORE SKIPPED: another writer changed this key; its value was preserved.");
            }
        }

        private void OnDestroy() { Guard(() => Restore()); }
        private void Guard(Action action)
        {
            try { action(); }
            catch (Exception ex) { SetStatus("ERROR: " + ex.GetBaseException().Message); Logger.LogError(ex); }
        }
        private void SetStatus(string message) { _status = message; Logger.LogInfo(message); }

        private void RunDtoCheck()
        {
            Guard(() =>
            {
                var sample = new ProbeDto
                {
                    SchemaVersion = 1, Domain = "global", Key = "sample Name",
                    Text = "中文 \"引号\"\n${aaaaaaaaaaaaaaaaaaaaaaaa|short} <b>物品</b>",
                    Revision = "9223372036854775808", Values = new Dictionary<string, string> { ["Name"] = "甲", ["name"] = "乙" }
                };
                var decoded = JsonConvert.DeserializeObject<ProbeDto>(JsonConvert.SerializeObject(sample));
                if (decoded == null || decoded.SchemaVersion != sample.SchemaVersion || decoded.Domain != sample.Domain ||
                    decoded.Key != sample.Key || decoded.Text != sample.Text || decoded.Revision != sample.Revision ||
                    decoded.Values.Count != 2 || decoded.Values["Name"] != "甲" || decoded.Values["name"] != "乙")
                    throw new InvalidOperationException("SP-003 DTO roundtrip failed.");
                Logger.LogInfo("SP-003 DTO PASS on loaded runtime; CLR=" + Environment.Version + "; JSON=" + typeof(JsonConvert).Assembly.FullName);
            });
        }

        private sealed class UndoEntry
        {
            public IDictionary<string, string> Locale;
            public string Key, Original, Written;
        }

        // Deliberately POCO/string revisions. This is a compatibility sample, not a published API contract.
        public sealed class ProbeDto
        {
            public int SchemaVersion { get; set; }
            public string Domain { get; set; }
            public string Key { get; set; }
            public string Text { get; set; }
            public string Revision { get; set; }
            public Dictionary<string, string> Values { get; set; }
        }

        private sealed class Binding
        {
            private const BindingFlags AllInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            private object _manager, _event;
            private PropertyInfo _culture;
            private FieldInfo _locales;
            private MethodInfo _merge, _notify;
            private Type _labels, _world, _menu;
            public string Description { get; private set; }
            public string Culture { get { return (string)_culture.GetValue(_manager, null); } }

            public static Binding Create()
            {
                var asm = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "Assembly-CSharp");
                var modern = asm.GetType("EFT.LocalizationManager");
                var type = modern ?? asm.GetType("LocaleManagerClass", true);
                var manager = type.GetField(modern != null ? "_instance" : "LocaleManagerClass_1", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
                if (manager == null) throw new InvalidOperationException("Locale singleton has not initialized yet.");
                var result = new Binding
                {
                    _manager = manager,
                    _culture = type.GetProperty(modern != null ? "Culture" : "String_0", AllInstance),
                    _locales = type.GetField(modern != null ? "_locales" : "Dictionary_4", AllInstance),
                    _merge = type.GetMethod("UpdateLocales", new[] { typeof(string), typeof(Dictionary<string, string>) }),
                    _labels = asm.GetType("EFT.UI.LocalizedText", true),
                    _world = asm.GetType("EFT.GameWorld", true),
                    _menu = asm.GetType("EFT.UI.MenuScreen", true),
                    Description = type.FullName + "; MVID=" + asm.ManifestModule.ModuleVersionId
                };
                result._event = type.GetField(modern != null ? "_onLocaleUpdatedEvent" : "BindableEvent_0", AllInstance).GetValue(manager);
                result._notify = result._event.GetType().GetMethod("Invoke", Type.EmptyTypes);
                if (result._culture == null || result._locales == null || result._merge == null || result._notify == null)
                    throw new NotSupportedException("Unknown locale API shape. Probe is disabled.");
                result.GetLocale();
                return result;
            }

            public IDictionary<string, string> GetLocale()
            {
                var locales = (IDictionary)_locales.GetValue(_manager);
                var culture = Culture;
                if (string.IsNullOrEmpty(culture) || !locales.Contains(culture)) throw new InvalidOperationException("Current locale is not loaded.");
                return (IDictionary<string, string>)locales[culture];
            }
            public bool IsSameLocale(IDictionary<string, string> locale)
            {
                try { return ReferenceEquals(GetLocale(), locale); } catch { return false; }
            }
            public bool IsMainMenu()
            {
                return UnityEngine.Object.FindObjectOfType(_world) == null &&
                    UnityEngine.Object.FindObjectsOfType(_menu).OfType<Behaviour>().Any(x => x.isActiveAndEnabled);
            }
            public IEnumerable<string> VisibleKeys()
            {
                var prop = _labels.GetProperty("LocalizationKey", AllInstance);
                return UnityEngine.Object.FindObjectsOfType(_labels).OfType<Behaviour>()
                    .Where(x => x.isActiveAndEnabled).Select(x => (string)prop.GetValue(x, null)).Where(x => !string.IsNullOrEmpty(x));
            }
            public void Merge(Dictionary<string, string> values) { _merge.Invoke(_manager, new object[] { Culture, values }); }
            public void Notify() { _notify.Invoke(_event, null); }
        }
    }
}
