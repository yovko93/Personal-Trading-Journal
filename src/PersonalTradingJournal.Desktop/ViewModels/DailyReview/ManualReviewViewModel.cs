using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.DailyReview.Coaching;
using PersonalTradingJournal.Desktop.Dialogs;
using PersonalTradingJournal.Desktop.ViewModels.PeriodReviews;

namespace PersonalTradingJournal.Desktop.ViewModels.DailyReview;

public interface IReviewClipboard
{
    void Copy(string text);
    string Paste();
}

/// <summary>Selection-independent pending workflow; the service has no provider dependency.</summary>
public sealed class ManualReviewViewModel : ObservableObject
{
    private readonly IManualReviewService _service;
    private readonly ManualReviewKind _kind;
    private readonly Func<ManualReviewRequest?> _selection;
    private readonly IDialogService _dialogs;
    private readonly IReviewClipboard _clipboard;
    private readonly Func<Task> _saved;
    private ManualReviewDraft? _draft;
    private ManualPromptSummary? _summary;
    private enum Stage { Prepare, Response, Preview }
    private Stage _stage;
    private bool _isOpen;
    private string _response = "";
    private string? _message;
    private bool _busy, _loaded;
    private CancellationTokenSource? _operation;

    public ManualReviewViewModel(IManualReviewService service, ManualReviewKind kind, Func<ManualReviewRequest?> selection,
        IDialogService dialogs, IReviewClipboard clipboard, Func<Task> saved)
    {
        _service = service; _kind = kind; _selection = selection; _dialogs = dialogs; _clipboard = clipboard; _saved = saved;
        OpenCommand = new AsyncRelayCommand(() => Run(OpenAsync), () => !IsBusy && !IsOpen);
        CloseCommand = new RelayCommand(() => TryLeave());
        PrepareCommand = new AsyncRelayCommand(() => Run(PrepareAsync), () => !IsBusy && _loaded && _draft is null);
        BackToPromptCommand = new RelayCommand(() => ChangeStage(Stage.Prepare), () => !IsBusy && HasPending);
        ResponseCommand = new RelayCommand(() => ChangeStage(Stage.Response), () => CanEditResponse);
        CopyCommand = new RelayCommand(() =>
        {
            try { _clipboard.Copy(_draft!.Prompt); Message = "Prompt copied. Paste it into ChatGPT, then continue here."; }
            catch (Exception) { Message = "Clipboard unavailable. Prepared evidence is safe; select/copy the prompt manually or try Copy Prompt again."; }
        }, () => !IsBusy && _draft is not null);
        PasteCommand = new RelayCommand(() =>
        {
            try { ResponseText = _clipboard.Paste(); Message = "Response pasted. Validate it before saving."; }
            catch (Exception) { Message = "Clipboard unavailable. Paste or type into the response field; prepared evidence is unchanged."; }
        }, () => !IsBusy && _draft is { Saved: false });
        KeepCommand = new AsyncRelayCommand(() => Run(async token =>
        {
            SetDraft(await _service.KeepResponseAsync(_draft!, ResponseText, token)); Message = "Response draft kept locally.";
        }), () => !IsBusy && _draft is { Saved: false } && IsDirty);
        ValidateCommand = new AsyncRelayCommand(() => Run(async token =>
        {
            if (IsDirty) SetDraft(await _service.KeepResponseAsync(_draft!, ResponseText, token));
            var draft = _draft!;
            var result = await Task.Run(() => _service.Validate(draft, token), token);
            token.ThrowIfCancellationRequested();
            Preview = null;
            if (result.Valid)
            {
                var preview = await Task.Run<object>(() => result.Daily is { } daily
                    ? ReviewSnapshot.Read(daily) : PeriodReport.Read(result.Period!), token);
                token.ThrowIfCancellationRequested();
                Preview = preview;
            }
            _stage = result.Valid ? Stage.Preview : Stage.Response;
            Message = result.Message;
        }), () => !IsBusy && _draft is { Saved: false } && !string.IsNullOrWhiteSpace(ResponseText));
        SaveCommand = new AsyncRelayCommand(() => Run(async token =>
        {
            if (_draft is not { Saved: false } || IsDirty || Preview is null) return;
            var preview = Preview;
            SetDraft(await _service.SaveAsync(_draft!, token));
            Preview = preview;
            Message = "Review saved. Pasted external AI response; originating service and claims are unverified.";
            IsOpen = false;
            try { await _saved(); }
            catch (Exception)
            {
                IsOpen = true;
                Message = "Review saved. Refresh the review history to see it.";
            }
        }), () => !IsBusy && _draft is { Saved: false } && !IsDirty && Preview is not null);
        DiscardCommand = new AsyncRelayCommand(() => Run(async token =>
        {
            if (_draft is not { } draft) return;
            if (!_dialogs.Confirm(new(draft.Saved ? "Clear local copy?" : "Discard pending review?",
                $"Remove the local evidence, prompt and response for {draft.ScopeLabel}? Saved reports stay in history.",
                draft.Saved ? "Clear local copy" : "Discard pending work", isDestructive: true))) return;
            try { await _service.DiscardAsync(draft, token); }
            catch { IsOpen = true; throw; } // Show the error and Reload action even when launched from the overview.
            ResetEditor();
            Message = draft.Saved ? "Local copy cleared. The report stays in history." : "Pending work discarded. Saved analyses are unchanged.";
        }), () => !IsBusy && _draft is not null);
        CancelCommand = new RelayCommand(() => _operation?.Cancel(), () => IsBusy && _operation?.IsCancellationRequested == false);
        ReloadCommand = new AsyncRelayCommand(() => Run(async token =>
        {
            if (IsDirty && !_dialogs.Confirm(new("Reload pending work?", "Replace the unsaved response in this editor with its last retained working copy? Keep or copy the text first if needed.", "Reload pending work"))) return;
            await RestoreAsync(token);
        }), () => !IsBusy);
    }
    public string ResponseText
    {
        get => _response;
        set
        {
            if (!SetProperty(ref _response, value ?? "")) return;
            Preview = null;
            if (_stage == Stage.Preview) _stage = Stage.Response;
            Message = null;
            Notify();
        }
    }
    public string? Message { get => _message; private set => SetProperty(ref _message, value); }
    public bool IsBusy => _busy;
    public bool HasPending => _draft is not null;
    public ManualReviewRequest? PendingRequest => _draft?.Request;
    public Guid? SavedId => _draft is { Saved: true } draft ? draft.Id : null;
    public bool HasSavedCopy => SavedId.HasValue;
    public bool IsOpen
    {
        get => _isOpen;
        private set { if (SetProperty(ref _isOpen, value)) OpenCommand.NotifyCanExecuteChanged(); }
    }
    public bool IsPreparing => _stage == Stage.Prepare;
    public bool IsResponding => _stage == Stage.Response;
    public bool IsPreviewing => _stage == Stage.Preview;
    public bool CanPrepare => _loaded && !HasPending && !IsBusy;
    public string EntryLabel => _draft is { Saved: false } draft
        ? FormattableString.Invariant($"Resume · {draft.Request.Date:dd MMM yyyy} · {draft.Request.AccountLabel}")
        : IsPeriod ? "New AI analysis…" : "ChatGPT…";
    public bool IsPeriod => _kind != ManualReviewKind.Daily;
    public bool CanEditResponse => !IsBusy && _draft is { Saved: false };
    public bool IsDirty => _draft is not null && ResponseText != _draft.ResponseText;
    public string Prompt => _draft?.Prompt ?? "";
    public string PendingScope => _summary?.Scope ?? "";
    public string TradeCoverage => _summary?.Trades ?? "";
    public string ComparisonCoverage => _summary?.Comparison ?? "";
    public string JournalCoverage => _summary?.Journals ?? "";
    public string PreparedAt => _draft is null ? "" : "Prepared locally · " + ReviewDisplay.Time(_draft.PreparedAtUtc);
    public string Size => _draft is null ? "" : $"{System.Text.Encoding.UTF8.GetByteCount(Prompt):N0} bytes";
    public string Disclosure => "The prompt may include private trade, journal, plan and rule data. Inspect it before sharing. Nothing is sent automatically.";
    public string Details => "Daily includes the full daily evidence. Periods include aggregates and selected examples only. No chart images are copied. " +
        "The limit is 300,000 UTF-8 bytes. ChatGPT may accept less. Pending files are stored locally without encryption and excluded from backups and exports. " +
        "Use Keep response draft before leaving. Saved analyses are included in backups and exports.";
    public object? Preview { get; private set; }
    public IReadOnlyList<ManualPreviewCard> PreviewCards => Preview switch
    {
        PeriodReport report => report.Cards.Select(c => new ManualPreviewCard(c.Heading, c.Note + "\n" + string.Join("\n\n", c.Findings.Select(f => f.Text + "\n" + string.Join("; ", f.Citations.Select(s => s.Label)))))).ToArray(),
        ReviewSnapshot day => day.Statements.Select(s => new ManualPreviewCard(s.Heading, s.Text + "\n" + string.Join("; ", s.Citations.Select(c => c.Label)))).ToArray(),
        _ => [],
    };
    public IAsyncRelayCommand PrepareCommand { get; }
    public IAsyncRelayCommand OpenCommand { get; }
    public IRelayCommand CloseCommand { get; }
    public IRelayCommand BackToPromptCommand { get; }
    public IRelayCommand ResponseCommand { get; }
    public IRelayCommand CopyCommand { get; }
    public IRelayCommand PasteCommand { get; }
    public IAsyncRelayCommand KeepCommand { get; }
    public IAsyncRelayCommand ValidateCommand { get; }
    public IAsyncRelayCommand SaveCommand { get; }
    public IAsyncRelayCommand DiscardCommand { get; }
    public IRelayCommand CancelCommand { get; }
    public IAsyncRelayCommand ReloadCommand { get; }

