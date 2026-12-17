using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PersonalTradingJournal.Application.Common.Storage;

namespace PersonalTradingJournal.Desktop.ViewModels.Journals;

internal sealed record RecoveryCopy(Guid Stamp, Guid? JournalId, long? BaseRevision, Guid? TargetAccount,
    string Text, string WentWell, string NeedsImprovement, string NextTradingDay);

/// <summary>One replaceable file per original date and Account, outside SQLite and the archive payload.
/// A data-directory replacement during offline restore also detaches the old recovery files.</summary>
public sealed class JournalRecoveryStore(IApplicationPaths paths)
{
    internal Slot Open(DateOnly date, Guid? account)
    {
        string name = FormattableString.Invariant($"{date:yyyyMMdd}-{account?.ToString("N") ?? "general"}.dpapi");
        return new Slot(Path.Combine(paths.DataDirectory, "JournalRecovery", name));
    }

    internal sealed class Slot
    {
        private readonly string _path;
        private readonly byte[] _entropy;
        private readonly byte[]? _invalidFingerprint;
        private readonly object _gate = new();
        internal RecoveryCopy? Current { get; private set; }
        internal bool Unreadable { get; }
        internal bool CanRemoveUnreadable => _invalidFingerprint is not null;

        internal Slot(string path)
        {
            _path = path;
            _entropy = Encoding.UTF8.GetBytes("PersonalTradingJournal.Recovery.v1/" + Path.GetFileName(path));
            try { Current = Read(out _invalidFingerprint); }
            catch (Exception ex) when (StorageError(ex)) { Unreadable = true; }
        }

        private static bool StorageError(Exception ex) => ex is IOException or UnauthorizedAccessException
            or CryptographicException or JsonException or InvalidDataException;

        private RecoveryCopy? Read(out byte[]? invalidFingerprint)
        {
            invalidFingerprint = null;
            byte[] encrypted;
            try
            {
                using var input = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                if (input.Length is <= 0 or > MaxFileBytes)
                {
                    invalidFingerprint = SHA256.HashData(input);
                    throw new InvalidDataException();
                }
                encrypted = new byte[(int)input.Length];
                input.ReadExactly(encrypted);
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }

            // A sharing violation or denied read must never authorize removal.
            try { return Decode(encrypted); }
            catch (Exception ex) when (ex is CryptographicException or JsonException or InvalidDataException)
            {
                invalidFingerprint = SHA256.HashData(encrypted);
                throw;
            }
        }

        private RecoveryCopy Decode(byte[] encrypted)
        {
            var bytes = ProtectedData.Unprotect(encrypted, _entropy, DataProtectionScope.CurrentUser);
            try
            {
                var copy = JsonSerializer.Deserialize<RecoveryCopy>(bytes);
                if (copy is not { Text: not null, WentWell: not null, NeedsImprovement: not null, NextTradingDay: not null } ||
                    copy.Stamp == Guid.Empty || copy.JournalId.HasValue != copy.BaseRevision.HasValue)
                    throw new InvalidDataException();
                return copy;
            }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }

        // All four maximum-length fields, including escaped Unicode, fit with room for metadata.
        private const int MaxFileBytes = 4 * 1024 * 1024;
        private byte[] Protect(RecoveryCopy copy)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(copy);
            try
            {
                if (bytes.Length > MaxFileBytes - 4096) throw new InvalidDataException();
                return ProtectedData.Protect(bytes, _entropy, DataProtectionScope.CurrentUser);
            }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }

        private FileStream AcquireLease() => new(_path + ".lock", FileMode.OpenOrCreate, FileAccess.Write,
            FileShare.None, 1, FileOptions.DeleteOnClose);

        internal bool TryRemoveUnreadable()
        {
            if (_invalidFingerprint is null) return false;
            try
            {
                using var lease = AcquireLease();
                // Recheck readability and identity under the same lease used by writers.
                var latest = new Slot(_path);
                if (!_invalidFingerprint.AsSpan().SequenceEqual(latest._invalidFingerprint)) return false;
                File.Delete(_path);
                return true;
            }
            catch (Exception ex) when (StorageError(ex)) { return false; }
        }

        internal bool TryReplace(RecoveryCopy? next, CancellationToken token = default, bool allowSuperseded = false)
        {
            if (Unreadable) return false;
            try
            {
                byte[]? encrypted = next is null ? null : Protect(next);
                lock (_gate)
                {
                    if (token.IsCancellationRequested || (next is null && Current is null)) return true;
                    Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                    // Another editor or process may have replaced this copy since we opened the date.
                    using var lease = AcquireLease();
                    // A superseded local copy is already gone. Never delete its replacement.
                    if (Read(out _)?.Stamp != Current?.Stamp) return next is null && allowSuperseded;
                    string temporary = _path + ".tmp";
                    File.Delete(temporary);
                    if (encrypted is null) File.Delete(_path);
                    else
                    {
                        try
                        {
                            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                            {
                                output.Write(encrypted);
                                output.Flush(flushToDisk: true);
                            }
                            File.Move(temporary, _path, overwrite: true);
                        }
                        finally { File.Delete(temporary); }
                    }
                    Current = next;
                    return true;
                }
            }
            catch (Exception ex) when (StorageError(ex)) { return false; }
        }
    }
}
