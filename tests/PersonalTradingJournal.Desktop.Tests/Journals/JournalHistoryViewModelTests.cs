using System.Globalization;
using PersonalTradingJournal.Application.Journals;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Journals;
using PersonalTradingJournal.Domain.Journals;

namespace PersonalTradingJournal.Desktop.Tests.Journals;

public sealed class JournalHistoryViewModelTests
{
    private static readonly DateOnly Day = new(2026, 10, 5);

    [Fact]
    public async Task SupersededSearchCannotPublishRowsOrHighlightAnUnappliedQuery()
    {
        var reader = new JournalHistoryTestReader();
        var first = reader.Add(Day);
        var latest = reader.Add(Day.AddDays(-1)) with
        {
            Excerpt = new(JournalHistoryField.WentWell, "Early EXIT avoided")
        };
        var vm = new JournalHistoryViewModel(reader, _ => true);
        await vm.ActivateAsync(null);
        var started = Signal();
        var pending = new TaskCompletionSource<JournalHistoryPage<JournalHistoryItem>>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken token = default;
        reader.Browse = (_, _, ct) =>
        {
            token = ct;
            started.TrySetResult();
            return pending.Task;
        };
        vm.Search = "First";
        Task old = vm.ApplyCommand.ExecuteAsync(null);
        await Wait(started.Task);
        reader.Browse = (_, _, _) => Task.FromResult(new JournalHistoryPage<JournalHistoryItem>([latest], 1, 1, 10));
        vm.Search = "exit";
        await vm.ApplyCommand.ExecuteAsync(null);
        Assert.True(token.IsCancellationRequested);
        vm.Search = "avoided";
        pending.SetResult(new([first], 25, 1, 10));
        await Wait(old);
        var row = Assert.Single(vm.Entries);
        Assert.Equal(latest.Id, row.Item.Id);
        Assert.Equal("EXIT", row.Match);
        Assert.Equal("Early ", row.BeforeMatch);
        Assert.Equal(" avoided", row.AfterMatch);
        Assert.Contains("Select Search", vm.StatusText);
        Assert.False(vm.ShowPaging);
        vm.Deactivate();
    }

    [Fact]
    public async Task ExactScopeCurrentPreviewIsBoundedAndDoesNotChangeAggregatePageOrEditor()
    {
        var reader = new JournalHistoryTestReader();
        Guid account = Guid.NewGuid();
        for (int i = 0; i < 20; i++) reader.Add(new DateOnly(2026, 10, 7).AddDays(-i), i % 2 == 0 ? null : account, 3);
        var repository = new HistoryRepositoryProbe(reader);
        int edits = 0;
        var vm = new JournalHistoryViewModel(reader, _ => { edits++; return true; }, repository);
        await vm.ActivateAsync(null);
        await vm.NextCommand.ExecuteAsync(null);
        var rows = vm.Entries;
        var row = rows.First(r => r.Item.AccountId == account);
        string longText = new('x', 500);
        reader.Entries[row.Item.Id] = DailyJournalEntry.Rehydrate(row.Item.Id, row.Item.TradingDate, account,
            longText, true, 3, JournalHistoryTestReader.Now, JournalHistoryTestReader.Now, new("One\nTwo\nThree\nFour", "", "Next"));
        await vm.OpenCommand.ExecuteAsync(row);
        Assert.Equal((row.Item.TradingDate, account), repository.Reads.Single());
        Assert.Same(rows, vm.Entries);
        Assert.Equal("Page 2 · 20 reviews", vm.PageText);
        Assert.Equal(0, edits);
        Assert.Equal(3, vm.Previews.Count);
        Assert.Equal(new string('x', 240) + "…", vm.Previews[0].Text);
        Assert.Equal("One\nTwo\nThree…", vm.Previews[1].Text);
        Assert.Equal("Next", vm.Previews[2].Text);
        vm.CloseReviewCommand.Execute(null);
        Assert.Empty(vm.Previews);
        Assert.Same(rows, vm.Entries);
        vm.Deactivate();
    }

