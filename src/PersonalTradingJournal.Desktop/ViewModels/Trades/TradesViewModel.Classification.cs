using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Mistakes;

namespace PersonalTradingJournal.Desktop.ViewModels.Trades;

public sealed partial class TradesViewModel
{
    private enum ClassificationEditor { None, Setup, Mistake, Description, InitialRisk }

    private ClassificationEditor _classificationEditor;
    private TradeMistakeListItem? _editingMistakeNote;
    public TradeMistakeListItem? EditingMistakeNote
    {
        get => _editingMistakeNote;
        private set
        {
            if (!SetProperty(ref _editingMistakeNote, value)) return;
            OnPropertyChanged(nameof(IsChoosingMistake));
            OnPropertyChanged(nameof(MistakeSaveLabel));
            AssignMistakeCommand.NotifyCanExecuteChanged();
        }
    }

    public bool IsChoosingMistake => EditingMistakeNote is null;
    public bool MistakeInputEnabled => !IsAssigningMistake && !IsRemovingMistake && !IsTradeMistakesLoading;
    public string MistakeSaveLabel => IsChoosingMistake ? "Save Mistake" : "Save note";
    public string EmptyMistakeOptions => _allTradingMistakes.Count == 0
        ? "Your catalog is empty. Create a mistake in Analysis → Mistakes."
        : "All mistakes in your catalog are already assigned to this trade.";
    public IRelayCommand<TradeMistakeListItem> EditMistakeNoteCommand { get; private set; } = null!;
    public IAsyncRelayCommand RetryTradeMistakesCommand { get; private set; } = null!;
    public IAsyncRelayCommand RetryMistakeOptionsCommand { get; private set; } = null!;

    public bool IsSetupEditorOpen => _classificationEditor == ClassificationEditor.Setup;
    public bool IsMistakeEditorOpen => _classificationEditor == ClassificationEditor.Mistake;
    public bool HasTradeClassificationDraft => IsSetupEditorOpen || IsMistakeEditorOpen;
    public bool HasTradeDetailDraft => _classificationEditor != ClassificationEditor.None;
    public bool HasSavedTradeSetup => SelectedTradeDetail?.TradingSetupId is not null;
    public string TradeSetupEditorLabel => HasSavedTradeSetup ? "Change Setup" : "Add Setup";

    public IRelayCommand OpenSetupEditorCommand { get; private set; } = null!;
    public IRelayCommand CancelSetupEditorCommand { get; private set; } = null!;
    public IRelayCommand OpenMistakeEditorCommand { get; private set; } = null!;
    public IRelayCommand CancelMistakeEditorCommand { get; private set; } = null!;

    private void InitializeClassificationCommands()
    {
        OpenSetupEditorCommand = new RelayCommand(
            () =>
            {
                if (!CanOpenClassificationEditor()) return;
                TradingSetupSaveErrorMessage = null;
                SynchronizeTradeDetailTradingSetupOptions();
                SetClassificationEditor(ClassificationEditor.Setup);
            }, CanOpenClassificationEditor);
        CancelSetupEditorCommand = new RelayCommand(
            () =>
            {
                if (!IsSetupEditorOpen || IsTradingSetupSaving) return;
                TradingSetupSaveErrorMessage = null;
                SetClassificationEditor(ClassificationEditor.None);
                SynchronizeTradeDetailTradingSetupOptions();
            }, () => IsSetupEditorOpen && !IsTradingSetupSaving);
        RetryTradeMistakesCommand = new AsyncRelayCommand(async token =>
        {
            if (SelectedTradeDetail is { } detail)
                await LoadTradeMistakesAsync(detail.Id, true, token);
        }, () => HasTradeMistakesError && CanOpenClassificationEditor());
        RetryMistakeOptionsCommand = new AsyncRelayCommand(async token =>
        {
            var epoch = _browseEpoch;
            var filter = FilterMistake.Filter;
            if (await LoadTradingMistakeOptionsAsync(true, token) && _browseActive &&
                epoch == _browseEpoch && !HasAnalyticsScope && filter != FilterMistake.Filter)
                await LoadTradeListAsync(false, token);
        }, () => HasTradingMistakeOptionsError && !IsTradingMistakeOptionsLoading);
        EditMistakeNoteCommand = new RelayCommand<TradeMistakeListItem>(item =>
        {
            if (item is null || !CanRemoveMistake(item) || !CanOpenClassificationEditor()) return;
            EditingMistakeNote = item;
            TradeMistakeNoteText = item.Note ?? "";
            AssignMistakeErrorMessage = AssignMistakeSuccessMessage = null;
            SetClassificationEditor(ClassificationEditor.Mistake);
        }, item => CanRemoveMistake(item) && CanOpenClassificationEditor());
        OpenMistakeEditorCommand = new RelayCommand(
            () =>
            {
                if (!CanOpenClassificationEditor() || HasTradeMistakesError) return;
                AssignMistakeErrorMessage = null;
                AssignMistakeSuccessMessage = null;
                SetClassificationEditor(ClassificationEditor.Mistake);
            }, () => CanOpenClassificationEditor() && !HasTradeMistakesError);
        CancelMistakeEditorCommand = new RelayCommand(
            () =>
            {
                if (!IsMistakeEditorOpen || IsAssigningMistake) return;
                SelectedTradingMistake = null;
                TradeMistakeNoteText = string.Empty;
                AssignMistakeErrorMessage = null;
                SetClassificationEditor(ClassificationEditor.None);
            }, () => IsMistakeEditorOpen && !IsAssigningMistake);

        PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(HasTradeDetailDraft) or nameof(IsTradeFormVisible)
                or nameof(IsCloseTradeVisible) or nameof(IsAddScreenshotVisible))
                RelatedNotes?.NotifyNavigationChanged();

