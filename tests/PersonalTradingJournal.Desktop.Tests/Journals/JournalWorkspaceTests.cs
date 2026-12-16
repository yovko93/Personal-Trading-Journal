using PersonalTradingJournal.Application.Journals;
using PersonalTradingJournal.Desktop.Tests.TestDoubles;
using PersonalTradingJournal.Desktop.ViewModels.DailyReview;
using PersonalTradingJournal.Desktop.ViewModels.Journals;

namespace PersonalTradingJournal.Desktop.Tests.Journals;

public sealed partial class JournalViewModelTests
{
    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public async Task DayShortcutsUseTheDatePickerGuardAndPreserveTheSelectedAccount(int offset)
    {
        var account = Account("A");
        var dialogs = new Dialogs();
        var repository = new Repository();
        var vm = Create(repository, new AccountsReader { Items = [account] }, dialogs);
        var original = new DateOnly(2024, 3, 1);
        Assert.True(vm.TryOpenScope(original, account.Id, account.Name));
        await vm.ActivateAsync();
        try
        {
            var command = offset switch { -1 => vm.PreviousDayCommand, 1 => vm.NextDayCommand, _ => vm.TodayCommand };
            vm.OpenEditorCommand.Execute(null);
            vm.Text = "Keep the exact text";
            vm.NextTradingDay = "Next plan";
            vm.HasDateInputError = true;
            Assert.False(command.CanExecute(null));
            command.Execute(null);
            Assert.Empty(dialogs.Requests);
            vm.HasDateInputError = false;
            Assert.True(command.CanExecute(null));
            command.Execute(null);
            Assert.Single(dialogs.Requests);
            Assert.True(vm.IsDirty && vm.IsEditorOpen);
            Assert.Equal("Keep the exact text", vm.Text);
            Assert.Equal("Next plan", vm.NextTradingDay);
            Assert.Equal(original.ToDateTime(TimeOnly.MinValue), vm.SelectedDate);
            Assert.Single(repository.Reads);
            dialogs.ConfirmResult = true;
            command.Execute(null);
            await vm.LoadTask;
            var expected = offset == 0 ? Day : original.AddDays(offset);
            Assert.Equal(expected.ToDateTime(TimeOnly.MinValue), vm.SelectedDate);
            Assert.Equal((expected, (Guid?)account.Id), repository.Reads.Last());
            Assert.Equal(account.Id, vm.EditorAccount.Id);
            Assert.False(vm.IsDirty || vm.IsEditorOpen);
            Assert.Contains(expected.ToString("yyyy-MM-dd"), vm.TradeContext.ScopeLabel);
            Assert.Contains(account.Name, vm.TradeContext.ScopeLabel);
            Assert.Empty(repository.Creates);
            Assert.Empty(repository.Updates);
        }
        finally { vm.Deactivate(); }
    }

