using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public sealed class BelEarlyWarningOptions
{
    public decimal RelativeVolume { get; init; } = 2;
    public decimal WeakRsi { get; init; } = 45;
    public int Watch { get; init; } = 3;
    public int Warning { get; init; } = 5;
    public int Strong { get; init; } = 7;
    public double RiskThreshold { get; init; } = .5;
    public int SellingPressureThreshold { get; init; } = 5;
    public void Validate()
    {
        if (RelativeVolume <= 0 || WeakRsi is <= 0 or >= 50 ||
            Watch < 1 || Watch >= Warning || Warning >= Strong || Strong > 10 ||
            !double.IsFinite(RiskThreshold) || RiskThreshold is < 0 or > 1 ||
            SellingPressureThreshold is < 0 or > 9)
            throw new InvalidOperationException("Invalid Bel:EarlyWarning thresholds.");
    }
    public string Classify(int score, string direction) =>
        score >= Strong ? $"STRONG_{direction}_WARNING" :
        score >= Warning ? $"EARLY_{direction}_WARNING" : score >= Watch ? "WATCH" : "NORMAL";
}

public record BelEarlyWarning(string Symbol, DateTimeOffset TimestampUtc, DateTimeOffset CompletedUtc,
    decimal Price, decimal Return1m, decimal Return3m, decimal Return5m, decimal RelativeVolume,
    decimal RelativeVolumeChange, decimal Vwap, decimal VwapDistance, decimal VwapSlope, string VwapCross,
    decimal Ema9, decimal Ema20, string EmaCross, decimal Rsi, decimal RsiChange,
    decimal Atr, decimal? RangeExpansion, decimal Support, decimal Resistance,
    DateTimeOffset ContextStartUtc, IReadOnlyDictionary<string,string> IndexDirections,
    int FallScore, string FallLevel, string[] FallReasons, int RiseScore, string RiseLevel, string[] RiseReasons,
    double? FiveMinuteFallProbability, int? FiveMinuteSellingPressure, string CombinedSignal,
    string DataQuality, bool OrderBookAvailable = false)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public int? FiveMinuteBuyingPressure { get; init; }
}

public interface IBelRiskReader
{
    Task<IReadOnlyList<PredictionHistory>> ReadRiskAsync(DateTimeOffset open, DateTimeOffset cutoff, CancellationToken ct);
}

public interface IBelWarningPublisher
{
    Task PublishWarningAsync(BelEarlyWarning warning, CancellationToken ct);
}

