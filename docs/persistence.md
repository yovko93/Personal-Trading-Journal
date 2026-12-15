# Persistence

## Scope

Personal Trading Journal uses EF Core 10 with SQLite for its current local-first persistence implementation. Persistence stores the approved domain facts, preserves exact authoritative values, applies schema changes through migrations, and keeps the Domain independent from EF Core.

Narrow Application persistence boundaries support Account, Instrument, Trading Setup, and Trading Mistake create/read/update/delete and lifecycle workflows, manual Trade creation/correction/closure/hard-delete, Setup classification, Trade Mistake associations, Trade browsing, and screenshot workflows. Persistence still does not provide generic repositories, seed data, backup/restore, analytics read models, or cloud synchronization.

## Persistence Architecture

```text
Domain entities and value objects
          ↑ explicit ToDomain / Rehydrate(...)
Infrastructure persistence records
          ↓ IEntityTypeConfiguration
JournalDbContext / EF Core
          ↓
SQLite journal.db
```

EF Core adapts to the Domain. It does not materialize Domain entities directly, and Domain has no EF attributes or package dependency. Mutable persistence records and their configurations are owned by Infrastructure. Explicit mappers translate in both directions; AutoMapper is not used.

The repository deliberately has no generic repository, Unit of Work abstraction, or speculative persistence interface. Concrete workflows use narrow Application readers and stores for Accounts, Instruments, Setups, Mistakes, Trades, associations, and screenshots, implemented in Infrastructure. Desktop feature code uses these boundaries through Application use cases and reader contracts and does not access `JournalDbContext` directly.

## JournalDbContext

`JournalDbContext` exposes one `DbSet` and explicit `IEntityTypeConfiguration` for each current persistence record. `AddPersistence(...)` configures SQLite from `IApplicationPaths.DatabasePath`, enables SQLite foreign-key enforcement, registers `IDbContextFactory<JournalDbContext>`, and registers the runtime initializer.

Contexts are short-lived: create one from the factory for an operation, save or query, and dispose it. The desktop application does not retain a long-lived context.

## Persistence Records

Infrastructure defines one persistence record for each current entity concept:

- `InstrumentRecord`
- `TradingAccountRecord`
- `TradingSetupRecord`
- `TradingMistakeRecord`
- `TradeRecord`
- `TradeExecutionRecord`
- `TradeScreenshotRecord`
- `TradeMistakeRecord`
- `TradeBrowseRecord`
- `TradovateImportedExecutionRecord`
- `TopstepImportedRowRecord`
- `DailyJournalRecord`
- `DailyJournalRevisionRecord`

The records carry persistence state without changing Domain encapsulation. Relationships are configured explicitly and do not rely on CLR navigation properties or generate implicit join entities.

Every application entity has an application/domain-generated `Guid` primary key. Configurations use `ValueGeneratedNever`, so SQLite does not assign identities, use autoincrement semantics, or provide database-generated Guid defaults. The current SQLite provider representation stores these IDs as `TEXT`.

## Domain Mapping

Each record type has a corresponding explicit persistence mapper. `ToRecord(...)` captures authoritative Domain state, while `ToDomain(...)` calls the entity's `Rehydrate(...)` API. Trade rehydration maps execution records mechanically and passes them to
Trade.Rehydrate(...). The Domain owns execution ordering and aggregate validation before reconstructing the trade lifecycle.

Inactive reference records are still mapped and queryable. `IsActive` controls lifecycle and future selection behavior; it is not a historical-visibility filter. There are no global `IsActive` query filters.

## Database Schema

The database contains thirteen application tables:

1. `Instruments`
2. `TradingAccounts`
3. `TradingSetups`
4. `TradingMistakes`
5. `Trades`
6. `TradeExecutions`
7. `TradeScreenshots`
8. `TradeMistakes`
9. `TradeBrowse`
10. `TradovateImportedExecutions`
11. `TopstepImportedRows`
12. `DailyJournals`
13. `DailyJournalRevisions`

EF manages `__EFMigrationsHistory`. The SQLite provider may also create `__EFMigrationsLock` to coordinate migration execution; it is provider infrastructure, not an application table or Domain concept.

### Referential Integrity

