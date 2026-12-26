using System.Buffers;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace PersonalTradingJournal.Application.PeriodReviews.Coaching;

/// <summary>
/// The local source list can be much larger than the ChatGPT projection. Only this list is
/// packed, after calculating all memberships. The provider never receives this storage format.
/// </summary>
public static class PeriodSnapshotSources
{
    private const string Codec = "brotli-base64.v1";
    public const int MaximumExpandedBytes = 32 * 1024 * 1024;
    public const int MaximumStoredBytes = 8 * 1024 * 1024;

    internal static object Pack(byte[] bytes, IReadOnlyList<PeriodCoachingSource> sources, CancellationToken token)
    {
        using var buffer = new MemoryStream();
        using (var compressor = new BrotliStream(buffer, CompressionLevel.Fastest, leaveOpen: true))
        {
            for (int offset = 0; offset < bytes.Length; offset += 65536)
            {
                token.ThrowIfCancellationRequested();
                compressor.Write(bytes.AsSpan(offset, Math.Min(bytes.Length - offset, 65536)));
            }
        }
        var (completed, drafts) = CountJournals(sources);
        return new
        {
            Encoding = Codec, Length = bytes.Length, Sha256 = Convert.ToHexString(SHA256.HashData(bytes)),
            Data = buffer.ToArray(), CompletedJournals = completed, DraftJournals = drafts
        };
    }

    // The prompt screen needs only two counts. Never inflate an entire month on the UI thread.
    public static (int Completed, int Drafts) CurrentJournals(JsonElement sources)
    {
        if (sources.ValueKind == JsonValueKind.Array)
        {
            int completed = 0, drafts = 0;
            foreach (var source in sources.EnumerateArray())
            {
                if (source.GetProperty("period").GetString() != "current" || source.GetProperty("kind").GetString() != "Journal") continue;
                if (source.GetProperty("content").GetProperty("isDraft").GetBoolean()) drafts++;
                else completed++;
            }
            return (completed, drafts);
        }
        if (sources.GetProperty("encoding").GetString() != Codec) throw new JsonException();
        return (sources.GetProperty("completedJournals").GetInt32(), sources.GetProperty("draftJournals").GetInt32());
    }

    private static (int Completed, int Drafts) CountJournals(IEnumerable<PeriodCoachingSource> sources)
    {
        int completed = 0, drafts = 0;
        foreach (var source in sources)
        {
            if (source.Period != "current" || source.Kind != PeriodCoachingSourceKind.Journal) continue;
            if (source.Content.GetProperty("isDraft").GetBoolean()) drafts++;
            else completed++;
        }
        return (completed, drafts);
    }

    public static PeriodCoachingSource[] Read(JsonElement sources, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (sources.ValueKind == JsonValueKind.Array) return ReadArray(sources);
        if (sources.ValueKind != JsonValueKind.Object || sources.GetProperty("encoding").GetString() != Codec ||
            !sources.GetProperty("length").TryGetInt32(out int length) || length is <= 0 or > MaximumExpandedBytes ||
            !sources.GetProperty("data").TryGetBytesFromBase64(out var compressed) || compressed.Length > MaximumStoredBytes)
            throw new JsonException("Unsupported or oversized local period snapshot.");

        byte[] raw = new byte[length];
        using var decoder = new BrotliDecoder();
        var result = decoder.Decompress(compressed, raw, out int consumed, out int written);
        if (result != OperationStatus.Done || consumed != compressed.Length || written != length ||
            Convert.ToHexString(SHA256.HashData(raw)) != sources.GetProperty("sha256").GetString())
            throw new JsonException("Incomplete local period snapshot.");

        token.ThrowIfCancellationRequested();
        using var document = JsonDocument.Parse(raw);
        var decoded = ReadArray(document.RootElement);
        if (CountJournals(decoded) != CurrentJournals(sources)) throw new JsonException("Journal counts do not match.");
        return decoded;
    }

    private static PeriodCoachingSource[] ReadArray(JsonElement sources)
    {
        if (sources.ValueKind != JsonValueKind.Array || sources.GetArrayLength() > PeriodCoachingContract.MaximumSources)
            throw new JsonException("Invalid period sources.");
        return sources.Deserialize<PeriodCoachingSource[]>(PeriodCoachingContract.JsonOptions) ?? throw new JsonException();
    }
}
