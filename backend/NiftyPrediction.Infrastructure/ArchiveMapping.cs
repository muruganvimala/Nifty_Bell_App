using System.Globalization;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

public static class ArchiveMapping
{
    public const string Version="BEL-MICRO-1";
    public static long Stamp(DateTimeOffset t)=>t.UtcTicks-DateTimeOffset.UnixEpoch.UtcTicks;
    public static DateTimeOffset Time(long t)=>DateTimeOffset.UnixEpoch.AddTicks(t);
    private static string? D(decimal? x)=>x?.ToString("G29",CultureInfo.InvariantCulture);
    private static long? Exact(decimal? x)
    {
        if (!x.HasValue) return null;
        if (x!=decimal.Truncate(x.Value)) throw new InvalidDataException("Non-integral exchange value.");
        return checked((long)x);
    }

    public static string Dataset(ArchiveRow row)=>row switch
    {
        RegimeRow r=>r.Dataset,DerivativeRow d=>d.Dataset,DepthRow=>"market_depth",BookRow=>"order_book",FlowRow=>"order_flow",
        LiquidityRow=>"liquidity",EventRow=>"events",DiagnosticRow=>"diagnostics",
        _=>throw new InvalidDataException()
    };

    public static IEnumerable<ArchiveRow> Rows(ArchivePacket packet,ArchiveOptions o,string session)
    {
        var input=packet.Input;
        if(input.Regime is {} regime)
        {
            yield return new RegimeRow {
                Dataset=regime.Dataset,Symbol="BEL",SessionId=session,SnapshotId=packet.Id,Source=regime.Source,
                ContinuitySegmentId=regime.Segment,SchemaVersion=1,FeatureVersion=ParquetFiles.VersionFor(regime.Dataset),
                TradingDate=NseCalendar.Date(regime.Exchange).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),
                TimestampUtc=Stamp(regime.Exchange),ExchangeTimestampUtc=Stamp(regime.Exchange),
                ReceivedTimestampUtc=Stamp(regime.Received),AvailableAtUtc=Stamp(input.Available),
                CaptureMode=o.CaptureMode,IsSynthetic=o.CaptureMode=="synthetic",DataQuality=regime.Quality,
                MissingDataReason=regime.Reason,Payload=System.Text.Json.JsonSerializer.Serialize(regime.Payload)
            };
            yield break;
        }
        if(input.Derivative is {} d)
        {
            var q=d.Quote;
            var i=q?.Instrument;
            var time=q?.ExchangeTimestampUtc??input.Available;
            yield return new DerivativeRow {
                Dataset=d.Dataset,Symbol="BEL",SessionId=session,SnapshotId=packet.Id,
                ContinuitySegmentId=d.Segment,SchemaVersion=1,FeatureVersion=DerivativeQuote.Version,
                TradingDate=NseCalendar.Date(time).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),
                TimestampUtc=Stamp(time),ExchangeTimestampUtc=Stamp(time),SequenceNumber=q?.SequenceNumber,
                ReceivedTimestampUtc=Stamp(q?.ReceivedTimestampUtc??input.Available),AvailableAtUtc=Stamp(input.Available),
                CaptureMode=o.CaptureMode,IsSynthetic=o.CaptureMode=="synthetic",DataQuality=d.Quality,
                MissingDataReason=d.Reason,TradingSymbol=i?.TradingSymbol,InstrumentToken=i?.InstrumentToken,
                Strike=D(i?.StrikePrice),OptionType=i?.OptionType,Price=D(q?.LastTradedPrice),
                Expiry=(i?.ExpiryDate??d.Expiry)?.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),
                OpenInterest=q?.OpenInterest,Volume=q?.TradedVolume,
                Payload=System.Text.Json.JsonSerializer.Serialize(d.Value)
            };
            yield break;
        }
        var b=input.Book;
        var t=b?.ExchangeTimestampUtc??input.Available;
        ArchiveRow Fill(ArchiveRow row,string quality,string? reason=null)
        {
            row.SnapshotId=packet.Id;
            row.Symbol="BEL";
            row.TradingDate=NseCalendar.Date(t).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
            row.ExchangeTimestampUtc=row.TimestampUtc=Stamp(t);
            row.ReceivedTimestampUtc=Stamp(b?.ReceivedTimestampUtc??input.Available);
            row.AvailableAtUtc=Stamp(input.Available);
            row.SequenceNumber=b?.SequenceNumber;
            row.SessionId=session;
            row.ContinuitySegmentId=packet.Segment;
            row.DataQuality=quality;
            row.MissingDataReason=reason;
            row.SchemaVersion=1;
            row.CaptureMode=o.CaptureMode;
            row.IsSynthetic=o.CaptureMode=="synthetic";
            row.FeatureVersion=row is DepthRow?null:Version;
            return row;
        }
        if (input.Reason!=null)
            yield return Fill(new DiagnosticRow{Reason=input.Reason,Count=input.Count},input.Reason,input.Reason);
        if (b!=null && o.EnableDepthArchive)
        {
            var r=new DepthRow{Exchange=b.Exchange,InstrumentToken=b.InstrumentToken,Source=b.Source,
                LastTradedPrice=Exact(b.LastTradedPrice*100),LastTradedQuantity=b.LastTradedQuantity,
                CumulativeVolume=b.CumulativeTradedVolume,TotalBuyQuantity=Exact(b.TotalBuyQuantity),
                TotalSellQuantity=Exact(b.TotalSellQuantity)};
            foreach (var side in new[]{b.BidLevels,b.AskLevels})
            foreach (var l in side)
            {
                switch(l.Side,l.Level)
                {
                    case (DepthSide.Bid,1): r.BidPrice1=Exact(l.Price*100); r.BidQuantity1=l.Quantity; r.BidOrderCount1=l.NumberOfOrders; break;
                    case (DepthSide.Bid,2): r.BidPrice2=Exact(l.Price*100); r.BidQuantity2=l.Quantity; r.BidOrderCount2=l.NumberOfOrders; break;
                    case (DepthSide.Bid,3): r.BidPrice3=Exact(l.Price*100); r.BidQuantity3=l.Quantity; r.BidOrderCount3=l.NumberOfOrders; break;
                    case (DepthSide.Bid,4): r.BidPrice4=Exact(l.Price*100); r.BidQuantity4=l.Quantity; r.BidOrderCount4=l.NumberOfOrders; break;
                    case (DepthSide.Bid,5): r.BidPrice5=Exact(l.Price*100); r.BidQuantity5=l.Quantity; r.BidOrderCount5=l.NumberOfOrders; break;
                    case (DepthSide.Ask,1): r.AskPrice1=Exact(l.Price*100); r.AskQuantity1=l.Quantity; r.AskOrderCount1=l.NumberOfOrders; break;
                    case (DepthSide.Ask,2): r.AskPrice2=Exact(l.Price*100); r.AskQuantity2=l.Quantity; r.AskOrderCount2=l.NumberOfOrders; break;
                    case (DepthSide.Ask,3): r.AskPrice3=Exact(l.Price*100); r.AskQuantity3=l.Quantity; r.AskOrderCount3=l.NumberOfOrders; break;
                    case (DepthSide.Ask,4): r.AskPrice4=Exact(l.Price*100); r.AskQuantity4=l.Quantity; r.AskOrderCount4=l.NumberOfOrders; break;
                    case (DepthSide.Ask,5): r.AskPrice5=Exact(l.Price*100); r.AskQuantity5=l.Quantity; r.AskOrderCount5=l.NumberOfOrders; break;
                    default: throw new InvalidDataException();
                }
            }
            yield return Fill(r,b.DataQuality.ToString(),b.DataQuality==MarketDepthQuality.PARTIAL?"MISSING_LEVEL":null);
        }
        if (o.EnableOrderBookArchive && input.Obi is {} x)
            yield return Fill(new BookRow{BestBid=D(x.BestBid),BestAsk=D(x.BestAsk),MidPrice=D(x.MidPrice),
                Microprice=D(x.Microprice),MicropriceDeviation=D(x.MicropriceDeviation),Spread=D(x.Spread),
                SpreadPercentage=D(x.SpreadPercent),Level1Imbalance=D(x.Obi1),Level3Imbalance=D(x.Obi3),
                Level5Imbalance=D(x.Obi5),WeightedImbalance=D(x.WeightedImbalance),
                TotalQuantityImbalance=D(x.ProviderTotalImbalance),VisibleBidQuantity=D(x.VisibleBidQuantity),
                VisibleAskQuantity=D(x.VisibleAskQuantity),BidConcentration=D(x.BidConcentration),
                AskConcentration=D(x.AskConcentration),LargestBidQuantity=x.LargestBid?.Quantity,
                LargestAskQuantity=x.LargestAsk?.Quantity,Classification=x.Classification},b!.DataQuality.ToString());
        if (o.EnableOrderFlowArchive && input.Flow?.Latest is {} f && packet.Previous!=null)
        {
            var w=input.Flow.Statistics[0];
            yield return Fill(new FlowRow{PreviousSnapshotId=packet.Previous,BidContribution=D(f.Flow.BidContribution)!,
                AskContribution=D(f.Flow.AskContribution)!,RawOFI=D(f.Flow.RawOfi)!,NormalizedOFI=D(f.NormalizedOfi),
                SignedFlowRatio=D(w.SignedFlowRatio),OFIZScore=w.ZScore,CumulativeOFI=D(f.CumulativeOfi),
                OFISlope=w.SlopePerSecond,OFIAcceleration=f.Dynamics.Acceleration,
                PositiveFlow=D(w.PositiveSum),NegativeFlow=D(w.NegativeSum),QuoteUpdateFrequency=w.UpdatesPerSecond,
                PriceImpact=D(f.Dynamics.PriceResponsePerShare),MicropriceDirection=f.Dynamics.MicropriceDirection,
                DivergenceClassification=string.Join("|",f.Dynamics.DivergenceCandidates),
                FlowClassification=input.Flow.Status.Classification.ToString(),Source=f.Source,WindowCoverage=w.Coverage},
                w.DataQuality.ToString(),w.MissingReason);
        }
        if (o.EnableLiquidityArchive && input.Liquidity is {} y)
        {
            var s=y.Snapshot;
            yield return Fill(new LiquidityRow{BidLiquidityChange=D(s.Bid.Change),AskLiquidityChange=D(s.Ask.Change),
                BidDropPercent=D(s.Bid.DropPercent),AskDropPercent=D(s.Ask.DropPercent),
                BidReplenishmentRate=s.Bid.Replenishment.SharesPerSecond,AskReplenishmentRate=s.Ask.Replenishment.SharesPerSecond,
                SpreadExpansionRatio=D(s.Spread.ExpansionRatio),LiquidityVacuumClassification=y.Classification.ToString(),
                AbsorptionClassification=y.Buying.Classification+"|"+y.Selling.Classification,LiquiditySeverity=y.SeverityScore,
                SupportDefenceState=y.Support.Classification,ResistanceDefenceState=y.Resistance.Classification,
                DivergenceType=string.Join("|",y.Divergences.Select(v=>v.Type)),WindowCoverage=input.Coverage},
                y.DataQuality.ToString(),y.MissingDataReason);
        }
        if (o.EnableEventArchive)
        foreach (var change in input.Events)
        {
            var e=change.Event;
            yield return Fill(new EventRow{EventId=e.Id.ToString("N"),EventType=e.EventType,EventState=e.State.ToString(),
                DetectedAtUtc=Stamp(e.DetectedUtc),UpdatedAtUtc=Stamp(e.UpdatedUtc),
                ResolvedAtUtc=e.ResolutionUtc is {} end?Stamp(end):null,InitialSeverity=change.Initial,
                CurrentSeverity=change.Current,PeakSeverity=e.PeakSeverity,TerminationReason=e.TerminationReason,
                TriggeredConditions=string.Join("|",change.Conditions),ConflictingConditions=string.Join("|",change.Conflicts)},
                e.Quality.ToString());
        }
    }

    public static MarketDepthSnapshot ToBook(DepthRow r)
    {
        List<MarketDepthLevel> bids=[],asks=[];
        void Level(DepthSide side,int rank,long? price,long? qty,int? orders)
        {
            if (price.HasValue!=qty.HasValue || price<=0 || qty<0 || orders<0) throw new InvalidDataException();
            if (price!=null) (side==DepthSide.Bid?bids:asks).Add(new(side,rank,price.Value/100m,qty!.Value,orders));
        }
        Level(DepthSide.Bid,1,r.BidPrice1,r.BidQuantity1,r.BidOrderCount1);
        Level(DepthSide.Bid,2,r.BidPrice2,r.BidQuantity2,r.BidOrderCount2);
        Level(DepthSide.Bid,3,r.BidPrice3,r.BidQuantity3,r.BidOrderCount3);
        Level(DepthSide.Bid,4,r.BidPrice4,r.BidQuantity4,r.BidOrderCount4);
        Level(DepthSide.Bid,5,r.BidPrice5,r.BidQuantity5,r.BidOrderCount5);
        Level(DepthSide.Ask,1,r.AskPrice1,r.AskQuantity1,r.AskOrderCount1);
        Level(DepthSide.Ask,2,r.AskPrice2,r.AskQuantity2,r.AskOrderCount2);
        Level(DepthSide.Ask,3,r.AskPrice3,r.AskQuantity3,r.AskOrderCount3);
        Level(DepthSide.Ask,4,r.AskPrice4,r.AskQuantity4,r.AskOrderCount4);
        Level(DepthSide.Ask,5,r.AskPrice5,r.AskQuantity5,r.AskOrderCount5);
        return new(r.Symbol,r.Exchange,r.InstrumentToken,Time(r.ExchangeTimestampUtc),Time(r.ReceivedTimestampUtc),
            r.SequenceNumber,r.LastTradedPrice/100m,r.LastTradedQuantity,r.TotalBuyQuantity,r.TotalSellQuantity,
            r.CumulativeVolume,bids,asks,Enum.Parse<MarketDepthQuality>(r.DataQuality),r.Source);
    }
}
