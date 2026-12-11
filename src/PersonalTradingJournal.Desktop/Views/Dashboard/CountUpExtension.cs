using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;
using PersonalTradingJournal.Desktop.ViewModels.Dashboard;

namespace PersonalTradingJournal.Desktop.Views.Dashboard;

[MarkupExtensionReturnType(typeof(object))]
public sealed class CountUpExtension(string path) : MarkupExtension, IMultiValueConverter
{
    public string Format { get; set; } = "N2";
    public string Unavailable { get; set; } = "—";
    public string Prefix { get; set; } = "";
    public string? UnitPath { get; set; }
    public bool PreservePrecision { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var binding = new MultiBinding { Converter = this, Mode = BindingMode.OneWay };
        binding.Bindings.Add(new Binding(path));
        binding.Bindings.Add(new Binding { Path = new PropertyPath(DashboardReveal.ProgressProperty), RelativeSource = RelativeSource.Self });
        if (UnitPath is not null) binding.Bindings.Add(new Binding(UnitPath));
        return binding.ProvideValue(serviceProvider);
    }

    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        double progress = values[1] is double fraction ? fraction : 1;
        string text = values[0] switch
        {
            IDashboardRevealText value => value.TextAt(progress),
            decimal amount => FormatAmount(amount, progress, culture),
            int count => decimal.Truncate(DashboardNumber.Scale(count, progress)).ToString(Format, culture),
            long count => decimal.Truncate(DashboardNumber.Scale(count, progress)).ToString(Format, culture),
            _ => Unavailable
        };
        string unit = values.Length > 2 && values[2] is string { Length: > 0 } currency ? " " + currency : "";
        return Prefix + text + unit;
    }

    private string FormatAmount(decimal target, double progress, CultureInfo culture)
    {
        decimal amount = DashboardNumber.Scale(target, progress);
        if (PreservePrecision && progress < 1)
        {
            // An interpolated quantity keeps the precision of the original displayed size.
            int places = target.Scale;
            while (places > 0 && decimal.Round(target, places - 1) == target) places--;
            amount = places == 0 ? decimal.Truncate(amount) : decimal.Round(amount, places);
        }
        return amount.ToString(Format, culture);
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
