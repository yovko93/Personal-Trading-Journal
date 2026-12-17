using System.Globalization;

namespace PersonalTradingJournal.Infrastructure.Imports.Csv;

internal static class ExactCsvDecimal
{
    // Callers handle currency markers and signs. Validate groups before removing any commas.
    internal static bool TryParseCurrencyMagnitude(string text, out decimal value)
    {
        value = 0m;
        return HasValidInvariantCurrencyNumberSyntax(text) &&
               TryParse(text.Replace(",", "", StringComparison.Ordinal), out value);
    }

    private static bool HasValidInvariantCurrencyNumberSyntax(string value)
    {
        string[] decimalParts = value.Split('.');
        if (decimalParts.Length > 2 ||
            decimalParts[0].Length == 0 ||
            (decimalParts.Length == 2 &&
             (decimalParts[1].Length == 0 || !decimalParts[1].All(char.IsAsciiDigit))))
        {
            return false;
        }

        string[] integerGroups = decimalParts[0].Split(',');
        if (integerGroups.Length == 1)
        {
            return integerGroups[0].All(char.IsAsciiDigit);
        }

        return integerGroups[0].Length is >= 1 and <= 3 &&
               integerGroups[0].All(char.IsAsciiDigit) &&
               integerGroups.Skip(1).All(group =>
                   group.Length == 3 && group.All(char.IsAsciiDigit));
    }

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
