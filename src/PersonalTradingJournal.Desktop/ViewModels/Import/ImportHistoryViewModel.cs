using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Imports;
using PersonalTradingJournal.Desktop.Dialogs;
using PersonalTradingJournal.Desktop.Formatting;

namespace PersonalTradingJournal.Desktop.ViewModels.Import;

public sealed record HistoryRow(string Label, string Details, ImportBatch? Batch = null, Guid? TradeId = null)
{
    public bool CanOpen => Batch is not null || TradeId.HasValue;
    public string Action => Batch is not null ? "Details" : TradeId.HasValue ? "Open trade" : "Deleted";
}

public sealed record HistoryPage(ImportBatch? Batch, int Offset, IReadOnlyList<HistoryRow> Rows, int TotalCount)
{
    public bool IsDetail => Batch is not null;
    public bool HasPrevious => Offset > 0;
    public bool More => Rows.Count > 0 && Offset + Rows.Count < TotalCount;
    public string Range
    {
        get
        {
            string unit = IsDetail ? "trade" : "import";
            string total = $"{TotalCount} {unit}{(TotalCount == 1 ? "" : "s")}";
            if (Rows.Count == 0 || TotalCount == 1) return total;
            string range = Rows.Count == 1 ? $"{Offset + 1}" : $"{Offset + 1}–{Offset + Rows.Count}";
            return $"{range} of {total}";
        }
    }
    public string? Heading => Batch is null ? null : $"{Title(Batch)}\n{Counts(Batch)}";
    public string? Fingerprints => Batch is null ? null :
        $"{(Batch.Provider == "Tradovate" ? "Prepared Performance" : "CSV")} SHA-256  {Batch.SourceSha256}" +
        (Batch.FillsSha256 is null ? "" : $"\nFills SHA-256  {Batch.FillsSha256}\nCash History SHA-256  {Batch.CashSha256}");

    internal static string Title(ImportBatch b) =>
        $"{TradingTimestampFormatter.FormatNewYork(b.ImportedAtUtc, TradingTimestampFormatter.SecondsClockFormat, CultureInfo.InvariantCulture)}  ·  {b.Provider}  ·  {b.AccountName}";

    internal static string Counts(ImportBatch b) =>
        $"{b.Mode}  ·  {b.Status}  ·  {b.Imported} new  ·  {b.Updated} updated  ·  {b.Skipped} skipped  ·  {b.CreatedInstruments} instruments created";
}

public sealed class ImportHistoryViewModel : ObservableObject
{
    private const int PageSize = 5;
    private readonly IImportHistory? _history;
    private readonly IDialogService _dialogs;
    private readonly Func<Guid, Task> _open;
    private CancellationTokenSource? _pending;
    private int _listOffset;
    private bool _visible;
    private HistoryPage? _page;
    private string? _message;

    internal ImportHistoryViewModel(IImportHistory? history, IDialogService dialogs, Func<Guid, Task> open)
    {
        _history = history;
        _dialogs = dialogs;
        _open = open;
        ToggleCommand = new AsyncRelayCommand(ToggleAsync, () => history is not null);
        PreviousCommand = new AsyncRelayCommand(() => MoveAsync(-PageSize));
        NextCommand = new AsyncRelayCommand(() => MoveAsync(PageSize));
        BackCommand = new AsyncRelayCommand(() => LoadAsync(null, _listOffset));
        ShowCommand = new AsyncRelayCommand<HistoryRow>(ShowAsync);
        ForgetCommand = new AsyncRelayCommand(ForgetAsync);
    }

    public IAsyncRelayCommand ToggleCommand { get; }
    public IAsyncRelayCommand PreviousCommand { get; }
    public IAsyncRelayCommand NextCommand { get; }
    public IAsyncRelayCommand BackCommand { get; }
    public IAsyncRelayCommand<HistoryRow> ShowCommand { get; }
    public IAsyncRelayCommand ForgetCommand { get; }

    public bool Visible
    {
        get => _visible;
        private set { if (SetProperty(ref _visible, value)) OnPropertyChanged(nameof(ToggleLabel)); }
    }
    public string ToggleLabel => Visible ? "Hide history" : "Import history";
    public HistoryPage? Page { get => _page; private set => SetProperty(ref _page, value); }
    public string? Message { get => _message; private set => SetProperty(ref _message, value); }

    internal void Close()
    {
        Visible = false;
        _pending?.Cancel();
        Page = null;
        Message = null;
    }

    internal Task RefreshAsync() => Visible ? LoadAsync(null, 0) : Task.CompletedTask;

    private Task ToggleAsync()
    {
        if (Visible) Close();
        else Visible = true;
        return RefreshAsync();
    }

    private Task MoveAsync(int delta) =>
        Page is { } page && (delta < 0 ? page.HasPrevious : page.More)
            ? LoadAsync(page.Batch, page.Offset + delta) : Task.CompletedTask;

    private Task ShowAsync(HistoryRow? row)
    {
        if (row is null || Page?.Rows.Contains(row) != true) return Task.CompletedTask;
        if (row.Batch is not null) return LoadAsync(row.Batch, 0);
        return row.TradeId is { } id ? _open(id) : Task.CompletedTask;
    }

    private async Task ForgetAsync()
    {
        if (_history is null || Page?.Batch is not { } batch) return;
        if (!_dialogs.Confirm(new ConfirmationDialogRequest("Forget this import?",
            $"{HistoryPage.Title(batch)}\n\nRemove only this history entry and its links. Trades, costs and duplicate detection stay unchanged. Existing backups and exports keep their copies.",
            "Forget import", isDestructive: true)) || Page?.Batch != batch) return;
        try
        {
            await _history.ForgetAsync(batch.Id);
            await RefreshAsync();
        }
        catch (Exception)
        {
            if (Page?.Batch == batch) Message = "Could not remove the history entry. Reopen history to check it.";
        }
    }

    private async Task LoadAsync(ImportBatch? batch, int offset)
    {
        if (!Visible || _history is null) return;
        _pending?.Cancel();
        using var request = new CancellationTokenSource();
        _pending = request;
        Page = null;
        Message = "Loading history…";
        try
        {
            HistoryRow[] rows;
            int total;
            if (batch is null)
            {
                var page = await _history.ReadAsync(offset, PageSize, request.Token);
                if (offset > 0 && offset >= page.TotalCount)
                {
                    offset = 0;
                    page = await _history.ReadAsync(offset, PageSize, request.Token);
                }
                total = page.TotalCount;
                rows = page.Items.Select(b => new HistoryRow(HistoryPage.Title(b), HistoryPage.Counts(b), b)).ToArray();
            }
            else
            {
                var links = await _history.ReadTradesAsync(batch.Id, offset, PageSize, request.Token);
                total = batch.Imported + batch.Updated;
                rows = links.Select(t => new HistoryRow($"{t.Position}. {t.Action}",
                    t.TradeId?.ToString() ?? "Trade deleted", TradeId: t.TradeId)).ToArray();
            }
            if (request.IsCancellationRequested) return;
            if (batch is null) _listOffset = offset;
            Page = new(batch, offset, rows, total);
            Message = null;
        }
        catch (Exception)
        {
            if (!request.IsCancellationRequested) Message = "Could not load import history. Close and reopen it to retry.";
        }
        finally
        {
            if (_pending == request) _pending = null;
        }
    }
}
