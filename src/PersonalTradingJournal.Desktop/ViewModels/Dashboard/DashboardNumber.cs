using System.Globalization;

namespace PersonalTradingJournal.Desktop.ViewModels.Dashboard;

public interface IDashboardRevealText
{
    string TextAt(double progress);
}

/// <summary>Formats the same decimal target for the visual reveal and its final, accessible value.</summary>
public readonly record struct DashboardNumber(decimal? Target, string Format = "N2", string Suffix = "", string Unavailable = "N/A") : IDashboardRevealText
{
    public static DashboardNumber Money(decimal? target, string currency, string unavailable = "N/A") =>
        new(target, "N2", currency.Length == 0 ? "" : " " + currency, unavailable);

    public static DashboardNumber Price(decimal? target)
    {
        int places = Math.Max(2, FractionalDigits(target.GetValueOrDefault()));
        return new(target, "F" + places.ToString(CultureInfo.InvariantCulture), Unavailable: "—");
    }

    internal static int FractionalDigits(decimal value)
    {
        int places = value.Scale;
        while (places > 0 && decimal.Round(value, places - 1) == value) places--;
        return places;
    }

    public static DashboardNumber Count(int target, string suffix = "") => new(target, "0", suffix);

    public string TextAt(double progress)
    {
        if (Target is not { } target) return Unavailable;
        decimal value = Scale(target, progress);
        if (Format == "0") value = decimal.Truncate(value);
        return value.ToString(Format, CultureInfo.CurrentCulture) + Suffix;
    }

    internal static decimal Scale(decimal target, double progress)
    {
        if (progress <= 0) return 0m;
        if (progress >= 1 || !double.IsFinite(progress)) return target;
        return target * (decimal)progress;
    }
}

public sealed record DashboardSetupCoverage(int Setups, int Closed, int Unassigned, string Currency) : IDashboardRevealText
{
    public string TextAt(double progress)
    {
        if (Closed == 0) return "No closed trades in this selection.";
        int setups = (int)DashboardNumber.Scale(Setups, progress);
        int assigned = (int)DashboardNumber.Scale(Closed - Unassigned, progress);
        int unassigned = (int)DashboardNumber.Scale(Unassigned, progress);
        int total = assigned + unassigned;
        return $"{setups} {(setups == 1 ? "setup" : "setups")} used · " +
               $"{assigned} of {total} closed {(total == 1 ? "trade" : "trades")} assigned · {unassigned} unassigned · {Currency}";
    }
}
