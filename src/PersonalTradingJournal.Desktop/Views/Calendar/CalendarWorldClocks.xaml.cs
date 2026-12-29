using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using PersonalTradingJournal.Application.Common.Time;

namespace PersonalTradingJournal.Desktop.Views.Calendar;

public partial class CalendarWorldClocks : UserControl
{
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background);
    internal event Action? ClocksUpdated;

    internal IReadOnlyList<CalendarWorldClock> Clocks { get; } =
    [
        new("Bulgaria", "Europe/Sofia"),
        new("New York", "America/New_York"),
        new("Tokyo", "Asia/Tokyo"),
        new("London", "Europe/London"),
    ];

    public CalendarWorldClocks()
    {
        InitializeComponent();
        ClockCards.ItemsSource = Clocks;
        UpdateClocks(DateTimeOffset.UtcNow);
        _timer.Tick += (_, _) => ShowCurrentTime();
        Loaded += (_, _) => UpdateTimerState();
        IsVisibleChanged += (_, _) => UpdateTimerState();
        Unloaded += (_, _) => _timer.Stop();
    }

    private void UpdateTimerState()
    {
        if (IsLoaded && IsVisible)
        {
            ShowCurrentTime();
            _timer.Start();
        }
        else
        {
            _timer.Stop();
        }
    }

    private void ShowCurrentTime()
    {
        var now = DateTimeOffset.UtcNow;
        UpdateClocks(now);
        _timer.Interval = TimeSpan.FromMilliseconds(1000 - now.Millisecond);
    }

    internal void UpdateClocks(DateTimeOffset instant)
    {
        var utc = instant.ToUniversalTime();
        foreach (var clock in Clocks) clock.Update(utc);
        ClocksUpdated?.Invoke();
    }
}

internal sealed class CalendarWorldClock(string name, string zoneId) : ObservableObject
{
    private DateTime _localTime;

    public string Name { get; } = name;
    public string ZoneId { get; } = zoneId;
    public string Heading { get; } = name.ToUpperInvariant();
    public DateTime LocalTime => _localTime;
    public string TimeText => LocalTime.ToString("HH:mm:ss", CultureInfo.InvariantCulture);

    internal void Update(DateTimeOffset utc)
    {
        var local = TradingTimePolicy.ConvertUtcToLocal(utc, ZoneId).DateTime;
        if (SetProperty(ref _localTime, local, nameof(LocalTime)))
            OnPropertyChanged(nameof(TimeText));
    }
}
