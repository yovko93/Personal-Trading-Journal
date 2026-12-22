# Domain Model

## Scope

This document describes the domain model established in M2, preserved by persistence, and consumed by the completed Trade capture, browsing, correction, deletion, screenshot, Setup classification, and Trading Mistake workflows without compromising Domain boundaries. It remains focused on Domain behavior rather than Desktop or database-provider details.

## Core Principles

- Ordered execution history is the authoritative source of trade state and economics.
- Trading-process quality is independent from profit or loss.
- Relevant timestamps are supplied explicitly and canonical audit timestamps use UTC zero offset.
- Persistable entities use stable, non-empty `Guid` identities, including when rehydrated.
- Domain remains independent from UI, persistence, filesystem, logging, and broker frameworks.
- State that can be derived reliably is not duplicated as mutable data.

## Model Overview

```text
TradingAccount
      |
      v
    Trade <--------- InstrumentId
      |
      +---- TradeExecution[]
      |
      +---- TradingSetupId?

TradeScreenshot
      |
    TradeId

TradeMistake
   |       |
TradeId    TradingMistakeId
              |
       TradingMistake
```

The diagram shows identifiers and conceptual associations, not object navigation properties. `TradingSetup` is the single primary reusable trade-pattern classification.

## Shared Entity and Time Semantics

All entity concepts—`Instrument`, `TradingAccount`, `Trade`, `TradeExecution`, `TradingSetup`, `TradeScreenshot`, `TradingMistake`, and `TradeMistake`—use non-empty `Guid` identities. Creation APIs generate identities, while rehydration APIs accept and preserve existing identities without introducing persistence-specific ID behavior.

Audited entities record `CreatedAtUtc` and `UpdatedAtUtc` with zero offset. Their lifecycle updates are monotonic. These audit timestamps describe journal record lifecycle and are intentionally distinct from market/event timestamps such as `TradeExecution.ExecutedAtUtc` and `TradeScreenshot.CapturedAtUtc`. A historical execution or captured image may legitimately predate its later entry or import into the journal.

## Reference Data

### Instrument

`Instrument` is canonical/root instrument reference data such as NQ, MNQ, ES, or MES—not a specific futures expiration such as NQU6. Symbol and currency are canonicalized, tick size and tick value must be positive, and point value is always derived as `TickValue / TickSize`; it is never independently editable. Explicit detail updates preserve identity, creation timestamp, and active state, and canonical no-ops do not advance `UpdatedAtUtc`. Activation and deactivation are reversible and advance the audit timestamp only for a real state change. Referenced Instruments remain editable for safe metadata and tick-economics corrections, but Application policy blocks changing their `AssetClass` because it controls quantity semantics. Hard deletion is limited to unused Instruments. Contract months, expiration, and rollover remain outside the model.

### TradingAccount

`TradingAccount` represents stable account identity and reference data. An optional non-negative starting balance may provide a baseline. `UpdateDetails(...)` explicitly updates Name, Account Type, Provider, External Account ID, Currency, and Starting Balance through the same normalization and validation used at creation. A canonical same-value update is a no-op; a real change advances `UpdatedAtUtc` while preserving Id, `CreatedAtUtc`, and active state. Transactional values such as current balance, equity, realized or unrealized P&L, buying power, drawdown, profit targets, and prop-firm rules do not belong to the account.

Account metadata may change while Trades reference the account because Trades retain the stable account Id and their own historical pricing facts. Activation and deactivation are reversible, canonical same-state operations do not advance `UpdatedAtUtc`, and historical references survive either transition. Hard deletion is an Application/persistence workflow rather than a Domain entity mutation: it is permitted only for an unused account. Referenced accounts remain available for metadata correction and reversible activation/deactivation so historical Trades stay valid.

### TradingSetup

`TradingSetup` classifies a repeatable market configuration. Name is required (up to 128 characters) and Description is optional (up to 2000). Both are trimmed. Unchanged details retain their timestamps. Every saved Setup is selectable, including records with a legacy inactive flag. Trades and Notebook links protect their referenced Setups from deletion.

## Trade Executions and Lifecycle

`TradeExecution` is an immutable Buy/Sell market fact owned by a `TradeId` and ordered by a positive contiguous `Sequence`. It supports fractional quantities, zero or negative prices, and nullable commission and fee values: `null` means unavailable/unknown, while zero means a known zero cost; every non-null cost must be non-negative. Buy/Sell records what happened in the market; Long/Short is derived at the trade level.

A `Trade` represents one directional flat-to-flat position lifecycle. It starts with an opening execution, supports scale-in and partial scale-out, and closes only when executions return the position exactly to zero. Its execution collection is externally read-only. Additions must preserve ownership, unique execution identity, exact next sequence, and non-decreasing execution chronology; equal timestamps are valid. An execution after closure or one that would reverse through zero is rejected atomically.

