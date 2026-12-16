using PersonalTradingJournal.Application.Journals;
using PersonalTradingJournal.Domain.Journals;

namespace PersonalTradingJournal.Desktop.Tests.Journals;

internal sealed class JournalHistoryTestReader : IDailyJournalHistoryReader
{
    public static readonly DateTimeOffset Now = new(2026, 10, 5, 16, 0, 0, TimeSpan.Zero);
    public List<JournalHistoryItem> Items { get; } = [];
    public Dictionary<Guid, DailyJournalEntry> Entries { get; } = [];
    public Func<Guid?, int, CancellationToken, Task<JournalHistoryPage<JournalHistoryItem>>>? Browse { get; set; }

    public JournalHistoryItem Add(DateOnly date, Guid? account = null, long revision = 1, bool draft = true)
    {
        var item = new JournalHistoryItem(Guid.NewGuid(), date, account, account is null ? null : "Historical Account",
            account is null ? DailyJournalAccountState.AllAccounts : DailyJournalAccountState.Inactive, draft, revision, Now);
        Items.Add(item);
        Entries.Add(item.Id, DailyJournalEntry.Rehydrate(item.Id, date, account, $"  text {revision}\r\n", draft, revision, Now, Now, new("well", "improve", "next")));
        return item;
    }

    public Task<JournalHistoryPage<JournalHistoryItem>> BrowseAsync(Guid? accountId, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default, JournalHistoryFilter? filter = null)
    {
        if (Browse is not null) return Browse(accountId, page, cancellationToken);
        var items = Items.Where(i => accountId is null || i.AccountId == accountId).OrderByDescending(i => i.TradingDate).ThenBy(i => i.Id).ToArray();
        return Task.FromResult(new JournalHistoryPage<JournalHistoryItem>(items.Skip((page - 1) * pageSize).Take(pageSize).ToArray(), items.Length, page, pageSize));
    }
}

internal sealed class HistoryRepositoryProbe(JournalHistoryTestReader reader) : IDailyJournalRepository
{
    public List<(DateOnly, Guid?)> Reads { get; } = [];
    public Func<DateOnly, Guid?, CancellationToken, Task<DailyJournalDetails?>>? Read { get; set; }
    public DailyJournalDetails? Details(DateOnly date, Guid? account)
    {
        var row = reader.Items.SingleOrDefault(i => i.TradingDate == date && i.AccountId == account);
        if (row is null) return null;
        return new(reader.Entries[row.Id], row.AccountState, row.AccountName);
    }
    public Task<DailyJournalDetails?> GetAsync(DateOnly date, Guid? account = null, CancellationToken cancellationToken = default)
    { Reads.Add((date, account)); return Read?.Invoke(date, account, cancellationToken) ?? Task.FromResult(Details(date, account)); }
    public Task<DailyJournalWriteResult> DeleteAsync(DeleteDailyJournalCommand command, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<DailyJournalWriteResult> CreateAsync(CreateDailyJournalCommand command, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<DailyJournalWriteResult> UpdateAsync(UpdateDailyJournalCommand command, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
