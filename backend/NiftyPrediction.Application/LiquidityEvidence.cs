using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

internal sealed class LiquidityEvidence(LiquidityOptions options,bool buy)
{
    private decimal? _stablePrice, _level, _startMid;
    private DateTimeOffset? _since,_detected,_strengthened,_failed,_expired,_defending;
    private bool _broken;
    private int _initialCount;
    private decimal? _lastImpact;

    public Absorption Observe(LiquiditySnapshot x, OrderFlowSnapshot flow,LiquidityRollingStatistics w)
    {
        string prefix=buy?"BUY_":"SELL_";
        var at=x.AvailableAtUtc;
        var price=buy?x.BestBid:x.BestAsk;
        var side=buy?x.Bid:x.Ask;
        var refill=side.Replenishment;
        var d=flow.Dynamics;
        var previousImpact=_lastImpact;
        _lastImpact=x.PriceImpact;
        bool pressure=buy?x.OrderFlowImbalance<0:x.OrderFlowImbalance>0;
        bool broken=buy?price<_stablePrice:price>_stablePrice;
        double seconds=buy?d.NegativeSeconds:d.PositiveSeconds;
        decimal movement=x.MidPrice-(_startMid??x.MidPrice);
        double? units=w.MidVolatility>0?(double)movement/w.MidVolatility:null;
        bool limited=Math.Abs(movement)<=Math.Max(w.MedianSpread??0,(decimal)(w.MidVolatility??0));
        Absorption Result(string kind) => new(kind,seconds,movement,units,refill.EventCount,
            refill.DepthRecoveryRatio,d.Change,_since,_detected,_strengthened,_failed,_expired);
        if (w.DataQuality!=LiquidityQuality.VALID)
        {
            _since=_detected=_strengthened=_failed=_expired=null;
            _stablePrice=_startMid=null;
            return Result("INSUFFICIENT_EVIDENCE");
        }
        if (_detected!=null && _failed==null && _expired==null)
        {
            if (broken || (!limited && (buy?movement<0:movement>0)))
            {
                _failed=at;
                return Result(prefix+"ABSORPTION_FAILED");
            }
            if ((at-_detected.Value).TotalSeconds>=options.EventExpirySeconds || !pressure || price!=_stablePrice)
            {
                _expired=at;
                return Result("INSUFFICIENT_EVIDENCE");
            }
            bool improves=buy?d.MicropriceDirection>0 || d.Change>0:d.MicropriceDirection<0 || d.Change<0;
            if (refill.EventCount>_initialCount || (refill.Persistent && (improves || x.PriceImpact<previousImpact)))
                _strengthened??=at;
            return Result(prefix+(_strengthened!=null?"ABSORPTION_STRENGTHENING":"ABSORPTION_CANDIDATE"));
        }
        if (!pressure || price!=_stablePrice || _failed!=null || _expired!=null)
        {
            _since=_detected=_strengthened=_failed=_expired=null;
            _stablePrice=price;
            _startMid=x.MidPrice;
            movement=0;
            limited=true;
        }
        if (!pressure) return Result("INSUFFICIENT_EVIDENCE");
        if (_since==null) { _since=at; _startMid=x.MidPrice; _initialCount=refill.EventCount; }
        if (at-_since<options.Persistence || seconds<options.Persistence.TotalSeconds ||
            !limited || refill.EventCount<2 || refill.Quantity<=0 || refill.EventCount<=_initialCount)
            return Result("INSUFFICIENT_EVIDENCE");
        _detected=at;
        _initialCount=refill.EventCount;
        return Result(prefix+"ABSORPTION_CANDIDATE");
    }

    public Defence Defend(LiquiditySnapshot x,MarketDepthSnapshot book,LiquidityRollingStatistics w)
    {
        string prefix=buy?"SUPPORT_":"RESISTANCE_";
        decimal price=buy?x.BestBid:x.BestAsk;
        var side=buy?x.Bid:x.Ask;
        var ladder=buy?book.BidLevels:book.AskLevels;
        var t=x.AvailableAtUtc;
        if ((t-_defending)?.TotalSeconds>=options.EventExpirySeconds || w.DataQuality!=LiquidityQuality.VALID)
        { _defending=null; _level=null; _broken=false; }
        var level=_level??(buy?w.Support:w.Resistance);
        var distance=buy?price-level:level-price;
        decimal? qty=null;
        foreach(var l in ladder) if (l.Price==level) qty=l.Quantity;
        string kind="INSUFFICIENT_EVIDENCE";
        if (_broken && distance>=0)
        {
            kind=prefix+"RECLAIMED";
            _defending=null; _level=null; _broken=false;
        }
        else if (_level!=null && distance<0)
        {
            kind=prefix+"DEFENCE_FAILED";
            _broken=true;
        }
        else if (w.DataQuality==LiquidityQuality.VALID && (_level!=null ||
            (distance==0 && qty>0 && side.Replenishment.EventCount>=2 &&
            (buy?x.OrderFlowImbalance<0:x.OrderFlowImbalance>0))))
        {
            _level=level;
            _defending??=t;
            kind=prefix+(side.DropPercent>=options.WatchDropPercent ||
                x.Spread.ExpansionRatio>=options.ExpansionRatio?"DEFENCE_WEAKENING":"DEFENCE_CANDIDATE");
        }
        return new(kind,level,distance,qty);
    }
}