| Dependent column | Principal | Required | Delete behavior |
|---|---|---:|---|
| `Trades.TradingAccountId` | `TradingAccounts.Id` | Yes | Restrict |
| `Trades.InstrumentId` | `Instruments.Id` | Yes | Restrict |
| `Trades.TradingSetupId` | `TradingSetups.Id` | No | Restrict |
| `TradeExecutions.TradeId` | `Trades.Id` | Yes | Cascade |
| `TradeScreenshots.TradeId` | `Trades.Id` | Yes | Restrict |
| `TradeMistakes.TradeId` | `Trades.Id` | Yes | Restrict |
| `TradeMistakes.TradingMistakeId` | `TradingMistakes.Id` | Yes | Restrict |
| `TradeBrowse.TradeId` | `Trades.Id` | Yes | Cascade |
| `DailyJournals.TradingAccountId` | `TradingAccounts.Id` | No | Restrict |
| `DailyJournalRevisions.JournalId` | `DailyJournals.Id` | Yes | Restrict |

`TradeExecution` is an aggregate-owned factual child and `TradeBrowse` is a derived one-to-one projection, so those two relationships cascade from Trade. Screenshot records use restrict because their external-file lifecycle must not be silently implied by a database cascade. Trade-mistake associations are historical process-quality evidence, and reference records are protected so historical trades remain rehydratable.

### Trading Account Management

`TradingAccountReader.GetByIdAsync(...)` uses a fresh no-tracking context and projects the complete Account detail model, including audit timestamps. Updates reload the Domain aggregate through `ITradingAccountStore`, call `TradingAccount.UpdateDetails(...)`, and map the complete authoritative state back through the existing persistence mapper. Canonical same-value edits do not issue an update.

`ITradingAccountDeletionStore.HasTradesAsync(...)` performs an account-scoped `AnyAsync` against Trades. `DeleteTradingAccountUseCase` blocks referenced accounts before deletion; `TradingAccountDeletionStore` also translates a SQLite constraint failure into the same safe blocked outcome if a Trade is inserted between the check and delete. The existing `Restrict` foreign key remains the final integrity barrier, so deleting an Account can never cascade into historical Trades. No schema or migration change is required.

Two composite business indexes are unique:

- `UNIQUE (TradeId, Sequence)` on `TradeExecutions`
- `UNIQUE (TradeId, TradingMistakeId)` on `TradeMistakes`

The schema does not currently define uniqueness for instrument symbols, setup names, mistake names, account names, storage keys, or external execution identifiers. EF also creates ordinary non-unique indexes for foreign keys where appropriate.

### Instrument Management

Instrument details are projected through a no-tracking, identifier-scoped reader. Aggregate updates reuse `InstrumentPersistenceMapper` and persist the complete validated Domain state; derived Point Value is not stored. Hard delete first performs an instrument-scoped `AnyAsync` Trade reference check, and the existing `Restrict` foreign key remains the race-safe final guard. SQLite constraint failures are translated to the deterministic referenced result used by Application and Desktop. Editing an Instrument never updates Trade records: their pricing point value, currency, executions, costs, and P&L inputs remain unchanged.

## Daily Journal persistence (M14.1)

Daily Journals are separate from Trade economics. `IDailyJournalRepository` implements exact New York date/nullable Account reads and atomic create/update/history. The all-accounts journal is its own scope; two filtered unique indexes protect null and account-specific keys. Head and full revision snapshots share a SQLite writer transaction, with an expected-revision check and EF concurrency token. Inactive Accounts are supported; missing references block writes; restrictive foreign keys protect Accounts and durable journal history. The Account deletion store translates the journal FK restriction to the existing referenced result without changing Trades. See [Daily Journal](daily-journal.md) for precise contracts, audit/text semantics, cancellation, concurrency and deferred Desktop work.

## Trade Source of Truth

`Trades` persists authoritative root facts: its identity, `TradingAccountId`, `InstrumentId`, historical `PricingPointValue`, `PricingCurrency`, optional `TradingSetupId`, and audit timestamps. The historical pricing snapshot is independent from current instrument economics.

The following values are deliberately not persisted because ordered executions and the pricing snapshot derive them:

- direction and status;
- open quantity;
- opened and closed timestamps;
- average entry and exit prices;
- total costs;
- gross P&L; and
- net P&L.

Production-wired integration tests persist a complete closed trade and prove exact reconstruction of these economics through a fresh context.

### Manual Trade Aggregate Persistence

