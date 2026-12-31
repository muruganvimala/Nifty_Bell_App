using NiftyPrediction.Domain;
using System.Collections.Concurrent;
using System.Diagnostics;

namespace NiftyPrediction.Application;

public sealed record ResolvedInstrument(string Symbol, string Exchange, string Token);
public interface IInstrumentResolver { Task<ResolvedInstrument> ResolveAsync(string symbol, CancellationToken cancellationToken); }
public interface IHistoricalCandleSource
{
    Task<IReadOnlyList<MarketCandle>> GetAsync(ResolvedInstrument instrument, CandleInterval interval,
        DateTimeOffset fromLocal, DateTimeOffset toLocal, CancellationToken cancellationToken);
}
public sealed record BackfillRequest(string Symbol, CandleInterval Interval, DateOnly FromDate, DateOnly ToDate,
    bool MissingOnly = false, int MaximumExpectedRows = HistoricalCollectionPlanner.DefaultMaximumExpectedRows,
    bool DeferObservedIndexTail = false,DateTimeOffset? CompletedThroughUtc=null);

public sealed class HistoricalCandleBackfillService(
    IInstrumentResolver instruments,
    IHistoricalCandleSource source,
    IMarketCandleRepository candles,
    IMarketCollectionStatusStore statuses,
    IHistoricalCheckpointStore? checkpoints = null,
    TimeProvider? timeProvider = null)
{
    private static readonly TimeZoneInfo IndiaTimeZone = ResolveIndiaTimeZone();
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> JobLocks = new(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<(DateOnly From, DateOnly To)> CreateChunks(DateOnly fromDate, DateOnly toDate, CandleInterval interval)
    {
        ValidateInterval(interval);
        if (toDate < fromDate) throw new ArgumentException("toDate must be on or after fromDate.");
        var maximumDays = interval == CandleInterval.OneMinute ? 30 : 100;
        var chunks = new List<(DateOnly, DateOnly)>();
        for (var cursor = fromDate; cursor <= toDate;)
        {
            var end = cursor.AddDays(maximumDays - 1);
            if (end > toDate) end = toDate;
            chunks.Add((cursor, end));
            cursor = end.AddDays(1);
        }
        return chunks;
    }

    public static void ValidateInterval(CandleInterval interval)
    {
        if (interval is not CandleInterval.OneMinute and not CandleInterval.FiveMinutes)
            throw new ArgumentOutOfRangeException(nameof(interval), "Only one-minute and five-minute candles are supported.");
    }

    public static IReadOnlyList<DateTimeOffset> ExpectedStarts(string symbol, CandleInterval interval, DateOnly from, DateOnly to)
    {
        ValidateInterval(interval);
        var result = new List<DateTimeOffset>();
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            if (!NseCalendar.Known(day)) throw new ArgumentException($"NSE schedule is unverified for {day:yyyy-MM-dd}.");
            foreach (var window in NseCalendar.Windows(day, symbol))
                for (var start = window.Start; start.AddMinutes((int)interval) <= window.End; start = start.AddMinutes((int)interval))
                    result.Add(start);
        }
        return result;
    }

    public async Task<BackfillStatusDto> RunAsync(BackfillRequest request, CancellationToken cancellationToken)
    {
        var symbol = request.Symbol.Trim().ToUpperInvariant();
        if (symbol is not ("NIFTY" or "BEL" or "BANKNIFTY" or "PSE"))
            throw new ArgumentException("Supported symbols are NIFTY, BEL, BANKNIFTY and PSE.");
        ValidateInterval(request.Interval);
        if (request.ToDate < request.FromDate) throw new ArgumentException("toDate must be on or after fromDate.");
        var jobId = $"{symbol}:{request.Interval}:{request.FromDate:yyyyMMdd}:{request.ToDate:yyyyMMdd}:{request.MissingOnly}";
        var jobLock = JobLocks.GetOrAdd("shared-historical-collector", _ => new SemaphoreSlim(1, 1));
        await jobLock.WaitAsync(cancellationToken);
        var started = (timeProvider ?? TimeProvider.System).GetUtcNow();
        var timer = Stopwatch.StartNew();
        try
        {
            var chunks = CreateChunks(request.FromDate, request.ToDate, request.Interval);
            var previousStatus = await statuses.GetAsync(cancellationToken);
            var legacyResume = checkpoints is null && previousStatus is not null && previousStatus.Symbol == symbol &&
                previousStatus.Interval == request.Interval && previousStatus.RequestedFromDate == request.FromDate &&
                previousStatus.RequestedToDate == request.ToDate && previousStatus.Status is "Failed" or "Cancelled";
            var planRequest = new HistoricalCollectionPlanRequest(request.FromDate, request.ToDate, [symbol], [request.Interval], request.MissingOnly, request.MaximumExpectedRows, request.DeferObservedIndexTail);
            var plan = HistoricalCollectionPlanner.Create(planRequest);
            if(request.CompletedThroughUtc is {} cutoff)
            {
                if(cutoff.Offset!=TimeSpan.Zero||cutoff>started)throw new ArgumentException("Completed cutoff must be a past UTC timestamp.");
                plan=plan with{ConfigurationIdentity=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(plan.ConfigurationIdentity+"|"+cutoff.ToString("O")))).ToLowerInvariant(),
                    Chunks=plan.Chunks.Select(c=>c with{ExpectedSlots=c.UnverifiedDates.Count>0?c.ExpectedSlots:ExpectedStarts(symbol,request.Interval,c.FromDate,c.ToDate).Count(t=>t.AddMinutes((int)request.Interval)<=cutoff)}).ToArray()};
            }
            var collectionKey = HistoricalCollectionPlanner.CollectionKey(planRequest, plan.ConfigurationIdentity);
            var oldCheckpoint = checkpoints is null ? null : await checkpoints.GetAsync(collectionKey, cancellationToken);
            var oldByChunk = oldCheckpoint?.Chunks.ToDictionary(x => x.ChunkKey) ?? new Dictionary<string, HistoricalChunkCheckpoint>();
            var plannedCheckpoints = plan.Chunks.Select(chunk => oldByChunk.TryGetValue(chunk.ChunkKey, out var old)
                ? old
                : new HistoricalChunkCheckpoint(chunk.ChunkKey, chunk.Symbol, chunk.Interval, chunk.FromDate, chunk.ToDate,
                    chunk.ExpectedSlots, chunk.UnverifiedDates.Count > 0 ? HistoricalChunkState.BlockedUnverifiedCalendar : HistoricalChunkState.Pending,
                    0, 0, 0, 0, chunk.UnverifiedDates.Count > 0 ? "Unverified NSE calendar date; request withheld." : null, started)).ToArray();
            if (legacyResume && previousStatus?.ProcessedToDate is { } legacyProcessed)
            {
                var completedIndexes = plan.Chunks.Select((chunk, index) => (chunk, index))
                    .Where(x => x.chunk.ToDate <= legacyProcessed).Select(x => x.index).ToArray();
                if (completedIndexes.Length > 0)
                {
                    plannedCheckpoints = plannedCheckpoints.Select((item, index) => completedIndexes.Contains(index)
                        ? item with { State = HistoricalChunkState.Completed, Diagnostic = null } : item).ToArray();
                    var first = completedIndexes[0];
                    plannedCheckpoints[first] = plannedCheckpoints[first] with
                    { InsertedRows = previousStatus.InsertedCandles, DuplicateRows = previousStatus.SkippedDuplicates,
                      FailedRequests = previousStatus.FailedRequests, DownloadedRows = previousStatus.InsertedCandles + previousStatus.SkippedDuplicates };
                }
            }
            var checkpoint = new HistoricalCollectionCheckpoint(collectionKey, plan.ConfigurationIdentity, symbol,
                request.Interval, request.FromDate, request.ToDate, HistoricalCollectionState.Running, plannedCheckpoints,
                oldCheckpoint?.CreatedAtUtc ?? started, started);
            await SaveCheckpointAsync(checkpoint, cancellationToken);
            var completedChunks = plannedCheckpoints.Count(x => x.State == HistoricalChunkState.Completed);
            var status = new BackfillStatusDto("Running", symbol, request.Interval, request.FromDate, request.ToDate,
                oldCheckpoint?.Chunks.Where(x => x.State == HistoricalChunkState.Completed).Select(x => x.FromDate).DefaultIfEmpty().Min() is var min && oldCheckpoint?.Chunks.Any(x => x.State == HistoricalChunkState.Completed) == true ? min : null,
                oldCheckpoint?.Chunks.Where(x => x.State == HistoricalChunkState.Completed).Select(x => x.ToDate).DefaultIfEmpty().Max() is var max && oldCheckpoint?.Chunks.Any(x => x.State == HistoricalChunkState.Completed) == true ? max : null,
                plannedCheckpoints.Sum(x => x.InsertedRows), plannedCheckpoints.Sum(x => x.DuplicateRows),
                plannedCheckpoints.Sum(x => x.FailedRequests), oldCheckpoint?.UpdatedAtUtc,
                PlannedChunks: plan.Chunks.Count, CompletedChunks: completedChunks,
                DownloadedRows: plannedCheckpoints.Sum(x => x.DownloadedRows),
                PercentageComplete: HistoricalCollectionPlanner.CompletionPercent(checkpoint),
                StartedAtUtc: oldCheckpoint?.CreatedAtUtc ?? started);
            await statuses.SetAsync(status, cancellationToken);

            try
            {
                var instrument = await instruments.ResolveAsync(symbol, cancellationToken);
                foreach (var chunk in plan.Chunks)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var current = checkpoint.Chunks.Single(x => x.ChunkKey == chunk.ChunkKey);
                    if (current.State == HistoricalChunkState.Completed) continue;
                    if (legacyResume && previousStatus!.ProcessedToDate is { } processed && chunk.ToDate <= processed) continue;
                    if (chunk.UnverifiedDates.Count > 0) continue;
                    current = current with { State = HistoricalChunkState.Running, UpdatedAtUtc = (timeProvider ?? TimeProvider.System).GetUtcNow(), Diagnostic = null };
                    checkpoint = Replace(checkpoint, current, HistoricalCollectionState.Running);
                    await SaveCheckpointAsync(checkpoint, cancellationToken);
                    var expected = ExpectedStarts(symbol, request.Interval, chunk.FromDate, chunk.ToDate).Where(t=>request.CompletedThroughUtc==null||t.AddMinutes((int)request.Interval)<=request.CompletedThroughUtc).ToList();
                    if (expected.Count == 0)
                    {
                        current = current with { State = HistoricalChunkState.Completed, UpdatedAtUtc = (timeProvider ?? TimeProvider.System).GetUtcNow(), Diagnostic = "No scheduled regular-session slots in this provider window." };
                        checkpoint = Replace(checkpoint, current, HistoricalCollectionState.Running);
                        await SaveCheckpointAsync(checkpoint, cancellationToken);
                        completedChunks = checkpoint.Chunks.Count(x => x.State == HistoricalChunkState.Completed);
                        status = status with { CompletedChunks = completedChunks, PercentageComplete = HistoricalCollectionPlanner.CompletionPercent(checkpoint) };
                        await statuses.SetAsync(status, cancellationToken);
                        continue;
                    }
                    var (fromLocal, toLocal) = ToProviderRange(expected, request.Interval);
                    var existing = await candles.GetAsync(symbol, request.Interval, expected.Count == 0 ? fromLocal.ToUniversalTime() : expected[0],
                        expected.Count == 0 ? toLocal.ToUniversalTime() : expected[^1], cancellationToken);
                    var existingKeys = HistoricalCandleQualityValidator.ExistingValidStarts(symbol, request.Interval, chunk.FromDate, chunk.ToDate, existing);
                    var deferred = request.MissingOnly && request.DeferObservedIndexTail ? DeferredIndexTail(symbol, expected, existingKeys) : [];
                    var requestPresent = existingKeys.Concat(deferred).ToHashSet();
                    Exception? chunkFailure = null;
                    if (request.MissingOnly && expected.All(existingKeys.Contains))
                    {
                        current = current with { State = HistoricalChunkState.Completed, UpdatedAtUtc = (timeProvider ?? TimeProvider.System).GetUtcNow(), Diagnostic = "No missing session slots." };
                    }
                    else
                    {
                        try
                        {
                            // Separate missing runs at fully covered session dates, including imported pilot days.
                            var batch = new List<MarketCandle>();
                            foreach (var range in MissingRanges(expected, requestPresent, request.Interval, request.MissingOnly, request.MaximumExpectedRows))
                            {
                                var returned = await source.GetAsync(instrument, request.Interval, range.From, range.To, cancellationToken);
                                // Scope the accepted rows to the requested half-open interval, even when the provider includes adjacent bars.
                                batch.AddRange(returned.Where(c => c.StartUtc >= range.From && c.EndTimeUtc <= range.To));
                            }
                            var validation = HistoricalCandleQualityValidator.Validate(symbol, request.Interval,
                                chunk.FromDate, chunk.ToDate, batch, (timeProvider ?? TimeProvider.System).GetUtcNow());
                            var ordered = validation.Accepted.ToArray();
                            var persistence = await candles.UpsertAsync(ordered, cancellationToken);
                            var stored = await candles.GetAsync(symbol, request.Interval, expected[0], expected[^1], cancellationToken);
                            var covered = HistoricalCandleQualityValidator.ExistingValidStarts(symbol, request.Interval, chunk.FromDate, chunk.ToDate, stored);
                            var missing = expected.Where(x => !covered.Contains(x)).ToArray();
                            var complete = missing.Length == 0;
                            var rejected = validation.Counts.InvalidTimestamp + validation.Counts.OutsideRequestedRange +
                                validation.Counts.OutOfSession + validation.Counts.InvalidIntervalOrIdentity + validation.Counts.InvalidOhlc +
                                validation.Counts.InvalidVolume + validation.Counts.Incomplete + validation.Counts.Duplicate;
                            var qualityDetail = rejected == 0 ? null :
                                $"Quality rejected {rejected} rows (outside range {validation.Counts.OutsideRequestedRange}, out of session {validation.Counts.OutOfSession}, interval/identity {validation.Counts.InvalidIntervalOrIdentity}, OHLC {validation.Counts.InvalidOhlc}, volume {validation.Counts.InvalidVolume}, incomplete {validation.Counts.Incomplete}, duplicates {validation.Counts.Duplicate}).";
                            current = current with
                            {
                                State = complete ? HistoricalChunkState.Completed : HistoricalChunkState.Failed,
                                DownloadedRows = current.DownloadedRows + batch.Count,
                                InsertedRows = current.InsertedRows + persistence.Inserted,
                                DuplicateRows = current.DuplicateRows + persistence.SkippedDuplicates,
                                FailedRequests = current.FailedRequests + (complete ? 0 : 1),
                                Diagnostic = complete ? qualityDetail :
                                    $"Partial response: {missing.Length} expected slots remain unavailable, including {deferred.Count} deferred uncertain index-tail slots. Review before retry." +
                                    (qualityDetail is null ? string.Empty : " " + qualityDetail),
                                UpdatedAtUtc = (timeProvider ?? TimeProvider.System).GetUtcNow()
                            };
                        }
                        catch (OperationCanceledException) { throw; }
                        catch (Exception exception)
                        {
                            current = current with { State = HistoricalChunkState.Failed, FailedRequests = current.FailedRequests + 1,
                                Diagnostic = $"Chunk request failed ({exception.GetType().Name}); safe to retry.", UpdatedAtUtc = (timeProvider ?? TimeProvider.System).GetUtcNow() };
                            chunkFailure = exception;
                        }
                    }
                    checkpoint = Replace(checkpoint, current, HistoricalCollectionState.Running);
                    await SaveCheckpointAsync(checkpoint, cancellationToken);
                    completedChunks = checkpoint.Chunks.Count(x => x.State == HistoricalChunkState.Completed);
                    status = status with { ProcessedFromDate = checkpoint.Chunks.Where(x => x.State == HistoricalChunkState.Completed).Select(x => x.FromDate).DefaultIfEmpty().Min(),
                        ProcessedToDate = checkpoint.Chunks.Where(x => x.State == HistoricalChunkState.Completed).Select(x => x.ToDate).DefaultIfEmpty().Max(),
                        InsertedCandles = checkpoint.Chunks.Sum(x => x.InsertedRows), SkippedDuplicates = checkpoint.Chunks.Sum(x => x.DuplicateRows),
                        FailedRequests = checkpoint.Chunks.Sum(x => x.FailedRequests), PlannedChunks = plan.Chunks.Count, CompletedChunks = completedChunks,
                        DownloadedRows = checkpoint.Chunks.Sum(x => x.DownloadedRows), PercentageComplete = HistoricalCollectionPlanner.CompletionPercent(checkpoint),
                        LastSuccessfulUpdateUtc = current.State == HistoricalChunkState.Completed ? current.UpdatedAtUtc : status.LastSuccessfulUpdateUtc,
                        ElapsedMilliseconds = timer.ElapsedMilliseconds };
                    await statuses.SetAsync(status, cancellationToken);
                    if (chunkFailure is not null) throw chunkFailure;
                }
                var allComplete = checkpoint.Chunks.All(x => x.State == HistoricalChunkState.Completed);
                var blocked = checkpoint.Chunks.Any(x => x.State == HistoricalChunkState.BlockedUnverifiedCalendar);
                checkpoint = checkpoint with { State = allComplete ? HistoricalCollectionState.Completed : HistoricalCollectionState.Failed,
                    UpdatedAtUtc = (timeProvider ?? TimeProvider.System).GetUtcNow() };
                await SaveCheckpointAsync(checkpoint, cancellationToken);
                status = status with { Status = allComplete ? "Completed" : "Failed", Error = blocked ? "One or more chunks are blocked by unverified calendar dates." :
                    allComplete ? null : "One or more chunks remain incomplete and can be resumed safely.", ElapsedMilliseconds = timer.ElapsedMilliseconds };
                await statuses.SetAsync(status, cancellationToken);
                return status;
            }
            catch (OperationCanceledException)
            {
                checkpoint = checkpoint with { State = HistoricalCollectionState.Cancelled, UpdatedAtUtc = (timeProvider ?? TimeProvider.System).GetUtcNow(),
                    Chunks = checkpoint.Chunks.Select(x => x.State == HistoricalChunkState.Running ? x with { State = HistoricalChunkState.Cancelled, UpdatedAtUtc = (timeProvider ?? TimeProvider.System).GetUtcNow() } : x).ToArray() };
                await SaveCheckpointAsync(checkpoint, CancellationToken.None);
                status = status with { Status = "Cancelled", Error = "Collection was cancelled; completed chunks remain checkpointed.", ElapsedMilliseconds = timer.ElapsedMilliseconds };
                await statuses.SetAsync(status, CancellationToken.None);
                throw;
            }
            catch (Exception)
            {
                checkpoint = checkpoint with { State = HistoricalCollectionState.Failed,
                    UpdatedAtUtc = (timeProvider ?? TimeProvider.System).GetUtcNow() };
                await SaveCheckpointAsync(checkpoint, CancellationToken.None);
                status = status with { Status = "Failed", FailedRequests = checkpoint.Chunks.Sum(x => x.FailedRequests),
                    Error = "Collection stopped after a provider or persistence failure; completed chunks remain checkpointed.",
                    ElapsedMilliseconds = timer.ElapsedMilliseconds };
                await statuses.SetAsync(status, CancellationToken.None);
                throw;
            }
        }
        finally { jobLock.Release(); }
    }

    private async Task SaveCheckpointAsync(HistoricalCollectionCheckpoint checkpoint, CancellationToken cancellationToken)
    {
        if (checkpoints is not null) await checkpoints.SaveAsync(checkpoint, cancellationToken);
    }

    private static HistoricalCollectionCheckpoint Replace(HistoricalCollectionCheckpoint source,
        HistoricalChunkCheckpoint chunk, HistoricalCollectionState state) => source with
        { State = state, UpdatedAtUtc = chunk.UpdatedAtUtc, Chunks = source.Chunks.Select(x => x.ChunkKey == chunk.ChunkKey ? chunk : x).ToArray() };

    public static (DateTimeOffset From, DateTimeOffset To) ToProviderRange(IReadOnlyList<DateTimeOffset> expected, CandleInterval interval) =>
        (TimeZoneInfo.ConvertTime(expected[0], IndiaTimeZone), TimeZoneInfo.ConvertTime(expected[^1].AddMinutes((int)interval), IndiaTimeZone));

    public static IReadOnlyList<(DateTimeOffset From, DateTimeOffset To)> MissingRanges(IReadOnlyList<DateTimeOffset> expected, HashSet<DateTimeOffset> present, CandleInterval interval, bool missingOnly, int maximumExpectedRows = HistoricalCollectionPlanner.DefaultMaximumExpectedRows)
    {
        if (maximumExpectedRows is < 1 or > HistoricalCollectionPlanner.DefaultMaximumExpectedRows) throw new ArgumentOutOfRangeException(nameof(maximumExpectedRows));
        var ranges = new List<(DateTimeOffset,DateTimeOffset)>();
        var run = new List<DateTimeOffset>();
        foreach (var slot in expected)
        {
            if ((missingOnly && present.Contains(slot)) || run.Count == maximumExpectedRows)
            {
                if (run.Count > 0) { ranges.Add(ToProviderRange(run,interval)); run.Clear(); }
            }
            if (!missingOnly || !present.Contains(slot)) run.Add(slot);
        }
        if (run.Count > 0) ranges.Add(ToProviderRange(run,interval));
        return ranges;
    }

    // The archived data repeatedly omit index publications beyond BEL's shorter session.
    // Preserve nominal coverage deficits but avoid resubmitting those already observed dates.
    public static HashSet<DateTimeOffset> DeferredIndexTail(string symbol, IReadOnlyList<DateTimeOffset> expected, HashSet<DateTimeOffset> present)
    {
        if (!NseCalendar.IsIndex(symbol)) return [];
        var observedDays = present.Select(NseCalendar.Date).ToHashSet();
        return expected.Where(t => !present.Contains(t) && observedDays.Contains(NseCalendar.Date(t)) &&
            t >= NseCalendar.Close(NseCalendar.Date(t), "BEL") && NseCalendar.Close(NseCalendar.Date(t), symbol) > NseCalendar.Close(NseCalendar.Date(t), "BEL")).ToHashSet();
    }

    private static TimeZoneInfo ResolveIndiaTimeZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("India Standard Time"); }
    }
}