    [Fact]
    public async Task LatePreviewCannotPopulateAnotherRowOrChangeFilter()
    {
        var reader = new JournalHistoryTestReader();
        var first = reader.Add(new(2026, 10, 7), Guid.NewGuid());
        reader.Add(new(2026, 10, 6), revision: 2);
        var pending = new TaskCompletionSource<DailyJournalDetails?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken token = default;
        var repository = new HistoryRepositoryProbe(reader);
        var stale = repository.Details(first.TradingDate, first.AccountId);
        repository.Read = (date, account, ct) =>
        {
            if (account != first.AccountId) return Task.FromResult(repository.Details(date, account));
            token = ct; started.TrySetResult(); return pending.Task;
        };
        var vm = new JournalHistoryViewModel(reader, _ => true, repository);
        await vm.ActivateAsync(null);
        var list = vm.Entries;
        Task old = vm.OpenCommand.ExecuteAsync(list[0]);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await vm.OpenCommand.ExecuteAsync(list[1]);
        Assert.True(token.IsCancellationRequested);
        pending.SetResult(stale);
        await old;
        Assert.Contains("text 2", vm.Previews[0].Text);
        Assert.Same(list[1], vm.SelectedEntry);
        Assert.Same(list, vm.Entries);
        Assert.Equal("Page 1 · 2 reviews", vm.PageText);
        vm.Deactivate();
    }

    [Fact]
    public async Task AggregatePageAndEditorAreUnaffectedByViewingSwitchingAndClosingScopedRows()
    {
        var reader = new JournalHistoryTestReader();
        Guid p21 = Guid.NewGuid(), other = Guid.NewGuid();
        for (int i = 0; i < 20; i++) reader.Add(Day.AddDays(-i), i % 3 == 0 ? null : i % 3 == 1 ? p21 : other);
        int editorNavigations = 0;
        var vm = new JournalHistoryViewModel(reader, _ => { editorNavigations++; return true; });
        await vm.ActivateAsync(null);
        await vm.NextCommand.ExecuteAsync(null);
        var rows = vm.Entries;
        var ids = rows.Select(r => r.Item.Id).ToArray();
        string page = vm.PageText, count = vm.Heading;
        var row = rows.First(r => r.Item.AccountId == p21);
        await vm.OpenCommand.ExecuteAsync(row);
        Assert.Same(vm, row.Review);
        Assert.Equal("Close review", row.ActionLabel);
        Assert.Same(row, vm.SelectedEntry);
        await vm.OpenCommand.ExecuteAsync(row);
        Assert.False(row.IsExpanded);
        Assert.Equal("Open review", row.ActionLabel);
        Assert.Null(vm.SelectedEntry);
        await vm.OpenCommand.ExecuteAsync(row);
        await vm.OpenCommand.ExecuteAsync(rows.First(r => r.Item.AccountId == other));
        Assert.Null(row.Review);
        Assert.Equal("Open review", row.ActionLabel);
        Assert.Single(rows, r => r.Review is not null);
        await vm.OpenCommand.ExecuteAsync(vm.SelectedEntry);
        Assert.All(rows, r => Assert.Null(r.Review));
        Assert.All(rows, r => Assert.Equal("Open review", r.ActionLabel));
        Assert.Same(rows, vm.Entries);
        Assert.Equal(ids, vm.Entries.Select(r => r.Item.Id));
        Assert.Equal(page, vm.PageText);
        Assert.Equal(count, vm.Heading);
        Assert.Equal("Page 2 · 20 reviews", page);
        Assert.Equal(0, editorNavigations);
        vm.Deactivate();
    }

    [Fact]
    public async Task PagesAndScopesAreBoundedAndDoNotEagerlyReadText()
    {
        var reader = new JournalHistoryTestReader();
        var account = Guid.NewGuid();
        for (int i = 0; i < 43; i++) reader.Add(Day.AddDays(-i));
        var scoped = reader.Add(Day, account, 23);
        var vm = new JournalHistoryViewModel(reader, _ => true);
        await vm.ActivateAsync(null);
        Assert.Equal(10, vm.Entries.Count);
        Assert.Equal("2026-10-05", vm.Entries[0].DateText);
        await vm.NextCommand.ExecuteAsync(null);
        Assert.Equal("2026-09-26", vm.Entries[0].DateText);
        await vm.NextCommand.ExecuteAsync(null);
        await vm.NextCommand.ExecuteAsync(null);
        await vm.NextCommand.ExecuteAsync(null);
        Assert.Equal(4, vm.Entries.Count);
        Assert.False(vm.NextCommand.CanExecute(null));
        await vm.PreviousCommand.ExecuteAsync(null);
        Assert.Contains("Page 4", vm.PageText);
        await vm.SetScopeAsync(account);
        Assert.Equal(scoped.Id, Assert.Single(vm.Entries).Item.Id);
        Assert.Contains("inactive", vm.Entries[0].ScopeText);
        await vm.OpenCommand.ExecuteAsync(vm.Entries[0]);
        await vm.SetScopeAsync(null);
        Assert.Null(vm.SelectedEntry);
        Assert.Contains("Page 1", vm.PageText);
        Assert.Equal("Review History · 44 reviews", vm.Heading);
        vm.Deactivate();
    }

