using PersonalTradingJournal.Application.Mistakes;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Mistakes;
using PersonalTradingJournal.Domain.Mistakes;

namespace PersonalTradingJournal.Desktop.Tests.Mistakes;

public sealed class TradingMistakesViewModelTests
{
    private static readonly DateTimeOffset Timestamp = new(2026, 9, 8, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void NoStatusCommandsOrBusyStateRemainOnTheWorkspace()
    {
        Assert.Null(typeof(TradingMistakesViewModel).GetProperty("ToggleActiveCommand"));
        Assert.Null(typeof(TradingMistakesViewModel).GetProperty("IsChangingStatus"));
    }

    [Fact]
    public async Task InitialLoadShowsActiveAndInactiveOnlyOnce()
    {
        TradingMistakeListItem[] rows = [Item(true), Item(false)]; var reader = new FakeTradingMistakeReader(); reader.EnqueueResult(rows);
        TradingMistakesViewModel viewModel = Create(reader); await viewModel.EnsureLoadedAsync(); await viewModel.EnsureLoadedAsync();
        Assert.Same(rows, viewModel.TradingMistakes); Assert.Contains(viewModel.TradingMistakes, x => !x.IsActive); Assert.Equal(1, reader.CallCount);
    }

    [Fact]
    public async Task LoadFailureUsesSafeMessageAndRetainsRows()
    {
        TradingMistakeListItem[] rows = [Item(true)]; var reader = new FakeTradingMistakeReader();
        reader.EnqueueResult(rows); reader.EnqueueException(new IOException("secret")); TradingMistakesViewModel viewModel = Create(reader);
        await viewModel.EnsureLoadedAsync(); await viewModel.RefreshCommand.ExecuteAsync(null);
        Assert.Same(rows, viewModel.TradingMistakes); Assert.Equal("Trading mistakes could not be loaded.", viewModel.ListErrorMessage);
    }

    [Fact]
    public void ShowAndCancelResetDraftAndVisibility()
    {
        TradingMistakesViewModel viewModel = Create(); viewModel.NameText = "old"; viewModel.DescriptionText = "old";
        viewModel.ShowCreateCommand.Execute(null); Assert.True(viewModel.IsCreateFormVisible); Assert.Empty(viewModel.NameText);
        viewModel.NameText = "new"; viewModel.DescriptionText = "description"; viewModel.CancelCreateCommand.Execute(null);
        Assert.False(viewModel.IsCreateFormVisible); Assert.Empty(viewModel.NameText); Assert.Empty(viewModel.DescriptionText);
    }

    [Fact]
    public async Task BlankNameBlocksCreate()
    {
        var store = new FakeTradingMistakeStore(); TradingMistakesViewModel viewModel = Create(store: store);
        viewModel.ShowCreateCommand.Execute(null); viewModel.NameText = " "; await viewModel.CreateCommand.ExecuteAsync(null);
        Assert.Equal("Name is required.", viewModel.ValidationErrorMessage); Assert.True(viewModel.IsNameInvalid); Assert.Equal(0, store.AddCalls);
        viewModel.NameText = "FOMO";
        Assert.False(viewModel.IsNameInvalid); Assert.Null(viewModel.ValidationErrorMessage);
    }

    [Fact]
    public void CreateCommandRequiresNonBlankName()
    {
        TradingMistakesViewModel viewModel = Create();

        viewModel.ShowCreateCommand.Execute(null);
        Assert.False(viewModel.CreateCommand.CanExecute(null));

        viewModel.NameText = "FOMO";
        Assert.True(viewModel.CreateCommand.CanExecute(null));

        viewModel.NameText = " ";
        Assert.False(viewModel.CreateCommand.CanExecute(null));
    }

    [Fact]
    public async Task CreateUsesInputAndAuthoritativeReloadWithSuccess()
    {
        TradingMistakeListItem[] rows = [Item(true)]; var reader = new FakeTradingMistakeReader(); reader.EnqueueResult(rows);
        var store = new FakeTradingMistakeStore(); TradingMistakesViewModel viewModel = Create(reader, store);
        viewModel.ShowCreateCommand.Execute(null); viewModel.NameText = "  FOMO  "; viewModel.DescriptionText = "  Early entry  ";
        await viewModel.CreateCommand.ExecuteAsync(null);
        Assert.Equal("FOMO", store.Mistake?.Name); Assert.Equal("Early entry", store.Mistake?.Description); Assert.Same(rows, viewModel.TradingMistakes);
        Assert.Equal("Trading mistake created.", viewModel.SuccessMessage); Assert.False(viewModel.IsCreateFormVisible); Assert.False(reader.Token.IsCancellationRequested);
    }

    [Fact]
    public async Task DuplicateUsesStableMessage()
    {
        var checker = new FakeTradingMistakeNameChecker { Exists = true }; TradingMistakesViewModel viewModel = Create(checker: checker);
        viewModel.ShowCreateCommand.Execute(null); viewModel.NameText = "FOMO"; await viewModel.CreateCommand.ExecuteAsync(null);
        Assert.Equal(CreateTradingMistakeUseCase.DuplicateNameMessage, viewModel.ValidationErrorMessage); Assert.True(viewModel.IsCreateFormVisible);
    }

    [Fact]
    public async Task CreateReloadFailureRemainsSuccessfulWrite()
    {
        var reader = new FakeTradingMistakeReader(); reader.EnqueueException(new IOException("read")); TradingMistakesViewModel viewModel = Create(reader);
        viewModel.ShowCreateCommand.Execute(null); viewModel.NameText = "FOMO"; await viewModel.CreateCommand.ExecuteAsync(null);
        Assert.Equal("Trading mistake created.", viewModel.SuccessMessage); Assert.Equal("Trading mistakes could not be loaded.", viewModel.ListErrorMessage);
        Assert.Null(viewModel.SaveErrorMessage);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ViewLoadsDetailsAndEditPrepopulatesWhileCancelDoesNotPersist(bool fromView)
    {
        TradingMistakeDetails details = Details();
        var reader = new FakeTradingMistakeReader { DetailsToReturn = details };
        var store = new FakeTradingMistakeStore
        {
            Mistake = TradingMistake.Rehydrate(
                details.Id, details.Name, details.Description, details.IsActive,
                details.CreatedAtUtc, details.UpdatedAtUtc),
        };
        TradingMistakesViewModel viewModel = Create(reader, store);

        if (fromView)
        {
            await viewModel.ViewCommand.ExecuteAsync(details.Id);
            Assert.Same(details, viewModel.SelectedTradingMistake);
        }
        Assert.False(viewModel.IsEditFormVisible);

        await viewModel.EditCommand.ExecuteAsync(details.Id);
        Assert.True(viewModel.IsEditFormVisible);
        Assert.Equal(details.Name, viewModel.EditNameText);
        Assert.Equal(details.Description, viewModel.EditDescriptionText);

        viewModel.EditNameText = "Changed";
        viewModel.EditDescriptionText = "Unsaved";
        viewModel.CancelEditCommand.Execute(null);
        Assert.Null(viewModel.SelectedTradingMistake);
        Assert.Empty(viewModel.EditNameText);
        Assert.Empty(viewModel.EditDescriptionText);
        Assert.Equal(details.Name, store.Mistake.Name);
        Assert.Equal(details.Description, store.Mistake.Description);
        Assert.Equal(details.UpdatedAtUtc, store.Mistake.UpdatedAtUtc);
        Assert.False(viewModel.IsEditFormVisible);
        Assert.Equal(0, store.UpdateCalls);
    }

    [Fact]
    public async Task SaveUpdateNormalizesRefreshesListAndExitsEdit()
    {
        TradingMistakeDetails details = Details();
        var reader = new FakeTradingMistakeReader { DetailsToReturn = details };
        reader.EnqueueResult([Item(details.Id, "Renamed", true)]);
        var store = new FakeTradingMistakeStore
        {
            Mistake = TradingMistake.Rehydrate(
                details.Id, details.Name, details.Description, details.IsActive,
                details.CreatedAtUtc, details.UpdatedAtUtc),
        };
        TradingMistakesViewModel viewModel = Create(reader, store);
        await viewModel.EditCommand.ExecuteAsync(details.Id);
        viewModel.EditNameText = "  Renamed  ";
        viewModel.EditDescriptionText = "   ";

        await viewModel.SaveChangesCommand.ExecuteAsync(null);

        Assert.Equal(1, store.UpdateCalls);
        Assert.Equal("Renamed", store.Mistake?.Name);
        Assert.Null(store.Mistake?.Description);
        Assert.False(viewModel.IsEditFormVisible);
        Assert.Equal("Trading mistake updated.", viewModel.SuccessMessage);
    }

    [Fact]
    public async Task EditValidationUsesFieldStateAndDoesNotPersist()
    {
        TradingMistakeDetails details = Details();
        var reader = new FakeTradingMistakeReader { DetailsToReturn = details };
        var store = new FakeTradingMistakeStore
        {
            Mistake = TradingMistake.Rehydrate(
                details.Id, details.Name, details.Description, true,
                details.CreatedAtUtc, details.UpdatedAtUtc),
        };
        TradingMistakesViewModel viewModel = Create(reader, store);
        await viewModel.EditCommand.ExecuteAsync(details.Id);
        viewModel.EditNameText = " ";

        await viewModel.SaveChangesCommand.ExecuteAsync(null);

        Assert.True(viewModel.IsEditNameInvalid);
        Assert.Equal("Name is required.", viewModel.EditErrorMessage);
        Assert.Equal(0, store.UpdateCalls);
    }

    [Fact]
    public async Task DeleteRequestsDestructiveConfirmationAndCancelDoesNotDelete()
    {
        TradingMistakeDetails details = Details();
        var dialog = new FakeDialogService { ConfirmationResult = false };
        var deletionStore = new FakeTradingMistakeDeletionStore();
        TradingMistakesViewModel viewModel = Create(
            reader: new FakeTradingMistakeReader { DetailsToReturn = details },
            deletionStore: deletionStore,
            dialog: dialog);

        Assert.False(viewModel.DeleteCommand.CanExecute(details.Id));
        await viewModel.ViewCommand.ExecuteAsync(details.Id);
        await viewModel.DeleteCommand.ExecuteAsync(details.Id);

        Assert.Equal("Delete trading mistake?", dialog.ConfirmationRequest?.Title);
        Assert.True(dialog.ConfirmationRequest?.IsDestructive);
        Assert.Equal(0, deletionStore.DeleteCallCount);
    }

    [Fact]
    public async Task MistakeDeleteRechecksUsageBeforeChoosingTheDialogAndKeepsSelectionOnCancel()
    {
        var target = Item(true);
        var other = Item(false);
        var reader = new FakeTradingMistakeReader { DetailsToReturn = other.ToDetails() };
        reader.EnqueueResult([target, other]);
        var dialog = new FakeDialogService();
        var deletion = new FakeTradingMistakeDeletionStore();
        var vm = Create(reader, deletionStore: deletion, dialog: dialog);
        vm.OpenTrades = _ => throw new InvalidOperationException("The dialog was cancelled.");
        await vm.EnsureLoadedAsync();
        await vm.ViewCommand.ExecuteAsync(other.Id);

        reader.DetailsToReturn = target.ToDetails() with { TradeCount = 1 };
        await vm.DeleteCommand.ExecuteAsync(target.Id);
        Assert.False(dialog.ConfirmationRequest!.IsDestructive);
        Assert.Equal("View trades (1)", dialog.ConfirmationRequest.ConfirmButtonText);
        Assert.Equal(1, vm.TradingMistakes[0].TradeCount);
        Assert.Equal(other.Id, vm.SelectedTradingMistake?.Id);

        reader.DetailsToReturn = target.ToDetails();
        await vm.DeleteCommand.ExecuteAsync(target.Id);
        Assert.True(dialog.ConfirmationRequest.IsDestructive);
        Assert.Equal(0, vm.TradingMistakes[0].TradeCount);
        Assert.Equal(other.Id, vm.SelectedTradingMistake?.Id);
        Assert.Equal(0, deletion.DeleteCallCount);
    }

    [Fact]
    public async Task MistakeDeleteDoesNotPromptAfterFailedReadOrNavigation()
    {
        var row = Item(true);
        var reader = new FakeTradingMistakeReader { DetailsException = new IOException() };
        reader.EnqueueResult([row]);
        var dialog = new FakeDialogService();
        var vm = Create(reader, dialog: dialog);
        await vm.EnsureLoadedAsync();
        await vm.DeleteCommand.ExecuteAsync(row.Id);
        Assert.True(vm.HasActionError);
        Assert.Null(dialog.ConfirmationRequest);

        var pending = new TaskCompletionSource<TradingMistakeDetails?>(TaskCreationOptions.RunContinuationsAsynchronously);
        reader.DetailsException = null;
        reader.PendingDetails = pending.Task;
        var attempt = vm.DeleteCommand.ExecuteAsync(row.Id);
        Assert.True(vm.IsLoadingDetails);
        vm.ResetTransientState();
        pending.SetResult(row.ToDetails());
        await attempt;
        Assert.Null(dialog.ConfirmationRequest);
        Assert.Null(vm.SelectedTradingMistake);
    }

    [Fact]
    public async Task LinkedMistakeDeleteOffersOnlyTheLinkedTradesAndNeverDeletes()
    {
        var row = Item(false) with { TradeCount = 2 };
        var reader = new FakeTradingMistakeReader { DetailsToReturn = row.ToDetails() };
        reader.EnqueueResult([row]);
        var dialog = new FakeDialogService();
        var deletion = new FakeTradingMistakeDeletionStore();
        var vm = Create(reader, deletionStore: deletion, dialog: dialog);
        TradingMistakeDetails? opened = null;
        vm.OpenTrades = details => { opened = details; return Task.CompletedTask; };
        await vm.EnsureLoadedAsync();
        Assert.True(vm.DeleteCommand.CanExecute(row.Id));
        await vm.DeleteCommand.ExecuteAsync(row.Id);
        Assert.Null(opened);
        Assert.Null(vm.SelectedTradingMistake);
        Assert.False(dialog.ConfirmationRequest!.IsDestructive);
        Assert.Contains("2 trades", dialog.ConfirmationRequest.Message);
        Assert.Equal("View trades (2)", dialog.ConfirmationRequest.ConfirmButtonText);
        dialog.ConfirmationResult = true;
        await vm.DeleteCommand.ExecuteAsync(row.Id);
        Assert.Equal(row.Id, opened?.Id);
        Assert.Equal(row.Id, vm.SelectedTradingMistake?.Id);
        Assert.Equal(0, deletion.DeleteCallCount);
        Assert.Single(vm.TradingMistakes);
    }

    [Fact]
    public async Task ReferencedDeleteExplainsHistoricalLinkProtection()
    {
        TradingMistakeDetails details = Details();
        var store = new FakeTradingMistakeStore
        {
            Mistake = TradingMistake.Rehydrate(
                details.Id, details.Name, details.Description, true,
                details.CreatedAtUtc, details.UpdatedAtUtc),
        };
        var dialog = new FakeDialogService { ConfirmationResult = true };
        var deletionStore = new FakeTradingMistakeDeletionStore
        {
            HasTradeMistakes = true,
        };
        TradingMistakesViewModel viewModel = Create(
            reader: new FakeTradingMistakeReader { DetailsToReturn = details },
            store: store,
            deletionStore: deletionStore,
            dialog: dialog);

        await viewModel.ViewCommand.ExecuteAsync(details.Id);
        await viewModel.DeleteCommand.ExecuteAsync(details.Id);

        Assert.Equal("Cannot delete trading mistake", dialog.InformationRequest?.Title);
        Assert.Contains("historical", dialog.InformationRequest?.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Deactivate", dialog.InformationRequest!.Message, StringComparison.Ordinal);
        Assert.Equal(0, deletionStore.DeleteCallCount);
    }

    [Fact]
    public async Task SuccessfulDeleteClearsSelectionAndRefreshesAuthoritativeList()
    {
        TradingMistakeDetails details = Details();
        var reader = new FakeTradingMistakeReader { DetailsToReturn = details };
        reader.EnqueueResult([]);
        var store = new FakeTradingMistakeStore
        {
            Mistake = TradingMistake.Rehydrate(
                details.Id, details.Name, details.Description, true,
                details.CreatedAtUtc, details.UpdatedAtUtc),
        };
        var dialog = new FakeDialogService { ConfirmationResult = true };
        var deletionStore = new FakeTradingMistakeDeletionStore();
        TradingMistakesViewModel viewModel = Create(
            reader, store, deletionStore: deletionStore, dialog: dialog);
        await viewModel.ViewCommand.ExecuteAsync(details.Id);

        await viewModel.DeleteCommand.ExecuteAsync(details.Id);

        Assert.Equal(1, deletionStore.DeleteCallCount);
        Assert.Null(viewModel.SelectedTradingMistake);
        Assert.False(viewModel.IsEditFormVisible);
        Assert.Empty(viewModel.TradingMistakes);
        Assert.Equal("Trading mistake deleted.", viewModel.SuccessMessage);
    }

    [Fact]
    public async Task DeleteBusyStateGatesOtherMutations()
    {
        TradingMistakeDetails details = Details();
        var store = new FakeTradingMistakeStore
        {
            Mistake = TradingMistake.Rehydrate(
                details.Id, details.Name, details.Description, true,
                details.CreatedAtUtc, details.UpdatedAtUtc),
        };
        var deletionStore = new BlockingDeletionStore();
        TradingMistakesViewModel viewModel = Create(
            reader: new FakeTradingMistakeReader { DetailsToReturn = details },
            store: store,
            deletionStore: deletionStore,
            dialog: new FakeDialogService { ConfirmationResult = true });

        await viewModel.ViewCommand.ExecuteAsync(details.Id);
        Task deleting = viewModel.DeleteCommand.ExecuteAsync(details.Id);
        await deletionStore.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(viewModel.IsDeleting);
        Assert.False(viewModel.ViewCommand.CanExecute(Guid.NewGuid()));

        deletionStore.Complete();
        await deleting;
    }

    [Fact]
    public async Task LoadingGatesMutations()
    {
        var reader = new BlockingReader(); TradingMistakesViewModel viewModel = BuildWithBlockingReader(reader);
        Task load = viewModel.EnsureLoadedAsync(); await reader.Started.Task;
        Assert.True(viewModel.IsLoading); Assert.False(viewModel.ShowCreateCommand.CanExecute(null));
        reader.Complete([]); await load;
    }

    [Fact]
    public async Task RefreshCancellationPropagatesToReader()
    {
        var reader = new BlockingReader(); TradingMistakesViewModel viewModel = BuildWithBlockingReader(reader);
        Task refresh = viewModel.RefreshCommand.ExecuteAsync(null); await reader.Started.Task; viewModel.RefreshCommand.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => refresh);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EditorChecksTrimmedLimitsAndLocksDuringDelayedWrite(bool editing)
    {
        var details = Details();
        var reader = new FakeTradingMistakeReader { DetailsToReturn = details };
        var store = new FakeTradingMistakeStore
        {
            Mistake = TradingMistake.Rehydrate(details.Id, details.Name, details.Description,
                details.IsActive, details.CreatedAtUtc, details.UpdatedAtUtc),
            AddException = new IOException(), UpdateException = new IOException()
        };
        var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var vm = Create(reader, store, new FakeTradingMistakeNameChecker { Pending = pending.Task });
        if (editing) await vm.EditCommand.ExecuteAsync(details.Id);
        else vm.ShowCreateCommand.Execute(null);
        vm.EditorName = " ";
        Assert.False(vm.EditorSave.CanExecute(null));
        vm.EditorName = new string('n', 129);
        await vm.EditorSave.ExecuteAsync(null);
        Assert.True(vm.InvalidName);
        Assert.Equal("Name", vm.FocusTarget);
        vm.EditorName = " " + new string('n', 128) + " ";
        vm.EditorDescription = new string('d', 2001);
        await vm.EditorSave.ExecuteAsync(null);
        Assert.True(vm.InvalidDescription);
        Assert.Equal("Description", vm.FocusTarget);
        vm.EditorDescription = new string('d', 2000) + " ";
        Task write = vm.EditorSave.ExecuteAsync(null);
        Assert.False(vm.EditorEnabled);
        Assert.False(vm.CanLeave());
        Assert.False(vm.EditorCancel.CanExecute(null));
        pending.SetResult(false);
        await write;
        Assert.True(vm.EditorEnabled);
        Assert.True(vm.EditorOpen);
        Assert.Equal(128, vm.NameLength);
        Assert.Equal(2000, vm.DescriptionLength);
        Assert.Equal(1, store.AddCalls + store.UpdateCalls);
    }

    [Fact]
    public async Task MistakeDeleteDoesNotDiscardAnotherEditorsChanges()
    {
        var old = Item(true);
        var newer = old with { Description = "Another editor's change" };
        var reader = new FakeTradingMistakeReader { DetailsToReturn = newer.ToDetails() };
        reader.EnqueueResult([old]);
        reader.EnqueueResult([newer]);
        var store = new FakeTradingMistakeStore
        {
            Mistake = TradingMistake.Rehydrate(old.Id, old.Name, newer.Description, true, Timestamp, Timestamp)
        };
        var deletion = new FakeTradingMistakeDeletionStore();
        var vm = Create(reader, store, deletionStore: deletion, dialog: new FakeDialogService { ConfirmationResult = true });
        await vm.EnsureLoadedAsync();
        await vm.DeleteCommand.ExecuteAsync(old.Id);
        Assert.Equal(0, deletion.DeleteCallCount);
        Assert.True(vm.HasActionError);
        Assert.Equal(newer, Assert.Single(vm.TradingMistakes));
    }

    [Fact]
    public async Task MistakeUsageRefreshSurvivesSavingUnchangedEditor()
    {
        var row = Item(true);
        var reader = new FakeTradingMistakeReader { DetailsToReturn = row.ToDetails() };
        reader.EnqueueResult([row]);
        reader.EnqueueResult([row with { TradeCount = 3 }]);
        var store = new FakeTradingMistakeStore
        {
            Mistake = TradingMistake.Rehydrate(row.Id, row.Name, null, true, Timestamp, Timestamp)
        };
        var vm = Create(reader, store);
        await vm.EnsureLoadedAsync();
        await vm.EditCommand.ExecuteAsync(row.Id);
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.False(vm.Conflict);
        await vm.EditorSave.ExecuteAsync(null);
        Assert.Equal(0, store.UpdateCalls);
        Assert.Equal(3, Assert.Single(vm.TradingMistakes).TradeCount);
        Assert.Equal(3, vm.SelectedTradingMistake?.TradeCount);
        Assert.False(vm.DeleteCommand.CanExecute(row.Id));
    }

    [Fact]
    public async Task MistakeDetailsCannotPublishUsageFromBeforeCatalogInvalidation()
    {
        var row = Item(true);
        var pending = new TaskCompletionSource<TradingMistakeDetails?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reader = new FakeTradingMistakeReader { PendingDetails = pending.Task };
        var vm = Create(reader);
        var open = vm.ViewCommand.ExecuteAsync(row.Id);
        vm.InvalidateCatalog();
        var current = row with { TradeCount = 2 };
        reader.EnqueueResult([current]);
        await vm.EnsureLoadedAsync();
        reader.PendingDetails = null;
        reader.DetailsToReturn = current.ToDetails();
        pending.SetResult(row.ToDetails());
        await open;
        Assert.Equal(2, vm.SelectedTradingMistake?.TradeCount);
    }

    [Fact]
    public async Task RefreshUpdatesDetailsButProtectsDraftThroughConflictReloadAndDeletion()
    {
        var saved = Item(true);
        var reader = new FakeTradingMistakeReader { DetailsToReturn = saved.ToDetails() };
        var dialog = new FakeDialogService();
        var vm = Create(reader, dialog: dialog);
        reader.EnqueueResult([saved]);
        await vm.EnsureLoadedAsync();
        await vm.ViewCommand.ExecuteAsync(saved.Id);
        var renamed = saved with { Name = "Renamed", TradeCount = 2 };
        reader.EnqueueResult([renamed]);
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Equal("Renamed", vm.SelectedDisplayName);
        Assert.False(vm.DeleteCommand.CanExecute(saved.Id));
        await vm.DeleteCommand.ExecuteAsync(saved.Id);
        Assert.Null(dialog.ConfirmationRequest);
        reader.DetailsToReturn = renamed.ToDetails();
        await vm.EditCommand.ExecuteAsync(saved.Id);
        vm.EditorDescription = "My draft";
        var newer = renamed with { Description = "Changed" };
        reader.EnqueueResult([newer]);
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.True(vm.Conflict);
        Assert.False(vm.EditorSave.CanExecute(null));
        reader.DetailsToReturn = newer.ToDetails();
        await vm.ReloadEditorCommand.ExecuteAsync(null);
        Assert.Equal("My draft", vm.EditorDescription);
        dialog.ConfirmationResult = true;
        await vm.ReloadEditorCommand.ExecuteAsync(null);
        Assert.False(vm.Conflict);
        Assert.Equal("Changed", vm.EditorDescription);
        vm.EditorDescription = "Keep this";
        reader.EnqueueResult([]);
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.True(vm.Missing);
        vm.RecoverCommand.Execute(null);
        Assert.True(vm.IsCreateFormVisible);
        Assert.Equal("Renamed", vm.EditorName);
        Assert.Equal("Keep this", vm.EditorDescription);
    }

    [Fact]
    public async Task MistakeCatalogIgnoresInvalidatedReadAndLateDetailsAndRetriesWithoutRepeatingWrite()
    {
        var reader = new FakeTradingMistakeReader();
        var store = new FakeTradingMistakeStore();
        var vm = Create(reader, store);
        var pending = new TaskCompletionSource<IReadOnlyList<TradingMistakeListItem>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var fresh = Item(true);
        reader.EnqueuePending(pending.Task);
        reader.EnqueueResult([fresh]);
        Task load = vm.EnsureLoadedAsync();
        vm.InvalidateCatalog();
        pending.SetResult([Item(false)]);
        await load;
        Assert.Same(fresh, Assert.Single(vm.TradingMistakes));
        var delayed = new TaskCompletionSource<TradingMistakeDetails?>(TaskCreationOptions.RunContinuationsAsynchronously);
        reader.PendingDetails = delayed.Task;
        Task open = vm.EditCommand.ExecuteAsync(fresh.Id);
        vm.ResetTransientState();
        delayed.SetResult(fresh.ToDetails());
        await open;
        Assert.False(vm.EditorOpen);
        Assert.Null(vm.SelectedTradingMistake);
        reader.EnqueueException(new IOException());
        vm.ShowCreateCommand.Execute(null);
        vm.NameText = "Another";
        await vm.CreateCommand.ExecuteAsync(null);
        Assert.True(vm.HasListError);
        Assert.Single(vm.TradingMistakes);
        vm.ResetTransientState();
        reader.EnqueueResult([fresh, Item(false)]);
        await vm.EnsureLoadedAsync();
        Assert.Equal(2, vm.TradingMistakes.Count);
        Assert.Equal(1, store.AddCalls);
        Assert.False(vm.HasListError);
    }

    [Fact]
    public async Task SearchAndPagingFindNameOrDescriptionAndRetainTheTarget()
    {
        var reader = new FakeTradingMistakeReader();
        var rows = Enumerable.Range(1, 1000).Select(i => Item(Guid.NewGuid(), $"Entry {i}", true)).ToArray();
        rows[60] = rows[60] with { Description = "Ранен вход" };
        reader.EnqueueResult(rows);
        var vm = Create(reader);
        await vm.EnsureLoadedAsync();
        vm.Search = " entry ";
        vm.NextPageCommand.Execute(null);
        Assert.Equal(25, vm.VisibleRows.Count);
        Assert.Equal(rows[25], vm.VisibleRows[0]);
        vm.Search = "ранен";
        Assert.Same(rows[60], Assert.Single(vm.VisibleRows));
        vm.Search = "exit";
        Assert.True(vm.NoMatches);
        vm.ClearSearchCommand.Execute(null);
        Assert.Equal("1000 of 1000  ·  Page 1 of 40", vm.MatchSummary);
    }

    internal static TradingMistakesViewModel Create(
        FakeTradingMistakeReader? reader = null,
        FakeTradingMistakeStore? store = null,
        FakeTradingMistakeNameChecker? checker = null,
        ITradingMistakeDeletionStore? deletionStore = null,
        FakeDialogService? dialog = null)
    {
        reader ??= new(); store ??= new(); checker ??= new();
        deletionStore ??= new FakeTradingMistakeDeletionStore(); dialog ??= new();
        var time = new FixedTimeProvider();
        return new(
            reader,
            new CreateTradingMistakeUseCase(store, checker, time),
            new GetTradingMistakeDetailsUseCase(reader),
            new UpdateTradingMistakeUseCase(store, checker, time),
            new DeleteTradingMistakeUseCase(store, deletionStore),
            dialog);
    }
    private static TradingMistakesViewModel BuildWithBlockingReader(BlockingReader reader)
    {
        var time = new FixedTimeProvider(); var store = new FakeTradingMistakeStore();
        var checker = new FakeTradingMistakeNameChecker();
        return new(
            reader,
            new CreateTradingMistakeUseCase(store, checker, time),
            new GetTradingMistakeDetailsUseCase(reader),
            new UpdateTradingMistakeUseCase(store, checker, time),
            new DeleteTradingMistakeUseCase(store, new FakeTradingMistakeDeletionStore()),
            new FakeDialogService());
    }
    private static TradingMistakeListItem Item(bool active) =>
        Item(Guid.NewGuid(), active ? "Active" : "Inactive", active);
    private static TradingMistakeListItem Item(Guid id, string name, bool active) =>
        new(id, name, null, active, Timestamp, Timestamp);
    private static TradingMistakeDetails Details() =>
        new(Guid.NewGuid(), "FOMO Entry", "Entered early", true, Timestamp, Timestamp);
    private sealed class BlockingReader : ITradingMistakeReader
    {
        private readonly TaskCompletionSource<IReadOnlyList<TradingMistakeListItem>> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<IReadOnlyList<TradingMistakeListItem>> GetAllAsync(CancellationToken token = default)
        { Started.TrySetResult(); return _result.Task.WaitAsync(token); }
        public Task<TradingMistakeDetails?> GetByIdAsync(Guid mistakeId, CancellationToken token = default) =>
            Task.FromResult<TradingMistakeDetails?>(null);
        public void Complete(IReadOnlyList<TradingMistakeListItem> rows) => _result.TrySetResult(rows);
    }

    private sealed class BlockingDeletionStore : ITradingMistakeDeletionStore
    {
        private readonly TaskCompletionSource _completion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Started { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<bool> HasTradeMistakesAsync(
            Guid mistakeId,
            CancellationToken cancellationToken = default) => Task.FromResult(false);
        public async Task DeleteAsync(
            Guid mistakeId,
            CancellationToken cancellationToken = default,
            TradingMistakeDetails? expected = null)
        {
            Started.TrySetResult();
            await _completion.Task.WaitAsync(cancellationToken);
        }
        public void Complete() => _completion.TrySetResult();
    }
}
