namespace PersonalTradingJournal.Application.Setups;

public sealed class SetupConflictException() : InvalidOperationException(
    "This Setup changed since you opened it. Review the saved version before trying again.");

public sealed class SetupCleanupException(Exception cause) : IOException(
    "The change was saved, but some unused image files could not be removed.", cause);
