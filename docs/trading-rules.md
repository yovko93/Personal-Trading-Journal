# Trading Rules — contracts, persistence and assessments

## Using Rules

Under **Planning → Rules**, search the rule name or the optional criterion. Matching ignores case, including Cyrillic. Results keep their original numbers. Clear the search before dragging or pressing **Alt+Up/Down**. Use **Page titles** to manage headings separately. **Ctrl+S** saves the active editor.

Saving unchanged text, including changes to surrounding whitespace, keeps the same revision. Editing the definition creates a revision. Deleting a rule removes it from the active list. Ready plans and existing assessments keep their saved definitions. If a concurrent change prevents a save, copy any draft text you want to keep before refreshing. A cancelled write may have committed. Refresh to verify the result before retrying.

In **Trading Plan**, use **Load Rules** to check existing links. The picker supports up to 1,000 active global rules. Existing links are checked by ID even above that limit. **Open rule** shows the current card. **Back to Trading Plan** rechecks the links and flags changes or deletions while retaining your draft. Update affected references explicitly.

### Assessing a trade or day

- Choose **Assess trade rules…** in Trade Details for a saved trade or **Assess day rules…** in Daily Review for the selected New York date and account scope. Check the target before saving.
- For a manual assessment, choose the outcome, explain it and supply the requested evidence or reason. Use **Open exact target / correction** to correct an earlier assessment. Period Review summarizes recorded results.
- The selector and confirmation show a short rule ID to distinguish identical names across pages. Cancelling **Check settings…** or applying unchanged settings keeps the current evidence page available. If you confirm discarding a manual draft, its selections are cleared.
- Under **Check settings…**, choose **Manual only** or set a maximum loss per closed trade or New York day. Choose gross or net with all costs required. Enter a three-letter currency and a nonnegative amount. Both `5,5` and `5.5` mean five and a half. Enter one thousand as `1000`. The app warns that `1,000` and `1.000` mean one. Verify the parsed amount before applying a change across accounts. A change creates a revision and can affect linked drafts.
- **Run checks** evaluates applicable configured rules for the target. Free text is never interpreted as a formula. A loss equal to the limit is within it. Missing required costs or incompatible currencies cannot produce a pass. Repeating an unchanged check does not duplicate its result.

The dated sections below record earlier releases. Use the instructions above for current navigation and controls.

## Verifying title writes

If a title create, edit or delete succeeds but the saved list cannot be reloaded, Rules keeps the editor contents and asks you to **Refresh**. A write error or cancellation can also happen after the database commits, so it requires the same verification. Save title and Delete are disabled until a full Rules load successfully reads the saved titles. Closing the editor, leaving Rules, or a failed Refresh leaves the guard in place.

Refresh preserves the existing discard confirmation for an open draft and closes the editor after a successful reload. Review the saved list, then reopen the editor if a change is still needed. A confirmed version conflict retains its existing conflict message and draft. Verified writes keep their five-second success feedback.

### Verification

The duplicate-create regression first ran against the original ViewModel. It found two persisted titles with the same name and different IDs after one create committed, readback failed, and Save was invoked again. With the guard, the same sequence produces one title and one store write attempt before Refresh.

The Release build completed in 35.80 seconds with zero warnings and errors. The focused run passed 94 Desktop Rules cases and two title storage and portability cases, with zero failures and the existing Rules quarantine as the sole skip. Coverage includes write failure before commit, exception and cancellation after commit, edit and delete readback failure, guarded direct command invocation, a definitive conflict, editor closure, navigation, failed Refresh, and recovery after a successful Refresh. Existing controlled-clock cases verify the five-second feedback.

The complete local Release gate finished in **15m 59.16s** with **5,569 passed, 0 failed and 1 skipped**, exit 0. The partitions passed 153 exclusive WPF, 581 Domain, 1,021 Application, 1,665 Infrastructure and 2,149 parallel Desktop cases. The only skip was the existing Rules quarantine, `RulesViewTests.CompiledThemesNarrowHighDpiBindingsValidationHistoryAndWindowClose`. The gate summary and top-level TRX files are under `TestResults/RuleTitleWriteGuard/gate/release-20261207-194123-c4dad28afd7c49e0a69094ad00814096/`.

Results are under `TestResults/RuleTitleWriteGuard/`. The original failure is retained in `reproduction/original-duplicate.trx`. The passing focused results are `focused-desktop/rules-desktop.trx` and `focused-storage/rules-storage.trx`.

### Changed files

- `README.md`
- `docs/trading-rules.md`
- `src/PersonalTradingJournal.Desktop/ViewModels/Rules/RulesViewModel.Titles.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Rules/RulesViewModel.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RuleTitleTests.cs`

## Title spacing

Create rule, Modify title, Refresh and the conditional Cancel operation share an upper-right toolbar. Saved titles are centered across the content width below the toolbar, with six DIP before a nonempty list and eight DIP between titles. Long titles and the toolbar can wrap independently. The feedback row collapses when empty. Rule-row and title-editor actions stay with their respective forms.

## Compact saved titles — 5 December 2026

