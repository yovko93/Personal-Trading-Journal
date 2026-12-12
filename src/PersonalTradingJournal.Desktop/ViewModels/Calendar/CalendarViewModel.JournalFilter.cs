namespace PersonalTradingJournal.Desktop.ViewModels.Calendar;

public sealed partial class CalendarDayCell
{
    private bool _journalFilterActive;
    public bool IsVisibleInJournalFilter => !_journalFilterActive ||
        (IsInDisplayedMonth && IsDataLoaded && HasDailyTrades && _journalStatusLoaded && JournalCount == DraftJournalCount);
    public bool ShowsWeeklySummary => IsSaturday && !_journalFilterActive;
    public bool ShowsJournalIndicator => HasJournal && IsVisibleInJournalFilter;

    internal void SetJournalFilter(bool active)
    {
        if (_journalFilterActive == active) return;
        _journalFilterActive = active;
        OnPropertyChanged(string.Empty);
    }
}

public sealed partial class CalendarViewModel
{
    private bool _onlyDaysWithoutCompletedJournal;
    public bool OnlyDaysWithoutCompletedJournal
    {
        get => _onlyDaysWithoutCompletedJournal;
        set
        {
            if (!SetProperty(ref _onlyDaysWithoutCompletedJournal, value)) return;
            PagePresentation = CalendarPagePresentation.Idle;
            foreach (var week in Weeks)
                foreach (var day in week.Days) day.SetJournalFilter(value);
            SelectDayCommand.NotifyCanExecuteChanged();
            OnPropertyChanged(nameof(JournalFilterStatus));
        }
    }

    public string JournalFilterStatus
    {
        get
        {
            if (!OnlyDaysWithoutCompletedJournal) return "";
            if (_journalStatusReader is null) return "Journal status is unavailable.";
            if (MonthData is null || !_journalStatusesLoaded) return "";
            int count = Weeks.Sum(week => week.Days.Count(day => day.IsVisibleInJournalFilter));
            return count switch
            {
                0 => "No matching days this month.",
                1 => "1 matching day",
                _ => $"{count} matching days",
            };
        }
    }
}
