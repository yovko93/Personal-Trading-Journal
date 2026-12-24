using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.TradingPlans;

namespace PersonalTradingJournal.Desktop.ViewModels.TradingPlans;

public sealed record PrincipleRow(int Number, DailyTradingPrinciple Value)
{
    public string Text => Value.Text;
    public bool Editing { get; init; }
    public bool Reading => !Editing;
}

/// <summary>Retained global editor. No Plan dirty tracking, snapshots, or review navigation.</summary>
public sealed class DailyTradingPrinciplesViewModel : ObservableObject, IDisposable
{
    private readonly IDailyTradingPrincipleStore? _store;
    private DailyTradingPrinciples _snapshot = new(0, []);
    private string _input = "", _error = "";
    private bool _busy, _loaded, _disposed;
    private CancellationTokenSource? _operation;
    private Task _completion = Task.CompletedTask;
    public DailyTradingPrinciplesViewModel(IDailyTradingPrincipleStore? store)
    {
        _store = store;
        ToggleListCommand = new RelayCommand(() => ShowAll = !ShowAll);
        BeginAddCommand = new RelayCommand(() => IsAdding = true, () => CanWrite && !IsEditing);
        CancelAddCommand = new RelayCommand(() => { IsAdding = false; Error = ""; }, () => CanWrite);
        EditCommand = new RelayCommand<PrincipleRow>(BeginEdit, row => CanWrite && !IsEditing && row is not null);
        CancelEditCommand = new RelayCommand(FinishEdit, () => CanWrite && IsEditing);
        UpdateCommand = new AsyncRelayCommand(() => CanUpdate ? RunWrite(null) : Task.CompletedTask, () => CanUpdate);
        AddCommand = new AsyncRelayCommand(() => IsEditing ? Task.CompletedTask : RunWrite(null), () => CanWrite && !IsEditing);
        RemoveCommand = new AsyncRelayCommand<PrincipleRow>(row => row is not null && CanRemove(row) ? RunWrite(row.Value.Id) : Task.CompletedTask, CanRemove);
        ReloadCommand = new AsyncRelayCommand(() => LoadAsync(true), () => !IsBusy && !_disposed && _store is not null);
        CancelCommand = new RelayCommand(() => _operation?.Cancel(), () => IsBusy);
    }
    private PrincipleRow? _editing;
    private bool _showAll, _adding;
    private string _editText = "";
    public string EditText
    {
        get => _editText;
        set { if (SetProperty(ref _editText, value) && DailyTradingPrincipleLimits.IsValid(value)) Error = ""; }
    }
    public bool IsAdding
    {
        get => _adding;
        set { if (SetProperty(ref _adding, value)) OnPropertyChanged(nameof(ShowAddButton)); }
    }
    public bool ShowAddButton => !IsAdding && !IsEditing;
    public bool IsEditing => _editing is not null;
    public Guid? EditingId => _editing?.Value.Id;
    public Guid? ReturnFocusId { get; private set; }
    public bool CanUpdate => CanWrite && IsEditing && Rows.Any(r => r.Value.Id == EditingId);
    public bool ShowAll
    {
        get => _showAll;
        set { if (SetProperty(ref _showAll, value)) RefreshRows(); }
    }
    public string ShowLabel => ShowAll ? "Show less" : $"Show all ({Rows.Count})";
    public bool CanExpandList => Rows.Count > 3 && !IsEditing;
    public IReadOnlyList<PrincipleRow> VisibleRows { get; private set; } = [];
    public IRelayCommand ToggleListCommand { get; }
    public IRelayCommand BeginAddCommand { get; }
    public IRelayCommand CancelAddCommand { get; }
    public IRelayCommand<PrincipleRow> EditCommand { get; }
    public IRelayCommand CancelEditCommand { get; }
    public IAsyncRelayCommand UpdateCommand { get; }
    private bool CanRemove(PrincipleRow? row) =>
        row is not null && CanWrite && (!IsEditing || CanUpdate && row.Value.Id == EditingId);

