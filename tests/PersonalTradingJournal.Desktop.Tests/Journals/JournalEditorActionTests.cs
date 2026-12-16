using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.Calendar;
using PersonalTradingJournal.Application.DailyReview;
using PersonalTradingJournal.Application.DailyReview.Coaching;
using PersonalTradingJournal.Application.Journals;
using PersonalTradingJournal.Application.PeriodReviews;
using PersonalTradingJournal.Application.PeriodReviews.Coaching;
using PersonalTradingJournal.Desktop.Tests.CalendarPage;
using PersonalTradingJournal.Desktop.Tests.DailyReview;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Calendar;
using PersonalTradingJournal.Desktop.ViewModels.DailyReview;
using PersonalTradingJournal.Desktop.ViewModels.Journals;
using PersonalTradingJournal.Domain.Accounts;
using PersonalTradingJournal.Domain.Journals;
using PersonalTradingJournal.Infrastructure.DailyReview.Coaching;
using PersonalTradingJournal.Infrastructure.Storage;

namespace PersonalTradingJournal.Desktop.Tests.Journals;

public sealed class JournalEditorActionTests
{
    [Theory]
    [InlineData(false, 0, false)]
    [InlineData(false, 1, false)]
    [InlineData(false, 2, false)]
    [InlineData(true, 0, false)]
    [InlineData(true, 1, false)]
    [InlineData(true, 2, false)]
    [InlineData(false, 0, true)]
    [InlineData(false, 1, true)]
    [InlineData(false, 2, true)]
    [InlineData(true, 0, true)]
    [InlineData(true, 1, true)]
    [InlineData(true, 2, true)]
    public async Task CompletionAndDraftSavePersistEveryFieldAndCollapseOnlyTheirEditor(bool inline, int answersFilled, bool draft)
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        var accounts = db.Provider.GetRequiredService<ITradingAccountReader>();
        CalendarViewModel? calendar = null;
        JournalViewModel? editor = null;
        try
        {
            if (inline)
            {
                calendar = new CalendarViewModel(db.Provider.GetRequiredService<ITradingCalendarReader>(), new FixedTimeProvider(),
                    db.Provider.GetRequiredService<ITradingCalendarDayReader>(), accounts,
                    journalStatusReader: db.Provider.GetRequiredService<IDailyJournalStatusReader>(),
                    journalRepository: db.Repository, journalDialogs: new FakeDialogService());
                await calendar.ActivateAsync();
                await calendar.SelectDayCommand.ExecuteAsync(calendar.Weeks[0].Days[5]);
                await calendar.OpenInlineJournalCommand.ExecuteAsync(null);
                editor = calendar.InlineJournal!;
            }
            else
            {
                editor = new JournalViewModel(db.Repository, accounts, new FakeDialogService(), db.CreateTradeContext(),
                    new FixedTimeProvider(), db.Provider.GetRequiredService<IDailyJournalHistoryReader>());
                await editor.ActivateAsync();
                editor.OpenEditorCommand.Execute(null);
            }
            var dayData = calendar?.DayDetails;
            var month = calendar?.SelectedMonth;
            var date = DateOnly.FromDateTime(editor.SelectedDate!.Value);
            const string exact = "  Journal\r\nПлан 📈\t ";
            var answers = answersFilled == 0 ? DailyReviewAnswers.Empty :
                new DailyReviewAnswers("  Went well\r\n ", answersFilled == 1 ? " \t" : "Improve patience", answersFilled == 1 ? "" : "Wait next day");
            editor.Text = exact;
            editor.WentWell = answers.WentWell;
            editor.NeedsImprovement = answers.NeedsImprovement;
            editor.NextTradingDay = answers.NextTradingDay;
            await (draft ? editor.SaveDraftAndCloseCommand : editor.SaveCommand).ExecuteAsync(null);
            if (calendar is not null) await calendar.JournalLoadTask;

            Assert.Null(editor.ErrorMessage);
            Assert.False(editor.IsEditorOpen || editor.IsDirty);
            Assert.Equal(draft, editor.IsDraft);
            Assert.True(editor.ShowCompactReview && editor.IsReadOnly);
            Assert.Equal(!draft, editor.IsCompleted);
            Assert.Equal(exact, editor.SavedText);
            Assert.Equal(answers, editor.SavedReview);
            var stored = (await db.Repository.GetAsync(date))!.Entry;
            Assert.Null(stored.TradingAccountId);
            Assert.Equal(exact, stored.Text);
            Assert.Equal(answers, stored.Review);
            Assert.Equal(draft, stored.IsDraft);
            Assert.Equal(1, stored.Revision);
            if (calendar is not null)
            {
                Assert.Same(editor, calendar.InlineJournal);
                Assert.Same(dayData, calendar.DayDetails);
                Assert.Equal(month, calendar.SelectedMonth);
                Assert.Equal(date, calendar.SelectedDate);
                Assert.Equal(draft, calendar.SelectedDayJournalStatus!.IsDraft);
                Assert.Equal(draft ? "Draft" : "Completed", calendar.Weeks.SelectMany(w => w.Days).Single(d => d.Date == date).JournalStatusText);
            }
            else
            {
                var historyRow = Assert.Single(editor.History!.Entries);
                Assert.Equal(stored.Id, historyRow.Item.Id);
                Assert.Equal(draft ? "Draft" : "Completed", historyRow.StateText);
            }
        }
        finally { editor?.Deactivate(); calendar?.Deactivate(); }
    }

    [Theory]
    [InlineData(false, "conflict", false)]
    [InlineData(false, "failure", false)]
    [InlineData(false, "cancellation", false)]
    [InlineData(true, "conflict", false)]
    [InlineData(true, "failure", false)]
    [InlineData(true, "cancellation", false)]
    [InlineData(false, "conflict", true)]
    [InlineData(false, "failure", true)]
    [InlineData(false, "cancellation", true)]
    [InlineData(true, "conflict", true)]
    [InlineData(true, "failure", true)]
    [InlineData(true, "cancellation", true)]
    public async Task UnsuccessfulSaveOrDraftCloseKeepsAllFieldsUntilExplicitDiscard(bool inline, string outcome, bool draft)
    {
        var source = new FakeDailyJournalRepository();
        var repository = new ControlledWrites(source);
        var dialogs = new FakeDialogService();
        CalendarViewModel? calendar = null;
        JournalViewModel editor;
        if (inline)
        {
            calendar = await CalendarSummaryFixture.CreateAsync(journalStatusReader: source, journalRepository: repository, journalDialogs: dialogs);
            await calendar.SelectDayCommand.ExecuteAsync(calendar.Weeks[0].Days[5]);
            await calendar.OpenInlineJournalCommand.ExecuteAsync(null);
            editor = calendar.InlineJournal!;
        }
        else
        {
            var accounts = new FakeTradingAccountReader();
            editor = new JournalViewModel(repository, accounts, dialogs,
                new JournalTradeContextViewModel(new FakeTradingCalendarDayReader(), accounts), new FixedTimeProvider());
            await editor.ActivateAsync();
            editor.OpenEditorCommand.Execute(null);
        }
        try
        {
            var date = editor.SelectedDate;
            var dayData = calendar?.DayDetails;
            editor.Text = "  Unsaved notes\r\n ";
            editor.WentWell = "Exact first answer";
            editor.NeedsImprovement = "Exact second answer";
            editor.NextTradingDay = "Exact next plan";
            var fields = new[] { editor.Text, editor.WentWell, editor.NeedsImprovement, editor.NextTradingDay };
            var saving = (draft ? editor.SaveDraftAndCloseCommand : editor.SaveCommand).ExecuteAsync(null);
            var command = await repository.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(draft, command.IsDraft);
            Assert.Equal(fields[0], command.Text);
            Assert.Equal(new DailyReviewAnswers(fields[1], fields[2], fields[3]), command.Review);
            Assert.False(editor.CloseEditorCommand.CanExecute(null));
            Assert.False(editor.SaveDraftAndCloseCommand.CanExecute(null));
            Assert.False(editor.TryLeave());
            if (calendar is not null) Assert.False(calendar.TryCloseDayDialog());
            if (outcome == "cancellation") editor.CancelOperationCommand.Execute(null);
            else if (outcome == "failure") repository.Result.SetException(new IOException("Synthetic write failure"));
            else repository.Result.SetResult(new(DailyJournalWriteStatus.Conflict, null));
            await saving;

            Assert.True(editor.IsEditorOpen && editor.IsDirty && editor.IsDraft);
            Assert.Equal(fields, new[] { editor.Text, editor.WentWell, editor.NeedsImprovement, editor.NextTradingDay });
            Assert.NotNull(editor.ErrorMessage);
            Assert.True(editor.ReloadCommand.CanExecute(null));
            Assert.Equal(date, editor.SelectedDate);
            Assert.Null(editor.SelectedAccount.Id);
            Assert.Equal(0, source.Writes);
            Assert.Null(dialogs.ConfirmationRequest); // Explicit saves never ask to discard.
            editor.CloseEditorCommand.Execute(null); // Keep editing.
            Assert.True(editor.IsEditorOpen);
            Assert.Equal(fields, new[] { editor.Text, editor.WentWell, editor.NeedsImprovement, editor.NextTradingDay });
            dialogs.ConfirmationResult = true;
            editor.CloseEditorCommand.Execute(null); // Explicit discard.
            Assert.False(editor.IsEditorOpen || editor.IsDirty);
            Assert.False(editor.IsExisting); // Discarding an unsaved entry never creates an empty journal.
            Assert.Equal(0, source.Writes);
            if (calendar is not null)
            {
                Assert.Same(editor, calendar.InlineJournal);
                Assert.Same(dayData, calendar.DayDetails);
                Assert.Null(calendar.SelectedDayJournalStatus);
            }
        }
        finally
        {
            repository.Result.TrySetCanceled();
            if (editor.SaveCommand.ExecutionTask is { } writing) await writing;
            editor.Deactivate();
            calendar?.Deactivate();
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task GuardedCloseStillPreservesPersistedDraft(bool inline, bool dirty)
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        var accounts = db.Provider.GetRequiredService<ITradingAccountReader>();
        var date = new DateOnly(2026, 9, inline ? 5 : 9);
        var savedAnswers = new DailyReviewAnswers("Saved answer", "", "");
        var original = (await db.Repository.CreateAsync(new(date, null, "Saved Draft", true, savedAnswers))).Journal!.Entry;
        var dialogs = new FakeDialogService();
        CalendarViewModel? calendar = null;
        JournalViewModel? editor = null;
        try
        {
            if (inline)
            {
                calendar = new CalendarViewModel(db.Provider.GetRequiredService<ITradingCalendarReader>(), new FixedTimeProvider(),
                    db.Provider.GetRequiredService<ITradingCalendarDayReader>(), accounts,
                    journalStatusReader: db.Provider.GetRequiredService<IDailyJournalStatusReader>(),
                    journalRepository: db.Repository, journalDialogs: dialogs);
                await calendar.ActivateAsync();
                await calendar.SelectDayCommand.ExecuteAsync(calendar.Weeks[0].Days[5]);
                await calendar.OpenInlineJournalCommand.ExecuteAsync(null);
                editor = calendar.InlineJournal!;
            }
            else editor = await db.OpenEditorAsync(date, dialogs: dialogs);
            Assert.True(editor.IsEditorOpen && editor.IsDraft);
            if (dirty)
            {
                editor.Text = "Local text";
                editor.WentWell = "Local well";
                editor.NeedsImprovement = "Local improvement";
                editor.NextTradingDay = "Local next";
                editor.CloseEditorCommand.Execute(null);
                Assert.True(editor.IsEditorOpen && editor.IsDirty);
                Assert.Equal("Local next", editor.NextTradingDay);
                dialogs.ConfirmationResult = true;
            }
            editor.CloseEditorCommand.Execute(null);
            Assert.False(editor.IsEditorOpen || editor.IsDirty);
            Assert.True(editor.IsDraft && editor.IsExisting && editor.ShowContinueReview);
            Assert.Equal("Saved Draft", editor.Text);
            Assert.Equal(savedAnswers, editor.SavedReview);
            var stored = (await db.Repository.GetAsync(date))!.Entry;
            Assert.Equal(original.Id, stored.Id);
            Assert.Equal(original.Revision, stored.Revision);
            Assert.True(stored.IsDraft);
            Assert.Equal("Saved Draft", stored.Text);
            Assert.Equal(savedAnswers, stored.Review);
            editor.OpenEditorCommand.Execute(null);
            Assert.True(editor.CanEdit);
            if (calendar is not null)
            {
                Assert.Same(editor, calendar.InlineJournal);
                Assert.Equal(date, calendar.SelectedDate);
                Assert.True(calendar.SelectedDayJournalStatus!.IsDraft);
            }
        }
        finally { editor?.Deactivate(); calendar?.Deactivate(); }
    }

    [Theory]
    [InlineData(false, "")]
    [InlineData(false, " \t\r\n")]
    [InlineData(false, "...🙂\u200B")]
    [InlineData(true, "")]
    [InlineData(true, " \t\r\n")]
    [InlineData(true, "...🙂\u200B")]
    public async Task EitherHostRejectsSaveWithoutMeaningfulContentAndRetainsEveryField(bool inline, string content)
    {
        var source = new FakeDailyJournalRepository();
        var accounts = new FakeTradingAccountReader();
        CalendarViewModel? calendar = null;
        JournalViewModel editor;
        if (inline)
        {
            calendar = await CalendarSummaryFixture.CreateAsync(journalStatusReader: source, journalRepository: source);
            await calendar.SelectDayCommand.ExecuteAsync(calendar.Weeks[0].Days[5]);
            await calendar.OpenInlineJournalCommand.ExecuteAsync(null);
            editor = calendar.InlineJournal!;
        }
        else
        {
            editor = new JournalViewModel(source, accounts, new FakeDialogService(),
                new JournalTradeContextViewModel(new FakeTradingCalendarDayReader(), accounts), new FixedTimeProvider());
            await editor.ActivateAsync();
            editor.OpenEditorCommand.Execute(null);
        }
        try
        {
            editor.Text = content;
            editor.WentWell = "Meaningful answer alone is insufficient";
            editor.NeedsImprovement = editor.NextTradingDay = content;
            await editor.SaveCommand.ExecuteAsync(null);
            Assert.Contains("Journal text is required", editor.JournalTextValidation);
            Assert.True(editor.IsEditorOpen);
            Assert.False(editor.IsExisting);
            Assert.Equal(new[] { content, "Meaningful answer alone is insufficient", content, content },
                new[] { editor.Text, editor.WentWell, editor.NeedsImprovement, editor.NextTradingDay });
            Assert.Equal(0, source.Writes);
            await editor.SaveDraftAndCloseCommand.ExecuteAsync(null);
            Assert.False(editor.IsEditorOpen);
            Assert.True(editor.IsDraft);
            Assert.Equal(1, source.Writes);
        }
        finally { editor.Deactivate(); calendar?.Deactivate(); }
    }

    [Fact]
    public async Task AutosaveDebouncesAndPreservesTypingWhileAWriteIsPending()
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        var recovery = new JournalRecoveryStore(new PersonalTradingJournal.Infrastructure.Storage.LocalApplicationPaths(db.Root));
        var clock = new DraftClock();
        var store = new FakeDailyJournalRepository();
        var pending = new ControlledWrites(store);
        var accounts = new FakeTradingAccountReader();
        var vm = new JournalViewModel(pending, accounts, new FakeDialogService(),
            new(new FakeTradingCalendarDayReader(), accounts), clock, recovery: recovery);
        await vm.ActivateAsync();
        vm.OpenEditorCommand.Execute(null);
        vm.AutoSaveEnabled = true;
        vm.Text = "first";
        var first = vm.AutoSaveTask;
        vm.WentWell = "second";
        await first;
        Assert.False(pending.Started.Task.IsCompleted);
        clock.Tick();
        var writing = vm.AutoSaveTask;
        var command = await pending.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(command.IsDraft);
        Assert.True(vm.CanEdit);
        Assert.False(vm.SaveCommand.CanExecute(null));
        vm.Text = "third";
        pending.Result.SetResult(await store.CreateAsync(command));
        await writing;
        Assert.True(vm.IsDirty);
        Assert.Equal("third", vm.Text);
        Assert.Equal("first", vm.SavedText);
        await vm.RecoveryTask;
        var copy = recovery.Open(command.TradingDate, null).Current;
        Assert.NotNull(copy);
        Assert.Equal("third", copy.Text);
        Assert.Equal(vm.JournalId, copy.JournalId);
        Assert.Equal(vm.Revision, copy.BaseRevision);
        clock.Tick();
        await vm.AutoSaveTask;
        Assert.True(vm.IsEditorOpen);
        Assert.False(vm.IsDirty);
        Assert.Equal("third", vm.SavedText);
        Assert.Equal("second", vm.SavedReview.WentWell);
        Assert.Equal(2, store.Writes);
        Assert.Null(recovery.Open(command.TradingDate, null).Current);
        vm.Deactivate();
    }

    [Fact]
    public async Task AutoSaveStopsOnDiscardAndNeverReopensCompletedEntriesOrMovesAccounts()
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        var clock = new DraftClock();
        var dialogs = new FakeDialogService { ConfirmationResult = true };
        var vm = new JournalViewModel(db.Repository, db.Provider.GetRequiredService<ITradingAccountReader>(),
            dialogs, db.CreateTradeContext(), clock);
        await vm.ActivateAsync();
        var date = DateOnly.FromDateTime(vm.SelectedDate!.Value);
        vm.OpenEditorCommand.Execute(null);
        vm.AutoSaveEnabled = true;
        vm.Text = "to discard";
        vm.CloseEditorCommand.Execute(null);
        clock.Tick();
        await vm.AutoSaveTask;
        Assert.Null(await db.Repository.GetAsync(date));
        vm.OpenEditorCommand.Execute(null);
        vm.NeedsImprovement = "Answers only";
        clock.Tick();
        await vm.AutoSaveTask;
        Assert.True(vm.IsEditorOpen && vm.IsDraft);
        Assert.Equal("Answers only", (await db.Repository.GetAsync(date))!.Entry.Review.NeedsImprovement);
        vm.EditorAccount = new(Guid.NewGuid(), "Other");
        vm.Text = "Pending move";
        clock.Tick();
        await vm.AutoSaveTask;
        Assert.NotEqual("Move Journal?", dialogs.ConfirmationRequest?.Title);
        Assert.Equal(1, (await db.Repository.GetAsync(date))!.Entry.Revision);
        vm.EditorAccount = vm.Accounts.Single(a => a.Id is null);
        await vm.SaveCommand.ExecuteAsync(null);
        await vm.ReopenReviewCommand.ExecuteAsync(null);
        vm.Text = "Local change";
        clock.Tick();
        await vm.AutoSaveTask;
        Assert.True(vm.IsDirty);
        var entry = (await db.Repository.GetAsync(date))!.Entry;
        Assert.False(entry.IsDraft);
        Assert.Equal("Pending move", entry.Text);
        vm.Deactivate();
    }

    [Fact]
    public async Task QuestionTemplatesPersistIndependentlyAndAppendWithoutReplacingAnswers()
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        var paths = new PersonalTradingJournal.Infrastructure.Storage.LocalApplicationPaths(
            System.IO.Path.GetDirectoryName(db.DatabasePath)!);
        var preferences = new JournalPreferences(paths);
        var vm = new JournalViewModel(db.Repository, db.Provider.GetRequiredService<ITradingAccountReader>(),
            new FakeDialogService { ConfirmationResult = true }, db.CreateTradeContext(), preferences: preferences);
        await vm.ActivateAsync();
        vm.AutoSaveEnabled = false;
        vm.OpenEditorCommand.Execute(null);
        vm.Text = "Existing";
        vm.WentWell = "Answer";
        vm.TemplateName = "Focus";
        vm.Questions = "Какво научих?";
        vm.SaveTemplateCommand.Execute(null);
        vm.InsertTemplateCommand.Execute(null);
        Assert.Equal("Existing" + Environment.NewLine + Environment.NewLine + vm.Questions, vm.Text);
        Assert.Equal("Answer", vm.WentWell);
        var restored = new JournalPreferences(paths);
        Assert.Equal(vm.Questions, Assert.Single(restored.Templates).Questions);
        Assert.False(restored.AutoSave);
        vm.RemoveTemplateCommand.Execute(null);
        Assert.Empty(new JournalPreferences(paths).Templates);
        Assert.True(vm.IsDirty);
        vm.Deactivate();
    }

    [Fact]
    public async Task CalendarAutoSaveKeepsEditorOpenThenRefreshesCardAndChecksLatestTokenOnDelete()
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        var clock = new DraftClock();
        var preferences = new JournalPreferences();
        preferences.SetAutoSave(true);
        var calendar = new CalendarViewModel(db.Provider.GetRequiredService<ITradingCalendarReader>(), clock,
            db.Provider.GetRequiredService<ITradingCalendarDayReader>(), db.Provider.GetRequiredService<ITradingAccountReader>(),
            journalStatusReader: db.Provider.GetRequiredService<IDailyJournalStatusReader>(),
            journalRepository: db.Repository, journalDialogs: new FakeDialogService { ConfirmationResult = true },
            journalPreferences: preferences);
        try
        {
            await calendar.ActivateAsync();
            var day = calendar.Weeks.SelectMany(w => w.Days).Single(d => d.Date == new DateOnly(2026, 10, 5));
            await calendar.SelectDayCommand.ExecuteAsync(day);
            await calendar.AddDayJournalCommand.ExecuteAsync(null);
            var editor = calendar.InlineJournal!;
            Assert.Same(preferences, editor.Preferences);
            editor.Text = "First draft";
            clock.Tick();
            await editor.AutoSaveTask;
            await calendar.JournalLoadTask;
            Assert.True(day.HasJournal);
            Assert.True(calendar.SelectedDayJournalStatus!.IsDraft);
            Assert.Same(editor, calendar.InlineJournal);
            Assert.True(editor.IsEditorOpen);
            Assert.False(editor.IsDirty);
            editor.CloseEditorCommand.Execute(null);
            await calendar.JournalLoadTask;
            var card = Assert.Single(calendar.DayJournals);
            Assert.Equal("First draft", card.Text);
            Assert.Same(editor, card.ExpandedJournal);
            editor.OpenEditorCommand.Execute(null);
            editor.Text = "Edited draft";
            clock.Tick();
            await editor.AutoSaveTask;
            await calendar.JournalLoadTask;
            Assert.Equal("Edited draft", editor.SavedText);
            Assert.Same(card, Assert.Single(calendar.DayJournals));
            await calendar.DeleteDayJournalCommand.ExecuteAsync(card);
            await calendar.JournalLoadTask;
            Assert.Empty(calendar.DayJournals);
            Assert.Null(await db.Repository.GetAsync(day.Date));
        }
        finally { calendar.Deactivate(); }
    }

    [Fact]
    public async Task TurningOffAutoSaveStillCancelsPendingWritesIfThePreferenceFileIsBlocked()
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        var paths = new PersonalTradingJournal.Infrastructure.Storage.LocalApplicationPaths(
            System.IO.Path.GetDirectoryName(db.DatabasePath)!);
        var preferences = new JournalPreferences(paths);
        var clock = new DraftClock();
        var vm = new JournalViewModel(db.Repository, db.Provider.GetRequiredService<ITradingAccountReader>(),
            new FakeDialogService(), db.CreateTradeContext(), clock, preferences: preferences);
        await vm.ActivateAsync();
        vm.OpenEditorCommand.Execute(null);
        vm.Text = "Unsaved";
        Assert.True(vm.AutoSaveEnabled);
        System.IO.Directory.CreateDirectory(System.IO.Path.Combine(paths.DataDirectory + ".Preferences", "journal-preferences.json"));
        vm.AutoSaveEnabled = false;
        clock.Tick();
        await vm.AutoSaveTask;
        Assert.False(vm.AutoSaveEnabled);
        Assert.Contains("this session", preferences.Error);
        Assert.Null(vm.JournalId);
        Assert.True(vm.IsDirty);
        vm.Deactivate();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DailyPromptKeepsAutoSavedDraftCountsAfterCompletionScopeChangeAndRestart(bool exactAccount)
    {
        await using var db = await JournalSqliteTests.JournalTestDatabase.CreateAsync();
        var clock = new DraftClock();
        var day = new DateOnly(2026, 10, 4);
        var paths = new LocalApplicationPaths(db.Root);
        var account = new TradingAccount("Demo", TradingAccountType.Personal, null, null, "USD", 0m, clock.GetUtcNow());
        await db.Provider.GetRequiredService<ITradingAccountStore>().AddAsync(account);
        await db.Repository.CreateAsync(new(day, null, "General observation", IsDraft: false));
        var accounts = db.Provider.GetRequiredService<ITradingAccountReader>();
        var editor = new JournalViewModel(db.Repository, accounts, new FakeDialogService(), db.CreateTradeContext(), clock);
        var reader = db.Provider.GetRequiredService<IDailyReviewEvidenceReader>();
        var history = db.Provider.GetRequiredService<ICoachingAnalysisRepository>();
        var clipboard = new ManualReviewWorkspaceTests.Clip();
        DailyReviewViewModel Review() => new(reader, history, accounts, new FakeDialogService(), clock,
            manualReviews: new ManualReviewService(paths, reader, db.Provider.GetRequiredService<IPeriodComparisonEvidenceReader>(),
                history, db.Provider.GetRequiredService<IPeriodReviewRepository>(), clock), clipboard: clipboard);

        var vm = Review();
        try
        {
            editor.SelectedAccount = new(account.Id, account.Name);
            await editor.ActivateAsync();
            editor.OpenEditorCommand.Execute(null);
            editor.AutoSaveEnabled = true;
            editor.Text = "Saved by timer";
            await vm.ActivateAsync();
            if (exactAccount)
            {
                vm.SelectedAccount = vm.Accounts.Single(a => a.Id == account.Id);
                await vm.LoadTask;
            }
            Assert.Empty(vm.Current!.DraftNotice);
            clock.Tick();
            await editor.AutoSaveTask;
            Assert.True(editor.IsDraft && !editor.IsDirty);
            var recovery = new JournalRecoveryStore(paths).Open(day, account.Id);
            Assert.True(recovery.TryReplace(new(Guid.NewGuid(), editor.JournalId, editor.Revision, account.Id, "Private recovery", "", "", "")));
            await vm.RefreshCommand.ExecuteAsync(null);
            string expected = exactAccount ? "1 Journal entry · 1 Draft · 0 Completed" : "2 Journal entries · 1 Draft · 1 Completed";
            Assert.EndsWith(expected, vm.Current!.Counts);
            Assert.NotEmpty(vm.Current.DraftNotice);
            await vm.Manual!.PrepareCommand.ExecuteAsync(null);
            Assert.True(vm.Manual.HasPending, vm.Manual.Message);
            Assert.EndsWith(expected, vm.Manual.PendingScope);
            var prompt = vm.Manual.Prompt;
            Assert.Contains("Saved by timer", prompt);
            Assert.DoesNotContain("Private recovery", prompt);
            Assert.Equal(!exactAccount, prompt.Contains("General observation"));
            await editor.SaveCommand.ExecuteAsync(null);
            await vm.RefreshCommand.ExecuteAsync(null);
            Assert.Empty(vm.Current!.DraftNotice);
            Assert.Contains("0 Draft", vm.Current.Counts);
            vm.SelectedDate = day.AddDays(1).ToDateTime(TimeOnly.MinValue);
            await vm.LoadTask;
            Assert.Empty(vm.Current!.Journals);
            Assert.EndsWith(expected, vm.Manual.PendingScope);
            vm.Deactivate();
            vm = Review();
            await vm.ActivateAsync();
            Assert.Contains("0 Draft · 2 Completed", vm.Current!.Counts);
            Assert.EndsWith(expected, vm.Manual!.PendingScope);
            Assert.Equal(prompt, vm.Manual.Prompt);
            Assert.Equal(0, clipboard.Reads + clipboard.Writes);
        }
        finally { vm.Deactivate(); editor.Deactivate(); }
    }

    private sealed class DraftClock : TimeProvider
    {
        private Alarm? _alarm;
        public override DateTimeOffset GetUtcNow() => new(2026, 10, 4, 12, 0, 0, TimeSpan.Zero);
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            if (dueTime == TimeSpan.FromMilliseconds(500)) return new Alarm(callback, state);
            Assert.Equal(TimeSpan.FromSeconds(4), dueTime);
            return _alarm = new(callback, state);
        }
        public void Tick() => _alarm?.Tick();
        private sealed class Alarm(TimerCallback callback, object? state) : ITimer
        {
            private bool _disposed;
            public void Tick() { if (!_disposed) callback(state); }
            public bool Change(TimeSpan dueTime, TimeSpan period) => false;
            public void Dispose() => _disposed = true;
            public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
        }
    }

    private sealed class ControlledWrites(IDailyJournalRepository source) : IDailyJournalRepository
    {
        public TaskCompletionSource<CreateDailyJournalCommand> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<DailyJournalWriteResult> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<DailyJournalDetails?> GetAsync(DateOnly tradingDate, Guid? tradingAccountId = null, CancellationToken cancellationToken = default) =>
            source.GetAsync(tradingDate, tradingAccountId, cancellationToken);
        public Task<DailyJournalWriteResult> CreateAsync(CreateDailyJournalCommand command, CancellationToken cancellationToken = default)
        {
            Started.SetResult(command);
            return Result.Task.WaitAsync(cancellationToken);
        }
        public Task<DailyJournalWriteResult> UpdateAsync(UpdateDailyJournalCommand command, CancellationToken cancellationToken = default) =>
            source.UpdateAsync(command, cancellationToken);
        public Task<DailyJournalWriteResult> DeleteAsync(DeleteDailyJournalCommand command, CancellationToken cancellationToken = default) =>
            source.DeleteAsync(command, cancellationToken);
    }
}
