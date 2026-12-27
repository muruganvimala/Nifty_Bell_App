using System.Diagnostics;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;

namespace NiftyPrediction.Tests;

public sealed partial class BelDepthTests
{
    [Theory]
    [InlineData(100,3,false,"Zstd")]
    [InlineData(500,3,false,"Zstd")]
    [InlineData(1000,3,false,"Zstd")]
    [InlineData(100,3,true,"Zstd")]
    [InlineData(500,3,true,"Zstd")]
    [InlineData(1000,3,true,"Zstd")]
    [InlineData(1000,301,true,"Zstd")]
    [InlineData(1000,301,false,"Zstd")]
    [InlineData(1000,10,true,"Snappy")]
    [InlineData(1000,10,true,"Zstd")]
    public async Task ArchiveLoad(int rate,int seconds,bool enabled,string codec)
    {
        bool paced=seconds==3;
        int count=seconds*rate;
        var o=Temporary();
        o.Compression=codec;
        o.Enabled=enabled;
        o.DrainSeconds=180;
        o.FlushIntervalSeconds=300;
        var clock=new Clock();
        var depth=new MarketDepthOptions{Enabled=true};
        using var h=new Harness(o);
        var liquidity=new BelLiquidityDetectionService(Liquid,FlowOptions,new LiquidityCalculator(Liquid,depth),
            new LiquidityStatistics(Liquid),new LiquidityEvents(Liquid,o),clock);
        using var service=new BelMarketDepthService(depth,new(),clock,new InMemoryMarketDepthSnapshotStore(),
            Calc,new(depth),Engine(FlowOptions),liquidity,h.Archive);
        await h.Worker.StartAsync(default);
        await service.StartAsync(default);
        service.Connected("123");
        using var process=Process.GetCurrentProcess();
        var cpu=process.TotalProcessorTime;
        var sw=Stopwatch.StartNew();
        var memory=new List<long>();
        for(int i=0;i<count;i++)
        {
            var at=T.AddMilliseconds((long)i*1000/rate);
            if (paced)
            {
                var delay=TimeSpan.FromSeconds(i/(double)rate)-sw.Elapsed;
                if (delay.TotalMilliseconds>=1) await Task.Delay(delay);
                clock.Now=at;
            }
            else if(i%500==0)
            {
                await WaitFor(()=>service.Read(false).Status.Accepted==i);
                if(seconds>300 && i%50000==0) memory.Add(Environment.WorkingSet/1048576);
                // Only accelerated fixture playback is paced by the test harness.
                using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(2));
                while(h.Archive.Health().Pending>35000) await Task.Delay(10,timeout.Token);
                clock.Now=at.AddMilliseconds(499);
            }
            var frame=Packet(i+1,at);
            Set(frame,149,i*1000L/rate%20000 is >=5000 and <10000?10:1000+i%11);
            Set(frame,249,20+i%7);
            Assert.True(service.TrySubmit(frame,at));
        }
        await WaitFor(()=>service.Read(false).Status.Accepted==count);
        var book=service.Read();
        var flow=service.ReadFlow();
        var liquid=service.ReadLiquidity();
        Assert.Equal(0,book.Status.Dropped+book.Status.ProcessingErrors+liquid.Status.Diagnostics.ProcessingErrors);
        await service.StopAsync(default);
        await h.Worker.StopAsync(default);
        sw.Stop();
        double cpuSeconds=(process.TotalProcessorTime-cpu).TotalSeconds;
        process.Refresh();
        var health=h.Archive.Health();
        var parts=h.Store.Scan().Select(x=>x.Manifest).ToArray();
        var times=h.Worker.WriteMilliseconds.Order().ToArray();
        double P(double p)=>times.Length==0?0:times[(int)Math.Ceiling(times.Length*p)-1];
        var root=Path.GetFileName(o.RootPath);
        _output.WriteLine($"A5-BENCH root={root} rate={rate} n={count} enabled={enabled} codec={codec} wall={sw.Elapsed.TotalSeconds:F3} cpu={cpuSeconds:F2} rss={process.WorkingSet64/1048576d:F1} peak={process.PeakWorkingSet64/1048576d:F1} queue={health.PeakUtilization:F4} written={health.Written} lost={health.Dropped} failed={health.Failed} files={times.Length} mean={times.DefaultIfEmpty().Average():F2} p95={P(.95):F2} p99={P(.99):F2} bytes={parts.Sum(m=>m.Files.Sum(f=>f.FileSize))} rows={string.Join(",",parts.Select(m=>m.Dataset+"="+m.TotalRows))}");
        if(seconds>300) _output.WriteLine($"OBS-MEM enabled={enabled} at50kMiB={string.Join(",",memory)} pending={health.Pending} ratio={h.Archive.Storage().CompressionRatio:F2}");
        Assert.Equal(0,health.Dropped+health.Failed+health.Pending);
        if(enabled)
        {
            Assert.Equal(count,parts.Single(m=>m.Dataset=="market_depth").TotalRows);
            Assert.Equal(count,parts.Single(m=>m.Dataset=="order_book").TotalRows);
            Assert.Equal(count-1,parts.Single(m=>m.Dataset=="order_flow").TotalRows);
            Assert.Equal(count-1,parts.Single(m=>m.Dataset=="liquidity").TotalRows);
            Assert.All(parts,m=>Assert.Equal("COMPLETED",m.CompletionStatus));
            Assert.All(parts,m=>Assert.Equal(0,m.DuplicateCount));
        }
        if(seconds>300)
        {
            Assert.All(flow.Statistics,w=>Assert.Equal(1,w.Coverage,6));
            Assert.All(book.Statistics,w=>Assert.Equal(1,w.Coverage,6));
            Assert.All(liquid.Statistics,w=>Assert.Equal(1,w.Coverage));
        }
    }
}
