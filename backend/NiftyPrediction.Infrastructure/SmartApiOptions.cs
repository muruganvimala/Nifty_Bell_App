namespace NiftyPrediction.Infrastructure;

public sealed class MarketDataProviderOptions
{
    public const string SectionName = "MarketData";

    public string Provider { get; set; } = "AngelOne";
}

public sealed class SmartApiOptions
{
    public const string SectionName = "MarketData:AngelOne";
    public const string LegacySectionName = "SmartApi";
    public string BaseUrl { get; set; } = "https://apiconnect.angelone.in";
    public string WebSocketUrl { get; set; } = "wss://smartapisocket.angelone.in/smart-stream";
    public bool LiveCollectorEnabled { get; set; }
    public int LiveCandleChannelCapacity { get; set; } = 2048;
    public int ReconnectMaximumDelaySeconds { get; set; } = 60;
    public string InstrumentMasterUrl { get; set; } = "https://margincalculator.angelbroking.com/OpenAPI_File/files/OpenAPIScripMaster.json";
    public string ApiKey { get; set; } = string.Empty;
    public string ClientCode { get; set; } = string.Empty;
    public string Pin { get; set; } = string.Empty;
    public string Totp { get; set; } = string.Empty;
    public string TotpSecret { get; set; } = string.Empty;
    public string ClientLocalIp { get; set; } = string.Empty;
    public string ClientPublicIp { get; set; } = string.Empty;
    public string MacAddress { get; set; } = string.Empty;
    public string UserType { get; set; } = "USER";
    public string SourceId { get; set; } = "WEB";
}

public sealed class SmartApiException(
    string code,
    string message,
    bool isTransient = false,
    int? statusCode = null,
    string? providerErrorCode = null,
    string? requestPath = null,
    string? sanitizedRequestBody = null)
    : Exception(message)
{
    public string Code { get; } = code;
    public bool IsTransient { get; } = isTransient;
    public int? HttpStatusCode { get; } = statusCode;
    public string? ProviderErrorCode { get; } = providerErrorCode;
    public string? RequestPath { get; } = requestPath;
    public string? SanitizedRequestBody { get; } = sanitizedRequestBody;
    public HistoricalFailureDiagnostics? HistoricalDiagnostics { get; init; }
}

public sealed record HistoricalFailureDiagnostics(string ResponseKind,string BodySha256,bool ExplicitThrottle,double ElapsedMs);

public sealed class SmartApiSession(string jwtToken, string refreshToken, string feedToken, DateTimeOffset expiresAtUtc)
{
    public string JwtToken { get; } = jwtToken;
    public string RefreshToken { get; } = refreshToken;
    public string FeedToken { get; } = feedToken;
    public DateTimeOffset ExpiresAtUtc { get; } = expiresAtUtc;
    public override string ToString() => $"SmartApiSession(expiresAtUtc={ExpiresAtUtc:O})";
}

public interface ISmartApiSessionProvider
{
    Task<SmartApiSession> GetValidSessionAsync(CancellationToken cancellationToken);
    void Invalidate(SmartApiSession session);
}
