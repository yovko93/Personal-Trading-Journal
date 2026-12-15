using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Application.TradingPlans;
using PersonalTradingJournal.Domain.Trades;
using PersonalTradingJournal.Domain.TradingPlans;

namespace PersonalTradingJournal.Desktop.ViewModels.Trades;

public sealed partial class TradesViewModel
{
    private const string InitialRiskValidationMessage = "Enter a positive Initial Risk amount or leave it blank.";
    private readonly ITradeInitialRiskStore? _initialRiskStore;
    private readonly ITradingPlanStore? _riskTradingPlanStore;
    private string _initialRiskText = "";
    private string _initialStopPriceText = "";
    private string? _initialRiskError;
    private bool _isSavingInitialRisk;
    private int _initialRiskEditorVersion;

    public bool IsInitialRiskEditorOpen => _classificationEditor == ClassificationEditor.InitialRisk;
    public bool IsInitialRiskInvalid => _invalidManualTradeInput == ManualTradeInputField.InitialRisk;
    public bool IsSavingInitialRisk
    {
        get => _isSavingInitialRisk;
        private set
        {
            if (SetProperty(ref _isSavingInitialRisk, value)) NotifyInitialRiskCommands();
        }
    }

    public string InitialRiskInputLabel
    {
        get
        {
            string? currency = IsInitialRiskEditorOpen ? SelectedTradeDetail?.Currency : SelectedInstrument?.Currency;
            return currency is null ? "Initial Risk (optional)" : $"Initial Risk ({currency}, optional)";
        }
    }

    public string InitialRiskText
    {
        get => _initialRiskText;
        set
        {
            if (!SetProperty(ref _initialRiskText, value)) return;
            InitialRiskError = null;
            ClearManualTradeInputError(ManualTradeInputField.InitialRisk);
        }
    }

    public string InitialStopPriceText
    {
        get => _initialStopPriceText;
        set
        {
            if (SetProperty(ref _initialStopPriceText, value)) InitialRiskError = null;
        }
    }

    public string? InitialRiskError
    {
        get => _initialRiskError;
        private set => SetProperty(ref _initialRiskError, value);
    }

    public IRelayCommand OpenInitialRiskEditorCommand { get; private set; } = null!;
    public IRelayCommand CancelInitialRiskEditorCommand { get; private set; } = null!;
    public IAsyncRelayCommand SaveInitialRiskCommand { get; private set; } = null!;
    public IRelayCommand CalculateInitialRiskCommand { get; private set; } = null!;
    public IAsyncRelayCommand ApplyTradingPlanRiskCommand { get; private set; } = null!;