M6 Manual Trade Entry uses the existing M3 Trade/Execution schema and migration; it introduces no schema change. The aggregate write path is:

```text
ITradeStore.AddAsync
  -> TradeStore
  -> TradePersistenceMapper + TradeExecutionPersistenceMapper
  -> one TradeRecord + all TradeExecutionRecords + one TradeBrowseRecord
  -> one SaveChangesAsync
  -> SQLite
```

`TradeStore` creates a fresh `JournalDbContext` for each write, maps the authoritative Domain aggregate, tracks its root and executions, derives its one-to-one browse projection from Domain properties, and saves them together. EF Core's transactional `SaveChangesAsync` supplies atomicity; there is no custom transaction wrapper or Unit of Work.

The store persists the Trade's existing `PricingPointValue` and `PricingCurrency`. It does not reload current Instrument economics. `CreateManualTradeUseCase` creates that snapshot from the authoritative Domain Instrument's `PointValue` and `Currency`, so historical Trade economics remain stable after later Instrument metadata changes.

### Trade Correction Persistence

`UpdateTradeUseCase` loads the authoritative aggregate through `ITradeMutationStore`, validates the selected Account, Instrument, and optional Setup, applies target-Instrument quantity policy, preserves execution provenance for retained execution identities, and calls `Trade.CorrectDetails(...)`. Keeping the same Instrument preserves the existing pricing snapshot; changing Instrument builds a new snapshot from the selected authoritative Instrument. A canonical no-op does not call the store.

`TradeMutationStore.SaveAsync(...)` updates the complete Trade root state, replaces immutable execution rows explicitly, and regenerates `TradeBrowse` from the corrected Domain aggregate. It removes the prior execution rows, saves, inserts the corrected rows plus projection update, saves, and commits both phases inside one explicit SQLite transaction. This avoids `(TradeId, Sequence)` collisions while preserving retained execution IDs and ensures removed rows disappear, new rows appear, and no partially replaced execution lifecycle or projection is observable. `TradeMistake` and `TradeScreenshot` rows are not touched. The existing stale-close guard still rejects an attempt to append a new execution identity after another writer has already closed the persisted Trade.

### Trade Hard Delete

`ITradeDeletionStore` is a Trade-specific boundary. `TradeDeletionStore` first captures every screenshot storage key, then explicitly removes `TradeMistake`, `TradeScreenshot`, `TradeExecution`, and `TradeBrowse` rows before removing the Trade root in one database transaction. Account, Instrument, Trading Setup, and Trading Mistake catalog rows—and all unrelated Trade graphs—remain intact.

After the database transaction commits, `DeleteTradeUseCase` attempts physical screenshot cleanup through `ITradeScreenshotFileStorage` with opaque keys. Database integrity is authoritative: files are never deleted before the database commit, a missing file is already-clean success, and a physical cleanup exception does not recreate the deleted Trade. The result distinguishes `Deleted` from `DeletedWithFileCleanupWarning`, allowing Desktop to surface a non-destructive orphan-file warning. SQLite and filesystem work are deliberately not described as one atomic transaction.

### Account-Scoped Trade Hard Delete

`DeleteAccountTradesUseCase` and `IAccountTradeDeletionStore` extend the existing single-Trade ownership rules without changing the schema. Preparation reads one coherent, deferred SQLite snapshot and returns the exact Account ID/name, Trade count and transient SHA-256 fingerprint of the Account and complete Trade-owned graph. No preparation/confirmation write or file operation occurs. The fingerprint includes full ordered records, not just audit timestamps: Trades, executions, browse projections, Mistake associations, screenshot metadata and both import provenance ledgers. It is neither persisted nor logged.

Execution takes SQLite's `BEGIN IMMEDIATE` writer reservation before re-reading that graph. Any Account/Trade/owned-record change since preparation rejects the entire operation. Mistake associations and screenshot metadata are explicitly deleted before Trade roots; executions, browse rows, Tradovate imported execution identities and Topstep imported rows cascade in the same transaction. Exceptions or cancellation before commit roll back the whole database change. A competing import committed before the reservation invalidates confirmation; a writer queued behind the reservation can create Trades afterward, but those Trades are not part of the deletion. Concurrent bulk requests cannot silently expand their confirmed set.

