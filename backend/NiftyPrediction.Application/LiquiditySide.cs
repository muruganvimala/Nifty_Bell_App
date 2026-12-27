using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

// Independent side state. A new best price ends same-price refill tracking.
internal sealed class LiquiditySide(LiquidityOptions options, MarketDepthOptions depth, bool bid)
{
    private decimal? _anchor;
    private DateTimeOffset? _dropAt, _lowAt, _restoredAt;
    private decimal _peak, _low;
    private bool _rising;
    private readonly Queue<DateTimeOffset> _refills=new();

    public static decimal? Drop(decimal? reference, decimal current) =>
        reference>0 ? (reference-current)*100/reference : null;

    private decimal Sum(IReadOnlyList<MarketDepthLevel> levels,int n,bool weighted=false)
    {
        decimal sum=0;
        for (int i=0;i<n;i++) sum+=levels[i].Quantity*(weighted?depth.Weights[i]:1);
        return sum;
    }

    public SideLiquidity Measure(IReadOnlyList<MarketDepthLevel> old,IReadOnlyList<MarketDepthLevel> now,
        decimal? baseline,DateTimeOffset time,bool ready)
    {
        decimal total=Sum(now,5), prior=Sum(old,5);
        decimal matched=0,current=0;
        int reduced=0,missing=0,exits=0;
        foreach(var p in old)
        {
            int j=0;
            while (j<5 && now[j].Price!=p.Price) j++;
            if (j<5)
            {
                matched+=p.Quantity;
                current+=now[j].Quantity;
                if (now[j].Quantity<p.Quantity) reduced++;
            }
            else if (bid?p.Price<now[^1].Price:p.Price>now[^1].Price) exits++;
            else missing++;
        }
        var drop=Drop(_anchor??baseline,total);
        if (!ready || drop<options.WatchDropPercent-options.HysteresisPercent)
        {
            _anchor=null;
            _dropAt=null;
            drop=Drop(baseline,total);
        }
        if (ready && drop>=options.WatchDropPercent)
        {
            _anchor??=baseline;
            _dropAt??=time;
        }
        double seconds=(time-_dropAt)?.TotalSeconds??0;
        string severity=_dropAt==null?"NORMAL":seconds<options.Persistence.TotalSeconds?"PENDING":
            drop>=options.ExtremeDropPercent?"EXTREME":drop>=options.HighDropPercent?"HIGH":"WATCH";
        var refill=Replenish(old[0],now[0],time);
        return new(total,total-prior,drop,Drop(old[0].Quantity,now[0].Quantity),
            Drop(Sum(old,3),Sum(now,3)),Drop(prior,total),Drop(Sum(old,5,true),Sum(now,5,true)),
            Drop(matched,current),reduced,missing,exits,ready?severity:"INSUFFICIENT_DATA",seconds,refill);
    }

    private Recovery Replenish(MarketDepthLevel old,MarketDepthLevel now,DateTimeOffset t)
    {
        while (_refills.TryPeek(out var at) && (t-at).TotalSeconds>options.RollingWindowsSeconds[0])
            _refills.Dequeue();
        if (old.Price!=now.Price || (t-_lowAt)?.TotalSeconds>options.EventExpirySeconds)
        {
            _lowAt=_restoredAt=null;
            _refills.Clear();
            _rising=false;
        }
        bool up=old.Price==now.Price && now.Quantity>old.Quantity;
        if (old.Price==now.Price && now.Quantity<old.Quantity)
        {
            if (_lowAt==null || old.Quantity>=_peak)
            {
                _peak=old.Quantity;
                _low=now.Quantity;
                _lowAt=t;
            }
            if (now.Quantity<=_low) { _low=now.Quantity; _lowAt=t; }
            _rising=false;
            _restoredAt=null;
        }
        if (_lowAt==null) return new(0,null,null,null,_refills.Count,null,0,false,up);
        decimal lost=_peak-_low;
        decimal restored=Math.Clamp(now.Quantity-_low,0,lost);
        if (up && !_rising && restored>0 && old.Quantity<_peak)
        {
            // Only two distinct refill legs are needed for absorption. Bound the count under bursts.
            if (_refills.Count==10000) _refills.Dequeue();
            _refills.Enqueue(t);
            _rising=true;
        }
        if (restored>0) _restoredAt??=t;
        double duration=(t-_lowAt.Value).TotalSeconds;
        double held=(t-_restoredAt)?.TotalSeconds??0;
        return new(restored,lost>0?100*restored/lost:null,duration,
            duration>0?(double)restored/duration:null,_refills.Count,_peak>0?now.Quantity/_peak:null,
            held,held>=options.Persistence.TotalSeconds,up);
    }
}
