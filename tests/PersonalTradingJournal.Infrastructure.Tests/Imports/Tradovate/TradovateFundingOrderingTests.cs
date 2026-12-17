using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalTradingJournal.Application.Accounts;
using PersonalTradingJournal.Application.Imports.Tradovate;
using PersonalTradingJournal.Domain.Trades;
using PersonalTradingJournal.Infrastructure.Imports.Tradovate;
using PersonalTradingJournal.Infrastructure.Tests.Persistence;

namespace PersonalTradingJournal.Infrastructure.Tests.Imports.Tradovate;

public sealed class TradovateFundingOrderingTests
{
    private const string Performance = "symbol,_priceFormat,_priceFormatType,_tickSize,buyFillId,sellFillId,qty,buyPrice,sellPrice,pnl,boughtTimestamp,soldTimestamp,duration\n" +
        "MNQZ6,-2,0,0.25,BUY,SELL,1,100,101,$2.00,11/16/2026 01:00:02,11/16/2026 01:00:02,0sec";
    private const string Fills = "_id,Fill ID,Account,Contract,B/S,Quantity,Price,Timestamp,_timestamp,_tradeDate,commission,_active\n" +
        "SELL,SELL,SIM-COST,MNQZ6,Sell,1,101,11/16/2026 01:00:02,2026-11-15 23:00:02.649Z,2026-11-16,0.52,true\n" +
        "BUY,BUY,SIM-COST,MNQZ6,Buy,1,100,11/16/2026 01:00:02,2026-11-15 23:00:02.720Z,2026-11-16,0.52,true";
    private const string Cash = "Account,Transaction ID,Timestamp,Date,Delta,Amount,Cash Change Type,Currency,Contract\n" +
        "SIM-COST,FUND,11/15/2026 12:00:00,2026-11-15,100,100,Fund Transaction,USD,\n" +
        "SIM-COST,C1,11/16/2026 01:00:02,2026-11-16,-0.52,99.48,Commission,USD,MNQZ6\n" +
        "SIM-COST,C2,11/16/2026 01:00:02,2026-11-16,-0.52,98.96,Commission,USD,MNQZ6\n" +
        "SIM-COST,P1,11/16/2026 01:00:02,2026-11-16,2,100.96,Trade Paired,USD,MNQZ6";