The Account, Instruments, Setup/Mistake catalog definitions, Journals and their revisions, and saved Daily Review response/evidence snapshots are not deleted. Removing import provenance intentionally permits replay to create new Trade identities; subsequent replay deduplicates normally. Existing historical source links retain their original IDs and become unavailable, never resolve by name to a replacement Trade.

Only after commit does the Application use the existing opaque-key screenshot storage boundary to remove files. Keys still referenced by surviving Trades are excluded (case-insensitive for Windows). Missing files count as already cleaned; exceptions are counted and shown as incomplete cleanup while remaining keys are attempted. Late cancellation does not abandon this post-commit cleanup. SQLite and the filesystem are not a single atomic resource: failed cleanup or a process crash after commit can leave unreferenced files. As with single-Trade deletion, there is no durable cleanup queue in this change; no failure is reported as successful physical removal, and files are never removed before a possible database rollback.

Regression coverage uses migrated disposable SQLite: other-account isolation, zero/missing Accounts, stale graph changes, writer ordering, triggered rollback after child deletion, real synthetic attachment cleanup/shared keys, retained Journals/snapshots, and Tradovate/Topstep replay. No production journal or customer CSV is used.

### Account Current Balance Read Model

`ITradingAccountBalanceReader.GetAllWithBalancesAsync` is the Accounts-only enriched read. `TradingAccountReader` takes one deferred SQLite read transaction and executes three batched SELECTs: ordered Accounts; Trade account/currency and Domain-derived browse status/Gross (left join to expose a missing projection); and individually recorded execution commissions/fees for closed, matching-currency Trades. No per-Account or per-Trade query, database sum-to-floating-point conversion, write, or migration is used. Lightweight `ITradingAccountReader.GetAllAsync` remains unchanged for selectors.

`AccountCurrentBalanceCalculator` groups by exact Account and uses checked decimal arithmetic, deterministic Trade/execution ordering, and original Trade pricing currency. It deducts each known cost independently, retains unknown component and affected-Trade counts, excludes open/partially closed activity and other currencies, and preserves nullable stored costs. It does not substitute Calendar Effective Net or change strict Net. Rounding to two decimals happens only in Desktop presentation. Missing Starting Balance, incomplete required Trade facts and overflow yield explicit unavailable states for that Account without failing the other rows. Coherent snapshot reads and Desktop invalidation generations prevent a late pre-commit result from becoming the current displayed balance.

### Trade List Reader

`TradeListReader` implements `ITradeListReader.GetPageAsync(...)` for explicit `TradeListQuery` values. Desktop requests fixed 20-row pages. A fresh no-tracking context joins `TradeBrowse` with canonical Trade, Account, and Instrument rows, executes a server-side `COUNT`, applies the selected `ORDER BY`, and then applies `Skip` and `Take` before materialization. It returns `TradeListPage` with the requested page metadata and total count; Infrastructure never silently clamps a requested page.

Opened UTC sorts on `TradeBrowse.OpenedAtUtc`. Instrument and Account sort on their live joined labels. The Application supports Open Qty via `OpenQuantitySortKey`. Net P&L uses `NetPnLSortKey` and an explicit null flag so unknown values stay last in both directions. Every branch ends with Trade ID ascending, giving deterministic boundaries across pages. The default Desktop query is page 1, Opened UTC descending.

Direction and Status use the browse projection. Mistake selection checks for matching assignments by Trade ID using SQL existence predicates before counting and paging. The reader also projects the saved Initial Risk so the list can calculate R-Multiple with the same verified Net requirement as Dashboard Average R.

Size sorting runs on a worker thread. For each matching Trade, a connection-local SQLite aggregate reads the allocated execution sides and quantities in sequence order. It uses the same decimal accumulator as the list and details, then encodes the peak absolute position with `DecimalSortKey` before paging. Other sort columns bypass this scan. The existing average entry price key stays in the browse projection for schema compatibility.

Each `TradeListItem` uses current Account and Instrument labels. Direction, status, timestamps, remaining exposure, averages, costs and nullable P&L come from the versioned browse projection. Currency comes from the Trade root. One batched read of the final page’s execution sides and quantities supplies the displayed Size in the same SQLite snapshot as the count and page.

### Transactional Tradovate Import

