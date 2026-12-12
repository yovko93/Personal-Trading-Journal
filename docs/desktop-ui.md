# Desktop UI Architecture

## Workspace actions

Mistakes and Trading Setups open directly with their upper-right New and Refresh actions above the lists. Trades places Add Trade before Refresh. Rules groups its page actions at the upper right and keeps each row’s editing controls beside the content they affect. [Rules](trading-rules.md#title-spacing) · [Trades](trades-workspace.md#filtering-the-trade-list)

## Setup lifecycle retirement and Mistakes column position — 5 December 2026

Final local verification: **zero Release build warnings/errors; 1,111 distinct focused passes; complete gate 5,560 passed, 0 failed and the one unchanged Rules quarantine skip; exit 0; 14m 05.65s**. Compiled Light/Dark normal/narrow high-DPI renders were inspected. Physical UI/screen-reader acceptance and matching hosted CI remain unverified. [Exact evidence and changed files](trading-setups.md#setup-status-retirement-and-mistakes-geometry--5-december-2026).

Setups now has Name, Description and Actions, with no current Status or lifecycle actions. Legacy inactive Setups remain selectable in Trades and Notebook; their IDs, images and historical references persist. Referenced deletion checks both Trades and typed Notebook links, with a transactional recheck before image cleanup. Mistakes now uses shared 168-DIP Name columns so Description begins at about 201 DIP in header and rows, retaining three-line ellipsis and full tooltip/accessibility text. [Current results, compatibility and complete changed-file inventory](trading-setups.md#setup-status-retirement-and-mistakes-geometry--5-december-2026).

## Rules, Instruments and Mistakes refinement — 5 December 2026

Started on clean `develop`, HEAD `9791fbc14af798cec4d82bda2e8c18c8f2608fd2`. All journals and files used for verification are synthetic. No production data, commits, pushes or merges are involved.

Rules titles retain their centered 24-DIP heading style and wrap naturally. Only later title containers receive an eight-DIP top margin; the first has zero margin, and the final title has no bottom margin before Create rule / Modify title. The compiled check measures all three boundaries rather than relying on XAML alone. See [Rules guide](trading-rules.md#compact-saved-titles--5-december-2026).

The Instruments baseline **already matched** the actual row Actions column midpoint in Light/Dark at 2000/96, 1280/96 and 480/240 DIP/DPI: respectively about 1911, 1191 and 391 DIP after scrolling to the right. No offset defect was reproduced. The heading now stretches across the same 144-DIP cell with centered text, making the column contract explicit without an arbitrary offset. View and overflow remain at the row column's right edge with their existing dimensions and padding. Before/after geometry JSON and compiled renders are retained under `TestResults/RulesInstrumentsMistakes/`.

Mistakes now has only **Name, Description and Actions**. The Status column/badge, row/detail Activate/Deactivate entries, ToggleActive command and busy state, lifecycle use case/command/DI registration, and Domain activation methods are removed. Catalog ordering is case-insensitive Name then ID, independent of the legacy flag. All saved Mistakes, including formerly inactive records, can be viewed, edited and selected for new Trade assignments. Existing duplicate checks, exact Trade targeting, guarded deletion of unused records and protection of referenced records remain. Blocked deletion explains historical-link protection instead of suggesting a removed action. Live Trade and Calendar/Journal classification displays no longer label Mistakes inactive; Setup/Account/Instrument status and immutable saved reviews are unchanged.

**Compatibility decision:** retain `TradingMistakes.IsActive` and its read-only Domain/projection equivalents only as legacy storage/export/review data. Detail edits preserve its original bit along with identity and creation time. No current eligibility, sorting, command or status display depends on it. There is no schema/format rewrite or normalization of user records, so current databases and supported older complete backups keep their Mistakes and historical links. Logical export retains the compatibility field. Existing saved review snapshots/citations remain readable and are not rewritten. Tests cover legacy false values through current backup/restore and export, both supported older backup schemas, preserved Trade association IDs/notes, editing and subsequent assignment. See [backup compatibility](backup-restore.md#retired-mistake-status-compatibility--5-december-2026).

Each list description has three 20-DIP lines, wraps, and uses an actual rendered ellipsis when longer. The full value remains in View, tooltip and automation name. The shared table binds its width to the horizontal viewport with a 590-DIP minimum: this is necessary because unbounded horizontal measurement otherwise lets a long description expand star columns to its full text width. An initial focused check reproduced that normal-width overflow, and the viewport constraint corrects it while preserving usable narrow horizontal scrolling. Header/row widths, origins and Actions midpoints are measured in the compiled test; it also checks exactly three rendered text baselines and an ellipsis glyph, not merely a clipping rectangle.

Final Release build passed with **zero warnings/errors in 8.18 seconds** (`build-acceptance.log`). Final focused Desktop checks passed **362 cases, zero failed, with the original single Rules quarantine skip** in 59 seconds (`focused-acceptance/`). Core checks passed **58 Domain, 33 Application and 62 Infrastructure cases**, zero failed/skipped (`focused-core/`; its overlapping Desktop selection is superseded by final Desktop results). This is **515 distinct passing focused cases plus one existing skip**, without adding child counts. The earlier focused width assertion failed in both overlapping selections and is retained as evidence of the unconstrained-description overflow corrected above; no assertion or deadline was weakened. Before/after Instruments geometry, Rules title renders, and Mistakes left/right-scrolled list/detail renders were inspected in both themes and size classes. The complete `pwsh -File scripts/Test-Release.ps1` gate ran once after focused checks passed and **passed: 5,570 passed, 0 failed, 1 skipped; exit 0; 14m 09.53s**. Run: `release-20261204-223343-deb4f21cede34dbaac3ccdc86f22543b`. Top-level passes: 153 exclusive WPF, 585 Domain, 1,027 Application, 1,659 Infrastructure and 2,146 parallel Desktop. The 5,571 top-level identities are unique across the complementary partitions; child results are evidence, not extra totals. The sole skip remains exactly `RulesViewTests.CompiledThemesNarrowHighDpiBindingsValidationHistoryAndWindowClose`, the previously authorized CLR-crash quarantine; its cause is not claimed fixed and its declaration/policy are unchanged. No new skip, retry, deadline or concurrency change was introduced. The local gate finished within 20 minutes; hosted timing for this resulting tree is unverified. Compared with the preceding 5,582-case gate, the inventory has 11 fewer cases: Domain −4, Application −7, combined Desktop −1 and Infrastructure +1, reflecting removal of obsolete lifecycle coverage plus replacement/legacy regressions. Renamed/parameterized identities are recorded separately in `inventory-comparison.json`; the lower total is not an omitted partition. Exact evidence: `release.log`, `release-timing.json`, `tested-source.json`, `inventory-comparison.json`, and the run's `summary.json`/parent and child TRX files. Evidence is under `TestResults/RulesInstrumentsMistakes/`. The exact original Rules quarantine is unchanged. Physical mouse/touchpad inspection, native high-DPI appearance and screen-reader speech remain pending; compiled renders, automation names and logical focus are automated evidence. Matching hosted CI is not verified.

## Purpose

`PersonalTradingJournal.Desktop` contains the Windows WPF presentation layer and the application's composition root. M4 established the shell, M5 added Accounts and Instruments, M6–M8 completed manual Trade capture, browsing, closure, and screenshots, M9 added Trading Setup and Trading Mistake classification, and the Desktop Theme System added persisted System/Dark/Light appearance. Later milestones added CSV import, Dashboard analytics, Calendar review and the M14.2 daily Journal editor. Remaining placeholder destinations are intentionally unimplemented.

This document explains how to extend the Desktop layer without moving trading logic or persistence access into the UI.

## Semantic action styling

Close, View, Edit, Remove and Cancel use shared role styles and Light/Dark resources throughout the application, including compact row-menu Edit entries and image/dialog actions. Close is pale red and remains distinct from destructive Remove. Existing commands, geometry and confirmation behavior are preserved. See [the semantic action guide](semantic-actions.md) for the inventory, state/contrast checks, exact changed files and verification limits.

## Overflow menu triggers

All three-dot triggers use `PtjOverflowButtonStyle`. Light uses a soft gray-green fill and Dark uses a muted deep teal. Both use the theme accent for the dots, a subtle border, stronger hover and pressed fills, a keyboard focus ring, and a neutral disabled palette. An open menu uses the pressed treatment. The shared style uses the existing 36-DIP icon-button height. Trading Setups and Mistakes keep their 78-DIP row buttons.

| Workspace | Three-dot triggers |
| --- | --- |
| Accounts | List row and details |
| Instruments | List row and details |
| Trades | List row and details |
| Trading Setups | List row and details |
| Mistakes | List row and details |
| Notebook | Global tag and note actions |

The style applies to the trigger only. Menu entries keep their existing semantic colors, including destructive Delete entries. The Notebook Refresh icon uses the same blue style as other Refresh buttons. The New note templates chevron retains its own style.

### Overflow verification

The Release build completed with zero warnings and errors in 1m 02.40s. The focused run returned **59 passed, 10 failed, 0 skipped**, exit 1. The source inventory, shared compiled states, and bound layout checks passed. The failures were three Instruments mouse-ownership checks, four Notebook note menu readiness checks, two Notebook tag menu ownership checks, and one Notebook native Trash case. The Instruments and note menu snapshots record HWND `0x304D6` (window class `Campaign Manager`, process `RUXIMIH`) at the intended coordinates and in the foreground. The fixture windows did not own those native input targets.

Compiled renders of the shared states and representative Instruments, Trades, Trading Setups and Mistakes layouts were inspected in Light and Dark at normal widths and at 360–480 DIP/240 DPI. The three dots and keyboard focus ring are visible, and the bound row actions fit their columns. Evidence is under `TestResults/OverflowButtons/focused/`.

After the desktop was cleared, the same focused selection passed **69 tests, 0 failed, 0 skipped**, exit 0. The native Instruments and Notebook checks passed, including repeated clicks, keyboard operation and the expected menu commands. The Notebook captures show the three dots in focus, open, hover and disabled states in both themes at 1280 DIP/96 DPI and 480 DIP/240 DPI. The Dark narrow Instruments popup retained its lavender Edit and destructive Delete colors. Results and images are under `TestResults/OverflowButtons/focused-clear-desktop/`.

The first complete-gate attempt was stopped during the exclusive WPF partition at 5m 35.80s after the user cleared the desktop. It returned exit 1 and has no complete totals. Its evidence is under `TestResults/OverflowButtons/gate/release-20261206-164929-c1ff2d0201b3425e9c3a9c82f7b7f5ad/`.

The complete gate on the clear desktop finished in **13m 56.95s** with **5,564 passed, 0 failed and 1 skipped**, exit 0. Top-level results were 153 exclusive WPF passes, 581 Domain passes, 1,021 Application passes, 1,665 Infrastructure passes and 2,144 parallel Desktop passes. The sole skip was the existing Rules quarantine, `RulesViewTests.CompiledThemesNarrowHighDpiBindingsValidationHistoryAndWindowClose`. The summary and TRX evidence are under `TestResults/OverflowButtons/gate-clear-desktop/release-20261206-165931-f7ff98c6188c4a8dadb0dd9e3d9c1e89/`. Manual interaction, screen-reader speech and hosted CI were outside this local verification.

### Changed files

- `README.md`
- `docs/desktop-ui.md`
- `src/PersonalTradingJournal.Desktop/Resources/Controls.xaml`
- `src/PersonalTradingJournal.Desktop/Resources/Themes/LightTheme.xaml`
- `src/PersonalTradingJournal.Desktop/Resources/Themes/DarkTheme.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Accounts/AccountsView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Instruments/InstrumentsView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Mistakes/TradingMistakesView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Notebook/NotebookWorkspaceView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Setups/TradingSetupsView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Trades/TradesView.xaml`
- `tests/PersonalTradingJournal.Desktop.Tests/Notebook/NotebookHeaderViewTests.Menus.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Resources/EntityActionResourceTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Resources/SemanticActionStyleTests.cs`

## Mistakes workspace

Historical workspace implementation and verification follow. The Status column/lifecycle described here is superseded by [the 5 December refinement](#rules-instruments-and-mistakes-refinement--5-december-2026).

The Mistakes list shows Name, Description, Status and Actions with matching header and row columns. The table shares horizontal scrolling at narrow widths and uses the Setups row action geometry. View opens the selected Mistake. The row overflow menu contains Edit, the applicable Activate/Deactivate action and Delete.

Edit loads the exact row ID. Cancel clears the draft and selected detail, returning directly to the list whether editing began from a row or from View. The existing Save workflow handles persisted changes. The View layout uses themed separators around Description and a wrapping Created/Updated group, matching Trading Setups.

### Verification on 26 November 2026

Based on develop `89e6888c1c300b33f32399ae6125441acbe5251c` plus this workspace change. Release built with zero warnings and errors in 47.63s. The focused Desktop run passed 22 cases. ViewModel regressions cover both Edit entry paths, discarded text and unchanged stored values with zero update calls. The isolated compiled WPF regression checks two distinct row targets, menu commands and focusability, column offsets, horizontal reachability, detail dividers and collapsed detail/editor visibility after Cancel.

Eight compiled renders were inspected in Light and Dark at 1000 DIP/96 DPI and 460 DIP/240 DPI. At narrow widths the shared scrollbar exposes the Actions column and preserves alignment. Artifacts are under `TestResults/mistakes-workspace/focused/mistakes-layout-20261126-161454-8e193502dbe649ec9a51ce99f14a4faf/renders/`.

The complete Release gate passed with **5,512 passed, 0 failed and 1 existing Rules quarantine skip**, exit 0, in **14m 02.26s**. Exclusive WPF passed 152, Domain 589, Application 1,034, Infrastructure 1,630 and parallel Desktop 2,107. The single skip is the documented Rules view quarantine. The two additional top-level cases cover the second Cancel entry path and the compiled Mistakes workspace. Results are retained in `TestResults/mistakes-workspace/gate/release-20261126-161514-00892655a6c841f7a4d1cb6b7ea64b4c/`, with `gate-time.json` in the workspace results directory. Hosted verification remains pending.

Changed files are `README.md`, `docs/desktop-ui.md`, `src/PersonalTradingJournal.Desktop/ViewModels/Mistakes/TradingMistakesViewModel.cs`, `src/PersonalTradingJournal.Desktop/Views/Mistakes/TradingMistakesView.xaml`, `tests/PersonalTradingJournal.Desktop.Tests/Mistakes/TradingMistakesViewModelTests.cs` and `tests/PersonalTradingJournal.Desktop.Tests/Mistakes/MistakesWorkspaceViewTests.cs`.

Native mouse/keyboard menu activation, physical horizontal scrolling and screen-reader announcements remain pending. The compiled checks verify bindings, focusable controls and layout.


## Shell Structure

`MainWindow` is the permanent application shell. Its layout has three stable regions:

- a grouped navigation sidebar;
- a page header; and
- a content region that fills the remaining workspace.

The window defaults to `1280x800`, has a minimum size of `1000x650`, retains native Windows chrome, and uses a fixed 252-pixel sidebar. The sidebar and page content support intentional vertical scrolling, while horizontal overflow is disabled. The sidebar itself does not collapse or get replaced at smaller supported sizes; only its four feature groups can be collapsed independently.

`MainWindow.xaml.cs` handles constructor injection, `InitializeComponent()`, `DataContext` assignment and the native window-close hook. `OnClosing` delegates to `MainWindowViewModel.TryCloseWindow()`, allowing the Journal editor to protect unsaved text or an in-progress save. It contains no persistence or trading logic; navigation routing remains in the shell ViewModel.

## MVVM Boundary

The shell uses `CommunityToolkit.Mvvm` rather than custom MVVM infrastructure. ViewModels derive from `ObservableObject`, and shell navigation is exposed through `RelayCommand<NavigationDestination>`.

```text
MainWindow
  -> DataContext: MainWindowViewModel
       -> CurrentDestination
       -> NavigateCommand
       -> PageTitle
       -> CurrentContentViewModel
            -> ContentControl
                 -> implicit DataTemplate
                      -> View
```

`MainWindowViewModel` owns shell presentation state only. Accounts, Instruments, Trades, Journal, Trading Setups, Trading Mistakes, and Settings keep feature presentation behavior in their own ViewModels while Domain rules and persistence access remain behind Application-layer boundaries and use cases.

## Navigation

`NavigationDestination` is a Desktop-only enum that represents shell destinations. It has no domain meaning and is not persisted.

The current navigation order is:

- Dashboard
- Notebook
- **Trading:** Trades, Journal, Calendar, Import
- **Analysis:** Performance, Setups, Mistakes, Breakdown
- **Planning:** Trading Plan, Rules
- **Review:** Daily Review, Weekly Review, Monthly Review
- Accounts
- Instruments
- Settings

There are 18 destinations in total.

`MainWindowViewModel` builds one deterministic navigation catalog for the 18 destinations. `TopNavigationItems` contains Dashboard and Notebook; `NavigationSections` contains the collapsible Trading, Analysis, Planning, and Review groups; and `BottomNavigationItems` contains Accounts, Instruments, and Settings below a semantic divider. `MainWindow.xaml` renders these collections through shared item and section templates instead of repeating one Button block per route.

`CurrentDestination` remains authoritative routing state. The catalog's item-level `IsSelected` values are synchronized from it so exactly one destination receives selected styling. Every item passes its typed destination through `CommandParameter` to the existing centralized `NavigateCommand`; section headers only toggle their own `IsExpanded` state and never navigate. Groups start expanded, retain their state for the main-window session, and automatically expand if navigation targets one of their children.

Project-owned vector geometries live in `Resources/Icons.xaml`. Navigation items carry only semantic icon resource keys, and one Desktop converter resolves those keys for the shared template. Icons inherit the same normal, hover, selected, disabled, and focus-aware foreground behavior as their labels; no external icon font, bitmap asset, or package is required.

There is intentionally no `NavigationService` or `INavigationService`. `MainWindowViewModel` is currently the only owner and initiator of shell navigation, so a separate service would add indirection without protecting a real boundary. Introduce one only if another ViewModel later needs to initiate cross-feature navigation.

## Content Hosting

`MainWindow` does not create or switch Views manually. It binds a stretching `ContentControl` to `CurrentContentViewModel`. The active ViewModel therefore determines the rendered content without placing View construction in a ViewModel or code-behind.

Repeated navigation to the current destination is ignored. This preserves the current content instance and its current transient state, and avoids unnecessary View recreation.

`MainWindowViewModel` retains the injected Dashboard, Calendar, Trades, Journal, Import, Accounts, Instruments, Trading Setups, Trading Mistakes, and Settings ViewModels for the main-window lifetime. Navigating away and returning reuses those exact feature instances; Calendar rereads its selected month on re-entry, while the existing retained feature lists/reference caches keep their established loading behavior. Entering Accounts, Instruments, Setups, Mistakes, Trades, or Import from another destination explicitly resets feature-local transient presentation state: open detail/edit/create surfaces, unsaved drafts, selected import files, generated previews, validation state, and operation feedback do not reappear on re-entry. Journal resets to today's New York date and All accounts on accepted departure/re-entry, clears its editor and History pages/selections, and reloads that exact entry. Its discard guard runs before departure; a veto preserves all state. Dashboard, Calendar, Settings, placeholders, and same-destination clicks keep their existing behavior.

Before navigating away from Journal, the shell calls `JournalViewModel.TryLeave()`. Dirty text requires discard confirmation; declining keeps both the Journal page and its draft. The same guard runs before window close. While Save is in progress, both transitions are blocked until it finishes or cancellation completes. Successful departure deactivates Journal and cancels its outstanding read. Clicking the already-selected Journal destination does not reload or discard text.

## ViewModel-to-View Mapping

`App.xaml` contains implicit `DataTemplate` mappings:

```text
DashboardViewModel   -> DashboardView
CalendarViewModel    -> CalendarView
TradesViewModel      -> TradesView
JournalViewModel     -> JournalView
AccountsViewModel    -> AccountsView
InstrumentsViewModel -> InstrumentsView
ImportViewModel      -> ImportView
TradingSetupsViewModel -> TradingSetupsView
TradingMistakesViewModel -> TradingMistakesView
SettingsViewModel        -> SettingsView
PlaceholderViewModel -> PlaceholderView
```

WPF resolves these mappings from the runtime type of `CurrentContentViewModel`. Future feature mappings should follow the same pattern unless a concrete requirement justifies a different presentation mechanism.

## Placeholder Policy

Ten destinations—Dashboard, Calendar, Trades, Journal, Import, Accounts, Instruments, Setups, Mistakes, and Settings—have concrete content. The remaining nine destinations share `PlaceholderViewModel` and `PlaceholderView`. This avoids empty feature-specific View/ViewModel pairs that would contain no state or behavior.

Replace a placeholder only when its destination gains real presentation state and an Application use case. Until then, placeholder content is an accurate representation of product status, not missing architecture.

## Journal Editor, Daily Review, Calendar Integration and History (M14.2–M14.6)

The Journal page edits one explicit New York date and exact Account scope through `IDailyJournalRepository`. The date defaults to today in New York; All accounts is its own entry, and inactive Accounts remain selectable with inactive labels. Days without Trades are valid. Unavailable Account selections keep their original IDs and a visible unavailable state, with writes blocked.

The page defaults to compact saved-entry content and expanded Review History. Top-level **Add Journal** or a saved draft's **Continue Journal** explicitly opens the multiline form. The freeform field is 120 DIPs high and the three answer fields are 72 DIPs high, with internal scrolling. Standalone and inline editors have one **Save Journal / Cancel** row below all fields and no Complete review button. Save or **Ctrl+S** sends exact text and all answers together as Completed. Journal text requires a Unicode letter or digit; answers are optional. An inline field message explains a rejected completion and preserves edits. Answers-only historical Completed entries remain readable. Success closes the form; failures/cancellation/conflicts retain it and every local value with Reload recovery. Cancel saves exact fields as Draft and closes only after success, without a discard prompt. An exactly empty new form closes without a write; errors/conflicts retain fields. Other navigation/close paths keep their discard guards. Accepted standalone departure/re-entry resets to today in New York and All accounts with the editor and History selections/pages reset; a veto preserves all state. Inline Calendar scope never resets to today. Previously Completed reviews stay compact/read-only until **Reopen review** commits a draft revision and opens the form; stored completion history remains intact. All write actions share submission/concurrency guards; over-limit content stays visible with writes blocked. There is no autosave. Calendar uses Draft or a check mark with an accessible Completed label, never altering financial data.

M14.6 adds **Review History** below the selected entry/editor. All accounts aggregates all account scopes plus null-scoped entries; an individual Account filters exactly. Entry pages contain 10 rows, ordered by New York date descending then ID, with count/filter/paging in SQL. Open review expands beneath its own row without changing the History filter, page, count, order or editor scope. Open in editor explicitly selects the row's original date/Account through the unsaved-change guard. Creation, the selected-day card and Calendar indicators keep exact-scope semantics. Revision pages contain up to 20 rows; View revision reads one immutable snapshot with New York audit time and explicit UTC-4/UTC-5. Viewing never saves/restores or replaces local drafts. Cancellation/generation checks reject stale responses, and Close view/Close review stay distinct. Add/Continue use mint/teal accents; Open review, Open in editor and View revision use distinct amber/slate/sky styles. The opened row also reads exact-scope current content for compact previews. Confirmed red Delete revision removes an older snapshot only; the current revision is protected, root content/token stay unchanged, and remaining numbers may have gaps. See [Daily Journal](daily-journal.md#review-history-m146).

Date/Account changes and explicit reload require confirmation before discarding dirty text or answers. Failed or cancelled operations retain every local value. A conflict, duplicate creation or missing entry preserves local content and blocks another write until a successful explicit reload; no automatic overwrite or merge occurs. Asynchronous reads capture scope and reject obsolete results, and write operations are single-flight. The ViewModel uses Application contracts and the Desktop dialog service without accessing EF Core or Trade data.

The view uses shared semantic Light/Dark brushes, form controls and calendar styling. Its date picker accepts culture-aware input and blocks Save while input is invalid or differs from the committed selected date. Labels, automation names, status/error live regions and keyboard access describe the scope and operation. Tab moves out of the multiline field; Ctrl+S invokes Save. Wrapping scope/action controls and vertical scrolling keep the page reachable at narrower sizes. These implementation details do not establish interactive visual or accessibility acceptance.

Calendar Day Performance offers **Add Journal**, **Continue Journal** or **Open Journal**, based on a bounded exact-scope status read. It opens an inline Journal between chart and Trades without closing the modal or changing navigation. A separate `JournalViewModel` reuses the existing revisioned commands and protects the standalone page's retained draft; it does not load duplicate Trade context or Review History. Save collapses the form, while failures preserve all fields. Cancel saves Draft before closing its form; Close Journal retains its unsaved-change guard. Both leave Day Performance open; modal closing protects both Journal and Trade edits. Calendar month, date and filters stay unchanged. Compact Draft/Completed markers use the current Account, not currency, and committed Journal changes refresh only status. Calendar grid cells never display Journal text or answers. See [Daily Journal](daily-journal.md) for persistence and concurrency contracts.

M14.3 adds `JournalTradeContextViewModel` and a read-only panel below the editor. The existing Calendar day reader supplies date/Account-filtered closed Trades and separate-currency metrics; existing Calendar presentation supplies time, peak Size, Effective Net and historical classifications. Its own cancellable, generation-guarded read state refreshes after committed Trade/import changes without reloading or discarding journal text. Refresh Trades works independently of Save/Reload latest. Empty/error context remains distinct from the editable Journal. Rows are keyboard-focusable with complete accessible descriptions, shared Light/Dark outcome styling, wrapping/tooltips and narrow-table horizontal scrolling; vertical wheel input reaches the page. The panel has no View/Edit action.

## Dashboard Status

The Dashboard is presentation-only. It contains empty visual regions for:

- Net P&L
- Win Rate
- Profit Factor
- Avg R
- Equity Curve
- Daily P&L
- Trading Setups
- Recent Trades

The four metric values display `—` rather than fake zeroes or sample financial data. `DashboardViewModel` is intentionally empty, and the Dashboard performs no analytics or database queries. Data loading and real calculations are deferred.

Dashboard metrics describe financial and statistical results; they must not infer process quality from profit or loss. Good process can lose, and bad process can profit. Future process-quality analysis must be modeled explicitly.

## Tradovate Import

Import has a read-only review phase followed by explicit transactional confirmation. It uses one vertically scrolling page with source-file selection, explicit Trading Account selection, analysis summary, Instrument resolution, Trade candidates, staged diagnostics, and confirmation/result feedback. Selecting a CSV immediately runs parsing, reconstruction, and Instrument resolution; selecting an Account is not required until `Build Preview`. Account options include type, currency, and available provider/external identity, allowing duplicate names to remain distinguishable. Inactive Accounts remain selectable for historical data and are labeled as inactive.

The picker returns only the filename and stream. The ViewModel closes the stream after parsing and does not retain raw CSV content or a full path. Preview times are labeled and rendered in `America/New_York`, while the summary makes the `Europe/Sofia -> UTC -> America/New_York` policy explicit. Unknown Instrument metadata, invalid or ambiguous source time, missing Accounts, and every upstream diagnostic remain visible without silently inventing values.

Instrument cards show display name, asset class, exchange, currency, Tick Size, and Tick Value. Existing values come from the PTJ Instrument snapshot preserved during resolution; proposals use the verified creation proposal and explicitly state that creation waits for confirmation. Unresolved mappings/metadata block confirmation; the page does not offer an arbitrary mapping editor or silently choose among ambiguous Instruments. `Build Preview` reruns resolution so catalog corrections can be reviewed. Candidate weighted average prices display exactly two culture-aware decimal places without changing preview data. Source-reported P&L is evidence only. Commission/fee and completeness warnings remain non-blocking; imported costs and Net P&L stay unknown. Account changes invalidate the generated preview but preserve file analysis. Navigating away and back clears the file workflow while preserving loaded Account options.

`Import Trades` requires a current valid preview and opens the shared confirmation dialog with Account, file, counts, and warnings. Cancel performs no import and retains the preview. A completed `Imported` or `No changes` outcome clears the active preview and intermediate analysis/resolution/candidate/diagnostic sections, retains outcome counts, and changes `3. Confirm import` to `Confirm import`. The source section remains ready for another file, and the completed preview cannot be submitted again. Imported Trades/Instruments invalidate shell caches for subsequent authoritative reads; duplicate-only replay does not raise a write event. Duplicate counts are available after confirmation, not precomputed in the read-only preview.

Blocked results retain the analysis and relevant recovery information but disable stale confirmation. `REFERENCE_DATA_CHANGED` requires rebuilding; a missing Account refreshes options and requires reselection. Unsafe duplicate overlaps remain blocked. Operation cancellation and unexpected failure restore usable state, and command/submission guards prevent concurrent acceptance. See [Tradovate CSV Import](tradovate-csv-import.md) for source constraints, transaction semantics, and limitations, and [M10 acceptance](m10-acceptance.md) for verification status.

## Accounts Feature

### Current Balance

The table places Current Balance directly after Starting Balance, then Payout and Status. Data headings and values, including money, align left. Status and Current Balance are vertically centered in each row. For estimated balances the amount and wrapped coverage are centered as a group. The Actions header is centered in the shared column over the equal-height View and overflow controls at the right content edge. The data columns share the remaining space. [Optional Account payouts](account-payouts.md) retain withdrawal history and support confirmed erroneous-entry removal. For each exact Account, across all recorded history, its formula is:

`Starting Balance + sum(fully closed Trade Gross in Account currency) - sum(each recorded commission and fee component on those Trades) - sum(recorded Account payouts)`

Gross comes from the existing Domain-derived projection. A fully closed lifecycle contributes its allocated entry and exit costs, including existing import/reversal allocations; the view does not prorate, multiply or allocate them again. Open Trades, including partially exited positions, contribute neither Gross nor costs until fully closed. Other-currency closed Trades are excluded with a visible count, never converted or combined. No date filter or timezone rebasing is introduced.

When any included execution commission or fee is unknown, the numeric result is prefixed **Estimated** in every color. Visible supporting text reports affected Trades and missing commission/fee entry counts (not monetary amounts). The focusable value's accessible name and tooltip explain coverage and exclusions. Known components are deducted even when another component is missing. This is deliberately not Calendar's Effective Net fallback, which uses Gross when strict Net is unavailable; neither strict Net nor Calendar economics changes. With all costs known there is no Estimated prefix. Above/below/equal to Starting Balance uses the theme's green/red/neutral text respectively.

No Trades means Starting Balance minus recorded payouts. A missing Starting Balance is not silently assumed zero. Missing required Gross/projection/execution facts and arithmetic overflow report an explicit Unavailable reason rather than a partial numeric total. A page-level note identifies this as a Trade-based calculation, not a broker balance, excluding unrecorded deposits, withdrawals, payouts and other broker adjustments.

Trade create/edit/close/delete, committed Tradovate/Topstep imports, and Delete All Trades invalidate the read; visible Accounts refresh immediately and inactive Accounts refresh on return. An invalidation during a pending read discards that snapshot and rereads. Account currency/Starting Balance edits use the existing authoritative reload. Read failures expose Refresh without replacing missing data with zero. Only Accounts requests the balance-enriched batch; Account selectors remain lightweight.

The table shares a finite viewport/minimum width for headers and rows so wrapping coverage cannot resize only one row's columns. At narrow widths the table scrolls horizontally, with normal vertical wheel gestures forwarded to the page; keyboard focus can bring the Current Balance or row actions into view. Automated Light/Dark checks cover alignment, value colors/Estimated text, accessible names, and scroll reachability at 1280 DIP/96 DPI and 480 DIP/240 DPI. Physical DPI, screen-reader output and live keyboard/mouse interaction remain separate manual checks.

### Account Management

Accounts performs a lazy initial load on first navigation and provides an explicit Refresh command. Its inline Add Account form captures name, account type, provider, external account ID, currency, and optional Starting Balance. Account Type defaults to Personal as a presentation convenience, and creation is coordinated by `CreateTradingAccountUseCase`.

Each persisted row displays active or inactive status and offers View, Edit, and a compact overflow menu. The detail panel shows the complete persisted account metadata and audit timestamps. Edit reuses the shared form language for Name, Account Type, Provider, External Account ID, Currency, and optional Starting Balance; it cannot change identity, creation time, or historical Trades. Starting Balance remains reference data; Current Balance is calculated for the table, never an editable or stored field.

The overflow menu shows the applicable Activate or Deactivate action, then **Delete All Trades**, immediately followed by **Delete**. Both destructive actions use danger coloring; bulk Trade deletion has a distinct Trade icon and emphasized label, while Account deletion retains its trash icon. Account Delete remains independently guarded: unused accounts are hard deleted; references from Trades or Journals prevent deletion rather than cascading into those records.

Delete All Trades prepares a read-only confirmation for the exact Account, showing its name and Trade count. Zero Trades reports that nothing changed. The safe-default Cancel button writes nothing. Confirmation explains permanent deletion of Trade-owned executions, classifications/mistake assignments and screenshots, removal of import provenance (the same source can subsequently be re-imported), and preservation of the Account, Journals, catalog definitions and saved AI snapshots. A changed Account or Trade graph stops deletion with a refresh-and-confirm-again message; the operation disables overlapping Account actions, including while the confirmation is open.

After commit, Account data reloads, cached Trades are invalidated, and the existing committed-Trade notifications refresh active Dashboard, Calendar, Journal Trade context and Daily Review current evidence; inactive pages refresh on activation. Historical snapshots retain their original evidence and unavailable-source handling for deleted Trade IDs. File cleanup is post-commit and may leave orphan files on failure; the completion dialog reports the failed cleanup count instead of claiming those files were removed. Successful writes refresh the authoritative list, while local detail/list state prevents a completed Account update or delete from appearing stale if that refresh fails.

Automated bulk-deletion layout checks cover the compiled row menu and shared confirmation in Light/Dark at 960 DIP/96 DPI and 480 DIP/240 DPI: exact Account binding, adjacent menu actions, reachable nonoverlapping buttons, logical keyboard focus on Cancel and danger styling. Automated renders are not live mouse/keyboard, screen-reader or physical-monitor DPI acceptance.

## Instruments Feature

Instruments performs a lazy initial load on first navigation and provides an explicit Refresh command. Its inline Add Instrument form captures canonical symbol, display name, asset class, exchange, currency, Tick Size, and Tick Value. Asset Class defaults to Futures as a presentation convenience, and creation is coordinated by `CreateInstrumentUseCase`. Each row exposes View and a three-dot menu whose first action is Edit. Edit keeps the existing command and row ID; merely opening the menu does not change selection. The detail panel's Edit button remains available. View presents authoritative detail and audit timestamps; Edit reuses the shared form language and preserves active state.

The eight data columns, including numeric values and status, align left beneath matching headers. The Actions heading is centered within the 144-DIP column. Each row places View and the overflow trigger at that column’s right edge, with a consistent 16-DIP card inset. Currency is displayed beside Tick Value, for example `5.00 USD`, rather than in a separate column. Values display at least two and up to eight fractional digits. Currency remains editable in Add/Edit and visible in details; new/reset Add forms default to USD, while Edit loads the saved currency, including non-USD values. This presentation default does not change domain validation, persistence, Trade pricing snapshots or imports and requires no migration. Header and row grids share widths and inset; the action column is 144 DIP. A 1120-DIP minimum table width protects readable columns, with one horizontal scroll region around headers and rows at narrow widths. See [Instruments UI verification](instruments-ui.md).

Tick Size and Tick Value accept current-culture decimal formatting with an invariant `.` fallback. Point Value is read-only and derived from those inputs, including a deterministic edit preview; it is not independently editable. Only the applicable Activate or Deactivate action is shown. Unused Instruments may be deleted after destructive confirmation, while referenced deletes show safe guidance to Deactivate instead. Referenced Instruments may update metadata and tick economics without changing historical Trade snapshots, but Asset Class changes are blocked because that field controls quantity semantics. Contract-specific futures symbols, expiration, contract month, and rollover are not supported by this feature.

## Trades Feature

Trades independently loads purpose-specific reference data and the first server-paged Trade list on first navigation, caching each successful result. Refresh requests both again while keeping their success and failure outcomes independent, so a failure in one read does not discard fresh data from the other. Normal Desktop entry lists active Accounts and Instruments only. Neither selector nor Direction is chosen automatically, and selector `PointValue` is presentation metadata rather than authoritative persisted economics.

Add Trade opens an inline form organized into Reference, Trade, Entry, and conditional Exit sections. It captures:

- an explicit Trading Account and Instrument;
- an optional active Trading Setup;
- Long or Short direction and decimal Quantity;
- an opening execution timestamp, price, commission, and fees; and
- optionally, one full closing execution with its own timestamp, price, commission, and fees.

Execution timestamps are entered explicitly as `America/New_York` wall-clock time and accept only `yyyy-MM-dd HH:mm:ss` or `yyyy-MM-dd HH:mm`. A trailing `Z`, an explicit offset, and culture-specific dates are rejected. Desktop converts each value through the shared trading-time policy before constructing the Application command; nonexistent spring-forward times and ambiguous fall-back times are rejected with specific validation. When Edit displays an already persisted fall-back-overlap time and that generated text remains unchanged, it retains the execution's known UTC instant instead of resolving the ambiguous wall clock again. The resulting command and Domain market facts remain zero-offset UTC and never depend on the Windows local timezone.

Manual decimal values parse with `CurrentCulture` first and `InvariantCulture` with `.` as a fallback. Leading/trailing whitespace, a sign, and a decimal point are supported; thousands separators, exponents, and currency symbols are rejected. Quantity must be greater than zero. Futures require whole contract quantities, while other asset classes allow positive decimals. Prices may be zero or negative when syntactically valid. Blank Commission or Fees becomes zero; otherwise each cost must be non-negative.

`TradesViewModel` validates raw presentation values in deterministic form order and builds `CreateManualTradeCommand`. `CreateManualTradeUseCase` then reloads the authoritative Account, Instrument, and optional Trading Setup, requires a selected Setup to exist and be active, constructs a `TradePricingSnapshot` from authoritative Instrument data, creates the Trade through Domain APIs, and persists it through `ITradeStore`. Manual creation does not assign Trading Mistakes. Desktop never accesses an Infrastructure store or `JournalDbContext` directly.

The M6 form supports one opening execution plus an optional full closing execution. This is a deliberately simple capture workflow; the Domain remains capable of scale-in and partial scale-out.

After successful persistence, the draft resets, the form closes, and "Trade saved successfully." is shown. Desktop resets browsing to page 1 ordered by canonical `OpenedAtUtc` descending, performs a best-effort authoritative page reload, and never fabricates a local row. If that post-commit reload fails, the successful write and success feedback remain intact, the existing rows stay visible, and `TradeListErrorMessage` directs the user to Refresh. The reload is not treated as part of the Save failure outcome and does not inherit cancellation from the completed Save command.

Trade operation feedback remains separated:

- `ErrorMessage` reports reference-selection/read problems;
- `ValidationErrorMessage` reports invalid manual input;
- `SaveErrorMessage` reports a validated Trade that could not be saved; and
- `SuccessMessage` reports completed persistence.

Validation failure makes no persistence attempt and retains the draft. Technical persistence failure also retains it. A stale Account or Instrument produces safe stale-reference feedback without discarding input. Cancellation propagates, retains the draft, and is not transformed into failure or success feedback. While saving, Save, Cancel, Refresh, and opening another form cannot start competing operations; this is explicit `TradesViewModel` state rather than a generic operation coordinator.

### Trade Browsing

The Trade surface uses fixed 20-row pages over the complete persisted dataset. SQLite performs the count, selected ordering, `Skip`, and `Take`; Desktop retains only the current page. The initial order is canonical `OpenedAtUtc` descending, while displayed Trade times are converted to New York. Previous and Next are shown only when more than one page exists, are disabled at their boundaries and during a page load, and display the current page plus total Trade count.

Opened (New York), Trade, Account, Average Prices, and Net P&L are clickable sort headers; Size and Actions are not sortable. Only the active header shows an up/down arrow. New columns default to ascending except the canonical `OpenedAtUtc` sort and Net P&L, which default to descending; clicking the active column toggles direction and every sort returns to page 1. Average Prices sorts by exact average entry price and Net P&L by exact numeric outcome with null values always last. Every order ends with Trade ID ascending for stable page boundaries. Size is peak simultaneous absolute position quantity derived from that Trade's executions, including reversal allocations; it is distinct from cumulative entries and remaining Open Qty. Whole contracts omit redundant decimals, while fractional quantities retain precision.

Sortable headers use a local border-free button template rather than changing the global button style. The active column keeps a theme-aware elevated background in either direction, inactive columns remain neutral, hover feedback is temporary, and keyboard focus remains available. The existing header/card Grid alignment is unchanged.

Each row remains a distinct rounded card. Row tint follows known Net P&L, falling back to known Gross when Net is unavailable; zero/null remains neutral. Gross and Net amounts independently use their own positive/negative semantic colors and currency. Unknown Net displays `—` with commission/fees guidance, while known zero remains numeric. Green Gross styling does not imply positive Net after unknown costs. Each row offers View and a compact More menu containing Edit and destructive Delete. Account name and Instrument symbol are current labels; lifecycle and economics remain authoritative. Average prices display exactly two culture-aware decimal places without rounding stored values.

Header and row grids use matching columns. Opened reserves 126 DIP for the complete heading plus sort indicator; Account reserves 94 DIP and wraps within two 18-DIP lines, with ellipsis for excess text and a full-name tooltip; Size uses 56 DIP and Actions 122 DIP. Trade and Average Prices flex above their minimums. The table keeps an 884-DIP minimum inside its own horizontal scroller, preserving access to all fields at narrower viewports. Date/time, prices, P&L, and status retain their existing formatting; the unknown-cost explanation wraps.

Refresh preserves page and sort, correcting to the highest valid page if external changes made the requested page invalid. Edit and Close preserve the current browse state and accept that a changed row may move to another page. Delete reloads the current page and explicitly retries the prior/highest page when the last row disappears. Trading Setup, Mistake, and screenshot-only changes do not trigger an unnecessary list reload. Navigating away clears transient detail, form, and preview state while retaining the loaded page, count, and sort.

### Trade Detail

View loads the selected Trade through `ITradeDetailReader` and opens the authoritative detail surface. Its facts remain read-only; Edit and destructive Delete are explicit actions rather than inline setters. `TradesViewModel` exposes `SelectedTradeDetail`, `IsTradeDetailVisible`, `IsTradeDetailLoading`, `IsTradeDetailNotFound`, and `TradeDetailErrorMessage` for the selected projection and its loading, missing, and technical-error outcomes. Close clears detail state without clearing the loaded page. Returning to Trades also closes prior detail and related edit/screenshot/mistake state while preserving page, sort, rows, total count, and reference data.

The detail presents current Account and Instrument identity labels; direction and status; current optional Trading Setup; opened and optional closed timestamps in New York; open quantity; total costs; average entry and optional average exit prices; gross and net P&L; and the historical pricing point value and currency. Gross and Net P&L use the same positive/negative/zero/null semantic foreground rules, with Net P&L given slightly stronger typographic emphasis. An open partially exited Trade may have a non-null average exit price while gross and net P&L remain null under Domain semantics.

The Setup section displays `—` when unclassified, lists every saved Setup regardless of its legacy activity bit, and supports assign/change/clear through the Application use case. Successful mutations reload authoritative detail; safe section-local feedback distinguishes validation, persistence, and reload outcomes.

Trading Mistakes are displayed as separate assigned observations with optional Notes. The picker excludes already assigned items and permits only active catalog definitions; inactive historical assignments remain visible and removable. Add and Remove use independent Application workflows, reload authoritative assignments and options, and never infer mistake severity or trade quality from P&L.

Open Trades expose a close workflow that accepts a New York exit time, converts it to canonical UTC, and appends the full opposite-side execution for authoritative remaining quantity. Trade Detail also hosts screenshot add/list/preview/delete workflows. These operations retain their own loading, validation, success, error, and post-write reload states so unrelated sections do not overwrite one another.

Executions are shown individually in ascending sequence order as the complete lifecycle: sequence, execution timestamp in New York, side, quantity, price, commission, fees, total costs, and optional broker symbol, external execution ID, and external order ID provenance. Unknown commission, fees, or total costs render as an em dash rather than zero. Underlying detail DTO values remain UTC. The UI does not collapse scale-in or partial-exit history into an entry/exit pair.

### Trade Edit and Delete

Edit reuses the Manual Trade form language and prepopulates authoritative Account, Instrument, Direction, optional Setup, quantity, timestamps, prices, commission, and fees from `TradeDetail`, including execution identities rather than formatted display strings. Persisted UTC execution instants are formatted as New York input and convert back to the same UTC instants when unchanged; imported Sofia source timestamps are not shown in the manual edit fields. A Trade containing any unknown execution commission or fee is refused rather than converting that unknown value to zero. Account/Instrument selectors retain their existing active-alternative/historical-reference rules. Every saved Setup is selectable, including legacy inactive definitions. Switching Long/Short is translated into corrected opening/closing execution sides. The current UI deliberately edits the one-entry/optional-full-exit manual shape and refuses to flatten a richer multi-execution lifecycle into that form.

Saving calls `UpdateTradeUseCase`, which corrects immutable executions and lets the Domain recalculate status, exposure, averages, costs, and P&L. The same Instrument retains its historical pricing snapshot, while an Instrument change rebuilds it and revalidates quantity semantics. Existing execution IDs and hidden broker/import provenance are preserved when their logical execution remains. Setup may be kept, changed to an active Setup, or cleared. Trade Mistake assignments and screenshot metadata/files remain unchanged. Cancel performs no write and returns to the existing detail; success reloads authoritative detail and the current Trade page without clearing screenshot or mistake state.

Delete uses the shared Danger confirmation and identifies the Trade by Instrument and opened New York timestamp. A confirmed hard delete permanently removes the Trade plus its execution rows, Trade Mistake associations, and screenshot metadata, then attempts physical screenshot cleanup. Success clears stale detail, screenshot, mistake, and selection state and refreshes the current Trade page, correcting an invalid last page when necessary. A post-commit file cleanup failure is reported as a warning rather than presented as a failed database delete; cancellation at the confirmation performs no work.

## Trading Setup and Trading Mistake Catalogs

Analysis → Setups opens the Trading Setups catalog, and Analysis → Mistakes opens the Trading Mistakes catalog. Both pages retain lazy list loading, explicit Refresh and inline Name/optional Description creation. Neither catalog has a current activity lifecycle; all legacy records remain available.

Setup and Mistake rows provide View and a menu with Edit and Delete. Neither menu has a lifecycle action. Both detail pages show description and audit timestamps; neither detail page shows status. Edit allows normalized Name/Description changes even when referenced because historical records retain stable catalog Ids. Unused catalog entries may be hard deleted after safe-default destructive confirmation; referenced deletion is blocked; the information explains protection of historical links. A Mistake reference is determined through the separate `TradeMistake` association, which is never removed or rewritten by catalog edits. Historical review data is preserved, and all saved Setups remain eligible for new assignment. Every Mistake remains eligible regardless of its legacy status bit.

Create actions require a non-blank Name and are blocked while saving. Opening and cancelling a form reset its draft according to the established catalog behavior. Duplicate names and other validation failures remain near the form; successful writes close/reset the form and trigger a best-effort authoritative list reload without reclassifying a completed write as failure.

## Feature Operation and Error State

Accounts, Instruments, Trades, Trading Setups, and Trading Mistakes explicitly prevent overlapping major operations appropriate to each feature. This coordination remains per-feature ViewModel state rather than a generic operation coordinator.

Accounts, Instruments, Trading Setups, and Trading Mistakes keep separate feedback for:

- list/read errors;
- create and field-validation errors;
- edit errors;
- activate/deactivate errors for Accounts and Instruments; and
- row-action errors such as missing details or failed deletion.

After a successful catalog create, update, lifecycle, or delete write, the corresponding ViewModel reloads its authoritative list projection. If that reload fails, the successful mutation is not reported as a write failure; the existing list is retained or corrected locally where required, and a list-level refresh warning directs the user to retry Refresh.

Trades uses the separate read, validation, save, and success states documented in the Trades Feature section.

## Feature Page Scrolling

Accounts, Instruments, Trading Setups, and Trading Mistakes each use one page-level vertical `ScrollViewer`, containing the toolbar, inline creation form, feedback, and rows. This keeps the whole workflow reachable at reduced height without a nested vertical list scrollbar. Horizontal scrolling is disabled at page level; Instruments has an inner horizontal-only table scroller that moves headers and rows together. Tab order follows the visible form/action sequence.

This is appropriate for the current reference-data lists, but it is not a universal requirement for future large or virtualized datasets.

Trades likewise uses one page-level vertical `ScrollViewer`, with horizontal scrolling disabled at the page level. The paged list has its own horizontal `ScrollViewer` around both headers and rows. At narrow widths, scroll the page down to the table's horizontal scrollbar to reach columns beyond the viewport. The toolbar, manual form, conditional Exit section, Trade Detail, execution lifecycle, action controls, and feedback surfaces remain in the page's vertical region.

## Design System

Shared Desktop resources live under `Resources/`. `Typography.xaml`, `Spacing.xaml`, and `Controls.xaml` define one shared text hierarchy, layout scale, control templates, navigation states, and ScrollBar behavior. `Themes/DarkTheme.xaml` and `Themes/LightTheme.xaml` contain concrete values for the same project-prefixed semantic color and brush keys.

Theme-sensitive brush consumers use `DynamicResource`, so the current visual tree updates when `ThemeService` replaces the single active theme dictionary. Immutable styles, fonts, spacing, corner radii, and converters remain `StaticResource`. Views should use those resources instead of scattering hard-coded theme colors or duplicating styles.

Dark retains the established hierarchy and palette. Light uses distinct background, surface, raised-surface, border, text, accent, success, warning, and danger values chosen for readable hierarchy rather than mechanical inversion. Existing warning semantics remain canonical for safe user-facing operation errors; `PtjDangerBrush` remains available for destructive/danger meaning.

### Shared Entity Action and Dialog Language

Entity list and detail workflows share a presentation vocabulary without sharing business CRUD logic. View is the primary row interaction. Instruments places Edit inside its row menu; other entity pages retain their existing Edit placement. Entity-specific ViewModels remain responsible for deciding which commands exist and whether they are enabled. The reusable ContextMenu behavior toggles from its button and remembers a same-trigger outside-down dismissal so the release does not reopen the menu. Stock menu navigation handles arrows and Escape; accessible names, command parameters and disabled-command behavior are retained. Notebook note/tag menus keep their separate ownership-aware implementations and existing native toggle coverage.

Standard shared button templates use `PtjButtonHoverTintBrush` and `PtjButtonHoverBorderBrush` from the active theme. A 16% tint behind content preserves primary/destructive text colors while making hover visible through surface and outline changes. Disabled, pressed and keyboard-focus states remain distinct. Dedicated Notebook/Journal action templates retain their semantic hover palettes. Both themes have automated contrast checks; [verification details and manual limits](instruments-ui.md) are recorded separately.

Activate and Deactivate are reversible lifecycle actions and use neutral secondary styling. Delete is separate, uses the existing Danger semantic, and is communicated by its trash icon and text label as well as color. The shared read-only detail language provides label/value text styles and a compact Active/Inactive status badge surface; it is a visual foundation, not a property-grid or metadata-driven editor.

`IDialogService` is the Desktop-only modal boundary. `ConfirmationDialogRequest` supplies entity-specific title, message, confirm/cancel labels, and destructive intent; `InformationDialogRequest` supplies a title, message, and close label for outcomes such as a delete blocked by historical references. Destructive confirmation uses the Danger button style while Cancel owns the safe default focus, Escape cancels, closing the window cancels, and the destructive button is never the implicit Enter action. The existing screenshot deletion confirmation adapts to this service, so ViewModels remain testable without constructing a WPF window or calling `MessageBox`.

Account, Instrument, Trading Setup, and Trading Mistake hard-delete enforce entity-specific integrity rules outside Desktop presentation: referenced records are retained and can be deactivated, while unused records may be deleted. Trade hard-delete uses the same explicit confirmation language but intentionally removes its owned/dependent records and performs post-commit screenshot file cleanup; no generic CRUD mechanism is used.

### Shared Form Language

The Manual Trade, Account, Instrument, Trading Setup, and Trading Mistake creation workflows use a shared compact form language from `Controls.xaml`. Form sections reuse the standard card surface, corner radius, border, and internal spacing; section titles, field labels, optional markers, helper text, and status text use consistent typography. Required fields use normal labels and existing validation, while optional fields carry an explicit muted `(Optional)` marker.

TextBox and ComboBox styles provide consistent sizing, an 8-pixel corner radius, restrained zero-depth border shadow, hover contrast, and an accent keyboard-focus border and glow. Existing validation branches identify the specific failed creation field after validation is attempted; that control uses a semantic Danger border and subtle glow until its value becomes valid, while the inline message remains the non-color cue. Cross-field, authoritative, and operation failures remain next to the action area. Error and success messages use the shared Danger and Success semantics with text.

Each workflow retains one primary create/save action and styles an existing Cancel action as secondary. Busy text and command gating remain owned by the existing ViewModels. Manual Trade is grouped by Trade Details, Position, Entry Execution, and optional Exit Execution; the lighter catalog forms keep their smaller layouts while sharing the same label, helper, validation, and action hierarchy.

`PtjStaticResourceTests` checks both static and dynamic project-owned references. Theme resource tests additionally require identical Dark/Light key sets and require every dynamic theme key to exist in both dictionaries, preventing late runtime lookup failures during switching.

The Settings page exposes only Appearance with System, Dark, and Light choices. System follows the current Windows application appearance and supported changes while PTJ is running. The selected preferred mode is persisted to the centralized local `settings.json`; its resolved effective Dark/Light value is not substituted. A save failure leaves the selected visual theme active and presents a safe message. Startup restores and resolves the preference before showing `MainWindow`, while missing, malformed, or unknown settings safely fall back to System.

The compact upper-right header toggle reflects the effective Dark/Light appearance and applies the explicit opposite theme immediately. Clicking it while System is preferred therefore creates an explicit override; Settings is the place to return to System. The rounded sun/moon pill adapts the supplied visual reference to PTJ's existing semantic resources and control hierarchy without external assets.

## Accessibility and Window Behavior

Navigation uses native WPF Buttons, so destinations and collapsible group headers participate in natural Tab order and support Enter and Space activation. Destination labels and group titles provide explicit accessible automation names; decorative vector icons do not replace those text labels.

Keyboard focus and active selection are independent visual states: focus has a visible outline, while the active destination uses an elevated background, accent indicator, primary foreground, and semibold label. Sidebar and page content remain vertically reachable through mouse, scrollbar, and keyboard scrolling at the minimum supported window size.

## Dependency Rules

- Desktop may depend on Application abstractions and use cases.
- Desktop references Infrastructure because it is the composition root that wires implementations.
- Feature ViewModels must not query `JournalDbContext` or EF Core directly.
- `AccountsViewModel` depends on account-specific list/detail reads and create, update, delete, and active-lifecycle use cases plus the Desktop dialog boundary.
- `InstrumentsViewModel` depends on instrument-specific list/detail reads and create, update, delete, and active-lifecycle use cases plus the Desktop dialog boundary.
- `TradingSetupsViewModel` and `TradingMistakesViewModel` depend on purpose-specific Application catalog readers and create/detail/update/delete use cases. Neither Setup nor Mistake has a lifecycle use case.
- `TradesViewModel` depends on purpose-specific Application readers and use cases for Trade capture/browsing/correction/closure/deletion, Setup classification, Trading Mistake associations, and screenshots, plus the Desktop dialog boundary for destructive confirmation.
- `JournalViewModel` depends on `IDailyJournalRepository`, `ITradingAccountReader`, the Desktop dialog boundary and an optional `TimeProvider`; it edits one date/Account scope and does not read or alter Trades.
- `ImportViewModel` orchestrates the Application import contracts, read-only preview builder, and `ImportTradovateTradesUseCase` after dialog approval; it neither resolves a database context nor calls an Infrastructure write store directly.
- `SettingsViewModel` depends only on Desktop theme and settings abstractions; it contains no trading or persistence-database behavior.
- Feature data must be exposed through meaningful Application boundaries rather than concrete Infrastructure stores.
- Trading and domain rules must remain outside Desktop.
- Presentation dependencies use constructor injection; ViewModels must not use a service locator.
- Application workflows, Infrastructure implementations, feature ViewModels, `MainWindowViewModel`, and `MainWindow` are wired in the Desktop composition root.

The startup invariant remains:

```text
LocalApplicationPaths
  -> create directories
  -> configure Serilog
  -> build Generic Host
  -> Host.StartAsync
  -> load settings and apply theme
  -> JournalDatabaseInitializer.InitializeAsync
  -> resolve MainWindow
  -> show MainWindow
```

Database migration must complete before `MainWindow` is resolved and displayed.

## Adding a Real Feature Page

When a placeholder destination becomes a real feature:

1. Create a feature ViewModel only when real presentation or use-case state exists, and retain it when that state should survive shell navigation.
2. Create its WPF `UserControl`.
3. Expose required workflows through meaningful Application use cases or boundaries.
4. Register the required ViewModel dependencies through DI.
5. Add an implicit `DataTemplate` from the ViewModel type to the View.
6. Update `MainWindowViewModel` content selection only as needed.
7. Remove generic placeholder behavior for that destination.
8. Keep EF Core and `JournalDbContext` out of the ViewModel.
9. Expose explicit operation and error state appropriate to the feature.
10. Keep `NavigationDestination` as presentation-only state.

Do not introduce a navigation service unless a real cross-feature navigation requirement appears.

## Desktop ViewModel Testing

`PersonalTradingJournal.Desktop.Tests` targets `net10.0-windows` and covers presentation behavior at the ViewModel level. It uses real Application use cases with hand-written test readers and stores to exercise reference/list loading, catalog create/view/edit/lifecycle/delete behavior, Trade capture/browsing/paging/sorting/correction/closure/deletion, Setup classification, Trading Mistake assignment/removal, screenshots, authoritative reloads, retained navigation instances with clean re-entry state, safe feedback, cancellation, operation gating, and state isolation. Focused tests also cover Windows theme detection, preferred/effective theme behavior, header and Settings synchronization, local settings behavior, project-owned static/dynamic resource resolution, and Dark/Light key parity.

ViewModel tests do not instantiate the visual tree. Separate compiled WPF tests cover resources, layout, routed interactions and native modal lifetime in supervised isolated processes. Neither category replaces live pointer, keyboard, screen-reader or display-scaling acceptance. M14.5's Calendar Journal launch/marker checks, passing local full-suite follow-up and remaining CI/live acceptance limits are recorded in [Daily Journal verification](daily-journal.md#m145-automated-verification-and-manual-follow-up).

## Notebook vs Journal

Notebook is a top-level destination intended for free-form market notes and knowledge, such as:

- market observations;
- important levels;
- recurring ideas;
- market concepts;
- session observations; and
- contextual market notes.

Journal is distinct: it provides text, read-only Trade context and three Daily Review questions with explicit completion/reopening for one New York date and Account scope. Notebook functionality is not implemented yet; only its place in the shell's navigation and information architecture exists. No Notebook domain or persistence design has been chosen.

## Deferred Decisions

The following are intentionally not implemented:

- the real Notebook feature;
- feature pages for placeholder destinations;
- navigation history or back/forward behavior;
- sidebar collapse;
- a chart library;
- Dashboard analytics and data loading;
- Setup/Mistake performance analytics or trade-quality scoring;
- a general keyboard shortcut system beyond existing feature shortcuts such as Journal's Ctrl+S;
- Journal autosave and restoration of historical revisions.

## Next Milestone

The Journal editor, Trade context, Daily Review completion, Calendar launch and paged Review History are implemented with explicit revisioned writes and read-only history browsing. Implementation and historical test results do not establish Journal interactive acceptance. Earlier milestone acceptance gates, including [M10 acceptance](m10-acceptance.md), remain governed by their own records.

## Files changed for Rules, Instruments and Mistakes refinement

- `README.md`
- `docs/backup-restore.md`
- `docs/desktop-ui.md`
- `docs/instruments-ui.md`
- `docs/trading-rules.md`
- `src/PersonalTradingJournal.Application/Mistakes/AssignTradeMistakeUseCase.cs`
- `src/PersonalTradingJournal.Application/Mistakes/SetTradingMistakeActiveStateCommand.cs` (removed)
- `src/PersonalTradingJournal.Application/Mistakes/TradeMistakeListItem.cs`
- `src/PersonalTradingJournal.Application/Mistakes/TradingMistakeDetails.cs`
- `src/PersonalTradingJournal.Application/Mistakes/TradingMistakeLifecycleUseCase.cs` (removed)
- `src/PersonalTradingJournal.Application/Mistakes/TradingMistakeListItem.cs`
- `src/PersonalTradingJournal.Desktop/App.xaml.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Calendar/CalendarTradePresentation.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Mistakes/TradingMistakesViewModel.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Trades/TradesViewModel.cs`
- `src/PersonalTradingJournal.Desktop/Views/Instruments/InstrumentsView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Mistakes/TradingMistakesView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Trades/TradesView.xaml`
- `src/PersonalTradingJournal.Domain/Mistakes/TradingMistake.cs`
- `src/PersonalTradingJournal.Infrastructure/Mistakes/TradingMistakeReader.cs`
- `tests/PersonalTradingJournal.Application.Tests/Mistakes/TradeMistakeUseCaseTests.cs`
- `tests/PersonalTradingJournal.Application.Tests/Mistakes/TradingMistakeUseCaseTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Calendar/CalendarInlineTradeTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Instruments/InstrumentsViewTests.Layout.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Instruments/InstrumentsViewTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Journals/JournalTradeContextSqliteTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Mistakes/MistakesWorkspaceViewTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Mistakes/TradingMistakesViewModelTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Navigation/MainWindowViewModelTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Resources/EntityActionResourceTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/RulesViewTests.Titles.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Trades/TradeMistakeAssignmentViewModelTests.cs`
- `tests/PersonalTradingJournal.Domain.Tests/Mistakes/TradingMistakeTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Backups/MistakeStatusCompatibilityTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Backups/SetupExampleTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Integration/ProductionPersistenceIntegrationTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Mistakes/TradingMistakeCatalogPersistenceTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Mistakes/TradingMistakeDeletionStoreTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Mistakes/TradingMistakePersistenceMapperTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Mistakes/TradingMistakePersistenceRoundTripTests.cs`
- `docs/domain-model.md`
