using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.Calendar;
using PersonalTradingJournal.Application.Journals;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.Tests.CalendarPage;
using PersonalTradingJournal.Desktop.ViewModels.Calendar;
using PersonalTradingJournal.Domain.Accounts;

namespace PersonalTradingJournal.Desktop.Tests.Journals;

public sealed class CalendarDayJournalsTests
{
    private static readonly DateOnly Date = new(2026, 10, 1);

    [Fact]
    public async Task MixedDayReportsBothCountsAndRefreshesWhenTheDraftIsCompleted()
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        Guid account = await AddAccount(db, "P 21");
        await db.Repository.CreateAsync(new(Date, null, "Complete", false));
        var draft = (await db.Repository.CreateAsync(new(Date, account, "Draft"))).Journal!.Entry;
        var vm = Create(db);
        try
        {
            await vm.ActivateAsync();
            await vm.SelectDayCommand.ExecuteAsync(Cell(vm));
            Assert.Equal("2 Journals · 1 Draft · 1 Completed", vm.DayJournalStatusMessage);
            await db.Repository.UpdateAsync(new(draft.Id, draft.Revision, "Ready", false));
            await vm.RefreshDayJournalsCommand.ExecuteAsync(null);
            Assert.Equal("2 Journals · 0 Draft · 2 Completed", vm.DayJournalStatusMessage);
        }
        finally { vm.Deactivate(); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RefreshKeepsAddSeparateFromAnOccupiedCardEvenAfterACollision(bool attemptSave)
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        var saved = (await db.Repository.CreateAsync(new(Date, null, "Existing draft"))).Journal!.Entry;
        var dialogs = new FakeDialogService();
        var vm = Create(db, dialogs: dialogs);
        try
        {
            await vm.ActivateAsync();
            await vm.SelectDayCommand.ExecuteAsync(Cell(vm));
            await vm.AddDayJournalCommand.ExecuteAsync(null);
            var editor = vm.InlineJournal!;
            if (attemptSave)
            {
                editor.Text = "New text";
                await editor.SaveCommand.ExecuteAsync(null);
                Assert.False(editor.SaveCommand.CanExecute(null));
                await vm.RefreshDayJournalsCommand.ExecuteAsync(null);
                Assert.Equal("New text", editor.Text);
                dialogs.ConfirmationResult = true;
            }

            await vm.RefreshDayJournalsCommand.ExecuteAsync(null);
            Assert.Same(editor, vm.DetachedInlineJournal);
            Assert.True(editor.IsEditorOpen);
            Assert.Null(editor.JournalId);
            Assert.Empty(editor.Text);
            Assert.False(editor.DeleteCommand.CanExecute(null));
            Assert.Equal(saved.Id, Assert.Single(vm.DayJournals).Id);
            editor.Text = "Still a new entry";
            await editor.SaveDraftAndCloseCommand.ExecuteAsync(null);
            Assert.Equal("Still a new entry", editor.Text);
            Assert.Equal("Existing draft", (await db.Repository.GetAsync(Date))!.Entry.Text);
        }
        finally { vm.Deactivate(); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SavedAddDoesNotFollowAReplacementOnRefresh(bool draft)
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        var vm = Create(db);
        try
        {
            await vm.ActivateAsync();
            await vm.SelectDayCommand.ExecuteAsync(Cell(vm));
            await vm.AddDayJournalCommand.ExecuteAsync(null);
            var editor = vm.InlineJournal!;
            editor.Text = "Original";
            await (draft ? editor.SaveDraftAndCloseCommand : editor.SaveCommand).ExecuteAsync(null);
            await vm.JournalLoadTask;
            var original = Assert.Single(vm.DayJournals).Details.Entry;
            Assert.Same(editor, Assert.Single(vm.DayJournals).ExpandedJournal);
            await db.Repository.DeleteAsync(new(original.Id, original.Revision));
            var replacement = (await db.Repository.CreateAsync(new(Date, null, "Replacement"))).Journal!.Entry;

            await vm.RefreshDayJournalsCommand.ExecuteAsync(null);
            Assert.Null(vm.InlineJournal);
            Assert.Equal(original.Id, editor.JournalId);
            Assert.False(editor.DeleteCommand.CanExecute(null));
            var card = Assert.Single(vm.DayJournals);
            Assert.Equal(replacement.Id, card.Id);
            Assert.False(card.IsExpanded);
            await vm.OpenDayJournalCommand.ExecuteAsync(card);
            Assert.Equal(replacement.Id, vm.InlineJournal!.JournalId);
            Assert.Equal("Replacement", vm.InlineJournal.Text);
        }
        finally { vm.Deactivate(); }
    }

    [Fact]
    public async Task ClosingBlankAddReturnsToOriginalCardsEvenWhenBothAccountsAreOccupied()
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        Guid account = await AddAccount(db, "P 21");
        await db.Repository.CreateAsync(new(Date, null, "Original"));
        await db.Repository.CreateAsync(new(Date, account, "Other"));
        var vm = Create(db);
        try
        {
            await vm.ActivateAsync();
            await vm.SelectDayCommand.ExecuteAsync(Cell(vm));
            var cards = vm.DayJournals;
            var day = vm.DayDetails;
            await vm.AddDayJournalCommand.ExecuteAsync(null);
            var editor = vm.InlineJournal!;
            editor.EditorAccount = editor.Accounts.Single(a => a.Id == account);
            editor.CloseEditorCommand.Execute(null);
            Assert.Null(vm.InlineJournal);
            Assert.Same(day, vm.DayDetails);
            Assert.Same(cards, vm.DayJournals);
            Assert.Equal(new[] { "Original", "Other" }, cards.Select(r => r.Text));
            Assert.All(await ((IDailyJournalDayReader)db.Repository).GetDayAsync(Date), detail => Assert.Equal(1, detail.Entry.Revision));
        }
        finally { vm.Deactivate(); }
    }

