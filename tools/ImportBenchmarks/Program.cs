using PersonalTradingJournal.Application.Imports;
using PersonalTradingJournal.Application.Imports.Topstep;
using PersonalTradingJournal.Infrastructure.Imports.Topstep;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using PersonalTradingJournal.Application.Imports.Tradovate;
using PersonalTradingJournal.Domain.Accounts;
using PersonalTradingJournal.Infrastructure.Accounts;
using PersonalTradingJournal.Infrastructure.Imports.Tradovate;
using PersonalTradingJournal.Infrastructure.Instruments;
using PersonalTradingJournal.Infrastructure.Persistence;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
int n = args.Length == 0 ? 1000 : int.Parse(args[0]);
if (n is < 2 or > 49999 || n % 2 != 0) throw new ArgumentOutOfRangeException(nameof(args));
await using var connection = new SqliteConnection("Data Source=:memory:");
await connection.OpenAsync();
bool topstep = args.Length > 1 && args[1] == "topstep";
int sql = 0;
var transaction = new Stopwatch();
var factory = new Factory(new DbContextOptionsBuilder<JournalDbContext>().UseSqlite(connection)
    .LogTo((id, _) => id == RelationalEventId.CommandExecuted || id == RelationalEventId.TransactionStarted ||
            id == RelationalEventId.TransactionCommitted || id == RelationalEventId.TransactionRolledBack,
        data =>
        {
            if (data.EventId == RelationalEventId.CommandExecuted) sql++;
            else if (data.EventId == RelationalEventId.TransactionStarted) transaction.Start();
            else transaction.Stop();
        }).Options);
Guid account = Guid.NewGuid();
var now = DateTimeOffset.UtcNow;
await using (var context = factory.CreateDbContext())
{
    await context.Database.EnsureCreatedAsync();
    context.TradingAccounts.Add(new() { Id = account, Name = "Synthetic", ProviderName = topstep ? "Topstep" : "Tradovate",
        Currency = "USD", AccountType = TradingAccountType.Personal, IsActive = true, CreatedAtUtc = now, UpdatedAtUtc = now });
    await context.SaveChangesAsync();
}
if (topstep)
{
    var topBuilder = new TopstepImportPreviewBuilder(new TopstepCsvParser(), new TopstepTradeCandidateReconstructor(),
        new TopstepReferencePreparationService(new InstrumentReader(factory), new TradingAccountReader(factory)));
    var importer = new ImportTopstepTradesUseCase(new TopstepImportStore(factory), TimeProvider.System, new());
    foreach (var (mode, offset, expected) in new[] { ("first", 0, n), ("repeat", 0, 0), ("mixed", n / 2, n / 2) })
    {
        var csv = new StringBuilder("Id,ContractName,EnteredAt,ExitedAt,EntryPrice,ExitPrice,Fees,PnL,Size,Type,TradeDay,TradeDuration,Commissions\n");
        for (int i = offset; i < offset + n; i++)
        {
            var time = new DateTime(2026, 9, 1).AddSeconds(i * 2);
            csv.AppendLine($"S{i},MNQU6,{time:MM/dd/yyyy HH:mm:ss} +03:00,{time.AddSeconds(1):MM/dd/yyyy HH:mm:ss} +03:00,100,101,0.72,2,1,Long,{time:MM/dd/yyyy} 00:00:00 -05:00,00:00:01,0.50");
        }
        byte[] bytes = Encoding.UTF8.GetBytes(csv.ToString());
        GC.Collect();
        sql = 0;
        transaction.Reset();
        var clock = Stopwatch.StartNew();
        long baseline = GC.GetTotalAllocatedBytes(true);
        var preview = await topBuilder.BuildAsync("rows.csv", new MemoryStream(bytes), account,
            TopstepCostInterpretation.SeparateReportedRoundTurnTotalsUsd);
        if (!preview.IsEligibleForReview) throw new InvalidOperationException(preview.Diagnostics.Last().Message);
        long rebuilt = clock.ElapsedMilliseconds;
        preview = await importer.ReviewAsync(preview);
        if (preview.Impact!.Rows.Count(c => c.Action == ImportAction.New) != expected)
            throw new InvalidOperationException("Incorrect TopstepX preview");
        long classified = clock.ElapsedMilliseconds;
        var result = await importer.ImportAsync(preview, new(preview.SnapshotFingerprint,
            preview.CreationProposals.Select(p => p.CanonicalSymbol).ToArray()), "rows.csv", new MemoryStream(bytes));
        if (result.ImportedTradeCount != expected || result.SkippedDuplicateTradeCount != n - expected)
            throw new InvalidOperationException(result.Message ?? "Incorrect counts");
        Console.WriteLine($"{n} {mode} ms={clock.ElapsedMilliseconds} rebuildMs={rebuilt} reviewMs={classified-rebuilt} transactionMs={transaction.ElapsedMilliseconds} allocatedMiB={(GC.GetTotalAllocatedBytes(true)-baseline)>>20} peakProcessMiB={Process.GetCurrentProcess().PeakWorkingSet64>>20} sql={sql}");
    }
    await CheckHistoryAsync();
    return;
}

