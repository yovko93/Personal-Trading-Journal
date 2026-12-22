using PersonalTradingJournal.Application.Mistakes;
using PersonalTradingJournal.Domain.Mistakes;

namespace PersonalTradingJournal.Desktop.Tests.TestDoubles;

internal sealed class FakeTradingMistakeStore : ITradingMistakeStore
{
    public TradingMistake? Mistake { get; set; } public Exception? AddException { get; set; } public Exception? GetException { get; set; } public Exception? UpdateException { get; set; }
    public int AddCalls { get; private set; } public int GetCalls { get; private set; } public int UpdateCalls { get; private set; } public Guid RequestedId { get; private set; }
    public Task AddAsync(TradingMistake mistake, CancellationToken token = default)
    { AddCalls++; Mistake = mistake; return AddException is null ? Task.CompletedTask : Task.FromException(AddException); }
    public Task<TradingMistake?> GetByIdAsync(Guid id, CancellationToken token = default)
    { GetCalls++; RequestedId = id; return GetException is null ? Task.FromResult(Mistake) : Task.FromException<TradingMistake?>(GetException); }
    public Task UpdateAsync(TradingMistake mistake, CancellationToken token = default, TradingMistakeDetails? expected = null)
    { UpdateCalls++; Mistake = mistake; return UpdateException is null ? Task.CompletedTask : Task.FromException(UpdateException); }
}
