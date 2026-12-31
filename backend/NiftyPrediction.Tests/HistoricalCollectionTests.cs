using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;

namespace NiftyPrediction.Tests;

public sealed class HistoricalCollectionTests
{
    [Fact]
    public void MissingOnlyCoveragePreservesValidLiveRowsWithoutRelaxingProviderQuality()
    {
        var day=new DateOnly(2026,12,31);var start=NseCalendar.Open(day);var now=NseCalendar.Close(day).AddHours(1);
        var live=new MarketCandle("BEL",CandleInterval.OneMinute,start,100,101,99,100,10,true,CandleDataQuality.Observed);
        var sparse=new MarketCandle("BEL",CandleInterval.OneMinute,start.AddMinutes(1),100,101,99,100,null,true,CandleDataQuality.Sparse);
        var unknown=new MarketCandle("BEL",CandleInterval.OneMinute,start.AddMinutes(2),100,101,99,100,10,true,CandleDataQuality.Unknown);
        Assert.Equal(new[]{start},HistoricalCandleQualityValidator.ExistingValidStarts("BEL",CandleInterval.OneMinute,day,day,[live,sparse,unknown],now));
        Assert.Empty(HistoricalCandleQualityValidator.Validate("BEL",CandleInterval.OneMinute,day,day,[live],now).Accepted);
        Assert.Empty(HistoricalCandleQualityValidator.ExistingValidStarts("BEL",CandleInterval.OneMinute,day,day,[live,live],now));
        Assert.Equal(CandleDataQuality.Observed,live.DataQuality);Assert.Null(sparse.Volume);
        var five=new MarketCandle("NIFTY",CandleInterval.FiveMinutes,start,100,101,99,100,null,true,CandleDataQuality.Complete);
        Assert.Single(HistoricalCandleQualityValidator.ExistingValidStarts("NIFTY",CandleInterval.FiveMinutes,day,day,[five],now));
    }
    [Fact]
    public void ObservedEightThousandRowTruncationRecoversOnlyMissingPrefix()
    {
        var first = new DateOnly(2025,1,1);
        var last = new DateOnly(2025,1,30);
        var expected = HistoricalCandleBackfillService.ExpectedStarts("BEL",CandleInterval.OneMinute,first,last);
        Assert.Equal(8250,expected.Count);
        var truncated = expected.TakeLast(8000).ToHashSet();
        var recovery = HistoricalCandleBackfillService.MissingRanges(expected,truncated,CandleInterval.OneMinute,true);
        var range=Assert.Single(recovery);
        Assert.Equal(expected[0],range.From);
        Assert.Equal(expected[249].AddMinutes(1),range.To);
        Assert.Equal(250,expected.Count(t=>t>=range.From && t<range.To));
        Assert.DoesNotContain(truncated,t=>t>=range.From && t<range.To);
        var plan=HistoricalCollectionPlanner.Create(new HistoricalCollectionPlanRequest(first,last,["BEL"],[CandleInterval.OneMinute]));
        Assert.Equal(8250,plan.ExpectedSlots);
        Assert.All(plan.Chunks,c=>Assert.InRange(c.ExpectedSlots,0,6000));
        var custom=HistoricalCollectionPlanner.Create(new HistoricalCollectionPlanRequest(first,last,["BEL"],[CandleInterval.OneMinute],true,3000));
        Assert.All(custom.Chunks,c=>Assert.InRange(c.ExpectedSlots,0,3000));
        Assert.NotEqual(plan.ConfigurationIdentity,custom.ConfigurationIdentity);
    }

