using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Desktop.Navigation;
using PersonalTradingJournal.Domain.Notebook;
using PersonalTradingJournal.Desktop.ViewModels.Notebook;

namespace PersonalTradingJournal.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private void ConnectRelatedNotes()
    {
        if (_notebook is null) return;
        _tradesViewModel.RelatedNotes = _notebook.RelatedNotesFor(NotebookTargetKind.Trade,
            () => _tradesViewModel.HasTradeDetailDraft || _tradesViewModel.IsTradeFormVisible ||
                _tradesViewModel.IsCloseTradeVisible || _tradesViewModel.IsAddScreenshotVisible, OpenRelatedNoteAsync);
        _tradingSetupsViewModel.RelatedNotes = _notebook.RelatedNotesFor(NotebookTargetKind.TradingSetup,
            () => _tradingSetupsViewModel.PendingExample is not null ||
                _tradingSetupsViewModel.IsCreateFormVisible || _tradingSetupsViewModel.IsEditFormVisible, OpenRelatedNoteAsync);
    }

    private async Task OpenRelatedNoteAsync(NotebookLink target, Guid? noteId)
    {
        // A form can open during an asynchronous leave check, after the command was enabled.
        bool OwnsTarget() => !_disposed && (target.Kind == NotebookTargetKind.Trade
            ? CurrentDestination == NavigationDestination.Trades && _tradesViewModel.SelectedTradeDetail?.Id == target.TargetId
                && _tradesViewModel.RelatedNotes?.CanNavigate == true
            : CurrentDestination == NavigationDestination.Setups && _tradingSetupsViewModel.SelectedTradingSetup?.Id == target.TargetId
                && _tradingSetupsViewModel.RelatedNotes?.CanNavigate == true);
        if (_planNavigation || _notebook is null || !OwnsTarget()) return;
        _planNavigation = true;
        try
        {
            if (_tradingPlan is not null && !await _tradingPlan.PrepareLeaveAsync()) return;
            if (!OwnsTarget()) return;
            NavigateCore(NavigationDestination.Notebook, null, commitGuard: OwnsTarget);
            if (CurrentDestination != NavigationDestination.Notebook) return;
            _tradingPlan?.CompleteLeave();
            await _notebook.OpenRelatedAsync(target, noteId);
        }
        finally
        {
            _tradingPlan?.ClearLeaveConsent();
            _planNavigation = false;
        }
    }

    private NavigationDestination? _notebookTargetDestination;
    private Guid? _notebookTargetOrigin;
    public bool CanReturnToNotebook => _notebookTargetDestination == CurrentDestination && !_disposed &&
        _notebookTargetOrigin == _notebook?.SelectedNote?.Id;
    public IRelayCommand ReturnToNotebookCommand { get; }
    private void NotifyNotebookReturn()
    {
        if (_notebookTargetDestination != CurrentDestination) { _notebookTargetDestination = null; _notebookTargetOrigin = null; }
        OnPropertyChanged(nameof(CanReturnToNotebook)); ReturnToNotebookCommand.NotifyCanExecuteChanged();
    }
    private async Task<bool> OpenNotebookTargetAsync(NotebookWorkspaceViewModel.LinkedNavigationRequest request)
    {
        bool Owns() => !_disposed && CurrentDestination == NavigationDestination.Notebook && request.IsCurrent;
        if (_planNavigation || !Owns()) return false;
        var link = request.Link;
        _planNavigation = true;
        NavigationDestination? targetDestination = null;
        try
        {
            if (_tradingPlan is not null && !await _tradingPlan.PrepareLeaveAsync()) return false;
            if (!Owns() || !await _notebook!.PrepareLinkedLeaveAsync(request) || !Owns()) return false;
            var destination = link.Kind == NotebookTargetKind.Trade ? NavigationDestination.Trades : NavigationDestination.Setups;
            targetDestination = destination;
            // Continuations resume on the UI context. Validate the original owner and
            // commit synchronously; never recapture the loaded Note after a guard await.
            if (!Owns()) return false;
            NavigateCore(destination, null, commitGuard: Owns);
            if (CurrentDestination != destination) return false;
            // Notebook departure cancels its read lifetime. The destination owns its own detail read.
            bool opened;
            if (destination == NavigationDestination.Trades)
            {
                await _tradeNavigationLoad;
                if (_disposed || CurrentDestination != destination) return false;
                await _tradesViewModel.ShowTradeByIdAsync(link.TargetId);
                opened = _tradesViewModel.SelectedTradeDetail?.Id == link.TargetId;
            }
            else
            {
                opened = await _tradingSetupsViewModel.OpenDetailsByIdAsync(link.TargetId);
            }
            if (_disposed || CurrentDestination != destination) return false;
            if (!opened)
            {
                // Keep uncommitted discard consent/drafts until destination success is established.
                NavigateCore(NavigationDestination.Notebook, null);
                await _notebook!.LoadTask;
                _notebook.ReportLinkedNavigationFailure();
                return false;
            }
            _notebook.CompleteLeave(); _tradingPlan?.CompleteLeave();
            _notebookTargetOrigin = request.NoteId;
            _notebookTargetDestination = destination; NotifyNotebookReturn();
            return true;
        }
        catch (Exception)
        {
            if (!_disposed && targetDestination == CurrentDestination)
            {
                NavigateCore(NavigationDestination.Notebook, null);
                await _notebook!.LoadTask;
                _notebook.ReportLinkedNavigationFailure();
            }
            return false;
        }
        finally
        {
            _tradingPlan?.ClearLeaveConsent();
            // A stale continuation must not clear consent belonging to a new selection.
            _notebook?.ClearLinkedLeaveConsent(request);
            _planNavigation = false;
        }
    }
}
