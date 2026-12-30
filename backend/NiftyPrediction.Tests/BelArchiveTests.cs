using System.Diagnostics;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;

namespace NiftyPrediction.Tests;

public sealed partial class BelDepthTests
{
    private sealed class Harness : IDisposable
    {
        public readonly ArchiveOptions Options;
        public readonly ParquetFiles Files;
        public readonly ArchiveManifests Store;
        public readonly BelMarketDataArchiveService Archive;
        public readonly ArchiveRecoveryService Recovery;
        public readonly ParquetArchiveBackgroundWorker Worker;

        public Harness(ArchiveOptions? o=null)
        {
            Options=o??Temporary();
            Options.Validate();
            Store=new(Options);
            Files=new(Options);
            Archive=new(Options,Store);
            Recovery=new(Store,Files,Archive);
            Worker=new(Options,Archive,Store,Files,Recovery);
        }
        public void Dispose()=>Worker.Dispose();
        public async Task Write(params MarketDepthSnapshot[] books)
        {
            await Worker.StartAsync(default);
            foreach(var b in books) await Archive.AppendAsync(b,default);
            await Worker.StopAsync(default);
        }
    }

    private static ArchiveOptions Temporary()=>new(){Enabled=true,CaptureMode="synthetic",
        RootPath=Path.Combine(Path.GetTempPath(),"bel-5a-tests",Guid.NewGuid().ToString("N"))};

    [Fact]
    public async Task AuctionArchiveDoesNotCreateContinuousDepthRows()
    {
        using var h=new Harness();
        var at=NseCalendar.Close(new(2026,12,30)).AddMinutes(2);
        await h.Worker.StartAsync(default);
        Assert.True(h.Archive.TryAppend(new(null,null,null,null,null,[],at,Regime:new("cash_auction_observations",
            at,at,"UNVERIFIED_AUCTION_FIELDS","SmartAPI","auction",new {Phase="AUCTION"},"INDICATIVE_AND_MATCHED_FIELDS_UNVERIFIED"))));
        await h.Worker.StopAsync(default);
        var (folder,manifest)=Assert.Single(h.Store.Scan());
        Assert.Equal("cash_auction_observations",manifest.Dataset);
        Assert.Equal("BEL-CASH-OBS-1",manifest.FeatureVersion);
        var part=Assert.Single(manifest.Files);
        Assert.IsType<RegimeRow>(Assert.Single(await h.Files.ReadAsync(folder,manifest,part,default)));
    }

    [Theory]
    [InlineData("Snappy")]
    [InlineData("Zstd")]
    public async Task ParquetRoundTrip(string compression)
    {
        var o=Temporary();
        o.Compression=compression;
        o.MaxRowsPerFile=1;
        using var h=new Harness(o);
        var q=Quote(0) with {ReceivedTimestampUtc=T.AddTicks(7),LastTradedQuantity=null};
        await h.Write(q,Quote(1));
        Assert.Equal(2,h.Archive.Health().Written);
        var m=h.Store.Scan().Single(x=>x.Manifest.Dataset=="market_depth");
        Assert.Equal(2,m.Manifest.Files.Count);
        var rows=await h.Files.ReadAsync(m.Directory,m.Manifest,m.Manifest.Files[0],default);
        var b=ArchiveMapping.ToBook(Assert.IsType<DepthRow>(Assert.Single(rows)));
        Assert.Equal(q.ReceivedTimestampUtc,b.ReceivedTimestampUtc);
        Assert.Equal(q.BidLevels,b.BidLevels);
        Assert.Equal(q.AskLevels,b.AskLevels);
        Assert.Null(b.LastTradedQuantity);
        Assert.False(Directory.Exists(Path.Combine(o.RootPath,"live")));
    }

    [Fact]
    public async Task ArchiveFooterAndChecksum()
    {
        using var h=new Harness();
        var dir=h.Options.RootPath;
        Directory.CreateDirectory(dir);
        var row=ArchiveMapping.Rows(new(new(Quote(0),null,null,null,null,[],T),"a",null,"s"),h.Options,"s").Single();
        var p=await h.Files.WriteAsync(dir,"part-"+Guid.NewGuid().ToString("N")+".parquet",[row],default);
        Assert.True(p.UncompressedBytes>0);
    }

    [Fact]
    public async Task SameRowsCodecComparison()
    {
        var o=Temporary();
        var dir=Path.Combine(o.RootPath,"synthetic");
        Directory.CreateDirectory(dir);
        var rows=Enumerable.Range(0,5000).Select(i=>{
            var q=Quote(i,100+i%17,150+i%7);
            return ArchiveMapping.Rows(new(new(q,null,null,null,null,[],q.ReceivedTimestampUtc),
                Guid.NewGuid().ToString("N"),null,"segment"),o,"codec").Single();
        }).ToArray();
        foreach(string codec in new[]{"Snappy","Zstd"})
        {
            o.Compression=codec;
            var files=new ParquetFiles(o);
            using var p=Process.GetCurrentProcess();
            for(int i=0;i<3;i++)
            {
                var cpu=p.TotalProcessorTime;
                var watch=Stopwatch.StartNew();
                var part=await files.WriteAsync(dir,"part-"+Guid.NewGuid().ToString("N")+".parquet",rows,default);
                watch.Stop();
                _output.WriteLine($"CODEC {codec} {i} {part.FileSize} bytes {watch.Elapsed.TotalMilliseconds:F2} ms {(p.TotalProcessorTime-cpu).TotalMilliseconds:F2} cpuMs");
            }
        }
    }

