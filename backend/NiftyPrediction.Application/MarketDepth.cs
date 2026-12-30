using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public sealed class MarketDepthOptions
{
    public const string Section = "BelV2:MarketDepth";
    public bool Enabled { get; set; }
    public int Levels { get; set; } = 5;
    public int StaleAfterMilliseconds { get; set; } = 3000;
    public int ChannelCapacity { get; set; } = 10000;
    public int MaxObservations { get; set; } = 310000;
    public bool EnableRawArchive { get; set; }
    public bool EnableSignalR { get; set; }
    public int PublishIntervalMilliseconds { get; set; } = 1000;
    public decimal BuyThreshold { get; set; } = .25m;
    public decimal StrongBuyThreshold { get; set; } = .60m;
    public decimal SellThreshold { get; set; } = -.25m;
    public decimal StrongSellThreshold { get; set; } = -.60m;
    public int[] RollingWindowsSeconds { get; set; } = [5,15,30,60,180,300];
    public decimal[] Weights { get; set; } = [1,.8m,.6m,.4m,.2m];

    public void Validate()
    {
        if (Levels!=5 || StaleAfterMilliseconds is <1 or >60000 || ChannelCapacity is <1 or >100000 ||
            MaxObservations is <2 or >500000 || PublishIntervalMilliseconds is <100 or >60000 ||
            StrongSellThreshold < -1 || StrongSellThreshold>=SellThreshold || SellThreshold>=0 ||
            BuyThreshold<=0 || BuyThreshold>=StrongBuyThreshold || StrongBuyThreshold>1 ||
            Weights is not {Length:5} || Weights.Any(x=>x is <=0 or >100) ||
            RollingWindowsSeconds is not {Length:>0 and <=12} ||
            RollingWindowsSeconds.Any(x=>x is <1 or >3600) ||
            RollingWindowsSeconds.Distinct().Count()!=RollingWindowsSeconds.Length)
            throw new InvalidOperationException("Invalid BelV2 market depth configuration.");
        if (EnableRawArchive)
            throw new InvalidOperationException("EnableRawArchive is retired. Use BelV2:Archive instead.");
    }
}

public interface IMarketDepthArchive
{
    ValueTask AppendAsync(MarketDepthSnapshot snapshot, CancellationToken cancellationToken);
}

public interface IMarketDepthSnapshotStore
{
    MarketDepthSnapshot? Latest(string symbol);
    void Put(MarketDepthSnapshot snapshot);
    void Clear(string symbol);
}

public sealed record BelDepthStatus(string Symbol, string CollectorStatus, MarketDepthQuality DataQuality,
    string Classification, double? DataAgeMilliseconds, double? ArrivalDelayMilliseconds, long Accepted,
    long Dropped, long Gaps, long Reconnects, long ProcessingErrors, MarketDepthQuality LastPacketQuality,
    IReadOnlyDictionary<string,long> PacketCounts, long WindowEvictions, bool ResearchOnly = true)
{
    public IReadOnlyDictionary<string,long> RejectionCounts {get;init;}=new Dictionary<string,long>();
    public string? LastRejectionReason {get;init;}
}

public sealed record BelDepthView(BelDepthStatus Status, MarketDepthSnapshot? Snapshot,
    OrderBookImbalanceResult? Imbalance, IReadOnlyList<MarketDepthRollingStatistics> Statistics);

public interface IBelMarketDepthService
{
    bool Enabled { get; }
    void Connected(string token);
    void Disconnected();
    bool TrySubmit(byte[] payload, DateTimeOffset receivedUtc);
    BelDepthView Read(bool includeStatistics = true);
}

public interface IOrderBookImbalanceCalculator
{
    OrderBookImbalanceResult Calculate(MarketDepthSnapshot snapshot);
    string Classify(decimal? obi5);
}

public sealed class OrderBookImbalanceCalculator(MarketDepthOptions options) : IOrderBookImbalanceCalculator
{
    public string Classify(decimal? obi5) => obi5 switch
    {
        null => "INSUFFICIENT_DATA",
        _ when obi5 >= options.StrongBuyThreshold => "STRONG_BUY_IMBALANCE",
        _ when obi5 >= options.BuyThreshold => "BUY_IMBALANCE",
        _ when obi5 <= options.StrongSellThreshold => "STRONG_SELL_IMBALANCE",
        _ when obi5 <= options.SellThreshold => "SELL_IMBALANCE",
        _ => "NEUTRAL"
    };

    private static decimal? Imbalance(decimal? b, decimal? a) =>
        b>=0 && a>=0 && b+a>0 ? (b-a)/(b+a) : null;

    private static bool Ordered(IReadOnlyList<MarketDepthLevel> levels, DepthSide side)
    {
        int last=0;
        decimal previous=0;
        foreach (var x in levels)
        {
            if (x.Side!=side || x.Level<=last || x.Level>5 || x.Price<=0 || x.Quantity<0 ||
                x.NumberOfOrders<0 || last>0 && (side==DepthSide.Bid ? previous<=x.Price : previous>=x.Price))
                return false;
            previous=x.Price;
            last=x.Level;
        }
        return true;
    }

    public OrderBookImbalanceResult Calculate(MarketDepthSnapshot s)
    {
        var b=s.BidLevels;
        var a=s.AskLevels;
        if (s.DataQuality is not (MarketDepthQuality.VALID or MarketDepthQuality.PARTIAL) ||
            !Ordered(b,DepthSide.Bid) || !Ordered(a,DepthSide.Ask) ||
            b.Count>0 && a.Count>0 && b[0].Price>=a[0].Price)
            throw new ArgumentException("Not a usable order book.");
        decimal? bid=b.Count>0 && b[0].Level==1 ? b[0].Price : null;
        decimal? ask=a.Count>0 && a[0].Level==1 ? a[0].Price : null;
        var spread=ask-bid;
        var mid=(ask+bid)/2;
        decimal? Total(IReadOnlyList<MarketDepthLevel> side,int count,bool weighted=false)
        {
            if (count==0 || side.Count<count || side[count-1].Level!=count) return null;
            decimal quantity=0;
            for (int i=0;i<count;i++) quantity+=side[i].Quantity*(weighted?options.Weights[i]:1m);
            return quantity;
        }
        decimal? Visible(IReadOnlyList<MarketDepthLevel> side) =>
            side.Count==0 ? null : side.Sum(x=>(decimal)x.Quantity);
        var bids=Visible(b);
        var asks=Visible(a);
        var b1=Total(b,1);
        var a1=Total(a,1);
        var obi5=Imbalance(Total(b,5),Total(a,5));
        var micro=b1+a1>0 ? bid+spread*(b1/(a1+b1)) : null;
        return new(bid,ask,spread,mid,mid>0?spread/mid*100:null,bids,asks,
            Imbalance(b1,a1),Imbalance(Total(b,3),Total(a,3)),obi5,
            Imbalance(Total(b,5,true),Total(a,5,true)),micro,micro-mid,
            bids>0?b1/bids:null,asks>0?a1/asks:null,
            b.Count>0?b.MaxBy(x=>x.Quantity):null,a.Count>0?a.MaxBy(x=>x.Quantity):null,
            asks>0?bids/asks:null,Imbalance(s.TotalBuyQuantity,s.TotalSellQuantity),
            Classify(s.DataQuality==MarketDepthQuality.VALID?obi5:null));
    }
}
