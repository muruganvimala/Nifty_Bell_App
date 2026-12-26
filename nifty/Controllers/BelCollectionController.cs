using Microsoft.AspNetCore.Mvc;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;

namespace NseMcpApi.Controllers;

[ApiController]
[Route("api/market/bel")]
public sealed class BelCollectionController : ControllerBase
{
    [HttpPost("backfill")]
    public async Task<IActionResult> Backfill([FromBody] BelDates dates, [FromServices] BelUniverse master,
        [FromServices] IHistoricalCandleSource source, [FromServices] IMarketCandleRepository repository,
        [FromServices] NseCalendar calendar, CancellationToken ct)
    {
        if (dates.FromDate > dates.ToDate || dates.ToDate >= NseCalendar.Date(DateTimeOffset.UtcNow)
            || dates.ToDate.DayNumber - dates.FromDate.DayNumber > 366 || dates.FromDate.Year < 2000)
            return BadRequest("Supply completed historical dates within one year.");
        var results = new List<object>();
        var instruments = await master.ResolveAsync(ct);
        foreach (var instrument in instruments)
        foreach (var interval in new[] { CandleInterval.FiveMinutes, CandleInterval.OneMinute })
        {
            if (interval == CandleInterval.OneMinute && instrument.Symbol != "BEL") continue;
            var inserted = 0;
            var skipped = 0;
            var missing = 0;
            try
            {
                foreach (var (first,last) in HistoricalCandleBackfillService.CreateChunks(dates.FromDate, dates.ToDate, interval))
                {
                    var india = TimeSpan.FromMinutes(330);
                    var batch = await source.GetAsync(instrument, interval, NseCalendar.Open(first).ToOffset(india),
                        NseCalendar.Open(last).AddMinutes(375).ToOffset(india), ct);
                    var result = await repository.UpsertAsync(batch, ct);
                    inserted += result.Inserted;
                    skipped += result.SkippedDuplicates;
                    var starts = batch.Select(c => c.StartUtc).ToHashSet();
                    for (var day = first; day <= last; day = day.AddDays(1))
                    {
                        if (!calendar.IsTradingDay(day)) continue;
                        var open = NseCalendar.Open(day);
                        for (int m = 0; m < 375; m += (int)interval)
                            if (!starts.Contains(open.AddMinutes(m))) missing++;
                    }
                }
                results.Add(new { instrument.Symbol, interval, inserted, skipped, missing });
            }
            catch (SmartApiException ex)
            {
                results.Add(new { instrument.Symbol, interval, inserted, skipped, error = ex.Code });
                if (instrument.Symbol == "BEL") return StatusCode(502, results);
            }
        }
        return Ok(results);
    }
}

public record BelDates(DateOnly FromDate, DateOnly ToDate);
