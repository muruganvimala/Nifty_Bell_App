using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace NiftyPrediction.Infrastructure;

public enum MarketWebSocketFrameType { Text, Binary, Close }
public sealed record MarketWebSocketFrame(MarketWebSocketFrameType Type, byte[] Payload);

public static class SmartApiWebSocketProtocol
{
    public static string BuildBelDepthSubscription(string token,string correlationId) => JsonSerializer.Serialize(new
    {
        correlationID=correlationId, action=1,
        @params=new {mode=SmartApiMarketDepthParser.Mode,tokenList=new[]{new {exchangeType=1,tokens=new[]{token}}}}
    });

    public static string BuildNiftyLtpSubscription(string token) => JsonSerializer.Serialize(new
    {
        correlationID = Guid.NewGuid().ToString("N")[..10],
        action = 1,
        @params = new { mode = 1, tokenList = new[] { new { exchangeType = 1, tokens = new[] { token } } } }
    });
}

public interface IMarketWebSocketConnection : IAsyncDisposable
{
    WebSocketState State { get; }
    Task ConnectAsync(CancellationToken cancellationToken);
    Task SendTextAsync(string text, CancellationToken cancellationToken);
    Task<MarketWebSocketFrame> ReceiveAsync(CancellationToken cancellationToken);
}

public interface IMarketWebSocketConnectionFactory
{
    IMarketWebSocketConnection Create(SmartApiSession session, string clientCode, string apiKey);
}

public sealed class ClientWebSocketConnectionFactory(IOptions<SmartApiOptions> options) : IMarketWebSocketConnectionFactory
{
    public IMarketWebSocketConnection Create(SmartApiSession session, string clientCode, string apiKey) =>
        new ClientWebSocketConnection(options.Value.WebSocketUrl, session, clientCode, apiKey);
}

internal sealed class ClientWebSocketConnection : IMarketWebSocketConnection
{
    private readonly ClientWebSocket _socket = new();
    // ClientWebSocket permits one active receive per connection. Payloads returned to
    // asynchronous consumers must own their bytes, even across the next receive.
    private readonly byte[] _receiveBuffer = new byte[8192];
    private readonly Uri _uri;
    private readonly SemaphoreSlim _sendGate = new(1, 1);

    public ClientWebSocketConnection(string url, SmartApiSession session, string clientCode, string apiKey)
    {
        _uri = new Uri(url);
        if (_uri.Scheme != "wss") throw new InvalidOperationException("SmartAPI WebSocket must use TLS (wss).");
        _socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
        _socket.Options.SetRequestHeader("Authorization", $"Bearer {session.JwtToken}");
        _socket.Options.SetRequestHeader("x-api-key", apiKey);
        _socket.Options.SetRequestHeader("x-client-code", clientCode);
        _socket.Options.SetRequestHeader("x-feed-token", session.FeedToken);
    }

    public WebSocketState State => _socket.State;
    public Task ConnectAsync(CancellationToken cancellationToken) => _socket.ConnectAsync(_uri, cancellationToken);

    public async Task SendTextAsync(string text, CancellationToken cancellationToken)
    {
        var payload = Encoding.UTF8.GetBytes(text);
        await _sendGate.WaitAsync(cancellationToken);
        try { await _socket.SendAsync(payload, WebSocketMessageType.Text, true, cancellationToken); }
        finally { _sendGate.Release(); }
    }

    public async Task<MarketWebSocketFrame> ReceiveAsync(CancellationToken cancellationToken)
    {
        var result = await _socket.ReceiveAsync(_receiveBuffer.AsMemory(), cancellationToken);
        if (result.MessageType == WebSocketMessageType.Close)
            return new MarketWebSocketFrame(MarketWebSocketFrameType.Close, []);
        var messageType=result.MessageType;
        var type = messageType == WebSocketMessageType.Text ? MarketWebSocketFrameType.Text : MarketWebSocketFrameType.Binary;
        if (result.EndOfMessage)
            return new MarketWebSocketFrame(type, _receiveBuffer.AsSpan(0,result.Count).ToArray());
        using var payload = new MemoryStream();
        payload.Write(_receiveBuffer, 0, result.Count);
        do
        {
            result = await _socket.ReceiveAsync(_receiveBuffer.AsMemory(), cancellationToken);
            if (result.MessageType == WebSocketMessageType.Close)
                return new MarketWebSocketFrame(MarketWebSocketFrameType.Close, []);
            if (messageType != result.MessageType) throw new WebSocketException("WebSocket frame type changed during fragmented message.");
            payload.Write(_receiveBuffer, 0, result.Count);
        } while (!result.EndOfMessage);
        return new MarketWebSocketFrame(type, payload.ToArray());
    }

    public async ValueTask DisposeAsync()
    {
        if (_socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
        {
            try { await _socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "collector shutdown", CancellationToken.None); }
            catch (WebSocketException) { }
        }
        _socket.Dispose();
        _sendGate.Dispose();
    }
}
