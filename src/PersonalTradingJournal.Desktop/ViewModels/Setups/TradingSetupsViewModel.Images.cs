using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.Setups;
using PersonalTradingJournal.Desktop.Dialogs;
using PersonalTradingJournal.Desktop.Screenshots;

namespace PersonalTradingJournal.Desktop.ViewModels.Setups;

public sealed class SetupExampleCard(SetupExample example) : ObservableObject
{
    private ImageSource? _thumbnail;
    private bool _failed;
    public SetupExample Example { get; } = example;
    public ImageSource? Thumbnail { get => _thumbnail; internal set => SetProperty(ref _thumbnail, value); }
    public bool Failed { get => _failed; internal set => SetProperty(ref _failed, value); }
    public string Label => Example.Timeframe is { Length: > 0 } timeframe
        ? $"{Example.File.FileName}, {timeframe}" : Example.File.FileName;
}

public sealed class StagedSetupExample : ObservableObject
{
    public StagedSetupExample(PlanImageSelection upload)
    {
        Upload = upload;
        FileName = upload.FileName;
        Thumbnail = upload.Thumbnail;
    }

    public StagedSetupExample(SetupExampleCard saved)
    {
        Saved = saved.Example;
        FileName = saved.Example.File.FileName;
        Card = saved;
        _timeframe = saved.Example.Timeframe;
    }

    public string FileName { get; }
    public SetupExampleCard? Card { get; }
    public ImageSource? Thumbnail { get; }
    public PlanImageSelection? Upload { get; }
    public SetupExample? Saved { get; }
    private string? _timeframe;
    public string? Timeframe { get => _timeframe; set => SetProperty(ref _timeframe, value); }
}

public sealed record SetupImagePreview(SetupExampleCard Card, ImageSource Original);

public sealed partial class TradingSetupsViewModel
{
    private readonly ISetupExampleStore? _examples;
    private readonly IWorkspaceImageViewer? _viewer;
    private IReadOnlyList<SetupExampleCard> _cards = [];
    private CancellationTokenSource? _gallery;
    private readonly SemaphoreSlim _decoderSlots = new(3);
    public Task ThumbnailLoad { get; private set; } = Task.CompletedTask;
    private bool _imageBusy;
    private IReadOnlyList<StagedSetupExample> _staged = [];
    private SetupImagePreview? _preview;
    public SetupImagePreview? Preview { get => _preview; private set => SetProperty(ref _preview, value); }
    public IReadOnlyList<StagedSetupExample> StagedExamples { get => _staged; private set => SetProperty(ref _staged, value); }

    public IAsyncRelayCommand StageExamplesCommand { get; }
    public IRelayCommand<StagedSetupExample> RemoveStagedCommand { get; }
    public IRelayCommand BackToCardsCommand { get; }

    public bool IsImageFormOpen => IsCreateFormVisible || IsEditFormVisible;

    private void RemoveStaged(StagedSetupExample? item)
    {
        if (item is null || !StagedExamples.Contains(item)) return;
        if (item.Saved is not null && !_dialogService.Confirm(new ConfirmationDialogRequest(
            "Remove example image?", $"Remove {item.FileName} when you save this Setup?", "Remove image", isDestructive: true))) return;
        StagedExamples = StagedExamples.Where(example => example != item).ToArray();
    }

    private NewSetupExample[] NewUploads() => StagedExamples.Where(item => item.Upload is not null)
        .Select(item => new NewSetupExample(item.FileName, item.Upload!.Bytes, item.Timeframe)).ToArray();

    private SetupImageChanges? GetImageEdits()
    {
        var retained = StagedExamples.Where(item => item.Saved is not null).ToDictionary(item => item.Saved!.Id);
        var edits = new List<SetupImageEdit>();
        foreach (var card in ExampleCards)
        {
            var saved = card.Example;
            if (!retained.TryGetValue(saved.Id, out var draft))
                edits.Add(new(saved.Id, saved.Timeframe, null, true));
            else if (draft.Timeframe != saved.Timeframe)
                edits.Add(new(saved.Id, saved.Timeframe, draft.Timeframe, false));
        }
        var added = NewUploads();
        return added.Length == 0 && edits.Count == 0 ? null : new(added, edits);
    }

