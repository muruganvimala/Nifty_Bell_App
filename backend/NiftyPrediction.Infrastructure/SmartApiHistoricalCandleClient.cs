using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

public sealed record SmartApiCandleRequest(
    [property: JsonPropertyName("exchange")] string Exchange,
    [property: JsonPropertyName("symboltoken")] string SymbolToken,
    [property: JsonPropertyName("interval")] string Interval,
    [property: JsonPropertyName("fromdate")] string FromDate,
    [property: JsonPropertyName("todate")] string ToDate);

public sealed record HistoricalCandleParseDiagnostics(
    int AcceptedCandles,
    int InvalidRowShape,
    int InvalidTimestamps,
    int OutsideRequestedDateRange,
    int OutOfSession,
    int InvalidIntervalAlignment,
    int InvalidOhlc,
    int DuplicateCandles,
    int UnfinishedCandles);

public sealed record HistoricalCandleParseResult(
    IReadOnlyList<MarketCandle> Candles,
    HistoricalCandleParseDiagnostics Diagnostics);

public sealed class SmartApiHistoricalCandleClient(
    HttpClient http,
    ISmartApiSessionProvider sessions,
    IHistoricalRequestRateLimiter rateLimiter,
    IRetryDelay retryDelay,
    IOptions<SmartApiOptions> options,
    ILogger<SmartApiHistoricalCandleClient> logger, NseCalendar? calendar = null,
    IHistoricalRawResponseArchive? rawArchive = null, int maximumAttempts = 3,bool stopOnForbidden=false) : IHistoricalCandleSource
{
    private readonly int MaximumAttempts = maximumAttempts is >= 1 and <= 3 ? maximumAttempts : throw new ArgumentOutOfRangeException(nameof(maximumAttempts));

    public static SmartApiCandleRequest BuildRequest(ResolvedInstrument instrument, CandleInterval interval,
        DateTimeOffset fromLocal, DateTimeOffset toLocal)
    {
        var maxDays = interval switch
        {
            CandleInterval.OneMinute => 30,
            CandleInterval.FiveMinutes => 100,
            _ => throw new ArgumentOutOfRangeException(nameof(interval), "Only 1-minute and 5-minute candles are supported.")
        };
        if (toLocal < fromLocal || toLocal.Date - fromLocal.Date >= TimeSpan.FromDays(maxDays))
            throw new ArgumentException($"Date span must be between 0 and {maxDays - 1} days.");
        if (instrument.Symbol.ToUpperInvariant() is not ("NIFTY" or "BEL" or "BANKNIFTY" or "PSE" or "DEFENCE") ||
            !string.Equals(instrument.Exchange, "NSE", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(instrument.Token) || instrument.Token.Any(c => !char.IsAsciiDigit(c)))
            throw new ArgumentException("Resolved instrument must be a supported NSE instrument with a numeric token.", nameof(instrument));
        return new SmartApiCandleRequest(instrument.Exchange, instrument.Token,
            interval == CandleInterval.OneMinute ? "ONE_MINUTE" : "FIVE_MINUTE",
            fromLocal.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            toLocal.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
    }

    public async Task<IReadOnlyList<MarketCandle>> GetAsync(ResolvedInstrument instrument, CandleInterval interval,
        DateTimeOffset fromLocal, DateTimeOffset toLocal, CancellationToken cancellationToken)
    {
        var payload = BuildRequest(instrument, interval, fromLocal, toLocal);
        for (var attempt = 1; attempt <= MaximumAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var session = await sessions.GetValidSessionAsync(cancellationToken);
            await rateLimiter.WaitAsync(cancellationToken);
            using var request = CreateRequest(payload, session.JwtToken);
            var dispatchUtc = DateTimeOffset.UtcNow;
            logger.LogInformation("Historical dispatch {DispatchUtc:O} {Symbol} {Interval} {From} {To} attempt {Attempt}", dispatchUtc, instrument.Symbol, payload.Interval, payload.FromDate, payload.ToDate, attempt);
            HttpResponseMessage response;
            try { response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken); }
            catch (HttpRequestException exception) when (attempt < MaximumAttempts)
            {
                logger.LogWarning("SmartAPI candle transport failed (attempt {Attempt}, {ExceptionType})", attempt, exception.GetType().Name);
                await BackoffAsync(attempt, cancellationToken);
                continue;
            }
            catch (HttpRequestException)
            {
                throw new SmartApiException("TRANSPORT_ERROR", "SmartAPI candle transport failed after retries.", true);
            }

            using (response)
            {
                if (response.StatusCode == HttpStatusCode.Unauthorized && attempt < MaximumAttempts)
                {
                    sessions.Invalidate(session);
                    logger.LogWarning("SmartAPI rejected the JWT; refreshing session and retrying once");
                    continue;
                }
                if (!response.IsSuccessStatusCode)
                {
                    var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
                    var providerError = ParseProviderError(responseBody, session,
                        options.Value.ApiKey, options.Value.ClientCode, options.Value.Pin, options.Value.TotpSecret, options.Value.Totp);
                    var transient = IsTransient(response.StatusCode) || (response.StatusCode == HttpStatusCode.Forbidden && IsRateLimit(providerError.ErrorCode, providerError.Message ?? responseBody));
                    logger.LogWarning("Historical rejection HTTP {Status} at {ReceivedUtc:O}, category {Category}, elapsedMs {Elapsed}", (int)response.StatusCode, DateTimeOffset.UtcNow,
                        response.StatusCode == HttpStatusCode.Forbidden ? (transient ? "ExplicitThrottle" : "AccessDeniedUnclassified") : transient ? "Transient" : "Permanent", (DateTimeOffset.UtcNow-dispatchUtc).TotalMilliseconds);
                    if (transient && attempt < MaximumAttempts && !(stopOnForbidden&&response.StatusCode==HttpStatusCode.Forbidden))
                    {
                        logger.LogWarning("SmartAPI candle request returned HTTP {StatusCode} (attempt {Attempt})", (int)response.StatusCode, attempt);
                        await BackoffAsync(attempt, cancellationToken);
                        continue;
                    }
                    var sanitizedBody = JsonSerializer.Serialize(payload);
                    var providerDetail = providerError.Message is null
                        ? $"SmartAPI candle request failed (HTTP {(int)response.StatusCode})."
                        : $"SmartAPI candle request failed (HTTP {(int)response.StatusCode}): {providerError.Message}";
                    throw new SmartApiException("HISTORICAL_HTTP_ERROR",
                        providerDetail, transient, (int)response.StatusCode, providerError.ErrorCode,
                        "/rest/secure/angelbroking/historical/v1/getCandleData", sanitizedBody)
                    {HistoricalDiagnostics=new(ResponseKind(responseBody),
                        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(responseBody))).ToLowerInvariant(),
                        IsRateLimit(providerError.ErrorCode,providerError.Message??responseBody),(DateTimeOffset.UtcNow-dispatchUtc).TotalMilliseconds)};
                }
                using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
                if (!document.RootElement.TryGetProperty("status", out var success) || success.ValueKind != JsonValueKind.True)
                {
                    var errorCode = document.RootElement.TryGetProperty("errorcode", out var code) ? code.GetString() : null;
                    var message = document.RootElement.TryGetProperty("message", out var messageNode) && messageNode.ValueKind == JsonValueKind.String ? messageNode.GetString() : null;
                    var isTransient = IsRateLimit(errorCode, message);
                    if (isTransient && attempt < MaximumAttempts)
                    {
                        logger.LogWarning("SmartAPI candle request was rate limited (attempt {Attempt})", attempt);
                        await BackoffAsync(attempt, cancellationToken);
                        continue;
                    }
                    throw new SmartApiException(string.IsNullOrWhiteSpace(errorCode) ? "HISTORICAL_REJECTED" : errorCode,
                        "SmartAPI rejected the historical candle request.", isTransient);
                }
                if (rawArchive is not null)
                    await rawArchive.ArchiveAsync(new HistoricalRawResponse("AngelOneSmartAPI",
                        "/rest/secure/angelbroking/historical/v1/getCandleData", instrument.Symbol,
                        payload.Exchange, payload.SymbolToken, interval, fromLocal, toLocal,
                        DateTimeOffset.UtcNow, document.RootElement.GetRawText()), cancellationToken);
                var parsed = ParseCandles(document.RootElement, instrument.Symbol, interval, fromLocal, toLocal, calendar: calendar);
                if (document.RootElement.TryGetProperty("data", out var rawRows) && rawRows.ValueKind == JsonValueKind.Array && rawRows.GetArrayLength() >= HistoricalCollectionPlanner.ObservedResponseCeiling)
                    logger.LogWarning("Historical response reached observed row ceiling; coverage must be reconciled before resuming.");
                var diagnostics = parsed.Diagnostics;
                logger.LogInformation(
                    "SmartAPI historical candle rows classified: accepted {AcceptedCandles}, invalid row shape {InvalidRowShape}, invalid timestamps {InvalidTimestamps}, outside requested dates {OutsideRequestedDateRange}, out of session {OutOfSession}, invalid interval alignment {InvalidIntervalAlignment}, invalid OHLC {InvalidOhlc}, duplicates {DuplicateCandles}, unfinished {UnfinishedCandles}",
                    diagnostics.AcceptedCandles, diagnostics.InvalidRowShape, diagnostics.InvalidTimestamps,
                    diagnostics.OutsideRequestedDateRange, diagnostics.OutOfSession, diagnostics.InvalidIntervalAlignment,
                    diagnostics.InvalidOhlc, diagnostics.DuplicateCandles, diagnostics.UnfinishedCandles);
                return parsed.Candles;
            }
        }
        throw new SmartApiException("RETRY_EXHAUSTED", "SmartAPI candle request exhausted its retry attempts.", true);
    }

    public static HistoricalCandleParseResult ParseCandles(JsonElement root, string symbol, CandleInterval interval,
        DateTimeOffset fromLocal, DateTimeOffset toLocal, DateTimeOffset? receivedUtc = null, NseCalendar? calendar = null)
    {
        if (interval is not CandleInterval.OneMinute and not CandleInterval.FiveMinutes)
            throw new ArgumentOutOfRangeException(nameof(interval), "Only 1-minute and 5-minute candles are supported.");
        if (toLocal < fromLocal) throw new ArgumentException("toLocal must be on or after fromLocal.");
        if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            throw new SmartApiException("INVALID_RESPONSE", "SmartAPI candle response did not contain a data array.");
        var parsed = new List<MarketCandle>(data.GetArrayLength());
        calendar ??= new NseCalendar();
        var cutoff = receivedUtc ?? DateTimeOffset.UtcNow;
        var unfinished = 0;
        var invalidRowShape = 0;
        var invalidTimestamps = 0;
        var outsideRequestedDateRange = 0;
        var outOfSession = 0;
        var invalidIntervalAlignment = 0;
        var invalidOhlc = 0;
        var fromDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(fromLocal, IndiaTimeZone).DateTime);
        var toDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(toLocal, IndiaTimeZone).DateTime);
        var intervalTicks = TimeSpan.FromMinutes((int)interval).Ticks;

        foreach (var row in data.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Array || row.GetArrayLength() != 6)
            {
                invalidRowShape++;
                continue;
            }

            var values = row.EnumerateArray().ToArray();
            if (values[0].ValueKind != JsonValueKind.String ||
                !TryParseProviderTimestamp(values[0].GetString(), out var timestampUtc))
            {
                invalidTimestamps++;
                continue;
            }

            var localTimestamp = TimeZoneInfo.ConvertTime(timestampUtc, IndiaTimeZone);
            var localDate = DateOnly.FromDateTime(localTimestamp.DateTime);
            if (localDate < fromDate || localDate > toDate)
            {
                outsideRequestedDateRange++;
                continue;
            }

            var localTime = localTimestamp.TimeOfDay;
            var sessionStart = TimeZoneInfo.ConvertTime(NseCalendar.Open(localDate), IndiaTimeZone).TimeOfDay;
            var sessionEnd = TimeZoneInfo.ConvertTime(NseCalendar.Close(localDate,symbol), IndiaTimeZone).TimeOfDay;
            if (!calendar.IsTradingDay(localDate) || !NseCalendar.Windows(localDate,symbol).Any(w => timestampUtc >= w.Start && timestampUtc < w.End))
            {
                outOfSession++;
                continue;
            }

            if (!NseCalendar.Contains(timestampUtc,symbol,(int)interval))
            {
                invalidIntervalAlignment++;
                continue;
            }

            try
            {
                if (timestampUtc.AddMinutes((int)interval) > cutoff)
                {
                    unfinished++;
                    continue;
                }
                var open = ReadDecimal(values[1]);
                var high = ReadDecimal(values[2]);
                var low = ReadDecimal(values[3]);
                var close = ReadDecimal(values[4]);
                decimal? volume = values[5].ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ? null : ReadDecimal(values[5]);
                if (low <= 0 || (symbol == "BEL" && (volume is null || volume != decimal.Truncate(volume.Value))))
                {
                    invalidOhlc++;
                    continue;
                }
                parsed.Add(new MarketCandle(symbol, interval, timestampUtc, open, high, low, close, volume));
            }
            catch (Exception exception) when (exception is FormatException or InvalidOperationException or ArgumentException or OverflowException)
            {
                invalidOhlc++;
            }
        }

        var groups = parsed.GroupBy(x => x.StartUtc).ToArray();
        var duplicates = groups.Sum(group => group.Count() > 1 ? group.Count() : 0);
        // An ambiguous timestamp must never receive historical quality.
        var accepted = groups.Where(group => group.Count() == 1)
            .Select(group => group.Single()).OrderBy(c => c.StartUtc)
            .Select(c => new MarketCandle(c.Symbol, c.Interval, c.StartUtc, c.Open, c.High, c.Low,
                c.Close, c.Volume, isFinal: true, dataQuality: CandleDataQuality.HistoricalValidated))
            .ToArray();
        return new HistoricalCandleParseResult(accepted, new HistoricalCandleParseDiagnostics(
            accepted.Length, invalidRowShape, invalidTimestamps, outsideRequestedDateRange, outOfSession,
            invalidIntervalAlignment, invalidOhlc, duplicates, unfinished));
    }

    private static bool TryParseProviderTimestamp(string? value, out DateTimeOffset timestampUtc)
    {
        timestampUtc = default;
        if (string.IsNullOrWhiteSpace(value) || value.Length < 16 ||
            !DateOnly.TryParseExact(value[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out _) || value[10] is not ('T' or ' ')) return false;

        var separatorIndex = Math.Max(value.IndexOf('T'), value.IndexOf(' '));
        var hasExplicitOffset = value.EndsWith("Z", StringComparison.OrdinalIgnoreCase) ||
            separatorIndex >= 0 && value.IndexOfAny(['+', '-'], separatorIndex + 1) >= 0;
        if (hasExplicitOffset)
        {
            if (!DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)) return false;
            timestampUtc = parsed.ToUniversalTime();
            return true;
        }

        if (!DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)) return false;
        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        timestampUtc = new DateTimeOffset(unspecified, IndiaTimeZone.GetUtcOffset(unspecified)).ToUniversalTime();
        return true;
    }

    private HttpRequestMessage CreateRequest(SmartApiCandleRequest payload, string jwt)
    {
        var request = new HttpRequestMessage(HttpMethod.Post,
            new Uri(new Uri(options.Value.BaseUrl), "/rest/secure/angelbroking/historical/v1/getCandleData"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        request.Headers.TryAddWithoutValidation("X-PrivateKey", options.Value.ApiKey);
        request.Headers.TryAddWithoutValidation("X-UserType", options.Value.UserType);
        request.Headers.TryAddWithoutValidation("X-SourceID", options.Value.SourceId);
        if (!string.IsNullOrWhiteSpace(options.Value.ClientLocalIp)) request.Headers.TryAddWithoutValidation("X-ClientLocalIP", options.Value.ClientLocalIp);
        if (!string.IsNullOrWhiteSpace(options.Value.ClientPublicIp)) request.Headers.TryAddWithoutValidation("X-ClientPublicIP", options.Value.ClientPublicIp);
        if (!string.IsNullOrWhiteSpace(options.Value.MacAddress)) request.Headers.TryAddWithoutValidation("X-MACAddress", options.Value.MacAddress);
        request.Content = System.Net.Http.Json.JsonContent.Create(payload);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return request;
    }

    private static (string? Message, string? ErrorCode) ParseProviderError(
        string body, SmartApiSession session, params string?[] secrets)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if(root.ValueKind!=JsonValueKind.Object)return ("Provider JSON rejection without object fields",null);
            var message = ReadString(root, "message", "error_message", "errorMessage", "description");
            var code = ReadString(root, "errorcode", "error_code", "errorCode", "code");
            var redactionValues = secrets.Append(session.JwtToken).Append(session.RefreshToken).Append(session.FeedToken);
            return (SanitizeProviderText(message, redactionValues), SanitizeProviderText(code, redactionValues));
        }
        catch (JsonException)
        {
            // Do not log arbitrary HTML/text, which may reflect headers or credentials.
            // Preserve only provider phrases actually present in the body.
            foreach(var phrase in new[]{"Access denied because of exceeding access rate","Too many requests","IP not whitelisted","Access denied"})
                if(body.Contains(phrase,StringComparison.OrdinalIgnoreCase))return (phrase,null);
            return ("Provider non-JSON rejection; body omitted", null);
        }
    }

    private static string ResponseKind(string body)
    {
        try{using var parsed=JsonDocument.Parse(body);return "JSON";}
        catch(JsonException){return body.TrimStart().StartsWith('<')?"HTML":"TEXT";}
    }

    private static string? ReadString(JsonElement root, params string[] names)
    {
        foreach (var name in names)
            if (root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
                return value.GetString();
        return null;
    }

    private static string? SanitizeProviderText(string? value, IEnumerable<string?> secrets)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var sanitized = new string(value.Where(c => !char.IsControl(c) || c is '\t').ToArray()).Trim();
        foreach (var secret in secrets.Where(s => !string.IsNullOrEmpty(s)))
            sanitized = sanitized.Replace(secret!, "[REDACTED]", StringComparison.OrdinalIgnoreCase);
        return sanitized.Length <= 500 ? sanitized : sanitized[..500];
    }

    private async Task BackoffAsync(int attempt, CancellationToken cancellationToken)
    {
        await retryDelay.WaitAsync(attempt, cancellationToken);
    }

    private static decimal ReadDecimal(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number when value.TryGetDecimal(out var result) => result,
        JsonValueKind.String when decimal.TryParse(value.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var result) => result,
        _ => throw new FormatException("Invalid decimal value.")
    };

    // 403 indicates entitlement/IP/configuration rejection and must stop promptly.
    private static bool IsTransient(HttpStatusCode status) => status is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests || (int)status >= 500;
    public static bool IsRateLimit(string? code, string? message) =>
        (code?.Contains("RATE_LIMIT", StringComparison.OrdinalIgnoreCase) == true) ||
        (message?.Contains("rate limit", StringComparison.OrdinalIgnoreCase) == true) ||
        (message?.Contains("exceeding access rate", StringComparison.OrdinalIgnoreCase) == true) ||
        (message?.Contains("too many requests", StringComparison.OrdinalIgnoreCase) == true);

    private static readonly TimeZoneInfo IndiaTimeZone = ResolveIndiaTimeZone();

    private static TimeZoneInfo ResolveIndiaTimeZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("India Standard Time"); }
    }
}
