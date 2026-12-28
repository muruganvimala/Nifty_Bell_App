using System.Net;
using System.Net.Http.Json;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

public sealed class BelMinuteModel(HttpClient client, IMarketCandleRepository repository,
    BelEarlyWarningService warnings, NseCalendar calendar, TimeProvider clock) : IBelMinuteModel
{
    public async Task<BelMinuteResult> PredictAsync(BelMinuteRequest request, CancellationToken ct)
    {
        var cutoff=request.AsOfUtc;
        var day=NseCalendar.Date(cutoff);
        var open=NseCalendar.Open(day);
        if (request.Symbol!="BEL" || request.Target is not ("A" or "B") ||
            cutoff.Offset!=TimeSpan.Zero || cutoff>clock.GetUtcNow() || !calendar.IsTradingDay(day) ||
            cutoff<open.AddMinutes(110) || cutoff>NseCalendar.Close(day))
            throw new ArgumentException("Supply BEL, target A or B and a past UTC cutoff between warm-up and continuous close.");
        var last=open.AddMinutes((int)(cutoff-open).TotalMinutes-1);
        var warning=(await warnings.SessionAsync(cutoff,ct)).LastOrDefault();
        if (warning==null || warning.TimestampUtc!=last || warning.FiveMinuteSellingPressure==null ||
            warning.DataQuality!="Valid")
            throw new ArgumentException("Missing completed BEL minute, measured volume, pressure or index context.");
        var inputs=(await repository.GetAsync("BEL",CandleInterval.OneMinute,open,last,ct)).ToList();
        foreach (var symbol in new[]{"NIFTY","BANKNIFTY","PSE"})
            inputs.AddRange(await repository.GetAsync(symbol,CandleInterval.FiveMinutes,
                warning.ContextStartUtc,warning.ContextStartUtc,ct));
        using var response=await client.PostAsJsonAsync("early",new {
            request.Symbol,request.AsOfUtc,request.Target,candles=inputs,warnings=new[]{warning}
        },ct);
        if (response.StatusCode==HttpStatusCode.UnprocessableEntity)
            throw new ArgumentException("Use complete inputs and a session after the model training cutoff.");
        response.EnsureSuccessStatusCode();
        var r=await response.Content.ReadFromJsonAsync<BelMinuteResult>(ct);
        if (r==null || !r.Experimental || r.ModelVersion!="BEL-EARLY-1M-V1" ||
            r.Target!=request.Target || r.Symbol!="BEL" || r.LatestCandleTimestampUtc!=last ||
            r.TrainedThrough>=day || r.DataQuality!="Valid" || r.RuleScore!=warning.FallScore ||
            r.ModelHash is not {Length:64} || !r.ModelHash.All(char.IsAsciiHexDigit) ||
            !(r.SuddenFallProbability>=0 && r.SuddenFallProbability<=1) ||
            (r.Target=="A"?r.HorizonMinutes!=3:r.HorizonMinutes is <3 or >5) ||
            (r.SelectedThreshold.HasValue && r.SelectedThreshold is not (.5 or .6 or .7 or .8 or .9)) ||
            r.Prediction!=(r.SelectedThreshold.HasValue && r.SuddenFallProbability>=r.SelectedThreshold &&
                r.RuleScore>=5?"SUDDEN_FALL_RISK":"NO_TRADE"))
            throw new InvalidDataException("Invalid experimental minute response.");
        return r;
    }
}
