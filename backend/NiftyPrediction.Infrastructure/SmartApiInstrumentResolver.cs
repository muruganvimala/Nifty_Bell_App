using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NiftyPrediction.Application;

namespace NiftyPrediction.Infrastructure;

public sealed class SmartApiInstrumentResolver(
    HttpClient http,
    IOptions<SmartApiOptions> options,
    ILogger<SmartApiInstrumentResolver> logger) : IInstrumentResolver
{
    public async Task<ResolvedInstrument> ResolveAsync(string symbol, CancellationToken cancellationToken)
    {
        symbol = symbol.Trim().ToUpperInvariant();
        if (symbol is not ("NIFTY" or "BEL" or "BANKNIFTY" or "PSE"))
            throw new ArgumentException("Unsupported historical instrument.", nameof(symbol));
        try
        {
            using var response = await http.GetAsync(options.Value.InstrumentMasterUrl,
                HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
                throw new SmartApiException("INSTRUMENT_MASTER_INVALID", "SmartAPI instrument master is not an array.");
            if (symbol != "NIFTY")
            {
                try
                {
                    return BelUniverse.Resolve(document.RootElement).SingleOrDefault(x => x.Symbol == symbol)
                        ?? throw new SmartApiException("INSTRUMENT_NOT_FOUND", "Requested NSE instrument missing from master.");
                }
                catch (InvalidDataException)
                {
                    throw new SmartApiException("INSTRUMENT_MASTER_INVALID", "Ambiguous or invalid NSE master.");
                }
            }
            var matches = document.RootElement.EnumerateArray().Where(IsNifty50).ToArray();
            if (matches.Length != 1)
                throw new SmartApiException("INSTRUMENT_NOT_FOUND", "Instrument master did not resolve one unique NSE NIFTY 50 index.");
            var token = matches[0].TryGetProperty("token", out var tokenValue) && tokenValue.ValueKind == JsonValueKind.String
                ? tokenValue.GetString() : null;
            var displaySymbol = matches[0].TryGetProperty("symbol", out var symbolValue) && symbolValue.ValueKind == JsonValueKind.String
                ? symbolValue.GetString() : null;
            if (string.IsNullOrWhiteSpace(token) || token.Any(c => !char.IsAsciiDigit(c)) || string.IsNullOrWhiteSpace(displaySymbol))
                throw new SmartApiException("INSTRUMENT_MASTER_INVALID", "NIFTY 50 instrument record is incomplete.");
            logger.LogInformation("Resolved NSE NIFTY 50 instrument from master (instrument type AMXIDX)");
            return new ResolvedInstrument("NIFTY", "NSE", token);
        }
        catch (HttpRequestException exception)
        {
            logger.LogWarning("SmartAPI instrument-master request failed ({ExceptionType})", exception.GetType().Name);
            throw new SmartApiException("INSTRUMENT_MASTER_UNAVAILABLE", "SmartAPI instrument master could not be retrieved.", true);
        }
    }

    private static bool IsNifty50(JsonElement item) =>
        StringEquals(item, "exch_seg", "NSE") && StringEquals(item, "instrumenttype", "AMXIDX") &&
        StringEquals(item, "name", "NIFTY") && StringEquals(item, "symbol", "Nifty 50");

    private static bool StringEquals(JsonElement item, string property, string expected) =>
        item.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String &&
        string.Equals(value.GetString(), expected, StringComparison.OrdinalIgnoreCase);
}
