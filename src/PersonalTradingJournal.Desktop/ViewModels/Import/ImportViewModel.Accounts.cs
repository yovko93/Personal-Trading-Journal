using PersonalTradingJournal.Application.Accounts;

namespace PersonalTradingJournal.Desktop.ViewModels.Import;

public sealed partial class ImportViewModel
{
    private long _accountLoadVersion;
    private AccountReadCancellation? _accountLoadCancellation;
    private bool _disposed;
    private bool _accountsActive = true;
    public Task AccountLoadTask { get; private set; } = Task.CompletedTask;

    public Task EnsureLoadedAsync() => _disposed || !_accountsActive ? Task.CompletedTask :
        _isLoadingAccounts ? AccountLoadTask : _accountsLoaded ? Task.CompletedTask : RefreshAccountsAsync();

    public Task ActivateAsync()
    {
        if (_disposed) return Task.CompletedTask;
        _accountsActive = true;
        ResetTransientState(preserveSelectedAccount: true);
        return RefreshAccountsAsync();
    }

    public void Deactivate()
    {
        _accountsActive = false;
        CancelAccountLoad();
    }

    public Task RefreshAccountsAsync()
    {
        if (_disposed || !_accountsActive) return Task.CompletedTask;
        return AccountLoadTask = LoadAccountsAsync();
    }

    private async Task LoadAccountsAsync()
    {
        long version = ++_accountLoadVersion;
        _accountLoadCancellation?.Cancel();
        using var cancellation = new AccountReadCancellation();
        _accountLoadCancellation = cancellation;
        _accountsLoaded = false;
        _isLoadingAccounts = true;
        _previewVersion++;
        BuildPreviewCommand.Cancel();
        InvalidatePreview();
        AccountErrorMessage = null;
        NotifyAccountLoading();
        try
        {
            IReadOnlyList<AccountListItem> accounts = await _accountReader.GetAllAsync(cancellation.Token);
            if (_disposed || version != _accountLoadVersion || cancellation.Token.IsCancellationRequested) return;
            // Read the user's current selection after awaiting. Never restore an older selection.
            var selected = SelectedAccount;
            var options = accounts.OrderByDescending(a => a.IsActive)
                .ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ThenBy(a => a.Id)
                .Select(a => new ImportAccountOption(a.Id, a.Name, a.AccountType, a.ProviderName,
                    a.ExternalAccountId, a.Currency, a.IsActive))
                .Select(a => a == selected ? selected! : a).ToArray();
            // ItemsSource replacement can synchronously clear WPF SelectedItem. Restore only
            // the explicitly chosen ID, and only if it is in the refreshed list (inactive is valid).
            Accounts = options;
            SelectedAccount = selected is null ? null : options.SingleOrDefault(a => a.Id == selected.Id);
            _accountsLoaded = true;
        }
        catch (OperationCanceledException) when (cancellation.Token.IsCancellationRequested) { }
        catch
        {
            if (_disposed || version != _accountLoadVersion || cancellation.Token.IsCancellationRequested) return;
            Accounts = [];
            SelectedAccount = null;
            AccountErrorMessage = "Trading accounts could not be loaded. Try opening Import again.";
        }
        finally
        {
            if (version == _accountLoadVersion)
            {
                _accountLoadCancellation = null;
                _isLoadingAccounts = false;
                NotifyAccountLoading();
            }
        }
    }

    private void CancelAccountLoad()
    {
        ++_accountLoadVersion;
        var cancellation = _accountLoadCancellation;
        _accountLoadCancellation = null;
        if (cancellation is not null) _accountsLoaded = false;
        cancellation?.Cancel();
        _isLoadingAccounts = false;
        NotifyAccountLoading();
    }

    private void NotifyAccountLoading()
    {
        OnPropertyChanged(nameof(IsBusy));
        SelectCsvCommand.NotifyCanExecuteChanged();
        BuildPreviewCommand.NotifyCanExecuteChanged();
        ConfirmImportCommand.NotifyCanExecuteChanged();
        SelectFillsCommand.NotifyCanExecuteChanged();
        SelectCashHistoryCommand.NotifyCanExecuteChanged();
        ClearCostSourcesCommand.NotifyCanExecuteChanged();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Deactivate();
        ResetTransientState();
    }

    // Same ownership pattern as Calendar reads: completion owns disposal; cancellation
    // leases protect Cancel against completion, including synchronous cancellation callbacks.
    private sealed class AccountReadCancellation : IDisposable
    {
        private readonly object _gate = new();
        private readonly CancellationTokenSource _source = new();
        private int _cancelers;
        private bool _completed;
        internal AccountReadCancellation() => Token = _source.Token;
        internal CancellationToken Token { get; }
        internal void Cancel()
        {
            lock (_gate) { if (_completed) return; _cancelers++; }
            try { _source.Cancel(); }
            finally { lock (_gate) { if (--_cancelers == 0 && _completed) _source.Dispose(); } }
        }
        public void Dispose()
        {
            lock (_gate)
            {
                if (_completed) return;
                _completed = true;
                if (_cancelers == 0) _source.Dispose();
            }
        }
    }
}
