using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Journals;
using PersonalTradingJournal.Desktop.Dialogs;

namespace PersonalTradingJournal.Desktop.ViewModels.Journals;

public sealed partial class JournalViewModel
{
    private readonly JournalRecoveryStore? _recovery;
    private JournalRecoveryStore.Slot? _slot;
    private RecoveryCopy? _offered;
    private CancellationTokenSource? _pendingRecovery;
    private bool _restoringFields, _captureRequested, _retryDiscard;
    private string? _recoveryError;

    public IAsyncRelayCommand RestoreFieldsCommand { get; }
    public IRelayCommand DiscardCopyCommand { get; }
    public IAsyncRelayCommand RetryRecoveryCommand { get; }
    public IAsyncRelayCommand RemoveUnreadableCopyCommand { get; }
    public Task RecoveryTask { get; private set; } = Task.CompletedTask;
    public bool HasRecoveryCopy => _offered is not null && CanReadContent;
    public bool RecoveryEnabled => _slot is { Unreadable: false };
    public bool CanRetryRecovery => CanReadContent && _slot is { Unreadable: true };
    public bool CanRemoveUnreadableCopy => CanRetryRecovery && _slot!.CanRemoveUnreadable;
    public string RecoveryHint => EditorAccount.Id == _loadedAccount.Id
        ? "A temporary recovery copy stays on this PC until you save or discard changes, even with auto-save off."
        : $"Until you save the Account change, look for the recovery copy under “{_loadedAccount.JournalName}” on {SelectedTradingDate:dd MMM yyyy}.";
    public string? RecoveryError
    {
        get => _recoveryError;
        private set
        {
            if (!SetProperty(ref _recoveryError, value)) return;
            OnPropertyChanged(nameof(CanCopyFields));
            CopyFieldsCommand.NotifyCanExecuteChanged();
        }
    }
    public string? RecoveryPreview => _offered is not { } copy ? null :
        $"Journal text\n{copy.Text}\n\nWhat went well?\n{copy.WentWell}\n\nWhat needs improvement?\n{copy.NeedsImprovement}" +
        $"\n\nWhat will I do differently next trading day?\n{copy.NextTradingDay}";

    private bool MatchesLoadedEntry(RecoveryCopy copy) =>
        copy.JournalId == JournalId && copy.BaseRevision == Revision && _loadedAccount.IsAvailable &&
        AccountOption(copy.TargetAccount).IsAvailable;

    public string? RecoveryMessage => _offered is not { } copy ? null :
        !MatchesLoadedEntry(copy) ? "The Journal or Account has changed. You can copy the unsaved fields below before discarding them." :
        IsCompleted && !IsEditorOpen ? "Unsaved changes found. Choose Reopen review before restoring them." :
        $"Unsaved fields found for {SelectedTradingDate:dd MMM yyyy} · {AccountOption(copy.TargetAccount).JournalName}. " +
        "Restore them in the editor or discard the temporary copy. Your saved Journal stays unchanged.";

    private void SetRecoverySlot(JournalRecoveryStore.Slot? slot)
    {
        StopRecovery();
        _retryDiscard = false;
        _slot = slot;
        _offered = slot?.Current;
        RecoveryError = slot switch
        {
            { CanRemoveUnreadable: true } => "The recovery copy cannot be decoded. Retry under the original Windows user or remove the unreadable copy. Save changes manually in the meantime.",
            { Unreadable: true } => "Cannot access the recovery copy. Check folder access or close any program using the file, then retry. Save changes manually in the meantime.",
            _ => null
        };
        if (_isExplicitAdd && _offered?.JournalId is not null)
        {
            // A blank Calendar Add form never adopts or discards the saved card's work.
            _slot = null;
            _offered = null;
            RecoveryError = "Open the saved Journal card to recover its unsaved fields. Recovery is paused on this blank form.";
        }
        OnPropertyChanged(nameof(RecoveryPreview));
        OnPropertyChanged(nameof(RecoveryEnabled));
    }

