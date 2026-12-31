using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public sealed class BelMicrostructureFeatureOptions
{
    public bool Enabled {get;set;}
    public int[] WindowsSeconds {get;set;}=[5,15,30,60,180,300];
    public int MaximumGapMilliseconds {get;set;}=3000;
    public int MaxObservations {get;set;}=50000;
}

// Serialized by the existing depth lock or an offline replay caller. No IO or model dependencies.
public sealed class BelMicrostructureFeatureService
{
    private readonly BelMicrostructureFeatureOptions options;
    private readonly decimal[] weights;
    private readonly Queue<(DateTimeOffset Time,double[] Values)> history=new();
    private MarketDepthSnapshot? previous;
    private double[]? lastObi,lastVelocity;
    private double? previousDt;
    private string segment=Guid.NewGuid().ToString("N");
    private string? resetReason="INITIAL_BASELINE";
    private static readonly string[] Levels=["L1","L3","L5","Weighted"];
    public BelMicrostructureFeatureService(BelMicrostructureFeatureOptions options,MarketDepthOptions? depth=null)
    {
        if(options.WindowsSeconds.Length==0 || options.WindowsSeconds.Any(w=>w<1 || w>300) ||
           options.WindowsSeconds.Distinct().Count()!=options.WindowsSeconds.Length ||
           options.MaximumGapMilliseconds<1 || options.MaxObservations<3)throw new ArgumentException("Invalid microstructure options");
        this.options=options;
        weights=(depth??new MarketDepthOptions()).Weights.ToArray();
    }
    public void Reset(string reason)
    {
        previous=null;lastObi=null;lastVelocity=null;previousDt=null;history.Clear();
        segment=Guid.NewGuid().ToString("N");resetReason=reason;
    }
    private static double Number(decimal value)=>(double)value;
    private static double? Number(decimal? value)=>value is {} v?(double)v:null;
    private static double Concentration(IReadOnlyList<MarketDepthLevel> levels)
    {
        double total=levels.Sum(l=>(double)l.Quantity);
        return total==0?double.NaN:levels.Sum(l=>Math.Pow(l.Quantity/total,2));
    }
    public BelMicrostructureSnapshot? Add(MarketDepthSnapshot book,OrderBookImbalanceResult obi,
        OrderFlowSnapshot? flow,LiquidityDetectionResult? liquidity,DateTimeOffset sourceAvailable,
        DateTimeOffset asOf,DateTimeOffset computedAt,string provenance,
        IReadOnlyDictionary<string,TimedMicroValue>? derivatives=null)
    {
        if(provenance is not ("RETROSPECTIVE_RECONSTRUCTION" or "PROSPECTIVE_OBSERVATION"))throw new ArgumentException("Explicit provenance required");
        if(book.Symbol!="BEL" || book.DataQuality!=MarketDepthQuality.VALID || book.BidLevels.Count!=5 || book.AskLevels.Count!=5 ||
           book.ExchangeTimestampUtc>book.ReceivedTimestampUtc || book.ReceivedTimestampUtc>sourceAvailable || sourceAvailable>asOf ||
           asOf>computedAt || (asOf-book.ExchangeTimestampUtc).TotalMilliseconds>options.MaximumGapMilliseconds ||
           !NseCalendar.Windows(NseCalendar.Date(book.ExchangeTimestampUtc),"BEL").Any(w=>book.ExchangeTimestampUtc>=w.Start && book.ExchangeTimestampUtc<w.End) ||
           new[]{obi.Obi1,obi.Obi3,obi.Obi5,obi.WeightedImbalance}.Any(x=>x==null))
        {Reset("INVALID_OR_STALE_BOOK");return null;}
        if(previous is {} p)
        {
            if(book.ExchangeTimestampUtc<p.ExchangeTimestampUtc || book.ReceivedTimestampUtc<=p.ReceivedTimestampUtc ||
               book.ExchangeTimestampUtc==p.ExchangeTimestampUtc && book.SequenceNumber==null && p.SequenceNumber==null ||
               book.SequenceNumber.HasValue && p.SequenceNumber.HasValue && book.SequenceNumber<=p.SequenceNumber)return null;
            if(book.InstrumentToken!=p.InstrumentToken || book.Exchange!=p.Exchange || NseCalendar.Date(book.ExchangeTimestampUtc)!=NseCalendar.Date(p.ExchangeTimestampUtc) ||
               book.SequenceNumber.HasValue!=p.SequenceNumber.HasValue ||
               (book.ReceivedTimestampUtc-p.ReceivedTimestampUtc).TotalMilliseconds>options.MaximumGapMilliseconds ||
               (book.ExchangeTimestampUtc-p.ExchangeTimestampUtc).TotalMilliseconds>options.MaximumGapMilliseconds)
                Reset("SESSION_INSTRUMENT_OR_TIME_DISCONTINUITY");
        }
        var values=new Dictionary<string,double?>();var missing=new Dictionary<string,string>();var states=new Dictionary<string,string>();
        void Put(string key,double? value,string reason="UNAVAILABLE")
        {values[key]=value is {} v && double.IsFinite(v)?v:null;if(values[key]==null)missing[key]=reason;}
        double[] current=[Number(obi.Obi1!.Value),Number(obi.Obi3!.Value),Number(obi.Obi5!.Value),Number(obi.WeightedImbalance!.Value)];
        double? dt=previous==null?null:(book.ReceivedTimestampUtc-previous.ReceivedTimestampUtc).TotalSeconds;
        var velocity=new double[4];
        for(int i=0;i<4;i++)
        {
            Put("obi"+Levels[i],current[i]);
            double? v=dt>0 && lastObi!=null?(current[i]-lastObi[i])/dt:null;
            Put("obi"+Levels[i]+"Velocity",v,"CONTINUOUS_PAIR_REQUIRED");velocity[i]=v??double.NaN;
            Put("obi"+Levels[i]+"Acceleration",v!=null && lastVelocity!=null && previousDt>0?
                2*(v-lastVelocity[i])/(dt+previousDt):null,"THREE_CONTINUOUS_SNAPSHOTS_REQUIRED");
        }
        double[] quantities=new double[8];
        for(int i=0;i<4;i++)
        {
            int n=i==0?1:i==1?3:5;
            quantities[i]=book.BidLevels.Take(n).Select((l,k)=>l.Quantity*(i==3?(double)weights[k]:1d)).Sum();
            quantities[4+i]=book.AskLevels.Take(n).Select((l,k)=>l.Quantity*(i==3?(double)weights[k]:1d)).Sum();
            Put("bidDepth"+Levels[i],quantities[i]);Put("askDepth"+Levels[i],quantities[i+4]);
            Put("liquidityAsymmetry"+Levels[i],current[i]);
        }
        Put("bidConcentrationHhi",Concentration(book.BidLevels));Put("askConcentrationHhi",Concentration(book.AskLevels));
        Put("bidL1Share",Number(obi.BidConcentration));Put("askL1Share",Number(obi.AskConcentration));
        Put("microprice",Number(obi.Microprice));Put("micropriceDeviation",Number(obi.MicropriceDeviation));Put("spread",Number(obi.Spread));
        while(history.TryPeek(out var old) && (book.ReceivedTimestampUtc-old.Time).TotalSeconds>options.WindowsSeconds.Max())history.Dequeue();
        if(history.Count==options.MaxObservations){Reset("HISTORY_CAPACITY_LOSS");return null;}
        history.Enqueue((book.ReceivedTimestampUtc,quantities));var coverage=new Dictionary<int,double>();
        foreach(int seconds in options.WindowsSeconds)
        {
            var points=history.Where(p=>(book.ReceivedTimestampUtc-p.Time).TotalSeconds<=seconds).ToArray();
            double span=(points[^1].Time-points[0].Time).TotalSeconds;coverage[seconds]=Math.Min(1,span/seconds);
            var times=points.Select(p=>(p.Time-points[0].Time).TotalSeconds).ToArray();double mean=times.Average();
            double denominator=times.Sum(t=>(t-mean)*(t-mean));
            for(int i=0;i<8;i++)
            {
                double? slope=points.Length>=3 && coverage[seconds]>=.8 && denominator>0?
                    points.Select((p,k)=>(times[k]-mean)*p.Values[i]).Sum()/denominator:null;
                Put((i<4?"bid":"ask")+"LiquiditySlope"+Levels[i%4]+"_"+seconds+"s",slope,"INSUFFICIENT_CONTINUOUS_WINDOW");
            }
        }
        bool aligned=flow!=null && flow.ExchangeTimestampUtc==book.ExchangeTimestampUtc && flow.ReceivedTimestampUtc==book.ReceivedTimestampUtc && flow.SequenceNumber==book.SequenceNumber;
        Put("ofi",aligned?Number(flow!.Flow.RawOfi):null);Put("normalizedOfi",aligned?Number(flow!.NormalizedOfi):null);
        Put("ofiAcceleration",aligned?flow!.Dynamics.Acceleration:null);Put("spreadExpansionPerSecond",aligned?flow!.Dynamics.SpreadExpansionPerSecond:null);
        bool liquid=liquidity is {} lq && lq.Snapshot.ExchangeTimestampUtc==book.ExchangeTimestampUtc && lq.DataQuality==LiquidityQuality.VALID && lq.Snapshot.AvailableAtUtc<=asOf;
        Put("spreadExpansionRatio",liquid?Number(liquidity!.Snapshot.Spread.ExpansionRatio):null);
        Put("bidReplenishment",liquid?Number(liquidity!.Snapshot.Bid.Replenishment.Quantity):null);
        Put("askReplenishment",liquid?Number(liquidity!.Snapshot.Ask.Replenishment.Quantity):null);
        states["buyAbsorption"]=liquid?liquidity!.Buying.Classification:"UNAVAILABLE";
        states["sellAbsorption"]=liquid?liquidity!.Selling.Classification:"UNAVAILABLE";
        foreach(string name in new[]{"basis","openInterest","oiChange","pcr","atmIv","ivSkew","delta","gamma"})
        {
            var v=derivatives?.GetValueOrDefault(name);
            bool fresh=v!=null && v.Quality=="VALID" && v.ObservationUtc<=v.AvailableAtUtc && v.AvailableAtUtc<=asOf &&
                (asOf-v.ObservationUtc).TotalSeconds<=(name is "basis"?3:5);
            Put(name,fresh?v!.Value:null,v==null?"NO_GENUINE_OBSERVATION":"STALE_OR_PARTIAL_OBSERVATION");
        }
        previous=book;lastObi=current;lastVelocity=dt==null?null:velocity;previousDt=dt;
        return new("BEL",BelMicrostructureSnapshot.FeatureVersion,provenance,segment,book.ExchangeTimestampUtc,book.ReceivedTimestampUtc,
            sourceAvailable,asOf,computedAt,computedAt,"VALID_BASE",resetReason,values,states,missing,coverage);
    }
}
