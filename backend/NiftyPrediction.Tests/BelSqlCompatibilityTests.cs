using System.Data.Common;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;
using NseMcpApi.Controllers;
using Xunit.Abstractions;

namespace NiftyPrediction.Tests;

public sealed class BelSqlCompatibilityTests(ITestOutputHelper output)
{
    // Explicit opt-in. The instance name is not a connection string. Windows authentication only.
    private const string ServerKey="BEL_READONLY_SQL_INSTANCE";
    private sealed class SqlFactAttribute : FactAttribute
    {
        public SqlFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ServerKey)))
                Skip="Set BEL_READONLY_SQL_INSTANCE to run read-only SQL Server tests.";
        }
    }

    private static MarketDataDbContext Context(DbCommandInterceptor? diagnostics=null)
    {
        var connection = new SqlConnectionStringBuilder {
            DataSource=Environment.GetEnvironmentVariable(ServerKey) ?? "unused",
            InitialCatalog="NiftyMarketData", IntegratedSecurity=true, TrustServerCertificate=true,
            ConnectTimeout=8, ApplicationIntent=ApplicationIntent.ReadOnly
        };
        var options=new DbContextOptionsBuilder<MarketDataDbContext>().UseSqlServer(connection.ConnectionString);
        if(diagnostics!=null) options.AddInterceptors(diagnostics);
        return new(options.Options);
    }

    private static BelPaperJournal Journal(MarketDataDbContext db) =>
        new(db,null!,NullLogger<BelPaperJournal>.Instance);

    private static BelPaperController Controller(IServiceProvider services) => new() {
        ControllerContext=new ControllerContext { HttpContext=new DefaultHttpContext { RequestServices=services } }
    };

    private static void CheckDialect(string sql)
    {
        Assert.DoesNotMatch(@"(?i)\b(OFFSET|FETCH|OPENJSON|STRING_AGG|JSON_VALUE|THROW|DATEFROMPARTS)\b|CREATE\s+OR\s+ALTER|DROP\s+\w+\s+IF\s+EXISTS",sql);
    }

    [Fact]
    public void SqlServerProviderBaseline()
    {
        using var db=Context();
        var journal=Journal(db);
        var old=db.BelPaperSignals.AsNoTracking().OrderByDescending(x=>x.TimestampUtc)
            .ThenByDescending(x=>x.Id).Skip(5).Take(2).ToQueryString();
        Assert.Contains("OFFSET",old);
        Assert.Contains("FETCH NEXT",old);
        var page=journal.Page(5,2).ToQueryString();
        output.WriteLine(page);
        Assert.Contains("ROW_NUMBER()",page);
        Assert.Contains("ranked.rn > @",page);
        Assert.Contains("ranked.rn <= @",page);
        Assert.Contains("TOP(",journal.Page(0,2).ToQueryString());
        Assert.Contains("TOP(",journal.Signals.Take(1).ToQueryString());
        foreach(var q in new[]{page,journal.Page(0,2).ToQueryString(),journal.Signals.Take(1).ToQueryString(),
            journal.Signals.ToQueryString(),db.BelPaperSignals.Where(s=>s.FinishedUtc==null)
            .OrderBy(s=>s.TimestampUtc).ThenBy(s=>s.Id).Take(375).ToQueryString()})
            CheckDialect(q);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Theory]
    [InlineData(-1,1)]
    [InlineData(0,0)]
    [InlineData(0,501)]
    public async Task InvalidPageRejectedBeforeQuery(int skip,int take)
    {
        Assert.IsType<BadRequestObjectResult>(await new BelPaperController().Signals(default,take,skip));
    }

    private sealed class OfflineConnection : DbConnectionInterceptor
    {
        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(DbConnection connection,
            ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken=default)
            => ValueTask.FromResult(InterceptionResult.Suppress());
    }

    private sealed class CapturedSql : Exception;
    private sealed class OfflineCommands : DbCommandInterceptor
    {
        public string Sql { get; private set; } = "";
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken=default)
        {
            Sql=command.CommandText;
            throw new CapturedSql();
        }
    }

    [Fact]
    public async Task GenerateJournalWriteShapesOfflineWithoutOpeningAConnection()
    {
        var capture=new OfflineCommands();
        using var db=new MarketDataDbContext(new DbContextOptionsBuilder<MarketDataDbContext>()
            .UseSqlServer("Server=unused;Database=Offline;Integrated Security=True")
            .AddInterceptors(new OfflineConnection(),capture).Options);
        db.Database.AutoTransactionBehavior=AutoTransactionBehavior.Never;
        var signal=new BelPaperSignal {SignalType="NO_TRADE",Inputs=JsonSerializer.Deserialize<PaperInputs>("{}")!};
        db.BelPaperSignals.Add(signal);
        async Task Check(string verb)
        {
            var error=await Record.ExceptionAsync(()=>db.SaveChangesAsync());
            Assert.IsType<CapturedSql>(error?.GetBaseException());
            Assert.Contains(verb,capture.Sql);
            CheckDialect(capture.Sql);
            output.WriteLine(capture.Sql);
        }
        await Check("INSERT INTO [BelPaperSignals]");
        db.Entry(signal).State=EntityState.Unchanged;
        signal.Revision++;
        signal.Reason="Fixture";
        await Check("UPDATE [BelPaperSignals]");
        Assert.Contains("AND [Revision]",capture.Sql);
    }

    // SQL-backed fixture: change only the missing table source. All ranking, ordering,
    // TOP, parameter binding, JSON materialization and controller logic run unchanged.
    // Six finalized timestamps produce two distinct IDs each. Nothing is inserted.
    private sealed class ReadProbe(bool project=false) : DbCommandInterceptor
    {
        private const string Source = """
            (SELECT CONVERT(uniqueidentifier,CONVERT(binary(16),c.Id*2+d.side)) AS Id,
                    c.Symbol, N'fixture' AS ModelVersion,
                    CASE d.side WHEN 0 THEN N'EARLY_FALL_WARNING' ELSE N'STRONG_FALL_WARNING' END AS SignalType,
                    c.StartUtc AS TimestampUtc, c.StartUtc AS RecordedUtc, @inputs AS Inputs,
                    c.StartUtc AS EntryUtc, CONVERT(decimal(20,8),c.[Close]) AS EntryPrice,
                    CASE d.side WHEN 0 THEN N'WON' ELSE N'LOST' END AS [Status],
                    CAST(NULL AS nvarchar(max)) AS Reason, DATEADD(minute,10,c.StartUtc) AS FinishedUtc,
                    CAST(NULL AS nvarchar(max)) AS After3, CAST(NULL AS nvarchar(max)) AS After5,
                    CASE d.side WHEN 0 THEN @win ELSE @loss END AS After10,
                    CONVERT(decimal(20,12),0) AS MaxAdverse, CONVERT(decimal(20,12),0) AS MaxFavorable,
                    1 AS Revision
             FROM (SELECT TOP (6) Id,Symbol,StartUtc,[Close] FROM dbo.MarketCandles
                   WHERE Symbol=N'BEL' AND [Interval]=1 AND IsFinal=1 ORDER BY StartUtc,Id) AS c
             CROSS JOIN (SELECT 0 AS side UNION ALL SELECT 1) AS d)
            """;

        public readonly List<string> Commands=[];
        public readonly List<int> Errors=[];
        public override Task CommandFailedAsync(DbCommand command,CommandErrorEventData eventData,
            CancellationToken ct=default)
        {
            if(eventData.Exception is SqlException error)
                Errors.Add(error.Number);
            return Task.CompletedTask;
        }
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData,InterceptionResult<DbDataReader> result,CancellationToken ct=default)
        {
            CheckDialect(command.CommandText);
            Assert.StartsWith("SELECT",command.CommandText.TrimStart());
            Commands.Add(command.CommandText);
            if(project && command.CommandText.Contains("[BelPaperSignals]"))
            {
                command.CommandText=command.CommandText.Replace("[BelPaperSignals]",Source);
                command.Parameters.Add(new SqlParameter("@inputs","{\"Nifty\":\"Flat\",\"BankNifty\":\"Flat\",\"NiftyPse\":\"Flat\"}"));
                command.Parameters.Add(new SqlParameter("@win","{\"Minutes\":10,\"Return\":0.01}"));
                command.Parameters.Add(new SqlParameter("@loss","{\"Minutes\":10,\"Return\":-0.01}"));
            }
            return ValueTask.FromResult(result);
        }
    }

    [SqlFact]
    public async Task RealServerRanksPagesWithTiesAndLatest()
    {
        using var db=Context(new ReadProbe(true));
        using var services=new ServiceCollection().AddSingleton(Journal(db)).BuildServiceProvider();
        var api=Controller(services);
        async Task<List<BelPaperSignal>> Page(int skip,int take=5) =>
            Assert.IsType<List<BelPaperSignal>>(Assert.IsType<OkObjectResult>(await api.Signals(default,take,skip)).Value);
        var first=await Page(0);
        var second=await Page(5);
        var last=await Page(10);
        Assert.Equal(5,first.Count);
        Assert.Equal(5,second.Count);
        Assert.Equal(2,last.Count);
        Assert.Empty(await Page(12));
        Assert.Empty(await Page(int.MaxValue,500));
        var all=first.Concat(second).Concat(last).ToList();
        Assert.Equal(12,all.Select(x=>x.Id).Distinct().Count());
        Assert.Equal(first[^1].TimestampUtc,second[0].TimestampUtc);
        Assert.Equal((await Page(0,12)).Select(x=>x.Id),all.Select(x=>x.Id));
        Assert.Equal(second.Select(x=>x.Id),(await Page(5)).Select(x=>x.Id));
        var latest=Assert.IsType<BelPaperSignal>(Assert.IsType<OkObjectResult>(await api.Latest(default)).Value);
        Assert.Equal(first[0].Id,latest.Id);
        Assert.Equal(all.OrderByDescending(x=>x.TimestampUtc).ThenByDescending(x=>new System.Data.SqlTypes.SqlGuid(x.Id))
            .Select(x=>x.Id),all.Select(x=>x.Id));
    }

    [SqlFact]
    public async Task RealServerMaterializesInputsAndMarksForReports()
    {
        using var db=Context(new ReadProbe(true));
        using var services=new ServiceCollection().AddSingleton(Journal(db)).BuildServiceProvider();
        var api=Controller(services);
        static JsonElement Body(IActionResult result) =>
            JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(result).Value,new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var metrics=Body(await api.Performance(default)).GetProperty("overall");
        Assert.Equal(6,metrics.GetProperty("wins").GetInt32());
        Assert.Equal(6,metrics.GetProperty("losses").GetInt32());
        Assert.Equal(.5,metrics.GetProperty("precision").GetDouble());
        Assert.Equal(0m,metrics.GetProperty("medianReturn").GetDecimal());
        var coverage=Body(await api.Coverage(default));
        Assert.Equal(12,coverage.GetProperty("completed").GetInt32());
        Assert.Equal(6,coverage.GetProperty("sessions").EnumerateArray().Sum(d=>d.GetProperty("minutes").GetInt32()));
    }

    [SqlFact]
    public async Task RealRepositoriesRespectDateSymbolAndRiskCutoff()
    {
        var probe=new ReadProbe();
        using var db=Context(probe);
        var repo=new EfMarketCandleRepository(db);
        var start=NseCalendar.Open(new DateOnly(2026,12,24));
        var end=start.AddMinutes(4);
        foreach(var symbol in new[]{"BEL","NIFTY"})
        {
            var bars=await repo.GetAsync(symbol,CandleInterval.OneMinute,start,end,default);
            Assert.Equal(5,bars.Count);
            Assert.All(bars,x=>Assert.Equal(symbol,x.Symbol));
            Assert.Equal(start,bars[0].StartUtc);
            Assert.Equal(end,bars[^1].StartUtc);
            Assert.NotNull(await repo.GetLatestAsync(symbol,CandleInterval.OneMinute,default));
        }
        Assert.Empty(await repo.GetAsync("BEL' OR 1=1 --",CandleInterval.OneMinute,start,end,default));
        var store=new EfPredictionHistoryStore(db);
        Assert.Empty(await store.ReadRiskAsync(start,start.AddHours(7),default));
        await store.ReadAsync(10,end,default);
        await new EfMarketCollectionStatusStore(db).GetAsync(default);
        await new EfLiveCollectorStatusStore(db).GetLiveAsync(default);
        Assert.Contains(probe.Commands,q=>q.Contains("TOP("));
    }

    [SqlFact]
    public async Task UnmodifiedJournalQueriesReturnSanitizedErrorsUntilSchemaExists()
    {
        var probe=new ReadProbe();
        using var db=Context(probe);
        using var services=new ServiceCollection().AddSingleton(Journal(db)).BuildServiceProvider();
        var api=Controller(services);
        var exists=await db.Database.SqlQuery<int>(
            $"SELECT COUNT(*) AS [Value] FROM sys.tables WHERE name=N'BelPaperSignals' AND schema_id=SCHEMA_ID(N'dbo')").SingleAsync();
        foreach(var action in new Func<Task<IActionResult>>[]{
            ()=>api.Signals(default),()=>api.Signals(default,2,5),()=>api.Latest(default),
            ()=>api.Performance(default),()=>api.Coverage(default)})
        {
            var result=await action();
            if(exists==0)
            {
                var error=Assert.IsType<ObjectResult>(result);
                Assert.Equal(503,error.StatusCode);
                Assert.Equal("Paper journal unavailable. Check database and migration.",error.Value);
            }
            else Assert.True(result is OkObjectResult or NoContentResult);
        }
        Assert.Contains(probe.Commands,q=>q.Contains("ROW_NUMBER()"));
        if(exists==0) Assert.Equal(Enumerable.Repeat(208,5),probe.Errors);
        foreach(var sql in probe.Commands) output.WriteLine(sql);
    }
}
