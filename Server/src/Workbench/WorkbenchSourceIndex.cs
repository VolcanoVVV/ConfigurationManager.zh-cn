using System.Diagnostics;
using System.Text.Json;

namespace SimpleTranslatorCS;

internal sealed record SourceIndexProgress(int TotalFiles = 0, int ProcessedFiles = 0, int CachedFiles = 0, int SkippedFiles = 0);

internal sealed class WorkbenchSourceIndex
{
    public const string BaseGroup = "base-game";
    internal static readonly WorkbenchSourceIndex Empty = new(new(StringComparer.OrdinalIgnoreCase));
    private static readonly HashSet<string> Ignored = new(StringComparer.OrdinalIgnoreCase)
        { ".git", "node_modules", "cache", "logs" };
    private readonly Dictionary<string, string> _owners;

    private WorkbenchSourceIndex(Dictionary<string, string> owners) => _owners = owners;
    public string GroupFor(string localeKey) => _owners.GetValueOrDefault(ExtractId(localeKey), BaseGroup);

    internal static DirectoryInfo? ModsRoot(string modPath)
    {
        if (string.IsNullOrWhiteSpace(modPath)) return null;
        var parent = Directory.GetParent(Path.TrimEndingDirectorySeparator(modPath));
        return parent?.Name.Equals("mods", StringComparison.OrdinalIgnoreCase) == true ? parent : null;
    }

