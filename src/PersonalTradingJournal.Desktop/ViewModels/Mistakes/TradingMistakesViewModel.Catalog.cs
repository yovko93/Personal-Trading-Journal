using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Mistakes;
using PersonalTradingJournal.Desktop.Dialogs;
using PersonalTradingJournal.Domain.Mistakes;

namespace PersonalTradingJournal.Desktop.ViewModels.Mistakes;

public sealed partial class TradingMistakesViewModel
{
    private const int PageSize = 25;
    private int _page;
    private int _pages;
    private string _search = "";
    private long _catalogVersion;
    private long _workspaceVersion;
    private bool _missing;
    private bool _conflict;

    public IRelayCommand ClearSearchCommand { get; }
    public IRelayCommand NextPageCommand { get; }
    public IRelayCommand PreviousPageCommand { get; }
    public IAsyncRelayCommand ViewTradesCommand { get; }
    public IRelayCommand RecoverCommand { get; }
    public IAsyncRelayCommand ReloadEditorCommand { get; }
    public Func<TradingMistakeDetails, Task>? OpenTrades { get; internal set; }
    public event EventHandler<EventArgs>? FocusRequested;
    public string FocusTarget { get; private set; } = "";
    public Guid? ReturnRowId { get; private set; }
    public IReadOnlyList<TradingMistakeListItem> VisibleRows { get; private set; } = [];
    public string MatchSummary { get; private set; } = "";
    public bool HasPages => _pages > 1;
    public bool NoMatches => HasTradingMistakes && VisibleRows.Count == 0;
    public string Search
    {
        get => _search;
        set
        {
            if (!SetProperty(ref _search, value)) return;
            _page = 0;
            UpdatePage();
        }
    }

    private void Focus(string target)
    {
        FocusTarget = target;
        FocusRequested?.Invoke(this, EventArgs.Empty);
    }

    private void UpdatePage(Guid? reveal = null)
    {
        string term = Search.Trim();
        var rows = term.Length == 0 ? TradingMistakes : TradingMistakes.Where(row =>
            row.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
            row.Description?.Contains(term, StringComparison.OrdinalIgnoreCase) == true).ToArray();
        if (reveal is not null)
        {
            for (int i = 0; i < rows.Count; i++)
                if (rows[i].Id == reveal) { _page = i / PageSize; break; }
        }
        _pages = (rows.Count + PageSize - 1) / PageSize;
        _page = Math.Clamp(_page, 0, Math.Max(0, _pages - 1));
        VisibleRows = rows.Skip(_page * PageSize).Take(PageSize).ToArray();
        MatchSummary = $"{rows.Count} of {TradingMistakes.Count}" + (HasPages ? $"  ·  Page {_page + 1} of {_pages}" : "");
        OnPropertyChanged(nameof(VisibleRows));
        OnPropertyChanged(nameof(MatchSummary));
        OnPropertyChanged(nameof(HasPages));
        OnPropertyChanged(nameof(NoMatches));
        OnPropertyChanged(nameof(SelectedDisplayName));
        ClearSearchCommand.NotifyCanExecuteChanged();
        NextPageCommand.NotifyCanExecuteChanged();
        PreviousPageCommand.NotifyCanExecuteChanged();
    }

    private void ReturnToRow()
    {
        if (ReturnRowId is null) return;
        if (!VisibleRows.Any(row => row.Id == ReturnRowId)) UpdatePage(ReturnRowId);
        Focus("Row");
    }

    public string? SelectedDisplayName => SelectedTradingMistake is { } selected
        ? TradingMistakes.FirstOrDefault(row => row.Id == selected.Id && row.Name == selected.Name)?.DisplayName ?? selected.Name
        : null;

    public string TradesLabel => SelectedTradingMistake?.TradeCount is > 0 and var count
        ? $"View trades ({count})" : "No trades yet";
    public string DeleteHint => SelectedTradingMistake?.TradeCount is > 0
        ? "Remove all assignments before deleting this mistake." : "Delete this mistake";

    public void InvalidateCatalog()
    {
        _catalogVersion++;
        _hasLoadedSuccessfully = false;
    }