    public Task LoadAsync() => _loaded ? Task.CompletedTask : Run(RestoreAsync);

    private async Task RestoreAsync(CancellationToken token)
    {
        SetDraft(await _service.LoadAsync(_kind, token)); _loaded = true;
        _stage = _draft is { Saved: false } && ResponseText.Length != 0 ? Stage.Response : Stage.Prepare;
        Message = _draft is null ? null : _draft.Saved ? "This review is already saved. Discard its working copy to prepare another." : "Restored with the original dates and account.";
    }

    private async Task OpenAsync(CancellationToken token)
    {
        if (!_loaded)
        {
            IsOpen = true;
            await RestoreAsync(token);
        }
        if (_draft is { Saved: false })
        {
            IsOpen = true;
            Message = "Resuming the original dates and account.";
            return;
        }
        var selection = _selection();
        if (_draft is { Saved: true } saved)
        {
            if (selection is null) { IsOpen = true; Message = "Choose an available account and date for a new analysis."; return; }
            if (!_dialogs.Confirm(new("Start a new analysis?", $"Discard the local working copy for {saved.ScopeLabel}? The saved report stays in history.", "Start new analysis")))
            { IsOpen = false; return; }
            IsOpen = true;
            await _service.DiscardAsync(saved, token);
            SetDraft(null);
        }
        await PrepareAsync(selection, token);
    }