Tradovate import preserves this rule by allocating a supported broker reversal fill between two Trades before Domain construction. Each aggregate receives only its own closing or opening quantity; Infrastructure retains the shared source identity and immutable fill economics in its allocation ledger. This does not make reversal an allowed mutation of a single Domain Trade.

Long example:

```text
Buy 2
Buy 1
Sell 1
Sell 2
=> Closed Long
```

Short example:

```text
Sell 2
Sell 1
Buy 1
Buy 2
=> Closed Short
```

A reversal is not one trade:

```text
Buy 2
Sell 3
```

It is conceptually split as:

```text
Trade A: Buy 2, Sell 2
Trade B: Sell 1
```

Tradovate reconstruction now performs this allocation when matched-fill evidence establishes the split. The two allocations retain one real broker fill identity; no broker execution is invented. Unresolved ordering or contradictory allocation evidence blocks import.

The following properties derive from execution history rather than separately mutable state: direction, status, open quantity, opened/closed timestamps, total costs, average entry/exit prices, gross P&L, and net P&L.

M6's `CreateManualTradeUseCase` creates one opening execution and an optional full closing execution through the public `TradeExecution`, `Trade.Start(...)`, and `Trade.AddExecution(...)` APIs. It does not use `Rehydrate(...)` for creation. This narrower manual-capture shape does not remove the Domain's scale-in or partial scale-out capabilities.

Trade Detail reconstructs each persisted aggregate through the existing mapper and reuses these Domain-derived lifecycle and economics properties. Infrastructure also persists a versioned per-Trade browse projection so SQLite can eventually sort and page exact derived values. That projection is not Domain state and contains no independent formulas: it is regenerated from the valid `Trade` aggregate, while canonical Trade and execution records remain the source of truth.

`Trade.CorrectDetails(...)` is the explicit aggregate operation for correcting a recorded manual Trade. It validates the complete candidate Account, Instrument, optional Setup, pricing snapshot, and replacement immutable execution lifecycle before assigning any state. Failed validation therefore leaves the aggregate unchanged. A successful correction may replace immutable `TradeExecution` instances while preserving their identities and broker/import provenance; direction, status, exposure, averages, costs, timestamps, and P&L are then derived again from the corrected execution set. Canonically identical input is a no-op and does not advance `UpdatedAtUtc`; `Id` and `CreatedAtUtc` never change.

Trade hard deletion is intentionally not a Domain mutation. The Application/Infrastructure workflow removes the persisted Trade aggregate and its owned or Trade-scoped dependent records while preserving Account, Instrument, Setup, and Mistake catalogs. Physical screenshot cleanup is separate best-effort storage work after the database delete commits.

## Historical Pricing and P&L

Each trade owns an immutable `TradePricingSnapshot` with `PointValue` and `Currency`. This captures the pricing facts used for that trade so historical P&L does not depend on loading current `Instrument` metadata or change when instrument reference data changes later.

Instrument catalog edits therefore apply to future usage only. Symbol, display name, exchange, currency, and tick economics may change without rewriting historical Trade pricing or executions. A later correction that keeps the same Trade Instrument preserves that historical snapshot; an explicit correction that changes Instrument rebuilds the snapshot from the newly selected authoritative Instrument and revalidates every edited quantity against the target asset class. Application policy additionally prevents changing `AssetClass` after an Instrument is referenced because asset class controls quantity semantics; unused Instruments may change it through validated Domain behavior.

For a closed flat trade:

```text
GrossPnL = (SellNotional - BuyNotional) * PointValue
NetPnL   = GrossPnL - TotalCosts
```

Notional sums quantity multiplied by price for the corresponding side. `TradeExecution.TotalCosts` is known only when both commission and fees are known, and `Trade.TotalCosts` is known only when every execution cost is known. A closed imported Trade can therefore have known `GrossPnL` while `TotalCosts` and `NetPnL` remain unknown. Known-cost manual Trades retain the numeric formula above, including known zero costs. The sign naturally represents both long and short outcomes. Final `GrossPnL` and `NetPnL` are `null` while a trade is open. M2 does not implement mark-to-market, unrealized P&L, partial realized accounting policies, FIFO/LIFO, or R-multiple calculations.

## Trade Classification

