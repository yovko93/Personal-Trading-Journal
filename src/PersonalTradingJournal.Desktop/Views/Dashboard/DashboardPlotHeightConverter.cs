using System.Globalization;
using System.Windows.Data;

namespace PersonalTradingJournal.Desktop.Views.Dashboard;

public sealed class DashboardPlotHeightConverter : IValueConverter
{
    // Keep room for the monetary scale, labels and hit targets on a narrow card.
    // On wide cards the cap leaves space for the next Dashboard section.
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is double width && double.IsFinite(width) ? Math.Clamp(width * .48, 176, 300) : 176d;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
