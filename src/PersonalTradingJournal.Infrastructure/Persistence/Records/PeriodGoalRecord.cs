namespace PersonalTradingJournal.Infrastructure.Persistence.Records;

/// <summary>Like a saved review, a goal keeps its account identity even after account removal.</summary>
public sealed class PeriodGoalRecord
{
    public Guid Id { get; set; }
    public int Kind { get; set; }
    public DateOnly FirstDate { get; set; }
    public Guid? AccountId { get; set; }
    public string? AccountDisplayName { get; set; }
    public string Text { get; set; } = string.Empty;
    public long Revision { get; set; }
}
