using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.Backups;
using PersonalTradingJournal.Application.Rules;
using PersonalTradingJournal.Infrastructure.Backups;
using PersonalTradingJournal.Infrastructure.Persistence;
using Fixture = PersonalTradingJournal.Infrastructure.Tests.Backups.BackupArchiveTests.Fixture;
namespace PersonalTradingJournal.Infrastructure.Tests.Backups;
public sealed class RuleTitlePortabilityTests
{
    [Fact]
    public async Task IndependentTitlesPersistInOrderAndRoundTripBackupAndLogicalExport()
    {
        await using var source = await Fixture.Create();
        var store = source.Services.GetRequiredService<IRuleTitleStore>();
        Assert.Empty(await store.ReadAsync());
        var rules = new WriteTradingRuleUseCase(source.Services.GetRequiredService<ITradingRuleStore>(), TimeProvider.System);
        Guid ruleId = Guid.NewGuid();
        Assert.Equal(TradingRuleWriteStatus.Saved, (await rules.ExecuteAsync(new(ruleId, 0, TradingRuleAuthoringAction.Create, new PersonalTradingJournal.Domain.Rules.TradingRuleDefinition("Preserved Rule", "Preserved criterion")))).Status);
        Assert.True(await store.SaveAsync(null, "First", 0));
        Assert.True(await store.SaveAsync(null, "Second", 0));
        var original = await store.ReadAsync();
        var first = original[0]; var second = original[1];
        Assert.True(await store.SaveAsync(first.Id, "Edited", first.Version));
        Assert.False(await store.SaveAsync(first.Id, "Stale", first.Version));
        Assert.True(await store.SaveAsync(second.Id, null, second.Version));
        Assert.True(await store.SaveAsync(null, "Third", 0));
        var expected = await store.ReadAsync();
        Assert.Equal(new[] { "Edited", "Third" }, expected.Select(x => x.Name));
        await using (var db = await source.Services.GetRequiredService<IDbContextFactory<JournalDbContext>>().CreateDbContextAsync())
        { var rule = Assert.Single(await db.TradingRuleRevisions.ToArrayAsync()); Assert.Equal(ruleId, rule.RuleId); Assert.Equal("Preserved Rule", rule.Name); Assert.Empty(await db.TradingRuleAssessments.ToArrayAsync()); }
        Assert.True((await source.Service().CreateAsync(source.Output)).Succeeded);
        var preflight = await new RestorePreflightService().InspectAsync(source.Output, source.Root);
        Assert.True(preflight.Validated);
        string export = Path.Combine(source.Root, "title-export");
        Assert.True((await source.Services.GetRequiredService<IPortableExportService>().CreateAsync(export)).Succeeded);
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(export, "journal.json")));
        Assert.Equal(expected.Select(t => t.Name), json.RootElement.GetProperty("tables").GetProperty("ruleTitles").EnumerateArray().Select(t => t.GetProperty("name").GetString()));
        await using var target = await Fixture.Create();
        await target.Services.DisposeAsync(); JournalDataSession.ClearOwnedPools(target.Paths);
        Assert.Equal(JournalRestoreStatus.Restored, (await new JournalRestoreService(target.Paths).RestoreAsync(new(source.Output, preflight.Summary!.ArchiveSha256))).Status);
        await using var fresh = new ServiceCollection().AddPersistence(target.Paths).BuildServiceProvider();
        Assert.Equal(expected, await fresh.GetRequiredService<IRuleTitleStore>().ReadAsync());
        await Assert.ThrowsAsync<ArgumentException>(() => store.SaveAsync(null, " ", 0));
    }
}
