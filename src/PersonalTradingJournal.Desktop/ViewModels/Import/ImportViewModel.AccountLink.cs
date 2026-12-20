using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Imports.Tradovate;
using PersonalTradingJournal.Desktop.Dialogs;

namespace PersonalTradingJournal.Desktop.ViewModels.Import;

public sealed partial class ImportViewModel
{
    private readonly ITradovateAccountLinker? _accountLinker;
    private bool _isLinkingAccount;
    public IAsyncRelayCommand LinkAccountCommand { get; }
    public event EventHandler<EventArgs>? AccountLinked;

    public bool ShowAccountLink =>
        _accountLinker is not null && IsTradovate && _costSourceError is null &&
        _selectedCostSources is { SharedAccountId: not null, HasUsdCash: true } &&
        SelectedAccount is { Currency: "USD" } selected && string.IsNullOrWhiteSpace(selected.ExternalAccountId) &&
        Accounts.Contains(selected);

    private bool CanLinkAccount() => _accountsActive && CanSelectCosts() && ShowAccountLink;

    private void NotifyAccountCompatibility()
    {
        OnPropertyChanged(nameof(AccountCompatibility));
        OnPropertyChanged(nameof(ShowAccountLink));
        LinkAccountCommand.NotifyCanExecuteChanged();
    }

    private async Task LinkAccountAsync(CancellationToken token)
    {
        if (!CanLinkAccount()) return;
        var selected = SelectedAccount!;
        var sources = _selectedCostSources!;
        string id = sources.SharedAccountId!;
        long version = _previewVersion;
        bool StillCurrent() => !_disposed && _accountsActive && version == _previewVersion &&
            SelectedAccount == selected && _selectedCostSources == sources;

        var fields = new List<ConfirmationField>
        {
            new("Account", selected.DisplayText, true),
            new("External ID", id, true),
            new("Files", $"{_fillsFileName}{Environment.NewLine}{_cashFileName}"),
            new("Change", "Save this ID in Accounts now. Trades are imported separately.")
        };
        if (Accounts.Any(a => a.ExternalAccountId == id))
            fields.Add(new("Also linked to", Compatible(a => a.ExternalAccountId == id), true));

        _isLinkingAccount = true;
        NotifyBusyState();
        try
        {
            if (!_dialogService.Confirm(ConfirmationDialogRequest.FromFields(
                    "Link Tradovate account?", "Link account", fields)) || !StillCurrent() || token.IsCancellationRequested)
                return;

            var destination = new TradovateImportAccountSnapshot(selected.Id, selected.Name, selected.AccountType,
                selected.ProviderName, selected.ExternalAccountId, selected.Currency, selected.IsActive);
            bool linked = await _accountLinker!.TryLinkAsync(destination, sources, token);
            if (linked) NotifyCommitted(AccountLinked, EventArgs.Empty);
            if (!StillCurrent()) return;

            await RefreshAccountsAsync();
            if (!linked && _accountsActive && _selectedCostSources == sources && SelectedAccount?.Id == selected.Id)
                WorkflowErrorMessage = "Account details changed. Review the refreshed account before continuing.";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception)
        {
            if (StillCurrent())
                WorkflowErrorMessage = "Could not link the account. Check the External Account ID in Accounts and retry.";
        }
        finally
        {
            _isLinkingAccount = false;
            NotifyBusyState();
        }
    }
}
