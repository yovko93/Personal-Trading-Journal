# Trading Setups

Open **Analysis → Trading Setups**. Search part of a name or description, including Cyrillic text. **Clear** restores the full catalog. Each page contains up to 25 rows. Rows show a single-line description preview below the name in narrow windows. Details preserve the full text and line breaks. **View** opens details. The adjacent menu contains **Edit** and **Delete**.

## Create and edit

Choose **New Setup** or **Edit**. Enter a name of up to 128 characters and an optional description of up to 2000. Names are trimmed and compared without regard to case. Legacy duplicates remain separate. Check the ID in the row tooltip, details or deletion prompt before acting. Editing a Setup keeps all existing classifications.

**Cancel** discards the draft. Leaving with unsaved edits or closing the window asks for confirmation. **Refresh** retains the draft. If the saved version changed, review your edits before choosing **Reload saved version**. If the record disappeared, **Copy draft to new Setup** keeps your text and newly selected files. Previously saved files belong to the deleted Setup. **Retry** after a list failure repeats the read without repeating a successful write.

## Related Trades and analysis

**View trades** opens all Trades classified with this ID, including open positions and all accounts and currencies. **Back to Trading Setups** restores the search, page and details. **Analyze in Breakdown** selects this ID among closed Trades in the [applied report scope](breakdown-analytics.md#opening-a-setup). Counts can differ. If loading fails, use **Refresh** in Breakdown to retry the same Setup and report scope. The details also include related Notebook notes. Save or cancel edits before opening a note.

**Delete** requires confirmation. Trades and Notebook links, including links in trashed notes, prevent deletion. If cleanup fails after a successful deletion, the record stays deleted and a warning explains that unused image files may remain.

## Example images

In **New Setup**, enter a name and optional description, then choose **Select images** to stage one or more PNG or JPEG files. Each thumbnail has its own optional Timeframe. **Remove** on a staged thumbnail takes it out of the draft. **Create Setup** saves the Setup and all remaining image references together. Cancel discards the draft and its in-memory selections. A failed save keeps the draft available for correction.

To add examples later, choose **View → Add images**. This opens the editor and file picker. Use single-frame PNG or JPEG files of up to 8 MiB each, at most 8192 pixels on either side and 16 million pixels in total per file.

In Setup details, cards reserve the same space for a thumbnail, filename and optional Timeframe. Portrait and landscape images keep their proportions. Long filenames wrap to two lines. Hovering the card or opening its preview reveals the full label. The card’s accessible name also includes the filename and any Timeframe. Thumbnails load in display order with up to three reads at a time. **Retry image** reloads a failed thumbnail independently in both details and the editor. Closing details cancels any pending preview.

Click a card or focus it and press Space or Enter to show the original below the gallery. The other cards stay available so you can switch images directly. **Close Preview** returns focus to the card that opened the current image. Scroll vertically over the details or cards to move the page.

In **Edit**, the Example images section shows every saved image and its optional Timeframe. Use **Select images** to add files, edit or clear a Timeframe, or choose **Remove**. Removing a saved image from the draft asks for confirmation. **Save Changes** commits the Setup fields and image changes together. **Cancel** returns directly to the list and discards the draft. If Save fails, the saved gallery stays intact and the draft remains available.

Galleries start empty and are optional. Deleting an eligible Setup removes its image references. Physical cleanup checks the other owners before deleting an original. A Setup referenced by Trades retains its existing deletion protection. Historical Playbook content stays in its separate archive.

## Storage and recovery

Migration `20261123085402_AddSetupExamples` adds the Setup image table and its owner foreign key. A successful upload records the file's size and SHA-256 alongside its generated storage key. Canceling before save writes nothing. A failed file copy or rejected metadata insert cleans up the staged file. Complete backups carry the originals, and portable exports carry the metadata. [Backup and restore](backup-restore.md#trading-setup-example-images)

See the [review, implementation and checks](trading-setups-review.md).

## Earlier verification

### Setup status retirement and Mistakes geometry — 5 December 2026

Started on clean develop, HEAD 41b186b7f3512b8e458737c781c8242da6cf811d. All databases, notes, images and Trades used for verification are synthetic. No production journal, CSV import confirmation or Git writes are involved.

The Setup Status column/detail badge, Activate/Deactivate menu entries, ViewModel command/busy state, lifecycle use case/command/DI registration and Domain activation methods are removed. Catalog ordering is case-insensitive Name then ID. Manual Trade creation, manual correction and the separate Setup assign/change action all accept legacy inactive Setups. Picker reloads retain selection by the existing ID logic. Notebook lists and resolves all saved Setups without an inactive label or activity restriction. Current Calendar/Journal, Dashboard and Breakdown Setup labels likewise ignore the retired flag; Account and Instrument lifecycle rules are preserved.

Compatibility: the existing physical TradingSetups.IsActive column and read-only Domain/projection bits remain for older journals, logical exports and immutable saved-review/reference snapshots. New records retain their historical default; existing values are not normalized, truncated or rewritten. Normal edits preserve IDs, the old bit and creation metadata. No schema migration or backup/export format bump is needed. The supported older backup schemas preserve legacy inactive Setup IDs and current backups retain their example originals, Timeframes, Notebook links and metadata. Retired Playbook entry points remain absent; legacy snapshot/capture carriers still validate exact identity/revision/timestamps, with no active-state gate.

Deletion requires destructive confirmation. HasReferencesAsync checks exact Trade classification references and typed Notebook Setup links, including links in retained/trash notes. The write store rechecks inside an immediate SQLite transaction before removing image metadata or the Setup. A link added after preflight therefore blocks deletion; a Trade link that happens to share a Setup GUID does not. Referenced Setups are not silently deleted, and the message no longer advises deactivation. Saved immutable review/plan snapshots remain self-contained and readable; their contents are not rewritten. Existing shared-file ownership checks remain in force when an unused Setup is explicitly deleted or an example removed.

The requested Mistakes target was clarified as about 200 DIP from the table's left edge. Both header and row use a 168-DIP Name column; the existing 17-DIP table inset and 16-DIP Description inset place the actual text at 201 DIP. Description receives the recovered normal-width space; Actions stays at the right edge. The 590-DIP minimum table and horizontal scrolling, three-line rendered ellipsis, full tooltip, full automation text and detail description remain unchanged. The compiled regression checks the actual header and row positions, not just column declarations.

Focused checks cover legacy Setup creation/correction/assignment, Notebook linking/resolution, typed/raced deletion guards, image and backup/restore ownership, old schemas, preserved Trade links and immutable snapshots, and compiled Mistakes/Setups layouts in Light/Dark at normal and narrow/high-DPI sizes. Initial checks exposed assertions for retired inactive labels and an ImmutableArray container-equality assertion in the new backup fixture; those were corrected to validate the requested labels and exact link contents. No readiness assertion, native click, deadline, retry, skip or concurrency rule was weakened. Final Release build passed with zero warnings/errors in 5.69 seconds (build-gate-final.log). The preceding UI acceptance build also passed in 13.55 seconds. Focused results are 383 Desktop, 285 Domain, 147 Application and 232 Infrastructure passes: 1,047 distinct passing cases, zero failed/skipped. Final Desktop evidence is desktop-acceptance; unchanged core evidence is focused-final. Additional analytics checks passed 46 Application and 30 Infrastructure cases (analytics-final); after removing overlap, focused verification contains 1,111 distinct passes, zero failed/skipped. An audit identified three remaining obsolete inactive-Setup label expectations outside the first focused filter. The first gate, release-20261205-181330-4ee951de8a4a44419b716155cf3e2240, was deliberately stopped after 3m 01.22s in exclusive WPF before complete results; its interrupted logs/timing/source and explanatory note are retained. It has no complete-gate totals and is not acceptance evidence. The expectations were corrected while retaining exact names, grouping IDs and Account/Instrument lifecycle labels. The final complete gate passed: **5,560 passed, 0 failed, 1 skipped; exit 0; 14m 05.65s**. Run: release-20261205-181825-8c905676b0fd4e0b8aeaf116bef02ad4. Top-level passes: 153 exclusive WPF, 581 Domain, 1,021 Application, 1,662 Infrastructure and 2,143 parallel Desktop. All 5,561 top-level identities are unique across the complementary partitions; child results are not added to these totals. The sole skip remains exactly RulesViewTests.CompiledThemesNarrowHighDpiBindingsValidationHistoryAndWindowClose, the existing authorized CLR-crash quarantine; its cause is not claimed fixed. Compared with the preceding completed 5,571-case gate, the inventory is ten cases smaller: Domain −4, Application −6, combined Desktop −3, Infrastructure +3. This reflects retired lifecycle cases plus legacy-selection/backup/deletion regressions, not omitted tests or new skips. Exact added/removed/renamed identities are retained in inventory-comparison.json. The local gate finished within 20 minutes; matching hosted timing remains unverified. Evidence includes release.log, release-timing.json, tested-source.json, focused-summary.json, inventory-comparison.json, and the final run's summary.json and TRX files. No unchanged gate retry was used. Evidence is under TestResults/SetupStatusRetirement. The exact existing Rules quarantine remains unchanged. Physical input, native high-DPI appearance and screen-reader speech remain unverified; compiled renders and native fixture checks are reported separately from manual acceptance. Matching hosted CI remains unverified.

### November gallery verification

This verification covers the 24 November workspace changes on develop at `0879748` plus the working-tree changes. Fixtures use synthetic journals and images.

| Check | Local result |
| --- | --- |
| Release build | Exit 0 in 22.40s with zero warnings or errors. |
| Complete local Release gate | 5,493 passed, 0 failed, exit 0 in 13m 59.34s. The only skip was the existing [Rules quarantine](rules-view-quarantine.md). Exclusive WPF passed 152/152. |
| Focused tests | 78 passed, 0 failed, 0 skipped. Application passed 17, Infrastructure 37 and Desktop 24. |
| Editing and file ownership | Tests covered staging and clearing Timeframes, confirming or declining removal, Cancel returning to the list, failed Save retaining the draft, and successful Save. A synthetic SQLite rejection preserved the previous fields and gallery and reclaimed the new file. A second Setup retained access to its shared original after removal from the first Setup. |
| WPF layout and scrolling | Inspected compiled Light and Dark galleries, open previews and editors at 1000 DIP/96 DPI and 460 DIP/240 DPI. The fixture paired a short and long filename with wide and tall thumbnails. Bound checks measured equal cards and thumbnail areas, aligned Remove buttons, original placement, scroll-to-top on View, and ordinary and fractional wheel deltas in both directions. |
| Windows input | A native mouse click opened a card. WPF Space activated another card while the preview was open. Close Preview returned keyboard focus to the correct opener. |

Focused TRX files and render PNGs are under `TestResults/setup-gallery-edit/final/`.

### Live Windows acceptance

On 24 November 2026, the Release executable built from clean develop `48dfb6af92ff3f77596c45397585f9fe5ac86494` started with `--isolated-data-root` in a fresh temporary profile. The build passed with zero warnings and zero errors. The live Setup used four generated PNGs with wide, portrait and square proportions. The portrait image had a long filename and a **15 min** Timeframe.

| Check | Live result |
| --- | --- |
| Native multi-file selection | The operator selected all four files in one Windows picker confirmation. Four staged cards appeared. After saving, the isolated database listed all four under the same Setup. The portrait retained its Timeframe and every stored original matched its source byte for byte. |
| Physical touchpad | The operator used a two-finger gesture to scroll down with the pointer over the portrait card, then scrolled up with the pointer over its open preview. The page moved in both directions. |
| Windows Narrator | Opening the portrait preview focused **Close Preview**. Pressing Space closed the preview, and Windows UI Automation and Narrator's visible focus outline both identified the original portrait card. The operator heard Narrator announce the image and its **15 min** Timeframe. |
| Live card layout | Inspected Light at 100% and both Light and Dark at 250% Windows scale on the live app. The app was relaunched at 250% and Windows reported 240 DPI for its window. All four cards had equal dimensions and aligned Remove buttons. Wide, square and portrait thumbnails kept their proportions. The long filename wrapped to two lines and the preview showed its full label. The Dark preview at 240 DPI opened below all four cards. |

### Changed files

- `README.md`
- `docs/trading-setups.md`
- `src/PersonalTradingJournal.Application/Setups/ISetupExampleStore.cs`
- `src/PersonalTradingJournal.Application/Setups/UpdateTradingSetupCommand.cs`
- `src/PersonalTradingJournal.Application/Setups/UpdateTradingSetupResult.cs`
- `src/PersonalTradingJournal.Application/Setups/UpdateTradingSetupUseCase.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Setups/TradingSetupsViewModel.Images.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Setups/TradingSetupsViewModel.cs`
- `src/PersonalTradingJournal.Desktop/Views/Setups/TradingSetupsView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Setups/TradingSetupsView.xaml.cs`
- `src/PersonalTradingJournal.Infrastructure/Setups/SetupExampleStore.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Setups/SetupCardInputTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Setups/SetupExampleViewTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Setups/TradingSetupsViewModelTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Backups/SetupExampleTests.cs`

### Previous create and inline-view verification

Verified locally on 24 November 2026 on develop at `a7f1502` plus the working-tree changes. The Release build completed with zero warnings and errors. All fixtures used synthetic journals and files.

| Check | Result |
| --- | --- |
| Focused tests | 107 passed, zero failed or skipped. Application passed 31, Infrastructure 52 and Desktop 24. |
| Create and rollback | Covered creation without images, multi-image creation with optional Timeframes, staged removal and Cancel. Cancellation after the first copy, rejection of a later file and a failed database write left no newly created rows or files. A previously owned original remained intact. |
| Gallery and accessibility | In an isolated Windows window, a native mouse click and WPF Space input each opened the intended card. Back returned keyboard focus to its opener. Opening preserved the image and raised no deletion prompt. Separate removal checks covered declining and confirming. |
| Restore | A restored Setup opened its original through the production decoder and returned to the gallery. This change used the existing schema and backup format. |
| Compiled renders | Inspected the new form, saved cards, dividers and inline original in Light and Dark at 1000 DIP/96 DPI and 460 DIP/240 DPI. The two staged images retained independent Timeframe fields and the full preview scaled to fit. |
| Complete local Release gate | 5,490 passed, 0 failed. The existing [Rules quarantine](rules-view-quarantine.md) was the single skip. All 152 exclusive WPF cases passed. Exit 0 in 13m 45.17s. |

Manual Windows multi-file picker interaction, physical high-DPI inspection and screen-reader speech remain pending. Local evidence is under `TestResults/setup-create-inline/final/`. It includes the gate summary, timer, focused results, renders and the exact changed-file list in `changed-files.txt`.

## Previous gallery verification

The Release build on develop at `3ef9957` plus the working-tree changes completed with zero warnings and errors. EF reported no pending model changes. Verification used synthetic journals and image files.

| Check | Evidence |
| --- | --- |
| Setup commands and compiled WPF | 63 Desktop tests passed. The gallery check exercised Upload, Cancel, failed Save, successful Save, View and confirmed removal. It checked the exact row ID on Edit, all headings, equal 78 × 36 DIP action buttons, and horizontal reachability. |
| Database, file ownership and recovery | 174 Infrastructure tests passed. Coverage included failed copies and metadata writes, shared originals, exact-owner removal, damaged backup rejection and restore of a pre-image backup. |
| Restored gallery | The Desktop backup workflow reopened a restored Setup, decoded the card thumbnail through the production WPF viewer, checked the original bytes and verified that View was enabled. |
| Visual inspection | Compiled offscreen renders were inspected in Light and Dark at 1000 DIP/96 DPI and 460 DIP/240 DPI. Physical mouse and keyboard use, the native file picker and full-size viewer, screen-reader speech, and hosted acceptance remain unverified. |
| Complete local Release gate | 5,484 passed, 0 failed, 1 existing Rules quarantine skip. Exit 0 in 13m 35.90s. Exclusive WPF passed 151/151. |

The first integrated gate had three stale schema expectations. The final contracts explicitly require the 33rd migration, the Setup example record, and its owner foreign key and cascade. The authorized Rules skip is documented in the [quarantine record](rules-view-quarantine.md).

Local evidence is under `TestResults/setup-images/`. The `acceptance` directory contains the complete gate summary and timer, `acceptance-desktop` and `acceptance-infrastructure` contain the focused TRX files, and `renders` contains the eight inspected layouts. The exact working-tree changes are listed in `changed-files.txt`.


## Files changed for Setup status retirement and Mistakes geometry

- `README.md`
- `docs/backup-restore.md`
- `docs/desktop-ui.md`
- `docs/domain-model.md`
- `docs/notebook.md`
- `docs/trading-setups.md`
- `src/PersonalTradingJournal.Application/Analytics/Breakdown/BreakdownGroupKey.cs`
- `src/PersonalTradingJournal.Application/Notebook/NotebookLinkTargets.cs`
- `src/PersonalTradingJournal.Application/Setups/DeleteTradingSetupUseCase.cs`
- `src/PersonalTradingJournal.Application/Setups/ITradingSetupDeletionStore.cs`
- `src/PersonalTradingJournal.Application/Setups/SetTradingSetupActiveStateCommand.cs` (removed)
- `src/PersonalTradingJournal.Application/Setups/TradingSetupDetails.cs`
- `src/PersonalTradingJournal.Application/Setups/TradingSetupLifecycleUseCase.cs` (removed)
- `src/PersonalTradingJournal.Application/Setups/TradingSetupListItem.cs`
- `src/PersonalTradingJournal.Application/Trades/CreateManualTradeUseCase.cs`
- `src/PersonalTradingJournal.Application/Trades/SetTradeTradingSetupUseCase.cs`
- `src/PersonalTradingJournal.Application/Trades/UpdateTradeUseCase.cs`
- `src/PersonalTradingJournal.Desktop/App.xaml.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Calendar/CalendarTradePresentation.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Dashboard/DashboardCurrencyPresentation.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Notebook/NotebookWorkspaceViewModel.Links.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Setups/TradingSetupsViewModel.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Trades/TradesViewModel.cs`
- `src/PersonalTradingJournal.Desktop/Views/Mistakes/TradingMistakesView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Setups/TradingSetupsView.xaml`
- `src/PersonalTradingJournal.Domain/Setups/TradingSetup.cs`
- `src/PersonalTradingJournal.Domain/Setups/TradingSetupPlaybookRevision.cs`
- `src/PersonalTradingJournal.Domain/TradingPlans/TradingPlanReferenceSnapshot.cs`
- `src/PersonalTradingJournal.Infrastructure/Notebook/NotebookService.Links.cs`
- `src/PersonalTradingJournal.Infrastructure/Notebook/NotebookService.Queries.cs`
- `src/PersonalTradingJournal.Infrastructure/Setups/TradingSetupDeletionStore.cs`
- `src/PersonalTradingJournal.Infrastructure/Setups/TradingSetupReader.cs`
- `tests/PersonalTradingJournal.Application.Tests/Analytics/Breakdown/BreakdownGroupKeyTests.cs`
- `tests/PersonalTradingJournal.Application.Tests/Analytics/Breakdown/BreakdownMetricCalculatorTests.cs`
- `tests/PersonalTradingJournal.Application.Tests/Setups/TradingSetupManagementUseCaseTests.cs`
- `tests/PersonalTradingJournal.Application.Tests/Setups/TradingSetupUseCaseTests.cs`
- `tests/PersonalTradingJournal.Application.Tests/Trades/CreateManualTradeUseCaseTests.cs`
- `tests/PersonalTradingJournal.Application.Tests/Trades/SetTradeTradingSetupUseCaseTests.cs`
- `tests/PersonalTradingJournal.Application.Tests/Trades/TradeLifecycleUseCaseTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Calendar/CalendarInlineTradeTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Journals/JournalTradeContextSqliteTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Journals/JournalTradeContextTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Journals/JournalTradeContextViewTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Mistakes/MistakesWorkspaceViewTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Navigation/MainWindowViewModelTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Notebook/NotebookLinkTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Notebook/NotebookLinkViewTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Resources/EntityActionResourceTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Settings/DataBackupsFlowTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Setups/SetupExampleViewTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Setups/TradingSetupsViewModelTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/TestDoubles/FakeTradingSetupDeletionStore.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Trades/TradesViewModelTests.cs`
- `tests/PersonalTradingJournal.Domain.Tests/Setups/TradingSetupTests.cs`
- `tests/PersonalTradingJournal.Domain.Tests/TradingPlans/TradingPlanSnapshotTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Backups/SetupExampleTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Backups/SetupStatusCompatibilityTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Notebook/NotebookLinkTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Analytics/BreakdownAnalyticsReaderTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Analytics/DashboardAnalyticsReaderTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Integration/ProductionPersistenceIntegrationTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Setups/TradingSetupCatalogPersistenceTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Setups/TradingSetupDeletionStoreTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Setups/TradingSetupPersistenceMapperTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Setups/TradingSetupPersistenceRoundTripTests.cs`
