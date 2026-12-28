namespace NiftyPrediction.Domain;

public sealed record BreachLevels(decimal OpeningHigh,decimal OpeningLow,decimal Resistance,decimal Support,
    decimal PreviousClose,decimal Volume);

public sealed record TrapEvidence(decimal Volume,decimal RelativeVolume,decimal? WickToBody,decimal? ClosePosition,
    decimal? Obi5,decimal? NormalizedOfi,int? Disappeared,bool? Absorption,bool? Replenishment,
    string? FuturesPositioning,string[] Conditions,Dictionary<string,int> Scores);

public sealed record TrapObservation(string EventId,string Direction,string Mode,string LevelType,decimal Level,
    decimal BreachDistance,decimal TargetDistance,decimal PriorAtr,decimal EntryClose,
    DateTimeOffset BreachUtc,DateTimeOffset DetectedUtc,DateTimeOffset? WarningUtc,DateTimeOffset? RetestUtc,
    DateTimeOffset? ConfirmationUtc,DateTimeOffset? InvalidationUtc,string State,string? Reason,bool Changed,
    TrapEvidence BreachEvidence,TrapEvidence Current);

public sealed record TrapRow(DateTimeOffset ObservationUtc,DateTimeOffset AvailableAtUtc,DateTimeOffset DecisionUtc,
    string Source,string DataQuality,string? MissingReason,decimal? Close,string Status,TrapObservation[] Events)
{
    public const string Version="BEL-TRAP-1";
    public string FeatureVersion=>Version;
    public bool ResearchOnly=>true;
    public string Symbol=>"BEL";
}
