namespace PersonalTradingJournal.Application.Imports;

internal sealed record MicroIndexProfile(string Symbol, string DisplayName, decimal TickValue)
{
    internal const string Unsupported = "MNQ and MES require quarterly expiries (H/M/U/Z) and trading from the May 2019 launch. Check the original contract and dates.";
    // The first May 6 trading session starts on the preceding evening in the US.
    internal static readonly DateTime FirstSession = new(2019, 5, 5, 22, 0, 0, DateTimeKind.Utc);
    internal static readonly DateTime FirstSofiaSession = Common.Time.TradingTimePolicy.ConvertUtcToLocal(
        new DateTimeOffset(FirstSession), Common.Time.TradingTimePolicy.TradovateSourceTimeZoneId).DateTime;
    internal string Exchange => "CME";
    internal string Currency => "USD";
    internal decimal TickSize => 0.25m;
    internal decimal PointValue => TickValue / TickSize;
    internal string MetadataSource => "CME Group Micro E-mini equity index specifications https://www.cmegroup.com/articles/faqs/micro-e-mini-equity-index-futures-frequently-asked-questions.html";

    internal static MicroIndexProfile? ForCanonicalSymbol(string symbol) => symbol switch
    {
        "MNQ" => new(symbol, "Micro E-mini Nasdaq-100", 0.50m),
        "MES" => new(symbol, "Micro E-mini S&P 500", 1.25m),
        _ => null
    };

    internal bool SupportsContract(string contract)
    {
        char month = char.ToUpperInvariant(contract[Symbol.Length]);
        var year = contract.AsSpan(Symbol.Length + 1);
        // Preserve one-digit historical year codes without guessing the decade.
        return "HMUZ".Contains(month) && (year.Length == 1 ||
            (int.TryParse(year, out int yy) && (yy > 19 || yy == 19 && month != 'H')));
    }
}
