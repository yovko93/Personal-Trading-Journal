using System.Collections.Immutable;
using PersonalTradingJournal.Application.Notebook;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Desktop.Navigation;
using PersonalTradingJournal.Desktop.Tests.Notebook;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Notebook;
using PersonalTradingJournal.Domain.Notebook;
using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Desktop.Tests.Navigation;

public sealed partial class MainWindowViewModelTests
{
    private static async Task OpenTradeForNotesAsync(ViewModelFixture fixture, Guid target)
    {
        fixture.Main.NavigateCommand.Execute(NavigationDestination.Trades);
        var row = new TradeListItem(target, Guid.NewGuid(), "Account", Guid.NewGuid(), "MNQ",
            TradeDirection.Long, TradeStatus.Open, DateTimeOffset.UtcNow, null, 1, 100, null, 0, null, null, "USD", 1);
        fixture.TradeDetailReader.EnqueueResult(CreateTradeDetail(row));
        await fixture.Trades.ShowTradeByIdAsync(target);
        await fixture.Trades.RelatedNotes!.LoadTask;
    }

    [Theory]
    [InlineData("Close Trade", true)]
    [InlineData("Close Trade", false)]
    [InlineData("Add Screenshot", true)]
    [InlineData("Add Screenshot", false)]
    [InlineData("Setup example", true)]
    [InlineData("Setup example", false)]
    public async Task RelatedNotesProtectPendingFormUntilSaveOrCancel(string form, bool create)
    {
        bool setup = form == "Setup example";
        var target = Guid.NewGuid();
        var kind = setup ? NotebookTargetKind.TradingSetup : NotebookTargetKind.Trade;
        var store = new NotebookFake();
        var existing = NotebookFake.Note("Existing") with { Links = [new(kind, target, "Study")] };
        store.Notes.Add(existing);
        using var notebook = new NotebookWorkspaceViewModel(store, new FakeDialogService());
        var images = setup ? new Setups.SetupExampleViewTests.Images() : null;
        var fixture = CreateFixture(notebook: notebook, setupExamples: images, setupImages: images);
        using var shell = fixture.Main;
        var trades = fixture.Trades;
        var setups = fixture.Setups;
        if (setup)
        {
            shell.NavigateCommand.Execute(NavigationDestination.Setups);
            var now = DateTimeOffset.UtcNow;
            fixture.SetupReader.DetailsToReturn = new(target, "Study", null, true, now, now);
            Assert.True(await setups.OpenDetailsByIdAsync(target));
            await setups.RelatedNotes!.LoadTask;
        }
        else await OpenTradeForNotesAsync(fixture, target);

        var related = setup ? setups.RelatedNotes! : trades.RelatedNotes!;
        var item = Assert.Single(related.Notes);
        Task Navigate() => create ? related.CreateCommand.ExecuteAsync(null) : related.OpenCommand.ExecuteAsync(item);
        Assert.True(related.CreateCommand.CanExecute(null));
        Assert.True(related.OpenCommand.CanExecute(item));
        bool createChanged = false, openChanged = false;
        related.CreateCommand.CanExecuteChanged += (_, _) => createChanged = true;
        related.OpenCommand.CanExecuteChanged += (_, _) => openChanged = true;
        if (setup)
        {
            var saved = fixture.SetupReader.DetailsToReturn!;
            fixture.SetupStore.Setup = Domain.Setups.TradingSetup.Rehydrate(target, saved.Name, null, true, saved.CreatedAtUtc, saved.UpdatedAtUtc);
            fixture.SetupReader.EnqueueResult([new(target, saved.Name, null, true, saved.CreatedAtUtc, saved.UpdatedAtUtc)]);
            await setups.UploadExampleCommand.ExecuteAsync(null);
            setups.RemoveStagedCommand.Execute(setups.StagedExamples[1]);
            Assert.Single(setups.StagedExamples).Timeframe = "15 min";
        }
        else if (form == "Close Trade")
        {
            trades.ShowCloseTradeCommand.Execute(null);
            trades.CloseTradePriceText = "25.50";
        }
        else
        {
            trades.ShowAddScreenshotCommand.Execute(null);
            trades.ScreenshotDescriptionText = "Unsaved annotation";
        }
        var pendingImage = setups.StagedExamples.FirstOrDefault();
        Assert.False(related.CreateCommand.CanExecute(null));
        Assert.False(related.OpenCommand.CanExecute(item));
        Assert.True(createChanged && openChanged);
        Assert.Equal("Save or cancel the current changes before opening Notebook.", related.Message);
        // A queued or programmatic invocation can still execute after the buttons are disabled.
        await Navigate();
        Assert.Equal(setup ? NavigationDestination.Setups : NavigationDestination.Trades, shell.CurrentDestination);
        Assert.Equal(0, store.Writes);
        Assert.Null(notebook.Note);
        createChanged = openChanged = false;
        if (setup)
        {
            Assert.Same(pendingImage, Assert.Single(setups.StagedExamples));
            Assert.Equal("15 min", pendingImage!.Timeframe);
            images!.FailSave = true;
            await setups.SaveChangesCommand.ExecuteAsync(null);
            Assert.False(related.CreateCommand.CanExecute(null));
            Assert.False(related.OpenCommand.CanExecute(item));
            images.FailSave = false;
            await setups.SaveChangesCommand.ExecuteAsync(null);
            Assert.Equal("15 min", Assert.Single(images.Rows).Timeframe);
        }
        else if (form == "Close Trade")
        {
            Assert.True(trades.IsCloseTradeVisible);
            Assert.Equal("25.50", trades.CloseTradePriceText);
            trades.CancelCloseTradeCommand.Execute(null);
        }
        else
        {
            Assert.True(trades.IsAddScreenshotVisible);
            Assert.Equal("Unsaved annotation", trades.ScreenshotDescriptionText);
            trades.CancelAddScreenshotCommand.Execute(null);
        }
        Assert.True(createChanged && openChanged);
        Assert.True(related.CreateCommand.CanExecute(null));
        Assert.True(related.OpenCommand.CanExecute(item));
        Assert.Empty(related.Message);
        await Navigate();
        Assert.Equal(NavigationDestination.Notebook, shell.CurrentDestination);
        Assert.Equal(create ? 1 : 0, store.Writes);
        Assert.NotNull(notebook.Note);
        Assert.Equal(create, notebook.Note.Id != existing.Id);
        Assert.Equal(target, Assert.Single(notebook.Note.Links).TargetId);
    }

