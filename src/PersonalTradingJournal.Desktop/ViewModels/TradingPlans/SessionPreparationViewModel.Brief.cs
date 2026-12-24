using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Instruments;
using PersonalTradingJournal.Domain.Trades;
using PersonalTradingJournal.Domain.TradingPlans;

namespace PersonalTradingJournal.Desktop.ViewModels.TradingPlans;

public sealed partial class SessionPreparationViewModel
{
    private bool _showReadyDetails;
    public bool ShowReadyDetails
    {
        get => _showReadyDetails;
        set { if (SetProperty(ref _showReadyDetails, value)) OnPropertyChanged(nameof(ShowPlanDetails)); }
    }
    public bool ShowPlanDetails => !IsReadOnly || ShowReadyDetails;
    private bool _confirmStandAside;
    public bool ConfirmStandAside
    {
        get => _confirmStandAside;
        private set { if (!SetProperty(ref _confirmStandAside, value)) return; OnPropertyChanged(nameof(ShowIntentChoice)); ConfirmSwitchCommand.NotifyCanExecuteChanged(); }
    }
    public bool ShowIntentChoice => !IsReadOnly && !ConfirmStandAside;
    public bool IsTrading => !IsStandAside;
    public bool ShowSavedMarketContext => IsStandAside && SelectedInstrument is { } instrument &&
        (instrument.Bias.HasValue || !string.IsNullOrWhiteSpace(instrument.Thesis.Text) || instrument.Thesis.IsInvalid);
    public bool ShowQuickDirection => IsTrading && HasNoScenarios && IsEditingDraft;
    public bool ShowAdditionalScenario => IsTrading && !HasNoScenarios && IsEditingDraft;
    public bool ShowIntentConflict => IsStandAside && !HasNoScenarios;
    public bool ShowFirstInstrument => HasNoContext && IsEditingDraft;
    public bool ShowInstrumentActions => HasSelectedContext && IsEditingDraft;
    public string RemoveInstrumentLabel => AvailableInstruments.FirstOrDefault(i => i.Id == SelectedInstrument?.InstrumentId) is { } instrument
        ? $"Remove {instrument.Symbol}" : "Remove selected";

    // A saved Draft is still eligible for Mark as Ready. Only authoring is locked.
    public bool IsDraftLocked { get; private set; }
    public bool FieldsReadOnly => IsReadOnly || IsDraftLocked;
    public bool IsEditingDraft => !FieldsReadOnly;
    internal void SetDraftLocked(bool locked)
    {
        if (IsReadOnly || IsDraftLocked == locked || (locked && IsDirty)) return;
        IsDraftLocked = locked;
        OnPropertyChanged(nameof(IsDraftLocked));
        OnPropertyChanged(nameof(IsEditingDraft));
        OnPropertyChanged(nameof(FieldsReadOnly));
        NotifyAccess();
    }

    public IRelayCommand TradeCommand { get; private set; } = null!;
    public IRelayCommand StandAsideCommand { get; private set; } = null!;
    public IRelayCommand ConfirmSwitchCommand { get; private set; } = null!;
    public IRelayCommand CancelSwitchCommand { get; private set; } = null!;
    public IRelayCommand AddLongCommand { get; private set; } = null!;
    public IRelayCommand AddShortCommand { get; private set; } = null!;

    private void InitializeBrief()
    {
        TradeCommand = new RelayCommand(() => IsStandAside = false, () => CanEdit);
        StandAsideCommand = new RelayCommand(() =>
        {
            if (HasNoScenarios) IsStandAside = true;
            else ConfirmStandAside = true;
        }, () => CanEdit);
        CancelSwitchCommand = new RelayCommand(() => ConfirmStandAside = false);
        ConfirmSwitchCommand = new RelayCommand(() =>
        {
            if (!ConfirmStandAside || !CanEdit) return;
            _scenarios.Clear();
            ConfirmStandAside = false;
            IsStandAside = true;
            ScenarioListChanged();
        }, () => CanEdit && ConfirmStandAside);
        AddLongCommand = new RelayCommand(() => AddScenario(TradeDirection.Long), CanChooseDirection);
        AddShortCommand = new RelayCommand(() => AddScenario(TradeDirection.Short), CanChooseDirection);
    }

