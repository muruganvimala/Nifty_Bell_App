namespace NiftyPrediction.Domain;

public sealed record MovementInputs(RegimeFeatures Indicators,decimal PriorAtr,decimal Rsi,
    decimal Body,decimal UpperWick,decimal LowerWick,decimal? ClosePosition,int Streak,
    decimal Acceleration,decimal NormalizedAcceleration,decimal VolumeChange,decimal VolumeAcceleration,
    decimal? ClockVolume,decimal? PreviousHigh,decimal? PreviousLow,int SupportTests,int ResistanceTests,
    bool OpeningBreakdown,bool OpeningBreakout,bool CompressedBeforeExpansion,
    double? Z,double? RobustZ,double? EwZ,double PositiveCusum,double NegativeCusum,
    RegimeState Regime,RegimeTransition[] Transitions,int TrendMinutes,string[] Evidence,
    RegimeExtras? Advanced)
{
    // Internal handoff only. Do not change the Phase 8 payload or archive schema.
    [System.Text.Json.Serialization.JsonIgnore]
    public BreachLevels? Levels {get;init;}
    [System.Text.Json.Serialization.JsonIgnore]
    public CompletedBlock? Block {get;init;}
}

public sealed record MovementSignal(string Direction,string Stage,int Score,int PriceScore,int ContextScore,
    int RegimeScore,string[] Triggered,string[] Conflicts,string EventState,string? EventId,
    bool Changed,DateTimeOffset? WarningCreatedUtc,DateTimeOffset? DetectedUtc,DateTimeOffset? ConfirmedUtc);

public sealed record MovementRow(DateTimeOffset ObservationUtc,DateTimeOffset AvailableAtUtc,
    DateTimeOffset DecisionUtc,string Source,string DataQuality,string? MissingReason,
    Dictionary<string,bool> Availability,MovementInputs? Features,MovementSignal Fall,MovementSignal Rise)
{
    public const string Version="BEL-MOVE-1";
    public string FeatureVersion=>Version;
    public bool ResearchOnly=>true;
    public string Symbol=>"BEL";
}
