using System.Globalization;

namespace PersonalTradingJournal.Infrastructure.Imports.Csv;

internal static class ExactCsvDecimal
{
    internal static bool TryParse(string text, out decimal value)
    {
        if (!decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out value))
        {
            return false;
        }

        // Decimal.TryParse can silently round over-precise values (including a
        // tiny nonzero amount to zero). Reject those instead of changing source facts.
        bool negative = text.StartsWith('-');
        string magnitude = text.TrimStart('+', '-');
        if (magnitude.Contains('.'))
        {
            magnitude = magnitude.TrimEnd('0').TrimEnd('.');
        }

        magnitude = magnitude.TrimStart('0');
        if (magnitude.StartsWith('.'))
        {
            magnitude = "0" + magnitude;
        }

        if (magnitude.Length == 0)
        {
            magnitude = "0";
        }

        string canonical = negative && magnitude != "0" ? "-" + magnitude : magnitude;
        return canonical == value.ToString("0.############################", CultureInfo.InvariantCulture);
    }
}