    [Fact]
    public async Task ArchivedEightThousandRowResponseResumesWithoutDuplicateInserts()
    {
        var first=new DateOnly(2025,1,1);
        var last=new DateOnly(2025,1,30);
        var expected=HistoricalCandleBackfillService.ExpectedStarts("BEL",CandleInterval.OneMinute,first,last);
        var repository=new MemoryRepository();
        var archived=expected.TakeLast(8000).Select(t=>new MarketCandle("BEL",CandleInterval.OneMinute,t,100,101,99,100,10,true,CandleDataQuality.HistoricalValidated)).ToArray();
        await repository.UpsertAsync(archived,CancellationToken.None);
        var source=new ExactRangeSource();
        var service=new HistoricalCandleBackfillService(new Resolver(),source,repository,new MemoryStatuses(),new MemoryCheckpoints());
        var result=await service.RunAsync(new BackfillRequest("BEL",CandleInterval.OneMinute,first,last,true),CancellationToken.None);
        Assert.Equal("Completed",result.Status);
        Assert.Equal(250,result.InsertedCandles);
        Assert.Equal(0,result.SkippedDuplicates);
        Assert.Equal(8250,repository.Count);
        Assert.Equal(1,source.Calls);
    }

    [Fact]
    public void RecoveryDefersObservedIndexTailOnlyAndKeepsEarlierGap()
    {
        var day=new DateOnly(2026,8,3);
        var expected=HistoricalCandleBackfillService.ExpectedStarts("BANKNIFTY",CandleInterval.FiveMinutes,day,day);
        var present=expected.Take(72).Skip(1).ToHashSet();
        var deferred=HistoricalCandleBackfillService.DeferredIndexTail("BANKNIFTY",expected,present);
        Assert.Equal(3,deferred.Count);
        Assert.DoesNotContain(expected[0],deferred);
        Assert.Empty(HistoricalCandleBackfillService.DeferredIndexTail("BANKNIFTY",expected,[]));
        present.UnionWith(deferred);
        var range=Assert.Single(HistoricalCandleBackfillService.MissingRanges(expected,present,CandleInterval.FiveMinutes,true));
        Assert.Equal(expected[0],range.From);
        Assert.Equal(expected[0].AddMinutes(5),range.To);
    }
    [Fact]
    public void PilotCalendarAndClosedBoundaryAreCorrect()
    {
        var first = new DateOnly(2024, 2, 8);
        var last = new DateOnly(2024, 2, 11);
        var slots = HistoricalCandleBackfillService.ExpectedStarts("BEL", CandleInterval.OneMinute, first, last);
        Assert.Equal(750, slots.Count);
        var range = HistoricalCandleBackfillService.ToProviderRange(slots, CandleInterval.OneMinute);
        Assert.Equal(new DateTimeOffset(2024,2,8,9,15,0,TimeSpan.FromHours(5.5)), range.From);
        Assert.Equal(new DateTimeOffset(2024,2,9,15,30,0,TimeSpan.FromHours(5.5)), range.To);
        Assert.True(NseCalendar.Known(new DateOnly(2024,3,2)));
        Assert.Equal(105, NseCalendar.Minutes(new DateOnly(2024,3,2), "BEL"));
        Assert.Equal(60, NseCalendar.Minutes(new DateOnly(2024,11,1), "BEL"));
    }

    [Fact]
    public void SplitSessionsExcludeBreakAndRateLimitRequiresExplicitEvidence()
    {
        foreach (var day in new[] {new DateOnly(2024,3,2),new DateOnly(2024,5,18)})
        {
            var slots = HistoricalCandleBackfillService.ExpectedStarts("BEL",CandleInterval.FiveMinutes,day,day);
            Assert.Equal(21,slots.Count);
            Assert.DoesNotContain(slots,t=>t.ToOffset(TimeSpan.FromMinutes(330)).Hour==10);
            Assert.False(NseCalendar.Contains(NseCalendar.Open(day).AddMinutes(50),"BEL",5));
        }
        Assert.True(SmartApiHistoricalCandleClient.IsRateLimit(null,"Access denied because of exceeding rate limit"));
        Assert.False(SmartApiHistoricalCandleClient.IsRateLimit("ACCESS_DENIED","IP not whitelisted"));
    }
    [Fact]
    public void ThreeYearPlanUsesProviderCapsAndRequiredDefaultPairs()
    {
        var plan = HistoricalCollectionPlanner.Create(new HistoricalCollectionPlanRequest(
            new DateOnly(2024, 1, 1), new DateOnly(2026, 12, 31)));
        Assert.Contains(plan.Chunks, x => x.Symbol == "BEL" && x.Interval == CandleInterval.OneMinute);
        Assert.Contains(plan.Chunks, x => x.Symbol == "BEL" && x.Interval == CandleInterval.FiveMinutes);
        Assert.Contains(plan.Chunks, x => x.Symbol == "NIFTY" && x.Interval == CandleInterval.FiveMinutes);
        Assert.DoesNotContain(plan.Chunks, x => x.Symbol != "BEL" && x.Interval == CandleInterval.OneMinute);
        Assert.All(plan.Chunks.Where(x => x.Interval == CandleInterval.OneMinute), x => Assert.InRange(x.ToDate.DayNumber - x.FromDate.DayNumber + 1, 1, 30));
        Assert.All(plan.Chunks.Where(x => x.Interval == CandleInterval.FiveMinutes), x => Assert.InRange(x.ToDate.DayNumber - x.FromDate.DayNumber + 1, 1, 100));
        Assert.Equal(0, plan.UnverifiedDateCount);
        Assert.Contains(plan.Chunks, x => x.FromDate == new DateOnly(2024,3,2) && x.ToDate == x.FromDate);
    }

