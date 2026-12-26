using Microsoft.EntityFrameworkCore;
using NiftyPrediction.Application;
using NiftyPrediction.Infrastructure;
using NseMcpApi.Hubs;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("bel-v2",new() { Title="BEL V2 research depth", Version="v2" });
    c.DocInclusionPredicate((_,api)=>api.RelativePath?.StartsWith("api/bel/v2/order-book",StringComparison.Ordinal)==true);
    c.SupportNonNullableReferenceTypes();
});
builder.Services.AddSignalR();
builder.Services.AddSingleton<SessionCoverageMonitor>();
builder.Services.AddSingleton<PredictionEvaluation>();
builder.Services.AddSingleton<SignalRMarketRealtimePublisher>();
builder.Services.AddSingleton<IMarketRealtimePublisher>(sp => sp.GetRequiredService<SignalRMarketRealtimePublisher>());
builder.Services.AddSingleton<IPredictionPublisher>(sp => sp.GetRequiredService<SignalRMarketRealtimePublisher>());
builder.Services.AddSingleton<IMarketWebSocketConnectionFactory, ClientWebSocketConnectionFactory>();

builder.Services.AddHttpClient<NseMcpClient>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(60);
});

builder.Services.AddOptions<MarketDataProviderOptions>()
    .BindConfiguration(MarketDataProviderOptions.SectionName);
builder.Services.AddOptions<SmartApiOptions>()
    .Bind(builder.Configuration.GetSection(SmartApiOptions.LegacySectionName))
    .Bind(builder.Configuration.GetSection(SmartApiOptions.SectionName))
    .PostConfigure(options => SmartApiOptionsConfiguration.ApplyNetworkAddressCompatibility(
        options, key => builder.Configuration[key]));
builder.Services.AddSingleton(TimeProvider.System);
var holidays = builder.Configuration.GetSection("Nse:Holidays").Get<string[]>() ?? [];
builder.Services.AddSingleton(new NseCalendar(holidays.Select(value =>
    DateOnly.ParseExact(value, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture))));
var section=builder.Configuration.GetSection(MarketDepthOptions.Section);
var depthOptions=section.Get<MarketDepthOptions>() ?? new();
// ConfigurationBinder appends to initialized arrays. Replace them with the exact configured values.
depthOptions.Weights=section.GetSection("Weights").Get<decimal[]>() ?? depthOptions.Weights;
depthOptions.RollingWindowsSeconds=section.GetSection("RollingWindowsSeconds").Get<int[]>() ?? depthOptions.RollingWindowsSeconds;
depthOptions.Validate();
builder.Services.AddSingleton(depthOptions);
builder.Services.AddSingleton<IMarketDepthSnapshotStore,InMemoryMarketDepthSnapshotStore>();
builder.Services.AddSingleton<IOrderBookImbalanceCalculator,OrderBookImbalanceCalculator>();
builder.Services.AddSingleton<BelMarketDepthStatisticsService>();
builder.Services.AddSingleton<BelMarketDepthService>();
builder.Services.AddSingleton<IBelMarketDepthService>(sp=>sp.GetRequiredService<BelMarketDepthService>());
if(depthOptions.Enabled)
{
    builder.Services.AddHostedService(sp=>sp.GetRequiredService<BelMarketDepthService>());
    if(depthOptions.EnableSignalR) builder.Services.AddHostedService<BelDepthPublisher>();
}
builder.Services.AddHttpClient<SmartApiAuthenticationService>();
builder.Services.AddSingleton<ISmartApiSessionProvider>(sp => sp.GetRequiredService<SmartApiAuthenticationService>());
builder.Services.AddHttpClient<SmartApiInstrumentResolver>();
builder.Services.AddHttpClient<BelUniverse>();
builder.Services.AddTransient<IInstrumentResolver>(sp => sp.GetRequiredService<SmartApiInstrumentResolver>());
builder.Services.AddSingleton<IHistoricalRequestRateLimiter, HistoricalRequestRateLimiter>();
builder.Services.AddSingleton<IRetryDelay, ExponentialBackoffDelay>();
builder.Services.AddHttpClient<SmartApiHistoricalCandleClient>();
builder.Services.AddScoped<IHistoricalCandleSource>(sp => sp.GetRequiredService<SmartApiHistoricalCandleClient>());

