# Tradovate CSV Import

## Checks before confirmation

When replaying Performance alone after a verified import, the importer compares each whole-second timestamp with the UTC second of the saved fill. A matching replay keeps the original subsecond timestamps, costs and history. A different UTC second or a disagreement between two precise timestamps still blocks the import.

- Select Performance alone or provide both supporting files. With one missing, select the indicated export or choose **Use Performance only**. A unique matching USD account is preselected once both supporting files agree on the ID. If several accounts share the ID, select one manually.
- If the account has no External Account ID, check the ID detected in Fills and Cash History. Choose [**Link account**](import-account-picker.md#linking-a-tradovate-account) to save the ID, then **Build Preview**. Linking does not import any trades.
- **To add** includes only new trades. When the file includes existing trades, **File** also shows the full totals. **New** adds a trade. **Duplicate** skips a matching trade. **Enrich** fills unknown costs on an eligible saved trade. Its amount is the additional cost, separate from new-trade totals. A **Conflict** blocks the entire batch. The review starts with conflicts and keeps all rows available through filters and pages of 20.
- Expand a trade for record numbers, execution prices, verified commissions and times in UTC and New York (`HH:mm:ss`). Candidate prices, Source P&L, Gross, Costs, Net and commissions display two decimals. The candidate shows the gross difference only for a mismatch. Matching and storage retain the original precision.
- **Import Trades** shows the account, filenames and new trades. Profit and loss sum winning and losing trades separately, after costs when verified and before costs otherwise. Cost updates and skipped duplicates are listed separately. Changing filters never changes the import. Complete replays need no confirmation. The result shows one message above the counts. Open **Import history** to revisit the trades.
- **Import history** lists confirmed changes, including cost-only updates, five per page. The footer shows the total across accounts. Its [fingerprints](backup-restore.md#import-history) describe prepared data. **Forget import** keeps the saved trades and their duplicate identities.
- The store repeats the review against current records in the write transaction. A change to the expected actions, saved trade identities, cost amounts or cross-provider warning requires another review. The warning looks for other-provider activity in this account and never infers cross-provider duplicates.
- With validated Fills, UTC determines the order of whole-second groups and constrains allocation within each group. Equal instants still require one feasible outcome. A backward step in Cash History requires continuous balances, a single rollback that day, ambiguous Sofia times on both sides and matching Fills across the offset change. A fixed UTC+02:00 display cannot justify a backward step.

- Use an unmodified export. Cash History accepts ungrouped amounts and quoted values such as `"12,345.67"` or `"-1,234.56"` in `Delta` and `Amount`. A grouped value needs a decimal point, a fractional part and three digits after each thousands separator. Ambiguous values such as `"1,23"` and `"1,234"` are rejected. The opening funding and running balance checks still apply.
- Performance P&L accepts the documented dollar syntax, including correctly grouped thousands. Other Performance numbers and Fills numbers use an optional leading sign and a decimal point without grouping. Values that would silently round are rejected. Performance contract symbols are limited to 64 characters and fill IDs to 128.
- A matched row must belong to exactly one Trade. `MATCHED_PAIR_CONFLICT` identifies records that cannot be assigned safely. Export the complete period and verify the matched lots. A valid reversal may still share a fill across two Trades.
- The preview shows source P&L and calculated Gross for each Trade. For USD Instruments it also shows Gross minus source. A nonzero difference blocks confirmation with `SOURCE_GROSS_MISMATCH`. Check the export, tick size and tick value. For other Instrument currencies, `PNL_CURRENCY_UNVERIFIED` warns that no comparison is possible. The app performs no FX conversion.
- With verified Fills and Cash History each candidate also shows allocated costs and Net. Clearing or replacing a supporting file restores the Performance analysis, including any unresolved ordering diagnostics.
- The confirmation uses the reviewed in-memory data, including the selected cost mode. Reselect any files edited on disk. A change to the selected Account's name, type, provider, external ID, currency or activity requires another review. The app checks these fields again in the write transaction.
- If a refresh fails after a successful import, reopen the affected view to see the saved changes. Cancellation before commit discards the transaction. A completed commit still refreshes dependent data if Import has since been closed.

## Verified costs and Net P/L

### Account selection

Returning from Accounts to Import refreshes the list. Inactive accounts remain labeled and selectable. Changing accounts invalidates the preview. See the [account picker guide](import-account-picker.md) for automatic matches and manual selection.

### Source panel

Fills and Cash History each have a **Select** or **Replace** action, a wrapping filename, and a text status. A parsed file stays **Pending** until the other export and Account are available and **Build Preview** reconciles all three exports for that Account. A green check and **Verified** appear together on both supporting rows after a successful preview.

A malformed file retains its filename and shows a replacement error. An Account mismatch or other reconciliation error marks both rows and shows the reason below the source panel. Changing the Account or replacing an export clears verification immediately. **Use Performance only** clears both supporting selections and their statuses so you can build an unknown-cost preview.

Performance, Fills, Cash History, and the fallback use teal, blue, purple, and amber respectively in Light and Dark themes. Button labels and live status announcements identify each source and describe its state.

The optional three-file workflow now accepts matching **Performance**, **Fills** and **Cash History** exports. Select Performance as the main CSV, choose the exact Account, select both supporting exports, then build the preview. Gross, costs and Net are shown before explicit confirmation. The Account external ID and USD currency must match the source. Full fill quantities, source facts, daily cash charges and Gross, and running cash balances are reconciled. Cash Trade Paired entries are evidence, never additional Trades or additional P/L.

**Manual Adjustment** is an account-level Cash History movement. Its Contract is empty. The preview and confirmation show the signed adjustment total and total cash movement separately from Trade Net. For the October exports, Trade Net is **1,370.88 USD** and the **−517.00 USD** adjustment brings total cash movement to **853.88 USD**. Confirmation posts only verified Trade costs. Account Current Balance has no broker cash-adjustment ledger and excludes this movement. An unknown movement (for example, `Transfer`) identifies itself in the Cash History source error and blocks verified confirmation.

**Fund Transaction** currently supports one positive, whole-cent, contractless opening funding entry. Its transaction ID must be unique and nonblank; its Account and currency must match. It must be the first cash entry, show a zero balance before funding, and precede every fill and other cash transaction. Its date must agree with its displayed timestamp, and the complete cash sequence must be chronological with continuous running balances. Later funding, withdrawals, duplicate funding, unexplained balances and unknown movement types stay blocked. Preview and confirmation identify the funding transaction, timestamp, amount, total cash movement and ending cash balance. Funding never becomes Trade Gross/Net, commission, execution cost or payout. It does not update Account starting capital or Current Balance; configure starting capital separately to avoid counting it twice.

When Performance reports both sides in the same displayed second, select Fills and Cash History and build the verified preview even if Performance-only analysis is ambiguous. Reconstruction first validates exact Fill ID, side, complete matched quantity, price, Contract, display second and the file-wide display clock. Matched Fills `_timestamp` instants constrain the existing matched-lot order search. Exact times do not override conflicting lot evidence, and equal instants that permit different Trade boundaries or direction remain blocked. Clearing the supporting sources discards this ordering evidence and restores Performance-only ambiguity protection. Existing Trades are not timestamp-rewritten or regrouped; the existing identity, timestamp, cost and manual-edit conflicts still block writes. See [December verification](tradovate-verified-costs.md#opening-funding-and-subsecond-ordering).

Verified imports match the Performance buy/sell fill IDs to Fills and use each fill’s exact `_timestamp` in UTC. Preview shows New York times derived from those instants. Calendar uses the closing instant and its existing 18:00 New York cutoff. The verified preview identifies the Fills display convention. Every display time must agree to the second with the exact UTC field under one convention for the whole file. It can agree with Europe/Sofia or with fixed UTC+02:00 across one season or several. Mixed or contradictory rows block verification. If both conventions fit, the preview reports agreement with Europe/Sofia. Performance-only preview identifies its Europe/Sofia assumption.

Fills must include every Performance ID exactly once. An unreferenced fill can be excluded only if both its trading and display dates are absent from the supplied Performance and Cash History activity. Excluded fills must net to zero quantity for each contract on each trading date. Any overlap with a reported position in the same contract blocks verification. The full exports still undergo Account, clock, and source validation. Cash History Gross and commissions must reconcile to the reported Trades and their matched fills.

Preview and confirmation identify each excluded date, fill count, and Fills-column commission. The September files verify **769.18 USD** Net for **24 reported closed Trades**. The 40 fills from September 22 and their **85.28 USD** in Fills-column commissions are excluded from Trade and cash reconciliation totals. See the [September read-only verification](tradovate-verified-costs.md#september-reporting-mismatch).

If an existing Trade’s saved fill timestamp conflicts with Fills UTC, verified preview stops before confirmation. Review the saved Trade and its fill evidence in an isolated backup before choosing any separate data correction. This import offers no automatic timestamp rewrite or replacement. Legacy records saved to the correct whole second can still receive verified costs while keeping their stored precision. Exact verified replay makes no changes. See the [October evidence and tests](tradovate-verified-costs.md#october-timestamp-correction).

Each matching fill's commission is allocated once, in exact decimal cents, across its matched Trade allocations. Unedited Performance imports with unknown costs can be enriched atomically without new Trades; conflicting known costs and modified executions are preserved and block the write. Exact replay makes no changes. The usual committed-data notification refreshes Account balances and analytics after new imports or cost-only updates. No schema migration is required; execution costs and derived browse projections use their existing persistence and backup/export paths.

If supporting files are missing, malformed or inconsistent, verified confirmation is blocked. **Use Performance only** explicitly clears supporting evidence and retains the established unknown-cost import behavior. Selecting a new main file clears all supporting sources. Parsed supporting snapshots are retained only in memory for that workflow, revalidated at write time, and never stored as raw CSV.

See [verified-cost contract, source reconciliation, tests and limitations](tradovate-verified-costs.md). The M10 sections below describe the original Performance-only path unless explicitly stated otherwise. Historical verification totals remain historical.

### Source panel verification

The Release build finished with zero warnings and errors. All 73 focused Desktop import tests passed, including ViewModel and compiled WPF coverage for pending, verified, invalid, Account mismatch, replacement, and clearing. The compiled checks covered four distinct button colors, text contrast of at least 4.5:1 in the resting and hover treatments, and automation names and live-region settings. The bound preview test used synthetic exports and temporary storage.

Light and Dark offscreen renders were inspected at 960 DIP/96 DPI and 360 DIP/240 DPI. Verified and invalid renders and the focused TRX are in `TestResults/TradovateSourcePanel`. An initial render test inherited the host DPI in late-created WPF templates. The fixture now applies the synthetic DPI after creating those templates and checks the result on the panel. Live hover, keyboard focus, and screen-reader speech remain unverified.

The complete Release gate `release-20261112-122751-869a785da96440818d324c08d8a34bfa` exited 0 with **5,601 passed, 0 failed, and 1 skipped**. The totals include 151 exclusive WPF, 602 Domain, 1,052 Application, 1,646 Infrastructure, and 2,150 parallel Desktop passes. The sole skip is the existing [Rules-view quarantine](rules-view-quarantine.md). The console log is in `TestResults/TradovateSourcePanel/release.log`.

## Bound WPF preview failure — 2026-10-09

The reported generic preview error was reproduced with the supplied 342-row, 13-column export in an isolated migrated SQLite database and the actual compiled `ImportView`. No production journal was opened, the source file was read without modification, and the full CSV is not a repository fixture.

**Proven cause:** parsing, reconstruction, Instrument resolution, Account preparation and preview projection all succeeded. Publishing `PreviewSummary` on the WPF dispatcher synchronously evaluated the period-start/end bindings. Those values already carry their New York offset. `TradingTimestampConverter.Convert` called `TradingTimestampFormatter.FormatNewYork`, which passed the offset-bearing value directly to `TradingTimePolicy.ConvertUtcToTradingTime` / `ConvertUtcToLocal`. The latter correctly requires canonical UTC and threw `System.ArgumentException` (nonzero UTC offset). `BuildPreviewAsync` caught that display exception as the generic error, before publishing Trade rows. A ViewModel-only test had no bound converter and therefore passed.

One ordinary matched-fill row is sufficient to trigger this display failure; it is not dependent on account identity/type, unusual CSV fields, contract rollover, or existing Trade data. Both an empty Instrument catalog and an existing compatible MNQ reproduced it. The sanitized regression uses two synthetic matched rows (summer MNQU6 and winter MNQZ6) to cover both offsets and independent contract streams without including customer rows or identities.

**Correction:** normalize the `DateTimeOffset` instant to UTC at the presentation boundary before projecting it to New York. This preserves instants, wall-clock display, summer/winter/repeated-hour offsets, and the strict UTC-only Application contract. No parser, reconstruction, source P&L, time policy, ambiguity, deduplication or persistence rule changes. Preview projections are prepared before publication; an unexpected failure clears preview/confirmation state.

Unexpected Tradovate preview failures now show a bounded `TVP-<stage>-<category>` diagnostic. Stages identify `INSTRUMENTS`, `ANALYSIS-DISPLAY`, `ACCOUNT-PREPARATION`, `PROJECTION`, or `PREVIEW-DISPLAY`; categories are allowlisted `ARGUMENT`, `OVERFLOW`, `DATABASE`, `IO`, `STATE`, or `UNEXPECTED`. Report that code and the attempted operation when requesting help. The message does not expose exception messages, stacks, raw CSV, file paths or account identifiers. Expected blocking diagnostics still use their established actionable row/symbol context. No new raw-error logging is introduced.

**Supplied-file result:** after the fix, the actual bound WPF preview reaches `PreviewReady` with **342 valid rows, zero rejected rows, 532 reconstructed fills and 99 Trade candidates**. Both proposed-MNQ and existing-MNQ scenarios pass. Preview leaves zero persisted Trades/executions and creates no Instruments (the existing-MNQ scenario starts and ends with its single synthetic Instrument). Source-completeness and unavailable-cost warnings remain; a valid preview is not a claim that the export contains all broker activity. Confirmation was never invoked for the supplied file.

The compiled WPF regression exercises the real CSV/parser/reconstructor/readers/commands and period bindings in Light and Dark, existing/proposed Instruments, declined confirmation, and injected display failure with no writes. Formatter tests also cover both occurrences of a repeated New York autumn hour and another input offset. Instrument/account/display failures have sanitized diagnostic and no-confirmation regressions. Automated window exercise is not manual mouse/keyboard acceptance; production-database behavior and a matching GitHub Actions run remain unverified. M15.8 has not begun.

Verification: **567 focused tests passed** (Application 169, Infrastructure 283, Desktop 115); the final strengthened bound-WPF regression separately passed. **3,345 full parallel Release tests passed** (Domain 454, Application 657, Infrastructure 894, Desktop 1,340), zero failures/skips. Final Release build: zero warnings/errors; EF reports no pending model changes; `git diff --check` and the new-file whitespace check passed. Only synthetic rows belong to the repository test fixture; the supplied CSV and reproduction probe are not staged or committed.

M10 implements a reviewed Tradovate matched-fills import from file selection through atomic persistence and duplicate replay. Its scope includes all seven stages:

| Stage | Responsibility |
| --- | --- |
| M10.1 | CSV parsing and source normalization |
| M10.2 | Unique-fill reconstruction and flat-to-flat Trade grouping, including supported reversals |
| M10.3 | Canonical Instrument resolution and missing-Instrument creation planning |
| M10.4 | Explicit Account selection and named-zone timestamp preparation |
| M10.5 | Read-only analysis and deterministic preview |
| M10.6 | Transactional confirmation, reference revalidation, and durable deduplication |
| M10.7 | WPF confirmation, result/recovery state, and imported Trade presentation |

Implementation and automated acceptance are available. The remaining interactive sign-off and its evidence are recorded in [M10 acceptance](m10-acceptance.md).

## Supported source contract

The shared limits are **16 MiB of source bytes**, **64 KiB for header detection including BOM/leading blanks**, **50,000 CSV records including header and blank records**, **32 fields per record**, **4,096 decoded UTF-16 code units per field**, and **16,384 raw UTF-16 code units per record**. Raw record length includes syntax and embedded newlines but not the terminating newline; quoted multiline fields remain one record. All limits apply together. See [shared limits and recovery](../README.md#tradovate-and-topstepx-desktop-import).

Selection counts bytes without trusting file length, and format detection stops after the first nonblank record. Complete parsing is incremental, strict UTF-8 with optional UTF-8 BOM, cancellation-aware and bounded before field/list growth. `CSV_LIMIT_EXCEEDED` is distinct from unsupported schema: export a smaller range or remove unnecessary columns/oversized fields/excessive blanks, then select the complete CSV again. Limit failure rejects the whole input and cannot confirm a partially parsed prefix. Within-budget matched-fill reconstruction, economics, warnings, transactional confirmation and replay remain unchanged.

The parser recognizes the following required headers by their exact, case-sensitive names:

```text
symbol,_priceFormat,_priceFormatType,_tickSize,buyFillId,sellFillId,qty,buyPrice,sellPrice,pnl,boughtTimestamp,soldTimestamp,duration
```

All 13 headers are required, but their order may vary. Empty, duplicate, or missing headers make the file unusable. Additional columns are ignored with a warning so that they cannot be mistaken for required data. UTF-8 input with or without a BOM, CRLF or LF line endings, quoted fields, embedded commas, escaped quotes, and safely ignorable blank lines are supported.

Each accepted data row becomes a `TradovateMatchedFillRow` carrying its source record index and starting line number. Invalid records are not silently skipped: the parse result includes error diagnostics, valid and rejected counts, and an indication of whether the header is usable and the complete input is valid.

## Matched-fill semantics

A source row describes a matched quantity between a buy fill and a sell fill. It is not necessarily a complete execution and is not a Trade. The same `buyFillId` or `sellFillId` may occur in multiple rows; identifiers are preserved as strings, including leading zeros, and are not deduplicated. `MatchedQuantity` describes only the quantity represented by that row.

The parser preserves the broker contract symbol, such as `MNQU6`, rather than reducing it to a canonical Instrument symbol. `_priceFormat` and `_priceFormatType` remain uninterpreted source metadata. `_tickSize`, quantity, prices, and source-reported P&L use exact decimal arithmetic. Futures quantities must be positive whole contracts, and tick size must be positive.

`SourceReportedPnL` accepts invariant dollar notation, including positive, zero, leading-minus negative, and accounting-style negative values. It is the broker-reported result for one matched row, not authoritative `Trade.NetPnL`. The export contains no independent commission, exchange-fee, or broker-fee fields, so the parser does not infer them.

## Time and duration

Timestamps must use the exact invariant format `MM/dd/yyyy HH:mm:ss`. Because the export declares neither a timezone nor an offset, the parser preserves normalized values as `DateTime` instances with `DateTimeKind.Unspecified`; parsing itself performs no machine-local or UTC conversion. The Performance-only path interprets these wall-clock values as `Europe/Sofia`. Verified preparation instead uses the matching Fills UTC instants. A sell timestamp earlier than a buy timestamp is accepted because it can describe short-side activity.

The `duration` value is preserved as source text. It is not recalculated, parsed into business meaning, or used to infer direction or grouping.

## Validation and diagnostics

Expected source problems produce structured diagnostics containing severity, a stable code, source record and line locations where available, the affected field, and a concise message. Validation covers header shape, CSV record shape, required identifiers and symbol, exact numeric syntax and ranges, supported P&L notation, and timestamps. An invalid row is rejected without defaulting malformed values to zero, one, or the current time. Successfully parsed rows may still be returned, but any rejected row makes the complete input unsafe for automatic import.

The parser is deterministic and leaves ownership of the input stream with its caller. It honors cancellation and does not turn cancellation, memory failures, or unrelated I/O failures into ordinary parse diagnostics.

## Execution reconstruction

Reconstruction compares the full contract symbol without regard to letter case, together with the Buy/Sell side and case-sensitive external fill ID. Parsed rows preserve the original spelling. Reconstruction uses the first spelling in each contract group. All rows for one fill must agree on its price, timezone-unspecified timestamp, and tick-size metadata. Its reconstructed quantity is the checked decimal sum of the matched quantities from those rows. Conflicting facts or arithmetic overflow block the affected symbol rather than selecting an arbitrary value.

Every source row's buy-fill, sell-fill, matched-quantity, source-record, and source-reported-P&L evidence remains available after aggregation. Reconstructed buy and sell totals must each equal the source matched quantity for their full contract. Symbols such as `MNQU6` and `MNQZ6` remain independent streams even if both may later resolve to the same canonical Instrument.

An identical matched row is not silently removed or unquestioningly counted as an independent match. The available format cannot distinguish duplicate export data from two identical match events, so the affected symbol is marked ambiguous and all source references are retained.

For an unambiguous symbol stream, reconstructed fills are ordered by source wall-clock time. Equal timestamps are not inherently ambiguous. Matched-row quantities paired with earlier fills identify closures; quantities paired with later fills identify openings. Closing earlier matched lots precedes unrelated new openings at the same timestamp. This source-constrained lifecycle rule does not claim to recover unrecorded sub-second broker chronology. A stable fill-ID presentation order is allowed only when it cannot change Trade membership, allocation quantities, direction, weighted prices, or P&L.

A candidate begins when signed position moves away from zero and completes when it returns to zero. Multiple opening fills and partial exits remain in one candidate; the next fill after flat begins a separate candidate. Sell-first streams form provisional Short candidates. A source-supported reversal allocates one real fill between the final closing execution of one Trade and the first opening execution of the opposite Trade. Both allocations preserve the same immutable broker fill identity, price, and timestamp. Allocation indexes 0 and 1 distinguish the portions; their quantities must sum exactly to the original fill quantity. Matched-row evidence is partitioned so Source P&L is attributed once. Domain Trades still cannot reverse through zero: each receives only its allocated portion. No broker fill ID or balancing execution is fabricated.

Directly matched buy/sell fills at the same timestamp are checked for feasible source-constrained orders. If direction, boundaries, or allocation quantities remain unresolved, `TIMESTAMP_ORDER_AMBIGUOUS` blocks import and identifies the symbol, timestamp, affected fills, and missing evidence. The bounded, cancellable search also blocks when it cannot establish a safe order. Source P&L remains evidence and cannot by itself establish chronology. Contradictory reversal allocations remain blocking.

Because every accepted matched row contributes the same quantity to one buy and one sell fill, a fully reconstructed supported matched-fills stream is quantity-balanced by construction. This does not prove that the export contains unmatched open fills or all activity from the account. The result therefore reports that source completeness is not independently verified, even when its visible flat-to-flat candidates are structurally reconstructed.

## Financial and identity limitations

Source-reported P&L remains row-level reconciliation evidence. It is not promoted to authoritative `Trade.NetPnL`, and no zero commission or fee facts are invented. The source contains no reliable Trading Account identity, so M10.4 requires an explicit PTJ Trading Account selection. Reconstructed fills carry no Domain identifiers, pricing snapshot, external order identifier, or fabricated UTC timestamp.

## Instrument resolution and creation planning (M10.3)

Only an eligible, nonempty M10.2 reconstruction proceeds to Instrument resolution. The resolver reads existing Instruments through `IInstrumentReader`; it does not call an Instrument write use case or save data. Each exact broker symbol used by a candidate is interpreted as a futures root followed by one recognized CME month code (`F G H J K M N Q U V X Z`) and one or two year digits. For example, `MNQU6` and `MNQZ6` both map to canonical `MNQ`, while the separate contracts remain identifiable on reconstructed executions. Unrecognized syntax is not treated as a canonical Instrument symbol and requires user mapping. [CME contract month codes](https://www.cmegroup.com/month-codes.html) are the source for the month-code set.

Contracts sharing a canonical root produce one canonical resolution. Their reconstructed source tick sizes must agree exactly. A single existing Instrument with the canonical symbol is reused, including when inactive; inactivity produces a warning but no automatic reactivation. Multiple existing records with the same symbol are blocking ambiguity. An existing Instrument must be Futures and must match the source tick size. Where a verified profile exists, currency and tick value must also match. Cosmetic DisplayName or Exchange differences do not overwrite or block an otherwise safe existing record.

The shared [CME Group profiles](https://www.cmegroup.com/articles/faqs/micro-e-mini-equity-index-futures-frequently-asked-questions.html) support quarterly H/M/U/Z outright contracts in USD for Micro E-mini Nasdaq-100 (MNQ, tick 0.25 worth 0.50) and Micro E-mini S&P 500 (MES, tick 0.25 worth 1.25). The [first trading session](https://www.cmegroup.com/articles/faqs/frequently-asked-questions-micro-e-mini-equity-index-futures.html) was May 6, 2019. Earlier activity and explicit two-digit pre-launch expiries are blocked. The app preserves one-digit years without guessing a decade. It does not check every historical listing or holiday. The exchange label for new Instruments is CME. Existing Tradovate catalog labels can vary.

If a profiled root is missing and its source tick size agrees with the profile, M10.3 returns one complete creation proposal for its supported contract symbols; the proposal has no persisted InstrumentId. A syntactically valid but missing root without a verified profile retains its canonical symbol and source tick size, but requires user-supplied metadata rather than invented currency or tick value. Source/profile conflicts and materially unsafe existing economics block automatic resolution.

`ReadyForPreview` means every broker symbol has a safe existing Instrument or complete creation proposal; it does not mean any Instrument has been created. The preview displays complete proposals and keeps unresolved metadata blocked. There is no free-form mapping or Instrument-economics editor on the Import page. Supported canonical Instruments can be created or corrected in Instruments, then resolution can be rerun; unrecognized broker-symbol syntax requires source correction or future mapping support. Actual proposed-Instrument creation occurs only after final confirmation, transactionally with imported Trades.

## Account selection and trading-time preparation (M10.4)

Preparation requires an eligible, nonempty M10.2 reconstruction, an M10.3 result ready for preview, and an explicitly selected Trading Account Id. The Account is read through the Application boundary and snapshotted for preview; it is never inferred from a filename, external account text, or the set of active Accounts. A missing Account blocks preparation. An inactive selected Account is allowed for historical import with a warning and is not reactivated. Accounts are never auto-created. A known difference between Account and Instrument currency is reported as a non-blocking warning, with no FX conversion or reference-data mutation.

Performance-only Tradovate import applies `Europe/Sofia` to its wall-clock values. Manual Trade input uses `America/New_York`. Domain and persistence timestamps use zero-offset UTC, and Trade activity is presented in `America/New_York`. The Performance-only and New York conversions use `TimeZoneInfo` rules for the exact date. Nonexistent Performance-only times block preparation with `INVALID_SOURCE_LOCAL_TIME`. Repeated Sofia times need explicit UTC evidence or corrected input and are reported as `AMBIGUOUS_SOURCE_LOCAL_TIME`.

Each prepared execution retains its original wall time and identifies the clock used for normalization (`Europe/Sofia` or `Fills UTC`). It projects its canonical instant to New York with the exact resolved offset. UTC-to-New-York projection is deterministic even when the resulting wall clock falls in a repeated hour because the instant and offset are already known. Candidate times are derived from those prepared executions, M10.2 ordering is retained, equal instants remain allowed, and a sequence that becomes decreasing in UTC blocks with `UTC_CHRONOLOGY_INVALID`.

Preparation reuses the exact M10.3 existing-Instrument Id or creation proposal. It neither re-resolves Instruments nor invents an Id for a proposal. M10.4 performs no Account, Instrument, or Trade write and never persists a proposed Instrument. UTC remains the only authoritative timestamp intended for future Domain and database writes; original Sofia and projected New York values are in-memory preview evidence.

## Read-only import preview (M10.5)

The Import page uses one retained `ImportViewModel`. Entering it clears prior files, analysis, diagnostics and preview state. It refreshes Accounts and keeps a compatible explicit selection. The page never opens the file picker automatically. Account options include type, currency and available provider and external identity so duplicate names remain distinguishable. Inactive Accounts remain available and produce the M10.4 warning.

`Select CSV` uses a Desktop-only picker that exposes only the base filename and a caller-owned stream. The ViewModel disposes that stream immediately after parsing, retains no raw CSV content or full path, and then invokes the approved parser, reconstruction, and Instrument-resolution stages without waiting for an Account selection. A newly selected file clears the preceding analysis and preview before work begins. Cancellation, operation gating, and workflow version checks prevent stale or overlapping completion from replacing newer state.

`Build Preview` requires structurally eligible reconstruction and a selected account. It reruns Instrument resolution, then calls `TradovateImportPreparationService` and a deterministic, side-effect-free `TradovateImportPreviewBuilder`; unresolved Instrument decisions prevent a confirmation-ready preview. Changing the selected Account invalidates the prepared preview while preserving file analysis. A reconstruction blocker cannot be bypassed by selecting an Account. Selecting a different CSV replaces the old analysis; cancelling the file picker preserves it.

The preview reports source/valid/rejected row counts, unique buy/sell fills, candidate counts, canonical/existing/proposed Instrument counts, Account and timezone context, the New York preview period, and diagnostic totals. Existing Instrument rows show the PTJ display metadata and tick economics preserved by resolution; the preview builder does not re-read them. Proposed rows show the verified creation proposal and state that creation waits for confirmation. Trade rows show broker and canonical symbols, direction, New York open/close time, execution count, opening quantity, weighted entry/exit prices, and source-reported P&L attributed once by source-record index. Weighted averages display two culture-aware decimal places, while calculations, preview identity, and confirmation retain full precision. Source P&L is reconciliation evidence, not authoritative Domain P&L. Desktop reads the durable ledger during preview and checks it again before commit.

Diagnostics retain their CSV, Reconstruction, Instrument, Preparation, or Preview stage and stable code. Performance alone cannot establish complete history or costs. A preview with verified costs omits `COSTS_UNAVAILABLE`. A structurally valid preview with no Error diagnostics can be confirmed.

## Desktop confirmation and recovery (M10.7)

After selecting the Account and CSV and reviewing **Build Preview**, choose **Import Trades**. A safe-default confirmation dialog identifies the file, destination Account, candidate count, proposed Instruments, and warnings. Cancelling leaves the reviewed preview intact and performs no write. Import rules and persistence remain in Application/Infrastructure; WPF coordinates the workflow and displays results.

| Outcome | Desktop behavior |
| --- | --- |
| `Imported` | Shows imported Trades, duplicate Trades skipped, and Instruments created; invalidates Trades/Instruments caches for authoritative reload |
| `NoChanges` (displayed as `No changes`) | Shows zero imported Trades and the duplicate count; no new data is written |
| `Blocked` | Shows the conflict code and recovery guidance; disables the obsolete confirmation while retaining relevant analysis/diagnostics |
| Cancelled operation | Retains usable workflow state; cancellation before commit performs no import |
| Unexpected failure | Shows a safe failure message and permits retry; database failures roll back the transaction |

Use **Import Trades** above the preview to confirm. A successful write clears the active preview and shows one message above the counts. A duplicate-only review retains the rows for inspection. Use **Cancel operation** to clear the files and review, or select a new file. A submission guard and duplicate checks prevent repeated writes. Cancelling an operation after the commit leaves the saved changes intact.

Common recovery paths:

- Invalid CSV, an empty source, conflicting fill facts, duplicate matched rows, or unresolved timestamp order: correct/reselect the source and rebuild. Diagnostics preserve stage, code, and available source locations.
- Missing/ambiguous Instrument metadata: correct the canonical catalog data, return to Import, and rebuild/reselect; no Instrument is silently substituted.
- `REFERENCE_DATA_CHANGED`: rebuild the preview to rerun resolution. Existing Instrument identity, uniqueness, and economics are revalidated for new candidates during confirmation, including a newly introduced duplicate canonical symbol.
- `TRADING_ACCOUNT_NOT_FOUND`: Account options are refreshed; explicitly choose an available Account and rebuild.
- `DEDUPLICATION_CONFLICT`: use the complete original source or resolve the conflicting history. Repeated acceptance cannot merge partial or changed fill/allocation sets.

## Transactional persistence and durable deduplication (M10.6)

`ImportTradovateTradesUseCase` reruns M10.4 preparation against the selected Account immediately before delegating to `ITradovateImportStore`. The store uses one context and explicit transaction to revalidate that Account and the current Instrument economics, re-resolve proposals, create an approved Instrument only if still absent, construct Trades through Domain APIs, and persist Trade roots, exact execution provenance, version-2 browse projections, and durable fill identities atomically. Existing-Instrument DisplayName/Exchange changes and inactivity do not block, but a material Symbol, AssetClass, Currency, TickSize, or TickValue conflict does.

The durable allocation identity is `(TradingAccountIdAtImport, BrokerSymbol, Side, ExternalExecutionId, AllocationIndex)`. The application checks the original ledger inside the SQLite transaction using case-insensitive contract keys. Existing conflicting case variants for the same allocation block the affected import. No stored spelling or index is rewritten. The ledger also stores immutable source quantity, allocated quantity, price, and UTC timestamp. All identities absent means a new candidate; an exact match to one existing imported Trade's complete allocation set is skipped. Partial overlap, changed source economics, a changed grouping boundary, or an incomplete reversal allocation set blocks the entire import. Exact duplicates and new candidates may coexist; importing the same source to another explicitly selected PTJ Account is allowed. Deduplication precedes proposal creation: an all-duplicate request returns `NoChanges` without creating or re-resolving Instruments. New candidates undergo confirmation-time reference validation. Legacy identity-only rows retain null source economics; migration never infers those facts from editable Trade data.

Hard-deleting an imported Trade cascades its ledger rows. A complete deleted standalone Trade can be imported again. If only one Trade from a shared reversal fill is deleted, replay blocks the resulting partial allocation overlap rather than duplicating the surviving portion.

Performance alone supplies no independent commission or fee facts. Executions imported in this mode store both values as `null` for unknown costs. A closed Trade has Domain-derived `GrossPnL` but unknown `TotalCosts` and `NetPnL` until costs are verified. The app uses source-reported P&amp;L for reconciliation during preview and confirmation and does not persist it.

## Imported Trade review and remaining limitations

The Trades list uses authoritative paged reads. **Size** is the peak absolute position over that Trade's own execution allocations, not cumulative entries or final Open Qty. Details retain the actual remaining Open Qty and full ordered executions. Average prices display exactly two decimal places in preview, list, and Details without changing stored precision. Gross and Net show their currencies and independent sign colors. A null Net is `—` with unknown-cost guidance; known zero is numeric. Row color follows known Net, otherwise known Gross; a green Gross result does not establish profitability after unknown costs.

The current Edit form supports the manual one-entry/optional-full-exit shape and refuses unknown costs or richer imported lifecycles. The row menu still exposes Edit with that explanatory refusal, and Delete retains its confirmation. Optional verified cost import is described above. Other limits include the Performance-only Sofia source-time assumption, one destination Account per file, automatic creation limited to MNQ and MES, no arbitrary mapping editor, no proof of activity outside the supplied period, no FX conversion, and no raw-CSV archive. Performance alone reconciles USD Gross against reported P&L and leaves execution costs unknown.

The original `Tradovate-A049.csv` contains private trading activity and must remain untracked. Synthetic fixtures are used for automated tests. Full-file validation is local-only when the original file is explicitly made available.
