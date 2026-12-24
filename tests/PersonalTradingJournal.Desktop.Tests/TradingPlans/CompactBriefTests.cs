using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.TradingPlans;
using PersonalTradingJournal.Desktop.ViewModels.TradingPlans;
using PersonalTradingJournal.Domain.Trades;
using PersonalTradingJournal.Domain.TradingPlans;
using Fixture = PersonalTradingJournal.Desktop.Tests.TradingPlans.TradingPlanWorkspaceTests.Fixture;

namespace PersonalTradingJournal.Desktop.Tests.TradingPlans;

public sealed class CompactBriefTests
{
    [Fact]
    public async Task ScenarioSelectionPreservesSeparateDetailsAndDoesNotWriteWhenBrowsing()
    {
        await using var f = await Fixture.CreateAsync(true);
        var vm = f.Vm;
        var draft = vm.Editor!;
        var primary = Assert.Single(draft.Scenarios);
        primary.Condition.Text = "First condition";
        draft.AddScenarioCommand.Execute(null);
        var second = draft.Scenarios[1];
        Assert.Same(second, draft.SelectedScenario);
        second.Condition.Text = "Second condition";
        second.ShortCommand.Execute(null);
        draft.AddScenarioCommand.Execute(null);
        var third = draft.Scenarios[2];
        third.Condition.Text = "Third condition";
        third.LongCommand.Execute(null);
        second.RemoveCommand.Execute(null);
        Assert.Same(third, draft.SelectedScenario);
        Assert.StartsWith("2/2 · ", third.SelectorLabel);
        Assert.True(await vm.SaveAsync());
        int writes = f.Store.Writes;
        await vm.ReloadAsync();
        var saved = vm.Editor!;
        Assert.True(saved.IsDraftLocked);
        Assert.Equal("First condition", saved.SelectedScenario!.Condition.Text);
        saved.SelectedScenario = saved.Scenarios[1];
        Assert.Equal(third.Id, saved.SelectedScenario!.Id);
        Assert.Equal("Third condition", saved.SelectedScenario.Condition.Text);
        saved.SelectedScenario.Condition.Text = "Blocked";
        Assert.Equal("Third condition", saved.SelectedScenario.Condition.Text);
        Assert.False(saved.IsDirty);
        Assert.Equal(writes, f.Store.Writes);
        vm.EditDraftCommand.Execute(null);
        saved.SelectedScenario.RemoveCommand.Execute(null);
        Assert.Equal(primary.Id, saved.SelectedScenario!.Id);
        Assert.False(saved.HasMultipleScenarios);
    }

