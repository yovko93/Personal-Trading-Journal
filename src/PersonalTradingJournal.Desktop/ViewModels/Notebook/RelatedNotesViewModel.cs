using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Notebook;
using PersonalTradingJournal.Domain.Notebook;

namespace PersonalTradingJournal.Desktop.ViewModels.Notebook;

public sealed class RelatedNotesViewModel : ObservableObject
{
    private readonly INotebookService _service;
    private readonly NotebookTargetKind _kind;
    private readonly Func<bool> _hasPendingChanges;
    private NotebookLink? _target;
    private CancellationTokenSource? _read;
    private string? _cursor;
    private string _message = "";
    private IReadOnlyList<NotebookListItem> _notes = [];

    internal RelatedNotesViewModel(INotebookService service, NotebookTargetKind kind, Func<bool> hasPendingChanges,
        Func<NotebookLink, Guid?, Task> navigate)
    {
        _service = service;
        _kind = kind;
        _hasPendingChanges = hasPendingChanges;
        CreateCommand = new(() => _target is { } target ? navigate(target, null) : Task.CompletedTask, () => CanNavigate);
        OpenCommand = new(item => item is not null && Notes.Contains(item) && _target is { } target
            ? navigate(target, item.Id) : Task.CompletedTask, item => item is not null && CanNavigate);
        MoreCommand = new(() => LoadAsync(true));
    }

    public AsyncRelayCommand CreateCommand { get; }
    public AsyncRelayCommand<NotebookListItem> OpenCommand { get; }
    public AsyncRelayCommand MoreCommand { get; }
    public IReadOnlyList<NotebookListItem> Notes { get => _notes; private set => SetProperty(ref _notes, value); }
    public string Message
    {
        get => _hasPendingChanges() ? "Save or cancel the current changes before opening Notebook." : _message;
        private set => SetProperty(ref _message, value);
    }
    public bool HasMore => _cursor is not null;
    public Task LoadTask { get; private set; } = Task.CompletedTask;
    internal bool CanNavigate => _target is not null && !_hasPendingChanges();

    internal void NotifyNavigationChanged()
    {
        CreateCommand.NotifyCanExecuteChanged();
        OpenCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(Message));
    }

    internal void Select(Guid? id, string? name)
    {
        _target = id is Guid targetId ? new(_kind, targetId, name!) : null;
        NotifyNavigationChanged();
        Refresh();
    }

    internal void Refresh() => LoadTask = LoadAsync(false);

    private async Task LoadAsync(bool more)
    {
        _read?.Cancel();
        if (!more)
        {
            Notes = [];
            _cursor = null;
            OnPropertyChanged(nameof(HasMore));
        }
        if (_target is not { } target) return;
        using var owner = new CancellationTokenSource();
        _read = owner;
        Message = "Loading notes…";
        try
        {
            var query = new NotebookQuery(limit: 5, cursor: _cursor, relatedTo: target);
            var page = await Task.Run(() => _service.ListAsync(query, owner.Token), owner.Token);
            if (owner.IsCancellationRequested) return;
            Notes = more ? [.. Notes, .. page.Items] : page.Items;
            _cursor = page.NextCursor;
            OnPropertyChanged(nameof(HasMore));
            Message = Notes.Count == 0 ? "No linked notes yet." : "";
        }
        catch (OperationCanceledException) when (owner.IsCancellationRequested) { }
        catch (Exception) { if (!owner.IsCancellationRequested) Message = "Could not load notes. Reopen details to retry."; }
        finally { if (ReferenceEquals(_read, owner)) _read = null; }
    }
}
