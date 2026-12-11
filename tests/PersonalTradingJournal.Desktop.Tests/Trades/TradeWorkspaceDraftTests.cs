using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Trades;
using PersonalTradingJournal.Domain.Screenshots;
using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Desktop.Tests.Trades;

public sealed partial class TradesViewModelTests
{
    [Fact]
    public async Task FailedCreationKeepsDescriptionAndStagedScreenshotAndCancelDiscardsBoth()
    {
        var fixture = CreateSaveFixture();
        var vm = fixture.ViewModel;
        vm.TradeDescriptionText = "Trade description, not screenshot metadata";
        var draft = new ManualTradeScreenshot(TradeScreenshotType.Entry, "5m", "synthetic.png", [1, 2, 3]);
        vm.StagedScreenshots.Add(new(draft, null));
        Assert.True(vm.TryBuildManualTradeCommand(out var command));
        Assert.Equal(vm.TradeDescriptionText, command!.Description);
        Assert.Same(draft, Assert.Single(command.Screenshots!));
        // The fixture deliberately has no atomic screenshot store: no fallback partial write is allowed.
        await vm.SaveManualTradeCommand.ExecuteAsync(null);
        Assert.NotNull(vm.SaveErrorMessage); Assert.True(vm.IsManualEntryVisible);
        Assert.Single(vm.StagedScreenshots); Assert.Equal(0, fixture.TradeStore.AddCallCount);
        Assert.Equal("Trade description, not screenshot metadata", vm.TradeDescriptionText);
        vm.CancelManualEntryCommand.Execute(null);
        Assert.Empty(vm.StagedScreenshots); Assert.Equal(string.Empty, vm.TradeDescriptionText);
        Assert.False(vm.IsAddScreenshotVisible);
    }

    [Fact]
    public async Task UnfinishedScreenshotFormCannotBeSilentlyDroppedByTradeSave()
    {
        var fixture = CreateSaveFixture(); var vm = fixture.ViewModel;
        vm.ShowAddScreenshotCommand.Execute(null);
        Assert.True(vm.IsAddScreenshotVisible);
        await vm.SaveManualTradeCommand.ExecuteAsync(null);
        Assert.Equal("Save or cancel the screenshot form before saving the Trade.", vm.SaveErrorMessage);
        Assert.Equal(0, fixture.TradeStore.AddCallCount);
    }

    [Theory]
    [InlineData(TradeDirection.Long, "23900.25", "24000.25")]
    [InlineData(TradeDirection.Short, "24000.25", "23900.25")]
    public async Task ManualCreationCanCalculateInitialRiskFromTheStop(TradeDirection direction, string stop, string wrongStop)
    {
        var fixture = CreateSaveFixture(direction: direction, selectorPointValue: 2m);
        var vm = fixture.ViewModel;
        Assert.True(vm.TryBuildManualTradeCommand(out var draft));
        Assert.Null(draft!.InitialRisk);
        vm.InitialRiskText = "0";
        Assert.False(vm.TryBuildManualTradeCommand(out _));

        vm.InitialStopPriceText = wrongStop;
        vm.CalculateInitialRiskCommand.Execute(null);
        Assert.NotNull(vm.InitialRiskError);

        vm.InitialStopPriceText = stop;
        vm.CalculateInitialRiskCommand.Execute(null);
        Assert.Null(vm.InitialRiskError);
        await vm.SaveManualTradeCommand.ExecuteAsync(null);
        Assert.Equal(200m, fixture.TradeStore.AddedTrade!.InitialRisk);
    }

    [Fact]
    public async Task ImportedTradeInitialRiskCanBeEditedAndClearedFromDetails()
    {
        var row = CreateTradeListItem();
        var detail = CreateTradeDetail(row) with { IsImported = true, InitialRisk = 25m };
        var reader = new FakeTradeDetailReader();
        reader.EnqueueResult(detail);
        var store = new RecordingRiskStore();
        var vm = CreateViewModel(tradeDetailReader: reader, initialRiskStore: store);
        await vm.ShowTradeDetailCommand.ExecuteAsync(row);

        vm.OpenInitialRiskEditorCommand.Execute(null);
        Assert.True(vm.IsInitialRiskEditorOpen);
        Assert.Equal("25", vm.InitialRiskText);
        Assert.False(vm.CloseTradeDetailCommand.CanExecute(null));
        vm.InitialRiskText = "-1";
        await vm.SaveInitialRiskCommand.ExecuteAsync(null);
        Assert.NotNull(vm.InitialRiskError);
        Assert.Empty(store.Writes);

        vm.InitialRiskText = "40";
        await vm.SaveInitialRiskCommand.ExecuteAsync(null);
        Assert.Equal((detail.Id, detail.Currency, (decimal?)40m), Assert.Single(store.Writes));
        Assert.Equal(40m, vm.SelectedTradeDetail!.InitialRisk);
        Assert.False(vm.IsInitialRiskEditorOpen);

        vm.OpenInitialRiskEditorCommand.Execute(null);
        vm.InitialRiskText = " ";
        await vm.SaveInitialRiskCommand.ExecuteAsync(null);
        Assert.Equal((detail.Id, detail.Currency, (decimal?)null), store.Writes[1]);
        Assert.Null(vm.SelectedTradeDetail.InitialRisk);
    }

    private sealed class RecordingRiskStore : ITradeInitialRiskStore
    {
        public List<(Guid Id, string Currency, decimal? Amount)> Writes { get; } = [];

        public Task SaveInitialRiskAsync(Guid tradeId, string currency, decimal? amount, CancellationToken cancellationToken = default)
        {
            Writes.Add((tradeId, currency, amount));
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task ManualCreationSavesDescriptionWithoutChangingExecutionFacts()
    {
        var fixture = CreateSaveFixture(); var vm = fixture.ViewModel;
        vm.TradeDescriptionText = "Optional description 🙂";
        await vm.SaveManualTradeCommand.ExecuteAsync(null);
        Assert.Equal("Optional description 🙂", fixture.TradeStore.AddedTrade!.Description);
        Assert.Equal(23950.25m, fixture.TradeStore.AddedTrade.Executions[0].Price);
        Assert.Equal(1.5m, fixture.TradeStore.AddedTrade.Executions[0].Commission);
    }
}
