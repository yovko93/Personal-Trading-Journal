using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.Journals;
using PersonalTradingJournal.Desktop.Dialogs;
using PersonalTradingJournal.Desktop.ViewModels.DailyReview;
using PersonalTradingJournal.Domain.Journals;

namespace PersonalTradingJournal.Desktop.ViewModels.Journals;

public sealed record JournalAccountOption(Guid? Id, string Name, bool IsAvailable = true)
{
    public const string General = "General journal";
    public string JournalName => Id is null ? General : Name;
}

/// <summary>A shared draft and review editor for one trading date and one exact Account scope.</summary>
public sealed partial class JournalViewModel : ObservableObject
{
    private static readonly JournalAccountOption AllAccounts = new(null, "All accounts");
    private readonly IDailyJournalRepository _repository;
    private readonly ITradingAccountReader _accountReader;
    private readonly IDialogService _dialogs;
    private readonly TimeProvider _clock;
    private IReadOnlyList<JournalAccountOption> _accounts = [AllAccounts];
    private JournalAccountOption _selectedAccount = AllAccounts;
    private JournalAccountOption _editorAccount = AllAccounts, _loadedAccount = AllAccounts;
    private bool _targetCollision;
    private bool _isExplicitAdd;
    private Guid? _expectedJournalId;
    private DateTime? _selectedDate;
    private DailyJournalEntry? _entry;
    private string _text = "", _savedText = "";
    private string _wentWell = "", _needsImprovement = "", _nextTradingDay = "";
    private DailyReviewAnswers _savedReview = DailyReviewAnswers.Empty;
    private string? _errorMessage, _notice;
    private bool _active, _hasLoaded, _isLoading, _isSaving, _reloadRequired, _updatingAccounts, _hasDateInputError, _completionAttempted;
    private bool _preserveOnNextActivation;
    private bool _resetOnNextActivation;
    private bool _isEditorOpen;
    private bool _isDeleting;
    private bool _loadTradeContext = true;
    private CancellationTokenSource? _loadCancellation, _saveCancellation;
    private long _generation;

    public JournalViewModel(IDailyJournalRepository repository, ITradingAccountReader accountReader,
        IDialogService dialogs, JournalTradeContextViewModel tradeContext, TimeProvider? timeProvider = null,
        IDailyJournalHistoryReader? historyReader = null, JournalPreferences? preferences = null,
        JournalRecoveryStore? recovery = null, IReviewClipboard? clipboard = null)
    {
        Preferences = preferences ?? new JournalPreferences();
        _recovery = recovery;
        RestoreFieldsCommand = new AsyncRelayCommand(RestoreFieldsAsync, CanRestoreFields);
        DiscardCopyCommand = new RelayCommand(DiscardCopy, () => HasRecoveryCopy && !IsBusy);
        RetryRecoveryCommand = new AsyncRelayCommand(() => CheckRecoveryAsync(remove: false), () => CanRetryRecovery && !IsBusy);
        RemoveUnreadableCopyCommand = new AsyncRelayCommand(() => CheckRecoveryAsync(remove: true), () => CanRemoveUnreadableCopy && !IsBusy);
        SaveTemplateCommand = new RelayCommand(SaveTemplate);
        RemoveTemplateCommand = new RelayCommand(RemoveTemplate);
        InsertTemplateCommand = new RelayCommand(InsertTemplate);
        _repository = repository;
        ViewFocusSourceCommand = new AsyncRelayCommand(ViewFocusSourceAsync);
        _accountReader = accountReader;
        _dialogs = dialogs;
        _clock = timeProvider ?? TimeProvider.System;
        _clipboard = clipboard ?? new Views.DailyReview.WpfReviewClipboard();
        PreviousDayCommand = DayCommand(-1);
        TodayCommand = DayCommand(0);
        NextDayCommand = DayCommand(1);
        OpenSelectedAccountCommand = new RelayCommand(OpenSelectedAccount, CanOpenSelectedAccount);
        ToggleDayReviewCommand = new RelayCommand(ToggleDayReview);
        CopyFieldsCommand = new RelayCommand(CopyFields, () => CanCopyFields);
        TradeContext = tradeContext;
        History = historyReader is null ? null : new JournalHistoryViewModel(historyReader, OpenFromHistory, repository, _clock,
            (date, account) => TryOpenScope(date, account.Id, account.Name));
        _selectedDate = CurrentTradingDay;
        SaveCommand = new AsyncRelayCommand(SaveAsync, CanSave);
        SaveDraftAndCloseCommand = new AsyncRelayCommand(SaveDraftAndCloseAsync, CanSave);
        DeleteCommand = new AsyncRelayCommand(DeleteAsync, CanDelete);
        CompleteReviewCommand = new AsyncRelayCommand(CompleteReviewAsync, CanSave);
        ReopenReviewCommand = new AsyncRelayCommand(ReopenReviewAsync, CanReopen);
        OpenEditorCommand = new RelayCommand(OpenEditor, CanOpenEditor);
        CloseEditorCommand = new RelayCommand(CloseEditor, () => IsEditorOpen && !IsBusy);
        RefreshCommand = new AsyncRelayCommand(async () => { await RefreshAsync(); }, () => _active && !IsBusy,
            AsyncRelayCommandOptions.AllowConcurrentExecutions);
        if (History is not null) History.RefreshRequested = () => RefreshCommand.ExecuteAsync(null);
        CancelOperationCommand = new RelayCommand(CancelOperation,
            () => IsLoading || (IsSaving && _saveCancellation?.IsCancellationRequested == false));
    }

