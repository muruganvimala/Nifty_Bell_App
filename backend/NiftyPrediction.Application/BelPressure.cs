using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public sealed class BelPressureOptions
{
    public int Watch { get; init; } = 3;
    public int Strong { get; init; } = 5;
    public int Extreme { get; init; } = 7;
    public decimal BreakoutVolumeMultiple { get; init; } = 2;
    public decimal WickFraction { get; init; } = .4m;

    public string Classify(int score) =>
        score >= Extreme ? "Extreme" : score >= Strong ? "Strong" : score >= Watch ? "Watch" : "Neutral";

    public void Validate()
    {
        if (Watch < 1 || Watch >= Strong || Strong >= Extreme || Extreme > 9 ||
            BreakoutVolumeMultiple <= 0 || WickFraction is <= 0 or > 1)
            throw new InvalidOperationException("Invalid Bel:Pressure thresholds.");
    }
}

public sealed record BelPressureDto(
    string Symbol, DateTimeOffset TimestampUtc, int BuyingPressureScore, int SellingPressureScore,
    string BuyingClassification, string SellingClassification, string PressureSignal,
    string TrapType, decimal TrapConfidence, string[] TrapConditions,
    string BreakoutStatus, decimal? TestedLevel, string[] BreakoutConditions,
    decimal Price, decimal Vwap, decimal VwapSlope, decimal Ema9, decimal Ema20, decimal Rsi,
    decimal RelativeVolume, decimal Support, decimal Resistance, string MarketConfirmation,
    IReadOnlyDictionary<string,string> IndexDirections, string[] BuyingConditions, string[] SellingConditions,
    string[] TriggeredConditions, string DataQuality, bool IsTradeCandidate);

