using System.Globalization;
using System.Windows.Data;

namespace PersonalTradingJournal.Desktop.Converters;

public sealed class TradeDurationConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values is not [DateTimeOffset opened, var closed, DateTimeOffset now]) return "—";
        var elapsed = (closed as DateTimeOffset? ?? now) - opened;
        if (elapsed < TimeSpan.Zero) return "—";
        var clock = elapsed.ToString(@"hh\:mm\:ss", culture);
        return elapsed.Days == 0 ? clock : $"{elapsed.Days}d {clock}";
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
