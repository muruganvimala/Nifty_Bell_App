using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

// Optional observation adapter. The REST payload alone does not establish its exchange clock.
public sealed class BelProviderGreeks(DerivativeOptions o)
{
    private readonly ConcurrentDictionary<BelDerivativeInstrument,(DateTimeOffset At,BelGreeks Greeks)> cache=new();
    public int Accept(JsonElement response,BelExpiryInformation master,DateTimeOffset exchange,DateTimeOffset available)
    {
        if(!o.Enabled || !o.EnableGreeks || exchange>available || exchange.Offset!=TimeSpan.Zero ||
            available.Offset!=TimeSpan.Zero || master.MasterAvailableAtUtc>available ||
            (available-exchange).TotalSeconds>o.GreekSeconds ||
            !response.TryGetProperty("status",out var ok) || ok.ValueKind!=JsonValueKind.True ||
            !response.TryGetProperty("data",out var data) || data.ValueKind!=JsonValueKind.Array) return 0;
        foreach(var i in cache.Keys.Except(master.Options)) cache.TryRemove(i,out _);
        int added=0;
        foreach(var row in data.EnumerateArray())
        {
            string Field(string key)=>row.TryGetProperty(key,out var value)?value.ToString().ToUpperInvariant():"";
            var ci=CultureInfo.InvariantCulture;
            if(Field("name")!="BEL" || !DateOnly.TryParseExact(Field("expiry"),"ddMMMyyyy",ci,DateTimeStyles.None,out var day) ||
                !decimal.TryParse(Field("strikePrice"),NumberStyles.AllowDecimalPoint,ci,out var strike)) continue;
            var i=master.Options.SingleOrDefault(i=>i.StrikePrice==strike && i.ExpiryDate==day && i.OptionType==Field("optionType"));
            if(i==null || cache.TryGetValue(i,out var last) && last.At>=available) continue;
            ProviderField? Read(string key)=>decimal.TryParse(Field(key),NumberStyles.Float,ci,out var x)
                ?new(x,exchange,available,"SmartAPI.optionGreek"):null;
            cache[i]=(available,new(Read("impliedVolatility"),Read("delta"),Read("gamma"),Read("theta"),Read("vega")));
            added++;
        }
        return added;
    }
    public BelGreeks? At(BelDerivativeInstrument i,DateTimeOffset at)=>
        o.Enabled && o.EnableGreeks && cache.TryGetValue(i,out var v) && v.At<=at &&
        (at-v.At).TotalSeconds<=o.GreekSeconds?v.Greeks:null;
}
