using System.Net;
using System.Text;
using System.Text.Json;

public sealed class NseMcpClient
{
    private const string Endpoint =
        "https://mcp.nseindia.in/bhavcopy/cm/mcp";

    private const string ProtocolVersion = "2025-06-18";

    private readonly HttpClient _http;
    private readonly SemaphoreSlim _sessionLock = new(1, 1);

    private string? _sessionId;
    private int _requestId;
    private bool _initialized;

    public NseMcpClient(HttpClient http)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
    }

    public async Task InitializeAsync(
        CancellationToken cancellationToken = default)
    {
        await _sessionLock.WaitAsync(cancellationToken);

        try
        {
            if (_initialized)
                return;

            var request = new
            {
                jsonrpc = "2.0",
                id = Interlocked.Increment(ref _requestId),
                method = "initialize",
                @params = new
                {
                    protocolVersion = ProtocolVersion,
                    capabilities = new { },
                    clientInfo = new
                    {
                        name = "NseMcpApi",
                        version = "1.0.0"
                    }
                }
            };

            using var result = await SendRequestCoreAsync(
                request, cancellationToken);

            if (result.RootElement.TryGetProperty("error", out var error))
                throw new InvalidOperationException(
                    $"NSE MCP initialize failed: {error}");

            // MCP requires this notification after a successful initialize.
            await SendNotificationCoreAsync(
                new
                {
                    jsonrpc = "2.0",
                    method = "notifications/initialized"
                },
                cancellationToken);

            _initialized = true;
        }
        finally
        {
            _sessionLock.Release();
        }
    }

    public async Task<JsonDocument> ListToolsAsync(
        CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken);

        await _sessionLock.WaitAsync(cancellationToken);
        try
        {
            return await SendRequestCoreAsync(
                new
                {
                    jsonrpc = "2.0",
                    id = Interlocked.Increment(ref _requestId),
                    method = "tools/list",
                    @params = new { }
                },
                cancellationToken);
        }
        finally
        {
            _sessionLock.Release();
        }
    }

    public async Task<JsonDocument> GetIndexHistoryAsync(
        string indexName,
        int months,
        string endDate,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(indexName))
            throw new ArgumentException(
                "Index name is required.", nameof(indexName));

        if (months is < 1 or > 12)
            throw new ArgumentOutOfRangeException(
                nameof(months), "Months must be between 1 and 12.");

        if (!DateOnly.TryParseExact(
                endDate, "yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None,
                out _))
        {
            throw new ArgumentException(
                "End date must use yyyy-MM-dd format.", nameof(endDate));
        }

        await InitializeAsync(cancellationToken);

        await _sessionLock.WaitAsync(cancellationToken);
        try
        {
            return await SendRequestCoreAsync(
                new
                {
                    jsonrpc = "2.0",
                    id = Interlocked.Increment(ref _requestId),
                    method = "tools/call",
                    @params = new
                    {
                        name = "get_index_history",
                        arguments = new
                        {
                            indexName,
                            months,
                            endDate
                        }
                    }
                },
                cancellationToken);
        }
        finally
        {
            _sessionLock.Release();
        }
    }

    private async Task<JsonDocument> SendRequestCoreAsync(
        object request,
        CancellationToken cancellationToken)
    {
        using var response = await SendHttpAsync(
            request, cancellationToken);

        var body = await response.Content.ReadAsStringAsync(
            cancellationToken);

        if (string.IsNullOrWhiteSpace(body))
            throw new InvalidOperationException(
                $"NSE MCP returned an empty response (HTTP {(int)response.StatusCode}).");

        var json = ExtractJsonFromResponse(response, body);

        var document = JsonDocument.Parse(json);

        if (document.RootElement.TryGetProperty("error", out var error))
        {
            var message = error.TryGetProperty("message", out var msg)
                ? msg.GetString()
                : error.ToString();

            document.Dispose();
            throw new InvalidOperationException(
                $"NSE MCP JSON-RPC error: {message}");
        }

        return document;
    }

    private async Task SendNotificationCoreAsync(
        object notification,
        CancellationToken cancellationToken)
    {
        using var response = await SendHttpAsync(
            notification, cancellationToken);

        // Notifications do not have a JSON-RPC response body.
        if (response.StatusCode != HttpStatusCode.Accepted &&
            !response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(
                cancellationToken);

            throw new HttpRequestException(
                $"NSE MCP notification failed: HTTP {(int)response.StatusCode}. {errorBody}");
        }
    }

    private async Task<HttpResponseMessage> SendHttpAsync(
        object payload,
        CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(
            HttpMethod.Post, Endpoint);

        message.Headers.Accept.ParseAdd(
            "application/json, text/event-stream");

        message.Headers.TryAddWithoutValidation(
            "MCP-Protocol-Version", ProtocolVersion);

        if (!string.IsNullOrWhiteSpace(_sessionId))
        {
            message.Headers.TryAddWithoutValidation(
                "MCP-Session-Id", _sessionId);
        }

        message.Content = new StringContent(
            JsonSerializer.Serialize(payload),
            Encoding.UTF8,
            "application/json");

        var response = await _http.SendAsync(
            message,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        if (response.Headers.TryGetValues(
            "MCP-Session-Id", out var values))
        {
            _sessionId = values.FirstOrDefault();
        }

        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(
                cancellationToken);

            response.Dispose();

            throw new HttpRequestException(
                $"NSE MCP HTTP error: {(int)response.StatusCode} " +
                $"{response.ReasonPhrase}. {errorBody}");
        }

        return response;
    }

    private static string ExtractJsonFromResponse(
        HttpResponseMessage response,
        string body)
    {
        var mediaType = response.Content.Headers.ContentType?.MediaType;

        if (!string.Equals(
                mediaType, "text/event-stream",
                StringComparison.OrdinalIgnoreCase))
        {
            return body;
        }

        // SSE can contain multiple events. Return the first event
        // containing a JSON-RPC response (an "id" field).
        var dataLines = new List<string>();
        using var reader = new StringReader(body);

        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            if (line.StartsWith("data:", StringComparison.Ordinal))
            {
                dataLines.Add(line.Substring(5).TrimStart());
            }
            else if (string.IsNullOrWhiteSpace(line) && dataLines.Count > 0)
            {
                var candidate = string.Join("\n", dataLines);
                dataLines.Clear();

                if (IsJsonRpcResponse(candidate))
                    return candidate;
            }
        }

        if (dataLines.Count > 0)
        {
            var candidate = string.Join("\n", dataLines);
            if (IsJsonRpcResponse(candidate))
                return candidate;
        }

        throw new InvalidOperationException(
            "NSE MCP SSE response did not contain a JSON-RPC response event.");
    }

    private static bool IsJsonRpcResponse(string candidate)
    {
        try
        {
            using var doc = JsonDocument.Parse(candidate);
            return doc.RootElement.ValueKind == JsonValueKind.Object &&
                   (doc.RootElement.TryGetProperty("id", out _) ||
                    doc.RootElement.TryGetProperty("error", out _));
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