            if (args.PropertyName is nameof(HasTradingMistakeOptionsError) or nameof(IsTradingMistakeOptionsLoading))
            {
                RetryMistakeOptionsCommand.NotifyCanExecuteChanged();
                AssignMistakeCommand.NotifyCanExecuteChanged();
            }
            if (args.PropertyName is nameof(HasTradeMistakesError) or nameof(TradeMistakes) or nameof(SelectedTradeDetail) or nameof(IsTradeDetailVisible)
                or nameof(IsTradeDetailLoading) or nameof(IsTradeMistakesLoading) or nameof(IsTradeScreenshotsLoading)
                or nameof(IsTradeEditVisible) or nameof(IsManualEntryVisible) or nameof(IsSaving) or nameof(IsDeletingTrade)
                or nameof(IsCloseTradeVisible) or nameof(IsClosingTrade) or nameof(IsAddScreenshotVisible)
                or nameof(IsAddingScreenshot) or nameof(IsDeletingScreenshot) or nameof(IsTradingSetupSaving)
                or nameof(IsAssigningMistake) or nameof(IsRemovingMistake) or nameof(HasTradeDetailDraft) or nameof(IsUpdatingTrade))
            {
                OpenDescriptionEditorCommand.NotifyCanExecuteChanged();
                OpenInitialRiskEditorCommand.NotifyCanExecuteChanged();
                OpenSetupEditorCommand.NotifyCanExecuteChanged();
                OpenMistakeEditorCommand.NotifyCanExecuteChanged();
                OnPropertyChanged(nameof(MistakeInputEnabled));
                EditMistakeNoteCommand.NotifyCanExecuteChanged();
                RetryTradeMistakesCommand.NotifyCanExecuteChanged();
                AssignMistakeCommand.NotifyCanExecuteChanged();
                RemoveMistakeCommand.NotifyCanExecuteChanged();
                CancelSetupEditorCommand.NotifyCanExecuteChanged();
                CancelMistakeEditorCommand.NotifyCanExecuteChanged();
            }
        };
    }

    private bool CanOpenClassificationEditor() =>
        IsTradeDetailVisible && SelectedTradeDetail is not null && !HasTradeDetailDraft &&
        !IsTradeDetailLoading && !IsTradeMistakesLoading && !IsTradeScreenshotsLoading &&
        !IsTradeFormVisible && !IsSaving && !IsUpdatingTrade && !IsDeletingTrade &&
        !IsCloseTradeVisible && !IsClosingTrade && !IsAddScreenshotVisible &&
        !IsAddingScreenshot && !IsDeletingScreenshot && !IsTradingSetupSaving &&
        !IsAssigningMistake && !IsRemovingMistake;

    private void SetClassificationEditor(ClassificationEditor editor)
    {
        if (_classificationEditor == editor) return;
        bool closedDescription = IsDescriptionEditorOpen;
        bool closedInitialRisk = IsInitialRiskEditorOpen;
        _classificationEditor = editor;
        if (!IsMistakeEditorOpen) EditingMistakeNote = null;
        if (closedDescription)
        {
            TradeDescriptionDraft = string.Empty;
            TradeDescriptionError = null;
        }
        if (closedInitialRisk) ResetInitialRiskInput(null);
        OnPropertyChanged(nameof(IsInitialRiskEditorOpen));
        OnPropertyChanged(nameof(InitialRiskInputLabel));
        NotifyInitialRiskCommands();
        OnPropertyChanged(nameof(IsDescriptionEditorOpen));
        SaveTradeDescriptionCommand.NotifyCanExecuteChanged();
        CancelDescriptionEditorCommand.NotifyCanExecuteChanged();
        RemoveMistakeCommand.NotifyCanExecuteChanged();
        DeleteScreenshotCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(IsSetupEditorOpen));
        OnPropertyChanged(nameof(IsMistakeEditorOpen));
        OnPropertyChanged(nameof(HasTradeClassificationDraft));
        OnPropertyChanged(nameof(HasTradeDetailDraft));
        ShowTradeDetailCommand.NotifyCanExecuteChanged();
        CloseTradeDetailCommand.NotifyCanExecuteChanged();
        ShowTradeEditCommand.NotifyCanExecuteChanged();
        ShowSelectedTradeEditCommand.NotifyCanExecuteChanged();
        ShowManualEntryCommand.NotifyCanExecuteChanged();
        ShowCloseTradeCommand.NotifyCanExecuteChanged();
        ShowAddScreenshotCommand.NotifyCanExecuteChanged();
        DeleteTradeCommand.NotifyCanExecuteChanged();
        DeleteSelectedTradeCommand.NotifyCanExecuteChanged();
        RefreshCommand.NotifyCanExecuteChanged();
    }
}
