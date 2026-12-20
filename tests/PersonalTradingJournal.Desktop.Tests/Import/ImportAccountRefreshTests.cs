using System.IO;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.Imports.Tradovate;
using PersonalTradingJournal.Application.Instruments;
using PersonalTradingJournal.Desktop.Imports;
using PersonalTradingJournal.Desktop.Navigation;
using PersonalTradingJournal.Desktop.Tests.Navigation;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.Accounts;
using PersonalTradingJournal.Desktop.ViewModels.Import;
using PersonalTradingJournal.Domain.Accounts;
using PersonalTradingJournal.Infrastructure.Imports.Tradovate;
using PersonalTradingJournal.Infrastructure.Persistence;
using PersonalTradingJournal.Infrastructure.Persistence.Initialization;
using PersonalTradingJournal.Infrastructure.Storage;

namespace PersonalTradingJournal.Desktop.Tests.Import;

public sealed class ImportAccountRefreshTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateAccountThenReturnToImportInSameShellRefreshesPickerAndBuildsExplicitPreview(bool importOpenedBeforeCreation)
    {
        string root = Path.Combine(Path.GetTempPath(), $"ImportAccountRefresh-{Guid.NewGuid():N}");
        var paths = new LocalApplicationPaths(root); paths.EnsureDirectoriesExist();
        var services = new ServiceCollection(); services.AddPersistence(paths);
        var provider = services.BuildServiceProvider();
        try
        {
            await provider.GetRequiredService<JournalDatabaseInitializer>().InitializeAsync();
            var reader = provider.GetRequiredService<ITradingAccountReader>();
            var store = provider.GetRequiredService<ITradingAccountStore>();
            var accounts = new AccountsViewModel(reader, new(store, TimeProvider.System), new(store, TimeProvider.System),
                new(reader), new(store, TimeProvider.System), new(store, provider.GetRequiredService<ITradingAccountDeletionStore>()), new FakeDialogService());
            var vm = CreateImport(reader, provider.GetRequiredService<IInstrumentReader>());
            using var shell = MainWindowViewModelTests.CreateImportShell(vm, accounts);
            if (importOpenedBeforeCreation)
            {
                await vm.EnsureLoadedAsync();
                shell.NavigateCommand.Execute(NavigationDestination.Import);
                await vm.EnsureLoadedAsync();
                Assert.Empty(vm.Accounts);
            }
            await accounts.EnsureLoadedAsync();
            shell.NavigateCommand.Execute(NavigationDestination.Accounts);
            accounts.ShowCreateFormCommand.Execute(null);
            accounts.AccountName = "New synthetic Account";
            accounts.ProviderName = "Tradovate"; accounts.ExternalAccountId = "SIM-NEW";
            accounts.Currency = "USD"; accounts.StartingBalanceText = "100";
            await accounts.CreateAccountCommand.ExecuteAsync(null);
            Assert.Null(accounts.CreateErrorMessage);
            Guid created = Assert.Single(await reader.GetAllAsync()).Id;
            shell.NavigateCommand.Execute(NavigationDestination.Import);
            await vm.EnsureLoadedAsync();
            Assert.Same(vm, shell.CurrentContentViewModel);
            Assert.Equal(created, Assert.Single(vm.Accounts).Id);
            Assert.Null(vm.SelectedAccount);
            vm.SelectedSource = vm.Sources.Single(s => s.Name == "Tradovate");
            await vm.SelectCsvCommand.ExecuteAsync(null);
            Assert.False(vm.BuildPreviewCommand.CanExecute(null));
            vm.SelectedAccount = Assert.Single(vm.Accounts);
            await vm.BuildPreviewCommand.ExecuteAsync(null);
            Assert.Equal(ImportWorkflowPhase.PreviewReady, vm.Phase);
            Assert.Equal("New synthetic Account", vm.PreviewSummary!.AccountName);
            Assert.Single(vm.Trades);
            vm.SelectedAccount = null;
            Assert.False(vm.HasPreview); Assert.False(vm.ConfirmImportCommand.CanExecute(null));
            await using var db = await provider.GetRequiredService<IDbContextFactory<JournalDbContext>>().CreateDbContextAsync();
            Assert.Empty(await db.Trades.ToArrayAsync());
        }
        finally
        {
            await provider.DisposeAsync();
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = paths.DatabasePath, ForeignKeys = true }.ToString());
            SqliteConnection.ClearPool(connection);
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SupersededReadCannotReplaceNewListOrPublishOldError(bool oldFails)
    {
        var reader = new ControlledReader();
        var old = reader.Enqueue(); var newest = reader.Enqueue();
        using var vm = CreateImport(reader);
        Task first = vm.ActivateAsync();
        Assert.Same(first, vm.EnsureLoadedAsync());
        vm.Deactivate();
        Assert.True(old.Token.IsCancellationRequested);
        Task second = vm.ActivateAsync();
        var account = Account("New");
        newest.Complete([account]); await second;
        vm.SelectedAccount = Assert.Single(vm.Accounts);
        if (oldFails) old.Fail(); else old.Complete([Account("Stale")]);
        await first;
        Assert.Equal(account.Id, Assert.Single(vm.Accounts).Id);
        Assert.Equal(account.Id, vm.SelectedAccount!.Id);
        Assert.Null(vm.AccountErrorMessage); Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task OlderCompletionCannotClearNewerBusyStateAndCancellationCanRestart()
    {
        var reader = new ControlledReader(); var old = reader.Enqueue(); var next = reader.Enqueue();
        using var vm = CreateImport(reader);
        Task first = vm.RefreshAccountsAsync(); Task second = vm.RefreshAccountsAsync();
        Assert.True(old.Token.IsCancellationRequested);
        old.Complete([Account("Old")]); await first;
        Assert.True(vm.IsBusy); Assert.Empty(vm.Accounts);
        vm.CancelOperationCommand.Execute(null);
        Assert.True(next.Token.IsCancellationRequested); Assert.False(vm.IsBusy);
        next.Complete([Account("Cancelled")]); await second;
        Assert.Empty(vm.Accounts);
        var last = reader.Enqueue(); Task third = vm.EnsureLoadedAsync();
        last.Complete([Account("Current")]); await third;
        Assert.Equal("Current", Assert.Single(vm.Accounts).Name);
    }

    [Fact]
    public async Task SelectingPerformanceRetriesCancelledAccountLoadWithoutLeavingImport()
    {
        var reader = new ControlledReader();
        using var vm = CreateImport(reader);
        var loading = reader.Enqueue();
        var initial = vm.ActivateAsync();
        vm.CancelOperationCommand.Execute(null);
        loading.Complete([Account("Cancelled")]);
        await initial;
        Assert.Empty(vm.Accounts);

        var current = Account("Current");
        reader.Detail = Details(current);
        reader.Enqueue().Complete([current]);
        vm.SelectedSource = vm.Sources.Single(s => s.Name == "Tradovate");
        await vm.SelectCsvCommand.ExecuteAsync(null);
        vm.SelectedAccount = Assert.Single(vm.Accounts);
        Assert.Equal(current.Id, vm.SelectedAccount.Id);
        await vm.BuildPreviewCommand.ExecuteAsync(null);
        Assert.True(vm.ConfirmImportCommand.CanExecute(null));
    }

    [Fact]
    public async Task DisposeCancelsReadAndIgnoresLateCompletionWithoutNewLoads()
    {
        var reader = new ControlledReader(); var call = reader.Enqueue();
        var vm = CreateImport(reader); Task load = vm.ActivateAsync();
        vm.Dispose(); vm.Dispose();
        Assert.True(call.Token.IsCancellationRequested);
        call.Complete([Account("Late")]); await load;
        await vm.ActivateAsync(); await vm.EnsureLoadedAsync();
        Assert.Empty(vm.Accounts); Assert.Null(vm.SelectedAccount); Assert.False(vm.IsBusy);
        Assert.Equal(1, reader.Calls); Assert.False(vm.SelectCsvCommand.CanExecute(null));
    }

    [Fact]
    public async Task RefreshPreservesCurrentExplicitSelectionAndLabelsInactiveAccounts()
    {
        var reader = new ControlledReader(); var initial = reader.Enqueue();
        using var vm = CreateImport(reader); Task load = vm.EnsureLoadedAsync();
        var first = Account("First"); var second = Account("Second");
        initial.Complete([first, second]); await load;
        Assert.Null(vm.SelectedAccount);
        vm.SelectedAccount = vm.Accounts.Single(a => a.Id == first.Id);
        var refresh = reader.Enqueue(); load = vm.RefreshAccountsAsync();
        // Selection changes during the read belong to the user, not the request snapshot.
        vm.SelectedAccount = vm.Accounts.Single(a => a.Id == second.Id);
        refresh.Complete([first, second with { IsActive = false }]); await load;
        Assert.Equal(second.Id, vm.SelectedAccount!.Id);
        Assert.False(vm.SelectedAccount.IsActive); Assert.Contains("Inactive", vm.SelectedAccount.DisplayText);
        var same = vm.SelectedAccount;
        var unchanged = reader.Enqueue(); load = vm.RefreshAccountsAsync();
        unchanged.Complete([first, second with { IsActive = false }]); await load;
        Assert.Same(same, vm.SelectedAccount);
        vm.Deactivate();
        await vm.EnsureLoadedAsync(); await vm.RefreshAccountsAsync();
        Assert.Equal(3, reader.Calls); // Late callers cannot start hidden workspace reads.
        var returned = reader.Enqueue(); load = vm.ActivateAsync();
        returned.Complete([first, second]); await load;
        Assert.Equal(second.Id, vm.SelectedAccount!.Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MissingAccountOrReadFailureClearsSelectionAndPreview(bool failure)
    {
        var reader = new ControlledReader(); var initial = reader.Enqueue();
        using var vm = CreateImport(reader); Task load = vm.EnsureLoadedAsync();
        var account = Account("Selected"); reader.Detail = Details(account);
        initial.Complete([account]); await load;
        vm.SelectedSource = vm.Sources.Single(s => s.Name == "Tradovate");
        await vm.SelectCsvCommand.ExecuteAsync(null); vm.SelectedAccount = Assert.Single(vm.Accounts);
        await vm.BuildPreviewCommand.ExecuteAsync(null); Assert.True(vm.HasPreview);
        var refresh = reader.Enqueue(); load = vm.RefreshAccountsAsync();
        Assert.False(vm.HasPreview); Assert.False(vm.ConfirmImportCommand.CanExecute(null));
        if (failure) refresh.Fail(); else refresh.Complete([]);
        await load;
        Assert.Null(vm.SelectedAccount); Assert.Empty(vm.Accounts);
        Assert.False(vm.HasPreview); Assert.False(vm.BuildPreviewCommand.CanExecute(null));
        Assert.NotNull(vm.AccountErrorMessage);
        if (!failure) Assert.Contains("no longer exists", vm.AccountErrorMessage);
        var retry = reader.Enqueue(); load = vm.RefreshAccountsAsync(); retry.Complete([account]); await load;
        Assert.Null(vm.SelectedAccount); Assert.Null(vm.AccountErrorMessage);
    }

    [Theory]
    [InlineData("Tradovate", true)]
    [InlineData("Tradovate", false)]
    [InlineData("TopstepX", true)]
    [InlineData("TopstepX", false)]
    public async Task EitherInputOrderRetainsCompatibleAccountThroughSourceReselectionAndReload(string source, bool accountFirst)
    {
        var reader = new ControlledReader(); var call = reader.Enqueue();
        using var vm = CreateImport(reader); Task load = vm.EnsureLoadedAsync();
        var account = Account("Compatible") with { ProviderName = source == "TopstepX" ? " topstep " : "Tradovate" };
        call.Complete([account]); await load;
        if (accountFirst) vm.SelectedAccount = Assert.Single(vm.Accounts);
        vm.SelectedSource = vm.Sources.Single(s => s.Name == source);
        if (!accountFirst) vm.SelectedAccount = Assert.Single(vm.Accounts);
        Assert.Equal(account.Id, vm.SelectedAccount?.Id);
        vm.SelectedSource = vm.Sources.Single(s => s.Name == source);
        Assert.Equal(account.Id, vm.SelectedAccount?.Id);
        var refresh = reader.Enqueue(); load = vm.RefreshAccountsAsync();
        refresh.Complete([account with { Name = "Updated label" }]); await load;
        Assert.Equal(account.Id, vm.SelectedAccount?.Id);
    }

    [Theory]
    [InlineData("Tradovate", "USD")]
    [InlineData("Topstep", "EUR")]
    public async Task IncompatibleAccountClearsWithReasonAndCannotBeSelectedAgain(string provider, string currency)
    {
        var reader = new ControlledReader(); var call = reader.Enqueue();
        using var vm = CreateImport(reader); Task load = vm.EnsureLoadedAsync();
        call.Complete([Account("Wrong") with { ProviderName = provider, Currency = currency }]); await load;
        var option = Assert.Single(vm.Accounts); vm.SelectedAccount = option;
        vm.SelectedSource = vm.Sources.Single(s => s.Name == "TopstepX");
        Assert.Null(vm.SelectedAccount); Assert.Contains("TopstepX requires", vm.AccountErrorMessage);
        vm.SelectedAccount = option;
        Assert.Null(vm.SelectedAccount); Assert.False(vm.BuildPreviewCommand.CanExecute(null));
        Assert.False(vm.ConfirmImportCommand.CanExecute(null));
    }

    [Fact]
    public async Task RapidSourceChangesUseCurrentCompatibilityAndNeverResurrectClearedSelection()
    {
        var reader = new ControlledReader(); var call = reader.Enqueue();
        using var vm = CreateImport(reader); Task load = vm.EnsureLoadedAsync();
        var account = Account("Tradovate"); call.Complete([account]); await load;
        vm.SelectedAccount = Assert.Single(vm.Accounts);
        var old = reader.Enqueue(); Task first = vm.RefreshAccountsAsync();
        vm.SelectedSource = vm.Sources.Single(s => s.Name == "TopstepX");
        Assert.Null(vm.SelectedAccount);
        vm.SelectedSource = vm.Sources.Single(s => s.Name == "Tradovate");
        var current = reader.Enqueue(); Task second = vm.RefreshAccountsAsync();
        current.Complete([account]); await second;
        vm.SelectedAccount = Assert.Single(vm.Accounts);
        old.Complete([account with { ProviderName = "Topstep", Currency = "EUR" }]); await first;
        Assert.Equal("Tradovate", vm.SelectedAccount!.ProviderName);
        var changed = reader.Enqueue(); load = vm.RefreshAccountsAsync();
        vm.SelectedSource = vm.Sources.Single(s => s.Name == "TopstepX");
        changed.Complete([account with { ProviderName = "Topstep", Currency = "USD" }]); await load;
        Assert.Null(vm.SelectedAccount); // A later compatible list must not infer the user's selection.
    }

    [Fact]
    public async Task AccountBeforeSourceBuildsPreviewWithoutReselectionAndSourceSwitchClearsFilesAndConfirmation()
    {
        var reader = new ControlledReader(); var call = reader.Enqueue();
        using var vm = CreateImport(reader); Task load = vm.EnsureLoadedAsync();
        var account = Account("Synthetic"); reader.Detail = Details(account);
        call.Complete([account]); await load;
        vm.SelectedAccount = Assert.Single(vm.Accounts);
        vm.SelectedSource = vm.Sources.Single(s => s.Name == "Tradovate");
        await vm.SelectCsvCommand.ExecuteAsync(null);
        Assert.Equal(account.Id, vm.SelectedAccount?.Id);
        await vm.BuildPreviewCommand.ExecuteAsync(null); Assert.True(vm.HasPreview);
        vm.SelectedSource = vm.Sources.Single(s => s.Name == "TopstepX");
        Assert.Null(vm.SelectedAccount); Assert.NotNull(vm.AccountErrorMessage);
        Assert.Null(vm.SelectedFileName); Assert.False(vm.HasAnalysis); Assert.False(vm.HasPreview);
        Assert.False(vm.ConfirmImportCommand.CanExecute(null));

        vm.SelectedSource = vm.Sources.Single(s => s.Name == "Tradovate");
        Assert.Null(vm.AccountErrorMessage);
        Assert.Null(vm.SelectedAccount);
    }

    private static AccountListItem Account(string name) => new(Guid.NewGuid(), name,
        TradingAccountType.Personal, "Tradovate", "SIM-REFRESH", "USD", 100m, true);
    private static TradingAccountDetails Details(AccountListItem account) => new(account.Id, account.Name,
        account.AccountType, account.ProviderName, account.ExternalAccountId, account.Currency, account.StartingBalance,
        account.IsActive, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);

    private sealed class ControlledReader : ITradingAccountReader
    {
        private readonly Queue<Read> _reads = new();
        public int Calls { get; private set; }
        public TradingAccountDetails? Detail { get; set; }
        public Read Enqueue() { var call = new Read(); _reads.Enqueue(call); return call; }
        public Task<IReadOnlyList<AccountListItem>> GetAllAsync(CancellationToken token = default)
        {
            Calls++; var call = _reads.Dequeue(); call.Token = token;
            return call.Completion.Task; // Intentionally ignores cancellation to exercise stale-result guards.
        }
        public Task<TradingAccountDetails?> GetByIdAsync(Guid id, CancellationToken token = default) => Task.FromResult(Detail);
        public sealed class Read
        {
            public TaskCompletionSource<IReadOnlyList<AccountListItem>> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public CancellationToken Token { get; set; }
            public void Complete(IReadOnlyList<AccountListItem> accounts) => Completion.SetResult(accounts);
            public void Fail() => Completion.SetException(new IOException("Synthetic read failure"));
        }
    }

    private static ImportViewModel CreateImport(ITradingAccountReader reader, IInstrumentReader? instruments = null)
    {
        var preparation = new TradovateImportPreparationService(reader);
        return new(reader, new TradovateCsvParser(), new TradovateExecutionReconstructor(),
            new TradovateInstrumentResolver(instruments ?? new EmptyInstruments()), preparation,
            new TradovateImportPreviewBuilder(), new Picker(),
            new ImportTradovateTradesUseCase(preparation, new NoWrites(), TimeProvider.System),
            new FakeDialogService(), new PersonalTradingJournal.Infrastructure.Imports.Csv.ImportCsvFormatDetector(), null!, null!, null!, null!);
    }

    private sealed class Picker : ITradovateCsvFilePicker
    {
        public TradovateCsvFileSelection Pick() => new("synthetic.csv", new MemoryStream(Encoding.UTF8.GetBytes(
            "symbol,_priceFormat,_priceFormatType,_tickSize,buyFillId,sellFillId,qty,buyPrice,sellPrice,pnl,boughtTimestamp,soldTimestamp,duration\n" +
            "MNQZ6,-2,0,0.25,BUY,SELL,1,100,101,$2,11/16/2026 10:00:00,11/16/2026 10:01:00,1min")));
    }
    private sealed class NoWrites : ITradovateImportStore
    {
        public Task<TradovateImportResult> ImportAsync(TradovateImportRequest request, CancellationToken token = default) => throw new InvalidOperationException("Import must remain read-only.");
    }
    private sealed class EmptyInstruments : IInstrumentReader
    {
        public Task<IReadOnlyList<InstrumentListItem>> GetAllAsync(CancellationToken token = default) => Task.FromResult<IReadOnlyList<InstrumentListItem>>([]);
        public Task<InstrumentDetails?> GetByIdAsync(Guid id, CancellationToken token = default) => Task.FromResult<InstrumentDetails?>(null);
    }
}
