using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Mistakes;
using PersonalTradingJournal.Desktop.Dialogs;

namespace PersonalTradingJournal.Desktop.ViewModels.Mistakes;

public sealed partial class TradingMistakesViewModel : ObservableObject
{
    public event EventHandler? CatalogCommitted;

    private const string NotFoundMessage =
        "The selected trading mistake is no longer available.";
    private const string DeleteBlockedMessage =
        "This mistake is assigned to existing trades and cannot be deleted. " +
        "Its historical trade review links are preserved; you can still edit and use this mistake.";

    private readonly ITradingMistakeReader _reader;
    private readonly CreateTradingMistakeUseCase _createUseCase;
    private readonly GetTradingMistakeDetailsUseCase _detailsUseCase;
    private readonly UpdateTradingMistakeUseCase _updateUseCase;
    private readonly DeleteTradingMistakeUseCase _deleteUseCase;
    private readonly IDialogService _dialogService;
    private readonly SemaphoreSlim _loadGate = new(1, 1);
    private IReadOnlyList<TradingMistakeListItem> _tradingMistakes = [];
    private bool _hasLoadedSuccessfully;
    private bool _isLoading;
    private bool _isSaving;
    private bool _isLoadingDetails;
    private bool _isUpdating;
    private bool _isDeleting;
    private bool _isCreateFormVisible;
    private bool _isEditFormVisible;
    private bool _isNameInvalid;
    private bool _isEditNameInvalid;
    private string _nameText = string.Empty;
    private string _descriptionText = string.Empty;
    private string _editNameText = string.Empty;
    private string _editDescriptionText = string.Empty;
    private string? _validationErrorMessage;
    private string? _editErrorMessage;
    private string? _actionErrorMessage;
    private string? _saveErrorMessage;
    private string? _listErrorMessage;
    private string? _successMessage;
    private TradingMistakeDetails? _selectedTradingMistake;

    public TradingMistakesViewModel(
        ITradingMistakeReader reader,
        CreateTradingMistakeUseCase createUseCase,
        GetTradingMistakeDetailsUseCase detailsUseCase,
        UpdateTradingMistakeUseCase updateUseCase,
        DeleteTradingMistakeUseCase deleteUseCase,
        IDialogService dialogService)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(createUseCase);
        ArgumentNullException.ThrowIfNull(detailsUseCase);
        ArgumentNullException.ThrowIfNull(updateUseCase);
        ArgumentNullException.ThrowIfNull(deleteUseCase);
        ArgumentNullException.ThrowIfNull(dialogService);
        _reader = reader;
        _createUseCase = createUseCase;
        _detailsUseCase = detailsUseCase;
        _updateUseCase = updateUseCase;
        _deleteUseCase = deleteUseCase;
        _dialogService = dialogService;

