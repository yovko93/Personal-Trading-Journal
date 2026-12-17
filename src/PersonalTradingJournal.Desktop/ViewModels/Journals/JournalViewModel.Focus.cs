using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Journals;

namespace PersonalTradingJournal.Desktop.ViewModels.Journals;

public sealed partial class JournalViewModel
{
    private (DateOnly Date, Guid? Account)? _focusScope;
    private CancellationTokenSource? _focusCancellation;
    private JournalFocus? _focus;
    private string? _focusSource, _focusError;

    public Task FocusTask { get; private set; } = Task.CompletedTask;
    public IAsyncRelayCommand ViewFocusSourceCommand { get; }
    public JournalFocus? PreviousFocus
    {
        get => _focus;
        private set
        {
            if (!SetProperty(ref _focus, value)) return;
            OnPropertyChanged(nameof(HasPreviousFocus));
            OnPropertyChanged(nameof(FocusHeading));
            OnPropertyChanged(nameof(FocusAnswer));
        }
    }
    public bool HasPreviousFocus => PreviousFocus is not null;
    public string FocusHeading => $"Previous session focus · {PreviousFocus?.TradingDate:dd MMM yyyy}";
    public string? FocusAnswer => PreviousFocus?.Answer;
    public string? FocusError { get => _focusError; private set => SetProperty(ref _focusError, value); }
    public string? FocusSource
    {
        get => _focusSource;
        private set
        {
            if (!SetProperty(ref _focusSource, value)) return;
            OnPropertyChanged(nameof(ShowFocusSource));
            OnPropertyChanged(nameof(FocusSourceLabel));
        }
    }
    public bool ShowFocusSource => FocusSource is not null;
    public string FocusSourceLabel => ShowFocusSource ? "Hide original" : "View original";

    private void UpdateFocusScope()
    {
        if (_repository is not IPreviousJournalFocusReader reader) return;
        (DateOnly Date, Guid? Account)? next = IsEditorOpen && CanReadContent && EditorAccount.IsAvailable &&
            SelectedTradingDate is { } date ? (date, EditorAccount.Id) : null;
        if (_focusScope == next) return;
        _focusScope = next;
        _focusCancellation?.Cancel();
        _focusCancellation?.Dispose();
        _focusCancellation = null;
        PreviousFocus = null;
        FocusSource = FocusError = null;
        if (next is not { } scope) return;
        _focusCancellation = new();
        FocusTask = LoadFocusAsync(reader, scope.Date, scope.Account, _focusCancellation.Token);
    }

    private async Task LoadFocusAsync(IPreviousJournalFocusReader reader, DateOnly date, Guid? account, CancellationToken token)
    {
        try
        {
            var focus = await Task.Run(() => reader.GetPreviousFocusAsync(date, account, token), token);
            if (!token.IsCancellationRequested) PreviousFocus = focus;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception)
        {
            if (!token.IsCancellationRequested) FocusError = "Previous session focus is unavailable. You can keep writing.";
        }
    }

    private async Task ViewFocusSourceAsync()
    {
        if (ShowFocusSource) { FocusSource = null; return; }
        if (PreviousFocus is not { } focus || _focusCancellation is null) return;
        var token = _focusCancellation.Token;
        var account = EditorAccount.Id;
        FocusError = null;
        try
        {
            var result = await Task.Run(() => _repository.GetAsync(focus.TradingDate, account, token), token);
            if (token.IsCancellationRequested) return;
            if (result?.Entry is not { IsDraft: false } entry || entry.Id != focus.JournalId ||
                entry.Revision != focus.Revision || entry.TradingAccountId != account || entry.TradingDate != focus.TradingDate)
            {
                PreviousFocus = null;
                FocusError = "The original Journal changed or was removed. Reopen this editor to update the focus.";
                return;
            }
            FocusSource = string.Join(Environment.NewLine + Environment.NewLine, new[]
            {
                entry.Text,
                string.IsNullOrWhiteSpace(entry.Review.WentWell) ? null : "What went well?\n" + entry.Review.WentWell,
                string.IsNullOrWhiteSpace(entry.Review.NeedsImprovement) ? null : "What needs improvement?\n" + entry.Review.NeedsImprovement,
                "What will I do differently next trading day?\n" + entry.Review.NextTradingDay
            }.Where(field => !string.IsNullOrWhiteSpace(field)));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception)
        {
            if (!token.IsCancellationRequested) FocusError = "Could not load the original Journal. Try again.";
        }
    }
}
