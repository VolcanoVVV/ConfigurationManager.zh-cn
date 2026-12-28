using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TranslationFoundation;

namespace SimpleTranslatorCS;

// Local keys live inside a particular quest or dialogue element. Never publish them through Global or live deltas.
internal sealed class ScopedLocales
{
    internal const string FileName = "translations/scoped/ch.json";
    internal sealed record Saved(string Source, string Original, string Translation, string Mode, bool Keep, string SavedAt);
    internal sealed record Slot(string Domain, string Field, string Key, Func<string> Source, Func<string> Target,
        Func<bool> Fallback, Action<string> Apply);
    private readonly Dictionary<string, Slot> _slots = new(StringComparer.Ordinal);
    private readonly HashSet<string> _questKeys = new(StringComparer.Ordinal);
    internal bool HasQuestKey(string key) => _questKeys.Contains(key);
    private readonly HashSet<string> _ambiguous = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _applied = new(StringComparer.Ordinal);
    private Dictionary<string, Saved> _records = new(StringComparer.Ordinal);
    private string _path = "";
    private string? _disk;
    internal bool RestartRequired { get; private set; }
    internal int Conflicts => _ambiguous.Count;
    internal int Count => _slots.Count;
    internal IEnumerable<KeyValuePair<string, Slot>> Slots => _slots;
    internal IEnumerable<KeyValuePair<string, Saved>> Records => _records;
    internal bool Contains(string id) => _slots.ContainsKey(id);
    internal Slot? Lookup(string id) => _slots.GetValueOrDefault(id);
    internal Saved? Record(string id) => _records.GetValueOrDefault(id);

    internal void Add<T>(string domain, string owner, Func<Dictionary<string, Dictionary<T, string>>?> read,
        Action<Dictionary<string, Dictionary<T, string>>> replace) where T : notnull
    {
        var table = read();
        if (string.IsNullOrWhiteSpace(owner) || table == null) return;
        var keys = new HashSet<T>();
        foreach (var language in new[] { "en", "ru" })
            if (table.TryGetValue(language, out var source) && source != null) keys.UnionWith(source.Keys);
        foreach (var key in keys)
        {
            var name = key.ToString();
            if (string.IsNullOrEmpty(name)) continue;
            var id = "@" + domain + "/" + Convert.ToHexString(SHA256.HashData(
                Encoding.UTF8.GetBytes(owner.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + owner + name))).ToLowerInvariant();
            if (_ambiguous.Contains(id)) continue;
            string Read(string language) => read()?.GetValueOrDefault(language)?.GetValueOrDefault(key) ?? "";
            string Original() { var text = Read("en"); return string.IsNullOrWhiteSpace(text) ? Read("ru") : text; }
            if (string.IsNullOrWhiteSpace(Original())) continue;
            void Apply(string value)
            {
                var current = read()!;
                var copy = new Dictionary<string, Dictionary<T, string>>(current, current.Comparer);
                var target = current.GetValueOrDefault("ch");
                copy["ch"] = target == null ? new() : new(target, target.Comparer);
                copy["ch"][key] = value;
                replace(copy);
            }
            var field = name.Contains(' ') ? name[(name.LastIndexOf(' ') + 1)..] : "text";
            if (domain == "quest") _questKeys.Add(name);
            if (!_slots.TryAdd(id, new(domain, field, name, Original, () => Read("ch"),
                () => string.IsNullOrWhiteSpace(Read("en")), Apply)))
            {
                _slots.Remove(id);
                _ambiguous.Add(id);
            }
        }
    }

