using PersonalTradingJournal.Application.TradingPlans;
using PersonalTradingJournal.Domain.TradingPlans;

namespace PersonalTradingJournal.Desktop.ViewModels.TradingPlans;

public sealed partial class SessionPreparationViewModel
{
    internal TradingPlan CurrentPlan => _plan;
    internal string EditIdentity => Fingerprint();
    public bool HasPreservedReady => !IsReadOnly && _plan.LatestReadyRevision is not null;
    public string PreservedReadyLabel => HasPreservedReady
        ? "Working Draft · Ready plan preserved for reviews." : "";
    public bool IsHosted { get; internal set; }
    public bool ShowComponentContext => !IsHosted;
    private TaskCompletionSource _idle = CompletedIdle();
    public Task OperationCompletion => _idle.Task;
    public void CancelOperation() => _operation?.Cancel();
    private static TaskCompletionSource CompletedIdle()
    { var value = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); value.SetResult(); return value; }

    // A save verifies the current selection and returns the token that MarkReady must use.
    // Do not save an incomplete plan as a side effect of pressing the combined action.
    internal bool ValidateBeforeReadySave()
    {
        // The combined action itself retries the save. A conflict or stale
        // reference must still be resolved explicitly.
        var first = ReadinessBlockers.FirstOrDefault(b => b.Field is not ("Draft" or "Save") &&
            (b.Field != "References" || RequiresReferenceRefresh));
        if (first is null) return true;
        Report(first.Message, PlanNoticeKind.Warning);
        ValidationAttempt++; OnPropertyChanged(nameof(ValidationAttempt));
        return false;
    }

    public async Task<TradingPlanWriteResult> MarkReadyAsync(CancellationToken ct = default)
    {
        if (IsReadOnly || !CanSelectContext) return new(TradingPlanWriteStatus.Invalid);
        if (!IsPreparationComplete || !TryBuildContent(out var content))
        {
            var problem = ReadinessBlockers.FirstOrDefault()?.Message ?? "Save the complete Draft first.";
            Report(IsDraftLocked ? $"Select Edit to complete this draft. {problem}" : problem, PlanNoticeKind.Warning);
            ValidationAttempt++; OnPropertyChanged(nameof(ValidationAttempt));
            return new(TradingPlanWriteStatus.Invalid);
        }
        return await TransitionAsync(new(TradingPlanWriteOperation.MarkReady, Key, content!, Token), ct);
    }

    public Task<TradingPlanWriteResult> StartDraftAsync(string? reviewedCurrency = null, CancellationToken ct = default) =>
        !IsReadOnly || IsBusy || _historical is not null || _disposed ? Task.FromResult(new TradingPlanWriteResult(TradingPlanWriteStatus.Invalid)) :
        TransitionAsync(new(TradingPlanWriteOperation.StartDraft, Key, _original, Token,
            _plan.LatestReadyRevision!.Id, expectedAccountCurrency: reviewedCurrency), ct);

    private async Task<TradingPlanWriteResult> TransitionAsync(TradingPlanWriteCommand command, CancellationToken ct)
    {
        using var operation = Begin(ct);
        try
        {
            var result = await Task.Run(() => _store.WriteAsync(command, operation.Token), operation.Token);
            if (result.Status == TradingPlanWriteStatus.Success)
            {
                var saved = result.Plan;
                bool same = saved is not null && saved.Key == Key && saved.Id == _plan.Id && saved.Version == _plan.Version + 1;
                if (command.Operation == TradingPlanWriteOperation.MarkReady)
                    same &= saved?.WorkingDraft is null && saved?.LatestReadyRevision is { } ready &&
                        ready.Id.Revision == (_plan.LatestReadyRevision?.Id.Revision ?? 0) + 1 &&
                        ready.SourceDraftVersion == _plan.Version && SameContent(ready.Content, command.Content);
                else
                    same &= saved?.WorkingDraft is { } draft && draft.DerivedFromRevision == command.SourceRevision &&
                        draft.Content.Confirmed == TradingPlanChecklist.None && saved.LatestReadyRevision?.Id == command.SourceRevision &&
                        SamePreparation(draft.Content, command.Content.WithPlanCurrency(_plan.LatestReadyRevision!.References.Account.Currency));
                if (same) return result; // Committed success wins over late cancellation.
                result = new(TradingPlanWriteStatus.StorageFailure);
            }
            ObserveWriteFailure(result.Status);
            Report(result.Status switch
            {
                TradingPlanWriteStatus.Conflict => "The Plan changed elsewhere. Reload only after preserving or discarding your entered changes.",
                TradingPlanWriteStatus.ReferenceChanged => "References changed. Review and refresh the links in the Draft. The Ready plan remains unchanged.",
                TradingPlanWriteStatus.ReferenceUnavailable => "A reference is inactive or unavailable. The Ready plan and your input are unchanged.",
                TradingPlanWriteStatus.Cancelled => "Operation cancelled. The current preparation is retained.",
                TradingPlanWriteStatus.Invalid => "Preparation is not Ready. Save the Draft, resolve the listed requirements.",
                _ => "The transition could not be saved and verified. Current preparation is retained. Reload to check the stored state before trying again."
            }, PlanNotice.ForWrite(result.Status));
            return result;
        }
        catch (OperationCanceledException) { Report("Operation cancelled. Current preparation is retained.", PlanNoticeKind.Info); return new(TradingPlanWriteStatus.Cancelled); }
        catch (Exception) { ObserveWriteFailure(TradingPlanWriteStatus.StorageFailure); Report("The transition could not be verified. Current preparation is retained.", PlanNoticeKind.Error); return new(TradingPlanWriteStatus.StorageFailure); }
        finally { End(); }
    }
    internal static bool SameContent(TradingPlanContent first, TradingPlanContent second) =>
        System.Text.Json.JsonSerializer.Serialize(first) == System.Text.Json.JsonSerializer.Serialize(second);
    private static bool SamePreparation(TradingPlanContent first, TradingPlanContent second)
    {
        var copy = new TradingPlan(new(Guid.NewGuid(), new(2026, 1, 1)), first, DateTimeOffset.UnixEpoch);
        return !copy.EditDraft(copy.Version, second, copy.UpdatedAtUtc);
    }
}
