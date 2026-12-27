using System.Globalization;
using System.Text.Json;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

public sealed class BelDerivativeInstrumentResolver(DerivativeOptions o,NseCalendar calendar):IBelDerivativeInstrumentResolver
{
    private volatile BelExpiryInformation? cache;
    public void Invalidate()=>cache=null;
    public BelExpiryInformation? Resolve(DateTimeOffset at)
    {
        var c=cache;
        return c!=null && at>=c.MasterAvailableAtUtc && at<c.MasterAvailableAtUtc.AddMinutes(o.MasterMinutes) &&
            NseCalendar.Date(at)==NseCalendar.Date(c.MasterAvailableAtUtc)?c:null;
    }
    public void Load(JsonElement root,DateTimeOffset at)
    {
        Invalidate();
        var ci=CultureInfo.InvariantCulture;
        var rows=new HashSet<BelDerivativeInstrument>();
        foreach(var row in root.EnumerateArray())
        {
            string F(string name)=>row.TryGetProperty(name,out var v)?v.ToString().Trim().ToUpperInvariant():"";
            if(F("name")!="BEL") continue;
            var ex=F("exch_seg");var type=F("instrumenttype");var symbol=F("symbol");
            if(ex=="NSE" && symbol=="BEL-EQ" && type is "" or "EQ") type="EQ";
            else if(ex!="NFO" || type is not ("FUTSTK" or "OPTSTK")) continue;
            DateOnly? expiry=null;
            decimal? strike=null;
            string? side=null;
            if(type!="EQ")
            {
                if(!DateOnly.TryParseExact(F("expiry"),"ddMMMyyyy",ci,DateTimeStyles.None,out var day))
                    throw new InvalidDataException("Invalid BEL expiry.");
                if(day<NseCalendar.Date(at) || !calendar.IsTradingDay(day) || at>=NseCalendar.Open(day).AddMinutes(375)) continue;
                expiry=day;
                var prefix="BEL"+day.ToString("ddMMMyy",ci).ToUpperInvariant();
                if(type=="FUTSTK" && symbol!=prefix+"FUT") throw new InvalidDataException("Unexpected futures identity.");
                if(type=="OPTSTK")
                {
                    if(!symbol.StartsWith(prefix,StringComparison.Ordinal) || symbol.Length<=prefix.Length+2 ||
                       symbol[^2..] is not ("CE" or "PE") ||
                       !decimal.TryParse(symbol[prefix.Length..^2],NumberStyles.AllowDecimalPoint,ci,out var displayed) ||
                       !decimal.TryParse(F("strike"),NumberStyles.AllowDecimalPoint,ci,out var raw) ||
                       raw<=0 || raw/100!=displayed) throw new InvalidDataException("Ambiguous strike scale.");
                    strike=displayed;side=symbol[^2..];
                }
            }
            var token=F("token");
            if(token.Length is 0 or >25 || !token.All(char.IsAsciiDigit) ||
               !int.TryParse(F("lotsize"),out var lot) || lot<=0 ||
               !decimal.TryParse(F("tick_size"),NumberStyles.AllowDecimalPoint,ci,out var tick) || tick<=0)
                throw new InvalidDataException("Invalid BEL contract metadata.");
            rows.Add(new(symbol,token,ex,type,expiry,strike,side,lot,tick/100));
        }
        if(rows.Count(i=>i.ContractType=="EQ")!=1 ||
           rows.GroupBy(i=>(i.Exchange,i.InstrumentToken)).Any(g=>g.Count()>1) ||
           rows.GroupBy(i=>(i.ContractType,i.ExpiryDate,i.StrikePrice,i.OptionType)).Any(g=>g.Count()>1))
            throw new InvalidDataException("Missing or conflicting BEL identity.");
        var opts=rows.Where(i=>i.ContractType=="OPTSTK").OrderBy(i=>i.ExpiryDate).ThenBy(i=>i.StrikePrice).ThenBy(i=>i.OptionType).ToArray();
        cache=new(rows.Single(i=>i.ContractType=="EQ"),rows.Where(i=>i.ContractType=="FUTSTK")
            .OrderBy(i=>i.ExpiryDate).Take(2).ToArray(),opts,opts.Select(i=>i.ExpiryDate!.Value).Distinct().ToArray(),at);
    }
}
