# Import performance and verification

## Reproduce the measurements

Run the [benchmark](../tools/ImportBenchmarks/Program.cs) from the repository root in PowerShell with the project .NET SDK.

```powershell
dotnet build tools/ImportBenchmarks -c Release
foreach ($provider in 'tradovate', 'topstep') {
    foreach ($n in 1000, 4000, 49000) {
        dotnet tools/ImportBenchmarks/bin/Release/net10.0/ImportBenchmarks.dll $n $provider
    }
}
```

Each process creates its own in-memory SQLite database. Each synthetic MNQ trade has two sides. After importing N rows the benchmark replays all N, then shifts the range by N/2 so exactly half are new. Every run checks the preview classification and saved counts. The benchmark deliberately exercises the storage recheck even on complete replays. Desktop stops at preview in that case. No user database or external export is needed.

## Stage 7 history checks

The benchmark checks the two saved batches, their new and skipped counts and the distinct linked trades in each batch outside the measured imports. On 2026-12-17 both providers passed all three sequences below on local Windows Release. The middle run replays every row and adds no history.

| Input rows per run | New trades on first import | New trades on mixed import | Saved batches | Trade links |
|---:|---:|---:|---:|---:|
| 1,000 | 1,000 | 500 | 2 | 1,500 |
| 4,000 | 4,000 | 2,000 | 2 | 6,000 |
| 49,000 | 49,000 | 24,500 | 2 | 73,500 |

At 49,000 rows, first / repeat / mixed SQL command counts were 294,012 / 8 / 147,011 for Tradovate and 245,207 / 204 / 122,706 for TopstepX. Compared with stage 6, each writing run added two statements, one for the batch and one for the links. The repeat counts stayed unchanged. Builds and tests overlapped with these runs, so timing comparisons would be unreliable.

## Measurements before import history

The following measurements cover stages 1–6, before the history migration. Current imports also compute fingerprints and save one batch with links for changed trades.

### Comparison with the first three stages

Local Windows Release measurements on 2026-12-17. These paired Tradovate Performance runs used the same formatted EF command logging and included confirmation. The initial version at `ee5d29b` had no durable preview classification. Each cell reports initial → revised. Time includes parsing, reconstruction, preparation, preview and storage. Allocation totals include transient objects and logging. Peak working set is the process high-water mark to that point. SQL counts include both reads and writes.

| Rows | Input | Total ms | Allocated MiB | Peak MiB | SQL commands |
|---:|---|---:|---:|---:|---:|
| 1000 | first | 2836 → 3080 | 210 → 212 | 121 → 118 | 6007 → 6010 |
| 1000 | repeat | 167 → 342 | 23 → 30 | 121 → 118 | 5 → 8 |
| 1000 | mixed | 946 → 1221 | 113 → 117 | 121 → 118 | 3006 → 3009 |
| 4000 | first | 6129 → 6102 | 811 → 813 | 204 → 152 | 24007 → 24010 |
| 4000 | repeat | 573 → 785 | 89 → 116 | 204 → 152 | 5 → 8 |
| 4000 | mixed | 1884 → 1694 | 447 → 456 | 204 → 158 | 12006 → 12009 |
| 49000 | first | 38023 → 41363 | 9701 → 9798 | 1526 → 567 | 294007 → 294010 |
| 49000 | repeat | 3949 → 7628 | 1108 → 1450 | 1542 → 567 | 5 → 8 |
| 49000 | mixed | 28613 → 20050 | 5429 → 5597 | 1542 → 699 | 147006 → 147009 |

Flushing 500 new trades at a time bounds EF tracking while one transaction protects every batch. The largest first import used less peak memory and took longer. Complete replays cost more in this comparison because the benchmark explicitly performs both preview and confirmation. A verified Trade review fetches all affected identities and checks stored trades, executions and browse rows in groups of up to 400. The regression test for two reversal trades checks five commands including the cross-provider lookup. Trade items in the UI are paged in groups of 20.

### Instrumented runs

The current benchmark counts EF events without formatting SQL and also times the write transaction. Compare rows within this table using that instrumentation. The review column covers the extra database classification. The build column measures only projection for Tradovate and the complete read, parse, reconstruction, preparation, economics and fingerprint for TopstepX. Transaction time excludes TopstepX file parsing and fingerprint reconstruction. Values are milliseconds except where labeled.

| Provider | Rows | Input | Total | Build | Review | Transaction | Allocated MiB | Peak MiB | SQL commands |
|---|---:|---|---:|---:|---:|---:|---:|---:|---:|
| Tradovate | 1000 | first | 4314 | 76 | 345 | 2702 | 151 | 120 | 6010 |
| Tradovate | 1000 | repeat | 348 | 6 | 130 | 72 | 30 | 120 | 8 |
| Tradovate | 1000 | mixed | 1612 | 16 | 104 | 1311 | 87 | 120 | 3009 |
| Tradovate | 4000 | first | 7160 | 121 | 299 | 5306 | 562 | 151 | 24010 |
| Tradovate | 4000 | repeat | 1053 | 19 | 339 | 290 | 116 | 151 | 8 |
| Tradovate | 4000 | mixed | 2018 | 82 | 191 | 1358 | 332 | 165 | 12009 |
| Tradovate | 49000 | first | 38478 | 406 | 675 | 32729 | 6751 | 605 | 294010 |
| Tradovate | 49000 | repeat | 7689 | 283 | 2743 | 2041 | 1453 | 605 | 8 |
| Tradovate | 49000 | mixed | 17893 | 253 | 1236 | 14022 | 4074 | 679 | 147009 |
| TopstepX | 1000 | first | 6043 | 1687 | 128 | 3910 | 130 | 122 | 5013 |
| TopstepX | 1000 | repeat | 624 | 317 | 41 | 40 | 17 | 122 | 12 |
| TopstepX | 1000 | mixed | 3905 | 613 | 204 | 2340 | 69 | 122 | 2512 |
| TopstepX | 4000 | first | 10246 | 2113 | 267 | 7063 | 486 | 156 | 20025 |
| TopstepX | 4000 | repeat | 1492 | 731 | 132 | 95 | 66 | 156 | 24 |
| TopstepX | 4000 | mixed | 2168 | 425 | 70 | 1259 | 261 | 173 | 10024 |
| TopstepX | 49000 | first | 48829 | 6949 | 1140 | 35594 | 5676 | 496 | 245205 |
| TopstepX | 49000 | repeat | 10681 | 4169 | 1128 | 1212 | 767 | 507 | 204 |
| TopstepX | 49000 | mixed | 54386 | 5899 | 1169 | 40090 | 3180 | 591 | 122704 |

Tradovate cancellation during reconstruction took 0.96, 6.66 and 0.95 ms respectively from the cancellation request on a dedicated thread to the caught exception. The earlier timer-based measurement included thread scheduling, so these numbers cannot establish a speedup over the original cancellation time. A separate SQLite test cancels after the first 500 trades reach SQL and verifies rollback of all trade data and the proposed instrument.

These are single observations with cold starts and shared machine load, including an overlapping build during the largest mixed TopstepX run. They are diagnostic measurements. Real disk I/O, a live WPF window, large verified-cost files and a long existing journal can change both latency and memory use. The 49,000-row inputs fit inside the 50,000-record and 16 MiB limits. Different column lengths can hit the byte limit sooner.
