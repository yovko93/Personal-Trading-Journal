using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Rules;
namespace PersonalTradingJournal.Desktop.ViewModels.Rules;

public sealed partial class RulesViewModel
{
    private IRuleTitleStore? _titleStore;
    private IReadOnlyList<RuleTitle> _titles = [];
    private RuleTitle? _editingTitle;
    private string _titleName = "";
    private bool _titleEditorOpen;
    private bool _titleWriteNeedsRefresh;
    private bool CanWriteTitles => _titleStore is not null && !IsBusy && !_titleWriteNeedsRefresh;
    public IReadOnlyList<RuleTitle> Titles { get => _titles; private set => SetProperty(ref _titles, value); }
    public bool IsTitleEditorOpen { get => _titleEditorOpen; private set { SetProperty(ref _titleEditorOpen, value); OnPropertyChanged(nameof(ActiveSaveCommand)); OnPropertyChanged(nameof(TitleCaption)); NotifyTitleCommands(); } }
    public string TitleCaption => _editingTitle is null ? "Add page title" : "Edit page title";
    public string TitleName
    {
        get => _titleName;
        set { if (SetProperty(ref _titleName, value)) OnPropertyChanged(nameof(HasUnsavedChanges)); }
    }
    private bool HasTitleDraft => IsTitleEditorOpen && TitleName != (_editingTitle?.Name ?? "");
    public IRelayCommand ModifyTitleCommand { get; private set; } = null!;
    public IRelayCommand<RuleTitle> EditTitleCommand { get; private set; } = null!;
    public IAsyncRelayCommand SaveTitleCommand { get; private set; } = null!;
    public IAsyncRelayCommand<RuleTitle> DeleteTitleCommand { get; private set; } = null!;
    public IRelayCommand CloseTitlesCommand { get; private set; } = null!;
    private void InitializeTitles(IRuleTitleStore? store)
    {
        _titleStore = store;
        ModifyTitleCommand = new RelayCommand(() =>
        {
            if (!TryLeave()) return;
            IsEditing = false; _editingTitle = null; TitleName = ""; IsTitleEditorOpen = true;
            ShowTitleInstruction("Enter a title name, then Save title.");
        }, () => !IsBusy && _titleStore is not null);
        EditTitleCommand = new RelayCommand<RuleTitle>(title =>
        {
            if (title is null || !TryLeave()) return;
            IsEditing = false; _editingTitle = title; TitleName = title.Name; IsTitleEditorOpen = true;
            ShowTitleInstruction("Editing title. Changes are not saved until you choose Save title.");
        }, title => !IsBusy && title is not null);
        SaveTitleCommand = new AsyncRelayCommand(token => WriteTitleAsync(false, _editingTitle, token),
            () => CanWriteTitles && IsTitleEditorOpen);
        DeleteTitleCommand = new AsyncRelayCommand<RuleTitle>((title, token) => WriteTitleAsync(true, title, token),
            title => CanWriteTitles && title is not null);
        CloseTitlesCommand = new RelayCommand(() =>
        {
            if (!TryLeave()) return;
            CloseTitles();
            if (_titleWriteNeedsRefresh) ShowTitleRefreshError();
            else Message = "Title editing cancelled.";
        }, () => !IsBusy);
    }

    private void ShowTitleInstruction(string instruction)
    {
        if (_titleWriteNeedsRefresh) ShowTitleRefreshError();
        else Instruction(instruction);
    }

    private void ShowTitleRefreshError(bool committed = false)
    {
        string outcome = committed
            ? "The title change was saved, but the list could not be reloaded."
            : "The title change may have been saved.";
        Feedback($"{outcome} Choose Refresh to verify the saved titles before making another change.", RuleFeedbackKind.Error);
    }
    private void CloseTitles()
    {
        ClearInstruction();
        IsTitleEditorOpen = false; _editingTitle = null; TitleName = "";
        OnPropertyChanged(nameof(HasUnsavedChanges));
    }
    private void NotifyTitleCommands()
    {
        ModifyTitleCommand?.NotifyCanExecuteChanged(); EditTitleCommand?.NotifyCanExecuteChanged();
        SaveTitleCommand?.NotifyCanExecuteChanged(); DeleteTitleCommand?.NotifyCanExecuteChanged(); CloseTitlesCommand?.NotifyCanExecuteChanged();
    }
    private async Task WriteTitleAsync(bool delete, RuleTitle? title, CancellationToken token)
    {
        if (_titleStore is null || !CanWriteTitles || (delete ? title is null : !IsTitleEditorOpen)) return;
        if (!delete && (string.IsNullOrWhiteSpace(TitleName) || TitleName.Length > RuleTitle.MaximumNameLength))
        { Feedback("Enter a title of 1–100 characters.", RuleFeedbackKind.Error); return; }
        if (delete)
        {
            if (title is null || !TryLeave()) return;
            if (!_dialogs.Confirm(new("Delete title?", "Delete this page title? Rules and assessments will remain unchanged.", "Delete title", isDestructive: true)))
            { Message = "Title deletion cancelled."; return; }
        }
        IsWriting = true;
        bool committed = false;
        try
        {
            string? name = delete ? null : TitleName;
            committed = await Task.Run(() => _titleStore.SaveAsync(title?.Id, name, title?.Version ?? 0, token), token);
            if (!committed)
            {
                Feedback("Title changed elsewhere. Refresh before trying again; your draft is retained.", RuleFeedbackKind.Error);
                return;
            }

            Verifying = true;
            Titles = await Task.Run(() => _titleStore.ReadAsync(CancellationToken.None));
            if (!delete) CloseTitles();
            else { _editingTitle = null; TitleName = ""; OnPropertyChanged(nameof(TitleCaption)); }
            Feedback(delete ? "Title deleted." : "Title saved.", RuleFeedbackKind.Success);
        }
        catch
        {
            // A cancellation or exception may surface after the transaction commits.
            _titleWriteNeedsRefresh = true;
            ShowTitleRefreshError(committed);
        }
        finally { IsWriting = false; Verifying = false; }
    }
}
