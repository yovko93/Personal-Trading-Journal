using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace PersonalTradingJournal.Desktop.ViewModels.DailyReview;

/// <summary>Short, navigable source rows for a saved day. The full citations remain on the statements.</summary>
public sealed class DaySources : ObservableObject
{
    private const int PageSize = 4;
    private int _page;
    private readonly ReviewCitation[] _rows;

    internal DaySources(IReadOnlyList<ReviewText> statements, ReviewEvidencePresentation evidence)
    {
        var citations = statements.SelectMany(s => s.Citations).ToArray();
        var savedTrades = evidence.Trades.ToDictionary(t => t.Id);
        // A trade, its executions and its Playbook captures share one navigation target.
        // Rank the saved net impact within each currency, never across currencies.
        var trades = citations.Where(c => c.HasTrade).DistinctBy(c => c.Trade!.Id)
            .Select(c =>
            {
                var trade = savedTrades[c.Trade!.Id] with { CanNavigate = true };
                return new ReviewCitation($"{trade.Heading} · {trade.Context}", Trade: trade);
            })
            .GroupBy(c => c.Trade!.Source.PricingCurrency)
            .SelectMany(group => group.OrderByDescending(c => c.Net is decimal net ? Math.Abs(net) : (decimal?)null));
        var journals = citations.Where(c => c.HasJournal).DistinctBy(c => c.Journal!.Source.JournalId);
        var plans = citations.Where(c => c.HasPreparation).DistinctBy(c => c.Preparation!.Id);
        var playbooks = citations.Where(c => c.HasPlaybook).DistinctBy(c => (c.Trade?.Id, c.CapturedPlaybook))
            .Select(c => c with { Trade = null });
        _rows = [.. trades, .. journals, .. plans, .. playbooks];
        PreviousCommand = new RelayCommand(() => Move(-1), () => _page > 0);
        NextCommand = new RelayCommand(() => Move(1), () => _page + 1 < Pages);
    }

    private int Pages => (_rows.Length + PageSize - 1) / PageSize;
    public bool HasSources => _rows.Length > 0;
    public bool HasPages => Pages > 1;
    public string PageLabel => HasPages ? $"{_page + 1} / {Pages}" : "";
    public IEnumerable<ReviewCitation> Rows => _rows.Skip(_page * PageSize).Take(PageSize);
    public IRelayCommand PreviousCommand { get; }
    public IRelayCommand NextCommand { get; }

    private void Move(int offset)
    {
        if (_page + offset < 0 || _page + offset >= Pages) return;
        _page += offset;
        OnPropertyChanged(nameof(Rows));
        OnPropertyChanged(nameof(PageLabel));
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
    }
}
