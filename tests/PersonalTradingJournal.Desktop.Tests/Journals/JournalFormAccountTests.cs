using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.Calendar;
using PersonalTradingJournal.Application.Journals;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Calendar;
using PersonalTradingJournal.Desktop.ViewModels.Journals;
using PersonalTradingJournal.Domain.Accounts;

namespace PersonalTradingJournal.Desktop.Tests.Journals;

public sealed class JournalFormAccountTests
{
    private static readonly DateOnly Date = new(2026, 10, 7);

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ReopenedAccountChangeCanBeDeclinedAndDiscardedWithoutMovingOrDemoting(bool inline, bool draft)
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        Guid target = await AccountAsync(db);
        var dialogs = new FakeDialogService();
        var date = new DateOnly(2026, 9, 9);
        var original = (await db.Repository.CreateAsync(new(date, null, "Completed text", false))).Journal!.Entry;
        var calendar = new CalendarViewModel(db.Provider.GetRequiredService<ITradingCalendarReader>(), new FixedTimeProvider(),
            db.Provider.GetRequiredService<ITradingCalendarDayReader>(), db.Provider.GetRequiredService<ITradingAccountReader>(),
            journalStatusReader: db.Provider.GetRequiredService<IDailyJournalStatusReader>(), journalRepository: db.Repository,
            journalDialogs: dialogs);
        try
        {
            await calendar.ActivateAsync();
            await calendar.SelectDayCommand.ExecuteAsync(calendar.Weeks.SelectMany(w => w.Days).Single(d => d.Date == date));
            if (inline) await calendar.OpenDayJournalCommand.ExecuteAsync(Assert.Single(calendar.DayJournals));
            var vm = inline ? calendar.InlineJournal! : await db.OpenEditorAsync(date, dialogs: dialogs);
            int commits = 0;
            vm.JournalDataCommitted += (_, _) => commits++;
            await vm.ReopenReviewCommand.ExecuteAsync(null);
            vm.EditorAccount = vm.Accounts.Single(a => a.Id == target);
            Assert.Equal("Delete Journal · General journal", vm.DeleteMenuLabel);
            Assert.Equal("Save to P 21 (inactive)", vm.JournalTarget);
            Assert.Equal("Discard changes", vm.CloseLabel);
            await (draft ? vm.SaveDraftAndCloseCommand : vm.SaveCommand).ExecuteAsync(null);
            var request = dialogs.ConfirmationRequest!;
            Assert.Contains("General journal", request.Message);
            Assert.Contains("P 21", request.Message);
            Assert.DoesNotContain("revision", request.Message);
            Assert.Contains(draft ? "Draft" : "Completed", request.Message);
            Assert.True(vm.IsEditorOpen && vm.IsDirty);
            Assert.Equal(target, vm.EditorAccount.Id);
            vm.CloseEditorCommand.Execute(null);
            Assert.Equal("Discard changes", dialogs.ConfirmationRequest!.ConfirmButtonText);
            Assert.True(vm.IsEditorOpen);
            dialogs.ConfirmationResult = true;
            vm.CloseEditorCommand.Execute(null);
            await vm.TradeContext.LoadTask;
            Assert.False(vm.IsEditorOpen || vm.IsDirty);
            Assert.Null(vm.EditorAccount.Id);
            Assert.True(vm.IsCompleted);
            Assert.Equal(0, commits);
            Assert.Null(await db.Repository.GetAsync(date, target));
            Assert.Equal(original.Id, (await db.Repository.GetAsync(date))!.Entry.Id);
            Assert.Equal("Completed", Assert.Single(calendar.DayJournals).StateLabel);
        }
        finally { calendar.Deactivate(); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ClosingAnEmptyNewFormRestoresItsOriginalScopeEvenWhenTargetExists(bool viaDraftCommand)
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        Guid target = await AccountAsync(db);
        var original = (await db.Repository.CreateAsync(new(Date, target, "Existing"))).Journal!.Entry;
        var dialogs = new FakeDialogService();
        var vm = await db.OpenEditorAsync(Date, dialogs: dialogs);
        vm.EditorAccount = vm.Accounts.Single(a => a.Id == target);
        Assert.False(vm.IsDirty);
        Assert.Equal("Close", vm.CloseLabel);
        if (viaDraftCommand) await vm.SaveDraftAndCloseCommand.ExecuteAsync(null);
        else vm.CloseEditorCommand.Execute(null);
        await vm.TradeContext.LoadTask;
        Assert.Null(dialogs.ConfirmationRequest);
        Assert.True(vm.ShowEmptyReview);
        Assert.Null(vm.EditorAccount.Id);
        Assert.Contains("General journal", vm.EmptyReviewText);
        Assert.Contains("All accounts", vm.TradeContext.ScopeLabel);
        Assert.Null(await db.Repository.GetAsync(Date));
        vm.SelectedAccount = vm.Accounts.Single(a => a.Id == target);
        await vm.LoadTask;
        Assert.Equal(original.Id, vm.JournalId);
        Assert.Equal("Existing", vm.SavedText);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FormScopeIsIndependentOfTopFilterAndBothWriteActionsPersistAllFields(bool draft)
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        Guid account = await AccountAsync(db);
        var vm = new JournalViewModel(db.Repository, db.Provider.GetRequiredService<ITradingAccountReader>(),
            new FakeDialogService(), db.CreateTradeContext(), new FixedTimeProvider(), db.Provider.GetRequiredService<IDailyJournalHistoryReader>());
        try
        {
            await vm.ActivateAsync(); vm.SelectedDate = Date.ToDateTime(TimeOnly.MinValue); await vm.LoadTask;
            vm.OpenEditorCommand.Execute(null);
            Assert.Null(vm.EditorAccount.Id);
            SetFields(vm);
            vm.SelectedAccount = vm.Accounts.Single(a => a.Id == account); await vm.LoadTask;
            Assert.Null(vm.EditorAccount.Id); AssertFields(vm);
            vm.EditorAccount = vm.Accounts.Single(a => a.Id == account);
            vm.SelectedAccount = vm.Accounts.Single(a => a.Id is null); await vm.LoadTask;
            Assert.Equal(account, vm.EditorAccount.Id); AssertFields(vm);
            if (draft) await vm.SaveDraftAndCloseCommand.ExecuteAsync(null); else await vm.SaveCommand.ExecuteAsync(null);
            Assert.Null(vm.ErrorMessage); Assert.False(vm.IsEditorOpen);
            var entry = (await db.Repository.GetAsync(Date, account))!.Entry;
            Assert.Equal(draft, entry.IsDraft); Assert.Equal("Journal", entry.Text);
            Assert.Equal("Well", entry.Review.WentWell);
            Assert.Null(await db.Repository.GetAsync(Date));
            Assert.Null(vm.SelectedAccount.Id);
            Assert.Equal(account, vm.EditorAccount.Id);
            Assert.Contains($"Journal and Trade context are for {vm.EditorAccount.Name}", vm.ScopeMessage);
            Assert.Equal(account, Assert.Single(vm.History!.Entries).Item.AccountId);
            Assert.Equal("P 21 (inactive)", vm.JournalTarget);
            Assert.Equal("All accounts", vm.SelectedAccount.Name);
            Assert.Equal("Open General journal", vm.SelectedAccountLink);
            Assert.True(vm.OpenSelectedAccountCommand.CanExecute(null));
            vm.OpenSelectedAccountCommand.Execute(null);
            await vm.LoadTask;
            Assert.Equal("General journal", vm.JournalTarget);
            Assert.True(vm.ShowEmptyReview);
            Assert.False(vm.ShowSelectedAccountLink);
            Assert.Contains("All accounts", vm.TradeContext.ScopeLabel);
            Assert.Equal(entry.Id, (await db.Repository.GetAsync(Date, account))!.Entry.Id);
        }
        finally { vm.Deactivate(); }
    }

