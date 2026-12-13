using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PersonalTradingJournal.Application.Notebook;
using PersonalTradingJournal.Infrastructure.Backups;
using PersonalTradingJournal.Infrastructure.Persistence;
using PersonalTradingJournal.Infrastructure.Persistence.Records;
using PersonalTradingJournal.Infrastructure.Screenshots;

namespace PersonalTradingJournal.Infrastructure.Notebook;

public sealed partial class NotebookImageFiles
{
    public Task<bool> CleanupDeletedNoteAsync(Guid noteId, CancellationToken token) => Task.Run(() =>
    {
        try
        {
            using var lease = ScreenshotCaptureLease.Acquire(paths.ScreenshotsDirectory, token);
            // The cross-process mutex is thread-affine. Keep its owner here until all async work completes.
            return CleanupUnderLeaseAsync(noteId, token).GetAwaiter().GetResult();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException or DbUpdateException or InvalidOperationException or OperationCanceledException or ArgumentException)
        { return false; }
    }, CancellationToken.None);

    private async Task<bool> CleanupUnderLeaseAsync(Guid noteId, CancellationToken token)
    {
            await using var db = await factory.CreateDbContextAsync(token);
            // Bound one request; excess retained originals stay in the ledger for explicit later cleanup.
            var ids = await db.NotebookOwnedImageFiles.Where(x => x.NoteId == noteId).Select(x => x.Id).Take(129).ToArrayAsync(token);
            if (ids.Length > 128) return false;
            bool complete = true;
            foreach (var id in ids)
            {
                db.ChangeTracker.Clear(); await db.Database.OpenConnectionAsync(token);
                using (var tx = ((SqliteConnection)db.Database.GetDbConnection()).BeginTransaction(deferred: false))
                {
                    await db.Database.UseTransactionAsync(tx, token);
                    var row = await db.NotebookOwnedImageFiles.SingleOrDefaultAsync(x => x.Id == id, token);
                    if (row is null) continue;
                    if (!await SafeAsync(db, row, token))
                    { row.CleanupPending = false; await db.SaveChangesAsync(token); await db.Database.CommitTransactionAsync(CancellationToken.None); complete = false; continue; }
                    // Durable intent first. Archive v1 need not carry optional cleanup bytes after this boundary.
                    row.CleanupPending = true; await db.SaveChangesAsync(token); token.ThrowIfCancellationRequested();
                    await db.Database.CommitTransactionAsync(CancellationToken.None);
                }
                db.ChangeTracker.Clear();
                using (var tx = ((SqliteConnection)db.Database.GetDbConnection()).BeginTransaction(deferred: false))
                {
                    await db.Database.UseTransactionAsync(tx, token);
                    var row = await db.NotebookOwnedImageFiles.SingleAsync(x => x.Id == id, token);
                    if (!await SafeAsync(db, row, token))
                    { row.CleanupPending = false; await db.SaveChangesAsync(token); await db.Database.CommitTransactionAsync(CancellationToken.None); complete = false; continue; }
                    string path = Resolve(row.StorageKey);
                    bool exists;
                    try { File.GetAttributes(path); exists = true; }
                    catch (FileNotFoundException) { exists = false; }
                    catch (DirectoryNotFoundException) { exists = false; }
                    if (exists)
                    {
                        // Resolve rejects links; verified read rejects aliases/tampered bytes. Never delete a caller path.
                        await ReadAsync(new(row.StorageKey, row.SizeBytes, row.Sha256), token);
                        token.ThrowIfCancellationRequested(); File.Delete(path);
                    }
                    db.NotebookOwnedImageFiles.Remove(row); await db.SaveChangesAsync(token);
                    await db.Database.CommitTransactionAsync(CancellationToken.None);
                    // A crash before this commit leaves optional CleanupPending metadata, safe to retry.
                }
            }
            return complete;
    }

    private static async Task<bool> SafeAsync(JournalDbContext db, NotebookOwnedImageRecord row, CancellationToken ct)
    {
        if (!Owns(row.StorageKey, row.NoteId, row.Id) || await db.NotebookNotes.AnyAsync(x => x.Id == row.NoteId, ct)) return false;
        var keys = db.NotebookImages.Where(x => x.StorageKey != null).Select(x => x.StorageKey!)
            .Concat(db.NotebookOwnedImageFiles.Where(x => x.Id != row.Id).Select(x => x.StorageKey))
            .Concat(db.TradeScreenshots.Select(x => x.StorageKey))
            .Concat(db.ArchivedPlaybookFiles.Select(e => e.StorageKey))
            .Concat(db.SetupExamples.Select(e => e.StorageKey))
            .Concat(db.TradingPlanAssets.Select(x => x.StorageKey));
        if (await keys.AnyAsync(x => x.ToUpper() == row.StorageKey.ToUpper(), ct)) return false;
        // Stream one bounded document at a time under the existing write transaction.
        // Null represents content that cannot safely rule out a reference.
        var documents = db.NotebookNotes.Select(n => n.ContentVersion == 1 && n.DocumentJson.Length <= 1024 * 1024 ? n.DocumentJson : null)
            .Concat(db.NotebookRecoveryDrafts.Select(d => d.EnvelopeVersion == 1 && d.DocumentJson.Length <= 1024 * 1024 ? d.DocumentJson : null));
        var codec = new NotebookJsonCodec();
        await foreach (var json in documents.AsAsyncEnumerable().WithCancellation(ct))
        {
            ct.ThrowIfCancellationRequested();
            if (json is null) return false;
            var decoded = codec.Decode(json);
            if (decoded.Status != NotebookContentStatus.Success || decoded.Document!.ImageNodes.Any(x => x.ImageId == row.Id)) return false;
        }
        return true;
    }
}
