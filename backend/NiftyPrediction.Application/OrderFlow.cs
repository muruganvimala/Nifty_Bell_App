using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public sealed class OrderFlowOptions
{
    public const string Section = "BelV2:OrderFlow";
    public bool Enabled { get; set; }
    public bool EnableSignalR { get; set; }
    public int MinimumObservations { get; set; } = 10;
    public double MinimumCoverage { get; set; } = .8;
    public int MaximumSnapshotGapMilliseconds { get; set; } = 3000;
    public int PublishIntervalMilliseconds { get; set; } = 1000;
    public int MaxObservationsPerWindow { get; set; } = 310000;
    public int[] RollingWindowsSeconds { get; set; } = [5,15,30,60,180,300];
    public decimal[] Weights { get; set; } = [1,.8m,.6m,.4m,.2m];
    public decimal FlowThreshold { get; set; } = .25m;
    public decimal StrongThreshold { get; set; } = .60m;
    public double SustainedSeconds { get; set; } = 3;

    public void Validate()
    {
        if (MinimumObservations < 2 || MinimumObservations > MaxObservationsPerWindow ||
            MaxObservationsPerWindow > 500000 || !double.IsFinite(MinimumCoverage) ||
            MinimumCoverage is <=0 or >1 || MaximumSnapshotGapMilliseconds is <1 or >60000 ||
            PublishIntervalMilliseconds is <100 or >60000 || !double.IsFinite(SustainedSeconds) ||
            SustainedSeconds <= 0 || FlowThreshold <= 0 || FlowThreshold >= StrongThreshold ||
            StrongThreshold > 1 || Weights is not { Length: 5 } || Weights.Any(w=>w is <=0 or >1) ||
            RollingWindowsSeconds is not { Length: >0 and <=12 } ||
            RollingWindowsSeconds.Any(s=>s is <1 or >3600) ||
            !RollingWindowsSeconds.SequenceEqual(RollingWindowsSeconds.Distinct().Order()))
            throw new InvalidOperationException("Invalid BelV2 order flow settings.");
    }
}

public interface IOrderFlowImbalanceCalculator
{
    OrderFlowImbalanceResult Calculate(MarketDepthSnapshot previous, MarketDepthSnapshot current);
}

public interface IBelOrderFlowService
{
    OrderFlowSnapshot? Current => null;
    void Reset(string reason);
    void Accept(MarketDepthSnapshot book);
    FlowView Read(BelDepthStatus depth);
}

public interface IOrderFlowReader { FlowView ReadFlow(); }

public interface IOrderFlowStatisticsService
{
    void Reset();
    OrderFlowRollingStatistics[] Add(DateTimeOffset at, OrderFlowImbalanceResult flow,
        decimal previousDepth, double? acceleration);
}

public sealed class OrderFlowImbalanceCalculator(OrderFlowOptions options) : IOrderFlowImbalanceCalculator
{
    private static decimal Contribution(MarketDepthLevel old, MarketDepthLevel now, int sign) =>
        (sign * now.Price.CompareTo(old.Price)) switch
        {
            >0 => now.Quantity,
            <0 => -(decimal)old.Quantity,
            _ => (decimal)now.Quantity - old.Quantity
        };

    public OrderFlowImbalanceResult Calculate(MarketDepthSnapshot previous, MarketDepthSnapshot current)
    {
        var b = previous.BidLevels;
        var a = previous.AskLevels;
        var bids = current.BidLevels;
        var asks = current.AskLevels;
        return new(Contribution(b[0], bids[0], 1), Contribution(a[0], asks[0], -1),
            Match(3), Match(5));

        VisibleFlow Match(int n)
        {
            int added=0, removed=0, changed=0, entries=0, exits=0;
            decimal net=0, weighted=0;
            Side(b, bids, 1);
            Side(a, asks, -1);
            return new(n, net, weighted, added, removed, changed, entries, exits);

            // Merge sorted prices. Do not score movements beyond the opposite snapshot's cutoff.
            void Side(IReadOnlyList<MarketDepthLevel> old, IReadOnlyList<MarketDepthLevel> now, int sign)
            {
                int i=0, j=0;
                while (i<n || j<n)
                {
                    int cmp = i==n ? -1 : j==n ? 1 : sign * old[i].Price.CompareTo(now[j].Price);
                    decimal delta;
                    int rank;
                    if (cmp==0)
                    {
                        rank=j;
                        delta=(decimal)now[j++].Quantity-old[i++].Quantity;
                        if (delta!=0) changed++;
                    }
                    else if (cmp>0)
                    {
                        if (j==n) { exits++; i++; continue; }
                        removed++;
                        rank=i;
                        delta=-(decimal)old[i++].Quantity;
                    }
                    else
                    {
                        if (i==n) { entries++; j++; continue; }
                        added++;
                        rank=j;
                        delta=now[j++].Quantity;
                    }
                    net+=sign*delta;
                    weighted+=sign*delta*options.Weights[rank];
                }
            }
        }
    }
}
