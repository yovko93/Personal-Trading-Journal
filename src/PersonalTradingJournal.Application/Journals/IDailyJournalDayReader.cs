namespace PersonalTradingJournal.Application.Journals;

/// <summary>Calendar journals for one New York date. All accounts excludes inactive accounts
/// and includes unscoped journals. An explicit account filters exactly.</summary>
public interface IDailyJournalDayReader
{
    Task<IReadOnlyList<DailyJournalDetails>> GetDayAsync(DateOnly tradingDate, Guid? accountId = null,
        CancellationToken cancellationToken = default);
}
