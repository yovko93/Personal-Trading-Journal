using System.Security.Cryptography;
using System.Text.Json;
using PersonalTradingJournal.Application.Common.Storage;
using PersonalTradingJournal.Application.DailyReview.Coaching;

namespace PersonalTradingJournal.Infrastructure.DailyReview.Coaching;

/// <summary>One verified, revisioned working copy per review kind, shared by the editor and history deletion.</summary>
internal sealed class ManualReviewFiles(IApplicationPaths paths)
{
    private const int MaximumFileBytes = 16 * 1024 * 1024;
    private string DirectoryPath => Path.Combine(paths.DataDirectory, "pending-review-prompts");
    private string FilePath(ManualReviewKind kind) => Path.Combine(DirectoryPath, kind + ".json");
    private sealed record Envelope(int Version, string Hash, ManualReviewDraft Draft);

    internal Task DiscardAsync(ManualReviewDraft expected, CancellationToken token) =>
        Locked(expected.Request.Kind, async () =>
        {
            await Require(expected, token);
            token.ThrowIfCancellationRequested();
            File.Delete(FilePath(expected.Request.Kind));
            return true;
        }, token);

    // Called with the history deletion still uncommitted. Keep the same exclusive file lease
    // from reading the current revision through deletion so another editor cannot swap drafts.
    internal async Task RemoveSavedCopyAsync(ManualReviewKind kind, Guid reportId, CancellationToken token)
    {
        try
        {
            await Locked(kind, async () =>
            {
                var current = await Read(kind, token);
                if (current is null || current.Id != reportId) return false;
                if (!current.Saved)
                    throw new ManualReviewException("Finish or discard the pending response for this report before deleting it.");
                token.ThrowIfCancellationRequested();
                File.Delete(FilePath(kind));
                return true;
            }, token);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            throw new ManualReviewException("The local review copy could not be verified or removed. The report was kept. Close other editors and retry.");
        }
    }

    internal async Task<ManualReviewDraft> Require(ManualReviewDraft expected, CancellationToken token)
    {
        var current = await Read(expected.Request.Kind, token);
        if (current is null || current.Id != expected.Id || current.Revision != expected.Revision)
            throw new ManualReviewException("Pending review changed in another window. Reload pending work before editing or saving; your text has been retained.");
        return current;
    }

    internal async Task<T> Locked<T>(ManualReviewKind kind, Func<Task<T>> operation, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Enum.IsDefined(kind)) throw new ArgumentOutOfRangeException(nameof(kind));
        Directory.CreateDirectory(DirectoryPath);
        // A held lease fails immediately rather than retrying or overwriting concurrent work.
        using var lease = new FileStream(Path.Combine(DirectoryPath, kind + ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        return await operation();
    }

    internal async Task<ManualReviewDraft?> Read(ManualReviewKind kind, CancellationToken token)
    {
        FileStream file;
        try { file = new FileStream(FilePath(kind), FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous); }
        catch (FileNotFoundException) { return null; }
        await using var stream = file;
        if (stream.Length > MaximumFileBytes) throw new InvalidDataException("Pending review exceeds its storage limit.");
        var envelope = await JsonSerializer.DeserializeAsync<Envelope>(stream, cancellationToken: token);
        if (envelope is null || envelope.Version != 1 || envelope.Draft?.Request?.Kind != kind ||
            envelope.Draft.Revision < 1 || envelope.Hash != Hash(envelope.Draft))
            throw new InvalidDataException("Pending review cannot be verified. It was not replaced or discarded.");
        return envelope.Draft;
    }

    internal async Task Write(ManualReviewDraft draft, CancellationToken token)
    {
        string temporary = Path.Combine(DirectoryPath, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous))
            {
                await JsonSerializer.SerializeAsync(stream, new Envelope(1, Hash(draft), draft), cancellationToken: token);
                if (stream.Length > MaximumFileBytes) throw new InvalidDataException("Pending review exceeds its storage limit.");
                stream.Flush(true);
            }
            token.ThrowIfCancellationRequested(); File.Move(temporary, FilePath(draft.Request.Kind), overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    private static string Hash(ManualReviewDraft draft) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(draft)));
}
