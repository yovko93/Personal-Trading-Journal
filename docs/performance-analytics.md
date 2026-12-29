# Performance Analytics

Open **Analysis → Performance** to compare two periods, then inspect the closed Trades behind a result or recovery. [Dashboard](dashboard-analytics.md) gives a quick summary. [Breakdown](breakdown-analytics.md) groups Trades by a chosen dimension. Performance has one Overview. Dedicated Trends and Drawdown pages and rolling statistics remain future work.

## Milestone status

| Step | State | Scope |
| --- | --- | --- |
| M23.1 | Implemented | Shared eligibility, historical currency, basis and coverage, read-only report |
| M23.2 | Implemented | Draft controls, applied periods, equivalent comparison and refresh |
| M23.3 | Implemented | Distinct closes, drawdown and recovery episodes |
| M23.4 | Implemented | Four cards, comparative daily curve and close-by-close drawdown |
| M23.5 | Implemented | Seven comparison rows, consistency, denominators and change explanations |
| M23.6 | Implemented | Period, date, close and episode membership, Back and Exit |
| M23.7 | Windows interface and Narrator checks complete | See the [interactive checks](#windows-interface-and-narrator-checks) and the [earlier full Release run](#currency-menu-and-loading-review). |

## Windows interface and Narrator checks

The Release application ran with `--isolated-data-root` and synthetic Trades. The checks used the actual Windows shell at its default and minimum sizes and switched themes while the report was open. Light and Dark WPF renders covered 1280 DIP at 96 DPI, 1024 DIP at 192 DPI and 440 DIP at 240 DPI. The narrow layout stacked the comparison values and wrapped the episode details.

- Checked all five preset previews, rejected 32 December and corrected the custom range to 14–21 December. Comparison used 6–13 December. Turning it off removed previous values. The previous report stayed labelled until Apply.
- Closing the currency menu with a second click kept the typed code. EUR used two Gross results, GBP used one Net and one Gross result, and a deliberately incomplete JPY projection suppressed the total and curve. CAD showed the empty state.
- The USD report had seven current Trades on four dates and two previous Trades. The 3 December point opened three exact IDs. The 14 December close at 09:00 New York opened both simultaneous Trades. The ongoing decline included those two and the final close. The initial loss recovered on the next active date, while a second decline recovered on the same date.
- Windows Narrator initially read internal record fields for filter choices. It now reads the displayed names. Comparison rows expose only the applied columns. The [navigation regression test](../tests/PersonalTradingJournal.Desktop.Tests/Performance/PerformanceNavigationTests.cs) checks the selected object, displayed episode and keyboard focus separately.
- Returning from Trades could leave the episode picker blank despite correct shading. After the fix, Back and Refresh kept the ongoing episode visible. On entering Trades, Narrator read the selection and original contributor information with the Back button. The scope banner still reports current availability.
- Breakdown split the current result into four unclassified Trades (−72 USD) and three Pullback Trades (+60 USD). The Performance episode replaced the Breakdown scope. Back protected an open entry form and Exit preserved a pending risk edit. Saving 24 USD of Initial Risk on a −12 USD Trade produced −0.50R.
- A prepared synthetic Trade was committed through the Tradovate import store while the episode list was open. Refresh retained the original three IDs. Back included the import in the USD report (eight Trades, −10 USD, one eligible for Avg R) and kept a GBP draft. The changed episode required a new choice. Its final close opened only the imported ID. Exit restored the ordinary Pullback filter and descending Net P&L sort.

## Read a report

The initial report shows all accounts and instruments, USD and month to date with comparison enabled. **Clear Filters** restores those settings immediately.

Select the date under **Period** to open the two calendars. You can also press F4 or Alt+Down on the date button. Pick **From** and **To**, or type dates as `yyyy-MM-dd`, then select **Apply**. The calendars highlight the whole range. Press Escape, select **Cancel** or click the date button again to discard only the date edits.

**Quick dates** includes today, the last 30 days, week or month to date, and full weeks and months. The arrows move by a whole week or month for those presets, or by the length of a custom range. Shortcuts and arrows update the report immediately when the other filters match the report. If you also changed the account, instrument, currency or comparison, select **Apply** to confirm the changes together.

The applied dates, names, currency, counts and results change together. **Refresh** rereads the applied dates and preserves draft edits. If an import commits while Apply is loading, Performance rereads the submitted period and keeps any later edits in the draft. Apply again to advance a relative preset to today's date. A cancelled or failed load identifies the retained report. A failed initial load has no report. A missing previous period shows zero closed Trades and unavailable financial comparisons. Turning off comparison omits the prior query, curve and prior navigation.

### Overview

On first load and manual **Refresh**, placeholders show where the metrics, charts and comparison will appear. Filters and **Cancel** remain available. The report fades in section by section using the same 1.2-second animation as Calendar and Dashboard. All amounts appear at their final values. With Windows animation effects disabled, the report replaces the placeholders as soon as the read completes.

While the placeholders are visible, clicks and Tab skip the report. Refreshing an empty result keeps the short summary layout. Applying filters, returning from Trades and background updates keep an existing report in place. Cancelling a refresh or encountering an error restores the previous report immediately. A replacement read during a manual refresh keeps the placeholders until the latest read finishes.

The date button shows the selected range. The comparison checkbox shows the previous dates when enabled. Hover over the trade count for both samples. With pending edits, the **Showing** line identifies the report still on screen. Choose a currency from the menu or type a historical code. A second click on the arrow closes the menu and preserves the code. Leaving the page also closes the menu. **Reset draft** restores the last successful report's filters without a new read. After the New York session rollover it restores the prior dates. Editing a filter then previews the new dates for a relative preset. **Apply** advances the period and **Refresh** keeps the original dates.

The applied scope shows closed Trade and active-day counts. The four cards show **Realized P&L**, **Expectancy / Trade**, **Profit factor** and **Max drawdown**. Check the Net/Gross counts below the cards and any warning above them before interpreting changes. When the current period is empty, the report explains how to adjust the filters and keeps any previous results accessible.

The cumulative chart pairs each active day with the same numbered day of the other series when available. Hover or use the keyboard to inspect the two dates, daily results, cumulative totals and counts. Only plotted series appear in the legend. **Consistency** lists wins, losses and breakevens in that order. The totals in parentheses count valued Trades and complete days respectively.

The seven rows of **Period comparison** stack their values under each metric when the table is narrower than 620 DIP. Tab to a row for its definition. With comparison off, **Period metrics** shows only the metric and its current value. The layout changes on successful Apply.

Under **Recovery**, select **Ongoing**, **Deepest** or **Longest completed** when available, or choose any episode by depth and duration. If multiple episodes share the greatest depth, Deepest selects the first. Shading follows the selected closes on the drawdown chart. **View episode Trades** opens their exact contributors.

### Explain the change

Below the seven metrics, **Realized P&L change** splits the difference into two contributions. Both periods must be nonempty and fully valued, with the same unmixed Net or Gross basis and the same proportion of missing costs. A mixed or incomplete report keeps its coverage information. The split is arithmetic and does not establish a cause.

| Contribution | Calculation | Example |
| --- | --- | ---: |
| Trade count | Change in closed Trade count × previous average | (15 − 10) × 20 = +100 USD |
| Average P&L per Trade | Current count × change in average | 15 × (18 − 20) = −30 USD |
| Total change | Current realized P&L − previous realized P&L | 270 − 200 = +70 USD |

The [calculation](../src/PersonalTradingJournal.Application/Analytics/Performance/PerformanceReport.cs) uses the previous total and count before formatting. It computes the average contribution as the remaining change so recurring averages reconcile. Amounts are displayed independently and may differ by rounding. If the contributions cannot be represented and reconciled as decimals, the split is omitted.

**Avg R** uses the [Dashboard calculation](../src/PersonalTradingJournal.Application/Analytics/DashboardMetricCalculator.cs). For each closed Trade with verified Net P&L and positive Initial Risk, divide Net by its own risk, then average the ratios. A verified zero counts. Gross fallback never counts. Each period shows eligible versus all closed Trades, including a reason when none qualify. These figures stay neutral even when coverage differs.

**Current by Setup** and **Previous by Setup** open [Breakdown](breakdown-analytics.md) for a nonempty period. The new read uses the applied Account, Instrument, historical currency and inclusive trading dates with Net preferred. Pending filter edits stay in Performance. With unchanged data, the total and contributors match Performance. After a journal change the fresh read can differ. Use **View current Trades** or **View previous Trades** for the original contributors.

### Period boundaries

Each domain Trade counts once on final closure. A partial exit leaves an open Trade out of the report until its final close. A reversal follows the existing flat-to-flat Trade identities. The excluded open count covers the Account, Instrument and historical currency across dates because an open Trade has no final close date.

Performance, Dashboard, Breakdown, [Calendar](trading-calendar.md) and [Trades](trades-workspace.md) use the same trading dates. Each session starts at 18:00 New York time on the previous date and ends immediately before 18:00 on the selected date. Each endpoint converts independently to UTC, so a session can span 23 or 25 hours. Timestamps on the report use the Windows time zone.

| Applied preset | Previous period |
| --- | --- |
| Calendar month | Entire preceding calendar month. September compares with August. |
| Calendar week | Preceding Monday through Sunday |
| This month to date | Same elapsed dates in the previous month, clipped at month end. December 1–11 compares with November 1–11. March 1–30, 2024 compares with February 1–29. |
| This week to date | Previous Monday through the corresponding weekday |
| Custom dates | Immediately preceding span of the same number of civil dates. December 1–11 compares with November 20–30. |
| Last 30 days | The 30 calendar dates immediately before the current 30 dates |

The applied preset determines the comparison. The displayed dates and number of active days can differ across periods.

### Economics and coverage

One historical Trade pricing currency is required. The field accepts historical codes even when absent from the current catalog. No FX conversion is applied. Account and Instrument membership uses stored IDs. **All accounts** excludes inactive accounts from both periods and the open trade count. Inactive accounts remain selectable for individual reports. An unavailable selected reference retains its identity. Current catalog edits cannot reprice Trades.

The shared effective P&L rule takes known Net, including zero, then known Gross when Net is unavailable. It never supplies missing costs. **Net** means every valued Trade uses Net. **Gross fallback** means all use Gross. **Mixed Net/Gross** identifies the combination. Coverage gives evaluable / closed Trades, counts by source, unvalued Trades and unknown costs in each period.

A dash denotes unavailable data. The shared complete-coverage policy withholds totals, expectancy, rates, averages, factor, chronological curves, drawdown, recoveries and streaks for an incomplete period. Closed counts and known-source counts remain available. A day with any missing value is separately counted as incomplete and excluded from the profitable-day ratio. Entirely valued days in that period can still be counted. A missing result never becomes a zero.

| Metric | Definition |
| --- | --- |
| Realized P&L | Sum of effective values at final close |
| Expectancy / Trade | Realized total divided by all evaluable closed Trades including breakevens, when complete |
| Win rate | Positive Trades / all closed Trades, including breakevens, times 100 |
| Profit factor | Positive sum / absolute negative sum. Only losses give zero. Profit without losses shows ∞. All flat, no data and missing values have no finite factor. |
| Average win and loss | Positive sum / wins and absolute negative sum / losses. An absent side has no average. |
| Profitable trading days | Positive daily sums / fully valued trading dates. Flat and losing days enter the denominator. Empty dates do not. |
| Streaks | Consecutive positive or negative Trades. A breakeven ends both. Trades with the same close instant count individually. The longest winning and losing streaks are evaluated independently. A streak shows a dash if changing the order of tied closes can change its length. |

Changes are signed current minus previous using unrounded decimal values. Monetary results normally display two decimals in the selected currency. Win rate changes use percentage points (pp). Profit factor changes require two finite factors. Closed-count changes are neutral. A less negative drawdown yields a positive change. Shorter completed recovery yields a negative change and is favorable. Both periods must have a completed episode to compare duration. Different sources or cost coverage and mixed results keep numerical changes neutral and carry a warning.

### Readability and precision

Stage 1 of the [Performance review](performance-review.md) keeps card labels, comparison values and Consistency rows readable when switching themes. Counts use singular or plural forms throughout the report and the Trades banner.

If a nonzero change would round to zero, the card and table show two significant digits, such as **+0.0033 USD** or **−0.0099 pp**. Very small values may use scientific notation. The metric tooltip and accessibility help include the unrounded decimal change. An exact zero stays unsigned.

Period labels, chart points, recovery details and the report context in Breakdown and Trades use the same Gregorian dates as custom date entry, with regional month names. Close times retain fractional seconds and the local UTC offset to distinguish repeated hours. The date button’s tooltip explains the shared 18:00 New York cutoff. If two valid values have a difference outside the decimal range, the individual values remain visible and the change is unavailable.

## Curves and recovery

Both periods start at zero. Each cumulative line ends at the exact period total. The horizontal position is the relative active day index within each period. Observations use end-of-day sums, retain original dates and stop independently. A solid line denotes current and a dashed line denotes previous. A point opens the Trades closed **on that date**.

Current drawdown uses every distinct close instant, including intraday troughs. Equal timestamps produce one summed movement with every contributing ID. With running realized total C, high-water mark H starts at zero and takes the greater of the previous H and C. Drawdown is C − H. The deepest loss is stored as a positive magnitude and shown below zero. This measure resets at the start of each period and covers realized closes only. It cannot measure live equity, intratrade exposure or prop-firm trailing limits.

An episode starts at the first close below the most recent peak. It records the deepest trough and ends at the first return to or above that peak. Touching a peak again moves the next anchor. An initial loss uses a virtual zero peak at the first close instant. An unfinished episode stays ongoing through the last observation and is excluded from completed duration ranking. A complete period with no decline has zero drawdown and no recovery duration.

Trading days count **distinct active trading dates after the peak date through recovery**. Same-date recovery counts zero. Elapsed duration also uses actual instants. Longest completed recovery ranks by active days, then elapsed duration, then earliest peak. For example, +100, −60, +20, +40 produces cumulative 100, 40, 60, 100 and drawdown 0, −60, −40, 0. The fourth close completes recovery.

## Navigation and refresh

- **View current Trades** and **View previous Trades** use the full period's closed IDs, including unvalued Trades for review.
- Hover to inspect values. Click within 8 device-independent pixels of an observation to open its Trades. Blank space, the virtual starting point and crossings away from observations do nothing. When both series are within reach, choose the current or previous period from a menu showing each date. With the keyboard, use Left/Right or Home/End for observations, Up/Down for periods and Enter to open Trades.
- A drawdown point opens all Trades at that exact close. **View episode Trades** includes every distinct close from the first decline through recovery or the final ongoing observation. The preceding peak is context.
- Trades pauses the ordinary filters, including Trading Setup. The banner counts available records against the original set. Later matching Trades cannot enter it. Back refreshes Performance at its applied dates while retaining the draft. Exit restores the ordinary Trades query, including sorting and valid paging. Leaving a Performance list also releases its scope. A Performance request replaces any retained Breakdown scope while preserving the original list. Existing form guards still apply.
- Within the same applied report, an earlier import may renumber days, closes or episodes. Stage 2 matches points by period, trading date or exact close instant, and the set of Trade IDs. An episode must retain its contributors, peak, first decline, trough, depth, end and recovery status. A lost selection stays cleared across refreshes. Use Left/Right, Home/End or click a point to select again. Hover and modifier keys alone cannot re-enable Enter. Up/Down switch periods only when both series are plotted.
- After a journal change, a failed or cancelled reload keeps the last successful report and blocks opening Trades and Breakdown. **Retry** reloads the applied period and preserves draft edits. A successful reload clears the warning. Obsolete loads cannot publish over another request or mutate an inactive page.
- Back waits for the report before focusing the original period button, chart or episode picker. If the control is no longer available, focus moves to the drawdown chart or Refresh. A stale report offers Retry. Newer user input takes priority.

## Implementation

[Query](../src/PersonalTradingJournal.Application/Analytics/Performance/PerformanceQuery.cs), [calculation](../src/PersonalTradingJournal.Application/Analytics/Performance/PerformanceCalculator.cs) and [comparison](../src/PersonalTradingJournal.Application/Analytics/Performance/PerformanceComparison.cs) are independent of WPF. The [reader](../src/PersonalTradingJournal.Infrastructure/Analytics/PerformanceReader.cs) uses a single no-tracking statement for financial facts in both periods and the scoped open count. Two catalog reads supply display names. All full-report calculations run off the UI thread. There is no chart sampling cap, new persistent state, migration, import change or new dependency.

The [view](../src/PersonalTradingJournal.Desktop/Views/Performance/PerformanceView.xaml) reuses the shell, theme resources, calendar controls, Dashboard currency formatting and focus conventions. The existing single-series charts cannot overlay unequal active-day ranges or inspect one point per distinct close. The [WPF plot](../src/PersonalTradingJournal.Desktop/Views/Performance/PerformanceChart.cs) therefore reuses Dashboard's scale and tooltip positioning with a frozen geometry per series. Only drawing coordinates use floating point. The report retains decimal amounts and exact IDs.

### Large histories

The report keeps each distinct close, decimal value, timestamp and Trade ID. It formats labels and details separately on first use. All closes in a drawdown share the episode details, including the recovery close. The picker creates rows for the visible part of the list and reuses them as you scroll. **End** selects the final chart observation and **Enter** opens its contributors. The command checks the indexed object against the applied report, so an old point at the same position cannot open a replacement Trade.

Cancelling a load also interrupts the search for the start or end of a long episode. The previous successful report remains available. During refresh a binary search locates the selected observation or episode by date or instant before checking the exact contributors and boundaries. This avoids scanning every earlier point on the UI thread.

## Verification

### Currency menu and loading review

The [review](performance-review.md) covers the menu and loading changes through `1f20fbc`. The updated [navigation](../tests/PersonalTradingJournal.Desktop.Tests/Performance/PerformanceNavigationTests.cs) and [loading](../tests/PersonalTradingJournal.Desktop.Tests/Performance/PerformanceLoadingTests.cs) tests exercise menu dismissal, input during the fade, empty-report sizing and the accessible name of the empty state. All 37 Desktop Performance tests passed. Selected WPF frames were inspected in Light at 1280 DIP and Dark at 440 DIP. Manual shell and Narrator acceptance were pending at this stage.

On 21 December 2026 the Release build with SDK 10.0.303 completed with zero warnings and errors. The final [Release run](../scripts/Test-Release.ps1) exited 0. All five top-level TRX files matched the summary. Of 5,933 tests, **5,932 passed, 0 failed and 1 was skipped** under the existing [Rules quarantine](rules-view-quarantine.md). The passing totals were 167 exclusive WPF, 581 Domain, 1,070 Application, 1,720 Infrastructure and 2,394 parallel Desktop.

The sandbox run had 95 failures, including native input, user-protected storage and symbolic-link checks. All 95 passed on the interactive Windows desktop. A separate Breakdown table test reached its 30-second limit during that run. It passed alone and again in the final complete run. The build, test identities, timeouts and quarantine were unchanged across all three runs. A [follow-up investigation](breakdown-analytics.md#table-test-timing) reduced repeated work and moved the table test to the exclusive WPF stage.

Run on an interactive Windows desktop with the mouse and keyboard available to the tests.

```powershell
dotnet build PersonalTradingJournal.sln -c Release --no-restore -v:q
pwsh -File ./scripts/Test-Release.ps1 -ResultsDirectory TestResults/Performance-40-UI
```

### Release review of all five stages

The [implementation review](performance-review.md) covered the changes from `096154c` through `5ff9588`. Regression tests reproduced a relative-date preview mismatch after midnight, a different calendar year in Breakdown, unintended keyboard selections and a decimal overflow in the comparison. The corrected Desktop run passed all 94 focused tests. The large-history test also verifies the number of lookups needed to restore the final point and recovery episode.

The initial full Windows run found one additional failure among 5,926 tests. The Retry button used the Refresh command without the shared refresh style. All 12 resource tests passed after applying the style. Both full runs use the unchanged [Release script](../scripts/Test-Release.ps1) with PowerShell 7, .NET SDK 10.0.303 and a dedicated results directory.

```powershell
pwsh -File ./scripts/Test-Release.ps1 -ResultsDirectory TestResults/Performance-40
```

The corrected Release solution build had zero warnings and errors. On 20 December 2026 the full rerun exited with code 0. The five top-level TRX files agreed with the script summary. Five new test cases account for the difference in totals. The keyboard checks extend existing WPF cases.

| Partition | Passed | Failed | Skipped |
| --- | ---: | ---: | ---: |
| Exclusive WPF | 167 | 0 | 0 |
| Domain | 581 | 0 | 0 |
| Application | 1,070 | 0 | 0 |
| Infrastructure | 1,720 | 0 | 0 |
| Parallel Desktop | 2,392 | 0 | 1 |
| **Total** | **5,930** | **0** | **1** |

The only skip was the existing [Rules view quarantine](rules-view-quarantine.md). All Performance cases and the shared action-style check ran and passed. Manual shell and Narrator acceptance were pending at this stage.

### Original cross-build

The implementation started from clean develop `965d6db` on 11 December 2026. Checks used synthetic data on Linux with .NET SDK 10.0.302 and Windows targeting enabled. The Release solution cross-build finished with zero warnings and errors. EF reported no pending model change.

| Check | Result | Exit |
| --- | --- | --- |
| Focused Application | 20 passed, 0 failed or skipped | 0 |
| Focused SQLite | 1 passed, 0 failed or skipped. One observed read included 258 current Trades, a previous Trade and two scoped open positions. | 0 |
| Isolated .NET ViewModel harness | 8 passed, 0 failed or skipped. The harness linked the same ViewModel test source against the compiled Desktop library without loading WPF. | 0 |
| Domain full project | 581 passed, 0 failed or skipped | 0 |
| Application full project | 1,037 passed, 4 failed, 0 skipped | 1 |
| Infrastructure full project | 1,451 passed, 215 failed, 0 skipped | 1 |
| Focused Desktop via VSTest | Testhost could not start because Microsoft.WindowsDesktop.App 10 is unavailable | 1 |
| Unmodified complete Release gate | Incomplete. Exclusive WPF aborted before running tests. MSBuild could not create the local IPC socket for the parallel stage. | 1 |

Focused Application and SQLite cases are included in their project totals. A clean archive of the same commit produced the identical set of 4 Application and 215 Infrastructure failure names on this host. These include Windows filename cases and native filesystem operations. The comparison establishes reproducibility, without diagnosing all causes. The separate ViewModel harness reported platform compatibility warnings. No Windows test pass, quarantine result, visual acceptance or hosted CI result is inferred.

### PR 30 regression checks

On the original PR, two ViewModel tests reproduced the interrupted Apply and the episode selection changing on a second refresh. Five tied-close test cases also reproduced incorrect streak results. After the fixes, all 26 Performance calculation cases and nine isolated ViewModel cases passed on Linux. The Windows test suite also covers chart-point deletion, compact comparison rows and focus restoration during a delayed return from Trades.

### Stage 1 Windows checks

On 20 December 2026 the Release solution build with SDK 10.0.303 and existing restored packages completed with zero warnings and errors. The three filters below passed 26 Application, one SQLite and 19 Desktop cases. The additional `BreakdownDrillDownViewTests` case passed for the shared Trades banner. The [presentation tests](../tests/PersonalTradingJournal.Desktop.Tests/Performance/PerformancePresentationTests.cs) cover signed changes, counts, Gregorian dates, the repeated New York hour and evening closes opened in Trades.

The [render test](../tests/PersonalTradingJournal.Desktop.Tests/Performance/PerformanceViewTests.cs) checks a minimum contrast ratio of 4.5 to 1 for the generated card, comparison and Consistency text in both themes at three widths. At 1280 DIP it also changes the palette on the existing view. Before the fix the Expectancy label measured 1.39 to 1. Selected Light and Dark renders were inspected. The full Release gate and manual shell and Narrator checks were pending at this stage.

### Stage 2 Windows checks

The Release build with SDK 10.0.303 completed with zero warnings and errors. The three filters below passed 26 Application, one SQLite and 22 Desktop cases. The [navigation test](../tests/PersonalTradingJournal.Desktop.Tests/Performance/PerformanceNavigationTests.cs) exercises delayed Back, Retry, the two dated menu actions, clicks between observations, unequal series and a trough among 2,000 closes. The [render test](../tests/PersonalTradingJournal.Desktop.Tests/Performance/PerformanceViewTests.cs) checks renumbering and deletion across reloads. [ViewModel tests](../tests/PersonalTradingJournal.Desktop.Tests/Performance/PerformanceViewModelTests.cs) cover episode boundaries and cancellation with unapplied filters.

The shared focus helper also ran through four Breakdown cases. Three accessibility cases initially failed to capture input on Space in the sandbox. All four passed in the interactive Windows session with the same binaries. Full Release and manual Narrator acceptance were pending at this stage.

### Stage 3 Windows checks

The Release solution build with SDK 10.0.303 completed with zero warnings and errors. The three filters below passed 26 Application, one SQLite and 27 Desktop cases. The WPF tests cover both themes at three widths, compact rows at 440 DIP, changes to the applied comparison mode, empty and previous-only reports, and opening Trades from the deepest episode. Selected Light and Dark renders were inspected. Tests also cover a leap-year draft preview, resetting across midnight, incomplete coverage and groups of simultaneous closes. Full Release and manual shell and Narrator acceptance were pending at this stage.

### Stage 4 Windows checks

With SDK 10.0.303 the Release build passed with zero warnings and errors. The three filters below passed 26 Application, two SQLite and 31 Desktop cases. Three additional Breakdown and Dashboard view tests passed after the shared ComboBox template began honoring its items panel. The Performance navigation test opened a 1,000-episode picker, checked that the last row was initially unrealized and selected it. Tests also cover cancellation inside both boundary scans, inspecting closes out of order and rejecting a stale chart target.

The [history test](../tests/PersonalTradingJournal.Desktop.Tests/Performance/PerformanceHistoryTests.cs) uses a precomputed report, Windows Release, en-US and a 1280 × 1000 DIP Light view. Each period has 50,000 USD Trades one second apart. The alternating case has 25,000 recoveries. The ongoing case has one continuous decline. The last case repeats the alternating pattern in both periods. Each cell compares stage 3 (`4b9ed57`) with stage 4 using the same measurement code, one warm-up and the median of three runs per scenario.

| History | Presentation MiB | Preparation ms | First view ms | WPF alone ms | End + Enter ms |
| --- | ---: | ---: | ---: | ---: | ---: |
| Alternating | 108.94 → 7.64 | 650 → 47 | 840 → 310 | 241 → 266 | 3.586 → 0.165 |
| Ongoing | 62.34 → 5.73 | 263 → 20 | 459 → 241 | 207 → 226 | 3.753 → 0.123 |
| Both periods | 100.91 → 7.65 | 290 → 56 | 506 → 342 | 219 → 308 | 3.493 → 0.139 |

Presentation allocations use `GC.GetAllocatedBytesForCurrentThread` around the constructor. This excludes the calculator, WPF and peak process memory. The alternating case saved 93% against stage 3 and 91% against the original review's 87.90 MiB. The test enforces the review's 40% reduction threshold of 52.74 MiB. Timings are diagnostic. First view includes activation from the prepared report through the first offscreen bitmap. WPF alone includes view creation, binding, layout and rendering within that interval. Its medians were higher and varied across runs. End + Enter measures inspection through delivery of the exact Trade IDs to a callback. Actual shell startup and the Trades page are outside the measurement.

The separate [SQLite test](../tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Analytics/PerformanceReaderTests.cs) uses a migrated synthetic database. EF reader durations through materialization were 926 ms for alternating, 767 ms for ongoing and 1,401 ms for two periods. These medians exclude seeding, calculation and rendering. The first SQLite series overlapped other local work. No SQL speedup is claimed.

After building Release, run the following in a fresh PowerShell session to append three samples per scenario to `performance-sqlite.log` and `performance-wpf.log` in the respective test output folders. Without the timing flag SQLite uses 100 Trades per populated period and the Desktop test still checks the full allocation budget.

```powershell
$env:PTJ_PERFORMANCE_TIMINGS = '1'
dotnet test tests/PersonalTradingJournal.Infrastructure.Tests -c Release --no-build --no-restore --filter FullyQualifiedName~PerformanceReadsBothPeriodsWithDense
dotnet test tests/PersonalTradingJournal.Desktop.Tests -c Release --no-build --no-restore --filter FullyQualifiedName~PerformanceHistoryTests
Remove-Item Env:PTJ_PERFORMANCE_TIMINGS
```

### Stage 5 Windows checks

The Release build with SDK 10.0.303 passed with zero warnings and errors. The commands below passed 71 Application, three SQLite and 89 Desktop tests including Dashboard and Breakdown regressions. The [SQLite comparison](../tests/PersonalTradingJournal.Infrastructure.Tests/Persistence/Analytics/PerformanceReaderTests.cs) checked both periods, historical pricing currency, a DST boundary, Gross fallback and a new Trade after the first read. The [shell tests](../tests/PersonalTradingJournal.Desktop.Tests/Navigation/MainWindowPerformanceTests.cs) verified both Setup links, unapplied edits and reapplying the exact instrument in Breakdown. Selected Light and Dark renders were inspected at 440 and 1280 DIP. The complete Release gate and manual shell and Narrator checks were pending at this stage.

```powershell
dotnet test tests/PersonalTradingJournal.Application.Tests -c Release --no-build --no-restore --filter 'FullyQualifiedName~Analytics.PerformanceTests|FullyQualifiedName~DashboardMetricCalculatorTests'
dotnet test tests/PersonalTradingJournal.Infrastructure.Tests -c Release --no-build --no-restore --filter FullyQualifiedName~PerformanceReadsBothPeriods
dotnet test tests/PersonalTradingJournal.Desktop.Tests -c Release --no-build --no-restore --filter 'FullyQualifiedName~Tests.Performance.|FullyQualifiedName~PerformanceAndBreakdownReplaceScopes|FullyQualifiedName~DashboardLinkNavigatesDirectly|FullyQualifiedName~BreakdownViewModelTests|FullyQualifiedName~DashboardViewModelTests'
```

### Repeat on Windows

Use a normal interactive Windows session, PowerShell 7 and the pinned SDK. From the repository root run the following commands. The filter selects the new logic and compiled render cases separately from the required full gate.

```powershell
dotnet restore PersonalTradingJournal.sln
dotnet build PersonalTradingJournal.sln --configuration Release --no-restore
dotnet test tests/PersonalTradingJournal.Application.Tests -c Release --no-build --no-restore --filter FullyQualifiedName~Analytics.PerformanceTests
dotnet test tests/PersonalTradingJournal.Infrastructure.Tests -c Release --no-build --no-restore --filter FullyQualifiedName~PerformanceReadsBothPeriods
dotnet test tests/PersonalTradingJournal.Desktop.Tests -c Release --no-build --no-restore --filter 'FullyQualifiedName~Tests.Performance.|FullyQualifiedName~PerformanceAndBreakdownReplaceScopes'
dotnet ef migrations has-pending-model-changes --project src/PersonalTradingJournal.Infrastructure/PersonalTradingJournal.Infrastructure.csproj --context JournalDbContext --configuration Release --no-build
git diff --check
pwsh -File ./scripts/Test-Release.ps1 -ResultsDirectory TestResults
```

EF requires the repository-compatible dotnet-ef tool. The [Release runner](../scripts/Test-Release.ps1) remains unchanged, including the [existing Rules quarantine](rules-view-quarantine.md). Review all five top-level TRX files and the exit code. The [WPF test](../tests/PersonalTradingJournal.Desktop.Tests/Performance/PerformanceViewTests.cs) writes PNGs beneath the Desktop test output's `performance-renders` directory. No render was generated on Linux.

1. Inspect both themes at 1280 DIP / 96 DPI, 1024 DIP / 192 DPI and 440 DIP / 240 DPI. Check card wrapping, negative amounts, long reference names, chart legends, episode shading, compact table values and keyboard access. Also resize the actual shell to its minimum size.
2. In an isolated test journal compare the preset examples. Enter invalid dates, correct them and switch currency. Check earlier results retain their labels until a successful Apply. Switch comparison off and back on. Test empty, Gross, Mixed and incomplete cases.
3. Use mouse, keyboard and Narrator to inspect a point on each curve, a tied close and an ongoing episode. Verify exact IDs, button names, scope announcements and focus on return. Compare a same-day recovery with an initial loss across several dates.
4. Set an ordinary Trading Setup filter and sort order. Traverse Breakdown, Performance and Trades. Check replacement, form guards, Back and Exit. Edit or delete a contributor, import another Trade and refresh. Check the original list excludes new matches while the refreshed report reflects committed changes.
