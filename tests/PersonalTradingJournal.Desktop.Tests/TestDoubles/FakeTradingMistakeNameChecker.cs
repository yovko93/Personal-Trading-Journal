using PersonalTradingJournal.Application.Mistakes;

namespace PersonalTradingJournal.Desktop.Tests.TestDoubles;

internal sealed class FakeTradingMistakeNameChecker : ITradingMistakeNameChecker
{
    public Task<bool>? Pending { get; set; }
    public bool Exists { get; set; }
    public Task<bool> ExistsAsync(string name, Guid? excludingMistakeId = null, CancellationToken token = default) => Pending ?? Task.FromResult(Exists);
}
