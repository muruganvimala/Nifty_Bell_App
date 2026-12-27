using System.Text.Json;
using Microsoft.Extensions.Options;
using NiftyPrediction.Application;

namespace NiftyPrediction.Infrastructure;

public sealed class BelUniverse(HttpClient http, IOptions<SmartApiOptions> options,IBelDerivativeInstrumentResolver? resolver=null,DerivativeOptions? derivatives=null)
{
    public async Task<ResolvedInstrument[]> ResolveAsync(CancellationToken ct)
    {
        await using var data = await http.GetStreamAsync(options.Value.InstrumentMasterUrl, ct);
        using var master = await JsonDocument.ParseAsync(data, cancellationToken: ct);
        var cash=Resolve(master.RootElement);
        if(derivatives?.Enabled==true && resolver!=null)
        {
            try { resolver.Load(master.RootElement,DateTimeOffset.UtcNow); }
            catch(InvalidDataException) { resolver.Invalidate(); }
        }
        return cash;
    }

    public static ResolvedInstrument[] Resolve(JsonElement master)
    {
        var instruments = new Dictionary<string, ResolvedInstrument>();
        foreach (var row in master.EnumerateArray())
        {
            string? Field(string key) => row.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()?.Trim().ToUpperInvariant() : null;
            if (Field("exch_seg") != "NSE") continue;
            var symbol = (Field("symbol"), Field("name"), Field("instrumenttype")) switch
            {
                ("BEL-EQ", "BEL", "" or "EQ") => "BEL",
                ("NIFTY 50", "NIFTY", "AMXIDX") => "NIFTY",
                ("NIFTY BANK", "BANKNIFTY", "AMXIDX") => "BANKNIFTY",
                ("NIFTY INDIA DEFENCE", _, "AMXIDX") => "DEFENCE",
                ("NIFTY PSE", _, "AMXIDX") => "PSE",
                _ => null
            };
            if (symbol == null) continue;
            var token = Field("token");
            if (string.IsNullOrEmpty(token) || !token.All(char.IsAsciiDigit) ||
                instruments.Values.Any(i => i.Token == token) ||
                !instruments.TryAdd(symbol, new ResolvedInstrument(symbol, "NSE", token)))
                throw new InvalidDataException("Ambiguous or invalid NSE master entry.");
        }
        if (!instruments.ContainsKey("BEL")) throw new InvalidDataException("BEL-EQ missing from NSE master.");
        return instruments.Values.OrderBy(x => x.Symbol != "BEL").ToArray();
    }
}