    [Fact]
    public async Task SavedDraftRequiresEditAcrossReloadAndKeepsReadyAvailable()
    {
        await using var f = await Fixture.CreateAsync(true);
        var vm = f.Vm;
        var draft = vm.Editor!;
        draft.Focus.Text = "First";
        Assert.True(await vm.SaveAsync());
        var token = draft.Token;
        Assert.True(draft.IsDraftLocked);
        Assert.False(draft.CanEdit);
        Assert.False(vm.SaveCommand.CanExecute(null));
        Assert.True(vm.EditDraftCommand.CanExecute(null));
        Assert.True(vm.MarkReadyCommand.CanExecute(null));
        Assert.True(draft.Focus.IsReadOnly);
        Assert.False(draft.RefreshReferencesCommand.CanExecute(null));
        Assert.False(draft.RemoveInstrumentCommand.CanExecute(null));
        Assert.False(draft.Scenarios[0].RemoveCommand.CanExecute(null));
        Assert.True(vm.Principles.BeginAddCommand.CanExecute(null));
        draft.Focus.Text = "Ignored";
        draft.MaximumTrades.Text = "123";
        vm.PlanCurrency = "invalid";
        Assert.False(draft.IsDirty);
        Assert.Equal("First", draft.Focus.Text);
        Assert.False(await vm.SaveAsync());
        Assert.Equal(1, f.Store.Writes);

        await vm.ReloadAsync();
        Assert.True(vm.Editor!.IsDraftLocked);
        Assert.Equal(token, vm.Editor.Token);
        vm.EditDraftCommand.Execute(null);
        Assert.True(vm.Editor.CanEdit);
        Assert.True(vm.SaveCommand.CanExecute(null));
        Assert.False(vm.EditDraftCommand.CanExecute(null));
        Assert.Equal(1, f.Store.Writes);
        vm.Editor.Focus.Text = "Second";
        f.Store.Status = TradingPlanWriteStatus.StorageFailure;
        Assert.False(await vm.SaveAsync());
        Assert.True(vm.Editor.CanEdit);
        f.Store.Status = null;
        Assert.True(await vm.SaveAsync());
        Assert.True(vm.Editor.IsDraftLocked);
        await vm.MarkReadyAsync();
        Assert.True(vm.Editor.IsReadOnly);
        Assert.DoesNotContain("revision", vm.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Second", vm.Editor.CurrentPlan.LatestReadyRevision!.Content.Focus);
    }

    [Fact]
    public async Task EditAndCancelKeepPrincipleIdentityInputAndReadyStateSeparate()
    {
        await using var f = await Fixture.CreateAsync(true);
        var vm = f.Vm;
        await vm.MarkReadyAsync();
        var token = vm.Editor!.Token;
        var list = vm.Principles;
        foreach (var text in new[] { "one", "two", "three", "four" })
        {
            list.Input = text;
            await list.AddCommand.ExecuteAsync(null);
        }
        list.ShowAll = false;
        Assert.Equal(3, list.VisibleRows.Count);
        list.Input = "unsubmitted addition";
        var second = list.Rows[1];
        list.EditCommand.Execute(second);
        list.EditText = "discard";
        list.CancelEditCommand.Execute(null);
        Assert.Equal(second, list.Rows[1]);
        list.EditCommand.Execute(second);
        list.EditText = " ";
        await list.UpdateCommand.ExecuteAsync(null);
        Assert.True(list.HasError);
        list.EditText = "edited";
        await list.UpdateCommand.ExecuteAsync(null);
        Assert.False(list.IsEditing);
        Assert.Equal("unsubmitted addition", list.Input);
        Assert.Equal(second.Value with { Text = "edited" }, list.Rows[1].Value);
        Assert.Equal(token, vm.Editor.Token);
        Assert.True(vm.Editor.IsReadOnly);
        Assert.False(vm.Editor.IsDirty);
        using var other = f.NewWorkspace();
        await other.ActivateAsync();
        Assert.Null(other.Editor);
        Assert.Equal(list.Rows, other.Principles.Rows);
        Assert.Equal(3, other.Principles.VisibleRows.Count);
        other.Principles.ShowAll = true;
        Assert.Equal(4, other.Principles.VisibleRows.Count);
    }

    [Fact]
    public async Task LostUpdateOrDeletionRetainsTextAndNeverWritesToAnotherRow()
    {
        await using var f = await Fixture.CreateAsync();
        var list = f.Vm.Principles;
        list.Input = "one";
        await list.AddCommand.ExecuteAsync(null);
        var row = list.Rows.Single();
        var store = f.Db.Provider.GetRequiredService<IDailyTradingPrincipleStore>();
        list.EditCommand.Execute(row);
        list.EditText = "my text";
        await store.UpdateAsync(row.Value.Id, "other text", 1);
        await list.UpdateCommand.ExecuteAsync(null);
        Assert.Contains("other text", list.Notice.Text);
        Assert.Equal("my text", list.EditText);
        Assert.Equal("other text", list.Rows.Single().Text);
        await store.RemoveAsync(row.Value.Id, 2);
        await list.UpdateCommand.ExecuteAsync(null);
        Assert.Contains("removed", list.Notice.Text);
        Assert.Equal("my text", list.EditText);
        Assert.False(list.CanUpdate);
        Assert.True(list.VisibleRows.Single().Editing);
        list.CancelEditCommand.Execute(null);
        Assert.Empty(list.VisibleRows);
        Assert.Empty((await store.ReadAsync()).Entries);
        Assert.Equal(0, f.Store.Writes);
    }

    [Fact]
    public async Task FirstInstrumentDirectionAndCombinedReadyNeedNoIntermediateSave()
    {
        await using var f = await Fixture.CreateAsync();
        var vm = f.Vm;
        await vm.CreateDraftAsync();
        var editor = vm.Editor!;
        editor.Session = TradingPlanSession.London;
        editor.Focus.Text = "Focus";
        editor.FirstInstrument = editor.AvailableInstruments.Single();
        var instrument = editor.Contexts.Single();
        instrument.Bias = TradingPlanBias.Conditional;
        editor.AddShortCommand.Execute(null);
        Assert.False(editor.AddShortCommand.CanExecute(null));
        Assert.Equal(TradeDirection.Short, editor.Scenarios.Single().Direction);
        Assert.Equal(TradingPlanBias.Conditional, instrument.Bias);
        await vm.MarkReadyAsync();
        Assert.Equal(1, f.Store.Writes);
        Assert.Contains("market context", vm.Message);
        instrument.Thesis.Text = "Range";
        Assert.Equal("Save & Mark Ready", vm.ReadyAction);
        await vm.MarkReadyCommand.ExecuteAsync(null);
        Assert.Equal(3, f.Store.Writes);
        Assert.True(vm.Editor!.IsReadOnly);
        var saved = (await f.Store.Inner.LoadAsync(editor.Key))!.LatestReadyRevision!;
        Assert.Equal(2, saved.SourceDraftVersion);
        Assert.Equal(TradeDirection.Short, saved.Content.Scenarios.Single().Direction);
        Assert.Equal("Range", saved.Content.Instruments.Single().MarketThesis);
    }

    [Fact]
    public async Task CombinedReadyAcceptsEditedSharedCurrencyAndKeepsTheEnteredAmount()
    {
        await using var f = await Fixture.CreateAsync();
        var vm = f.Vm;
        Assert.True(vm.IsGlobalScope);
        vm.PlanCurrency = "USD";
        await vm.CreateDraftAsync();
        var editor = vm.Editor!;
        editor.Session = TradingPlanSession.London;
        editor.Focus.Text = "Focus";
        editor.FirstInstrument = editor.AvailableInstruments.Single();
        editor.StandAsideCommand.Execute(null);
        editor.StandAside.Text = "Holiday";
        editor.RiskPerTrade.Text = "100";
        vm.PlanCurrency = "eur";
        await vm.MarkReadyAsync();
        Assert.True(editor.HasCurrencyError);
        Assert.Equal(1, f.Store.Writes);
        vm.PlanCurrency = "EUR";
        await vm.MarkReadyAsync();
        Assert.True(vm.Editor!.IsReadOnly, vm.Message);
        var ready = (await f.Store.Inner.LoadAsync(editor.Key))!.LatestReadyRevision!;
        Assert.Equal("EUR", ready.References.Account.Currency);
        Assert.Equal("EUR", ready.Content.PlanCurrency);
        Assert.Equal(100m, ready.Content.RiskLimits.RiskPerTrade);
    }

    [Fact]
    public async Task CombinedReadyStillRejectsMonetaryLimitsInAnotherAccountCurrency()
    {
        await using var f = await Fixture.CreateAsync(true);
        var vm = f.Vm;
        Assert.False(vm.IsGlobalScope);
        vm.PlanCurrency = "EUR";
        vm.Editor!.DailyLossLimit.Text = "100";
        await vm.MarkReadyAsync();
        Assert.Equal(0, f.Store.Writes);
        Assert.Contains("differs from this Account", vm.Message);
        Assert.True(vm.Editor.IsDirty);
    }

    [Fact]
    public async Task ConfirmOnlyRemovesDraftScenariosAndCleanRetryDoesNotResave()
    {
        await using var f = await Fixture.CreateAsync(true);
        var vm = f.Vm;
        await vm.MarkReadyAsync();
        var previous = vm.Editor!.CurrentPlan.LatestReadyRevision!;
        await vm.StartDraftAsync();
        var draft = vm.Editor!;
        draft.StandAsideCommand.Execute(null);
        Assert.True(draft.ConfirmStandAside);
        draft.CancelSwitchCommand.Execute(null);
        Assert.Single(draft.Scenarios);
        Assert.False(draft.IsDirty);
        draft.StandAsideCommand.Execute(null);
        draft.ConfirmSwitchCommand.Execute(null);
        Assert.True(draft.IsStandAside);
        Assert.Empty(draft.Scenarios);
        Assert.True(draft.ShowSavedMarketContext);
        draft.SelectedInstrument!.Thesis.Text = "Keep for reference";
        draft.StandAside.Text = "Away";
        int writes = f.Store.Writes;
        f.Store.AfterWrite = result => { f.Store.Status = TradingPlanWriteStatus.Cancelled; return result; };
        await vm.MarkReadyAsync();
        Assert.Equal(writes + 2, f.Store.Writes);
        Assert.Same(draft, vm.Editor);
        Assert.False(draft.IsDirty);
        Assert.Contains("Draft saved", vm.Message);
        Assert.Equal(previous.Id, draft.CurrentPlan.LatestReadyRevision!.Id);
        Assert.Single(previous.Content.Scenarios);
        Assert.Equal("Mark as Ready", vm.ReadyAction);
        f.Store.AfterWrite = null; f.Store.Status = null;
        await vm.MarkReadyAsync();
        Assert.Equal(writes + 3, f.Store.Writes);
        Assert.True(vm.Editor!.IsReadOnly);
        Assert.Equal(2, vm.Editor.CurrentPlan.LatestReadyRevision!.Id.Revision);
        Assert.True(vm.Editor.IsStandAside);
        Assert.True(vm.Editor.ShowSavedMarketContext);
        Assert.Contains("Away", vm.Editor.ReadySummary);
        Assert.DoesNotContain("bias", vm.Editor.ReadySummary);
        Assert.DoesNotContain("Keep for reference", vm.Editor.ReadySummary);
        var saved = (await f.Store.Inner.LoadAsync(vm.Editor.Key))!.LatestReadyRevision!.Content.Instruments.Single();
        Assert.Equal(TradingPlanBias.Long, saved.Bias);
        Assert.Equal("Keep for reference", saved.MarketThesis);
    }

    [Fact]
    public async Task FailedSaveStopsBeforeReadyAndLeavesRawInput()
    {
        await using var f = await Fixture.CreateAsync(true);
        var draft = f.Vm.Editor!;
        draft.Focus.Text = "Keep this change";
        f.Store.Status = TradingPlanWriteStatus.StorageFailure;
        await f.Vm.MarkReadyAsync();
        Assert.Equal(1, f.Store.Writes);
        Assert.True(draft.IsDirty);
        Assert.Equal("Keep this change", draft.Focus.Text);
        Assert.Null((await f.Store.Inner.LoadAsync(draft.Key))!.LatestReadyRevision);
        f.Store.Status = null;
        await f.Vm.MarkReadyAsync();
        Assert.Equal(3, f.Store.Writes);
        Assert.True(f.Vm.Editor!.IsReadOnly);
        Assert.Equal("Keep this change", f.Vm.Editor.Focus.Text);
    }

    [Fact]
    public async Task BlankStartIgnoresEarlierPlanAndPreviewReadCreatesNothing()
    {
        await using var f = await Fixture.CreateAsync(true);
        var vm = f.Vm;
        await vm.NextDayCommand.ExecuteAsync(null);
        Assert.Equal(0, f.Store.Writes);
        Assert.Equal(DraftStartMode.PreviousSettings, vm.SelectedStart.Mode);
        Assert.Contains("NQ", vm.StartSummary);
        vm.SelectedStart = vm.StartOptions.Single(s => s.Mode == DraftStartMode.Blank);
        Assert.False(vm.UsesPrevious);
        await vm.CreateDraftAsync();
        Assert.Empty(vm.Editor!.Contexts);
        Assert.Null(vm.Editor.Session);
    }
}