    [Fact]
    public async Task DeletingWhileAMoveIsPendingRestoresTheSourceTradeScopeAndLeavesTheTargetIntact()
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        Guid target = await AccountAsync(db);
        await db.Repository.CreateAsync(new(Date, null, "Source"));
        var existing = (await db.Repository.CreateAsync(new(Date, target, "Existing"))).Journal!.Entry;
        var vm = await db.OpenEditorAsync(Date, dialogs: new FakeDialogService { ConfirmationResult = true });
        vm.EditorAccount = vm.Accounts.Single(a => a.Id == target);
        await vm.TradeContext.LoadTask;
        Assert.Contains("P 21", vm.TradeContext.ScopeLabel);
        await vm.DeleteCommand.ExecuteAsync(null);
        await vm.TradeContext.LoadTask;
        Assert.True(vm.ShowEmptyReview);
        Assert.Null(vm.EditorAccount.Id);
        Assert.Contains("All accounts", vm.TradeContext.ScopeLabel);
        Assert.Null(await db.Repository.GetAsync(Date));
        Assert.Equal(existing.Id, (await db.Repository.GetAsync(Date, target))!.Entry.Id);
    }

    [Fact]
    public async Task ExistingCompletedMoveCollisionAndStaleTokenRetainExactEntryAndAllLocalFields()
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        Guid account = await AccountAsync(db);
        var source = (await db.Repository.CreateAsync(new(Date, null, "Original", false))).Journal!.Entry;
        var target = (await db.Repository.CreateAsync(new(Date, account, "Occupied"))).Journal!.Entry;
        var vm = await db.OpenEditorAsync(Date, dialogs: new FakeDialogService { ConfirmationResult = true });
        await vm.ReopenReviewCommand.ExecuteAsync(null);
        SetFields(vm); vm.EditorAccount = vm.Accounts.Single(a => a.Id == account);
        await vm.SaveDraftAndCloseCommand.ExecuteAsync(null);
        Assert.True(vm.IsEditorOpen); AssertFields(vm); Assert.Equal(account, vm.EditorAccount.Id);
        Assert.Contains("Nothing was moved or merged", vm.ErrorMessage);
        await db.Repository.DeleteAsync(new(target.Id, target.Revision));
        await vm.SaveDraftAndCloseCommand.ExecuteAsync(null);
        Assert.Null(vm.ErrorMessage); Assert.False(vm.IsEditorOpen);
        Assert.Null(await db.Repository.GetAsync(Date));
        var moved = (await db.Repository.GetAsync(Date, account))!.Entry;
        Assert.Equal(source.Id, moved.Id); Assert.True(moved.IsDraft); Assert.Equal(2, moved.Revision);
        var fresh = await db.OpenEditorAsync(Date, account, new FakeDialogService { ConfirmationResult = true });
        Assert.Equal(account, fresh.EditorAccount.Id);
        await db.Repository.UpdateAsync(new(source.Id, 2, "Newer", true));
        fresh.EditorAccount = fresh.Accounts.Single(a => a.Id is null); SetFields(fresh);
        await fresh.SaveCommand.ExecuteAsync(null);
        Assert.True(fresh.IsEditorOpen); AssertFields(fresh);
        Assert.Contains("changed elsewhere", fresh.ErrorMessage);
        Assert.Null(await db.Repository.GetAsync(Date));
        Assert.Equal("Newer", (await db.Repository.GetAsync(Date, account))!.Entry.Text);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task InlineFormCanChooseAnotherScopeWithoutChangingCalendarAndRefreshesIndicators(bool calendarAccount, bool inactive)
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        Guid account = await AccountAsync(db, inactive);
        Guid? originalScope = calendarAccount ? account : null;
        Guid? target = calendarAccount ? null : account;
        var calendar = new CalendarViewModel(db.Provider.GetRequiredService<ITradingCalendarReader>(), new FixedTimeProvider(),
            db.Provider.GetRequiredService<ITradingCalendarDayReader>(), db.Provider.GetRequiredService<ITradingAccountReader>(),
            journalStatusReader: db.Provider.GetRequiredService<IDailyJournalStatusReader>(), journalRepository: db.Repository,
            journalDialogs: new FakeDialogService { ConfirmationResult = true });
        try
        {
            await calendar.ActivateAsync();
            if (calendarAccount) { calendar.SelectedAccount = calendar.Accounts.Single(a => a.Id == account); await calendar.LoadTask; }
            var date = calendar.Weeks[0].Days[5].Date;
            CalendarDayCell Cell() => calendar.Weeks.SelectMany(w => w.Days).Single(d => d.Date == date);
            await calendar.SelectDayCommand.ExecuteAsync(Cell());
            await calendar.OpenInlineJournalCommand.ExecuteAsync(null);
            var vm = calendar.InlineJournal!;
            Assert.Equal(originalScope, vm.EditorAccount.Id);
            vm.EditorAccount = vm.Accounts.Single(a => a.Id == target);
            Assert.Equal("Close", vm.CloseLabel); // An account alone creates no empty draft.
            Assert.False(vm.IsDirty);
            SetFields(vm);
            Assert.Equal("Save draft & close", vm.DraftLabel);
            Assert.Equal("Discard changes", vm.CloseLabel);
            var details = calendar.DayDetails;
            await vm.SaveCommand.ExecuteAsync(null); await calendar.JournalLoadTask;
            Assert.Null(vm.ErrorMessage); Assert.False(vm.IsEditorOpen); Assert.True(vm.IsCompleted);
            Assert.Same(details, calendar.DayDetails);
            Assert.Equal(originalScope, calendar.SelectedAccount.Id);
            var entry = (await db.Repository.GetAsync(date, target))!.Entry;
            Assert.False(entry.IsDraft);
            // Only a move from General to an active account stays visible in All accounts.
            if (calendarAccount || inactive)
            {
                Assert.Null(calendar.InlineJournal);
                Assert.False(Cell().HasJournal);
                Assert.Empty(calendar.DayJournals);
                calendar.SelectedAccount = calendar.Accounts.Single(a => a.Id == target);
                await calendar.LoadTask;
                await calendar.OpenDayJournalCommand.ExecuteAsync(calendar.DayJournals.Single(r => r.Id == entry.Id));
                vm = calendar.InlineJournal!;
            }
            else Assert.Same(vm, calendar.InlineJournal);
            Assert.Equal(entry.Id, vm.JournalId);
            Assert.Equal(entry.Id, Assert.Single(calendar.DayJournals).Id);
            Assert.Equal("Completed", Cell().JournalStatusText);
            await vm.ReopenReviewCommand.ExecuteAsync(null);
            vm.EditorAccount = vm.Accounts.Single(a => a.Id == originalScope);
            Assert.True(vm.IsDirty);
            Assert.Equal("Return to draft", vm.DraftLabel);
            Assert.Equal("Discard changes", vm.CloseLabel);
            vm.EditorAccount = vm.Accounts.Single(a => a.Id == target);
            Assert.False(vm.IsDirty);
            Assert.Equal("Close", vm.CloseLabel);
            await vm.SaveDraftAndCloseCommand.ExecuteAsync(null);
            Assert.True(vm.IsCompleted); Assert.False(vm.IsEditorOpen);
            await vm.ReopenReviewCommand.ExecuteAsync(null);
            vm.EditorAccount = vm.Accounts.Single(a => a.Id == originalScope);
            var selectedAccount = calendar.SelectedAccount.Id;
            vm.WentWell = "Changed";
            await vm.SaveDraftAndCloseCommand.ExecuteAsync(null); await calendar.JournalLoadTask;
            Assert.Null(vm.ErrorMessage); Assert.False(vm.IsEditorOpen);
            Assert.Equal(selectedAccount, calendar.SelectedAccount.Id);
            if (inactive)
            {
                Assert.Null(calendar.InlineJournal);
                Assert.False(Cell().HasJournal);
                Assert.Empty(calendar.DayJournals);
                calendar.SelectedAccount = calendar.Accounts.Single(a => a.Id == originalScope);
                await calendar.LoadTask;
            }
            Assert.Equal("Draft", Cell().JournalStatusText);
            Assert.Equal(entry.Id, Assert.Single(calendar.DayJournals).Id);
            var moved = (await db.Repository.GetAsync(date, originalScope))!.Entry;
            Assert.Equal(entry.Id, moved.Id); Assert.Equal(2, moved.Revision); Assert.True(moved.IsDraft);
            Assert.Null(await db.Repository.GetAsync(date, target));
        }
        finally { calendar.TryCloseInlineJournal(); calendar.Deactivate(); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RevisionConflictAfterTargetCollisionCannotBeClearedByChangingTheFormAccount(bool delete)
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        Guid account = await AccountAsync(db);
        var source = (await db.Repository.CreateAsync(new(Date, null, "Original"))).Journal!.Entry;
        await db.Repository.CreateAsync(new(Date, account, "Occupied"));
        var vm = await db.OpenEditorAsync(Date, dialogs: new FakeDialogService { ConfirmationResult = true });
        vm.EditorAccount = vm.Accounts.Single(a => a.Id == account); SetFields(vm);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Contains("Nothing was moved or merged", vm.ErrorMessage);
        await db.Repository.UpdateAsync(new(source.Id, source.Revision, "Newer", true));
        await (delete ? vm.DeleteCommand : vm.SaveCommand).ExecuteAsync(null);
        Assert.Contains(delete ? "Nothing was deleted" : "changed elsewhere", vm.ErrorMessage);
        vm.EditorAccount = vm.Accounts.Single(a => a.Id is null);
        Assert.False(vm.SaveCommand.CanExecute(null));
        Assert.False(vm.DeleteCommand.CanExecute(null));
        Assert.True(vm.IsEditorOpen); AssertFields(vm);
        Assert.Equal("Newer", (await db.Repository.GetAsync(Date))!.Entry.Text);
    }

    private static void SetFields(JournalViewModel vm)
    { vm.Text = "Journal"; vm.WentWell = "Well"; vm.NeedsImprovement = "Improve"; vm.NextTradingDay = "Next"; }
    private static void AssertFields(JournalViewModel vm) => Assert.Equal(new[] { "Journal", "Well", "Improve", "Next" },
        new[] { vm.Text, vm.WentWell, vm.NeedsImprovement, vm.NextTradingDay });
    private static async Task<Guid> AccountAsync(JournalSqliteTests.JournalTestDatabase db, bool inactive = true)
    {
        var account = new TradingAccount("P 21", TradingAccountType.Personal, null, null, "USD", 0m, DateTimeOffset.UtcNow);
        if (inactive) account.Deactivate(DateTimeOffset.UtcNow);
        await db.Provider.GetRequiredService<ITradingAccountStore>().AddAsync(account);
        return account.Id;
    }
}
