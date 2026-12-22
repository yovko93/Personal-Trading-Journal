using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.Mistakes;
using PersonalTradingJournal.Domain.Mistakes;
using PersonalTradingJournal.Infrastructure.Persistence;
using PersonalTradingJournal.Infrastructure.Persistence.Records;

namespace PersonalTradingJournal.Infrastructure.Tests.Persistence.Mistakes;

public sealed class TradingMistakeCatalogPersistenceTests
{
    private static readonly DateTimeOffset Created = new(2026, 9, 14, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ReaderReturnsEmptyForEmptyDatabase()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        Assert.Empty(await database.ServiceProvider.GetRequiredService<ITradingMistakeReader>().GetAllAsync());
    }

    [Fact]
    public async Task ReaderProjectsAllFieldsAndOrdersByNameThenIdRegardlessOfLegacyFlag()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        Guid first = Guid.Parse("10000000-0000-0000-0000-000000000001");
        Guid second = Guid.Parse("10000000-0000-0000-0000-000000000002");
        Guid inactive = Guid.Parse("10000000-0000-0000-0000-000000000003");
        await Seed(database, Record(second, "fomo", "Second", true, Created),
            Record(inactive, "Entered Early", null, false, Created),
            Record(first, "FOMO", "First", true, Created.AddHours(1)));

