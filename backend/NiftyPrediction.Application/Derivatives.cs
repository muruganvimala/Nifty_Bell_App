using NiftyPrediction.Domain;
using System.Text.Json;

namespace NiftyPrediction.Application;

public sealed class DerivativeOptions
{
    public bool Enabled {get;set;}
    public bool EnableFutures {get;set;}=true;
    public bool EnableOptions {get;set;}=true;
    public bool EnableGreeks {get;set;}
    public bool EnableSignalR {get;set;}
    public bool EnableArchive {get;set;}
    public bool IncludeNextFuture {get;set;}=true;
    public bool IncludeNextExpiry {get;set;}
    public int StrikeCountEachSide {get;set;}=5;
    public int HysteresisSteps {get;set;}=1;
    public int[]? RollingWindowsMinutes {get;set;}
    public int[] Windows=>RollingWindowsMinutes??[1,5,15,30];
    public int MasterMinutes {get;set;}=60;
    public int SubscriptionSeconds {get;set;}=5;
    public int PublishMilliseconds {get;set;}=1000;
    public int QueueCapacity {get;set;}=2048;
    public int TokenBudget {get;set;}=100;
    public int QuoteSeconds {get;set;}=5;
    public int TradeSeconds {get;set;}=30;
    public int OISeconds {get;set;}=5;
    public int GreekSeconds {get;set;}=60;
    public int ContextSeconds {get;set;}=3;
    public decimal PricePercent {get;set;}=.05m;
    public decimal OIPercent {get;set;}=.1m;
    public decimal MaxSpreadPercent {get;set;}=5;
    public decimal PcrMove {get;set;}=.1m;
    public decimal VolumeSurge {get;set;}=10000;
    public decimal NearChange {get;set;}=10000;
    public int MaximumLegs=>(EnableFutures?(IncludeNextFuture?2:1):0)+
        (EnableOptions?(IncludeNextExpiry?2:1)*(2*StrikeCountEachSide+1)*2:0);
    public void Validate()
    {
        if(StrikeCountEachSide is <0 or >50 || HysteresisSteps<0 || HysteresisSteps>StrikeCountEachSide ||
            MasterMinutes is <5 or >1440 || SubscriptionSeconds is <1 or >300 ||
            PublishMilliseconds is <250 or >60000 || QueueCapacity is <32 or >65536 ||
            TokenBudget is <1 or >1000 || MaximumLegs==0 || MaximumLegs+6>TokenBudget ||
            Windows.Length is <1 or >30 || Windows.Any(m=>m is <1 or >30) ||
            Windows.Distinct().Count()!=Windows.Length || !Windows.Contains(1) ||
            new[]{QuoteSeconds,TradeSeconds,OISeconds,GreekSeconds,ContextSeconds}.Any(x=>x is <1 or >300) ||
            PricePercent<=0 || OIPercent<=0 || MaxSpreadPercent<=0 || PcrMove<=0 || VolumeSurge<=0 ||
            NearChange<=0 || EnableGreeks && !EnableOptions)
            throw new ArgumentException("Invalid BEL derivatives settings or insufficient subscription budget.");
    }
}
public interface IBelDerivativeInstrumentResolver
{
    void Load(JsonElement root,DateTimeOffset at);
    BelExpiryInformation? Resolve(DateTimeOffset at);
    void Invalidate();
}
public interface IBelFuturesService { BelDerivativesFeatures Calculate(BelExpiryInformation master,DerivativeTape tape,DateTimeOffset at); }
public interface IBelOptionsChainService { OptionsFeatures[] Calculate(BelExpiryInformation master,DerivativeTape tape,DateTimeOffset at,BelDerivativeInstrument[]? monitored=null); }

