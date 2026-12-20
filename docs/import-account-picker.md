# Import Account picker

## Linking a Tradovate account

Load Performance and then Fills and Cash History in either order. If every row in both exports gives the same External Account ID and Cash History is in USD, Import checks the exact ID across all accounts, including inactive ones. A single match in USD is selected automatically. If multiple accounts share the ID, the picker clears and waits for your choice.

You can change the selection before building the preview. Replacing either file removes an automatic choice until the new pair agrees. Refreshing the list rechecks automatic choices and preserves manual selections that are still available. Selecting an account does not save changes or import trades.

External Account ID is optional at account creation. Choose an unlinked USD account to use **Link account**. The confirmation shows the destination, ID, filenames and any accounts already using that ID.

Confirming saves the ID immediately, even if you later cancel the trade import. Cancelling the link leaves the account unchanged. The picker refreshes and retains your files. Select **Build Preview** for the usual trade and cost checks. An existing ID is never replaced by this action. Use **Accounts** for corrections. Performance alone can still be imported without an ID, with costs and net P&L unknown.

## Behavior

Selecting a CSV retries an interrupted account load. Both providers compare the destination shown in the picker with the account read during preview. If the details changed, check the refreshed selection and rebuild the preview. If the account was removed, choose another destination. The selected files stay available in both cases.

Return to **Import** after creating an Account in **Accounts**. The Account list reloads on workspace activation; no application restart or polling is involved. The first visit selects nothing. Refresh preserves the explicitly selected Account by ID when it still exists. Inactive Accounts remain labeled **Inactive** and selectable, with active Accounts listed first. Updated identity/status labels are published from the new list.

If the selected Account has been removed, selection is cleared. A failed refresh clears the unavailable list and selection, displays an Account-loading error, and blocks preview/confirmation until a successful load. Refresh invalidates an existing preview, and changing Account also invalidates it through the existing selection handler. Opening Import still resets its prior source/preview workflow; the valid Account choice is preserved across that navigation reset. Compatible selections also survive choosing or reselecting an Import source and selecting its CSV. Source changes still clear CSV snapshots, analysis, previews and confirmation state.

## Cause and correction

The reproduced source tree starts at develop commit `37406a6c56b3a7887b3672a5c698a82d3b8dedd6`. `ImportViewModel.EnsureLoadedAsync` previously returned permanently after `_accountsLoaded` became true. The shell's Import navigation reset transient form state and called that cached loader, without refreshing the catalog. Creating an Account updated the Accounts workspace and database, but not the retained Import instance's cache.

The shell now uses Import's activation/deactivation lifecycle, consistent with the other asynchronous workspaces. Activation forces an Account read; ordinary `EnsureLoadedAsync` calls join the active task or use the completed cache. Deactivation cancels the current read and rejects hidden late load requests; the next activation starts a new read. Shell disposal disposes the Import lifecycle too. No Account-change event bus or polling timer was introduced.

Each Account read has a generation and cancellation owner. Only the current uncanceled request can publish options, errors or loading completion. The read owns disposal; cancellation leases protect the token source against simultaneous completion. A reader that ignores cancellation cannot publish a late result. Existing Calendar cancellation ownership code is unchanged.

Selection is reconciled after awaiting the read using the user's current selection, not the selection captured when loading started. Unchanged option instances are reused, and the explicit ID is restored after WPF ItemsSource replacement, which can synchronously clear SelectedItem. Preview and confirmation commands are re-evaluated at the loading boundary. Imported data, CSV parsing, persistence, confirmation and committed-data notifications remain unchanged.

## Verification — 2 December 2026

The same-process regression uses a temporary synthetic SQLite journal, the real Accounts Create command/use case/store, actual shell navigation, the retained Import ViewModel, and the real Tradovate parser/preparation/preview. No production application bootstrap or production journal is used. Import writes are forbidden in the test store.

Against the original production implementation, the regression produced **1 passed, 1 failed**: creating an Account before the first Import visit passed; opening Import first, creating the Account, and returning failed because the picker was empty (`Assert.Single`, baseline line 62). Evidence: `TestResults/ImportAccountRefresh/baseline.log` and `baseline/*.trx`.

Controlled-completion tests cover rapid navigation, superseded successful/failed reads, cancellation and restart, disposal, stale completion while a newer load remains busy, explicit selection changes during a read, inactive selection/labels, missing Accounts, read errors and recovery. No sleeps, retry loops or widened deadlines were introduced. The compiled WPF Import test checks real ComboBox ItemsSource/SelectedItem binding in Light and Dark themes while adding a synthetic Account after the list was loaded. Its existing normal/narrow source-panel checks remain enabled.

Final Release build: **passed, zero warnings/errors, 17.30 seconds**. Final focused verification: **121 passed, 0 failed, 0 skipped** in 28 seconds (`acceptance-focused/*.trx`). Earlier focused runs passed 102/102 and 91/91; these are separate runs, not additive totals. The complete `pwsh -File scripts/Test-Release.ps1` gate ran once after these checks: **5,549 passed, 0 failed, 1 skipped; exit 0; 14m 16.34s**. Run: `release-20261202-115040-c5844dbc047745cda787a8c282399fe5`. The top-level passes are 152 exclusive WPF, 589 Domain, 1,034 Application, 1,655 Infrastructure and 2,119 parallel Desktop. Child-run results are supporting evidence, not additional top-level cases. Exclusive stage wall time was 7m 6.81s; parallel stage wall time was 7m 8.93s, including process startup and result collection.