    private Task PrepareAsync(CancellationToken token) => PrepareAsync(_selection(), token);

    private async Task PrepareAsync(ManualReviewRequest? selection, CancellationToken token)
    {
        if (!_loaded || HasPending) return;
        IsOpen = true;
        _stage = Stage.Prepare;
        Message = null;
        if (selection is null) { Message = "Choose an available account and a valid New York date."; return; }
        SetDraft(await _service.PrepareAsync(selection, token));
    }

    private void ChangeStage(Stage stage)
    {
        _stage = stage;
        Message = null;
        Notify();
    }
    public bool TryLeave()
    {
        if (IsBusy) { Message = "Wait for this local operation to finish, or cancel it, before leaving."; return false; }
        if (IsDirty)
        {
            ChangeStage(Stage.Response);
            Message = "Unsaved response. Choose Keep response draft or discard pending work in More actions.";
            return false;
        }
        IsOpen = false;
        return true;
    }
    internal void OnReportDeleted(Guid reportId)
    {
        if (SavedId != reportId) return;
        _loaded = false; // Another window might already have prepared a different draft.
        ResetEditor();
    }

    private void ResetEditor()
    {
        IsOpen = false;
        Message = null;
        _stage = Stage.Prepare;
        SetDraft(null);
    }

    private void SetDraft(ManualReviewDraft? draft)
    {
        if (draft?.EvidenceJson != _draft?.EvidenceJson || draft?.Request != _draft?.Request)
            _summary = draft is null ? null : ManualPromptSummary.Read(draft);
        _draft = draft; _response = draft?.ResponseText ?? ""; Preview = null; Notify();
    }
    private async Task Run(Func<CancellationToken, Task> work)
    {
        if (_busy) return;
        using var cts = new CancellationTokenSource(); _operation = cts; _busy = true; Notify();
        try { await work(cts.Token); }
        catch (OperationCanceledException) { Message = "Local operation cancelled. Pending text is retained; no provider was contacted. Reopen history if Save coincided with commit."; }
        catch (ManualReviewException ex) { Message = ex.Message; }
        catch (Exception) { Message = "Local review operation failed. Text and prepared evidence are retained. Check storage permissions, then retry; if Save may have committed, check history first. No provider was contacted."; }
        finally { _busy = false; _operation = null; Notify(); }
    }
    private void Notify()
    {
        OnPropertyChanged(string.Empty);
        foreach (var command in new IRelayCommand[] { OpenCommand, BackToPromptCommand, ResponseCommand, PrepareCommand, CopyCommand, PasteCommand, KeepCommand, ValidateCommand, SaveCommand, DiscardCommand, CancelCommand, ReloadCommand }) command.NotifyCanExecuteChanged();
    }
}
public sealed record ManualPreviewCard(string Heading, string Text);
