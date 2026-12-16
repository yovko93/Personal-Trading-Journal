using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Desktop.Dialogs;
using PersonalTradingJournal.Domain.Journals;

namespace PersonalTradingJournal.Desktop.ViewModels.Journals;

public sealed partial class JournalViewModel
{
    private CancellationTokenSource? _pendingAutoSave;
    private bool _autoSaving;
    public Task AutoSaveTask { get; private set; } = Task.CompletedTask;
    public JournalPreferences Preferences { get; }
    public bool AutoSaveEnabled
    {
        get => Preferences.AutoSave;
        set
        {
            if (value == Preferences.AutoSave) return;
            Preferences.SetAutoSave(value);
            OnPropertyChanged();
            ScheduleAutoSave();
        }
    }

    public string AutoSaveLabel => IsCompleted ? "Auto-save drafts only (save this review manually)"
        : EditorAccount.Id != _loadedAccount.Id ? "Auto-save paused until Account change is saved"
        : "Auto-save drafts after 4 seconds";

    private bool CanAutoSave => AutoSaveEnabled && CanSave() && IsDraft && IsDirty &&
        !_targetCollision && EditorAccount.Id == _loadedAccount.Id &&
        (Text.Length > 0 || WentWell.Length > 0 || NeedsImprovement.Length > 0 || NextTradingDay.Length > 0);

    private void StopAutoSave()
    {
        _pendingAutoSave?.Cancel();
        _pendingAutoSave = null;
    }

    private void ScheduleAutoSave()
    {
        StopAutoSave();
        if (CanAutoSave) AutoSaveTask = SaveAfterPauseAsync();
    }

    private async Task SaveAfterPauseAsync()
    {
        using var pause = new CancellationTokenSource();
        _pendingAutoSave = pause;
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(4), _clock, pause.Token);
            if (!ReferenceEquals(_pendingAutoSave, pause) || !CanAutoSave) return;
            _pendingAutoSave = null;
            await WriteAsync(isDraft: true, automatic: true);
        }
        catch (OperationCanceledException) when (pause.IsCancellationRequested) { }
        finally { if (ReferenceEquals(_pendingAutoSave, pause)) _pendingAutoSave = null; }
    }

    private void AcceptAutoSave(DailyJournalEntry entry)
    {
        // Keep typing, selection and caret intact even when the write completes after another keystroke.
        _entry = entry;
        _loadedAccount = EditorAccount;
        _savedText = entry.Text;
        _savedReview = entry.Review;
        OnPropertyChanged(nameof(SavedText));
        OnPropertyChanged(nameof(SavedReview));
        OnPropertyChanged(nameof(SavedFields));
    }

    private string _templateName = "", _questions = "";
    private JournalTemplate? _selectedTemplate;
    private string? _templateMessage;
    public string TemplateName { get => _templateName; set => SetProperty(ref _templateName, value); }
    public string Questions { get => _questions; set => SetProperty(ref _questions, value); }
    public string? TemplateMessage { get => _templateMessage; private set => SetProperty(ref _templateMessage, value); }
    public JournalTemplate? SelectedTemplate
    {
        get => _selectedTemplate;
        set
        {
            if (!SetProperty(ref _selectedTemplate, value) || value is null) return;
            TemplateName = value.Name;
            Questions = value.Questions;
            TemplateMessage = null;
        }
    }
    public IRelayCommand SaveTemplateCommand { get; }
    public IRelayCommand RemoveTemplateCommand { get; }
    public IRelayCommand InsertTemplateCommand { get; }

    private void SaveTemplate()
    {
        string name = TemplateName.Trim();
        if (name.Length == 0 || string.IsNullOrWhiteSpace(Questions))
        {
            TemplateMessage = "Enter a template name and at least one question.";
            return;
        }
        if (Preferences.Templates.Any(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)) &&
            !_dialogs.Confirm(new ConfirmationDialogRequest("Replace template?", $"Replace “{name}” with these questions?", "Replace", "Keep template"))) return;
        if (!Preferences.SetTemplate(name, Questions)) return;
        SelectedTemplate = Preferences.Templates.Single(t => t.Name == name);
        TemplateMessage = "Template saved.";
    }

    private void RemoveTemplate()
    {
        if (SelectedTemplate is not { } template) { TemplateMessage = "Select a saved template first."; return; }
        if (!_dialogs.Confirm(new ConfirmationDialogRequest("Delete template?", $"Remove “{template.Name}” from both editors?", "Delete", "Keep template", isDestructive: true))) return;
        if (!Preferences.SetTemplate(template.Name, null)) return;
        SelectedTemplate = null;
        TemplateName = Questions = "";
        TemplateMessage = "Template deleted.";
    }

    private void InsertTemplate()
    {
        if (!CanEdit) return;
        if (string.IsNullOrWhiteSpace(Questions)) { TemplateMessage = "Choose a template or enter questions."; return; }
        string combined = Text.Length == 0 ? Questions : Text + Environment.NewLine + Environment.NewLine + Questions;
        if (combined.Length > DailyJournalEntry.MaximumTextLength) { TemplateMessage = "These questions would exceed the journal text limit."; return; }
        Text = combined;
        TemplateMessage = "Questions added to the journal text.";
    }
}