Setup status retirement, historical-data compatibility and verification are recorded in [the current Setup guide](trading-setups.md#setup-status-retirement-and-mistakes-geometry--5-december-2026).

A trade may reference an optional `TradingSetupId`. This setup is review metadata rather than a market fact and may be assigned, changed, or cleared while a trade is open or after it closes without changing execution history or P&L. `Trade.SetTradingSetup(...)` rejects `Guid.Empty`, treats the same value as a no-op, and advances `UpdatedAtUtc` only for an actual mutation. The former Strategy classification was removed; Trading Setup is the sole current reusable trade-pattern concept.

`TradingSetup` owns explicit Name/Description update behavior with the same normalization and limits as creation. Canonically identical edits are no-ops. Referenced Setups may be renamed or have their description changed because Trades retain the stable Setup ID. Setup activity is retired; the read-only legacy bit remains solely for storage/export/snapshot compatibility. Every saved Setup is eligible for assignment. Hard deletion is an Application/persistence workflow, blocked while Trades or typed Notebook links reference the Setup.

The full Trade correction operation may keep, assign, change, or clear `TradingSetupId`. Legacy inactive Setups remain representable and can be newly selected without changing their identity or legacy bit. Correcting Trade facts preserves all separate `TradeMistake` associations and `TradeScreenshot` metadata because neither is part of the execution aggregate.

## Screenshots

`TradeScreenshot` is storage-agnostic metadata associated with a trade through `TradeId`. It remains outside the `Trade` execution aggregate, which has no screenshot collection.

`StorageKey` is an opaque storage identifier, not a Windows path or a promise of any particular physical layout. `TradeScreenshot` metadata is persisted in SQLite, while binary storage and file operations are implemented outside Domain in Infrastructure.

## Mistakes and Process Quality

Status retirement and legacy-data compatibility are verified in the [5 December UI/backup results](desktop-ui.md#rules-instruments-and-mistakes-refinement--5-december-2026).

`TradingMistake` is a reusable, user-defined process/execution mistake catalog definition. Its activation lifecycle is retired. Every definition, including a legacy inactive one, is assignable; historical assignments remain visible and removable. The read-only IsActive value is retained solely for storage/export and saved-review compatibility, with no eligibility effect. Mistakes are not hardcoded as an enum and have no category taxonomy, severity, or calculated financial cost.

`TradingMistake` owns explicit Name/Description update behavior with the same normalization and limits as creation. Canonically identical edits are no-ops. Referenced definitions may be renamed or have their description clarified because `TradeMistake` retains the stable catalog Id. Edits preserve the legacy status bit and historical identity; there are no Activate/Deactivate Domain methods. Hard deletion is an Application/persistence workflow and is allowed only when no `TradeMistake` association references the definition.

`TradeMistake` represents one occurrence/association between a `Trade` and a `TradingMistake`. Its optional `Note` is specific to that occurrence. Neither related aggregate owns an association collection, and assignment or removal does not mutate `Trade.UpdatedAtUtc`. Editing a Note keeps the association ID, Trade ID, Mistake ID and creation timestamp. `UpdateNote` trims the text, maps blank input to null, and updates the association timestamp only when the normalized Note changes. The maximum length is 2000 characters. Saving or removing an assignment compares the original Note and update timestamp inside the write transaction when the editor supplies its snapshot.

The catalog compares trimmed names with `OrdinalIgnoreCase` during validation and again inside the SQLite write transaction. The editor checks the original name, description and update timestamp before saving. Existing duplicate names remain distinct by ID. The usage count covers all open and closed Trades, independently of the current list filters. See [Mistakes and Trade notes](trades-workspace.md#mistakes-and-trade-notes).

M3 SQLite persistence allows a specific mistake on a trade at most once by enforcing:

```text
UNIQUE (TradeId, TradingMistakeId)
```

This remains a database integrity rule rather than a Domain collection invariant; no association collection was added to the Domain model. A causal mistake cost is also deliberately absent: assigning part of a trade's outcome to one mistake requires policy the current model does not define.

Process quality and financial outcome are independent. PTJ must support all four combinations:

- good trade and profit;
- good trade and loss;
- bad or process-violating trade and profit; and
- bad or process-violating trade and loss.

Profit does not prove correct execution, and loss does not prove poor execution. Setup and mistake classification must remain independent from P&L for future analytics and coaching.

## Deliberately Deferred Concerns

The following omissions remain intentional rather than accidental missing fields:

- richer manual capture for scale-in and partial exits;
- additional import formats and commission/fee sourcing beyond the supported Tradovate matched-fills workflow;
- initial risk, R-multiple, partial realized P&L, MAE/MFE, and mark-to-market;
- trading rules, rule violations, and prop-firm rules;
- journal entries and daily, weekly, or monthly reviews;
- tags, session classification, and timeframe on `Trade`;
- trading plans and playbooks;
- expectancy, profit factor, win rate, drawdown, and equity-curve analytics;
- futures contract expiration and rollover modeling; and
- AI Coach behavior.

## Persistence Realization in M3

M3 persistence preserves the existing domain contract without redesigning it, including:

- stable `Guid` identity;
- UTC audit timestamps and separate historical event timestamps;
- `TradeExecution.Sequence` ordering;
- `Trade` ownership of its execution history;
- historical `TradePricingSnapshot` point value and currency;
- optional `TradingSetupId` review metadata;
- the `TradeScreenshot` to `Trade` reference and opaque `StorageKey`;
- the `TradeMistake` to `Trade` reference;
- the `TradeMistake` to `TradingMistake` reference;
- uniqueness of `(TradeId, TradingMistakeId)`; and
- decimal values without arbitrary persistence-layer rounding.

EF Core materializes Infrastructure-owned records, and explicit mappers call the Domain's rehydration APIs. Provider representation, schema, relationships, migrations, and operational workflow are documented in [Persistence](persistence.md).
