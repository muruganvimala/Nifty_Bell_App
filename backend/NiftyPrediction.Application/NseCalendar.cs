using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public sealed class NseCalendar
{
    private static readonly TimeZoneInfo India = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
    private readonly HashSet<DateOnly> _holidays;
    public NseCalendar(IEnumerable<DateOnly>? holidays = null) => _holidays = holidays?.ToHashSet() ?? [];
    public static DateOnly Date(DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, India).DateTime);
    public static DateTimeOffset Open(DateOnly day) =>
        TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(new TimeOnly(9, 15)), India);
    public bool IsTradingDay(DateOnly day) =>
        day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !_holidays.Contains(day);

    public bool ValidBar(MarketCandle c, DateTimeOffset now)
    {
        var day = Date(c.StartUtc);
        var open = Open(day);
        return c.Symbol == "NIFTY" && c.Interval == CandleInterval.FiveMinutes &&
            c.IsFinal && c.EndTimeUtc <= now && c.StartUtc.Offset == TimeSpan.Zero &&
            IsTradingDay(day) && c.StartUtc >= open && c.StartUtc < open.AddMinutes(375) &&
            (c.StartUtc - open).Ticks % TimeSpan.FromMinutes(5).Ticks == 0 &&
            c.Low > 0 && c.Low <= c.Open && c.Open <= c.High && c.Low <= c.Close && c.Close <= c.High &&
            c.Volume is not < 0 && c.DataQuality is CandleDataQuality.Complete
                or CandleDataQuality.Observed or CandleDataQuality.HistoricalValidated;
    }
}
