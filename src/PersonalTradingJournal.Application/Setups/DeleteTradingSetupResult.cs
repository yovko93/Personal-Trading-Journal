namespace PersonalTradingJournal.Application.Setups;

public enum DeleteTradingSetupResult
{
    Deleted = 1,
    Referenced = 2,
    DeletedWithCleanupWarning = 3,
}
