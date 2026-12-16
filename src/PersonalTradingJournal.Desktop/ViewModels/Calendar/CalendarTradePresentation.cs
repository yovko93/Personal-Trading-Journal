using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using PersonalTradingJournal.Application.Calendar;
using PersonalTradingJournal.Desktop.ViewModels.Trades;
using PersonalTradingJournal.Application.Common.Time;
using PersonalTradingJournal.Application.Trades;

namespace PersonalTradingJournal.Desktop.ViewModels.Calendar;

public enum ClosingTimeDisplay { FullPrecision, WholeSeconds, DateAndWholeSeconds }

/// <summary>Formatting only, over the selected day's authoritative browse row.</summary>
public sealed class CalendarTradePresentation(TradeListItem trade, CalendarTradeClassification? classification = null,
    CalendarTradeReferenceState? references = null, ClosingTimeDisplay timeDisplay = ClosingTimeDisplay.FullPrecision) : ObservableObject
{
    public TradeListItem Trade { get; } = trade;
    public string AccountText => references is null ? Trade.TradingAccountName
        : references.AccountIsActive is null ? "Unavailable Account"
        : ReferenceName(Trade.TradingAccountName, references.AccountIsActive, "Account");
    public string InstrumentText => references is null ? Trade.InstrumentSymbol
        : references.InstrumentIsActive is null ? "Unavailable Instrument"
        : ReferenceName(Trade.InstrumentSymbol, references.InstrumentIsActive, "Instrument");
    public string ClosingTime => Trade.ClosedAtUtc is { } closed
        ? TradingTimePolicy.ConvertUtcToTradingTime(closed).ToString(timeDisplay switch
        {
            ClosingTimeDisplay.DateAndWholeSeconds => "yyyy-MM-dd\nHH:mm:ss",
            ClosingTimeDisplay.WholeSeconds => "HH:mm:ss",
            _ => "HH:mm:ss.FFFFFFF"
        }, CalendarDateFormat.Current) : "—";
    public string ClosingTimeDescription => Trade.ClosedAtUtc is { } closed
        ? CalendarDateFormat.FormatClosingTime(closed, timeDisplay)
        : "Closing time unavailable";
    public string SetupText => classification?.SetupId is null ? "None assigned"
        : classification.SetupName ?? "Unavailable Setup";
    public string MistakesText => classification?.Mistakes.Count > 0
        ? string.Join(", ", classification.Mistakes.Select(m => m.Name ?? "Unavailable Mistake")) : "None assigned";
    private static string ReferenceName(string? name, bool? active, string kind) => name is null
        ? $"Unavailable {kind}" : name + (active == false ? " (inactive)" : "");
    private bool _isExpanded;
    public bool IsExpanded { get => _isExpanded; internal set => SetProperty(ref _isExpanded, value); }
    public TradesViewModel? Editor { get; internal set; }
    public string SizeText => Trade.Size.ToString("0.############################", CultureInfo.CurrentCulture);
    public decimal? Amount => Trade.EffectiveNet.Value;
    public bool IsEstimated => Trade.EffectiveNet.IsEstimated;
    public string AmountText => Amount is { } amount
        ? $"{amount.ToString("N2", CultureInfo.CurrentCulture)} {Trade.Currency}" : $"— {Trade.Currency}";
    public string NetDescription => $"{(Amount is { } value ? value.ToString(CultureInfo.CurrentCulture) : "P&L unavailable")} {Trade.Currency}. " +
        (IsEstimated ? "Estimated Net — commission/fees unknown; Gross is used."
            : Amount.HasValue ? "Verified Net P&L." : "Gross and Net economics unavailable.");
    public string AccessibleName => $"{ClosingTimeDescription}; {InstrumentText}; {AccountText}; " +
        $"{Trade.Direction}; Size {SizeText}; {NetDescription}; Setup: {SetupText}; Trading Mistakes: {MistakesText}";
}