    private async Task StageExamplesAsync(CancellationToken token)
    {
        if (_viewer is null || !IsImageFormOpen || IsBusy) return;
        IsImageBusy = true;
        if (IsEditFormVisible && !Missing && !Conflict) EditErrorMessage = null;
        SaveErrorMessage = null;
        try
        {
            var selection = await _viewer.PickMultipleAsync("Select Setup example images", token);
            if (!token.IsCancellationRequested && IsImageFormOpen)
                StagedExamples = [.. StagedExamples, .. selection.Select(image => new StagedSetupExample(image))];
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception)
        {
            if (token.IsCancellationRequested) return;
            const string message = "Choose readable PNG or JPEG images of up to 8 MiB each.";
            if (IsEditFormVisible && !Missing && !Conflict) { EditErrorMessage = message; Focus("Error"); }
            else SaveErrorMessage = message;
        }
        finally { IsImageBusy = false; }
    }

    public IReadOnlyList<SetupExampleCard> ExampleCards { get => _cards; private set => SetProperty(ref _cards, value); }
    private bool IsImageBusy { get => _imageBusy; set { if (SetProperty(ref _imageBusy, value)) NotifyCommands(); } }
    private bool CanUseImages => _examples is not null && _viewer is not null && SelectedTradingSetup is not null && !IsBusy && !IsEditFormVisible;
    private bool IsCurrentCard(SetupExampleCard? card) => CanUseImages && card is not null &&
        card.Example.SetupId == SelectedTradingSetup?.Id && ExampleCards.Contains(card);

    public IAsyncRelayCommand UploadExampleCommand { get; }
    public IAsyncRelayCommand<SetupExampleCard> ViewExampleCommand { get; }
    public IAsyncRelayCommand<SetupExampleCard> RetryThumbnailCommand { get; }

    private async Task UploadExampleAsync(CancellationToken token)
    {
        if (!CanUseImages) return;
        var id = SelectedTradingSetup!.Id;
        await EditAsync(id, token);
        if (IsEditFormVisible && SelectedTradingSetup?.Id == id)
            await StageExamplesCommand.ExecuteAsync(null);
    }

    private void StopGallery()
    {
        ViewExampleCommand.Cancel();
        _gallery?.Cancel();
        _gallery?.Dispose();
        _gallery = null;
        Preview = null;
    }

    private async Task LoadExamplesAsync(Guid owner, CancellationToken token)
    {
        if (_examples is null || _viewer is null) return;
        long version = _workspaceVersion;
        var rows = await _examples.ListAsync(owner, token);
        token.ThrowIfCancellationRequested();
        if (version != _workspaceVersion || SelectedTradingSetup?.Id != owner) return;
        StopGallery();
        var cards = rows.Select(row => new SetupExampleCard(row)).ToArray();
        ExampleCards = cards;
        _gallery = new CancellationTokenSource();
        var lifetime = _gallery.Token;
        // Publish the metadata immediately. Workers take cards in display order.
        var next = -1;
        async Task Worker()
        {
            while (!lifetime.IsCancellationRequested)
            {
                int index = Interlocked.Increment(ref next);
                if (index >= cards.Length) return;
                await ReadThumbnailAsync(cards[index], lifetime);
            }
        }
        ThumbnailLoad = Task.WhenAll(Enumerable.Range(0, Math.Min(cards.Length, 3)).Select(_ => Worker()));
    }

    private bool CanRetryThumbnail(SetupExampleCard? card) => !IsBusy && card is not null &&
        card.Example.SetupId == SelectedTradingSetup?.Id && ExampleCards.Contains(card) &&
        (!IsEditFormVisible || StagedExamples.Any(item => item.Card == card));

    private Task RetryThumbnailAsync(SetupExampleCard? card) =>
        card is { Failed: true } && CanRetryThumbnail(card) && _gallery is not null
            ? ReadThumbnailAsync(card, _gallery.Token) : Task.CompletedTask;

    private async Task ReadThumbnailAsync(SetupExampleCard card, CancellationToken token)
    {
        try
        {
            await _decoderSlots.WaitAsync(token);
            try
            {
                card.Failed = false;
                var thumbnail = await _viewer!.ThumbnailAsync(card.Example.File, token);
                if (!token.IsCancellationRequested) card.Thumbnail = thumbnail;
            }
            finally { _decoderSlots.Release(); }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception) { if (!token.IsCancellationRequested) card.Failed = true; }
    }

    private async Task ViewExampleAsync(SetupExampleCard? card, CancellationToken token)
    {
        if (!IsCurrentCard(card)) return;
        // Opening a read-only preview must not block Close or navigation.
        ActionErrorMessage = null;
        try
        {
            var original = await _viewer!.OriginalAsync(card!.Example.File, token);
            if (!token.IsCancellationRequested && SelectedTradingSetup?.Id == card.Example.SetupId && ExampleCards.Contains(card))
                Preview = new(card, original);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception)
        {
            if (!token.IsCancellationRequested)
                ActionErrorMessage = "The original example image could not be opened.";
        }
    }
}
