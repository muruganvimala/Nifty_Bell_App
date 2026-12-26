using System.Threading.Channels;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

public sealed class BelPaperJournal(MarketDataDbContext db, IBelPaperPublisher publisher,
    ILogger<BelPaperJournal> log)
{
    private static IOrderedQueryable<BelPaperSignal> Newest(IQueryable<BelPaperSignal> rows) =>
        rows.AsNoTracking().OrderByDescending(s=>s.TimestampUtc).ThenByDescending(s=>s.Id);

    public IOrderedQueryable<BelPaperSignal> Signals => Newest(db.BelPaperSignals);

    public IQueryable<BelPaperSignal> Page(int skip, int take, string? signalType = null)
    {
        if (skip < 0) throw new ArgumentOutOfRangeException(nameof(skip));
        if (take is < 1 or > 500) throw new ArgumentOutOfRangeException(nameof(take));
        var filter = signalType?.Trim().ToUpperInvariant() ?? "";
        if (skip == 0) return filter.Length == 0 ? Signals.Take(take)
            : Signals.Where(s => s.SignalType == filter).Take(take);

        // SQL Server 2008 R2 has ROW_NUMBER but no OFFSET. Rank only keys,
        // then fetch the wide JSON columns for the requested page.
        long last = (long)skip + take;
        return Newest(db.BelPaperSignals.FromSqlInterpolated($"""
            SELECT s.*
            FROM [BelPaperSignals] AS s
            INNER JOIN (
                SELECT [Id], ROW_NUMBER() OVER (ORDER BY [TimestampUtc] DESC, [Id] DESC) AS rn
                FROM [BelPaperSignals] AS keysOnly
                WHERE ({filter} = N'' OR [SignalType] = {filter})
            ) AS ranked ON ranked.[Id] = s.[Id]
            WHERE ranked.rn > {skip} AND ranked.rn <= {last}
            """));
    }

    private async Task Notify(BelPaperSignal s,bool created,CancellationToken ct)
    {
        try { await publisher.PublishPaperAsync(s,created,ct); }
        catch(Exception) when(!ct.IsCancellationRequested) { log.LogWarning("Paper journal saved but notification failed."); }
    }

    public async Task<bool> InsertAsync(BelPaperSignal s,CancellationToken ct)
    {
        if(await Signals.AnyAsync(x=>x.Symbol==s.Symbol && x.TimestampUtc==s.TimestampUtc &&
            x.ModelVersion==s.ModelVersion && x.SignalType==s.SignalType,ct)) return false;
        db.BelPaperSignals.Add(s);
        try { await db.SaveChangesAsync(ct); }
        catch(DbUpdateException e) when(e.InnerException is SqlException { Number:2601 or 2627 })
        {
            db.Entry(s).State=EntityState.Detached;
            return false;
        }
        await Notify(s,true,ct);
        return true;
    }

    public async Task EvaluateAsync(DateTimeOffset now,CancellationToken ct)
    {
        var due=await db.BelPaperSignals.Where(x=>x.FinishedUtc==null && x.TimestampUtc<=now.AddMinutes(-1))
            .OrderBy(x=>x.TimestampUtc).ThenBy(x=>x.Id).Take(375).ToListAsync(ct);
        foreach(var day in due.GroupBy(x=>NseCalendar.Date(x.TimestampUtc)))
        {
            var first=day.Min(x=>x.TimestampUtc);
            var end=day.Max(x=>x.TimestampUtc).AddMinutes(10);
            var bars=await db.Candles.AsNoTracking().Where(x=>x.Symbol=="BEL" && x.Interval==CandleInterval.OneMinute &&
                x.StartUtc>=first && x.StartUtc<end && x.StartUtc<=now.AddMinutes(-1)).ToListAsync(ct);
            var changed=day.Where(s=>BelPaperRules.Evaluate(s,bars,now)).ToArray();
            if(changed.Length==0) continue;
            await db.SaveChangesAsync(ct);
            foreach(var s in changed) await Notify(s,false,ct);
        }
    }
}

public sealed class BelPaperQueue
{
    private readonly Channel<BelEarlyWarning> _events=Channel.CreateUnbounded<BelEarlyWarning>(
        new UnboundedChannelOptions{SingleReader=true});
    public void Submit(BelEarlyWarning warning)=>_events.Writer.TryWrite(warning);
    public ChannelReader<BelEarlyWarning> Reader=>_events.Reader;
}

public sealed class BelPaperWorker(BelPaperQueue queue,IServiceScopeFactory scopes,NseCalendar calendar,
    TimeProvider clock, ILogger<BelPaperWorker> log) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken ct)=>Task.WhenAll(Capture(ct),Settle(ct));

    private async Task Capture(CancellationToken ct)
    {
        await foreach(var w in queue.Reader.ReadAllAsync(ct))
        {
            try
            {
                using var scope=scopes.CreateScope();
                var services=scope.ServiceProvider;
                var model=services.GetRequiredService<IBelMinuteModel>();
                async Task<BelMinuteResult?> Read(string target)
                {
                    if(w.DataQuality!="Valid" || w.FiveMinuteSellingPressure==null) return null;
                    try { return await model.PredictAsync(new("BEL",w.CompletedUtc,target),ct); }
                    catch(Exception) when(!ct.IsCancellationRequested)
                    {
                        log.LogWarning("BEL paper target {Target} unavailable at {Time}.",target,w.CompletedUtc);
                        return null;
                    }
                }
                var a=await Read("A");
                var b=await Read("B");
                var s=BelPaperRules.Capture(w,a,b,w.FiveMinuteBuyingPressure,clock.GetUtcNow(),calendar);
                if(s!=null) await Save(s,ct);
            }
            catch(Exception) when(!ct.IsCancellationRequested)
            { log.LogError("BEL paper capture failed at {Time}. Check migration and coverage.",w.CompletedUtc); }
        }
    }

    // Retry the immutable snapshot in a fresh scope, never re-run inference for a database retry.
    private async Task Save(BelPaperSignal signal,CancellationToken ct)
    {
        for(int attempt=0; ;attempt++)
        {
            try
            {
                using var scope=scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<BelPaperJournal>().InsertAsync(signal,ct);
                return;
            }
            catch(Exception e) when(attempt<3 && !ct.IsCancellationRequested &&
                (e is TimeoutException || e is SqlException { IsTransient:true } ||
                 e.InnerException is SqlException { IsTransient:true }))
            {
                await Task.Delay(TimeSpan.FromSeconds(1<<attempt),clock,ct);
            }
        }
    }

    private async Task Settle(CancellationToken ct)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(15),clock);
        do
        {
            try
            {
                using var scope=scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<BelPaperJournal>().EvaluateAsync(clock.GetUtcNow(),ct);
            }
            catch(Exception) when(!ct.IsCancellationRequested)
            { log.LogWarning("BEL paper evaluation unavailable. Retrying on next tick."); }
        } while(await timer.WaitForNextTickAsync(ct));
    }
}
