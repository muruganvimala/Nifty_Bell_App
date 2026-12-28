using System.Net.Http.Json;
using System.Text.Json;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public sealed record SignalQuery(string Target="VOLATILITY_EXPANSION_range_atr_5",int Label=1,
    DateTimeOffset? AsOfUtc=null,string Symbol="BEL");

public sealed record ResearchScore(string Target,int Label,DateTimeOffset Timestamp,string ModelHash,string ModelVersion,
    string Release,string Method,double Probability,double Raw,bool Gate,double Threshold,int Horizon,
    double Coverage,double? Precision,bool Qualified,string Decision);

public sealed record BelDecision(string Target,int Label,DateTimeOffset? TimestampUtc,string Decision,string? AbstentionReason,
    double? CalibratedProbability=null,double? RawProbability=null,int? HorizonMinutes=null,string? ModelVersion=null,
    string? ModelHash=null,double? Coverage=null,double? EmpiricalPrecision=null,double? Threshold=null,
    string[]? SupportingEvidence=null,string[]? ConflictingEvidence=null)
{
    public string Symbol=>"BEL";
    public bool ResearchOnly=>true;
    public bool TradeCandidate=>false;
    public string Version=>"BEL-CAL-1";
}

public sealed class BelSignalDecisionService(HttpClient http,TimeProvider time,MarketRegimeOptions regime)
{
    public const string Release="4abae9b5fb33cbe5de31e5288691bfd9f3c425c522deda11009dc266e192de2e";
    public static bool Known(SignalQuery query)=>query.Symbol=="BEL" &&
        BelDecisionPlans.Allowed.ContainsKey($"{query.Target}:{query.Label}");
    public static BelDecision Missing(SignalQuery q,DateTimeOffset? t,string reason)=>
        new(q.Target,q.Label,t,"UNAVAILABLE",reason,SupportingEvidence:[],ConflictingEvidence:[reason]);

    public static string Classify(double probability,double cut,bool gate,bool qualified)
    {
        if(!qualified || !gate || probability<cut) return "NO_TRADE";
        return probability>=.90?"HIGH_CONFIDENCE_RESEARCH":probability>=.80?"EARLY_WARNING":"WATCH";
    }

    public static BelDecision Decide(SignalQuery q,DateTimeOffset stamp,ResearchScore s)
    {
        if(!BelDecisionPlans.Allowed.TryGetValue($"{q.Target}:{q.Label}",out var plan) ||
           s.Release!=Release || s.ModelVersion!="WF01R/CAL01" || s.Target!=q.Target || s.Label!=q.Label ||
           s.Timestamp!=stamp || s.Horizon!=plan.Horizon || s.Threshold!=plan.Cut || s.ModelHash!=plan.Hash ||
           s.Qualified || s.Decision!="NO_TRADE" || s.Method is not ("raw" or "sigmoid" or "isotonic" or "temperature") ||
           new[]{s.Probability,s.Raw,s.Coverage,s.Precision??0}.Any(p=>!double.IsFinite(p)||p<0||p>1))
            return Missing(q,stamp,"UNVERIFIED_RESPONSE");
        List<string> supporting=["VALID_FEATURES",s.Method],conflicting=["NO_PROSPECTIVE_QUALIFICATION"];
        (s.Gate?supporting:conflicting).Add(s.Gate?"GATE_PASS":"GATE_FAILED");
        (s.Probability>=s.Threshold?supporting:conflicting).Add(s.Probability>=s.Threshold?"AT_OR_ABOVE_CUT":"BELOW_CUT");
        return new(q.Target,q.Label,stamp,Classify(s.Probability,s.Threshold,s.Gate,false),
            !s.Gate?"SELECTIVE_ABSTENTION":s.Probability<s.Threshold?"BELOW_THRESHOLD":"NOT_QUALIFIED",
            s.Probability,s.Raw,s.Horizon,s.ModelVersion,s.ModelHash,s.Coverage,s.Precision,s.Threshold,
            supporting.ToArray(),conflicting.ToArray());
    }

