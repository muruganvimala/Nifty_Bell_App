using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

// Previous completed UTC seconds only. No array returned to readers is subsequently mutated.
public sealed class LiquidityStatistics(LiquidityOptions options) : ILiquidityStatisticsService
{
    private sealed class Bucket(long second)
    {
        public long Second => second;
        public long Count;
        public decimal Bids,Asks,Spread,Mid;
        public decimal Bid=decimal.MaxValue, Ask, Low=decimal.MaxValue, High;
        public DateTimeOffset First,Last;
        public void Add(DateTimeOffset at,OrderBookImbalanceResult x)
        {
            if (Count++==0) First=at;
            Last=at;
            Bids+=x.VisibleBidQuantity!.Value;
            Asks+=x.VisibleAskQuantity!.Value;
            Spread+=x.Spread!.Value;
            Mid+=x.MidPrice!.Value;
            Bid=Math.Min(Bid,x.BestBid!.Value);
            Ask=Math.Max(Ask,x.BestAsk!.Value);
            Low=Math.Min(Low,x.MidPrice.Value);
            High=Math.Max(High,x.MidPrice.Value);
        }
    }

    private readonly Queue<Bucket> _closed=new();
    private Bucket? _current;
    private LiquidityRollingStatistics[] _windows=[];
    private decimal[] _spreads=[];
    private double _mean,_sd;
    public long EvictedObservations { get; private set; }

    public void Reset()
    {
        _current=null;
        _closed.Clear();
        _windows=[];
        _spreads=[];
    }

    public LiquidityRollingStatistics[] Observe(DateTimeOffset at,OrderBookImbalanceResult obi)
    {
        long second=at.ToUnixTimeSeconds();
        if (_current?.Second!=second)
        {
            if (_current!=null) _closed.Enqueue(_current);
            while (_closed.TryPeek(out var head) && head.Second<second-options.RollingWindowsSeconds[^1])
                EvictedObservations+=_closed.Dequeue().Count;
            _current=new(second);
            _windows=options.RollingWindowsSeconds.Select(w=>Summarize(second,w)).ToArray();
        }
        _current.Add(at,obi);
        return _windows;
    }

    private static decimal? Median(decimal[] sorted) => sorted.Length==0?null:
        (sorted[(sorted.Length-1)/2]+sorted[sorted.Length/2])/2;

    private static double Std(double[] x,double mean) =>
        x.Length==0?0:Math.Sqrt(x.Average(v=>(v-mean)*(v-mean)));

    private LiquidityRollingStatistics Summarize(long now,int seconds)
    {
        var b=_closed.Where(x=>x.Second>=now-seconds).ToArray();
        var spreads=b.Select(x=>x.Spread/x.Count).Order().ToArray();
        if (seconds==options.RollingWindowsSeconds[0])
        {
            _spreads=spreads;
            var values=spreads.Select(x=>(double)x).ToArray();
            _mean=values.Length==0?0:values.Average();
            _sd=Std(values,_mean);
        }
        long n=b.Sum(x=>x.Count);
        double coverage=b.Length/(double)seconds;
        var mids=b.Select(x=>(double)(x.Mid/x.Count)).ToArray();
        string? reason=n<options.MinimumObservations?"SAMPLE_COUNT":
            coverage<options.MinimumCoverage?"COVERAGE":null;
        return new(seconds,n,b.Length,coverage,n==0?0:(b[^1].Last-b[0].First).TotalSeconds,
            Median(b.Select(x=>x.Bids/x.Count).Order().ToArray()),
            Median(b.Select(x=>x.Asks/x.Count).Order().ToArray()),Median(spreads),
            b.Min(x=>(decimal?)x.Bid),b.Max(x=>(decimal?)x.Ask),
            b.Min(x=>(decimal?)x.Low),b.Max(x=>(decimal?)x.High),
            b.Length<2?null:Std(mids,mids.Average()),n/(double)seconds,
            reason==null?LiquidityQuality.VALID:LiquidityQuality.INSUFFICIENT_DATA,reason);
    }

    public (double? Percentile,double? Z) CompareSpread(decimal spread)
    {
        if (_spreads.Length==0) return (null,null);
        int lo=0,hi=_spreads.Length;
        while (lo<hi)
        {
            int m=(lo+hi)/2;
            if (_spreads[m]<=spread) lo=m+1;
            else hi=m;
        }
        return (100d*lo/_spreads.Length,_sd>0?((double)spread-_mean)/_sd:null);
    }
}
