using NseMcpApi;
using Microsoft.EntityFrameworkCore;
using NiftyPrediction.Application;
using NiftyPrediction.Infrastructure;
using NseMcpApi.Hubs;

var builder = WebApplication.CreateBuilder(args);

var profile=ObservationProfile.Bind(builder.Configuration,DateTimeOffset.UtcNow);
builder.Services.AddSingleton(profile);
builder.Services.AddSingleton(new ObservationSignals{Session=profile.Live?profile.Day:null});
builder.Services.AddSingleton<ObservationMonitor>();
builder.Services.AddHostedService(s=>s.GetRequiredService<ObservationMonitor>());
builder.Services.Configure<HostOptions>(o=>o.ShutdownTimeout=TimeSpan.FromMinutes(7));

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("bel-v2",new() { Title="BEL V2 research, movements and recovery", Version="v2" });
    c.DocInclusionPredicate((_,api)=>api.RelativePath?.StartsWith("api/bel/v2/",StringComparison.Ordinal)==true);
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
var archive=builder.Configuration.GetSection(ArchiveOptions.Section).Get<ArchiveOptions>()??new();
archive.Validate(api:true);
builder.Services.AddSingleton(archive);
builder.Services.AddSingleton<ArchiveManifests>();
builder.Services.AddSingleton<IArchiveManifestService>(s=>s.GetRequiredService<ArchiveManifests>());
builder.Services.AddSingleton<ParquetFiles>();
builder.Services.AddSingleton<IParquetArchiveWriter>(s=>s.GetRequiredService<ParquetFiles>());
builder.Services.AddSingleton<IParquetArchiveReader>(s=>s.GetRequiredService<ParquetFiles>());
builder.Services.AddSingleton<BelMarketDataArchiveService>();
builder.Services.AddSingleton<IMarketDataArchive>(s=>s.GetRequiredService<BelMarketDataArchiveService>());
builder.Services.AddSingleton<IMarketDepthArchive>(s=>s.GetRequiredService<BelMarketDataArchiveService>());
builder.Services.AddSingleton<IArchiveHealthService>(s=>s.GetRequiredService<BelMarketDataArchiveService>());
builder.Services.AddSingleton<ArchiveRecoveryService>();
if (archive.Enabled) builder.Services.AddHostedService<ParquetArchiveBackgroundWorker>();
var flowSection=builder.Configuration.GetSection(OrderFlowOptions.Section);
var flowOptions=flowSection.Get<OrderFlowOptions>() ?? new();
flowOptions.Weights=flowSection.GetSection("Weights").Get<decimal[]>() ?? flowOptions.Weights;
flowOptions.RollingWindowsSeconds=flowSection.GetSection("RollingWindowsSeconds").Get<int[]>() ?? flowOptions.RollingWindowsSeconds;
flowOptions.Validate();
builder.Services.AddSingleton(flowOptions);
builder.Services.AddSingleton<IOrderFlowImbalanceCalculator,OrderFlowImbalanceCalculator>();
builder.Services.AddSingleton<IOrderFlowStatisticsService,OrderFlowStatisticsService>();
builder.Services.AddSingleton<BelOrderFlowAccelerationService>();
builder.Services.AddSingleton<IBelOrderFlowService,BelOrderFlowService>();
builder.Services.AddSingleton<IOrderFlowReader>(sp=>sp.GetRequiredService<BelMarketDepthService>());
var liquiditySection=builder.Configuration.GetSection(LiquidityOptions.Section);
var liquidity=liquiditySection.Get<LiquidityOptions>() ?? new();
liquidity.RollingWindowsSeconds=liquiditySection.GetSection("RollingWindowsSeconds").Get<int[]>() ?? liquidity.RollingWindowsSeconds;
liquidity.Validate();
builder.Services.AddSingleton(liquidity);
builder.Services.AddSingleton<ILiquidityCalculator,LiquidityCalculator>();
builder.Services.AddSingleton<ILiquidityStatisticsService,LiquidityStatistics>();
builder.Services.AddSingleton<ILiquidityEventDetector,LiquidityEvents>();
builder.Services.AddSingleton<IBelLiquidityDetectionService,BelLiquidityDetectionService>();
builder.Services.AddSingleton<ILiquidityReader>(sp=>sp.GetRequiredService<BelMarketDepthService>());
if (liquidity.Enabled && liquidity.EnableSignalR && flowOptions.Enabled && depthOptions.Enabled)
    builder.Services.AddHostedService<BelLiquidityPublisher>();
if (flowOptions.Enabled && flowOptions.EnableSignalR && depthOptions.Enabled)
    builder.Services.AddHostedService<BelOrderFlowPublisher>();