    private bool CanChooseDirection() => CanEdit && ShowQuickDirection && HasSelectedContext;

    private void NotifyBrief()
    {
        foreach (var command in new[] { TradeCommand, StandAsideCommand, ConfirmSwitchCommand, AddLongCommand, AddShortCommand })
            command.NotifyCanExecuteChanged();
        foreach (var name in new[] { nameof(IsTrading), nameof(ShowSavedMarketContext), nameof(ShowQuickDirection),
            nameof(ShowAdditionalScenario), nameof(ShowIntentConflict), nameof(ShowFirstInstrument),
            nameof(ShowInstrumentActions), nameof(RemoveInstrumentLabel), nameof(ExtrasLabel), nameof(ScenarioTitle), nameof(ConditionsLabel) })
            OnPropertyChanged(name);
        foreach (var row in _scenarios) row.NotifyInstrument();
    }

    // Only the first instrument can be chosen directly. Switching an existing context
    // must not retarget its levels, scenarios or images.
    public InstrumentListItem? FirstInstrument
    {
        get => null;
        set
        {
            if (value is null || !CanEdit || !HasNoContext) return;
            InstrumentToAdd = value;
            AddInstrument();
            InstrumentToAdd = null;
            OnPropertyChanged();
        }
    }

    public string ConditionsLabel => IsStandAside ? "Reason for standing aside" :
        string.IsNullOrWhiteSpace(StandAside.Text) ? "No-trade conditions · optional" : "No-trade conditions · added";
    public string ScenarioTitle => IsStandAside ? "Stand aside" : "Scenario direction";
    public string ExtrasLabel
    {
        get
        {
            int levels = SelectedInstrument?.Levels.Count(l => !string.IsNullOrWhiteSpace(l.Text)) ?? 0;
            return "Key levels, news & screenshots" +
                (levels == 0 ? "" : $" · {levels} {(levels == 1 ? "level" : "levels")}") +
                (string.IsNullOrWhiteSpace(News.Text) ? "" : " · News added") +
                (VisibleScreenshots.Count == 0 ? "" : $" · {VisibleScreenshots.Count} {(VisibleScreenshots.Count == 1 ? "image" : "images")}");
        }
    }
    public sealed record LimitDisplay(string Label, string Value);
    public IReadOnlyList<LimitDisplay> LimitValues
    {
        get
        {
            var values = new List<LimitDisplay>();
            string? currency = HasCurrencyError ? null : !string.IsNullOrWhiteSpace(PlanCurrency)
                ? PlanCurrency : CurrencyVerified ? _currency : null;
            void Append(string label, PreparationField limit, string? unit = null)
            {
                if (string.IsNullOrWhiteSpace(limit.Text)) return;
                values.Add(new(label, limit.IsInvalid ? "Check value" : $"{limit.Text} {unit}".Trim()));
            }
            Append("Risk / Trade", RiskPerTrade, currency);
            Append("Daily loss limit", DailyLossLimit, currency);
            Append("Max trades", MaximumTrades);
            Append("Stop after losses", ConsecutiveLosses);
            return values;
        }
    }

    public string ReadySummary
    {
        get
        {
            if (!IsReadOnly) return "";
            var lines = new List<string> { $"{Session?.ToString().Replace("NewYork", "New York")} · {(IsStandAside ? "Stand aside" : "Opportunities")}" };
            foreach (var i in Contexts)
            {
                lines.Add(i.Label + (IsTrading && i.Bias is { } bias ? $" · {bias} bias" : ""));
                if (IsTrading && !string.IsNullOrWhiteSpace(i.Thesis.Text)) lines.Add(i.Thesis.Text);
                foreach (var scenario in Scenarios.Where(s => s.InstrumentId == i.InstrumentId))
                    lines.Add($"{scenario.Role} · {scenario.Direction}  {scenario.Name.Text}".TrimEnd());
            }
            if (!string.IsNullOrWhiteSpace(StandAside.Text))
                lines.Add((IsStandAside ? "Reason · " : "No-trade conditions · ") + StandAside.Text);
            if (!string.IsNullOrWhiteSpace(News.Text)) lines.Add("News · " + News.Text);
            return string.Join(Environment.NewLine, lines);
        }
    }
}