public sealed class BelPressureService(IMarketCandleRepository repository, NseCalendar calendar,
    TimeProvider clock, BelPressureOptions options)
{
    public async Task<BelPressureDto> AnalyzeAsync(DateTimeOffset cutoff, CancellationToken ct)
    {
        var day = NseCalendar.Date(cutoff);
        var open = NseCalendar.Open(day);
        if (cutoff.Offset != TimeSpan.Zero || !calendar.IsTradingDay(day) || cutoff > clock.GetUtcNow() ||
            cutoff < open.AddMinutes(110) || cutoff > NseCalendar.Close(day))
            throw new ArgumentException("Supply a completed trading session cutoff from 110 minutes after open to continuous close in UTC.");
        int count = (int)(cutoff-open).TotalMinutes / 5;
        var latest = open.AddMinutes(5 * (count-1));
        var bars = await repository.GetAsync("BEL", CandleInterval.FiveMinutes, open, latest, ct);
        if (bars.Count != count || bars.Where((b,i) => !Valid(b,"BEL",open.AddMinutes(5*i)) ||
            b.Volume is null or < 0 || b.Volume % 1 != 0).Any())
            throw new ArgumentException("BEL needs a continuous finalized five-minute session with measured volume.");

        var market = new Dictionary<string,string>();
        foreach (var symbol in new[] { "NIFTY", "BANKNIFTY", "PSE" })
        {
            var rows = await repository.GetAsync(symbol,CandleInterval.FiveMinutes,latest,latest,ct);
            market[symbol] = rows.Count == 1 && Valid(rows[0],symbol,latest)
                ? rows[0].Close > rows[0].Open ? "Bullish" : rows[0].Close < rows[0].Open ? "Bearish" : "Flat"
                : "Unavailable";
        }
        return BelPressureEngine.Calculate(bars,market,options);
    }

    public async Task<IReadOnlyList<BelPressureDto>> SessionAsync(DateOnly day, CancellationToken ct)
    {
        if (!calendar.IsTradingDay(day) || day.Year < 2000 || day > NseCalendar.Date(clock.GetUtcNow())) return [];
        var open = NseCalendar.Open(day);
        var end = NseCalendar.Close(day).AddMinutes(-5);
        return await SessionThroughAsync(open,end,await IndexesAsync(open,end,ct),ct);
    }

    internal async Task<Dictionary<DateTimeOffset,IReadOnlyDictionary<string,string>>> IndexesAsync(
        DateTimeOffset open, DateTimeOffset end, CancellationToken ct)
    {
        var indexes = new Dictionary<string,Dictionary<DateTimeOffset,MarketCandle>>();
        foreach (var symbol in new[] { "NIFTY", "BANKNIFTY", "PSE" })
        {
            var rows = await repository.GetAsync(symbol,CandleInterval.FiveMinutes,open,end,ct);
            indexes[symbol] = rows.GroupBy(x=>x.StartUtc).Where(g=>g.Count()==1)
                .ToDictionary(g=>g.Key,g=>g.Single());
        }
        var result = new Dictionary<DateTimeOffset,IReadOnlyDictionary<string,string>>();
        for (var t=open; t<=end; t=t.AddMinutes(5))
            result[t] = indexes.ToDictionary(x=>x.Key,x=>
                x.Value.TryGetValue(t,out var c) && Valid(c,x.Key,t)
                    ? c.Close > c.Open ? "Bullish" : c.Close < c.Open ? "Bearish" : "Flat"
                    : "Unavailable");
        return result;
    }

    internal async Task<IReadOnlyList<BelPressureDto>> SessionThroughAsync(DateTimeOffset open, DateTimeOffset end,
        Dictionary<DateTimeOffset,IReadOnlyDictionary<string,string>> indexes, CancellationToken ct)
    {
        var bars = await repository.GetAsync("BEL", CandleInterval.FiveMinutes, open, end, ct);
        var prefix = new List<MarketCandle>();
        var results = new List<BelPressureDto>();
        foreach (var bar in bars)
        {
            if (bar.EndTimeUtc > clock.GetUtcNow() || !Valid(bar,"BEL",open.AddMinutes(prefix.Count*5)) ||
                bar.Volume is null or < 0 || bar.Volume % 1 != 0) break;
            prefix.Add(bar);
            if (prefix.Count < 22) continue;
            var market = indexes[bar.StartUtc];
            try { results.Add(BelPressureEngine.Calculate(prefix,market,options)); }
            catch (ArgumentException) { /* Undefined rolling volume for this prefix. */ }
        }
        return results;
    }

    private static bool Valid(MarketCandle b, string symbol, DateTimeOffset expected) =>
        b.Symbol == symbol && b.StartUtc == expected && b.StartUtc.Offset == TimeSpan.Zero &&
        b.IsFinal && b.Interval == CandleInterval.FiveMinutes && b.Low > 0 &&
        b.Low <= Math.Min(b.Open,b.Close) && b.High >= Math.Max(b.Open,b.Close) &&
        b.DataQuality is CandleDataQuality.Complete or CandleDataQuality.HistoricalValidated;
}

// Receives a validated session prefix. The last two bars are the candidate and its retest.
internal static class BelPressureEngine
{
    internal sealed record Snapshot(decimal Vwap, decimal Fast, decimal Slow, decimal Rsi,
        decimal RelativeVolume, decimal Support, decimal Resistance, decimal Atr, decimal? RangeExpansion);