public sealed class BelEarlyWarningService(IMarketCandleRepository repository, BelPressureService pressure,
    IBelRiskReader history, BelEarlyWarningOptions options, NseCalendar calendar, TimeProvider clock)
{
    // Output timestamps refer to the start and close of the source minute respectively.
    public async Task<IReadOnlyList<BelEarlyWarning>> SessionAsync(DateTimeOffset cutoff, CancellationToken ct)
    {
        if (cutoff.Offset != TimeSpan.Zero || cutoff.Year < 2000 || cutoff > clock.GetUtcNow())
            throw new ArgumentException("Expected a past UTC cutoff.");
        var day = NseCalendar.Date(cutoff);
        var open = NseCalendar.Open(day);
        if (!calendar.IsTradingDay(day)) return [];
        var count = Math.Min(NseCalendar.Minutes(day),(int)(cutoff-open).TotalMinutes);
        if (count < 22) return [];
        var rows = await repository.GetAsync("BEL", CandleInterval.OneMinute, open, open.AddMinutes(count-1),ct);
        var bars = new List<MarketCandle>();
        // A missing or ambiguous minute invalidates all later session VWAP values.
        foreach (var group in rows.GroupBy(b=>b.StartUtc).OrderBy(g=>g.Key))
        {
            var b = group.First();
            if (group.Count()!=1 || b.Symbol!="BEL" || b.Interval!=CandleInterval.OneMinute ||
                b.StartUtc.Offset!=TimeSpan.Zero || b.StartUtc!=open.AddMinutes(bars.Count) ||
                !b.IsFinal || b.EndTimeUtc>cutoff || bars.Count>=count ||
                b.DataQuality is not (CandleDataQuality.HistoricalValidated or CandleDataQuality.Observed or CandleDataQuality.Complete) ||
                b.Volume is null or < 0 || b.Volume%1!=0 || b.Low<=0 ||
                b.Low>Math.Min(b.Open,b.Close) || b.High<Math.Max(b.Open,b.Close)) break;
            bars.Add(b);
        }
        if (bars.Count<22) return [];
        var lastFive = open.AddMinutes((bars.Count/5-1)*5);
        var indexes = await pressure.IndexesAsync(open,lastFive,ct);
        var pressures = (await pressure.SessionThroughAsync(open,lastFive,indexes,ct)).ToDictionary(x=>x.TimestampUtc);
        var risks = (await history.ReadRiskAsync(open,bars[^1].EndTimeUtc,ct))
            .Where(x=>x.Symbol=="BEL" && x.ModelVersion.StartsWith("BEL-RISK-",StringComparison.Ordinal) &&
                x.DownProbability is >=0 and <=1 && x.PredictionTimeUtc>=x.InputCandleTimeUtc.AddMinutes(5) &&
                x.DataQuality is "HistoricalValidated" or "ValidatedWithLive" && x.VolumeStatus=="Measured")
            .ToLookup(x=>x.InputCandleTimeUtc);
        var points=BelPressureEngine.Snapshots(bars).ToArray();
        var results=new List<BelEarlyWarning>();
        for (int i=21;i<bars.Count;i++)
        {
            ct.ThrowIfCancellationRequested();
            if (points[i] is not {} x || points[i-1] is not {} prev) continue;
            var b=bars[i];
            var context=open.AddMinutes(((i+1)/5-1)*5);
            var market=indexes[context];
            var risk=risks[context].Where(r=>r.PredictionTimeUtc<=b.EndTimeUtc &&
                (!r.AsOfUtc.HasValue || (r.AsOfUtc>=context.AddMinutes(5) && r.AsOfUtc<=b.EndTimeUtc)))
                .MaxBy(r=>r.PredictionTimeUtc)?.DownProbability;
            var selling=pressures.GetValueOrDefault(context)?.SellingPressureScore;
            decimal Return(int n)=>b.Close/bars[i-n].Close-1;
            var fall=new BelPressureEngine.Score();
            var rise=new BelPressureEngine.Score();
            fall.Add(b.Close<x.Support,"SupportBreakdown",2);
            rise.Add(b.Close>x.Resistance,"ResistanceBreakout",2);
            foreach (var score in new[]{fall,rise})
                score.Add(x.RelativeVolume>options.RelativeVolume,"HighRelativeVolume",2);
            fall.Add(b.Close<x.Vwap,"BelowVWAP");
            rise.Add(b.Close>x.Vwap,"AboveVWAP");
            fall.Add(x.Vwap<prev.Vwap,"NegativeVWAPSlope");
            rise.Add(x.Vwap>prev.Vwap,"PositiveVWAPSlope");
            fall.Add(x.Fast<x.Slow,"EMA9BelowEMA20");
            rise.Add(x.Fast>x.Slow,"EMA9AboveEMA20");
            fall.Add(x.Rsi<options.WeakRsi,"WeakRSI");
            rise.Add(x.Rsi>100-options.WeakRsi,"StrongRSI");
            fall.Add(Return(3)<0,"NegativeThreeMinuteReturn");
            rise.Add(Return(3)>0,"PositiveThreeMinuteReturn");
            fall.Add(market["PSE"]=="Bearish","PseFalling");
            rise.Add(market["PSE"]=="Bullish","PseRising");
            var combined = risk is null || selling is null ? "UNAVAILABLE" :
                fall.Value>=options.Warning && risk>=options.RiskThreshold && selling>=options.SellingPressureThreshold
                    ? "SUDDEN_FALL_RISK" : "NO_TRADE";
            results.Add(new("BEL",b.StartUtc,b.EndTimeUtc,b.Close,Return(1),Return(3),Return(5),
                x.RelativeVolume,x.RelativeVolume-prev.RelativeVolume,x.Vwap,b.Close/x.Vwap-1,x.Vwap-prev.Vwap,
                Cross(bars[i-1].Close-prev.Vwap,b.Close-x.Vwap),x.Fast,x.Slow,Cross(prev.Fast-prev.Slow,x.Fast-x.Slow),
                x.Rsi,x.Rsi-prev.Rsi,x.Atr,x.RangeExpansion,x.Support,x.Resistance,context,market,
                fall.Value,options.Classify(fall.Value,"FALL"),fall.Reasons.ToArray(),
                rise.Value,options.Classify(rise.Value,"RISE"),rise.Reasons.ToArray(),risk,selling,combined,
                market.Values.Contains("Unavailable")?"PartialContext":"Valid")
                { FiveMinuteBuyingPressure=pressures.GetValueOrDefault(context)?.BuyingPressureScore });
        }
        return results;
    }

    private static string Cross(decimal previous,decimal current) =>
        previous>=0 && current<0 ? "DOWN" : previous<=0 && current>0 ? "UP" : "NONE";
}