    [Fact]
    public async Task HistoryOpenHonorsEditorsDirtyTextAndAnswersGuardAndIgnoresObsoleteRow()
    {
        var reader = new JournalHistoryTestReader();
        var target = reader.Add(Day.AddDays(-1));
        var repository = new Repository { Entry = DailyJournalEntry.Rehydrate(target.Id, target.TradingDate, null,
            "", true, 1, JournalHistoryTestReader.Now, JournalHistoryTestReader.Now) };
        var dialogs = new FakeDialogService();
        var vm = new JournalViewModel(repository, new FakeTradingAccountReader(), dialogs,
            new(new FakeTradingCalendarDayReader(), new FakeTradingAccountReader()), new Clock(), reader);
        await vm.ActivateAsync();
        vm.OpenEditorCommand.Execute(null);
        vm.Text = "local unsaved text";
        vm.WentWell = "local answer";
        var row = vm.History!.Entries[0];
        await vm.History.OpenCommand.ExecuteAsync(row);
        Assert.Null(dialogs.ConfirmationRequest); // Read-only viewing leaves local fields alone.
        vm.History.OpenInEditorCommand.Execute(null);
        Assert.NotNull(dialogs.ConfirmationRequest);
        Assert.Equal(Day, DateOnly.FromDateTime(vm.SelectedDate!.Value));
        Assert.Equal("local unsaved text", vm.Text);
        Assert.Equal("local answer", vm.WentWell);
        Assert.Same(row, vm.History.SelectedEntry);
        dialogs.ConfirmationResult = true;
        vm.History.OpenInEditorCommand.Execute(null);
        await vm.LoadTask;
        vm.OpenEditorCommand.Execute(null);
        Assert.Equal(row.Item.TradingDate, DateOnly.FromDateTime(vm.SelectedDate!.Value));
        Assert.Equal(row, vm.History.SelectedEntry);
        vm.Text = "new local draft";
        Assert.Equal("new local draft", vm.Text);
        Assert.Equal(0, repository.Writes);
        await vm.History.RefreshAsync(); // Background metadata refresh, not the user-requested combined Refresh.
        await vm.History.OpenCommand.ExecuteAsync(row); // Old button after rebind is ignored.
        Assert.Equal("new local draft", vm.Text);
        await vm.History.OpenCommand.ExecuteAsync(vm.History.Entries[0]); // Same key preserves dirty edits without arming Calendar reactivation.
        Assert.Equal("new local draft", vm.Text);
        Assert.True(vm.TryLeave()); // Explicit discard on leaving must still take effect on return.
        vm.Deactivate();
        await vm.ActivateAsync();
        vm.OpenEditorCommand.Execute(null);
        Assert.Empty(vm.Text);
        vm.Deactivate();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LateAccountPageCannotReplaceNewScopeAndCancellationTokenIsObserved(bool returnToAll)
    {
        var started = Signal();
        var delayed = new TaskCompletionSource<JournalHistoryPage<JournalHistoryItem>>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken token = default;
        Guid account = Guid.NewGuid();
        var reader = new JournalHistoryTestReader();
        var old = reader.Add(Day);
        var current = reader.Add(Day, account);
        reader.Browse = (scope, page, ct) =>
        {
            if (scope == (returnToAll ? account : (Guid?)null)) { token = ct; started.TrySetResult(); return delayed.Task; }
            return Task.FromResult(new JournalHistoryPage<JournalHistoryItem>(returnToAll ? [old, current] : [current], returnToAll ? 2 : 1, page, 10));
        };
        var vm = new JournalHistoryViewModel(reader, _ => true);
        Task first = vm.ActivateAsync(returnToAll ? account : null);
        await Wait(started.Task);
        await vm.SetScopeAsync(returnToAll ? null : account);
        Assert.True(token.IsCancellationRequested);
        delayed.SetResult(new([old], 1, 1, 20));
        await Wait(first);
        Assert.Equal(returnToAll ? 2 : 1, vm.Entries.Count);
        Assert.Equal(returnToAll ? "Review History · 2 reviews" : "Review History · 1 review", vm.Heading);
        Assert.Equal(returnToAll ? "Page 1 · 2 reviews" : "Page 1 · 1 review", vm.PageText);
        Assert.Equal(account, vm.Entries[^1].Item.AccountId);
        vm.Deactivate();
    }

    [Fact]
    public async Task EmptyErrorsAndCancelledReadsHaveExplicitRecoveryWithoutScopeFallback()
    {
        var reader = new JournalHistoryTestReader();
        Guid account = Guid.NewGuid();
        var vm = new JournalHistoryViewModel(reader, _ => true);
        await vm.ActivateAsync(account);
        Assert.Contains("No saved reviews", vm.StatusText);
        reader.Browse = (_, _, _) => throw new InvalidOperationException("injected");
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Contains("Refresh to retry", vm.StatusText);
        var started = Signal();
        var pending = new TaskCompletionSource<JournalHistoryPage<JournalHistoryItem>>(TaskCreationOptions.RunContinuationsAsynchronously);
        reader.Browse = (_, _, _) => { started.TrySetResult(); return pending.Task; };
        Task refresh = vm.RefreshCommand.ExecuteAsync(null);
        await Wait(started.Task);
        vm.CancelCommand.Execute(null);
        pending.SetResult(new([], 0, 1, 20));
        await Wait(refresh);
        Assert.Contains("cancelled", vm.StatusText);
        reader.Browse = null;
        var item = reader.Add(Day, account);
        reader.Items[0] = item with { AccountName = null, AccountState = DailyJournalAccountState.Unavailable };
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(account, Assert.Single(vm.Entries).Item.AccountId);
        Assert.Contains("unavailable", vm.Entries[0].ScopeText);
        Assert.Contains("scope retained", vm.Entries[0].ScopeText);
        vm.Deactivate();
    }

    internal sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => JournalHistoryTestReader.Now; }
    [Theory]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(11)]
    [InlineData(20)]
    public async Task ReviewPagesContainTenEntriesWithStableOrderAndExactNavigation(int count)
    {
        var reader = new JournalHistoryTestReader();
        for (int i = 0; i < count; i++) reader.Add(Day.AddDays(-i));
        var vm = new JournalHistoryViewModel(reader, _ => true);
        await vm.ActivateAsync(null);
        var firstIds = vm.Entries.Select(r => r.Item.Id).ToArray();
        Assert.Equal(Math.Min(10, count), firstIds.Length);
        Assert.False(vm.PreviousCommand.CanExecute(null));
        Assert.Equal(count > 10, vm.NextCommand.CanExecute(null));
        Assert.Equal(reader.Items.Take(10).Select(r => r.Id), firstIds);
        if (count > 10)
        {
            await vm.NextCommand.ExecuteAsync(null);
            Assert.Equal(count - 10, vm.Entries.Count);
            Assert.Equal(Day.AddDays(-10), vm.Entries[0].Item.TradingDate);
            Assert.True(vm.PreviousCommand.CanExecute(null));
            Assert.False(vm.NextCommand.CanExecute(null));
            await vm.PreviousCommand.ExecuteAsync(null);
            Assert.Equal(firstIds, vm.Entries.Select(r => r.Item.Id));
        }
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(firstIds, vm.Entries.Select(r => r.Item.Id));
        vm.Deactivate();
    }

    [Fact]
    public async Task CloseReviewPreservesDirtyEditorDateScopeAndPage()
    {
        var reader = new JournalHistoryTestReader();
        for (int i = 0; i < 11; i++) reader.Add(Day.AddDays(-i), revision: 23);
        var repository = new Repository();
        var vm = new JournalViewModel(repository, new FakeTradingAccountReader(), new FakeDialogService(),
            new(new FakeTradingCalendarDayReader(), new FakeTradingAccountReader()), new Clock(), reader);
        await vm.ActivateAsync();
        var history = vm.History!;
        await history.NextCommand.ExecuteAsync(null);
        var row = Assert.Single(history.Entries);
        await history.OpenCommand.ExecuteAsync(row);
        await vm.LoadTask;
        vm.OpenEditorCommand.Execute(null);
        vm.Text = "local journal";
        vm.WentWell = "local well";
        vm.NeedsImprovement = "local improve";
        vm.NextTradingDay = "local next";
        Assert.Same(row, history.SelectedEntry);
        await history.OpenCommand.ExecuteAsync(row);
        Assert.False(history.HasSelectedEntry);
        Assert.False(history.CloseReviewCommand.CanExecute(null));
        Assert.Equal("Page 2 · 11 reviews", history.PageText);
        Assert.Same(row, Assert.Single(history.Entries));
        Assert.Equal(Day, DateOnly.FromDateTime(vm.SelectedDate!.Value)); // Viewing never changes the editor date.
        Assert.Null(vm.SelectedAccount.Id);
        Assert.Equal(new[] { "local journal", "local well", "local improve", "local next" },
            new[] { vm.Text, vm.WentWell, vm.NeedsImprovement, vm.NextTradingDay });
        Assert.True(vm.IsDirty);
        Assert.True(vm.IsEditorOpen);
        Assert.Equal(0, repository.Writes);
        vm.Deactivate();
    }

    [Fact]
    public async Task FailedReviewReadKeepsToggleExpandedUntilClosedAndRefreshReattachesOnlySelectedRow()
    {
        var reader = new JournalHistoryTestReader();
        reader.Add(Day); reader.Add(Day.AddDays(-1), Guid.NewGuid());
        var repository = new HistoryRepositoryProbe(reader);
        var vm = new JournalHistoryViewModel(reader, _ => true, repository);
        await vm.ActivateAsync(null);
        var row = vm.Entries[1];
        repository.Read = (_, _, _) => throw new InvalidOperationException("Synthetic read failure");
        await vm.OpenCommand.ExecuteAsync(row);
        Assert.Contains("could not be loaded", vm.PreviewStatus);
        Assert.True(row.IsExpanded); Assert.Equal("Close review", row.ActionLabel);
        await vm.OpenCommand.ExecuteAsync(row);
        Assert.False(row.IsExpanded); Assert.False(vm.HasSelectedEntry);
        repository.Read = null;
        await vm.OpenCommand.ExecuteAsync(row);
        await vm.RefreshAsync();
        var refreshed = vm.Entries.Single(r => r.Item.Id == row.Item.Id);
        Assert.NotSame(row, refreshed);
        Assert.Same(refreshed, vm.SelectedEntry);
        Assert.Single(vm.Entries, r => r.IsExpanded);
        Assert.Equal("Close review", refreshed.ActionLabel);
        await vm.OpenCommand.ExecuteAsync(row); // Disconnected old button cannot change selection.
        Assert.Same(refreshed, vm.SelectedEntry);
        await vm.OpenCommand.ExecuteAsync(refreshed);
        Assert.False(vm.HasSelectedEntry);
        vm.Deactivate();
    }

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static Task Wait(Task task) => task.WaitAsync(TimeSpan.FromSeconds(10));
    private sealed class Repository : IDailyJournalRepository
    {
        public Task<DailyJournalWriteResult> DeleteAsync(DeleteDailyJournalCommand command, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public int Writes { get; private set; }
        public DailyJournalEntry? Entry { get; init; }
        public Task<DailyJournalDetails?> GetAsync(DateOnly tradingDate, Guid? tradingAccountId = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<DailyJournalDetails?>(Entry?.TradingDate == tradingDate && Entry.TradingAccountId == tradingAccountId
                ? new(Entry, DailyJournalAccountState.AllAccounts, null) : null);
        public Task<DailyJournalWriteResult> CreateAsync(CreateDailyJournalCommand command, CancellationToken cancellationToken = default) { Writes++; throw new NotSupportedException(); }
        public Task<DailyJournalWriteResult> UpdateAsync(UpdateDailyJournalCommand command, CancellationToken cancellationToken = default) { Writes++; throw new NotSupportedException(); }
    }
}
