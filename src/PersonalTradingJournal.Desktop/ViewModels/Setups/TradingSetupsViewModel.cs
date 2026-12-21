using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Setups;
using PersonalTradingJournal.Desktop.Dialogs;

namespace PersonalTradingJournal.Desktop.ViewModels.Setups;

public sealed partial class TradingSetupsViewModel : ObservableObject
{
    private const string NotFoundMessage =
        "The selected trading setup is no longer available. The list was refreshed.";
    private const string DeleteBlockedMessage =
        "This setup is referenced by existing Trades or Notebook links and cannot be deleted. " +
        "Its links and images are preserved; you can still edit and use this setup.";

    private readonly ITradingSetupReader _reader;
    private readonly CreateTradingSetupUseCase _createUseCase;
    private readonly GetTradingSetupDetailsUseCase _detailsUseCase;
    private readonly UpdateTradingSetupUseCase _updateUseCase;
    private readonly DeleteTradingSetupUseCase _deleteUseCase;
    private readonly IDialogService _dialogService;
    private readonly SemaphoreSlim _loadGate = new(1, 1);
    private IReadOnlyList<TradingSetupListItem> _tradingSetups = [];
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
    private TradingSetupDetails? _selectedTradingSetup;

    public TradingSetupsViewModel(
        ITradingSetupReader reader,
        CreateTradingSetupUseCase createUseCase,
        GetTradingSetupDetailsUseCase detailsUseCase,
        UpdateTradingSetupUseCase updateUseCase,
        DeleteTradingSetupUseCase deleteUseCase,
        IDialogService dialogService,
        ISetupExampleStore? examples = null,
        Screenshots.IWorkspaceImageViewer? viewer = null)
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
        _examples = examples;
        _viewer = viewer;
        StageExamplesCommand = new AsyncRelayCommand(StageExamplesAsync, () => _viewer is not null && IsImageFormOpen && !IsBusy);
        RemoveStagedCommand = new RelayCommand<StagedSetupExample>(
            RemoveStaged,
            item => item is not null && IsImageFormOpen && !IsBusy);
        BackToCardsCommand = new RelayCommand(() => Preview = null);
        UploadExampleCommand = new AsyncRelayCommand(UploadExampleAsync, () => CanUseImages);
        ViewExampleCommand = new AsyncRelayCommand<SetupExampleCard>(ViewExampleAsync, IsCurrentCard);
        RetryThumbnailCommand = new AsyncRelayCommand<SetupExampleCard>(RetryThumbnailAsync, CanRetryThumbnail);
        ClearSearchCommand = new RelayCommand(() => Search = "", () => Search.Length > 0);
        NextPageCommand = new RelayCommand(() => { _page++; UpdatePage(); Focus("Search"); }, () => _page + 1 < _pageCount);
        PreviousPageCommand = new RelayCommand(() => { _page--; UpdatePage(); Focus("Search"); }, () => _page > 0);
        ViewTradesCommand = new AsyncRelayCommand(() => OpenTrades!(SelectedTradingSetup!),
            () => !IsBusy && !IsImageFormOpen && OpenTrades is not null && SelectedTradingSetup?.TradeCount > 0);
        AnalyzeCommand = new AsyncRelayCommand(() => Analyze!(SelectedTradingSetup!),
            () => !IsBusy && !IsImageFormOpen && Analyze is not null && SelectedTradingSetup is not null);
        RecoverCommand = new RelayCommand(Recover);
        ReloadEditorCommand = new AsyncRelayCommand(ReloadEditorAsync);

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
            () => SelectedTradingSetup is not null && !IsBusy && !IsEditFormVisible);
        CancelEditCommand = new RelayCommand(
            CancelEdit,
            () => IsEditFormVisible && !IsUpdating);
        SaveChangesCommand = new AsyncRelayCommand(
            SaveChangesAsync,
            () => IsEditFormVisible && SelectedTradingSetup is not null && !IsBusy);
        DeleteCommand = new AsyncRelayCommand<Guid>(DeleteAsync, CanUseRowAction);
    }

    public IReadOnlyList<TradingSetupListItem> TradingSetups
    {
        get => _tradingSetups;
        private set
        {
            if (SetProperty(ref _tradingSetups, value))
            {
                OnPropertyChanged(nameof(HasTradingSetups));
                OnPropertyChanged(nameof(SelectedDisplayName));
                UpdatePage();
            }
        }
    }

    public bool HasTradingSetups => TradingSetups.Count > 0;
    public bool IsLoading { get => _isLoading; private set { if (SetProperty(ref _isLoading, value)) NotifyCommands(); } }
    public bool IsSaving { get => _isSaving; private set { if (SetProperty(ref _isSaving, value)) NotifyCommands(); } }
    public bool IsLoadingDetails { get => _isLoadingDetails; private set { if (SetProperty(ref _isLoadingDetails, value)) NotifyCommands(); } }
    public bool IsUpdating { get => _isUpdating; private set { if (SetProperty(ref _isUpdating, value)) NotifyCommands(); } }
    public bool IsDeleting { get => _isDeleting; private set { if (SetProperty(ref _isDeleting, value)) NotifyCommands(); } }
    public bool IsCreateFormVisible { get => _isCreateFormVisible; private set { if (SetProperty(ref _isCreateFormVisible, value)) NotifyCommands(); } }
    public bool IsEditFormVisible { get => _isEditFormVisible; private set { if (SetProperty(ref _isEditFormVisible, value)) NotifyCommands(); } }

    public string NameText
    {
        get => _nameText;
        set
        {
            if (SetProperty(ref _nameText, value))
            {
                OnPropertyChanged(nameof(EditorName));
                CreateCommand.NotifyCanExecuteChanged();
                if (IsNameInvalid && !string.IsNullOrWhiteSpace(value))
                {
                    IsNameInvalid = false;
                    ValidationErrorMessage = null;
                }
            }
        }
    }

    public string DescriptionText { get => _descriptionText; set { if (SetProperty(ref _descriptionText, value)) DescriptionChanged(); } }
    public bool IsNameInvalid { get => _isNameInvalid; private set { if (SetProperty(ref _isNameInvalid, value)) OnPropertyChanged(nameof(InvalidName)); } }

    public string EditNameText
    {
        get => _editNameText;
        set
        {
            if (!SetProperty(ref _editNameText, value)) return;
            OnPropertyChanged(nameof(EditorName));
            if (IsEditNameInvalid && !string.IsNullOrWhiteSpace(value))
            {
                IsEditNameInvalid = false;
                EditErrorMessage = null;
            }
        }
    }

    public string EditDescriptionText { get => _editDescriptionText; set { if (SetProperty(ref _editDescriptionText, value)) DescriptionChanged(); } }
    public bool IsEditNameInvalid { get => _isEditNameInvalid; private set { if (SetProperty(ref _isEditNameInvalid, value)) OnPropertyChanged(nameof(InvalidName)); } }

    private void DescriptionChanged()
    {
        OnPropertyChanged(nameof(EditorDescription));
        OnPropertyChanged(nameof(InvalidDescription));
        if (InvalidDescription) return;
        if (ValidationErrorMessage?.StartsWith("Description", StringComparison.Ordinal) == true) ValidationErrorMessage = null;
        if (EditErrorMessage?.StartsWith("Description", StringComparison.Ordinal) == true) EditErrorMessage = null;
    }

    public Notebook.RelatedNotesViewModel? RelatedNotes { get; internal set; }

    public TradingSetupDetails? SelectedTradingSetup
    {
        get => _selectedTradingSetup;
        private set
        {
            if (_selectedTradingSetup?.Id != value?.Id)
            {
                StopGallery();
                ExampleCards = [];
            }
            if (SetProperty(ref _selectedTradingSetup, value))
            {
                RelatedNotes?.Select(value?.Id, value?.Name);
                OnPropertyChanged(nameof(HasSelectedTradingSetup));
                OnPropertyChanged(nameof(TradesLabel));
                OnPropertyChanged(nameof(SelectedDisplayName));
                NotifyCommands();
            }
        }
    }

    public bool HasSelectedTradingSetup => SelectedTradingSetup is not null;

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

    public async Task EnsureLoadedAsync() => _ = await LoadAsync(false, CancellationToken.None);

    public void ResetTransientState()
    {
        _workspaceVersion++;
        ReloadEditorCommand.Cancel();
        RefreshCommand.Cancel();
        CreateCommand.Cancel();
        UploadExampleCommand.Cancel();
        StopGallery();
        Missing = Conflict = false;
        ViewCommand.Cancel();
        EditCommand.Cancel();
        IsLoadingDetails = false;

        ResetDraft();
        IsCreateFormVisible = false;

        EditNameText = string.Empty;
        EditDescriptionText = string.Empty;
        IsEditNameInvalid = false;
        EditErrorMessage = null;
        IsEditFormVisible = false;

        SelectedTradingSetup = null;
        ValidationErrorMessage = null;
        ActionErrorMessage = null;
        SaveErrorMessage = null;
        SuccessMessage = null;
    }

    private async Task RefreshAsync(CancellationToken token)
    {
        long version = _workspaceVersion;
        try
        {
            if (!await LoadAsync(true, token) || version != _workspaceVersion) return;
        }
        catch (OperationCanceledException) when (version != _workspaceVersion) { return; }
        if (SelectedTradingSetup is not { } current) return;
        if (!IsEditFormVisible) await LoadDetailsAsync(current.Id, token);
        else if (TradingSetups.FirstOrDefault(row => row.Id == current.Id) is { } saved &&
            (saved.Name != current.Name || saved.Description != current.Description || saved.UpdatedAtUtc != current.UpdatedAtUtc))
            ReportConflict(false);
    }

    private void ShowCreate()
    {
        SelectedTradingSetup = null;
        ActionErrorMessage = null;
        ResetDraft();
        ValidationErrorMessage = SaveErrorMessage = SuccessMessage = null;
        IsCreateFormVisible = true;
        Focus("Name");
    }

    private void CancelCreate()
    {
        ResetDraft();
        ValidationErrorMessage = SaveErrorMessage = null;
        IsCreateFormVisible = false;
        Focus("Search");
    }

    private async Task CreateAsync(CancellationToken token)
    {
        ValidationErrorMessage = SaveErrorMessage = SuccessMessage = null;
        if (!ValidateEditor()) return;

        IsSaving = true;
        try
        {
            var images = NewUploads();
            await _createUseCase.ExecuteAsync(new CreateTradingSetupCommand(NameText, DescriptionText, images), token);
            CatalogCommitted?.Invoke(this, EventArgs.Empty);
            SuccessMessage = "Trading setup created.";
            ResetDraft();
            IsCreateFormVisible = false;
            _ = await LoadAsync(true, token);
            Focus("Top");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (InvalidOperationException exception) when (exception.Message == CreateTradingSetupUseCase.DuplicateNameMessage)
        {
            IsNameInvalid = true;
            ValidationErrorMessage = CreateTradingSetupUseCase.DuplicateNameMessage;
            Focus("Name");
        }
        catch (ArgumentException) { ValidationErrorMessage = "Please check the trading setup details."; Focus("Name"); }
        catch (Exception) { SaveErrorMessage = "Trading setup could not be created."; }
        finally { IsSaving = false; }
    }

    private bool CanUseRowAction(Guid setupId) =>
        setupId != Guid.Empty && !IsBusy && !IsCreateFormVisible && !IsEditFormVisible;

    public event EventHandler? CatalogCommitted;
    public event EventHandler<EventArgs>? DetailsOpened;

    private async Task ViewAsync(Guid setupId, CancellationToken token)
    {
        await LoadDetailsAsync(setupId, token);
    }

    /// <summary>Read-only identity navigation; independent of list membership/activation.</summary>
    public async Task<bool> OpenDetailsByIdAsync(Guid setupId, CancellationToken token = default)
    {
        if (setupId == Guid.Empty || IsCreateFormVisible || IsEditFormVisible) return false;
        long version = _workspaceVersion;
        // Drain the destination's existing list loader before invoking its normal details use case.
        await _loadGate.WaitAsync(token); _loadGate.Release();
        if (version != _workspaceVersion || IsBusy || IsImageFormOpen) return false;
        return (await LoadDetailsAsync(setupId, token))?.Id == setupId;
    }

    private async Task EditAsync(Guid setupId, CancellationToken token)
    {
        TradingSetupDetails? setup = await LoadDetailsAsync(setupId, token);
        if (setup is null) return;
        Preview = null;
        StagedExamples = ExampleCards.Select(card => new StagedSetupExample(card)).ToArray();
        EditNameText = setup.Name;
        EditDescriptionText = setup.Description ?? string.Empty;
        IsEditNameInvalid = false;
        EditErrorMessage = null;
        Missing = Conflict = false;
        IsEditFormVisible = true;
        Focus("Name");
    }

    private async Task<TradingSetupDetails?> LoadDetailsAsync(Guid setupId, CancellationToken token)
    {
        ActionErrorMessage = SuccessMessage = null;
        long version = _workspaceVersion;
        IsLoadingDetails = true;
        try
        {
            TradingSetupDetails? setup = await _detailsUseCase.ExecuteAsync(setupId, token);
            if (version != _workspaceVersion) return null;
            token.ThrowIfCancellationRequested();
            if (setup is null)
            {
                if (IsEditFormVisible) { ReportConflict(true); return null; }
                if (SelectedTradingSetup?.Id == setupId) SelectedTradingSetup = null;
                ActionErrorMessage = NotFoundMessage;
                _ = await LoadAsync(true, token);
                return null;
            }

            ReturnRowId = setup.Id;
            if (!IsEditFormVisible)
            {
                SelectedTradingSetup = setup;
                DetailsOpened?.Invoke(this, EventArgs.Empty);
            }
            await LoadExamplesAsync(setup.Id, token);
            if (version != _workspaceVersion) return null;
            SelectedTradingSetup = setup;
            return setup;
        }
        catch (Exception) when (version != _workspaceVersion) { return null; }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            ActionErrorMessage = "Trading setup details could not be loaded.";
            return null;
        }
        finally { if (version == _workspaceVersion) IsLoadingDetails = false; }
    }

    private void CloseDetails()
    {
        if (IsEditFormVisible) return;
        SelectedTradingSetup = null;
        ActionErrorMessage = null;
        ReturnToRow();
    }

    private void CancelEdit()
    {
        StageExamplesCommand.Cancel();
        SaveErrorMessage = null;
        StagedExamples = [];
        EditNameText = EditDescriptionText = string.Empty;
        SelectedTradingSetup = null;
        IsEditNameInvalid = false;
        EditErrorMessage = null;
        IsEditFormVisible = false;
        Missing = Conflict = false;
        ReturnToRow();
    }

    private async Task SaveChangesAsync(CancellationToken token)
    {
        EditErrorMessage = SaveErrorMessage = null;
        if (SelectedTradingSetup is null) return;
        if (Missing || Conflict) { ReportConflict(Missing); return; }
        if (!ValidateEditor()) return;
        ActionErrorMessage = SuccessMessage = null;

        IsUpdating = true;
        try
        {
            var imageEdits = GetImageEdits();
            UpdateTradingSetupResult result = await _updateUseCase.ExecuteAsync(
                new UpdateTradingSetupCommand(SelectedTradingSetup.Id, EditNameText, EditDescriptionText, imageEdits, SelectedTradingSetup), token);
            if (result.WasChanged) CatalogCommitted?.Invoke(this, EventArgs.Empty);
            SelectedTradingSetup = result.TradingSetup with { TradeCount = SelectedTradingSetup.TradeCount };
            StagedExamples = [];
            ReplaceListItem(result.TradingSetup);
            IsEditNameInvalid = false;
            IsEditFormVisible = false;
            SuccessMessage = result.WasChanged ? "Trading setup updated." : null;
            if (imageEdits is not null)
            {
                try { await LoadExamplesAsync(result.TradingSetup.Id, token); }
                catch (Exception) when (!token.IsCancellationRequested)
                {
                    StopGallery();
                    ExampleCards = [];
                    ActionErrorMessage = "Changes saved. Reopen the Setup to reload its images.";
                }
            }
            if (!result.CleanupComplete)
                ActionErrorMessage = (ActionErrorMessage ?? "Changes saved.") + " Some unused image files could not be removed.";
            if (result.WasChanged) _ = await LoadAsync(true, token);
            Focus("Details");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (KeyNotFoundException) { ReportConflict(true); }
        catch (SetupConflictException) { ReportConflict(false); }
        catch (InvalidOperationException exception) when (exception.Message == UpdateTradingSetupUseCase.DuplicateNameMessage)
        {
            IsEditNameInvalid = true;
            EditErrorMessage = UpdateTradingSetupUseCase.DuplicateNameMessage;
            Focus("Name");
        }
        catch (ArgumentException) { EditErrorMessage = "Please check the trading setup details."; Focus("Error"); }
        catch (Exception) { EditErrorMessage = "Trading setup changes could not be saved."; Focus("Error"); }
        finally { IsUpdating = false; }
    }

    private async Task DeleteAsync(Guid setupId, CancellationToken token)
    {
        TradingSetupListItem? row = TradingSetups.FirstOrDefault(item => item.Id == setupId);
        string name = row?.DisplayName ?? SelectedDisplayName ?? "this setup";
        bool confirmed = _dialogService.Confirm(new ConfirmationDialogRequest(
            "Delete trading setup?",
            $"Delete \"{name}\"? This action cannot be undone.",
            "Delete Setup",
            isDestructive: true));
        if (!confirmed) return;

        ActionErrorMessage = SuccessMessage = null;
        IsDeleting = true;
        try
        {
            DeleteTradingSetupResult result = await _deleteUseCase.ExecuteAsync(setupId, token);
            if (result == DeleteTradingSetupResult.Referenced)
            {
                _dialogService.ShowInformation(new InformationDialogRequest(
                    "Cannot delete trading setup",
                    DeleteBlockedMessage));
                return;
            }

            CatalogCommitted?.Invoke(this, EventArgs.Empty);
            TradingSetups = TradingSetups.Where(item => item.Id != setupId).ToArray();
            if (SelectedTradingSetup?.Id == setupId)
            {
                IsEditFormVisible = false;
                SelectedTradingSetup = null;
            }

            SuccessMessage = "Trading setup deleted.";
            Focus("Top");
            if (result == DeleteTradingSetupResult.DeletedWithCleanupWarning)
                ActionErrorMessage = "Setup deleted. Some unused image files could not be removed.";
            _ = await LoadAsync(true, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (KeyNotFoundException)
        {
            TradingSetups = TradingSetups.Where(item => item.Id != setupId).ToArray();
            if (SelectedTradingSetup?.Id == setupId)
            {
                IsEditFormVisible = false;
                SelectedTradingSetup = null;
            }
            ActionErrorMessage = NotFoundMessage;
            _ = await LoadAsync(true, token);
        }
        catch (Exception) { ActionErrorMessage = "Trading setup could not be deleted."; }
        finally { IsDeleting = false; }
    }

    private void ReplaceListItem(TradingSetupDetails setup)
    {
        TradingSetups = TradingSetups.Select(item => item.Id != setup.Id ? item : item with
        {
            Name = setup.Name,
            Description = setup.Description,
            UpdatedAtUtc = setup.UpdatedAtUtc,
            HasNameCollision = item.HasNameCollision && item.Name == setup.Name
        }).ToArray();
    }

    private bool IsBusy => IsImageBusy || IsLoading || IsSaving || IsLoadingDetails || IsUpdating || IsDeleting;

    private void ResetDraft()
    {
        StageExamplesCommand.Cancel();
        StagedExamples = [];
        NameText = string.Empty;
        DescriptionText = string.Empty;
        IsNameInvalid = false;
    }

    private void SetMessage(ref string? field, string? value, string hasProperty,
        [System.Runtime.CompilerServices.CallerMemberName] string? property = null)
    {
        if (!SetProperty(ref field, value, property)) return;
        OnPropertyChanged(hasProperty);
        if (value is not null && property is nameof(ActionErrorMessage) or nameof(ListErrorMessage))
            Focus("Top");
    }

    private void NotifyCommands()
    {
        RelatedNotes?.NotifyNavigationChanged();
        RefreshCommand.NotifyCanExecuteChanged(); ShowCreateCommand.NotifyCanExecuteChanged();
        CancelCreateCommand.NotifyCanExecuteChanged(); CreateCommand.NotifyCanExecuteChanged();
        ViewCommand.NotifyCanExecuteChanged();
        EditCommand.NotifyCanExecuteChanged(); CloseDetailsCommand.NotifyCanExecuteChanged();
        CancelEditCommand.NotifyCanExecuteChanged(); SaveChangesCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
        StageExamplesCommand.NotifyCanExecuteChanged();
        RemoveStagedCommand.NotifyCanExecuteChanged();
        UploadExampleCommand.NotifyCanExecuteChanged();
        ViewExampleCommand.NotifyCanExecuteChanged();
        RetryThumbnailCommand.NotifyCanExecuteChanged();
        AnalyzeCommand.NotifyCanExecuteChanged();
        ViewTradesCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(EditorEnabled));
        OnPropertyChanged(nameof(IsImageFormOpen));
        OnPropertyChanged(nameof(EditorTitle));
        OnPropertyChanged(nameof(EditorName));
        OnPropertyChanged(nameof(EditorDescription));
        OnPropertyChanged(nameof(InvalidName));
        OnPropertyChanged(nameof(InvalidDescription));
        OnPropertyChanged(nameof(EditorCancel));
        OnPropertyChanged(nameof(EditorSave));
        OnPropertyChanged(nameof(SaveLabel));
    }

    private async Task<bool> LoadAsync(bool force, CancellationToken token)
    {
        await _loadGate.WaitAsync(token);
        try
        {
            if (!force && _hasLoadedSuccessfully) return true;
            IsLoading = true;
            ListErrorMessage = null;
            try
            {
                IReadOnlyList<TradingSetupListItem> setups;
                long version;
                do
                {
                    version = _catalogVersion;
                    setups = await _reader.GetCatalogAsync(token);
                    token.ThrowIfCancellationRequested();
                } while (version != _catalogVersion);
                TradingSetups = setups;
                if (SelectedTradingSetup is not null && setups.All(item => item.Id != SelectedTradingSetup.Id))
                {
                    if (IsEditFormVisible) ReportConflict(true);
                    else SelectedTradingSetup = null;
                }
                else if (SelectedTradingSetup is { } selected && !IsEditFormVisible)
                    SelectedTradingSetup = selected with { TradeCount = setups.Single(row => row.Id == selected.Id).TradeCount };
                _hasLoadedSuccessfully = true;
                return true;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception)
            {
                _hasLoadedSuccessfully = false;
                ListErrorMessage = "Trading setups could not be loaded.";
                return false;
            }
            finally { IsLoading = false; }
        }
        finally { _loadGate.Release(); }
    }
}
