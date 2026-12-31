# Personal Trading Journal

**Record your trades. Review your decisions. Refine your process.**

A Windows desktop trading journal that brings trade tracking, performance analytics, planning, and reflection into one local workspace.

[![CI](https://github.com/yovko93/Personal-Trading-Journal/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/yovko93/Personal-Trading-Journal/actions/workflows/ci.yml)
[![Status: In development](https://img.shields.io/badge/status-in_development-amber)](#project-status)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)](global.json)
[![Windows · WPF](https://img.shields.io/badge/platform-Windows_WPF-0078D4)](#quickstart)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)

[Quickstart](#quickstart) · [Features](#features) · [Documentation](#documentation) · [Report an issue](https://github.com/yovko93/Personal-Trading-Journal/issues)

## Table of Contents

- [About](#about)
- [Project Status](#project-status)
- [Features](#features)
- [Quickstart](#quickstart)
- [Data and Privacy](#data-and-privacy)
- [Architecture](#architecture)
- [Development and Testing](#development-and-testing)
- [Documentation](#documentation)
- [Contributing](#contributing)
- [License](#license)

## About

Personal Trading Journal helps individual traders connect their results with the decisions behind them. Capture executions, attach chart screenshots, organize setups and mistakes, prepare a trading plan, and review your progress over time.

The application stores your journal locally using SQLite. Core journaling and analytics work without a cloud account or an AI provider. Optional AI-assisted reviews extend the review workflow when you choose to use them.

The guiding principle is simple: **process quality and financial outcome are separate**. A profitable trade can break your rules, and a well-executed trade can lose. The journal keeps execution facts, review notes, and rule assessments distinct so you can evaluate both.

## Project Status

Accounts show cumulative payouts in the Account currency and deduct them from Current Balance. Status and Current Balance are vertically centered. The Actions heading is centered over the equal-height View and overflow controls at the right edge. The red Remove button in payout history asks for confirmation. See [Account payouts](docs/account-payouts.md) for persistence and verification.

**In development.** The repository contains a working desktop application with the features below. Release acceptance is still in progress.

| Area | Status |
| --- | --- |
| Desktop application | Windows WPF application targeting .NET 10; build and run from source. |
| Core workflows | Trade capture, CSV import, analytics, journaling, planning, reviews, and Notebook are implemented. |
| Verification | [Performance review and Release results](docs/performance-analytics.md#currency-menu-and-loading-review) · [Remaining Windows checks](docs/performance-analytics.md#repeat-on-windows) · [Earlier workspace verification](docs/trades-workspace.md#setup-filter-and-workspace-action-verification). |
| Performance | [Overview](docs/performance-analytics.md#overview) shows realized P&L, sample sizes and Net/Gross coverage. Use the arrows beside **Period** to move between ranges, or select the dates for shortcuts and two linked calendars. **Clear Filters** immediately restores all accounts and instruments, USD, this month through the current trading day and comparison with the previous period. Filters remain available during loading. Chart and report actions become interactive once the placeholders disappear. [Explain the change](docs/performance-analytics.md#explain-the-change) by Trade count and average result, check Avg R coverage or open either period in Breakdown by Setup. [Large histories](docs/performance-analytics.md#large-histories) retain every close. All five [review stages](docs/performance-review.md) are implemented. See [Windows interface and Narrator checks](docs/performance-analytics.md#windows-interface-and-narrator-checks) for earlier verification. |
| Deployment scope | Local Windows desktop application; web, multi-user, and cloud synchronization are not implemented. |

The CI badge tracks `main`; it does not certify every development change. The [Notebook input diagnosis](docs/ci117-notebook-retained-onset.md#interactive-follow-up-and-bounded-input-correction) records the controlled reproduction, bounded native-movement correction and passing verification. The original hosted first-hit trigger remains unknown. See also the [Calendar lifecycle correction](docs/ci115-calendar-and-notebook.md). Detailed historical evidence is retained in the [development history](docs/development-history.md), [menu-readiness guide](docs/ci-menu-readiness.md) and [Daily Review diagnosis](docs/ci-daily-review-acceptance.md).

**Trading Plan** starts a day with previous settings, a blank plan, or a copy of the previous plan. Choose **Opportunities** to set a bias, thesis and scenario directions. **Stand aside** keeps any earlier bias and thesis under **Saved market context**, collapsed by default. **Save Draft** locks the fields until you choose **Edit**. On a Ready plan, **Edit** starts a working draft. Daily Trading Principles apply across dates and accounts. **History** shows one plan per date and account scope. **Copy Forward** checks that the previewed plan is still current before creating a draft.

**Rules** keeps an ordered catalog of global trading principles. Search by rule or criterion. Clear the search to drag or use **Alt+Up/Down**. **Page titles** manages headings separately. Saving unchanged text preserves the revision linked to a Trading Plan. **Open rule** shows the current rule. **Back to Trading Plan** rechecks links and keeps your draft and selected revisions intact.

Use **Trade Details → Assess trade rules…** to review a saved trade or run its loss checks. Earlier daily assessments remain read-only in Review. See [Using Rules](docs/trading-rules.md#using-rules), [title write verification](docs/trading-rules.md#verifying-title-writes) and the [Rules review](docs/rules-review.md).

Setups no longer has Status or Activate/Deactivate actions. Every saved Setup is available to Trades and Notebook, including legacy inactive records; IDs, example images and historical links remain intact. Referenced deletion is blocked. See [Setup compatibility and verification](docs/trading-setups.md#setup-status-retirement-and-mistakes-geometry--5-december-2026).

## Features

**Trading dates and local time.** Calendar, Dashboard, Performance, Breakdown, Review, Journal and Trades use the same trading day. A close at or after 18:00 in New York counts toward the next date. Sunday evening belongs to Monday. Daily P&L, Best Day, Worst Day and period filters use that date. The Calendar **Today** button and blue marker follow the local Windows date, even when the trading date differs.

Trade and review timestamps follow the Windows time zone automatically, including daylight saving time. For example, 18:00 in New York usually appears as 01:00 the following day in Bulgaria. Changing the device zone changes the displayed time while the trading date stays fixed. Stored instants remain in UTC. Manual execution entry and broker imports keep their labeled source zones.

**All accounts** excludes inactive accounts from Dashboard, Calendar, Performance, Breakdown, Journal statistics and new Review analyses. Select an inactive account to see its own results. Reactivating it restores its history to the totals. Trades, journal history and saved reports stay available.

| Workflow | What you can do |
| --- | --- |
| **Trade tracking** | Record executions, optional Trade descriptions and Initial Risk. Edit Initial Risk in Trade Details for manual and imported Trades, or use the Trading Plan limit that was Ready at entry. Stage screenshots during manual creation and browse compact image cards. Open Setup and Mistake editors only when needed. Trade Details adapts its summary to keep full local timestamps readable on narrow windows. Scroll the page over execution data and use horizontal scrolling for extra columns on narrow windows. |
| **Trading Setups** | Search names and descriptions, distinguish legacy duplicates by ID, and edit chart examples and Timeframes together. **View trades** opens all Trades linked to the selected ID. **Analyze in Breakdown** selects that Setup among closed Trades in the report's account, instrument, period and currency. [Trading Setups guide](docs/trading-setups.md) · [Review and implementation](docs/trading-setups-review.md) |
| **Breakdown** | Compare closed Trades by Setup, instrument, direction, entry weekday or hour, account or holding time. **Instrument** keeps the chart visible even for one symbol. Choose currency and P&L basis in **More filters**, compare average trade or Avg R and open the exact contributors. On first load and **Refresh**, report actions become available once the placeholders disappear. Cancelling a refresh restores the previous report. **Apply** uses edits. **Refresh** retains the requested Setup even when it has no trades. **Retry** repeats the failed request and keeps later edits visible. [Breakdown guide](docs/breakdown-analytics.md#using-breakdown) |
| **Mistakes** | Search names and descriptions, see usage counts and open linked Trades with **View trades**. Return to your previous filters and page. Edit individual notes in Trade Details. **Delete** checks current usage and offers to show linked Trades. The catalog protects drafts and prevents deletion of linked or changed entries. [Mistakes guide](docs/trades-workspace.md#mistakes-and-trade-notes) · [Review and implementation](docs/mistakes-review.md) |
| **CSV import** | Preview and confirm Tradovate matched fills and TopstepX Trades exports. Matching Tradovate Fills and Cash History verify costs and Net, including safe enrichment of unedited Performance imports. |
| **Analytics** | Dashboard highlights the best and worst closed Trades for the selected account, dates and currency, with entry, exit and position details. Avg R shows the average of verified Net P&L divided by Initial Risk per closed Trade, with coverage. On first load and refresh, Dashboard placeholders fade away as the cards appear in sequence. Figures count up and charts draw over 1.2 seconds. Both P&L charts open at the latest date in the selected range on load and refresh. With Windows animation effects turned off, it displays the final result immediately. Its Setup summary opens Breakdown with the same account, dates and currency. Use Performance for period comparisons and realized drawdown. Performance uses trading dates and shows Net/Gross coverage for one historical currency. Type a currency code or use the arrow to open and close the list without changing the code. Calendar opens with color-accented clocks for Bulgaria, New York, Tokyo and London. Each has a flag behind its name and a 24-hour digital time inside the analog dial. On first load and manual refresh, Calendar reveals the clocks, monthly summary and dates in sequence. Navigation and filters stay visible, and trading figures show their actual values. Calendar dates fade in at their final positions. Clicking a partly visible date opens it and preserves your scroll position when you close it. Select the month name to jump through history, or use arrow keys to move by day or week. Filter for trading days without a completed journal. Open a date for daily P&L, the performance chart, Day Journal, and its Trades. Chart tooltips show the local closing time and UTC offset. |
| **Daily journal** | [Navigate by trading date](docs/daily-journal.md#journal-15), write in General journal or an Account, and [compare the trading session with the New York calendar day](docs/daily-journal.md#journal-16). Open [Trade Details](docs/daily-journal.md#trade-details) to see times to the second and whole-number entry and exit averages. Return to the same draft and scroll position. Journal and Calendar share draft auto-save, templates, [previous session focus and recovery](docs/daily-journal.md#journal-13). [Search history](docs/daily-journal.md#journal-12) with Ctrl+F. **[Journal 1.1](docs/daily-journal.md#journal-11) permanently removes earlier edits on upgrade and keeps the latest entry.** Existing backups and saved analyses remain unchanged. |
| **Planning** | Prepare a compact session plan, edit global daily principles, link trading rules and revisit a saved plan by date. Historical Playbook content is available through portable export and complete backup. |
| **Review** | Choose **Week** or **Month** in **Analysis → Review**. Check mistakes and select **Closed trades** to open those trades. Expand [Details](docs/period-reviews.md#reading-the-overview) for **Results**, **Rules** and **Plans**. Your [personal focus](docs/period-reviews.md#personal-goals) appears above the next week’s or month’s results for the same account. AI reports show brief highlights and a numbered action plan. Find earlier reports under [Saved reports → All reports](docs/period-reviews.md#find-a-saved-report). In [Journal → Day review](docs/daily-review.md), see net P&L by currency and up to four color-coded AI highlights. Expand **Key details** for cited trades and other linked records. |
| **Notebook** | Create and reopen linked notes from Trade Details or Trading Setup. Save or cancel an open Trade form, screenshot or Setup draft before opening a linked note. The trade picker lists recent entries first. Use **Copy ID** for linked records and **Save as new note** to recover a draft when the original is missing or read-only. Search highlights matches in titles and text. On narrow screens, press **Enter** to see results, then click a result or press **Enter** on the selected row to open it. The **+N** menu shows additional selected tags. Autosave updates the list in place and keeps the editor, caret and undo history intact. Refresh and autosave retain loaded pages and the selection while it matches the filters. |
| **Data management** | Create complete backups, validate and restore compatible archives, and export data as JSON or CSV. |
| **Reference data** | Instruments show Tick Value with its currency (for example, `5.00 USD`), left-aligned data columns, a centered Actions heading, right-aligned row buttons and narrow-window horizontal scrolling. Edit is in the row menu. Add defaults to editable USD; Edit retains the saved currency. Three-dot menus toggle open/closed; shared buttons have theme-aware hover highlights. |
| **Appearance** | Choose System, Light, or Dark themes, with the Bull and Bear Trading Journal artwork, a distinct emerald sidebar header, and matching Windows application icons. |

Close, View, Edit, Remove and Cancel now share theme-aware semantic styles across workspaces, dialogs and menus. See [semantic actions](docs/semantic-actions.md) for verification and remaining live checks.

Dropdown and section arrows point right when closed and down when open. Refresh buttons share a blue style across the app. In Calendar, Refresh sits beside Today. Three-dot menu triggers share a muted teal treatment in Light and Dark themes, with consistent hover, pressed, focus and disabled states. See [Overflow menu triggers](docs/desktop-ui.md#overflow-menu-triggers).

Analytics preserve currency boundaries and expose missing costs or incomplete evidence. Each view documents its Gross/Net policy; unavailable values are not silently treated as zero.

Manual Trade entry exposes named Account, Instrument, position and execution inputs to assistive technology.

| Trades acceptance | Evidence |
| --- | --- |
| Live in a synthetic journal | Checked entry-field names, saved Description, snapshot-based P/L and Setup save/cancel feedback. |
| Automated | Checked five-second feedback expiry, screenshot staging, execution scrolling, row alignment and Light/Dark narrow layouts. |
| Pending | Native picker and card walkthrough, physical mouse and high-DPI inspection, full keyboard and screen-reader coverage, and matching hosted CI. See the [detailed acceptance matrix](docs/trades-workspace.md#acceptance-on-18-november-2026). |

Imported Trades support Description-only editing. Trades displays Gross and Net P&L to two decimals and uses distinct colors for Setup, Mistake and Screenshot actions. See [imported descriptions and verification](docs/trades-workspace.md#imported-descriptions-and-trades-presentation).

Filter Trades by Account, Instrument, Trading Setup, Mistake, Direction, Status, closing period and Profit/Loss. The list and details show elapsed Duration and R-Multiple (verified Net divided by Initial Risk). Use **Columns** to choose which values to display and save the layout locally. New Setups appear in this filter when you return to Trades. Renaming a selected Setup keeps it selected. You can also find Trades with no Setup assigned. Select **Size** to sort all matching Trades by peak position quantity. Trades keeps the requested order across filter changes, data refreshes and a missing anchor date. Saving Initial Risk updates R-Multiple in the list and details immediately. If a refresh fails after a risk or Mistake change, Trades retries when you return. Trade Details shows Size alongside Open Qty. Entry and Exit display average execution prices to two decimal places. Periods follow Calendar’s 18:00 New York cutoff. Profit/Loss uses verified Net when available and labels Gross-based estimates. Breakdown and Performance pause these filters while showing their original contributors. Performance opens the exact Trades behind each period, day, close or recovery episode.

See the [Trades workspace guide](docs/trades-workspace.md) for screenshot staging, association retirement, migration and current verification. Saved immutable reviews and historical Rule assessments remain readable.

See [Instruments and action-menu verification](docs/instruments-ui.md) for menu coverage, Light/Dark layout checks, and the distinction between automated native input, rendered previews and pending live visual inspection. The [Notebook post-close hover investigation](docs/ci-menu-readiness.md#post-close-hover-precondition--8-november-2026) records the controlled native reproduction and explicit pointer preconditions; the original unrequested cursor movement remains unattributed.

The selected Bull and Bear artwork uses the supplied PNG unchanged and a generated ten-resolution Windows ICO. The approved emerald sidebar layout is preserved. Its Release build, 40 focused header/theme checks, inspected renders at 100% and 250%, and built/published EXE icon inspections pass. Native visual acceptance remains pending. See [Application Branding](docs/application-branding.md) for current results and [Release lifecycle investigation](docs/release-gate-lifecycle.md) for earlier complete-gate evidence.

The [Calendar day dialog](docs/trading-calendar.md#selected-day-read-path-and-modal-m134-and-refinements) shows the date, P&L summary, performance chart, Day Journal and Trades table with **View** actions.

## Quickstart

### Prerequisites

- **Windows** with desktop support for WPF.
- **.NET SDK 10.0.302**, or a compatible later patch in the same SDK feature band, as specified in [global.json](global.json).
- **Git** to clone the repository.
- **PowerShell 7** for the complete test script.

No separate database server is required. Package restore needs access to NuGet.

### 1. Clone and build

Run these commands in PowerShell:

```powershell
git clone https://github.com/yovko93/Personal-Trading-Journal.git
Set-Location Personal-Trading-Journal

dotnet restore PersonalTradingJournal.sln
dotnet build PersonalTradingJournal.sln --configuration Release --no-restore
```

### 2. Launch the application

```powershell
dotnet run --project src/PersonalTradingJournal.Desktop/PersonalTradingJournal.Desktop.csproj --configuration Release --no-build
```

On startup, the app creates its local data directories and applies database migrations automatically. The default database is `%LOCALAPPDATA%\PersonalTradingJournal\journal.db`.

### 3. Create your first journal entries

1. Open **Accounts** and create a trading account.
2. Open **Instruments** and configure the instruments you trade, including their pricing and currency.
3. Add a trade in **Trades**, or open **Import** to preview a supported CSV export before confirming it.
4. Explore **Dashboard** and **Calendar**, then add your observations in **Journal**.
5. Build your preparation and review routine with **Trading Plan**, **Rules**, and **Notebook**.

### Tradovate and TopstepX desktop import

Import supports two distinct formats: [Tradovate matched fills](docs/tradovate-csv-import.md) and [TopstepX Trades exports](docs/topstep-csv-import.md). Select the appropriate account and review the preview before confirming. Tradovate reconstructs trades from matched fills; each supported TopstepX row represents one journal trade.

Tradovate checks each matched pair belongs to one trade and compares Performance P&L with calculated Gross for USD instruments. A mismatch blocks confirmation. For other currencies the preview warns that the amounts cannot be compared. Contract matching ignores letter case and preserves the expiry and case-sensitive fill IDs. Review the selected account again if its details change.

When the file includes existing trades, review the file totals and the new trades separately. Expand a trade to see fill prices and times in UTC and New York (`HH:mm:ss`). Candidate prices and P&L amounts display two decimals. Calculations and storage keep the original precision. Confirmation shows the account, filenames, profit and loss for new trades, and any cost updates. Filters only change the view. A complete replay finishes without confirmation. Conflicts block the batch, and changes since review require another preview. Avoid importing the same activity from both providers into one account.

A completed import shows a single message and the trade counts. Use **Cancel operation** to stop work in progress or clear a review, including a duplicate-only preview. Saved trades stay unchanged. **Import history** shows up to five imports per page, the total across all accounts and links to imported or cost-updated trades. History starts with the [import history migration](docs/backup-restore.md#import-history). Forgetting an entry keeps the trades and duplicate checks intact. Deleting the account removes its history.

Both formats offer quarterly MNQ and MES creation proposals. Verified Tradovate Fills can resolve the repeated hour in Sofia. See the [Imports review and plan](docs/imports-review.md) and [local benchmark](docs/imports-performance.md).

Import refreshes accounts when you return. If the destination changed or was removed before preview, review the refreshed list and rebuild the preview with the same files. When Tradovate Fills and Cash History agree on an External Account ID, Import selects the sole matching USD account. If several accounts share the ID, choose one manually. [How account selection works](docs/import-account-picker.md).

For verified Tradovate Net P/L, select the Performance CSV, then its **Fills** and **Cash History** exports. If the USD account has no External Account ID, review the ID detected in both files and choose **Link account**. Confirming saves the ID immediately. Preview and confirm the trades separately. An existing ID must match both exports exactly. Cash History accepts [quoted thousands separators](docs/tradovate-csv-import.md#checks-before-confirmation) in Delta and Amount, so you can use the original export. Verified Fills may use Europe/Sofia or a consistent UTC+02:00 display, including a single season. Every Performance fill ID must match. Extra fills may be excluded only on dates with no Performance or Cash History activity and no ambiguous positions. The preview and confirmation identify the excluded fills and their Fills-column commissions. Verified Trades use the exact UTC timestamps from the matched fills. Preview shows New York time and Calendar shows local time for the same instants. A conflicting timestamp on an existing Trade blocks verified import before confirmation. Review Gross, allocated commissions and Trade Net before confirmation. A contractless **Manual Adjustment** or validated opening **Fund Transaction** appears separately with total cash movement. Neither is added to Trade results or Account Current Balance. Opening funding must precede trading and reconcile from zero through every cash balance; it never duplicates starting capital. Matched Fills UTC instants resolve same-second ordering before verified reconstruction, while unresolved ties and Performance-only ambiguity remain blocked. Each matched fill is charged once, including split allocations. Replaying the same evidence is idempotent; conflicting known costs or edited historical Trades block enrichment. Performance-only imports retain unknown costs. See the [opening funding and exact-order verification](docs/tradovate-verified-costs.md#opening-funding-and-subsecond-ordering).

A separately reviewed timestamp repair command provides a dry-run diff and transactional repair with a verified complete backup for diagnosed historical Tradovate clock conflicts. See the [timestamp repair workflow](docs/tradovate-verified-costs.md#explicit-timestamp-repair).

The Tradovate source panel shows each supporting filename and its status. Select **Build Preview** to reconcile the three exports for the selected Account. Both rows show **Verified** when that preview succeeds. **Use Performance only** clears the supporting files and returns to the unknown-cost workflow. See the [Tradovate source panel guide](docs/tradovate-csv-import.md#source-panel).

Shared limits are 16 MiB per source file, 64 KiB for header detection, 50,000 CSV records including headers and blank records, 32 fields per record, 4,096 decoded UTF-16 code units per field, and 16,384 raw UTF-16 code units per record. Oversized files are rejected without truncation; export a smaller date range and rebuild the preview.

### Optional: use a separate trial profile

To explore the app without using your default journal, launch it with an absolute, separate data root:

```powershell
$trialRoot = Join-Path $env:TEMP 'PersonalTradingJournal-Trial'
dotnet run --project src/PersonalTradingJournal.Desktop/PersonalTradingJournal.Desktop.csproj --configuration Release --no-build -- --isolated-data-root "$trialRoot"
```

This profile stores journal data under `$trialRoot\PersonalTradingJournal` and keeps credentials separate from your normal profile. Reusing the same path reopens that trial journal.

## Data and Privacy

- **Local storage:** the database, settings, images, logs, and backups live under `%LOCALAPPDATA%\PersonalTradingJournal` by default.
- **Optional AI** — Review shows how many trade examples, journal entries and drafts the prompt includes from each period. Inspect it before copying it to ChatGPT. Paste, validate and save the response in Review. **Clear local copy** removes the unencrypted working copy while keeping the report. Deleting a report also removes its matching working copy. See the [review guide](docs/period-reviews.md#ai-analysis-in-review).
- **Groq daily reviews** — The app [checks the complete request locally](docs/daily-review.md#groq-input-limit). If it exceeds the input limit, the app sends nothing and keeps all evidence intact.
- **Credentials:** saved provider keys use Windows DPAPI for the current user and live separately under `%LOCALAPPDATA%\PersonalTradingJournal.Secrets`. They are excluded from journal backups and exports.
- **Backups and exports:** archives and exports are unencrypted and may include sensitive historical journal content. Complete backups include supported image assets; JSON/CSV exports are not restore inputs. Restore currently requires a compatible current-schema archive.

See [Backup and Restore](docs/backup-restore.md) for archive compatibility, included data, and recovery behavior.

## Architecture

The solution separates trading rules and use cases from storage and presentation:

| Project | Responsibility |
| --- | --- |
| `PersonalTradingJournal.Domain` | Trade lifecycle, execution-derived economics, entities, and business rules. |
| `PersonalTradingJournal.Application` | Use cases, analytics, validation, and interfaces to external concerns. |
| `PersonalTradingJournal.Infrastructure` | EF Core/SQLite persistence, file storage, imports, backups, and provider adapters. |
| `PersonalTradingJournal.Desktop` | WPF presentation, MVVM, navigation, themes, and application composition. |
| `PersonalTradingJournal.Contracts` | Boundary contracts kept separate from UI and persistence implementations. |

The stack uses **C# / .NET 10**, **WPF**, **CommunityToolkit.Mvvm**, **EF Core with SQLite**, **Serilog**, and **xUnit**. Package versions are managed centrally in [Directory.Packages.props](Directory.Packages.props).

```text
src/        Application projects
tests/      Domain, Application, Infrastructure, and Desktop tests
docs/       Feature guides, architecture, and verification records
scripts/    Release test runner and performance measurements
.github/    Windows CI workflow
```

See [Architecture](docs/architecture.md) and [Domain Model](docs/domain-model.md) for design decisions and extension boundaries.

## Development and Testing

From the repository root, run the same Release build and test sequence used by CI:

```powershell
dotnet restore PersonalTradingJournal.sln
dotnet build PersonalTradingJournal.sln --configuration Release --no-restore
pwsh -File ./scripts/Test-Release.ps1 -ResultsDirectory TestResults
```

The test runner executes exclusive WPF tests first, including the Tradovate import preview and the [Breakdown table render test](docs/breakdown-analytics.md#table-test-timing), then runs the remaining tests in parallel. CI allows 35 minutes for both stages together. It writes timestamped results, diagnostics and a summary under `TestResults/`. Desktop tests require an interactive Windows desktop. Manual application checks remain separate.

In the default `TestResults/` folder, the runner keeps the three most recent eligible Release runs. A complete summary lists Desktop in the exclusive stage and all four test projects in parallel, even when tests fail. Incomplete runs and runs with extra top-level material, links or unexpected file types are preserved separately and do not count toward the three.

Runs under `TestResults/` or `artifacts/` trigger cleanup in both trees. For nested Release runs (including runs directly in `artifacts/`), cleanup keeps the three newest completed runs across both trees intact. In older completed runs it removes only stage logs, testhost dumps, known timing files and generated render or evidence images. All nested TRX reports and summaries stay in place. Incomplete runs and folders with extra top-level material are skipped.

Nested diagnostics and standalone files must be more than three days (72 hours) old by both creation and modification time. Standalone cleanup follows these rules.

- In `TestResults/` and `artifacts/`, it removes logs, TRX reports and compiled files from .NET projects’ Debug and Release output folders.
- In `TestResults/`, it also removes dumps, images in render or evidence folders and verified `ci<number>.zip` test archives.
- In `artifacts/`, it also removes known timing logs and generated Light/Dark UI images with size and DPI in the filename. It preserves archives, published builds, journal data, runtime and tool folders, and skips filesystem links.

Keep permanent evidence in `TestResults/manual/`, `artifacts/manual/` or outside these trees. Manual folders and results outside these trees do not trigger cleanup. Preview both folders with `pwsh -File ./scripts/Remove-OldReleaseResults.ps1 -WhatIf`. Run `pwsh -File ./scripts/Test-ReleaseCleanup.ps1` to check retention using temporary files.

The gate rejects failures and skipped tests. The [previously quarantined Rules-view test](docs/rules-view-quarantine.md) runs in an isolated process.

[GitHub Actions](.github/workflows/ci.yml) runs on Windows for pushes to `main` and pull requests targeting `main` or `develop`. Download the `windows-test-results` artifact from the workflow run for test reports and native WPF diagnostics, including after a failed test step. See [WPF test diagnostics](docs/ci-wpf-tests.md) and [SQLite test lifetimes](docs/sqlite-test-lifetimes.md) when investigating failures.

## Documentation

| Topic | Guides |
| --- | --- |
| Trades and imports | [Domain model](docs/domain-model.md) · [Tradovate](docs/tradovate-csv-import.md) · [TopstepX](docs/topstep-csv-import.md) |
| Analytics | [Performance](docs/performance-analytics.md) · [Dashboard](docs/dashboard-analytics.md) · [Calendar](docs/trading-calendar.md) · [Breakdown](docs/breakdown-analytics.md) · [Breakdown review and implementation](docs/breakdown-review.md) |
| Journaling and reviews | [Daily Journal](docs/daily-journal.md) · [Day review](docs/daily-review.md) · [Week and Month](docs/period-reviews.md) · [Notebook](docs/notebook.md) · [Review design and verification (Bulgarian)](docs/review-redesign.md) |
| Planning | [Trading Plan](docs/trading-plan.md#using-trading-plan) · [Review and mockups (BG)](docs/trading-plan-review.md) · [Trading Rules](docs/trading-rules.md) · [Historical Playbook archive](docs/playbook.md) |
| Storage and recovery | [Persistence](docs/persistence.md) · [Backup and Restore](docs/backup-restore.md) |
| Engineering | [Architecture](docs/architecture.md) · [Desktop UI](docs/desktop-ui.md) · [WPF tests](docs/ci-wpf-tests.md) · [SQLite tests](docs/sqlite-test-lifetimes.md) |
| Visual identity | [Application Branding](docs/application-branding.md) |
| Project history | [Milestones and verification records](docs/development-history.md) |

Feature guides include dated implementation and acceptance notes. Read their current behavior sections alongside the historical entries.

## Contributing

Bug reports, usability feedback, documentation improvements, and focused pull requests are welcome.

1. [Open an issue](https://github.com/yovko93/Personal-Trading-Journal/issues) with reproduction steps, expected behavior, and relevant environment details. Use sanitized examples for trade data and logs.
2. Keep changes focused and follow the [architecture boundaries](docs/architecture.md).
3. Add or update tests when behavior changes, and run the Release checks above.
4. After any major or important change, update this README in the same pull request. Keep the overview, status, features, and setup instructions accurate; place detailed milestone and verification notes in `docs/`.
5. Update the relevant feature guide and describe validation and any remaining limitations in your pull request. See [Repository Instructions](AGENTS.md) for the README maintenance rule.

## License

Licensed under the [MIT License](LICENSE). Copyright © 2026 Yovko Garkov.
