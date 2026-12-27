namespace NiftyPrediction.Domain;

public sealed record BaseEvidence(decimal Low,decimal High,decimal PriorAtr,int Tests,bool HigherLow,
    bool Compressed,bool LowerWick,bool SellingEases,bool Divergence,bool Forming);

public sealed record RecoveryContext(bool? BidReplenishment,bool? PositiveOfi,bool? BuyingAbsorption,
    bool? ShortCovering,bool? MarketConfirmation,bool? SectorConfirmation);

public sealed record RecoveryRow(DateTimeOffset ObservationUtc,DateTimeOffset AvailableAtUtc,
    DateTimeOffset DecisionUtc,string Source,string DataQuality,string? MissingReason,string Mode,
    string? EventId,string State,string PreviousState,bool Changed,string BaseState,bool BaseChanged,
    DateTimeOffset? DeclineUtc,DateTimeOffset? BaseDetectedUtc,DateTimeOffset? BaseConfirmedUtc,
    DateTimeOffset? WarningUtc,DateTimeOffset? ConfirmedUtc,DateTimeOffset? FailedUtc,
    decimal? Price,decimal? Peak,decimal? Support,decimal? Floor,decimal? Decline,decimal? DeclineAtr,
    decimal? Recovery,BaseEvidence? Evidence,RecoveryContext? Context,string[] Conditions,
    Dictionary<string,bool> Candidates,Dictionary<string,bool> Availability)
{
    public const string Version="BEL-RECOVERY-1";
    public string FeatureVersion=>Version;
    public bool ResearchOnly=>true;
    public string Symbol=>"BEL";
}