    [Fact]
    public async Task ReplayIsolatedArchiveAndValidateHash()
    {
        using var h=new Harness();
        var clock=new Clock();
        var events=new LiquidityEvents(Liquid,h.Options);
        var engine=new BelLiquidityDetectionService(Liquid,FlowOptions,new LiquidityCalculator(Liquid,Defaults),
            new LiquidityStatistics(Liquid),events,clock);
        var flow=Engine(FlowOptions);
        await h.Worker.StartAsync(default);
        for(int i=0;i<50;i++)
        {
            var q=Quote(i,i<24?100000:1000) with {ExchangeTimestampUtc=T.AddMilliseconds(i*250),
                ReceivedTimestampUtc=T.AddMilliseconds(i*250)};
            clock.Now=q.ReceivedTimestampUtc;
            var obi=Calc.Calculate(q);
            flow.Accept(q);
            engine.Accept(q,obi,flow.Current);
            Assert.True(h.Archive.TryAppend(new(q,obi,flow.Read(Receiving),engine.Current,engine.Coverage,
                engine.DrainChanges(),clock.Now)));
        }
        await h.Worker.StopAsync(default);
        var replay=new ArchiveReplay(h.Store,h.Files);
        var request=new ReplayRequest("BEL",NseCalendar.Date(T));
        var result=await replay.RunAsync(request);
        Assert.Equal(50,result.Snapshots);
        Assert.True(result.Transitions>0);
        Assert.Equal(0,result.Mismatches);
        var sub=await replay.RunAsync(request with {FromTime=T.AddSeconds(8),ToTime=T.AddSeconds(9)});
        Assert.Equal(5,sub.Snapshots);
        Assert.Equal(0,sub.Mismatches);
        var entry=h.Store.Scan().First(x=>x.Manifest.Dataset=="market_depth");
        var path=Path.Combine(entry.Directory,entry.Manifest.Files[0].FileName);
        var bytes=File.ReadAllBytes(path);
        bytes[40]^=1;
        File.WriteAllBytes(path,bytes);
        await Assert.ThrowsAsync<InvalidDataException>(()=>replay.RunAsync(request with {ValidateOnly=true}));
    }

    [Fact]
    public async Task IncompleteFileRemainsForInvestigation()
    {
        using var h=new Harness();
        await h.Write(Quote(0));
        var entry=h.Store.Scan().First(x=>x.Manifest.Dataset=="market_depth");
        var path=Path.Combine(entry.Directory,"part-unknown.partial");
        File.WriteAllBytes(path,[1,2]);
        await h.Recovery.VerifyAsync(default);
        Assert.True(File.Exists(path));
        Assert.Equal("INCOMPLETE",h.Store.Load(Path.Combine(entry.Directory,"manifest.json")).CompletionStatus);
    }

    [Fact]
    public async Task ArchiveRestartAndTruncation()
    {
        using var h=new Harness();
        await h.Write(Quote(0));
        var (dir,m)=h.Store.Scan().Single(x=>x.Manifest.Dataset=="market_depth");
        var part=Assert.Single(m.Files);
        m.Files.Clear();
        h.Store.Save(dir,m);
        using var next=new Harness(h.Options);
        await next.Recovery.VerifyAsync(default);
        var file=Path.Combine(dir,"manifest.json");
        Assert.Single(next.Store.Load(file).Files);
        Assert.Equal("INCOMPLETE",next.Store.Load(file).CompletionStatus);
        await next.Recovery.VerifyAsync(default);
        Assert.Single(next.Store.Load(file).Files);
        File.WriteAllBytes(Path.Combine(dir,part.FileName),[0,1,2]);
        await next.Recovery.VerifyAsync(default);
        Assert.Equal("CORRUPTED",next.Store.Load(file).CompletionStatus);
    }

    [Fact]
    public async Task ArchiveOverflowAndDiskStop()
    {
        var o=Temporary();
        o.ChannelCapacity=1;
        o.MinimumFreeDiskGB=100000;
        using var h=new Harness(o);
        await h.Archive.AppendAsync(Quote(0),default);
        Assert.False(h.Archive.TryAppend(new(Quote(1),null,null,null,null,[],T.AddSeconds(1))));
        await h.Worker.StartAsync(default);
        await h.Worker.StopAsync(default);
        var s=h.Archive.Health();
        Assert.Equal("DEGRADED",s.WriterStatus);
        Assert.Equal(1,s.Dropped);
        Assert.Equal(1,s.Failed);
        Assert.Equal(0,s.Pending);
        Assert.NotEmpty(s.MissingRanges);
    }

    [Fact]
    public async Task ArchiveIsolationAndWriteFailure()
    {
        var o=Temporary();
        Assert.Throws<InvalidOperationException>(()=>o.Validate(true));
        o.RootPath=Path.Combine(o.RootPath,"..","escape");
        Assert.Throws<InvalidOperationException>(()=>o.Validate());
        o=Temporary();
        Directory.CreateDirectory(Path.GetDirectoryName(o.RootPath)!);
        File.WriteAllText(o.RootPath,"fixture");
        using var h=new Harness(o);
        await h.Archive.AppendAsync(Quote(0),default);
        await h.Worker.StartAsync(default);
        await h.Worker.StopAsync(default);
        Assert.Equal(1,h.Archive.Health().Failed);
    }

    [Fact]
    public async Task ArchiveDateAndDuplicate()
    {
        using var h=new Harness();
        await h.Write(Quote(0),Quote(0),Quote(86400));
        var sessions=h.Archive.Sessions().Where(m=>m.Dataset=="market_depth").ToArray();
        Assert.Equal(2,sessions.Length);
        Assert.Equal(2,sessions.Sum(m=>m.Rows));
        Assert.Equal(1,sessions.Sum(m=>m.Duplicates));
    }
}