`ITradovateImportStore` is a purpose-specific Application boundary implemented by one Infrastructure store using one fresh `JournalDbContext` and one explicit SQLite transaction. It revalidates the selected Account and current Instrument economics, classifies durable fill identities before proposal creation, reuses a safe Instrument that appeared after Preview or creates the approved Domain Instrument, constructs every Trade through `Trade.Start(...)`/`AddExecution(...)`, and stages Instrument, Trade, execution, browse, and identity rows before one save and commit. No sequential `IInstrumentStore`/`ITradeStore` calls or generic Unit of Work are involved.

`TradovateImportedExecutions` records the allocation identity `(TradingAccountIdAtImport, BrokerSymbol, Side, ExternalExecutionId, AllocationIndex)` under a unique index; `TradeExecutionId` is its primary key, and its Trade foreign key cascades on hard deletion. Allocation index 0 represents a whole fill or a reversal's closing portion; index 1 represents its opening remainder in the opposite Trade. The ledger also stores source fill quantity, allocated quantity, price, and UTC timestamp. A reversal pair must conserve the source fill and be the final/first executions of opposite Trades. Source facts are not reconstructed from subsequently edited Trade rows.

Exact complete candidate allocation sets are skipped. Partial overlap, changed source facts, cross-Trade overlap, or changed grouping blocks the whole transaction. The same source may be intentionally imported to another explicit PTJ Account. Duplicate classification precedes Instrument creation/revalidation: an all-duplicate request returns `NoChanges` without writing. New candidates recheck Account existence and Instrument identity, canonical uniqueness, and material economics; newly ambiguous existing Instruments return `REFERENCE_DATA_CHANGED`. A compatible newly created proposal Instrument may be reused. Deleting a standalone imported Trade permits re-import; deleting only one member of a shared reversal pair leaves a partial allocation conflict that blocks replay.

Imported `TradeExecutions.Commission` and `Fees` are stored as `NULL`, never fabricated zeroes. `TradeBrowse.TotalCosts` and `NetPnL` consequently remain null while `GrossPnL` is still Domain-derived from execution prices, quantities, and the confirmed Instrument pricing snapshot. Source-reported P&amp;L remains preview evidence and is not persisted as Domain economics.

### Trade Detail Reader

`TradeDetailReader` implements `ITradeDetailReader.GetByIdAsync(...)`. It rejects `Guid.Empty`, returns `null` for a valid missing identifier, and uses a fresh no-tracking context to load exactly one Trade with its current Account and Instrument display identity. A second query loads that Trade's complete execution set in ascending sequence order; there is no N+1 query pattern.

The reader reconstructs the full Domain aggregate through `TradePersistenceMapper` and projects `TradeDetail` plus ordered `TradeExecutionDetailItem` values. Current Account/Instrument labels are presentation identity only. Historical pricing point value and currency—and all lifecycle state, exposure, costs, averages, and economics derived from them—remain authoritative from the Trade snapshot and execution history.

`TradeScreenshot` rows contain metadata and an opaque `StorageKey`; they do not contain image bytes or assert a filesystem layout. `TradeMistake` rows associate historical process evidence with a trade and do not infer severity, cost, or P&L impact.

### Setup and Mistake Classification Persistence

`Trades.TradingSetupId` is nullable and references `TradingSetups.Id` with restrictive delete behavior. The normal Trade create path can persist the initial optional Setup in the same aggregate write, and the Trade mutation store persists later assignment, replacement, or clearing. Inactive referenced Setups remain queryable for historical display, while Application validation restricts new assignments to active records.

Trading Setup details use an identifier-scoped no-tracking projection. Aggregate updates persist the complete validated Domain state, including normalized Name/Description and audit fields, without rewriting referencing Trades. Hard delete first uses a Setup-scoped `AnyAsync` reference check; the existing restrictive foreign key remains the race-safe final guard, and SQLite constraint failures are translated to a deterministic referenced result. Thus referenced Setups remain editable and deactivatable but cannot be hard deleted.

`TradeMistakes` stores separate association records rather than an embedded Trade collection. Each row has its own non-generated `Id` primary key, required `TradeId` and `TradingMistakeId` foreign keys, an optional `Note` limited to 2,000 characters, and UTC creation/update audit timestamps. Both foreign keys use restrictive delete behavior, and the unique `(TradeId, TradingMistakeId)` index prevents duplicate assignment.

