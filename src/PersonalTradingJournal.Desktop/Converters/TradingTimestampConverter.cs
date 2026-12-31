using System.Globalization;
using System.Windows.Data;
using PersonalTradingJournal.Desktop.Formatting;

namespace PersonalTradingJournal.Desktop.Converters;

/// <summary>Display a local timestamp with an explicit UTC offset, never an editable time or axis tick.</summary>
public sealed class TradingTimestampConverter : IValueConverter
{
    public bool UseNewYork { get; set; }
    public string ClockFormat { get; set; } = TradingTimestampFormatter.DefaultClockFormat;

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        DateTimeOffset timestamp => UseNewYork
            ? TradingTimestampFormatter.FormatNewYork(timestamp, parameter as string ?? ClockFormat, culture)
            : TradingTimestampFormatter.FormatLocal(timestamp, parameter as string ?? ClockFormat, culture),
        null => "—",
        _ => throw new ArgumentException("A DateTimeOffset value is required.", nameof(value)),
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
