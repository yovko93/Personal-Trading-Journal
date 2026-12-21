using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Setups;
using PersonalTradingJournal.Desktop.Dialogs;
using PersonalTradingJournal.Domain.Setups;

namespace PersonalTradingJournal.Desktop.ViewModels.Setups;

public sealed partial class TradingSetupsViewModel
{
    private const int PageSize = 25;
    private string _search = "";
    private int _page;
    private bool _missing;
    private bool _conflict;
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

    public IReadOnlyList<TradingSetupListItem> VisibleRows { get; private set; } = [];
    public string MatchSummary { get; private set; } = "";
    public bool HasPages { get; private set; }
    public bool NoMatches => HasTradingSetups && VisibleRows.Count == 0;
    public IRelayCommand ClearSearchCommand { get; }
    public IRelayCommand NextPageCommand { get; }
    public IRelayCommand PreviousPageCommand { get; }
    public IAsyncRelayCommand ViewTradesCommand { get; }
    public IAsyncRelayCommand AnalyzeCommand { get; }
    public Func<TradingSetupDetails, Task>? OpenTrades { get; internal set; }
    public Func<TradingSetupDetails, Task>? Analyze { get; internal set; }
    public string? SelectedDisplayName => SelectedTradingSetup is { } selected
        ? TradingSetups.FirstOrDefault(row => row.Id == selected.Id && row.Name == selected.Name)?.DisplayName ?? selected.Name
        : null;
    public string TradesLabel => SelectedTradingSetup?.TradeCount is > 0 and var count
        ? $"View trades ({count})" : "No trades yet";
    public Guid? ReturnRowId { get; private set; }
    public event EventHandler<EventArgs>? FocusRequested;
    public string FocusTarget { get; private set; } = "";
    private void Focus(string target)
    {
        FocusTarget = target;
        FocusRequested?.Invoke(this, EventArgs.Empty);
    }

    private int _pageCount;
    private static bool Matches(TradingSetupListItem row, string term) =>
        row.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
        row.Description?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;

    private void UpdatePage()
    {
        var term = Search.Trim();
        var rows = term.Length == 0 ? TradingSetups : TradingSetups.Where(row => Matches(row, term)).ToArray();
        _pageCount = (rows.Count + PageSize - 1) / PageSize;
        _page = Math.Clamp(_page, 0, Math.Max(0, _pageCount - 1));
        VisibleRows = rows.Skip(_page * PageSize).Take(PageSize).ToArray();
        HasPages = _pageCount > 1;
        MatchSummary = $"{rows.Count} of {TradingSetups.Count}" + (HasPages ? $"  ·  Page {_page + 1} of {_pageCount}" : "");
        OnPropertyChanged(nameof(VisibleRows));
        OnPropertyChanged(nameof(MatchSummary));
        OnPropertyChanged(nameof(NoMatches));
        OnPropertyChanged(nameof(HasPages));
        PreviousPageCommand.NotifyCanExecuteChanged();
        NextPageCommand.NotifyCanExecuteChanged();
        ClearSearchCommand.NotifyCanExecuteChanged();
    }

    private void ReturnToRow()
    {
        if (ReturnRowId is Guid id)
        {
            var term = Search.Trim();
            int index = 0;
            foreach (var row in TradingSetups)
            {
                if (!Matches(row, term)) continue;
                if (row.Id == id)
                {
                    if (_page != index / PageSize) { _page = index / PageSize; UpdatePage(); }
                    break;
                }
                index++;
            }
        }
        Focus("Row");
    }

    private long _catalogVersion;
    private long _workspaceVersion;
    public void InvalidateCatalog()
    {
        _catalogVersion++;
        _hasLoadedSuccessfully = false;
    }

    public void Deactivate() => ResetTransientState();

    public bool CanLeave()
    {
        if (IsSaving || IsUpdating || IsDeleting || IsImageBusy) return false;
        bool dirty = IsCreateFormVisible && (NameText.Length != 0 || DescriptionText.Length != 0 || StagedExamples.Count > 0)
            || IsEditFormVisible && (EditNameText != SelectedTradingSetup?.Name ||
                EditDescriptionText != (SelectedTradingSetup?.Description ?? "") || GetImageEdits() is not null);
        return !dirty || _dialogService.Confirm(new ConfirmationDialogRequest(
            "Discard Setup changes?", "Your unsaved text, images and timeframe changes will be discarded.",
            "Discard changes", isDestructive: true));
    }

    public bool Missing { get => _missing; private set => SetProperty(ref _missing, value); }
    public bool Conflict { get => _conflict; private set => SetProperty(ref _conflict, value); }
    public IRelayCommand RecoverCommand { get; }
    public IAsyncRelayCommand ReloadEditorCommand { get; }

    private void ReportConflict(bool missing)
    {
        IsEditNameInvalid = false;
        Missing = missing;
        Conflict = !missing;
        EditErrorMessage = missing
            ? "This Setup was deleted. Copy your text and new images to a new Setup. Previously saved files cannot be copied."
            : "This Setup changed elsewhere. Your draft is intact. Reload to review the saved version.";
        Focus("Error");
    }

    private void Recover()
    {
        if (!Missing || IsBusy) return;
        var uploads = StagedExamples.Where(x => x.Upload is not null).ToArray();
        string name = EditNameText, description = EditDescriptionText;
        CancelEdit();
        ShowCreate();
        NameText = name;
        DescriptionText = description;
        StagedExamples = uploads;
    }

    private async Task ReloadEditorAsync(CancellationToken token)
    {
        if (IsBusy || !Conflict || SelectedTradingSetup is not { } selected || !CanLeave()) return;
        await EditAsync(selected.Id, token);
    }

    public bool EditorEnabled => !IsSaving && !IsUpdating && !IsLoadingDetails && !IsLoading;
    public string EditorTitle => IsEditFormVisible ? "Edit Trading Setup" : "New Trading Setup";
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
    public bool InvalidName => IsEditFormVisible ? IsEditNameInvalid : IsNameInvalid;
    public bool InvalidDescription => EditorDescription.Trim().Length > TradingSetup.MaximumDescriptionLength;
    public IRelayCommand EditorCancel => IsEditFormVisible ? CancelEditCommand : CancelCreateCommand;
    public IAsyncRelayCommand EditorSave => IsEditFormVisible ? SaveChangesCommand : CreateCommand;
    public string SaveLabel => IsEditFormVisible ? "Save Changes" : "Create Setup";

    private bool ValidateEditor()
    {
        string name = EditorName.Trim();
        string? error = name.Length == 0 ? "Name is required."
            : name.Length > TradingSetup.MaximumNameLength ? "Name cannot exceed 128 characters."
            : InvalidDescription ? "Description cannot exceed 2000 characters." : null;
        if (error is null) return true;
        bool badName = name.Length is 0 or > TradingSetup.MaximumNameLength;
        if (IsEditFormVisible) { IsEditNameInvalid = badName; EditErrorMessage = error; }
        else { IsNameInvalid = badName; ValidationErrorMessage = error; }
        Focus(badName ? "Name" : "Description");
        return false;
    }
}
