using System.Globalization;
using PersonalTradingJournal.Application.Imports;
using PersonalTradingJournal.Application.Imports.Tradovate;
using PersonalTradingJournal.Domain.Accounts;

namespace PersonalTradingJournal.Desktop.ViewModels.Import;

public enum ImportWorkflowPhase
{
    Idle = 0,
    AnalyzingFile = 1,
    FileAnalyzed = 2,
    PreparingPreview = 3,
    PreviewReady = 4,
    RequiresUserInput = 5,
    Blocked = 6,
    Failed = 7,
    Importing = 8,
    Completed = 9,
}

public sealed class ImportCommittedEventArgs(
    int importedTradeCount,
    int createdInstrumentCount) : EventArgs
{
    public int ImportedTradeCount { get; } = importedTradeCount;

    public int CreatedInstrumentCount { get; } = createdInstrumentCount;
}

public sealed record ImportAccountOption(
    Guid Id,
    string Name,
    TradingAccountType AccountType,
    string? ProviderName,
    string? ExternalAccountId,
    string Currency,
    bool IsActive)
{
    public string DisplayText
    {
        get
        {
            string[] identitySegments =
            [
                Name,
                ProviderName ?? string.Empty,
                ExternalAccountId ?? string.Empty,
                AccountType.ToString(),
                Currency,
                IsActive ? string.Empty : "Inactive",
            ];
            return string.Join(
                " · ",
                identitySegments.Where(segment => !string.IsNullOrWhiteSpace(segment)));
        }
    }
}

public sealed record ImportAnalysisSummary(
    int SourceRecordCount,
    int ValidRecordCount,
    int RejectedRecordCount,
    int UniqueBuyFillCount,
    int UniqueSellFillCount,
    int CandidateCount,
    int CanonicalInstrumentCount,
    int ExistingInstrumentCount,
    int ProposedInstrumentCount);

public sealed record ImportInstrumentItem(
    string CanonicalSymbol,
    string SourceSymbols,
    string Resolution,
    string Activity,
    string DisplayName,
    string AssetClass,
    string Exchange,
    string Currency,
    string TickSize,
    string TickValue,
    string CreationNotice,
    bool RequiresUserInput)
{
    public string StatusText => string.IsNullOrEmpty(Activity)
        ? Resolution
        : $"{Resolution} · {Activity}";
}

public sealed record ImportDiagnosticItem(
    string Stage,
    string Severity,
    string Code,
    string Message,
    string? Context);

internal static class ImportDisplay
{
    internal static string Amount(decimal? value) => value?.ToString("F2", CultureInfo.InvariantCulture) ?? "—";
}

public sealed record ImportTradePreviewItem(
    int CandidateIndex,
    string Symbols,
    string AccountName,
    string Direction,
    string OpenedAt,
    string ClosedAt,
    int ExecutionCount,
    string OpeningQuantity,
    decimal AverageEntry,
    decimal? AverageExit,
    string SourcePnL,
    string Economics,
    string Resolution)
{
    public ImportChange? Change { get; init; }
    public string Action => Change?.Action.ToString() ?? "Unresolved";
    public IReadOnlyList<int> Records { get; init; } = [];
    public TradovateVerifiedCosts? Costs { get; init; }
    public IReadOnlyList<TradovatePreparedExecution> Executions { get; init; } = [];

    public string Detail => $"Source records {string.Join(", ", Records)} · Average prices {ImportDisplay.Amount(AverageEntry)} → {ImportDisplay.Amount(AverageExit)}\n" +
        string.Join("\n", Executions.Select(e =>
            $"{e.Side} {e.Quantity:G29} @ {ImportDisplay.Amount(e.Price)} · " +
            FormattableString.Invariant($"UTC {e.ExecutedAtUtc:HH:mm:ss} · New York {e.TradingLocalTimestamp:HH:mm:ss}") +
            (Costs is null ? "" : $" · Commission {ImportDisplay.Amount(Costs.For(e))} USD"))) +
        (Change?.Conflict is { } conflict ? "\n" + conflict : "");
}
