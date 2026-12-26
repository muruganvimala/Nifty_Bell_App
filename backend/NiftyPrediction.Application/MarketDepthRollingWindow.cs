using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

// One bounded history for all horizons. Observations first become knowable at receipt.
public sealed class MarketDepthRollingWindow(MarketDepthOptions options)
{
    private readonly record struct Point(DateTimeOffset Time,decimal Obi,decimal Bids,decimal Asks,
        decimal Spread,decimal? BidShare,decimal? AskShare);
    private readonly Queue<Point> _points = new();
    private readonly int _longest=options.RollingWindowsSeconds.Max();
    private DateTimeOffset? _last;
    public long Evicted { get; private set; }
    public void Reset() { _points.Clear(); _last=null; }

    public void Add(DateTimeOffset at,OrderBookImbalanceResult x)
    {
        if(at<_last) return;
        if(x.Obi5 is not {} obi || x.VisibleBidQuantity is not {} bids ||
            x.VisibleAskQuantity is not {} asks || x.Spread is not {} spread ||
            x.Classification=="INSUFFICIENT_DATA") { Reset(); return; }
        if(_last is {} prior && (NseCalendar.Date(at)!=NseCalendar.Date(prior) ||
            (at-prior).TotalMilliseconds>options.StaleAfterMilliseconds)) Reset();
        _last=at;
        var oldest=at.AddSeconds(-_longest).AddMilliseconds(-options.StaleAfterMilliseconds);
        while(_points.TryPeek(out var head) && head.Time<oldest) _points.Dequeue();
        if(_points.Count==options.MaxObservations) { _points.Dequeue(); Evicted++; }
        _points.Enqueue(new(at,obi,bids,asks,spread,x.BidConcentration,x.AskConcentration));
    }

    public MarketDepthRollingStatistics Read(int seconds,DateTimeOffset now)
    {
        if(seconds<=0 || seconds>_longest) throw new ArgumentOutOfRangeException(nameof(seconds));
        var start=now.AddSeconds(-seconds);
        if(_last is null || NseCalendar.Date(now)!=NseCalendar.Date(_last.Value))
            return new(seconds,0,0,0);
        int n=0;
        Point first=default,last=default;
        Point? held=null;
        decimal sum=0,spread=0,minimum=1,maximum=-1,weighted=0;
        double sx=0,sy=0,sxx=0,sxy=0,syy=0;
        long covered=0;
        void HoldTo(DateTimeOffset until)
        {
            if(held is not {} p) return;
            var expiry=p.Time.AddMilliseconds(options.StaleAfterMilliseconds);
            long ticks=Math.Min(expiry.UtcTicks,until.UtcTicks)-Math.Max(p.Time.UtcTicks,start.UtcTicks);
            if(ticks<=0) return;
            covered+=ticks;
            weighted+=ticks*p.Obi;
        }
        foreach(var p in _points)
        {
            if(p.Time>now) break;
            HoldTo(p.Time);
            held=p;
            if(p.Time<start) continue;
            if(n++==0) first=p;
            last=p;
            sum+=p.Obi;
            spread+=p.Spread;
            minimum=Math.Min(minimum,p.Obi);
            maximum=Math.Max(maximum,p.Obi);
            double x=(p.Time-start).TotalSeconds,y=(double)p.Obi;
            sx+=x; sy+=y; sxx+=x*x; sxy+=x*y; syy+=y*y;
        }
        HoldTo(now);
        double coverage=covered/(double)TimeSpan.FromSeconds(seconds).Ticks;
        if(n==0) return new(seconds,0,coverage,0,TimeWeightedAverageImbalance:covered==0?null:weighted/covered);
        double denominator=n*sxx-sx*sx;
        return new(seconds,n,coverage,n/(double)seconds,
            (now-last.Time).TotalMilliseconds<=options.StaleAfterMilliseconds?last.Obi:null,
            sum/n,covered==0?null:weighted/covered,minimum,maximum,
            Math.Sqrt(Math.Max(0,syy/n-sy*sy/((double)n*n))),n>1?last.Obi-first.Obi:null,
            n>1 && first.Time<last.Time && denominator>0?(n*sxy-sx*sy)/denominator:null,
            n>1?last.Bids-first.Bids:null,n>1?last.Asks-first.Asks:null,spread/n,
            n>1?last.Spread-first.Spread:null,n>1?last.BidShare-first.BidShare:null,
            n>1?last.AskShare-first.AskShare:null);
    }
}

public sealed class BelMarketDepthStatisticsService(MarketDepthOptions options)
{
    private readonly MarketDepthRollingWindow _window=new(options);
    public long Evicted=>_window.Evicted;
    public void Reset()=>_window.Reset();
    public void Add(DateTimeOffset time,OrderBookImbalanceResult result)=>_window.Add(time,result);
    public MarketDepthRollingStatistics[] Read(DateTimeOffset now)=>
        options.RollingWindowsSeconds.Select(seconds=>_window.Read(seconds,now)).ToArray();
}
