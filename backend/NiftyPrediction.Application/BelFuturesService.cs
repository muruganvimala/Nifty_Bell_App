using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public sealed class BelFuturesFeatureCalculator(DerivativeOptions o)
{
    public static decimal? Percent(decimal? delta,decimal? reference)=>reference>0?delta*100/reference:null;
    public BelFuturesSnapshot? Snapshot(DerivativeTape tape,BelDerivativeInstrument? i,DateTimeOffset at)
    {
        if(i==null || tape.At(i,at) is not {} q) return null;
        var quality=tape.Quality(q,at);
        var refs=new Dictionary<string,BelOpenInterestSnapshot>();
        refs["previousSession"]=tape.Interest(q,at,tape.Reference(i,at,true));
        refs["intraday"]=tape.Interest(q,at,tape.Reference(i,at,false));
        foreach(int m in o.Windows.Union([1,5,15]))
        {
            var time=at.AddMinutes(-m);
            var prev=tape.Fresh(i,time);
            refs[m+"m"]=tape.Interest(q,at,prev!=null && tape.Quality(prev,time).FreshOI?prev:null);
        }
        var oi=refs["1m"];
        var prior=tape.Price(i,at.AddMinutes(-1));
        var delta=tape.Price(i,at)-prior;
        var price=Percent(delta,prior);
        var pct=oi.ChangePercent;
        string state=!quality.FreshTrade || !quality.FreshQuote?"STALE":
            q.OpenInterest==null?"UNAVAILABLE":!quality.FreshOI?"STALE":
            price==null || pct==null?"INSUFFICIENT_DATA":
            Math.Abs(price.Value)<o.PricePercent || Math.Abs(pct.Value)<o.OIPercent?"NEUTRAL":
            pct>0?(price>0?"LONG_BUILDUP_CANDIDATE":"SHORT_BUILDUP_CANDIDATE"):
            price>0?"SHORT_COVERING_CANDIDATE":"LONG_UNWINDING_CANDIDATE";
        Positioning p=new(state,delta,price,oi,
            state.EndsWith("_CANDIDATE")?[price>0?"PRICE_UP":"PRICE_DOWN",pct>0?"OI_UP":"OI_DOWN"]:[],
            state=="NEUTRAL"?["BELOW_MOVEMENT_THRESHOLD"]:quality.MissingDataReason is {} reason?[reason]:[],quality);
        return new(q,quality,refs,p,quality.FreshQuote?q.AskPrice-q.BidPrice:null,
            quality.FreshQuote?(decimal?)q.BidQuantity+q.AskQuantity:null,
            i.ExpiryDate!.Value.DayNumber-NseCalendar.Date(at).DayNumber,
            tape.Acceleration(i,at,false),tape.Acceleration(i,at,true));
    }
}

public sealed class BelFuturesService(DerivativeOptions o):IBelFuturesService
{
    private readonly BelFuturesFeatureCalculator calc=new(o);
    public BelDerivativesFeatures Calculate(BelExpiryInformation master,DerivativeTape tape,DateTimeOffset at)
    {
        var f=o.EnableFutures?master.Futures.Where(i=>i.ExpiryDate>=NseCalendar.Date(at)).ToArray():[];
        var a=calc.Snapshot(tape,f.FirstOrDefault(),at);
        var b=calc.Snapshot(tape,o.IncludeNextFuture?f.ElementAtOrDefault(1):null,at);
        var spot=tape.Price(master.Cash,at);
        var old=at.AddMinutes(-1);
        var prev=tape.Price(master.Cash,old);
        var spotReturn=BelFuturesFeatureCalculator.Percent(spot-prev,prev);
        var px=a?.Quality.FreshTrade==true?a.Quote.LastTradedPrice:null;
        var next=b?.Quality.FreshTrade==true?b.Quote.LastTradedPrice:null;
        var basis=px-spot;
        var change=a==null?null:basis-(tape.Price(a.Quote.Instrument,old)-prev);
        return new(a,b,spot,basis,BelFuturesFeatureCalculator.Percent(basis,spot),change,
            basis switch{null=>null,>0=>"PREMIUM",<0=>"DISCOUNT",_=>"PAR"},spotReturn,
            a?.Positioning.ReturnPercent-spotReturn,next-px,
            a==null?"UNAVAILABLE":a.DaysToExpiry==0?"EXPIRY_DAY":b==null?"NEXT_UNAVAILABLE":"ACTIVE");
    }
}

public sealed class BelDerivativesDivergenceService(DerivativeOptions o)
{
    public Divergence Detect(BelDerivativesFeatures f,OptionsFeatures? chain,MicroContext? context,DateTimeOffset at)
    {
        List<string> signals=[],conflicts=[];
        var spot=f.SpotReturnPercent;
        var future=f.Current?.Positioning.ReturnPercent;
        var oi=f.Current?.Positioning.OI.Change;
        if(spot<0 && Math.Abs(future??decimal.MaxValue)<o.PricePercent) signals.Add("SPOT_DOWN_FUTURE_STABLE");
        if(spot>0 && f.BasisChange<0) signals.Add("SPOT_UP_PREMIUM_WEAKENS");
        if(spot<0 && oi>0) signals.Add("SPOT_DOWN_OI_UP");
        if(spot>0 && oi<0) signals.Add("SPOT_UP_OI_DOWN");
        if(Math.Abs(spot??decimal.MaxValue)<o.PricePercent && chain?.VolumeAcceleration>=o.VolumeSurge)
            signals.Add("STABLE_VOLUME_SURGE");
        if(spot<0 && chain?.Volatility.Change>0) signals.Add("SPOT_DOWN_IV_UP");
        if(f.BasisChange<0) signals.Add("BASIS_CONTRACTION");
        if(f.BasisChange>0) signals.Add("BASIS_EXPANSION");
        if(chain!=null)
        {
            if(Math.Abs(chain.Positioning.Changes.First(x=>x.Minutes==1).OIChange??0)>=o.PcrMove) signals.Add("PCR_JUMP");
            var near=chain.Chain.Contracts.Where(c=>c.Moneyness=="ATM").Select(c=>Math.Abs((decimal?)c.OI?.Change??0)).Sum();
            var total=chain.Chain.Contracts.Sum(c=>Math.Abs((decimal?)c.OI?.Change??0));
            if(near>=o.NearChange && near*2>=total) signals.Add("CONCENTRATED_ATM_CHANGE");
        }
        if(spot*future<0) conflicts.Add("OPPOSITE_SPOT_FUTURE_RETURNS");
        if(context!=null && (context.ExchangeTimestampUtc>at || context.AvailableAtUtc>at ||
            (at-context.ExchangeTimestampUtc).TotalSeconds>o.ContextSeconds)) context=null;
        if(spot*context?.Obi5<0) conflicts.Add("OPPOSING_BOOK");
        return new(at,1,signals.ToArray(),conflicts.ToArray(),context,"BEL spot + NFO matched observations");
    }
}