Trading Mistake details use an identifier-scoped no-tracking projection. Aggregate updates persist normalized Name/Description and lifecycle state without rewriting `TradeMistake` rows. Hard delete first performs an association-scoped `AnyAsync` check over `TradeMistakes`; the restrictive foreign key remains the race-safe final guard, and SQLite constraint failures are translated to the deterministic referenced result. Referenced Mistakes therefore remain editable and deactivatable but cannot be hard deleted.

The current schema contains `TradingSetups`, `TradingMistakes`, `TradeMistakes`, the derived `TradeBrowse` table, and nullable `Trades.TradingSetupId`. It contains no current `Strategies` table or `Trades.StrategyId`; those names remain only in historical migration artifacts and tests of their removal.

## Decimal Semantics

Domain types and persistence records use `System.Decimal`. Current decimal columns use SQLite `TEXT` storage through EF Core's provider mapping. Tests prove exact round-trip behavior for authoritative decimal facts, including fractional quantities, prices, commissions, fees, account balances, instrument values, and historical trade pricing.

This representation is not a native fixed-decimal SQL type, and the persistence contract does not define general database-side `SUM`, `AVG`, numeric ordering, or numeric comparison as an analytics contract. `TradeBrowse` therefore stores the exact Domain-derived decimal plus a 58-character BINARY-collated sort key for `OpenQuantity`, `AverageEntryPrice`, and non-null `NetPnL`. The encoder scales the exact 96-bit magnitude to 28 decimal places; negative magnitudes are complemented and separated from non-negative values so ordinal text order equals `decimal.Compare` without SQLite `REAL`. Open Trades retain null `NetPnL` and `NetPnLSortKey`.

## Timestamp Semantics

Domain and persistence-record properties use `DateTimeOffset` or nullable `DateTimeOffset`. Their invariant is an explicit zero UTC offset. At the SQLite boundary, `SqliteUtcDateTimeOffsetConverter` maps them to UTC `DateTime`, which the provider stores as `TEXT`.

The converter rejects non-zero offsets rather than silently normalizing them, preserves exact ticks, and reconstructs a zero-offset `DateTimeOffset`. It exists because direct SQLite `DateTimeOffset` comparison and ordering support is insufficient for PTJ's query requirements.

Tests verify exact equality, ascending and descending ordering, inclusive `>=`/`<=` ranges, tick-level distinctions, and nullable screenshot capture timestamps.

## Migrations

The current application has seven migrations:

```text
20260908122839_InitialCreate
20260914212911_RemoveStrategies
20260917165522_AddTradeBrowseProjection
20260923074655_AddTradovateImportPersistence
20260925214352_AddTradovateFillAllocations
20260928201843_AddTopstepImportPersistence
20261004145757_AddDailyJournals
```

`InitialCreate` records the historical pre-removal schema and remains unchanged. `RemoveStrategies` removes the former catalog and association without inventing Trading Setup meaning. `AddTradeBrowseProjection` adds the one-to-one derived table, its cascading Trade FK, and indexes for opened time and exact decimal sort keys. `AddTradovateImportPersistence` makes execution costs and browse total costs nullable and adds durable account-scoped Tradovate execution identities without changing existing non-null values. `AddTradovateFillAllocations` extends that ledger with allocation index and immutable source economics and updates its unique index. Legacy rows receive allocation index 0 and retain null source economics; no historical facts are invented from mutable Trades. `AddTopstepImportPersistence` adds its separate closed-row identity ledger. `AddDailyJournals` adds only journal roots/history and their constraints, without rewriting any existing table or trading data. The latest schema has thirteen application tables and twelve foreign keys. Production schema management uses migrations and must not use `EnsureCreated`.

## Runtime Initialization

`JournalDatabaseInitializer` applies migrations and then invokes `TradeBrowseProjectionReconciler`. Reconciliation finds canonical Trades whose projection is missing or whose `ProjectionVersion` is not 2, reconstructs them through `TradePersistenceMapper`, and upserts Domain-derived rows in one transaction. It is idempotent, does not rewrite current-version rows, and propagates cancellation or failure so startup cannot continue with an incomplete browse model.

Desktop startup follows this order:

```text
start Generic Host
  -> resolve JournalDatabaseInitializer
  -> await database initialization
  -> resolve and show MainWindow
```

