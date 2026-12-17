using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Trades;
using PersonalTradingJournal.Desktop.ViewModels.Calendar;
using PersonalTradingJournal.Domain.Trades;

namespace PersonalTradingJournal.Desktop.ViewModels.Journals;

public sealed partial class JournalTradeContextViewModel
{
    private readonly ITradeDetailReader? _detailReader;
    private CancellationTokenSource? _detailRequest;

    public IAsyncRelayCommand<CalendarTradePresentation> ViewTradeCommand { get; }
    public IRelayCommand CloseTradeCommand { get; }
    public CalendarTradePresentation? DetailRow { get; private set; }
    public TradeDetail? Detail { get; private set; }
    public bool IsDetailOpen => DetailRow is not null;
    public bool IsDetailLoading => _detailRequest is not null;
    public string? DetailError { get; private set; }

    private bool CanViewTrade(CalendarTradePresentation? row) =>
        _active && HasResult && !IsDetailOpen && _detailReader is not null && row is not null;

    private async Task ViewTradeAsync(CalendarTradePresentation? row)
    {
        if (row is null || _detailReader is null || !CanViewTrade(row) || !Rows.Contains(row)) return;
        using var request = new CancellationTokenSource();
        _detailRequest = request;
        DetailRow = row;
        NotifyDetail();
        try
        {
            TradeListItem trade = row.Trade;
            var detail = await Task.Run(() => _detailReader.GetByIdAsync(trade.Id, request.Token), request.Token);
            // Closing, refreshing or switching scope invalidates even a reader that ignores cancellation.
            if (_detailRequest != request) return;
            if (detail is not { Status: TradeStatus.Closed } || detail.Id != trade.Id ||
                detail.TradingAccountId != trade.TradingAccountId || detail.InstrumentId != trade.InstrumentId ||
                detail.ClosedAtUtc != trade.ClosedAtUtc)
                DetailError = "This Trade changed or is no longer available. Return to Journal and refresh Trades.";
            else
                Detail = detail;
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception)
        {
            if (_detailRequest == request)
                DetailError = "Trade Details could not be loaded. Return to Journal and select View to retry.";
        }
        finally
        {
            if (_detailRequest == request)
            {
                _detailRequest = null;
                NotifyDetail();
            }
        }
    }

    private void CloseTrade()
    {
        if (!IsDetailOpen) return;
        var request = _detailRequest;
        _detailRequest = null;
        request?.Cancel();
        DetailRow = null;
        Detail = null;
        DetailError = null;
        NotifyDetail();
    }

    private void NotifyDetail()
    {
        CloseTradeCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(DetailRow));
        OnPropertyChanged(nameof(Detail));
        OnPropertyChanged(nameof(IsDetailOpen));
        OnPropertyChanged(nameof(IsDetailLoading));
        OnPropertyChanged(nameof(DetailError));
        ViewTradeCommand.NotifyCanExecuteChanged();
    }
}
