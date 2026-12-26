namespace NiftyPrediction.Domain;

public sealed record PaperInputs(decimal Price, string FallLevel, string CombinedSignal,
    int WarningScore, int RiseScore, int? BuyingPressureScore, int? SellingPressureScore,
    decimal Vwap, decimal Ema9, decimal Ema20, decimal Rsi, decimal Atr, decimal RelativeVolume,
    string Nifty, string BankNifty, string NiftyPse, string DataQuality,
    double? TargetAProbability, double? TargetBProbability, string? ModelHashA, string? ModelHashB,
    string? DecisionA, string? DecisionB, double? FiveMinuteFallProbability);

public sealed record PaperMark(int Minutes, DateTimeOffset TimestampUtc, DateTimeOffset EvaluatedUtc,
    decimal Price, decimal Return, decimal Adverse, decimal Favorable);

public sealed class BelPaperSignal
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Symbol { get; init; } = "BEL";
    public string ModelVersion { get; init; } = "BEL-EARLY-1M-V1";
    public required string SignalType { get; init; }
    public DateTimeOffset TimestampUtc { get; init; }
    public DateTimeOffset TimestampIst => TimestampUtc.ToOffset(TimeSpan.FromMinutes(330));
    public DateTimeOffset RecordedUtc { get; init; }
    public required PaperInputs Inputs { get; init; }
    public DateTimeOffset? EntryUtc { get; init; }
    public decimal? EntryPrice { get; init; }
    public string? Direction => EntryUtc.HasValue ? "SHORT" : null;
    public double? Probability => Inputs.TargetBProbability;
    public string Status { get; set; } = "NO_TRADE";
    public string? Reason { get; set; }
    public DateTimeOffset? FinishedUtc { get; set; }
    public PaperMark? After3 { get; set; }
    public PaperMark? After5 { get; set; }
    public PaperMark? After10 { get; set; }
    public decimal MaxAdverse { get; set; }
    public decimal MaxFavorable { get; set; }
    public int Revision { get; set; }
}
