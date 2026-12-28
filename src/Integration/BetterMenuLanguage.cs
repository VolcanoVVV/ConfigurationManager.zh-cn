using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;

namespace ConfigurationManagerZhCn
{
    // BetterBepInEx 2.x owns formatting, plural selection and padding. Supply its in-memory
    // language file only for Auto with no add-on. Never persist a change to its language setting.
    internal sealed class BetterMenuLanguage
    {
        private readonly FieldInfo _current;
        private readonly MethodInfo _use;
        private readonly object _chinese;
        private readonly Action<string> _warn;
        private bool _failed;

        private BetterMenuLanguage(FieldInfo current, MethodInfo use, object chinese, Action<string> warn)
        {
            _current = current;
            _use = use;
            _chinese = chinese;
            _warn = warn;
        }

        internal static BetterMenuLanguage Connect(object plugin, Action<string> warn)
        {
            try
            {
                var type = plugin.GetType();
                var language = type.GetField("Language", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                    ?.GetValue(plugin) as ConfigEntry<string>;
                if (language == null) throw new MissingFieldException(type.FullName, "Language");
                return Create(type.Assembly, language.Value, UiLocalization.BetterMenuLanguageLines(), warn);
            }
            catch (Exception ex)
            {
                warn("Using original menu language. " + ex.Message);
                return null;
            }
        }

        internal static BetterMenuLanguage Create(Assembly assembly, string selection, IEnumerable<string> lines, Action<string> warn)
        {
            if (selection != "Auto") return null;
            var lang = assembly.GetType("BetterBepInEx.Core.MenuLang", true);
            var file = assembly.GetType("BetterBepInEx.Core.MenuLangFile", true);
            var current = lang.GetField("_file", BindingFlags.Static | BindingFlags.NonPublic);
            if (current?.FieldType != file) throw new MissingFieldException(lang.FullName, "_file");
            if (current.GetValue(null) != null) return null;
            var use = lang.GetMethod("Use", new[] { file });
            var parse = file.GetMethod("Parse", new[] { typeof(IEnumerable<string>) });
            if (use?.IsStatic != true || parse?.IsStatic != true || parse.ReturnType != file)
                throw new MissingMethodException("MenuLang.Use / MenuLangFile.Parse");
            return new BetterMenuLanguage(current, use, parse.Invoke(null, new object[] { lines }), warn);
        }

        internal void Apply(LocalizationDisplayMode mode)
        {
            if (_failed) return;
            try
            {
                var current = _current.GetValue(null);
                if (current != null && !ReferenceEquals(current, _chinese)) return;
                var target = mode == LocalizationDisplayMode.English ? null : _chinese;
                if (!ReferenceEquals(target, current)) _use.Invoke(null, new[] { target });
            }
            catch (Exception ex)
            {
                _failed = true;
                _warn("Could not update the menu language. " + ex.Message);
            }
        }

        internal void Restore() => Apply(LocalizationDisplayMode.English);
    }
}
