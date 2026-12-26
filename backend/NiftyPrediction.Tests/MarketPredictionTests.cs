using System.Net;
using System.Text;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;

namespace NiftyPrediction.Tests;

public sealed class MarketPredictionTests
{
    [Fact]
    public async Task PredictionServicePostsOnlyCompletedStoredCandlesToMockInference()
    {
        var handler = new CaptureHandler();
        var service = CreateService(handler, Bars().Append(Bar(57)).Append(Bar(76)).Reverse().ToArray());
        var response = await service.PredictLatestAsync("NIFTY", CancellationToken.None, Cutoff);
        Assert.Contains("UP", response);
        using var json = System.Text.Json.JsonDocument.Parse(handler.RequestBody);
        var root = json.RootElement;
        Assert.Equal(Cutoff, root.GetProperty("asOfUtc").GetDateTimeOffset());
        Assert.Equal("V1", root.GetProperty("modelVersion").GetString());
        var bars = root.GetProperty("candles");
        Assert.Equal(57, bars.GetArrayLength());
        Assert.Equal(Open, bars[0].GetProperty("timestampUtc").GetDateTimeOffset());
        Assert.Equal(Cutoff.AddMinutes(-5), bars[56].GetProperty("timestampUtc").GetDateTimeOffset());
        Assert.Equal(4, bars[0].GetProperty("dataQuality").GetInt32());
        Assert.Contains("\"volume\":null", handler.RequestBody);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("sparse")]
    [InlineData("unfinished")]
    [InlineData("duplicate")]
    [InlineData("gap")]
    [InlineData("outside")]
    [InlineData("short")]
    public async Task InvalidSequencesNeverReachPython(string problem)
    {
        var bars = Bars();
        switch (problem)
        {
            case "unknown": bars[5] = Bar(5, CandleDataQuality.Unknown); break;
            case "sparse": bars[5] = Bar(5, CandleDataQuality.Sparse); break;
            case "unfinished": bars[5] = Bar(5, final: false); break;
            case "duplicate": bars[5] = bars[4]; break;
            case "gap": bars = bars.Where((_, i) => i != 5).ToArray(); break;
            case "outside": bars[0] = Bar(-1); break;
            case "short": bars = bars[..49]; break;
        }
        var handler = new CaptureHandler();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService(handler, bars).PredictLatestAsync("NIFTY", default, Cutoff));
        Assert.Empty(handler.RequestBody);
    }

    [Theory]
    [InlineData(49, false)]
    [InlineData(50, true)]
    [InlineData(74, true)]
    [InlineData(75, false)]
    public async Task WindowUsesLatestCompletedStart(int count, bool allowed)
    {
        var service = CreateService(new CaptureHandler(), Enumerable.Range(0, count)
            .Select(i => Bar(i, i % 2 == 0 ? CandleDataQuality.Observed : CandleDataQuality.Complete)).ToArray());
        var task = service.PredictLatestAsync("NIFTY", default, Open.AddMinutes(count * 5));
        if (allowed) await task;
        else await Assert.ThrowsAsync<InvalidOperationException>(() => task);
    }

    [Fact]
    public async Task PredictionServiceRejectsInvalidProbabilityResponse()
    {
        var service = CreateService(new CaptureHandler(
            "{\"status\":\"available\",\"prediction\":\"UP\",\"probabilities\":{\"DOWN\":0.2,\"SIDEWAYS\":0.2,\"UP\":0.2},\"modelVersion\":\"V1\",\"modelHash\":\"" + new string('a', 64) + "\",\"timestampUtc\":\"2026-12-25T09:50:00Z\"}"));
        await Assert.ThrowsAsync<HttpRequestException>(() => service.PredictLatestAsync("NIFTY", CancellationToken.None));
    }

    [Fact]
    public async Task PredictionServicePropagatesPythonTimeout()
    {
        var service = CreateService(new CaptureHandler(throwTimeout: true));
        await Assert.ThrowsAsync<TaskCanceledException>(() => service.PredictLatestAsync("NIFTY", CancellationToken.None));
    }

    [Fact]
    public async Task LiveRequiresLatestLiveBarAndIgnoresFormingBar()
    {
        var handler = new CaptureHandler();
        var bars = Bars().Append(Bar(57, final: false)).ToArray();
        var service = new PythonMarketPredictionService(new HttpClient(handler) { BaseAddress = new Uri("http://python") },
            new StubCandleRepository(bars), new FixedTimeProvider(Cutoff));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.PredictLatestAsync("NIFTY", default));
        Assert.Empty(handler.RequestBody);
        bars[56] = Bar(56, CandleDataQuality.Complete);
        await service.PredictLatestAsync("NIFTY", default);
        Assert.DoesNotContain("08:30:00", handler.RequestBody);
        Assert.Contains("08:25:00", handler.RequestBody);
    }

    private static readonly DateTimeOffset Open = DateTimeOffset.Parse("2026-12-24T03:45:00Z");
    private static readonly DateTimeOffset Cutoff = Open.AddMinutes(57 * 5);
    private static MarketCandle Bar(int i, CandleDataQuality quality = CandleDataQuality.HistoricalValidated,
        bool final = true) => new("NIFTY", CandleInterval.FiveMinutes, Open.AddMinutes(i * 5),
            100, 101, 99, 100, null, final, quality, quality == CandleDataQuality.Complete ? 10 : 0);
    private static MarketCandle[] Bars() => Enumerable.Range(0, 57).Select(i => Bar(i)).ToArray();

    private static PythonMarketPredictionService CreateService(CaptureHandler handler, MarketCandle[]? bars = null)
        {
        var now = bars == null ? Cutoff : Cutoff.AddDays(1);
        if (bars == null)
        {
            bars = Bars();
            bars[^1] = Bar(56, CandleDataQuality.Complete);
        }
        return new(new HttpClient(handler) { BaseAddress = new Uri("http://python") },
            new StubCandleRepository(bars), new FixedTimeProvider(now));
    }

    private sealed class StubCandleRepository(IReadOnlyList<MarketCandle> candles) : IMarketCandleRepository
    {
        public Task<IReadOnlyList<MarketCandle>> GetAsync(string symbol, CandleInterval interval,
            DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken) =>
            Task.FromResult(candles);
        public Task<MarketCandle?> GetLatestAsync(string symbol, CandleInterval interval,
            CancellationToken cancellationToken) => Task.FromResult(candles.LastOrDefault());
        public Task<CandleUpsertResult> UpsertAsync(IReadOnlyCollection<MarketCandle> values,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class CaptureHandler(string? responseBody = null, bool throwTimeout = false) : HttpMessageHandler
    {
        public string RequestBody { get; private set; } = string.Empty;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (throwTimeout) throw new TaskCanceledException("Mock timeout.");
            RequestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseBody ?? "{\"status\":\"available\",\"prediction\":\"UP\",\"probabilities\":{\"DOWN\":0.1,\"SIDEWAYS\":0.2,\"UP\":0.7},\"modelVersion\":\"V1\",\"modelHash\":\"" + new string('a', 64) + "\",\"timestampUtc\":\"2026-12-25T09:50:00Z\"}",
                    Encoding.UTF8, "application/json")
            };
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
