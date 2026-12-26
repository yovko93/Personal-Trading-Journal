using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Desktop.ViewModels.DailyReview;

namespace PersonalTradingJournal.Desktop.ViewModels.Journals;

public sealed partial class JournalViewModel
{
    private (DateOnly Date, Guid? Account)? _dayScope;
    private bool _retainDayReview;

    public DailyReviewViewModel? DayReview { get; private set; }
    public bool HasDayReview => DayReview is not null;
    public bool IsDayReviewExpanded { get; private set; }
    public Task DayReviewTask { get; private set; } = Task.CompletedTask;
    public IRelayCommand ToggleDayReviewCommand { get; }
    public bool CanReviewDay => _active && SelectedTradingDate.HasValue && !HasDateInputError;
    private JournalAccountOption DayAccount => IsEditorOpen ? EditorAccount : _loadedAccount;
    public string DayScopeLabel => SelectedTradingDate is { } date
        ? $"{date:dd MMM yyyy} · {DayAccount.Name} · New York calendar day"
        : "Choose a New York date";
    public string DayScopeNotice => DayAccount.Id is null
        ? "Saved data only · General journal and all account entries."
        : IsEditorOpen || DayAccount.Id != SelectedAccount.Id
            ? "Uses saved data for the Journal account. Unsaved edits are excluded."
            : "";

    // The full Journal hosts the shared day workspace. The Calendar editor stays independent.
    public void AttachDayReview(DailyReviewViewModel? review)
    {
        DayReview = review;
        OnPropertyChanged(nameof(DayReview));
        OnPropertyChanged(nameof(HasDayReview));
    }

    public async Task ExpandDayReviewAsync()
    {
        if (DayReview is null) return;
        var loading = LoadTask;
        await loading;
        if (!CanReviewDay || !ReferenceEquals(loading, LoadTask)) return;
        IsDayReviewExpanded = true;
        SynchronizeDayReview();
        OnPropertyChanged(nameof(IsDayReviewExpanded));
        await DayReviewTask;
    }

    private void ToggleDayReview()
    {
        if (!IsDayReviewExpanded) _ = ExpandDayReviewAsync();
        else if (CanLeaveDayReview()) StopDayReview(retain: false);
    }

    private bool CanLeaveDayReview() => !IsDayReviewExpanded || DayReview?.TryLeave() != false;

    private void StopDayReview(bool retain)
    {
        if (!IsDayReviewExpanded) return;
        _retainDayReview = retain;
        DayReview?.Deactivate(retain);
        if (retain) return;
        _dayScope = null;
        IsDayReviewExpanded = false;
        OnPropertyChanged(nameof(IsDayReviewExpanded));
    }

    private void SynchronizeDayReview()
    {
        if (DayReview is null) return;
        OnPropertyChanged(nameof(DayScopeLabel));
        OnPropertyChanged(nameof(DayScopeNotice));
        OnPropertyChanged(nameof(CanReviewDay));
        if (!_active || !IsDayReviewExpanded) return;
        if (SelectedTradingDate is not { } date)
        {
            StopDayReview(retain: false);
            return;
        }
        var account = DayAccount;
        if (_dayScope == (date, account.Id))
        {
            if (_retainDayReview) DayReview.ResumeFromPreparation();
            _retainDayReview = false;
            return;
        }
        _retainDayReview = false;
        _dayScope = (date, account.Id);
        DayReviewTask = DayReview.ActivateForJournalAsync(date, new(account.Id, account.Name, !account.IsAvailable));
    }
}
