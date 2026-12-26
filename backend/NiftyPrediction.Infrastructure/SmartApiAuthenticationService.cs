using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace NiftyPrediction.Infrastructure;

public sealed class SmartApiAuthenticationService(
    HttpClient http,
    IOptions<SmartApiOptions> options,
    TimeProvider timeProvider,
    ILogger<SmartApiAuthenticationService> logger) : ISmartApiSessionProvider
{
    private readonly SmartApiOptions _options = options.Value;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private SmartApiSession? _session;

    public void Invalidate(SmartApiSession session)
    {
        if (ReferenceEquals(_session, session))
            _session = new SmartApiSession(session.JwtToken, session.RefreshToken, session.FeedToken, timeProvider.GetUtcNow());
    }

    public async Task<SmartApiSession> GetValidSessionAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var now = timeProvider.GetUtcNow();
            if (_session is not null && _session.ExpiresAtUtc > now.AddMinutes(2)) return _session;

            if (_session is not null && !string.IsNullOrWhiteSpace(_session.RefreshToken))
            {
                try
                {
                    _session = await RefreshAsync(_session, cancellationToken);
                    logger.LogInformation("SmartAPI JWT refreshed; expires at {ExpiresAtUtc}", _session.ExpiresAtUtc);
                    return _session;
                }
                catch (SmartApiException exception) when (!exception.IsTransient)
                {
                    logger.LogWarning("SmartAPI token refresh rejected with code {ErrorCode}; attempting configured login", exception.Code);
                }
            }

            _session = await LoginAsync(cancellationToken);
            logger.LogInformation("SmartAPI authentication completed; expires at {ExpiresAtUtc}", _session.ExpiresAtUtc);
            return _session;
        }
        finally { _gate.Release(); }
    }

    private async Task<SmartApiSession> LoginAsync(CancellationToken cancellationToken)
    {
        ValidateCredentials();
        var totp = string.IsNullOrWhiteSpace(_options.TotpSecret)
            ? _options.Totp
            : TotpCodeGenerator.Generate(_options.TotpSecret, timeProvider.GetUtcNow());
        var payload = new { clientcode = _options.ClientCode, password = _options.Pin, totp };
        using var request = CreateRequest(HttpMethod.Post, "/rest/auth/angelbroking/user/v1/loginByPassword", payload);
        using var response = await SendAsync(request, cancellationToken);
        using var document = await ParseSuccessAsync(response, "login", cancellationToken);
        return ReadSession(document.RootElement, null);
    }

    private async Task<SmartApiSession> RefreshAsync(SmartApiSession current, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Post, "/rest/auth/angelbroking/jwt/v1/generateTokens",
            new { refreshToken = current.RefreshToken }, current.JwtToken);
        using var response = await SendAsync(request, cancellationToken);
        using var document = await ParseSuccessAsync(response, "refresh", cancellationToken);
        return ReadSession(document.RootElement, current);
    }

    private SmartApiSession ReadSession(JsonElement root, SmartApiSession? previous)
    {
        if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
            throw new SmartApiException("INVALID_RESPONSE", "SmartAPI authentication response did not contain token data.");
        var jwt = ReadString(data, "jwtToken") ?? ReadString(data, "jwt_token");
        var refresh = ReadString(data, "refreshToken") ?? ReadString(data, "refresh_token");
        var feed = ReadString(data, "feedToken") ?? ReadString(data, "feed_token");
        if (string.IsNullOrWhiteSpace(jwt)) throw new SmartApiException("INVALID_RESPONSE", "SmartAPI response did not contain a JWT.");
        refresh ??= previous?.RefreshToken;
        feed ??= previous?.FeedToken;
        if (string.IsNullOrWhiteSpace(refresh) || string.IsNullOrWhiteSpace(feed))
            throw new SmartApiException("INVALID_RESPONSE", "SmartAPI response did not contain refresh and feed tokens.");
        return new SmartApiSession(jwt, refresh, feed, ReadExpiry(jwt, timeProvider.GetUtcNow()));
    }

    private async Task<JsonDocument> ParseSuccessAsync(HttpResponseMessage response, string operation, CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode)
            throw new SmartApiException("HTTP_ERROR", $"SmartAPI {operation} failed (HTTP {(int)response.StatusCode}).",
                IsTransient(response.StatusCode), (int)response.StatusCode);
        JsonDocument document;
        try { document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken); }
        catch (JsonException) { throw new SmartApiException("INVALID_RESPONSE", $"SmartAPI {operation} returned invalid JSON."); }
        if (!document.RootElement.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.True)
        {
            var errorCode = document.RootElement.TryGetProperty("errorcode", out var error) ? error.GetString() : null;
            document.Dispose();
            throw new SmartApiException(string.IsNullOrWhiteSpace(errorCode) ? "AUTH_REJECTED" : errorCode,
                $"SmartAPI {operation} was rejected.", IsTransient(response.StatusCode), (int)response.StatusCode);
        }
        return document;
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string path, object body, string? authorizationJwt = null)
    {
        var request = new HttpRequestMessage(method, new Uri(new Uri(_options.BaseUrl), path));
        request.Headers.Accept.ParseAdd("application/json");
        if (!string.IsNullOrWhiteSpace(authorizationJwt))
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", authorizationJwt);
        request.Headers.TryAddWithoutValidation("X-PrivateKey", _options.ApiKey);
        request.Headers.TryAddWithoutValidation("X-UserType", _options.UserType);
        request.Headers.TryAddWithoutValidation("X-SourceID", _options.SourceId);
        if (!string.IsNullOrWhiteSpace(_options.ClientLocalIp)) request.Headers.TryAddWithoutValidation("X-ClientLocalIP", _options.ClientLocalIp);
        if (!string.IsNullOrWhiteSpace(_options.ClientPublicIp)) request.Headers.TryAddWithoutValidation("X-ClientPublicIP", _options.ClientPublicIp);
        if (!string.IsNullOrWhiteSpace(_options.MacAddress)) request.Headers.TryAddWithoutValidation("X-MACAddress", _options.MacAddress);
        request.Content = JsonContent.Create(body);
        return request;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try { return await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken); }
        catch (HttpRequestException exception)
        {
            logger.LogWarning("SmartAPI authentication transport failure ({ExceptionType})", exception.GetType().Name);
            throw new SmartApiException("TRANSPORT_ERROR", "SmartAPI authentication transport failed.", true);
        }
    }

    private void ValidateCredentials()
    {
        if (new[] { _options.ApiKey, _options.ClientCode, _options.Pin,
                _options.ClientLocalIp, _options.ClientPublicIp, _options.MacAddress }.Any(string.IsNullOrWhiteSpace) ||
            (string.IsNullOrWhiteSpace(_options.Totp) && string.IsNullOrWhiteSpace(_options.TotpSecret)))
            throw new SmartApiException("CONFIGURATION", "SmartAPI API key, client code, PIN, TOTP value or secret, client IP addresses, and MAC address are required.");
    }

    private static DateTimeOffset ReadExpiry(string jwt, DateTimeOffset now)
    {
        try
        {
            var parts = jwt.Split('.');
            if (parts.Length > 1)
            {
                var payload = parts[1].Replace('-', '+').Replace('_', '/');
                payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
                using var document = JsonDocument.Parse(Convert.FromBase64String(payload));
                if (document.RootElement.TryGetProperty("exp", out var exp) && exp.TryGetInt64(out var seconds))
                    return DateTimeOffset.FromUnixTimeSeconds(seconds);
            }
        }
        catch (Exception exception) when (exception is FormatException or JsonException or ArgumentOutOfRangeException) { }
        return now.AddMinutes(30);
    }

    private static string? ReadString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool IsTransient(HttpStatusCode status) => status is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests || (int)status >= 500;
}