Initialization creates a missing `journal.db`, applies pending migrations, reconciles missing/version-stale browse projections, and is idempotent on later starts. There is no seed data, destructive recovery, automatic database deletion, fallback to `EnsureCreated`, custom retry policy, or application-owned migration lock. Migration and reconciliation exceptions propagate, are logged by the startup failure handler, and prevent the main window from being shown.

## Design-Time Tooling

`JournalDbContextDesignTimeFactory` is isolated from runtime storage. It uses SQLite `Data Source=:memory:` with foreign keys enabled and exists only to construct the model for EF tooling. It does not resolve `LocalApplicationPaths`, access the user's `journal.db`, start WPF, create a physical database, or apply migrations.

The project and `dotnet-ef` tooling currently use the EF Core 10.0.11 line. Keep the tool aligned with the project's EF Core major/version line.

## Testing Approach

Infrastructure tests cover:

- explicit mapper validation and round-trips;
- real SQLite record and aggregate round-trips;
- decimal precision characterization;
- UTC timestamp persistence and server-side queries;
- foreign-key, delete-behavior, and unique-index integrity;
- initial migration metadata and migrated-schema behavior;
- runtime initializer creation, idempotency, and cancellation;
- exact decimal sort-key ordering, Domain-to-browse parity, migration-3 projection creation followed by startup backfill, projection-version reconciliation, and transactional projection synchronization;
- `TradeStore`, `TradeMutationStore`, `TradeDeletionStore`, `ManualTradeReferenceDataReader`, `TradeListReader`, `TradeDetailReader`, and fresh-read behavior;
- Trading Setup and Trading Mistake catalog persistence, lifecycle, duplicate-name checks, and inactive visibility;
- Trade Setup assignment/clearing and Trade Mistake assignment/removal, including active-selection validation and inactive historical preservation;
- market chronology, deterministic Trade-ID tie ordering, bounded selection, open/closed and inactive-reference projections, current labels versus historical pricing, scale-in and partial-exit economics, complete detail, execution sequence and provenance, fresh contexts, missing IDs, and cancellation;
- correction replacement with preserved execution identities, recalculated economics, unchanged mistake/screenshot associations, and no duplicate rows;
- hard delete of every Trade-dependent database row while retaining catalog and unrelated records, plus post-commit screenshot cleanup outcomes;
- rollback of a new Trade root when an execution insert fails; and
- production-wired `CreateManualTradeUseCase`, full-graph, and transaction-atomicity scenarios.

Together they prove fresh database migration, fresh-context visibility, full graph rehydration, exact trade economics, historical pricing independence, inactive historical references, opaque storage-key preservation, atomic rollback after relational failure, and continued database usability afterward. Physical test databases live in unique temporary directories and are disposed and removed after each scenario.

## Developer Migration Workflow

Run EF commands from the repository root against the Infrastructure project and `JournalDbContext`:

```powershell
dotnet ef migrations list `
  --project src/PersonalTradingJournal.Infrastructure/PersonalTradingJournal.Infrastructure.csproj `
  --context JournalDbContext

dotnet ef migrations has-pending-model-changes `
  --project src/PersonalTradingJournal.Infrastructure/PersonalTradingJournal.Infrastructure.csproj `
  --context JournalDbContext
```

For a future approved schema change:

```powershell
dotnet ef migrations add <MigrationName> `
  --project src/PersonalTradingJournal.Infrastructure/PersonalTradingJournal.Infrastructure.csproj `
  --context JournalDbContext `
  --output-dir Persistence/Migrations
```

Migration generation must continue to use the design-time factory rather than `LocalApplicationPaths`, Desktop startup, or the real user database. Do not treat `dotnet ef database update` against `%LocalAppData%\PersonalTradingJournal\journal.db` as a normal development workflow; application startup applies migrations.

Before accepting a migration:

1. Review the generated migration and model snapshot.
2. Run the migrated-schema tests.
3. Run `has-pending-model-changes`.
4. Run the full restore, Release build, and test pipeline.

## Deliberately Deferred Concerns

The persistence foundation does not yet include:

- additional import formats, commission/fee source identification, and richer multi-execution correction UI beyond the current manual form;
- backup and restore;
- seed/reference-data provisioning;
- analytics-specific database queries or read models;
- WAL or busy-timeout customization;
- custom retry or concurrency layers;
- authentication, multi-user tenancy, or cloud synchronization; or
- an alternative server persistence provider.
