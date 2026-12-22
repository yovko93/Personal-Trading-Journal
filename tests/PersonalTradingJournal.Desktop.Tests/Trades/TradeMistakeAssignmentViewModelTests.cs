using PersonalTradingJournal.Application.Mistakes;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Trades;
using PersonalTradingJournal.Domain.Mistakes;

namespace PersonalTradingJournal.Desktop.Tests.Trades;

public sealed partial class TradesViewModelTests
{
    private static readonly DateTimeOffset MistakeCreatedAtUtc =
        new(2026, 9, 16, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task SelectedTradeLoadsActiveAndInactiveAssignedMistakes()
    {
        TradeListItem listItem = CreateTradeListItem();
        TradeMistakeListItem active = CreateTradeMistakeListItem(
            listItem.Id,
            name: "FOMO");
        TradeMistakeListItem inactive = CreateTradeMistakeListItem(
            listItem.Id,
            name: "Moved Stop",
            active: false,
            note: "Historical context");
        var reader = new FakeTradeMistakeReader();
        reader.EnqueueResult([active, inactive]);
        var detailReader = new FakeTradeDetailReader();
        detailReader.EnqueueResult(CreateTradeDetail(listItem));
        TradesViewModel viewModel = CreateViewModel(
            tradeDetailReader: detailReader,
            tradeMistakeReader: reader);

        await viewModel.ShowTradeDetailCommand.ExecuteAsync(listItem);

        Assert.Equal(listItem.Id, reader.RequestedTradeId);
        Assert.Equal([active, inactive], viewModel.TradeMistakes);
        Assert.True(viewModel.HasTradeMistakes);
        Assert.False(viewModel.TradeMistakes[1].IsTradingMistakeActive);
        Assert.Equal("Historical context", viewModel.TradeMistakes[1].Note);
        Assert.Null(viewModel.TradeMistakesErrorMessage);
    }

    [Fact]
    public async Task NoAssignmentsAndReadFailureHaveIndependentSafeStates()
    {
        TradeListItem emptyItem = CreateTradeListItem(symbol: "NQ");
        TradeListItem failedItem = CreateTradeListItem(symbol: "ES");
        var detailReader = new FakeTradeDetailReader();
        detailReader.EnqueueResult(CreateTradeDetail(emptyItem));
        detailReader.EnqueueResult(CreateTradeDetail(failedItem));
        var reader = new FakeTradeMistakeReader();
        reader.EnqueueResult([]);
        reader.EnqueueException(new InvalidOperationException("database path"));
        TradesViewModel viewModel = CreateViewModel(
            tradeDetailReader: detailReader,
            tradeMistakeReader: reader);

        await viewModel.ShowTradeDetailCommand.ExecuteAsync(emptyItem);
        Assert.Empty(viewModel.TradeMistakes);
        Assert.False(viewModel.HasTradeMistakes);
        Assert.Null(viewModel.TradeMistakesErrorMessage);

        await viewModel.ShowTradeDetailCommand.ExecuteAsync(failedItem);
        Assert.Empty(viewModel.TradeMistakes);
        Assert.Equal(
            "Trade mistakes could not be loaded.",
            viewModel.TradeMistakesErrorMessage);
        Assert.NotNull(viewModel.SelectedTradeDetail);
        Assert.Null(viewModel.TradeDetailErrorMessage);
    }

    [Fact]
    public async Task AvailableOptionsIncludeLegacyInactiveAndExcludeOnlyAlreadyAssignedMistakes()
    {
        TradeListItem listItem = CreateTradeListItem();
        TradingMistake activeAssigned = CreateTradingMistake("FOMO");
        TradingMistake activeAvailable = CreateTradingMistake("Overtrading");
        TradingMistake inactive = CreateTradingMistake("Moved Stop", active: false);
        var catalogReader = new FakeTradingMistakeReader();
        catalogReader.EnqueueResult(
            [
                CreateTradingMistakeListItem(activeAssigned),
                CreateTradingMistakeListItem(activeAvailable),
                CreateTradingMistakeListItem(inactive),
            ]);
        var associationReader = new FakeTradeMistakeReader();
        associationReader.EnqueueResult(
            [CreateTradeMistakeListItem(
                listItem.Id,
                activeAssigned.Id,
                activeAssigned.Name)]);
        var detailReader = new FakeTradeDetailReader();
        detailReader.EnqueueResult(CreateTradeDetail(listItem));
        TradesViewModel viewModel = CreateViewModel(
            tradeDetailReader: detailReader,
            tradingMistakeReader: catalogReader,
            tradeMistakeReader: associationReader);

        await viewModel.EnsureLoadedAsync();
        await viewModel.ShowTradeDetailCommand.ExecuteAsync(listItem);

        Assert.Equal(new[] { activeAvailable.Id, inactive.Id }, viewModel.AvailableTradingMistakes.Select(x => x.Id));
        Assert.DoesNotContain(viewModel.AvailableTradingMistakes, item => item.Id == activeAssigned.Id);
    }

    [Theory]
    [InlineData("  Entered late after chasing.  ", "Entered late after chasing.", true)]
    [InlineData("Legacy assignment", "Legacy assignment", false)]
    [InlineData("   ", null, true)]
    public async Task AssignPassesExactIdentifiersAndOptionalNoteThenReloadsAuthoritatively(
        string note,
        string? expectedNote, bool active)
    {
        TradeListItem listItem = CreateTradeListItem();
        TradingMistake catalogMistake = CreateTradingMistake("FOMO", active);
        var assignmentStore = new FakeTradeMistakeStore();
        var catalogStore = new FakeTradingMistakeStore { Mistake = catalogMistake };
        var catalogReader = new FakeTradingMistakeReader();
        catalogReader.EnqueueResult([CreateTradingMistakeListItem(catalogMistake)]);
        var associationReader = new FakeTradeMistakeReader();
        associationReader.EnqueueResult([]);
        TradeMistakeListItem persisted = CreateTradeMistakeListItem(
            listItem.Id,
            catalogMistake.Id,
            catalogMistake.Name,
            active: active, note: expectedNote);
        associationReader.EnqueueResult([persisted]);
        var detailReader = new FakeTradeDetailReader();
        detailReader.EnqueueResult(CreateTradeDetail(listItem));
        TradesViewModel viewModel = CreateViewModel(
            tradeDetailReader: detailReader,
            tradingMistakeReader: catalogReader,
            tradeMistakeReader: associationReader,
            tradingMistakeStore: catalogStore,
            tradeMistakeStore: assignmentStore);
        await viewModel.EnsureLoadedAsync();
        await viewModel.ShowTradeDetailCommand.ExecuteAsync(listItem);
        Assert.False(viewModel.HasTradeClassificationDraft);
        Assert.True(viewModel.OpenMistakeEditorCommand.CanExecute(null));
        viewModel.OpenMistakeEditorCommand.Execute(null);
        viewModel.SelectedTradingMistake = Assert.Single(
            viewModel.AvailableTradingMistakes);
        viewModel.TradeMistakeNoteText = note;

        await viewModel.AssignMistakeCommand.ExecuteAsync(null);
        Assert.False(viewModel.HasTradeClassificationDraft);

        TradeMistake added = Assert.IsType<TradeMistake>(
            assignmentStore.AddedTradeMistake);
        Assert.Equal(listItem.Id, added.TradeId);
        Assert.Equal(catalogMistake.Id, added.TradingMistakeId);
        Assert.Equal(expectedNote, added.Note);
        Assert.Equal(2, associationReader.CallCount);
        Assert.Equal(CancellationToken.None, associationReader.CancellationToken);
        Assert.Equal([persisted], viewModel.TradeMistakes);
        Assert.Empty(viewModel.AvailableTradingMistakes);
        Assert.Null(viewModel.SelectedTradingMistake);
        Assert.Equal(string.Empty, viewModel.TradeMistakeNoteText);
        Assert.Equal(
            "Trading mistake assigned successfully.",
            viewModel.AssignMistakeSuccessMessage);
        Assert.Null(viewModel.AssignMistakeErrorMessage);
    }

    [Theory]
    [InlineData("duplicate", "This trading mistake is already assigned to the trade.")]
    [InlineData("missing", "The selected trading mistake is no longer available.")]
    [InlineData("technical", "Trading mistake could not be assigned.")]
    public async Task AssignMapsExpectedFailuresToSafeMessages(
        string failure,
        string expectedMessage)
    {
        TradeListItem listItem = CreateTradeListItem();
        TradingMistake catalogMistake = CreateTradingMistake("FOMO");
        var associationStore = new FakeTradeMistakeStore
        {
            Exists = failure == "duplicate",
            AddException = failure == "technical"
                ? new InvalidOperationException("database details")
                : null,
        };
        var catalogStore = new FakeTradingMistakeStore
        {
            Mistake = failure == "missing" ? null : catalogMistake,
        };
        var catalogReader = new FakeTradingMistakeReader();
        catalogReader.EnqueueResult(
            [CreateTradingMistakeListItem(catalogMistake) with { IsActive = true }]);
        var associationReader = new FakeTradeMistakeReader();
        associationReader.EnqueueResult([]);
        var detailReader = new FakeTradeDetailReader();
        detailReader.EnqueueResult(CreateTradeDetail(listItem));
        TradesViewModel viewModel = CreateViewModel(
            tradeDetailReader: detailReader,
            tradingMistakeReader: catalogReader,
            tradeMistakeReader: associationReader,
            tradingMistakeStore: catalogStore,
            tradeMistakeStore: associationStore);
        await viewModel.EnsureLoadedAsync();
        await viewModel.ShowTradeDetailCommand.ExecuteAsync(listItem);
        Assert.False(viewModel.HasTradeClassificationDraft);
        Assert.True(viewModel.OpenMistakeEditorCommand.CanExecute(null));
        viewModel.OpenMistakeEditorCommand.Execute(null);
        viewModel.SelectedTradingMistake = Assert.Single(
            viewModel.AvailableTradingMistakes);

        await viewModel.AssignMistakeCommand.ExecuteAsync(null);

        Assert.Equal(expectedMessage, viewModel.AssignMistakeErrorMessage);
        Assert.True(viewModel.IsMistakeEditorOpen);
        Assert.Null(viewModel.AssignMistakeSuccessMessage);
        Assert.Equal(1, associationReader.CallCount);
    }

    [Fact]
    public async Task SuccessfulRemovalUsesExactAssociationAndReloadsOptions()
    {
        TradeListItem listItem = CreateTradeListItem();
        TradingMistake catalogMistake = CreateTradingMistake(
            "Historical",
            active: false);
        TradeMistake domainAssociation = new(
            listItem.Id,
            catalogMistake.Id,
            "Review note",
            MistakeCreatedAtUtc);
        TradeMistakeListItem association = CreateTradeMistakeListItem(
            listItem.Id,
            catalogMistake.Id,
            catalogMistake.Name,
            active: false,
            note: domainAssociation.Note,
            id: domainAssociation.Id);
        var store = new FakeTradeMistakeStore
        {
            TradeMistakeToReturn = domainAssociation,
        };
        var associationReader = new FakeTradeMistakeReader();
        associationReader.EnqueueResult([association]);
        associationReader.EnqueueResult([]);
        var detailReader = new FakeTradeDetailReader();
        detailReader.EnqueueResult(CreateTradeDetail(listItem));
        var dialog = new FakeDialogService();
        TradesViewModel viewModel = CreateViewModel(
            tradeDetailReader: detailReader,
            tradeMistakeReader: associationReader,
            tradeMistakeStore: store,
            dialogService: dialog);
        await viewModel.ShowTradeDetailCommand.ExecuteAsync(listItem);
        await viewModel.RemoveMistakeCommand.ExecuteAsync(association);
        Assert.True(dialog.ConfirmationRequest?.IsDestructive);
        Assert.Equal(0, store.RemoveCallCount);
        dialog.ConfirmationResult = true;

        Assert.True(viewModel.RemoveMistakeCommand.CanExecute(association));
        await viewModel.RemoveMistakeCommand.ExecuteAsync(association);

        Assert.Equal(association.Id, store.RequestedTradeMistakeId);
        Assert.Equal(1, store.RemoveCallCount);
        Assert.Equal(2, associationReader.CallCount);
        Assert.Equal(CancellationToken.None, associationReader.CancellationToken);
        Assert.Empty(viewModel.TradeMistakes);
        Assert.Equal(
            "Trading mistake removed successfully.",
            viewModel.RemoveMistakeSuccessMessage);
        Assert.Null(viewModel.RemoveMistakeErrorMessage);
    }

    [Fact]
    public async Task MissingRemovalUsesSafeMessageWithoutReload()
    {
        TradeListItem listItem = CreateTradeListItem();
        TradeMistakeListItem association = CreateTradeMistakeListItem(listItem.Id);
        var store = new FakeTradeMistakeStore();
        var associationReader = new FakeTradeMistakeReader();
        associationReader.EnqueueResult([association]);
        var detailReader = new FakeTradeDetailReader();
        detailReader.EnqueueResult(CreateTradeDetail(listItem));
        TradesViewModel viewModel = CreateViewModel(
            tradeDetailReader: detailReader,
            tradeMistakeReader: associationReader,
            tradeMistakeStore: store);
        await viewModel.ShowTradeDetailCommand.ExecuteAsync(listItem);

        await viewModel.RemoveMistakeCommand.ExecuteAsync(association);

        Assert.Equal(
            "The selected trade mistake is no longer available.",
            viewModel.RemoveMistakeErrorMessage);
        Assert.Null(viewModel.RemoveMistakeSuccessMessage);
        Assert.Equal(1, associationReader.CallCount);
        Assert.False(viewModel.RemoveMistakeCommand.CanExecute(association));
        Assert.True(viewModel.RetryTradeMistakesCommand.CanExecute(null));
        associationReader.EnqueueResult([]);
        await viewModel.RetryTradeMistakesCommand.ExecuteAsync(null);
        Assert.Empty(viewModel.TradeMistakes);
        Assert.Null(viewModel.RemoveMistakeErrorMessage);
        Assert.False(viewModel.HasTradeMistakesError);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PostMutationReloadFailurePreservesMutationSuccess(
        bool assign)
    {
        TradeListItem listItem = CreateTradeListItem();
        TradingMistake catalogMistake = CreateTradingMistake("FOMO");
        TradeMistake domainAssociation = new(
            listItem.Id,
            catalogMistake.Id,
            null,
            MistakeCreatedAtUtc);
        TradeMistakeListItem association = CreateTradeMistakeListItem(
            listItem.Id,
            catalogMistake.Id,
            catalogMistake.Name,
            id: domainAssociation.Id);
        var catalogReader = new FakeTradingMistakeReader();
        catalogReader.EnqueueResult([CreateTradingMistakeListItem(catalogMistake)]);
        var associationReader = new FakeTradeMistakeReader();
        associationReader.EnqueueResult(assign ? [] : [association]);
        associationReader.EnqueueException(new InvalidOperationException("reload failed"));
        var store = new FakeTradeMistakeStore
        {
            TradeMistakeToReturn = domainAssociation,
        };
        var detailReader = new FakeTradeDetailReader();
        detailReader.EnqueueResult(CreateTradeDetail(listItem));
        TradesViewModel viewModel = CreateViewModel(
            tradeDetailReader: detailReader,
            tradingMistakeReader: catalogReader,
            tradeMistakeReader: associationReader,
            tradingMistakeStore: new FakeTradingMistakeStore
            {
                Mistake = catalogMistake,
            },
            tradeMistakeStore: store);
        await viewModel.EnsureLoadedAsync();
        await viewModel.ShowTradeDetailCommand.ExecuteAsync(listItem);

        if (assign)
        {
            viewModel.SelectedTradingMistake = Assert.Single(
                viewModel.AvailableTradingMistakes);
            await viewModel.AssignMistakeCommand.ExecuteAsync(null);
            Assert.Equal(
                "Trading mistake assigned successfully.",
                viewModel.AssignMistakeSuccessMessage);
            Assert.Null(viewModel.AssignMistakeErrorMessage);
        }
        else
        {
            await viewModel.RemoveMistakeCommand.ExecuteAsync(association);
            Assert.Equal(
                "Trading mistake removed successfully.",
                viewModel.RemoveMistakeSuccessMessage);
            Assert.Null(viewModel.RemoveMistakeErrorMessage);
        }

        Assert.Equal("Trade mistakes could not be loaded.", viewModel.TradeMistakesErrorMessage);
        Assert.Equal(assign ? 0 : 1, viewModel.TradeMistakes.Count);
        Assert.False(viewModel.OpenMistakeEditorCommand.CanExecute(null));
        Assert.False(viewModel.RemoveMistakeCommand.CanExecute(association));
        Assert.False(viewModel.EditMistakeNoteCommand.CanExecute(association));
        Assert.True(viewModel.RetryTradeMistakesCommand.CanExecute(null));
        associationReader.EnqueueResult(assign ? [association] : []);
        await viewModel.RetryTradeMistakesCommand.ExecuteAsync(null);
        Assert.False(viewModel.HasTradeMistakesError);
        Assert.Equal(assign ? 1 : 0, viewModel.TradeMistakes.Count);
        Assert.Equal(1, store.AddCallCount + store.RemoveCallCount);
    }

    [Fact]
    public async Task SwitchingSelectedTradeClearsMistakeDraftAndMessages()
    {
        TradeListItem first = CreateTradeListItem(symbol: "NQ");
        TradeListItem second = CreateTradeListItem(symbol: "ES");
        TradingMistake catalogMistake = CreateTradingMistake("FOMO");
        var detailReader = new FakeTradeDetailReader();
        detailReader.EnqueueResult(CreateTradeDetail(first));
        detailReader.EnqueueResult(CreateTradeDetail(second));
        var associationReader = new FakeTradeMistakeReader();
        associationReader.EnqueueResult([]);
        associationReader.EnqueueResult([]);
        var catalogReader = new FakeTradingMistakeReader();
        catalogReader.EnqueueResult([CreateTradingMistakeListItem(catalogMistake)]);
        TradesViewModel viewModel = CreateViewModel(
            tradeDetailReader: detailReader,
            tradingMistakeReader: catalogReader,
            tradeMistakeReader: associationReader);
        await viewModel.EnsureLoadedAsync();
        await viewModel.ShowTradeDetailCommand.ExecuteAsync(first);
        viewModel.SelectedTradingMistake = Assert.Single(
            viewModel.AvailableTradingMistakes);
        viewModel.TradeMistakeNoteText = "stale draft";

        await viewModel.ShowTradeDetailCommand.ExecuteAsync(second);

        Assert.Null(viewModel.SelectedTradingMistake);
        Assert.Equal(string.Empty, viewModel.TradeMistakeNoteText);
        Assert.Null(viewModel.AssignMistakeErrorMessage);
        Assert.Null(viewModel.RemoveMistakeErrorMessage);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MistakeMutationBusyStatePreventsOverlappingMutations(
        bool assigning)
    {
        TradeListItem listItem = CreateTradeListItem();
        TradingMistake catalogMistake = CreateTradingMistake("FOMO");
        TradeMistake domainAssociation = new(
            listItem.Id,
            catalogMistake.Id,
            null,
            MistakeCreatedAtUtc);
        TradeMistakeListItem association = CreateTradeMistakeListItem(
            listItem.Id,
            catalogMistake.Id,
            catalogMistake.Name,
            id: domainAssociation.Id);
        var store = new FakeTradeMistakeStore
        {
            TradeMistakeToReturn = domainAssociation,
            HoldAdd = assigning,
            HoldRemove = !assigning,
        };
        var catalogReader = new FakeTradingMistakeReader();
        catalogReader.EnqueueResult([CreateTradingMistakeListItem(catalogMistake)]);
        var associationReader = new FakeTradeMistakeReader();
        associationReader.EnqueueResult(assigning ? [] : [association]);
        var detailReader = new FakeTradeDetailReader();
        detailReader.EnqueueResult(CreateTradeDetail(listItem));
        TradesViewModel viewModel = CreateViewModel(
            tradeDetailReader: detailReader,
            tradingMistakeReader: catalogReader,
            tradeMistakeReader: associationReader,
            tradingMistakeStore: new FakeTradingMistakeStore
            {
                Mistake = catalogMistake,
            },
            tradeMistakeStore: store);
        await viewModel.EnsureLoadedAsync();
        await viewModel.ShowTradeDetailCommand.ExecuteAsync(listItem);

        Task operation;
        if (assigning)
        {
            viewModel.SelectedTradingMistake = Assert.Single(
                viewModel.AvailableTradingMistakes);
            operation = viewModel.AssignMistakeCommand.ExecuteAsync(null);
            await store.AddStarted;
        }
        else
        {
            operation = viewModel.RemoveMistakeCommand.ExecuteAsync(association);
            await store.RemoveStarted;
        }

        Assert.Equal(assigning, viewModel.IsAssigningMistake);
        Assert.Equal(!assigning, viewModel.IsRemovingMistake);
        Assert.False(viewModel.AssignMistakeCommand.CanExecute(null));
        Assert.False(viewModel.RemoveMistakeCommand.CanExecute(association));
        Assert.False(viewModel.RefreshCommand.CanExecute(null));

        if (assigning)
        {
            store.ReleaseAdd();
        }
        else
        {
            store.ReleaseRemove();
        }

        await operation;
        Assert.False(viewModel.IsAssigningMistake);
        Assert.False(viewModel.IsRemovingMistake);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public async Task CommittedMistakeChangeRetriesInterruptedFilteredPageOnReturn(bool assign, bool leaveDuringRemove)
    {
        var row = CreateTradeListItem();
        var mistake = CreateTradingMistake("FOMO");
        var link = new TradeMistake(row.Id, mistake.Id, null, MistakeCreatedAtUtc);
        var association = CreateTradeMistakeListItem(row.Id, mistake.Id, id: link.Id);
        var store = new FakeTradeMistakeStore { TradeMistakeToReturn = link, HoldRemove = leaveDuringRemove };
        var catalog = new FakeTradingMistakeReader();
        catalog.EnqueueResult([CreateTradingMistakeListItem(mistake)]);
        var links = new FakeTradeMistakeReader();
        links.EnqueueResult(assign ? [] : [association]);
        links.EnqueueResult(assign ? [association] : []);
        var details = new FakeTradeDetailReader();
        details.EnqueueResult(CreateTradeDetail(row));
        var list = new FakeTradeListReader();
        list.EnqueueResult([row]);
        list.EnqueueResult([row]);
        var vm = CreateViewModel(tradeListReader: list, tradeDetailReader: details,
            tradingMistakeReader: catalog, tradingMistakeStore: new FakeTradingMistakeStore { Mistake = mistake },
            tradeMistakeReader: links, tradeMistakeStore: store);
        await vm.EnsureLoadedAsync();
        vm.FilterMistake = vm.FilterMistakes.Single(m => m.Filter == new TradeMistakeFilter(!assign));
        await vm.FilterLoad;
        await vm.ShowTradeDetailCommand.ExecuteAsync(row);
        Assert.Single(vm.RecentTrades);
        if (!leaveDuringRemove) list.EnqueueException(new IOException("read failed"));
        list.EnqueueResult([]);

        if (assign)
        {
            vm.OpenMistakeEditorCommand.Execute(null);
            vm.SelectedTradingMistake = Assert.Single(vm.AvailableTradingMistakes);
            await vm.AssignMistakeCommand.ExecuteAsync(null);
            Assert.NotNull(vm.AssignMistakeSuccessMessage);
        }
        else
        {
            var operation = vm.RemoveMistakeCommand.ExecuteAsync(association);
            if (leaveDuringRemove)
            {
                await store.RemoveStarted.WaitAsync(TimeSpan.FromSeconds(5));
                Assert.True(vm.TryLeaveBreakdownScope());
                vm.DeactivateBrowse();
                store.ReleaseRemove();
            }
            await operation;
            Assert.NotNull(vm.RemoveMistakeSuccessMessage);
        }

        Assert.Empty(vm.RecentTrades);
        Assert.Equal(0, vm.TotalCount);
        Assert.Equal(!leaveDuringRemove, vm.HasTradeListError);
        if (!leaveDuringRemove) vm.DeactivateBrowse();
        int reads = list.CallCount;
        vm.ActivateBrowse();
        vm.ResetTransientState();
        await vm.EnsureLoadedAsync();
        Assert.Equal(reads + 1, list.CallCount);
        Assert.Equal(new TradeMistakeFilter(!assign), list.RequestedQueries[^1].Mistake);
        Assert.Empty(vm.RecentTrades);
        Assert.False(vm.HasTradeListError);
    }

    [Fact]
    public async Task RemovingLastAssignmentRefreshesScopedListAndPublishesOneChange()
    {
        var row = CreateTradeListItem();
        var original = new TradeMistake(row.Id, Guid.NewGuid(), null, MistakeCreatedAtUtc);
        var item = CreateTradeMistakeListItem(row.Id, original.TradingMistakeId, id: original.Id);
        var links = new FakeTradeMistakeReader();
        links.EnqueueResult([item]);
        links.EnqueueResult([]);
        var details = new FakeTradeDetailReader();
        details.EnqueueResult(CreateTradeDetail(row));
        var list = new FakeTradeListReader();
        list.EnqueueResult([row]);
        list.EnqueueResult([]);
        var store = new FakeTradeMistakeStore { TradeMistakeToReturn = original, HoldRemove = true };
        var vm = CreateViewModel(tradeDetailReader: details, tradeMistakeReader: links, tradeListReader: list,
            tradeMistakeStore: store);
        var commits = 0;
        vm.TradeDataCommitted += (_, _) => commits++;
        Assert.True(vm.SetMistakeScope(new(original.TradingMistakeId, "Entry", null, false,
            original.CreatedAtUtc, original.UpdatedAtUtc) { TradeCount = 1 }));
        await vm.EnsureLoadedAsync();
        Assert.Single(vm.RecentTrades);
        await vm.ShowTradeDetailCommand.ExecuteAsync(row);
        var remove = vm.RemoveMistakeCommand.ExecuteAsync(item);
        await store.RemoveStarted.WaitAsync(TimeSpan.FromSeconds(5));
        await vm.ExitBreakdownScopeCommand.ExecuteAsync(null);
        Assert.True(vm.HasAnalyticsScope);
        store.ReleaseRemove();
        await remove;
        Assert.True(vm.TryLeaveBreakdownScope());
        Assert.Equal(1, commits);
        Assert.Empty(vm.RecentTrades);
        Assert.Equal(0, vm.TotalCount);
        Assert.Equal(2, list.CallCount);
        Assert.All(list.RequestedQueries, query => Assert.Equal(original.TradingMistakeId, query.Mistake?.MistakeId));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EditMistakeNoteKeepsLinkForManualAndImportedTrades(bool imported)
    {
        var row = CreateTradeListItem();
        var original = new TradeMistake(row.Id, Guid.NewGuid(), "First", MistakeCreatedAtUtc);
        var item = CreateTradeMistakeListItem(row.Id, original.TradingMistakeId, note: original.Note, id: original.Id);
        var store = new FakeTradeMistakeStore { TradeMistakeToReturn = original };
        var links = new FakeTradeMistakeReader();
        links.EnqueueResult([item]);
        links.EnqueueResult([item with { Note = "Changed" }]);
        var details = new FakeTradeDetailReader();
        details.EnqueueResult(CreateTradeDetail(row) with { IsImported = imported });
        var vm = CreateViewModel(tradeDetailReader: details, tradeMistakeReader: links, tradeMistakeStore: store,
            timeProvider: TimeProvider.System);
        await vm.ShowTradeDetailCommand.ExecuteAsync(row);
        Assert.True(vm.EditMistakeNoteCommand.CanExecute(item));
        vm.EditMistakeNoteCommand.Execute(item);
        Assert.Equal("First", vm.TradeMistakeNoteText);
        Assert.False(vm.IsChoosingMistake);
        Assert.False(vm.RemoveMistakeCommand.CanExecute(item));
        vm.TradeMistakeNoteText = "Discard";
        vm.CancelMistakeEditorCommand.Execute(null);
        Assert.Equal(0, store.NoteUpdates);
        vm.EditMistakeNoteCommand.Execute(item);
        vm.TradeMistakeNoteText = "  Changed ";
        Assert.True(vm.AssignMistakeCommand.CanExecute(null));
        await vm.AssignMistakeCommand.ExecuteAsync(null);
        Assert.Equal(1, store.NoteUpdates);
        Assert.Equal(0, store.RemoveCallCount + store.AddCallCount);
        Assert.Equal("Changed", store.TradeMistakeToReturn.Note);
        Assert.Equal(item.Id, Assert.Single(vm.TradeMistakes).Id);
        Assert.Equal("Changed", vm.TradeMistakes[0].Note);
        Assert.False(vm.IsMistakeEditorOpen);
        Assert.Null(vm.EditingMistakeNote);
    }

    [Fact]
    public async Task MistakeNoteConflictKeepsDraftAndRequiresReloadBeforeAnotherWrite()
    {
        var row = CreateTradeListItem();
        var current = new TradeMistake(row.Id, Guid.NewGuid(), "New", MistakeCreatedAtUtc);
        var stale = CreateTradeMistakeListItem(row.Id, current.TradingMistakeId, note: "Old", id: current.Id);
        var store = new FakeTradeMistakeStore { TradeMistakeToReturn = current };
        var links = new FakeTradeMistakeReader();
        links.EnqueueResult([stale]);
        links.EnqueueResult([stale with { Note = current.Note }]);
        var details = new FakeTradeDetailReader();
        details.EnqueueResult(CreateTradeDetail(row));
        var vm = CreateViewModel(tradeDetailReader: details, tradeMistakeReader: links, tradeMistakeStore: store);
        await vm.ShowTradeDetailCommand.ExecuteAsync(row);
        vm.EditMistakeNoteCommand.Execute(stale);
        vm.TradeMistakeNoteText = "Draft";
        await vm.AssignMistakeCommand.ExecuteAsync(null);
        Assert.Equal("Draft", vm.TradeMistakeNoteText);
        Assert.False(vm.AssignMistakeCommand.CanExecute(null));
        Assert.False(vm.RetryTradeMistakesCommand.CanExecute(null));
        vm.CancelMistakeEditorCommand.Execute(null);
        Assert.False(vm.EditMistakeNoteCommand.CanExecute(stale));
        Assert.True(vm.RetryTradeMistakesCommand.CanExecute(null));
        await vm.RetryTradeMistakesCommand.ExecuteAsync(null);
        var fresh = Assert.Single(vm.TradeMistakes);
        Assert.Equal("New", fresh.Note);
        Assert.True(vm.EditMistakeNoteCommand.CanExecute(fresh));
        Assert.Equal(0, store.NoteUpdates);
    }

    [Fact]
    public async Task MistakeCatalogRetryRestoresDuplicateLabelsAndReloadsDroppedFilter()
    {
        var row = CreateTradeListItem();
        var deleted = CreateTradingMistakeListItem(CreateTradingMistake("Deleted"));
        var first = CreateTradingMistakeListItem(CreateTradingMistake("Early")) with { HasNameCollision = true };
        var other = first with { Id = Guid.NewGuid() };
        var links = new FakeTradeMistakeReader();
        links.EnqueueResult([CreateTradeMistakeListItem(row.Id, first.Id, first.Name)]);
        var catalog = new FakeTradingMistakeReader();
        catalog.EnqueueResult([deleted]);
        catalog.EnqueueException(new IOException());
        catalog.EnqueueResult([first, other]);
        var list = new FakeTradeListReader();
        list.EnqueueResult([row]);
        list.EnqueueResult([row]);
        list.EnqueueResult([row]);
        list.EnqueueResult([row]);
        var details = new FakeTradeDetailReader();
        details.EnqueueResult(CreateTradeDetail(row));
        var vm = CreateViewModel(tradeListReader: list, tradingMistakeReader: catalog,
            tradeDetailReader: details, tradeMistakeReader: links);
        await vm.EnsureLoadedAsync();
        vm.FilterMistake = vm.FilterMistakes.Single(m => m.Filter?.MistakeId == deleted.Id);
        await vm.FilterLoad;
        vm.InvalidateMistakeCatalog();
        await vm.EnsureLoadedAsync();
        await vm.ShowTradeDetailCommand.ExecuteAsync(row);
        vm.OpenMistakeEditorCommand.Execute(null);
        vm.TradeMistakeNoteText = "In progress";
        Assert.True(vm.RetryMistakeOptionsCommand.CanExecute(null));
        await vm.RetryMistakeOptionsCommand.ExecuteAsync(null);
        Assert.Null(vm.FilterMistake.Filter);
        Assert.Null(list.RequestedQueries[^1].Mistake);
        Assert.Single(vm.RecentTrades);
        Assert.Equal(first.DisplayName, Assert.Single(vm.TradeMistakes).TradingMistakeName);
        Assert.Equal(other.DisplayName, Assert.Single(vm.AvailableTradingMistakes).DisplayName);
        Assert.Equal("In progress", vm.TradeMistakeNoteText);
    }

    [Fact]
    public async Task MistakeOptionsDiscardSupersededReadAndRecoverFromFailure()
    {
        var catalog = new FakeTradingMistakeReader();
        var pending = new TaskCompletionSource<IReadOnlyList<TradingMistakeListItem>>(TaskCreationOptions.RunContinuationsAsynchronously);
        catalog.EnqueuePending(pending.Task);
        var fresh = CreateTradingMistakeListItem(CreateTradingMistake("Fresh"));
        catalog.EnqueueResult([fresh]);
        var vm = CreateViewModel(tradingMistakeReader: catalog);
        Task load = vm.EnsureLoadedAsync();
        vm.InvalidateMistakeCatalog();
        pending.SetResult([]);
        await load;
        Assert.Equal("Fresh", Assert.Single(vm.AvailableTradingMistakes).Name);
        vm.InvalidateMistakeCatalog();
        catalog.EnqueueException(new IOException());
        await vm.EnsureLoadedAsync();
        Assert.True(vm.RetryMistakeOptionsCommand.CanExecute(null));
        catalog.EnqueueResult([]);
        await vm.RetryMistakeOptionsCommand.ExecuteAsync(null);
        Assert.Empty(vm.AvailableTradingMistakes);
        Assert.Contains("empty", vm.EmptyMistakeOptions);
    }

    private static TradingMistake CreateTradingMistake(
        string name,
        bool active = true)
    {
        var mistake = new TradingMistake(name, null, MistakeCreatedAtUtc);
        if (!active)
        {
            mistake = TradingMistake.Rehydrate(mistake.Id, mistake.Name, mistake.Description, false, mistake.CreatedAtUtc, MistakeCreatedAtUtc.AddMinutes(1));
        }

        return mistake;
    }

    private static TradingMistakeListItem CreateTradingMistakeListItem(
        TradingMistake mistake) =>
        new(
            mistake.Id,
            mistake.Name,
            mistake.Description,
            mistake.IsActive,
            mistake.CreatedAtUtc,
            mistake.UpdatedAtUtc);

    private static TradeMistakeListItem CreateTradeMistakeListItem(
        Guid tradeId,
        Guid? catalogId = null,
        string name = "FOMO",
        bool active = true,
        string? note = null,
        Guid? id = null) =>
        new(
            id ?? Guid.NewGuid(),
            tradeId,
            catalogId ?? Guid.NewGuid(),
            name,
            active,
            note,
            MistakeCreatedAtUtc,
            MistakeCreatedAtUtc);
}