    internal void Load(string modPath, IReadOnlyDictionary<string, string> ch, IReadOnlyDictionary<string, string> en)
    {
        _path = Path.Combine(modPath, FileName);
        _disk = ReadDisk();
        if (_disk == null) return;
        var data = JsonSerializer.Deserialize<Dictionary<string, Saved>>(_disk) ?? throw new InvalidDataException();
        foreach (var (id, row) in data)
        {
            if (row == null || row.Mode is not ("manual" or "ai" or "machine") ||
                row.Original == null || string.IsNullOrEmpty(row.Source) || string.IsNullOrWhiteSpace(row.Translation))
                throw new InvalidDataException("局部译文记录不完整。");
        }
        _records = data;
        foreach (var (id, row) in data)
        {
            if (!_slots.TryGetValue(id, out var slot) || slot.Source() != row.Source ||
                slot.Target() != row.Original || !Missing(row.Source, row.Original)) continue;
            var decision = TextEligibility.Decide(row.Source, slot.Field);
            if (decision.Action == TextAction.Exclude || decision.Action == TextAction.Preserve ||
                row.Mode != "manual" && (RequiresReview(slot, row.Source, ch) || !decision.Allows(row.Mode == "ai") ||
                !TextEligibility.PreservesChinese(row.Source, row.Translation))) continue;
            string validated;
            try { validated = ServerTranslationValidation.Validate(row.Source, row.Translation, row.Keep); }
            catch (InvalidOperationException) { continue; }
            var value = row.Keep ? row.Source : ItemPlaceholders.Resolve(validated, ch, en);
            slot.Apply(value);
            _applied[id] = value;
        }
    }

    internal static bool RequiresReview(Slot slot, string source, IReadOnlyDictionary<string, string> global) =>
        slot.Fallback() || (slot.Domain == "quest" && global.TryGetValue(slot.Key, out var text) &&
                            !string.IsNullOrWhiteSpace(text) && text.Trim() != source.Trim());

    internal static bool Missing(string source, string current) =>
        string.IsNullOrWhiteSpace(current) || current.Trim() == source.Trim();
    internal string Original(string id, Slot slot)
    {
        var current = slot.Target();
        return _applied.TryGetValue(id, out var applied) && current == applied ? _records[id].Original : current;
    }
    internal bool Pending(string id, string source, string original) =>
        Missing(source, original) && (!_records.TryGetValue(id, out var record) || record.Source != source ||
            record.Original != original || (!_applied.ContainsKey(id) && !_pending.Contains(id)));

    private readonly HashSet<string> _pending = new(StringComparer.Ordinal);
    private string? ReadDisk()
    {
        foreach (var path in new[] { Path.GetDirectoryName(Path.GetDirectoryName(_path))!, Path.GetDirectoryName(_path)!, _path })
            if ((Directory.Exists(path) || File.Exists(path)) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("局部译文目录不支持链接。");
        if (!File.Exists(_path)) return null;
        if (new FileInfo(_path).Length > 32 * 1024 * 1024) throw new InvalidDataException("局部译文文件过大。");
        return File.ReadAllText(_path);
    }

    // Participate in the same durable batch as ordinary locale and tracking files.
    internal Action Stage(Dictionary<string, string> files, string mode,
        Dictionary<string, (string Source, string Translation, bool KeepOriginal)> updates)
    {
        if (_disk != ReadDisk()) throw new IOException("局部译文已在外部修改，请重启服务端后核对。");
        var next = new Dictionary<string, Saved>(_records, StringComparer.Ordinal);
        foreach (var (id, entry) in updates)
        {
            var slot = _slots[id];
            var original = Original(id, slot);
            if (slot.Source() != entry.Source || !Missing(entry.Source, original))
                throw new InvalidOperationException("局部原文或已有中文发生变化。");
            next[id] = new(entry.Source, original, entry.Translation, mode, entry.KeepOriginal, DateTimeOffset.UtcNow.ToString("O"));
        }
        var json = JsonSerializer.Serialize(next, new JsonSerializerOptions { WriteIndented = true });
        if (Encoding.UTF8.GetByteCount(json) > 32 * 1024 * 1024) throw new InvalidDataException("局部译文超出容量。");
        files.Add(_path, json);
        return () =>
        {
            _records = next;
            _disk = json;
            _pending.UnionWith(updates.Keys);
            RestartRequired = true;
        };
    }
}
