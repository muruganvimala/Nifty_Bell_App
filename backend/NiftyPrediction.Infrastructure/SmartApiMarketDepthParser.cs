using System.Buffers.Binary;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

// One instance per resolved BEL subscription. Called by the single channel reader.
public sealed class SmartApiMarketDepthParser(string token, NseCalendar calendar, MarketDepthOptions options,byte exchange=1)
{
    public const int PacketLength=379;
    public const byte Mode=3;
    private DateTimeOffset? _last;
    private long? _sequence;
    private DateOnly? _day;
    private static long Int64(ReadOnlySpan<byte> p,int start)=>BinaryPrimitives.ReadInt64LittleEndian(p[start..]);

    private bool Match(ReadOnlySpan<byte> field)
    {
        if(token.Length is 0 or >25) return false;
        for(int i=0;i<field.Length;i++)
        {
            if(i<token.Length)
            {
                if(!char.IsAsciiDigit(token[i]) || field[i]!=token[i]) return false;
            }
            else if(field[i] is not (0 or 32)) return false;
        }
        return true;
    }

    public MarketDepthQuality Parse(ReadOnlySpan<byte> p,DateTimeOffset received,
        out MarketDepthSnapshot? snapshot,out bool gap)
    {
        snapshot=null;
        gap=false;
        if(p.Length!=PacketLength || p[0]!=Mode || p[1]!=exchange || !Match(p[2..27]) || received.Offset!=TimeSpan.Zero)
            return MarketDepthQuality.INVALID;
        var seq=Int64(p,27);
        var ms=Int64(p,35);
        long price=Int64(p,43), lastQty=Int64(p,51), volume=Int64(p,67);
        double buy=BinaryPrimitives.ReadDoubleLittleEndian(p[75..]),sell=BinaryPrimitives.ReadDoubleLittleEndian(p[83..]);
        if(ms<=0 || ms>received.ToUnixTimeMilliseconds() || seq<0 || price<=0 || lastQty<0 || volume<0 ||
            !ValidTotal(buy) || !ValidTotal(sell)) return MarketDepthQuality.INVALID;
        var time=DateTimeOffset.FromUnixTimeMilliseconds(ms);
        var day=NseCalendar.Date(received);
        var open=NseCalendar.Open(day);
        if(!calendar.IsTradingDay(day) || received<open || received>=NseCalendar.Close(day) || time<open)
            return MarketDepthQuality.MARKET_CLOSED;
        if((received-time).TotalMilliseconds>options.StaleAfterMilliseconds) return MarketDepthQuality.STALE;
        if(_day!=day) { _sequence=null; _last=null; _day=day; }
        long? number=seq==0?null:seq;
        if(time<_last || number<_sequence) return MarketDepthQuality.OUT_OF_ORDER;
        if(_last!=null && (number.HasValue && number==_sequence || number==null && time==_last))
            return MarketDepthQuality.DUPLICATE;
        var bids=new List<MarketDepthLevel>(5);
        var asks=new List<MarketDepthLevel>(5);
        for(int i=0;i<10;i++)
        {
            var data=p.Slice(147+i*20,20);
            int side=BinaryPrimitives.ReadInt16LittleEndian(data);
            long qty=Int64(data,2), raw=Int64(data,10);
            int orders=BinaryPrimitives.ReadInt16LittleEndian(data[18..]);
            if(side is not (0 or 1) || qty<0 || raw<0 || orders<0) return MarketDepthQuality.INVALID;
            if(raw==0 && qty==0 && orders==0) continue;
            bool bid=i<5;
            if(raw==0 || side!=(bid?1:0)) return MarketDepthQuality.INVALID;
            var levels=bid?bids:asks;
            var px=raw/100m;
            if(levels.Count>0 && (bid?levels[^1].Price<=px:levels[^1].Price>=px)) return MarketDepthQuality.INVALID;
            levels.Add(new(bid?DepthSide.Bid:DepthSide.Ask,i%5+1,px,qty,orders));
        }
        if(bids.Count>0 && asks.Count>0 && bids[0].Price>=asks[0].Price) return MarketDepthQuality.INVALID;
        var quality=bids.Count==5 && asks.Count==5?MarketDepthQuality.VALID:MarketDepthQuality.PARTIAL;
        gap=number-_sequence>1 || _last.HasValue && (number.HasValue!=_sequence.HasValue ||
            (time-_last.Value).TotalMilliseconds>options.StaleAfterMilliseconds);
        _sequence=number;
        _last=time;
        snapshot=new("BEL",exchange==2?"NFO":"NSE",token,time,received,number,price/100m,lastQty,(decimal)buy,(decimal)sell,
            volume,bids.AsReadOnly(),asks.AsReadOnly(),quality,"SmartAPI.SnapQuote");
        return quality;
    }

    private static bool ValidTotal(double value)=>double.IsFinite(value) && value>=0 &&
        value<=9007199254740991d && value==Math.Truncate(value);
}
