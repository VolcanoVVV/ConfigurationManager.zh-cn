using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace TranslationFoundation
{
    internal static class TranslationTextRules
    {
        private const string BeforeIdentifier = @"(?<![A-Za-z0-9_])";
        private const string AfterIdentifier = @"(?![A-Za-z0-9_])";
        private const string Modifier = @"(?:Ctrl|Control|Alt|Shift)";
        private const string KeyName = @"(?:(?:Left|Right|左|右)\s*)?" + Modifier +
            @"|Esc(?:ape)?|Tab|F(?:[1-9]|1[0-5])|Mouse[0-6]";
        internal const string ChordKey = KeyName +
            @"|Insert|Delete|Home|End|PageUp|PageDown|(?:Left|Right|Up|Down)Arrow|Space|Enter|Return|Backspace|[A-Za-z0-9]";
        private const RegexOptions MatchOptions = RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase;
        private const string StructuredToken = @"\$?\{[^{}\r\n]+\}|%(?:\d+\$)?[-+0 #]*\d*(?:\.\d+)?[sdifouxXeEgGc](?![A-Za-z])|(?<=\d)%|</?[A-Za-z][^>\r\n]*>|https?://[^\s<>""']+|[A-Za-z]:\\[^\s<>""']+|\\[nrt\\]";
        // Bind signs and common unit aliases to the number, not just to the batch's token set.
        private const string Quantity = @"(?<number>(?:(?<![A-Za-z0-9])[+\-−])?\d+(?:[.,]\d+)*)(?:[ \t]*(?<unit>milliseconds?|ms|毫秒|seconds?|secs?|s|秒|minutes?|mins?|分钟|hours?|hrs?|h|小时|kilometers?|km|公里|千米|meters?|m|米|centimeters?|cm|厘米|millimeters?|mm|毫米|kg|千克|公斤|hz|赫兹|fps|帧每秒|px|像素|x|×|倍)(?![A-Za-z]))?";
        private const string RelativeFile = @"(?<![A-Za-z0-9_.\\/])(?:[\\/])?(?:[A-Za-z0-9_.-]+[\\/])+[A-Za-z0-9_-]+(?:\.[A-Za-z0-9_-]+)+";
        private const string GameWord = BeforeIdentifier + @"(?:PMC|Scav|SPT|BepInEx)" + AfterIdentifier;
        private static readonly Regex GameWords = new Regex(GameWord, MatchOptions);
        internal static bool ContainsGameWord(string text) => GameWords.IsMatch(text);
        private static readonly Regex ProtectedTokens = Protected(false);
        private static readonly Regex GameTokens = Protected(true);
        private static Regex Protected(bool game)
        {
            return new Regex(StructuredToken + "|" + RelativeFile + "|" +
                BeforeIdentifier + (game ? @"(?<identifier>PMC|Scav|SPT|BepInEx)" :
                    @"(?<identifier>SPT|BepInEx|HBAO|ACES|ACESS|SMAA|Shift-JIS|UTF-(?:8|16|32))") + AfterIdentifier +
                "|" + BeforeIdentifier + @"(?<key>F(?:[1-9]|1[0-5])|Mouse[0-6])" + AfterIdentifier + "|" + Quantity, MatchOptions);
        }

        private static string Unit(string value)
        {
            switch (value.ToLowerInvariant())
            {
                case "ms": case "millisecond": case "milliseconds": return "毫秒";
                case "s": case "sec": case "secs": case "second": case "seconds": return "秒";
                case "min": case "mins": case "minute": case "minutes": return "分钟";
                case "h": case "hr": case "hrs": case "hour": case "hours": return "小时";
                case "km": case "kilometer": case "kilometers": case "千米": return "公里";
                case "m": case "meter": case "meters": return "米";
                case "cm": case "centimeter": case "centimeters": return "厘米";
                case "mm": case "millimeter": case "millimeters": return "毫米";
                case "kg": case "公斤": return "千克";
                case "hz": return "赫兹";
                case "px": return "像素";
                case "fps": return "帧每秒";
                case "x": case "×": return "倍";
                default: return value;
            }
        }

        internal static string RestoreEdges(string source, string result)
        {
            if (string.IsNullOrWhiteSpace(source)) return result.Trim();
            return source.Substring(0, source.Length - source.TrimStart().Length) + result.Trim() +
                source.Substring(source.TrimEnd().Length);
        }

        private static readonly Regex SingleKey = new Regex(BeforeIdentifier + "[A-Z]" + AfterIdentifier, RegexOptions.Compiled);
        private static readonly Regex ShortcutWords = new Regex(BeforeIdentifier + "(?:" + KeyName + ")" + AfterIdentifier, MatchOptions);
        private static readonly Regex KeyChords = new Regex(BeforeIdentifier +
            @"(?:(?<key>Alt)\s*-\s*(?<key>Tab)|(?<key>" + ChordKey + @")(?:\s*[+＋]\s*(?<key>" + ChordKey +
            @")(?![A-Za-z0-9_]))+)" + AfterIdentifier, MatchOptions);
        private static readonly Regex KeySide = new Regex(@"^(?<side>Left|Right|左|右)\s*(?<key>" + Modifier + ")$", MatchOptions);
        private static readonly Regex ShortcutPrefix = new Regex(
            BeforeIdentifier + @"(?:press(?:ed|ing)?|hold(?:ing)?|hit(?:ting)?|tap(?:ping)?|release|bind)\s+(?:the\s+)?$|(?:按住|按下|按|松开|用)\s*$", MatchOptions);
        private static readonly Regex LetterPrefix = new Regex(
            BeforeIdentifier + @"(?:press(?:ed|ing)?|hold(?:ing)?|hit(?:ting)?|tap(?:ping)?|release|bind)\s+(?:the\s+)?$|(?:按住|按下|按|松开)\s*$", MatchOptions);
        private static readonly Regex ShortcutSuffix = new Regex(
            @"^\s*(?:-?\s*(?:click(?:s|ing|ed)?|scroll(?:s|ing|ed)?|drag(?:s|ging|ged)?)" + AfterIdentifier +
            @"|(?:key(?:s|bind)?|on the keyboard)" + AfterIdentifier +
            @"|is\s+(?:(?:not\s+)?(?:down|pressed|held)|released)" + AfterIdentifier +
            @"|键|单击|点击|滚动|拖动|切出|切换)", MatchOptions);
        internal static readonly Regex RichTextTags = new Regex(@"</?[A-Za-z][^>\r\n]*>", RegexOptions.Compiled);

        internal static IEnumerable<string> Tokens(string text, bool game, bool keyEnum = false)
        {
            var fixedTokens = (game ? GameTokens : ProtectedTokens).Matches(text).Cast<Match>().ToArray();
            foreach (var token in fixedTokens)
                yield return token.Groups["key"].Success ? "shortcut:" + NormalizeKey(token.Value) :
                    token.Groups["identifier"].Success ? token.Value.ToUpperInvariant() :
                    token.Groups["number"].Success ? token.Groups["number"].Value.Replace('−','-') + Unit(token.Groups["unit"].Value) : token.Value;

            var chords = KeyChords.Matches(text).Cast<Match>()
                .Where(match => !fixedTokens.Any(token => Covers(token, match.Index) && !token.Groups["key"].Success))
                .Where(match => ShortcutWords.IsMatch(match.Value)).ToArray();
            foreach (var chord in chords)
            {
                var keys = chord.Groups["key"].Captures.Cast<Capture>()
                    .Select(key => NormalizeKey(key.Value)).OrderBy(key => key, StringComparer.Ordinal);
                yield return "shortcut:" + string.Join("+", keys);
            }
            foreach (var key in ShortcutWords.Matches(text).Cast<Match>().Concat(SingleKey.Matches(text).Cast<Match>()))
            {
                if (fixedTokens.Any(token => Covers(token, key.Index)) || chords.Any(chord => Covers(chord, key.Index)))
                    continue;
                var name = NormalizeKey(key.Value);
                var prefix = key.Value.Length == 1 ? LetterPrefix : ShortcutPrefix;
                if (keyEnum || key.Value.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) ||
                    key.Value.Equals("Esc", StringComparison.OrdinalIgnoreCase) ||
                    prefix.IsMatch(text.Substring(Math.Max(0, key.Index - 48), Math.Min(48, key.Index))) ||
                    ShortcutSuffix.IsMatch(text.Substring(key.Index + key.Length, Math.Min(48, text.Length - key.Index - key.Length))))
                    yield return "shortcut:" + name;
            }
        }

        private static bool Covers(Capture token, int index) => token.Index <= index && index < token.Index + token.Length;

        private static string NormalizeKey(string value)
        {
            var side = KeySide.Match(value);
            if (side.Success)
            {
                var direction = side.Groups["side"].Value.ToLowerInvariant();
                return (direction == "left" || direction == "左" ? "left-" : "right-") + NormalizeKey(side.Groups["key"].Value);
            }
            switch (value.ToLowerInvariant())
            {
                case "control": return "ctrl";
                case "escape": return "esc";
                default: return value.ToLowerInvariant();
            }
        }

    }
}
