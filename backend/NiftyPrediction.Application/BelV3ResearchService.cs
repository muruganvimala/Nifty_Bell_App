using System.Net.Http.Json;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public sealed record V3Plan(string ModelHash,string FeatureOrderHash,string CalibratorHash,string ThresholdHash,string Method,int Horizon,double Threshold);
public sealed record V3Score(string Target,string Status,string Decision,bool Qualified,string ModelHash,string FeatureOrderHash,
    string Release,string CalibratorHash,string ThresholdHash,string Method,int Horizon,double Threshold,
    bool Gate,bool DiagnosticCall,string AbstentionReason,double? Probability=null,double? Raw=null,
    DateTimeOffset? Timestamp=null,DateTimeOffset? AvailableAtUtc=null);

public sealed class BelV3ResearchService(HttpClient http,TimeProvider clock)
{
    public async Task<System.Text.Json.JsonElement?> Review(CancellationToken ct)
    {
        try
        {
            var result=await http.GetFromJsonAsync<System.Text.Json.JsonElement>("v3/review",ct);
            if(result.GetProperty("release").GetString()!=Release || result.GetProperty("decision").GetString()!="NO_TRADE") return null;
            return result;
        }
        catch(HttpRequestException){return null;}
        catch(System.Text.Json.JsonException){return null;}
        catch(OperationCanceledException) when(!ct.IsCancellationRequested){return null;}
    }
    public const string Release="cfb4d4a60e9d4ffb346a3c62f4c1fc906003fc10eff40538b1d367e18b43d59a";
    public const string ModelVersion="SEL-R02-01";
    public static readonly DateOnly Freeze=new(2026,12,29);
    public static readonly IReadOnlyDictionary<string,V3Plan> Plans=new Dictionary<string,V3Plan>
    {
        ["FALL_excursion_pct_5"]=new("e2edf9eada93f981c8d761c542620d005f6a6ec8875d04a3a0e30210149313bd","9416d80ffef37d80a770a21d7b59095e2319e3d40995bf1199a06ac013ee5fc7","e19f8b03a19ef95c1062a1ddbcf3c617604367a1f972b5d85832efd7b0ba539d","d55e8c0c96520537667fcb96ae18e79cf8fad3bbfa970bc9f57d0fb4bdd4503a","sigmoid",5,0.1),
        ["VOLATILITY_EXPANSION_range_atr_5"]=new("70473c333517e468bbf55873a408c8e1649b2b7ae115b49b0638647f44761bcb","e52ce9d3cfd916aa651441f0a1567e173cc21cc602163654c6a1029d9808f5d9","ebefc3c0d6f7f1806a592ef956aabda67efb64900716de76e611ec37b5f33c7e","654e2e3113c5851bff08db149c8ac5361f4c72243b5176f2df5514f5a0fd4ff4","raw",5,0.4),
        ["base_3"]=new("6ab9028f18199c4e3603f6dfe852e2af074319a180b342b09413c7d94e261ff3","bb2bb6805f32aaa10acf84e6aabb3e6331bf8a254cad31189e8bf8cb3244395f","09a2d1bc089a01d02bd48968abe7c5083e5b1152e677002240bc3018a01fdf76","9786e28bdc6fd68db2fbdcb6c875708b2c70084ddd9e58a936b3b8b14d141b0c","sigmoid",3,0.7),
        ["bull_Percent_3"]=new("4cc01d6a3d4627fcb1c568d33ef0aa832d785a69a99c5c4f1b518328e7b037f1","bbb59b84daa2351662523c889e5da7890c5ac37ec4ed263af496aa43e6b425e4","ebefc3c0d6f7f1806a592ef956aabda67efb64900716de76e611ec37b5f33c7e","4a22b8ee2a683159f40acd593d7f05b89706a38b416d8c0c7f7438c89df5e312","raw",3,0.3),
        ["failure_5"]=new("d3955898a5d572f68af4ae830a3fbd4e1e46139e75477833544ff715863e21d8","0d3fafee9ea7f886b17b4462a7ded9db6732252bbf57edb5969ea6589990a666","aec8fe050540cd60f027fa2fd1020ad237b7ba55cf9849c30183a2a0f5fcb744","a1be0fc6188bc6751841ddf9fb9de4af9149d74554482f38449e5261173752b5","sigmoid",5,0.2)
    };
    public static V3Score Missing(string key,string reason)
    {
        var p=Plans[key];
        return new(key,"UNAVAILABLE","NO_TRADE",false,p.ModelHash,p.FeatureOrderHash,Release,p.CalibratorHash,p.ThresholdHash,
            p.Method,p.Horizon,p.Threshold,false,false,reason);
    }

