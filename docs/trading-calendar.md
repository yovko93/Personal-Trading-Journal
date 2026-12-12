# Trading Calendar

Day Performance's inline Journal form now includes a visible **Journal Account** selector before Journal text, preselected from Calendar (All accounts = null scope). Changing it does not retarget the Calendar's Trades, filters or financial summaries. Saving a Journal or draft writes the form's scope; an existing journal moves with its preserved history only after a revision-checked atomic save to an empty target scope. Occupied targets, failures and stale revisions retain the fields and selected target; no automatic merge or copy occurs. The modal stays open and journal indicators refresh for both affected scopes. See [Journal form Account policy](daily-journal.md#form-account-and-selected-review-presentation). Calendar All accounts indicators continue to aggregate every scope, independently of exact form editing.

**Save Journal** completes the entry. **Save draft & close** saves changed fields as a Draft and closes the editor. The action reads **Close** when closing requires no write. Reopen is local: an unchanged Completed entry, including change-then-revert, closes without any write/revision or status change. An exactly empty new form also closes without a write. Failures/conflicts retain edits; other modal/navigation close guards remain unchanged. Add/Continue use the established mint/teal accent; ordinary Journal actions use blue accents; Delete stays solid red. See [draft and aggregate-indicator semantics](daily-journal.md#completed-cancel-and-calendar-aggregation-2026-10-07).

## Read-only data and financial semantics (M13.1)

`TradingCalendarQuery(year, month, tradingAccountId?)` selects a New York month. A null Account means all accounts; an empty ID is invalid. `ITradingCalendarReader.GetAsync` returns `TradingCalendarMonth` with `MonthStart`, `GridStart`, `GridEnd`, ordered `GridDates` and separate historical-currency buckets. The grid starts on Monday on/before the first and ends on Sunday on/after the last, giving four to six complete rows. September 2026 includes August 31 through October 4. Empty months still have complete date grids and no fabricated currency bucket.

Calendar assigns a fully closed Trade by its authoritative `ClosedAtUtc`. In `America/New_York`, a close before 18:00 belongs to the same date. At 18:00 or later it belongs to the next date. A November 1 close at 18:12 therefore appears on November 2, with its original closure time shown in the Trade row.

The reader makes one inclusive grid-date request to `IDashboardAnalyticsReader`. For an attributed date, the SQL interval runs from 18:00 the previous New York date through just before 18:00 on the labeled date. Each endpoint is converted to UTC using its own time-zone offset, so spring and fall DST intervals can span 23 and 25 hours. The grid groups those same closures by attributed date for daily, weekly and monthly totals. Adjacent intervals meet at the cutoff, so a closure at 18:00 enters exactly one date. Open and partially exited Trades, import TradeDay, current Instrument prices and Trades-list paging do not determine results. Reads forward cancellation and make no database writes.

Calendar explicitly selects this boundary in the shared analytics and day queries. Dashboard, Breakdown, standalone Journal Trade Context, Rules, Daily Review and Period Reviews continue to use New York civil dates. Journal cards and status indicators use the stored Journal date and exact scope. The cutoff affects Calendar Trade attribution and does not rewrite stored timestamps, economics or historical review snapshots. Today continues to highlight the current New York civil date.

Each currency has ordered `TradingCalendarWeek` rows with seven daily values and a Monday–Sunday `ClosedTradeMetrics` summary, reusing M12 daily/weekly calculations and historical pricing currency. Saturday and Sunday activity contribute once to their week, including adjacent-month activity. There is no cross-currency monetary total.

`Metrics == null` means no closed Trades, not financial zero. A populated period with `EffectiveNet.Total == 0` is genuine zero; a null total is unavailable/incomplete. Known subtotals and coverage remain partial evidence, never a complete total. Effective Net uses authoritative Net when known, otherwise known Gross as an estimate for a closed Trade with unknown costs. Unknown Gross cannot become a numeric estimate. Estimate counts, strict verified Net and coverage remain available; stored unknown costs and Net remain null. Culture-aware display formatting does not change decimal precision.

`TradingCalendarMonthlyPnl.From` combines only daily metrics belonging to the displayed month, with checked arithmetic and coverage. It excludes adjacent-month dates and never sums weekly summaries again. Saturday's own day and Sunday each contribute once. Currencies remain separate; incomplete months show a dash, genuine zero stays numeric, and no activity says No closed Trades. Overflow becomes a recoverable read error, not a truncated total.

### Trading day verification

The Release build passed with zero warnings and errors. Focused Release checks passed 59 Application, 31 Infrastructure and 64 Desktop cases. The SQLite tests compare the grid and selected-day Trade IDs and totals for one Account and All accounts at 17:59:59, 18:00, 18:12 and midnight. They cover spring and fall DST dates, a month boundary at the edge of the grid and a year boundary. Separate checks verify that both ends of a DST trading day use their own offsets and that the shared civil-date queries still select the original date.

Light and Dark offscreen grid renders at 1100 DIP/96 DPI and 640 DIP/240 DPI show the synthetic September 23 close at 18:12 on September 24. The populated grid fixture uses theme brushes and simplified header controls. Bound checks also open both dates and verify the Trade appears only on the destination date. The Accounts checks verify the plain red **Remove** button and its confirmation command alongside the separate Account Actions menu. Artifacts are under `TestResults/calendar-cutoff-focused` and `TestResults/calendar-cutoff-renders`. Live Calendar and payout interaction, physical display scaling and screen-reader checks remain pending.

The 9 November 2026 complete `pwsh -File scripts/Test-Release.ps1` run exited **0** with **5,569 passed, 0 failed and 1 skipped**. Exclusive WPF passed 151, Domain 602, Application 1,052, Infrastructure 1,616 and parallel Desktop 2,148. The sole skip was the existing [Rules-view quarantine](rules-view-quarantine.md). Full results are under `TestResults/release-20261109-173551-e8a8d79659d4410399de5e82818bb93d`.

#### Changed files for the cutoff and payout label

- `README.md`
- `docs/account-payouts.md`
- `docs/trading-calendar.md`
- `src/PersonalTradingJournal.Application/Analytics/DashboardAnalyticsQuery.cs`
- `src/PersonalTradingJournal.Application/Analytics/DashboardMetricCalculator.cs`
- `src/PersonalTradingJournal.Application/Calendar/TradingCalendarDayDetails.cs`
- `src/PersonalTradingJournal.Application/Calendar/TradingCalendarDayQuery.cs`
- `src/PersonalTradingJournal.Application/Calendar/TradingCalendarQuery.cs`
- `src/PersonalTradingJournal.Application/Calendar/TradingCalendarReader.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Calendar/CalendarViewModel.cs`
- `src/PersonalTradingJournal.Desktop/Views/Accounts/AccountsView.xaml`
- `src/PersonalTradingJournal.Infrastructure/Analytics/DashboardAnalyticsReader.cs`
- `src/PersonalTradingJournal.Infrastructure/Calendar/TradingCalendarDayReader.cs`
- `tests/PersonalTradingJournal.Application.Tests/Calendar/TradingCalendarDayTests.cs`
- `tests/PersonalTradingJournal.Application.Tests/Calendar/TradingCalendarReaderTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Accounts/AccountBalanceLayoutTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Calendar/CalendarFilterTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Calendar/CalendarSummaryTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Calendar/CalendarViewLayoutTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Calendar/TradingCalendarDayReaderTests.cs`
- `tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Calendar/TradingCalendarReaderTests.cs`

## Month grid and compact summaries (M13.2–M13.3)

Calendar opens with four clocks above Monthly P/L. A national flag sits behind each zone name. The dark dials use mint for Bulgaria, blue for New York, rose for Tokyo and gold for London, with a 24-hour digital time inside each dial. The clocks update together every second and use each zone’s daylight-saving rules. Browsing a different month keeps the clocks on the current time. Scroll the page vertically to move past the clocks, monthly summary and filters and see the lower weeks. On narrow windows, the month grid also scrolls horizontally to reach every weekday.

On first opening Calendar and on **Refresh**, placeholders mark the positions of the clocks, monthly summary and dates while data loads. The four clocks appear first, followed by the summary and trading days, using Dashboard’s 1.2-second reveal. Navigation, filters and status messages stay visible through the transition. Times, P&L and trade counts display their actual values from the first visible frame. Month navigation and filter changes skip the animation. With Windows animation effects turned off, the loaded page appears immediately.

Calendar is a navigation destination with a retained `CalendarViewModel`. Its initial month and Today marker use the current New York date. Previous, Next and Today navigate months; centered Monthly P/L sits above navigation. Select the month name to jump to a month and year. The picker uses localized month names and Gregorian years 0001 through 9999. While that month loads, the last displayed grid, totals and journal markers stay together. The newest successful request replaces them together. Refresh sits beside Today. It reloads Calendar data and retries the requested month after a read failure. If you change the Account or currency during navigation, cancelling the month change or encountering a read error reloads the displayed month with those filters. After cancelling, choose the destination month again to retry.

The reference-derived presentation is a spacious Monday–Sunday grid with subtle borders and compact financial content:

- Non-Saturday dates with Trades show daily Effective Net and a closed-Trade count per currency. Empty dates remain quiet. Positive/negative amounts are green/red; zero/unavailable amounts are neutral. Active-month daily cells have subtle outcome surfaces. Mixed currencies have separate lines/bands, never a combined total.
- Saturday shows its top-centered date, then only Week 1, Week 2, etc., weekly P/L and weekly Trade count, centered in the remaining cell. No Daily section or reserved daily space remains. An empty week shows a dash and 0 Trades without inventing currency or monetary zero.
- Every date number is top-centered. Today has a blue circle. Selection outlines the whole cell and number marker; keyboard focus has a separate high-contrast marker ring. These states remain discernible together.
- Hover anywhere in a cell to lighten its outcome surface. Zero, empty, unavailable, Saturday and adjacent-month cells use a neutral hover; mixed-currency bands lighten separately. Leaving restores the surface, with adjacent dates subdued and selection/today/focus preserved.
- Only the day-number marker owns a tooltip: date, that date's daily P/L and Trade count, including Saturday's own daily result. Amounts, counts, weekly content and empty areas do not inherit a parent tooltip. Estimated-cost/coverage explanations stay in accessible descriptions, not visible cost prose in this tooltip.

Adjacent-month cells have a subdued background. Their dates, P/L, Trade counts and journal indicators are dimmed together. Click a date or move keyboard focus with Left/Right for one day and Up/Down for one week. Enter or Space opens the focused date. Tab and UI Automation Invoke also work.

Enable **Trading days without a completed journal** to review dates with closed Trades matching the selected Account and currency. Dates remain in their normal weekday positions. Only matching dates in the displayed month can be opened. Saturday shows its own daily Trades in this mode. A draft qualifies, and any completed journal in the selected Account scope excludes that date. After completing a journal and closing Day Performance, keyboard focus moves to the next matching date, then looks back if necessary. When no dates match, focus returns to the filter. Monthly P/L still covers the full month. The grid has an 840-DIP minimum with horizontal scrolling at narrower widths; the page scrolls vertically. Wrapped currency summaries can increase row height. Shared Light/Dark resources supply outcome, hover, text, selection and focus brushes.

## Selected-day read path and modal (M13.4 and refinements)

The day dialog omits four controls: the **Day Performance** heading, **Assess day Rules…**, the standalone **N closed Trades** count below the date, and the **Retry** button. It keeps the selected date, daily P&L summaries, currency-specific performance charts, Day Journal, and the horizontally scrollable Trades table with inline **View** actions. Beside the selected date, the dialog shows the active Account and currency and explains the 18:00 New York cutoff on the previous date. Chart tooltips use the same Gregorian calendar as the date heading and show the New York close time with its UTC offset. A day without matching Trades shows one scoped message and keeps the Day Journal actions available. Empty charts and the Trades table header are hidden. Loading and errors still appear with **Cancel** during a pending read. Close and reopen the date after a cancelled or failed read, or refresh Calendar. The feedback row takes space only while there is a message.

Every saved Journal card also has a red **Delete Journal** beside its Open/Close toggle, with wrapping actions at narrow widths. There is no duplicate Delete in the expanded detail. It targets the card's exact identity and saved Account, checks the displayed/loaded revision, and reuses the permanent-entry-and-history confirmation (including an explicit warning about that entry's unsaved edits). Declining or a failed/conflicting write retains cards and entered fields. A committed delete removes only that card and its open detail, then refreshes the day list and Calendar markers without changing filters or date. Deleting another collapsed card leaves an unrelated inline draft untouched. See [deletion guarantees and verification](daily-journal.md#revision-toggles-and-calendar-card-deletion).

Journal cards expand their selected full detail immediately beneath their own card, before the next card. Each saved card has one **Open Journal / Close Journal** toggle; its label, accessible expansion state and open/outlined-close style follow the actual expansion. The duplicate Close Journal inside saved-row detail is removed. Other Account cards stay visible; a new Add form stays above Trades with its own guarded Close until it has a saved card. Switching/closing respects unsaved-change protection; a veto preserves the expansion and Close label. The row action retains focus where possible and closing does not reset the scroller or filters. The single **Refresh Journals** action refreshes the open entry, day cards and markers after the same explicit dirty guard; no inline Reload latest button remains. Automatic refresh keeps drafts intact. Reopening the date reloads its Trades. See [row-toggle behavior and verification](daily-journal.md#journal-row-openclose-toggles).

`TradingCalendarDayQuery.ForTradingDate(date, tradingAccountId?)` uses the same 18:00 cutoff as the grid. `ITradingCalendarDayReader.GetAsync` filters the interval in SQL and returns `TradingCalendarDayDetails`, newest closure first with Trade ID as stable tie-breaker. Rows retain the original closure timestamp, stored economics and historical currency. Daily metrics reuse `DashboardMetricCalculator` over exactly those rows. Peak Size uses the existing batched execution quantity/side reader. Two batch classification queries load Setup and Trading Mistakes. Inactive references remain identified, missing references say unavailable, and absent assignments say None assigned.

The owned, themed day modal also opens from Saturday and adjacent dates. Saturday uses the selected date’s own Trades for the summaries, charts and table. Generation guards prevent stale day or filter results.

The enabled modal/backdrop covers the application's client area while `ShowDialog` disables the Calendar owner. The initial centered panel is capped at 1,280 × 820 DIPs with a 16-DIP backdrop inset. Maximize expands the panel within the owner area with an 8-DIP inset; Restore restores its preceding size limits/inset. Minimize minimizes owner and modal together, retaining the open dialog and draft. Returning restores modality, not an interactive Calendar behind it. Owner size/location changes keep the backdrop aligned.

Dismiss with ×, Close, Escape, or a complete click/release on the backdrop. The outside click is consumed through mouse release, preventing Calendar click-through. Panel controls, scrollbars and tooltip popups do not dismiss; a press/release crossing the panel boundary is not a backdrop click. Switching applications does not close the dialog. Every close path requires finishing inline loading or saving/cancelling an edit. Closing retains month/date/Account/currency and restores selected-cell focus. Closing a pending day read cancels presentation work; leaving Calendar cancels reads and closes the modal.

### Day Performance chart

The chart groups authoritative Effective Net by historical currency and actual UTC closure instant, ordered chronologically. Coincident closures are one point/count per currency without inventing execution order. Decimal cumulative sums are checked. An unknown value makes that and all later complete cumulative values unavailable, not zero or a resumed complete subtotal. Estimated provenance carries forward. UTC elapsed time determines X coordinates, including repeated DST clock hours.

Thin 1.25-DIP green/red step lines and faint 8% fills hold the preceding result until the next actual closure. They do not interpolate profit or fabricate an opening/baseline Trade. Unavailable gaps remain unconnected/unfilled; the amount axis includes a zero baseline. Axis titles are Profit and Time, with currency on monetary ticks. Visible time ticks are New York `HH:mm:ss` only. Detailed tooltip/accessibility text retains optional subsecond precision and an explicit actual offset such as UTC-4 or UTC-5. The shared formatter also supports UTC+5:30. A genuine 04:00 closure is not suppressed; missing closure data is unavailable, never manufactured as 04:00.

Full-height transparent hover regions meet at neighboring plotted X midpoints. One active guide/highlight follows hover, or keyboard focus when no pointer target remains. Coincident closures cannot compete for the same currency target. Resize/scroll keeps geometry aligned; changing series clears obsolete interactions. Unavailable points retain explanatory access without a numeric guide. `ChartTooltipFollower` supplies 100 ms initial hover, prompt pointer-follow placement within window bounds, non-hit-testing popups and target-anchored keyboard tooltips. Exact times, values, closure counts and estimate/coverage information remain accessible.

### Trades table and inline editing

Column order is Time (New York) | Instrument | Account | Net P&L | Size | Direction | Setup | Trading Mistakes | Action. The shared table has a 1,048-DIP readable minimum, finite viewport-driven width and aligned header/row definitions. Account is content-sized for the displayed day, 100–160 DIPs including padding, with full-name tooltips when clipped. Net P&L is fixed at 150 DIPs with centered heading/values. Setup/Mistakes share remaining width (150/170-DIP minima), wrap and retain full-text tooltips. Action stays near the right edge without an unused trailing column. Narrow viewports scroll horizontally, including expanded details/editor content. Table and chart time derive from the same authoritative UTC closure.

View expands its own row without navigating away. Edit reuses the shared Trade form, supported execution shapes, validation, historical-reference handling, DST-overlap round trips and `UpdateTradeUseCase`. It does not extend which Trade economics can be edited. Save or Cancel before switching rows/closing; failed validation/persistence retains the draft. External refresh is deferred during inline work. A committed save refreshes the row, day summaries/chart and month totals, retains modal/filter state and invalidates retained Trades/Dashboard data. A moved closure date or changed filter membership removes the row with an explicit notice. Stale row commands cannot target a prior day.

Day Journal is connected in **M14.5**, now refined to work **inline inside Day Performance**. Under **All accounts**, separate compact cards show every Account-specific and null-scoped journal on the selected New York date, with Account, Draft/Completed and saved text above Trades. A specific Account filters exactly. **Continue Journal** (Draft) or **Open Journal** (Completed) opens that card's exact identity/scope; **Add Journal** always opens a new form with a visible Account choice and occupied-scope protection. The window stays open and Calendar remains selected. Currency is not a Journal scope. A separate instance of the existing Journal ViewModel protects any standalone-page draft and avoids duplicate History/Trade-context queries. See [day-list semantics and recovery](daily-journal.md#day-performance-journal-list).

Add/Continue reveals the writable fields after the scoped read. Below the freeform text and three answers, **Save Journal** completes the entry. The adjacent button reads **Save draft & close** after edits and **Close** when the saved content is unchanged. Save atomically persists all four fields together as **Completed** when Journal text contains a Unicode letter or digit. All three Daily Review answers are optional and cannot substitute for Journal text. A field-level error retains all edits on failed validation. Valid completion collapses the form to a readable summary, and refreshes the Calendar indicator while keeping Day Performance open. Failures/conflicts retain every field with guarded Reload recovery. Previously Completed reviews, including legacy answers-only entries, and their history remain readable without rewriting stored content and read-only until explicitly reopened; saving changed content after reopening completes one new revision. **Save draft & close** saves changed fields as Draft and closes only the form after success, without asking to discard. Reopen itself makes no write; **Close** on an unchanged Completed entry (including change-then-revert) closes without changing its state or history. An exactly empty new form closes without a write; errors/conflicts retain every field. Existing history is preserved, with a new revision only when content/state changes. **Close Journal** still protects unsaved changes before collapsing the whole section. Both leave Day Performance open. X/Close/Escape/backdrop consult both inline Trade and Journal guards, so a veto preserves the modal/draft. **Delete Journal** retains its permanent-history confirmation, expected-revision protection and commit-only Calendar refresh. The modal's vertical scroller keeps chart, editor, bottom actions and Trades accessible, including wheel handoff from exhausted text fields. P&L, Trade counts, Saturday summaries and filters are unchanged.

The inline refinement passes **493 focused** and **2,882 full parallel Release** tests locally, including native modal/layout checks. Expanded/collapsed Light/Dark normal and narrow/240-DPI renders were inspected. Live interaction and current GitHub Actions remain unverified; see the [current evidence and isolated Windows checklist](daily-journal.md#inline-day-performance-acceptance-2026-10-06). Older modal-close/navigation acceptance records below are historical, not the current Journal behavior.

Each visible date can show a compact **Draft** or **✓** Journal indicator, including empty trading days, adjacent dates and Saturday. A specific Account filters exactly; **All accounts aggregates every Account plus null-scoped entries**. Any Draft wins the indicator; otherwise all entries Completed show ✓. Accessible text gives the total and Draft/Completed counts when multiple journals share a date. The modal lists all matching journals; choosing P 21 opens that exact entry, never the separate null-scoped journal. Its one-date content query and independent Refresh Journals/error state remain usable without Trades or after a Trade-read failure. Commits refresh both cards and indicators with stale-response guards. Indicators do not add a tooltip outside the existing day-number marker. Dates without entries remain unmarked; no text/answers appear in the grid. One fresh status-only projection covers the inclusive grid range (maximum 42 dates), retains Account IDs and is independent of currency. Completing, saving a changed draft, or deleting a Journal refreshes the markers. Reopening or closing an unchanged Journal leaves its revision intact. P&L, Trade counts and Saturday content are unchanged. Status loading/errors remain explicit; Refresh retries, and generation/cancellation guards reject stale account/month batches. No schema migration is needed.

## Account/currency filtering (M13.5)

Compact selectors default to All accounts and All currencies. Accounts use readable names and inactive labels; historical inactive Accounts remain selectable. Account IDs filter both month and day in the read path. Month navigation checks that the selected Account still exists. An unavailable selection stays explicitly selected with recovery guidance and cleared data, never silently switching to All accounts or another Account.

Currency selection consistently filters existing historical-currency buckets and day rows/counts/summaries. Options include visible-grid currencies plus the retained currency. All currencies keeps amounts separate without conversion. Filters persist through Previous/Next/Today, date selection, empty months and re-entry. Changing a filter retains the selected date, clears old financial presentation and invalidates/cancels both reads. Late responses cannot replace the current captured filter state.

## Refresh, recovery and accessibility (M13.6)

Refresh reloads the month and any selected day without resetting month/date/filters. Committed manual Trade changes and Tradovate/TopstepX imports notify active Calendar on its WPF dispatcher. TopstepX notification survives cleared Import presentation and each committed generation is consumed once. NoChanges, Blocked, failed and rolled-back/cancelled imports do not trigger committed refresh. An import that actually committed still notifies if its presentation was cancelled. If a Trade or import commits during a month change and Calendar keeps the original month, it rereads that month's P&L. Re-entry rereads current data; persistence is independent of UI callbacks.

Independent read generations reject superseded month/day results. Refreshing the current month keeps its date containers for keyboard focus. A filter change clears financial values from the previous scope. Browsing to another month keeps the displayed month visible until the next one is ready. Calendar Cancel stops both reads; day Cancel stops only the day read. Reopen the selected date or use Calendar Refresh to recover after cancellation or a read error. Empty month, empty day, genuine zero, unavailable economics, loading, read error and unavailable Account remain distinct. Adjacent activity cannot disguise an empty displayed month.

Navigation, filters, dates, Refresh, modal controls and View/Edit are keyboard reachable, with meaningful names and selected/busy descriptions. Daily results are distinguished from Saturday's weekly summary. Scoped nested wheel routing sends ordinary vertical input once to a movable page ancestor, preserves boundary propagation and horizontal scrollbars/Shift+wheel, and adds no global handler.

## Calendar day scope correction (20 November 2026)

The earlier `046c426` simplification removed the whole performance area and Trade table. The correction restores the original layout, chart calculations, date and Account-scoped reads, Journal and row commands. The scoped UI change removes the four controls listed above. Historical evidence for the broader change remains in `TestResults/CalendarDaySimplification`.

The Release build passed with **0 warnings and 0 errors**. The final focused run passed **404** top-level tests with **0 failures and 0 skips**. Calendar grid, native modal and owner-close child results were **36/36**, **87/87** and **15/15**, respectively. The first focused run reported four child failures from checking `IsVisible` on a detached render. The revised regression verifies the empty messages are set to Visible and have positive arranged height. Native-window checks separately verify visible empty-state content.

The tests exercise the four absent controls, the idle feedback row collapsing, populated and empty date selection, Account and currency filtering, per-currency chart values, existing rows and columns, exact Trade View actions, Journal editing and scrolling. The restored Calendar reader keeps the 18:00 New York trading-day cutoff.

I inspected eight compiled offscreen renders in Light and Dark at **1,100 DIP / 96 DPI** and **480 DIP / 240 DPI**, including dates with and without Trades. The populated fixture shows **9.00 EUR** and **−285.00 USD** in the summaries, chart values and Trade rows. The two right-scrolled renders show both View buttons at the narrow width. In the 480-DIP renders, the chart’s horizontal scrollbar partly covers the Time axis label. This correction preserves the chart’s previous layout. Physical mouse and keyboard checks, monitor scaling, screen-reader speech and hosted CI remain unverified.

The complete `pwsh -File scripts/Test-Release.ps1` gate exited **0** in **14m 32s** with **5,612 passed**, **0 failed** and **1 skipped**. The **151** Exclusive WPF cases passed in 7m 18s. The parallel stage took 7m 14s and passed **602 Domain**, **1,052 Application**, **1,652 Infrastructure** and **2,155 Desktop** cases. The only skip was the existing [Rules-view quarantine](rules-view-quarantine.md). The test inventory includes the 85 cases restored from before the simplification. Gate results are under `TestResults/release-20261120-160306-2289fe4296b24cccb59299515c243c2d`.

The focused TRX, Release build log, compiled renders and exact changed-file manifest are under `TestResults/CalendarDayScope`.

<details>
<summary>Exact changed files</summary>

- `README.md`
- `docs/daily-journal.md`
- `docs/desktop-ui.md`
- `docs/trading-calendar.md`
- `docs/trading-rules.md`
- `src/PersonalTradingJournal.Desktop/App.xaml.cs`
- `src/PersonalTradingJournal.Desktop/Dialogs/WpfRuleAssessmentDialog.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Calendar/CalendarTradePresentation.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Calendar/CalendarViewModel.InlineJournal.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Calendar/CalendarViewModel.Journal.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Calendar/CalendarViewModel.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/MainWindowViewModel.cs`
- `src/PersonalTradingJournal.Desktop/Views/Calendar/CalendarDayDetailsView.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Calendar/CalendarDayDialogWindow.Chrome.cs`
- `src/PersonalTradingJournal.Desktop/Views/Calendar/CalendarDayDialogWindow.xaml`
- `src/PersonalTradingJournal.Desktop/Views/Calendar/CalendarDayDialogWindow.xaml.cs`
- `src/PersonalTradingJournal.Desktop/Views/Calendar/CalendarView.xaml.cs`
- `src/PersonalTradingJournal.Desktop/Views/Journals/InlineJournalView.xaml`
- `tests/PersonalTradingJournal.Desktop.Tests/Calendar/CalendarDayDetailsTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Calendar/CalendarDayModalJournalTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Calendar/CalendarDayModalRunnerTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Calendar/CalendarDayModalTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Calendar/CalendarDayModalWindowTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Calendar/CalendarFilterTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Calendar/CalendarJournalTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Calendar/CalendarSqliteRefreshTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Calendar/CalendarSummaryTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Calendar/CalendarViewLayoutTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Import/TradovateImportAcceptanceTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Journals/CalendarDayJournalsTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Journals/CalendarInlineJournalSqliteTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Journals/InlineJournalViewTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Journals/JournalCalendarSqliteTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Journals/JournalDraftCloseTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Journals/JournalEditorActionTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Journals/JournalFormAccountTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Journals/JournalTradeContextTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Navigation/AssessmentOwnerCloseTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Navigation/CalendarJournalNavigationTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Navigation/CalendarOwnerCloseTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Navigation/JournalTradeRefreshTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Navigation/MainWindowViewModelTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Rules/ManualAssessmentEntryTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/TestDoubles/ReleaseSchedulingTests.cs`
- `tests/PersonalTradingJournal.Desktop.Tests/Trades/TradingTimePresentationTests.cs`
- `src/PersonalTradingJournal.Desktop/ViewModels/Calendar/CalendarDayPerformance.cs` (restored)
- `src/PersonalTradingJournal.Desktop/ViewModels/Calendar/CalendarViewModel.InlineTrade.cs` (restored)
- `src/PersonalTradingJournal.Desktop/Views/Calendar/CalendarInlineTradeView.xaml` (restored)
- `src/PersonalTradingJournal.Desktop/Views/Calendar/CalendarInlineTradeView.xaml.cs` (restored)
- `src/PersonalTradingJournal.Desktop/Views/Calendar/DayPerformanceChart.cs` (restored)
- `tests/PersonalTradingJournal.Desktop.Tests/Calendar/CalendarDayModalTimestampTests.cs` (restored)
- `tests/PersonalTradingJournal.Desktop.Tests/Calendar/CalendarDayPerformanceChartTests.cs` (restored)
- `tests/PersonalTradingJournal.Desktop.Tests/Calendar/CalendarInlineTradeTests.cs` (restored)

</details>

## Historical acceptance (M13.7)

Previous Save-completion verification: **648 focused** and **2,917 full parallel Release** tests passed, zero failures/skips. Both hosts save exact fields as Completed, accept meaningful freeform-only/partial answers, retain failed/conflicting edits, and previously preserved saved Drafts/history on Cancel without saving; this Cancel behavior is superseded by Draft saving above. Calendar stays on its selected day/account while standalone re-entry resets to today/All accounts. Automated normal/narrow-high-DPI Light/Dark renders were inspected. Live save/cancel interaction and matching GitHub Actions remain unverified. See the [current evidence and isolated Windows checklist](daily-journal.md#previous-save-completion-verification-2026-10-06); earlier Draft-save and Complete-button checks are historical, not the current workflow.

See [M13 acceptance](m13-acceptance.md) for the evidence matrix, test/build counts, measured widths, isolated Windows checklist and remaining live checks. Automated native-WPF interaction tests and generated Light/Dark/240-DPI renders are not live pointer, monitor-scaling or screen-reader acceptance. User-confirmed Calendar hover, modal controls/backdrop dismissal and explicit UTC-4 display are recorded separately, without extending those observations to every Calendar interaction. No real journal or customer data is needed for acceptance.

M14.5 Journal launch/marker evidence and the remaining isolated Windows checks are in [Daily Journal verification](daily-journal.md#m145-automated-verification-and-manual-follow-up). Its initial 509 focused cases passed, including protected close veto, exact scope, status-only SQLite queries, empty/adjacent dates and stale batches. The full-suite follow-up passes 280 constrained focused cases and all 2,810 tests in the normal parallel Release run, including 36 grid and 85 native Calendar cases, after correcting test-host renderer lifetime. Case/process deadlines and Calendar behavior are unchanged; see the [investigation](ci-wpf-tests.md#m145-local-full-suite-investigation-2026-10-05). Normal/narrow Light/Dark renders were inspected earlier; live Journal launch and a new GitHub CI run remain unverified.
