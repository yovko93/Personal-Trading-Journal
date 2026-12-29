using System.Globalization;
using System.Runtime.CompilerServices;
using PersonalTradingJournal.Application.Calendar;
using PersonalTradingJournal.Desktop.Formatting;

namespace PersonalTradingJournal.Desktop.ViewModels.Calendar;

internal static class CalendarDateFormat
{
    private static readonly ConditionalWeakTable<CultureInfo, DateTimeFormatInfo> GregorianFormats = new();

    internal static string SessionRange(TradingCalendarDayQuery query)
    {
        var from = query.ClosedFromUtc.ToLocalTime();
        var end = query.ClosedBeforeUtc.ToLocalTime();
        string start = query.ClosedFromUtc == DateTimeOffset.MinValue ? "Start" : from.ToString("dd MMM HH:mm", Current);
        return $"{start} – {end.ToString("dd MMM HH:mm", Current)} · Local time";
    }

    internal static string FormatClosingTime(DateTimeOffset closedAtUtc, ClosingTimeDisplay display = ClosingTimeDisplay.FullPrecision) =>
        TradingTimestampFormatter.FormatLocal(closedAtUtc, display == ClosingTimeDisplay.FullPrecision
            ? TradingTimestampFormatter.DefaultClockFormat : TradingTimestampFormatter.SecondsClockFormat, Current);

    // Grid dates and the numeric year input are Gregorian; keep the regional month and weekday names.
    internal static DateTimeFormatInfo Current
    {
        get
        {
            var culture = CultureInfo.CurrentCulture;
            if (culture.DateTimeFormat.Calendar is GregorianCalendar) return culture.DateTimeFormat;
            return GregorianFormats.GetValue(culture, static region =>
            {
                var calendar = region.OptionalCalendars.OfType<GregorianCalendar>().FirstOrDefault();
                if (calendar is null) return DateTimeFormatInfo.InvariantInfo;
                var format = (DateTimeFormatInfo)region.DateTimeFormat.Clone();
                format.Calendar = calendar;
                return DateTimeFormatInfo.ReadOnly(format);
            });
        }
    }
}