    public static bool Cohort(SignalQuery q,BelFeatureRow[] rows)
    {
        var last=rows[^1];
        string family=q.Target.Split('_')[0];
        if(family is "base" or "recovery" or "failure")
            return last.RecoveryId!=null && last.RecoveryFloor!=null && !last.RecoveryFailed;
        if(family is not ("bull" or "bear")) return true;
        var mode=q.Target.Split('_')[1];
        var horizon=BelDecisionPlans.Allowed[$"{q.Target}:{q.Label}"].Horizon;
        DateTimeOffset? previous=null;
        foreach(var e in rows.SelectMany(r=>r.Breaches).Where(e=>e.Mode==mode && e.BreachUtc<=last.ObservationUtc)
            .OrderBy(e=>e.BreachUtc).ThenBy(e=>e.EventId,StringComparer.Ordinal))
        {
            if(previous!=null && e.BreachUtc<=previous.Value.AddMinutes(horizon)) continue;
            previous=e.BreachUtc;
            if(previous==last.ObservationUtc) return e.Direction==(family=="bull"?"UP":"DOWN");
        }
        return false;
    }

    public async Task<BelDecision> Score(SignalQuery q,BelFeatureRow[] rows,CancellationToken ct)
    {
        if(!Known(q) || rows.Length==0) return Missing(q,q.AsOfUtc,"NO_ELIGIBLE_INPUT");
        var r=rows[^1];
        var t=r.ObservationUtc;
        var now=time.GetUtcNow();
        var day=NseCalendar.Date(t);
        var open=NseCalendar.Open(day);
        bool Stale()=>q.AsOfUtc is null && time.GetUtcNow()-t>TimeSpan.FromSeconds(regime.FreshSeconds);
        if(t.Offset!=TimeSpan.Zero || t<=open || t>NseCalendar.Close(day) || t.Ticks%TimeSpan.TicksPerMinute!=0 ||
           t<new DateTimeOffset(2026,11,25,0,0,0,TimeSpan.Zero) || r.DecisionUtc>now || r.AvailableAtUtc<t ||
           r.AvailableAtUtc>r.DecisionUtc || r.CalculationUtc>r.DecisionUtc || Stale() ||
           (q.AsOfUtc is {} at ? at.Offset!=TimeSpan.Zero || at>now || r.DecisionUtc!=t || at<t ||
                at-t>=TimeSpan.FromMinutes(1) || r.Source!="SQL_CLOSE_PROXY" : r.Source!="LIVE_OBSERVATION"))
            return Missing(q,t,"STALE_OR_INELIGIBLE_CLOCK");
        if(r.Quality!="VALID" || r.Values.Length!=BelFeatureSchema.Fields.Length ||
           !r.Clocks.TryGetValue("Minute",out var minute) || minute.ObservationUtc!=t ||
           !r.Clocks.TryGetValue("Completed5",out var block) || block.ObservationUtc!=open.AddMinutes((int)(t-open).TotalMinutes/5*5) ||
           r.Clocks.Values.Any(c=>c.ObservationUtc>r.DecisionUtc || c.AvailableAtUtc>r.DecisionUtc) ||
           !Cohort(q,rows)) return Missing(q,t,"INVALID_FEATURES_OR_COHORT");
        try
        {
            using var response=await http.PostAsJsonAsync("predict",new {Version=r.FeatureVersion,q.Target,q.Label,
                Timestamp=t,Names=BelFeatureSchema.Profiles["F"],r.Values,Cohort=true},ct);
            if(!response.IsSuccessStatusCode) return Missing(q,t,"MODEL_OR_INPUT_UNAVAILABLE");
            var score=await response.Content.ReadFromJsonAsync<ResearchScore>(ct);
            return score==null || Stale()?Missing(q,t,"STALE_OR_EMPTY_RESPONSE"):Decide(q,t,score);
        }
        catch(Exception ex) when(!ct.IsCancellationRequested && ex is HttpRequestException or JsonException or TaskCanceledException)
        {return Missing(q,t,"SIDECAR_UNAVAILABLE");}
    }
    public async Task<JsonElement?> Report(string path,CancellationToken ct)
    {
        try {return await http.GetFromJsonAsync<JsonElement>(path,ct);}
        catch(Exception ex) when(!ct.IsCancellationRequested && ex is HttpRequestException or JsonException or TaskCanceledException)
        {return null;}
    }
}