    public IReadOnlyList<JournalAccountOption> Accounts => _accounts;
    public JournalAccountOption SelectedAccount
    {
        get => _selectedAccount;
        set
        {
            // WPF can temporarily clear selection while replacing ItemsSource. Only the
            // explicit All accounts item may select the independent global journal.
            if (_updatingAccounts || value is null || value.Id == _selectedAccount.Id) return;
            if (value.Id == Guid.Empty || IsSaving || (!IsEditorOpen && !TryChangeScope()))
            {
                OnPropertyChanged();
                return;
            }
            _selectedAccount = value;
            OnPropertyChanged();
            if (IsEditorOpen)
            {
                // The page filter may change History, never the identity or fields of an open form.
                LoadTask = History?.SetScopeAsync(value.Id) ?? Task.CompletedTask;
                NotifyState();
            }
            else ScopeChanged(syncHistoryAccount: true);
        }
    }

    public JournalAccountOption EditorAccount
    {
        get => _editorAccount;
        set
        {
            if (_updatingAccounts || value is null || value.Id == _editorAccount.Id) return;
            if (!CanChooseEditorAccount || value.Id == Guid.Empty || !CanLeaveDayReview()) { OnPropertyChanged(); return; }
            _editorAccount = value;
            if (_targetCollision) { _targetCollision = _reloadRequired = false; _errorMessage = null; }
            OnPropertyChanged();
            NotifyState();
            if (_loadTradeContext) _ = TradeContext.SetScopeAsync(SelectedTradingDate, value.Id);
            ScheduleRecovery();
            ScheduleAutoSave();
        }
    }
    public bool CanChooseEditorAccount => IsEditorOpen && CanReadContent && !IsBusy && !HasRecoveryCopy;

    public DateTime? SelectedDate
    {
        get => _selectedDate;
        set
        {
            DateTime? date = value.HasValue ? DateTime.SpecifyKind(value.Value.Date, DateTimeKind.Unspecified) : null;
            if (_selectedDate == date) return;
            if (!TryChangeScope())
            {
                OnPropertyChanged();
                return;
            }
            _selectedDate = date;
            OnPropertyChanged();
            ScopeChanged();
        }
    }

    public string Text
    {
        get => _text;
        set
        {
            if (!CanEdit || value is null || !SetProperty(ref _text, value)) return;
            _notice = null;
            NotifyState();
            ScheduleRecovery();
            ScheduleAutoSave();
        }
    }

    public string WentWell
    {
        get => _wentWell;
        set => SetAnswer(ref _wentWell, value);
    }

    public string NeedsImprovement
    {
        get => _needsImprovement;
        set => SetAnswer(ref _needsImprovement, value);
    }

    public string NextTradingDay
    {
        get => _nextTradingDay;
        set => SetAnswer(ref _nextTradingDay, value);
    }

    private void SetAnswer(ref string field, string value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (!CanEdit || value is null || !SetProperty(ref field, value, name)) return;
        _notice = null;
        NotifyState();
        ScheduleRecovery();
        ScheduleAutoSave();
    }