    internal static IEnumerable<Snapshot?> Snapshots(IReadOnlyList<MarketCandle> bars)
    {
        decimal amount = 0, shares = 0, fast = bars[0].Close, slow = fast, gain = 0, loss = 0;
        decimal atr = 0;
        for (int i=0; i<bars.Count; i++)
        {
            var b = bars[i];
            var volume = b.Volume!.Value;
            amount += (b.High+b.Low+b.Close)/3 * volume;
            shares += volume;
            fast += (b.Close-fast)*2/10;
            slow += (b.Close-slow)*2/21;
            if (i > 0)
            {
                var change = b.Close-bars[i-1].Close;
                // Match BEL's adjust=false exponential smoothing seeded at the first difference.
                gain += (Math.Max(change,0)-gain)/(i == 1 ? 1 : 14);
                loss += (Math.Max(-change,0)-loss)/(i == 1 ? 1 : 14);
            }
            var tr = i == 0 ? b.High-b.Low :
                Math.Max(b.High,bars[i-1].Close)-Math.Min(b.Low,bars[i-1].Close);
            decimal? expansion = atr > 0 ? tr/atr : null;
            atr += (tr-atr)/(i == 0 ? 1 : 14);
            if (i < 20) { yield return null; continue; }
            var average = bars.Skip(i-20).Take(20).Average(x=>x.Volume!.Value);
            if (average <= 0 || shares <= 0) { yield return null; continue; }
            var levels = bars.Skip(i-10).Take(10);
            yield return new Snapshot(amount/shares,fast,slow,gain+loss == 0 ? 50 : 100*gain/(gain+loss),
                volume/average,levels.Min(x=>x.Low),levels.Max(x=>x.High),atr,expansion);
        }
    }

    internal sealed class Score
    {
        public int Value { get; private set; }
        public List<string> Reasons { get; } = [];
        public void Add(bool hit, string name, int weight = 1)
        {
            if (!hit) return;
            Value += weight;
            Reasons.Add(name);
        }
    }

    public static BelPressureDto Calculate(IReadOnlyList<MarketCandle> bars,
        IReadOnlyDictionary<string,string> market, BelPressureOptions options)
    {
        var snapshots = Snapshots(bars).TakeLast(2).ToArray();
        if (snapshots.Length < 2 || snapshots[0] is not { } prior || snapshots[1] is not { } now)
            throw new ArgumentException("Insufficient bars or undefined volume indicators.");
        var c = bars[^1];
        var buy = new Score();
        var sell = new Score();
        buy.Add(c.Close > now.Resistance,"ResistanceBreakout",2);
        sell.Add(c.Close < now.Support,"SupportBreakdown",2);
        buy.Add(now.RelativeVolume > 2,"HighRelativeVolume",2);
        sell.Add(now.RelativeVolume > 2,"HighRelativeVolume",2);
        buy.Add(c.Close > now.Vwap,"AboveVWAP");
        sell.Add(c.Close < now.Vwap,"BelowVWAP");
        buy.Add(now.Vwap > prior.Vwap,"PositiveVWAPSlope");
        sell.Add(now.Vwap < prior.Vwap,"NegativeVWAPSlope");
        buy.Add(now.Fast > now.Slow,"EMA9AboveEMA20");
        sell.Add(now.Fast < now.Slow,"EMA9BelowEMA20");
        buy.Add(now.Rsi > 60,"RSIAbove60");
        sell.Add(now.Rsi < 40,"RSIBelow40");
        buy.Add(market["PSE"] == "Bullish","NiftyPseStrong");
        sell.Add(market["PSE"] == "Bearish","NiftyPseWeak");
        var partial = market.Values.Contains("Unavailable");
        var confirmation = market.Values.Count(x=>x=="Bullish") >= 2 ? "Bullish" :
            market.Values.Count(x=>x=="Bearish") >= 2 ? "Bearish" : partial ? "Unavailable" : "Mixed";
        var best = Math.Max(buy.Value,sell.Value);
        var signal = best < options.Watch ? "Neutral" : buy.Value == sell.Value ? "Mixed" :
            best < options.Strong ? "Watch" :
            (best >= options.Extreme ? "Institutional" : "Abnormal") +
            (buy.Value > sell.Value ? "BuyingPressure" : "SellingPressure");

        var pattern = EvaluatePattern(bars[^2],c,prior,now,options);
        var reasons = buy.Value == sell.Value ? buy.Reasons.Union(sell.Reasons) :
            buy.Value > sell.Value ? buy.Reasons : sell.Reasons;
        return new("BEL",c.StartUtc,buy.Value,sell.Value,options.Classify(buy.Value),options.Classify(sell.Value),
            signal,pattern.Trap,pattern.Confidence,pattern.TrapReasons,pattern.Status,pattern.Level,pattern.Checks,
            c.Close,now.Vwap,now.Vwap-prior.Vwap,now.Fast,now.Slow,now.Rsi,now.RelativeVolume,
            now.Support,now.Resistance,confirmation,market,buy.Reasons.ToArray(),sell.Reasons.ToArray(),
            reasons.Union(pattern.TrapReasons).ToArray(),partial ? "PartialContext" : "Valid",false);
    }