    internal static WorkbenchSourceIndex Build(string modPath, IEnumerable<string> candidateKeys,
        IReadOnlyCollection<string> excluded, Action<SourceIndexProgress> progress, Action<string> warn,
        CancellationToken cancellation, bool rebuild = false, SourceScanLimits? limits = null)
    {
        var root = ModsRoot(modPath);
        if (root == null) return Empty;
        var candidates = new HashSet<string>(candidateKeys.Select(ExtractId)
            .Where(id => id.Length == 24 && id.All(Uri.IsHexDigit)), StringComparer.OrdinalIgnoreCase);
        if (candidates.Count == 0) return Empty;
        limits ??= new();
        var ignored = new HashSet<string>(excluded, StringComparer.OrdinalIgnoreCase)
            { Path.GetFileName(Path.TrimEndingDirectorySeparator(modPath)) };
        var stats = new SourceIndexProgress();
        // Bound diagnostics even if a mod ships thousands of invalid fragments.
        int warnings = 0;
        void FileWarning(string message)
        {
            if (++warnings <= 20) warn(message);
        }
        var files = new List<(string Group, FileInfo File)>();
        foreach (var mod in root.EnumerateDirectories().OrderBy(dir => dir.Name, StringComparer.OrdinalIgnoreCase))
        {
            cancellation.ThrowIfCancellationRequested();
            if (ignored.Contains(mod.Name) || Ignored.Contains(mod.Name) || mod.Attributes.HasFlag(FileAttributes.ReparsePoint))
                continue;
            CollectFiles(mod);
        }

        stats = stats with { TotalFiles = files.Count };
        progress(stats);
        var cachePath = SourceIndexCache.PathFor(modPath);
        var next = SourceIndexCache.Create(candidates);
        var previous = rebuild ? null : next.Load(cachePath, candidates, warn);
        var winners = new Dictionary<string, (string Group, SourceEvidence Hit)>(StringComparer.OrdinalIgnoreCase);
        int remaining = SourceIndexCache.MaxCachedIds;
        foreach (var group in files.GroupBy(item => item.Group))
        {
            var combined = new Dictionary<string, SourceEvidence>(StringComparer.OrdinalIgnoreCase);
            foreach (var (_, file) in group)
            {
                cancellation.ThrowIfCancellationRequested();
                var relative = Path.GetRelativePath(root.FullName, file.FullName).Replace('\\', '/');
                var clock = Stopwatch.StartNew();
                try
                {
                    var length = file.Length;
                    var modified = file.LastWriteTimeUtc.Ticks;
                    if (length > limits.MaxBytes) throw new InvalidDataException("文件大小超限");
                    SourceFileEvidence evidence;
                    if (previous != null && previous.Files.TryGetValue(relative, out var cached) &&
                        cached.Length == length && cached.ModifiedUtcTicks == modified)
                    {
                        evidence = cached;
                        stats = stats with { CachedFiles = stats.CachedFiles + 1 };
                    }
                    else
                    {
                        using var stream = file.OpenRead();
                        var hits = SourceJsonScanner.Read(stream, candidates, limits, cancellation);
                        file.Refresh();
                        if (!file.Exists || file.Length != length || file.LastWriteTimeUtc.Ticks != modified)
                            throw new IOException();
                        evidence = new(length, modified, hits);
                    }
                    if (next.Files.Count < SourceIndexCache.MaxCachedFiles && evidence.Hits.Count <= remaining)
                    {
                        next.Files[relative] = evidence;
                        remaining -= evidence.Hits.Count;
                    }
                    foreach (var (id, hit) in evidence.Hits)
                        combined[id] = combined.GetValueOrDefault(id).Merge(hit);
                    if (clock.ElapsedMilliseconds >= 250)
                        FileWarning($"慢文件 {Display(relative)}，{length} 字节，耗时 {clock.ElapsedMilliseconds} ms。");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException
                    or InvalidDataException or TimeoutException or InvalidOperationException)
                {
                    var reason = ex switch
                    {
                        InvalidDataException => ex.Message,
                        TimeoutException => "超出单文件时间预算",
                        JsonException or InvalidOperationException => "JSON 格式或编码无效",
                        _ => "无法读取或文件已变化"
                    };
                    stats = stats with { SkippedFiles = stats.SkippedFiles + 1 };
                    FileWarning($"跳过 {Display(relative)}，{reason}，耗时 {clock.ElapsedMilliseconds} ms。");
                }
                stats = stats with { ProcessedFiles = stats.ProcessedFiles + 1 };
                progress(stats);
            }

            // Groups are visited in stable name order, so ties keep the first group.
            foreach (var (id, hit) in combined)
                if (!winners.TryGetValue(id, out var winner) || hit.Score > winner.Hit.Score ||
                    hit.Score == winner.Hit.Score && hit.Count > winner.Hit.Count)
                    winners[id] = (group.Key, hit);
        }

        if (warnings > 20) warn($"本次扫描另有 {warnings - 20} 条文件警告未逐一显示。");
        if (previous?.Files.Count != next.Files.Count || stats.CachedFiles != next.Files.Count)
            next.Save(cachePath, warn, cancellation);
        return new(winners.ToDictionary(pair => pair.Key, pair => pair.Value.Group, StringComparer.OrdinalIgnoreCase));

        void CollectFiles(DirectoryInfo mod)
        {
            var pending = new Stack<DirectoryInfo>();
            pending.Push(mod);
            while (pending.TryPop(out var directory))
            {
                cancellation.ThrowIfCancellationRequested();
                try
                {
                    foreach (var entry in directory.EnumerateFileSystemInfos())
                    {
                        cancellation.ThrowIfCancellationRequested();
                        if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                        if (entry is DirectoryInfo child && !Ignored.Contains(entry.Name)) pending.Push(child);
                        if (entry is FileInfo file && (file.Extension.Equals(".json", StringComparison.OrdinalIgnoreCase)
                            || file.Extension.Equals(".jsonc", StringComparison.OrdinalIgnoreCase)))
                            files.Add((mod.Name, file));
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    FileWarning($"跳过无法枚举的目录 {Display(Path.GetRelativePath(root.FullName, directory.FullName))}。");
                }
            }
        }
    }

    private static string Display(string name) => new(name.Where(c => !char.IsControl(c)).Take(200).ToArray());

    private static string ExtractId(string key)
    {
        var split = key.IndexOf(' ');
        return split > 0 ? key[..split] : key;
    }
}
