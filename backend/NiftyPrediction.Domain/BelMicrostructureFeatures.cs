namespace NiftyPrediction.Domain;

public sealed record TimedMicroValue(double? Value,DateTimeOffset ObservationUtc,DateTimeOffset AvailableAtUtc,
    string Quality,string Source);

public sealed record BelMicrostructureSnapshot(string Symbol,string Version,string Provenance,string SegmentId,
    DateTimeOffset ObservationUtc,DateTimeOffset ReceivedUtc,DateTimeOffset SourceAvailableAtUtc,
    DateTimeOffset ReplayAsOfUtc,DateTimeOffset ComputedAtUtc,DateTimeOffset AvailableAtUtc,
    string Quality,string? ResetReason,Dictionary<string,double?> Values,Dictionary<string,string> States,
    Dictionary<string,string> Missing,Dictionary<int,double> WindowCoverage)
{
    public const string FeatureVersion="BEL-MICRO-FEATURES-1";
    public bool ResearchOnly=>true;
    public string Decision=>"NO_TRADE";
    public bool Prospective=>Provenance=="PROSPECTIVE_OBSERVATION";
}
