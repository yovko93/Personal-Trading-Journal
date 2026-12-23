using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Rules;
using PersonalTradingJournal.Domain.Rules;

namespace PersonalTradingJournal.Desktop.ViewModels.Rules;

public sealed partial class RuleAssessmentViewModel
{
    private readonly WriteTradingRuleUseCase? _ruleWriter;
    private bool _editingCheck;
    private string _limit = "", _currency = "";
    private RuleCheckCapability? _metric;
    private RuleProfitBasis _basis;
    public IRelayCommand EditCheckCommand { get; }
    public IAsyncRelayCommand SaveCheckCommand { get; }
    public IRelayCommand CancelCheckCommand { get; }
    public bool CanEditCheck => !IsBusy && !_unverified;
    public bool IsEditingCheck { get => _editingCheck; private set => SetProperty(ref _editingCheck, value); }
    public string CheckLimit { get => _limit; set => SetProperty(ref _limit, value); }
    public string CheckCurrency { get => _currency; set => SetProperty(ref _currency, value); }
    public RuleProfitBasis CheckBasis { get => _basis; set => SetProperty(ref _basis, value); }
    public RuleCheckCapability? CheckMetric
    {
        get => _metric;
        set { if (SetProperty(ref _metric, value)) OnPropertyChanged(nameof(HasCheck)); }
    }
    public bool HasCheck => CheckMetric.HasValue;
    public IReadOnlyList<RuleChoice<RuleCheckCapability?>> Metrics { get; } =
    [
        new(null, "Manual only"),
        new(RuleCheckCapability.ClosedTradeLoss, "Loss per closed trade"),
        new(RuleCheckCapability.ClosedDayLoss, "Loss per New York day")
    ];
    public IReadOnlyList<RuleChoice<RuleProfitBasis>> Bases { get; } =
        [new(RuleProfitBasis.StrictNet, "Net (all costs required)"), new(RuleProfitBasis.Gross, "Gross")];

    private void EditCheck()
    {
        if (!CanRecord || _selected is null || _ruleWriter is null || !TryLeave()) return;
        ResetDraft();
        var check = _selected.Details.Revision.Definition.AutomaticCriterion;
        CheckMetric = check?.Capability;
        CheckBasis = check?.Basis ?? RuleProfitBasis.StrictNet;
        CheckLimit = check?.MaximumLoss.ToString(CultureInfo.InvariantCulture) ?? "";
        CheckCurrency = check?.Currency ?? "";
        IsEditingCheck = true;
        Message = "Check settings apply to this rule across accounts. Only Run checks records a calculation.";
        Changed();
    }

    private async Task SaveCheckAsync(CancellationToken token)
    {
        if (!CanEditCheck || !IsEditingCheck || _selected is null || _ruleWriter is null) return;
        var original = _selected.Details.Revision;
        var definition = original.Definition;
        AutomaticRuleCriterion? check = null;
        if (CheckMetric is { } metric)
        {
            string currency = CheckCurrency.Trim().ToUpperInvariant();
            if (!decimal.TryParse(CheckLimit.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out var amount) ||
                currency.Length != 3 || currency.Any(c => c is < 'A' or > 'Z'))
            {
                Message = "Enter a nonnegative loss limit without grouping and a three-letter currency such as USD.";
                return;
            }
            check = new(CheckBasis, amount, currency, capability: metric);
        }
        var updated = new TradingRuleDefinition(definition.Name, definition.Criterion, definition.RequiredEvidence, check);
        if (definition != updated && !_dialogs.Confirm(new("Change global rule?",
            $"{definition.Name}\nThis affects every account. Linked drafts may need updating. Saved plans and assessments retain their original definitions.", "Apply settings"))) return;
        _writing = true;
        Changed();
        try
        {
            var result = await _ruleWriter.ExecuteAsync(new(original.RuleId, original.Revision,
                TradingRuleAuthoringAction.Revise, updated), token);
            if (result.Status == TradingRuleWriteStatus.Unchanged)
            {
                IsEditingCheck = false;
                Message = "No changes to save.";
                return;
            }
            _unverified = true;
            if (result.Status != TradingRuleWriteStatus.Saved || result.Value is null)
            {
                Message = "The rule changed or was removed. Refresh before editing its check.";
                return;
            }
            ResetHistory();
            IsEditingCheck = false;
            await LoadAsync();
            if (_available && _selected?.Id == original.RuleId && _selected.RevisionNumber == result.Value.Revision &&
                _selected.Details.Revision.Definition == updated)
            {
                _unverified = false;
                Message = "Check settings saved. No assessment was recorded.";
            }
            else Message = "Settings were written. Refresh to verify the current rule before continuing.";
        }
        catch (Exception)
        {
            _unverified = true;
            Message = "The settings could not be verified. Refresh to check the saved rule before continuing.";
        }
        finally { _writing = false; Changed(); }
    }
}
