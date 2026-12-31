using System.Globalization;

namespace PersonalTradingJournal.Desktop.Tests;

internal static class LocalClock
{
    public static string Text(DateTimeOffset utc, string format = "yyyy-MM-dd HH:mm:ss.FFFFFFF") =>
        utc.ToLocalTime().ToString(format, CultureInfo.InvariantCulture);

    public static string Stamp(DateTimeOffset utc, string format = "yyyy-MM-dd HH:mm:ss.FFFFFFF")
    {
        var local = utc.ToLocalTime();
        string offset = local.ToString("zzz", CultureInfo.InvariantCulture);
        if (offset.EndsWith(":00", StringComparison.Ordinal)) offset = offset[..^3];
        if (offset[1] == '0') offset = offset.Remove(1, 1);
        return $"{Text(utc, format)} UTC{offset}";
    }
}
