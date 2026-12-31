using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Analytics;
using PersonalTradingJournal.Application.Analytics.Performance;
using PersonalTradingJournal.Desktop.ViewModels.Calendar;

namespace PersonalTradingJournal.Desktop.ViewModels.Performance;

public enum PerformanceShortcut { Today, WeekToDate, MonthToDate, Last30Days, ThisWeek, LastWeek, ThisMonth, LastMonth }

public sealed partial class PerformanceViewModel
{
    private sealed record DateDraft(PerformancePreset Preset, string Start, string End, DateOnly? AsOf);
    private DateDraft? _beforeEdit;
    private PerformanceQuery? _preview;

    public IRelayCommand ToggleRangeCommand { get; }
    public IRelayCommand<PerformanceShortcut> ShortcutCommand { get; }
    public bool IsDateRangeOpen => _beforeEdit is not null;
    public string RangeLabel => _preview is { } q ? CompactRange(q.Current) : "Choose dates";
    public string CompareLabel => _preview?.Previous is { } p ? $"Compare with {CompactRange(p)}" : "Compare with previous period";

    private static string CompactRange(DashboardAnalyticsQuery range)
    {
        var first = range.ClosedFromNewYork!.Value;
        var last = range.ClosedThroughNewYork!.Value;
        var format = CalendarDateFormat.Current;
        if (first == last) return first.ToString("d MMM yyyy", format);
        string start = first.ToString(first.Year != last.Year ? "d MMM yyyy" :
            first.Month != last.Month ? "d MMM" : "%d", format);
        return $"{start} – {last.ToString("d MMM yyyy", format)}";
    }

    private void ToggleRange()
    {
        if (IsDateRangeOpen) { CancelRange(); return; }

        var original = new DateDraft(Preset, StartText, EndText, _restoredAsOf);
        // Initialising the two calendars must not switch a relative preset to Custom.
        if (!IsCustom && _preview is { } query)
        {
            _start = Iso(query.Current.ClosedFromNewYork!.Value);
            _end = Iso(query.Current.ClosedThroughNewYork!.Value);
            NotifyEndpoints();
        }
        _beforeEdit = original;
        OnPropertyChanged(nameof(IsDateRangeOpen));
    }

    private void NotifyEndpoints()
    {
        OnPropertyChanged(nameof(StartText));
        OnPropertyChanged(nameof(EndText));
        OnPropertyChanged(nameof(StartDate));
        OnPropertyChanged(nameof(EndDate));
    }

    private void CloseRange()
    {
        if (!IsDateRangeOpen) return;
        _beforeEdit = null;
        OnPropertyChanged(nameof(IsDateRangeOpen));
    }

    public void CancelRange()
    {
        if (_beforeEdit is not { } original) return;
        CloseRange();
        _preset = original.Preset;
        _start = original.Start;
        _end = original.End;
        _restoredAsOf = original.AsOf;
        OnPropertyChanged(nameof(Preset));
        NotifyEndpoints();
        DraftChanged(keepResetDate: true);
    }

    private void DateChanged()
    {
        if (IsDateRangeOpen && !IsCustom) Preset = PerformancePreset.Custom;
        else DraftChanged();
    }

    private void SelectShortcut(PerformanceShortcut shortcut)
    {
        var today = Today;
        var monday = DashboardMetricCalculator.GetWeekStartingMonday(today);
        var month = new DateOnly(today.Year, today.Month, 1);
        var (preset, anchor) = shortcut switch
        {
            PerformanceShortcut.Today => (PerformancePreset.Custom, today),
            PerformanceShortcut.WeekToDate => (PerformancePreset.WeekToDate, today),
            PerformanceShortcut.MonthToDate => (PerformancePreset.MonthToDate, today),
            PerformanceShortcut.Last30Days => (PerformancePreset.Last30Days, today),
            PerformanceShortcut.ThisWeek => (PerformancePreset.Week, monday),
            PerformanceShortcut.LastWeek => (PerformancePreset.Week, monday.AddDays(-7)),
            PerformanceShortcut.ThisMonth => (PerformancePreset.Month, month),
            PerformanceShortcut.LastMonth => (PerformancePreset.Month, month.AddMonths(-1)),
            _ => throw new ArgumentOutOfRangeException(nameof(shortcut))
        };
        SelectPeriod(preset, anchor, anchor);
    }

    private PerformanceQuery? Adjacent(int direction)
    {
        if (_preview is not { } query) return null;
        try
        {
            var first = query.Current.ClosedFromNewYork!.Value;
            var last = query.Current.ClosedThroughNewYork!.Value;
            int span = last.DayNumber - first.DayNumber + 1;
            var (preset, anchor, through) = Preset switch
            {
                PerformancePreset.Month or PerformancePreset.MonthToDate =>
                    (PerformancePreset.Month, first.AddMonths(direction), first),
                PerformancePreset.Week or PerformancePreset.WeekToDate =>
                    (PerformancePreset.Week, first.AddDays(7 * direction), first),
                _ => (PerformancePreset.Custom, first.AddDays(span * direction), last.AddDays(span * direction))
            };
            if (direction > 0 && anchor > Today) return null;
            // Validate both the requested range and its comparison at the DateOnly limits.
            return new PerformanceQuery(query.Currency, preset, anchor, through, Compare);
        }
        catch (ArgumentException) { return null; }
    }

    private void Move(int direction)
    {
        if (Adjacent(direction) is { } next) SelectPeriod(next.Preset, next.Anchor, next.Current.ClosedThroughNewYork!.Value);
    }

    private void SelectPeriod(PerformancePreset preset, DateOnly start, DateOnly end)
    {
        CloseRange();
        if (preset == PerformancePreset.Week) _week = start;
        if (preset == PerformancePreset.Month) _month = start;
        if (preset == PerformancePreset.Custom)
        {
            _start = Iso(start);
            _end = Iso(end);
            NotifyEndpoints();
        }
        _preset = preset;
        OnPropertyChanged(nameof(Preset));
        DraftChanged();

        // Date navigation is one click. Never submit unrelated filter edits implicitly.
        if (HasValidCurrency && Applied?.Report.Query is { } applied && Account.Id == applied.Current.TradingAccountId &&
            Instrument.Id == applied.Current.InstrumentId && _preview?.Currency == applied.Currency &&
            Compare == (applied.Previous is not null))
            _ = ApplyAsync();
    }
}