Release verification completed: **zero build warnings/errors; 515 distinct focused passes; complete gate 5,570 passed, 0 failed and the one unchanged Rules quarantine skip; exit 0; 14m 09.53s**. Compiled Light/Dark normal/narrow high-DPI renders were inspected. Physical UI/screen-reader acceptance and matching hosted CI remain unverified. [Exact evidence and changed files](desktop-ui.md#rules-instruments-and-mistakes-refinement--5-december-2026).

Saved page titles now have a consistent eight-DIP gap, replacing each title's four-DIP top / twenty-DIP bottom margins. The first container and every title itself have zero outer margin; only later containers receive the gap. This removes extra space above the first title and between the last title and the action buttons. Centering, 24-DIP font, natural wrapping, saved order, title editing and five-second feedback are unchanged.

The existing isolated compiled title test measures the first origin, exact inter-title gap and final-title/action boundary, with and without feedback, in Light/Dark at 1000 DIP/96 DPI and 360 DIP/240 DPI. Verification and the complete changed-file inventory are recorded in [the current UI evidence](desktop-ui.md#rules-instruments-and-mistakes-refinement--5-december-2026). The original Rules quarantine remains unchanged; offscreen renders do not establish physical/screen-reader acceptance.

## Title editor refinement — 4 December 2026

Started on clean `develop`, HEAD `bda113553bc0bfec3843eb48f1e1ec0411b685c9`. All database and image fixtures are synthetic; no production journal or Git writes are involved.

This update supersedes the older 500-character authoring limit and keep-open-on-save behavior below. Save title / Cancel use the Rule form's eight-DIP action spacing; each saved title's Edit / Delete pair uses the Rule row's six-DIP spacing. Existing semantic styles and alignment remain intact.

New or edited title names must contain non-whitespace text and be at most **100 characters**. The text field, ViewModel save validation and persistence store enforce that authoring limit. Existing longer titles are still read and displayed in full, including when loaded into the editor; an attempted Save explains the limit and retains the draft until the user deliberately shortens it. The storage schema and backup/restore capacity remain unchanged so old names are never silently truncated, rewritten or rejected during restore.

A verified successful create/edit closes Modify title, clears the draft and returns logical focus to **Modify title** through the existing loaded-view focus handler. Editing a saved title reopens the form. Validation, write conflict, write error or unverified readback leaves the editor and entered text open with actionable feedback. The existing five-second success timer is preserved. Delete behavior, Rule data and assessments are unchanged.

Focused tests cover 99/100/101-character boundaries, whitespace, create/edit, persistence validation, write failures/conflicts, closure, controlled-clock success expiry, and legacy names through complete backup/restore and logical export. The compiled WPF check covers action geometry, unchanged semantic styles, the field limit, retained invalid text and logical focus after create/edit at Light/Dark 1000 DIP/96 DPI and 360 DIP/240 DPI. Final Release build passed with **zero warnings/errors in 9.58 seconds** (`build-final.log`). Focused Rules checks passed **89 cases, zero failed, with the unchanged single quarantine skip** in 26 seconds (`focused-final/`); the two store/backup tests passed in 10 seconds (`focused-store/`). The initial focused run passed 88 cases and exposed one new layout-fixture selector error: it included nested button-template grids rather than only saved-title rows. The selector now verifies exactly two title rows and their real button gaps; no assertion, deadline or quarantine was weakened. Four compiled title-editor renders were inspected in Light/Dark at both sizes: spacing, wrapping and button visibility are readable. The complete `pwsh -File scripts/Test-Release.ps1` gate ran once after focused checks passed: **5,581 passed, 0 failed, 1 skipped; exit 0; 14m 06.90s**. Run: `release-20261204-213853-ac13f065ad3e45e0b591873bbad28af4`. Top-level passes: 152 exclusive WPF, 589 Domain, 1,034 Application, 1,658 Infrastructure and 2,148 parallel Desktop. The 5,582 top-level identities are unique across the exact complementary partitions; child results are not added to these totals. The 11 additional passing cases are ten new ViewModel cases and one new store case. The sole skip remains exactly `RulesViewTests.CompiledThemesNarrowHighDpiBindingsValidationHistoryAndWindowClose`; its declaration, scheduling, watchdogs and quarantine policy are unchanged. No gate failures occurred; this does not establish a fix for unexplained historical failures. The local gate finished within 20 minutes; hosted timing for this resulting tree is not verified. See `release.log`, `release-timing.json`, `tested-source.json`, and the run's `summary.json`/TRX files. Evidence is under `TestResults/RuleTitleRefinement/`. Physical mouse/keyboard, screen-reader speech and matching hosted CI remain unverified; compiled renders and logical focus checks are not live acceptance.

Changed files:

- `README.md`
- `docs/trading-rules.md`
- `src/PersonalTradingJournal.Application/Rules/IRuleTitleStore.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Rules/RulesViewModel.Titles.cs`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml`
- `src/PersonalTradingJournal.Infrastructure/Rules/RuleTitleStore.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RuleTitleTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewTests.Titles.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Backups/RuleTitlePortabilityTests.cs`

## Collapsing feedback and message lifetimes — 4 December 2026

This section supersedes the earlier reserved-feedback-height and success-only expiry behavior below. The feedback row has `Height="Auto"` and no `MinHeight`. When its only child is collapsed, its actual height is zero and the stacked titles start at the top of the scrollable content. Visible feedback retains a 74-DIP minimum box plus its existing 12-DIP bottom spacing; longer messages wrap and expand. The Rule drop regression now measures the exact feedback-row height delta while retaining row identity, persisted order, focus and both scroll-offset assertions. It no longer expects a permanently reserved header.

Every Rules feedback path was audited:

| Paths | Lifetime / resolution |
| --- | --- |
| Explicit Refresh; verified Rule/title create, edit, delete; successful Rule reorder | Success, five seconds from the latest message. No success on activation or ordinary selection. |
| Rule Cancel; title editor Cancel; declined Rule/title Delete; declined navigation/discard; corrected Rule validation | Information, five seconds. Identical repeated text receives a new timer too. |
| Loading, Rule saving/deleting, Rule create/edit instructions, title create/edit instructions | Active instructions, cleared or replaced at completion or when the form closes. They do not expire halfway through an active operation. |
| Explicit read cancellation, uncommitted Rule-save cancellation, canceled move with verified persisted-order readback | Information, five seconds. The selected data/draft is retained according to the existing workflow. |
| Validation failures, authoring conflicts, missing Rule/state, storage/readback errors, failed order verification | Actionable Error, retained until corrected, replaced by an explicit action, or dismissed through the existing form/navigation path. |
| Rule save committed but verification canceled; title cancellation with unverified saved state | Actionable Error requiring refresh, retained instead of timing away uncertainty. |

Every replacement cancels the previous timer; identity checks prevent a delayed old expiry from clearing a newer message. Deactivation cancels feedback and suppresses messages from a late write completion in the hidden workspace. Activation restores normal feedback without showing initial-load success. No polling, retries, deadlines, persistence or quarantine policy changed.

Controlled-clock tests cover previously persistent informational actions, identical consecutive messages, corrected validation versus retained errors, title cancellation/deletion, active loading instructions, canceled loads, deactivation and late write completion. The compiled WPF check asserts zero hidden-row height, normal visible spacing, near-top title placement after expiry, exact saved title order, wrapping and stacking in Light/Dark at 1000 DIP/96 DPI and 360 DIP/240 DPI. The fixture uses a WPF dispatcher synchronization context for bound async Refresh, and inspects current title containers after immutable snapshot replacement. These fixture corrections retain the behavioral assertions.

Release build passed with **zero warnings/errors in 8.15 seconds**. Final focused Rules checks passed **79 tests with zero failures and the unchanged single quarantine skip** in 18 seconds (`acceptance-focused/*.trx`). Earlier focused runs exposed a missing WPF synchronization context in the expanded bound-Refresh fixture, then a stale visual-container reference after Refresh; both fixture defects were corrected while retaining the geometry, binding and order assertions. The prior title-feature gate's nine failures remain historical unresolved evidence; this change does not claim their underlying cause fixed. The complete `pwsh -File scripts/Test-Release.ps1` gate ran once after focused checks: **5,570 passed, 0 failed, 1 skipped; exit 0; 14m 10.83s**. Run: `release-20261204-193046-8a61552358dc4ef0a172211f69f75db1`. Passes: 152 exclusive WPF, 589 Domain, 1,034 Application, 1,657 Infrastructure and 2,138 parallel Desktop. The sole skip remains `RulesViewTests.CompiledThemesNarrowHighDpiBindingsValidationHistoryAndWindowClose`; its quarantine declaration and policy are unchanged. Child counts are not added to these top-level totals. Evidence: `release.log`, `release-timing.json`, and the run's `summary.json`/TRX files.

The exact nine failed top-level cases from the previous gate were matched by VSTest test ID and full parameterized name against this gate and all nine **passed**: four Session Brief composition parameters, two Review Preparation parameters, Breakdown table, Breakdown accessibility and Tradovate bound preview. No recurrence was observed, so no additional correction or repeated gate was used. The passing result does not establish a cause or fix for the earlier timeout/abort boundaries. Comparison evidence is `TestResults/RulesFeedbackLayout/prior-failure-comparison.json`. The complete local gate now passes within 20 minutes; hosted timing for this resulting tree remains unverified.

The eight hidden/visible Light/Dark renders at 1000 DIP/96 DPI and 360 DIP/240 DPI were inspected. The hidden feedback row measures zero height, and the title-list origin is at the top; visible feedback preserves normal spacing, readable wrapping and the saved stacked order. Evidence is under `TestResults/RulesFeedbackLayout/` (`renders/`, `build-final.log`, `acceptance-focused/`). Physical mouse/keyboard, focus-restoration and screen-reader speech remain pending; compiled/offscreen checks are not native acceptance.


## Saved page titles and feedback — 4 December 2026

This current contract supersedes the historical static-motto, ten-second feedback and quiet-successful-move descriptions retained below.

The fixed Bulgarian motto has been removed. **Modify title**, beside **Create rule**, opens one optional title-name field and the saved list. **Save title** appends a new title; **Edit** loads a saved title into that same field, preserving its place; **Delete** removes only that title after confirmation. Titles appear centered, stacked in saved creation order, with the previous heading font and theme styling. Names wrap at narrow widths and are limited to 500 characters. Titles are independent of Rules, Rule ordering, revisions and assessments.

The additive `AddRuleTitles` migration creates `RuleTitles` with independent identity, position and optimistic version checks. It seeds no motto and modifies no existing Rule. Complete SQLite backups contain titles automatically. Restore accepts supported previous backups through `AddSetupExamples` and migrates them with an empty title list; it does not fabricate titles. Setup-image inventory now checks migration presence rather than only the last migration name, preserving existing image backup/restore behavior. Logical export version **23** adds the ordered `ruleTitles` metadata table; it is an export, not a restorable backup. The complete backup archive format remains version 1.

Automatic activation and ordinary Rule selection produce no success box. Explicit **Refresh**, verified Rule/title create/edit/delete, and successful Rule moves show success for **five seconds**. A later message replaces the earlier one and owns a fresh five-second timer; old expiry cannot clear it. Errors and validation remain visible through their existing resolution path. Navigation clears pending feedback. The feedback area reserves its normal height to prevent reorder success from shifting the list under the pointer; longer error text can expand naturally.

**Cancel** is visible in both new and existing Rule forms, uses the shared neutral Cancel style, and asks the existing discard guard when fields are dirty. Confirmed cancellation closes the form and clears the draft without a write. Focus returns to the selected Rule's Edit action or Create rule; title editor focus returns to Modify title. Hidden title fields cannot take Rule-editor focus.

Release build passed with **zero warnings/errors** (pre-gate build: **5.43 seconds**). Focused verification covered **508 distinct passing cases and the existing Rules quarantine skip**: 14 Domain, 58 Application, 103 Desktop, and 333 Infrastructure cases. The broad `acceptance-focused` run had 332 Infrastructure passes and one fixture-clock failure; `portability-final` reran that corrected case and passed. These are combined distinct-case results, not a claim that the earlier run was all green. Earlier iterations also exposed and corrected draft cancellation reopening, reorder feedback shifting the list, exact migration/index/export expectations, and restore handling of the new latest schema. The quarantine remains the exact original one-test skip; no new test is skipped.

Light/Dark compiled renders were inspected at **1000 DIP / 96 DPI** and **360 DIP / 240 DPI**, covering centered title display, title editing/list actions and visible Create-rule Cancel. The new isolated layout test passed, and the existing drop-transition checks retained their original row, focus, scroll and coordinate assertions. The clock tests use controlled time with no sleeps. Synthetic title tests exercise optimistic conflicts, restart/readback, preservation of a saved Rule, complete archive restore, logical export, and restoring supported pre-title backups with an empty title list. Evidence is under `TestResults/RuleTitles/` (`renders/`, `acceptance-focused/`, `portability-final/`, `build.log`).

The first complete gate (`release-20261204-135928-2a6b2da5254c4004b93a647aa1c5ed1b`) finished **5,560 passed, 4 failed, 1 existing Rules skip; exit 1; 14m 58.38s**. Failures were `JournalDatabaseInitializerTests.InitializeAsyncCreatesMigratedUsableEmptyDatabase`, `InitializeAsyncIsIdempotent`, and `SqlitePersistenceIntegrityTests.ModelContainsOnlyTheIntendedBusinessUniqueIndexes` / `ModelContainsExactlyExpectedRecordsWithDomainOwnedIdentifiers`. The initializer expected lists/count omitted the new migration; the model guards omitted the new entity/index. These exact guards now include the approved additions. Review also aligned the title's manually assigned identity with `ValueGeneratedNever` in the model and snapshot. No assertion was broadened or removed.

The first correction run passed 13/14; its remaining idempotency assertion still expected 33 migration-history rows instead of 34 and was corrected. Final correction verification passed **33 Desktop + 14 Infrastructure tests, zero failed/skipped**, including initializer, integrity, title portability and an unsaved-title → already-selected-Rule Edit guard. Evidence: `schema-final/`, `corrections-final/`; final Release build **zero warnings/errors, 21.99 seconds** (`build-final.log`). The final complete gate finished after those corrections: **5,556 passed, 9 failed, 1 skipped; exit 1; 22m 23.14s**. Run: `release-20261204-141749-34b11fb76d9a4051906c1fe7d9b0671b`. Exclusive WPF passed 152/152; Domain 589/589; Application 1,034/1,034; Infrastructure 1,657/1,657. Parallel Desktop finished 2,124 passed, 9 failed, and the original Rules skip (2,134 total). Rules-namespace cases had no failures; the sole skip is still `RulesViewTests.CompiledThemesNarrowHighDpiBindingsValidationHistoryAndWindowClose`. The quarantine's underlying CLR cause has not been fixed. The final local gate exceeded the hosted 20-minute Test-step budget by 2m 23.14s; hosted timing for this tree remains unverified. Failure propagation, watchdogs, scheduling and quarantine policy are unchanged. No unchanged full-gate retry was used.

The nine top-level failures correspond to five isolated child runs, not nine independently observed hangs:

| Parent group | Failed parent cases | Observed boundary |
| --- | ---: | --- |
| Session Brief composition | 4 | Shared `brief-composition-20261204-143045-5acfbcf03bb5410cb84b4995a8cc9e9b`: 30-second inactivity watchdog, dump and aborted host. Sequence records only Dark / 1000×850 / 240 DPI as started and incomplete; child TRX has zero completed cases. Last phase entered `vm.SaveAsync()` through the dispatcher pump. |
| Review Preparation | 2 | Shared `review-preparation-20261204-143256-0c337589fe7a4e3b95ae91ceb8961d48`: 30-second inactivity watchdog and aborted host. Sequence records width 980 / 96 DPI as started and incomplete. |
| Breakdown table | 1 | `breakdown-table-20261204-143507-6b3d1aa2cee747d6bbec2c3555fa5f0a`: `Calendar STA timed out in phase 'test action'`; STA remained alive at the recorded 30-second boundary. |
| Breakdown accessibility | 1 | `breakdown-accessibility-20261204-143719-af2b99323cb743ff8f33bb9de1f5ffb2`: STA timeout propagated through its isolated child. |
| Tradovate bound preview | 1 | `tradovate-bound-preview-20261204-143906-0b6dbfe879df4ee7b591a59257ef0133`: inactivity watchdog, dump and aborted host; retained STA log reached `test action`. |

These observations establish timeout/abort boundaries, not root causes or deadlocks. No dump-stack diagnosis or causal link to Rules is claimed. They are not labeled pre-existing or environmental. Release acceptance remains blocked by these failures and the elapsed-time limit; no assertions, skips or deadlines were changed to obtain a pass. Exact failed identities are listed at the end of this guide. Final evidence is in `TestResults/RuleTitles/release-final.log`, `release-final-timing.json`, and the run's `summary.json`, parent/child TRX, output, phase logs and retained dump artifacts. Earlier logs and TRX remain retained. Physical mouse/keyboard and focus-restoration acceptance, screen-reader speech, and hosted CI for this tree remain pending. Offscreen render inspection is not native UI acceptance. No production journal or production-data repair was used.


The current Calendar day dialog omits the **Assess day Rules…** button. The Rules catalog, historical assessments and stored review evidence remain available through their existing paths. Earlier assessment entry points and validation below are historical. See [Calendar day details](trading-calendar.md#selected-day-read-path-and-modal-m134-and-refinements).

## PR #21 — Owned assessment close coordination (14 October 2026)

Started from clean `develop`, HEAD `5d345b64edeafdf8a4b36bf6f2f79dc1c80a1de2`. All verification uses synthetic fixtures; no production data, provider calls, persistence/schema changes or Git writes.

### Finding, reproduction and correction

The committed assessment dialog's ancestor `Closing` subscriber accepted its own discard guard and immediately called `window.Close()`. MainWindow's later Calendar guard could still veto. Merely moving that guard earlier would be unsafe too: `TryCloseDayDialog` released the inline Journal when it accepted, even if another guard later declined. A queued dispatcher callback cannot establish the final close result.

A controlled replay of HEAD's `WpfRuleAssessmentDialog` against the new real-window regression reproduced **six failures**, not a hypothetical event-order issue: MainWindow/Day Performance remained visible while the assessment became invisible after Trade-work, declined-Journal, or later-subscriber vetoes. The replay retained the new coordinator/test so it specifically isolates the premature assessment handler. Evidence: `artifacts/pr21-original-handler`, child `calendar-owner-close.trx` and bounded `wpf-interactions.log`; the other nine child cases passed. The outer ten selected theory cases propagate that one child result and must not be counted as ten distinct defects.

Closing now uses a dispatcher-local, attempt-scoped prepare/commit coordinator. Day Performance prepares its own closing subscribers and guards when its main owner closes. Assessment and Calendar consent are non-destructive and memoized only for that attempt, so the same dirty editor is not prompted twice through two ancestors. Only after every subscriber and ViewModel guard accepts are the assessment and Day Performance explicitly closed, ending both nested modal frames before WPF destroys owned HWNDs. Inline state is released only in the accepted phase. Vetoed/reentrant attempts discard consent, not editor state. The existing public ViewModel close methods keep their prior consent-plus-cleanup behavior for direct callers; navigation guards are unchanged.

For an owner without the final-close coordination hook, the assessment fails closed with an actionable “close assessments first” message. Waiting until a generic owner's `Closed` event was experimentally too late to end its already-destroyed owned modal frame; that approach is not used. The existing generic-owner WPF fixture now exercises the same final-close hook as the real hosts, without removing its assertions. The new regression uses actual `MainWindow`, `CalendarDayDialogWindow.ShowDialog`, and `WpfRuleAssessmentDialog.ShowTarget`, not just ViewModel calls. Its harness accounts for `EnterThreadModal` firing only for the outermost frame and disposes UI-bound fixtures on their STA; no deadline, retry, skip or concurrency changes.

### Acceptance evidence

| Scenario | Automated result / evidence | Remaining live check |
|---|---|---|
| MainWindow and Day close with assessment consent but inline Trade work veto | Passed; all three windows remain visible, explanation/evidence/selection retained, editor remains usable | Native mouse close with the runner-independent user desktop |
| MainWindow and Day close with assessment consent but declined Journal discard | Passed; both drafts and selected day survive, no writes | Real confirmation-dialog focus restoration |
| Assessment veto; late ancestor `Closing` subscriber veto | Passed; even previously granted Journal consent does not release its state | None beyond manual close smoke check |
| Accepted close after a veto | Passed; one prompt per dirty editor for the new attempt, both modal frames return, zero assessment/Journal writes | Application exit smoke check |
| Direct assessment X/Close command | Passed; veto retains draft; acceptance closes only assessment, leaving Day and Journal open | Keyboard Escape smoke check; existing compiled dialog binds Escape to this same path |
| Clean Calendar and standalone Journal close guards | Passed in existing real MainWindow tests | No new live acceptance claimed |
| Focus / deactivation | Logical focus remains usable in the assessment; post-veto evidence and command state remain available even after draining deferred dispatcher work | Actual keyboard activation on another desktop/session is not inferred from logical focus |

Focused navigation/assessment Release tests: **221/221 passed**, zero failures/skips, including **15/15** Calendar owner-close cases (ten new cases). Artifacts: `artifacts/pr21-final-focused`. Release build **0 warnings/errors**; EF model consistency (in-memory design-time context) and tracked/new-file whitespace checks passed.

**Final complete Release gate: 4,055/4,055 passed, zero failures/skips**, using `pwsh -File scripts/Test-Release.ps1 -ResultsDirectory artifacts/pr21-release`. Domain **490**, Application **753**, Infrastructure **1,251**, Desktop **1,561** (88 exclusive WPF + 1,473 parallel). Gate wall time **320.031 s**. Calendar native **87/87**, **67.686 s / 52.314 s headroom** under its unchanged 120-second deadline. Journal editor child **9.655 s**; the owner-close child passed all **15/15** under competing load in **27.898 s / 32.102 s headroom** under its unchanged 60-second deadline. No Calendar/Journal timeout or assertion failure in this final gate. No assertions, retries, skips, deadlines or concurrency settings changed. Raw summary/TRX/supervisor logs: `artifacts/pr21-release/release-20261014-155018-cf6e69cbf7d44d8fbd38ee3594a5d2f0`.

Exact files changed: `README.md`; `docs/trading-rules.md`; `src/PersonalTradingJournal.Desktop/Dialogs/WindowCloseAttempt.cs` (new); `src/PersonalTradingJournal.Desktop/Dialogs/WpfRuleAssessmentDialog.cs`; `src/PersonalTradingJournal.Desktop/MainWindow.xaml.cs`; `src/PersonalTradingJournal.Desktop/ViewModels/MainWindowViewModel.cs`; `src/PersonalTradingJournal.Desktop/ViewModels/Calendar/CalendarViewModel.InlineTrade.cs`; `src/PersonalTradingJournal.Desktop/ViewModels/Calendar/CalendarViewModel.InlineJournal.cs`; `src/PersonalTradingJournal.Desktop/ViewModels/Rules/RuleAssessmentViewModel.cs`; `src/PersonalTradingJournal.Desktop/Views/Calendar/CalendarDayDialogWindow.xaml.cs`; `src/PersonalTradingJournal.Desktop/Views/Calendar/CalendarDayDialogWindow.Chrome.cs`; `tests/PersonalTradingJournal.Desktop.Tests/Navigation/AssessmentOwnerCloseTests.cs` (new); `tests/PersonalTradingJournal.Desktop.Tests/Rules/ManualAssessmentViewTests.cs`.

These changes are uncommitted, so no GitHub Actions run can verify their exact resulting commit yet. Local automated WPF windows are not manual/live interaction or matching CI acceptance. Forced process termination/OS shutdown cannot provide an interactive discard guarantee. The safe manual follow-up is to use an isolated synthetic journal, keep both drafts dirty, decline each owner-close confirmation in turn, verify focus and text, then accept and reopen the app; do not use the production journal for this check.

## M18.6 — Rules & Violations acceptance — 14 October 2026

This is the current acceptance record; earlier dated sections below are historical implementation reports. Started with a **clean `develop` worktree at `0f3905e28438bfa3c977f628a10ba069b0247486`**, including the committed Accounts Edit-menu and Current Balance changes. The audit uses synthetic fixtures and the explicitly isolated `artifacts/rules-drag-live/isolated` app directory. No production journal or AI provider is accessed. Rules and assessments remain outside Daily Review, AI evidence packets, prompts and saved analyses; this task adds no such integration.

### Latest scheduled Release gate — 14 October 2026

Starting on clean `develop` **`7323f8da6b07ed118897ab42a7e102a1d0b3cef8`**, the prior fixture optimization and all Rules work were preserved. Controlled Calendar/Journal overlap with and without Infrastructure showed slower owner creation and Journal layout/render work under load, plus a separate 28.901-second dispatcher-drain outlier. This is cumulative resource sensitivity, not evidence that the final action in a timed-out child hung. [Full workload measurements, chronology and scheduling rationale](ci-wpf-tests.md#m186--resource-aware-complete-release-gate-14-october-2026).

The supported complete gate is now **`pwsh -File scripts/Test-Release.ps1`** after a Release build, and GitHub Actions calls that exact script. Calendar native and Journal editor tests run in one exclusive WPF phase; the complementary remainder runs in parallel across all four test projects. Every existing test is retained, as are assertions, child/operation/inactivity deadlines, isolated-process cleanup, native STA reentry protections and explicit concurrency tests. Only incidental resource overlap changes; no product or Rules semantics change.

**Final complete Release gate: 4,045/4,045 passed, zero failures/skips** — Domain **490**, Application **753**, Infrastructure **1,251**, Desktop **1,551**. Exclusive phase 88/88; parallel remainder 3,957/3,957. Comparing TRX names retains all previous 4,044 cases and adds only the scheduling regression. Scheduled focused **90/90** also passed, including the existing explicit nested-dispatcher concurrency regression. Final native **87/87 in 69.989 s**, **50.011 s headroom**; Journal **7.203 s test duration**, **22.797 s margin to its unchanged 30-second inactivity deadline** (child wall 10.158 s). Full gate elapsed **304.990 s**, within CI's unchanged ten-minute step bound. Grid **36/36 in 29.518 s**. Raw results: `artifacts/m145-load/m186b-release-gate/release-20261014-145955-6dcd76ee3ce149bc9a943cf2f903022f`.

Release build **0 warnings/errors**, EF model consistency and whitespace passed. **The local automated deadline gate is green under the new scheduling. M18.6 live and matching-CI acceptance remain open.** The unrestricted all-overlap command's earlier failures remain documented below; no universal timing guarantee or exact OS cause for the drain outlier is claimed. These ten changed files are uncommitted, so no CI run covers the exact resulting tree. No production journal, provider, Git writes or M19 work.

Exact files: `.github/workflows/ci.yml`; new `scripts/Test-Release.ps1`; `tests/PersonalTradingJournal.Desktop.Tests/Calendar/CalendarDayModalTests.cs`; `tests/PersonalTradingJournal.Desktop.Tests/Calendar/CalendarDayPerformanceChartTests.cs`; `tests/PersonalTradingJournal.Desktop.Tests/Journals/JournalViewTests.cs`; new `tests/PersonalTradingJournal.Desktop.Tests/TestDoubles/ExclusiveWpfCollection.cs`; new `tests/PersonalTradingJournal.Desktop.Tests/TestDoubles/ReleaseSchedulingTests.cs`; `README.md`; `docs/ci-wpf-tests.md`; `docs/trading-rules.md`.

### Prior full-load follow-up — 14 October 2026

The follow-up started on clean `develop` **`1d99a7a5570bad2ebeb853d04edfd32839187b6e`**, preserving the committed acceptance record below. It changes no Rules/product behavior or schema. [Full timing chronology and exact test changes](ci-wpf-tests.md#m186--calendar-aggregate-deadline-and-repeated-fixture-setup-14-october-2026): the same native child alone passed **87/87 in 82.946 s**; two controlled competing-load baselines exhausted 120 s after 80 and 83 actions. Detailed phase timing identifies cumulative native creation/layout/interaction cost, not one stalled action. Repeated backup-fixture migration setup was independently measured at **188.560 aggregate seconds / 233 fixtures**.

The narrow test correction creates one empty, freshly migrated SQLite snapshot and clones an independent database for each current-schema backup/preflight/restore/export fixture. Normal initialization/reconciliation still runs on each; dedicated migration tests and explicit concurrent tests remain unchanged. No shared mutable data or database connections, global serialization, skips, retries, sleeps or deadline changes. New concurrent-isolation/overwrite regressions **2/2 passed**. Identical competing workload plus those tests **305/305 passed**; native **87/87 in 118.188 s**, only **1.812 s** headroom; measured setup **68.914 aggregate s / 239 calls**. This improvement is insufficient to claim the timeout fixed.

**Prior complete parallel Release: 3,957 passed / 87 failed / zero skipped (4,044 total)**, `artifacts/m145-load/m186a-final-full`. Domain **490**, Application **753**, Infrastructure **1,251** passed; Desktop **1,463 passed / 87 failed**. Calendar completed **85/86 actions** before the unchanged **120-second** limit; 86 failures propagate that child result. Its last action began only **0.308 s** before termination; longest completed action **3.624 s**, scheduled dispatcher wait sum **0.13 s**, no individual action or chart-focus failure. The separate Journal compiled-editor child hit its existing **30-second inactivity limit** while progressing through measure/layout/bitmap phases. **Calendar headroom: none; automated acceptance was open at this point.** No unchanged full run was repeated to select a green result. The scheduled gate above supersedes this as the latest result, without erasing the failed stress run.

Release build **0 warnings/errors**, EF consistency (in-memory design-time context) and whitespace checks passed. No new live interaction or matching GitHub Actions result is claimed for the eight uncommitted files. Live checklist/previous CI query below remain open; no production access, provider calls, Git writes, Daily Review integration or M19 work.

Exact changed files in this follow-up: `README.md`; `docs/ci-wpf-tests.md`; `docs/trading-rules.md`; `tests/PersonalTradingJournal.Desktop.Tests/Calendar/CalendarDayModalWindowTests.cs`; `tests/PersonalTradingJournal.Infrastructure.Tests/Backups/BackupArchiveTests.cs`; new `tests/PersonalTradingJournal.Infrastructure.Tests/Backups/MigratedBackupTestDatabase.cs`; new `tests/PersonalTradingJournal.Infrastructure.Tests/Backups/MigratedBackupTestDatabaseTests.cs`; new `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/SyntheticFixtureTiming.cs`.

### Scope and observed evidence

| Scenario | Automated result and evidence | Live / remaining gate |
| --- | --- | --- |
| Complete resource-aware Release gate / native deadlines (latest follow-up) | **Passed: 4,045/4,045, zero failures/skips.** All 4,044 previous test names retained plus one scheduling regression. Calendar/Journal run first without incidental competitors, then all remaining cases run in parallel. Native 69.989 s / 50.011 s headroom; Journal test 7.203 s / 22.797 s margin. Assertions, deadlines and explicit concurrency tests unchanged. | Local automated gate is green under this scheduling; live and matching CI remain unverified. The old all-overlap stress failure is not claimed fixed. |
| Global Rule create/edit/delete | Passed: `RulesSqliteTests`, `RulesViewModelTests`, `GlobalRuleCatalogTests`. Required Rule text, optional empty Criterion, exact readback, fresh-service restart, stale edits retaining fields, confirmation/cancellation, retained immutable text and delete/assessment races. New catalog entries remain manual-only; prose edits preserve existing typed conditions. | Actual create/edit/delete clicks remain unverified. |
| Persistent drag and keyboard order | Passed: `RulesOrderTests`, `RulesSqliteTests`, `TradingRulePersistenceTests.LegacyOrderMigrationMoveRestartAndProseEditKeepDensePositionsAndRevisions`. Atomic version checks, first/last/no-op moves, rollback, Refresh/re-entry/restart and display numbering. | Real mouse dragging is **blocked** by helper capture failure described below. |
| Smooth drop transition | Passed: `RulesDragPerformanceTests`, `RulesDropTransitionTests`. Pointer movement does not read/write/reset the catalog; pending write/readback retains the lift; verified drop uses one Move/no Reset, retaining cards, focus and page/inner-text offsets. No-op has no read/write; conflict/failure/cancellation clears visuals and retains actual order. | Compiled WPF geometry and connected-window focus are not a physical mouse observation. |
| Manual Trade/day assessments and corrections | Passed: `ManualAssessmentEntryTests`, `RuleAssessmentViewModelTests`, `ManualAssessmentSqliteTests`, `TradingRulePersistenceTests`. Exact Trade/Account or explicit aggregate New York day; all three outcomes, confirmation, evidence sufficiency, appended corrections, frozen rule revision, restart and unavailable-source history. Not assessed remains absence. | Actual Trade Details / Day Performance dialog workflow remains unverified. |
| Explicit automatic checks | Passed: `AutomaticRuleCalculatorTests`, `AutomaticRuleViewModelTests`, automatic SQLite cases in `TradingRulePersistenceTests`. Only explicit Run checks; typed closed-Trade/day loss capability, strict threshold/equality, Gross versus strict Net, separate currencies, exact/aggregate targets, repeated-evidence idempotency and coexistence with manual history. | Existing typed Rules are test-seeded: the simplified catalog intentionally has no threshold authoring controls. Live Run checks remains unverified. |
| Cannot evaluate and operational failures | Passed: absent/ambiguous lifecycle, empty day, open/partial exclusion, unknown costs and missing strict Net yield explicit coverage. Overflow/storage/limit/conflict errors do not become an invented pass or recorded Cannot evaluate. Midnight and both New York DST transitions retain closure-date attribution. | Live error announcements and screen-reader reading remain open. |
| Concurrency and unsaved-work protection | Passed: competing rule/reorder/assessment writers, source/rule changes before automatic commit, atomic cancellation and injected rollback; dirty editor/dialog switch, navigation and owner-close veto retain fields. Existing deadlines and concurrency bounds unchanged. | Human keyboard/focus/close-guard walkthrough remains open. |
| Backup / preflight / offline restore / recovery | Passed: `CompleteBackupPreflightOfflineRestoreAndRecoveryRetainRulesAndAssessments` restores Rules, order, typed criteria, manual/calculated assessments, evidence and idempotency; then restores the retained recovery dataset. `PreviousSchemaArchiveIsExplicitlyRejectedAndInstalledDataUnchanged` preserves the explicit current-schema-only policy. | Synthetic Infrastructure workflow, not a new live Settings/offline-relaunch observation. |
| Portable export | Passed: `ExportVersionEightRetainsExactRuleAssessmentReferencesAndAllExistingTables` checks v8 JSON positions/catalog version, immutable revisions, assessment/source identities and nullable fields; four CSVs remain. JSON/CSV is not a restorable backup. | No new live native-picker check. |
| Accounts regression | Passed: focused Accounts tests include Edit exactly once in the Actions menu, original command/ID and busy state, invocation into the editor, View retained, centered heading/value/currency/Estimated, coverage alignment, gains/losses/equality and narrow horizontal reachability. | No physical menu interaction claimed. |
| Light/Dark, narrow/high DPI and accessibility | Passed: fresh compiled WPF renders and assertions for Rules/catalog/create/edit/validation/drag/drop, assessment scrolling/history/close guards and Accounts. Rules/assessments: 960 DIP/96 DPI and 480 DIP/240 DPI; Accounts balance: 1280 DIP/96 DPI and 480 DIP/240 DPI. Accessible names, focusable actions, logical/native focus and scrolling are exercised automatically. | Physical Tab/Alt+Up/Down, touchpad, screen reader and visual drop smoothness remain open. |

### Verification and artifacts

Focused parallel Release: **305 passed, zero failures/skips** — Domain **58**, Application **58**, Infrastructure **75**, Desktop **114**. Command filter: `FullyQualifiedName~.Rules.|FullyQualifiedName~RulesNavigation|FullyQualifiedName~.Accounts.|FullyQualifiedName~AccountsNavigation`. Results and child diagnostics: `artifacts/m145-load/m186-focused`. Fresh automated renders: `artifacts/m186-renders/rules` and `artifacts/m186-renders/accounts`; Light/Dark normal and narrow samples were visually inspected, including pending/committed drops, validation, manual history, the Edit menu and estimated/known balances.

Fresh drag counters at 96/240 DPI with regular and unequal-height cards: each **60-pointer-update** probe reported **0 catalog/revision reads, writes, collection/property notifications, ItemsSource changes, resets, row loads/unloads, measures/arrangements and view-layout notifications**, with one target change. The gated drop regression retained **5/5 cards and 5/5 text scrollers** in all four theme/size combinations, with **one Move and zero Resets** for a successful drop. Its one success plus three failure/conflict/cancellation probes total four attempted move calls and four readbacks; the intervening no-op contributes zero calls. These are measured automated counters, not a live frame-rate claim.

**Initial acceptance complete parallel Release: 3,956 passed, 86 failed, zero skipped** (`artifacts/m145-load/m186-full`; superseded by the follow-up result above). Domain **490/490**, Application **753/753** and Infrastructure **1,249/1,249** passed; Desktop **1,464 passed / 86 failed**. All 86 failures have the same `IsolatedProcessTimeoutException` from the shared Calendar native child's **120-second aggregate deadline**. They are propagated suite failures, not 86 independent assertion failures. Rules and Accounts focused checks passed, but full-suite acceptance is **not green**.

Release build passed with **zero warnings/errors**; the in-memory design-time EF consistency check reports no pending model changes; final `git diff --check` passed. No reproducible Rules/Accounts product defect has been established by this audit. The Calendar timeout investigation below does not support changing product behavior, test assertions, deadlines, isolation or concurrency.

### Calendar full-load timeout investigation

The full-load native supervisor started at **11:37:18.631 UTC**, reached its deadline at **11:39:18.608**, and confirmed process-tree termination at **11:39:18.967**. It started **59 STA actions and completed 58**; their completed wall-time sum was **99.365 s**, CPU-delta sum **130.422 s**, and longest completed action **4.547 s**. The final `OwnedModalDimsCalendarClosesAndRestoresDateFocusWithoutJournalStatusService` entered its action at **11:39:14.757**, only **3.851 s** before termination; its preceding case completed in **2.250 s**. No 45-second individual action timeout or chart-focus assertion was recorded. The evidence demonstrates cumulative budget exhaustion during slower native/layout work, not a demonstrated application deadlock.

One controlled diagnostic then ran the **same entire 87-case native child** without the other test assemblies. It passed **87/87 in 87.532 s**, leaving **32.468 s** to the unchanged deadline; its one outer supervisor test also passed. This experiment (`artifacts/m145-load/m186-native-diagnostic`) distinguishes load sensitivity; it is **not a correction or replacement for the failed full run**. No repeated full run was used to select a green outcome.

| Native measurement | Prior passing parallel run (`rules-drop-final-full`) | M18.6 parallel run | M18.6 diagnostic without competing assemblies |
| --- | ---: | ---: | ---: |
| Child elapsed / headroom, seconds | 99.967 / 20.033 | 120 deadline / none | 87.532 / 32.468 |
| Startup to first STA, seconds | 7.361 | 7.857 | 3.942 |
| Completed actions | 86 | 58 | 86 |
| Completed-action wall sum, seconds | 80.440 | 99.365 | 78.720 |
| Owner show/initial layout, 12 calls, seconds | 14.57 | 18.80 | 9.84 |
| Modal open/interaction/return, 12 calls, seconds | 8.83 | 13.09 | 7.74 |
| Dispatcher scheduled-wait sum, seconds | 0.14 | 0.32 | 0.83 |
| Action-boundary peak working set, MiB | 716.05 | 718.68 | 657.82 |

Timing scopes overlap and must not be added as exclusive costs. In the failed native interval, sampled Infrastructure used **256.84 CPU seconds over 117.84 wall seconds**, versus **216.09 over 98.42** in the earlier pass: both are approximately 2.2 cores, so the larger total alone does not establish increased Infrastructure pressure as the cause. Native testhost CPU was **147.30 over 113.17** sampled wall seconds; other Desktop children were also active. These observations establish slower work under this run's schedule, but do not isolate one competing test, OS/GPU/storage cause, memory leak or a removable redundant operation. No speculative harness change was made. Existing Desktop two-collection and Infrastructure four-collection bounds remain unchanged.

Calendar grid passed **36/36 in 67.457 s**; Journal editor and History children passed in **23.325 / 16.753 s**, with STA work **17.424 / 10.622 s**. Raw supervision logs, phase breadcrumbs, JSONL timings, numeric process samples and generated `native-actions.csv` remain in the ignored run directories. The Calendar aggregate timeout is an **unresolved automated acceptance blocker**; an isolated pass does not close it.

### Live attempt and remaining checklist

Launched the freshly built Desktop executable with `--isolated-data-root` pointing explicitly at the existing synthetic Rules fixture; no default journal path was used. Executable SHA-256: `59CF282E62DA33B014BF354255E2B45809328AA8A85862586DF70DD9F8F10D5F`. The helper returned the correct executable's window, but capture failed with **`FrameArrived timed out: timed out waiting on channel`**. Fresh window selection and activation followed by the one allowed capture retry failed with **`window capture timed out: timed out waiting on channel`**. No mouse or keyboard input was sent. The exact launched synthetic process was then identified by executable and isolated-root arguments and closed. Automated screenshots above are not live captures.

To close the live gate, use only an isolated synthetic app: (1) create/edit a Rule, decline discarding an edit, then confirm deletion of a disposable Rule; (2) drag a short and long card across several rows and drop, checking no flash, retained inner/page scroll and persistence after restart; repeat with Alt+Up/Down and Escape; (3) in Trade/day assessment dialogs record all three manual outcomes and a correction, then run seeded typed Gross/strict-Net checks with known and missing costs twice; (4) inspect exact/aggregate scope, retained history and unavailable sources; (5) repeat Tab/focus, scrolling and action reachability in both themes at minimum width/240 DPI. A human screen-reader pass is still required.

### CI and acceptance status

On 14 October 2026, the GitHub connector's commit-workflow query returned **no PR-triggered runs** for `0f3905e28438bfa3c977f628a10ba069b0247486`. That endpoint is limited to the first page of PR runs; it is not proof about every workflow event. The checked workflow triggers on pushes to `main` and pull requests targeting `main`. No matching CI acceptance is claimed for this SHA or the uncommitted acceptance documentation. The user must commit/push the intended tree to a PR targeting `main` and verify its resulting head/merge run; triggers were not changed.

**M18.6 remains open for live interaction and matching CI; the latest complete scheduled Release gate is locally green.** The initial acceptance and eight-file fixture investigation remain historical evidence; the current ten-file scheduling correction, retained test set and verification are listed above. No production access, provider request, Git commit/push/merge or Daily Review integration occurred.

## Drop transition with retained cards — 14 October 2026

Started on clean `develop`, HEAD `f902fb0645215d12c6879135e269cef11d2f9d68`. All preceding Rules work is preserved. This correction addresses the transition after drop; prospective pointer movement, native isolation, concurrency bounds and test deadlines remain unchanged.

### Reproduced cause

The synthetic compiled-WPF probe held the write behind a completion gate and inspected the actual drop entry point before and after verified readback. At both 96 and 240 DPI, with regular and unequal-height cards, `DropProspectiveOrderAsync` cleared the lift/transforms **before** awaiting persistence. The native `DoDragDrop` finally path could also clear them while the asynchronous drop was pending. Readback then replaced `Rules` with a new array and new row objects, causing ItemsSource replacement, one **Reset**, and recreation of all twelve card controls. This is a demonstrated product transition defect, not a claim based on a passing rerun or on Loaded/Unloaded events from detached render roots. A separate measurement found that the busy Cancel operation button inserted **44.62 DIPs** above the list during persistence.

| Twelve-card drop measurement | Before | After |
| --- | --- | --- |
| Preview during gated write/readback | Collapsed; original card restored early | Visible; original card remains covered until final layout |
| ItemsSource replaced | Yes | No |
| Collection events | One Reset | One Move; zero Resets |
| Existing card containers retained | 0/12 | 12/12 |
| Move store invocations | 1 | 1 |
| Bounded catalog page reads | 1 | 1 |
| Busy-control vertical displacement | 44.62 DIPs | 0 DIPs |

Read/write counts are repository operations, not individual SQL statements. The production move still uses the existing atomic, expected-version transaction; a catalog longer than twenty rows still uses bounded readback pages. Raw baseline evidence is in ignored `artifacts/m145-load/rules-drop-baseline`; busy-control measurement in `rules-drop-chrome-probe`; corrected evidence in `rules-drop-final-focused`. Opt-in numeric drag diagnostics now distinguish collection Move/Reset and ItemsSource notifications. They continue to exclude Rule text, identities and database paths.

The smooth movement path is also remeasured: **60 pointer updates** still produce **zero reads/writes, collection/property notifications, row measures/arrangements or view-layout notifications**, with one prospective target change. Drop necessarily arranges the retained cards into their final positions; the fix does not claim that a committed reorder needs no layout work. Four synthetic gated-drop elapsed samples were 253–510 ms before and 45–246 ms after, under separate schedules; these are observations, not a latency guarantee. Container/event identity and visibility/offset assertions establish the correction.

### Correction and coverage

- Only reorder readback reconciles the existing observable list. It reuses rows whose immutable revision content and account metadata match, moves the affected item once in the normal case, and notifies changed display numbers. Genuine concurrent additions/removals/content changes reconcile only affected rows. SQLite rehydration creates new revision instances, so matching compares their values rather than object references. Explicit Refresh and ordinary authoring retain their existing load behavior.
- The committing-drop state keeps the lifted bitmap and prospective geometry through persistence/readback, including native mouse-up/finally and leave callbacks. The final retained cards are arranged beneath the preview in the same dispatcher continuation; the preview is removed only after that layout completes. Focus is retained without a drop-triggered BringIntoView, and the outer scroll offset is restored. Existing text scrollers remain the same instances and retain their offsets.
- Cancel operation occupies a stable, responsive action-row slot (hidden and inaccessible when idle). Quiet successful moves no longer dismiss an unrelated feedback box; its original ten-second timer remains authoritative. Failures still replace feedback with the existing error/recovery message.
- No-op drops make zero read/write calls and produce zero collection events. Failed/conflicting/cancelled writes read back actual persisted order, preserve unchanged controls, clear all drag visuals and keep unsaved fields. The obsolete test-only alternate drop helper was removed so layout tests exercise the same prospective-drop path used by the UI.
- Coverage includes held write **and** held readback, native-finally cleanup while pending, identity of every card and text scroller, sequential numbering, page/inner offsets, no-op/failure/conflict/cancellation, unsaved-edit veto, native/logical focus, and synthetic SQLite readback plus fresh-service restart. Existing pointer movement, geometry, keyboard/context actions, guards and persistence tests still run.

Final focused Desktop Rules tests: **72/72 passed**, zero failures/skips. Connected-window focus was initially granted and retained on the exact same row; logical focus was also retained. Inspected automated Light/Dark renders at **960 DIP/96 DPI** and **480 DIP/240 DPI**, including pending and committed states with scrolled long Criteria (`artifacts/rules-drop-renders`). Release build: **0 warnings/errors**. EF: no pending model changes. Tracked and new-file whitespace checks pass. These are automated WPF checks, not physical mouse/touchpad or screen-reader acceptance. No live input helper or provider call was used, and no production data was accessed. Matching CI cannot cover these uncommitted changes yet. M18.6 remains unstarted.

The first complete parallel run (`rules-drop-full`) finished **4,010 passed / 32 failed / zero skipped**. Desktop had 31 credential-dependent or propagated failures: the first shared Daily Review layout failure expected credential source `Saved` but observed `None` at `DailyReviewViewTests.cs:289`; both Daily Review acceptance cases stopped before their fake transport because the synthetic saved key was unavailable. Infrastructure's one failure was `BackupArchiveTests.LinkedScreenshotRootIsRejectedWithoutPackagingOutsideBytes`: creating its synthetic symlink reported that the required privilege was not held. Domain 490/490 and Application 753/753 passed. Calendar native passed **87/87 in 107.804 seconds**, with **12.196 seconds** remaining to its unchanged 120-second limit; its earlier focus assertion did not recur.

The execution restriction was tested independently: an in-memory, synthetic `CurrentUser` DPAPI protect/unprotect probe threw `CryptographicException` (HResult `-2146233087`) inside the restricted context and succeeded in the normal Windows context. It read no stored key or journal. Without code changes, normal-context credential/Daily Review checks passed **29/29** (`rules-drop-credential-context`), and the isolated backup symlink test passed **1/1** (`rules-drop-link-context`). This supports an execution-context cause for those failures. The final complete run uses that normal context; the failed run remains recorded. No retries inside tests, skips, sleeps, assertion weakening, concurrency changes or longer deadlines were introduced.

**Final complete parallel Release: 4,042/4,042 passed, zero failures/skips** (`artifacts/m145-load/rules-drop-final-full`): Domain **490**, Application **753**, Infrastructure **1,249**, Desktop **1,550**. Calendar native passed **87/87 in 99.967 seconds**, with **20.033 seconds** remaining to the original deadline. No Calendar chart-focus assertion or aggregate timeout recurred. This result does not claim to eliminate previously documented scheduling variability. Local automated verification is green; live physical interaction and GitHub Actions for the resulting uncommitted tree remain open. Branch/HEAD unchanged; final worktree has twelve modified files and one new test file below.

Exact changed files:

- `README.md`
- `docs/trading-rules.md`
- `src/PersonalTradingJournal.Desktop/Diagnostics/RulesDragDiagnostics.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Rules/RulesViewModel.cs`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.ProspectiveOrder.cs`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.Reordering.cs`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesDragPerformanceTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesDropTransitionTests.cs` (new)
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesOrderTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesSqliteTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewTests.cs`

## Complete Rule and Criterion text — 14 October 2026

Started on clean `develop`, HEAD `a2d375a5c5c5f20dc6471f5970c9a301c7ccc5c4`; all preceding work is preserved. This section supersedes earlier three-line/ellipsis descriptions.

- Cards render the complete saved Rule and optional Criterion, preserving newlines and wrapping within the available width. No text trimming, ellipsis, three-line limit or disclosure remains. Full exact Criterion text also remains available through its automation name and tooltip.
- A dedicated text viewport contains the Rule, Criterion and any retained typed-condition sentence. It grows naturally up to **320 DIPs** and shows a vertical scrollbar only when content overflows. Only this text area is capped; number, grip, actions and inline editor remain outside it. Horizontal scrolling is disabled. Short and empty Criteria create no unnecessary scrollbar or empty Criterion line.
- Scrollable text and scrollbar controls do not arm row dragging or show the drag hand cursor. Grip, number, padding and non-overflowing text continue to use the existing drag path. Keyboard/context-menu ordering and the DPI-aware lifted preview, prospective visual order, atomic persistence and unsaved-edit guards are preserved.
- Wheel input scrolls the text while it can move in that direction, then returns to the page at its upper/lower boundary. The text viewport is keyboard focusable, accepts Page Up/Down and arrow scrolling, and has an accessible full-text name/instruction. Existing editor TextBox wheel behavior is retained.

Focused compiled WPF coverage includes empty, short, explicit multiline and very long Criteria; complete Rule text; natural heights and conditional scrollbars; no trimming; wheel scrolling and boundary handoff; bringing the final content fully into the outer page viewport; Page Down and logical keyboard focus in a connected WPF window; scrolling/control drag exclusion; short-text/grip drag access; existing drag geometry, no-write movement, cancellation, failure and ordering assertions. All data is synthetic. No stored text, revision, Rule/assessment semantics, schema or repository contract changed.

Verification: final focused **12/12 passed**, zero failures/skips (compiled Rules view, drag probe, seven ordering regressions and three theme-resource tests). Release build: **0 warnings/errors**. `git diff --check` passed. Inspected automated Light/Dark renders at **960 DIP/96 DPI** and **480 DIP/240 DPI**, including the complete wrapping text, visible long-text scrollbars and final content brought fully into the page viewport. Empty/short/multiline natural-height and scrollbar checks passed alongside keyboard Page Down, wheel boundary handoff, drag exclusions, no-write pointer movement, cleanup and persistent-order assertions.

Automated renders: `artifacts/rules-complete-text-renders`; final diagnostics: `artifacts/m145-load/rules-complete-text-focused-final`. Automated WPF input/geometry is distinct from live mouse, touchpad or screen-reader use, which remains unverified. **The full suite remains open until a new complete parallel Release run passes**; this scoped presentation task does not rerun it or resolve the earlier Daily Review child timeout. Matching GitHub Actions acceptance remains open for uncommitted changes. No production journal/provider access, Git writes or M18.6 work. Final worktree: six modified files listed below; branch/HEAD unchanged.

Exact changed files:

- `README.md`
- `docs/trading-rules.md`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml.cs`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.Reordering.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewTests.cs`

## Concise Criterion cards and heading contrast — 13 October 2026

Started on clean `develop`, HEAD `56560eeaea420a2822f8e9f9db8af091631ab840`; preceding changes were committed by the user and preserved. This presentation update supersedes older descriptions of a visible **Full criterion** disclosure.

- Removed the disclosure control, its arrow and layout spacing from every Rule card. The optional Criterion keeps its existing three-line ellipsis preview. Its complete original value remains in the tooltip and automation name, including truncated text. Empty Criteria remain collapsed; short Criteria render normally. No replacement visible control was added.
- Only the centered “Правилата са, за да се спазват!” heading overrides its accent foreground with the existing dynamic `PtjTextPrimaryBrush`: **#24242B** in Light and **#F2F2F7** in Dark. Theme changes update the same loaded view; wrapping and heading semantics are preserved. Other headings and card colors retain their existing styles.
- Compiled WPF coverage checks empty/short/long Criteria, full tooltip and automation-peer names, absence of disclosure/extra content, heading contrast of at least **7:1**, switching themes on the same view, action visibility, keyboard guards and drag lifecycle. The drag regression uses unequal-height multiline Rule cards instead of the removed expanded disclosure, preserving its geometric, cancellation and write-count assertions. No production drag code, ViewModel, repository, schema, Rule/assessment or backup/export behavior changed.

Verification: **12/12 focused tests passed**, zero failures/skips: compiled Rules view and drag probes, seven ordering regressions and three theme-resource tests. The connected WPF window verifies switching Light → Dark without recreating the view; detached render roots provide the normal/high-DPI geometry checks. Inspected automated Light/Dark renders at **960 DIP/96 DPI** and **480 DIP/240 DPI**, including the long Criterion preview and compact empty cards. Short Criteria, complete tooltip and automation-peer values, no reserved disclosure space, action visibility and existing drag/guard assertions passed. Release build: **0 warnings/errors**. `git diff --check` passed.

Automated renders are in `artifacts/rules-criterion-preview-renders`; final test diagnostics are in `artifacts/m145-load/rules-criterion-preview-focused-final`. This scoped task does not rerun the complete Release suite; the preceding Daily Review child timeout remains an unresolved full-suite limitation, not a failure fixed by this UI change. No live mouse/screen-reader or matching GitHub Actions acceptance is claimed for these uncommitted changes. No production journal or provider access, Git writes, or M18.6 work. Final worktree: the five modified files below; branch/HEAD unchanged.

Exact changed files:

- `README.md`
- `docs/trading-rules.md`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesDragPerformanceTests.cs`

## Prospective drag order — 13 October 2026

Started on clean `develop`, HEAD `76cbf749e29eb8a42ce7ee64491b00edc524f468`. Previous work is preserved. This section supersedes the earlier descriptions of dashed source markers, target tint and immediate-only neighbor placement. No Rule definitions, assessments, revisions, ordering transactions, schema or backup/export contract changed; M18.6 has not started.

### Temporary visual order

- At drag start, capture the row bitmap and stationary row bounds once. Compare the pointer with **original midpoints**, in scroll-content coordinates, not with moving hit targets. Drop handling belongs to the stationary scroll viewport, including empty slots. Whole-row hit areas and excluded Edit/Delete, disclosure and editor controls are unchanged.
- Only when the insertion index changes, calculate the prospective positions of all affected cards. One shared **120-ms ease-out clock** interpolates their `TranslateTransform`s from the current visual positions. Remaining cards retain their relative order and interpolate together, including unequal-height expanded Criteria. A rapid reversal retargets from the visible positions. The collection, templates, Rule values and numbers do not change. No new movement clock is created for ordinary pointer updates.
- The lifted bitmap retains its DPI-aware modest scale and shadow. Its hidden source leaves a quiet empty slot; **all drag-specific dashed outlines and target borders are removed**. There is no insertion line. Windows reduced-motion (`ClientAreaAnimation=false`) places cards immediately. The 12-DIP/50-ms edge-scroll pacing remains unchanged.
- Escape, leaving the viewport, unloading, drop and failure stop/remove the clock and restore transforms/opacity. Leaving resets immediately; returning reuses the captured rows/bitmap. The WPF `QueryContinueDrag` Drop announcement must retain the prospective index until the actual Drop consumes it; Cancel/Escape clears it immediately. No-op drops call no repository. A real drop retains the existing single optimistic-concurrency move and single verified catalog publication/renumbering. Failed/cancelled writes reload the persisted order using the existing path; unsaved-work protection remains intact.

### Measurements and regression evidence

The compiled WPF probe uses 12 synthetic Rules with long/expanded Criteria at 96 and 240 DPI. It invokes the production pointer-update path 60 times and services layout after every update. The preceding committed implementation's recorded result was one layout notification, one target update, zero row measures/arranges and zero database/collection changes; the earlier refresh-churn baseline had 60 layout notifications and 119 target changes. This task does not reintroduce those operations.

| 60 pointer updates, one insertion change | Previous recorded elapsed ms | Current focused elapsed ms | Previous → current layout notifications |
| --- | ---: | ---: | --- |
| 96 DPI, collapsed | 3.042 | 6.781 | 1 → 0 |
| 96 DPI, expanded | 0.574 | 0.442 | 1 → 0 |
| 240 DPI, collapsed | 1.065 | 0.704 | 1 → 0 |
| 240 DPI, expanded | 0.484 | 0.686 | 1 → 0 |

Both versions have **zero catalog/revision reads, move writes, catalog publications, collection/property notifications, template row loads/unloads, row measurements/arrangements or pointer-time tree scans**. Current immediate/reduced-motion probe has one target change/shift update. Elapsed values are bounded UI-thread measurements across separate runs, not an FPS or speedup claim.

The additional real WPF animation-clock probe crosses multiple rows both ways, retargets midway, seeks the clock without sleeping, and checks non-overlap and exact final positions. Sixty repeated selections of the same target retain the same clock; **two changed targets create two clocks**, three explicitly sampled progress updates, and zero layout/data/collection work. Automated clock sampling proves geometry/lifecycle, not smooth GPU rendering. Diagnostics now distinguish `Animations` (clock creation) from `ShiftFrames` (progress updates). The opt-in numeric-only diagnostics remain bounded; no Rule text, identifiers or paths are recorded.

Focused regressions also verify no-op zero-write drops, one-write/one-publication success, failure rollback/cleanup, leave/re-entry, Escape, native Drop announcement, whole-row/control exclusions, keyboard reorder, guards, SQLite restart and concurrency. Raw results: `artifacts/m145-load/rules-shift-focused-final`; automated renders: `artifacts/rules-shift-renders`. The first development run had one new assertion incorrectly inspecting unrelated standard WPF focus templates for dashes; it was scoped to drag surfaces without changing native keyboard-focus behavior.

### Verification and limits

- Focused **83/83 passed** (37 Desktop, 46 Infrastructure).
- **Final complete parallel Release: 4,039 passed / 2 failed / zero skipped**, `artifacts/m145-load/rules-shift-full`: Domain 490/490, Application 753/753, Infrastructure 1,249/1,249; Desktop 1,547 passed / 2 failed. Both failures are `MainWindowViewModelTests.DailyReviewAcceptanceCompiledShellKeepsCapturedEvidenceOrCancelsOnSourceNotification` (`notifyChange: True` and `False`), propagating one aborted `daily-review-acceptance` child. Its blame collector reached the unchanged **30-second inactivity deadline** while the first `True` case was active. The sequence marks that case incomplete; the other parent case propagates the shared child failure rather than proving another independent hang. Full-suite acceptance stays **open**; no retry, skip, concurrency, assertion or deadline change.
- Bounded failure evidence: the child's first STA action started at **19:46:12.543 UTC**; gate wait **3.221 ms**, dispatcher readiness **104.243 ms**, scheduled wait **31.158 ms**, theme loading **1,786.762 ms**. The dump timestamp is **19:46:16**; no first-action completion was recorded. The test performs synthetic SQLite setup before entering this action, so the inactivity budget is not equivalent to 30 seconds stalled in WPF. These breadcrumbs do **not** localize a specific hung operation or prove a product defect. Dump, sequence, TRX and phase logs remain under `daily-review-acceptance-20261013-194510-316762cf3acf4fccbdc70ad81530a44f`. This unrelated failure was not hidden with a rerun or speculative change.
- Rules regressions passed under the full load. Calendar native **87/87 in 94.954 s**, leaving **25.046 s** to its unchanged 120-second deadline. Neither its earlier chart-focus assertion nor aggregate timeout recurred; prior variability remains unproven, not declared fixed.
- Release build **0 warnings/errors**. EF: **no pending model changes** through the isolated design-time context. `git diff --check` and new-file whitespace checks pass. Eight modified files and one new file; branch/HEAD unchanged.
- Inspected automated Light/Dark renders at 960 DIP/96 DPI and 480 DIP/240 DPI: lifted card, prospective empty slot, shifted card, wrapped text and visible actions. These are render/layout checks, not actual mouse observations.
- Computer-use skill: launched the actual Release app against the existing **synthetic-only** `artifacts/rules-drag-live/isolated` root. Helper discovered its window, but capture returned `FrameArrived timed out`; refreshing window identity and retrying returned `window capture timed out`. No blind mouse/keyboard input. The synthetic app was closed normally. Physical OLE dragging, edge dwell, GPU smoothness and screen-reader behavior remain unverified. Manual check: drag a middle card through several rows in both directions; expand a long Criterion, scroll while dragging, test Escape/leave, then repeat with Windows animations disabled and at 240 DPI.
- No production journal or provider access. No Git writes; these uncommitted changes cannot have matching GitHub Actions acceptance. Earlier Calendar focus/timing instability is not claimed fixed.

Exact changed files (8 modified, 1 new):

- `README.md`
- `docs/trading-rules.md`
- `src/PersonalTradingJournal.Desktop/Diagnostics/RulesDragDiagnostics.cs`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.Reordering.cs`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.DragVisuals.cs`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.ProspectiveOrder.cs` (new)
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesDragPerformanceTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewTests.cs`

## Stable drag movement — 13 October 2026

Started on clean `develop`, HEAD `193d158ffa8271a68c7cd846e546e119086dd004`; the preceding card work was committed and preserved. No Rule/assessment, storage, ordering transaction, schema, backup/export or M18.6 changes.

### Reproduction and measured cause

An isolated compiled WPF probe uses 12 synthetic Rules, long Criteria, collapsed/expanded disclosure, and 96/240 DPI. It performs 60 pointer updates through the production drag-over path, servicing layout after each update. Before behavior changes, numeric diagnostics showed **zero catalog/revision reads, move-store calls, catalog publications, ViewModel notifications or collection changes**. The records and their displayed order were not being reloaded during movement. Instead, every update cleared/re-shown the target (119 transitions), recursively scanned the entire list (60 scans), and changed Canvas positioning (60 layout notifications). Row measures/arranges were zero: these are redundant page/overlay layout notifications, not proof of 60 rebuilt row templates. No animations were found.

| 60-update probe | Before elapsed ms | Final focused elapsed ms | Before → after layout notifications |
| --- | ---: | ---: | --- |
| 96 DPI, collapsed | 51.296 | 3.042 | 60 → 1 |
| 96 DPI, expanded | 58.908 | 0.574 | 60 → 1 |
| 240 DPI, collapsed | 41.461 | 1.065 | 60 → 1 |
| 240 DPI, expanded | 60.403 | 0.484 | 60 → 1 |

After: **one target transition, zero whole-list scans**, zero reads/writes/collection changes/property notifications, zero row measures/arranges, and the same frozen preview reused for all 60 updates. These are UI-thread operation measurements, not GPU frame-rate or physical-mouse smoothness claims. Baseline was isolated; final focused verification also ran representative persistence work. Raw bounded summaries are in `artifacts/m145-load/rules-drag-baseline`, `rules-drag-baseline-edge` and `rules-drag-focused` (child `rules-drag.trx`). No source text is in these summaries.

The separate edge probe issued **60 scroll requests for 60 events**, taking 55.829–89.584 ms before the fix. This demonstrably tied scrolling speed to pointer-event frequency. Now an event burst issues one request, and a deterministic clock regression checks that another cannot occur before 50 ms. Each step is 12 DIPs, at most 20 steps/second (240 DIPs/s), with no catch-up burst, sleeping test, timer surviving a drag, or animation. Stationary edge scrolling still depends on drag-over events; physical dwell behavior remains a live check.

### Correction and protections

- Preview movement uses a `TranslateTransform`, not Canvas layout offsets. Original-slot opacity/visibility is set only on entry/re-entry; its marker is cached. The same target is left untouched; changing targets clears only the previous cached highlight. No pointer-time recursive list scan, recapture, renumbering or repository operation.
- Routed child/row leave events inside the Rules viewport no longer hide and re-show the entire preview and source slot. Leaving the viewport, cancellation, failed/drop completion or unloading clears temporary visuals/cursors and releases the snapshot/source references. No persistent line or movement animation was introduced. Card/lift shadows were retained because these measurements do not demonstrate a shadow defect.
- An unchanged insertion slot returns before any busy state, discard prompt, repository call or catalog read. A real drop keeps the established atomic catalog-version-checked move, then publishes/renumbers the verified order once. Overlapping moves are blocked. Failure or write cancellation reads the actual persisted order once and retains unsaved fields; no local optimistic shuffle is invented.
- Whole-row dragging, grip/number/text hit areas, button/editor/disclosure exclusions, full Criterion, Alt+Up/Down, context menus and existing unsaved-edit confirmation are preserved. Existing SQLite tests still cover restart, concurrency and rollback.

### Opt-in diagnostics

Set `PTJ_RULES_DRAG_DIAGNOSTICS=1` before launching an isolated app. Optionally set `PTJ_RULES_DRAG_DIAGNOSTICS_DIRECTORY` to a diagnostic output directory. Numeric counters remain in memory during pointer movement; input-end/drop-completion summaries go to Trace and the optional `rules-drag-<process>.jsonl`. At most 32 summaries per ViewModel and a 64-KiB file threshold bound output. No Rule text, IDs, filenames, database paths or credentials are included. Logging failures cannot change the operation result. Remove these variables for ordinary use.

Counters distinguish catalog/revision reader calls and move-store attempts (not SQL statement counts or guaranteed commits), publications, property/collection notifications, row load/unload/measure/arrange, layout notifications, capture/movement, target changes, whole-tree scans, scroll requests and animated preview/target state. Because no repository operation is called during movement, no database read/write is initiated by that path. Input and completion summaries distinguish the asynchronous write from pointer movement.

### Verification and remaining limits

- Focused **83/83 passed**: 37 Desktop and 46 Infrastructure (`artifacts/m145-load/rules-drag-focused`). Count regressions cover movement, edge pacing, target/source cleanup, no-op/success/failure/drop, cancelled and overlapping writes, and persisted numbering/order. Compiled WPF verifies the existing Light/Dark normal/narrow-240-DPI controls; renders are in `artifacts/rules-drag-renders`.
- **Final full parallel Release: 4,041/4,041 passed, zero failures/skips**, `artifacts/m145-load/rules-drag-full`: 490 Domain, 753 Application, 1,249 Infrastructure, 1,549 Desktop. Calendar native passed **87/87 in 107.361 seconds**, leaving **12.639 seconds** to its unchanged 120-second deadline. Neither the prior chart-focus assertion nor a Calendar/Journal timeout recurred. That narrow headroom and earlier unexplained instability remain risks, not claimed fixes. No test deadline, assertion or concurrency change was made.
- Release build: **0 warnings/errors**. EF consistency: **no pending model changes**, isolated design-time context. `git diff --check` and separate new-file trailing-whitespace checks passed. Branch/HEAD remain as above; 11 modified and 2 new tracked-intent files, no commits.
- Live check: the actual instrumented Desktop executable was launched with `--isolated-data-root` under `artifacts/rules-drag-live/isolated`, containing only 12 synthetic Rules and no Accounts/Trades/Journals. The Windows helper discovered it but screenshot capture failed with `FrameArrived timed out`; after refreshing window selection, retry failed with `window capture timed out`. No blind input was sent. The synthetic app was closed normally. **Actual mouse dragging, OLE event cadence, edge dwell, GPU smoothness and screen-reader behavior remain unverified.** Automated tests/renders are not live acceptance.
- No production journal or AI provider was accessed. No Git writes. These uncommitted changes have no matching GitHub Actions acceptance. Previous Calendar instability is tracked separately; no deadline, assertion, isolation or concurrency bound was weakened.

Exact changed files (11 modified, 2 new):

- `README.md`
- `docs/trading-rules.md`
- `src/PersonalTradingJournal.Desktop/Diagnostics/RulesDragDiagnostics.cs` (new)
- `src/PersonalTradingJournal.Desktop/ViewModels/Rules/RulesViewModel.cs`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RuleReorderRow.cs`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml.cs`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.Reordering.cs`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.DragVisuals.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesDragPerformanceTests.cs` (new)
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesOrderTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewModelTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewTests.cs`

## Compact Rule cards — 13 October 2026

Started on clean `develop`, HEAD `fdf68456735ee9fe5d425a0e9cdae555e20702fc`. The previous work had already been committed; it is preserved. These changes extend the existing view and drag lifecycle, not the ordering repository or ViewModel.

- Cards use shared surface, border, accent and shadow-color resources in Light/Dark, an 8-DIP radius, 10-DIP separation and a soft shadow. A decorative six-dot grip is left of the numbered circle. Numbers remain list positions, never IDs, revisions or adherence claims. The Bulgarian heading stays above Create/Refresh.
- Rule text wraps; optional Criterion has a three-line, ellipsized preview. The full exact text remains in the automation name, tooltip and keyboard/automation-accessible **Full criterion** disclosure. The expanded text uses the page scroller rather than a nested scrolling region. Edit/Delete remain visible at the card's top-right, including when a long Criterion is expanded. Inline editing remains beneath its own Rule; Create remains above the list.
- The whole noninteractive card, including padding and grip, participates in dragging. Buttons, disclosure controls, selectable/editable text controls and the editor are excluded. Hand/grabbing cursors, Alt+Up/Down and context-menu moves, unsaved-work protection, quiet success and persisted-order rollback are retained.
- The frozen DPI-aware lifted bitmap gets at most 1.5% extra scale and a stronger shadow, without transforming/reflowing the source card. Windows reduced-motion settings disable that extra scale. Neighbor placement remains immediate: no input-sensitive reflow animation was introduced. The source slot is faint/dashed; the target has a temporary faint tint/outline, not a persistent green line. Leave, cancellation, drop and failure use the existing cleanup path.
- Render inspection demonstrated that WPF's automatic VisualBrush bounds could include stale expanded-content/shadow bounds after collapsing Criterion, vertically compressing the lifted row. Capture now uses the card's explicit local bounds. A DPI-aware bitmap test checks the numbered-circle pixel position and a non-first-row capture. No screenshot/source file is stored or sent anywhere.

### Verification and limits

Initial final focused checks passed **31 Desktop + 46 Infrastructure** tests. Existing SQLite ordering tests cover migration, restart, unchanged revisions, concurrent moves, stale catalog versions, transaction rollback and cancellation; no competing ordering implementation or redundant database tests were added. Compiled WPF covers card/resources, grip/text/background hit filters, interactive exclusions, full-text disclosure through UI Automation and an attached window, shadow/scale, bitmap bounds, placeholder cleanup, keyboard moves, failure feedback and inline guards. Render-only roots have no PresentationSource, so their disclosure tests assert actual layout and automation state; attached-window tests also assert visibility.

The first complete parallel Release run passed **4,038/4,038**, zero failures/skips: **490 Domain, 753 Application, 1,249 Infrastructure, 1,546 Desktop**, `artifacts/m145-load/rules-cards-full`. Calendar native passed **87/87 in 89.432 seconds**, leaving **30.568 seconds** to the unchanged 120-second aggregate deadline. The previous chart-focus failure did not recur: bounded test-only breadcrumbs show `Focus()` returned true, window active, first target keyboard-focused and guide Visible after the dispatcher pump in all four theme/size cases. This is not proof that the prior intermittent failure is fixed. No Calendar production behavior, assertion, deadline, concurrency, retry or skip changed.

Final focused verification after the render-driven top-right action correction: **77/77 passed** (31 Desktop, 46 Infrastructure), `artifacts/m145-load/rules-cards-final-focused`, latest TRX files at 15:59:57/16:00:02 local time (earlier development TRX files in that folder are not part of this final result). Release build: **0 warnings/errors**. EF: **no pending model changes**, using the isolated design-time context. Whitespace check passes.

**Final complete parallel Release: 4,038/4,038 passed, zero failures/skips**, `artifacts/m145-load/rules-cards-final-parallel`: 490 Domain, 753 Application, 1,249 Infrastructure, 1,546 Desktop. Calendar native passed **87/87 in 104.132 seconds**, leaving **15.868 seconds** to its unchanged deadline. All four chart-focus cases again recorded an active window, focused first target and Visible guide after the pump. No Calendar/Journal timeout or focus assertion failed in either full run this turn. Prior intermittent native timing/focus risk remains unproven, not fixed by this presentation work. The only Calendar change adds bounded content-free diagnostics; there are no retries, skips, assertion changes or relaxed deadlines. Final branch/HEAD remain the baseline above; **nine modified files, none new**, with no Git writes.

Automated Light/Dark renders in `artifacts/rules-cards-renders-final-actions` cover **960 DIP / 96 DPI** and **480 DIP / 240 DPI**, expanded/collapsed Criterion, lifted/target states, double-digit markers, create/edit, validation and move errors. Catalog, expanded Criterion, lifted and target-highlight examples were visually inspected across both themes and sizes. Physical dragging, edge scrolling, screen-reader behavior and native focus remain live checks; renders and routed/automation tests are not manual interaction. No production data, AI providers or Git writes. Uncommitted changes cannot have matching GitHub Actions acceptance. M18.6 is not started.

Exact changed files (all modified, none new):

- `README.md`
- `docs/trading-rules.md`
- `src/PersonalTradingJournal.Desktop/Resources/Themes/LightTheme.xaml`
- `src/PersonalTradingJournal.Desktop/Resources/Themes/DarkTheme.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.Reordering.cs`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.DragVisuals.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Calendar/CalendarDayPerformanceChartTests.cs` (bounded diagnostics only)

## Lifted Rule drag preview — 13 October 2026

Started on clean `develop`, HEAD `4125a979385838bc501bbca1bc99adc521ec1a8a`; the previous quiet-reorder work was committed and preserved. This is a presentation-only change.

- The existing original-hit ancestor filter also controls hover cursors: hand on draggable row background, number and text, normal cursor on buttons/selectable text/editor controls. Pressing the row shows a high-contrast, DPI-scaled closed-hand cursor; the standard drag threshold still applies. No application-wide cursor override is installed.
- Dragging captures the actual complete laid-out row once, including number, text, typed-condition sentence and action appearance. The immutable bitmap follows the pointer with a theme-accent outline and shadow. Capture uses the effective DPI and a bounded approximately eight-million-pixel buffer; unusually large rows reduce capture resolution rather than allocating unbounded memory. It does not duplicate bindings or commands, write an image file or change source text.
- The original slot retains its height and a dashed outline with dimmed content; other rows are not dimmed. The lifted image is non-hit-testable, width-fitted and clipped to the existing page viewport, never a topmost window. Tall content can extend beyond that viewport while the existing edge scrolling remains available.
- Leaving the valid drop area hides the lifted card, original-slot styling and target highlight; re-entry restores the same snapshot. Drop, Escape, cancellation, view/row unloading and the drag-loop `finally` release the snapshot and restore opacity/cursor behavior. Persistence failure and unsaved-edit veto also leave no drag styling. No persistent insertion line or “Rule moved” success message is added.
- Quiet numbering updates, Alt+Up/Down, Shift+F10 move actions, unsaved-edit protection, conflict/readback handling and atomic persisted order are unchanged. Rule/assessment semantics, backup/export compatibility and schema are unchanged.

### Verification and limits

Both initial and final focused runs passed **31/31** ViewModel/ordering/compiled-WPF cases (`artifacts/m145-load/rules-lift-focused` and `rules-lift-final-focused`). The final regression checks routed hover/press/release and Escape, hand versus closed-hand cursors, button/editor exclusions, pointer-following geometry, snapshot identity/DPI/size, non-first-row capture, original-slot restoration, leave/re-entry, successful and failed drops, quiet feedback and keyboard reorder. It retains existing validation, navigation, concurrency and error assertions.

Light/Dark automated renders at **960 DIP / 96 DPI** and **480 DIP / 240 DPI** are under `artifacts/rules-lift-renders-final`. The initial high-DPI image was visibly soft; capture now considers both view and source DPI, with an exact DPI regression and high-quality scaling. Final rendered examples were inspected. These are **automated layout/interaction checks**, not a physical mouse/OLE drag-loop or screen-reader acceptance claim. Live checks remain: hand/closed-hand pointer shape, drag across rows and viewport edges, Escape/outside drop, button/text selection, keyboard focus, and unsaved-editor veto.

Release build: **0 warnings/errors**. EF model consistency: **no pending changes**, using the isolated design-time context. Tracked and new-file whitespace checks pass. No production data or AI providers accessed; no Git writes or M18.6. Five modified and two new files remain uncommitted on `develop` at the baseline SHA above; they cannot have matching GitHub Actions acceptance.

**Final complete parallel Release is not green:** **3,952 passed / 86 failed / zero skipped** (`artifacts/m145-load/rules-lift-final-full`): Domain **490/490**, Application **753/753**, Infrastructure **1,249/1,249**, Desktop **1,460 passed / 86 failed**. All reported failures propagate one native-suite result: `CalendarDayPerformanceChartTests.FullHeightRegionsHandOffOneGuideAndRetainKeyboardFocusWithSubtleThemeDrawing(Light, 480, 240)`, `AssertGuideAt` line 277, called at line 121. `targets[0].Focus()` returned true, then the test pumped the dispatcher; the guide was **Collapsed** instead of **Visible**. The child completed **86/87 in 67.961 seconds**, with **52.039 seconds** to the unchanged aggregate deadline. **No timeout occurred.** Rules compiled WPF passed in this same full run.

Bounded investigation: the chart shows the guide on keyboard focus and clears its keyboard target on lost focus. The captured logs do not record the post-pump focused element/activation state for this assertion, so they cannot establish whether native focus moved or a chart defect caused the observation. Neither a causal connection to Rules nor a fix is claimed. Raw child evidence is in `calendar-native-20261013-120712-1aeee10397694e1b9246912564039a1d` under the full run. No Calendar production/test change, retry, sleep, skip, weakened assertion or deadline increase was made. This failure remains open; focused green is not full-suite acceptance.

Exact files:

- `README.md`
- `docs/trading-rules.md`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.Reordering.cs`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.DragVisuals.cs` (new)
- `src/PersonalTradingJournal.Desktop/Views/Rules/RuleDragCursor.cs` (new)
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewTests.cs`

## Quiet whole-row reordering — 13 October 2026

This presentation update supersedes handle-only dragging, unmodified Up/Down and insertion-line/success-banner descriptions below. The Bulgarian heading and persisted order are unchanged.

- Successful moves clear action feedback quietly; no “Moving Rule” or “Rule moved” banner. Failure, cancellation, conflict and failed readback still produce the established actionable messages. Other Create/Edit/Save/Delete/Refresh messages and field validation are unchanged.
- Drag from row background, number or non-editable text. The original-hit ancestor filter excludes Edit/Delete and other buttons, TextBox/RichTextBox/PasswordBox, selectors, scrollbars, thumbs, links and the entire inline editor host. Mouse events are not swallowed or captured before crossing the standard drag threshold. Existing selectable/editable text retains its normal interaction.
- The numbered circle contains only its display number. Rows are keyboard-focusable with an accent focus outline. **Alt+Up / Alt+Down** reorder; ordinary arrows are not intercepted. Shift+F10 exposes equivalent move commands. A dedicated list-item automation peer exposes Rule name, current position and keyboard help; numbers remain positions, not IDs/revisions or adherence claims.
- A **10% accent-tinted row background** replaces the line. It is non-hit-testable and temporary: cleared on drag leave, drop (including veto/failure), cancellation, unloading and drag-loop completion. The existing before/after pointer-half placement and near-edge scrolling remain. There is no persistent selection/drag line.
- The same guarded, concurrency-checked store operation handles mouse and keyboard moves. Storage/schema, automatic checks, assessments, snapshots, JSON v8 and backup compatibility remain unchanged.

### Evidence and limits

Started on clean `develop` at `35f9f48149174fc4c9629a6057dac0b0a60dbe19`; prior ordering work was already committed and preserved. Synthetic data only. Initial focused checks: **151/151** (22 Domain, 14 Application, 47 Infrastructure, 68 Desktop), `artifacts/m145-load/rules-quiet-focused`.

Compiled WPF exercises multiple row hit locations and interactive exclusions, temporary tint cleanup after completion/failure/cancellation path, routed Alt+Down, quiet success, error feedback, right-aligned actions, editor guards and scrolling. Final Light/Dark automated renders at **960 DIP / 96 DPI** and **480 DIP / 240 DPI** are in `artifacts/rules-quiet-renders-final`; normal drag-highlight and narrow catalog/double-digit examples were inspected. Native physical dragging, screen-reader interaction and edge-scroll dwell remain live checks, not claims based on renders.

An isolated WPF diagnostic confirmed `UIElementAutomationPeer.CreatePeerForElement(new Border())` returns null. The new row automation peer corrects that demonstrated gap; compiled tests verify the actual peer's name, position, help and focusability.

The earlier Calendar timeout was in `WindowControlsRetainModalAndDraftThenCloseInEveryState(Light, Normal)` at its unchanged **45-second action** deadline, not the 120-second aggregate deadline. Test-only bounded phase breadcrumbs now distinguish owner show/layout, day/Trade loads, maximize/minimize/restore, resize, close veto, dismissal, focus and cleanup. No assertion, deadline, concurrency or production Calendar behavior changed. A passing rerun does not establish a cause or fix for that earlier timeout.

Final focused checks after the accessibility correction: **6/6**. Final complete parallel Release: **4,038/4,038**, zero failures/skips (**490 Domain, 753 Application, 1,249 Infrastructure, 1,546 Desktop**), `artifacts/m145-load/rules-quiet-final-full`. Calendar native passed **87/87 in 113.544 seconds**, leaving **6.456 seconds** to its unchanged 120-second deadline. Its four instrumented modal actions took **2.804–3.490 seconds**. This limited headroom remains a timing risk.

The first complete run was **4,037 passed / 1 failed**: the separate `NativeUnhandledDispatcherCallbackFailsItsChildWithTheOriginalError` harness probe hit its 30-second child deadline after its synthetic exception handler was reached. The same probe exited within **7.780 seconds** in the final run. No causal fix was established for that intermittent exit delay or the previous modal timeout; [raw chronology and measurements](ci-wpf-tests.md#quiet-rules-reordering--calendar-follow-up-13-october-2026) retain both outcomes. No retry, assertion removal, serialization or deadline extension was added.

Release build: **0 warnings/errors**. EF model consistency: **no pending changes**, using the isolated design-time context. `git diff --check` and the new-file whitespace check passed. No production data, providers, Git writes or M18.6. Branch remains `develop`, HEAD `35f9f48149174fc4c9629a6057dac0b0a60dbe19`. These uncommitted changes have no matching GitHub Actions acceptance; local green does not establish live mouse/keyboard or CI acceptance.

Exact changed files (10 modified, 1 new):

- `README.md`
- `docs/trading-rules.md`
- `docs/ci-wpf-tests.md`
- `src/PersonalTradingJournal.Desktop/ViewModels/Rules/RulesViewModel.cs`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.Reordering.cs`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RuleReorderRow.cs` (new)
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesOrderTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/TestDoubles/SyntheticKeyboardState.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Calendar/CalendarDayModalWindowTests.cs` (diagnostics only)

## Persistent Rule order — 13 October 2026

The page-only heading **“Правилата са, за да се спазват!”** is centered, accent-colored and wrapping above Create/Refresh. The shared application heading is unchanged.

- Drag the numbered ↕ handle to the accent insertion line above/below a row. Edit, Delete and editor fields do not initiate drags. Near-edge drag motion scrolls the page. Escape/outside-drop cancellation writes nothing.
- Keyboard: Tab to the named reorder handle, then Up/Down; Shift+F10 opens equivalent Move up/down actions. First/last boundaries disable unavailable moves. After a move the same Rule's handle is focused and brought into view. Numbers recalculate from verified persisted order and are neither Rule IDs nor revisions.
- Reordering uses the existing unsaved-change guard before disrupting an editor. A veto retains the form, text and order. Failed/conflicting/cancelled writes reload actual persisted order and retain entered fields; failed readback reports an error, not verified success. No optimistic local shuffle or automatic retry.
- Complete list loading still uses cancellable 20-row queries. Every page must have the same catalog version/count, with no duplicates; concurrent changes reject a partial/mixed list.

### Storage and portability

Additive migration **`20261013102243_AddTradingRuleOrder`** adds `TradingRulePositions` and a singleton `TradingRuleCatalogState` (19 migrations total). It initializes active global Rules using the previous SQLite Name/RuleId order; legacy scoped Rules remain excluded and unchanged. Positions reference original Rule identity/revision 1. New Rules append; prose/typed-condition revisions keep their position; deletion removes that position and closes the gap. A trigger updates the catalog version in the same transaction as every global Rule append.

Move-before (or move-to-end) requires the catalog version last read. A SQLite immediate writer transaction rechecks source/target/version, permutes the affected positions in one statement and increments the version. Competing create/edit/delete/move operations conflict rather than silently overwriting order. A failure rolls everything back. Cancellation is checked before commit; an already completed commit is read back rather than falsely reported as rolled back. SQLite busy acquisition follows the existing provider timeout; work runs off the WPF thread.

Rule definitions, immutable revision numbers, typed conditions, assessments and saved AI snapshots are not rewritten by moves. Backup manifest remains v1 and preserves the complete current-schema database. JSON export **v8** explicitly includes `tradingRulePositions` (ruleId, initialRevision, zero-based position) and `tradingRuleCatalogState` (id/version). Even an empty export has this one metadata singleton, not a user Rule. Four CSVs are unchanged; exports are not backups. Older exports remain readable documents. Older-schema archives, including the immediately preceding schema, still require a future staged-upgrade path and are rejected by preflight/restore today.

### Verification

Started on clean `develop` at `56fbc5d4a446a3b5ebbd23eb3f4d4788c355ac8c`; preserved the existing implementation. Synthetic data only.

- Focused: **272/272 passed**, zero failures/skips (22 Domain, 14 Application, 168 Infrastructure, 68 Desktop), `artifacts/m145-load/rules-order-focused-verified`. Additional model/foreign-key integrity checks: **10/10**, `artifacts/rules-order-integrity`.
- Coverage includes second-above-first and move-to-end, first/last keyboard boundaries, dirty-editor veto, cancellation/failure/stale catalog, concurrent SQLite writers, rollback after the position UPDATE, legacy name/ID initialization, prose-edit position retention, new-row append, delete gap closure, fresh services/ViewModel restart and backup/preflight/offline restore/recovery/export.
- Compiled WPF verifies heading text/alignment/wrapping, accessible handles/menu, routed Down key and shared drop path, renumbering without revisions, themed insertion lines, double-digit badges, right-aligned actions and retained inline validation/scroll behavior. Inspected Light/Dark catalog/insertion/editor/numbered renders at **960 DIP / 96 DPI** and **480 DIP / 240 DPI**, `artifacts/rules-order-renders`.
- Development checks caught incomplete schema/table/singleton expectations and two test-fixture mistakes (fake content-version tracking and synthetic key presentation source). Corrected the exact assertions/fixtures, without removing behavior checks.
- The first complete run, `artifacts/m145-load/rules-order-full-final`, had **4,036 passed / 2 failed**: only the separate model record/FK inventory omitted the new order records. Desktop **1,546/1,546** passed; native **87/87 in 109.964 s**, **10.036 s** headroom. Those inventory assertions were updated to explicitly verify the new records and restrictive composite FK, and all ten integrity tests passed. The final full-run result is recorded below; an isolated pass is not full acceptance.

- **Final complete parallel Release is not green:** `artifacts/m145-load/rules-order-full-verified`, **3,952 passed / 86 failed / zero skipped** out of 4,038 (490 Domain, 753 Application, 1,249 Infrastructure passed; Desktop 1,460 passed / 86 failed). All Rules checks passed. The 86 Desktop failures propagate the isolated Calendar native result.
- First underlying failure: `CalendarDayModalTests.WindowControlsRetainModalAndDraftThenCloseInEveryState(Light, Normal)`, `CalendarDayModalWindowTests.cs:178`. Dispatcher acquisition completed in **8 ms**; the unchanged **45-second STA action deadline** expired at **45.011 s** in phase `test action`, thread 19 still alive. No finer operation is established by this breadcrumb. The child refused subsequent STA work; its partial TRX records 46 passed / 5 failed before termination. Its supervisor exited nonzero at **111.462 s**, before the 120-second aggregate deadline. This is an unresolved Calendar timeout, not a Rules assertion failure or proof of a specific scheduling/product cause. No retry, skip, deadline, assertion or concurrency change was made.
- Rules compiled child passed in **9.628 s** in the final full run. Release build **0 warnings/errors**, EF model consistency and tracked/new-file whitespace checks pass.
- Final worktree: **33 changed files** (24 modified, 9 new), no staged changes; branch/HEAD remain `develop` / `56fbc5d4a446a3b5ebbd23eb3f4d4788c355ac8c`. Full-suite acceptance remains open.

Live pointer dragging, edge-scroll dwell behavior and screen-reader interaction remain unverified; automated WPF layout/routed-key/drop-operation checks are not live acceptance. No production data or providers, Git writes or M18.6 work. Uncommitted changes cannot have a matching GitHub Actions run.

Remaining manual checks, using an isolated journal only: drag the second handle above the first and check insertion/edge scrolling; Refresh, navigate back and restart to confirm order; Tab/Up/Down/Shift+F10 in Light/Dark at minimum width, including a dirty-editor veto. Check screen-reader announcements of Rule name, position and operation result.

### Exact changed files — persisted order

- `README.md`
- `docs/backup-restore.md`
- `docs/trading-rules.md`
- `src/PersonalTradingJournal.Application/Backups/IPortableExportService.cs`
- `src/PersonalTradingJournal.Application/Rules/ITradingRuleOrderStore.cs`
- `src/PersonalTradingJournal.Application/Rules/ITradingRuleReader.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Rules/RulesViewModel.cs`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.Reordering.cs`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml`
- `src/PersonalTradingJournal.Infrastructure/Backups/PortableExportSchema.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Configurations/TradingRuleCatalogConfigurations.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/JournalDbContext.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Migrations/20261013102243_AddTradingRuleOrder.Designer.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Migrations/20261013102243_AddTradingRuleOrder.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Migrations/JournalDbContextModelSnapshot.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/PersistenceServiceCollectionExtensions.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Records/TradingRuleCatalogRecords.cs`
- `src/PersonalTradingJournal.Infrastructure/Rules/TradingRuleRepository.Order.cs`
- `src/PersonalTradingJournal.Infrastructure/Rules/TradingRuleRepository.Reads.cs`
- `src/PersonalTradingJournal.Infrastructure/Rules/TradingRuleRepository.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesOrderTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesSqliteTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewModelTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Backups/PortableExportTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Initialization/JournalDatabaseInitializerTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Integration/ProductionPersistenceIntegrationTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Integrity/SqlitePersistenceIntegrityTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Migrations/InitialMigrationTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Rules/TradingRuleOrderTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Rules/TradingRulePersistenceTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Rules/TradingRulePortabilityTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Setups/PlaybookPersistenceTests.cs`

## Optional Criterion and numbered Rules — 13 October 2026

This earlier refinement introduced optional Criterion and numbered rows; the persisted-order section above supersedes its name/identity sorting:

- **Rule** replaces the “Rule name” UI/accessibility label. Meaningful Rule text remains required, with the existing **120-character** limit; the stored property/column remains `Name` to preserve identities and compatibility. Internal line breaks are retained. Its editor now matches Criterion: 100-DIP height, the same available width (maximum 760 DIP), multiline wrapping, vertical scrolling and no horizontal scrollbar.
- **Criterion** is optional supporting prose (0–4,000 characters). Blank/whitespace-only global Criterion becomes an empty string under the existing trim convention, never invented prose. Saving an existing Rule can clear it. The list collapses the Criterion text element when empty. Optional accessibility/help and validation reflect this; required Rule and over-limit Criterion errors remain independent of the ten-second action message.
- Circular, accent-bordered number badges show **1, 2, 3…** in the repository's deterministic name/identity order. Numbers are recalculated after complete load, Save, Delete and Refresh. They are display positions only, not identifiers, revisions, interactive checkboxes or proof of adherence. Stable Rule IDs still determine editing, deletion and historical references. Double digits fit without overlapping wrapped text or right-aligned actions; badges can grow for longer numbers.

### Persistence and compatibility

Domain/Application global definitions accept an absent Criterion; the legacy scoped-definition constructor retains its original requirements and read-only semantics. Typed automatic conditions are independent of this optional prose. Prose-only editing retains their exact values and the existing hidden evidence description. Assessment outcomes, sufficiency requirements, selection, calculation and concurrency rules are unchanged.

SQLite previously required nonempty Criterion. Additive migration **`20261013090509_OptionalGlobalRuleCriterion`** rebuilds that CHECK transactionally, copies all existing rows unchanged, reinstates revision/assessment triggers and checks foreign keys. Empty Criterion is permitted for global definitions only. Current-schema migration history now contains 18 migrations. A downgrade that cannot represent an empty Criterion fails before replacing history; it does not manufacture text.

Backup manifest v1 and JSON export v7 retain their existing fields/types and exact empty strings. Complete backup → preflight → offline restore/recovery tests include an empty-Criterion Rule and its assessment. Export verifies empty `criterion` alongside retained typed conditions and references. Existing current-schema-only restore policy is unchanged: archives from older schemas, including the immediately preceding schema, need a future staged upgrade and are rejected today, not silently migrated during restore.

### Verification and limits

Started on clean `develop` at `ff8f9c0d12ccdc04f81d6e0460d4e6751921e414`; all previous work was already committed and preserved. Synthetic data only.

- **161 focused tests passed** (22 Domain, 14 Application, 62 Infrastructure, 63 Desktop), zero failures/skips: `artifacts/m145-load/rules-numbered-focused-final`.
- New coverage: optional/whitespace Criterion, required Rule/unchanged limits, immutable revisions and stale writes, SQLite create/clear/fresh-services reload, preserved legacy scoped data, typed checks/assessment text across migration, downgrade refusal, backup/preflight/restore/recovery/export, and numbering after create/delete/refresh.
- First focused run exposed two new-test fixture mistakes (missing TimeProvider construction and an incorrect ordinal-name ordering expectation). Both were corrected without changing production behavior or weakening assertions; the final focused run passes.
- Compiled WPF exercises twelve rows, double-digit badges, collapsed empty Criteria, equal-width/100-DIP editors, required/optional accessibility, multiline wrapping, invalid Rule focus, timed-feedback validation persistence, guarded inline switching, Save/Cancel, wheel/PageDown and owner close. Light/Dark catalog/create/edit/validation/numbered renders at **960 DIP / 96 DPI** and **480 DIP / 240 DPI** were inspected in `artifacts/rules-numbered-renders`; these are automated renders, not live input.
- Final complete parallel Release: **4,031 passed, zero failures/skips** (490 Domain, 753 Application, 1,247 Infrastructure, 1,541 Desktop), `artifacts/m145-load/rules-numbered-full-final`. Calendar native **87/87 in 66.583 seconds**, **53.417 seconds** headroom to its unchanged 120-second deadline; grid **17.893 seconds**, Rules WPF child **9.296 seconds**. No Calendar/Journal timeout occurred; this is not a guarantee against future load variability.
- Release build: **0 warnings/errors**; EF model consistency, `git diff --check` and new migration whitespace checks pass. Final branch/HEAD remain `develop` / `ff8f9c0d12ccdc04f81d6e0460d4e6751921e414`; 23 files are uncommitted (21 modified and two new migration files).

Live mouse/keyboard and screen-reader checks remain open. Uncommitted changes cannot have matching GitHub Actions verification. No production data, provider calls, Git writes, assessment/automatic-check changes, deadline increases or M18.6 work.

### Exact changed files — optional Criterion

- `README.md`
- `docs/backup-restore.md`
- `docs/trading-rules.md`
- `src/PersonalTradingJournal.Application/Rules/TradingRuleContracts.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Rules/RulesViewModel.cs`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml`
- `src/PersonalTradingJournal.Domain/Rules/TradingRuleDefinition.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Configurations/TradingRuleRecordConfigurations.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Migrations/JournalDbContextModelSnapshot.cs`
- `tests/PersonalTradingJournal.Application.Tests/Rules/TradingRuleUseCaseTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesFeedbackTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesSqliteTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewModelTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewTests.cs`
- `tests/PersonalTradingJournal.Domain.Tests/Rules/GlobalTradingRuleTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Initialization/JournalDatabaseInitializerTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Integration/ProductionPersistenceIntegrationTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Migrations/InitialMigrationTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Rules/GlobalRuleCatalogTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Rules/TradingRulePersistenceTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Rules/TradingRulePortabilityTests.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Migrations/20261013090509_OptionalGlobalRuleCriterion.Designer.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Migrations/20261013090509_OptionalGlobalRuleCriterion.cs`

## Timed feedback and complete catalog — 13 October 2026

This section supersedes the pagination presentation described below. Rules shows a single, fixed top feedback box above its scrollable actions, list and editor. Information is blue, verified success green, and errors red, using shared Light/Dark resources and explicit text labels rather than color alone. Create, Edit, Save, Cancel, Delete, Refresh, declined confirmations and failures replace the previous message. The latest message expires after ten seconds; a cancelled older timer cannot dismiss its replacement. Leaving the destination cancels its feedback timer. Loading/saving cancellation remains reachable independently of the feedback lifetime.

Field errors and the form validation summary have independent lifetimes and remain until corrected. Feedback announcement is polite and does not focus or scroll anything. Existing first-invalid-field focus, editor-opening focus and unsaved-change guards are unchanged.

There is no page indicator or Previous/Next UI. The ViewModel gathers the repository's bounded 20-row pages on a worker task (SQLite async APIs can otherwise complete synchronously on the UI thread), preserving name/identity ordering. Only a complete result replaces the catalog. Cancellation, failed later reads, inconsistent counts, missing rows or duplicate identities leave the previous list and entered fields intact and request Refresh. No retries, unbounded database query, repository limit changes or partial-catalog success. The list itself materializes all loaded Rules; unusually large catalogs still have proportional memory/layout cost. Pages are individual repository snapshots, not a new catalog-wide transaction; concurrent external changes detected during paging require Refresh, and writes retain their existing revision rechecks.

Each row has a small noninteractive, theme-aware list bullet, accessible as “Rule list item”; it is not a checked/adherence state. The name, criterion and any existing typed condition stay beside it, with Edit/Delete at the far right and the shared editor underneath its exact row. Create remains above the list.

### Verification

- Started on clean `develop`, HEAD `48c66e0bf3e36051600874847b7e80ebeea72804`; preserved all committed prior work.
- **61 focused Desktop tests passed**, zero failures/skips: `artifacts/m145-load/rules-feedback-focused`. Covers 0/20/21/40/105 rows, deterministic complete loading, later-page cancellation/failure, count/duplicate changes, timed replacement/expiry, validation persistence, action feedback and existing SQLite save/guard tests.
- Compiled WPF checks retain inline placement, switching veto, correct Save/Cancel targeting, wheel/PageDown, field geometry and owner-close assertions. Added fixed top feedback placement, themed states, no pagination, marker/action separation and focus preservation when feedback expires.
- Inspected automated catalog/create/edit/validation renders in Light/Dark at 960 DIP / 96 DPI and 480 DIP / 240 DPI: `artifacts/rules-feedback-renders`. A 400-DIP viewport exercises scrolling; these are not live keyboard/mouse observations. Feedback heading/background contrast ratios are 6.42/7.23 (Light/Dark information), 5.11/5.94 (success) and 4.70/5.33 (error).
- Final complete parallel Release: **4,025 passed, zero failures/skips** (488 Domain, 752 Application, 1,246 Infrastructure, 1,539 Desktop), `artifacts/m145-load/rules-feedback-full-final`. Calendar native **87/87 in 83.482 seconds**, **36.518 seconds** headroom to its unchanged 120-second aggregate deadline; grid **32.970 seconds**. Rules compiled-WPF child passed in **7.594 seconds**. No Calendar/Journal timeout occurred; one pass does not eliminate load-dependent timing risk.
- Release build: **0 warnings, 0 errors**. EF reports no pending model changes; `git diff --check` and new-file whitespace checks pass. No schema, repository query, assessment, automatic-check, test deadline or concurrency changes.
- Final branch/HEAD remain `develop` / `48c66e0bf3e36051600874847b7e80ebeea72804`. Nine files are uncommitted (eight modified, one new), listed below.

Remaining acceptance: live mouse/keyboard and screen-reader announcements, and GitHub Actions for the user's resulting commit. Uncommitted changes cannot have matching CI verification. No production journal, provider calls, commits/push/merge or M18.6.

Exact changed files:

- `README.md`
- `docs/trading-rules.md`
- `src/PersonalTradingJournal.Desktop/Resources/Themes/LightTheme.xaml`
- `src/PersonalTradingJournal.Desktop/Resources/Themes/DarkTheme.xaml`
- `src/PersonalTradingJournal.Desktop/ViewModels/Rules/RulesViewModel.cs`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewModelTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesFeedbackTests.cs` (new)

## Inline editor layout — 13 October 2026

The redundant **Rule editor** heading and explanatory sentence are removed. Rule name and Criterion labels, required-field accessibility, inline errors and the error summary remain. One shared form template is instantiated above the list for Create, or immediately under the edited Rule's header/actions and before the next row. Placement follows the captured Rule ID, never a row index or displayed name. Other rows remain visible/reachable through the page scrollbar.

Existing commands still own validation, concurrency, Save readback, Cancel and unsaved-change confirmation. A declined row switch/Create/Cancel keeps the same form and text. Accepted switching moves the form to the correct row. Successful Save or accepted Cancel closes that form; clean Edit → Create opens blank fields above the list and hands focus to the new form. On ordinary edit opening, the selected header and first field are brought into view together where the viewport permits. Closing restores focus to the matching Edit button when present, otherwise Create.

The page/count indicator and Previous/Next controls now sit **below the list**, aligned to its right edge. The indicator can wrap above the grouped navigation buttons without overlap. Paging limits, order, guards and availability are unchanged. There are no persistence, schema, assessment, automatic-check, deadline or concurrency changes in this refinement.

Started on clean `develop` at `9219f57cb3dbbb0cbd262266c2b875b08c351bb1`; prior work was already committed and remains intact. Focused Desktop verification: **54 passed, zero failures/skips**, `artifacts/m145-load/rules-inline-focused-final`. This includes SQLite-backed existing Save tests, captured-identity placement, vetoed and accepted switching, correct Save/Cancel targeting, empty Create fields, unchanged pagination guards, validation and owner-close protection.

Compiled WPF checks use three distinct Rules and one shared form in **Light/Dark, 960 DIP / 96 DPI and 480 DIP / 240 DPI**, with a 400-DIP viewport for scrolling. Assertions verify the form is inside the selected row and before the next row, only one form exists, Create is above the list, the footer is below the list/right-aligned, actions remain accessible, and declined switching preserves the same controls and text. Existing wheel, PageDown, validation, field geometry and Save reachability assertions remain. Real owned-window automation verifies first-invalid-field logical focus, selected-row visibility, and clean Edit → Create focus when `IsEditing` remains true. Catalog/create/edit/validation renders in ignored `artifacts/rules-inline-renders` were inspected; these are automated WPF renders, not live input observations.

Verification uses only synthetic data. Live mouse/keyboard and screen-reader checks and a GitHub Actions run for the resulting committed changes remain separate, open gates. No M18.6, production access or commit/push/merge.

Final full parallel Release: **4,018 passed, zero failures/skips** (488 Domain, 752 Application, 1,246 Infrastructure, 1,532 Desktop), `artifacts/m145-load/rules-inline-full-final`. Calendar native **87/87 in 104.711 seconds**, **15.289 seconds** headroom against the unchanged 120-second aggregate deadline; grid **34.647 seconds**. No Calendar or Journal timeout occurred, but this is not a claim to eliminate load-dependent timing risk. Release build: **0 warnings/errors**; design-time EF reports no pending model changes, and whitespace checks pass. HEAD/branch are unchanged; final worktree contains the seven modified files below, no new files. No matching CI run can verify this uncommitted tree yet.

Exact changed files:

- `README.md`
- `docs/trading-rules.md`
- `src/PersonalTradingJournal.Desktop/ViewModels/Rules/RulesViewModel.cs`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewModelTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewTests.cs`

## Simplified editor — 13 October 2026

This is the current UI behavior, superseding the authoring controls in earlier milestone reports below. The global catalog's editor contains **Rule name** (1–120 characters) and **Criterion** (1–4,000 characters) only. Both remain required, with inline errors, first-invalid-field focus/scroll and unsaved-edit guards. Required evidence, the typed-check checkbox, metric, P&L basis, maximum loss and currency inputs are removed. A new entry has no automatic criterion and is manual-only; no threshold or evidence text is invented.

Prose editing carries forward the selected persisted revision's exact evidence description and complete typed criterion. Existing automatic checks still run only through the explicit assessment **Run checks** action. Each active typed Rule displays a read-only sentence in its catalog row: Trade or New York closed-day metric, Gross or strict Net (all costs known), exact decimal loss threshold, currency and strict `>` comparison (equality passes). Ordinary manual Rules have no extra check explanation. Assessment eligibility, historical evaluations, currency/Account boundaries and source checks are unchanged.

Rows use a flexible name/statement column and an auto-sized right-hand Edit/Delete column, with 12-DIP outer padding. Long names, statements and check explanations wrap without pushing actions off screen; the full statement remains in its tooltip. The compact editor has no hidden automatic authoring state. Failed, stale or cancelled saves keep entered text, and a successful save still requires exact database readback.

### Persistence and compatibility

Migration `20261012214801_OptionalGlobalRuleEvidence` relaxes only the global Rule evidence-description minimum from one character to zero. `requiredEvidence = ""` means **no authored description**, not zero evidence, an automatically passed assessment or fabricated placeholder. Nonempty historical descriptions retain their exact persisted values; legacy scoped definitions still require their original description and remain read-only. Name, statement and actual assessment-evidence requirements are unchanged.

SQLite requires a transactional table rebuild to change the CHECK constraint. The migration copies every revision unchanged, preserves the primary key/index and all Rule/assessment insertion and immutability triggers, and checks foreign keys before committing. Downgrade refuses new empty descriptions instead of inventing replacement text. No assessment, criterion, revision number or source relationship is rewritten. Complete backup/preflight/restore/recovery retain both empty new descriptions and old typed history; exact-current-schema compatibility still applies. JSON export remains v7: fields and data types are unchanged, with empty global evidence descriptions explicitly permitted. Exports are not backups.

### Verification for this refinement

Started with a clean `develop` worktree at `ec9b9418c4bd8ce0f09e7a9469fff9cc47fd306f`; prior changes were already committed. HEAD/branch remain unchanged. Final worktree: **21 changed files** (19 modified, two new migration files). Only synthetic data is used. No M18.6, production data, AI requests or Git writes.

Focused verification: **186 passed, zero failures/skips** (Domain 12, Application 21, Infrastructure 100, Desktop 53), recorded in ignored `artifacts/m145-load/simplified-rules-focused-final`. Tests cover two-field validation, new manual-only creation, typed-condition/evidence retention through prose edits and conflicts, SQLite restart/migration, immutable assessment retention, downgrade rejection, backup/preflight/restore/recovery and export of absent descriptions.

Final complete parallel Release: **4,017 passed, zero failures/skips** (Domain 488, Application 752, Infrastructure 1,246, Desktop 1,531), `artifacts/m145-load/simplified-rules-full-final`. Calendar native **87/87 in 114.719 seconds**, **5.281 seconds** headroom to the unchanged 120-second deadline; grid **29.338 seconds**. No Calendar or Journal timeout occurred. Limited headroom remains load-dependent; no timing or concurrency changes were made. Release solution build: **0 warnings/errors**. Design-time in-memory EF model consistency and tracked/new-file whitespace checks pass.

Compiled WPF checks pass in Light/Dark at **960 DIP / 96 DPI** and **480 DIP / 240 DPI**, using a deliberately short 400-DIP viewport to retain meaningful scrolling coverage after removing fields. Catalog, editor and error renders are in ignored `artifacts/simplified-rules-renders` and were inspected. Assertions check same-row actions, Delete flush to the right content edge (within 1 DIP, plus 12-DIP card padding), no overlap with wrapping text/condition, accessible names, focusability, first-invalid-field logical focus and reachable Save/Cancel. There are no check inputs or Required evidence editor controls.

The initial focused run caught two test updates: an obsolete third-field case and reference equality on a rehydrated revision. The former now tests the two surviving fields; migration retention compares the full serialized assessment and evaluation contents instead of object identity. No product assertions, test deadlines, concurrency bounds or isolation protections were weakened.

Live mouse/keyboard and screen-reader checks remain open. Automated compiled WPF checks/renders are not live acceptance. The changed tree is uncommitted and therefore cannot have a matching GitHub Actions run; user commit/push and the matching workflow result remain a separate gate.

### Exact changed files — simplified editor

- `README.md`
- `docs/backup-restore.md`
- `docs/trading-rules.md`
- `src/PersonalTradingJournal.Desktop/ViewModels/Rules/RulesViewModel.cs`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml`
- `src/PersonalTradingJournal.Domain/Rules/TradingRuleDefinition.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Configurations/TradingRuleRecordConfigurations.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Migrations/20261012214801_OptionalGlobalRuleEvidence.Designer.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Migrations/20261012214801_OptionalGlobalRuleEvidence.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Migrations/JournalDbContextModelSnapshot.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/AutomaticRuleViewModelTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesSqliteTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewModelTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewTests.cs`
- `tests/PersonalTradingJournal.Domain.Tests/Rules/GlobalTradingRuleTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Initialization/JournalDatabaseInitializerTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Integration/ProductionPersistenceIntegrationTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Migrations/InitialMigrationTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Rules/GlobalRuleCatalogTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Rules/TradingRulePersistenceTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Rules/TradingRulePortabilityTests.cs`

## Global catalog refinement — before M18.6

**Current behavior supersedes the scoped authoring and archive/history UI described in the milestone reports below.** Planning → Rules is a global catalog of general trading principles. A row shows its name, short statement, Edit and confirmed destructive Delete. The editor has no Account selector or Trade/day applicability. There are no assessment/source links, revision numbers, revision browsing, or Archive/Reopen controls on this page. Save is acknowledged briefly only after exact persisted readback; validation, conflicts, cancellation and failed readback retain entered fields. Required-field focus and unsaved switching/navigation/window-close guards remain.

An optional **check metric** belongs to a typed criterion, not to the Rule's ownership: maximum closed loss per Trade or per New York closure day, with Gross/strict Net basis, threshold and currency. Manual assessments can reference a global principle from either workflow. Run checks selects active global rules by `RuleCheckCapability`, without filtering definitions by Account. The **assessment target** still carries the exact Trade/day and explicit exact-Account or aggregate scope. Evidence, costs, currencies, outcomes and the `closed-loss/1` calculator are unchanged.

### Existing scoped definitions and deletion

Additive migration `20261012205801_GlobalTradingRuleCatalog` adds `IsGlobal` (default false for existing rows) and nullable `CheckCapability`. It does not rewrite any old Rule or assessment. Legacy scoped definitions are **read-only compatibility data**, excluded from the global catalog and new manual/automatic assessments. Retained assessments remain readable in Trade/day assessment dialogs via **Rule assessment history**, including unavailable targets. A user who wants the old principle in the global catalog must explicitly create a new global Rule with a new identity; no automatic conversion, widening, merging or reassignment occurs.

New Domain authoring accepts name, statement, required-evidence description and optional typed criterion, with no target or Account parameter. The old constructor and persisted applicability/scope columns are a compatibility envelope for immutable legacy reads. For `IsGlobal=true`, those old columns have fixed neutral storage values (Trade=1 / AllAccounts=1 / null Account) and **are not definition applicability or an assessment filter**. The global marker and typed capability are authoritative. SQLite rejects new legacy inserts, attempted promotion of a legacy identity, inconsistent typed metadata, and reopening a deleted global identity. Internal revision numbers continue monotonically.

Delete appends an inactive internal tombstone under the same SQLite immediate write transaction and expected-revision check. All revisions and all existing/concurrently committed assessments are retained unconditionally; no reference-dependent hard-delete or cascade can race with a new assessment. The current revision and reference relationship are protected by the transaction and restrictive foreign keys. If Delete wins the write reservation, a later assessment with the prior revision is rejected. If an assessment commits first, Delete retains it. The Rule disappears from the active catalog, cannot be reopened there, and its original historical wording is never reinterpreted. Cancelled confirmation writes nothing; stale Delete requires Refresh.

### Portability and verification

Complete archive format v1 still includes the whole database. Current-schema preflight/restore/recovery preserve global flags, capabilities, tombstones, legacy definitions and assessments. Older-schema archives are rejected without modifying installed data; staged upgrade remains deferred. A schema downgrade is explicitly blocked once global definitions exist because the old schema cannot represent their meaning safely. Logical JSON export is **v7**, adding `isGlobal` and `checkCapability`; four CSVs and screenshot-metadata-only policy are unchanged. Earlier exports retain their original scoped meaning and are not backups.

### Global catalog verification — 13 October 2026

Started on clean `develop`, HEAD `40ad8aeb28486d3961ebaae40282222547b65cfd`; prior work was already committed and remains intact. **41 files** are modified/new (37 tracked edits, four new files), including one additive migration and its designer. No production data, provider calls, commit, push or merge; M18.6 is not started.

| Scenario | Result and evidence |
| --- | --- |
| Global definitions and independent assessment targets | Passed: Domain/Application tests validate global authoring, legacy rejection, separate Trade/day/Account assessment identities, revision conflicts and missing evidence. |
| Existing scoped data | Passed: synthetic pre-refinement SQLite data migrates without broadening or rewriting its original Account, text or assessment; retained history is readable but legacy definitions cannot be authored or checked. |
| Confirmed Delete and races | Passed: SQLite concurrent assessment/Delete, stale revision, immutable historical text, restart and tombstone checks; ViewModel cancellation/failure/conflict preserve the list and entered fields. No cascade deletion. |
| Typed checks | Passed: global per-Trade and per-day capabilities are selected across different Accounts; exact assessment scopes, strict Net, missing costs, currencies, idempotency and source conflicts remain covered. |
| Catalog, paging and guards | Passed: 20/21/40-row page boundaries, last-row deletion reconciliation, validation recovery, failed row read, verified Save, unsaved navigation and actual MainWindow closing-path tests. |
| Portability | Passed: complete backup → preflight → offline restore/recovery and export v7 retain global definitions, deleted-rule history, check capabilities and assessment evidence. Schema inventories and unsupported-schema rejection pass. |
| Compiled WPF | Passed: Light/Dark at 960 DIP / 96 DPI and 480 DIP / 240 DPI; catalog/editor/validation and assessment renders inspected in ignored `artifacts/global-rules-renders`. Focusability, accessible names, first-invalid-field logical focus, scrolling and reachable actions asserted. |
| Live interaction | Not performed: actual user mouse/keyboard and screen-reader announcements remain unverified. Renders and owned-window test automation are not live acceptance. |
| Matching GitHub Actions | Open: these changes are uncommitted, so no workflow can have tested the exact resulting tree yet. Workflow remains main pushes / PRs targeting main; user commit/push and a matching successful run are required. |

**Focused: 184 passed, zero failed/skipped** (Domain 11, Application 21, Infrastructure 99, Desktop 53), `artifacts/m145-load/global-rules-focused-complete`. **Final complete parallel Release: 4,015 passed, zero failed/skipped** (Domain 487, Application 752, Infrastructure 1,245, Desktop 1,531), `artifacts/m145-load/global-rules-full-final`. The final full build/run also covers the last legacy typed-summary presentation correction.

Calendar native **87/87**, **109.707 seconds**, **10.293 seconds** headroom to its unchanged 120-second deadline; grid **20.590 seconds**. No Calendar or Journal timeout occurred. Timing remains load-dependent; no deadlines, concurrency bounds, skips, retries or isolation protections were changed. Release solution build: **0 warnings, 0 errors**. Design-time in-memory EF consistency: **no pending changes**. Tracked/new-file whitespace checks pass.

The first focused run exposed one schema-inventory assertion with the two new columns in the wrong expected order; corrected before the green runs. New row-edit error handling prevents a failed read from opening an unverified editor or hiding its error. No claim is made that older live acceptance gaps or GitHub CI have been resolved.

Remaining isolated manual checklist: create/edit/delete a global principle; decline dirty-editor navigation; inspect retained assessments from a Trade and day after deleting the rule; run both typed metrics for two different Accounts; verify Tab order, confirmation focus and screen-reader error announcements in both themes at minimum width/240 DPI.

### Exact changed files — global catalog refinement

- `README.md`
- `docs/backup-restore.md`
- `docs/trading-rules.md`
- `src/PersonalTradingJournal.Application/Backups/IPortableExportService.cs`
- `src/PersonalTradingJournal.Application/Rules/ITradingRuleReader.cs`
- `src/PersonalTradingJournal.Application/Rules/TradingRuleContracts.cs`
- `src/PersonalTradingJournal.Application/Rules/TradingRuleUseCases.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Rules/RuleAssessmentViewModel.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Rules/RulesViewModel.cs`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RuleAssessmentView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml.cs`
- `src/PersonalTradingJournal.Domain/Rules/AutomaticRuleCriterion.cs`
- `src/PersonalTradingJournal.Domain/Rules/TradingRuleAssessment.cs`
- `src/PersonalTradingJournal.Domain/Rules/TradingRuleDefinition.cs`
- `src/PersonalTradingJournal.Infrastructure/Backups/PortableExportSchema.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Migrations/20261012205801_GlobalTradingRuleCatalog.Designer.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Migrations/20261012205801_GlobalTradingRuleCatalog.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Migrations/JournalDbContextModelSnapshot.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Records/TradingRuleRecords.cs`
- `src/PersonalTradingJournal.Infrastructure/Rules/TradingRuleRepository.Automatic.cs`
- `src/PersonalTradingJournal.Infrastructure/Rules/TradingRuleRepository.Manual.cs`
- `src/PersonalTradingJournal.Infrastructure/Rules/TradingRuleRepository.Reads.cs`
- `src/PersonalTradingJournal.Infrastructure/Rules/TradingRuleRepository.cs`
- `tests/PersonalTradingJournal.Application.Tests/Rules/TradingRuleUseCaseTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/ManualAssessmentSqliteTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RuleAssessmentViewModelTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesSqliteTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewModelTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewTests.cs`
- `tests/PersonalTradingJournal.Domain.Tests/Rules/GlobalTradingRuleTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Backups/PortableExportTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Initialization/JournalDatabaseInitializerTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Integration/ProductionPersistenceIntegrationTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Migrations/InitialMigrationTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Rules/AutomaticRulePersistenceTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Rules/GlobalRuleCatalogTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Rules/ManualRuleDiscoveryTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Rules/TradingRulePersistenceTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Rules/TradingRulePortabilityTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Setups/PlaybookPersistenceTests.cs`

M18.1 established the Domain/Application foundation; M18.2 adds SQLite persistence and data portability; M18.3 adds Desktop management under Planning → Rules; M18.4 adds manual Trade/day assessments. M18.5 adds explicitly invoked typed checks below. There is no AI integration, free-text execution or background checking. Historical revisions are read exactly as recorded; earlier milestone reports below retain their original scope and results.

## M18.5 — Deterministic checks

### Supported contract and evidence

`AutomaticRuleCriterion` v1 defines a **maximum closed-loss** limit, a `Gross` or `StrictNet` basis and one uppercase three-letter currency. The nonnegative decimal limit is never rounded. A Rule revision's existing target determines the metric:

| Target | Metric and inclusion | Required evidence |
| --- | --- | --- |
| Trade | The exact Account/Trade's complete closed lifecycle P&L in the criterion currency. | At least one closed Trade; reconstructable executions/pricing; Gross. Strict Net additionally requires every execution's commission and fee. |
| New York day | Sum of closed lifecycle P&L attributed to that New York **closure date**, for the explicit exact Account or aggregate All accounts, only in the criterion currency. | At least one contributing closed Trade and complete required facts for **every** contributing Trade. No separate intra-day drawdown or broker balance calculation. |

The calculator uses the existing Domain `Trade.GrossPnL` / `Trade.NetPnL`; no new economics or estimated-Net formula. A **Confirmed violation** means P&L is strictly less than negative maximum loss. Equality, a smaller loss, zero P&L or a gain is **No violation** only when the evidence is complete. Unknown commissions/fees are counted per execution. Gross does not require costs; strict Net does. Even a large known gross loss cannot prove a strict-Net outcome when required costs are unknown. Decimal overflow is an operational error, never a recorded outcome.

No closed Trades in that currency, missing executions/unavailable lifecycle, unavailable Gross, or missing required costs yields **Cannot evaluate**, with coverage/explanation. A zero-Trade day is not a fabricated evidence-backed pass. Open/partial activity is excluded from the realized sum, with counts; it is not treated as flat or zero Net. Closed Trades spanning midnight belong only to their closure day. Candidate execution activity is queried using Calendar's half-open New York midnight UTC bounds (23/25-hour DST days), then reconstructed closure determines final inclusion. A Trade without executions has no reliable date and conservatively prevents a complete result in its currency. Invalid stored lifecycle data or IO/SQL errors fail the operation instead of becoming Cannot evaluate.

All accounts is an explicit aggregate target, retaining each source Account ID; a global rule may run on it or on an exact Account. An exact-account rule is eligible only for that exact target. Different currencies are never combined; other-currency sources retain identity and an exclusion count. Inactive but existing Accounts remain usable. Missing Accounts/Trades block new checks; history remains readable with changed/unavailable source labels. No Setup/Playbook association proves adherence. Journal prose and free-text Rule descriptions are not interpreted. Rules without a typed criterion—including older automatic-candidate definitions—are untouched by Run checks; no Not-assessed record is created.

### Explicit Desktop workflow and history

In Planning → Rules, enable the typed check and select basis, loss limit and currency. Saving creates a new immutable Rule revision; existing revisions are not backfilled. **Assess Trading Rules…** in Trade Details (including inline Calendar Trade details) and **Assess day Rules…** in Day Performance open the shared guarded assessment window. **Run checks** explicitly evaluates all applicable current typed rules, not just the selected manual rule. Opening, paging and Refresh never run checks. Manual fields are protected by the existing discard guard; declining it starts no operation. Selection and closing are blocked during a write, duplicate submissions are suppressed, and Cancel operation remains usable while bounded SQLite work runs off the WPF dispatcher.

Results display exact Rule revision, calculated versus manual attribution, evaluator version, target, coverage, explanation, UTC/New York recording time and source identities. Rules → Assessment history reads the same records. Corrections and calculated checks append; neither edits or relabels a manual record. An identical repeat returns its existing assessment ID even if a manual correction has since been recorded, leaving that correction as the latest record. Changed evidence or a new Rule revision can append a new result. Saved evaluation facts are historical, not a claim that current sources still comply.

### Transaction, limits and portability

Evaluator version is `closed-loss/1`. One read snapshot prepares the current eligible Rule set and source universe. A separate SQLite immediate write transaction re-reads and fingerprints that entire set—including new/deleted Trades, imported executions and revised/archived/new Rules—before calculating and appending. A mismatch returns Conflict with zero writes; there is no retry. The write reservation prevents another writer changing the checked state before commit. Source fingerprints, exact Trade/Account/currency facts, contributing/excluded coverage and ordered execution identities are saved with each result. A unique Rule/revision/target/evidence-fingerprint index enforces idempotency, including concurrent requests.

Work is bounded at **100 eligible rules, 1,000 candidate Trades and 10,000 executions per request**. Limits apply before publication, with no truncation or partial batch. Cancellation is checked through reads, reconstruction and before commit; the final commit is non-cancellable and returns the committed result. Busy/locked storage, overflow and unexpected failures are errors, not assessments. The desktop preserves entered manual fields on failure. Missing/changed sources do not rewrite prior calculated facts.

Additive migration `20261012194059_AddDeterministicRuleChecks` adds nullable criterion/evaluation JSON and evaluation fingerprint columns plus the unique index and narrow insertion guards. Old manual revisions/assessments remain byte-for-byte unchanged and have null typed metadata. The existing Rule envelope/source enum numbers remain compatible; the criterion and evaluator carry their own versions. Lifecycle changes retain the criterion; history update/delete guards remain. Rollback uses native SQLite DROP COLUMN rather than EF's trigger-breaking table rebuild, with a regression proving retained old history and immutability through downgrade/upgrade.

Complete **v1** archives contain the entire database and retain these fields through preflight, offline restore and recovery. Restore still requires exact current migration state; pre-M18.5 archives need the deferred staged-upgrade path. Logical export advances to **v6**, adding `automaticCriterionJson`, `evaluationJson` and `evaluationFingerprint` to the JSON-only Rules tables. Existing fields/four CSVs are unchanged. Earlier exports retain their original meaning but lack these facts; exports remain non-restorable. No AI/provider, screenshots, Trade economics, Journal rules or live-data replacement behavior changes.

### M18.5 verification

Work began on clean `develop`, HEAD `8ea74f7a6419aa45b69e84e7abb18a0b11c473ba`; prior M18 work was already committed. No commit, push or merge is performed here. Only isolated synthetic data is used; provider calls: **0**, production journal access: **none**. Automated WPF renders are not live keyboard, mouse or screen-reader acceptance.

Focused verification: **182 passed / 0 failed / 0 skipped** (Domain 9, Application 20, Infrastructure 106, Desktop 47), recorded in ignored `artifacts/m145-load/m185-focused-complete`. There are **30 new cases**: 12 calculation/contract, 12 SQLite, 6 ViewModel; existing compiled WPF, portability and schema checks were extended. The last tiny selected-rule typed-summary binding is additionally covered by the final full build/run. Tests cover strict boundary/equality, nullable costs, precision/overflow, currency and Account isolation, open/partial and empty evidence, both DST transitions, source/rule conflicts, concurrent idempotency, manual coexistence, cancellation/rollback, unavailable source reads, batch limits and migration retention. Backup → preflight → offline restore/recovery preserves the calculated metadata and idempotency; export v6 schema inventory covers every persisted field.

**Final complete parallel Release: 4,003 passed / 0 failed / 0 skipped**, with Domain **485**, Application **751**, Infrastructure **1,242**, Desktop **1,525**. Evidence: ignored `artifacts/m145-load/m185-full-final` TRX and process diagnostics. Calendar native **87/87**, process elapsed **87.272 seconds**, **32.728 seconds** headroom to the unchanged 120-second aggregate deadline; grid process **22.069 seconds**. No Calendar/Journal timeout occurred. Solution Release build passed with **0 warnings/errors**; in-memory design-time EF model consistency reports no changes; tracked and new-file whitespace checks passed. Branch/HEAD are unchanged; **40 files** remain modified/new, listed below, with no unrelated starting changes to overwrite.

Implementation-stage failures were corrected before the final run: obsolete wording/version/schema-inventory expectations, plus EF's generated Down table rebuild conflicting with retained append-only triggers. Native DROP COLUMN fixes the demonstrated rollback defect; a targeted downgrade/upgrade regression also proves old records and their no-update/no-delete guards remain. No test deadline, concurrency bound, assertion purpose, retry or skip was weakened.

Automated Light/Dark renders at **960 DIP / 96 DPI** and **480 DIP / 240 DPI** show wrapping typed inputs, reachable actions, status/errors and assessment history. Sources: ignored `artifacts/m185-renders`, `RulesViewTests` and `ManualAssessmentViewTests`; normal/narrow examples were visually inspected. Existing real owned-window close veto and focus/scroll assertions remain. These are compiled WPF automation/renders, not live user interaction.

Remaining live checklist (isolated app only): author a strict-Net rule, run it on a Trade with unknown costs, then on a fully costed one; run the day version with two currencies; inspect calculated versus manual history, repeat without changes, cancel a run, and decline discarding a manual draft. Verify Tab order, focus announcements and long evidence scrolling in both themes at minimum width/240 DPI.

Matching CI remains open: the GitHub connector returned no PR-triggered runs for the starting HEAD on 12 October 2026; it does not inspect every workflow event. More importantly, the exact resulting changes are uncommitted. The existing workflow runs on `main` pushes and PRs targeting `main`; after the user's commit/push, verify the tested PR head/merge tree. Local results do not claim matching CI, M17.7 live acceptance or M18.6 work.

### M18.5 exact changed files

- `README.md`
- `docs/backup-restore.md`
- `docs/trading-rules.md`
- `src/PersonalTradingJournal.Application/Backups/IPortableExportService.cs`
- `src/PersonalTradingJournal.Application/Rules/AutomaticRuleChecks.cs`
- `src/PersonalTradingJournal.Application/Rules/ITradingRuleReader.cs`
- `src/PersonalTradingJournal.Desktop/Dialogs/WpfRuleAssessmentDialog.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Rules/RuleAssessmentViewModel.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Rules/RulesViewModel.cs`
- `src/PersonalTradingJournal.Desktop/Views/Calendar/CalendarDayDetailsView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Calendar/CalendarInlineTradeView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RuleAssessmentView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Trades/TradesView.xaml`
- `src/PersonalTradingJournal.Domain/Rules/AutomaticRuleCriterion.cs`
- `src/PersonalTradingJournal.Domain/Rules/TradingRuleDefinition.cs`
- `src/PersonalTradingJournal.Infrastructure/Backups/PortableExportSchema.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Configurations/TradingRuleRecordConfigurations.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Migrations/20261012194059_AddDeterministicRuleChecks.Designer.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Migrations/20261012194059_AddDeterministicRuleChecks.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Migrations/JournalDbContextModelSnapshot.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/PersistenceServiceCollectionExtensions.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Records/TradingRuleRecords.cs`
- `src/PersonalTradingJournal.Infrastructure/Rules/TradingRuleRepository.Automatic.cs`
- `src/PersonalTradingJournal.Infrastructure/Rules/TradingRuleRepository.Reads.cs`
- `src/PersonalTradingJournal.Infrastructure/Rules/TradingRuleRepository.cs`
- `tests/PersonalTradingJournal.Application.Tests/Rules/AutomaticRuleCalculatorTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/AutomaticRuleViewModelTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/ManualAssessmentViewTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewModelTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Backups/PortableExportTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Initialization/JournalDatabaseInitializerTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Integration/ProductionPersistenceIntegrationTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Integrity/SqlitePersistenceIntegrityTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Migrations/InitialMigrationTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Rules/AutomaticRulePersistenceTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Rules/TradingRulePersistenceTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Rules/TradingRulePortabilityTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Setups/PlaybookPersistenceTests.cs`

## Original M18.1 rule identity and scope (legacy compatibility)

A Rule has a stable `RuleId` and immutable numbered `TradingRuleRevision` values (contract version 1). A revision contains a name, human-written criterion, description of required evidence, applicability to **one Trade** or **one New York trading day**, an explicit All-accounts or exact-Account scope, an evaluation mode, active/archive state, and UTC creation time. Create starts at revision 1. Editing, archiving, and reopening each append the next revision; an archived rule cannot receive new assessments. Revision numbers never move backward or get reused. A saved assessment embeds the exact revision, so a later rename, scope edit, or archive cannot rewrite what was evaluated.

All accounts means an explicit aggregate scope, not a missing Account ID. An exact-Account rule may only assess that Account's Trade or date/scope. An All-accounts rule may assess an exact Account or an All-accounts day. The target for a day is a `DateOnly` New York calendar date, never a machine-local instant. Later evidence readers must use Calendar's New York half-open midnight bounds and its closure-date attribution: a Trade spanning midnight belongs to its New York **closure** date, including 23- and 25-hour DST days. Open or partial activity is not silently counted as a closed Trade. No currency conversion is implied by an aggregate scope.

Example: “For NQ Trades in Account A, wait for the documented entry confirmation.” Its criterion and the execution/plan evidence needed to assess it are text, **not** executable expressions. A second rule could apply to a New York day: “Review the day's closed Trades and record whether the daily loss limit was respected.” The day rule must state what evidence is needed; incomplete commissions/fees or ambiguous closing times cannot be treated as known zero or resolved by inference.

## Assessment semantics

| State | Meaning |
| --- | --- |
| Not assessed | No assessment record exists. It is not stored as an assessment outcome. |
| Confirmed violation | Supported by referenced recorded evidence, or explicitly entered by a user and labeled `UserEnteredViolation`. |
| No violation | Evaluated with sufficient, referenced evidence and passed. It is not implied by merely linking a Setup or Playbook. |
| Cannot evaluate | Required facts are missing or ambiguous; the explanation identifies the gap. It is neither a pass nor a violation. |

Each append-only assessment has its own stable ID, optional superseded assessment ID, target Trade ID or explicit New York day, original Account scope, UTC time, source (`Manual` or future `AutomaticCandidate`), basis, evidence sufficiency, explanation, and source references. It freezes the full rule revision. An evidence-based pass/violation requires a sufficient-evidence declaration and at least one non-Playbook-only source reference. A user-entered violation is manual and explicit; it can be recorded despite missing market facts. A `CannotEvaluate` assessment requires `Missing` or `Ambiguous` sufficiency. This contract does **not** claim that a supplied reference proves the wording of an assessment. Future evidence verification must check that cited facts exist, belong to the target Account/date and relevant currency, and actually satisfy the rule before recording an evidence-based pass or violation. A Setup association alone never verifies adherence.

The Application store interfaces require atomic compare-and-append of the latest rule revision and, for assessment transitions, both the current active rule revision and previous assessment ID. A stale write returns `Conflict`; a pass attempted with absent/ambiguous evidence returns `MissingEvidence`; a missing or archived rule has distinct results. Domain validation rejects blank or oversized definitions, invalid scopes/targets, mismatched applicability, unsupported outcomes, and impossible evidence combinations. Cancellation is passed to reads/writes. M18.2 wires the repository and use cases through `AddPersistence`.

## M18.2 — SQLite persistence and portability

Additive migration `20261012163222_AddTradingRules` adds `TradingRuleRevisions` and `TradingRuleAssessments`. Existing Accounts, Trades, Journals, Setups, and economics are untouched; no assessment is backfilled. Each definition is stored on its numbered revision, including active/archive state, applicability, exact scope, original Account label, and UTC time. An assessment has a restrictive composite foreign key to that exact immutable revision, its original Trade/day target, source/basis/outcome/sufficiency, explanation, source references, original Account label, recorded UTC time, and the preceding assessment ID. Numbered assessment sequences are local to a Rule and exact target.

SQLite writer reservations cover validation through commit. The repository rechecks the latest Rule and previous assessment, verifies that the supplied frozen definition is identical to the stored revision, validates actual target ownership, and resolves cited sources in the same transaction. SQL checks and triggers additionally reject updates/deletes, reused or skipped revision/assessment numbers, invalid lifecycle transitions, invalid scopes, stale active-rule revisions, and outcome zero (`NotAssessed`). Cancellation before commit rolls back; after the final cancellation check, commit finishes without interruption. Storage exceptions propagate, with the transaction rolled back. No retry is added.

An existing inactive Account is valid for historical work. A missing Account blocks creation/edit/reopen of an active exact-scope Rule and new exact-scope assessments. Its existing Rule can still be archived without changing scope. All-accounts definitions and exact-account definitions remain separate; `ITradingRuleReader.ReadCurrentAsync` uses an exact scope filter, with a null filter meaning all definitions. Reads use a consistent SQLite snapshot, pages of 1–100 rows, Rule-ID ordering for current definitions, descending revision keysets for Rule history, and descending sequence keysets for assessments of a Rule/target. Evidence collections are limited to 1,000 references per assessment and resolved in bounded SQL batches rather than per-source queries.

### Source retention and deletion

Trade and Account deletion paths keep their existing behavior. Assessments and Rule revisions are retained indefinitely in M18.2, with **historical identities**, not cascading foreign keys to mutable sources. Single-Trade and Delete All Trades operations therefore cannot erase assessments; removing an Account or creating a different Account with the same name cannot retarget them. Reads expose `Available`, `Changed`, or `Unavailable` for the target and each evidence reference. They retain the original IDs, scope, Account label, currency, and recorded source date. Fingerprints detect changes to the referenced record; an old outcome is never recalculated or described as a fresh assessment. These are identity/provenance snapshots, **not complete copies of deleted Trade/Journal content**. The explanation and exact Rule definition remain readable; unavailable source content cannot be reconstructed from a hash.

Reference conventions:

- Trade/Execution: original GUID, no source revision; ownership, currency, closure-date/activity attribution and nullable facts participate in source validation/fingerprinting. Unknown costs remain null; no new Net calculation is introduced.
- Journal: original Journal GUID and a required, positive saved revision. Null-scoped Journals may be cited by an All-accounts day; an exact-Account target cannot cite a different or null scope. With [Journal 1.1](daily-journal.md#journal-11), editing or deleting the Journal makes the cited content unavailable. The assessment keeps the original ID, concurrency token and fingerprint. New assessments can only cite the current entry.
- Playbook capture: `SourceId` is the Trade GUID; positive `Revision` is the immutable **association sequence**, not the Setup revision. Null `Revision` explicitly identifies the original legacy capture. Removal/classification-only transitions are not captures. A capture reference alone cannot prove compliance.

Day references follow the existing New York closure-date rule. For open/partial Trades, only actual execution activity on the selected date is eligible evidence; it remains excluded from closed realized results. Cross-account references are rejected for an exact target. An All-accounts day retains each source's currency and Account; it never creates a converted or combined monetary total. Referential validation checks identity, scope and date, not whether arbitrary prose criteria are satisfied. Assessment sufficiency remains an explicit manual declaration until a later, separately scoped evaluator exists.

### Backups and exports

Complete backup archive format remains **v1**: it already stores the whole consistent SQLite database, migration list, and referenced screenshots. Current-schema preflight/restore preserve the new tables and triggers, verified by synthetic round trips including the retained recovery archive. An archive ending at the previous M17 migration is recognized as requiring staged migration and rejected without changing the installed data. Older-schema restore remains deferred; installed-database migration does not imply archive compatibility.

Portable logical export advances from **v4 to v5** and adds `tradingRuleRevisions` and `tradingRuleAssessments` to `journal.json`, including every stored column and the complete `evidenceJson` identity metadata. The four existing CSVs are unchanged; Rules detail is JSON-only. Earlier export versions remain valid documents for their original schema but contain no Rules data and are not importable/restorable backups. Exports and backups remain unencrypted sensitive local data and exclude provider credentials.

## M18.3 — Desktop management

Open **Planning → Rules**. The existing catalog lists active and archived definitions in deterministic 20-row pages, with the selected Rule's name, state, target, Account scope, current revision and actions given priority. **Create rule** defaults explicitly to All accounts and manual-only eligibility. Choose **One Trade** or **New York trading day**, then supply Rule name (1–120 characters), Criterion (1–4,000) and Required evidence (1–2,000); whitespace-only input is invalid. Limits and normalization follow the M18.1 definition. Inactive Accounts remain selectable and labeled; saved definitions for missing Accounts remain readable with an unavailable label. Those unavailable Rules may be archived but cannot be edited or reopened until the original Account is available; no same-name substitution occurs.

**Save rule** uses the expected revision through the M18.2 use case. It reads the exact committed revision back, compares its identity, definition, lifecycle and UTC time, then reloads current state and history before reporting success. Conflict, validation, cancellation and storage failures retain all entered fields. If commit succeeds but readback fails or is cancelled, the form remains open and Save is disabled until **Refresh** verifies the stored Rule; a new unsaved Rule retains its committed identity for that recovery. Refresh asks before replacing dirty fields. Save and lifecycle operations block navigation/window closing while in progress; **Cancel operation** requests cancellation without claiming rollback of an already committed revision.

**Edit rule** edits the active current version, not a historical snapshot. **Archive rule / Reopen rule** require confirmation and append lifecycle revisions through the same concurrency rules. No delete action is added. Revision history shows ten rows with one lookahead, descending numbered revision cursors and Newer/Older controls. **View revision** shows a distinct read-only preview; **Return to current**, history paging and viewing old definitions do not overwrite an open editor. Rule/catalog switching, Cancel editing, Refresh, navigation and main-window closing guard dirty fields. Declining discard preserves selection and all fields. Accepting window close authorizes shutdown without prematurely clearing editor state.

All three text fields have inline validation, red borders, an accessible error summary, required-field/help metadata and first-invalid-field focus/scroll. Correcting a field clears its error. Ctrl+S saves; tab order and visible focus follow shared controls. Teal create/edit, green Save, blue Refresh, amber lifecycle and a distinct Return action reuse shared Light/Dark resources. One page scrollbar reaches the editor and history; multiline fields scroll internally until their edge, then pass the wheel to the page. The shell remains the only page-level “Rules” heading.

**Eligibility is metadata, not execution.** Manual-only and “Future-check candidate (not enabled)” preserve the established enum. This UI neither invokes nor records assessments, and it never interprets a Rule or Setup link as adherence or a violation. There is no Rules schema, provider, Trade or Journal change in M18.3.

### M18.3 verification and remaining live checks

Work started on clean `develop` at `8bd2b9ff1c39e9e39886fc6222025b66ad600256`; the M18.1/M18.2 implementation was already committed. Only the 13 files below are changed. No production data, provider, schema or Git writes were used.

- **22 focused Desktop cases passed**, including 20 new Rules cases and two existing Playbook navigation guard cases. Evidence: ignored `artifacts/m183-focused-verified/*.trx`.
- Synthetic SQLite-backed ViewModel tests create and edit real revisions, reject a stale editor without losing its fields, archive/reopen, then recreate services and read exact history from the same isolated database. They retain inactive exact-Account/New York-day scope and verify zero assessments were created. This is a service-restart persistence test, not a claim of user-driven application restart acceptance.
- Compiled WPF tests exercise Light/Dark at **960 DIP / 96 DPI** and **480 DIP / 240 DPI**, current/editor/historical/error states, field bindings and limits, aligned reachable actions, revision paging, mouse-wheel/page scrolling, accessible names and first-invalid-field logical focus on a real WPF presentation source. The actual `MainWindow.OnClosing` override is exercised for veto/acceptance. Foreground activation is not assumed.
- Sixteen automated render images were generated under ignored `artifacts/m183-renders`; current cards, historical previews, editor/actions and validation were visually inspected across both themes and sizes. These are **automated renders and events**, not live mouse/keyboard or screen-reader observations.

Final complete parallel Release (`artifacts/m183-full`): **3,943 passed / 2 failed / 0 skipped**, out of 3,945. Domain **485/485**, Application **738/738**, Infrastructure **1,225/1,225**, Desktop **1,495/1,497**. All new Rules cases passed in this full run. Calendar native exited successfully after **83.940 seconds** (36.060 seconds headroom against the unchanged 120-second deadline); the isolated Rules view child exited successfully after **9.816 seconds**. No deadlines, assertions, concurrency settings, retries or skips were added or changed.

The two unresolved full-run failures are in unchanged code/tests:

1. `JournalTradeContextViewTests.ReadOnlyRowsAlignWrapScrollAndExposeCurrenciesAndReferenceStatesInBothThemes`, `CheckLayout` line **123**: `Assert.True(wheel.Handled)` after a synthetic preview wheel event. Child diagnostics: `artifacts/m183-full/journal-context-20261012-172132-bde7fb5806e6420eb72bfc9b26d6f767`.
2. `PlaybookSqliteViewTests.CompiledSaveCreatesAndRevisesWithRealSqliteAndSurvivesReactivation`, line **129**: `Assert.NotSame(previousTask, vm.SaveCommand.ExecutionTask)` after invoking Save through an automation peer and flushing the dispatcher. The command's task had not advanced at that assertion; this is **not** evidence of a failed database commit or a focus assertion. Child diagnostics: `artifacts/m183-full/playbook-sqlite-write-20261012-172212-427fc012d2244a239aa347cb59e1c793`.

Both passed unchanged in one bounded targeted diagnostic run (`artifacts/m183-existing-ui-diagnostic`, **2/2**). At that stage their precise intermittent causes remained unproven and **M18.3 full-suite verification remained open**. The follow-up below records the subsequent investigation and final run; the earlier failure is not erased by a later pass.

Solution Release build passed with **0 warnings / 0 errors**. EF `has-pending-model-changes --configuration Release --no-build` through the isolated design-time factory reports no changes. `git diff --check` and new-file trailing-whitespace checks passed. No migration is added.

Remaining manual checks, in an isolated synthetic app only: open Planning → Rules, create an exact-Account rule using Tab/Ctrl+S, restart and inspect the saved revision; edit and decline discard during Rule switching and window closing; browse an old revision while fields are dirty and Return to current; archive/reopen; verify error announcements, keyboard focus and scrolling in both themes at minimum width/240 DPI. M18.4 assessments and automatic evaluation remain out of scope. GitHub Actions must test the user's eventual commit/PR tree; uncommitted changes cannot have a matching CI result. M17.7 live acceptance is not implied.

### Full-load interaction follow-up

Started from the user's committed M18.3 implementation on clean `develop`, HEAD `b094d6fda04f1b7d02d07804068aa4ddb5c8203f`. Two faulty test assumptions were demonstrated without changing production behavior:

- A synthetic wheel event does not specify modifiers. Production intentionally ignores Shift-wheel; setting Shift on the test STA reproduces `Handled=False`. The test now explicitly scopes ordinary synthetic input to no Shift, also asserts Shift bypass, and restores thread state even on failure. The same narrow correction covers the previously reported Journal History wheel check. It neither sends keyboard input to the desktop nor changes the user's physical keys.
- A new command execution need not produce a new Task object. Two automation invocations of a synchronously completed command reuse one completed task. Save automation now waits for and asserts exactly one routed Click, awaits completion, and retains every validation/focus/scroll, exact new SQLite revision, UI readback and separate-process restart assertion. Dispatcher-deferred completion is covered too.

The original failed run did not record modifiers or the state after a potentially synchronous Save. Therefore these are **proven harness assumptions with controlled regressions**, not proof of the exact old schedule and not demonstrated production Save/wheel defects. No persistence, UI behavior, deadlines, isolation, concurrency bounds, retries or skips changed. [Detailed chronology, safe diagnostic fields and timings](ci-wpf-tests.md#m183--synthetic-wheel-and-save-invocation-follow-up-12-october-2026).

Final verification: **46/46** focused cases under concurrent export/Rules rendering (39 Infrastructure, 7 Desktop); **3/3** isolated comparison cases; **3,946/3,946** in the final complete parallel Release run, zero failures/skips (**485 Domain, 738 Application, 1,225 Infrastructure, 1,498 Desktop**). Journal Trade Context used **7.887 s** of its unchanged 30-second STA limit in the full run; Playbook SQLite write/validation **6.173 s**, fresh-process read **2.475 s**. Calendar native **99.309 s / 20.691 s headroom**, grid **33.460 s**. Release build **0 warnings/errors**; EF no pending model changes; whitespace checks passed. Raw evidence: ignored `artifacts/m145-load/m183a-final-full`, with earlier comparisons alongside it.

**Local M18.3 automated verification is green; live and matching CI acceptance remain open.** Runner timing/input variability is not declared eliminated. No real journal or provider was accessed, no live mouse/keyboard checks were performed, and no Git writes were made. These eight follow-up files are uncommitted and cannot have a matching GitHub Actions result. The user must commit/push through the existing PR-to-main workflow and inspect the tested head/merge tree; M17.7 live acceptance remains separate. Do not start M18.4 from this report.

Exact follow-up files:

- `tests/PersonalTradingJournal.Desktop.Tests/Journals/JournalTradeContextViewTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Journals/JournalHistoryViewTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Setups/PlaybookSqliteViewTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/TestDoubles/SyntheticKeyboardState.cs` (new)
- `tests/PersonalTradingJournal.Desktop.Tests/TestDoubles/WpfStepDiagnostics.cs` (new)
- `README.md`
- `docs/trading-rules.md`
- `docs/ci-wpf-tests.md`

### Original M18.3 changed files

- `README.md`
- `docs/trading-rules.md`
- `src/PersonalTradingJournal.Desktop/App.xaml`
- `src/PersonalTradingJournal.Desktop/App.xaml.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/MainWindowViewModel.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Rules/RulesViewModel.cs`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Navigation/MainWindowViewModelTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Navigation/RulesNavigationTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewModelTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesSqliteTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewTests.cs`

## Deferred work and limits

M18.4 supplies manual Trade/day assessment UI. Later milestones may add carefully specified automatic checks. `AutomaticCandidate` only reserves a source label; it is **not** an engine or a promise of automated evaluation. Rules never modify gross/net economics or imply that a Trade followed a linked Playbook. No M18.5 work or AI prompt change is included. M17.7 live acceptance remains independent of these tests or any CI run.

## M18.4 — Manual Desktop assessments

### Entry points and semantics

- **Trade Details → Assess Rules** opens the loaded Trade's exact identity and Account, for manual and imported Trades alike. The same action is available in Calendar's inline Trade detail. Parent editor fields remain untouched; only already-saved facts are assessed.
- **Calendar Day Performance → Assess day Rules** opens the selected New York date and explicit Account scope. All accounts means a positively identified **aggregate day target**, not a null-scoped Journal and not an implicit choice of Account. Exact-account rules are not offered for an aggregate target. No Trade is required to record Cannot evaluate on an empty day.
- **Planning → Rules → Manual assessments** shows retained results across targets, newest UTC recording time first with ID tie-breaker. Open exact target / correction deliberately loads that record's original target. Missing Accounts/Trades, archived or no-longer-applicable rules block new writes while history stays readable. Existing inactive Accounts remain usable for historical assessment.

The dialog shows the current immutable rule revision, criterion and required evidence before confirmation. All new UI records are **Manual user assessments — not calculated facts**; “Manual” records the local user's source declaration, not an authenticated multi-user identity. No violation requires explicitly declared sufficient, selected recorded evidence. Confirmed violation either requires sufficient recorded evidence or the explicit “I report this violation” declaration with an explanation. Cannot evaluate requires an explanation identifying missing/ambiguous facts, with available references selected where useful; it never becomes a pass. Not assessed remains absence, not a stored fourth outcome.

### Reads, history and retention

`IManualRuleAssessmentReader` adds read-only SQL discovery: 20 displayed rules or source rows, 10 displayed assessments, one lookahead source/history row, and repository limits of 1–100. Applicable active/archived definitions and previously assessed rules are discoverable for a target. Target history uses descending sequence keysets; Rules' cross-target browser uses bounded offset pages ordered by UTC then ID. Refresh restarts no writes; concurrent inserts may shift offset pages until refreshed. No per-source repository call or unbounded scan into Desktop memory is used.

The current picker exposes a Trade identity (covering its recorded lifecycle) and, for day assessments, saved Journal identities/revisions. It does not add a separate Execution or Playbook-capture picker; older records of those kinds remain readable. Closed Trade sources use the same New York closure date as Calendar/Daily Review, including midnight and DST transitions; open/partial activity appears only on its recorded activity date and is not called realized P&L. Unknown Net is unavailable, not zero; currencies and Account labels remain explicit. Journal selection includes all account scopes and null-scoped Journals only for a genuinely aggregate day.

Record confirmation captures the rule revision, target, selected references and previous assessment ID. The M18.2 store rechecks them under its writer transaction, including live target ownership, source existence/scope and current rule applicability. No storage or schema semantics changed. Corrections append new immutable records and supersede an earlier assessment ID without editing it. The history shows frozen criterion/revision, original Account identity, explanation, manual attribution, sequence, reference state and UTC recording time presented in New York with explicit DST offset; exact UTC is also expandable. References establish identity, not proof of an explanation. Deleted/moved sources never silently become another record or erase history.

### Guards and failures

Selections are immutable for a dialog target. Rule switching, Refresh and closing ask before discarding dirty explanation/source choices; read cancellation and late-result rejection cannot repopulate a closed dialog. During save, duplicate submission and departure are blocked; cancellation is supported before commit, and a committed record is independently read back before success. Validation and storage/conflict errors retain all fields. An unverified reported commit disables resubmission until an explicit guarded Refresh; there is no automatic retry. A successful correction reloads latest/history. The owned dialog blocks parent navigation, and watches every owner in the Day Performance → main-window chain: a veto leaves all windows and drafts intact; accepted owner close explicitly ends its modal frame before owned-window destruction.

### M18.4 verification

Started from clean `develop`, HEAD `1c79d374b879d6acb78a954edf6badcc92dd7caf`. All fixtures are synthetic; no production database or provider is opened. This work adds no migration and does not begin M18.5.

Focused validation: **86 passed, zero failures/skips** (Domain 9, Application 8, Infrastructure 28, Desktop 41), including **27 new cases**. Evidence: ignored `artifacts/m145-load/m184-focused-final`. The SQLite-backed editor tests record all outcomes and corrections, check exact versus explicit aggregate day targets and conflicting prior assessments, then rebuild services and read history again. Existing M18.2 tests additionally cover atomic cancellation/rollback, deleted Account/Trade references and evidence ownership. New discovery tests exercise bounded pages, null-scope Journals, other Accounts/currencies, unknown Net, midnight/DST attribution, cancellation and deleted-source restart reads. VM tests cover confirmed append/readback, validation, explicit user violation, cancellation, storage and readback failures, stale rule/prior assessment, paging without advancing dirty baselines, guards and late-load rejection.

Compiled WPF tests inspect Light/Dark at **960 DIP / 96 DPI** and **480 DIP / 240 DPI**, including validation borders/accessibility, logical focus, scrolling to Record, history, reachable fixed Close, and actual owned-window closing. Twelve automated overview/validation/history PNGs are in ignored `artifacts/m184-renders`; Light and Dark normal/narrow samples were visually inspected. **These are automated native-window/renderer checks, not live human keyboard/mouse or screen-reader acceptance.**

During implementation the new test caught a missing error-border trigger (fixed), and a fixture initially omitted its clock (fixed in the fixture). The nested-owner test then consistently left WPF `ShowDialog → ShowHelper → Dispatcher.PushFrameImpl` waiting after owned-window destruction. Content-free phase traces and the synthetic hang dump identified that path. Observable modal-entry coordination alone did not resolve it. The dialog now explicitly closes its modal frame after owner-close consent, guards the full owner chain, and bypasses a second confirmation only for that accepted close. The retained regression exercises child, parent and ancestor veto, draft preservation, and accepted ancestor close. Its 30-second action/90-second child deadlines remain unchanged; no retries, skips, concurrency changes or timeout increases were added.

Remaining live checklist (isolated synthetic data only): open each Trade/day entry point with Tab; record each outcome and inspect the confirmation; leave an explanation dirty and decline Refresh/Close/Escape/main-window close; open Rules history, append a correction and inspect the original; verify native focus restoration, screen-reader announcements and wheel/touchpad use at minimum width in both themes. No automated result closes these manual gates.

| Final verification | Observed result |
| --- | --- |
| Complete parallel Release suite | **3,973 passed, 0 failed, 0 skipped**: Domain 485, Application 739, Infrastructure 1,230, Desktop 1,519. Raw TRX/process/STA diagnostics: ignored `artifacts/m145-load/m184-full-final`. |
| Native deadlines under full load | Calendar native **62.522 s / 57.478 s headroom** to 120 seconds; Calendar grid **28.622 s**. New manual-assessment native child also passed. Existing Desktop/Infrastructure concurrency bounds and all deadlines are unchanged. |
| Build / model / whitespace | Release build **0 warnings, 0 errors**; EF design-time `has-pending-model-changes`: none; `git diff --check` plus changed/new-file trailing-whitespace check passed. |
| Live / CI / data safety | Human keyboard/mouse and screen-reader workflow unverified; matching Actions run open. No production journal, AI provider, Git commit/push/merge or M18.5 work. |

CI: `gh` is unavailable locally. The GitHub connector returned **no PR-triggered workflow runs** for the starting HEAD on 12 October 2026 (that API is filtered to PR runs, not proof about every event). More importantly, these M18.4 changes remain uncommitted and cannot have a matching Actions run. `.github/workflows/ci.yml` runs on pushes to `main` and PRs targeting `main`; the user must commit/push to the existing develop PR workflow and inspect the tested head/merge tree. Local verification is not matching CI or M17.7 live acceptance.

### M18.4 exact changed files

- `README.md`
- `docs/trading-rules.md`
- `src/PersonalTradingJournal.Application/Rules/IManualRuleAssessmentReader.cs` (new)
- `src/PersonalTradingJournal.Infrastructure/Rules/TradingRuleRepository.Manual.cs` (new)
- `src/PersonalTradingJournal.Infrastructure/Persistence/PersistenceServiceCollectionExtensions.cs`
- `src/PersonalTradingJournal.Desktop/App.xaml.cs`
- `src/PersonalTradingJournal.Desktop/Dialogs/IRuleAssessmentDialog.cs` (new)
- `src/PersonalTradingJournal.Desktop/Dialogs/WpfRuleAssessmentDialog.cs` (new)
- `src/PersonalTradingJournal.Desktop/ViewModels/Rules/RuleAssessmentViewModel.cs` (new)
- `src/PersonalTradingJournal.Desktop/ViewModels/Rules/RulesViewModel.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Trades/TradesViewModel.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Calendar/CalendarViewModel.cs`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RuleAssessmentView.xaml` (new)
- `src/PersonalTradingJournal.Desktop/Views/Rules/RuleAssessmentView.xaml.cs` (new)
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Trades/TradesView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Calendar/CalendarDayDetailsView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Calendar/CalendarInlineTradeView.xaml`
- `tests/PersonalTradingJournal.Application.Tests/Rules/TradingRuleUseCaseTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Rules/ManualRuleDiscoveryTests.cs` (new)
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RuleAssessmentViewModelTests.cs` (new)
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/ManualAssessmentEntryTests.cs` (new)
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/ManualAssessmentSqliteTests.cs` (new)
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/ManualAssessmentViewTests.cs` (new)
- `tests/PersonalTradingJournal.Desktop.Tests/Trades/TradesViewModelTests.cs` (fixture dependency only)

## M18.2 verification — 12 October 2026

Tested `develop` at `9193a92217c9bd1a9b8ca38d40309a04fba930fd` plus the 25 files listed below. The starting worktree was clean. No Git writes, production journal access, provider calls or Desktop implementation occurred.

| Check | Observed result / evidence |
| --- | --- |
| Focused Domain / Application | 9 / 6 Rules cases passed. |
| Focused SQLite / portability / schema | 78 passed in `artifacts/m182-focused-verified`; another 32 passed in `artifacts/m182-integrity`, including 22 overlapping Rules cases. **103 distinct focused cases** in total, with **22 newly added** SQLite cases. |
| Migration / restart | Previous-schema synthetic Trade data retained, nullable commission unchanged, Rules initially empty; restarted services read exact revisions and assessment transitions. |
| Concurrency / rollback | Competing Rule and assessment writers commit only one candidate; stale revisions, forged definitions, invalid scope, fault injection and cancellation leave no partial append or consumed number. |
| Retention / scope / paging | Single/bulk Trade deletion and Account deletion retain assessments; same-name replacement never changes identity. Exact/All scope, bounded pages, changed/unavailable references, Journal revisions, Playbook transitions and New York DST attribution passed. |
| Data portability | Complete backup → preflight → offline restore and recovery round trips passed. Export v5 retains exact Rules/reference metadata. Previous-schema archive rejection leaves installed synthetic data unchanged. |
| Final complete parallel Release | **3,925 passed, 0 failed, 0 skipped**: Domain 485, Application 738, Infrastructure 1,225, Desktop 1,477. TRX and child diagnostics: `artifacts/m182-full-final`. |
| Build / EF / whitespace | Solution Release build: **0 warnings, 0 errors**. In-memory design-time EF `has-pending-model-changes`: none. `git diff --check` and new-file trailing-whitespace check passed. |
| Live / CI | No Rules UI exists in this milestone; no live interaction acceptance claimed. These changes are uncommitted and therefore have no matching GitHub Actions run. M17.7 live acceptance remains separate and open. |

The first complete parallel run (`artifacts/m182-full`) passed **3,921/3,925**: three complete-model inventory tests required the new entity/FK/index expectations, and the previously documented `JournalHistoryViewTests.CompiledHistoryPagesAndSnapshotsWrapInBothThemesAndRemainReadOnlyAtHighDpi` failed at line 242 (`wheel.Handled`). The model expectations were extended, not relaxed. The Journal test passed **unchanged** in a diagnostic run (`artifacts/m182-journal-diagnostic`) and the final parallel run. Its intermittent cause remains unproven; this task does not claim to fix it. Calendar native completed in **111.489 s** initially and **97.736 s** finally (22.264 s final headroom to the unchanged 120-second deadline). No assertions, concurrency settings, deadlines, retry policies or Desktop code changed.

## M18.2 changed files

- `README.md`
- `docs/trading-rules.md`
- `docs/backup-restore.md`
- `src/PersonalTradingJournal.Application/Rules/ITradingRuleReader.cs`
- `src/PersonalTradingJournal.Application/Backups/IPortableExportService.cs`
- `src/PersonalTradingJournal.Infrastructure/Rules/TradingRuleRepository.cs`
- `src/PersonalTradingJournal.Infrastructure/Rules/TradingRuleRepository.Reads.cs`
- `src/PersonalTradingJournal.Infrastructure/Rules/RuleEvidenceSnapshots.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Records/TradingRuleRecords.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Configurations/TradingRuleRecordConfigurations.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/JournalDbContext.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/PersistenceServiceCollectionExtensions.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Migrations/20261012163222_AddTradingRules.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Migrations/20261012163222_AddTradingRules.Designer.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Migrations/JournalDbContextModelSnapshot.cs`
- `src/PersonalTradingJournal.Infrastructure/Backups/PortableExportSchema.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Rules/TradingRulePersistenceTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Rules/TradingRuleEvidenceTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Rules/TradingRulePortabilityTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Backups/PortableExportTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Setups/PlaybookPersistenceTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Initialization/JournalDatabaseInitializerTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Integration/ProductionPersistenceIntegrationTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Integrity/SqlitePersistenceIntegrityTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Migrations/InitialMigrationTests.cs`

### Files changed for saved titles and feedback

- `README.md`
- `docs/trading-rules.md`
- `src/PersonalTradingJournal.Application/Backups/BackupArchiveContract.cs`
- `src/PersonalTradingJournal.Application/Backups/IPortableExportService.cs`
- `src/PersonalTradingJournal.Application/Rules/IRuleTitleStore.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Rules/RulesViewModel.Titles.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Rules/RulesViewModel.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Settings/DataBackupsViewModel.cs`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml.cs`
- `src/PersonalTradingJournal.Infrastructure/Backups/PortableExportSchema.cs`
- `src/PersonalTradingJournal.Infrastructure/Backups/RestorePreflightService.cs`
- `src/PersonalTradingJournal.Infrastructure/Backups/SqliteDatabaseSnapshotService.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/JournalDbContext.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Migrations/20261204134350_AddRuleTitles.Designer.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Migrations/20261204134350_AddRuleTitles.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Migrations/JournalDbContextModelSnapshot.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/PersistenceServiceCollectionExtensions.cs`
- `src/PersonalTradingJournal.Infrastructure/Persistence/Records/RuleTitleRecord.cs`
- `src/PersonalTradingJournal.Infrastructure/Rules/RuleTitleStore.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RuleTitleTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesFeedbackTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesOrderTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewModelTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewTests.Titles.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Backups/NotebookImagePortabilityTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Backups/NotebookPortabilityTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Backups/PortableExportTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Backups/RuleTitlePortabilityTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Backups/SavedPeriodPortabilityTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Backups/SetupExampleTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Integration/ProductionPersistenceIntegrationTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Migrations/InitialMigrationTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Rules/TradingRulePersistenceTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Rules/TradingRulePortabilityTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/TradingPlans/DailyTradingPrincipleTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/TradingPlans/SharedTradingPlanTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/TradingPlans/TradingPlanPortabilityTests.cs`

- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Initialization/JournalDatabaseInitializerTests.cs`

- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Integrity/SqlitePersistenceIntegrityTests.cs`

### Exact failed top-level cases in the final Rules gate

- `PersonalTradingJournal.Desktop.Tests.Breakdown.BreakdownAccessibilityViewTests.OwnedFocusValidationAutomationAndRetainedStatesInBothThemes`
- `PersonalTradingJournal.Desktop.Tests.Breakdown.BreakdownTableViewTests.BoundTableSortSelectionCoverageVirtualizationAndReachabilityInBothThemes`
- `PersonalTradingJournal.Desktop.Tests.Import.TradovateBoundPreviewTests.LiveBoundPreviewPublishesNewYorkPeriodsWithoutWritingOrConfirming`
- `PersonalTradingJournal.Desktop.Tests.TradingPlans.ReviewPreparationViewTests.BoundDailyAndPeriodPreparationMissingRetrospectiveAndSavedCitationsWrapAndNavigate(width: 460, dpi: 240)`
- `PersonalTradingJournal.Desktop.Tests.TradingPlans.ReviewPreparationViewTests.BoundDailyAndPeriodPreparationMissingRetrospectiveAndSavedCitationsWrapAndNavigate(width: 980, dpi: 96)`
- `PersonalTradingJournal.Desktop.Tests.TradingPlans.SessionBriefCompositionTests.ProductionShellDraftReadyAndInvalidComposition(width: 1000, height: 850, dpi: 240, theme: "Dark")`
- `PersonalTradingJournal.Desktop.Tests.TradingPlans.SessionBriefCompositionTests.ProductionShellDraftReadyAndInvalidComposition(width: 1000, height: 850, dpi: 240, theme: "Light")`
- `PersonalTradingJournal.Desktop.Tests.TradingPlans.SessionBriefCompositionTests.ProductionShellDraftReadyAndInvalidComposition(width: 1586, height: 1000, dpi: 96, theme: "Dark")`
- `PersonalTradingJournal.Desktop.Tests.TradingPlans.SessionBriefCompositionTests.ProductionShellDraftReadyAndInvalidComposition(width: 1586, height: 1000, dpi: 96, theme: "Light")`

### Files changed for collapsing feedback and message lifetimes

- `README.md`
- `docs/trading-rules.md`
- `src/PersonalTradingJournal.Desktop/ViewModels/Rules/RulesViewModel.Titles.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Rules/RulesViewModel.cs`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesDropTransitionTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesFeedbackTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewTests.Titles.cs`
