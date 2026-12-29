using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public sealed class NseCalendar
{
    private static readonly TimeZoneInfo India = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
    private readonly HashSet<DateOnly> _holidays;
    public NseCalendar(IEnumerable<DateOnly>? holidays = null) => _holidays = holidays?.ToHashSet() ?? [];
    public static DateOnly Date(DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, India).DateTime);
    private record Hours(int Start,int Eligible,int Cash,int Index,int Derivatives,int[]? Auction,int[][]? Windows);
    private record Table(Dictionary<string,Hours> Hours,Dictionary<DateOnly,string> Days);
    private static readonly Table Schedule = Load();
    private static Table Load()
    {
        using var stream = typeof(NseCalendar).Assembly.GetManifestResourceStream("nse-sessions.json")!;
        return System.Text.Json.JsonSerializer.Deserialize<Table>(stream,
            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    }
    public static string Kind(DateOnly day) => Schedule.Days.GetValueOrDefault(day,"unverified");
    public static bool Known(DateOnly day) => Kind(day)!="unverified";
    private static Hours? HoursFor(DateOnly day) => Schedule.Hours.GetValueOrDefault(Kind(day));
    private static DateTimeOffset At(DateOnly day,int minutes) =>
        new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue),TimeSpan.FromMinutes(330)).AddMinutes(minutes).ToUniversalTime();

    // Closed or unknown dates have an empty window. A date anchor is never trading permission.
    public static DateTimeOffset Open(DateOnly day) => At(day,HoursFor(day)?.Start ?? 0);
    public bool IsTradingDay(DateOnly day) => HoursFor(day)!=null && !_holidays.Contains(day);
    public DateOnly? Previous(DateOnly day)
    {
        // An unverified date may itself be a session. Never hop across it.
        while(day>DateOnly.MinValue)
        {
            day=day.AddDays(-1);
            if(!Known(day)) break;
            if(IsTradingDay(day)) return day;
        }
        return null;
    }
    public static bool VerifiedRange(DateOnly first,DateOnly last) =>
        first<=last && Known(first) && Known(last) &&
        Enumerable.Range(0,last.DayNumber-first.DayNumber+1).All(i=>Known(first.AddDays(i)));

    public static bool IsIndex(string symbol) => symbol is "NIFTY" or "BANKNIFTY" or "PSE" or "DEFENCE";
    public static DateTimeOffset? ContinuousEnd(DateOnly day,string symbol,bool? casEligible=null)
    {
        var h=HoursFor(day);
        if(h==null) return null;
        // Index observation envelope. This does not certify publication of every index slot.
        if(IsIndex(symbol)) return At(day,h.Index);
        if(h.Auction==null) return At(day,h.Cash);
        // Audited BEL F&O cohort for CAS1. A point-in-time instrument flag takes precedence.
        if(symbol=="BEL" && h.Eligible!=h.Cash) casEligible ??= true;
        if(casEligible==null && h.Cash!=h.Eligible) return null;
        return At(day,casEligible==true?h.Eligible:h.Cash);
    }
    public static (DateTimeOffset Start,DateTimeOffset End)? Auction(DateOnly day,bool? casEligible) =>
        casEligible==true && HoursFor(day)?.Auction is [var start,var end] ? (At(day,start),At(day,end)) : null;
    public static DateTimeOffset? DerivativeEnd(DateOnly day,bool indexContract,DateOnly? expiry)
    {
        var h=HoursFor(day);
        if(h==null || expiry<day || indexContract && expiry==null) return null;
        return At(day,indexContract && expiry==day && Kind(day)=="cas2"?h.Index:h.Derivatives);
    }
    public static DateTimeOffset FuturesClose(DateOnly day) => DerivativeEnd(day,false,null) ?? Open(day);
    public static DateTimeOffset Close(DateOnly day,string symbol="BEL") => ContinuousEnd(day,symbol) ?? Open(day);
    public static IReadOnlyList<(DateTimeOffset Start, DateTimeOffset End)> Windows(DateOnly day,string symbol="BEL")
    {
        if (HoursFor(day)?.Windows is { } windows)
            return windows.Select(w => (At(day,w[0]),At(day,w[1]))).ToArray();
        return ContinuousEnd(day,symbol) is { } end ? [(Open(day),end)] : [];
    }
    public static int Minutes(DateOnly day,string symbol="BEL") => Windows(day,symbol).Sum(w => (int)(w.End-w.Start).TotalMinutes);
    public static bool Contains(DateTimeOffset start,string symbol,int minutes)
    {
        var day=Date(start);
        return minutes is 1 or 5 && Windows(day,symbol).Any(w => start>=w.Start && start.AddMinutes(minutes)<=w.End
            && (start-w.Start).Ticks%TimeSpan.FromMinutes(minutes).Ticks==0);
    }
    public static DateTimeOffset FeedClose(DateOnly day,bool derivatives) =>
        derivatives ? FuturesClose(day) : Close(day,"NIFTY");

    public bool ValidBar(MarketCandle c, DateTimeOffset now)
    {
        var day = Date(c.StartUtc);
        var open = Open(day);
        return c.Symbol == "NIFTY" && c.Interval == CandleInterval.FiveMinutes &&
            c.IsFinal && c.EndTimeUtc <= now && c.StartUtc.Offset == TimeSpan.Zero &&
            IsTradingDay(day) && Contains(c.StartUtc,"NIFTY",5) &&
            c.Low > 0 && c.Low <= c.Open && c.Open <= c.High && c.Low <= c.Close && c.Close <= c.High &&
            c.Volume is not < 0 && c.DataQuality is CandleDataQuality.Complete
                or CandleDataQuality.Observed or CandleDataQuality.HistoricalValidated;
    }
}
