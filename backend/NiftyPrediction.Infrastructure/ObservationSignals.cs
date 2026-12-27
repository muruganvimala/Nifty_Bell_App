using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

public sealed class FeedPulse
{
    private long tick,connected,elapsed,connections,rejections;
    private volatile string state="STOPPED";
    public void State(string value,DateTimeOffset now)
    {
        state=value;
        var previous=Interlocked.Exchange(ref connected,value=="CONNECTED"?now.UtcTicks:0);
        if(previous>0) Interlocked.Add(ref elapsed,now.UtcTicks-previous);
        if(value=="CONNECTED") Interlocked.Increment(ref connections);
    }
    public void Tick(DateTimeOffset at)=>Interlocked.Exchange(ref tick,at.UtcTicks);
    public void Drop()=>Interlocked.Increment(ref rejections);
    public FeedReading Read(DateTimeOffset now)
    {
        var t=Interlocked.Read(ref tick);
        var start=Interlocked.Read(ref connected);
        return new(state,t==0?null:new DateTimeOffset(t,TimeSpan.Zero),
            Math.Max(0,connections-1),rejections,TimeSpan.FromTicks(elapsed+(start>0?now.UtcTicks-start:0)).TotalSeconds,
            state=="CONNECTED" && t>=start && t<=now.UtcTicks && now.UtcTicks-t<=TimeSpan.FromSeconds(30).Ticks);
    }
}
public record FeedReading(string Connection,DateTimeOffset? LastValidTickUtc,long Reconnects,long Drops,
    double ConnectedSeconds,bool Fresh);
public sealed class ObservationSignals
{
    public event Action<DateTimeOffset>? BelMinute;
    public void Finalized(DateTimeOffset at)=>BelMinute?.Invoke(at);
    public readonly FeedPulse Nifty=new(),Bel=new();
    public long PredictionFailures,Skipped,Completed;
    public long FuturesPackets,OptionsPackets,OiPackets,IvPackets;
    public DateOnly? Session;
    public bool InWindow(DateTimeOffset now)=>Session==null ||
        now>=NseCalendar.Open(Session.Value).AddMinutes(-2) && now<NseCalendar.Open(Session.Value).AddMinutes(375).AddSeconds(5);
}

// Isolate SQL settlement, publication and model calls from both receive loops.
public sealed class BelObservationSchedule(NseCalendar calendar,TimeProvider clock,ObservationSignals metrics,
    IServiceScopeFactory scopes):BackgroundService
{
    private readonly Channel<MarketCandle> pending=Channel.CreateBounded<MarketCandle>(32);
    private readonly HashSet<(DateTimeOffset,CandleInterval)> scheduled=[];
    public bool Submit(MarketCandle c)
    {
        var now=clock.GetUtcNow();
        var day=NseCalendar.Date(c.StartUtc);
        var open=NseCalendar.Open(day);
        if(c.Symbol!="BEL" || !c.IsFinal || !calendar.IsTradingDay(day) ||
            c.StartUtc<open || c.EndTimeUtc>open.AddMinutes(375) || c.EndTimeUtc>now ||
            now-c.EndTimeUtc>=TimeSpan.FromMinutes(1) || c.Volume is null or <0 || c.Low<=0 ||
            c.DataQuality is not (CandleDataQuality.Complete or CandleDataQuality.Observed) ||
            c.Interval==CandleInterval.FiveMinutes && c.DataQuality!=CandleDataQuality.Complete)
        {Interlocked.Increment(ref metrics.Skipped);return false;}
        lock(scheduled)
        {
            var id=(c.StartUtc,c.Interval);
            if(!scheduled.Add(id)) return false;
            if(pending.Writer.TryWrite(c)) return true;
            scheduled.Remove(id);metrics.Bel.Drop();return false;
        }
    }
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await foreach(var bar in pending.Reader.ReadAllAsync(ct))
        {
            var at=bar.EndTimeUtc;
            try
            {
                // Other symbols may still be committing the same minute.
                if(at.Minute%5==0) await Task.Delay(TimeSpan.FromSeconds(3),clock,ct);
                if(clock.GetUtcNow()>=at.AddMinutes(1)) {metrics.Skipped++;continue;}
                using var scope=scopes.CreateScope();
                var sp=scope.ServiceProvider;
                if(bar.Interval==CandleInterval.OneMinute)
                {
                    var w=(await sp.GetRequiredService<BelEarlyWarningService>().SessionAsync(at,ct)).LastOrDefault();
                    if(w?.CompletedUtc!=at) {metrics.Skipped++;continue;}
                    sp.GetRequiredService<BelPaperQueue>().Submit(w);
                    await sp.GetRequiredService<IBelWarningPublisher>().PublishWarningAsync(w,ct);
                }
                else
                {
                    try
                    {
                        var pressure=await sp.GetRequiredService<BelPressureService>().AnalyzeAsync(at,ct);
                        await sp.GetRequiredService<IBelPressurePublisher>().PublishPressureAsync(pressure,ct);
                    }
                    catch(ArgumentException) {metrics.Skipped++;}
                    catch(Exception) when(!ct.IsCancellationRequested) {metrics.PredictionFailures++;}
                    if(at<NseCalendar.Open(NseCalendar.Date(at)).AddMinutes(105)) {metrics.Skipped++;continue;}
                    await sp.GetRequiredService<IBelPredictionService>().PredictAsync(at,ct);
                }
                metrics.Completed++;
            }
            catch(ArgumentException) { metrics.Skipped++; }
            catch(Exception) when(!ct.IsCancellationRequested) { metrics.PredictionFailures++; }
        }
    }
}