The sole skip is the unchanged `PersonalTradingJournal.Desktop.Tests.Rules.RulesViewTests.CompiledThemesNarrowHighDpiBindingsValidationHistoryAndWindowClose` [Rules quarantine](rules-view-quarantine.md). There were no new failures or skips. This passing gate does not resolve the quarantined CLR-crash cause. Console/timing evidence is retained in `TestResults/ImportAccountRefresh/release.log` and `release-timing.json`; the run directory retains `summary.json` and top-level/isolated-child TRX files. Local elapsed time was below 20 minutes; hosted timing for this resulting tree remains unverified.

Remaining acceptance: physical mouse/keyboard creation-to-picker navigation, visual inspection of the newly refreshed list, and screen-reader announcements have not been performed for this change. Compiled binding assertions are automated checks, not physical live acceptance. Hosted CI must cover the resulting tree before claiming hosted verification. No production journal, CSV import confirmation, commit or push was used.

## Changed files

- `README.md`
- `docs/import-account-picker.md`
- `docs/tradovate-csv-import.md`
- `docs/topstep-csv-import.md`
- `src/PersonalTradingJournal.Desktop/ViewModels/MainWindowViewModel.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Import/ImportViewModel.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Import/ImportViewModel.Accounts.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Import/ImportViewModel.Costs.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Import/ImportAccountRefreshTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Import/TradovateBoundPreviewTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Navigation/MainWindowViewModelTests.cs`

## Source selection — 4 December 2026

On develop at `b24eeed2d599158dcf2d59ed75e168760acf56d1`, choosing an Import source called `ResetTransientState()` and unconditionally cleared the Account. Selecting a CSV independently cleared it again. The baseline regression produced **2 passed / 2 failed**: source-first passed for both sources; Account-first failed for both. See `TestResults/ImportSourceSelection/baseline.log` and `baseline/*.trx`.

Source selection now resets the file workflow while preserving the explicit Account ID, then reconciles it against the current list and source requirements. CSV selection preserves a valid Account too. Matching list refreshes retain the stable ID and updated label. The current source and current user selection are evaluated after the read; generation and cancellation guards still prevent stale loads from replacing the newer list or resurrecting cleared selections.

Compatibility follows the existing import contracts: Tradovate Performance preparation permits journal Accounts without a provider-name restriction; verified costs still require exact export Account ID and USD reconciliation. TopstepX requires provider `Topstep` (trimmed, case-insensitive) and USD. Inactive Accounts remain selectable. An incompatible selection is cleared with an explanation in the existing Account error region; a removed Account is cleared with a no-longer-exists explanation. Selecting a valid Account clears that message. No source change infers a replacement Account.

Synthetic tests cover both input orders, first selection and reselection, refreshed labels, incompatible provider/currency, rapid source changes during delayed reads, late results, no automatic resurrection, preview creation without reselection, and clearing prior files/preview/confirmation on a source switch. Existing tests were adapted where they asserted unconditional Account clearing or expected a provider error only at preview; no economic or persistence checks were removed. The existing running compiled WPF Import window exercises Account → Tradovate → CSV with a bound ComboBox in Light and Dark themes. Real Topstep parser/preparation tests cover both input orders. These interactions are programmatically driven, not physical mouse acceptance.

Release build passed with **zero warnings/errors in 9.84 seconds**. Final focused verification passed **124/124, zero failed/skipped**, in 27 seconds (`final-focused/*.trx`). The first post-change run had 116 passed and six failures in expectations for the superseded Account-reset/late-provider-error behavior; the updated tests retain no-write and confirmation invalidation checks. The complete `pwsh -File scripts/Test-Release.ps1` gate ran once after that pass: **5,559 passed, 0 failed, 1 skipped; exit 0; 13m 58.36s**. Run: `release-20261204-124547-33b25d8d39a947de8a0b765f2935dd46`. Passes: 152 exclusive WPF, 589 Domain, 1,034 Application, 1,655 Infrastructure and 2,129 parallel Desktop. The sole skip remains `RulesViewTests.CompiledThemesNarrowHighDpiBindingsValidationHistoryAndWindowClose`, the existing Rules quarantine. No new failure or skip remains. Console and timing evidence are in `release.log` and `release-timing.json`; the run directory retains `summary.json` and TRX evidence. This local result does not verify hosted CI timing or resolve the quarantined CLR-crash cause. Evidence is under `TestResults/ImportSourceSelection/`. Physical mouse/keyboard acceptance for both source selectors and screen-reader error speech remain pending. No production journal or confirmed import is used.

### Files changed for source selection

- `README.md`
- `docs/import-account-picker.md`
- `docs/tradovate-csv-import.md`
- `src/PersonalTradingJournal.Desktop/ViewModels/Import/ImportViewModel.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Import/ImportViewModel.Accounts.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Import/ImportAccountRefreshTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Import/TopstepDesktopRoutingTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Import/TradovateBoundPreviewTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Import/TradovateTimestampWorkflowTests.cs`