    [Fact]
    public void CollectionProgressIsWeightedByExpectedSlots()
    {
        var now = DateTimeOffset.UtcNow;
        var checkpoint = new HistoricalCollectionCheckpoint(new string('a', 64), "config", "BEL", CandleInterval.OneMinute,
            new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 2), HistoricalCollectionState.Running,
            [new HistoricalChunkCheckpoint(new string('b', 64), "BEL", CandleInterval.OneMinute,
                 new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 1), 360, HistoricalChunkState.Completed, 360, 360, 0, 0, null, now),
             new HistoricalChunkCheckpoint(new string('c', 64), "BEL", CandleInterval.OneMinute,
                 new DateOnly(2026, 7, 2), new DateOnly(2026, 7, 2), 360, HistoricalChunkState.Failed, 120, 120, 0, 1, "partial", now)], now, now);
        Assert.Equal(50, HistoricalCollectionPlanner.CompletionPercent(checkpoint));
    }

    [Fact]
    public void CalendarBoundarySplitsKnownAndUnverifiedChunks()
    {
        var plan = HistoricalCollectionPlanner.Create(new HistoricalCollectionPlanRequest(
            new DateOnly(2023, 12, 28), new DateOnly(2024, 1, 4), ["BEL"], [CandleInterval.OneMinute]));
        Assert.All(plan.Chunks, x => Assert.True(x.UnverifiedDates.Count == 0 || x.UnverifiedDates.Count == x.ToDate.DayNumber - x.FromDate.DayNumber + 1));
        Assert.Contains(plan.Chunks, x => x.UnverifiedDates.Count == 0);
        Assert.Contains(plan.Chunks, x => x.UnverifiedDates.Count > 0);
    }

    [Fact]
    public void QualityValidationRejectsDuplicateAndUnavailableEquityVolumeButAllowsIndexVolumeSentinel()
    {
        var day = new DateOnly(2026, 12, 24);
        var start = HistoricalCandleBackfillService.ExpectedStarts("BEL", CandleInterval.OneMinute, day, day)[0];
        var valid = new MarketCandle("BEL", CandleInterval.OneMinute, start, 100, 101, 99, 100, 5,
            true, CandleDataQuality.HistoricalValidated);
        var zeroVolume = new MarketCandle("BEL", CandleInterval.OneMinute, start.AddMinutes(1), 100, 101, 99, 100, 0,
            true, CandleDataQuality.HistoricalValidated);
        var validUnique = new MarketCandle("BEL", CandleInterval.OneMinute, start.AddMinutes(2), 100, 101, 99, 100, 5,
            true, CandleDataQuality.HistoricalValidated);
        var result = HistoricalCandleQualityValidator.Validate("BEL", CandleInterval.OneMinute, day, day,
            [valid, valid, zeroVolume, validUnique], DateTimeOffset.Parse("2026-12-25T00:00:00Z"));
        Assert.Single(result.Accepted);
        Assert.Equal(2, result.Counts.Duplicate);
        Assert.Equal(1, result.Counts.InvalidVolume);

        var index = new MarketCandle("NIFTY", CandleInterval.FiveMinutes, start, 100, 101, 99, 100, 0,
            true, CandleDataQuality.HistoricalValidated);
        var indexResult = HistoricalCandleQualityValidator.Validate("NIFTY", CandleInterval.FiveMinutes, day, day,
            [index], DateTimeOffset.Parse("2026-12-25T00:00:00Z"));
        Assert.Single(indexResult.Accepted);
    }

    [Fact]
    public async Task FileCheckpointsSurviveStoreRestartAndReplaceAtomically()
    {
        var directory = Path.Combine(Path.GetTempPath(), "bel-checkpoint-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var store = new FileHistoricalCheckpointStore(directory);
            var key = new string('a', 64);
            var chunkKey = new string('b', 64);
            var now = DateTimeOffset.UtcNow;
            var value = new HistoricalCollectionCheckpoint(key, "config-v1", "BEL", CandleInterval.OneMinute,
                new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 1), HistoricalCollectionState.Running,
                [new HistoricalChunkCheckpoint(chunkKey, "BEL", CandleInterval.OneMinute, new DateOnly(2026, 7, 1),
                    new DateOnly(2026, 7, 1), 360, HistoricalChunkState.Completed, 250, 250, 0, 0, null, now)], now, now);
            await store.SaveAsync(value, CancellationToken.None);
            var restarted = new FileHistoricalCheckpointStore(directory);
            var loaded = await restarted.GetAsync(key, CancellationToken.None);
            Assert.Equal(HistoricalChunkState.Completed, Assert.Single(loaded!.Chunks).State);
            var latest = await restarted.GetLatestAsync(CancellationToken.None);
            Assert.Equal(key, latest!.CollectionKey);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task RawProviderResponseArchivePersistsOnlyRawPayloadAndProvenance()
    {
        var directory = Path.Combine(Path.GetTempPath(), "bel-raw-archive-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var archive = new FileHistoricalRawResponseArchive(directory);
            await archive.ArchiveAsync(new HistoricalRawResponse("AngelOneSmartAPI",
                "/rest/secure/angelbroking/historical/v1/getCandleData", "BEL", "NSE", "123",
                CandleInterval.OneMinute, DateTimeOffset.Parse("2026-07-01T03:45:00Z"),
                DateTimeOffset.Parse("2026-07-01T09:45:00Z"), DateTimeOffset.Parse("2026-12-29T10:00:00Z"),
                "{\"status\":true,\"data\":[[\"2026-07-01T09:15:00+05:30\",100,101,99,100,50]]}"), CancellationToken.None);
            var file = Assert.Single(Directory.GetFiles(directory, "*.json", SearchOption.AllDirectories));
            var saved = await File.ReadAllTextAsync(file);
            Assert.Contains("AngelOneSmartAPI", saved);
            Assert.Contains("2026-07-01T09:15:00", saved);
            Assert.Contains("05:30", saved);
            Assert.DoesNotContain("jwt", saved, StringComparison.OrdinalIgnoreCase);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task PartialChunkIsNotCompletedAndCanResumeAfterRestart()
    {
        var directory = Path.Combine(Path.GetTempPath(), "bel-partial-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var checkpoints = new FileHistoricalCheckpointStore(directory);
            var source = new PartialThenCompleteSource();
            var candles = new MemoryRepository();
            var statuses = new MemoryStatuses();
            var service = new HistoricalCandleBackfillService(new Resolver(), source, candles, statuses, checkpoints);
            var request = new BackfillRequest("BEL", CandleInterval.FiveMinutes,
                new DateOnly(2026, 12, 24), new DateOnly(2026, 12, 24));
            var partial = await service.RunAsync(request, CancellationToken.None);
            Assert.Equal("Failed", partial.Status);
            var checkpoint = await checkpoints.GetLatestAsync(CancellationToken.None);
            Assert.Equal(HistoricalChunkState.Failed, Assert.Single(checkpoint!.Chunks).State);
            Assert.Contains("Partial response", checkpoint.Chunks[0].Diagnostic);
            var completed = await service.RunAsync(request, CancellationToken.None);
            Assert.Equal("Completed", completed.Status);
            Assert.Equal(2, source.Calls);
            Assert.Equal(75, candles.Count);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task MissingOnlySkipsAlreadyCoveredChunkWithoutProviderCall()
    {
        var store = new MemoryRepository();
        var day = new DateOnly(2026, 12, 24);
        var bars = HistoricalCandleBackfillService.ExpectedStarts("BEL", CandleInterval.FiveMinutes, day, day)
            .Select(x => new MarketCandle("BEL", CandleInterval.FiveMinutes, x, 100, 101, 99, 100, 100,
                true, CandleDataQuality.HistoricalValidated)).ToArray();
        await store.UpsertAsync(bars, CancellationToken.None);
        var source = new NeverCalledSource();
        var statuses = new MemoryStatuses();
        var service = new HistoricalCandleBackfillService(new Resolver(), source, store, statuses,
            new MemoryCheckpoints());
        var result = await service.RunAsync(new BackfillRequest("BEL", CandleInterval.FiveMinutes, day, day, true), CancellationToken.None);
        Assert.Equal("Completed", result.Status);
        Assert.Equal(0, source.Calls);
        Assert.Equal(1, result.CompletedChunks);
    }

    [Fact]
    public async Task PermanentEntitlementFailureStopsRemainingChunks()
    {
        var source = new PermanentFailureSource();
        var statuses = new MemoryStatuses();
        var checkpoints = new MemoryCheckpoints();
        var service = new HistoricalCandleBackfillService(new Resolver(), source, new MemoryRepository(), statuses,
            checkpoints);
        await Assert.ThrowsAsync<SmartApiException>(() => service.RunAsync(new BackfillRequest("BEL", CandleInterval.FiveMinutes,
            new DateOnly(2026, 7, 1), new DateOnly(2026, 12, 24)), CancellationToken.None));
        Assert.Equal(1, source.Calls);
        Assert.Equal(HistoricalCollectionState.Failed, (await checkpoints.GetLatestAsync(CancellationToken.None))!.State);
    }

    [Fact]
    public async Task CancellationPersistsCancelledCheckpointAndRethrows()
    {
        var store = new MemoryCheckpoints();
        var service = new HistoricalCandleBackfillService(new Resolver(), new CancelledSource(),
            new MemoryRepository(), new MemoryStatuses(), store);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.RunAsync(new BackfillRequest("BEL",
            CandleInterval.OneMinute, new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 1)), CancellationToken.None));
        var checkpoint = await store.GetLatestAsync(CancellationToken.None);
        Assert.Equal(HistoricalCollectionState.Cancelled, checkpoint!.State);
        Assert.Equal(HistoricalChunkState.Cancelled, Assert.Single(checkpoint.Chunks).State);
    }

    private sealed class Resolver : IInstrumentResolver
    {
        public Task<ResolvedInstrument> ResolveAsync(string symbol, CancellationToken cancellationToken) =>
            Task.FromResult(new ResolvedInstrument(symbol, "NSE", "123"));
    }
    private sealed class ExactRangeSource : IHistoricalCandleSource
    {
        public int Calls {get;private set;}
        public Task<IReadOnlyList<MarketCandle>> GetAsync(ResolvedInstrument instrument,CandleInterval interval,DateTimeOffset fromLocal,DateTimeOffset toLocal,CancellationToken cancellationToken)
        {
            Calls++;
            IReadOnlyList<MarketCandle> rows=HistoricalCandleBackfillService.ExpectedStarts(instrument.Symbol,interval,NseCalendar.Date(fromLocal),NseCalendar.Date(toLocal))
                .Where(t=>t>=fromLocal && t.AddMinutes((int)interval)<=toLocal)
                .Select(t=>new MarketCandle(instrument.Symbol,interval,t,100,101,99,100,10,true,CandleDataQuality.HistoricalValidated)).ToArray();
            return Task.FromResult(rows);
        }
    }
    private sealed class PartialThenCompleteSource : IHistoricalCandleSource
    {
        public int Calls { get; private set; }
        public Task<IReadOnlyList<MarketCandle>> GetAsync(ResolvedInstrument instrument, CandleInterval interval,
            DateTimeOffset fromLocal, DateTimeOffset toLocal, CancellationToken cancellationToken)
        {
            Calls++;
            IReadOnlyList<MarketCandle> output = Calls == 1 ? [] : HistoricalCandleBackfillService
                .ExpectedStarts(instrument.Symbol, interval, new DateOnly(2026, 12, 24), new DateOnly(2026, 12, 24))
                .Select(x => new MarketCandle(instrument.Symbol, interval, x, 100, 101, 99, 100, 100,
                    true, CandleDataQuality.HistoricalValidated)).ToArray();
            return Task.FromResult(output);
        }
    }
    private sealed class NeverCalledSource : IHistoricalCandleSource
    {
        public int Calls { get; private set; }
        public Task<IReadOnlyList<MarketCandle>> GetAsync(ResolvedInstrument instrument, CandleInterval interval,
            DateTimeOffset fromLocal, DateTimeOffset toLocal, CancellationToken cancellationToken)
        { Calls++; return Task.FromResult<IReadOnlyList<MarketCandle>>([]); }
    }
    private sealed class PermanentFailureSource : IHistoricalCandleSource
    {
        public int Calls { get; private set; }
        public Task<IReadOnlyList<MarketCandle>> GetAsync(ResolvedInstrument instrument, CandleInterval interval,
            DateTimeOffset fromLocal, DateTimeOffset toLocal, CancellationToken cancellationToken)
        { Calls++; throw new SmartApiException("FORBIDDEN", "entitlement rejected", false, 403); }
    }
    private sealed class CancelledSource : IHistoricalCandleSource
    {
        public Task<IReadOnlyList<MarketCandle>> GetAsync(ResolvedInstrument instrument, CandleInterval interval,
            DateTimeOffset fromLocal, DateTimeOffset toLocal, CancellationToken cancellationToken) =>
            throw new OperationCanceledException("cancelled", cancellationToken);
    }
    private sealed class MemoryStatuses : IMarketCollectionStatusStore
    {
        public BackfillStatusDto? Value { get; private set; }
        public Task<BackfillStatusDto?> GetAsync(CancellationToken cancellationToken) => Task.FromResult(Value);
        public Task SetAsync(BackfillStatusDto status, CancellationToken cancellationToken) { Value = status; return Task.CompletedTask; }
    }
    private sealed class MemoryRepository : IMarketCandleRepository
    {
        private readonly Dictionary<DateTimeOffset, MarketCandle> _data = [];
        public int Count => _data.Count;
        public Task<IReadOnlyList<MarketCandle>> GetAsync(string symbol, CandleInterval interval, DateTimeOffset fromUtc,
            DateTimeOffset toUtc, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<MarketCandle>>(_data.Values
            .Where(x => x.Symbol == symbol && x.Interval == interval && x.StartUtc >= fromUtc && x.StartUtc <= toUtc).ToArray());
        public Task<MarketCandle?> GetLatestAsync(string symbol, CandleInterval interval, CancellationToken cancellationToken) => Task.FromResult<MarketCandle?>(null);
        public Task<CandleUpsertResult> UpsertAsync(IReadOnlyCollection<MarketCandle> candles, CancellationToken cancellationToken)
        {
            var inserted = 0; var duplicates = 0;
            foreach (var candle in candles) if (_data.TryAdd(candle.StartUtc, candle)) inserted++; else duplicates++;
            return Task.FromResult(new CandleUpsertResult(inserted, duplicates));
        }
    }
    private sealed class MemoryCheckpoints : IHistoricalCheckpointStore
    {
        private readonly Dictionary<string, HistoricalCollectionCheckpoint> _items = [];
        public Task<HistoricalCollectionCheckpoint?> GetAsync(string collectionKey, CancellationToken cancellationToken) =>
            Task.FromResult(_items.GetValueOrDefault(collectionKey));
        public Task<HistoricalCollectionCheckpoint?> GetLatestAsync(CancellationToken cancellationToken) =>
            Task.FromResult(_items.Values.OrderByDescending(x => x.UpdatedAtUtc).FirstOrDefault());
        public Task SaveAsync(HistoricalCollectionCheckpoint checkpoint, CancellationToken cancellationToken)
        { _items[checkpoint.CollectionKey] = checkpoint; return Task.CompletedTask; }
    }
}