    private void NotifyRecovery()
    {
        OnPropertyChanged(nameof(HasRecoveryCopy));
        OnPropertyChanged(nameof(RecoveryMessage));
        OnPropertyChanged(nameof(RecoveryHint));
        OnPropertyChanged(nameof(CanRetryRecovery));
        OnPropertyChanged(nameof(CanRemoveUnreadableCopy));
        RestoreFieldsCommand.NotifyCanExecuteChanged();
        DiscardCopyCommand.NotifyCanExecuteChanged();
        RetryRecoveryCommand.NotifyCanExecuteChanged();
        RemoveUnreadableCopyCommand.NotifyCanExecuteChanged();
    }

    private void StopRecovery()
    {
        _pendingRecovery?.Cancel();
        _pendingRecovery = null;
        _captureRequested = false;
    }

    private string? ClearRecoveryAfterCommit()
    {
        // A file that was inaccessible at open belongs to an unknown session. Leave it alone
        // and warn before Calendar can release the editor, including for a collapsed card.
        if (_slot is not { Unreadable: true } && TryClearRecovery()) return null;
        return $"The temporary recovery copy for {SelectedTradingDate:dd MMM yyyy} · {_loadedAccount.JournalName} could not be removed. " +
            "It may appear again. Check file access and review the copy before discarding it.";
    }

    private bool TryClearRecovery()
    {
        StopRecovery();
        if (_slot is null || _slot.Unreadable) return true;
        if (!_slot.TryReplace(null, allowSuperseded: _offered is null))
        {
            _retryDiscard = IsEditorOpen && !IsDirty && _offered is null;
            RecoveryError = "The temporary copy could not be removed. Check file access and try again, or refresh to check for another editor.";
            return false;
        }
        _retryDiscard = false;
        _offered = null;
        OnPropertyChanged(nameof(RecoveryPreview));
        RecoveryError = null;
        return true;
    }

    private void ScheduleRecovery(bool immediate = false)
    {
        if (_slot is not { Unreadable: false } slot || _offered is not null) return;
        if (!IsDirty) { TryClearRecovery(); return; }
        _captureRequested = true;
        if (_pendingRecovery is null) RecoveryTask = CaptureAsync(slot, immediate);
    }

