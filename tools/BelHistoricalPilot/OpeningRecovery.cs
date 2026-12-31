using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;

// Explicitly authorized Dec 31 opening recovery. Four single-attempt candle requests only.
internal static class OpeningRecovery
{
    public static async Task<int> Run(IConfiguration config,IOptions<SmartApiOptions> options,HttpClient http,string archiveRoot,CancellationToken ct,bool retryApproval=false,bool diagnosticOnly=false)
    {
        var day=new DateOnly(2026,12,31);
        if(NseCalendar.Date(DateTimeOffset.UtcNow)!=day) throw new InvalidOperationException("Approval is day-specific.");
        var from=NseCalendar.Open(day);
        var end=from.AddMinutes(30);
        if(DateTimeOffset.UtcNow<=end) throw new InvalidOperationException("Completed intervals required.");
        var connection=config.GetConnectionString("MarketData")!;
        var sql=new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connection);
        if(!string.Equals(sql.DataSource,@"DESKTOP-8IQS2SO\SQLEXPRESS123",StringComparison.OrdinalIgnoreCase)||sql.InitialCatalog!="NiftyMarketData") throw new InvalidOperationException("Target mismatch.");
        await using var db=new MarketDataDbContext(new DbContextOptionsBuilder<MarketDataDbContext>().UseSqlServer(connection).Options);
        await db.Database.OpenConnectionAsync(ct);
        await using(var cmd=db.Database.GetDbConnection().CreateCommand())
        {
            cmd.CommandText="SELECT CAST(SERVERPROPERTY('ServerName') AS nvarchar(128)),DB_NAME()";
            await using var reader=await cmd.ExecuteReaderAsync(ct);
            if(!await reader.ReadAsync(ct)||!string.Equals(reader.GetString(0),sql.DataSource,StringComparison.OrdinalIgnoreCase)||reader.GetString(1)!=sql.InitialCatalog)throw new InvalidOperationException("Actual target mismatch.");
        }
        var symbols=new[]{"BEL","NIFTY","BANKNIFTY","PSE"};
        var before=await db.Candles.AsNoTracking().Where(x=>(x.Symbol=="BEL"||x.Symbol=="NIFTY"||x.Symbol=="BANKNIFTY"||x.Symbol=="PSE")&&x.StartUtc>=from&&x.StartUtc<end).OrderBy(x=>x.StartUtc).ToArrayAsync(ct);
        bool Valid(MarketCandle x)=>x.IsFinal&&(x.DataQuality is CandleDataQuality.Observed or CandleDataQuality.Complete or CandleDataQuality.HistoricalValidated)&&x.Low>0&&(x.Symbol!="BEL"||x.Volume>=0);
        if(retryApproval)
        {
            var observed=(await http.GetStringAsync("https://api.ipify.org",ct)).Trim();
            if(!SmartApiOptionsConfiguration.PublicIpv4MatchesObserved(options.Value.ClientPublicIp,observed))
            {
                Console.WriteLine("PREFLIGHT_STOP configuredPublicIpMatchesObserved=false providerRequests=0 SQLWrites=0");
                return 6;
            }
            Console.WriteLine("NETWORK_PREFLIGHT configuredPublicIpMatchesObserved=true registrationRequiresOperatorConfirmation=true");
        }
        var folder=Path.Combine(archiveRoot,retryApproval?"dec31-opening-recovery-approved-retry":"dec31-opening-recovery");Directory.CreateDirectory(folder);
        var ledger=Path.Combine(folder,"committed.json");
        if(File.Exists(ledger)) throw new InvalidOperationException("Recovery already committed. No repeat requests.");
        var resumeDiagnostic=retryApproval&&!diagnosticOnly&&File.Exists(Path.Combine(folder,"diagnostic-success.json"));
        if(retryApproval&&!diagnosticOnly)
        {
            await using var approvalMarker=new FileStream(Path.Combine(folder,"recovery-started.json"),FileMode.CreateNew,FileAccess.Write,FileShare.None);
            await JsonSerializer.SerializeAsync(approvalMarker,new{StartedAtUtc=DateTimeOffset.UtcNow,ResumeDiagnostic=resumeDiagnostic,MaximumRequests=resumeDiagnostic?3:4},cancellationToken:ct);
        }
        if(File.Exists(Path.Combine(folder,"original-projections.json"))&&!resumeDiagnostic)throw new InvalidOperationException("An approved attempt already started. Review its result and obtain separate retry authorization.");
        if(!resumeDiagnostic)await File.WriteAllTextAsync(Path.Combine(folder,"original-projections.json"),JsonSerializer.Serialize(new{CapturedAtUtc=DateTimeOffset.UtcNow,Rows=before}),ct);
        var auth=new SmartApiAuthenticationService(http,options,TimeProvider.System,NullLogger<SmartApiAuthenticationService>.Instance);
        var client=new SmartApiHistoricalCandleClient(http,auth,new HistoricalRequestRateLimiter(TimeProvider.System),new ExponentialBackoffDelay(TimeProvider.System),options,NullLogger<SmartApiHistoricalCandleClient>.Instance,new NseCalendar(),new FileHistoricalRawResponseArchive(folder),1);
        var instruments=(await new BelUniverse(http,options).ResolveAsync(ct)).ToDictionary(x=>x.Symbol);
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new{Configuration="VALIDATED",ApiKey=string.IsNullOrWhiteSpace(options.Value.ApiKey)?"MISSING":"PRESENT",
            ClientCode=string.IsNullOrWhiteSpace(options.Value.ClientCode)?"MISSING":"PRESENT",Pin=string.IsNullOrWhiteSpace(options.Value.Pin)?"MISSING":"PRESENT",
            TotpSecret=string.IsNullOrWhiteSpace(options.Value.TotpSecret)?"MISSING":"PRESENT",ClientLocalIp=string.IsNullOrWhiteSpace(options.Value.ClientLocalIp)?"MISSING":"PRESENT",
            ClientPublicIp=string.IsNullOrWhiteSpace(options.Value.ClientPublicIp)?"MISSING":"PRESENT",MacAddress=string.IsNullOrWhiteSpace(options.Value.MacAddress)?"MISSING":"PRESENT"}));
        List<MarketCandle> candidates=[];
        var requestsThisRun=0;
        foreach(var symbol in symbols)
        {
            var interval=symbol=="BEL"?CandleInterval.OneMinute:CandleInterval.FiveMinutes;
            var localFrom=from.ToOffset(TimeSpan.FromMinutes(330));
            var localTo=end.AddMinutes(-(int)interval).ToOffset(TimeSpan.FromMinutes(330));
            var requested=SmartApiHistoricalCandleClient.BuildRequest(instruments[symbol],interval,localFrom,localTo);
            Console.WriteLine("SANITIZED_REQUEST "+JsonSerializer.Serialize(requested));
            var started=System.Diagnostics.Stopwatch.GetTimestamp();
            IReadOnlyList<MarketCandle> bars;
            if(symbol=="BEL"&&resumeDiagnostic)
            {
                var rawFiles=Directory.GetFiles(Path.Combine(folder,"2026-12-31","BEL","1"),"*.json");
                if(rawFiles.Length!=1)throw new InvalidDataException("Ambiguous diagnostic archive.");
                var raw=JsonSerializer.Deserialize<HistoricalRawResponse>(await File.ReadAllTextAsync(rawFiles[0],ct),new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
                if(raw.Provider!="AngelOneSmartAPI"||raw.EndpointPath!="/rest/secure/angelbroking/historical/v1/getCandleData"||raw.Symbol!="BEL"||raw.Interval!=interval||raw.Exchange!="NSE"||raw.InstrumentToken!=instruments[symbol].Token||raw.RequestedFrom!=localFrom||raw.RequestedTo!=localTo)throw new InvalidDataException("Diagnostic provenance mismatch.");
                var expectedHash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"{raw.Symbol}|{(int)raw.Interval}|{raw.RequestedFrom:O}|{raw.RequestedTo:O}|{raw.RawJson}"))).ToLowerInvariant();
                if(Path.GetFileNameWithoutExtension(rawFiles[0])!=expectedHash)throw new InvalidDataException("Diagnostic archive hash mismatch.");
                using var rawJson=JsonDocument.Parse(raw.RawJson);
                bars=SmartApiHistoricalCandleClient.ParseCandles(rawJson.RootElement,raw.Symbol,raw.Interval,raw.RequestedFrom,raw.RequestedTo,raw.ReceivedAtUtc).Candles;
            }
            else{requestsThisRun++;bars=await client.GetAsync(instruments[symbol],interval,localFrom,localTo,ct);}
            var accepted=bars.Where(x=>x.StartUtc>=from&&x.StartUtc<end&&x.EndTimeUtc<=DateTimeOffset.UtcNow).OrderBy(x=>x.StartUtc).ToArray();
            Console.WriteLine(JsonSerializer.Serialize(new{Symbol=symbol,ExpectedRows=30/(int)interval,ParsedRows=bars.Count,WithinApprovedRange=accepted.Length,
                Earliest=accepted.FirstOrDefault()?.StartUtc,Latest=accepted.LastOrDefault()?.StartUtc}));
            if(accepted.Length!=30/(int)interval||accepted.Where((x,i)=>x.StartUtc!=from.AddMinutes(i*(int)interval)||!Valid(x)).Any())throw new InvalidDataException("Partial or invalid approved response. No SQL changes.");
            candidates.AddRange(accepted);
            Console.WriteLine($"RECOVERY {symbol} {(int)interval}m accepted={accepted.Length}");
            if(symbol=="BEL")
            {
                Console.WriteLine(JsonSerializer.Serialize(new{Authentication=resumeDiagnostic?"NOT_REQUIRED_FOR_ARCHIVE_REUSE":"SUCCESS",HistoricalHttpStatus=200,Instrument=symbol,instruments[symbol].Exchange,instruments[symbol].Token,
                    ReceivedCandles=accepted.Length,DurationMs=System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds,SingleAttempt=true}));
                if(diagnosticOnly)
                {
                    await File.WriteAllTextAsync(Path.Combine(folder,"diagnostic-success.json"),JsonSerializer.Serialize(new{AvailableAtUtc=DateTimeOffset.UtcNow,Received=accepted.Length,SqlWrites=0}),ct);
                    return 0;
                }
            }
        }
        var bel=candidates.Where(x=>x.Symbol=="BEL").ToArray();
        for(var i=0;i<30;i+=5)
        {
            var b=bel.Skip(i).Take(5).ToArray();
            candidates.Add(new("BEL",CandleInterval.FiveMinutes,b[0].StartUtc,b[0].Open,b.Max(x=>x.High),b.Min(x=>x.Low),b[^1].Close,b.Sum(x=>x.Volume),true,CandleDataQuality.HistoricalValidated));
        }
        var available=DateTimeOffset.UtcNow;
        await File.WriteAllTextAsync(Path.Combine(folder,"prepared.json"),JsonSerializer.Serialize(new{AvailableAtUtc=available,Classification="LATE_HISTORICAL_RECOVERY",Before=before,Replacement=candidates}),ct);
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        int inserted=0,repaired=0,skipped=0;
        foreach(var replacement in candidates)
        {
            var existing=await db.Candles.SingleOrDefaultAsync(x=>x.Symbol==replacement.Symbol&&x.Interval==replacement.Interval&&x.StartUtc==replacement.StartUtc,ct);
            if(existing!=null&&Valid(existing)){skipped++;continue;}
            if(existing==null){db.Candles.Add(replacement);inserted++;}
            else
            {
                foreach(var field in new[]{"Open","High","Low","Close","Volume","IsFinal","DataQuality"})
                    db.Entry(existing).Property(field).CurrentValue=db.Entry(replacement).Property(field).CurrentValue;
                repaired++;
            }
        }
        if(inserted+repaired>54||candidates.Count!=54)throw new InvalidDataException("Approval bound exceeded.");
        await db.SaveChangesAsync(ct);
        var after=await db.Candles.AsNoTracking().Where(x=>(x.Symbol=="BEL"||x.Symbol=="NIFTY"||x.Symbol=="BANKNIFTY"||x.Symbol=="PSE")&&x.StartUtc>=from&&x.StartUtc<end).ToArrayAsync(ct);
        if(candidates.Any(c=>!after.Any(x=>x.Symbol==c.Symbol&&x.Interval==c.Interval&&x.StartUtc==c.StartUtc&&Valid(x))))throw new InvalidDataException("Post-write coverage failed.");
        await tx.CommitAsync(ct);
        await File.WriteAllTextAsync(ledger,JsonSerializer.Serialize(new{CommittedUtc=DateTimeOffset.UtcNow,AvailableAtUtc=available,Inserted=inserted,Repaired=repaired,Skipped=skipped,Requests=4,HistoricalRequestsThisRun=requestsThisRun,ArchivedResponsesReused=resumeDiagnostic?1:0,ResearchOnly=true,Decision="NO_TRADE",EarlierPredictions="UNCHANGED_RETROSPECTIVE_ONLY"}),ct);
        Console.WriteLine($"COMMITTED inserted={inserted} repaired={repaired} skipped={skipped} availableAt={available:O}");
        return 0;
    }
}