var store = new TradovateImportStore(factory);
var prepare = new TradovateImportPreparationService(new TradingAccountReader(factory));
var resolver = new TradovateInstrumentResolver(new InstrumentReader(factory));
var builder = new TradovateImportPreviewBuilder();
var parser = new TradovateCsvParser();
var reconstructor = new TradovateExecutionReconstructor();
var useCase = new ImportTradovateTradesUseCase(prepare, store, TimeProvider.System);

byte[] Csv(int offset)
{
    var csv = new StringBuilder("symbol,_priceFormat,_priceFormatType,_tickSize,buyFillId,sellFillId,qty,buyPrice,sellPrice,pnl,boughtTimestamp,soldTimestamp,duration\n");
    for (int i = offset; i < offset + n; i++)
    {
        var time = new DateTime(2026, 9, 1).AddSeconds(i * 2);
        csv.AppendLine($"MNQU6,2,0,0.25,B{i},S{i},1,100,101,$2.00,{time:MM/dd/yyyy HH:mm:ss},{time.AddSeconds(1):MM/dd/yyyy HH:mm:ss},1sec");
    }
    return Encoding.UTF8.GetBytes(csv.ToString());
}

async Task Run(string mode, int offset, int expected)
{
    using var file = new MemoryStream(Csv(offset));
    GC.Collect();
    sql = 0;
    transaction.Reset();
    long allocated = GC.GetTotalAllocatedBytes(true);
    var watch = Stopwatch.StartNew();
    var parsed = await parser.ParseAsync(file);
    var reconstruction = reconstructor.Reconstruct(parsed);
    var resolution = await resolver.ResolveAsync(reconstruction);
    var preparation = await prepare.PrepareAsync(reconstruction, resolution, account);
    long before = watch.ElapsedMilliseconds;
    var preview = builder.Build("synthetic.csv", parsed, reconstruction, preparation);
    if (!preview.IsReadyForConfirmation) throw new InvalidOperationException(preview.Diagnostics.Last().Message);
    long previewMs = watch.ElapsedMilliseconds - before;
    preview = await useCase.ReviewAsync(preview, preparation);
    if (preview.Impact!.Rows.Count(c => c.Action == ImportAction.New) != expected)
        throw new InvalidOperationException("Incorrect preview");
    long reviewMs = watch.ElapsedMilliseconds - before - previewMs;
    // Explicitly exercise the transactional recheck even on a full replay.
    var result = await useCase.ImportAsync(preview);
    if (result.ImportedTradeCount != expected || result.SkippedDuplicateTradeCount != n - expected)
        throw new InvalidOperationException(result.Message ?? "Incorrect counts");
    Console.WriteLine($"{n} {mode} ms={watch.ElapsedMilliseconds} projectionMs={previewMs} reviewMs={reviewMs} transactionMs={transaction.ElapsedMilliseconds} allocatedMiB={(GC.GetTotalAllocatedBytes(true)-allocated)>>20} peakProcessMiB={Process.GetCurrentProcess().PeakWorkingSet64>>20} sql={sql}");
}

await Run("first", 0, n);
await Run("repeat", 0, 0);
await Run("mixed", n / 2, n / 2);
await CheckHistoryAsync();
using var cts = new CancellationTokenSource();
var rows = await parser.ParseAsync(new MemoryStream(Csv(0)));
// A dedicated cancel thread avoids folding thread-pool starvation into the response time.
var timer = Stopwatch.StartNew();
long requested = 0;
var cancelThread = new Thread(() =>
{
    Thread.Sleep(2);
    Interlocked.Exchange(ref requested, timer.ElapsedTicks);
    cts.Cancel();
});
cancelThread.Start();
try { reconstructor.Reconstruct(rows, cts.Token); Console.WriteLine("Reconstruction finished before cancellation"); }
catch (OperationCanceledException)
{
    long elapsed = timer.ElapsedTicks;
    Console.WriteLine($"Cancellation response {(elapsed - Interlocked.Read(ref requested)) * 1000d / Stopwatch.Frequency:F2}ms");
}
finally { cancelThread.Join(); }

async Task CheckHistoryAsync()
{
    await using var db = factory.CreateDbContext();
    var batches = await db.ImportBatches.OrderByDescending(b => b.Imported).ToArrayAsync();
    if (batches.Length != 2 || batches[0].Imported != n || batches[0].Skipped != 0 ||
        batches[1].Imported != n / 2 || batches[1].Skipped != n / 2)
        throw new InvalidOperationException("Incorrect import history counts");
    foreach (var batch in batches)
    {
        var links = db.ImportBatchTrades.Where(t => t.BatchId == batch.Id);
        if (await links.Select(t => t.TradeId).Distinct().CountAsync() != batch.Imported ||
            await links.AnyAsync(t => t.TradeId == null || t.Position < 1 || t.Position > batch.Imported))
            throw new InvalidOperationException("Incorrect import history links");
    }
    Console.WriteLine($"Verified two history entries with {n + n / 2} linked trades.");
}

sealed class Factory(DbContextOptions<JournalDbContext> options) : IDbContextFactory<JournalDbContext>
{
    public JournalDbContext CreateDbContext() => new(options);
}
