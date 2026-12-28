using System.Buffers;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace SimpleTranslatorCS;

// Only occurrences of the strongest kind count towards a tie. A reference list cannot
// turn into a definition by moving "_id" onto the same line or by repeating an ID.
internal readonly record struct SourceEvidence(int Score, long Count)
{
    internal SourceEvidence Merge(SourceEvidence other) => Score == other.Score
        ? new(Score, Count + other.Count) : Score > other.Score ? this : other;
}

internal sealed record SourceScanLimits(long MaxBytes = 128L * 1024 * 1024,
    int MaxBuffer = 4 * 1024 * 1024, int Milliseconds = 5000);

internal static class SourceJsonScanner
{
    // Each file owns its evidence until the final token is accepted. Never merge
    // partial results from a truncated, malformed or timed-out document.
    internal static Dictionary<string, SourceEvidence> Read(Stream stream, HashSet<string> candidates,
        SourceScanLimits limits, CancellationToken cancellation)
    {
        var hits = new Dictionary<string, SourceEvidence>(StringComparer.OrdinalIgnoreCase);
        var state = new JsonReaderState(new JsonReaderOptions
        {
            AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip, MaxDepth = 128
        });
        var clock = Stopwatch.StartNew();
        var capacity = Math.Min(64 * 1024, limits.MaxBuffer);
        var buffer = ArrayPool<byte>.Shared.Rent(capacity);
        long total = 0;
        Span<char> scratch = stackalloc char[256];
        int filled = 0, tokens = 0;
        bool first = true, idProperty = false;
        try
        {
            while (true)
            {
                CheckBudget();
                var read = stream.Read(buffer, filled, capacity - filled);
                total += read;
                if (total > limits.MaxBytes) throw new InvalidDataException("文件大小超限");
                filled += read;
                if (first)
                {
                    if (filled < 3 && read != 0) continue;
                    first = false;
                    if (buffer.AsSpan(0, filled).StartsWith(Encoding.UTF8.Preamble))
                    {
                        filled -= 3;
                        buffer.AsSpan(3, filled).CopyTo(buffer);
                    }
                }

                var reader = new Utf8JsonReader(buffer.AsSpan(0, filled), read == 0, state);
                while (reader.Read())
                {
                    if ((++tokens & 1023) == 0) CheckBudget();
                    bool property = reader.TokenType == JsonTokenType.PropertyName;
                    var length = reader.ValueSpan.Length;
                    if ((property || reader.TokenType == JsonTokenType.String) && length >= 24)
                    {
                        // Decode escaped strings, but allocate no string per ordinary item ID.
                        ReadOnlySpan<char> value = length <= scratch.Length
                            ? scratch[..reader.CopyString(scratch)] : reader.GetString().AsSpan();
                        Collect(value, property ? 2 : idProperty ? 3 : 1, candidates, hits);
                    }
                    // The longest escaped spelling of "_id" occupies 18 bytes.
                    idProperty = property && length <= 18 && (length is 2 or 3 || reader.ValueIsEscaped)
                        && IsIdProperty(scratch[..reader.CopyString(scratch)]);
                }
                CheckBudget();
                if (read == 0) return hits;

                state = reader.CurrentState;
                int used = (int)reader.BytesConsumed;
                filled -= used;
                if (filled == capacity)
                {
                    if (capacity >= limits.MaxBuffer) throw new InvalidDataException("单个 JSON 标记过长");
                    capacity = Math.Min(capacity * 2, limits.MaxBuffer);
                    var larger = ArrayPool<byte>.Shared.Rent(capacity);
                    buffer.AsSpan(0, filled).CopyTo(larger);
                    ArrayPool<byte>.Shared.Return(buffer);
                    buffer = larger;
                }
                else if (used != 0 && filled != 0)
                    buffer.AsSpan(used, filled).CopyTo(buffer);
            }
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }

        void CheckBudget()
        {
            cancellation.ThrowIfCancellationRequested();
            if (clock.ElapsedMilliseconds >= limits.Milliseconds) throw new TimeoutException();
        }
    }

    private static bool IsIdProperty(ReadOnlySpan<char> name) =>
        name.Equals("id", StringComparison.OrdinalIgnoreCase) || name.Equals("_id", StringComparison.OrdinalIgnoreCase);

    private static void Collect(ReadOnlySpan<char> text, int exactScore, HashSet<string> candidates,
        Dictionary<string, SourceEvidence> hits)
    {
        var lookup = candidates.GetAlternateLookup<ReadOnlySpan<char>>();
        // Embedded IDs (including locale keys) count only as references.
        for (int i = 0; i < text.Length;)
        {
            if (!Uri.IsHexDigit(text[i])) { i++; continue; }
            int start = i++;
            while (i < text.Length && Uri.IsHexDigit(text[i])) i++;
            if (i - start != 24 || !lookup.TryGetValue(text[start..i], out var id)) continue;
            var hit = new SourceEvidence(text.Length == 24 ? exactScore : 1, 1);
            hits[id] = hits.GetValueOrDefault(id).Merge(hit);
        }
    }
}
