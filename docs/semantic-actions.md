# Shared semantic actions

## Appearance and scope

Close (including Close Preview and image/dialog close actions) uses pale red; View uses pale blue; Edit uses light lavender; Remove uses destructive red; Cancel uses muted gray. Light and Dark dictionaries supply separate opaque normal, hover, pressed and text brushes. Disabled controls use a shared neutral pair. Button focus uses an inset outline in the semantic foreground, rather than a theme-wide text color that could disappear against the pale surface.

The five `Ptj{Role}ButtonStyle` styles share a button template. The matching `Ptj{Role}MenuItemStyle` styles share the existing compact menu geometry, icon/gesture slots and keyboard highlighting. Menu items retain WPF's highlight/activation behavior; they are not rendered as full-size buttons. Commands, command parameters, confirmation results, accessible labels, IsCancel/IsDefault behavior and layout dimensions remain owned by the existing controls. Windows title bars and system menus are unchanged.

The inventory covers 107 XAML action controls across Accounts, Instruments, Trades, Setups, Mistakes, Calendar, Dashboard, Breakdown, Import, Journal/history, Notebook, Daily/Period Reviews, Rules, Trading Plans, Settings and maintenance/dialogs. Custom Journal expansion controls additionally use the shared Close/View aliases, and Open in editor uses Edit. This includes icon-only Remove/Close controls, dynamically labelled Edit and View controls, image cards that act as View, and five row-menu Edit actions. The same semantic resources cover image windows created in code, Notebook image reference removal, Keep editing (the cancel choice), and confirmation-dialog labels. There are no current literal Remove menu entries; the compact Remove style is available and tested alongside the other roles. Existing Delete menu entries keep their destructive style. Delete Plan uses the destructive alias rather than inheriting Close.

No persistence, business calculation, navigation, confirmation or import workflow changes are included. Add Screenshot keeps its prior appearance through a dedicated alias so updating View does not recolor an unrelated action.

## Applying styles

Use the appropriate shared style for the action's meaning. Keep fixed sizes, padding and command/visibility behavior local or in an existing geometry style based on the semantic style. Use DynamicResource theme brushes and avoid local Background/Foreground overrides. Menu entries use the MenuItem styles, preserving compact padding and native menu input semantics. When an action is disabled, the neutral treatment takes precedence over hover.

## Verification — 1 December 2026

Source: develop `29f27803fecc92f943a4e90d2829443cc135029d` plus the changes listed below. Synthetic fixtures only; no production journal was opened.

- Release build: passed, **0 warnings, 0 errors**, 24.66 seconds.
- Initial focused run: **61 passed, 0 failed, 0 skipped**, 1m 21s (`TestResults/semantic-actions/verified/`). The expanded run on 1 December passed 63 and failed one remaining Journal History legacy-color assertion in 1m 41s (`final-focused/`). After correcting that assertion and adding full Close state checks, the exact Journal History case passed (**1/1**, 10s; `journal-final/`). The other 63 cases were unchanged.
- New shared-resource coverage checks every role in Light/Dark at 1000 DIP/96 DPI and 360 DIP/240 DPI, including normal, hover, pressed, focused and disabled button states, menu highlighting/focus/disabled states, at least 4.5:1 text contrast, fixed geometry, and named action usage without local color overrides.
- Existing compiled checks cover Accounts/payout confirmation, Instruments, Mistakes, Setups/cards, Trades/details/description/screenshots, Journal/history and dialogs. All four Notebook native overflow parameters and the Setup card mouse/Space/focus-return case passed using synthetic data.
- Initial focused runs exposed outdated template assertions and accidental style inheritance in the implementation pass. These were corrected before the successful focused run; no assertion, deadline, skip or native input guard was removed.
- First complete gate: **5,511 passed, 3 failed, 1 existing Rules quarantine skip**, exit 1, **13m 38.64s**. Retained run: `TestResults/semantic-actions/gate/release-20261129-231613-fc7fe1e59f224b278901a05b0e88fced/`. The failures were `JournalViewTests.CompiledEditorBindingsScopeVetoAndLightDarkNormalHighDpiLayouts`, `JournalHistoryViewTests.CompiledHistoryPagesAndSnapshotsWrapInBothThemesAndRemainReadOnlyAtHighDpi`, and `InlineJournalViewTests.InlineFormAndCompactReviewKeepTradesReachableAcrossThemesAndSizes`. Their former Cancel/Close color/template expectations were updated to the requested semantics; behavior and accessibility assertions remain.
- Final complete gate: **5,514 passed, 0 failed, 1 existing Rules quarantine skip**, exit **0**, **14m 20.86s**. Run: `TestResults/semantic-actions/final-gate/release-20261201-160116-ff603b2317a7499f8f76b36c0b5de024/`; timing: `TestResults/semantic-actions/final-gate-time.json`. Exclusive WPF passed **152/152** in **7m 12.86s**; the parallel stage took **7m 07.40s**. Parallel counts: Domain **589**, Application **1,034**, Infrastructure **1,630**, Desktop **2,109 passed + 1 quarantined skip**. These are top-level totals; isolated child results are not counted twice. The two additional passing top-level tests are the new semantic resource-state and usage checks.
- The local gate finished below the hosted 20-minute Test-step budget. This is local timing evidence only; no matching hosted run was verified.

