namespace NiftyPrediction.Domain;

public sealed record CompletedBlock(DateTimeOffset End,decimal Open,decimal High,decimal Low,decimal Close,decimal Volume);
public sealed record FeatureField(string Name,string Type,string Unit,string Source,string Profile,string Version);
public sealed record FeatureClock(DateTimeOffset? ObservationUtc,DateTimeOffset? AvailableAtUtc,
    double? AgeSeconds,string Quality,string? MissingReason);
public sealed record BelFeatureRow(DateTimeOffset ObservationUtc,DateTimeOffset AvailableAtUtc,
    DateTimeOffset DecisionUtc,DateTimeOffset CalculationUtc,string Source,string Quality,string? Reason,
    object?[] Values,Dictionary<string,FeatureClock> Clocks,Dictionary<string,string> Missing,
    string? RecoveryId,decimal? RecoveryFloor,bool RecoveryFailed,TrapObservation[] Breaches)
{
    public const string Version="BEL-FEATURES-1";
    public string FeatureVersion=>Version;
    public string Symbol=>"BEL";
    public bool ResearchOnly=>true;
}