    [Theory]
    [InlineData("Quantity")]
    [InlineData("Price")]
    [InlineData("commission")]
    public async Task CashGroupingIsNotAllowedInFills(string field)
    {
        var lines = Fills.Split('\n');
        var columns = lines[1].Split(',');
        columns[Array.IndexOf(lines[0].Split(','), field)] = "\"1,234.00\"";
        lines[1] = string.Join(',', columns);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(string.Join('\n', lines)));
        var error = await Assert.ThrowsAsync<TradovateCostSourceException>(() =>
            new TradovateCostCsvParser().ParseFillsAsync(stream));
        Assert.Contains($"line 2, field {field}", error.Message);
    }

    [Fact]
    public async Task ExactInstantsResolveShortAndFundingIsDisclosureOnlyIncludingReplay()
    {
        await using var db = await ReaderTestDatabase.CreateAsync();
        var request = await TradovateVerifiedCostTests.Prepare(db, Performance, Fills, Cash);
        var candidate = Assert.Single(request.Preparation.PreparedCandidates);
        Assert.Equal(ExecutionSide.Sell, candidate.OrderedExecutions[0].Side);
        Assert.Equal(new DateTimeOffset(2026, 11, 15, 23, 0, 2, TimeSpan.Zero).AddMilliseconds(649), candidate.OrderedExecutions[0].ExecutedAtUtc);
        var verified = TradovateCostReconciler.Reconcile(request.Preparation, request.MatchedPairs!, request.CostSources!);
        Assert.Equal(2m, verified.Gross); Assert.Equal(1.04m, verified.Costs); Assert.Equal(.96m, verified.Net);
        Assert.Equal(100m, verified.FundingTotal); Assert.Equal(100.96m, verified.EndingCashBalance);
        Assert.Equal(100.96m, verified.TotalCashMovement);
        var store = new TradovateImportStore(db.ContextFactory);
        Assert.Equal(1, (await store.ImportAsync(request)).ImportedTradeCount);
        await using var context = await db.ContextFactory.CreateDbContextAsync();
        var original = Assert.Single(await context.Trades.AsNoTracking().ToArrayAsync());
        var executions = await context.TradeExecutions.AsNoTracking().OrderBy(e => e.Id).ToArrayAsync();
        Assert.Equal(TradovateImportStatus.NoChanges, (await store.ImportAsync(request)).Status);
        Assert.Equal(original.Id, Assert.Single(await context.Trades.AsNoTracking().ToArrayAsync()).Id);
        Assert.Equal(executions.Select(e => e.Id), (await context.TradeExecutions.AsNoTracking().OrderBy(e => e.Id).ToArrayAsync()).Select(e => e.Id));
        var balance = Assert.Single(await db.ServiceProvider.GetRequiredService<ITradingAccountBalanceReader>().GetAllWithBalancesAsync()).CurrentBalance!;
        Assert.Equal(.96m, balance.Value); // funding is never added to starting capital
    }

    [Theory]
    [InlineData("duplicate-id")]
    [InlineData("two-funding")]
    [InlineData("account")]
    [InlineData("currency")]
    [InlineData("opening-balance")]
    [InlineData("continuity")]
    [InlineData("late")]
    [InlineData("date")]
    [InlineData("empty-id")]
    public async Task InvalidFundingBlocksEntireWrite(string fault)
    {
        await using var db = await ReaderTestDatabase.CreateAsync();
        var request = await TradovateVerifiedCostTests.Prepare(db, Performance, Fills, Cash);
        var cash = request.CostSources!.Cash.ToArray();
        cash[0] = fault switch
        {
            "duplicate-id" => cash[0] with { Id = cash[1].Id },
            "account" => cash[0] with { Account = "OTHER" },
            "currency" => cash[0] with { Currency = "EUR" },
            "opening-balance" => cash[0] with { Balance = 101m },
            "late" => cash[0] with { LocalTimestamp = cash[1].LocalTimestamp },
            "date" => cash[0] with { TradingDate = cash[1].TradingDate },
            "empty-id" => cash[0] with { Id = "" },
            _ => cash[0]
        };
        if (fault == "continuity") cash[1] = cash[1] with { Balance = 99m };
        if (fault == "two-funding") cash = cash.Prepend(cash[0] with { Id = "FUND2" }).ToArray();
        var result = await new TradovateImportStore(db.ContextFactory).ImportAsync(request with { CostSources = new(request.CostSources.Fills, cash) });
        Assert.Equal(TradovateImportStatus.Blocked, result.Status);
        await using var context = await db.ContextFactory.CreateDbContextAsync();
        Assert.Empty(await context.Trades.ToArrayAsync());
        Assert.Empty(await context.TradeExecutions.ToArrayAsync());
    }

    [Theory]
    [InlineData("0,100,Fund Transaction,USD,", "positive whole-cent")]
    [InlineData("-1,100,Fund Transaction,USD,", "positive whole-cent")]
    [InlineData("100.001,100,Fund Transaction,USD,", "positive whole-cent")]
    [InlineData("100,100,Fund Transaction,USD,MNQZ6", "empty Contract")]
    [InlineData("100,100,Unknown Funding,USD,", "Unsupported Cash History movement")]
    public async Task MalformedFundingAndUnknownMovementsRemainBlocked(string replacement, string error)
    {
        using var cash = Stream(Cash.Replace("100,100,Fund Transaction,USD,", replacement));
        Assert.Contains(error, (await Assert.ThrowsAsync<TradovateCostSourceException>(() => new TradovateCostCsvParser().ParseCashAsync(cash))).Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PerformanceOnlyAndExactTiesRemainAmbiguous(bool exactTie)
    {
        using var source = Stream(Performance);
        var parsed = await new TradovateCsvParser().ParseAsync(source);
        using var stream = Stream(Fills.Replace(".720Z", ".649Z"));
        var fills = await new TradovateCostCsvParser().ParseFillsAsync(stream);
        var reconstruction = new TradovateExecutionReconstructor().Reconstruct(parsed, fills: exactTie ? fills : null);
        Assert.False(reconstruction.IsEligibleForAutomaticImport);
        Assert.Contains(reconstruction.Diagnostics, d => d.Code == TradovateReconstructionDiagnosticCodes.TimestampOrderAmbiguous);
    }

    [Theory]
    [InlineData("id")]
    [InlineData("side")]
    [InlineData("quantity")]
    [InlineData("price")]
    [InlineData("contract")]
    [InlineData("second")]
    [InlineData("utc")]
    public async Task OrderingRequiresExactMatchingEvidence(string fault)
    {
        using var source = Stream(Performance); using var stream = Stream(Fills);
        var parsed = await new TradovateCsvParser().ParseAsync(source);
        var fills = (await new TradovateCostCsvParser().ParseFillsAsync(stream)).ToArray();
        fills[0] = fault switch
        {
            "id" => fills[0] with { Id = "OTHER" },
            "side" => fills[0] with { Side = ExecutionSide.Buy },
            "quantity" => fills[0] with { Quantity = 2m },
            "price" => fills[0] with { Price = 102m },
            "contract" => fills[0] with { Symbol = "MNQU6" },
            "second" => fills[0] with { LocalTimestamp = fills[0].LocalTimestamp.AddSeconds(1) },
            "utc" => fills[0] with { UtcTimestamp = fills[0].UtcTimestamp.AddHours(1) },
            _ => throw new ArgumentOutOfRangeException(nameof(fault))
        };
        Assert.Throws<TradovateCostSourceException>(() => new TradovateExecutionReconstructor().Reconstruct(parsed, fills: fills));
    }

    [Fact]
    public async Task ExactSequenceCannotOverrideContradictoryMatchedLotEvidence()
    {
        string performance = Performance[..Performance.IndexOf('\n')] + "\n" +
            "MNQZ6,-2,0,0.25,ENTRY,CLOSE,1,100,101,$2,11/16/2026 01:00:01,11/16/2026 01:00:02,1sec\n" +
            "MNQZ6,-2,0,0.25,COVER,OPEN,1,100,101,$2,11/16/2026 01:00:03,11/16/2026 01:00:02,1sec";
        using var source = Stream(performance);
        var parsed = await new TradovateCsvParser().ParseAsync(source);
        var fills = new[]
        {
            new TradovateCostFill("ENTRY", "SIM-COST", "MNQZ6", ExecutionSide.Buy, 1, 100, new DateTime(2026,11,16,1,0,1), new DateTimeOffset(2026,11,15,23,0,1,TimeSpan.Zero), new DateOnly(2026,11,16), .52m),
            new TradovateCostFill("CLOSE", "SIM-COST", "MNQZ6", ExecutionSide.Sell, 1, 101, new DateTime(2026,11,16,1,0,2), new DateTimeOffset(2026,11,15,23,0,2,TimeSpan.Zero).AddMilliseconds(720), new DateOnly(2026,11,16), .52m),
            new TradovateCostFill("OPEN", "SIM-COST", "MNQZ6", ExecutionSide.Sell, 1, 101, new DateTime(2026,11,16,1,0,2), new DateTimeOffset(2026,11,15,23,0,2,TimeSpan.Zero).AddMilliseconds(649), new DateOnly(2026,11,16), .52m),
            new TradovateCostFill("COVER", "SIM-COST", "MNQZ6", ExecutionSide.Buy, 1, 100, new DateTime(2026,11,16,1,0,3), new DateTimeOffset(2026,11,15,23,0,3,TimeSpan.Zero), new DateOnly(2026,11,16), .52m),
        };
        Assert.True(new TradovateExecutionReconstructor().Reconstruct(parsed).IsEligibleForAutomaticImport);
        var exact = new TradovateExecutionReconstructor().Reconstruct(parsed, fills: fills);
        Assert.False(exact.IsEligibleForAutomaticImport);
        Assert.Contains(exact.Diagnostics, d => d.Code == TradovateReconstructionDiagnosticCodes.TimestampOrderAmbiguous);
    }

    [Fact]
    public async Task SofiaRepeatedHourUsesVerifiedUtcForBothSidesAndRequiresCashEvidence()
    {
        const string first = "10/25/2026 03:55:00";
        const string second = "10/25/2026 03:05:00";
        var performance = Performance.Split('\n')[0] + $"\nMNQZ6,-2,0,0.25,BUY,SELL,1,100,101,$2.00,{first},{second},10min";
        var fills = Fills.Split('\n')[0] +
            $"\nSELL,SELL,SIM-COST,MNQZ6,Sell,1,101,{second},2026-10-25 01:05:00.000Z,2026-10-25,0.52,true" +
            $"\nBUY,BUY,SIM-COST,MNQZ6,Buy,1,100,{first},2026-10-25 00:55:00.000Z,2026-10-25,0.52,true";
        var cash = Cash.Split('\n')[0] +
            $"\nSIM-COST,C1,{first},2026-10-25,-0.52,99.48,Commission,USD,MNQZ6" +
            $"\nSIM-COST,C2,{second},2026-10-25,-0.52,98.96,Commission,USD,MNQZ6" +
            $"\nSIM-COST,P1,{second},2026-10-25,2,100.96,Trade Paired,USD,MNQZ6";
        await using var db = await ReaderTestDatabase.CreateAsync();
        var request = await TradovateVerifiedCostTests.Prepare(db, performance, fills, cash);
        var trade = Assert.Single(request.Preparation.PreparedCandidates);
        Assert.Equal(TradeDirection.Long, trade.ProvisionalDirection);
        Assert.Equal(TimeSpan.FromMinutes(10), trade.ClosedAtUtc - trade.OpenedAtUtc);
        var store = new TradovateImportStore(db.ContextFactory);
        var unsupported = request.CostSources!.Cash.ToArray();
        unsupported[0] = unsupported[0] with { LocalTimestamp = unsupported[0].LocalTimestamp.AddMinutes(-1) };
        var blocked = await store.ImportAsync(request with { CostSources = new(request.CostSources.Fills, unsupported) });
        Assert.Equal(TradovateImportStatus.Blocked, blocked.Status);
        Assert.Contains("repeated Sofia hour", blocked.Message);
        Assert.Equal(1, (await store.ImportAsync(request)).ImportedTradeCount);
    }

    private static MemoryStream Stream(string text) => new(Encoding.UTF8.GetBytes(text));
}
