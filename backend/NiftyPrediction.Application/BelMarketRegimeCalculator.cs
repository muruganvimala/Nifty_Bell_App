using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public sealed class BelMarketRegimeCalculator(MarketRegimeOptions o,NseCalendar calendar)
{
    public static readonly string[] Indexes=["NIFTY","BANKNIFTY","PSE","DEFENCE"];
    public BelMarketRegimeResult[] Calculate(DateTimeOffset cutoff,IEnumerable<MarketCandle> source,
        IEnumerable<MarketCandle> context)
    {
        var day=NseCalendar.Date(cutoff);
        if(!calendar.IsTradingDay(day) || cutoff.Offset!=TimeSpan.Zero) return [];
        var open=NseCalendar.Open(day);
        var grid=NseCalendar.Windows(day).SelectMany(w=>Enumerable.Range(0,(int)(w.End-w.Start).TotalMinutes)
            .Select(i=>w.Start.AddMinutes(i+1))).Where(t=>t<=cutoff).ToArray();
        int count=grid.Length;
        var slots=source.Where(x=>x.Symbol=="BEL" && x.Interval==CandleInterval.OneMinute &&
            x.StartUtc>=open && x.EndTimeUtc<=cutoff).ToLookup(x=>x.StartUtc);
        List<MarketCandle> bars=[];
        for(int j=0;j<count;j++)
        {
            // BEL-FEATURES-1 assumes a continuous prefix. Do not bridge a DR session break.
            if(grid[j]!=open.AddMinutes(j+1)) break;
            var group=slots[grid[j].AddMinutes(-1)];
            if(group.Count()!=1 || !ObservationReport.Eligible(group.Single()) || group.Single().Volume%1!=0) break;
            bars.Add(group.Single());
        }
        var indexes=context.Where(x=>x.Interval==CandleInterval.FiveMinutes && x.EndTimeUtc<=cutoff)
            .ToLookup(x=>(x.Symbol,x.EndTimeUtc));
        RegimeContext Context(int i)
        {
            int end=(i+1)/5*5;
            var t=open.AddMinutes(end);
            var bel=bars[end-1].Close/bars[end-5].Open-1;
            decimal? Return(string key)
            {
                var leg=indexes[(key,t)];
                return leg.Count()==1 && ObservationReport.Eligible(leg.Single())?leg.Single().Close/leg.Single().Open-1:null;
            }
            var rs=Indexes.ToDictionary(k=>k,k=>bel-Return(k));
            var market=Return("NIFTY");
            var bank=Return("BANKNIFTY");
            var sector=Return("DEFENCE")??Return("PSE");
            return new(t,rs,market==null || bank==null?null:market>0 && bank>0?"BULLISH":
                market<0 && bank<0?"BEARISH":"MIXED",sector==null?null:sector>0?"RISING":sector<0?"FALLING":"FLAT",
                sector==null?null:bel*sector>0?"CONFIRMED":bel*sector<0?"DIVERGENT":"FLAT");
        }
        var snapshots=bars.Count>0?BelPressureEngine.Snapshots(bars).ToArray():[];
        var tracker=new BelRegimeTransitionService(o);
        var output=new List<BelMarketRegimeResult>();
        decimal plus=0,minus=0,tr=0,adx=0,ema=bars.FirstOrDefault()?.Close??0;
        int shock= -10;
        for(int i=0;i<count;i++)
        {
            var t=grid[i];
            var coverage=new Dictionary<string,bool>{{"OHLCV",false},{"OBI",false},{"OFI",false},{"Liquidity",false},
                {"Futures",false},{"OI",false},{"PCR",false},{"IV",false}};
            foreach(var index in Indexes) coverage[index]=false;
            void Missing(string reason)
            {
                tracker.Observe(t,RegimeState.Unknown,[]);
                output.Add(new(t,t,t,RegimeState.Unknown,RegimeState.Unknown,null,null,[],[],[],"UNKNOWN",reason,
                    "SQL_CLOSE_PROXY",coverage));
            }
            if(i>=bars.Count){Missing(t!=open.AddMinutes(i+1)?"SPLIT_WINDOW_REQUIRES_RESET":"GAP_OR_INVALID_SESSION_PREFIX");continue;}
            var b=bars[i];var p=bars[Math.Max(0,i-1)];
            var prevEma=ema;
            ema+=(b.Close-ema)*2/(o.LongPeriod+1);
            var up=b.High-p.High;var down=p.Low-b.Low;
            int n=Math.Min(i+1,o.DmiPeriod);
            plus+=((up>down && up>0?up:0)-plus)/n;
            minus+=((down>up && down>0?down:0)-minus)/n;
            tr+=(Math.Max(b.High,p.Close)-Math.Min(b.Low,p.Close)-tr)/n;
            if(i>=o.DmiPeriod)
            {
                decimal dx=plus+minus==0?0:100*Math.Abs(plus-minus)/(plus+minus);
                adx+=(dx-adx)/Math.Min(i-o.DmiPeriod+1,o.DmiPeriod);
            }
            if(i+1<o.Warmup){Missing("WARMUP");continue;}
            if(snapshots[i] is not {} s || snapshots[i-1] is not {} prev ||
               snapshots[i-2] is not {} prev2 || s.RangeExpansion==null || s.Atr<=0 ||
               snapshots.Skip(i-o.ReferencePeriod).Take(o.ReferencePeriod).Any(x=>x==null))
            { Missing("UNDEFINED_INDICATOR");continue; }
            decimal Ret(int k)=>b.Close/bars[i-k].Close-1;
            var norm=s.Atr/b.Close;
            var reference=Enumerable.Range(i-o.ReferencePeriod,o.ReferencePeriod)
                .Select(j=>snapshots[j]!.Atr/bars[j].Close).ToArray();
            var pct=100m*reference.Average(x=>x<norm?1m:x==norm?.5m:0m);
            var closes=Enumerable.Range(i-o.BandPeriod+1,o.BandPeriod).ToArray();
            var avg=closes.Average(j=>(double)bars[j].Close);
            var width=4*Math.Sqrt(closes.Average(j=>Math.Pow((double)bars[j].Close-avg,2)))/avg;
            var rv=Math.Sqrt(closes.Sum(j=>Math.Pow(Math.Log((double)(bars[j].Close/bars[j-1].Close)),2)));
            var first=bars.Take(15);
            var recent=bars.Skip(i-4).Take(5);
            var trough=Enumerable.Range(i-14,15).MinBy(j=>bars[j].Low);
            var highest=bars.Skip(i-15).Take(trough-i+15).Max(x=>x.High);
            var floor=bars[trough].Low;
            var high=bars.Skip(i-2).Take(3).Max(x=>x.High);
            var low=bars.Skip(i-2).Take(3).Min(x=>x.Low);
            var earlier=bars.Skip(i-5).Take(3);
            var ctx=Context(i);
            var f=new RegimeFeatures(b.Close,s.Fast,s.Slow,ema,s.Fast-prev.Fast,s.Slow-prev.Slow,ema-prevEma,
                adx,tr==0?0:100*plus/tr,tr==0?0:100*minus/tr,b.Close/s.Vwap-1,s.Vwap-prev.Vwap,
                high>earlier.Max(x=>x.High),low>earlier.Min(x=>x.Low),high<earlier.Max(x=>x.High),low<earlier.Min(x=>x.Low),
                b.Close>first.Max(x=>x.High)?"ABOVE":b.Close<first.Min(x=>x.Low)?"BELOW":"INSIDE",
                b.Close/s.Support-1,b.Close/s.Resistance-1,Ret(1),Ret(3),Ret(5),Ret(15),Ret(30),
                s.RelativeVolume,s.Atr,norm,pct,rv,width,s.RangeExpansion.Value,
                (recent.Max(x=>x.High)-recent.Min(x=>x.Low))/s.Atr,s.Atr-2*prev.Atr+prev2.Atr,
                floor/highest-1,b.Close/floor-1,ctx);
            coverage["OHLCV"]=true;
            foreach(var key in Indexes) coverage[key]=ctx.RelativeStrength[key]!=null;
            if(f.Expansion>=o.Shock && f.RelativeVolume>=1.5m && Math.Abs(f.R1)>=o.Fall/2) shock=i;
            var regime=Classify(f,tracker.State,i-shock<=1);
            string[] evidence=[regime.Trend,regime.Volatility,regime.Structure,
                f.PlusDI>f.MinusDI?"DMI_POSITIVE":f.PlusDI<f.MinusDI?"DMI_NEGATIVE":"DMI_FLAT",
                f.VwapDistance>0?"ABOVE_VWAP":f.VwapDistance<0?"BELOW_VWAP":"AT_VWAP",
                f.RelativeVolume>=1.5m?"HIGH_VOLUME":"ORDINARY_VOLUME",ctx.Broad??"MARKET_MISSING"];
            List<string> conflict=[];
            if(ctx.Alignment=="DIVERGENT") conflict.Add("SECTOR_DIVERGENCE");
            if(ctx.Broad=="BULLISH" && f.R5<0 || ctx.Broad=="BEARISH" && f.R5>0) conflict.Add("MARKET_DIVERGENCE");
            if((s.Fast-s.Slow)*f.VwapDistance<0) conflict.Add("VWAP_DISAGREES");
            var confirmed=tracker.Observe(t,regime,evidence);
            output.Add(new(t,t,t,confirmed.State,regime,f,null,evidence,conflict.ToArray(),confirmed.Changes,
                "VALID",confirmed.State==RegimeState.Unknown?"PERSISTENCE":null,"SQL_CLOSE_PROXY",coverage));
        }
        return output.ToArray();
    }

    public RegimeState Classify(RegimeFeatures f,RegimeState prior,bool shock=false)
    {
        var gap=f.Ema9/f.Ema20-1;
        bool aligned=prior.Trend.EndsWith(gap>0?"UPTREND":"DOWNTREND");
        decimal threshold=o.TrendGap*(aligned?1-o.Hysteresis:1);
        bool strong=f.Adx>=o.StrongAdx*(aligned && prior.Trend.StartsWith("STRONG")?1-o.Hysteresis:1);
        string trend=Math.Abs(gap)<threshold || f.Adx<o.WeakAdx?"SIDEWAYS":
            gap>0 && f.PlusDI>f.MinusDI && f.Slope20>0?
                strong && f.Ema20>f.LongEma && f.LongSlope>0 && f.VwapDistance>0?"STRONG_UPTREND":"WEAK_UPTREND":
            gap<0 && f.MinusDI>f.PlusDI && f.Slope20<0?
                strong && f.Ema20<f.LongEma && f.LongSlope<0 && f.VwapDistance<0?"STRONG_DOWNTREND":"WEAK_DOWNTREND":"SIDEWAYS";
        string vol=f.AtrPercentile>=o.Extreme?"EXTREME_VOLATILITY":f.AtrPercentile>=o.High?"HIGH_VOLATILITY":
            f.AtrPercentile<=o.Low?"LOW_VOLATILITY":"NORMAL_VOLATILITY";
        bool fallen=f.Drawdown<=-o.Fall;
        string structure=shock?"MARKET_SHOCK":
            fallen && f.Bounce>=o.Fall/2 && f.R3>0 && f.Slope9>0?"RECOVERY_CANDIDATE":
            fallen && f.Compression<=2.7m && Math.Abs(f.R3)<o.Fall/2?"POST_FALL_CONSOLIDATION":
            f.ResistanceDistance>0 && f.RelativeVolume>=1?"BREAKOUT_CANDIDATE":
            f.SupportDistance<0 && f.RelativeVolume>=1?"BREAKDOWN_CANDIDATE":
            f.Compression<2 && f.AtrPercentile<=50?"RANGE_COMPRESSION":
            trend.EndsWith("UPTREND") && f.HigherHigh && f.HigherLow ||
            trend.EndsWith("DOWNTREND") && f.LowerHigh && f.LowerLow?"TREND_CONTINUATION":"UNKNOWN";
        return new(trend,vol,structure);
    }
}