var marketConnection = builder.Configuration.GetConnectionString("MarketData");
if (!string.IsNullOrWhiteSpace(marketConnection))
{
    builder.Services.AddScoped<EfPredictionHistoryStore>();
    builder.Services.AddScoped<IPredictionHistoryStore>(sp=>sp.GetRequiredService<EfPredictionHistoryStore>());
    builder.Services.AddScoped<IBelRiskReader>(sp=>sp.GetRequiredService<EfPredictionHistoryStore>());
    var warning = builder.Configuration.GetSection("Bel:EarlyWarning").Get<BelEarlyWarningOptions>() ?? new();
    warning.Validate();
    builder.Services.AddSingleton(warning);
    builder.Services.AddScoped<BelEarlyWarningService>();
    builder.Services.AddScoped<BelPaperJournal>();
    builder.Services.AddSingleton<IBelPaperPublisher>(sp=>sp.GetRequiredService<SignalRMarketRealtimePublisher>());
    if (builder.Configuration.GetValue("Bel:PaperTradingEnabled", false))
    {
        builder.Services.AddSingleton<BelPaperQueue>();
        builder.Services.AddHostedService<BelPaperWorker>();
    }
    builder.Services.AddHttpClient<IBelMinuteModel, BelMinuteModel>(client =>
    {
        client.BaseAddress = new Uri(builder.Configuration["MLInference:BelMinuteBaseUrl"] ?? "http://127.0.0.1:8190/");
        client.Timeout = TimeSpan.FromSeconds(30);
    });
    builder.Services.AddSingleton<IBelWarningPublisher>(sp=>sp.GetRequiredService<SignalRMarketRealtimePublisher>());
    builder.Services.AddScoped<PredictionRecorder>();
    builder.Services.AddSingleton<IBelPublisher>(sp => sp.GetRequiredService<SignalRMarketRealtimePublisher>());
    builder.Services.AddScoped<BelRecorder>();
    var pressure = builder.Configuration.GetSection("Bel:Pressure").Get<BelPressureOptions>() ?? new();
    pressure.Validate();
    builder.Services.AddSingleton(pressure);
    builder.Services.AddScoped<BelPressureService>();
    builder.Services.AddSingleton<IBelPressurePublisher>(sp => sp.GetRequiredService<SignalRMarketRealtimePublisher>());
    builder.Services.AddHttpClient<IBelPredictionService, BelPredictionService>(client =>
    {
        client.BaseAddress = new Uri(builder.Configuration["MLInference:BelBaseUrl"] ?? "http://127.0.0.1:8188/");
        client.Timeout = TimeSpan.FromSeconds(30);
    });
    builder.Services.AddHttpClient<IMarketPredictionService, PythonMarketPredictionService>(client =>
    {
        var baseUrl = builder.Configuration["MLInference:BaseUrl"] ?? "http://127.0.0.1:8000";
        client.BaseAddress = new Uri(baseUrl, UriKind.Absolute);
        client.Timeout = TimeSpan.FromSeconds(30);
    });
    builder.Services.AddDbContext<NiftyPrediction.Infrastructure.MarketDataDbContext>(options =>
        options.UseSqlServer(marketConnection));
    builder.Services.AddScoped<NiftyPrediction.Application.IMarketCandleRepository,
        NiftyPrediction.Infrastructure.EfMarketCandleRepository>();
    builder.Services.AddScoped<IMarketCollectionStatusStore, EfMarketCollectionStatusStore>();
    builder.Services.AddScoped<HistoricalCandleBackfillService>();
    builder.Services.AddScoped<ILiveCollectorStatusStore, EfLiveCollectorStatusStore>();
    builder.Services.AddSingleton<LiveCandlePersistence>();
    builder.Services.AddSingleton<PredictionSchedule>();
    if (builder.Configuration.GetValue("SmartApi:HostedCollectorEnabled", true))
        builder.Services.AddHostedService<AutomaticPredictionService>();
    if (builder.Configuration.GetValue("SmartApi:HostedCollectorEnabled", true) &&
        builder.Configuration.GetValue("Bel:LiveEnabled", false))
        builder.Services.AddHostedService<BelLiveCollector>();
    builder.Services.AddConfiguredSmartApiHostedCollector(
        builder.Configuration["SmartApi:HostedCollectorEnabled"]);
}

var app = builder.Build();
if(app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c=>c.SwaggerEndpoint("/swagger/bel-v2/swagger.json","BEL V2 research depth"));
}

// Configure the HTTP request pipeline.

app.UseHttpsRedirection();

app.UseAuthorization();

app.Use(async (context, next) =>
{
    try { await next(context); }
    catch (Microsoft.Data.SqlClient.SqlException ex) when (ex.Number == 208 &&
        context.Request.Path.StartsWithSegments("/api/prediction") && !context.Response.HasStarted)
    {
        await Results.Problem("Prediction storage is unavailable. Check the pending PredictionHistory migration.",
            statusCode: 503).ExecuteAsync(context);
    }
});

app.MapControllers();
app.MapHub<MarketHub>("/hubs/market");

app.Run();