    // Sample the latest fields even during continuous typing. A slow disk never queues every keystroke.
    private async Task CaptureAsync(JournalRecoveryStore.Slot slot, bool immediate)
    {
        using var pending = new CancellationTokenSource();
        _pendingRecovery = pending;
        var token = pending.Token;
        try
        {
            while (_captureRequested && !token.IsCancellationRequested)
            {
                if (!immediate) await Task.Delay(TimeSpan.FromMilliseconds(500), _clock, token);
                immediate = false;
                if (token.IsCancellationRequested) return;
                _captureRequested = false;
                var copy = new RecoveryCopy(Guid.NewGuid(), JournalId, Revision, EditorAccount.Id,
                    Text, WentWell, NeedsImprovement, NextTradingDay);
                bool ok = await Task.Run(() => slot.TryReplace(copy, token), token);
                if (!token.IsCancellationRequested)
                    RecoveryError = ok ? null : "Cannot update the local recovery copy. Save your changes manually.";
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally { if (ReferenceEquals(_pendingRecovery, pending)) _pendingRecovery = null; }
    }

    private void DiscardCopy()
    {
        if (!HasRecoveryCopy || IsBusy || !_dialogs.Confirm(new ConfirmationDialogRequest(
            "Discard recovery copy?", "Permanently remove these unsaved fields? Your saved Journal stays unchanged.",
            "Discard copy", "Keep copy", isDestructive: true))) return;
        TryClearRecovery();
        NotifyState();
    }

    private async Task CheckRecoveryAsync(bool remove)
    {
        if (!CanRetryRecovery || IsBusy || _slot is not { } slot || _recovery is null ||
            SelectedTradingDate is not { } date || (remove && !CanRemoveUnreadableCopy)) return;
        bool resumeAutoSave = _pendingAutoSave is not null;
        StopAutoSave();
        var source = _loadedAccount.Id;
        _restoringFields = true;
        NotifyState();
        try
        {
            if (remove && _isExplicitAdd)
            {
                // A blank form cannot identify the owner of unreadable fields on an occupied day.
                try
                {
                    if (await Task.Run(() => _repository.GetAsync(date, source)) is not null)
                    {
                        RecoveryError = "Open the saved Journal card to check its recovery copy. Nothing was removed.";
                        return;
                    }
                }
                catch (Exception)
                {
                    RecoveryError = "Could not check the saved Journal. Nothing was removed. Try again.";
                    return;
                }
            }
            if (remove && !_dialogs.Confirm(new("Remove unreadable recovery copy?",
                $"Permanently remove the unsaved copy for {date:dd MMM yyyy} · {_loadedAccount.JournalName}? " +
                "You cannot undo this. The saved Journal and current editor fields stay unchanged.",
                "Remove copy", "Keep copy", isDestructive: true))) return;
            var (removed, latest) = await Task.Run(() =>
                (!remove || slot.TryRemoveUnreadable(), _recovery.Open(date, source)));
            if (IsDirty && latest.Current is not null)
            {
                // Never offer a second draft over the form or let its next capture overwrite that draft.
                RecoveryError = "A readable copy was found. Save or discard your current changes, then retry to preview it.";
                return;
            }
            SetRecoverySlot(latest);
            if (!removed && latest.Unreadable)
                RecoveryError = "The copy changed or could not be removed. " + RecoveryError;
            if (IsDirty) ScheduleRecovery(immediate: true);
        }
        finally
        {
            _restoringFields = false;
            NotifyState();
            if (resumeAutoSave) ScheduleAutoSave();
        }
    }

    private bool CanRestoreFields() => HasRecoveryCopy && !IsBusy && !IsDirty && !HasDateInputError && !_reloadRequired &&
        (!IsCompleted || IsEditorOpen) && MatchesLoadedEntry(_offered!);

    private async Task RestoreFieldsAsync()
    {
        if (!CanRestoreFields() || _offered is not { } copy || SelectedTradingDate is not { } date || _recovery is null) return;
        var source = _loadedAccount.Id;
        var target = AccountOption(copy.TargetAccount);
        _restoringFields = true;
        NotifyState();
        try
        {
            // Recheck both the file and SQLite after the user has had time to inspect the preview.
            bool current = await Task.Run(async () =>
            {
                if (_recovery.Open(date, source).Current?.Stamp != copy.Stamp) return false;
                if (target.Id is { } accountId && !(await _accountReader.GetAllAsync()).Any(a => a.Id == accountId)) return false;
                var journal = await _repository.GetAsync(date, copy.JournalId is null ? target.Id : source);
                if (copy.JournalId is null) return journal is null;
                return journal is { AccountState: not DailyJournalAccountState.Unavailable } &&
                    journal.Entry.Id == copy.JournalId && journal.Entry.Revision == copy.BaseRevision &&
                    journal.Entry.TradingDate == date && journal.Entry.TradingAccountId == source &&
                    (source == target.Id || await _repository.GetAsync(date, target.Id) is null);
            });
            if (!current)
            {
                RecoveryError = "The Journal, destination or recovery copy changed. Refresh before restoring. No fields were changed.";
                return;
            }
            _isEditorOpen = true;
            _offered = null;
            _editorAccount = target;
            _text = copy.Text;
            _wentWell = copy.WentWell;
            _needsImprovement = copy.NeedsImprovement;
            _nextTradingDay = copy.NextTradingDay;
            RecoveryError = null;
            NotifyContent();
            OnPropertyChanged(nameof(RecoveryPreview));
            if (!IsDirty) TryClearRecovery();
            if (_loadTradeContext) _ = TradeContext.SetScopeAsync(date, target.Id);
            // Restoring is local. The next edit can restart normal draft auto-save.
        }
        catch (Exception)
        {
            RecoveryError = "Could not verify the recovery copy. Your saved Journal is unchanged. Try again.";
        }
        finally
        {
            _restoringFields = false;
            NotifyState();
        }
    }
}
