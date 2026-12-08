namespace PersonalTradingJournal.Application.Rules;

public sealed record RuleTitle(Guid Id, string Name, long Position, int Version)
{
    // Authoring limit; older stored names remain readable without truncation.
    public const int MaximumNameLength = 100;
}
public interface IRuleTitleStore
{
    Task<IReadOnlyList<RuleTitle>> ReadAsync(CancellationToken token = default);
    // null identity creates at the end; null name deletes an existing title.
    Task<bool> SaveAsync(Guid? id, string? name, int expectedVersion, CancellationToken token = default);
}
