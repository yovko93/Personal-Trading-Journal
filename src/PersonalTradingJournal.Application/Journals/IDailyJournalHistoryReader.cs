namespace PersonalTradingJournal.Application.Journals;

/// <summary>Bounded, read-only browsing. Null Account includes every scope; a non-null ID filters exactly.
/// This browsing filter does not change the independent null scope used by Journal writes and Calendar indicators.</summary>
public interface IDailyJournalHistoryReader
{
    Task<JournalHistoryPage<JournalHistoryItem>> BrowseAsync(Guid? accountId, int page = 1, int pageSize = 20,
        CancellationToken cancellationToken = default, JournalHistoryFilter? filter = null);
}

public sealed record JournalHistoryFilter(string Search = "", DateOnly? From = null, DateOnly? Through = null, bool? IsDraft = null,
    bool RecentlyUpdatedFirst = false);

public interface IJournalActivityReader
{
    Task<JournalActivity> ReadActivityAsync(Guid? accountId, DateOnly through, CancellationToken cancellationToken);
}

public sealed record JournalActivity(int TradingDays, int Streak, IReadOnlyList<DateOnly> Missing);

public enum JournalHistoryField { Text, WentWell, NeedsImprovement, NextTradingDay }
public sealed record JournalHistoryExcerpt(JournalHistoryField Field, string Text)
{
    public const int MaximumLength = 140;

    // Both the excerpt and the visible portion of a long match must end on a character boundary.
    public static int VisibleLength(ReadOnlySpan<char> text) => text.Length <= MaximumLength
        ? text.Length : char.IsLowSurrogate(text[MaximumLength]) ? MaximumLength - 1 : MaximumLength;
}

public sealed record JournalHistoryItem(Guid Id, DateOnly TradingDate, Guid? AccountId,
    string? AccountName, DailyJournalAccountState AccountState, bool IsDraft, long Revision, DateTimeOffset UpdatedAtUtc)
{
    public JournalHistoryExcerpt? Excerpt { get; init; }
}
public sealed record JournalHistoryPage<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize)
{
    public bool HasNext => (long)Page * PageSize < TotalCount;
}

public static class JournalHistoryPaging
{
    public const int MaximumPageSize = 50;
    public static int Offset(int page, int pageSize)
    {
        if (page < 1) throw new ArgumentOutOfRangeException(nameof(page));
        if (pageSize is < 1 or > MaximumPageSize) throw new ArgumentOutOfRangeException(nameof(pageSize));
        long offset = ((long)page - 1) * pageSize;
        if (offset > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(page));
        return (int)offset;
    }
}
