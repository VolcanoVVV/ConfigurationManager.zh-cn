using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SimpleTranslatorCS;

internal sealed record SourceFileEvidence(long Length, long ModifiedUtcTicks, Dictionary<string, SourceEvidence> Hits);

// Cache only candidate IDs and scores, never third-party JSON, translations or absolute paths.
internal sealed record SourceIndexCache(int Version, string CandidateHash, Dictionary<string, SourceFileEvidence> Files)
{
    private const int Schema = 1;
    private const int MaxCacheBytes = 32 * 1024 * 1024;
    internal const int MaxCachedIds = 300_000;
    internal const int MaxCachedFiles = 50_000;

    internal static string PathFor(string modPath) => Path.Combine(modPath, "cache", "workbench", "source-index.json");

    internal static SourceIndexCache Create(HashSet<string> candidates)
    {
        // IDs have a fixed length. The set changes when database entities are added/removed.
        var bytes = Encoding.ASCII.GetBytes(string.Concat(candidates.Order(StringComparer.OrdinalIgnoreCase)).ToUpperInvariant());
        return new(Schema, Convert.ToHexString(SHA256.HashData(bytes)), new(StringComparer.Ordinal));
    }

    internal SourceIndexCache? Load(string path, HashSet<string> candidates, Action<string> warn)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var stream = File.OpenRead(path);
            if (stream.Length > MaxCacheBytes) throw new InvalidDataException();
            var cache = JsonSerializer.Deserialize<SourceIndexCache>(stream);
            if (cache == null || cache.Version != Schema || cache.CandidateHash != CandidateHash) return null;
            if (cache.Files == null || cache.Files.Count > MaxCachedFiles) throw new InvalidDataException();
            int remaining = MaxCachedIds;
            foreach (var file in cache.Files.Values)
            {
                if (file?.Hits == null || (remaining -= file.Hits.Count) < 0 ||
                    file.Hits.Any(hit => !candidates.Contains(hit.Key) || hit.Value.Score is < 1 or > 3 ||
                        hit.Value.Count is < 1 or > int.MaxValue))
                    throw new InvalidDataException();
            }
            return cache;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            warn("来源缓存读取失败，将重新扫描。");
            return null;
        }
    }

    internal void Save(string path, Action<string> warn, CancellationToken cancellation)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            cancellation.ThrowIfCancellationRequested();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, this);
                if (stream.Length > MaxCacheBytes) throw new InvalidDataException();
            }
            cancellation.ThrowIfCancellationRequested();
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            warn("来源缓存写入失败，本次索引仍可使用。");
        }
        finally
        {
            try { File.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
