namespace PersonalTradingJournal.Infrastructure.Persistence.Records;
public sealed class RuleTitleRecord
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public long Position { get; set; }
    public int Version { get; set; }
}
