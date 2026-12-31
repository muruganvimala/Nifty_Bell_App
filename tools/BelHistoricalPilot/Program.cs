using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;

// Fixed, explicitly approved pilot. No SQL repository or hosted workers are registered.
if (args.Length != 1 || args[0] is not ("--approved-phase3-pilot" or "--production-plan" or "--approved-phase3-production" or "--approved-phase3a-connectivity" or "--approved-dec31-opening-recovery" or "--approved-dec31-opening-retry" or "--approved-dec31-opening-diagnostic" or "--dec31-network-preflight")) return 2;
var config = new ConfigurationBuilder().SetBasePath(Path.GetFullPath("nifty"))
    .AddJsonFile("appsettings.json").AddJsonFile("appsettings.Development.json", true)
    .AddUserSecrets("5be1f060-b968-4e46-aa16-d43d472b3cdc").AddEnvironmentVariables().Build();
var settings = new SmartApiOptions();
config.GetSection(SmartApiOptions.LegacySectionName).Bind(settings);
config.GetSection(SmartApiOptions.SectionName).Bind(settings);
SmartApiOptionsConfiguration.ApplyNetworkAddressCompatibility(settings, key => config[key]);
var options = Options.Create(settings);
using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(8));
var ct = timeout.Token;
var archiveRoot = config["MarketData:HistoricalRawArchivePath"] ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NiftyPrediction", "historical-raw");
var archive = new FileHistoricalRawResponseArchive(Path.Combine(archiveRoot, "phase3-pilot"));
var auth = new SmartApiAuthenticationService(http, options, TimeProvider.System, NullLogger<SmartApiAuthenticationService>.Instance);
var universe = new BelUniverse(http, options);
var client = new SmartApiHistoricalCandleClient(http, auth, new HistoricalRequestRateLimiter(TimeProvider.System), new ExponentialBackoffDelay(TimeProvider.System), options, NullLogger<SmartApiHistoricalCandleClient>.Instance, new NseCalendar(), archive);
try
{
    if(args[0]=="--dec31-network-preflight")
    {
        var address=(await http.GetStringAsync("https://api.ipify.org",ct)).Trim();
        var apiUri=new Uri(settings.BaseUrl);var checkUri=new Uri("https://api.ipify.org");
        var apiProxy=HttpClient.DefaultProxy.GetProxy(apiUri);var checkProxy=HttpClient.DefaultProxy.GetProxy(checkUri);
        var matches=SmartApiOptionsConfiguration.PublicIpv4MatchesObserved(settings.ClientPublicIp,address);
        var local=System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().SelectMany(n=>n.GetIPProperties().UnicastAddresses).Any(a=>a.Address.ToString()==settings.ClientLocalIp);
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new{HttpStack="DOTNET",ConfiguredPublicIpMatchesObserved=matches,ConfiguredLocalIpMatchesAdapter=local,
            ApiProxyBypassed=HttpClient.DefaultProxy.IsBypassed(apiUri),IpCheckProxyBypassed=HttpClient.DefaultProxy.IsBypassed(checkUri),
            ApiProxySpecified=apiProxy!=null&&apiProxy!=apiUri,IpCheckProxySpecified=checkProxy!=null&&checkProxy!=checkUri,
            ProviderRequests=0,SqlWrites=0,CredentialsPrinted=false}));
        return matches?0:6;
    }
    if (args[0] == "--approved-dec31-opening-recovery") return await OpeningRecovery.Run(config, options, http, archiveRoot, ct);
    if (args[0] is "--approved-dec31-opening-retry" or "--approved-dec31-opening-diagnostic")
        return await OpeningRecovery.Run(config,options,http,archiveRoot,ct,retryApproval:true,diagnosticOnly:args[0].EndsWith("diagnostic"));
    if (args[0] == "--approved-phase3a-connectivity")
    {
        var instrument = await new SmartApiInstrumentResolver(http, options, NullLogger<SmartApiInstrumentResolver>.Instance).ResolveAsync("NIFTY",ct);
        var day = new DateOnly(2025,10,23);
        var expected = HistoricalCandleBackfillService.ExpectedStarts("NIFTY",CandleInterval.FiveMinutes,day,day);
        var range = HistoricalCandleBackfillService.ToProviderRange(expected,CandleInterval.FiveMinutes);
        using var loggerFactory = LoggerFactory.Create(b=>b.AddSimpleConsole(o=>{o.TimestampFormat="yyyy-MM-ddTHH:mm:ss.fffZ ";o.UseUtcTimestamp=true;}));
        var single = new SmartApiHistoricalCandleClient(http,auth,new HistoricalRequestRateLimiter(TimeProvider.System),new ExponentialBackoffDelay(TimeProvider.System),options,loggerFactory.CreateLogger<SmartApiHistoricalCandleClient>(),new NseCalendar(), new FileHistoricalRawResponseArchive(Path.Combine(archiveRoot,"phase3a-connectivity")),1);
        var received = await single.GetAsync(instrument,CandleInterval.FiveMinutes,range.From,range.To,ct);
        Console.WriteLine($"CONNECTIVITY expected={expected.Count} received={received.Count}");
        return received.Count == expected.Count ? 0 : 5;
    }
    if (args[0] != "--approved-phase3-pilot") return await ProductionCollection.RunAsync(args[0]=="--approved-phase3-production",config,options,http,archiveRoot);
    var instruments = (await universe.ResolveAsync(ct)).ToDictionary(x => x.Symbol);
    var requested = new[] { ("BEL", CandleInterval.OneMinute), ("BEL", CandleInterval.FiveMinutes), ("NIFTY", CandleInterval.FiveMinutes), ("BANKNIFTY", CandleInterval.FiveMinutes), ("PSE", CandleInterval.FiveMinutes) };
    foreach (var (symbol, _) in requested) if (!instruments.ContainsKey(symbol)) throw new InvalidDataException("Missing approved instrument.");
    var session = await auth.GetValidSessionAsync(ct);
    Console.WriteLine($"AUTH_OK expiry={session.ExpiresAtUtc:O}");
    foreach (var first in new[] { new DateOnly(2024,2,8), new DateOnly(2025,3,10) })
    foreach (var (symbol, interval) in requested)
    {
        var last = first.AddDays(1);
        var instrument = instruments[symbol];
        var expected = HistoricalCandleBackfillService.ExpectedStarts(symbol,interval,first,last);
        var (from,to) = HistoricalCandleBackfillService.ToProviderRange(expected, interval);
        var bars = await client.GetAsync(instrument, interval, from, to, ct);
        var validated = HistoricalCandleQualityValidator.Validate(symbol,interval,first,last,bars);
        Console.WriteLine($"PILOT {first:yyyy-MM-dd} {symbol} {(int)interval}m token={instrument.Token} expected={expected.Count} parsed={bars.Count} valid={validated.Accepted.Count}");
    }
    return 0;
}
catch (SmartApiException error)
{
    var code = error.ProviderErrorCode ?? error.Code;
    var safeCode = System.Text.RegularExpressions.Regex.IsMatch(code, "^[A-Z]{2}[0-9]{3,6}$") || code is "ACCESS_DENIED" or "HISTORICAL_HTTP_ERROR" or "HTTP_ERROR" ? code : "UNAVAILABLE";
    Console.WriteLine($"PROVIDER_STOP HTTP={error.HttpStatusCode} transient={error.IsTransient} providerCode={safeCode} type=SmartApiException");
    if(args[0].StartsWith("--approved-dec31-"))
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new{error.HttpStatusCode,error.Code,error.ProviderErrorCode,
            SanitizedMessage=error.Message,error.RequestPath,error.SanitizedRequestBody,error.HistoricalDiagnostics}));
    return 3;
}
catch (Exception error)
{
    if(error is Microsoft.Data.SqlClient.SqlException sqlError) Console.WriteLine($"SQL_STOP number={sqlError.Number} state={sqlError.State} class={sqlError.Class}");
    Console.WriteLine($"PILOT_STOP type={error.GetType().Name}");
    return 4;
}
