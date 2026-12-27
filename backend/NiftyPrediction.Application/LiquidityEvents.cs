using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

// One state machine per event family. Readers receive immutable event versions.
public sealed class LiquidityEvents(LiquidityOptions options,ArchiveOptions? archive=null) : ILiquidityEventDetector
{
    private readonly Dictionary<string,int> _initial=new();
    private readonly List<EventChange> _changes=[];
    private string[] _conditions=[],_conflicts=[];
    public EventChange[] DrainChanges()
    {
        var result=_changes.ToArray();
        _changes.Clear();
        return result;
    }
    private void Record(LiquidityEvent e,int severity)
    {
        if (archive is {Enabled:true,EnableEventArchive:true})
            _changes.Add(new(e,_initial[e.EventType],severity,_conditions,_conflicts));
    }
    private readonly Dictionary<string,LiquidityEvent> _active=new();
    private readonly Dictionary<string,DateTimeOffset> _cooldown=new();
    private readonly HashSet<string> _expired=new();
    private readonly Dictionary<string,int> _last=new();
    private readonly Queue<LiquidityEvent> _history=new();
    public LiquidityEvent[] Active=>_active.Values.ToArray();
    public LiquidityEvent[] History=>_history.ToArray();
    public long Created { get; private set; }
    public long Suppressed { get; private set; }
    public long Evicted { get; private set; }

    private void Close(LiquidityEvent e,DateTimeOffset at,LiquidityEventState state,string reason)
    {
        _active.Remove(e.EventType);
        _last.Remove(e.EventType);
        _cooldown[e.EventType]=at.AddSeconds(options.CooldownSeconds);
        if (_history.Count==options.MaxHistory) { _history.Dequeue(); Evicted++; }
        var terminal=e with {State=state,UpdatedUtc=at,ResolutionUtc=at,
            DurationSeconds=(at-e.DetectedUtc).TotalSeconds,TerminationReason=reason,
            Quality=state==LiquidityEventState.INVALIDATED?LiquidityQuality.INVALID:e.Quality};
        Record(terminal,0);
        _history.Enqueue(terminal);
    }

    public void Invalidate(DateTimeOffset time,string reason)
    {
        foreach (var e in Active) Close(e,time<e.UpdatedUtc?e.UpdatedUtc:time,LiquidityEventState.INVALIDATED,reason);
        _expired.Clear();
        _cooldown.Clear();
    }

    public void Update(LiquidityDetectionResult r)
    {
        var x=r.Snapshot;
        _conditions=r.TriggeredConditions;
        _conflicts=r.ConflictingConditions;
        var t=x.AvailableAtUtc;
        if (r.DataQuality!=LiquidityQuality.VALID) { Invalidate(t,"COVERAGE"); return; }
        void Track(string type,int severity,string reason="CONDITION_CLEARED",Absorption? timeline=null)
        {
            if (severity==0) _expired.Remove(type);
            if (_active.TryGetValue(type,out var e))
            {
                double duration=(t-e.DetectedUtc).TotalSeconds;
                var next=e with {Latest=x,UpdatedUtc=t,DurationSeconds=duration,AbsorptionTimeline=timeline};
                if (duration>=options.EventExpirySeconds)
                {
                    _expired.Add(type);
                    Close(next,t,LiquidityEventState.EXPIRED,"TIME_LIMIT");
                }
                else if (severity==0) Close(next,t,LiquidityEventState.RESOLVED,reason);
                else
                {
                    var state=severity>_last[type]?LiquidityEventState.STRENGTHENING:
                        severity<_last[type]?LiquidityEventState.WEAKENING:LiquidityEventState.ACTIVE;
                    _active[type]=next with {State=state,PeakSeverity=Math.Max(severity,e.PeakSeverity)};
                    if (state!=e.State || severity!=_last[type]) Record(_active[type],severity);
                    _last[type]=severity;
                    Suppressed++;
                }
                return;
            }
            if (severity==0) return;
            if (_expired.Contains(type) || _cooldown.GetValueOrDefault(type)>t) { Suppressed++; return; }
            _active[type]=new(Guid.NewGuid(),x.Symbol,type,LiquidityEventState.DETECTED,t,t,null,x,x,
                severity,0,r.DataQuality,null,timeline);
            _initial[type]=_last[type]=severity;
            Record(_active[type],severity);
            Created++;
        }
        static int Loss(SideLiquidity s)=>s.Severity switch {"WATCH"=>1,"HIGH"=>2,"EXTREME"=>3,_=>0};
        static int Evidence(Absorption a)=>a.Classification.EndsWith("_STRENGTHENING")?2:
            a.Classification.EndsWith("_CANDIDATE")?1:0;
        Track("BID_DISAPPEARANCE",Loss(x.Bid),"DEPTH_RECOVERED");
        Track("ASK_DISAPPEARANCE",Loss(x.Ask),"DEPTH_RECOVERED");
        Track("BID_REPLENISHED",x.Bid.Replenishment.Persistent?1:0);
        Track("ASK_REPLENISHED",x.Ask.Replenishment.Persistent?1:0);
        Track("VACUUM",r.Classification==LiquidityClassification.NORMAL_LIQUIDITY?0:r.SeverityScore);
        Track("BUY_ABSORPTION",Evidence(r.Buying),r.Buying.FailedUtc!=null?"FAILED":"EVIDENCE_ENDED",r.Buying);
        Track("SELL_ABSORPTION",Evidence(r.Selling),r.Selling.FailedUtc!=null?"FAILED":"EVIDENCE_ENDED",r.Selling);
        Track("SPREAD_STRESS",x.Spread.PersistenceSeconds>=options.Persistence.TotalSeconds?
            x.Spread.Classification switch {"EXTREME_SPREAD"=>3,"SPREAD_EXPANSION"=>2,_=>1}:0);
        Track("SUPPORT_FAILED",r.Support.Classification=="SUPPORT_DEFENCE_FAILED"?1:0,r.Support.Classification);
        Track("RESISTANCE_FAILED",r.Resistance.Classification=="RESISTANCE_DEFENCE_FAILED"?1:0,r.Resistance.Classification);
    }
}
