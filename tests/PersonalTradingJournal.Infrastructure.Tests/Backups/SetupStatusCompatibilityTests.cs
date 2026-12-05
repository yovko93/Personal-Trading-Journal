using Microsoft.EntityFrameworkCore;
using PersonalTradingJournal.Application.Backups;
using PersonalTradingJournal.Application.Notebook;
using PersonalTradingJournal.Application.Setups;
using PersonalTradingJournal.Domain.Notebook;
using PersonalTradingJournal.Infrastructure.Backups;
using Fixture = PersonalTradingJournal.Infrastructure.Tests.Persistence.TradingPlans.TradingPlanPersistenceTests.Fixture;

namespace PersonalTradingJournal.Infrastructure.Tests.Backups;

public sealed class SetupStatusCompatibilityTests
{
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

    [Fact]
    public async Task TypedTradeLinkWithTheSameIdDoesNotBlockAnUnusedSetup()
    {
        await using var f = await Fixture.Create();
        await using (var db = f.Context())
        {
            db.Trades.Add(new() { Id = f.Setup.Id, TradingAccountId = f.Account.Id, InstrumentId = f.Instrument.Id,
                PricingPointValue = 1, PricingCurrency = "USD", CreatedAtUtc = f.Now, UpdatedAtUtc = f.Now });
            await db.SaveChangesAsync();
        }
        var notebook = f.Get<INotebookService>();
        var note = (await notebook.ExecuteAsync(new CreateNotebookNote(null, "Typed synthetic"))).Note!;
        Assert.Equal(NotebookWriteStatus.Success, (await notebook.ExecuteAsync(new AddNotebookLink(note.Id, note.Version,
            new(NotebookTargetKind.Trade, f.Setup.Id, "Synthetic Trade")))).Status);
        var deletion = f.Get<ITradingSetupDeletionStore>();
        Assert.False(await deletion.HasReferencesAsync(f.Setup.Id));
        await deletion.DeleteAsync(f.Setup.Id);
        Assert.Null(await f.Get<ITradingSetupStore>().GetByIdAsync(f.Setup.Id));
        Assert.Single((await notebook.LoadAsync(note.Id)).Note!.Links);
    }

    [Fact]
    public async Task LegacySetupImagesAndNotebookLinksSurviveRestoreAndPreventDeletion()
    {
        await using var f = await Fixture.Create();
        await using (var db = f.Context())
            await db.TradingSetups.Where(x => x.Id == f.Setup.Id).ExecuteUpdateAsync(set => set.SetProperty(x => x.IsActive, false));
        var image = await f.Get<ISetupExampleStore>().AddAsync(f.Setup.Id, "entry.png", Png, "15 min", default);
        var notebook = f.Get<INotebookService>();
        var note = (await notebook.ExecuteAsync(new CreateNotebookNote(null, "Synthetic linked note"))).Note!;
        var linked = await notebook.ExecuteAsync(new AddNotebookLink(note.Id, note.Version, new(NotebookTargetKind.TradingSetup, f.Setup.Id, f.Setup.Name)));
        Assert.Equal(NotebookWriteStatus.Success, linked.Status);
        string archive = Path.Combine(f.Root, "legacy-setup.ptjbackup");
        Assert.True((await f.Get<IBackupArchiveService>().CreateAsync(archive)).Succeeded);
        await using var target = await Fixture.Create();
        var check = await new RestorePreflightService().InspectAsync(archive, target.Root); Assert.True(check.Validated);
        await target.Stop();
        Assert.Equal(JournalRestoreStatus.Restored, (await new JournalRestoreService(target.Paths).RestoreAsync(new(archive, check.Summary!.ArchiveSha256))).Status);
        await target.Restart();
        var store = target.Get<ITradingSetupStore>();
        var setup = (await store.GetByIdAsync(f.Setup.Id))!;
        Assert.False(setup.IsActive);
        setup.UpdateDetails("Edited legacy Setup", setup.Description, setup.UpdatedAtUtc.AddMinutes(1));
        await store.UpdateAsync(setup);
        var catalog = await target.Get<ITradingSetupReader>().GetAllAsync();
        Assert.Contains(catalog, x => x.Id == f.Setup.Id);
        var resolved = Assert.Single(await target.Get<INotebookService>().ResolveLinksAsync(linked.Note!.Links));
        Assert.False(resolved.IsInactive); Assert.Equal("Edited legacy Setup", resolved.DisplayLabel);
        var deletion = target.Get<ITradingSetupDeletionStore>();
        Assert.True(await deletion.HasReferencesAsync(f.Setup.Id));
        Assert.Equal(DeleteTradingSetupResult.Referenced, await new DeleteTradingSetupUseCase(store, deletion).ExecuteAsync(f.Setup.Id));
        await Assert.ThrowsAsync<TradingSetupDeleteBlockedException>(() => deletion.DeleteAsync(f.Setup.Id));
        Assert.Equal(image, Assert.Single(await target.Get<ISetupExampleStore>().ListAsync(f.Setup.Id, default)));
        Assert.Equal(Png, await target.Get<IPlaybookImageStorage>().ReadAsync(image.File));
        var restoredNote = (await target.Get<INotebookService>().LoadAsync(note.Id)).Note!;
        Assert.Equal(linked.Note.Links.ToArray(), restoredNote.Links.ToArray());
        Assert.Equal(note.Id, restoredNote.Id);
    }

    [Fact]
    public async Task LinkAddedAfterPreflightIsProtectedByTransactionalDeletionRecheck()
    {
        await using var f = await Fixture.Create();
        var deletion = f.Get<ITradingSetupDeletionStore>();
        Assert.False(await deletion.HasReferencesAsync(f.Setup.Id));
        var notebook = f.Get<INotebookService>();
        var note = (await notebook.ExecuteAsync(new CreateNotebookNote(null, "Synthetic"))).Note!;
        Assert.Equal(NotebookWriteStatus.Success, (await notebook.ExecuteAsync(new AddNotebookLink(note.Id, note.Version,
            new(NotebookTargetKind.TradingSetup, f.Setup.Id, f.Setup.Name)))).Status);
        await Assert.ThrowsAsync<TradingSetupDeleteBlockedException>(() => deletion.DeleteAsync(f.Setup.Id));
        Assert.NotNull(await f.Get<ITradingSetupStore>().GetByIdAsync(f.Setup.Id));
    }
}
