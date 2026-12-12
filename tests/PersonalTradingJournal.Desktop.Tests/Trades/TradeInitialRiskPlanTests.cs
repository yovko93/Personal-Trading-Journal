using PersonalTradingJournal.Application.TradingPlans;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Domain.TradingPlans;

namespace PersonalTradingJournal.Desktop.Tests.Trades;

public sealed partial class TradesViewModelTests
{
    [Theory]
    [InlineData(-5, -1, "100")]
    [InlineData(0, -1, "100")]
    [InlineData(1, 0, "80")]
    [InlineData(1, 1, null)]
    public async Task InitialRiskUsesPreparationReadyAtTradeEntry(int accountMinutes, int sharedMinutes, string? expected)
    {
        var row = CreateTradeListItem();
        var reader = new FakeTradeDetailReader();
        reader.EnqueueResult(CreateTradeDetail(row) with { IsImported = true, InitialRisk = 50m });
        var store = new RiskPlanStore();
        var date = ReviewPlanEvidence.EntryDate(row.OpenedAtUtc);
        var accountKey = new TradingPlanKey(row.TradingAccountId, date);
        store.AddReady(accountKey, row.OpenedAtUtc.AddMinutes(accountMinutes), 100m);
        // Force the eligible revision onto the second page of history.
        for (int minute = 2; minute <= 23; minute++)
            store.AddReady(accountKey, row.OpenedAtUtc.AddMinutes(minute), 300m);

        store.AddReady(TradingPlanKey.AllAccounts(date), row.OpenedAtUtc.AddMinutes(sharedMinutes), 80m);
        var vm = CreateViewModel(tradeDetailReader: reader, initialRiskStore: new RecordingRiskStore(), riskTradingPlanStore: store);
        await vm.ShowTradeDetailCommand.ExecuteAsync(row);
        vm.OpenInitialRiskEditorCommand.Execute(null);
        await vm.ApplyTradingPlanRiskCommand.ExecuteAsync(null);

        Assert.Equal(expected ?? "50", vm.InitialRiskText);
        if (expected is null) Assert.Contains("at or before entry", vm.InitialRiskError);
        else Assert.Null(vm.InitialRiskError);
    }

    [Fact]
    public async Task PendingPlanLimitDoesNotOverwriteManualRiskAfterEntryTimeChangesOnSameDate()
    {
        var references = CreateReferenceData();
        var account = Assert.Single(references.Accounts);
        var store = new RiskPlanStore();
        var readyAt = new DateTimeOffset(2026, 9, 10, 13, 25, 0, TimeSpan.Zero);
        store.AddReady(new(account.Id, ReviewPlanEvidence.EntryDate(readyAt)), readyAt, 100m);
        var vm = CreateViewModel(riskTradingPlanStore: store);
        vm.ShowManualEntryCommand.Execute(null);
        vm.SelectedAccount = account;
        vm.SelectedInstrument = Assert.Single(references.Instruments);
        vm.EntryExecutedAtNewYorkText = "2026-09-10 09:30:00";
        vm.InitialRiskText = "50";

        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        store.WaitForRead = release.Task;
        var lookup = vm.ApplyTradingPlanRiskCommand.ExecuteAsync(null);
        Assert.False(lookup.IsCompleted);
        vm.EntryExecutedAtNewYorkText = "2026-09-10 09:20:00";
        release.SetResult();
        await lookup;

        Assert.Equal("50", vm.InitialRiskText);
        Assert.Null(vm.InitialRiskError);
    }

    private sealed class RiskPlanStore : ITradingPlanStore
    {
        private readonly Dictionary<TradingPlanKey, TradingPlan> _plans = [];
        private readonly List<TradingPlanReadyRevision> _history = [];
        private readonly Domain.Instruments.Instrument _instrument = CreateInstrument(Guid.NewGuid());
        public Task WaitForRead { get; set; } = Task.CompletedTask;

        public void AddReady(TradingPlanKey key, DateTimeOffset at, decimal risk)
        {
            // Legacy exact-account revisions may carry their currency only in the frozen account snapshot.
            var content = new TradingPlanContent(TradingPlanSession.NewYork, "Wait for the open", TradingPlanIntent.StandAside,
                instruments: [new(_instrument.Id)], standAside: "Wait until the open", riskLimits: new(risk),
                planCurrency: key.AccountId.HasValue ? null : "USD");
            if (!_plans.TryGetValue(key, out var plan))
            {
                plan = new(key, content, at.AddHours(-1));
                _plans.Add(key, plan);
            }
            else
            {
                plan.StartDraft(plan.Version, plan.LatestReadyRevision!, at);
                plan.EditDraft(plan.Version, content, at);
            }
            var account = key.AccountId is { } id ? CreateTradingAccount(id) : null;
            var references = TradingPlanReferenceSnapshot.Capture(key, content, account, [_instrument], [], [], at);
            _history.Add(plan.MarkReady(plan.Version, references, at));
        }

        public async Task<TradingPlan?> LoadAsync(TradingPlanKey key, CancellationToken cancellationToken = default)
        {
            await WaitForRead.WaitAsync(cancellationToken);
            return _plans.GetValueOrDefault(key);
        }

        public Task<IReadOnlyList<TradingPlanReadyRevision>> ReadyHistoryAsync(Guid planId, int? beforeRevision = null,
            int limit = 20, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<TradingPlanReadyRevision>>(_history
                .Where(r => r.Id.PlanId == planId && (!beforeRevision.HasValue || r.Id.Revision < beforeRevision.Value))
                .OrderByDescending(r => r.Id.Revision).Take(limit).ToArray());

        public Task<TradingPlanReadyRevision?> LoadReadyAsync(TradingPlanRevisionId id, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<TradingPlanLoadedState>> HistoryAsync(TradingPlanHistoryQuery query, DateOnly? beforeDate = null,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<TradingPlanHistoryAccount>> HistoryAccountsAsync(DateOnly firstDate, DateOnly lastDate,
            int offset = 0, int limit = 21, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<TradingPlanWriteResult> WriteAsync(TradingPlanWriteCommand command, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