    [Fact]
    public async Task ExpansionFollowsExactRowAndRefreshHonorsDirtyGuardBeforeAnyListChange()
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        Guid account = await AddAccount(db, "P 21");
        var global = (await db.Repository.CreateAsync(new(Date, null, "Global", false))).Journal!.Entry;
        var scoped = (await db.Repository.CreateAsync(new(Date, account, "Scoped", false))).Journal!.Entry;
        var dialogs = new FakeDialogService();
        var vm = Create(db, dialogs: dialogs);
        try
        {
            await vm.ActivateAsync(); await vm.SelectDayCommand.ExecuteAsync(Cell(vm));
            var rows = vm.DayJournals;
            Assert.All(rows, r => Assert.Equal("Open Journal", r.ActionLabel));
            await vm.OpenDayJournalCommand.ExecuteAsync(rows.Single(r => r.Id == scoped.Id));
            Assert.Equal("Close Journal", rows.Single(r => r.Id == scoped.Id).ActionLabel);
            Assert.Same(vm.InlineJournal, rows.Single(r => r.Id == scoped.Id).ExpandedJournal);
            Assert.Null(vm.DetachedInlineJournal); Assert.Null(vm.SelectedAccount.Id);
            await vm.InlineJournal!.ReopenReviewCommand.ExecuteAsync(null);
            vm.InlineJournal.Text = "Unsaved";
            await vm.OpenDayJournalCommand.ExecuteAsync(rows.Single(r => r.Id == scoped.Id));
            Assert.Equal("Unsaved", vm.InlineJournal.Text);
            Assert.True(rows.Single(r => r.Id == scoped.Id).IsExpanded);
            Assert.Equal("Close Journal", rows.Single(r => r.Id == scoped.Id).ActionLabel);
            await vm.OpenDayJournalCommand.ExecuteAsync(rows.Single(r => r.Id == global.Id));
            Assert.Equal(scoped.Id, vm.InlineJournal.JournalId);
            await db.Repository.UpdateAsync(new(scoped.Id, scoped.Revision, "Concurrent", false, ReopenCompleted: true));
            await vm.RefreshDayJournalsCommand.ExecuteAsync(null);
            Assert.Same(rows, vm.DayJournals); Assert.Equal("Unsaved", vm.InlineJournal.Text);
            dialogs.ConfirmationResult = true;
            await vm.RefreshDayJournalsCommand.ExecuteAsync(null);
            Assert.Equal("Concurrent", vm.InlineJournal.Text);
            Assert.Same(vm.InlineJournal, vm.DayJournals.Single(r => r.Id == scoped.Id).ExpandedJournal);
            await vm.OpenDayJournalCommand.ExecuteAsync(vm.DayJournals.Single(r => r.Id == global.Id));
            Assert.Equal(global.Id, vm.InlineJournal!.JournalId);
            Assert.Single(vm.DayJournals, r => r.ExpandedJournal is not null);
            Assert.Equal("Open Journal", vm.DayJournals.Single(r => r.Id == scoped.Id).ActionLabel);
            await vm.OpenDayJournalCommand.ExecuteAsync(vm.DayJournals.Single(r => r.Id == global.Id));
            Assert.All(vm.DayJournals, r => Assert.Null(r.ExpandedJournal));
            Assert.All(vm.DayJournals, r => Assert.Equal("Open Journal", r.ActionLabel));
            Assert.Null(vm.InlineJournal);
            await vm.OpenDayJournalCommand.ExecuteAsync(vm.DayJournals.Single(r => r.Id == global.Id));
            Assert.Equal(global.Id, vm.InlineJournal!.JournalId);
            Assert.Equal(2, vm.DayJournals.Count); Assert.Equal(Date, vm.SelectedDate);
        }
        finally { vm.Deactivate(); }
    }

    [Fact]
    public async Task FailedInlineReadRetainsCloseToggleAndClosingDoesNotReopenOrWrite()
    {
        var repo = new FakeDailyJournalRepository();
        var vm = await CalendarSummaryFixture.CreateAsync(journalStatusReader: repo, journalRepository: repo,
            journalDialogs: new FakeDialogService());
        try
        {
            var cell = vm.Weeks[0].Days[5];
            await repo.CreateAsync(new(cell.Date, null, "Saved text", false));
            await vm.SelectDayCommand.ExecuteAsync(cell);
            var row = Assert.Single(vm.DayJournals);
            repo.Read = (_, _, _) => throw new InvalidOperationException("Synthetic read failure");
            await vm.OpenDayJournalCommand.ExecuteAsync(row);
            Assert.NotNull(vm.InlineJournal!.ErrorMessage);
            Assert.True(row.IsExpanded); Assert.Equal("Close Journal", row.ActionLabel);
            await vm.OpenDayJournalCommand.ExecuteAsync(row);
            Assert.Null(vm.InlineJournal); Assert.False(row.IsExpanded);
            Assert.Equal("Open Journal", row.ActionLabel);
            Assert.Equal(1, repo.Writes);
            Assert.Same(row, Assert.Single(vm.DayJournals));
            Assert.Equal(cell.Date, vm.SelectedDate);
        }
        finally { vm.Deactivate(); }
    }

    [Fact]
    public async Task OctoberFirstAllAccountsMatchesMarkerAndKeepsSeparateEntriesAndExactEditingTargets()
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        Guid p21 = await AddAccount(db, "P 21"), other = await AddAccount(db, "Other", inactive: true);
        var first = (await db.Repository.CreateAsync(new(Date, p21, "P21 saved text", false))).Journal!.Entry;
        var vm = Create(db, dialogs: new FakeDialogService { ConfirmationResult = true });
        try
        {
            await vm.ActivateAsync(); await vm.SelectDayCommand.ExecuteAsync(Cell(vm));
            Assert.Equal("✓", Cell(vm).JournalIndicatorText);
            Assert.Equal(first.Id, Assert.Single(vm.DayJournals).Id);
            Assert.DoesNotContain("No Journal", vm.DayJournalStatusMessage);
            Assert.True(vm.IsSelectedDayEmpty);
            await db.Repository.CreateAsync(new(Date, null, "Global saved text", false));
            var inactiveDraft = (await db.Repository.CreateAsync(new(Date, other, "Other saved text"))).Journal!.Entry;
            vm.OnJournalCommitted(); await vm.JournalLoadTask;
            Assert.Equal(2, Cell(vm).JournalCount);
            Assert.Equal(0, Cell(vm).DraftJournalCount);
            Assert.Equal(new[] { "General journal", "P 21" }, vm.DayJournals.Select(r => r.AccountLabel));
            Assert.Equal(new[] { "Global saved text", "P21 saved text" }, vm.DayJournals.Select(r => r.Text));
            await vm.OpenDayJournalCommand.ExecuteAsync(vm.DayJournals.Single(r => r.Id == first.Id));
            var editor = vm.InlineJournal!;
            Assert.Equal(first.Id, editor.JournalId); Assert.Equal(p21, editor.EditorAccount.Id);
            Assert.False(editor.IsEditorOpen); Assert.Null(vm.SelectedAccount.Id);
            await editor.ReopenReviewCommand.ExecuteAsync(null);
            editor.Text = "Changed P21";
            await editor.SaveCommand.ExecuteAsync(null); await vm.JournalLoadTask;
            Assert.Equal("Changed P21", vm.DayJournals.Single(r => r.Id == first.Id).Text);
            Assert.Equal("Completed", vm.DayJournals.Single(r => r.Id == first.Id).StateLabel);
            await editor.ReopenReviewCommand.ExecuteAsync(null); editor.WentWell = "Draft answer";
            await editor.SaveDraftAndCloseCommand.ExecuteAsync(null); await vm.JournalLoadTask;
            Assert.Equal("Draft", vm.DayJournals.Single(r => r.Id == first.Id).StateLabel);
            Assert.Equal(1, Cell(vm).DraftJournalCount);
            Assert.Equal("Draft", Cell(vm).JournalIndicatorText);
            await editor.DeleteCommand.ExecuteAsync(null); await vm.JournalLoadTask;
            Assert.Null(Assert.Single(vm.DayJournals).AccountId);
            Assert.Equal(1, Cell(vm).JournalCount);
            Assert.Equal("✓", Cell(vm).JournalIndicatorText);
            vm.CloseInlineJournalCommand.Execute(null);
            vm.SelectedAccount = vm.Accounts.Single(a => a.Id == other); await vm.LoadTask;
            var row = Assert.Single(vm.DayJournals);
            Assert.Equal(other, row.AccountId);
            Assert.Equal(inactiveDraft.Id, row.Id);
            Assert.Equal("Other (inactive)", row.AccountLabel);
            Assert.Equal("Other saved text", row.Text);
            Assert.Equal(1, Cell(vm).JournalCount);
            Assert.Equal("Draft", Cell(vm).JournalIndicatorText);
        }
        finally { vm.Deactivate(); }
    }

    [Fact]
    public async Task AddIsAlwaysExplicitNewFormCollisionKeepsFieldsAndMoveRemovesOldFilteredEntry()
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        Guid account = await AddAccount(db, "P 21");
        await db.Repository.CreateAsync(new(Date, null, "Already global", false));
        var dialogs = new FakeDialogService { ConfirmationResult = true };
        var vm = Create(db, dialogs: dialogs);
        try
        {
            await vm.ActivateAsync(); await vm.SelectDayCommand.ExecuteAsync(Cell(vm));
            await vm.AddDayJournalCommand.ExecuteAsync(null);
            var editor = vm.InlineJournal!;
            Assert.False(editor.IsExisting); Assert.True(editor.IsEditorOpen); Assert.Null(editor.EditorAccount.Id);
            editor.Text = "New Account notes"; editor.WentWell = "Well";
            await editor.SaveCommand.ExecuteAsync(null);
            Assert.True(editor.IsEditorOpen); Assert.Contains("created", editor.ErrorMessage);
            Assert.Equal("New Account notes", editor.Text); Assert.Equal("Well", editor.WentWell);
            editor.EditorAccount = editor.Accounts.Single(a => a.Id == account);
            await editor.SaveDraftAndCloseCommand.ExecuteAsync(null); await vm.JournalLoadTask;
            Assert.Equal(2, vm.DayJournals.Count); Assert.False(editor.IsEditorOpen);
            Assert.Equal("Already global", (await db.Repository.GetAsync(Date))!.Entry.Text);
            vm.CloseInlineJournalCommand.Execute(null);
            vm.SelectedAccount = vm.Accounts.Single(a => a.Id == account); await vm.LoadTask;
            await vm.OpenDayJournalCommand.ExecuteAsync(Assert.Single(vm.DayJournals));
            editor = vm.InlineJournal!;
            var global = (await db.Repository.GetAsync(Date))!.Entry;
            await db.Repository.DeleteAsync(new(global.Id, global.Revision));
            editor.EditorAccount = editor.Accounts.Single(a => a.Id is null);
            await editor.SaveCommand.ExecuteAsync(null); await vm.JournalLoadTask;
            Assert.Empty(vm.DayJournals); Assert.False(Cell(vm).HasJournal);
            Assert.Null(vm.InlineJournal); // No off-filter saved card remains after moving out.
            Assert.Contains("No Journal", vm.DayJournalStatusMessage);
            vm.SelectedAccount = vm.Accounts.Single(a => a.Id is null); await vm.LoadTask;
            Assert.Equal("New Account notes", Assert.Single(vm.DayJournals).Text);
        }
        finally { vm.Deactivate(); }
    }

    [Fact]
    public async Task TradeFailureDoesNotBlockJournalsAndJournalFailureHasIndependentRecoveryWithoutDiscardingEdits()
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        var repo = (IDailyJournalDayReader)db.Repository;
        var reader = new DayReader { Read = repo.GetDayAsync };
        await db.Repository.CreateAsync(new(Date, null, "Saved"));
        var trades = new FakeTradingCalendarDayReader { Handler = (_, _) => throw new InvalidOperationException("Trade failure") };
        var vm = Create(db, reader, trades);
        try
        {
            await vm.ActivateAsync(); await vm.SelectDayCommand.ExecuteAsync(Cell(vm));
            Assert.NotNull(vm.DayErrorMessage); Assert.Equal("Saved", Assert.Single(vm.DayJournals).Text);
            await vm.OpenDayJournalCommand.ExecuteAsync(vm.DayJournals[0]);
            var editor = vm.InlineJournal!; editor.Text = "Unsaved";
            reader.Read = (_, _, _) => throw new InvalidOperationException("Journal failure");
            vm.OnJournalCommitted(); await vm.JournalLoadTask;
            Assert.Contains("could not be loaded", vm.DayJournalStatusMessage);
            Assert.DoesNotContain("No Journal", vm.DayJournalStatusMessage);
            Assert.Equal("Unsaved", editor.Text); Assert.True(editor.IsEditorOpen);
            reader.Read = repo.GetDayAsync;
            await vm.RefreshCommand.ExecuteAsync(null);
            Assert.Equal("Saved", Assert.Single(vm.DayJournals).Text);
            Assert.Same(editor, vm.InlineJournal); Assert.Equal("Unsaved", editor.Text);
            Assert.False(vm.TryCloseInlineJournal());
        }
        finally { vm.Deactivate(); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LateDayOrAccountResultsCannotReplaceCurrentJournalList(bool switchAccount)
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        Guid account = await AddAccount(db, "P 21");
        var old = (await db.Repository.CreateAsync(new(Date, null, "Old"))).Journal!;
        await db.Repository.CreateAsync(new(switchAccount ? Date : Date.AddDays(1), account, "Current"));
        var repo = (IDailyJournalDayReader)db.Repository;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = new TaskCompletionSource<IReadOnlyList<DailyJournalDetails>>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken oldToken = default;
        var reader = new DayReader { Read = (_, _, ct) => { oldToken = ct; started.SetResult(); return pending.Task; } };
        var vm = Create(db, reader);
        try
        {
            await vm.ActivateAsync(); var first = vm.SelectDayCommand.ExecuteAsync(Cell(vm));
            await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            reader.Read = repo.GetDayAsync;
            if (switchAccount) { vm.SelectedAccount = vm.Accounts.Single(a => a.Id == account); await vm.LoadTask; }
            else await vm.SelectDayCommand.ExecuteAsync(Cell(vm, Date.AddDays(1)));
            Assert.True(oldToken.IsCancellationRequested);
            pending.SetResult([old]); await first;
            Assert.Equal("Current", Assert.Single(vm.DayJournals).Text);
        }
        finally { pending.TrySetResult([]); vm.Deactivate(); }
    }

    [Fact]
    public async Task StaleRowCannotOpenReplacementJournalAndOpeningAnotherRowHonorsUnsavedGuard()
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        Guid account = await AddAccount(db, "P 21");
        var original = (await db.Repository.CreateAsync(new(Date, null, "Original"))).Journal!.Entry;
        await db.Repository.CreateAsync(new(Date, account, "Other"));
        var vm = Create(db);
        try
        {
            await vm.ActivateAsync(); await vm.SelectDayCommand.ExecuteAsync(Cell(vm));
            var stale = vm.DayJournals.Single(r => r.Id == original.Id);
            await db.Repository.DeleteAsync(new(original.Id, original.Revision));
            await db.Repository.CreateAsync(new(Date, null, "Replacement"));
            await vm.OpenDayJournalCommand.ExecuteAsync(stale);
            Assert.Contains("moved or deleted", vm.InlineJournal!.ErrorMessage);
            Assert.False(vm.InlineJournal.SaveCommand.CanExecute(null));
            await vm.InlineJournal.ReloadCommand.ExecuteAsync(null);
            Assert.False(vm.InlineJournal.CanEdit);
            vm.CloseInlineJournalCommand.Execute(null);
            await vm.RefreshDayJournalsCommand.ExecuteAsync(null);
            await vm.OpenDayJournalCommand.ExecuteAsync(vm.DayJournals.Single(r => r.AccountId == account));
            var editor = vm.InlineJournal!; editor.Text = "Keep local";
            await vm.OpenDayJournalCommand.ExecuteAsync(vm.DayJournals.Single(r => r.AccountId is null));
            Assert.Same(editor, vm.InlineJournal); Assert.Equal("Keep local", editor.Text);
            await vm.AddDayJournalCommand.ExecuteAsync(null);
            Assert.Same(editor, vm.InlineJournal);
        }
        finally { vm.Deactivate(); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CardDeleteConfirmsExactScopeAndRemovesOnlyItsEntryAndIndicatorContribution(bool expanded)
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        Guid account = await AddAccount(db, "P 21");
        var global = (await db.Repository.CreateAsync(new(Date, null, "Global", false))).Journal!.Entry;
        var scoped = (await db.Repository.CreateAsync(new(Date, account, "Scoped"))).Journal!.Entry;
        var dialogs = new FakeDialogService();
        var vm = Create(db, dialogs: dialogs);
        try
        {
            await vm.ActivateAsync(); await vm.SelectDayCommand.ExecuteAsync(Cell(vm));
            var rows = vm.DayJournals;
            var row = rows.Single(r => r.Id == scoped.Id);
            if (expanded)
            {
                await vm.OpenDayJournalCommand.ExecuteAsync(row);
                vm.InlineJournal!.Text = "Unsaved local text";
                vm.InlineJournal.WentWell = "Unsaved answer";
            }
            var editor = vm.InlineJournal;
            await vm.DeleteDayJournalCommand.ExecuteAsync(row); // Decline destructive confirmation.
            Assert.Same(rows, vm.DayJournals); Assert.Same(editor, vm.InlineJournal);
            Assert.Contains("P 21", dialogs.ConfirmationRequest!.Message);
            Assert.Contains("2026-10-01", dialogs.ConfirmationRequest.Message);
            Assert.Contains("permanently deleted", dialogs.ConfirmationRequest.Message);
            Assert.Contains("unsaved", dialogs.ConfirmationRequest.Message);
            Assert.True(dialogs.ConfirmationRequest.IsDestructive);
            if (expanded) { Assert.Equal("Unsaved local text", editor!.Text); Assert.Equal("Unsaved answer", editor.WentWell); }
            dialogs.ConfirmationResult = true;
            await vm.DeleteDayJournalCommand.ExecuteAsync(row);
            Assert.Equal(global.Id, Assert.Single(vm.DayJournals).Id);
            Assert.Null(await db.Repository.GetAsync(Date, account));
            Assert.NotNull(await db.Repository.GetAsync(Date));
            Assert.Equal("✓", Cell(vm).JournalIndicatorText); Assert.Equal(1, Cell(vm).JournalCount);
            Assert.Null(vm.InlineJournal); Assert.Equal(Date, vm.SelectedDate); Assert.Null(vm.SelectedAccount.Id);
            await vm.DeleteDayJournalCommand.ExecuteAsync(row); // Old disconnected action cannot delete another entry.
            Assert.Equal(global.Id, Assert.Single(vm.DayJournals).Id);
        }
        finally { vm.Deactivate(); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StaleCardDeletePreservesNewerRevisionAndAnyLocalEditor(bool expanded)
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        var saved = (await db.Repository.CreateAsync(new(Date, null, "Original"))).Journal!.Entry;
        var vm = Create(db, dialogs: new FakeDialogService { ConfirmationResult = true });
        try
        {
            await vm.ActivateAsync(); await vm.SelectDayCommand.ExecuteAsync(Cell(vm));
            var rows = vm.DayJournals; var row = Assert.Single(rows);
            if (expanded) { await vm.OpenDayJournalCommand.ExecuteAsync(row); vm.InlineJournal!.Text = "Keep edits"; }
            await db.Repository.UpdateAsync(new(saved.Id, saved.Revision, "Concurrent", true));
            await vm.DeleteDayJournalCommand.ExecuteAsync(row);
            Assert.Same(rows, vm.DayJournals);
            Assert.NotNull(vm.DayJournalError);
            Assert.Contains("Refresh", vm.DayJournalError);
            Assert.Equal("Concurrent", (await db.Repository.GetAsync(Date))!.Entry.Text);
            if (expanded) { Assert.Equal("Keep edits", vm.InlineJournal!.Text); Assert.True(row.IsExpanded); }
            else Assert.Null(vm.InlineJournal);
        }
        finally { vm.Deactivate(); }
    }

    [Fact]
    public async Task DeletingCollapsedOtherAccountKeepsExpandedDraftAndAllFourFields()
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        Guid account = await AddAccount(db, "P 21");
        await db.Repository.CreateAsync(new(Date, null, "Global"));
        await db.Repository.CreateAsync(new(Date, account, "Other"));
        var vm = Create(db, dialogs: new FakeDialogService { ConfirmationResult = true });
        try
        {
            await vm.ActivateAsync(); await vm.SelectDayCommand.ExecuteAsync(Cell(vm));
            await vm.OpenDayJournalCommand.ExecuteAsync(vm.DayJournals.Single(r => r.AccountId is null));
            var editor = vm.InlineJournal!;
            editor.Text = "Keep text"; editor.WentWell = "Keep well"; editor.NeedsImprovement = "Keep improve"; editor.NextTradingDay = "Keep next";
            await vm.DeleteDayJournalCommand.ExecuteAsync(vm.DayJournals.Single(r => r.AccountId == account));
            Assert.Same(editor, vm.InlineJournal); Assert.True(editor.IsDirty);
            Assert.Equal(new[] { "Keep text", "Keep well", "Keep improve", "Keep next" },
                new[] { editor.Text, editor.WentWell, editor.NeedsImprovement, editor.NextTradingDay });
            Assert.Same(editor, Assert.Single(vm.DayJournals).ExpandedJournal);
            Assert.Equal(1, Cell(vm).JournalCount);
        }
        finally { vm.Deactivate(); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CardWriteFailureKeepsCardsAndFieldsWithoutRefreshingIndicators(bool expanded)
    {
        var repo = new FakeDailyJournalRepository();
        var vm = await CalendarSummaryFixture.CreateAsync(journalStatusReader: repo, journalRepository: repo,
            journalDialogs: new FakeDialogService { ConfirmationResult = true });
        try
        {
            var cell = vm.Weeks[0].Days[5];
            await repo.CreateAsync(new(cell.Date, null, "Stored"));
            await vm.SelectDayCommand.ExecuteAsync(cell);
            var rows = vm.DayJournals; var row = Assert.Single(rows);
            if (expanded) { await vm.OpenDayJournalCommand.ExecuteAsync(row); vm.InlineJournal!.Text = "Retain draft"; }
            var editor = vm.InlineJournal;
            var statuses = vm.JournalLoadTask;
            repo.Delete = (command, _) =>
            {
                Assert.Equal(row.Id, command.JournalId);
                Assert.Equal(row.Details.Entry.Revision, command.ExpectedRevision);
                throw new InvalidOperationException("Synthetic write failure");
            };
            await vm.DeleteDayJournalCommand.ExecuteAsync(row);
            Assert.Contains("could not be deleted", vm.DayJournalError);
            Assert.Same(rows, vm.DayJournals); Assert.Same(statuses, vm.JournalLoadTask);
            Assert.Same(editor, vm.InlineJournal);
            if (expanded) Assert.Equal("Retain draft", editor!.Text);
            Assert.Equal(1, repo.Writes);
        }
        finally { vm.Deactivate(); }
    }

    private static CalendarDayCell Cell(CalendarViewModel vm, DateOnly? date = null) => vm.Weeks.SelectMany(w => w.Days).Single(d => d.Date == (date ?? Date));
    private static CalendarViewModel Create(JournalSqliteTests.JournalTestDatabase db, IDailyJournalDayReader? reader = null,
        ITradingCalendarDayReader? trades = null, FakeDialogService? dialogs = null) => new(
        db.Provider.GetRequiredService<ITradingCalendarReader>(), new Clock(), trades ?? db.Provider.GetRequiredService<ITradingCalendarDayReader>(),
        db.Provider.GetRequiredService<ITradingAccountReader>(), journalStatusReader: db.Provider.GetRequiredService<IDailyJournalStatusReader>(),
        journalRepository: db.Repository, journalDialogs: dialogs ?? new FakeDialogService(), journalDayReader: reader);
    private static async Task<Guid> AddAccount(JournalSqliteTests.JournalTestDatabase db, string name, bool inactive = false)
    {
        var account = new TradingAccount(name, TradingAccountType.Personal, null, null, "USD", 0m, DateTimeOffset.UtcNow);
        if (inactive) account.Deactivate(DateTimeOffset.UtcNow);
        await db.Provider.GetRequiredService<ITradingAccountStore>().AddAsync(account); return account.Id;
    }
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => new(2026, 10, 1, 15, 0, 0, TimeSpan.Zero); }
    private sealed class DayReader : IDailyJournalDayReader
    {
        public required Func<DateOnly, Guid?, CancellationToken, Task<IReadOnlyList<DailyJournalDetails>>> Read { get; set; }
        public Task<IReadOnlyList<DailyJournalDetails>> GetDayAsync(DateOnly date, Guid? accountId = null, CancellationToken cancellationToken = default) => Read(date, accountId, cancellationToken);
    }
}
