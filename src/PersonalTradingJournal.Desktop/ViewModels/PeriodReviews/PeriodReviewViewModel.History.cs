using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.PeriodReviews;
using PersonalTradingJournal.Application.PeriodReviews.Coaching;
using PersonalTradingJournal.Desktop.ViewModels.DailyReview;

namespace PersonalTradingJournal.Desktop.ViewModels.PeriodReviews;

public sealed partial class PeriodReviewViewModel
{
    // Keep archive pages separate from the exact selection used for insights and personal goals.
    private PeriodReviewHistoryPage? _archivePage;
    private IReadOnlyList<PeriodHistoryRow> _archiveRows = [];
    private bool _allReports;
    private string? _archiveError;
    internal ManualReviewViewModel? OtherPeriodEditor { get; set; }
    public IAsyncRelayCommand HistoryCommand { get; private set; } = null!;
    public IAsyncRelayCommand AllReportsCommand { get; private set; } = null!;
    public IRelayCommand SelectionCommand { get; private set; } = null!;
    public bool AllReports => _historyOpen && _allReports;
    public bool SelectionOnly => !AllReports;
    public bool LoadingArchive { get; private set; }
    private PeriodReviewHistoryPage? DisplayedPage => AllReports ? _archivePage : _historyPage;
    public IReadOnlyList<PeriodHistoryRow> DisplayedHistory => AllReports ? _archiveRows : History;
    public string HistoryLabel => "Saved reports";
    public string HistoryHeading => DisplayedPage is { } page ? $"Saved reports ({page.TotalCount})" : HistoryLabel;
    public string HistoryFilter => AllReports ? "All weeks, months and accounts" : $"{PeriodLabel} · {_account.Label}";
    public string? DisplayedHistoryError => AllReports ? _archiveError : HistoryError;
    public string EmptyHistory => IsLoading || DisplayedHistoryError is not null || DisplayedPage?.TotalCount != 0
        ? "" : AllReports ? "No weekly or monthly reports saved yet." : "No report for this selection. Try All reports.";
    public bool ShowHistoryPaging => DisplayedPage is { HasPrevious: true } or { HasNext: true };
    public string HistoryPageLabel => DisplayedPage is { } page ? $"Page {page.Page} of {(page.TotalCount + 9L) / 10}" : "";

    private void InitializeHistory()
    {
        HistoryCommand = new AsyncRelayCommand(() =>
        {
            _historyOpen = true;
            if (_historyPage?.TotalCount is not > 0) return LoadArchiveAsync(1);
            ShowSelection();
            return Task.CompletedTask;
        }, () => !IsBusy);
        AllReportsCommand = new AsyncRelayCommand(() => LoadArchiveAsync(1), () => !IsBusy);
        SelectionCommand = new RelayCommand(ShowSelection, () => !IsBusy && Query is not null);
    }

    private void ShowSelection()
    {
        ClearDetail();
        _allReports = false;
        Message = null;
        Notify();
    }

    private async Task LoadArchiveAsync(int page)
    {
        if (!_active || !_historyOpen) return;
        ClearDetail();
        long detail = _detailVersion;
        using var cts = new CancellationTokenSource();
        _detail = cts;
        LoadingArchive = _allReports = true;
        Message = _archiveError = null;
        _archivePage = null;
        _archiveRows = [];
        Notify();
        var period = Query ?? new PeriodReviewQuery(Kind, Today);
        Task<PeriodReviewHistoryPage> Read(int number) => Task.Run(() =>
            _history.BrowseAsync(new(period, number, 10) { AllReports = true }, cts.Token), cts.Token);
        try
        {
            var result = await Read(page);
            if (result.Items.Count == 0 && page > 1)
                result = await Read(Math.Max(1, (int)((result.TotalCount + 9L) / 10)));
            if (detail != _detailVersion || !_active || !AllReports) return;
            _archivePage = result;
            _archiveRows = result.Items.Select(s => new PeriodHistoryRow(s)).ToArray();
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
        catch (Exception)
        {
            if (detail == _detailVersion) _archiveError = "Could not load saved reports. Choose All reports to retry.";
        }
        finally
        {
            if (detail == _detailVersion)
            {
                _detail = null;
                LoadingArchive = false;
                Notify();
            }
        }
    }
}