    public bool CanLeave()
    {
        if (IsSaving || IsUpdating || IsDeleting) return false;
        bool dirty = IsCreateFormVisible && (NameText.Length != 0 || DescriptionText.Length != 0)
            || IsEditFormVisible && (EditNameText != SelectedTradingMistake?.Name ||
                EditDescriptionText != (SelectedTradingMistake?.Description ?? ""));
        return !dirty || _dialogService.Confirm(new ConfirmationDialogRequest(
            "Discard Mistake changes?", "Your unsaved name and description will be discarded.",
            "Discard changes", isDestructive: true));
    }

    public bool CanRecover => Missing || Conflict;
    public bool Missing { get => _missing; private set => SetProperty(ref _missing, value); }
    public bool Conflict { get => _conflict; private set => SetProperty(ref _conflict, value); }

    private void ReportConflict(bool missing)
    {
        Missing = missing;
        Conflict = !missing;
        IsEditNameInvalid = false;
        EditErrorMessage = missing
            ? "This mistake was deleted. Copy your draft or use it to create a new mistake."
            : "This mistake changed elsewhere. Reload the saved version or keep your draft as a new mistake.";
        NotifyCommands();
        Focus("Error");
    }

    private void Recover()
    {
        if (!IsEditFormVisible || !(Missing || Conflict) || IsBusy) return;
        string name = EditNameText, description = EditDescriptionText;
        CancelEdit();
        ShowCreate();
        NameText = name;
        DescriptionText = description;
    }

    private async Task ReloadEditorAsync(CancellationToken token)
    {
        if (IsBusy || !Conflict || SelectedTradingMistake is not { } selected || !CanLeave()) return;
        await EditAsync(selected.Id, token);
    }

    public bool EditorOpen => IsCreateFormVisible || IsEditFormVisible;
    public bool EditorEnabled => !IsBusy;
    public string EditorTitle => IsEditFormVisible ? "Edit Trading Mistake" : "New Trading Mistake";
    public string EditorName
    {
        get => IsEditFormVisible ? EditNameText : NameText;
        set { if (IsEditFormVisible) EditNameText = value; else NameText = value; }
    }
    public string EditorDescription
    {
        get => IsEditFormVisible ? EditDescriptionText : DescriptionText;
        set { if (IsEditFormVisible) EditDescriptionText = value; else DescriptionText = value; }
    }
    public int NameLength => EditorName.Trim().Length;
    public int DescriptionLength => EditorDescription.Trim().Length;
    public bool InvalidName => (IsEditFormVisible ? IsEditNameInvalid : IsNameInvalid) ||
        NameLength > TradingMistake.MaximumNameLength;
    public bool InvalidDescription => DescriptionLength > TradingMistake.MaximumDescriptionLength;
    public IRelayCommand EditorCancel => IsEditFormVisible ? CancelEditCommand : CancelCreateCommand;
    public IAsyncRelayCommand EditorSave => IsEditFormVisible ? SaveChangesCommand : CreateCommand;
    public string SaveLabel => IsEditFormVisible ? "Save Changes" : "Create Mistake";

    private void NotifyEditor()
    {
        OnPropertyChanged(nameof(EditorOpen));
        OnPropertyChanged(nameof(EditorTitle));
        OnPropertyChanged(nameof(EditorName));
        OnPropertyChanged(nameof(EditorDescription));
        OnPropertyChanged(nameof(EditorCancel));
        OnPropertyChanged(nameof(EditorSave));
        OnPropertyChanged(nameof(SaveLabel));
        NotifyLengths();
    }

    private void NotifyLengths()
    {
        OnPropertyChanged(nameof(NameLength));
        OnPropertyChanged(nameof(DescriptionLength));
        OnPropertyChanged(nameof(InvalidName));
        OnPropertyChanged(nameof(InvalidDescription));
    }

    private bool ValidateEditor()
    {
        string? error = NameLength == 0 ? "Name is required."
            : NameLength > TradingMistake.MaximumNameLength ? $"Name cannot exceed {TradingMistake.MaximumNameLength} characters."
            : InvalidDescription ? $"Description cannot exceed {TradingMistake.MaximumDescriptionLength} characters." : null;
        if (error is null) return true;
        bool badName = NameLength is 0 or > TradingMistake.MaximumNameLength;
        if (IsEditFormVisible) { IsEditNameInvalid = badName; EditErrorMessage = error; }
        else { IsNameInvalid = badName; ValidationErrorMessage = error; }
        Focus(badName ? "Name" : "Description");
        return false;
    }
}
