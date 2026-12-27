using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

// One writer under the depth reader lock. Each window is updated once per accepted transition.
public sealed class OrderFlowStatisticsService(OrderFlowOptions options) : IOrderFlowStatisticsService
{
    private readonly Window[] _windows = options.RollingWindowsSeconds.Select(s=>new Window(s,options)).ToArray();
    public void Reset() { foreach (var w in _windows) w.Reset(); }
    public OrderFlowRollingStatistics[] Add(DateTimeOffset at, OrderFlowImbalanceResult flow,
        decimal previousDepth, double? acceleration)
    {
        var results = new OrderFlowRollingStatistics[_windows.Length];
        for (int i=0;i<results.Length;i++)
            results[i]=_windows[i].Add(at,flow,previousDepth,acceleration);
        return results;
    }

    private readonly record struct Point(double Time, decimal Raw, decimal Gross, decimal Depth);
    private sealed class Window(int seconds, OrderFlowOptions options)
    {
        private readonly Queue<Point> _points = new();
        private readonly SortedSet<decimal> _values = new();
        private readonly Dictionary<decimal,int> _counts = new();
        private DateTimeOffset? _origin;
        private decimal _positive, _negative, _depth, _gross;
        private double _x, _xx, _xy, _yy;
        private double? _lostAt;
        private decimal Sum => _positive+_negative;

        public void Reset()
        {
            _points.Clear();
            _values.Clear();
            _counts.Clear();
            _origin=null;
            _lostAt=null;
            _positive=_negative=_depth=_gross=0;
            _x=_xx=_xy=_yy=0;
        }

        private void Update(Point p,int sign)
        {
            int count=_counts.GetValueOrDefault(p.Raw)+sign;
            if (count==0) { _counts.Remove(p.Raw); _values.Remove(p.Raw); }
            else { _counts[p.Raw]=count; _values.Add(p.Raw); }
            if (p.Raw>0) _positive+=sign*p.Raw;
            else _negative+=sign*p.Raw;
            _depth+=sign*p.Depth;
            _gross+=sign*p.Gross;
            double y=(double)p.Raw;
            _x+=sign*p.Time;
            _xx+=sign*p.Time*p.Time;
            _xy+=sign*p.Time*y;
            _yy+=sign*y*y;
        }

        private double Std(int n) => _values.Count<=1 ? 0 :
            Math.Sqrt(Math.Max(0,_yy/n-Math.Pow((double)Sum/n,2)));

        public OrderFlowRollingStatistics Add(DateTimeOffset at,OrderFlowImbalanceResult flow,
            decimal priorDepth,double? acceleration)
        {
            _origin??=at;
            double t=(at-_origin.Value).TotalSeconds;
            while (_points.TryPeek(out var p) && p.Time<t-seconds) Update(_points.Dequeue(),-1);
            if (_points.Count==options.MaxObservationsPerWindow)
            {
                _lostAt=_points.Peek().Time;
                Update(_points.Dequeue(),-1);
            }
            if (_points.Count==0) ResetSums();
            int n=_points.Count;
            double sd=Std(n);
            double? z=n>=2 && sd>0 ? (double)(flow.RawOfi-Sum/n)/sd : null;
            var current=new Point(t,flow.RawOfi,flow.Gross,priorDepth);
            _points.Enqueue(current);
            Update(current,1);
            n++;
            double coverage=Math.Clamp((t-_points.Peek().Time)/seconds,0,1);
            double denom=n*_xx-_x*_x;
            string? reason=_lostAt>=t-seconds ? "CAPACITY_EVICTION" :
                n<options.MinimumObservations ? "SAMPLE_COUNT" :
                coverage<options.MinimumCoverage ? "COVERAGE" :
                _gross==0 ? "NO_QUEUE_CHANGE" : null;
            return new(seconds,n,coverage,n/(double)seconds,Sum,_positive,_negative,
                _depth>0 ? flow.RawOfi/(_depth/n) : null, _gross>0 ? Sum/_gross : null,z,Sum/n,
                Std(n),_values.Max>0?_values.Max:null,_values.Min<0?_values.Min:null,
                coverage>0 && denom>0 ? (n*_xy-_x*(double)Sum)/denom : null,
                n>=3 ? acceleration : null,
                reason==null ? OrderFlowQuality.VALID : OrderFlowQuality.INSUFFICIENT_DATA,reason);
        }

        private void ResetSums() => _x=_xx=_xy=_yy=0;
    }
}

public sealed class BelOrderFlowAccelerationService(OrderFlowOptions options)
{
    private decimal? _last;
    private double? _rate, _buy, _sell, _interval;
    private DateTimeOffset? _since;
    public void Reset()
    {
        _last=null;
        _rate=_buy=_sell=_interval=null;
        _since=null;
    }

    private static decimal Mid(MarketDepthSnapshot b) => (b.BidLevels[0].Price+b.AskLevels[0].Price)/2;
    private static decimal Spread(MarketDepthSnapshot b) => b.AskLevels[0].Price-b.BidLevels[0].Price;
    private static decimal? Micro(MarketDepthSnapshot b)
    {
        decimal bid=b.BidLevels[0].Quantity, ask=b.AskLevels[0].Quantity;
        return bid+ask>0 ? b.BidLevels[0].Price+Spread(b)*(bid/(bid+ask)) : null;
    }

    public FlowDynamics Add(MarketDepthSnapshot previous,MarketDepthSnapshot current,decimal raw)
    {
        var time=current.ReceivedTimestampUtc;
        double dt=(time-previous.ReceivedTimestampUtc).TotalSeconds;
        double? Rate(decimal? delta) => dt>0 ? (double?)delta/dt : null;
        double? Accel(double? rate,double? prior) => 2*(rate-prior)/(dt+_interval);
        decimal? change=raw-_last;
        var rate=Rate(change);
        var buy=Rate(Math.Max(0,raw)-(_last.HasValue?Math.Max(0,_last.Value):null));
        var sell=Rate(Math.Max(0,-raw)-(_last.HasValue?Math.Max(0,-_last.Value):null));
        var mid=Mid(current)-Mid(previous);
        var micro=Micro(current)-Micro(previous);
        bool reversal=_last is {} last && Math.Sign(last)*Math.Sign(raw)<0;
        if (!_last.HasValue || Math.Sign(_last.Value)!=Math.Sign(raw)) _since=time;
        double duration=(time-_since!.Value).TotalSeconds;
        string[] divergence=(mid,change) switch
        {
            (>0,<0) => ["PRICE_UP_FLOW_DETERIORATING"],
            (<0,>0) => ["PRICE_DOWN_FLOW_IMPROVING"],
            (0,_) when duration>=options.SustainedSeconds && raw>0 => ["FLAT_POSITIVE_FLOW"],
            (0,_) when duration>=options.SustainedSeconds && raw<0 => ["FLAT_NEGATIVE_FLOW"],
            _ => []
        };
        var result=new FlowDynamics(change,rate,Accel(rate,_rate),Accel(buy,_buy),Accel(sell,_sell),
            Rate((decimal)current.BidLevels[0].Quantity-previous.BidLevels[0].Quantity),
            Rate((decimal)current.AskLevels[0].Quantity-previous.AskLevels[0].Quantity),
            Rate(Spread(current)-Spread(previous)),micro.HasValue?Math.Sign(micro.Value):null,
            mid,raw!=0?mid/raw:null,reversal,raw>0?duration:0,raw<0?duration:0,divergence);
        _last=raw;
        _interval=dt;
        _rate=rate;
        _buy=buy;
        _sell=sell;
        return result;
    }
}
