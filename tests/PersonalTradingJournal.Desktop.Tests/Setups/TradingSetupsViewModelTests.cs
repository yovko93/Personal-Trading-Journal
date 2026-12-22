using PersonalTradingJournal.Application.Setups;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Setups;
using PersonalTradingJournal.Domain.Setups;

namespace PersonalTradingJournal.Desktop.Tests.Setups;

public sealed class TradingSetupsViewModelTests
{
    private static readonly DateTimeOffset Timestamp = new(2026, 9, 8, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void WorkspaceHasNoStatusCommandsOrBusyState()
    {
        Assert.Null(typeof(TradingSetupsViewModel).GetProperty("ToggleActiveCommand"));
        Assert.Null(typeof(TradingSetupsViewModel).GetProperty("IsChangingStatus"));
    }

    [Fact]
    public async Task InitialLoadShowsActiveAndInactiveOnlyOnce()
    {
        TradingSetupListItem[] rows = [Item(true), Item(false)]; var reader = new FakeTradingSetupReader(); reader.EnqueueResult(rows);
        TradingSetupsViewModel vm = Create(reader); await vm.EnsureLoadedAsync(); await vm.EnsureLoadedAsync();
        Assert.Same(rows, vm.TradingSetups); Assert.Contains(vm.TradingSetups, x => !x.IsActive); Assert.Equal(1, reader.CallCount);
    }

    [Fact]
    public async Task LoadFailureIsSafeAndRetainsRows()
    {
        TradingSetupListItem[] rows = [Item(true)]; var reader = new FakeTradingSetupReader();
        reader.EnqueueResult(rows); reader.EnqueueException(new IOException("secret")); var vm = Create(reader);
        await vm.EnsureLoadedAsync(); await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Same(rows, vm.TradingSetups); Assert.Equal("Trading setups could not be loaded.", vm.ListErrorMessage);
    }

    [Fact]
    public void ShowAndCancelResetDraft()
    {
        var vm = Create(); vm.NameText = "old"; vm.DescriptionText = "old"; vm.ShowCreateCommand.Execute(null);
        Assert.True(vm.IsCreateFormVisible); Assert.Empty(vm.NameText);
        vm.NameText = "new"; vm.DescriptionText = "description"; vm.CancelCreateCommand.Execute(null);
        Assert.False(vm.IsCreateFormVisible); Assert.Empty(vm.NameText); Assert.Empty(vm.DescriptionText);
    }

    [Fact]
    public async Task BlankNameBlocksCreate()
    {
        var store = new FakeTradingSetupStore(); var vm = Create(store: store); vm.ShowCreateCommand.Execute(null); vm.NameText = " ";
        await vm.CreateCommand.ExecuteAsync(null);
        Assert.Equal("Name is required.", vm.ValidationErrorMessage); Assert.True(vm.IsNameInvalid); Assert.Equal(0, store.AddCallCount);
        vm.NameText = "ORB";
        Assert.False(vm.IsNameInvalid); Assert.Null(vm.ValidationErrorMessage);
    }

    [Fact]
    public void CreateCommandRequiresNonBlankName()
    {
        var vm = Create();

        vm.ShowCreateCommand.Execute(null);
        Assert.False(vm.CreateCommand.CanExecute(null));

        vm.NameText = "ORB";
        Assert.True(vm.CreateCommand.CanExecute(null));

        vm.NameText = " ";
        Assert.False(vm.CreateCommand.CanExecute(null));
    }

    [Fact]
    public async Task CreateUsesInputAndAuthoritativeReloadWithSuccess()
    {
        TradingSetupListItem[] rows = [Item(true)]; var reader = new FakeTradingSetupReader(); reader.EnqueueResult(rows);
        var store = new FakeTradingSetupStore(); var vm = Create(reader, store); vm.ShowCreateCommand.Execute(null);
        vm.NameText = "  ORB  "; vm.DescriptionText = "  Opening range  "; await vm.CreateCommand.ExecuteAsync(null);
        Assert.Equal("ORB", store.Setup?.Name); Assert.Equal("Opening range", store.Setup?.Description);
        Assert.Same(rows, vm.TradingSetups); Assert.Equal("Trading setup created.", vm.SuccessMessage);
        Assert.False(vm.IsCreateFormVisible); Assert.False(reader.CancellationToken.IsCancellationRequested);
    }

    [Fact]
    public async Task DuplicateUsesStableMessage()
    {
        var checker = new FakeTradingSetupNameChecker { Exists = true }; var vm = Create(checker: checker);
        vm.ShowCreateCommand.Execute(null); vm.NameText = "ORB"; await vm.CreateCommand.ExecuteAsync(null);
        Assert.Equal(CreateTradingSetupUseCase.DuplicateNameMessage, vm.ValidationErrorMessage); Assert.True(vm.IsCreateFormVisible);
    }

    [Fact]
    public async Task CreateReloadFailureRemainsSuccess()
    {
        var reader = new FakeTradingSetupReader(); reader.EnqueueException(new IOException("read")); var vm = Create(reader);
        vm.ShowCreateCommand.Execute(null); vm.NameText = "CRT"; await vm.CreateCommand.ExecuteAsync(null);
        Assert.Equal("Trading setup created.", vm.SuccessMessage); Assert.Equal("Trading setups could not be loaded.", vm.ListErrorMessage);
        Assert.Null(vm.SaveErrorMessage);
    }

    [Fact]
    public async Task ViewLoadsDetailsAndEditPrepopulatesWhileCancelDoesNotPersist()
    {
        TradingSetupDetails details = Details();
        var reader = new FakeTradingSetupReader { DetailsToReturn = details };
        var store = new FakeTradingSetupStore
        {
            Setup = TradingSetup.Rehydrate(
                details.Id, details.Name, details.Description, details.IsActive,
                details.CreatedAtUtc, details.UpdatedAtUtc),
        };
        TradingSetupsViewModel vm = Create(reader, store);

        await vm.ViewCommand.ExecuteAsync(details.Id);
        Assert.Same(details, vm.SelectedTradingSetup);
        Assert.False(vm.IsEditFormVisible);

        await vm.EditCommand.ExecuteAsync(details.Id);
        Assert.True(vm.IsEditFormVisible);
        Assert.Equal(details.Name, vm.EditNameText);
        Assert.Equal(details.Description, vm.EditDescriptionText);

        vm.EditNameText = "Changed";
        vm.CancelEditCommand.Execute(null);
        Assert.False(vm.IsEditFormVisible);
        Assert.Equal(0, store.UpdateCallCount);
    }

    [Fact]
    public async Task EditImagesGuardRemovalAndKeepDraftUntilSaveOrCancel()
    {
        var setup = Details();
        var images = new SetupExampleViewTests.Images();
        var keep = await images.AddAsync(setup.Id, "entry.png", [1], "5m", default);
        var remove = await images.AddAsync(setup.Id, "exit.png", [1], null, default);
        var dialogs = new FakeDialogService();
        var reader = new FakeTradingSetupReader { DetailsToReturn = setup };
        reader.EnqueueResult([Item(setup.Id, setup.Name, true)]);
        var store = new FakeTradingSetupStore { Setup = TradingSetup.Rehydrate(setup.Id, setup.Name, setup.Description,
            setup.IsActive, setup.CreatedAtUtc, setup.UpdatedAtUtc) };
        var vm = Create(reader, store, dialog: dialogs, examples: images, viewer: images);
        await vm.EditCommand.ExecuteAsync(setup.Id);
        var draft = vm.StagedExamples.Single(item => item.Saved?.Id == remove.Id);
        vm.RemoveStagedCommand.Execute(draft);
        Assert.True(dialogs.ConfirmationRequest!.IsDestructive);
        Assert.Contains(draft, vm.StagedExamples);
        dialogs.ConfirmationResult = true;
        vm.RemoveStagedCommand.Execute(draft);
        Assert.Single(vm.StagedExamples).Timeframe = "1h";
        await vm.StageExamplesCommand.ExecuteAsync(null);
        vm.CancelEditCommand.Execute(null);
        Assert.Null(vm.SelectedTradingSetup);
        Assert.Empty(vm.StagedExamples);
        Assert.Equal(new[] { keep, remove }, images.Rows);

        await vm.EditCommand.ExecuteAsync(setup.Id);
        vm.RemoveStagedCommand.Execute(vm.StagedExamples.Single(item => item.Saved?.Id == remove.Id));
        Assert.Single(vm.StagedExamples).Timeframe = null;
        await vm.StageExamplesCommand.ExecuteAsync(null);
        images.FailSave = true;
        await vm.SaveChangesCommand.ExecuteAsync(null);
        Assert.True(vm.IsEditFormVisible);
        Assert.Equal(3, vm.StagedExamples.Count);
        Assert.Equal(new[] { keep, remove }, images.Rows);
        images.FailSave = false;
        await vm.SaveChangesCommand.ExecuteAsync(null);
        Assert.False(vm.IsEditFormVisible);
        Assert.Empty(vm.StagedExamples);
        Assert.Equal(3, vm.ExampleCards.Count);
        Assert.Null(images.Rows.Single(item => item.Id == keep.Id).Timeframe);
        Assert.DoesNotContain(images.Rows, item => item.Id == remove.Id);
    }

    [Fact]
    public async Task SaveUpdateNormalizesRefreshesListAndExitsEdit()
    {
        TradingSetupDetails details = Details();
        var reader = new FakeTradingSetupReader { DetailsToReturn = details };
        reader.EnqueueResult([Item(details.Id, "Renamed", true)]);
        var store = new FakeTradingSetupStore
        {
            Setup = TradingSetup.Rehydrate(
                details.Id, details.Name, details.Description, details.IsActive,
                details.CreatedAtUtc, details.UpdatedAtUtc),
        };
        TradingSetupsViewModel vm = Create(reader, store);
        await vm.EditCommand.ExecuteAsync(details.Id);
        vm.EditNameText = "  Renamed  ";
        vm.EditDescriptionText = "   ";

        await vm.SaveChangesCommand.ExecuteAsync(null);

        Assert.Equal(1, store.UpdateCallCount);
        Assert.Equal("Renamed", store.Setup?.Name);
        Assert.Null(store.Setup?.Description);
        Assert.False(vm.IsEditFormVisible);
        Assert.Equal("Trading setup updated.", vm.SuccessMessage);
    }

    [Fact]
    public async Task EditValidationUsesFieldStateAndDoesNotPersist()
    {
        TradingSetupDetails details = Details();
        var reader = new FakeTradingSetupReader { DetailsToReturn = details };
        var store = new FakeTradingSetupStore
        {
            Setup = TradingSetup.Rehydrate(
                details.Id, details.Name, details.Description, true,
                details.CreatedAtUtc, details.UpdatedAtUtc),
        };
        TradingSetupsViewModel vm = Create(reader, store);
        await vm.EditCommand.ExecuteAsync(details.Id);
        vm.EditNameText = " ";

        await vm.SaveChangesCommand.ExecuteAsync(null);

        Assert.True(vm.IsEditNameInvalid);
        Assert.Equal("Name is required.", vm.EditErrorMessage);
        Assert.Equal(0, store.UpdateCallCount);
    }

    [Fact]
    public async Task DeleteRequestsDestructiveConfirmationAndCancelDoesNotDelete()
    {
        TradingSetupDetails details = Details();
        var dialog = new FakeDialogService { ConfirmationResult = false };
        var deletionStore = new FakeTradingSetupDeletionStore();
        TradingSetupsViewModel vm = Create(
            deletionStore: deletionStore,
            dialog: dialog);

        await vm.DeleteCommand.ExecuteAsync(details.Id);

        Assert.Equal("Delete trading setup?", dialog.ConfirmationRequest?.Title);
        Assert.True(dialog.ConfirmationRequest?.IsDestructive);
        Assert.Equal(0, deletionStore.DeleteCallCount);
    }

    [Fact]
    public async Task ReferencedDeleteExplainsHistoricalLinkProtection()
    {
        TradingSetupDetails details = Details();
        var store = new FakeTradingSetupStore
        {
            Setup = TradingSetup.Rehydrate(
                details.Id, details.Name, details.Description, true,
                details.CreatedAtUtc, details.UpdatedAtUtc),
        };
        var dialog = new FakeDialogService { ConfirmationResult = true };
        var deletionStore = new FakeTradingSetupDeletionStore { HasTrades = true };
        TradingSetupsViewModel vm = Create(
            store: store,
            deletionStore: deletionStore,
            dialog: dialog);

        await vm.DeleteCommand.ExecuteAsync(details.Id);

        Assert.Equal("Cannot delete trading setup", dialog.InformationRequest?.Title);
        Assert.Contains("links", dialog.InformationRequest?.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Deactivate", dialog.InformationRequest!.Message, StringComparison.Ordinal);
        Assert.Equal(0, deletionStore.DeleteCallCount);
    }

    [Fact]
    public async Task SuccessfulDeleteClearsSelectionAndRefreshesAuthoritativeList()
    {
        TradingSetupDetails details = Details();
        var reader = new FakeTradingSetupReader { DetailsToReturn = details };
        reader.EnqueueResult([]);
        var store = new FakeTradingSetupStore
        {
            Setup = TradingSetup.Rehydrate(
                details.Id, details.Name, details.Description, true,
                details.CreatedAtUtc, details.UpdatedAtUtc),
        };
        var dialog = new FakeDialogService { ConfirmationResult = true };
        var deletionStore = new FakeTradingSetupDeletionStore();
        TradingSetupsViewModel vm = Create(reader, store,
            deletionStore: deletionStore, dialog: dialog);
        await vm.ViewCommand.ExecuteAsync(details.Id);

        await vm.DeleteCommand.ExecuteAsync(details.Id);

        Assert.Equal(1, deletionStore.DeleteCallCount);
        Assert.Null(vm.SelectedTradingSetup);
        Assert.False(vm.IsEditFormVisible);
        Assert.Empty(vm.TradingSetups);
        Assert.Equal("Trading setup deleted.", vm.SuccessMessage);
    }

    [Fact]
    public async Task DeleteBusyStateGatesOtherMutations()
    {
        TradingSetupDetails details = Details();
        var store = new FakeTradingSetupStore
        {
            Setup = TradingSetup.Rehydrate(
                details.Id, details.Name, details.Description, true,
                details.CreatedAtUtc, details.UpdatedAtUtc),
        };
        var deletionStore = new BlockingDeletionStore();
        TradingSetupsViewModel vm = Create(
            store: store,
            deletionStore: deletionStore,
            dialog: new FakeDialogService { ConfirmationResult = true });

        Task deleting = vm.DeleteCommand.ExecuteAsync(details.Id);
        await deletionStore.Started.Task;

        Assert.True(vm.IsDeleting);
        Assert.False(vm.ViewCommand.CanExecute(Guid.NewGuid()));

        deletionStore.Complete();
        await deleting;
    }

    [Fact]
    public async Task LoadingGatesMutations()
    {
        var reader = new BlockingReader(); var vm = new TradingSetupsViewModel(reader,
            new CreateTradingSetupUseCase(new FakeTradingSetupStore(), new FakeTradingSetupNameChecker(), new FixedTimeProvider()),
            new GetTradingSetupDetailsUseCase(reader),
            new UpdateTradingSetupUseCase(new FakeTradingSetupStore(), new FakeTradingSetupNameChecker(), new FixedTimeProvider()),
            new DeleteTradingSetupUseCase(new FakeTradingSetupStore(), new FakeTradingSetupDeletionStore()),
            new FakeDialogService());
        Task load = vm.EnsureLoadedAsync(); await reader.Started.Task;
        Assert.True(vm.IsLoading); Assert.False(vm.ShowCreateCommand.CanExecute(null));
        reader.Complete([]); await load;
    }

    [Fact]
    public async Task TradeChangeDuringCatalogReadCannotCacheOldCounts()
    {
        var reader = new FakeTradingSetupReader();
        var row = Item(true);
        var pending = new TaskCompletionSource<IReadOnlyList<TradingSetupListItem>>(TaskCreationOptions.RunContinuationsAsynchronously);
        reader.EnqueuePending(pending.Task);
        reader.EnqueueResult([row with { TradeCount = 1 }]);
        var vm = Create(reader);
        var loading = vm.EnsureLoadedAsync();
        vm.InvalidateCatalog();
        pending.SetResult([row]);
        await loading;
        await vm.EnsureLoadedAsync();
        Assert.Equal(1, Assert.Single(vm.TradingSetups).TradeCount);
        Assert.Equal(2, reader.CallCount);
    }

    [Fact]
    public async Task RefreshCancellationPropagatesToReader()
    {
        var reader = new BlockingReader();
        var vm = new TradingSetupsViewModel(reader,
            new CreateTradingSetupUseCase(new FakeTradingSetupStore(), new FakeTradingSetupNameChecker(), new FixedTimeProvider()),
            new GetTradingSetupDetailsUseCase(reader),
            new UpdateTradingSetupUseCase(new FakeTradingSetupStore(), new FakeTradingSetupNameChecker(), new FixedTimeProvider()),
            new DeleteTradingSetupUseCase(new FakeTradingSetupStore(), new FakeTradingSetupDeletionStore()),
            new FakeDialogService());

        Task refresh = vm.RefreshCommand.ExecuteAsync(null);
        await reader.Started.Task;
        vm.RefreshCommand.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => refresh);
    }

    [Fact]
    public async Task CatalogSearchPaginatesAndMatchesUnicodeInDescription()
    {
        var reader = new FakeTradingSetupReader();
        var rows = Enumerable.Range(0, 1000).Select(n => Item(Guid.NewGuid(), $"Setup {n}", true)).ToArray();
        rows[^1] = rows[^1] with { Description = "Пробив" };
        reader.EnqueueResult(rows);
        var vm = Create(reader);
        await vm.EnsureLoadedAsync();
        Assert.Equal(25, vm.VisibleRows.Count);
        vm.NextPageCommand.Execute(null);
        Assert.Equal(rows[25], vm.VisibleRows[0]);
        vm.Search = " ПРОБИВ ";
        Assert.Equal(rows[^1], Assert.Single(vm.VisibleRows));
        vm.Search = "absent";
        Assert.True(vm.NoMatches);
        vm.ClearSearchCommand.Execute(null);
        Assert.Equal(rows[0], vm.VisibleRows[0]);
        Assert.Equal(1, reader.CallCount);
    }

    [Fact]
    public async Task ValidationRetainsPastedTextAndAllowsBoundaryLengths()
    {
        var store = new FakeTradingSetupStore();
        var vm = Create(store: store);
        vm.ShowCreateCommand.Execute(null);
        vm.EditorName = new string('A', 129);
        vm.EditorDescription = new string('D', 2001);
        await vm.EditorSave.ExecuteAsync(null);
        Assert.Equal("Name", vm.FocusTarget);
        Assert.Equal(129, vm.EditorName.Length);
        vm.EditorName = new string('A', 128);
        await vm.EditorSave.ExecuteAsync(null);
        Assert.True(vm.InvalidDescription);
        Assert.Equal("Description", vm.FocusTarget);
        Assert.Equal(2001, vm.EditorDescription.Length);
        Assert.Equal(0, store.AddCallCount);
        vm.EditorDescription = new string('D', 2000);
        await vm.EditorSave.ExecuteAsync(null);
        Assert.Equal(1, store.AddCallCount);
    }

    [Fact]
    public async Task RefreshKeepsUnsavedTextAndAllowsRecoveryOfNewUploadsOnly()
    {
        var setup = Details();
        var reader = new FakeTradingSetupReader { DetailsToReturn = setup };
        var images = new SetupExampleViewTests.Images();
        await images.AddAsync(setup.Id, "original.png", [1], "5m", default);
        var vm = Create(reader, examples: images, viewer: images);
        await vm.EditCommand.ExecuteAsync(setup.Id);
        Assert.True(vm.CanLeave());
        vm.StagedExamples[0].Timeframe = "1h";
        Assert.False(vm.CanLeave());
        await vm.StageExamplesCommand.ExecuteAsync(null);
        vm.EditorDescription = "draft";
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.True(vm.Missing);
        Assert.True(vm.IsEditFormVisible);
        Assert.Equal(3, vm.StagedExamples.Count);
        vm.RecoverCommand.Execute(null);
        Assert.True(vm.IsCreateFormVisible);
        Assert.Equal("draft", vm.EditorDescription);
        Assert.Equal(2, vm.StagedExamples.Count);
        Assert.All(vm.StagedExamples, item => Assert.NotNull(item.Upload));
    }

    [Fact]
    public async Task ConflictingEditsAreRetainedAndReloadRequiresConsent()
    {
        var setup = Details();
        var reader = new FakeTradingSetupReader { DetailsToReturn = setup };
        var dialogs = new FakeDialogService();
        var store = new FakeTradingSetupStore { Setup = TradingSetup.Rehydrate(setup.Id, "Other", null, true, Timestamp, Timestamp) };
        var vm = Create(reader, store, dialog: dialogs);
        await vm.EditCommand.ExecuteAsync(setup.Id);
        vm.EditorName = "Mine";
        await vm.EditorSave.ExecuteAsync(null);
        Assert.True(vm.Conflict);
        Assert.Equal(0, store.UpdateCallCount);
        reader.DetailsToReturn = setup with { Name = "Other" };
        await vm.ReloadEditorCommand.ExecuteAsync(null);
        Assert.Equal("Mine", vm.EditorName);
        Assert.Equal("Error", vm.FocusTarget);
        dialogs.ConfirmationResult = true;
        await vm.ReloadEditorCommand.ExecuteAsync(null);
        Assert.Equal("Other", vm.EditorName);
        Assert.False(vm.Conflict);
    }

    [Fact]
    public async Task GalleryLimitsWorkAndIgnoresLateThumbnailsAfterSwitch()
    {
        var first = Details();
        var second = Details();
        var reader = new FakeTradingSetupReader { DetailsToReturn = first };
        var images = new SetupExampleViewTests.Images();
        for (int i = 0; i < 30; i++) await images.AddAsync(first.Id, $"chart{i}.png", [1], null, default);
        await images.AddAsync(second.Id, "other.png", [2], null, default);
        var pending = new TaskCompletionSource<System.Windows.Media.ImageSource>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = new List<CancellationToken>();
        images.ReadThumbnail = token => { calls.Add(token); return pending.Task; };
        var vm = Create(reader, examples: images, viewer: images);
        await vm.ViewCommand.ExecuteAsync(first.Id);
        var old = vm.ThumbnailLoad;
        var oldCards = vm.ExampleCards;
        Assert.Equal(30, oldCards.Count);
        Assert.Equal(3, calls.Count);
        reader.DetailsToReturn = second;
        images.ReadThumbnail = _ => throw new IOException("broken");
        await vm.ViewCommand.ExecuteAsync(second.Id);
        Assert.All(calls, token => Assert.True(token.IsCancellationRequested));
        pending.SetResult(images.Thumbnail);
        await Task.WhenAll(old, vm.ThumbnailLoad);
        Assert.All(oldCards, card => Assert.Null(card.Thumbnail));
        var current = Assert.Single(vm.ExampleCards);
        Assert.True(current.Failed);
        Assert.Equal(second.Id, current.Example.SetupId);
        images.ReadThumbnail = null;
        await vm.RetryThumbnailCommand.ExecuteAsync(current);
        Assert.False(current.Failed);
        Assert.Same(images.Thumbnail, current.Thumbnail);
    }

    [Fact]
    public async Task LeavingReleasesDiscardedDraftAndGalleryAndRejectsLateNavigation()
    {
        var setup = Details();
        var reader = new FakeTradingSetupReader { DetailsToReturn = setup };
        var images = new SetupExampleViewTests.Images();
        await images.AddAsync(setup.Id, "before.png", [1], null, default);
        var vm = Create(reader, examples: images, viewer: images);
        await vm.EditCommand.ExecuteAsync(setup.Id);
        await vm.StageExamplesCommand.ExecuteAsync(null);
        vm.Deactivate();
        Assert.Empty(vm.StagedExamples);
        Assert.Empty(vm.ExampleCards);
        Assert.Null(vm.SelectedTradingSetup);
        Assert.False(vm.IsImageFormOpen);

        var pending = new TaskCompletionSource<TradingSetupDetails?>(TaskCreationOptions.RunContinuationsAsynchronously);
        reader.ReadDetails = _ => pending.Task;
        var opening = vm.OpenDetailsByIdAsync(setup.Id);
        vm.Deactivate();
        var another = Details();
        reader.ReadDetails = null;
        reader.DetailsToReturn = another;
        Assert.True(await vm.OpenDetailsByIdAsync(another.Id));
        pending.SetResult(setup);
        Assert.False(await opening);
        Assert.Equal(another, vm.SelectedTradingSetup);
        Assert.Empty(vm.ExampleCards);
    }

    [Fact]
    public async Task ClosingDetailsCancelsSlowOriginalAndIgnoresLateFailure()
    {
        var setup = Details();
        var reader = new FakeTradingSetupReader { DetailsToReturn = setup };
        var images = new SetupExampleViewTests.Images();
        await images.AddAsync(setup.Id, "before.png", [1], null, default);
        var pending = new TaskCompletionSource<System.Windows.Media.ImageSource>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken read = default;
        images.ReadOriginal = token => { read = token; return pending.Task; };
        var vm = Create(reader, examples: images, viewer: images);
        await vm.ViewCommand.ExecuteAsync(setup.Id);
        var preview = vm.ViewExampleCommand.ExecuteAsync(Assert.Single(vm.ExampleCards));
        Assert.True(vm.CanLeave());
        Assert.True(vm.CloseDetailsCommand.CanExecute(null));
        vm.CloseDetailsCommand.Execute(null);
        Assert.True(read.IsCancellationRequested);
        pending.SetException(new IOException());
        await preview;
        Assert.Null(vm.Preview);
        Assert.Null(vm.ActionErrorMessage);
    }

    [Fact]
    public async Task PendingImageSaveLocksEditorAndRetainsDraftOnFailure()
    {
        var setup = Details();
        var reader = new FakeTradingSetupReader { DetailsToReturn = setup };
        var store = new FakeTradingSetupStore
        {
            Setup = TradingSetup.Rehydrate(setup.Id, setup.Name, setup.Description, true, Timestamp, Timestamp)
        };
        var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var images = new SetupExampleViewTests.Images { PendingUpdate = pending.Task };
        var vm = Create(reader, store, examples: images, viewer: images);
        await vm.EditCommand.ExecuteAsync(setup.Id);
        await vm.StageExamplesCommand.ExecuteAsync(null);
        vm.StagedExamples[0].Timeframe = "1h";
        var save = vm.EditorSave.ExecuteAsync(null);
        Assert.False(vm.EditorEnabled);
        Assert.False(vm.CanLeave());
        Assert.False(vm.EditorCancel.CanExecute(null));
        Assert.False(vm.RefreshCommand.CanExecute(null));
        Assert.False(vm.RemoveStagedCommand.CanExecute(vm.StagedExamples[0]));
        pending.SetException(new IOException());
        await save;
        Assert.True(vm.EditorEnabled);
        Assert.True(vm.IsEditFormVisible);
        Assert.Equal("1h", vm.StagedExamples[0].Timeframe);
        Assert.Equal("Error", vm.FocusTarget);
    }

    [Fact]
    public async Task LegacyDuplicateIsIdentifiableInDeleteConfirmation()
    {
        var setup = Details();
        var row = Item(setup.Id, setup.Name, true) with { HasNameCollision = true };
        var reader = new FakeTradingSetupReader { DetailsToReturn = setup };
        reader.EnqueueResult([row, row with { Id = Guid.NewGuid() }]);
        var dialog = new FakeDialogService();
        var vm = Create(reader, dialog: dialog);
        await vm.EnsureLoadedAsync();
        await vm.ViewCommand.ExecuteAsync(setup.Id);
        Assert.Equal(row.DisplayName, vm.SelectedDisplayName);
        await vm.DeleteCommand.ExecuteAsync(setup.Id);
        Assert.Contains(row.DisplayName, dialog.ConfirmationRequest!.Message);
    }

    internal static TradingSetupsViewModel Create(
        FakeTradingSetupReader? reader = null,
        FakeTradingSetupStore? store = null,
        FakeTradingSetupNameChecker? checker = null,
        ITradingSetupDeletionStore? deletionStore = null,
        FakeDialogService? dialog = null, ISetupExampleStore? examples = null,
        Desktop.Screenshots.IWorkspaceImageViewer? viewer = null)
    {
        reader ??= new(); store ??= new(); checker ??= new();
        deletionStore ??= new FakeTradingSetupDeletionStore(); dialog ??= new();
        var time = new FixedTimeProvider();
        return new(
            reader,
            new CreateTradingSetupUseCase(store, checker, time, examples),
            new GetTradingSetupDetailsUseCase(reader),
            new UpdateTradingSetupUseCase(store, checker, time, examples),
            new DeleteTradingSetupUseCase(store, deletionStore),
            dialog, examples, viewer);
    }
    private static TradingSetupListItem Item(bool active) =>
        Item(Guid.NewGuid(), active ? "Active" : "Inactive", active);
    private static TradingSetupListItem Item(Guid id, string name, bool active) =>
        new(id, name, null, active, Timestamp, Timestamp);
    private static TradingSetupDetails Details() =>
        new(Guid.NewGuid(), "Silver Bullet", "Timed model", true, Timestamp, Timestamp);
    private sealed class BlockingReader : ITradingSetupReader
    {
        private readonly TaskCompletionSource<IReadOnlyList<TradingSetupListItem>> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<IReadOnlyList<TradingSetupListItem>> GetAllAsync(CancellationToken token = default)
        { Started.TrySetResult(); return _result.Task.WaitAsync(token); }
        public Task<TradingSetupDetails?> GetByIdAsync(Guid setupId, CancellationToken token = default) =>
            Task.FromResult<TradingSetupDetails?>(null);
        public void Complete(IReadOnlyList<TradingSetupListItem> rows) => _result.TrySetResult(rows);
    }

    private sealed class BlockingDeletionStore : ITradingSetupDeletionStore
    {
        private readonly TaskCompletionSource _completion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Started { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<bool> HasReferencesAsync(
            Guid setupId,
            CancellationToken cancellationToken = default) => Task.FromResult(false);
        public async Task DeleteAsync(
            Guid setupId,
            CancellationToken cancellationToken = default)
        {
            Started.TrySetResult();
            await _completion.Task.WaitAsync(cancellationToken);
        }
        public void Complete() => _completion.TrySetResult();
    }
}