builder.Services.AddSingleton<IBelMarketDepthService>(sp=>sp.GetRequiredService<BelMarketDepthService>());
if(depthOptions.Enabled)
{
    builder.Services.AddHostedService(sp=>sp.GetRequiredService<BelMarketDepthService>());
    if(depthOptions.EnableSignalR) builder.Services.AddHostedService<BelDepthPublisher>();
}
builder.Services.AddHttpClient<SmartApiAuthenticationService>();
builder.Services.AddSingleton<ISmartApiSessionProvider>(sp => sp.GetRequiredService<SmartApiAuthenticationService>());
builder.Services.AddHttpClient<SmartApiInstrumentResolver>();
var derivatives=builder.Configuration.GetSection("BelV2:Derivatives").Get<DerivativeOptions>()??new();
derivatives.Validate();
builder.Services.AddSingleton(derivatives);
builder.Services.AddSingleton<IBelDerivativeInstrumentResolver,BelDerivativeInstrumentResolver>();
builder.Services.AddSingleton<IBelFuturesService,BelFuturesService>();
builder.Services.AddSingleton<IBelOptionsChainService,BelOptionsChainService>();
builder.Services.AddSingleton<BelProviderGreeks>();
builder.Services.AddSingleton<BelDerivativesService>();
if(derivatives.Enabled)
{
    builder.Services.AddHostedService(s=>s.GetRequiredService<BelDerivativesService>());
    if(derivatives.EnableSignalR) builder.Services.AddHostedService<BelDerivativesPublisher>();
}
var features=builder.Configuration.GetSection("BelV2:Features").Get<FeatureOptions>()??new();
builder.Services.AddSingleton(features);
builder.Services.AddScoped<BelV2FeatureService>();
builder.Services.AddScoped<NseMcpApi.Controllers.BelV3ReplayService>();
builder.Services.AddSingleton(builder.Configuration.GetSection("BelV3:Microstructure").Get<BelMicrostructureFeatureOptions>()??new());
builder.Services.AddSingleton<BelMicrostructureFeatureService>();
builder.Services.AddScoped<NseMcpApi.Controllers.BelMinuteReplayService>();
builder.Services.AddSingleton<BelMinuteLiveWorker>();
builder.Services.AddHostedService(sp=>sp.GetRequiredService<BelMinuteLiveWorker>());
builder.Services.AddSingleton<BelFeaturePublisher>();
builder.Services.AddHttpClient<BelSignalDecisionService>(client=>
{
    client.BaseAddress=new Uri("http://127.0.0.1:8193/");
    client.Timeout=TimeSpan.FromSeconds(5);
}).ConfigurePrimaryHttpMessageHandler(()=>new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false});
builder.Services.AddSingleton<BelDecisionWorker>();
builder.Services.AddHostedService(sp=>sp.GetRequiredService<BelDecisionWorker>());
builder.Services.AddHttpClient<BelV3ResearchService>(client=>
{
    client.BaseAddress=new Uri("http://127.0.0.1:8193/");
    client.Timeout=TimeSpan.FromSeconds(5);
}).ConfigurePrimaryHttpMessageHandler(()=>new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false});
builder.Services.AddSingleton<BelV3DecisionWorker>();
builder.Services.AddHostedService(sp=>sp.GetRequiredService<BelV3DecisionWorker>());
builder.Services.AddScoped<BelGapRecovery>();
var traps=builder.Configuration.GetSection("BelV2:Traps").Get<TrapOptions>()??new();
traps.Validate();
builder.Services.AddSingleton(traps);
builder.Services.AddSingleton<BelTrapPublisher>();
var recovery=builder.Configuration.GetSection("BelV2:Recovery").Get<RecoveryOptions>()??new();
recovery.Validate();
builder.Services.AddSingleton(recovery);
builder.Services.AddSingleton<BelBaseFormationService>();
builder.Services.AddSingleton<BelRecoveryPublisher>();
var movements=builder.Configuration.GetSection("BelV2:Movements").Get<MovementOptions>()??new();
movements.Validate();
builder.Services.AddSingleton(movements);
builder.Services.AddSingleton<BelSuddenFallCalculator>();
builder.Services.AddSingleton<BelSuddenRiseCalculator>();
builder.Services.AddScoped<BelMovementService>();
builder.Services.AddSingleton<BelMovementPublisher>();
var regime=builder.Configuration.GetSection("BelV2:MarketRegime").Get<MarketRegimeOptions>()??new();
regime.Validate();
builder.Services.AddSingleton(regime);
builder.Services.AddSingleton<BelMarketRegimeCalculator>();
builder.Services.AddScoped<BelMarketRegimeService>();
builder.Services.AddSingleton<BelRegimePublisher>();
if(profile.Live && regime.Enabled && regime.Live)
    builder.Services.AddHostedService(sp=>sp.GetRequiredService<BelRegimePublisher>());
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
    if (profile.Live && builder.Configuration.GetValue("Bel:PaperTradingEnabled", false))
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
    if(profile.Live)
    {
        builder.Services.AddSingleton<BelObservationSchedule>();
        builder.Services.AddHostedService(s=>s.GetRequiredService<BelObservationSchedule>());
    }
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
    var checkpointPath = builder.Configuration["MarketData:HistoricalCheckpointPath"];
    if (string.IsNullOrWhiteSpace(checkpointPath))
        checkpointPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NiftyPrediction", "historical-checkpoints");
    builder.Services.AddSingleton<IHistoricalCheckpointStore>(_ => new FileHistoricalCheckpointStore(checkpointPath));
    var rawArchivePath = builder.Configuration["MarketData:HistoricalRawArchivePath"];
    if (string.IsNullOrWhiteSpace(rawArchivePath))
        rawArchivePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NiftyPrediction", "historical-raw");
    builder.Services.AddSingleton<IHistoricalRawResponseArchive>(_ => new FileHistoricalRawResponseArchive(rawArchivePath));
    builder.Services.AddScoped<HistoricalCandleBackfillService>();
    var syncOptions=builder.Configuration.GetSection("MarketData:Sync").Get<MarketSyncOptions>()??new();
    builder.Services.AddSingleton(syncOptions);
    builder.Services.AddSingleton<IMarketSyncStore>(_=>new FileMarketSyncStore(
        builder.Configuration["MarketData:Sync:Path"]??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NiftyPrediction","market-sync")));
    builder.Services.AddScoped<MarketSyncPlanner>();
    builder.Services.AddSingleton<MarketSyncWorker>();
    builder.Services.AddHostedService(s=>s.GetRequiredService<MarketSyncWorker>());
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
if(builder.Configuration["BelGap:Day"] is {} gapDay)
{
    if(profile.Live || !DateOnly.TryParseExact(gapDay,"yyyy-MM-dd",out var day))
        throw new ArgumentException("Use Historical mode and ISO trading date");
    using var scope=app.Services.CreateScope();
    var tool=scope.ServiceProvider.GetRequiredService<BelGapRecovery>();
    try
    {
        var result=await tool.Run(day,args.Contains("--BelGap:Apply=true"),CancellationToken.None);
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(result));
    }
    catch(Exception ex)
    {
        Console.Error.WriteLine("BEL gap operation stopped. "+ex.GetType().Name);
        Environment.ExitCode=2;
    }
    return;
}
if(builder.Configuration.GetValue<bool>("Observation:BindingOnly"))
{
    var smart=app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<SmartApiOptions>>().Value;
    if(!profile.Live || !smart.LiveCollectorEnabled || profile.Depth!=depthOptions.Enabled ||
       profile.Depth!=flowOptions.Enabled || profile.Depth!=liquidity.Enabled ||
       profile.Archive!=archive.Enabled || derivatives.Enabled!=(profile.Futures||profile.Options) ||
       derivatives.EnableGreeks) throw new InvalidOperationException("Observation binding mismatch");
    var prospective=builder.Configuration.GetValue<bool>("Observation:Prospective");
    if(builder.Configuration.GetValue<bool>("Observation:V3Prospective") &&
        !app.Services.GetRequiredService<BelV3DecisionWorker>().Enabled) throw new InvalidOperationException("Missing V3 research pipeline");
    if(prospective && !(features.Enabled && features.Live && features.Archive && movements.Enabled && movements.Live &&
        regime.Enabled && regime.Live && traps.Enabled && traps.Live && recovery.Enabled && recovery.Live &&
        builder.Configuration.GetValue<bool>("BelV2:Decisions:Observe"))) throw new InvalidOperationException("Missing research pipeline");
    Console.WriteLine($"Binding only. Depth={profile.Depth}, NFO={derivatives.Enabled}, archive={archive.Enabled}, prospective={prospective}, reserved={6+(derivatives.Enabled?derivatives.MaximumLegs:0)}. No host started.");
    return;
}
if(profile.Live || builder.Configuration.GetValue<bool>("Observation:CheckOnly"))
{
    try { await profile.VerifyAsync(app.Services); }
    catch(Exception ex)
    {
        Console.Error.WriteLine("Preflight failed. Verify SQL, secrets, session, storage and provider configuration. "+ex.GetType().Name);
        Environment.ExitCode=2;
        return;
    }
    if(builder.Configuration.GetValue<bool>("Observation:CheckOnly")) return;
}
app.MapGet("/api/bel/v2/system/status",(ObservationMonitor monitor)=>monitor.Status);
app.MapGet("/api/bel/v3/observation/status",(BelV3DecisionWorker worker)=>worker.Stats);
app.MapGet("/api/bel/v3/observation/latest",(BelV3DecisionWorker worker)=>worker.Latest);
app.MapGet("/api/bel/v3/minute-research/observation/status",(BelMinuteLiveWorker worker)=>worker.Stats);
app.MapGet("/api/bel/v3/minute-research/observation/latest",(BelMinuteLiveWorker worker)=>worker.Latest);
app.MapGet("/api/bel/v3/review",async (BelV3ResearchService service,CancellationToken ct)=>
    await service.Review(ct) is {} review ? Results.Ok(review):Results.StatusCode(503));
if(app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c=>c.SwaggerEndpoint("/swagger/bel-v2/swagger.json","BEL V2 research, movements and recovery"));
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
