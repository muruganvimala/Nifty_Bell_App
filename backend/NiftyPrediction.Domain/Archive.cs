namespace NiftyPrediction.Domain;

// UTC columns use signed 100 ns ticks since Unix epoch. Exchange prices are integer paise.
// Derived decimals use exact invariant text so no decimal scale is silently rounded.
public abstract class ArchiveRow
{
    public string Symbol { get; set; } = "";
    public string TradingDate { get; set; } = "";
    public string SessionId { get; set; } = "";
    public string ContinuitySegmentId { get; set; } = "";
    public string SnapshotId { get; set; } = "";
    public string CaptureMode { get; set; } = "";
    public string DataQuality { get; set; } = "";
    public string? MissingDataReason { get; set; }
    public string? FeatureVersion { get; set; }
    public int SchemaVersion { get; set; }
    public bool IsSynthetic { get; set; }
    public long TimestampUtc { get; set; }
    public long ExchangeTimestampUtc { get; set; }
    public long ReceivedTimestampUtc { get; set; }
    public long AvailableAtUtc { get; set; }
    public long? SequenceNumber { get; set; }
}

public sealed class DepthRow : ArchiveRow
{
    public string Exchange { get; set; } = "";
    public string InstrumentToken { get; set; } = "";
    public string Source { get; set; } = "";
    public long? LastTradedPrice { get; set; }
    public long? LastTradedQuantity { get; set; }
    public long? CumulativeVolume { get; set; }
    public long? TotalBuyQuantity { get; set; }
    public long? TotalSellQuantity { get; set; }
    public long? BidPrice1 { get; set; }
    public long? BidQuantity1 { get; set; }
    public int? BidOrderCount1 { get; set; }
    public long? BidPrice2 { get; set; }
    public long? BidQuantity2 { get; set; }
    public int? BidOrderCount2 { get; set; }
    public long? BidPrice3 { get; set; }
    public long? BidQuantity3 { get; set; }
    public int? BidOrderCount3 { get; set; }
    public long? BidPrice4 { get; set; }
    public long? BidQuantity4 { get; set; }
    public int? BidOrderCount4 { get; set; }
    public long? BidPrice5 { get; set; }
    public long? BidQuantity5 { get; set; }
    public int? BidOrderCount5 { get; set; }
    public long? AskPrice1 { get; set; }
    public long? AskQuantity1 { get; set; }
    public int? AskOrderCount1 { get; set; }
    public long? AskPrice2 { get; set; }
    public long? AskQuantity2 { get; set; }
    public int? AskOrderCount2 { get; set; }
    public long? AskPrice3 { get; set; }
    public long? AskQuantity3 { get; set; }
    public int? AskOrderCount3 { get; set; }
    public long? AskPrice4 { get; set; }
    public long? AskQuantity4 { get; set; }
    public int? AskOrderCount4 { get; set; }
    public long? AskPrice5 { get; set; }
    public long? AskQuantity5 { get; set; }
    public int? AskOrderCount5 { get; set; }
}

public sealed class BookRow : ArchiveRow
{
    public string? BestBid { get; set; }
    public string? BestAsk { get; set; }
    public string? MidPrice { get; set; }
    public string? Microprice { get; set; }
    public string? MicropriceDeviation { get; set; }
    public string? Spread { get; set; }
    public string? SpreadPercentage { get; set; }
    public string? Level1Imbalance { get; set; }
    public string? Level3Imbalance { get; set; }
    public string? Level5Imbalance { get; set; }
    public string? WeightedImbalance { get; set; }
    public string? TotalQuantityImbalance { get; set; }
    public string? VisibleBidQuantity { get; set; }
    public string? VisibleAskQuantity { get; set; }
    public string? BidConcentration { get; set; }
    public string? AskConcentration { get; set; }
    public long? LargestBidQuantity { get; set; }
    public long? LargestAskQuantity { get; set; }
    public string Classification { get; set; } = "";
}

public sealed class FlowRow : ArchiveRow
{
    public string PreviousSnapshotId { get; set; } = "";
    public string BidContribution { get; set; } = "";
    public string AskContribution { get; set; } = "";
    public string RawOFI { get; set; } = "";
    public string DivergenceClassification { get; set; } = "";
    public string FlowClassification { get; set; } = "";
    public string Source { get; set; } = "";
    public string? NormalizedOFI { get; set; }
    public string? SignedFlowRatio { get; set; }
    public string? CumulativeOFI { get; set; }
    public string? PositiveFlow { get; set; }
    public string? NegativeFlow { get; set; }
    public string? PriceImpact { get; set; }
    public string? AggressorDirection { get; set; }
    public string? SignedVolume { get; set; }
    public double? OFIZScore { get; set; }
    public double? OFISlope { get; set; }
    public double? OFIAcceleration { get; set; }
    public double? QuoteUpdateFrequency { get; set; }
    public double? WindowCoverage { get; set; }
    public int? MicropriceDirection { get; set; }
}

public sealed class LiquidityRow : ArchiveRow
{
    public string? BidLiquidityChange { get; set; }
    public string? AskLiquidityChange { get; set; }
    public string? BidDropPercent { get; set; }
    public string? AskDropPercent { get; set; }
    public string? SpreadExpansionRatio { get; set; }
    public double? BidReplenishmentRate { get; set; }
    public double? AskReplenishmentRate { get; set; }
    public double? WindowCoverage { get; set; }
    public string LiquidityVacuumClassification { get; set; } = "";
    public string AbsorptionClassification { get; set; } = "";
    public string SupportDefenceState { get; set; } = "";
    public string ResistanceDefenceState { get; set; } = "";
    public string DivergenceType { get; set; } = "";
    public int LiquiditySeverity { get; set; }
}