        ClearSearchCommand = new RelayCommand(() => Search = "", () => Search.Length > 0);
        NextPageCommand = new RelayCommand(() => { _page++; UpdatePage(); Focus("Search"); }, () => _page + 1 < _pages);
        PreviousPageCommand = new RelayCommand(() => { _page--; UpdatePage(); Focus("Search"); }, () => _page > 0);
        ViewTradesCommand = new AsyncRelayCommand(
            () => SelectedTradingMistake is { } selected && OpenTrades is not null ? OpenTrades(selected) : Task.CompletedTask,
            () => !IsBusy && !EditorOpen && SelectedTradingMistake?.TradeCount > 0 && OpenTrades is not null);
        RecoverCommand = new RelayCommand(Recover, () => !IsBusy && (Missing || Conflict));
        ReloadEditorCommand = new AsyncRelayCommand(ReloadEditorAsync, () => !IsBusy && Conflict);
        RefreshCommand = new AsyncRelayCommand(RefreshAsync, () => !IsBusy);
        ShowCreateCommand = new RelayCommand(
            ShowCreate,
            () => !IsCreateFormVisible && !IsEditFormVisible && !IsBusy);
        CancelCreateCommand = new RelayCommand(
            CancelCreate,
            () => IsCreateFormVisible && !IsSaving);
        CreateCommand = new AsyncRelayCommand(
            CreateAsync,
            () => IsCreateFormVisible && !IsBusy && !string.IsNullOrWhiteSpace(NameText));
        ViewCommand = new AsyncRelayCommand<Guid>(ViewAsync, CanUseRowAction);
        EditCommand = new AsyncRelayCommand<Guid>(EditAsync, CanUseRowAction);
        CloseDetailsCommand = new RelayCommand(
            CloseDetails,
            () => SelectedTradingMistake is not null && !IsBusy && !IsEditFormVisible);
        CancelEditCommand = new RelayCommand(
            CancelEdit,
            () => IsEditFormVisible && !IsUpdating && !IsLoadingDetails);
        SaveChangesCommand = new AsyncRelayCommand(
            SaveChangesAsync,
            () => IsEditFormVisible && SelectedTradingMistake is not null && !IsBusy &&
                !Missing && !Conflict && !string.IsNullOrWhiteSpace(EditNameText));
        DeleteCommand = new AsyncRelayCommand<Guid>(DeleteAsync, CanDelete);
    }

    public IReadOnlyList<TradingMistakeListItem> TradingMistakes
    {
        get => _tradingMistakes;
        private set
        {
            if (SetProperty(ref _tradingMistakes, value))
            {
                OnPropertyChanged(nameof(HasTradingMistakes));
                UpdatePage();
                DeleteCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public bool HasTradingMistakes => TradingMistakes.Count > 0;
    public bool IsLoading { get => _isLoading; private set { if (SetProperty(ref _isLoading, value)) NotifyCommands(); } }
    public bool IsSaving { get => _isSaving; private set { if (SetProperty(ref _isSaving, value)) NotifyCommands(); } }
    public bool IsLoadingDetails { get => _isLoadingDetails; private set { if (SetProperty(ref _isLoadingDetails, value)) NotifyCommands(); } }
    public bool IsUpdating { get => _isUpdating; private set { if (SetProperty(ref _isUpdating, value)) NotifyCommands(); } }
    public bool IsDeleting { get => _isDeleting; private set { if (SetProperty(ref _isDeleting, value)) NotifyCommands(); } }
    public bool IsCreateFormVisible { get => _isCreateFormVisible; private set { if (SetProperty(ref _isCreateFormVisible, value)) { NotifyEditor(); NotifyCommands(); } } }
    public bool IsEditFormVisible { get => _isEditFormVisible; private set { if (SetProperty(ref _isEditFormVisible, value)) { NotifyEditor(); NotifyCommands(); } } }

    public string NameText
    {
        get => _nameText;
        set { if (SetProperty(ref _nameText, value)) NameChanged(false); }
    }

    public string EditNameText
    {
        get => _editNameText;
        set { if (SetProperty(ref _editNameText, value)) NameChanged(true); }
    }

    private void NameChanged(bool editing)
    {
        if (editing)
        {
            IsEditNameInvalid = false;
            if (!Missing && !Conflict) EditErrorMessage = null;
            SaveChangesCommand.NotifyCanExecuteChanged();
        }
        else
        {
            IsNameInvalid = false;
            ValidationErrorMessage = null;
            CreateCommand.NotifyCanExecuteChanged();
        }
        OnPropertyChanged(nameof(EditorName));
        NotifyLengths();
    }

    public string DescriptionText
    {
        get => _descriptionText;
        set { if (SetProperty(ref _descriptionText, value)) DescriptionChanged(false); }
    }

    public string EditDescriptionText
    {
        get => _editDescriptionText;
        set { if (SetProperty(ref _editDescriptionText, value)) DescriptionChanged(true); }
    }

    private void DescriptionChanged(bool editing)
    {
        if (editing && !IsEditNameInvalid && !Missing && !Conflict) EditErrorMessage = null;
        if (!editing && !IsNameInvalid) ValidationErrorMessage = null;
        OnPropertyChanged(nameof(EditorDescription));
        NotifyLengths();
    }

    public bool IsNameInvalid
    {
        get => _isNameInvalid;
        private set { if (SetProperty(ref _isNameInvalid, value)) OnPropertyChanged(nameof(InvalidName)); }
    }

    public bool IsEditNameInvalid
    {
        get => _isEditNameInvalid;
        private set { if (SetProperty(ref _isEditNameInvalid, value)) OnPropertyChanged(nameof(InvalidName)); }
    }

    public TradingMistakeDetails? SelectedTradingMistake
    {
        get => _selectedTradingMistake;
        private set
        {
            if (SetProperty(ref _selectedTradingMistake, value))
            {
                OnPropertyChanged(nameof(HasSelectedTradingMistake));
                OnPropertyChanged(nameof(SelectedDisplayName));
                OnPropertyChanged(nameof(TradesLabel));
                OnPropertyChanged(nameof(DeleteHint));
                NotifyCommands();
            }
        }
    }

    public bool HasSelectedTradingMistake => SelectedTradingMistake is not null;

    public string? ValidationErrorMessage { get => _validationErrorMessage; private set => SetMessage(ref _validationErrorMessage, value, nameof(HasValidationError)); }
    public bool HasValidationError => ValidationErrorMessage is not null;
    public string? EditErrorMessage { get => _editErrorMessage; private set => SetMessage(ref _editErrorMessage, value, nameof(HasEditError)); }
    public bool HasEditError => EditErrorMessage is not null;
    public string? ActionErrorMessage { get => _actionErrorMessage; private set => SetMessage(ref _actionErrorMessage, value, nameof(HasActionError)); }
    public bool HasActionError => ActionErrorMessage is not null;
    public string? SaveErrorMessage { get => _saveErrorMessage; private set => SetMessage(ref _saveErrorMessage, value, nameof(HasSaveError)); }
    public bool HasSaveError => SaveErrorMessage is not null;
    public string? ListErrorMessage { get => _listErrorMessage; private set => SetMessage(ref _listErrorMessage, value, nameof(HasListError)); }
    public bool HasListError => ListErrorMessage is not null;
    public string? SuccessMessage { get => _successMessage; private set => SetMessage(ref _successMessage, value, nameof(HasSuccessMessage)); }
    public bool HasSuccessMessage => SuccessMessage is not null;

    public IAsyncRelayCommand RefreshCommand { get; }
    public IRelayCommand ShowCreateCommand { get; }
    public IRelayCommand CancelCreateCommand { get; }
    public IAsyncRelayCommand CreateCommand { get; }
    public IAsyncRelayCommand<Guid> ViewCommand { get; }
    public IAsyncRelayCommand<Guid> EditCommand { get; }
    public IRelayCommand CloseDetailsCommand { get; }
    public IRelayCommand CancelEditCommand { get; }
    public IAsyncRelayCommand SaveChangesCommand { get; }
    public IAsyncRelayCommand<Guid> DeleteCommand { get; }

    public async Task EnsureLoadedAsync() =>
        _ = await LoadAsync(false, CancellationToken.None);

    public void ResetTransientState()
    {
        _workspaceVersion++;
        ReturnRowId = null;
        FocusTarget = "";
        Missing = Conflict = false;
        ReloadEditorCommand.Cancel();
        ViewCommand.Cancel();
        EditCommand.Cancel();

        ResetCreateDraft();
        IsCreateFormVisible = false;

        EditNameText = string.Empty;
        EditDescriptionText = string.Empty;
        IsEditNameInvalid = false;
        EditErrorMessage = null;
        IsEditFormVisible = false;

        SelectedTradingMistake = null;
        ValidationErrorMessage = null;
        ActionErrorMessage = null;
        SaveErrorMessage = null;
        SuccessMessage = null;
    }

    private async Task RefreshAsync(CancellationToken cancellationToken) =>
        _ = await LoadAsync(true, cancellationToken);

    private void ShowCreate()
    {
        SelectedTradingMistake = null;
        ActionErrorMessage = null;
        ResetCreateDraft();
        ValidationErrorMessage = SaveErrorMessage = SuccessMessage = null;
        IsCreateFormVisible = true;
        Focus("Name");
    }

    private void CancelCreate()
    {
        ResetCreateDraft();
        ValidationErrorMessage = SaveErrorMessage = null;
        IsCreateFormVisible = false;
        ReturnToRow();
    }

    private async Task CreateAsync(CancellationToken cancellationToken)
    {
        ValidationErrorMessage = SaveErrorMessage = SuccessMessage = null;
        if (!ValidateEditor()) return;
        IsSaving = true;
        try
        {
            ReturnRowId = await _createUseCase.ExecuteAsync(
                new CreateTradingMistakeCommand(NameText, DescriptionText),
                cancellationToken);
            CatalogCommitted?.Invoke(this, EventArgs.Empty);
            SuccessMessage = "Trading mistake created.";
            ResetCreateDraft();
            IsCreateFormVisible = false;
            await LoadAsync(true, CancellationToken.None);
            ReturnToRow();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (InvalidOperationException exception)
            when (exception.Message == CreateTradingMistakeUseCase.DuplicateNameMessage)
        {
            IsNameInvalid = true;
            ValidationErrorMessage = CreateTradingMistakeUseCase.DuplicateNameMessage;
            Focus("Name");
        }
        catch (ArgumentException)
        {
            ValidationErrorMessage = "Please check the trading mistake details.";
        }
        catch (Exception)
        {
            SaveErrorMessage = "Trading mistake could not be created.";
            Focus("SaveError");
        }
        finally
        {
            IsSaving = false;
        }
    }

    private TradingMistakeDetails? DisplayedMistake(Guid id) => SelectedTradingMistake?.Id == id
        ? SelectedTradingMistake
        : TradingMistakes.FirstOrDefault(row => row.Id == id)?.ToDetails();

    private bool CanDelete(Guid id) => CanUseRowAction(id) && DisplayedMistake(id) is { } displayed &&
        (OpenTrades is not null || displayed.TradeCount == 0);

    private bool CanUseRowAction(Guid mistakeId) =>
        mistakeId != Guid.Empty &&
        !IsBusy &&
        !IsCreateFormVisible &&
        !IsEditFormVisible;

    private async Task ViewAsync(Guid mistakeId, CancellationToken cancellationToken)
    {
        if (await LoadDetailsAsync(mistakeId, cancellationToken) is not null) Focus("Details");
    }

    private async Task EditAsync(Guid mistakeId, CancellationToken cancellationToken)
    {
        TradingMistakeDetails? mistake = await LoadDetailsAsync(
            mistakeId,
            cancellationToken);
        if (mistake is null)
        {
            return;
        }

        Missing = Conflict = false;
        EditNameText = mistake.Name;
        EditDescriptionText = mistake.Description ?? string.Empty;
        IsEditNameInvalid = false;
        EditErrorMessage = null;
        IsEditFormVisible = true;
        NotifyCommands();
        Focus("Name");
    }

    private async Task<TradingMistakeDetails?> LoadDetailsAsync(
        Guid mistakeId,
        CancellationToken cancellationToken,
        bool select = true)
    {
        ActionErrorMessage = null;
        long workspace = _workspaceVersion;
        SuccessMessage = null;
        IsLoadingDetails = true;
        try
        {
            TradingMistakeDetails? mistake;
            long version;
            do
            {
                version = _catalogVersion;
                mistake = await _detailsUseCase.ExecuteAsync(mistakeId, cancellationToken);
                if (workspace != _workspaceVersion || cancellationToken.IsCancellationRequested) return null;
            } while (version != _catalogVersion);
            if (mistake is null)
            {
                if (IsEditFormVisible) { ReportConflict(true); return null; }
                if (SelectedTradingMistake?.Id == mistakeId)
                {
                    SelectedTradingMistake = null;
                }

                ActionErrorMessage = NotFoundMessage;
                _ = await LoadAsync(true, cancellationToken);
                return null;
            }

            // Usage can change independently of the catalog entry, including while Trades is open.
            if (TradingMistakes.Any(row => row.Id == mistakeId && row.TradeCount != mistake.TradeCount))
                TradingMistakes = TradingMistakes.Select(row => row.Id == mistakeId
                    ? row with { TradeCount = mistake.TradeCount } : row).ToArray();
            if (select)
            {
                ReturnRowId = mistake.Id;
                SelectedTradingMistake = mistake;
            }
            else if (SelectedTradingMistake?.Id == mistakeId)
                SelectedTradingMistake = SelectedTradingMistake with { TradeCount = mistake.TradeCount };
            return mistake;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            if (workspace != _workspaceVersion) return null;
            ActionErrorMessage = "Trading mistake details could not be loaded.";
            Focus("ActionError");
            return null;
        }
        finally
        {
            IsLoadingDetails = false;
        }
    }

    private void CloseDetails()
    {
        if (IsEditFormVisible)
        {
            return;
        }

        SelectedTradingMistake = null;
        ActionErrorMessage = null;
        ReturnToRow();
    }

    private void CancelEdit()
    {
        Missing = Conflict = false;
        EditNameText = string.Empty;
        EditDescriptionText = string.Empty;
        SelectedTradingMistake = null;
        ActionErrorMessage = null;
        IsEditNameInvalid = false;
        EditErrorMessage = null;
        IsEditFormVisible = false;
        ReturnToRow();
    }

    private async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        if (SelectedTradingMistake is null || Missing || Conflict) return;
        EditErrorMessage = null;
        if (!ValidateEditor()) return;
        IsUpdating = true;
        try
        {
            UpdateTradingMistakeResult result = await _updateUseCase.ExecuteAsync(
                new UpdateTradingMistakeCommand(
                    SelectedTradingMistake.Id,
                    EditNameText,
                    EditDescriptionText,
                    SelectedTradingMistake),
                cancellationToken);
            SelectedTradingMistake = result.TradingMistake with { TradeCount = SelectedTradingMistake.TradeCount };
            ReplaceListItem(SelectedTradingMistake);
            IsEditNameInvalid = false;
            IsEditFormVisible = false;
            if (result.WasChanged) CatalogCommitted?.Invoke(this, EventArgs.Empty);
            SuccessMessage = result.WasChanged ? "Trading mistake updated." : null;
            if (result.WasChanged)
            {
                await LoadAsync(true, CancellationToken.None);
            }
            Focus("Details");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (KeyNotFoundException) { ReportConflict(true); }
        catch (MistakeConflictException) { ReportConflict(false); }
        catch (InvalidOperationException exception)
            when (exception.Message == UpdateTradingMistakeUseCase.DuplicateNameMessage)
        {
            IsEditNameInvalid = true;
            EditErrorMessage = UpdateTradingMistakeUseCase.DuplicateNameMessage;
            Focus("Name");
        }
        catch (ArgumentException)
        {
            EditErrorMessage = "Please check the trading mistake details.";
        }
        catch (Exception)
        {
            EditErrorMessage = "Trading mistake changes could not be saved.";
            Focus("Error");
        }
        finally
        {
            IsUpdating = false;
        }
    }

    private async Task DeleteAsync(Guid mistakeId, CancellationToken cancellationToken)
    {
        if (!CanDelete(mistakeId) || DisplayedMistake(mistakeId) is not { } expected) return;
        long workspace = _workspaceVersion;
        var current = await LoadDetailsAsync(mistakeId, cancellationToken, select: false);
        if (current is null || workspace != _workspaceVersion || !CanUseRowAction(mistakeId)) return;
        if (current != (expected with { TradeCount = current.TradeCount }))
        {
            await RefreshAfterDeleteConflictAsync(cancellationToken);
            return;
        }

        string name = TradingMistakes.FirstOrDefault(row => row.Id == mistakeId && row.Name == current.Name)?.DisplayName ?? current.Name;
        int count = current.TradeCount;
        // A modal dialog pumps dispatcher events. Do not act on a superseded selection or count.
        bool StillCurrent() => workspace == _workspaceVersion && CanUseRowAction(mistakeId) &&
            DisplayedMistake(mistakeId) == current;
        if (count > 0)
        {
            if (OpenTrades is null) return;
            string usage = count == 1 ? "1 trade" : $"{count} trades";
            bool review = _dialogService.Confirm(new ConfirmationDialogRequest(
                "Mistake in use",
                $"“{name}” is linked to {usage}. To delete it, remove this mistake from each trade first. " +
                "Removing a link also removes its note.",
                $"View trades ({count})"));
            if (!review || !StillCurrent()) return;
            ReturnRowId = current.Id;
            SelectedTradingMistake = current;
            Focus("Details");
            if (ViewTradesCommand.CanExecute(null)) await ViewTradesCommand.ExecuteAsync(null);
            return;
        }

        bool confirmed = _dialogService.Confirm(new ConfirmationDialogRequest(
            "Delete trading mistake?",
            $"Delete \"{name}\"? This action cannot be undone.",
            "Delete Mistake",
            isDestructive: true));
        if (!confirmed || !StillCurrent())
        {
            return;
        }

        ActionErrorMessage = null;
        IsDeleting = true;
        try
        {
            DeleteTradingMistakeResult result = await _deleteUseCase.ExecuteAsync(
                mistakeId,
                cancellationToken,
                expected);
            if (result == DeleteTradingMistakeResult.Referenced)
            {
                _dialogService.ShowInformation(new InformationDialogRequest(
                    "Cannot delete trading mistake",
                    DeleteBlockedMessage));
                await LoadAsync(true, cancellationToken);
                return;
            }

            TradingMistakes = TradingMistakes
                .Where(item => item.Id != mistakeId)
                .ToArray();
            if (SelectedTradingMistake?.Id == mistakeId)
            {
                IsEditFormVisible = false;
                SelectedTradingMistake = null;
            }

            CatalogCommitted?.Invoke(this, EventArgs.Empty);
            SuccessMessage = "Trading mistake deleted.";
            await LoadAsync(true, CancellationToken.None);
            Focus("Search");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (MistakeConflictException)
        {
            await RefreshAfterDeleteConflictAsync(cancellationToken);
        }
        catch (KeyNotFoundException)
        {
            TradingMistakes = TradingMistakes
                .Where(item => item.Id != mistakeId)
                .ToArray();
            if (SelectedTradingMistake?.Id == mistakeId)
            {
                IsEditFormVisible = false;
                SelectedTradingMistake = null;
            }

            ActionErrorMessage = NotFoundMessage;
            _ = await LoadAsync(true, cancellationToken);
        }
        catch (Exception)
        {
            ActionErrorMessage = "Trading mistake could not be deleted.";
        }
        finally
        {
            IsDeleting = false;
        }
    }

    private async Task RefreshAfterDeleteConflictAsync(CancellationToken cancellationToken)
    {
        ActionErrorMessage = "This mistake changed elsewhere. Review the saved version before deleting it.";
        await LoadAsync(true, cancellationToken);
        Focus("ActionError");
    }

    private void ReplaceListItem(TradingMistakeDetails mistake)
    {
        var replacement = new TradingMistakeListItem(
            mistake.Id,
            mistake.Name,
            mistake.Description,
            mistake.IsActive,
            mistake.CreatedAtUtc,
            mistake.UpdatedAtUtc)
        {
            TradeCount = mistake.TradeCount,
            HasNameCollision = TradingMistakes.Any(row => row.Id != mistake.Id &&
                string.Equals(row.Name, mistake.Name, StringComparison.OrdinalIgnoreCase))
        };
        TradingMistakes = TradingMistakes
            .Select(item => item.Id == mistake.Id ? replacement : item)
            .ToArray();
    }

    private bool IsBusy =>
        IsLoading ||
        IsSaving ||
        IsLoadingDetails ||
        IsUpdating ||
        IsDeleting;

    private void ResetCreateDraft()
    {
        NameText = string.Empty;
        DescriptionText = string.Empty;
        IsNameInvalid = false;
    }

    private void SetMessage(ref string? field, string? value, string hasProperty,
        [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (SetProperty(ref field, value, propertyName))
        {
            OnPropertyChanged(hasProperty);
        }
    }

    private void NotifyCommands()
    {
        OnPropertyChanged(nameof(CanRecover));
        OnPropertyChanged(nameof(EditorEnabled));
        RecoverCommand.NotifyCanExecuteChanged();
        ReloadEditorCommand.NotifyCanExecuteChanged();
        ViewTradesCommand.NotifyCanExecuteChanged();
        RefreshCommand.NotifyCanExecuteChanged();
        ShowCreateCommand.NotifyCanExecuteChanged();
        CancelCreateCommand.NotifyCanExecuteChanged();
        CreateCommand.NotifyCanExecuteChanged();
        ViewCommand.NotifyCanExecuteChanged();
        EditCommand.NotifyCanExecuteChanged();
        CloseDetailsCommand.NotifyCanExecuteChanged();
        CancelEditCommand.NotifyCanExecuteChanged();
        SaveChangesCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
    }

    private async Task<bool> LoadAsync(
        bool forceRefresh,
        CancellationToken cancellationToken)
    {
        await _loadGate.WaitAsync(cancellationToken);
        try
        {
            if (!forceRefresh && _hasLoadedSuccessfully) return true;
            IsLoading = true;
            _hasLoadedSuccessfully = false;
            ListErrorMessage = null;
            try
            {
                while (true)
                {
                    long version = _catalogVersion;
                    var mistakes = await _reader.GetAllAsync(cancellationToken);
                    if (version != _catalogVersion) continue;
                    TradingMistakes = mistakes;
                    if (SelectedTradingMistake is { } selected)
                    {
                        var saved = mistakes.FirstOrDefault(row => row.Id == selected.Id)?.ToDetails();
                        if (!IsEditFormVisible)
                        {
                            SelectedTradingMistake = saved;
                            if (saved is null) ActionErrorMessage = NotFoundMessage;
                        }
                        else if (saved is null || saved != (selected with { TradeCount = saved.TradeCount }))
                            ReportConflict(saved is null);
                        else
                            SelectedTradingMistake = saved;
                    }
                    _hasLoadedSuccessfully = true;
                    return true;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                ListErrorMessage = "Trading mistakes could not be loaded.";
                return false;
            }
            finally
            {
                IsLoading = false;
            }
        }
        finally
        {
            _loadGate.Release();
        }
    }
}