    public bool HasDateInputError
    {
        get => _hasDateInputError;
        set { if (SetProperty(ref _hasDateInputError, value)) { NotifyState(); ScheduleAutoSave(); } }
    }
    public bool IsDirty => !string.Equals(_text, _savedText, StringComparison.Ordinal)
        || !string.Equals(_wentWell, _savedReview.WentWell, StringComparison.Ordinal)
        || !string.Equals(_needsImprovement, _savedReview.NeedsImprovement, StringComparison.Ordinal)
        || !string.Equals(_nextTradingDay, _savedReview.NextTradingDay, StringComparison.Ordinal)
        // Selecting a destination alone cannot create a journal. Moving a saved one is an edit.
        || (IsExisting && EditorAccount.Id != _loadedAccount.Id);
    public string SaveLabel => IsCompleted ? "Save changes" : "Complete Journal";
    public string DraftLabel => IsCompleted ? "Return to draft" : "Save draft & close";
    public string CloseLabel => IsDirty ? "Discard changes" : "Close";
    public bool IsExisting => _entry is not null;
    public Guid? JournalId => _entry?.Id;
    public bool IsDraft => _entry?.IsDraft ?? true;
    public bool IsCompleted => IsExisting && !IsDraft;
    public long? Revision => _entry?.Revision;
    public bool IsLoading => _isLoading;
    public bool IsSaving => _isSaving || _restoringFields;
    public bool IsBusy => IsLoading || IsSaving;
    public bool CanChangeScope => !IsSaving;
    public bool CanReadContent => _active && _hasLoaded && SelectedDate.HasValue && !IsLoading;
    public bool IsEditorOpen => _isEditorOpen;
    public bool ShowCompactReview => CanReadContent && !IsEditorOpen;
    public bool ShowEmptyReview => ShowCompactReview && !IsExisting;
    public bool ShowContinueReview => ShowCompactReview && IsExisting && IsDraft;
    public bool ShowReopenReview => ShowCompactReview && IsCompleted;
    public bool HasHistory => History is not null;
    public string EntryHeading => $"{SelectedDateHeading} · {CurrentJournalName}";
    public string SelectedDateHeading => SelectedTradingDate?.ToString("dd MMM yyyy", CultureInfo.CurrentCulture) ?? "Choose a date";
    public string EntryStateLabel => !IsExisting ? "No entry" : IsDraft ? "Draft" : "Completed";
    public string SavedText => _entry?.Text ?? "";
    public DailyReviewAnswers SavedReview => _entry?.Review ?? DailyReviewAnswers.Empty;
    public bool CanEdit => IsEditorOpen && CanReadContent && EditorAccount.IsAvailable && !HasRecoveryCopy && (!IsBusy || _autoSaving);
    public bool IsReadOnly => !CanEdit;
    public bool CanComplete => CanSave() && HasMeaningfulContent;
    public string CharacterCountText => $"{Text.Length:N0} / {DailyJournalEntry.MaximumTextLength:N0} characters";
    public string? ErrorMessage => HasDateInputError ? "Enter a valid journal date before saving."
        : Text.Length > DailyJournalEntry.MaximumTextLength
            ? "Journal text cannot exceed 100,000 UTF-16 code units. Your text has been kept; shorten it before saving."
            : ReviewLengthError ?? (_completionAttempted && !HasMeaningfulContent ? CompletionError : _errorMessage);
    public string ScopeMessage => IsEditorOpen
        ? "General journal is separate from each Account’s Journal. The form Account controls saving and Trades. The top filter changes History while editing. Moving a saved Journal requires an empty destination and confirmation."
        : _loadedAccount.Id != SelectedAccount.Id
        ? $"The Journal and Trade context are for {_loadedAccount.JournalName}. Open the selected Journal to switch to {SelectedAccount.JournalName}."
        : SelectedAccount.Id is null
        ? "General journal is separate from each account’s journal. Trades show active accounts. History includes inactive accounts too."
        : !SelectedAccount.IsAvailable
            ? "This account is unavailable. Its journal keeps its original account scope and cannot be saved."
            : $"Journal for {SelectedAccount.Name}. Trading days start at 18:00 New York time.";
    public string EmptyReviewText => _loadedAccount.Id is null
        ? "No entry in General journal for this date. Account-specific entries may appear in Journal history."
        : $"No journal for this date in {_loadedAccount.Name}.";
    public string StatusText => _restoringFields ? "Checking recovery copy…" : IsSaving
        ? _saveCancellation?.IsCancellationRequested == true ? "Cancelling operation…" : _isDeleting ? "Deleting journal…" : "Saving…"
        : IsLoading ? "Loading journal…"
        : !SelectedDate.HasValue ? "Choose a journal date."
        : !_hasLoaded && _errorMessage is not null ? "Journal unavailable"
        : _isExplicitAdd && _targetCollision ? "An entry already exists for this date and Account."
        : _reloadRequired ? "Refresh required before saving. Your text has been kept, along with your review answers."
        : IsDirty ? "Unsaved changes"
        : _notice ?? (!_hasLoaded ? "Select Refresh to load this journal."
            : !IsExisting ? "New draft — not saved"
            : IsDraft ? "Saved draft" : "Completed review");

    public IAsyncRelayCommand SaveCommand { get; }
    public IAsyncRelayCommand SaveDraftAndCloseCommand { get; }
    public IAsyncRelayCommand DeleteCommand { get; }
    public IAsyncRelayCommand CompleteReviewCommand { get; }
    public IAsyncRelayCommand ReopenReviewCommand { get; }
    public IAsyncRelayCommand RefreshCommand { get; }
    public IAsyncRelayCommand ReloadCommand => RefreshCommand;
    public IRelayCommand CancelOperationCommand { get; }
    public IRelayCommand OpenEditorCommand { get; }
    public IRelayCommand CloseEditorCommand { get; }
    public Task LoadTask { get; private set; } = Task.CompletedTask;
    public JournalTradeContextViewModel TradeContext { get; }
    public JournalHistoryViewModel? History { get; }
    public event EventHandler? JournalDataCommitted;
    public event EventHandler? NewFormClosed;
    public event EventHandler<EventArgs>? EntryRequested;
    public void RevealEntry() => EntryRequested?.Invoke(this, EventArgs.Empty);
    internal event EventHandler? EditorClosed;

    private bool OpenFromHistory(JournalHistoryItem item)
    {
        if (!_active || IsSaving) return false;
        // Never reload over the same editor's in-progress changes or conflict.
        if (JournalId == item.Id && (IsDirty || _reloadRequired)) return true;
        if (!TryChangeScope()) return false;
        _selectedDate = item.TradingDate.ToDateTime(TimeOnly.MinValue);
        _selectedAccount = Accounts.FirstOrDefault(a => a.Id == item.AccountId)
            ?? new(item.AccountId, item.AccountName ?? "Unavailable account", false);
        _hasDateInputError = false;
        OnPropertyChanged(nameof(SelectedDate));
        OnPropertyChanged(nameof(SelectedAccount));
        // Retain the browsing Account and page. Authorize editing only after the final identity check.
        ScopeChanged(item.Id, openDraft: item.IsDraft);
        return true;
    }