Compiled renders are under `TestResults/semantic-actions/verified/` (per-suite directories), `account-renders/`, `setup-renders/` and `journal-renders/`. The state palette and representative workspace renders were inspected in both themes at normal and narrow/high-DPI sizes. These are offscreen compiled WPF renders, not native display-scaling acceptance. Accounts' existing narrow multi-column detail values wrap heavily; action buttons remain readable and reachable.

Live manual cross-workspace pointer/focus inspection, physical 250% display scaling and screen-reader speech remain pending. Automated native input checks above do not establish all live workflows. Hosted CI covering this uncommitted tree has not been verified.

The complete gate retains the separately documented [single Rules quarantine](rules-view-quarantine.md). The skipped case is `PersonalTradingJournal.Desktop.Tests.Rules.RulesViewTests.CompiledThemesNarrowHighDpiBindingsValidationHistoryAndWindowClose`. No additional skip or test-stage change is part of this task.

## Exact changed files

58 files; the complete task inventory is:

- `README.md`
- `docs/daily-journal.md`
- `docs/desktop-ui.md`
- `docs/semantic-actions.md`
- `src/PersonalTradingJournal.Desktop/Dialogs/PtjDialogWindow.xaml`
- `src/PersonalTradingJournal.Desktop/Dialogs/PtjDialogWindow.xaml.cs`
- `src/PersonalTradingJournal.Desktop/Resources/Controls.xaml`
- `src/PersonalTradingJournal.Desktop/Resources/Themes/DarkTheme.xaml`
- `src/PersonalTradingJournal.Desktop/Resources/Themes/LightTheme.xaml`
- `src/PersonalTradingJournal.Desktop/Screenshots/NotebookImages.cs`
- `src/PersonalTradingJournal.Desktop/Screenshots/TradingPlanImages.cs`
- `src/PersonalTradingJournal.Desktop/Views/Accounts/AccountsView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Breakdown/BreakdownView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Calendar/CalendarDayDetailsView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Calendar/CalendarDayDialogWindow.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Calendar/CalendarInlineTradeView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Calendar/CalendarView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/DailyReview/DailyReviewView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/DailyReview/ManualReviewView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Dashboard/DashboardView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Import/ImportView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Instruments/InstrumentsView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Journals/InlineJournalView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Journals/JournalHistoryView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Journals/JournalPresentationResources.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Journals/JournalTradeContextView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Journals/JournalView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Mistakes/TradingMistakesView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Notebook/NotebookLeaveInteraction.cs`
- `src/PersonalTradingJournal.Desktop/Views/Notebook/NotebookWorkspaceView.Images.cs`
- `src/PersonalTradingJournal.Desktop/Views/Notebook/NotebookWorkspaceView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/PeriodReviews/PeriodReviewView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RuleAssessmentView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Rules/RulesView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Settings/DataBackupsView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Settings/MaintenanceWindow.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Settings/SettingsView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Setups/TradingSetupsView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Trades/TradeEntryForm.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Trades/TradeScreenshotWorkspace.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Trades/TradeSetupClassificationView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Trades/TradesView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/TradingPlans/RiskReadinessSection.xaml`
- `src/PersonalTradingJournal.Desktop/Views/TradingPlans/ScenariosSection.xaml`
- `src/PersonalTradingJournal.Desktop/Views/TradingPlans/SessionBriefStyles.xaml`
- `src/PersonalTradingJournal.Desktop/Views/TradingPlans/SessionPreparationSection.xaml`
- `src/PersonalTradingJournal.Desktop/Views/TradingPlans/TradingPlanHistoryView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/TradingPlans/TradingPlanWorkspaceView.xaml`
- `tests/PersonalTradingJournal.Desktop.Tests/Accounts/AccountBalanceLayoutTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Journals/InlineJournalViewTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Journals/JournalButtonAssertions.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Journals/JournalExpansionAssertions.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Journals/JournalHistoryViewTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Journals/JournalViewTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Resources/EntityActionResourceTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Resources/SemanticActionStyleTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Setups/SetupCardInputTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Trades/TradeWorkspaceViewTests.cs`
