namespace PersonalTradingJournal.Application.PeriodReviews;

/// <summary>Personal goal for one review period and account scope. A never-saved goal has revision zero.</summary>
public sealed record PeriodGoal(string Text, long Revision)
{
    public const int MaxLength = 500;
    public static PeriodGoal Empty { get; } = new(string.Empty, 0);

    public override string ToString() => $"Period goal (revision {Revision})";
}

public sealed class PeriodGoalConflictException()
    : InvalidOperationException("The goal has changed. Reload this period before saving again.");

public interface IPeriodGoalRepository
{
    Task<PeriodGoal> GetAsync(PeriodReviewQuery period, CancellationToken cancellationToken = default);

    /// <summary>Save or clear with the revision returned by the last read or write.</summary>
    Task<PeriodGoal> SaveAsync(PeriodReviewQuery period, string text, long expectedRevision,
        CancellationToken cancellationToken = default);

    /// <summary>After confirmation, clear only the displayed goal of a deleted account.</summary>
    Task<PeriodGoal> ClearHistoricalAsync(PeriodReviewQuery period, long expectedRevision,
        CancellationToken cancellationToken = default);
}