        IReadOnlyList<TradingMistakeListItem> result =
            await database.ServiceProvider.GetRequiredService<ITradingMistakeReader>().GetAllAsync();
        Assert.Equal([inactive, first, second], result.Select(item => item.Id));
        Assert.Equal("First", result[1].Description); Assert.Equal(Created.AddHours(1), result[1].UpdatedAtUtc);
        Assert.False(result[0].IsActive);
    }

    [Fact]
    public async Task ReaderProjectsDetailsAndMissingReturnsNull()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        Guid id = Guid.NewGuid();
        await Seed(database, Record(
            id, "FOMO Entry", "Entered early", false, Created.AddHours(1)));
        ITradingMistakeReader reader =
            database.ServiceProvider.GetRequiredService<ITradingMistakeReader>();

        TradingMistakeDetails details = Assert.IsType<TradingMistakeDetails>(
            await reader.GetByIdAsync(id));
        Assert.Equal(id, details.Id);
        Assert.Equal("FOMO Entry", details.Name);
        Assert.Equal("Entered early", details.Description);
        Assert.False(details.IsActive);
        Assert.Equal(Created, details.CreatedAtUtc);
        Assert.Equal(Created.AddHours(1), details.UpdatedAtUtc);
        Assert.Null(await reader.GetByIdAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task StoreAddsAndRehydratesEveryFieldAndReturnsNullWhenMissing()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        ITradingMistakeStore store = database.ServiceProvider.GetRequiredService<ITradingMistakeStore>();
        var mistake = new TradingMistake("  Moved Stop ", " Execution error ", Created);
        await store.AddAsync(mistake);
        TradingMistake loaded = Assert.IsType<TradingMistake>(await store.GetByIdAsync(mistake.Id));
        Assert.Equal(mistake.Id, loaded.Id); Assert.Equal("Moved Stop", loaded.Name); Assert.Equal("Execution error", loaded.Description);
        Assert.True(loaded.IsActive); Assert.Equal(Created, loaded.CreatedAtUtc); Assert.Equal(Created, loaded.UpdatedAtUtc);
        Assert.Null(await store.GetByIdAsync(Guid.NewGuid()));
        await Assert.ThrowsAsync<ArgumentException>(() => store.GetByIdAsync(Guid.Empty));
    }

    [Fact]
    public async Task StoreUpdatePersistsCompleteAuthoritativeStateAndLeavesOtherMistakesUnchanged()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        ITradingMistakeStore store = database.ServiceProvider.GetRequiredService<ITradingMistakeStore>();
        var changed = TradingMistake.Rehydrate(Guid.NewGuid(), "FOMO", "Early entry", false, Created, Created);
        var other = new TradingMistake("Overtrading", null, Created);
        await store.AddAsync(changed); await store.AddAsync(other);
        changed.UpdateDetails("  No Confirmation  ", "  Missing signal  ", Created.AddDays(1));
        await store.UpdateAsync(changed);
        await using JournalDbContext context = await database.ContextFactory.CreateDbContextAsync();
        TradingMistakeRecord record = await context.TradingMistakes.AsNoTracking().SingleAsync(x => x.Id == changed.Id);
        TradingMistakeRecord untouched = await context.TradingMistakes.AsNoTracking().SingleAsync(x => x.Id == other.Id);
        Assert.False(record.IsActive); Assert.Equal(Created.AddDays(1), record.UpdatedAtUtc);
        Assert.Equal("No Confirmation", record.Name);
        Assert.Equal("Missing signal", record.Description); Assert.Equal(Created, record.CreatedAtUtc); Assert.True(untouched.IsActive);
    }

    [Theory]
    [InlineData("FOMO", true)] [InlineData("fomo", true)] [InlineData("  FOMO  ", true)] [InlineData("Moved Stop", false)]
    public async Task NameCheckerIsTrimmedCaseInsensitiveAndIncludesInactive(string name, bool expected)
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync(); Guid id = Guid.NewGuid();
        await Seed(database, Record(id, "FOMO", null, false, Created));
        ITradingMistakeNameChecker checker = database.ServiceProvider.GetRequiredService<ITradingMistakeNameChecker>();
        Assert.Equal(expected, await checker.ExistsAsync(name));
        if (expected) Assert.False(await checker.ExistsAsync(name, id));
    }

    [Fact]
    public async Task OperationsPropagateCancellation()
    {
        await using ReaderTestDatabase database = await ReaderTestDatabase.CreateAsync();
        ITradingMistakeStore store = database.ServiceProvider.GetRequiredService<ITradingMistakeStore>();
        var mistake = new TradingMistake("FOMO", null, Created); await store.AddAsync(mistake); mistake.UpdateDetails("Edited FOMO", null, Created.AddDays(1));
        using var source = new CancellationTokenSource(); await source.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.GetByIdAsync(mistake.Id, source.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.UpdateAsync(mistake, source.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => database.ServiceProvider.GetRequiredService<ITradingMistakeReader>().GetAllAsync(source.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => database.ServiceProvider.GetRequiredService<ITradingMistakeReader>().GetByIdAsync(mistake.Id, source.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => database.ServiceProvider.GetRequiredService<ITradingMistakeNameChecker>().ExistsAsync("FOMO", cancellationToken: source.Token));
    }

    [Fact]
    public async Task ConcurrentCyrillicCreatesAndStaleOrDuplicateRenamesCannotOverwriteSavedDetails()
    {
        await using var db = await ReaderTestDatabase.CreateAsync();
        var store = db.ServiceProvider.GetRequiredService<ITradingMistakeStore>();
        var reader = db.ServiceProvider.GetRequiredService<ITradingMistakeReader>();
        var checker = db.ServiceProvider.GetRequiredService<ITradingMistakeNameChecker>();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<Exception?> Save(string name)
        {
            await gate.Task;
            return await Xunit.Record.ExceptionAsync(() => store.AddAsync(new TradingMistake(name, null, Created)));
        }
        var a = Save("Ранен вход");
        var b = Save("  ранен ВХОД ");
        gate.SetResult();
        var outcomes = await Task.WhenAll(a, b);
        Assert.Single(outcomes, error => error is null);
        var duplicate = Assert.Single(outcomes, error => error is not null);
        Assert.Equal(CreateTradingMistakeUseCase.DuplicateNameMessage, duplicate!.Message);
        Assert.True(await checker.ExistsAsync(" РАНЕН ВХОД "));
        var saved = Assert.Single(await reader.GetAllAsync());
        var original = saved.ToDetails();
        var first = (await store.GetByIdAsync(saved.Id))!;
        var second = (await store.GetByIdAsync(saved.Id))!;
        first.UpdateDetails(first.Name, "Latest", Created.AddMinutes(2));
        await store.UpdateAsync(first, expected: original);
        second.UpdateDetails("Changed", null, Created.AddMinutes(3));
        await Assert.ThrowsAsync<MistakeConflictException>(() => store.UpdateAsync(second, expected: original));
        var update = new UpdateTradingMistakeUseCase(store, checker, TimeProvider.System);
        await Assert.ThrowsAsync<MistakeConflictException>(() =>
            update.ExecuteAsync(new(saved.Id, "Older", null, original)));
        var other = new TradingMistake("Other", null, Created);
        await store.AddAsync(other);
        other.UpdateDetails("РАНЕН вход", null, Created.AddMinutes(1));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.UpdateAsync(other));
        Assert.Equal("Latest", (await reader.GetByIdAsync(saved.Id))!.Description);
        Assert.Equal("Other", (await reader.GetByIdAsync(other.Id))!.Name);
    }

    private static TradingMistakeRecord Record(Guid id, string name, string? description, bool active, DateTimeOffset updated) =>
        new() { Id = id, Name = name, Description = description, IsActive = active, CreatedAtUtc = Created, UpdatedAtUtc = updated };
    private static async Task Seed(ReaderTestDatabase database, params TradingMistakeRecord[] records)
    { await using JournalDbContext context = await database.ContextFactory.CreateDbContextAsync(); context.TradingMistakes.AddRange(records); await context.SaveChangesAsync(); }
}