    [Fact]
    public async Task RelatedNotesRecheckTheDraftAfterWaitingForPlanSave()
    {
        await using var plan = await TradingPlans.TradingPlanWorkspaceTests.Fixture.CreateAsync(seed: true);
        var store = new NotebookFake();
        using var notebook = new NotebookWorkspaceViewModel(store, new FakeDialogService());
        var fixture = CreateFixture(notebook: notebook, tradingPlan: plan.Vm);
        using var shell = fixture.Main;
        await OpenTradeForNotesAsync(fixture, Guid.NewGuid());
        plan.Vm.Editor!.Focus.Text = "Pending plan change";
        plan.Interaction.Choice = PersonalTradingJournal.Desktop.ViewModels.TradingPlans.PlanLeaveChoice.Save;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        plan.Store.BeforeWrite = _ => { entered.TrySetResult(); return release.Task; };
        var navigation = fixture.Trades.RelatedNotes!.CreateCommand.ExecuteAsync(null);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            fixture.Trades.ShowCloseTradeCommand.Execute(null);
            fixture.Trades.CloseTradePriceText = "25.50";
            release.TrySetResult();
            await navigation.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(NavigationDestination.Trades, shell.CurrentDestination);
            Assert.True(fixture.Trades.IsCloseTradeVisible);
            Assert.Equal("25.50", fixture.Trades.CloseTradePriceText);
            Assert.Equal(0, store.Writes);
        }
        finally { release.TrySetResult(); await navigation.WaitAsync(TimeSpan.FromSeconds(10)); }
    }

    [Theory]
    [InlineData(NotebookTargetKind.Trade)]
    [InlineData(NotebookTargetKind.TradingSetup)]
    public async Task NotebookDetailsCreateAndReopenLinkedNotes(NotebookTargetKind kind)
    {
        var store = new NotebookFake();
        using var notebook = new NotebookWorkspaceViewModel(store, new FakeDialogService());
        var fixture = CreateFixture(notebook: notebook);
        using var shell = fixture.Main;
        var target = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var related = kind == NotebookTargetKind.Trade ? fixture.Trades.RelatedNotes! : fixture.Setups.RelatedNotes!;
        async Task OpenDetails()
        {
            if (kind == NotebookTargetKind.Trade)
            {
                shell.NavigateCommand.Execute(NavigationDestination.Trades);
                var row = new PersonalTradingJournal.Application.Trades.TradeListItem(target, Guid.NewGuid(), "Account", Guid.NewGuid(), "MNQ",
                    PersonalTradingJournal.Domain.Trades.TradeDirection.Long, PersonalTradingJournal.Domain.Trades.TradeStatus.Closed,
                    now, now, 0, 100, 101, 0, 20, 20, "USD", 1);
                fixture.TradeDetailReader.EnqueueResult(CreateTradeDetail(row));
                await fixture.Trades.ShowTradeByIdAsync(target);
            }
            else
            {
                shell.NavigateCommand.Execute(NavigationDestination.Setups);
                fixture.SetupReader.DetailsToReturn = new(target, "Study", "Description", false, now, now);
                await fixture.Setups.OpenDetailsByIdAsync(target);
            }
            await related.LoadTask;
        }
        await OpenDetails();
        await related.CreateCommand.ExecuteAsync(null);
        Assert.Equal(NavigationDestination.Notebook, shell.CurrentDestination);
        Assert.True(notebook.IsEditing);
        var created = Assert.Single(store.Notes);
        Assert.Equal(target, Assert.Single(created.Links).TargetId);
        Assert.StartsWith(kind == NotebookTargetKind.Trade ? "Lesson Learned" : "Trading Idea", created.Title);
        store.Notes.AddRange(Enumerable.Range(0, 150).Select(i => NotebookFake.Note($"Later {i}") with
        { UpdatedAtUtc = created.UpdatedAtUtc.AddMinutes(i + 1) }));
        await OpenDetails();
        store.Queries.Clear();
        await related.OpenCommand.ExecuteAsync(Assert.Single(related.Notes));
        Assert.Equal(NavigationDestination.Notebook, shell.CurrentDestination);
        Assert.Equal(created.Id, notebook.SelectedNote?.Id);
        Assert.Equal(created.Id, notebook.Note?.Id);
        Assert.All(store.Queries, query => Assert.Null(query.Cursor));
        Assert.Equal(51, notebook.Notes.Count);
    }

    [Fact]
    public async Task LinkedShellRechecksOriginAfterAncestorGuardBeforeTouchingAnotherDraft()
    {
        await using var plan = await TradingPlans.TradingPlanWorkspaceTests.Fixture.CreateAsync(seed: true);
        var store = new NotebookFake(); var target = Guid.NewGuid();
        var origin = NotebookFake.Note("Origin") with { Document = NotebookEditingTests.Text("Origin body"), Links = [new(NotebookTargetKind.TradingSetup, target, "Study")] };
        var other = NotebookFake.Note("Other") with { Document = NotebookEditingTests.Text("Other body") };
        store.Notes.AddRange([origin, other]);
        store.OnResolve = (links, _) => Task.FromResult<ImmutableArray<NotebookResolvedLink>>([.. links.Select(l => new NotebookResolvedLink(l, NotebookTargetAvailability.Available, "Study"))]);
        var choices = new NotebookChoices { Choice = NotebookLeaveChoice.Discard };
        using var notebook = new NotebookWorkspaceViewModel(store, new FakeDialogService(), choices);
        using var shell = CreateFixture(notebook: notebook, tradingPlan: plan.Vm).Main;
        shell.NavigateCommand.Execute(NavigationDestination.Notebook); await notebook.LoadTask;
        notebook.SelectedNote = notebook.Notes.Single(n => n.Id == origin.Id); await notebook.LoadTask;
        plan.Vm.Editor!.Focus.Text = "Pending ancestor save";
        plan.Interaction.Choice = PersonalTradingJournal.Desktop.ViewModels.TradingPlans.PlanLeaveChoice.Save;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        plan.Store.BeforeWrite = _ => { entered.TrySetResult(); return release.Task; };
        var navigation = notebook.OpenLinkedItemCommand.ExecuteAsync(notebook.LinkedItems.Single());
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            notebook.SelectedNote = notebook.Notes.Single(n => n.Id == other.Id); await notebook.LoadTask;
            notebook.DraftTitle = "Retain this newer draft";
            notebook.SetDraftDocument(NotebookEditingTests.Text("Retain exact newer body"));
            release.SetResult(); await navigation.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(0, choices.Prompts); Assert.Equal(0, store.Writes);
            Assert.Equal(NavigationDestination.Notebook, shell.CurrentDestination); Assert.False(shell.CanReturnToNotebook);
            Assert.Equal(other.Id, notebook.Note!.Id); Assert.Equal("Retain this newer draft", notebook.DraftTitle);
            Assert.Equal("Retain exact newer body\n", notebook.DraftDocument.PlainText); Assert.True(notebook.IsDirty);
            Assert.False(notebook.OpenLinkedItemCommand.IsRunning);
        }
        finally { release.TrySetResult(); await navigation.WaitAsync(TimeSpan.FromSeconds(10)); }
    }

    [Theory]
    [InlineData("resolution")] [InlineData("round-trip")] [InlineData("save-completion")]
    public async Task LinkedShellRejectsAbandonedSelectionAndCanNavigateAgain(string boundary)
    {
        var store = new NotebookFake(); var target = Guid.NewGuid();
        var origin = NotebookFake.Note("Origin") with { Document = NotebookEditingTests.Text("Origin body"), Links = [new(NotebookTargetKind.TradingSetup, target, "Study")] };
        var other = NotebookFake.Note("Other") with { Document = NotebookEditingTests.Text("Other body") };
        store.Notes.AddRange([origin, other]);
        static Task<ImmutableArray<NotebookResolvedLink>> Resolve(ImmutableArray<NotebookLink> links, CancellationToken _) =>
            Task.FromResult<ImmutableArray<NotebookResolvedLink>>([.. links.Select(l => new NotebookResolvedLink(l, NotebookTargetAvailability.Available, "Study"))]);
        store.OnResolve = Resolve;
        var choices = new NotebookChoices { Choice = NotebookLeaveChoice.Save };
        using var notebook = new NotebookWorkspaceViewModel(store, new FakeDialogService(), choices);
        var fixture = CreateFixture(notebook: notebook); using var shell = fixture.Main;
        shell.NavigateCommand.Execute(NavigationDestination.Notebook); await notebook.LoadTask;
        notebook.SelectedNote = notebook.Notes.Single(n => n.Id == origin.Id); await notebook.LoadTask;
        var item = notebook.LinkedItems.Single(); var originRow = notebook.SelectedNote!;
        var otherRow = notebook.Notes.Single(n => n.Id == other.Id);
        var now = DateTimeOffset.UtcNow;
        fixture.SetupReader.DetailsToReturn = new(target, "Study", "Description", false, now, now);
        using var reads = new PausedNotebookReads();
        bool changed = false;
        void ChangeSelection()
        {
            changed = true; reads.Select(notebook, otherRow);
            if (boundary == "round-trip") reads.Select(notebook, originRow);
        }
        var pending = new TaskCompletionSource<ImmutableArray<NotebookResolvedLink>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var writeEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var writeResult = new TaskCompletionSource<NotebookWriteResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Saved(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            // Save has published the origin and released write ownership, but its
            // asynchronous leave guard has not returned to the shell yet.
            if (e.PropertyName == nameof(notebook.IsWriting) && !notebook.IsWriting && !changed) ChangeSelection();
        }
        if (boundary == "save-completion")
        {
            notebook.DraftTitle = "Saved origin";
            store.OnWrite = (_, _) => { writeEntered.TrySetResult(); return writeResult.Task; };
            notebook.PropertyChanged += Saved;
        }
        else store.OnResolve = (_, _) => pending.Task;
        var navigation = notebook.OpenLinkedItemCommand.ExecuteAsync(item);
        if (boundary == "save-completion")
        {
            await writeEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(NavigationDestination.Notebook, shell.CurrentDestination);
            var saved = origin with { Title = "Saved origin", Version = origin.Version + 1 };
            store.Notes[0] = saved; writeResult.SetResult(new(NotebookWriteStatus.Success, saved));
        }
        else
        {
            ChangeSelection();
            Assert.Equal(origin.Id, notebook.Note!.Id); Assert.False(notebook.LoadTask.IsCompleted);
            pending.SetResult([new(item.Link, NotebookTargetAvailability.Available, "Study")]);
        }
        await navigation.WaitAsync(TimeSpan.FromSeconds(10)); notebook.PropertyChanged -= Saved;
        Assert.True(changed); Assert.Equal(NavigationDestination.Notebook, shell.CurrentDestination);
        Assert.False(shell.CanReturnToNotebook); Assert.False(shell.ReturnToNotebookCommand.CanExecute(null));
        Assert.False(notebook.OpenLinkedItemCommand.IsRunning);
        Assert.Equal(boundary == "save-completion" ? 1 : 0, choices.Prompts);
        Assert.Equal(boundary == "save-completion" ? 1 : 0, store.Writes);
        Assert.Equal("Other", store.Notes.Single(n => n.Id == other.Id).Title);
        store.OnResolve = Resolve; store.OnWrite = null;
        reads.Dispose(); await notebook.LoadTask;
        notebook.SelectedNote = notebook.Notes.Single(n => n.Id == origin.Id); await notebook.LoadTask;
        await notebook.OpenLinkedItemCommand.ExecuteAsync(notebook.LinkedItems.Single());
        Assert.Equal(NavigationDestination.Setups, shell.CurrentDestination); Assert.True(shell.CanReturnToNotebook);
        shell.ReturnToNotebookCommand.Execute(null); await notebook.LoadTask;
        Assert.Equal(origin.Id, notebook.Note!.Id); Assert.Equal("Origin body\n", notebook.DraftDocument.PlainText);
        Assert.False(shell.CanReturnToNotebook);
    }

    [Theory]
    [InlineData(NotebookTargetKind.Trade)] [InlineData(NotebookTargetKind.TradingSetup)]
    public async Task LinkedIdentityOpensExistingDetailsAndReturnsToSameNotebookContext(NotebookTargetKind kind)
    {
        var store = new NotebookFake(); var target = Guid.NewGuid(); var folder = new NotebookNamedItem(Guid.NewGuid(), "Research", 1); store.Folders.Add(folder);
        var tag = new NotebookNamedItem(Guid.NewGuid(), "Context", 1); store.Tags.Add(tag);
        var note = NotebookFake.Note("Linked research details", folder.Id) with { Document = NotebookEditingTests.Text("Exact body"), TagIds = [tag.Id], Links = [new(kind, target, "Original label")] };
        store.Notes.Add(note); store.OnResolve = (links, _) => Task.FromResult<ImmutableArray<NotebookResolvedLink>>([.. links.Select(l => new NotebookResolvedLink(l, NotebookTargetAvailability.Available, "Current label"))]);
        using var notebook = new NotebookWorkspaceViewModel(store, new FakeDialogService(), new NotebookChoices { Choice = NotebookLeaveChoice.Save });
        var fixture = CreateFixture(notebook: notebook); using var shell = fixture.Main;
        shell.NavigateCommand.Execute(NavigationDestination.Notebook); await notebook.LoadTask;
        notebook.Scope = notebook.Scopes.Single(x => x.FolderId == folder.Id); await notebook.LoadTask;
        notebook.SearchText = "details"; await notebook.SearchCommand.ExecuteAsync(null);
        await notebook.ToggleTagFilterCommand.ExecuteAsync(notebook.Tags.Single(x => x.Id == tag.Id));
        notebook.Sort = NotebookWorkspaceViewModel.SortOptions[1]; await notebook.LoadTask;
        notebook.SelectedNote = notebook.Notes[0]; await notebook.LoadTask;
        var now = DateTimeOffset.UtcNow;
        fixture.SetupReader.DetailsToReturn = new(target, "Actual setup", "Description", false, now, now);
        // Identity navigation is independent of ordinary browse membership and filters.
        var row = new PersonalTradingJournal.Application.Trades.TradeListItem(target, Guid.NewGuid(), "Account", Guid.NewGuid(), "NQ",
            PersonalTradingJournal.Domain.Trades.TradeDirection.Long, PersonalTradingJournal.Domain.Trades.TradeStatus.Closed,
            now, now, 0, 100, 101, 0, 20, 20, "USD", 1);
        fixture.TradeDetailReader.EnqueueResult(CreateTradeDetail(row));
        notebook.DraftTitle = "Saved before details";
        await notebook.OpenLinkedItemCommand.ExecuteAsync(notebook.LinkedItems.Single());
        Assert.Equal(kind == NotebookTargetKind.Trade ? NavigationDestination.Trades : NavigationDestination.Setups, shell.CurrentDestination);
        if (kind == NotebookTargetKind.Trade) Assert.Equal(target, fixture.Trades.SelectedTradeDetail!.Id);
        else Assert.Equal(target, fixture.Setups.SelectedTradingSetup!.Id);
        Assert.True(shell.CanReturnToNotebook); shell.ReturnToNotebookCommand.Execute(null); await notebook.LoadTask;
        Assert.Equal(NavigationDestination.Notebook, shell.CurrentDestination); Assert.Equal(note.Id, notebook.Note!.Id);
        Assert.Equal(folder.Id, notebook.Scope!.FolderId); Assert.Equal("Saved before details", notebook.DraftTitle);
        Assert.Equal("details", notebook.SearchText); Assert.Equal(tag.Id, Assert.Single(notebook.SelectedTagFilters).Id);
        Assert.Equal(NotebookSort.Title, notebook.Sort.Value);
        Assert.Equal("Exact body\n", notebook.DraftDocument.PlainText); Assert.False(notebook.IsDirty); Assert.Equal(1, store.Writes);
    }
    [Theory]
    [InlineData("cancel")] [InlineData("failed-save")] [InlineData("missing-target")] [InlineData("failed-details")]
    public async Task FailedLinkedNavigationKeepsNotebookAndEveryDraftField(string failure)
    {
        var store = new NotebookFake(); var target = Guid.NewGuid();
        store.Notes.Add(NotebookFake.Note("Research") with { Document = NotebookEditingTests.Text("Original"), Links = [new(NotebookTargetKind.TradingSetup, target, "Study")] });
        store.OnResolve = (links, _) => Task.FromResult<ImmutableArray<NotebookResolvedLink>>([.. links.Select(l => new NotebookResolvedLink(l, NotebookTargetAvailability.Available, "Study"))]);
        var choices = new NotebookChoices { Choice = failure is "missing-target" or "failed-details" ? NotebookLeaveChoice.Discard : failure == "cancel" ? NotebookLeaveChoice.Cancel : NotebookLeaveChoice.Save };
        using var vm = new NotebookWorkspaceViewModel(store, new FakeDialogService(), choices);
        var f = CreateFixture(notebook: vm); using var shell = f.Main;
        shell.NavigateCommand.Execute(NavigationDestination.Notebook); await vm.LoadTask; vm.SelectedNote = vm.Notes[0]; await vm.LoadTask;
        vm.DraftTitle = "Retain title"; vm.SetDraftDocument(NotebookEditingTests.Text("Retain exact body"));
        if (failure == "failed-save") store.NextWrite = NotebookWriteStatus.StorageFailure;
        if (failure == "failed-details") f.SetupReader.DetailsException = new IOException("private failure");
        await vm.OpenLinkedItemCommand.ExecuteAsync(vm.LinkedItems.Single());
        Assert.Equal(NavigationDestination.Notebook, shell.CurrentDestination); Assert.Equal("Retain title", vm.DraftTitle);
        Assert.Equal("Retain exact body\n", vm.DraftDocument.PlainText); Assert.True(vm.IsDirty); Assert.Single(vm.Note!.Links);
        Assert.DoesNotContain("private", vm.LinkMessage);
        Assert.False(vm.HasLeaveConsent); // Failed destination recovery must resume the retained draft, not keep discard consent.
    }
}