// Retain the last observation in each availability second and the opening reference.
// Missing a sub-second reference is conservative. Never take a later sample.
public sealed class DerivativeTape(DerivativeOptions o,NseCalendar calendar)
{
    private sealed class Series
    {
        internal readonly List<DerivativeQuote> Samples=[];
        internal DerivativeQuote? First,Previous;
    }
    private readonly Dictionary<BelDerivativeInstrument,Series> series=[];
    public string? RejectionReason {get;private set;}
    private string Reject(string code,string reason){RejectionReason=reason;return code;}
    // A reconnect invalidates intraday continuity. Keep only eligible prior-session closes.
    public void Restart(DateTimeOffset at)
    {
        var day=NseCalendar.Date(at);
        if(calendar.Previous(day) is not {} prev) { series.Clear(); return; }
        foreach(var (key,s) in series.ToArray())
        {
            var close=key.Exchange=="NSE"?NseCalendar.Close(prev):NseCalendar.FuturesClose(prev);
            var last=s.Samples.LastOrDefault();
            if(last!=null && last.AvailableAtUtc<=close && Quality(last,close).FreshOI) s.Previous=last;
            if(s.Previous==null || NseCalendar.Date(s.Previous.ExchangeTimestampUtc)!=prev || key.ExpiryDate<day)
                series.Remove(key);
            else {s.Samples.Clear();s.First=null;}
        }
    }
    public string? Add(DerivativeQuote q)
    {
        RejectionReason=null;
        var t=q.ExchangeTimestampUtc;
        var day=NseCalendar.Date(t);
        var open=NseCalendar.Open(day);
        if(t.Offset!=TimeSpan.Zero || t>q.ReceivedTimestampUtc || q.ReceivedTimestampUtc>q.AvailableAtUtc)
            return Reject("INVALID","INVALID_QUOTE_CLOCK");
        if(q.LastTradeTimestampUtc>t) return Reject("INVALID","INVALID_LAST_TRADE_CLOCK");
        if(!calendar.IsTradingDay(day) || t<open || t>=(q.Instrument.Exchange=="NSE"?NseCalendar.Close(day):NseCalendar.FuturesClose(day)))
            return Reject("INVALID","MARKET_CLOSED");
        if(q.Instrument.ExpiryDate<day) return Reject("INVALID","INVALID_EXPIRED_CONTRACT");
        if(q.LastTradedPrice<=0 || q.OpenInterest<0 || q.TradedVolume<0 || q.BidPrice>=q.AskPrice || q.BidQuantity<0 || q.AskQuantity<0)
            return Reject("INVALID","INVALID_CONTRACT_FIELDS");
        if(!Quality(q,q.AvailableAtUtc).FreshQuote) return Reject("STALE","STALE_QUOTE");
        if(!series.TryGetValue(q.Instrument,out var s)) series[q.Instrument]=s=new();
        var a=s.Samples;
        if(a.Count>0)
        {
            var last=a[^1];
            if(t<last.ExchangeTimestampUtc) return Reject("OUT_OF_ORDER","OUT_OF_ORDER_EXCHANGE_CLOCK");
            if(q.AvailableAtUtc<last.AvailableAtUtc) return Reject("OUT_OF_ORDER","OUT_OF_ORDER_AVAILABILITY");
            if(day!=NseCalendar.Date(last.ExchangeTimestampUtc))
            {
                var prev=calendar.Previous(day);
                var close=prev.HasValue?(q.Instrument.Exchange=="NSE"?NseCalendar.Close(prev.Value):NseCalendar.FuturesClose(prev.Value)):DateTimeOffset.MinValue;
                s.Previous=NseCalendar.Date(last.ExchangeTimestampUtc)==prev && last.AvailableAtUtc<=close && Quality(last,close).FreshOI?last:null;
                a.Clear(); s.First=null;
            }
            else
            {
                if(q.SequenceNumber<last.SequenceNumber) return Reject("OUT_OF_ORDER","OUT_OF_ORDER_SEQUENCE");
                if(q.SequenceNumber!=null && q.SequenceNumber==last.SequenceNumber ||
                    t==last.ExchangeTimestampUtc && q.SequenceNumber==null) return "DUPLICATE";
                if(last.AvailableAtUtc.ToUnixTimeSeconds()==q.AvailableAtUtc.ToUnixTimeSeconds()) a.RemoveAt(a.Count-1);
                if(a.Count>=2300) a.RemoveRange(0,100);
            }
        }
        s.First??=q;
        a.Add(q);
        return null;
    }
    public DerivativeQuote? Reference(BelDerivativeInstrument i,DateTimeOffset at,bool previous)
    {
        if(!series.TryGetValue(i,out var s) || s.First?.AvailableAtUtc>at) return null;
        return previous?s.Previous:s.First;
    }
    public DerivativeQuote? At(BelDerivativeInstrument i,DateTimeOffset at)
    {
        if(!series.TryGetValue(i,out var s)) return null;
        var a=s.Samples;
        int l=0,r=a.Count;
        while(l<r)
        {
            int m=(l+r)/2;
            if(a[m].AvailableAtUtc<=at) l=m+1; else r=m;
        }
        return l>0 && NseCalendar.Date(a[l-1].ExchangeTimestampUtc)==NseCalendar.Date(at)?a[l-1]:null;
    }
    public BelDerivativeQuality Quality(DerivativeQuote q,DateTimeOffset at)
    {
        var age=(at-q.ExchangeTimestampUtc).TotalSeconds;
        double? trade=(at-q.LastTradeTimestampUtc)?.TotalSeconds;
        bool fresh=age>=0 && age<=o.QuoteSeconds && q.AvailableAtUtc<=at;
        bool traded=fresh && trade>=0 && trade<=o.TradeSeconds && q.LastTradedPrice>0;
        bool oi=fresh && q.OpenInterest!=null && age<=o.OISeconds;
        bool liquid=traded && q.BidQuantity>0 && q.AskQuantity>0 && q.BidPrice>0 &&
            q.AskPrice>q.BidPrice && (q.AskPrice-q.BidPrice)*100/q.BidPrice<=o.MaxSpreadPercent;
        string? reason=!fresh?"STALE_QUOTE":!traded?"OLD_OR_MISSING_TRADE":!oi?"NO_FRESH_OI":!liquid?"ILLIQUID":null;
        return new(!fresh?"STALE":reason==null?"VALID":"PARTIAL",reason,age,trade,fresh,traded,oi,liquid);
    }
    public decimal? Price(BelDerivativeInstrument i,DateTimeOffset at)
        =>At(i,at) is {} q && (i.Exchange=="NSE"?Quality(q,at).FreshQuote:Quality(q,at).FreshTrade)?q.LastTradedPrice:null;
    public BelOpenInterestSnapshot Interest(DerivativeQuote q,DateTimeOffset at,DerivativeQuote? r)
    {
        if(r?.Instrument!=q.Instrument || r.AvailableAtUtc>=q.AvailableAtUtc || r.ExchangeTimestampUtc>=q.ExchangeTimestampUtc || !Quality(r,r.AvailableAtUtc).FreshOI) r=null;
        var current=Quality(q,at).FreshOI?q.OpenInterest:null;
        var old=r?.OpenInterest;
        return new(q.ExchangeTimestampUtc,r?.ExchangeTimestampUtc,current,old,current-old,
            old>0?(current-old)*100m/old:null);
    }
    public DerivativeQuote? Fresh(BelDerivativeInstrument i,DateTimeOffset at)
        =>At(i,at) is {} q && Quality(q,at).FreshQuote?q:null;
    public long? Acceleration(BelDerivativeInstrument i,DateTimeOffset at,bool volume)
    {
        long? Value(int m)
        {
            var time=at.AddMinutes(-m);
            var q=Fresh(i,time);
            return volume?q?.TradedVolume:q!=null && Quality(q,time).FreshOI?q.OpenInterest:null;
        }
        var x=Value(0);var y=Value(1);var z=Value(2);
        if(volume && (x<y || y<z)) return null;
        return checked((x-y)-(y-z));
    }
}
