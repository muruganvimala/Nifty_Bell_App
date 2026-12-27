using System.Diagnostics;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;

namespace NiftyPrediction.Tests;

public sealed partial class BelDepthTests
{
    private sealed class Meter(IBelLiquidityDetectionService target,int count) : IBelLiquidityDetectionService
    {
        public bool Enabled=>target.Enabled;
        public readonly double[] Samples=new double[count];
        public int Seen;
        public void Reset(string reason)=>target.Reset(reason);
        public LiquidityView Read(BelDepthStatus depth)=>target.Read(depth);
        public void Accept(MarketDepthSnapshot book,OrderBookImbalanceResult obi,OrderFlowSnapshot? flow)
        {
            long start=Stopwatch.GetTimestamp();
            target.Accept(book,obi,flow);
            Samples[Seen]=Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            Interlocked.Increment(ref Seen);
        }
    }

    [Theory]
    [InlineData(100,3)]
    [InlineData(500,3)]
    [InlineData(1000,3)]
    [InlineData(1000,301)]
    public async Task LiquidityBenchmark(int rate,int seconds)
    {
        int count=rate*seconds;
        bool replay=seconds>3;
        var clock=new Clock();
        var meter=new Meter(Detection(clock,Liquid),count);
        var depth=new MarketDepthOptions{Enabled=true};
        using var service=new BelMarketDepthService(depth,new(),clock,new InMemoryMarketDepthSnapshotStore(),
            Calc,new(depth),Engine(FlowOptions),meter);
        await service.StartAsync(default);
        service.Connected("123");
        long before=GC.GetTotalAllocatedBytes(true);
        long heap=GC.GetTotalMemory(false);
        var sw=Stopwatch.StartNew();
        for(int i=0;i<count;i++)
        {
            var at=T.AddMilliseconds((long)i*1000/rate);
            if (replay)
            {
                // Limit virtual clock advances to one batch. Backlog cannot age into a later batch.
                if (i%500==0)
                {
                    if (Volatile.Read(ref meter.Seen)!=i)
                        await WaitFor(()=>Volatile.Read(ref meter.Seen)==i);
                    clock.Now=at.AddMilliseconds(499);
                }
            }
            else
            {
                var delay=TimeSpan.FromSeconds(i/(double)rate)-sw.Elapsed;
                if (delay.TotalMilliseconds>=1) await Task.Delay(delay);
                clock.Now=at;
            }
            var frame=Packet(i+1,at);
            Set(frame,149,50+i%11);
            Set(frame,249,20+i%7);
            Assert.True(service.TrySubmit(frame,at));
        }
        await WaitFor(()=>Volatile.Read(ref meter.Seen)==count);
        sw.Stop();
        long allocated=GC.GetTotalAllocatedBytes(true)-before;
        long endHeap=GC.GetTotalMemory(false);
        var view=service.ReadLiquidity();
        var d=view.Status.Diagnostics;
        var book=service.Read(false).Status;
        var ofi=service.ReadFlow();
        Assert.Equal(count,d.Processed);
        Assert.Equal(0,d.QueueDrops+d.ProcessingErrors+book.ProcessingErrors+ofi.Status.Diagnostics.ProcessingErrors);
        Assert.Equal(0,d.Discontinuities);
        Assert.Equal(0,d.EventsCreated);
        Assert.Equal(0,d.SuppressedDuplicates);
        if (replay)
        {
            Assert.All(view.Statistics,w=>{
                Assert.Equal(1,w.Coverage);
                Assert.Equal((long)w.Seconds*rate,w.Observations);
                Assert.Equal(LiquidityQuality.VALID,w.DataQuality);
            });
            Assert.All(ofi.Statistics,w=>Assert.Equal(1,w.Coverage,6));
            Assert.Equal(0,book.WindowEvictions);
            Assert.All(service.Read().Statistics,w=>Assert.Equal(1,w.Coverage,6));
        }
        var samples=meter.Samples;
        Array.Sort(samples);
        double P(double p)=>samples[(int)Math.Ceiling(p*count)-1];
        _output.WriteLine($"LIQ-BENCH rate={rate} seconds={seconds} wall={sw.Elapsed.TotalSeconds:F3} fps={count/sw.Elapsed.TotalSeconds:F1} meanUs={samples.Average():F2} p95Us={P(.95):F2} p99Us={P(.99):F2} allocatedMiBs={allocated/1048576d/sw.Elapsed.TotalSeconds:F2} heapStartMiB={heap/1048576d:F2} heapEndMiB={endHeap/1048576d:F2} rssMiB={Environment.WorkingSet/1048576d:F2} coverage300={view.Statistics[^1].Coverage:F4} retained={view.Statistics[^1].RetainedSeconds:F3} depthEvictions={book.WindowEvictions} flow300={ofi.Statistics[^1].Coverage:F4} lost={d.QueueDrops} errors={d.ProcessingErrors} duplicateAlerts=0");
        await service.StopAsync(default);
    }
}
