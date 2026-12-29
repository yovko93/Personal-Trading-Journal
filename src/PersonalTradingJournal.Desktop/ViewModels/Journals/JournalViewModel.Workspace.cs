using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Common.Time;
using PersonalTradingJournal.Desktop.ViewModels.DailyReview;

namespace PersonalTradingJournal.Desktop.ViewModels.Journals;

public sealed partial class JournalViewModel
{
    private readonly IReviewClipboard _clipboard;
    private string? _copyMessage;
    public IRelayCommand PreviousDayCommand { get; }
    public IRelayCommand TodayCommand { get; }
    public IRelayCommand NextDayCommand { get; }
    public IRelayCommand OpenSelectedAccountCommand { get; }
    public IRelayCommand CopyFieldsCommand { get; }

    public string CurrentJournalName => (IsEditorOpen ? EditorAccount : _loadedAccount).JournalName;
    public string JournalTarget => IsEditorOpen ? $"Save to {CurrentJournalName}" : CurrentJournalName;
    public string DeleteMenuLabel => $"Delete Journal · {_loadedAccount.JournalName}";
    public bool ShowStatus => IsBusy || IsDirty || !CanReadContent || _notice is not null || _reloadRequired;
    public bool ShowSelectedAccountLink => ShowCompactReview && _loadedAccount.Id != SelectedAccount.Id;
    public string SelectedAccountLink => $"Open {SelectedAccount.JournalName}";
    public IReadOnlyList<JournalFieldPreview> SavedFields =>
        JournalFieldPreview.NonEmpty(SavedText, SavedReview).ToArray();

    private DateTime CurrentTradingDay => TradingTimePolicy.TradingDate(_clock.GetUtcNow()).ToDateTime(TimeOnly.MinValue);

    private IRelayCommand DayCommand(int offset)
    {
        bool CanNavigate() => _active && !IsBusy && !HasDateInputError && SelectedDate is { } date &&
            (offset switch
            {
                -1 => date > DateTime.MinValue,
                1 => date < DateTime.MaxValue.Date,
                _ => true // Recompute Today when clicked, including after midnight.
            });

        return new RelayCommand(() =>
        {
            if (!CanNavigate()) return;
            // Use the date picker's discard guard and load the same Account and Trades.
            SelectedDate = offset == 0 ? CurrentTradingDay : SelectedDate!.Value.AddDays(offset);
        }, CanNavigate);
    }

    private bool CanOpenSelectedAccount() => ShowSelectedAccountLink && !IsBusy && !HasDateInputError;
    private void OpenSelectedAccount()
    {
        if (CanOpenSelectedAccount() && TryChangeScope()) ScopeChanged();
    }

    public string? CopyMessage { get => _copyMessage; private set => SetProperty(ref _copyMessage, value); }
    public bool CanCopyFields => _active && IsEditorOpen && !IsBusy && (ErrorMessage is not null || _reloadRequired || RecoveryError is not null) &&
        (Text.Length > 0 || WentWell.Length > 0 || NeedsImprovement.Length > 0 || NextTradingDay.Length > 0);

    private void CopyFields()
    {
        if (!CanCopyFields) return;
        try
        {
            _clipboard.Copy($"Journal text\r\n{Text}\r\n\r\nWhat went well?\r\n{WentWell}\r\n\r\n" +
                $"What needs improvement?\r\n{NeedsImprovement}\r\n\r\n" +
                $"What will I do differently next trading day?\r\n{NextTradingDay}");
            CopyMessage = "All four fields copied to the clipboard.";
        }
        catch (Exception)
        {
            CopyMessage = "Clipboard unavailable. Your fields are still here. Try again.";
        }
    }

    private void NotifyWorkspace()
    {
        CopyMessage = null;
        OnPropertyChanged(nameof(CurrentJournalName));
        OnPropertyChanged(nameof(JournalTarget));
        OnPropertyChanged(nameof(DeleteMenuLabel));
        OnPropertyChanged(nameof(ShowStatus));
        OnPropertyChanged(nameof(ShowSelectedAccountLink));
        OnPropertyChanged(nameof(SelectedAccountLink));
        OnPropertyChanged(nameof(CanCopyFields));
        PreviousDayCommand.NotifyCanExecuteChanged();
        TodayCommand.NotifyCanExecuteChanged();
        NextDayCommand.NotifyCanExecuteChanged();
        OpenSelectedAccountCommand.NotifyCanExecuteChanged();
        CopyFieldsCommand.NotifyCanExecuteChanged();
    }
}
