using System.Globalization;
using System.Windows.Data;

namespace PersonalTradingJournal.Desktop.Converters;

/// <summary>
/// Projects canonical UTC Trade timestamps into the device time zone.
/// </summary>
public sealed class UtcToTradingTimeConverter : IValueConverter
{
    public object Convert(
        object? value,
        Type targetType,
        object? parameter,
        CultureInfo culture) => value switch
        {
            DateTimeOffset timestamp => timestamp.ToLocalTime(),
            null => "—",
            _ => throw new ArgumentException(
                "A UTC DateTimeOffset value is required.",
                nameof(value)),
        };

    public object ConvertBack(
        object? value,
        Type targetType,
        object? parameter,
        CultureInfo culture) => throw new NotSupportedException();
}