    private bool CanOpenEditor() => CanReadContent && _loadedAccount.IsAvailable && IsDraft && !IsBusy && !HasDateInputError;
    private void OpenEditor()
    {
        if (!CanOpenEditor()) return;
        _isEditorOpen = true;
        NotifyState();
    }
    private void CloseEditor()
    {
        if (!IsEditorOpen || IsBusy || !CanLeaveDayReview() || !ConfirmDiscard()) return;
        if (_targetCollision) _reloadRequired = false;
        if (!_reloadRequired) _errorMessage = null;
        _ = RestoreTradeScopeAsync(_loadedAccount);
        PublishEntry(_entry); // Explicit discard restores the loaded revision, not another scope.
        _isEditorOpen = false;
        _notice = null;
        NotifyState();
        if (!IsExisting) NewFormClosed?.Invoke(this, EventArgs.Empty);
        else EditorClosed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Atomically opens an explicitly requested date and Account scope; null is the independent All accounts journal.</summary>
    public bool TryOpenScope(DateOnly date, Guid? accountId, string accountName, Guid? expectedJournalId = null)
    {
        if (IsSaving || accountId == Guid.Empty) return false;
        bool sameScope = SelectedTradingDate == date && (_hasLoaded ? _loadedAccount.Id : SelectedAccount.Id) == accountId;
        // An active form can point at a pending move while History still shows its source.
        if (sameScope && (!_active || !IsEditorOpen || EditorAccount.Id == accountId) &&
            (!_active || !expectedJournalId.HasValue || IsDirty || _reloadRequired) &&
            (expectedJournalId is null || JournalId == expectedJournalId))
        {
            _resetOnNextActivation = false; // An explicit scope request takes precedence over default page entry.
            // Targeted Calendar navigation may revisit an inactive editor. Do not silently
            // reload its retained draft or clear a revision conflict (including a clean reopen conflict).
            _preserveOnNextActivation = _hasLoaded && (IsDirty || _reloadRequired);
            return true;
        }
        if (!TryChangeScope()) return false;
        _resetOnNextActivation = false;
        _preserveOnNextActivation = false;
        _selectedDate = date.ToDateTime(TimeOnly.MinValue);
        _selectedAccount = accountId.HasValue ? new(accountId, accountName) : AllAccounts;
        _hasDateInputError = false;
        OnPropertyChanged(nameof(SelectedDate));
        OnPropertyChanged(nameof(SelectedAccount));
        ScopeChanged(expectedJournalId);
        return true;
    }

    public Task ActivateAsync() => ActivateAsync(loadTradeContext: true);

    public Task ActivateAsync(bool loadTradeContext, bool newEntry = false, Guid? expectedJournalId = null,
        bool resumeDayReview = false)
    {
        if (expectedJournalId.HasValue) _expectedJournalId = expectedJournalId;
        _loadTradeContext = loadTradeContext;
        if (_retainDayReview)
        {
            if (resumeDayReview) _resetOnNextActivation = false;
            else StopDayReview(retain: false);
        }
        if (_resetOnNextActivation)
        {
            // Set only after the shell's departure guard succeeds. Inline Calendar activation
            // never requests this reset, and a vetoed departure never deactivates the page.
            _resetOnNextActivation = _preserveOnNextActivation = false;
            _selectedDate = CurrentTradingDay;
            _selectedAccount = AllAccounts;
            _hasDateInputError = false;
            OnPropertyChanged(nameof(SelectedDate));
            OnPropertyChanged(nameof(SelectedAccount));
            ScopeChanged();
        }
        Task history = History?.ActivateAsync(SelectedAccount.Id) ?? Task.CompletedTask;
        bool preserve = _preserveOnNextActivation;
        _preserveOnNextActivation = false;
        // Repeated activation cannot discard work in an already-visible editor.
        bool keepEditor = preserve || (_active && (IsDirty || IsSaving || _reloadRequired));
        Task context = loadTradeContext
            ? TradeContext.ActivateAsync(SelectedTradingDate, keepEditor ? EditorAccount.Id : SelectedAccount.Id)
            : Task.CompletedTask;
        if (keepEditor)
        {
            _active = true;
            NotifyState();
            return LoadTask = Task.WhenAll(LoadTask, context, history);
        }
        _active = true;
        _isEditorOpen = false;
        _isExplicitAdd = newEntry;
        return LoadTask = Task.WhenAll(LoadAsync(), context, history);
    }

    public bool TryLeave() => TryChangeScope();

    public void Deactivate(bool resetOnNextActivation = false, bool retainDayReview = false)
    {
        if (IsSaving) return;
        _resetOnNextActivation |= resetOnNextActivation;
        _active = false;
        StopDayReview(retainDayReview);
        if (_retainDayReview)
        {
            // Return to the reviewed form scope even when the History filter differed.
            // A normal Journal navigation still starts at Today and All accounts.
            _resetOnNextActivation = true;
            _selectedAccount = DayAccount;
            ClearEntry(_selectedAccount);
            OnPropertyChanged(nameof(SelectedAccount));
        }
        StopAutoSave();
        StopRecovery();
        CancelLoad();
        TradeContext.Deactivate();
        if (resetOnNextActivation)
        {
            // The shell committed the departure. A citation may bypass the default page
            // reset, so discard the old session here, including its conflict and snapshot.
            _preserveOnNextActivation = false;
            ClearEntry(SelectedAccount);
            History?.Reset();
        }
        else History?.Deactivate();
        NotifyState();
    }

    private bool TryChangeScope() => !IsSaving && CanLeaveDayReview() && ConfirmDiscard();

    private bool ConfirmDiscard()
    {
        // Confirmation pumps a nested UI message loop. It must not race the pending timer.
        StopAutoSave();
        if (!IsDirty && !_retryDiscard) return true;
        if (IsDirty && !_dialogs.Confirm(new ConfirmationDialogRequest(
            "Discard journal changes?", "Discard changes since the last save? Previously saved drafts are kept.",
            "Discard changes", "Keep editing", isDestructive: true)))
        {
            ScheduleAutoSave();
            return false;
        }
        if (TryClearRecovery()) return true;
        // The user explicitly declined to save. Leave the timer stopped until another edit.
        _dialogs.ShowInformation(new("Changes kept in the editor",
            "The temporary recovery copy could not be removed. Close any program using the file, check folder access and try again."));
        return false;
    }

    private void ClearEntry(JournalAccountOption account)
    {
        StopAutoSave();
        SetRecoverySlot(null);
        _isExplicitAdd = false;
        _expectedJournalId = null;
        _hasLoaded = _reloadRequired = false;
        _isEditorOpen = false;
        _errorMessage = _notice = null;
        PublishEntry(null, account);
    }

    private void ScopeChanged(Guid? expectedJournalId = null, bool openDraft = false, bool syncHistoryAccount = false)
    {
        CancelLoad();
        ClearEntry(SelectedAccount);
        _expectedJournalId = expectedJournalId;
        NotifyState();
        Task context = _loadTradeContext ? TradeContext.SetScopeAsync(SelectedTradingDate, _loadedAccount.Id) : Task.CompletedTask;
        Task history = syncHistoryAccount ? History?.SetScopeAsync(SelectedAccount.Id) ?? Task.CompletedTask : Task.CompletedTask;
        LoadTask = _active ? Task.WhenAll(LoadAsync(openDraft: openDraft), context, history) : context;
    }

    private DateOnly? SelectedTradingDate => SelectedDate is { } date ? DateOnly.FromDateTime(date) : null;

    // Invalidate the previous account's totals before publishing restored fields.
    private Task RestoreTradeScopeAsync(JournalAccountOption account) =>
        _loadTradeContext && EditorAccount.Id != account.Id
            ? TradeContext.SetScopeAsync(SelectedTradingDate, account.Id)
            : Task.CompletedTask;

    public async Task<bool> RefreshAsync()
    {
        if (!_active || IsBusy || !TryChangeScope()) return false;
        if (IsDayReviewExpanded) DayReview?.OnDataCommitted();
        await (LoadTask = Task.WhenAll(
            LoadAsync(!_isExplicitAdd && _targetCollision && _entry is null ? EditorAccount : _loadedAccount),
            History?.RefreshAsync() ?? Task.CompletedTask,
            IsDayReviewExpanded ? DayReview!.LoadTask : Task.CompletedTask));
        return true;
    }

    private async Task LoadAsync(JournalAccountOption? editorScope = null, bool openDraft = false)
    {
        CancelLoad();
        long generation = _generation;
        using var cancellation = new CancellationTokenSource();
        _loadCancellation = cancellation;
        DateOnly? date = SelectedDate is { } selected ? DateOnly.FromDateTime(selected) : null;
        JournalAccountOption account = editorScope ?? SelectedAccount;
        // Refresh can reload Account choices, but Calendar Add must never adopt an occupied card.
        bool newEntry = _isExplicitAdd;
        Task context = Task.CompletedTask;
        _isLoading = true;
        _errorMessage = _notice = null;
        NotifyState();
        try
        {
            // SQLite's async APIs can execute synchronously; do that work off the dispatcher.
            var loaded = await Task.Run(async () =>
            {
                IReadOnlyList<AccountListItem> accounts = await _accountReader.GetAllAsync(cancellation.Token);
                DailyJournalDetails? journal = date.HasValue && !newEntry
                    ? await _repository.GetAsync(date.Value, account.Id, cancellation.Token) : null;
                var slot = date.HasValue ? _recovery?.Open(date.Value, account.Id) : null;
                return (accounts, journal, slot);
            }, cancellation.Token);
            if (generation != _generation || cancellation.IsCancellationRequested || !_active) return;
            if (_expectedJournalId is { } expected && loaded.journal?.Entry.Id != expected)
            {
                _hasLoaded = false;
                _errorMessage = _loadTradeContext
                    ? "This Journal was moved or deleted. Refresh Journal history and select the current entry."
                    : "This Journal was moved or deleted. Close it and refresh the day Journals before selecting an entry again.";
                return;
            }
            context = RestoreTradeScopeAsync(account);
            PublishAccounts(loaded.accounts, account, loaded.journal, preserveFilter: editorScope is not null);
            PublishEntry(loaded.journal?.Entry, AccountOption(account.Id));
            SetRecoverySlot(loaded.slot);
            _hasLoaded = date.HasValue;
            _reloadRequired = false;
            if (!_loadedAccount.IsAvailable) _errorMessage = UnavailableAccountMessage;
            else if (openDraft && _entry is { IsDraft: true }) _isEditorOpen = true;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception)
        {
            if (generation != _generation || !_active) return;
            _errorMessage = "Journal could not be loaded. Your text has been kept, along with your review answers. Select Refresh to retry.";
        }
        finally
        {
            if (generation == _generation)
            {
                _loadCancellation = null;
                _isLoading = false;
                NotifyState();
            }
        }
        await context;
    }

    private void PublishAccounts(IReadOnlyList<AccountListItem> accounts, JournalAccountOption requested,
        DailyJournalDetails? journal, bool preserveFilter = false)
    {
        var options = accounts.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(a => a.Id)
            .Select(a => new JournalAccountOption(a.Id, a.Name + (a.IsActive ? "" : " (inactive)")))
            .Prepend(AllAccounts).ToList();
        JournalAccountOption? selected = options.FirstOrDefault(a => a.Id == requested.Id);
        if (selected is null || journal?.AccountState == DailyJournalAccountState.Unavailable)
        {
            string name = journal?.AccountName ?? requested.Name;
            selected = new(requested.Id, name.Replace(" (unavailable)", "", StringComparison.Ordinal) + " (unavailable)", false);
            options.RemoveAll(a => a.Id == requested.Id);
            options.Add(selected);
        }
        _updatingAccounts = true;
        try
        {
            if (!preserveFilter) _selectedAccount = selected;
            else
            {
                var filter = options.FirstOrDefault(a => a.Id == SelectedAccount.Id);
                if (filter is null) { filter = SelectedAccount with { IsAvailable = false }; options.Add(filter); }
                _selectedAccount = filter;
            }
            _accounts = options;
            History?.UpdateAccounts(options);
            OnPropertyChanged(nameof(Accounts));
            OnPropertyChanged(nameof(SelectedAccount));
        }
        finally { _updatingAccounts = false; }
    }

    private bool CanSave() => !IsSaving && CanEdit && !_reloadRequired && !HasDateInputError
        && Text.Length <= DailyJournalEntry.MaximumTextLength && ReviewLengthError is null;

    private bool CanReopen() => CanReadContent && IsCompleted && !IsEditorOpen && _loadedAccount.IsAvailable
        && !IsBusy && !_reloadRequired && !HasDateInputError;

    private bool HasMeaningfulContent => DailyJournalEntry.CanComplete(Text);
    public string? JournalTextValidation => _completionAttempted && !HasMeaningfulContent ? CompletionError : null;

    private string? ReviewLengthError
    {
        get
        {
            foreach (var answer in new[]
            {
                (WentWell, "What went well?"), (NeedsImprovement, "What needs improvement?"),
                (NextTradingDay, "What will I do differently next trading day?"),
            })
            {
                if (answer.Item1.Length > DailyReviewAnswers.MaximumAnswerLength)
                    return $"The answer to ‘{answer.Item2}’ cannot exceed 100,000 UTF-16 code units. Your answers have been kept; shorten it before saving.";
            }
            return null;
        }
    }

    private const string CompletionError = "Journal text is required. Include at least one letter or digit. Review answers are optional; your text has been kept.";

    private async Task CompleteReviewAsync()
    {
        if (!CanSave()) return;
        _completionAttempted = true;
        if (!HasMeaningfulContent) { NotifyState(); return; }
        await WriteAsync(isDraft: false);
    }

    private Task ReopenReviewAsync()
    {
        if (CanReopen())
        {
            // Editing is local until an explicit save. Preserve the
            // loaded Completed snapshot and token, including change-then-revert edits.
            _isEditorOpen = true;
            NotifyState();
        }
        return Task.CompletedTask;
    }

    private Task SaveAsync() => CompleteReviewAsync();

    private Task SaveDraftAndCloseAsync()
    {
        if (!CanSave()) return Task.CompletedTask;
        if (!IsDirty)
        {
            CloseEditor();
            return Task.CompletedTask;
        }
        return WriteAsync(isDraft: true);
    }

    private async Task WriteAsync(bool isDraft, bool automatic = false)
    {
        // All write actions share this guard so concurrent command types cannot overlap.
        if (IsSaving || !CanSave()) return;
        StopAutoSave();
        if (IsExisting && EditorAccount.Id != _loadedAccount.Id &&
            !_dialogs.Confirm(new ConfirmationDialogRequest("Move Journal?",
                $"Move the Journal for {SelectedTradingDate:yyyy-MM-dd} from " +
                $"“{_loadedAccount.JournalName}” to “{EditorAccount.JournalName}” and save it as {(isDraft ? "Draft" : "Completed")}?",
                "Move and save", "Keep editing"))) return;
        using var cancellation = new CancellationTokenSource();
        _saveCancellation = cancellation;
        _autoSaving = automatic;
        _isSaving = true;
        _completionAttempted = false;
        _targetCollision = false; // A later revision conflict must not be cleared by changing the target.
        _errorMessage = _notice = null;
        string text = Text;
        var review = new DailyReviewAnswers(WentWell, NeedsImprovement, NextTradingDay);
        DailyJournalEntry? entry = _entry;
        DateOnly date = DateOnly.FromDateTime(SelectedDate!.Value);
        Guid? accountId = EditorAccount.Id;
        bool committed = false;
        string? cleanupWarning = null;
        NotifyState();
        try
        {
            DailyJournalWriteResult result = await Task.Run(() => entry is null
                ? _repository.CreateAsync(new(date, accountId, text, isDraft, review), cancellation.Token)
                : _repository.UpdateAsync(new(entry.Id, entry.Revision, text, isDraft, review, ReopenCompleted: !entry.IsDraft,
                    TargetScope: new DailyJournalAccountScope(accountId)), cancellation.Token), cancellation.Token);
            // A repository can return a committed result after cancellation was requested.
            // Its authoritative result must still be accepted; cancellation cannot undo a commit.
            switch (result.Status)
            {
                case DailyJournalWriteStatus.Created:
                case DailyJournalWriteStatus.Updated:
                case DailyJournalWriteStatus.Unchanged:
                    if (result.Journal is null) throw new InvalidOperationException("A saved journal result is required.");
                    if (_isExplicitAdd)
                    {
                        // The form now belongs to this saved card, even if its scope is later reused.
                        _expectedJournalId = result.Journal.Entry.Id;
                        _isExplicitAdd = false;
                    }
                    cleanupWarning = ClearRecoveryAfterCommit();
                    if (accountId != _loadedAccount.Id && _recovery is not null)
                        SetRecoverySlot(await Task.Run(() => _recovery.Open(date, accountId)));
                    if (automatic) AcceptAutoSave(result.Journal.Entry);
                    else PublishEntry(result.Journal.Entry);
                    _isEditorOpen = automatic;
                    _reloadRequired = false;
                    _notice = automatic ? "Draft saved automatically." : result.Status == DailyJournalWriteStatus.Unchanged ? "No changes to save." : null;
                    committed = result.Status is DailyJournalWriteStatus.Created or DailyJournalWriteStatus.Updated;
                    break;
                case DailyJournalWriteStatus.AlreadyExists:
                    _reloadRequired = true;
                    _targetCollision = true;
                    _errorMessage = _isExplicitAdd
                        ? "A Journal was already created for this date and Account. Your fields are kept. Choose another Account or open the existing card to edit it."
                        : "A journal was created for this date and account elsewhere. Your text has been kept, along with your review answers. Refresh to read it before saving.";
                    break;
                case DailyJournalWriteStatus.AccountScopeOccupied:
                    _targetCollision = true;
                    _errorMessage = "A journal already exists for this date and target Account. Nothing was moved or merged. Your fields are kept; choose another Account or close this edit before opening the existing journal.";
                    break;
                case DailyJournalWriteStatus.Conflict:
                    _reloadRequired = true;
                    _errorMessage = "This journal was changed elsewhere. Your text has been kept, along with your review answers. Refresh the entry before saving.";
                    break;
                case DailyJournalWriteStatus.NotFound:
                    _reloadRequired = true;
                    _errorMessage = "This journal no longer exists. Your text has been kept, along with your review answers. Refresh before saving.";
                    break;
                case DailyJournalWriteStatus.AccountUnavailable:
                    _reloadRequired = true;
                    _errorMessage = UnavailableAccountMessage;
                    break;
                default:
                    throw new InvalidOperationException("Unknown journal save result.");
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            _errorMessage = "Save cancelled. Your text has been kept, along with your review answers.";
        }
        catch (Exception)
        {
            _errorMessage = "Journal could not be saved. Your text has been kept, along with your review answers. Try the action again.";
        }
        finally
        {
            _saveCancellation = null;
            _isSaving = _autoSaving = false;
            NotifyState();
            if (automatic && IsDirty && _errorMessage is null)
            {
                ScheduleRecovery(immediate: true);
                ScheduleAutoSave();
            }
        }
        if (!automatic && cleanupWarning is not null)
            _dialogs.ShowInformation(new("Journal saved", cleanupWarning));
        if (!automatic && !_isEditorOpen && !committed) EditorClosed?.Invoke(this, EventArgs.Empty);
        // Notify only after the authoritative result and editor state are published. A late
        // cancellation cannot retract a commit, and UI subscribers are not part of the transaction.
        if (committed)
        {
            JournalDataCommitted?.Invoke(this, EventArgs.Empty);
            if (History is not null) await History.RefreshAsync();
        }
    }

    private bool CanDelete() => CanReadContent && IsExisting && !IsBusy && !_reloadRequired && !HasDateInputError;

    private async Task DeleteAsync()
    {
        if (!CanDelete() || _entry is not { } entry) return;
        StopAutoSave();
        if (!_dialogs.Confirm(new ConfirmationDialogRequest("Delete Journal permanently?",
            $"Delete the journal for trading date {entry.TradingDate:yyyy-MM-dd}, Account scope: {_loadedAccount.JournalName}? " +
            "The entry will be permanently deleted and cannot be recovered. " +
            "Any unsaved text and answers in this editor will also be discarded. A new entry may then be created for this same date and scope.",
            "Delete Journal", "Keep Journal", isDestructive: true))) { ScheduleAutoSave(); return; }

        using var cancellation = new CancellationTokenSource();
        _saveCancellation = cancellation;
        _isSaving = _isDeleting = true;
        _targetCollision = false; // A delete conflict belongs to the source, regardless of the pending move.
        _completionAttempted = false;
        _errorMessage = _notice = null;
        bool committed = false;
        string? cleanupWarning = null;
        NotifyState();
        try
        {
            var result = await Task.Run(() => _repository.DeleteAsync(new(entry.Id, entry.Revision), cancellation.Token), cancellation.Token);
            switch (result.Status)
            {
                case DailyJournalWriteStatus.Deleted:
                    _expectedJournalId = null;
                    if (_offered is null || _offered.JournalId == entry.Id)
                        cleanupWarning = ClearRecoveryAfterCommit();
                    _ = RestoreTradeScopeAsync(_loadedAccount);
                    PublishEntry(null);
                    _isEditorOpen = false;
                    _notice = "Journal permanently deleted.";
                    History?.CloseReviewCommand.Execute(null);
                    committed = true;
                    break;
                case DailyJournalWriteStatus.Conflict:
                    _reloadRequired = true;
                    _errorMessage = "This journal has a newer version. Nothing was deleted. Your edits are kept; Refresh before deciding whether to delete it.";
                    break;
                case DailyJournalWriteStatus.NotFound:
                    _reloadRequired = true;
                    _errorMessage = "This journal no longer exists. Your edits are kept. Refresh to refresh this scope.";
                    break;
                default: throw new InvalidOperationException("Unexpected journal deletion result.");
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        { _errorMessage = "Deletion cancelled. Your journal text and answers have been kept."; }
        catch (Exception)
        { _errorMessage = "Journal could not be deleted. Your text and answers have been kept. Try again."; }
        finally
        {
            _saveCancellation = null;
            _isSaving = _isDeleting = false;
            NotifyState();
        }
        if (committed)
        {
            if (cleanupWarning is not null) _dialogs.ShowInformation(new("Journal deleted", cleanupWarning));
            JournalDataCommitted?.Invoke(this, EventArgs.Empty);
            if (History is not null) await History.RefreshAsync();
        }
    }

    private JournalAccountOption AccountOption(Guid? id) => Accounts.FirstOrDefault(a => a.Id == id)
        ?? new(id, "Account unavailable", false);

    private void PublishEntry(DailyJournalEntry? entry, JournalAccountOption? emptyScope = null)
    {
        _entry = entry;
        _editorAccount = _loadedAccount = entry is not null ? AccountOption(entry.TradingAccountId) : emptyScope ?? _loadedAccount;
        _targetCollision = false;
        // A fresh Completed snapshot requires a fresh explicit Reopen, including Reload
        // after a conflict. An earlier editor session cannot authorize editing this revision.
        if (entry is { IsDraft: false }) _isEditorOpen = false;
        _text = _savedText = entry?.Text ?? "";
        _savedReview = entry?.Review ?? DailyReviewAnswers.Empty;
        _wentWell = _savedReview.WentWell;
        _needsImprovement = _savedReview.NeedsImprovement;
        _nextTradingDay = _savedReview.NextTradingDay;
        _completionAttempted = false;
        NotifyContent();
    }

    private void NotifyContent()
    {
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(WentWell));
        OnPropertyChanged(nameof(NeedsImprovement));
        OnPropertyChanged(nameof(NextTradingDay));
        OnPropertyChanged(nameof(SavedText));
        OnPropertyChanged(nameof(SavedReview));
        OnPropertyChanged(nameof(SavedFields));
        OnPropertyChanged(nameof(EditorAccount));
    }

    private void CancelOperation()
    {
        if (IsSaving)
        {
            _saveCancellation?.Cancel();
        }
        else if (IsLoading)
        {
            CancelLoad();
            _notice = "Loading cancelled. Select Refresh to retry.";
        }
        NotifyState();
    }

    private void CancelLoad()
    {
        _generation++;
        _loadCancellation?.Cancel();
        _loadCancellation = null;
        _isLoading = false;
    }

    private const string UnavailableAccountMessage =
        "The selected account is no longer available. Your text, review answers, and account scope have been kept. Select Refresh to check again, or choose another scope.";

    private void NotifyState()
    {
        UpdateFocusScope();
        NotifyRecovery();
        NotifyWorkspace();
        SynchronizeDayReview();
        OnPropertyChanged(nameof(AutoSaveEnabled));
        OnPropertyChanged(nameof(AutoSaveLabel));
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(SaveLabel));
        OnPropertyChanged(nameof(DraftLabel));
        OnPropertyChanged(nameof(CloseLabel));
        OnPropertyChanged(nameof(IsEditorOpen));
        OnPropertyChanged(nameof(ShowCompactReview));
        OnPropertyChanged(nameof(ShowEmptyReview));
        OnPropertyChanged(nameof(ShowContinueReview));
        OnPropertyChanged(nameof(ShowReopenReview));
        OnPropertyChanged(nameof(EntryHeading));
        OnPropertyChanged(nameof(SelectedDateHeading));
        OnPropertyChanged(nameof(EntryStateLabel));
        OnPropertyChanged(nameof(IsExisting));
        OnPropertyChanged(nameof(IsDraft));
        OnPropertyChanged(nameof(IsCompleted));
        OnPropertyChanged(nameof(Revision));
        OnPropertyChanged(nameof(IsLoading));
        OnPropertyChanged(nameof(IsSaving));
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(CanChangeScope));
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(CanChooseEditorAccount));
        OnPropertyChanged(nameof(CanReadContent));
        OnPropertyChanged(nameof(IsReadOnly));
        OnPropertyChanged(nameof(CanComplete));
        OnPropertyChanged(nameof(CharacterCountText));
        OnPropertyChanged(nameof(ErrorMessage));
        OnPropertyChanged(nameof(JournalTextValidation));
        OnPropertyChanged(nameof(ScopeMessage));
        OnPropertyChanged(nameof(EmptyReviewText));
        OnPropertyChanged(nameof(StatusText));
        SaveCommand.NotifyCanExecuteChanged();
        SaveDraftAndCloseCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
        CompleteReviewCommand.NotifyCanExecuteChanged();
        ReopenReviewCommand.NotifyCanExecuteChanged();
        ReloadCommand.NotifyCanExecuteChanged();
        CancelOperationCommand.NotifyCanExecuteChanged();
        OpenEditorCommand.NotifyCanExecuteChanged();
        CloseEditorCommand.NotifyCanExecuteChanged();
    }
}