    private void BeginEdit(PrincipleRow? row)
    {
        if (row is null || IsEditing || !CanWrite || !Rows.Contains(row)) return;
        _editing = row;
        IsAdding = false;
        EditText = row.Text;
        Error = "";
        Report("");
        RefreshRows();
        Notify();
        OnPropertyChanged(nameof(EditingId));
    }
    private void FinishEdit()
    {
        if (_editing is null) return;
        ReturnFocusId = _editing.Value.Id;
        _editing = null;
        EditText = "";
        Error = "";
        Report("");
        RefreshRows();
        Notify();
        OnPropertyChanged(nameof(EditingId));
    }
    private void RefreshRows()
    {
        var visible = Rows.Where(r => ShowAll || r.Number <= 3 || r.Value.Id == EditingId)
            .Select(r => r.Value.Id == EditingId ? r with { Editing = true } : r).ToList();
        if (_editing is { } missing && !visible.Any(r => r.Editing))
            visible.Add(missing with { Editing = true });
        VisibleRows = visible;
        OnPropertyChanged(nameof(VisibleRows));
        OnPropertyChanged(nameof(ShowLabel));
        OnPropertyChanged(nameof(CanExpandList));
        OnPropertyChanged(nameof(ShowAddButton));
        OnPropertyChanged(nameof(IsEditing));
    }
    public bool IsExpanded { get => _expanded; set => SetProperty(ref _expanded, value); }
    private bool _expanded = true;
    public string Input { get => _input; set { if (SetProperty(ref _input, value) && DailyTradingPrincipleLimits.IsValid(value)) Error = ""; } }
    public string Error { get => _error; private set { SetProperty(ref _error, value); OnPropertyChanged(nameof(HasError)); } }
    public int ValidationAttempt { get; private set; }
    public bool HasError => Error.Length != 0;
    public bool IsBusy => _busy;
    public bool CanWrite => _loaded && !_busy && !_disposed && _store is not null;
    public IReadOnlyList<PrincipleRow> Rows { get; private set; } = [];
    public PlanNotice Notice { get; private set; } = new("", PlanNoticeKind.Info);
    public IAsyncRelayCommand AddCommand { get; }
    public IAsyncRelayCommand<PrincipleRow> RemoveCommand { get; }
    public IAsyncRelayCommand ReloadCommand { get; }
    public IRelayCommand CancelCommand { get; }
    public Task LoadAsync(bool refresh = false)
    {
        if (_disposed || _busy || _store is null || _loaded && !refresh) return _completion;
        return _completion = LoadCore();
    }
    private async Task LoadCore()
    {
        using var ct = Begin();
        try { var data = await Task.Run(() => _store!.ReadAsync(ct.Token), ct.Token); ct.Token.ThrowIfCancellationRequested(); Publish(data); if (IsEditing) ReportConflict(); else Report(""); }
        catch (OperationCanceledException) { Report("Principles loading cancelled. Your input is retained; reload principles to try again."); }
        catch (Exception) { Report("Daily Trading Principles could not be loaded. Your input is retained; reload principles to try again.", PlanNoticeKind.Error); }
        finally { End(); }
    }
    private Task RunWrite(Guid? remove)
    {
        if (!CanWrite) return Task.CompletedTask;
        if (remove is null && IsEditing && !CanUpdate) return Task.CompletedTask;
        if (remove is null && !DailyTradingPrincipleLimits.IsValid(IsEditing ? EditText : Input))
        { if (!IsEditing) IsAdding = true; Error = "Enter a principle of 1–500 characters, not just whitespace."; IsExpanded = true; ValidationAttempt++; OnPropertyChanged(nameof(ValidationAttempt)); return Task.CompletedTask; }
        return _completion = WriteCore(remove);
    }
    private async Task WriteCore(Guid? remove)
    {
        var update = EditingId;
        string entered = IsEditing ? EditText : Input;
        long version = _snapshot.Version;
        using var ct = Begin();
        try
        {
            var result = await Task.Run(() => remove is { } id ? _store!.RemoveAsync(id, version, ct.Token) :
                update is { } target ? _store!.UpdateAsync(target, entered, version, ct.Token) :
                _store!.AddAsync(entered, version, ct.Token), ct.Token);
            if (result is { Status: PrincipleWriteStatus.Success, Snapshot: { } saved })
            {
                if (remove is null && update is null && saved.Entries.Count > 3) _showAll = true;
                Publish(saved);
                if (update is not null) FinishEdit();
                else if (remove is null && Input == entered) { Input = ""; IsAdding = false; }
                Error = "";
                Report("");
            }
            else if (result.Status == PrincipleWriteStatus.Conflict)
            {
                // Refresh only the independent list; never discard unsubmitted input or repeat the write.
                Publish(await Task.Run(() => _store!.ReadAsync(ct.Token), ct.Token));
                ReportConflict();
            }
            else Report(result.Status == PrincipleWriteStatus.Cancelled ? "Principle change cancelled; input retained." :
                result.Status == PrincipleWriteStatus.Invalid ? "The principle is invalid or the 1,000-entry list limit was reached. Input retained." :
                "Principle change could not be saved. Input retained; reload principles to check the saved list.",
                result.Status == PrincipleWriteStatus.Cancelled ? PlanNoticeKind.Info : PlanNoticeKind.Error);
        }
        catch (OperationCanceledException) { Report("Principle change cancelled; input retained."); }
        catch (Exception) { Report("Principle change could not be verified. Input retained; reload principles to check the saved list.", PlanNoticeKind.Error); }
        finally { End(); }
    }
    private void ReportConflict()
    {
        if (EditingId is not { } id)
        {
            Report("Principles changed elsewhere. The saved list was reloaded; your input is retained. Review it before trying again.", PlanNoticeKind.Warning);
            return;
        }
        var current = Rows.FirstOrDefault(r => r.Value.Id == id);
        Report(current is null
            ? "This principle was removed elsewhere. Your text is retained. Copy it before cancelling."
            : $"Principles changed elsewhere. Review before retrying. Current saved text: {current.Text}", PlanNoticeKind.Warning);
    }
    private CancellationTokenSource Begin() { _operation = new(); _busy = true; Notify(); return _operation; }
    private void End() { _operation = null; _busy = false; Notify(); }
    private void Publish(DailyTradingPrinciples data)
    { _snapshot = data; _loaded = true; Rows = data.Entries.Select((v, i) => new PrincipleRow(i + 1, v)).ToArray(); OnPropertyChanged(nameof(Rows)); RefreshRows(); }
    private void Report(string text, PlanNoticeKind kind = PlanNoticeKind.Info) { Notice = new(text, kind); OnPropertyChanged(nameof(Notice)); }
    private void Notify()
    {
        OnPropertyChanged(nameof(IsBusy)); OnPropertyChanged(nameof(CanWrite));
        OnPropertyChanged(nameof(CanUpdate));
        BeginAddCommand.NotifyCanExecuteChanged(); CancelAddCommand.NotifyCanExecuteChanged();
        EditCommand.NotifyCanExecuteChanged(); UpdateCommand.NotifyCanExecuteChanged(); CancelEditCommand.NotifyCanExecuteChanged();
        AddCommand.NotifyCanExecuteChanged(); RemoveCommand.NotifyCanExecuteChanged(); ReloadCommand.NotifyCanExecuteChanged(); CancelCommand.NotifyCanExecuteChanged();
    }
    public async Task CancelAsync() { _operation?.Cancel(); await _completion; }
    public void Dispose() { _disposed = true; _operation?.Cancel(); }
}
