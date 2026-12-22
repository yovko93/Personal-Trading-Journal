using PersonalTradingJournal.Application.Mistakes;
using PersonalTradingJournal.Domain.Mistakes;

namespace PersonalTradingJournal.Application.Tests.Mistakes;

public sealed class TradingMistakeUseCaseTests
{
    private static readonly DateTimeOffset Created = new(2026, 9, 14, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = Created.AddDays(1);

    [Fact]
    public async Task CreateRejectsNullWithoutCallingStore()
    {
        var fixture = new Fixture();
        await Assert.ThrowsAsync<ArgumentNullException>(() => fixture.Create.ExecuteAsync(null!));
        Assert.Equal(0, fixture.Store.AddCalls);
    }

    [Fact]
    public async Task CreateUsesDomainNormalizationTimeAndPersists()
    {
        var fixture = new Fixture();
        Guid id = await fixture.Create.ExecuteAsync(new CreateTradingMistakeCommand("  FOMO  ", "   "));
        Assert.Equal(id, fixture.Store.Mistake?.Id);
        Assert.Equal("FOMO", fixture.Store.Mistake?.Name);
        Assert.Null(fixture.Store.Mistake?.Description);
        Assert.True(fixture.Store.Mistake?.IsActive);
        Assert.Equal(Now, fixture.Store.Mistake?.CreatedAtUtc);
        Assert.Equal("FOMO", fixture.Checker.Name);
    }

    [Theory]
    [InlineData("FOMO")]
    [InlineData("fomo")]
    public async Task CreateRejectsActiveOrInactiveDuplicateWithoutAdding(string name)
    {
        var fixture = new Fixture(); fixture.Checker.Exists = true;
        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => fixture.Create.ExecuteAsync(new CreateTradingMistakeCommand(name, null)));
        Assert.Equal(CreateTradingMistakeUseCase.DuplicateNameMessage, exception.Message);
        Assert.Equal(0, fixture.Store.AddCalls);
    }

    [Fact]
    public async Task CreateForwardsCancellationAndPropagatesPersistenceFailure()
    {
        var fixture = new Fixture(); var failure = new IOException("write failed"); fixture.Store.AddException = failure;
        using var source = new CancellationTokenSource();
        IOException actual = await Assert.ThrowsAsync<IOException>(() => fixture.Create.ExecuteAsync(
            new CreateTradingMistakeCommand("Moved Stop", "Execution error"), source.Token));
        Assert.Same(failure, actual);
        Assert.Equal(source.Token, fixture.Checker.Token);
        Assert.Equal(source.Token, fixture.Store.AddToken);
    }

    private sealed class Fixture
    {
        public Store Store { get; } = new(); public Checker Checker { get; } = new();
        public CreateTradingMistakeUseCase Create { get; }
        public Fixture() { var time = new FixedTime(Now); Create = new(Store, Checker, time); }
    }
    private sealed class Checker : ITradingMistakeNameChecker
    {
        public bool Exists { get; set; } public string? Name { get; private set; } public CancellationToken Token { get; private set; }
        public Task<bool> ExistsAsync(string name, Guid? excluded = null, CancellationToken token = default)
        { Name = name; Token = token; return Task.FromResult(Exists); }
    }
    private sealed class Store : ITradingMistakeStore
    {
        public TradingMistake? Mistake { get; set; } public Exception? AddException { get; set; } public Exception? UpdateException { get; set; }
        public int AddCalls { get; private set; } public int GetCalls { get; private set; } public int UpdateCalls { get; private set; }
        public CancellationToken AddToken { get; private set; } public CancellationToken GetToken { get; private set; } public CancellationToken UpdateToken { get; private set; }
        public Task AddAsync(TradingMistake item, CancellationToken token = default)
        { AddCalls++; AddToken = token; Mistake = item; return AddException is null ? Task.CompletedTask : Task.FromException(AddException); }
        public Task<TradingMistake?> GetByIdAsync(Guid id, CancellationToken token = default)
        { GetCalls++; GetToken = token; return Task.FromResult(Mistake); }
        public Task UpdateAsync(TradingMistake item, CancellationToken token = default, TradingMistakeDetails? expected = null)
        { UpdateCalls++; UpdateToken = token; return UpdateException is null ? Task.CompletedTask : Task.FromException(UpdateException); }
    }
    private sealed class FixedTime(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }
}
