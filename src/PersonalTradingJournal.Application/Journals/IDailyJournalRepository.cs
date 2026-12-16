namespace PersonalTradingJournal.Application.Journals;

/// <summary>
/// Persists the latest journal content with optimistic concurrency.
/// Null Account scope selects only the all-accounts journal, never Account journals.
/// </summary>
public interface IDailyJournalRepository
{
    /// <summary>Atomically removes the entry, without retargeting its scope.
    /// Inactive/unavailable accounts do not prevent removal of an existing entry by ID.</summary>
    Task<DailyJournalWriteResult> DeleteAsync(DeleteDailyJournalCommand command, CancellationToken cancellationToken = default);

    Task<DailyJournalDetails?> GetAsync(
        DateOnly tradingDate,
        Guid? tradingAccountId = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a journal with an initial concurrency token.
    /// An occupied date/Account scope returns AlreadyExists without replacing content.
    /// Existing inactive Accounts remain valid for historical journal work.
    /// </summary>
    Task<DailyJournalWriteResult> CreateAsync(
        CreateDailyJournalCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Requires the current positive ExpectedRevision, including for same-content submissions.
    /// Only a change advances the token.
    /// Stale submissions return Conflict and unavailable Account references block writes.
    /// </summary>
    Task<DailyJournalWriteResult> UpdateAsync(
        UpdateDailyJournalCommand command,
        CancellationToken cancellationToken = default);
}
