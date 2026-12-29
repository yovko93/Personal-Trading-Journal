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
    public string CheckLimit
    {
        get => _limit;
        set { if (SetProperty(ref _limit, value)) OnPropertyChanged(nameof(CheckLimitPreview)); }
    }
    public string CheckCurrency
    {
        get => _currency;
        set { if (SetProperty(ref _currency, value)) OnPropertyChanged(nameof(CheckLimitPreview)); }
    }
    private string CurrencyCode => CheckCurrency.Trim().ToUpperInvariant();
    public string CheckLimitPreview => string.IsNullOrWhiteSpace(CheckLimit) ? "" :
        TryReadLimit(out _, out var preview) ? preview : "Enter a nonnegative amount without grouping.";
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
        new(RuleCheckCapability.ClosedTradeLoss, "Loss per closed trade")
    ];
    public IReadOnlyList<RuleChoice<RuleProfitBasis>> Bases { get; } =
        [new(RuleProfitBasis.StrictNet, "Net (all costs required)"), new(RuleProfitBasis.Gross, "Gross")];

    private bool TryReadLimit(out decimal amount, out string preview)
    {
        amount = 0;
        preview = "";
        var input = CheckLimit.Trim().Replace(',', '.');
        if (input.Any(c => !char.IsAsciiDigit(c) && c != '.') ||
            !decimal.TryParse(input, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount))
            return false;

        // Decimal.TryParse can silently round excess fractional digits. Require an exact limit.
        var separator = input.IndexOf('.');
        var formatted = amount.ToString("0.############################", CultureInfo.InvariantCulture);
        var entered = separator < 0 ? input : input.TrimEnd('0').TrimEnd('.');
        if (entered.TrimStart('0') != formatted.TrimStart('0')) return false;

        preview = $"Maximum loss {formatted} {CurrencyCode}".TrimEnd();
        if (separator is >= 1 and <= 3 && input.Length - separator == 4 && input[0] != '0')
            preview += $"\nAmbiguous amount. The separator is decimal. If you meant {input.Remove(separator, 1)}, enter it without a separator.";
        return true;
    }

    private void EditCheck()
    {
        if (!CanRecord || _selected is null || _ruleWriter is null || !TryLeave()) return;
        ResetDraft(keepEvidencePage: true);
        var saved = _selected.Details.Revision.Definition.AutomaticCriterion;
        var check = saved?.Capability == RuleCheckCapability.ClosedTradeLoss ? saved : null;
        CheckMetric = check?.Capability;
        CheckBasis = check?.Basis ?? RuleProfitBasis.StrictNet;
        CheckLimit = check?.MaximumLoss.ToString(CultureInfo.InvariantCulture) ?? "";
        CheckCurrency = check?.Currency ?? "";
        IsEditingCheck = true;
        Message = saved is not null && check is null
            ? "This daily limit is retired. Applying settings replaces it across all accounts."
            : "Check settings apply to this rule across accounts. Only Run checks records a calculation.";
        Changed();
    }

    private async Task SaveCheckAsync(CancellationToken token)
    {
        if (!CanEditCheck || !IsEditingCheck || _selected is null || _ruleWriter is null) return;
        var original = _selected.Details.Revision;
        var definition = original.Definition;
        AutomaticRuleCriterion? check = null;
        string summary = "Manual only";
        if (CheckMetric is { } metric)
        {
            if (metric != RuleCheckCapability.ClosedTradeLoss) return;
            string currency = CurrencyCode;
            if (!TryReadLimit(out var amount, out var preview) ||
                currency.Length != 3 || currency.Any(c => c is < 'A' or > 'Z'))
            {
                Message = "Enter a nonnegative loss limit without grouping and a three-letter currency such as USD.";
                return;
            }
            check = new(CheckBasis, amount, currency);
            summary = $"{Metrics.Single(m => m.Value == metric).Label} · {Bases.Single(b => b.Value == CheckBasis).Label}\n{preview}";
        }
        var updated = new TradingRuleDefinition(definition.Name, definition.Criterion, definition.RequiredEvidence, check);
        if (definition != updated && !_dialogs.Confirm(new("Change global rule?",
            $"{_selected.Label} · revision {original.Revision}\n{summary}\nThis affects every account. Linked drafts may need updating. Saved plans and assessments retain their original definitions.", "Apply settings"))) return;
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