public sealed class EventRow : ArchiveRow
{
    public string EventId { get; set; } = "";
    public string EventType { get; set; } = "";
    public string EventState { get; set; } = "";
    public string TriggeredConditions { get; set; } = "";
    public string ConflictingConditions { get; set; } = "";
    public long DetectedAtUtc { get; set; }
    public long UpdatedAtUtc { get; set; }
    public long? ResolvedAtUtc { get; set; }
    public int InitialSeverity { get; set; }
    public int CurrentSeverity { get; set; }
    public int PeakSeverity { get; set; }
    public string? TerminationReason { get; set; }
}

public sealed class DiagnosticRow : ArchiveRow
{
    public string Reason { get; set; } = "";
    public long Count { get; set; }
}

public sealed record ArchiveInput(MarketDepthSnapshot? Book, OrderBookImbalanceResult? Obi,
    FlowView? Flow, LiquidityDetectionResult? Liquidity, double? Coverage, EventChange[] Events,
    DateTimeOffset Available, string? Reason=null,long Count=1,DerivativeRecord? Derivative=null,RegimeRecord? Regime=null);
public sealed record RegimeRecord(string Dataset,DateTimeOffset Exchange,DateTimeOffset Received,string Quality,
    string Source,string Segment,object Payload,string? Reason);
public sealed class RegimeRow:ArchiveRow
{
    public string Dataset {get;set;}="";
    public string Source {get;set;}="";
    public string Payload {get;set;}="";
}

public sealed record DerivativeRecord(string Dataset,DerivativeQuote? Quote,DateOnly? Expiry,object Value,
    string Quality,string? Reason,string Segment);
public sealed class DerivativeRow:ArchiveRow
{
    public string Dataset {get;set;}="";
    public string? TradingSymbol {get;set;}
    public string? InstrumentToken {get;set;}
    public string? Expiry {get;set;}
    public string? Strike {get;set;}
    public string? OptionType {get;set;}
    public long? OpenInterest {get;set;}
    public long? Volume {get;set;}
    public string? Price {get;set;}
    public string Payload {get;set;}="";
}
public sealed record EventChange(LiquidityEvent Event,int Initial,int Current,string[] Conditions,string[] Conflicts);
public sealed record ArchivePacket(ArchiveInput Input,string Id,string? Previous,string Segment);
public sealed record ArchivePart(string FileName,long FileSize,string CompressionType,long Rows,
    long FirstTimestampUtc,long LastTimestampUtc,long? MinimumSequence,long? MaximumSequence,
    string SHA256,long UncompressedBytes);
public sealed record MissingRange(long FromUtc,long ToUtc,string Reason,long Count);
public sealed class ArchiveManifest
{
    public int ArchiveVersion {get;set;}=1;
    public int SchemaVersion {get;set;}=1;
    public string FeatureVersion {get;set;}="BEL-MICRO-1";
    public string Symbol {get;set;}="BEL";
    public required string TradingDate {get;set;}
    public required string Dataset {get;set;}
    public required string SessionId {get;set;}
    public required string CaptureMode {get;set;}
    public required string CompressionType {get;set;}
    public string CompletionStatus {get;set;}="WRITING";
    public List<ArchivePart> Files {get;set;}=[];
    public List<MissingRange> MissingTimeRanges {get;set;}=[];
    public long TotalRows=>Files.Sum(f=>f.Rows);
    public long? FirstTimestampUtc=>Files.Min(f=>(long?)f.FirstTimestampUtc);
    public long? LastTimestampUtc=>Files.Max(f=>(long?)f.LastTimestampUtc);
    public long? MinimumSequence=>Files.Min(f=>f.MinimumSequence);
    public long? MaximumSequence=>Files.Max(f=>f.MaximumSequence);
    public long DuplicateCount {get;set;}
    public long DroppedCount {get;set;}
    public long InvalidCount {get;set;}
    public long GapCount {get;set;}
    public DateTimeOffset CreatedAtUtc {get;set;}=DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAtUtc {get;set;}=DateTimeOffset.UtcNow;
}

public sealed record ArchiveHealth(bool Enabled,string WriterStatus,long Accepted,long Queued,long Written,
    long Failed,long Dropped,long Pending,double QueueUtilization,double PeakUtilization,
    DateTimeOffset? LastSuccessfulWrite,DateTimeOffset? LastIntegrityVerification,int IntegrityProblems,
    IReadOnlyList<MissingRange> MissingRanges);
public sealed record ArchiveStorage(long AvailableBytes,long ArchiveBytes,long DailyBytes,long Files,
    double? BytesPerSnapshot,double? CompressionRatio,double? DaysRemaining,
    double? Sessions30,double? Sessions90,double? Sessions250)
{
    public string? ProjectionDate {get;init;}
    public double? ObservedSeconds {get;init;}
    public double? ProjectedSessionBytes {get;init;}
    public ArchiveDatasetUsage[] Datasets {get;init;}=[];
}
public sealed record ArchiveDatasetUsage(string Dataset,long Bytes,long Rows,double BytesPerSecond,double ProjectedSessionBytes);
public sealed record ArchiveSession(string SessionId,string Dataset,string Date,string CaptureMode,
    string CompletionStatus,long Rows,int Files,long Dropped,long Duplicates,long Gaps,long Invalid,
    IReadOnlyList<MissingRange> MissingRanges);
