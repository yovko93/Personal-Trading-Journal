using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.Calendar;
using PersonalTradingJournal.Application.Instruments;
using PersonalTradingJournal.Application.Journals;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Calendar;
using PersonalTradingJournal.Desktop.ViewModels.Journals;
using PersonalTradingJournal.Domain.Accounts;
using PersonalTradingJournal.Domain.Instruments;
using PersonalTradingJournal.Domain.Trades;
using PersonalTradingJournal.Infrastructure.Accounts;
using PersonalTradingJournal.Infrastructure.Calendar;
using PersonalTradingJournal.Infrastructure.Persistence;
using PersonalTradingJournal.Infrastructure.Persistence.Records;
using JournalTestDatabase = PersonalTradingJournal.Desktop.Tests.Journals.JournalSqliteTests.JournalTestDatabase;

namespace PersonalTradingJournal.Desktop.Tests.Journals;

public sealed class JournalTradeContextSqliteTests
{
    private static readonly DateOnly TradingDate = new(2026, 10, 4);
    private static readonly DateTimeOffset AuditTime = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ClosingTime = new(2026, 10, 4, 16, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task MissingDayLinksRespectDraftVetoAndLoadOnlyTheRequestedDayWithoutCreatingAnEntry()
    {
        await using var db = await JournalTestDatabase.CreateAsync();
        var (account, instrument) = await SeedReferencesAsync(db);
        var trade = ClosedTrade(account.Id, instrument.Id, ClosingTime, 8m);
        await db.Provider.GetRequiredService<ITradeStore>().AddAsync(trade);
        var dialogs = new FakeDialogService();
        var vm = new JournalViewModel(db.Repository, db.Provider.GetRequiredService<ITradingAccountReader>(),
            dialogs, db.CreateTradeContext(), new JournalHistoryViewModelTests.Clock(),
            db.Provider.GetRequiredService<IDailyJournalHistoryReader>());
        try
        {
            await vm.ActivateAsync();
            var history = vm.History!;
            await history.ActivityCommand.ExecuteAsync(null);
            var stale = Assert.Single(history.MissingDays);
            history.SelectedAccount = history.Accounts.Single(a => a.Id == account.Id);
            await history.LoadTask;
            Assert.Empty(history.MissingDays);
            await history.ActivityCommand.ExecuteAsync(null);
            var day = Assert.Single(history.MissingDays);
            Assert.Equal(TradingDate, day.Date);
            await history.OpenDayCommand.ExecuteAsync(stale);
            Assert.Null(vm.SelectedAccount.Id);
            vm.OpenEditorCommand.Execute(null);
            vm.Text = "Keep this draft";
            history.Search = "Old search";
            await history.OpenDayCommand.ExecuteAsync(day);
            Assert.True(vm.IsDirty);
            Assert.Equal("Keep this draft", vm.Text);
            Assert.Equal("Old search", history.Search);
            Assert.NotNull(dialogs.ConfirmationRequest);
            dialogs.ConfirmationResult = true;
            await history.OpenDayCommand.ExecuteAsync(day);
            await vm.LoadTask;
            Assert.Equal(account.Id, vm.SelectedAccount.Id);
            Assert.Equal(TradingDate.ToDateTime(TimeOnly.MinValue), vm.SelectedDate);
            Assert.Equal(vm.SelectedDate, history.From);
            Assert.Equal(history.From, history.Through);
            Assert.Empty(history.Search);
            Assert.Equal(trade.Id, Assert.Single(vm.TradeContext.Rows).Trade.Id);
            Assert.True(vm.ShowEmptyReview);
            Assert.Null(await db.Repository.GetAsync(TradingDate, account.Id));
        }
        finally { vm.Deactivate(); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MissingDayAtSourceOfPendingMoveRequiresConsentAndRestoresTrades(bool general)
    {
        await using var db = await JournalTestDatabase.CreateAsync();
        var (account, instrument) = await SeedReferencesAsync(db);
        var (other, _) = await SeedReferencesAsync(db, "Other", "OTHER");
        var trade = ClosedTrade(account.Id, instrument.Id, ClosingTime, 8m);
        await db.Provider.GetRequiredService<ITradeStore>().AddAsync(trade);
        Guid? source = general ? null : account.Id;
        var draft = (await db.Repository.CreateAsync(new(TradingDate, source, "Original"))).Journal!.Entry;
        var dialogs = new FakeDialogService();
        var vm = new JournalViewModel(db.Repository, db.Provider.GetRequiredService<ITradingAccountReader>(),
            dialogs, db.CreateTradeContext(), new JournalHistoryViewModelTests.Clock(),
            db.Provider.GetRequiredService<IDailyJournalHistoryReader>());
        try
        {
            Assert.True(vm.TryOpenScope(TradingDate, source, general ? "All accounts" : account.Name));
            await vm.ActivateAsync();
            vm.OpenEditorCommand.Execute(null);
            vm.EditorAccount = vm.Accounts.Single(a => a.Id == other.Id);
            vm.Text = "Pending move";
            await vm.TradeContext.LoadTask;
            Assert.Empty(vm.TradeContext.Rows);
            var history = vm.History!;
            await history.ActivityCommand.ExecuteAsync(null);
            var day = Assert.Single(history.MissingDays);
            history.Search = "My filter";
            history.Status = 1;
            await history.OpenDayCommand.ExecuteAsync(day);
            Assert.NotNull(dialogs.ConfirmationRequest);
            Assert.Equal(other.Id, vm.EditorAccount.Id);
            Assert.Equal("Pending move", vm.Text);
            Assert.True(vm.IsEditorOpen && vm.IsDirty);
            Assert.Empty(vm.TradeContext.Rows);
            Assert.Equal("My filter", history.Search);
            Assert.Equal(1, history.Status);
            Assert.Null(history.From);

            dialogs.ConfirmationResult = true;
            await history.OpenDayCommand.ExecuteAsync(day);
            await vm.LoadTask;
            Assert.Equal(source, vm.EditorAccount.Id);
            Assert.Equal(source, vm.SelectedAccount.Id);
            Assert.Equal(draft.Id, vm.JournalId);
            Assert.Equal("Original", vm.Text);
            Assert.False(vm.IsDirty);
            Assert.Equal(TradingDate.ToDateTime(TimeOnly.MinValue), vm.SelectedDate);
            Assert.Equal(vm.SelectedDate, history.From);
            Assert.Equal(history.From, history.Through);
            Assert.Empty(history.Search);
            Assert.Equal(0, history.Status);
            Assert.Equal(trade.Id, Assert.Single(vm.TradeContext.Rows).Trade.Id);
            Assert.Null(await db.Repository.GetAsync(TradingDate, other.Id));
        }
        finally { vm.Deactivate(); }
    }

    [Fact]
    public async Task CoverageCountsOnlyDaysWithClosedTradesAndSkipsDaysWithoutTrades()
    {
        await using var db = await JournalTestDatabase.CreateAsync();
        var (account, instrument) = await SeedReferencesAsync(db);
        foreach (int days in new[] { -30, -5, -2, 0 })
            await db.Provider.GetRequiredService<ITradeStore>().AddAsync(ClosedTrade(account.Id, instrument.Id, ClosingTime.AddDays(days), 8m));
        await db.Repository.CreateAsync(new(TradingDate, account.Id, "Today", false));
        await db.Repository.CreateAsync(new(TradingDate.AddDays(-2), account.Id, "Draft", true));
        await db.Repository.CreateAsync(new(TradingDate.AddDays(-2), null, "All", false));
        var (archive, archivedInstrument) = await SeedReferencesAsync(db, "Archive", "OLD", inactive: true);
        await db.Provider.GetRequiredService<ITradeStore>().AddAsync(
            ClosedTrade(archive.Id, archivedInstrument.Id, ClosingTime.AddDays(-3), 9m));
        await db.Repository.CreateAsync(new(TradingDate.AddDays(-5), archive.Id, "Archive", false));
        var reader = Assert.IsAssignableFrom<IJournalActivityReader>(db.Provider.GetRequiredService<IDailyJournalHistoryReader>());
        var activity = await reader.ReadActivityAsync(account.Id, TradingDate, default);
        Assert.Equal(3, activity.TradingDays);
        Assert.Equal(1, activity.Streak);
        Assert.Equal(new[] { TradingDate.AddDays(-2), TradingDate.AddDays(-5) }, activity.Missing);
        var all = await reader.ReadActivityAsync(null, TradingDate, default);
        Assert.Equal(3, all.TradingDays);
        Assert.Equal(2, all.Streak);
        Assert.Equal(TradingDate.AddDays(-5), Assert.Single(all.Missing));
        var historical = await reader.ReadActivityAsync(archive.Id, TradingDate, default);
        Assert.Equal(TradingDate.AddDays(-3), Assert.Single(historical.Missing));
    }

    [Fact]
    public async Task CommittedTradeInsertCorrectionAndDeletionRefreshContextWithoutSavingOrDiscardingJournalDraft()
    {
        await using JournalTestDatabase database = await JournalTestDatabase.CreateAsync();
        var (account, instrument) = await SeedReferencesAsync(database);
        await database.Repository.CreateAsync(new CreateDailyJournalCommand(TradingDate, account.Id, "Saved journal"));
        JournalViewModel editor = await database.OpenEditorAsync(TradingDate, account.Id);
        JournalTradeContextViewModel tradeContext = editor.TradeContext;
        Assert.Null(tradeContext.ErrorMessage);
        Assert.True(tradeContext.IsEmpty);
        Assert.Equal(0, tradeContext.ClosedTradeCount);
        JournalSnapshot savedBefore = await ReadJournalsAsync(database);
        const string draft = "  Unsaved review\r\nKeep this text exactly.\t ";
        editor.OpenEditorCommand.Execute(null);
        editor.Text = draft;
        var trade = ClosedTrade(account.Id, instrument.Id, ClosingTime, 8m);
        await database.Provider.GetRequiredService<ITradeStore>().AddAsync(trade);

        tradeContext.OnDataCommitted();
        await tradeContext.LoadTask;

        Assert.Null(tradeContext.ErrorMessage);
        Assert.Equal(trade.Id, Assert.Single(tradeContext.Rows).Trade.Id);
        Assert.Equal(8m, Assert.Single(tradeContext.Summaries).Amount);
        AssertDraft();
        TradeExecution[] corrected = trade.Executions.Select(execution => TradeExecution.Rehydrate(
            execution.Id, trade.Id, execution.Sequence, execution.ExecutedAtUtc, execution.Side,
            execution.Quantity, execution.Sequence == 2 ? 1020m : execution.Price,
            execution.Sequence == 2 ? 1m : 0m, 0m, null, null, null)).ToArray();
        trade.CorrectDetails(account.Id, instrument.Id, trade.Pricing, null, corrected, ClosingTime.AddDays(1));
        await database.Provider.GetRequiredService<ITradeMutationStore>().SaveAsync(trade);

        tradeContext.OnDataCommitted();
        await tradeContext.LoadTask;

        Assert.Equal(19m, Assert.Single(tradeContext.Rows).Amount);
        Assert.Equal(19m, Assert.Single(tradeContext.Summaries).Amount);
        AssertDraft();
        await database.Provider.GetRequiredService<ITradeDeletionStore>().DeleteAsync(trade.Id);

        tradeContext.OnDataCommitted();
        await tradeContext.LoadTask;

        Assert.Null(tradeContext.ErrorMessage);
        Assert.True(tradeContext.IsEmpty);
        Assert.Equal(0, tradeContext.ClosedTradeCount);
        Assert.Empty(tradeContext.Rows);
        Assert.Empty(tradeContext.Summaries);
        AssertDraft();
        Assert.Equivalent(savedBefore, await ReadJournalsAsync(database), strict: true);
        Assert.Equal("Saved journal", (await database.Repository.GetAsync(TradingDate, account.Id))!.Entry.Text);
        Assert.Single(savedBefore.Entries);

        void AssertDraft()
        {
            Assert.Equal(draft, editor.Text);
            Assert.True(editor.IsDirty);
            Assert.Equal(1L, editor.Revision);
            Assert.Equal(TradingDate.ToDateTime(TimeOnly.MinValue), editor.SelectedDate);
            Assert.Equal(account.Id, editor.SelectedAccount.Id);
        }
    }

    [Fact]
    public async Task ReadOnlyContextReturnsAllClosedRowsSeparateCurrenciesPeakSizeAndHistoricalClassifications()
    {
        await using JournalTestDatabase database = await JournalTestDatabase.CreateAsync();
        var (account, instrument) = await SeedReferencesAsync(database);
        var (archive, inactiveInstrument) = await SeedReferencesAsync(database, "Archive", "OLD", inactive: true);
        Trade[] ordinary = Enumerable.Range(0, 21).Select(index =>
            ClosedTrade(account.Id, instrument.Id, ClosingTime.AddMinutes(index + 1), 1m)).ToArray();
        Guid scaledId = Guid.NewGuid();
        Trade scaled = Trade.Rehydrate(scaledId, account.Id, instrument.Id, new(1m, "USD"), null,
            [new TradeExecution(scaledId, 1, ClosingTime.AddMinutes(-4), ExecutionSide.Buy, 2m, 100m, 0m, 0m, null, null, null),
             new TradeExecution(scaledId, 2, ClosingTime.AddMinutes(-3), ExecutionSide.Sell, 1m, 100m, 0m, 0m, null, null, null),
             new TradeExecution(scaledId, 3, ClosingTime.AddMinutes(-2), ExecutionSide.Buy, 2m, 100m, 0m, 0m, null, null, null),
             new TradeExecution(scaledId, 4, ClosingTime, ExecutionSide.Sell, 3m, 110m, 0m, 0m, null, null, null)], AuditTime, AuditTime);
        Trade estimated = ClosedTrade(account.Id, instrument.Id, ClosingTime.AddMinutes(-2), -5m, costs: null);
        Trade zero = ClosedTrade(account.Id, instrument.Id, ClosingTime.AddMinutes(-1), 0m);
        Trade euros = ClosedTrade(archive.Id, inactiveInstrument.Id, ClosingTime.AddMinutes(22), 12m, currency: "EUR");
        Trade[] all = [.. ordinary, scaled, estimated, zero, euros];
        await AddTradesAsync(database, all);
        await AssignHistoricalClassificationsAsync(database, scaled.Id);
        ReadSnapshot before = await ReadAllAsync(database);
        string readOnlyConnectionString;
        await using (JournalDbContext context = await database.ContextFactory.CreateDbContextAsync())
        {
            readOnlyConnectionString = new SqliteConnectionStringBuilder(context.Database.GetConnectionString())
            {
                Mode = SqliteOpenMode.ReadOnly,
            }.ToString();
        }
        var factory = new ReadOnlyContextFactory(new DbContextOptionsBuilder<JournalDbContext>()
            .UseSqlite(readOnlyConnectionString).Options);
        var tradeContext = new JournalTradeContextViewModel(new TradingCalendarDayReader(factory), new TradingAccountReader(factory));
        try
        {
            await tradeContext.ActivateAsync(TradingDate, null);

            Assert.Null(tradeContext.ErrorMessage);
            Assert.False(tradeContext.IsEmpty);
            Assert.Equal(24, tradeContext.ClosedTradeCount);
            Assert.Equal(all.Where(t => t.TradingAccountId == account.Id)
                .OrderByDescending(trade => trade.ClosedAtUtc).ThenBy(trade => trade.Id).Select(trade => trade.Id),
                tradeContext.Rows.Select(row => row.Trade.Id));
            var dollars = Assert.Single(tradeContext.Summaries);
            Assert.Equal("USD", dollars.Currency);
            Assert.Equal(24, dollars.Metrics.ClosedTradeCount);
            Assert.Equal(46m, dollars.Amount);
            Assert.True(dollars.Metrics.EffectiveNet.IsEstimated);
            Assert.Null(dollars.Metrics.Net.Total);
            var scaledRow = tradeContext.Rows.Single(row => row.Trade.Id == scaled.Id);
            Assert.Equal(3m, scaledRow.Trade.Size);
            Assert.Equal("Historical setup", scaledRow.SetupText);
            Assert.Equal("Historical mistake", scaledRow.MistakesText);
            Assert.Equal("Journal account", scaledRow.AccountText);
            Assert.Equal("JCTX", scaledRow.InstrumentText);
            Assert.Null(tradeContext.Rows.Single(row => row.Trade.Id == estimated.Id).Trade.NetPnL);
            Assert.True(tradeContext.Rows.Single(row => row.Trade.Id == estimated.Id).IsEstimated);
            Assert.Equal(0m, tradeContext.Rows.Single(row => row.Trade.Id == zero.Id).Amount);
            Assert.False(tradeContext.Rows.Single(row => row.Trade.Id == zero.Id).IsEstimated);

            await tradeContext.SetScopeAsync(TradingDate, account.Id);
            Assert.Null(tradeContext.ErrorMessage);
            Assert.Equal(24, tradeContext.ClosedTradeCount);
            Assert.Equal("USD", Assert.Single(tradeContext.Summaries).Currency);
            Assert.All(tradeContext.Rows, row => Assert.Equal(account.Id, row.Trade.TradingAccountId));
            await tradeContext.SetScopeAsync(TradingDate, archive.Id);
            Assert.Null(tradeContext.ErrorMessage);
            var archiveRow = Assert.Single(tradeContext.Rows);
            Assert.Equal(euros.Id, archiveRow.Trade.Id);
            Assert.Equal("Archive (inactive)", archiveRow.AccountText);
            Assert.Equal("OLD (inactive)", archiveRow.InstrumentText);
            Assert.Equal("None assigned", archiveRow.SetupText);
            Assert.Equal("None assigned", archiveRow.MistakesText);
            Assert.Equal(12m, Assert.Single(tradeContext.Summaries).Amount);
            await tradeContext.RefreshCommand.ExecuteAsync(null);
            Assert.Null(tradeContext.ErrorMessage);
            Assert.Equal(euros.Id, Assert.Single(tradeContext.Rows).Trade.Id);
            Assert.Equivalent(before, await ReadAllAsync(database), strict: true);
            Assert.Empty(before.Journals.Entries);
        }
        finally
        {
            tradeContext.Deactivate();
            await tradeContext.LoadTask;
            using var connection = new SqliteConnection(readOnlyConnectionString);
            SqliteConnection.ClearPool(connection);
        }
    }

    [Theory]
    [InlineData(2026, 1, 1, 23, 23)]
    [InlineData(2026, 9, 1, 22, 22)]
    [InlineData(2026, 3, 8, 23, 22)]
    [InlineData(2026, 11, 1, 22, 23)]
    public async Task TradingSessionUsesCalendarCutoffAndExactAccountAcrossRolloversAndDst(
        int year, int month, int day, int startHourUtc, int endHourUtc)
    {
        await using var db = await JournalTestDatabase.CreateAsync();
        var (account, instrument) = await SeedReferencesAsync(db);
        var (other, _) = await SeedReferencesAsync(db, "Other", "OTHER");
        DateOnly date = new(year, month, day);
        var from = new DateTimeOffset(year, month, day, startHourUtc, 0, 0, TimeSpan.Zero).AddDays(-1);
        var until = new DateTimeOffset(year, month, day, endHourUtc, 0, 0, TimeSpan.Zero);
        var first = ClosedTrade(account.Id, instrument.Id, from, 2m);
        var last = ClosedTrade(account.Id, instrument.Id, until.AddTicks(-1), 3m);
        var next = ClosedTrade(account.Id, instrument.Id, until, 20m);
        await AddTradesAsync(db, ClosedTrade(account.Id, instrument.Id, from.AddTicks(-1), 100m), first, last, next,
            ClosedTrade(other.Id, instrument.Id, from.AddHours(1), 5m));
        var snapshot = await ReadAllAsync(db);
        var context = db.CreateTradeContext();
        await context.ActivateAsync(date, account.Id);
        Assert.Equal(JournalTradePeriod.TradingSession, context.Period);
        Assert.Equal(new[] { last.Id, first.Id }, context.Rows.Select(r => r.Trade.Id));
        context.Period = JournalTradePeriod.CalendarDay;
        await context.LoadTask;
        Assert.Equal(new[] { next.Id, last.Id }, context.Rows.Select(r => r.Trade.Id));

        context.Period = JournalTradePeriod.TradingSession;
        await context.LoadTask;
        Assert.Equal(new[] { last.Id, first.Id }, context.Rows.Select(r => r.Trade.Id));
        Assert.Contains(from.ToLocalTime().ToString("dd MMM HH:mm", CalendarDateFormat.Current), context.ScopeLabel);
        Assert.Contains(until.ToLocalTime().ToString("dd MMM HH:mm", CalendarDateFormat.Current), context.ScopeLabel);
        Assert.Equal(LocalClock.Text(from, "yyyy-MM-dd\nHH:mm:ss"), context.Rows[1].ClosingTime);
        Assert.Equal(5m, Assert.Single(context.Summaries).Amount);
        var calendar = await db.Provider.GetRequiredService<ITradingCalendarDayReader>()
            .GetAsync(TradingCalendarDayQuery.ForTradingDate(date, account.Id));
        Assert.Equal(calendar.Trades, context.Rows.Select(r => r.Trade));
        await context.SetScopeAsync(date, null);
        Assert.Equal(10m, Assert.Single(context.Summaries).Amount);
        await context.SetScopeAsync(date.AddDays(1), account.Id);
        Assert.Equal(next.Id, Assert.Single(context.Rows).Trade.Id);
        Assert.Equivalent(snapshot, await ReadAllAsync(db), strict: true);
    }

    private sealed class TuesdayClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => ClosingTime.AddDays(2);
    }

    [Fact]
    public async Task SundayEveningTradeAndMissingJournalBothBelongToMonday()
    {
        await using var db = await JournalTestDatabase.CreateAsync();
        var (account, instrument) = await SeedReferencesAsync(db);
        var trade = ClosedTrade(account.Id, instrument.Id, ClosingTime.AddHours(6), 7m, costs: null);
        await AddTradesAsync(db, trade);
        await AssignHistoricalClassificationsAsync(db, trade.Id);
        var vm = new JournalViewModel(db.Repository, db.Provider.GetRequiredService<ITradingAccountReader>(),
            new FakeDialogService(), db.CreateTradeContext(), new TuesdayClock(),
            db.Provider.GetRequiredService<IDailyJournalHistoryReader>());
        try
        {
            await vm.ActivateAsync();
            vm.SelectedDate = TradingDate.AddDays(1).ToDateTime(TimeOnly.MinValue);
            await vm.LoadTask;
            vm.OpenEditorCommand.Execute(null);
            await vm.FocusTask;
            vm.Text = "Unsaved notes";
            await vm.TradeContext.LoadTask;
            Assert.Single(vm.TradeContext.Rows);
            vm.TradeContext.Period = JournalTradePeriod.CalendarDay;
            await vm.TradeContext.LoadTask;
            Assert.True(vm.TradeContext.IsEmpty);
            var before = await ReadAllAsync(db);
            vm.TradeContext.Period = JournalTradePeriod.TradingSession;
            await vm.TradeContext.LoadTask;
            var row = Assert.Single(vm.TradeContext.Rows);
            await vm.TradeContext.ViewTradeCommand.ExecuteAsync(row);
            var detail = Assert.IsType<TradeDetail>(vm.TradeContext.Detail);
            Assert.Equal(trade.Id, detail.Id);
            Assert.Equal(new[] { 1, 2 }, detail.Executions.Select(e => e.Sequence));
            Assert.True(detail.EffectiveNet.IsEstimated);
            Assert.Equal("Historical setup", detail.TradingSetupName);
            Assert.Equal("Historical mistake", vm.TradeContext.DetailRow!.MistakesText);
            vm.TradeContext.CloseTradeCommand.Execute(null);
            Assert.Same(row, Assert.Single(vm.TradeContext.Rows));
            await vm.History!.ActivityCommand.ExecuteAsync(null);
            Assert.Equal(TradingDate.AddDays(1), Assert.Single(vm.History.MissingDays).Date);
            Assert.Equal(TradingDate.AddDays(1).ToDateTime(TimeOnly.MinValue), vm.SelectedDate);
            Assert.Equal("Unsaved notes", vm.Text);
            Assert.True(vm.IsDirty && vm.IsEditorOpen);
            Assert.Equivalent(before, await ReadAllAsync(db), strict: true);
        }
        finally { vm.Deactivate(); }
    }

    [Theory]
    [InlineData(2026, 3, 8, 23)]
    [InlineData(2026, 11, 1, 25)]
    public async Task ContextUsesExplicitNewYorkDstDayAndAccountAndExcludesOpenOrPartialTrades(int year, int month, int day, int hours)
    {
        await using JournalTestDatabase database = await JournalTestDatabase.CreateAsync();
        var (account, instrument) = await SeedReferencesAsync(database);
        var (other, _) = await SeedReferencesAsync(database, "Other", "OTHER");
        DateOnly date = new(year, month, day);
        var query = new TradingCalendarDayQuery(date, account.Id);
        Assert.Equal(hours, (query.ClosedBeforeUtc - query.ClosedFromUtc).TotalHours);
        Trade before = ClosedTrade(account.Id, instrument.Id, query.ClosedFromUtc.AddTicks(-1), 100m);
        Trade first = ClosedTrade(account.Id, instrument.Id, query.ClosedFromUtc, 2m);
        Trade last = ClosedTrade(account.Id, instrument.Id, query.ClosedBeforeUtc.AddTicks(-1), 3m);
        Trade after = ClosedTrade(account.Id, instrument.Id, query.ClosedBeforeUtc, 100m);
        Trade otherAccount = ClosedTrade(other.Id, instrument.Id, query.ClosedFromUtc.AddHours(2), 5m);
        Guid openId = Guid.NewGuid(), partialId = Guid.NewGuid();
        Trade open = Trade.Rehydrate(openId, account.Id, instrument.Id, new(1m, "USD"), null,
            [new TradeExecution(openId, 1, query.ClosedFromUtc.AddHours(1), ExecutionSide.Buy, 1m, 100m, 0m, 0m, null, null, null)], AuditTime, AuditTime);
        Trade partial = Trade.Rehydrate(partialId, account.Id, instrument.Id, new(1m, "USD"), null,
            [new TradeExecution(partialId, 1, query.ClosedFromUtc.AddHours(1), ExecutionSide.Buy, 2m, 100m, 0m, 0m, null, null, null),
             new TradeExecution(partialId, 2, query.ClosedFromUtc.AddHours(2), ExecutionSide.Sell, 1m, 110m, 0m, 0m, null, null, null)], AuditTime, AuditTime);
        await AddTradesAsync(database, before, first, last, after, otherAccount, open, partial);
        ReadSnapshot snapshot = await ReadAllAsync(database);
        JournalTradeContextViewModel tradeContext = database.CreateTradeContext();

        await tradeContext.ActivateAsync(date, account.Id);

        Assert.Null(tradeContext.ErrorMessage);
        Assert.Equal(new[] { last.Id, first.Id }, tradeContext.Rows.Select(row => row.Trade.Id));
        Assert.Equal(2, tradeContext.ClosedTradeCount);
        Assert.Equal(query.ClosedFromUtc, tradeContext.Rows[1].Trade.ClosedAtUtc);
        Assert.Equal(query.ClosedBeforeUtc.AddTicks(-1), tradeContext.Rows[0].Trade.ClosedAtUtc);
        Assert.Equal(5m, Assert.Single(tradeContext.Summaries).Amount);
        await tradeContext.SetScopeAsync(date, null);
        Assert.Equal(3, tradeContext.ClosedTradeCount);
        Assert.Equal(10m, Assert.Single(tradeContext.Summaries).Amount);
        await tradeContext.SetScopeAsync(date.AddDays(3), null);
        Assert.Null(tradeContext.ErrorMessage);
        Assert.True(tradeContext.IsEmpty);
        Assert.Equal(0, tradeContext.ClosedTradeCount);
        Assert.Empty(tradeContext.Rows);
        Assert.Empty(tradeContext.Summaries);
        Assert.Equivalent(snapshot, await ReadAllAsync(database), strict: true);
        Assert.Empty(snapshot.Journals.Entries);
    }

    [Fact]
    public async Task MissingHistoricalReferencesRemainVisibleInAllAccountsWithoutRetargetingUnavailableSelection()
    {
        await using JournalTestDatabase database = await JournalTestDatabase.CreateAsync();
        var (account, instrument) = await SeedReferencesAsync(database, inactive: true);
        Trade trade = ClosedTrade(account.Id, instrument.Id, ClosingTime, 7m);
        await AddTradesAsync(database, trade);
        var (setupId, mistakeId) = await AssignHistoricalClassificationsAsync(database, trade.Id);
        JournalTradeContextViewModel tradeContext = database.CreateTradeContext();
        await tradeContext.ActivateAsync(TradingDate, null);
        Assert.Empty(tradeContext.Rows);
        await tradeContext.SetScopeAsync(TradingDate, account.Id);
        Assert.Equal("Journal account (inactive)", Assert.Single(tradeContext.Rows).AccountText);
        Assert.Equal("JCTX (inactive)", tradeContext.Rows[0].InstrumentText);
        await tradeContext.SetScopeAsync(TradingDate, null);

        // Simulate damaged historical references only inside this isolated synthetic database.
        await using (JournalDbContext context = await database.ContextFactory.CreateDbContextAsync())
        {
            await context.Database.OpenConnectionAsync();
            await context.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF");
            await context.TradingAccounts.Where(row => row.Id == account.Id).ExecuteDeleteAsync();
            await context.Instruments.Where(row => row.Id == instrument.Id).ExecuteDeleteAsync();
            await context.TradingSetups.Where(row => row.Id == setupId).ExecuteDeleteAsync();
            await context.TradingMistakes.Where(row => row.Id == mistakeId).ExecuteDeleteAsync();
            await context.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = ON");
        }
        ReadSnapshot before = await ReadAllAsync(database);

        tradeContext.OnDataCommitted();
        await tradeContext.LoadTask;

        Assert.Null(tradeContext.ErrorMessage);
        var row = Assert.Single(tradeContext.Rows);
        Assert.Equal(trade.Id, row.Trade.Id);
        Assert.Equal("Unavailable Account", row.AccountText);
        Assert.Equal("Unavailable Instrument", row.InstrumentText);
        Assert.Equal("Unavailable Setup", row.SetupText);
        Assert.Equal("Unavailable Mistake", row.MistakesText);
        Assert.Equal(7m, row.Amount);
        Assert.Equal(7m, Assert.Single(tradeContext.Summaries).Amount);
        await tradeContext.SetScopeAsync(TradingDate, account.Id);
        Assert.NotNull(tradeContext.ErrorMessage);
        Assert.Empty(tradeContext.Rows);
        Assert.Empty(tradeContext.Summaries);
        Assert.Equivalent(before, await ReadAllAsync(database), strict: true);
        Assert.Empty(before.Journals.Entries);
    }

    private static async Task<(TradingAccount Account, Instrument Instrument)> SeedReferencesAsync(
        JournalTestDatabase database, string accountName = "Journal account", string symbol = "JCTX", bool inactive = false)
    {
        var account = new TradingAccount(accountName, TradingAccountType.Personal, null, null, "USD", 0m, AuditTime);
        var instrument = new Instrument(symbol, "Journal context synthetic instrument", AssetClass.Futures, "CME", "USD", 1m, 1m, AuditTime);
        if (inactive)
        {
            account.Deactivate(AuditTime.AddDays(1));
            instrument.Deactivate(AuditTime.AddDays(1));
        }
        await database.Provider.GetRequiredService<ITradingAccountStore>().AddAsync(account);
        await database.Provider.GetRequiredService<IInstrumentStore>().AddAsync(instrument);
        return (account, instrument);
    }

    private static Trade ClosedTrade(Guid accountId, Guid instrumentId, DateTimeOffset close, decimal gross,
        decimal? costs = 0m, string currency = "USD")
    {
        Guid id = Guid.NewGuid();
        return Trade.Rehydrate(id, accountId, instrumentId, new(1m, currency), null,
            [new TradeExecution(id, 1, close.AddMinutes(-1), ExecutionSide.Buy, 1m, 1000m, 0m, 0m, null, null, null),
             new TradeExecution(id, 2, close, ExecutionSide.Sell, 1m, 1000m + gross, costs, 0m, null, null, null)], AuditTime, AuditTime);
    }

    private static async Task AddTradesAsync(JournalTestDatabase database, params Trade[] trades)
    {
        var store = database.Provider.GetRequiredService<ITradeStore>();
        foreach (Trade trade in trades) await store.AddAsync(trade);
    }

    private static async Task<(Guid SetupId, Guid MistakeId)> AssignHistoricalClassificationsAsync(JournalTestDatabase database, Guid tradeId)
    {
        Guid setupId = Guid.NewGuid(), mistakeId = Guid.NewGuid();
        await using JournalDbContext context = await database.ContextFactory.CreateDbContextAsync();
        context.TradingSetups.Add(new TradingSetupRecord
        {
            Id = setupId, Name = "Historical setup", IsActive = false, CreatedAtUtc = AuditTime, UpdatedAtUtc = AuditTime,
        });
        context.TradingMistakes.Add(new TradingMistakeRecord
        {
            Id = mistakeId, Name = "Historical mistake", IsActive = false, CreatedAtUtc = AuditTime, UpdatedAtUtc = AuditTime,
        });
        (await context.Trades.SingleAsync(trade => trade.Id == tradeId)).TradingSetupId = setupId;
        context.TradeMistakes.Add(new TradeMistakeRecord
        {
            Id = Guid.NewGuid(), TradeId = tradeId, TradingMistakeId = mistakeId, CreatedAtUtc = AuditTime, UpdatedAtUtc = AuditTime,
        });
        await context.SaveChangesAsync();
        return (setupId, mistakeId);
    }

    private static async Task<JournalSnapshot> ReadJournalsAsync(JournalTestDatabase database)
    {
        await using JournalDbContext context = await database.ContextFactory.CreateDbContextAsync();
        return new(await context.DailyJournals.AsNoTracking().OrderBy(row => row.Id).ToArrayAsync());
    }

    private static async Task<ReadSnapshot> ReadAllAsync(JournalTestDatabase database)
    {
        JournalSqliteTests.TradeDataSnapshot trades = await database.ReadTradeDataAsync();
        JournalSnapshot journals = await ReadJournalsAsync(database);
        await using JournalDbContext context = await database.ContextFactory.CreateDbContextAsync();
        return new(trades, journals,
            await context.TradingAccounts.AsNoTracking().OrderBy(row => row.Id).ToArrayAsync(),
            await context.Instruments.AsNoTracking().OrderBy(row => row.Id).ToArrayAsync(),
            await context.TradingSetups.AsNoTracking().OrderBy(row => row.Id).ToArrayAsync(),
            await context.TradingMistakes.AsNoTracking().OrderBy(row => row.Id).ToArrayAsync(),
            await context.TradeMistakes.AsNoTracking().OrderBy(row => row.Id).ToArrayAsync());
    }

    private sealed record JournalSnapshot(DailyJournalRecord[] Entries);
    private sealed record ReadSnapshot(JournalSqliteTests.TradeDataSnapshot Trades, JournalSnapshot Journals,
        TradingAccountRecord[] Accounts, InstrumentRecord[] Instruments, TradingSetupRecord[] Setups,
        TradingMistakeRecord[] Mistakes, TradeMistakeRecord[] Assignments);
    private sealed class ReadOnlyContextFactory(DbContextOptions<JournalDbContext> options) : IDbContextFactory<JournalDbContext>
    {
        public JournalDbContext CreateDbContext() => new(options);
    }
}