    [Fact]
    public async Task TodayUsesNewYorkDateAndDoesNotDiscardTheSameDay()
    {
        var repository = new Repository();
        var dialogs = new Dialogs();
        var accounts = new AccountsReader();
        var vm = new JournalViewModel(repository, accounts, dialogs,
            new JournalTradeContextViewModel(new FakeTradingCalendarDayReader(), accounts),
            new Clock(new DateTimeOffset(2027, 1, 1, 3, 15, 0, TimeSpan.Zero)));
        vm.SelectedDate = new DateTime(2027, 1, 2);
        await vm.ActivateAsync();
        vm.TodayCommand.Execute(null);
        await vm.LoadTask;
        Assert.Equal(new DateTime(2026, 12, 31), vm.SelectedDate);
        vm.OpenEditorCommand.Execute(null);
        vm.Text = "Still here";
        vm.TodayCommand.Execute(null);
        Assert.True(vm.IsDirty);
        Assert.Empty(dialogs.Requests);
        Assert.Equal(2, repository.Reads.Count);
        vm.Deactivate();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DayShortcutsCannotOverflowTheDateRange(bool earliest)
    {
        var vm = Create();
        var date = earliest ? DateTime.MinValue : DateTime.MaxValue.Date;
        vm.SelectedDate = date;
        await vm.ActivateAsync();
        var command = earliest ? vm.PreviousDayCommand : vm.NextDayCommand;
        Assert.False(command.CanExecute(null));
        command.Execute(null);
        Assert.Equal(date, vm.SelectedDate);
        vm.Deactivate();
        Assert.False(vm.TodayCommand.CanExecute(null));
    }

    [Fact]
    public async Task OpeningTheFilterAfterSavingElsewhereLoadsItsOwnEntryAndTrades()
    {
        var account = Account("A");
        var target = Account("B");
        var repository = new Repository();
        var vm = Create(repository, new AccountsReader { Items = [account, target] });
        Assert.True(vm.TryOpenScope(Day, account.Id, account.Name));
        await vm.ActivateAsync();
        vm.OpenEditorCommand.Execute(null);
        vm.EditorAccount = vm.Accounts.Single(a => a.Id == target.Id);
        vm.Text = "Saved for B";
        Assert.False(vm.OpenSelectedAccountCommand.CanExecute(null));
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.True(vm.ShowReopenReview);
        Assert.Equal(target.Name, vm.JournalTarget);
        Assert.Equal("Open A", vm.SelectedAccountLink);
        Assert.True(vm.ShowSelectedAccountLink);
        vm.HasDateInputError = true;
        vm.OpenSelectedAccountCommand.Execute(null);
        Assert.Equal(target.Id, vm.EditorAccount.Id);
        vm.HasDateInputError = false;
        vm.OpenSelectedAccountCommand.Execute(null);
        await vm.LoadTask;
        Assert.True(vm.ShowEmptyReview);
        Assert.False(vm.ShowSelectedAccountLink);
        Assert.True(vm.OpenEditorCommand.CanExecute(null));
        Assert.Equal(account.Id, vm.EditorAccount.Id);
        Assert.Contains("· A ·", vm.TradeContext.ScopeLabel);
        Assert.Equal(target.Id, repository.Journal!.Entry.TradingAccountId);
        vm.Deactivate();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FailedSaveAllowsExplicitCopyOfAllFourExactValuesAndClipboardRetry(bool conflict)
    {
        var clipboard = new TestClipboard();
        var repository = new Repository
        {
            Journal = Details("Saved"),
            UpdateBehavior = (_, _) => conflict
                ? Task.FromResult(new DailyJournalWriteResult(DailyJournalWriteStatus.Conflict, Details("Remote")))
                : throw new IOException("Busy")
        };
        var accounts = new AccountsReader();
        var vm = new JournalViewModel(repository, accounts, new Dialogs(),
            new JournalTradeContextViewModel(new FakeTradingCalendarDayReader(), accounts), new Clock(Now), clipboard: clipboard);
        await vm.ActivateAsync();
        vm.OpenEditorCommand.Execute(null);
        vm.Text = "  Notes\r\n📈 ";
        vm.WentWell = "План";
        vm.NeedsImprovement = "";
        vm.NextTradingDay = "  Tomorrow\n";
        Assert.False(vm.CopyFieldsCommand.CanExecute(null));
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.True(vm.CopyFieldsCommand.CanExecute(null));
        Assert.Null(clipboard.Copied);
        var error = vm.ErrorMessage;
        clipboard.Busy = true;
        vm.CopyFieldsCommand.Execute(null);
        Assert.Contains("unavailable", vm.CopyMessage);
        Assert.Equal(error, vm.ErrorMessage);
        clipboard.Busy = false;
        vm.CopyFieldsCommand.Execute(null);
        Assert.Equal("Journal text\r\n  Notes\r\n📈 \r\n\r\nWhat went well?\r\nПлан\r\n\r\n" +
            "What needs improvement?\r\n\r\n\r\nWhat will I do differently next trading day?\r\n  Tomorrow\n", clipboard.Copied);
        Assert.Contains("copied", vm.CopyMessage);
        Assert.Equal(error, vm.ErrorMessage);
        Assert.True(vm.IsDirty && vm.IsEditorOpen);
        Assert.Single(repository.Updates);
        vm.Text += "changed";
        Assert.Null(vm.CopyMessage);
        vm.Deactivate();
    }

    [Fact]
    public async Task SavedFieldsHideWhitespaceOnlyAnswersButPreserveAllOtherContent()
    {
        var vm = Create(new Repository { Journal = Details(" ", review: new("  Exact\n", "\t\r\n", "📌")) });
        await vm.ActivateAsync();
        Assert.Equal(new[] { "  Exact\n", "📌" }, vm.SavedFields.Select(f => f.Text));
        Assert.Equal("What went well?", vm.SavedFields[0].Label);
        Assert.Equal("What will I do differently next trading day?", vm.SavedFields[1].Label);
        vm.Deactivate();
    }

    private sealed class TestClipboard : IReviewClipboard
    {
        public bool Busy { get; set; }
        public string? Copied { get; private set; }
        public void Copy(string text) => Copied = Busy ? throw new InvalidOperationException() : text;
        public string Paste() => throw new NotSupportedException();
    }
}
