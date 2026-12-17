namespace PersonalTradingJournal.Application.Imports;

public enum ImportAction { New, Duplicate, Enrich, Conflict }

// Source record numbers, not sorted display positions, identify candidates.
// A reversal shares a fill but never a matched record across candidates.
public sealed record ImportChange(int Record, ImportAction Action, Guid? TradeId = null,
    decimal AdditionalCosts = 0m, string? Conflict = null);

public sealed class ImportImpact
{
    public ImportImpact(IEnumerable<ImportChange> rows, bool otherProvider = false)
    {
        Rows = Array.AsReadOnly(rows.ToArray());
        HasOtherProvider = otherProvider;
        Blocked = Rows.Any(r => r.Action == ImportAction.Conflict);
        Unchanged = Rows.Count > 0 && Rows.All(r => r.Action == ImportAction.Duplicate);
    }

    public IReadOnlyList<ImportChange> Rows { get; }
    public bool HasOtherProvider { get; }
    public bool Blocked { get; }
    public bool Unchanged { get; }

    public bool Matches(ImportImpact current) =>
        HasOtherProvider == current.HasOtherProvider && Rows.SequenceEqual(current.Rows);

    public static ImportImpact New(IEnumerable<int> records) =>
        new(records.Select(record => new ImportChange(record, ImportAction.New)));
}
