using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;

namespace NseMcpApi.Hubs;

// Single writer on the finalized movement worker. No independent polling or provider connection.
public sealed class BelFeaturePublisher(FeatureOptions options,MarketRegimeOptions regimes,TimeProvider clock,
    BelMarketDataArchiveService archive,BelDecisionWorker? decisions=null,BelV3DecisionWorker? v3=null,BelMinuteLiveWorker? minute=null)
{
    private readonly List<BelFeatureRow> rows=[];
    private long drops;
    public long Drops=>Interlocked.Read(ref drops);
    public BelFeatureRow[] History(){lock(rows) return rows.ToArray();}
    public BelFeatureRow? Latest()
    {
        var last=History().LastOrDefault();
        return last!=null && clock.GetUtcNow()-last.ObservationUtc<=TimeSpan.FromSeconds(regimes.FreshSeconds)?last:null;
    }
    public static ArchiveInput Packet(BelFeatureRow row,string segment)=>new(null,null,null,null,null,[],row.DecisionUtc,
        Regime:new("bel_v2_features",row.ObservationUtc,row.AvailableAtUtc,row.Quality,row.Source,segment,row,row.Reason));

    public void Process(MovementRow input,string segment,BelRecoveryPublisher? recovery,BelTrapPublisher? traps)
    {
        if(!options.Enabled || !options.Live) return;
        try
        {
            var now=clock.GetUtcNow();
            var row=BelV2FeatureService.Build(input,recovery?.Fresh(),traps?.Fresh(),now,regimes.FreshSeconds);
            lock(rows)
            {
                if(rows.Count>0 && input.ObservationUtc<=rows[^1].ObservationUtc) return;
                if(rows.Count>0 && NseCalendar.Date(row.ObservationUtc)!=NseCalendar.Date(rows[^1].ObservationUtc)) rows.Clear();
                rows.Add(row);
                if(rows.Count>375) rows.RemoveAt(0);
            }
            decisions?.Offer(row,segment);
            v3?.Offer(row,segment);
            minute?.Offer(row,segment);
            if(options.Archive && archive.Enabled && !archive.TryAppend(Packet(row,segment))) Interlocked.Increment(ref drops);
        }
        catch(Exception){Interlocked.Increment(ref drops);}
    }
}
