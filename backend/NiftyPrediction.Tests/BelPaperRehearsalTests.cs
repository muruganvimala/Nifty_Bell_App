using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;

namespace NiftyPrediction.Tests;

// Deliberately separate from the read-only tests. Requires an explicitly named, restored
// local rehearsal copy. Never use the application's connection string or create a database.
public sealed class BelPaperRehearsalTests
{
    private const string Key="BEL_2B_REHEARSAL_DATABASE";
    private sealed class RehearsalFactAttribute : FactAttribute
    {
        public RehearsalFactAttribute()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(Key)))
                Skip="Requires an authorized isolated BEL 2B rehearsal restore.";
        }
    }

    private sealed class Sink : IBelPaperPublisher
    {
        public Task PublishPaperAsync(BelPaperSignal signal,bool created,CancellationToken ct)=>Task.CompletedTask;
    }

    [RehearsalFact]
    public async Task IsolatedJournalPersistsObservationsAndEvaluatesRestoredBars()
    {
        var name=Environment.GetEnvironmentVariable(Key)!;
        Assert.Matches(new Regex(@"\ANiftyMarketData_BEL2B_[0-9]{8}_[0-9]{6}_[0-9]{3}\z"),name);
        var instance=Environment.GetEnvironmentVariable("BEL_READONLY_SQL_INSTANCE");
        Assert.Equal(Environment.MachineName+@"\SQLEXPRESS123",instance,ignoreCase:true);
        var cs=new SqlConnectionStringBuilder { DataSource=instance,InitialCatalog=name,
            IntegratedSecurity=true,TrustServerCertificate=true,ConnectRetryCount=0 };
        await using var db=new MarketDataDbContext(new DbContextOptionsBuilder<MarketDataDbContext>()
            .UseSqlServer(cs.ConnectionString).Options);
        await db.Database.OpenConnectionAsync();
        var safe=await db.Database.SqlQuery<int>($"""
            SELECT COUNT(*) AS [Value] FROM sys.databases d
            WHERE d.database_id=DB_ID() AND d.name={name} AND @@SERVERNAME={instance}
              AND d.name<>N'NiftyMarketData' AND d.compatibility_level=100
              AND DB_ID(N'NiftyMarketData')<>DB_ID()
              AND EXISTS (SELECT 1 FROM msdb.dbo.restorehistory r
                JOIN msdb.dbo.backupset b ON r.backup_set_id=b.backup_set_id
                WHERE r.destination_database_name=d.name AND b.database_name=N'NiftyMarketData'
                AND b.is_copy_only=1 AND b.has_backup_checksums=1 AND b.name=d.name)
            """).SingleAsync();
        Assert.Equal(1,safe);
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        var journal=new BelPaperJournal(db,new Sink(),NullLogger<BelPaperJournal>.Instance);
        var t=new DateTimeOffset(2026,12,24,6,45,0,TimeSpan.Zero);
        var gap=new DateTimeOffset(2026,12,4,9,45,0,TimeSpan.Zero);
        const decimal price=414.35001234m;
        const string version="REHEARSAL-2B";
        BelPaperSignal Fixture(DateTimeOffset time,string type,string model=version)
        {
            bool open=type=="SUDDEN_FALL_RISK";
            return new BelPaperSignal {
                TimestampUtc=time,RecordedUtc=time.AddTicks(1234567),SignalType=type,ModelVersion=model,
                Status=open?"OPEN":"NO_TRADE",EntryUtc=open?time:null,EntryPrice=open?price:null,
                Inputs=new PaperInputs(price,type,type,7,2,1,7,415,414,415,38,1,2,"Bearish","Flat","Bearish",
                    type=="UNAVAILABLE"?"PartialContext":"Valid",open ? .72 : null,open ? .81 : null,
                    null,null,null,null,null)
            };
        }
        if(!await journal.Signals.AnyAsync())
        {
            var entry=Fixture(t,"SUDDEN_FALL_RISK");
            Assert.True(await journal.InsertAsync(entry,default));
            Assert.False(await journal.InsertAsync(Fixture(t,entry.SignalType),default));
            var duplicate=Fixture(t,entry.SignalType);
            db.Add(duplicate);
            var error=await Assert.ThrowsAsync<DbUpdateException>(()=>db.SaveChangesAsync());
            Assert.True(error.InnerException is SqlException {Number:2601 or 2627});
            db.ChangeTracker.Clear();

            foreach(var row in new[] {
                Fixture(t,"NO_TRADE"),Fixture(t,"NO_TRADE",version+"-ALT"),
                Fixture(t,"UNAVAILABLE"),Fixture(gap,"SUDDEN_FALL_RISK"),
                Fixture(t.AddMinutes(-1),"STRONG_FALL_WARNING"),Fixture(t.AddMinutes(-2),"EARLY_FALL_WARNING"),
                Fixture(t.AddMinutes(-3),"NO_TRADE"),Fixture(t.AddMinutes(-4),"NO_TRADE"),
                Fixture(t.AddMinutes(-5),"UNAVAILABLE") })
                Assert.True(await journal.InsertAsync(row,default));

            db.ChangeTracker.Clear();
            var saved=await journal.Signals.SingleAsync(s=>s.Id==entry.Id);
            Assert.Equal(price,saved.EntryPrice);
            Assert.Equal(TimeSpan.Zero,saved.TimestampUtc.Offset);
            Assert.Equal(t.AddTicks(1234567),saved.RecordedUtc);
            Assert.Equal("OPEN",saved.Status);
            foreach(int minute in new[]{3,5,10})
            {
                db.ChangeTracker.Clear();
                await journal.EvaluateAsync(t.AddMinutes(minute),default);
                var current=await journal.Signals.SingleAsync(s=>s.Id==entry.Id);
                Assert.Equal(414.6m,current.After3!.Price);
                Assert.Equal(minute>=5,current.After5!=null);
                Assert.Equal(minute==10,current.After10!=null);
                Assert.Equal(minute==10?"WON":"OPEN",current.Status);
            }
        }
        db.ChangeTracker.Clear();
        var rows=await journal.Signals.ToArrayAsync();
        Assert.Equal(10,rows.Length);
        Assert.All(rows,r=>Assert.StartsWith(version,r.ModelVersion));
        Assert.Equal(4,rows.Count(r=>r.TimestampUtc==t));
        Assert.Equal(2,rows.Where(r=>r.TimestampUtc==t && r.SignalType=="NO_TRADE").Select(r=>r.ModelVersion).Distinct().Count());
        Assert.All(rows.Where(r=>r.SignalType is "NO_TRADE" or "UNAVAILABLE"),r=>{
            Assert.Null(r.EntryUtc);
            Assert.Null(r.Inputs.TargetAProbability);
            Assert.Null(r.Inputs.TargetBProbability);
            Assert.Equal("NO_TRADE",r.Status);
        });
        var won=Assert.Single(rows.Where(r=>r.Status=="WON"));
        Assert.Equal(price,won.EntryPrice);
        Assert.Equal(.81,won.Inputs.TargetBProbability);
        Assert.Equal(t.AddMinutes(3),won.After3!.TimestampUtc);
        Assert.Equal(t.AddMinutes(5),won.After5!.TimestampUtc);
        Assert.Equal(t.AddMinutes(10),won.After10!.TimestampUtc);
        Assert.Equal(414.45m,won.After5.Price);
        Assert.Equal(414.35m,won.After10.Price);
        Assert.Equal(1-414.35m/price,won.After10.Return);
        Assert.Equal(decimal.Round(414.8m/price-1,12),won.MaxAdverse);
        Assert.Equal(decimal.Round(1-414.2m/price,12),won.MaxFavorable);
        var expired=Assert.Single(rows.Where(r=>r.Status=="EXPIRED"));
        Assert.Equal("Missing or duplicate minute",expired.Reason);
        Assert.Null(expired.After3);
        Assert.Null(expired.After10);
        Assert.Equal(rows.Where(x=>x.SignalType=="NO_TRADE").Skip(1).Take(2).Select(x=>x.Id),
            (await journal.Page(1,2,"no_trade").ToListAsync()).Select(x=>x.Id));
    }
}