    // Causal trap purging uses both directions of the same definition, before knowing future outcomes.
    public static Dictionary<string,bool> Cohorts(IReadOnlyList<BelFeatureRow> rows)
    {
        var last=rows[^1];
        bool recovery=last.RecoveryId!=null && last.RecoveryFloor!=null && !last.RecoveryFailed;
        DateTimeOffset? previous=null;
        bool bull=false;
        foreach(var e in rows.SelectMany(r=>r.Breaches).Where(e=>e.Mode=="Percent" && e.BreachUtc<=last.ObservationUtc)
            .OrderBy(e=>e.BreachUtc).ThenBy(e=>e.EventId,StringComparer.Ordinal))
        {
            if(previous!=null && e.BreachUtc<=previous.Value.AddMinutes(3)) continue;
            previous=e.BreachUtc;
            if(previous==last.ObservationUtc) bull=e.Direction=="UP";
        }
        return Plans.Keys.ToDictionary(k=>k,k=>k switch{"base_3" or "failure_5"=>recovery,"bull_Percent_3"=>bull,_=>true});
    }

    public static V3Score Validate(string target,V3Score? r,BelFeatureRow row,bool eligible)
    {
        var p=Plans[target];
        if(r==null || r.Target!=target || r.Release!=Release || r.ModelHash!=p.ModelHash || r.FeatureOrderHash!=p.FeatureOrderHash ||
            r.CalibratorHash!=p.CalibratorHash || r.ThresholdHash!=p.ThresholdHash || r.Qualified || r.Decision!="NO_TRADE" ||
            r.Method!=p.Method || r.Horizon!=p.Horizon || r.Threshold!=p.Threshold)
            return Missing(target,"UNVERIFIED_RESPONSE");
        if(r.Status=="UNAVAILABLE" && r.Probability==null && r.Raw==null && !r.DiagnosticCall && !r.Gate)
            return Missing(target,r.AbstentionReason);
        if(!eligible || r.Status!="RESEARCH_ONLY" || r.Timestamp!=row.ObservationUtc || r.AvailableAtUtc!=row.AvailableAtUtc ||
            r.Probability is not {} probability || r.Raw is not {} raw || !double.IsFinite(probability) || !double.IsFinite(raw) ||
            probability<0 || probability>1 || raw<0 || raw>1 || r.DiagnosticCall!=(r.Gate && probability>=p.Threshold))
            return Missing(target,"UNVERIFIED_RESPONSE");
        return r;
    }

    public Task<V3Score[]> Score(BelFeatureRow row,Dictionary<string,bool> cohorts,CancellationToken ct)=>
        ScoreCore(row,cohorts,clock.GetUtcNow(),false,ct);

    public Task<V3Score[]> ScoreReplay(BelFeatureRow row,Dictionary<string,bool> cohorts,DateTimeOffset asOfUtc,CancellationToken ct)=>
        ScoreCore(row,cohorts,asOfUtc,true,ct);

    private async Task<V3Score[]> ScoreCore(BelFeatureRow row,Dictionary<string,bool> cohorts,DateTimeOffset asOfUtc,bool replay,CancellationToken ct)
    {
        V3Score[] Fail(string reason)=>Plans.Keys.Select(k=>Missing(k,reason)).ToArray();
        var now=clock.GetUtcNow();
        if(row.Quality!="VALID" || row.Values.Length!=BelFeatureSchema.Fields.Length || row.DecisionUtc>asOfUtc ||
            asOfUtc>now || row.AvailableAtUtc>row.DecisionUtc || row.ObservationUtc>row.AvailableAtUtc ||
            (replay ? row.Source!="SQL_CLOSE_PROXY" || row.DecisionUtc!=row.ObservationUtc || asOfUtc!=row.ObservationUtc ||
                !NseCalendar.Contains(row.ObservationUtc.AddMinutes(-1),"BEL",1) :
                row.Source!="LIVE_OBSERVATION" || NseCalendar.Date(row.ObservationUtc)<=Freeze ||
                now-row.ObservationUtc>=TimeSpan.FromMinutes(1)))
            return Fail(row.Quality!="VALID" && replay?row.Reason??"INVALID_FEATURES":"INVALID_OR_STALE_FEATURES");
        try
        {
            using var response=await http.PostAsJsonAsync("v3/predict-batch",new {
                Names=BelFeatureSchema.Fields.Select(x=>x.Name).ToArray(),Row=row,Cohorts=cohorts,AsOfUtc=asOfUtc,Replay=replay},ct);
            if(!response.IsSuccessStatusCode) return Fail("SIDECAR_UNAVAILABLE");
            var values=await response.Content.ReadFromJsonAsync<V3Score[]>(cancellationToken:ct);
            if(values==null || values.Length!=Plans.Count || values.Select(v=>v.Target).Distinct().Count()!=Plans.Count)
                return Fail("UNVERIFIED_RESPONSE");
            if(!replay && clock.GetUtcNow()-row.ObservationUtc>=TimeSpan.FromMinutes(1)) return Fail("STALE_RESPONSE");
            return Plans.Keys.Select(k=>Validate(k,values.FirstOrDefault(v=>v.Target==k),row,cohorts.GetValueOrDefault(k))).ToArray();
        }
        catch(Exception ex) when(!ct.IsCancellationRequested && ex is HttpRequestException or System.Text.Json.JsonException or TaskCanceledException)
        {return Fail("SIDECAR_UNAVAILABLE");}
    }
}