    private void InitializeInitialRiskCommands()
    {
        OpenInitialRiskEditorCommand = new RelayCommand(() =>
        {
            ResetInitialRiskInput(SelectedTradeDetail!.InitialRisk);
            SetClassificationEditor(ClassificationEditor.InitialRisk);
        }, () => _initialRiskStore is not null && CanOpenClassificationEditor());
        CancelInitialRiskEditorCommand = new RelayCommand(
            () => SetClassificationEditor(ClassificationEditor.None), CanFinishInitialRiskEdit);
        SaveInitialRiskCommand = new AsyncRelayCommand(SaveInitialRiskAsync, CanFinishInitialRiskEdit);
        CalculateInitialRiskCommand = new RelayCommand(CalculateInitialRisk, () => !IsSavingInitialRisk && !IsSaving);
        ApplyTradingPlanRiskCommand = new AsyncRelayCommand(ApplyTradingPlanRiskAsync,
            () => _riskTradingPlanStore is not null && !IsSavingInitialRisk && !IsSaving);
        PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(IsSaving)) NotifyInitialRiskCommands();
        };
    }

    private bool CanFinishInitialRiskEdit() => IsInitialRiskEditorOpen && !IsSavingInitialRisk;

    private void NotifyInitialRiskCommands()
    {
        SaveInitialRiskCommand.NotifyCanExecuteChanged();
        CancelInitialRiskEditorCommand.NotifyCanExecuteChanged();
        CalculateInitialRiskCommand.NotifyCanExecuteChanged();
        ApplyTradingPlanRiskCommand.NotifyCanExecuteChanged();
    }

    private void ResetInitialRiskInput(decimal? amount)
    {
        _initialRiskEditorVersion++;
        InitialRiskText = amount?.ToString("0.############################", CultureInfo.CurrentCulture) ?? "";
        InitialStopPriceText = "";
        InitialRiskError = null;
    }

    private bool TryReadInitialRisk(out decimal? amount)
    {
        amount = null;
        if (string.IsNullOrWhiteSpace(InitialRiskText)) return true;
        if (!TryParseDecimal(InitialRiskText, out decimal parsed) || parsed <= 0m) return false;
        amount = parsed;
        return true;
    }

    private async Task SaveInitialRiskAsync(CancellationToken cancellationToken)
    {
        if (!CanFinishInitialRiskEdit() || SelectedTradeDetail is not { } detail || _initialRiskStore is null) return;
        if (!TryReadInitialRisk(out var amount))
        {
            InitialRiskError = InitialRiskValidationMessage;
            return;
        }

        IsSavingInitialRisk = true;
        InitialRiskError = null;
        try
        {
            await _initialRiskStore.SaveInitialRiskAsync(detail.Id, detail.Currency, amount, cancellationToken);
            if (SelectedTradeDetail is { } current && current.Id == detail.Id && IsInitialRiskEditorOpen)
            {
                SelectedTradeDetail = current with { InitialRisk = amount };
                SetClassificationEditor(ClassificationEditor.None);
            }
            // Let an in-flight read retry its own page and order. The visible row
            // must still reflect the committed risk if that retry fails.
            if (IsTradeListLoading) InvalidateTradeListSnapshot();
            if (RecentTrades.Any(t => t.Id == detail.Id))
                RecentTrades = RecentTrades.Select(t => t.Id == detail.Id ? t with { InitialRisk = amount } : t).ToArray();
            TradeDataCommitted?.Invoke(this, EventArgs.Empty);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception)
        {
            InitialRiskError = "Initial Risk could not be saved. Reopen Trade Details if the Trade changed.";
        }
        finally
        {
            IsSavingInitialRisk = false;
        }
    }

    private void CalculateInitialRisk()
    {
        if (!TryParseDecimal(InitialStopPriceText, out var stop))
        {
            InitialRiskError = "Enter the initial stop price.";
            return;
        }

        decimal entry, quantity, pointValue;
        TradeDirection direction;
        if (IsInitialRiskEditorOpen && SelectedTradeDetail is { } detail)
        {
            direction = detail.Direction;
            var openingSide = direction == TradeDirection.Long ? ExecutionSide.Buy : ExecutionSide.Sell;
            var entries = detail.Executions.Where(execution => execution.Side == openingSide).ToArray();
            if (entries.Length != 1)
            {
                InitialRiskError = "For Trades with multiple entries, enter Initial Risk for the whole Trade.";
                return;
            }
            entry = entries[0].Price;
            quantity = entries[0].Quantity;
            pointValue = detail.PricingPointValue;
        }
        else if (IsManualEntryVisible && SelectedDirection is { } selected && SelectedInstrument is { } instrument &&
            TryParseDecimal(EntryPriceText, out entry) && TryParseDecimal(QuantityText, out quantity) && quantity > 0m)
        {
            direction = selected;
            pointValue = instrument.PointValue;
        }
        else
        {
            InitialRiskError = "Select the instrument and direction, then enter the entry price and quantity.";
            return;
        }

        if (direction == TradeDirection.Long ? stop >= entry : stop <= entry)
        {
            InitialRiskError = direction == TradeDirection.Long
                ? "The initial stop must be below the long entry."
                : "The initial stop must be above the short entry.";
            return;
        }

        try
        {
            decimal risk = Math.Abs(entry - stop) * pointValue * quantity;
            if (risk <= 0m)
            {
                InitialRiskError = "The calculated Initial Risk must be greater than zero.";
                return;
            }
            InitialRiskText = risk.ToString("0.############################", CultureInfo.CurrentCulture);
            InitialRiskError = null;
        }
        catch (OverflowException)
        {
            InitialRiskError = "The calculated Initial Risk is too large.";
        }
    }

    private (Guid AccountId, DateTimeOffset OpenedAtUtc, string Currency)? GetTradingPlanRiskScope()
    {
        if (IsInitialRiskEditorOpen && SelectedTradeDetail is { } detail)
            return (detail.TradingAccountId, detail.OpenedAtUtc, detail.Currency);

        if (IsManualEntryVisible && SelectedAccount is { } account && SelectedInstrument is { } instrument &&
            TryResolveEntryTimestamp(EntryExecutedAtNewYorkText, out var opened, out _))
            return (account.Id, opened, instrument.Currency);

        return null;
    }

    private static async Task<TradingPlanReadyRevision?> FindReadyAtEntryAsync(
        ITradingPlanStore store, TradingPlanKey key, DateTimeOffset openedAtUtc, CancellationToken cancellationToken)
    {
        var plan = await store.LoadAsync(key, cancellationToken);
        if (plan?.LatestReadyRevision is not { } latest || plan.CreatedAtUtc > openedAtUtc) return null;
        if (latest.ReadyAtUtc <= openedAtUtc) return latest;

        // Ready history is ordered by descending revision. Ready timestamps cannot move backwards.
        int beforeRevision = latest.Id.Revision;
        while (beforeRevision > 1)
        {
            var history = await store.ReadyHistoryAsync(plan.Id, beforeRevision, cancellationToken: cancellationToken);
            if (history.Count == 0) break;
            var eligible = history.FirstOrDefault(revision => revision.ReadyAtUtc <= openedAtUtc);
            if (eligible is not null) return eligible;
            beforeRevision = history[^1].Id.Revision;
        }
        return null;
    }

    private async Task ApplyTradingPlanRiskAsync(CancellationToken cancellationToken)
    {
        if (_riskTradingPlanStore is null) return;
        InitialRiskError = null;
        if (GetTradingPlanRiskScope() is not { } scope)
        {
            InitialRiskError = "Select the account and instrument, then enter the New York entry time.";
            return;
        }

        int version = _initialRiskEditorVersion;
        string originalAmount = InitialRiskText;
        bool IsCurrent() => version == _initialRiskEditorVersion && originalAmount == InitialRiskText &&
            !IsSavingInitialRisk && !IsSaving && GetTradingPlanRiskScope() == scope;

        try
        {
            var date = ReviewPlanEvidence.EntryDate(scope.OpenedAtUtc);
            var ready = await FindReadyAtEntryAsync(_riskTradingPlanStore, new(scope.AccountId, date), scope.OpenedAtUtc, cancellationToken)
                ?? await FindReadyAtEntryAsync(_riskTradingPlanStore, TradingPlanKey.AllAccounts(date), scope.OpenedAtUtc, cancellationToken);
            if (!IsCurrent()) return;

            if (ready is not null && (ready.Content.PlanCurrency ?? ready.References.Account.Currency) == scope.Currency &&
                ready.Content.RiskLimits.RiskPerTrade is > 0m and { } limit)
            {
                InitialRiskText = limit.ToString("0.############################", CultureInfo.CurrentCulture);
            }
            else
            {
                InitialRiskError = $"No Trading Plan ready at or before entry provides a risk-per-trade limit in {scope.Currency}.";
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception)
        {
            if (IsCurrent()) InitialRiskError = "The Trading Plan could not be loaded.";
        }
    }
}
