using PersonalTradingJournal.Application.Accounts;

namespace PersonalTradingJournal.Desktop.ViewModels.Import;

public sealed partial class ImportViewModel
{
    private long _accountLoadVersion;
    private AccountReadCancellation? _accountLoadCancellation;
    private bool _disposed;
    private bool _accountsActive = true;
    private bool _accountSelectedFromFiles;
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
        LinkAccountCommand.Cancel();
        History.Close();
        CancelAccountLoad();
    }

    public Task RefreshAccountsAsync()
    {
        if (_disposed || !_accountsActive) return Task.CompletedTask;
        return AccountLoadTask = LoadAccountsAsync();
    }

    private async Task RefreshChangedAccountAsync(string? missingAccountCode = null)
    {
        long workflow = _workflowVersion;
        await RefreshAccountsAsync();
        if (workflow != _workflowVersion || !_accountsActive || !_accountsLoaded) return;
        if (missingAccountCode is not null)
        {
            // A different account, including one with the same external ID, needs a fresh choice.
            SelectedAccount = null;
            const string message = "The selected account no longer exists. Choose another account and rebuild the preview.";
            AccountErrorMessage = message;
            Diagnostics = [.. _analysisDiagnostics, new("Account", "Error", missingAccountCode, message, null)];
            Phase = ImportWorkflowPhase.Blocked;
        }
        else if (AccountErrorMessage is null)
            WorkflowErrorMessage = "Account details changed. Review the refreshed selection and rebuild preview.";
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
        NotifyBusyState();
        try
        {
            IReadOnlyList<AccountListItem> accounts = await _accountReader.GetAllAsync(cancellation.Token);
            if (_disposed || version != _accountLoadVersion || cancellation.Token.IsCancellationRequested) return;
            // Read the user's current selection after awaiting. Never restore an older selection.
            var selected = SelectedAccount;
            bool automatic = _accountSelectedFromFiles;
            var options = accounts.OrderByDescending(a => a.IsActive)
                .ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ThenBy(a => a.Id)
                .Select(a => new ImportAccountOption(a.Id, a.Name, a.AccountType, a.ProviderName,
                    a.ExternalAccountId, a.Currency, a.IsActive))
                .Select(a => a == selected ? selected! : a).ToArray();
            // Replacing ItemsSource can synchronously clear WPF SelectedItem.
            Accounts = options;
            var retained = selected is null ? null : options.SingleOrDefault(a => a.Id == selected.Id);
            if (!HasImportResult && (automatic || selected is null))
                SelectAccountFromFiles();
            else
                SelectedAccount = retained;
            if (!automatic && selected is not null && retained is null)
                AccountErrorMessage = "Account selection cleared: the selected Account no longer exists. Select an available Account.";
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
                NotifyBusyState();
            }
        }
    }

    private void ClearCompletedDestination()
    {
        // The normal selection setter would also clear the result we just published.
        _accountSelectedFromFiles = false;
        SetProperty(ref _selectedAccount, null, nameof(SelectedAccount));
    }

    private void SelectAccountFromFiles()
    {
        if (_accountSelectedFromFiles) SelectedAccount = null;
        if (_selectedCostSources is not { SharedAccountId: { } id, HasUsdCash: true }) return;

        // Count every exact match before checking eligibility, including inactive accounts.
        var matches = Accounts.Where(a => a.ExternalAccountId == id).Take(2).ToArray();
        if (matches.Length > 1)
        {
            SelectedAccount = null;
            return;
        }

        if (matches is [{ Currency: "USD" } match] && SelectedAccount != match)
        {
            SelectedAccount = match;
            _accountSelectedFromFiles = true;
        }
    }

    private string? IncompatibilityReason(ImportAccountOption account) =>
        SelectedSource?.Format == PersonalTradingJournal.Application.Imports.ImportCsvFormat.Topstep &&
        (!string.Equals(account.ProviderName?.Trim(), "Topstep", StringComparison.OrdinalIgnoreCase) ||
         !string.Equals(account.Currency, "USD", StringComparison.OrdinalIgnoreCase))
            ? "Account selection cleared: TopstepX requires a USD Account whose provider is Topstep. Select a compatible Account."
            : null;

    private void ReconcileSelectedAccount()
    {
        if (SelectedAccount is not { } selected) return;
        var current = Accounts.SingleOrDefault(a => a.Id == selected.Id);
        if (current is null)
        {
            SelectedAccount = null;
            AccountErrorMessage = "Account selection cleared: the selected Account no longer exists. Select an available Account.";
        }
        else if (IncompatibilityReason(current) is { } reason)
        {
            SelectedAccount = null;
            AccountErrorMessage = reason;
        }
        else SelectedAccount = current;
    }

    private void CancelAccountLoad()
    {
        ++_accountLoadVersion;
        var cancellation = _accountLoadCancellation;
        _accountLoadCancellation = null;
        if (cancellation is not null) _accountsLoaded = false;
        cancellation?.Cancel();
        _isLoadingAccounts = false;
        NotifyBusyState();
    }

    private void NotifyBusyState()
    {
        OnPropertyChanged(nameof(IsBusy));
        CancelOperationCommand.NotifyCanExecuteChanged();
        LinkAccountCommand.NotifyCanExecuteChanged();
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
