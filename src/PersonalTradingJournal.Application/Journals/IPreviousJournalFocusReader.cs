namespace PersonalTradingJournal.Application.Journals;

public sealed record JournalFocus(Guid JournalId, DateOnly TradingDate, long Revision, string Answer);

public interface IPreviousJournalFocusReader
{
    /// <summary>Latest earlier Completed entry with a nonblank next-day answer.
    /// Null means the independent general journal, never a union of Accounts.</summary>
    Task<JournalFocus?> GetPreviousFocusAsync(DateOnly before, Guid? accountId,
        CancellationToken cancellationToken = default);
}
