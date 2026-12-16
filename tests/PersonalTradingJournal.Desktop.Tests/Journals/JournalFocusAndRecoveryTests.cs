using System.IO;
using System.IO.Compression;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.Backups;
using PersonalTradingJournal.Application.Calendar;
using PersonalTradingJournal.Application.Journals;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Calendar;
using PersonalTradingJournal.Desktop.ViewModels.Journals;
using PersonalTradingJournal.Domain.Accounts;
using PersonalTradingJournal.Infrastructure.Storage;
using Database = PersonalTradingJournal.Desktop.Tests.Journals.JournalSqliteTests.JournalTestDatabase;

namespace PersonalTradingJournal.Desktop.Tests.Journals;

public sealed class JournalFocusAndRecoveryTests
{
    private static readonly DateOnly Day = new(2026, 9, 9);
    private const string Plan = "  Изчакай сигнала.\r\n📈 ";

    [Fact]
    public async Task EarlierFocusUsesExactAccountAndDateSkipsBlanksAndDoesNotPopulateOrNavigateTheForm()
    {
        await using var db = await Database.CreateAsync();
        var account = await AddAccount(db);
        var previous = Day.AddDays(-12);
        var prior = (await db.Repository.CreateAsync(new(previous, null, "Original", false, new("Good", "Improve", Plan)))).Journal!.Entry;
        await db.Repository.CreateAsync(new(Day.AddDays(-1), null, "Draft", true, new("", "", "Ignore draft")));
        await db.Repository.CreateAsync(new(Day.AddDays(-2), null, "Blank", false, new("", "", "\t\r\n\u2003")));
        await db.Repository.CreateAsync(new(Day.AddDays(-1), account.Id, "Other", false, new("", "", "Account only")));
        await db.Repository.CreateAsync(new(Day.AddDays(1), null, "Future", false, new("", "", "Ignore future")));
        await db.Repository.CreateAsync(new(Day, null, "Today", false, new("", "", "Today only")));
        var reader = db.Provider.GetRequiredService<IPreviousJournalFocusReader>();
        Assert.Null(await reader.GetPreviousFocusAsync(previous, null));
        Assert.Null(await reader.GetPreviousFocusAsync(Day, Guid.NewGuid()));
        await Assert.ThrowsAsync<ArgumentException>(() => reader.GetPreviousFocusAsync(Day, Guid.Empty));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reader.GetPreviousFocusAsync(Day, null, new(true)));
        var vm = await db.OpenEditorAsync(Day);
        Assert.Null(vm.PreviousFocus);
        await vm.ReopenReviewCommand.ExecuteAsync(null);
        await vm.FocusTask;
        Assert.Equal(prior.Id, vm.PreviousFocus!.JournalId);
        Assert.Equal(previous, vm.PreviousFocus.TradingDate);
        Assert.Equal(Plan, vm.FocusAnswer);
        Assert.Equal("Today only", vm.NextTradingDay);
        Assert.False(vm.IsDirty);
        vm.Text = "Keep typing";
        await vm.ViewFocusSourceCommand.ExecuteAsync(null);
        Assert.Contains("Original", vm.FocusSource);
        Assert.Contains("Improve", vm.FocusSource);
        Assert.Equal("Keep typing", vm.Text);
        vm.EditorAccount = vm.Accounts.Single(a => a.Id == account.Id);
        await vm.FocusTask;
        Assert.Null(vm.FocusSource);
        Assert.Equal("Account only", vm.FocusAnswer);
        vm.EditorAccount = vm.Accounts[0];
        await vm.FocusTask;
        await db.Repository.DeleteAsync(new(prior.Id, prior.Revision));
        await db.Repository.CreateAsync(new(previous, null, "Replacement", false, new("", "", "Replacement answer")));
        await vm.ViewFocusSourceCommand.ExecuteAsync(null);
        Assert.Null(vm.FocusSource);
        Assert.Null(vm.PreviousFocus);
        Assert.NotNull(vm.FocusError);
        Assert.Equal("Keep typing", vm.Text);
        Assert.Equal("Today only", vm.NextTradingDay);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InterruptedWorkCrossesJournalAndCalendarOnlyOnExplicitRestore(bool startInCalendar)
    {
        await using var db = await Database.CreateAsync();
        var paths = new LocalApplicationPaths(db.Root);
        var dialogs = new FakeDialogService();
        await db.Repository.CreateAsync(new(Day.AddDays(-1), null, "Previous", false, new("", "", Plan)));
        var calendar = new CalendarViewModel(db.Provider.GetRequiredService<ITradingCalendarReader>(), new FixedTimeProvider(),
            db.Provider.GetRequiredService<ITradingCalendarDayReader>(), db.Provider.GetRequiredService<ITradingAccountReader>(),
            journalStatusReader: db.Provider.GetRequiredService<IDailyJournalStatusReader>(),
            journalRepository: db.Repository, journalDialogs: dialogs, journalRecovery: new(paths));
        async Task<JournalViewModel> Open(bool inline)
        {
            if (!inline) return await OpenEditor(db, dialogs);
            await calendar.ActivateAsync();
            await calendar.SelectDayCommand.ExecuteAsync(calendar.Weeks.SelectMany(w => w.Days).Single(d => d.Date == Day));
            await calendar.AddDayJournalCommand.ExecuteAsync(null);
            return calendar.InlineJournal!;
        }
        try
        {
            var original = await Open(startInCalendar);
            await original.FocusTask;
            Assert.Equal(Plan, original.FocusAnswer);
            Assert.False(original.IsDirty);
            original.Text = "Unsent text";
            original.WentWell = "  First\r\n";
            original.NeedsImprovement = "Втори";
            original.NextTradingDay = Plan;
            await original.RecoveryTask;
            Assert.Null(original.RecoveryError);
            original.Deactivate(); // Simulate process loss without running the explicit discard guard.
            string file = Assert.Single(Directory.GetFiles(Path.Combine(paths.DataDirectory, "JournalRecovery")));
            Assert.DoesNotContain("Unsent text", Encoding.UTF8.GetString(File.ReadAllBytes(file)));
            Assert.Null(await db.Repository.GetAsync(Day));
            Assert.Empty(await db.Provider.GetRequiredService<IDailyJournalDayReader>().GetDayAsync(Day));
            var next = await Open(!startInCalendar);
            Assert.True(next.HasRecoveryCopy);
            Assert.False(next.CanEdit);
            Assert.False(next.SaveCommand.CanExecute(null));
            Assert.Empty(next.Text);
            Assert.Contains(Plan, next.RecoveryPreview);
            next.DiscardCopyCommand.Execute(null);
            Assert.True(next.HasRecoveryCopy);
            await next.RestoreFieldsCommand.ExecuteAsync(null);
            Assert.True(next.IsDirty && next.CanEdit);
            Assert.Equal("Unsent text", next.Text);
            Assert.Equal("  First\r\n", next.WentWell);
            Assert.Equal("Втори", next.NeedsImprovement);
            Assert.Equal(Plan, next.NextTradingDay);
            Assert.Null(await db.Repository.GetAsync(Day));
            await next.SaveDraftAndCloseCommand.ExecuteAsync(null);
            await calendar.JournalLoadTask;
            Assert.False(File.Exists(file));
            Assert.Equal(Plan, (await db.Repository.GetAsync(Day))!.Entry.Review.NextTradingDay);
            next.Deactivate();
        }
        finally { calendar.Deactivate(); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NewerSaveOrReplacementBetweenOfferAndRestoreCannotReceiveLocalFields(bool replace)
    {
        await using var db = await Database.CreateAsync();
        var entry = (await db.Repository.CreateAsync(new(Day, null, "Existing"))).Journal!.Entry;
        var vm = await OpenEditor(db);
        vm.Text = "Local draft";
        await vm.RecoveryTask;
        vm.Deactivate();
        var dialogs = new FakeDialogService();
        var next = await OpenEditor(db, dialogs);
        Assert.True(next.RestoreFieldsCommand.CanExecute(null));
        if (replace)
        {
            await db.Repository.DeleteAsync(new(entry.Id, entry.Revision));
            await db.Repository.CreateAsync(new(Day, null, "External"));
        }
        else await db.Repository.UpdateAsync(new(entry.Id, entry.Revision, "External"));
        await next.RestoreFieldsCommand.ExecuteAsync(null);
        Assert.Equal("Existing", next.Text);
        Assert.NotNull(next.RecoveryError);
        Assert.False(next.IsDirty);
        await next.RefreshAsync();
        Assert.True(next.HasRecoveryCopy);
        Assert.Contains("Local draft", next.RecoveryPreview);
        Assert.False(next.RestoreFieldsCommand.CanExecute(null));
        dialogs.ConfirmationResult = true;
        next.DiscardCopyCommand.Execute(null);
        Assert.False(next.HasRecoveryCopy);
        Assert.Equal("External", (await db.Repository.GetAsync(Day))!.Entry.Text);
        Assert.Null(new JournalRecoveryStore(new LocalApplicationPaths(db.Root)).Open(Day, null).Current);
        next.Deactivate();
    }

    [Fact]
    public async Task ReopenedCompletedEntryRestoresPendingDestinationWithoutMovingOrSavingAndDiscardClearsOnlyItsCopy()
    {
        await using var db = await Database.CreateAsync();
        var account = await AddAccount(db);
        var store = new JournalRecoveryStore(new LocalApplicationPaths(db.Root));
        await db.Repository.CreateAsync(new(Day, null, "Completed", false));
        var editor = await OpenEditor(db);
        await editor.ReopenReviewCommand.ExecuteAsync(null);
        editor.EditorAccount = editor.Accounts.Single(a => a.Id == account.Id);
        editor.NeedsImprovement = Plan;
        await editor.RecoveryTask;
        editor.Deactivate();
        Assert.Null(store.Open(Day, account.Id).Current);
        Assert.Null(store.Open(Day.AddDays(-1), null).Current);
        var dialogs = new FakeDialogService();
        var next = await OpenEditor(db, dialogs);
        Assert.True(next.HasRecoveryCopy);
        Assert.False(next.RestoreFieldsCommand.CanExecute(null));
        await next.ReopenReviewCommand.ExecuteAsync(null);
        await next.RestoreFieldsCommand.ExecuteAsync(null);
        Assert.True(next.IsCompleted && next.IsDirty);
        Assert.Equal(Plan, next.NeedsImprovement);
        Assert.Equal(account.Id, next.EditorAccount.Id);
        Assert.False(next.TryLeave());
        Assert.NotNull(store.Open(Day, null).Current);
        dialogs.ConfirmationResult = true;
        Assert.True(next.TryLeave());
        next.Deactivate(resetOnNextActivation: true);
        Assert.Null(store.Open(Day, null).Current);
        Assert.Null(await db.Repository.GetAsync(Day, account.Id));
        Assert.Equal(1, (await db.Repository.GetAsync(Day))!.Entry.Revision);
    }

    [Fact]
    public async Task BlankCalendarAddCannotAdoptOrRemoveAnExistingCardsCopyAndOccupiedTargetStopsRestore()
    {
        await using var db = await Database.CreateAsync();
        var target = await AddAccount(db);
        var entry = (await db.Repository.CreateAsync(new(Day, null, "Source draft"))).Journal!.Entry;
        var editor = await OpenEditor(db);
        editor.EditorAccount = editor.Accounts.Single(a => a.Id == target.Id);
        editor.Text = "Unsent";
        await editor.RecoveryTask;
        editor.Deactivate();
        var calendar = new CalendarViewModel(db.Provider.GetRequiredService<ITradingCalendarReader>(), new FixedTimeProvider(),
            db.Provider.GetRequiredService<ITradingCalendarDayReader>(), db.Provider.GetRequiredService<ITradingAccountReader>(),
            journalStatusReader: db.Provider.GetRequiredService<IDailyJournalStatusReader>(),
            journalRepository: db.Repository, journalDialogs: new FakeDialogService { ConfirmationResult = true },
            journalRecovery: new(new LocalApplicationPaths(db.Root)));
        try
        {
            await calendar.ActivateAsync();
            await calendar.SelectDayCommand.ExecuteAsync(calendar.Weeks.SelectMany(w => w.Days).Single(d => d.Date == Day));
            await calendar.AddDayJournalCommand.ExecuteAsync(null);
            Assert.False(calendar.InlineJournal!.HasRecoveryCopy);
            Assert.Null(calendar.InlineJournal.RecoveryPreview);
            Assert.Empty(calendar.InlineJournal.Text);
            calendar.InlineJournal.Text = "Other form";
            Assert.True(calendar.TryCloseInlineJournal());
            await calendar.OpenDayJournalCommand.ExecuteAsync(Assert.Single(calendar.DayJournals));
            var card = calendar.InlineJournal!;
            Assert.Equal(entry.Id, card.JournalId);
            Assert.Contains("Unsent", card.RecoveryPreview);
            await db.Repository.CreateAsync(new(Day, target.Id, "Occupied"));
            await card.RestoreFieldsCommand.ExecuteAsync(null);
            Assert.True(card.HasRecoveryCopy);
            Assert.NotNull(card.RecoveryError);
            Assert.Equal("Source draft", card.Text);
            Assert.Null(card.EditorAccount.Id);
            Assert.Equal("Occupied", (await db.Repository.GetAsync(Day, target.Id))!.Entry.Text);
        }
        finally { calendar.Deactivate(); }
    }

    [Fact]
    public async Task InFlightCaptureCannotResurrectRevertedDiscardedOrDeletedText()
    {
        await using var db = await Database.CreateAsync();
        await db.Repository.CreateAsync(new(Day, null, "Saved"));
        var store = new JournalRecoveryStore(new LocalApplicationPaths(db.Root));
        var vm = await OpenEditor(db, new() { ConfirmationResult = true });
        vm.Text = "temporary";
        await vm.RecoveryTask;
        Assert.NotNull(store.Open(Day, null).Current);
        vm.Text = "Saved";
        Assert.Null(store.Open(Day, null).Current);
        vm.WentWell = "discard";
        vm.CloseEditorCommand.Execute(null);
        await vm.RecoveryTask;
        Assert.Null(store.Open(Day, null).Current);
        vm.OpenEditorCommand.Execute(null);
        vm.Text = "delete";
        await vm.RecoveryTask;
        await vm.DeleteCommand.ExecuteAsync(null);
        Assert.Null(store.Open(Day, null).Current);
        Assert.Null(await db.Repository.GetAsync(Day));
        vm.Deactivate();
    }

    [Fact]
    public async Task RecoveryIsSeparateFromBackupExportAndJournalHistory()
    {
        await using var db = await Database.CreateAsync();
        await db.Repository.CreateAsync(new(Day, null, "Saved baseline"));
        var editor = await OpenEditor(db);
        editor.Text = "private-unsaved-recovery";
        await editor.RecoveryTask;
        Assert.Null(editor.RecoveryError);
        var history = await db.Provider.GetRequiredService<IDailyJournalHistoryReader>().BrowseAsync(null,
            filter: new JournalHistoryFilter(Search: editor.Text));
        Assert.Empty(history.Items);
        string archive = Path.Combine(db.Root, "synthetic.ptjbackup");
        var backup = await db.Provider.GetRequiredService<IBackupArchiveService>().CreateAsync(archive);
        Assert.True(backup.Succeeded, backup.ToString());
        using (var zip = ZipFile.OpenRead(archive))
            Assert.DoesNotContain(zip.Entries, x => x.FullName.Contains("JournalRecovery") || x.FullName.EndsWith(".dpapi"));
        string export = Path.Combine(db.Root, "synthetic-export");
        var portable = await db.Provider.GetRequiredService<IPortableExportService>().CreateAsync(export);
        Assert.True(portable.Succeeded, portable.ToString());
        string json = await File.ReadAllTextAsync(Path.Combine(export, "journal.json"));
        Assert.Contains("Saved baseline", json);
        Assert.DoesNotContain(editor.Text, json);
        editor.Deactivate();
    }

    [Fact]
    public async Task ConcurrentEditorCannotOverwriteOrDiscardAnotherCopyAndBrokenFileDoesNotPreventExplicitSave()
    {
        await using var db = await Database.CreateAsync();
        var paths = new LocalApplicationPaths(db.Root);
        var store = new JournalRecoveryStore(paths);
        var a = store.Open(Day, null);
        var b = store.Open(Day, null);
        var copy = new RecoveryCopy(Guid.NewGuid(), null, null, null, Plan, "", "", "");
        Assert.True(a.TryReplace(copy));
        Assert.False(b.TryReplace(copy with { Stamp = Guid.NewGuid(), Text = "Other" }));
        Assert.True(b.TryReplace(null));
        Assert.Equal(copy, store.Open(Day, null).Current);
        var file = Assert.Single(Directory.GetFiles(Path.Combine(paths.DataDirectory, "JournalRecovery")));
        File.WriteAllBytes(file, [1, 2, 3]);
        var editor = await OpenEditor(db);
        Assert.NotNull(editor.RecoveryError);
        Assert.True(editor.CanEdit);
        editor.Text = "Still writable";
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.Equal("Still writable", (await db.Repository.GetAsync(Day))!.Entry.Text);
        editor.Deactivate();
    }

    private static async Task<TradingAccount> AddAccount(Database db)
    {
        var account = new TradingAccount("Personal", TradingAccountType.Personal, null, null, "USD", 0m, FixedTimeProvider.FixedUtcNow);
        await db.Provider.GetRequiredService<ITradingAccountStore>().AddAsync(account);
        return account;
    }

    private static async Task<JournalViewModel> OpenEditor(Database db, FakeDialogService? dialogs = null)
    {
        var editor = new JournalViewModel(db.Repository, db.Provider.GetRequiredService<ITradingAccountReader>(),
            dialogs ?? new(), db.CreateTradeContext(), new FixedTimeProvider(), recovery: new(new LocalApplicationPaths(db.Root)));
        await editor.ActivateAsync();
        editor.OpenEditorCommand.Execute(null);
        await editor.FocusTask;
        return editor;
    }
}
