using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;

namespace NiftyPrediction.Tests;

public sealed class PredictionHistoryTests
{
    private static readonly DateOnly Day = new(2026, 12, 24);
    private static readonly DateTimeOffset Start = NseCalendar.Open(Day).AddMinutes(245);
    private static readonly DateTimeOffset Now = Start.AddMinutes(5).AddSeconds(3);
    private static MarketCandle Bar(DateTimeOffset at, decimal close = 100, bool final = true,
        CandleDataQuality quality = CandleDataQuality.Complete) =>
        new("NIFTY", CandleInterval.FiveMinutes, at, 100, 110, 90, close, null, final, quality, 12);

    private static PredictionHistory Prediction(string prediction = "UP") => new()
    {
        Symbol = "NIFTY", ModelVersion = "V1", ModelHash = new string('a', 64),
        PredictionClass = prediction, DownProbability = 0.1, SidewaysProbability = 0.2, UpProbability = 0.7,
        InputCandleTimeUtc = Start, PredictionTimeUtc = Now, InferenceDurationMs = 42,
        VolumeStatus = "Unavailable", DataQuality = "ValidWithUnavailableIndexVolume"
    };

    [Fact]
    public async Task HistoryPersistsOnceAndPublishesOnlyAfterCommit()
    {
        var options = new DbContextOptionsBuilder<MarketDataDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new MarketDataDbContext(options);
        var index = Assert.Single(db.Model.FindEntityType(typeof(PredictionHistory))!.GetIndexes());
        Assert.True(index.IsUnique);
        Assert.Equal(new[] { "Symbol", "ModelVersion", "InputCandleTimeUtc" }, index.Properties.Select(x => x.Name));
        var history = new EfPredictionHistoryStore(db);
        var publisher = new Publisher();
        var recorder = new PredictionRecorder(history, publisher, NullLogger<PredictionRecorder>.Instance);
        var body = System.Text.Json.JsonSerializer.Serialize(new {
            symbol = "NIFTY", prediction = "UP", status = "available", timestampUtc = Start,
            probabilities = new { DOWN = 0.1, SIDEWAYS = 0.2, UP = 0.7 },
            modelVersion = "V1", modelHash = new string('a', 64), dataQuality = "ValidWithUnavailableIndexVolume",
            volumeStatus = "Unavailable"
        });
        for (int i = 0; i < 2; i++)
            await recorder.RecordAsync(body, Start, Now, null, 42, default);
        Assert.Single(publisher.Ids);
        var row = Assert.Single(await history.ReadAsync(10, null, default));
        Assert.Equal(publisher.Ids[0], row.Id);
        Assert.Equal(42, row.InferenceDurationMs);
        Assert.Equal(0.7, row.UpProbability);
        Assert.Equal("Unavailable", row.VolumeStatus);
        Assert.Empty(await history.ReadAsync(1, Start, default));
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            recorder.RecordAsync(body, Start.AddMinutes(5), Now, null, 42, default));
        await recorder.RecordAsync("""{"status":"unavailable"}""", Start, Now, null, 0, default);
        Assert.Single(publisher.Ids);
    }

    [Fact]
    public async Task ScheduleOnlyQueuesFreshCompletedLiveBarOnce()
    {
        var queue = new PredictionSchedule(new NseCalendar(), new Clock(Now));
        Assert.False(queue.TrySchedule(Bar(Start, final: false)));
        Assert.False(queue.TrySchedule(Bar(Start, quality: CandleDataQuality.Sparse)));
        Assert.False(queue.TrySchedule(Bar(Start, quality: CandleDataQuality.HistoricalValidated)));
        Assert.False(queue.TrySchedule(Bar(Start.AddMinutes(5))));
        Assert.False(queue.TrySchedule(Bar(Start.AddMinutes(-5))));
        Assert.False(queue.TrySchedule(new MarketCandle("NIFTY", CandleInterval.OneMinute,
            Start, 100, 100, 100, 100, null, true, CandleDataQuality.Complete, 3)));
        Assert.True(queue.TrySchedule(Bar(Start)));
        Assert.False(queue.TrySchedule(Bar(Start)));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        await using var reader = queue.ReadAsync(timeout.Token).GetAsyncEnumerator();
        Assert.True(await reader.MoveNextAsync());
        Assert.Equal(Start, reader.Current);
    }

    [Theory]
    [InlineData(-5, false)]
    [InlineData(120, true)]
    [InlineData(125, false)]
    public void ScheduleRespectsV1Window(int minutes, bool expected)
    {
        var queue = new PredictionSchedule(new NseCalendar(), new Clock(Now.AddMinutes(minutes)));
        Assert.Equal(expected, queue.TrySchedule(Bar(Start.AddMinutes(minutes))));
    }

    [Fact]
    public void ConfiguredHolidayAndWeekendBlockAggregationAndPrediction()
    {
        var calendar = new NseCalendar([Day]);
        Assert.False(calendar.IsTradingDay(Day.AddDays(2)));
        Assert.True(calendar.IsTradingDay(Day.AddDays(-1)));
        var minutes = new OneMinuteAggregator(calendar: calendar);
        Assert.True(minutes.Process(new MarketTick("NIFTY", Start, 100, null, "a", 1), Start).OutsideSession);
        Assert.False(new PredictionSchedule(calendar, new Clock(Now)).TrySchedule(Bar(Start)));
        Assert.Equal("NonTradingDay", new SessionCoverageMonitor(calendar).Check(Day, [], Now).State);
    }

    [Fact]
    public void AccuracyUsesExactCloseHorizonsAndExcludesGapsAndFutureOutcomes()
    {
        var evaluation = new PredictionEvaluation(new NseCalendar());
        decimal[] closes = [100, 100.02m, 100, 101, 100, 100, 99];
        var bars = closes.Select((price, i) => Bar(Start.AddMinutes(5 * i), price)).ToArray();
        var end = Now.AddMinutes(30);
        var scores = evaluation.Score([Prediction()], bars, end);
        Assert.Equal(new[] { 5, 15, 30 }, scores.Select(x => x.Minutes));
        Assert.Equal(new[] { 0, 1, 0 }, scores.Select(x => x.Correct));
        Assert.Equal(1, evaluation.Score([Prediction("SIDEWAYS")], bars, end)[0].Correct);
        Assert.Equal(1, evaluation.Score([Prediction("DOWN")], bars, end)[2].Correct);
        Assert.Null(evaluation.Score([Prediction()], bars, Now)[0].Accuracy);
        var missing = evaluation.Score([Prediction()], bars.Where((_, i) => i != 2), end);
        Assert.Equal(new[] { 1, 0, 0 }, missing.Select(x => x.Evaluated));
    }

    [Fact]
    public void RecoveryRequiresActualValidReplacement()
    {
        var coverage = new SessionCoverageMonitor(new NseCalendar());
        var open = NseCalendar.Open(Day);
        var now = open.AddMinutes(10).AddSeconds(3);
        var gap = coverage.Check(Day, [Bar(open)], now);
        Assert.Equal("RecoveryRequired", gap.State);
        Assert.Equal(open.AddMinutes(5), Assert.Single(gap.MissingOrInvalidUtc));
        Assert.Equal("RecoveryRequired", coverage.Check(Day, [Bar(open), Bar(open.AddMinutes(5), final: false)], now).State);
        Assert.Equal("Recovered", coverage.Check(Day, [Bar(open), Bar(open.AddMinutes(5))], now).State);
    }

    [Fact]
    public async Task WorkerLoadsPersistedWindowAndPublishesSavedResult()
    {
        var clock = new Clock(Now);
        var queue = new PredictionSchedule(new NseCalendar(), clock);
        var publisher = new Publisher();
        var services = new ServiceCollection();
        var name = Guid.NewGuid().ToString();
        services.AddDbContext<MarketDataDbContext>(options => options.UseInMemoryDatabase(name));
        services.AddScoped<IMarketPredictionService>(sp =>
        {
            var db = sp.GetRequiredService<MarketDataDbContext>();
            var recorder = new PredictionRecorder(new EfPredictionHistoryStore(db), publisher,
                NullLogger<PredictionRecorder>.Instance);
            return new PythonMarketPredictionService(new HttpClient(new MockPython())
                { BaseAddress = new Uri("http://mock") }, new EfMarketCandleRepository(db), clock, recorder);
        });
        await using var provider = services.BuildServiceProvider();
        await using (var seed = provider.CreateAsyncScope())
        {
            var db = seed.ServiceProvider.GetRequiredService<MarketDataDbContext>();
            db.Candles.AddRange(Enumerable.Range(0, 50).Select(i => Bar(Start.AddMinutes(-5 * i))));
            await db.SaveChangesAsync();
        }
        using var worker = new AutomaticPredictionService(queue, provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<AutomaticPredictionService>.Instance);
        await worker.StartAsync(default);
        try
        {
            Assert.True(queue.TrySchedule(Bar(Start)));
            var id = await publisher.First.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await using var scope = provider.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MarketDataDbContext>();
            var saved = await db.Predictions.SingleAsync();
            Assert.Equal(id, saved.Id);
            Assert.Equal(Start, saved.InputCandleTimeUtc);
            Assert.Equal(Now, saved.PredictionTimeUtc);
            Assert.Null(saved.AsOfUtc);
            Assert.Equal("UP", saved.PredictionClass);
            Assert.All(await db.Candles.ToListAsync(), candle => Assert.Null(candle.Volume));
        }
        finally { await worker.StopAsync(default); }
    }

    private sealed class MockPython : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    status = "available", symbol = "NIFTY", prediction = "UP", timestampUtc = Start,
                    probabilities = new Dictionary<string, double> { ["DOWN"] = .1, ["SIDEWAYS"] = .2, ["UP"] = .7 },
                    modelVersion = "V1", modelHash = new string('a', 64), volumeStatus = "Unavailable",
                    dataQuality = "ValidWithUnavailableIndexVolume"
                })
            });
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class Publisher : IPredictionPublisher
    {
        public TaskCompletionSource<long> First { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public List<long> Ids { get; } = [];
        public Task PublishAsync(PredictionHistory prediction, CancellationToken token)
        {
            Ids.Add(prediction.Id);
            First.TrySetResult(prediction.Id);
            return Task.CompletedTask;
        }
    }
}