    private record Pattern(string Status, decimal? Level, string[] Checks, string Trap = "None",
        decimal Confidence = 0, string[]? Evidence = null)
    {
        public string[] TrapReasons => Evidence ?? [];
    }

    private static Pattern EvaluatePattern(MarketCandle p, MarketCandle c, Snapshot a, Snapshot b,
        BelPressureOptions options)
    {
        // Freeze support/resistance before the candidate. A wick alone can start a trap.
        var range = p.High-p.Low;
        var upper = range > 0 && p.High-Math.Max(p.Open,p.Close) >= range*options.WickFraction;
        var lower = range > 0 && Math.Min(p.Open,p.Close)-p.Low >= range*options.WickFraction;
        var bull = p.High > a.Resistance && (upper || p.Close <= (p.High+p.Low)/2) &&
            c.Close < a.Resistance && c.Close < c.Open && c.Volume > p.Volume &&
            ((p.Close >= a.Vwap && c.Close < b.Vwap) || c.High >= a.Resistance);
        var bear = p.Low < a.Support && (lower || p.Close >= (p.High+p.Low)/2) &&
            c.Close > a.Support && c.Volume < p.Volume && p.Close <= a.Vwap && c.Close > b.Vwap;
        if (bull)
            return new("FailedBreakout",a.Resistance,[],"BullTrap",upper && c.Close < b.Vwap ? 1m : .8m,
                ["ResistancePierced", upper ? "LongUpperWick" : "WeakBullishClose","ClosedBelowResistance",
                 "HigherRedBarVolumeProxy", p.Close >= a.Vwap && c.Close < b.Vwap ? "LostVWAP" : "FailedResistanceRetest"]);
        if (bear)
            return new("FailedBreakdown",a.Support,[],"BearTrap",lower && c.Close > c.Open ? 1m : .8m,
                ["SupportPierced",lower ? "LongLowerWick" : "WeakBearishClose","SupportReclaimed",
                 "LowerVolumeProxy","VWAPReclaimed"]);

        var up = p.Close > a.Resistance;
        if (up || p.Close < a.Support)
        {
            var level = up ? a.Resistance : a.Support;
            var checks = new Score();
            checks.Add(true,up ? "ClosedAboveResistance" : "ClosedBelowSupport");
            checks.Add(a.RelativeVolume > options.BreakoutVolumeMultiple,"SufficientBreakVolume");
            checks.Add(up ? c.Low > level : c.High < level,"HeldLevel");
            checks.Add(c.Volume < p.Volume,"LowerRetestVolume");
            checks.Add(up ? p.Close > a.Vwap && c.Close > b.Vwap : p.Close < a.Vwap && c.Close < b.Vwap,
                "VWAPConfirmed");
            checks.Add(up ? c.High > p.High : c.Low < p.Low,up ? "HigherHigh" : "LowerLow");
            if (checks.Value == 6)
                return new(up ? "GenuineBreakout" : "GenuineBreakdown",level,checks.Reasons.ToArray());
            return new(up ? "UnconfirmedBreakout" : "UnconfirmedBreakdown",level,checks.Reasons.ToArray());
        }
        if (c.Close > b.Resistance) return new("PendingBreakout",b.Resistance,["ClosedAboveResistance"]);
        if (c.Close < b.Support) return new("PendingBreakdown",b.Support,["ClosedBelowSupport"]);
        return new("None",null,[]);
    }
}
