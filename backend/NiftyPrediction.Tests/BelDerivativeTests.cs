using System.Diagnostics;
using System.Text.Json;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;
using NseMcpApi.Controllers;
using NseMcpApi.Hubs;

namespace NiftyPrediction.Tests;

public sealed partial class BelDepthTests
{
    private static JsonElement DMaster(bool conflict=false,bool scale=false)
    {
        List<object> rows=[];
        void Row(string symbol,string token,string instrumenttype,string expiry="",int strike=0)=>
            rows.Add(new {symbol,token,instrumenttype,expiry,strike,name="BEL",
                exch_seg=expiry==""?"NSE":"NFO",tick_size="5.000000",lotsize="100"});
        Row("BEL-EQ","123","EQ");
        Row("BEL29DEC26FUT","124","FUTSTK","29DEC2026");
        Row("BEL29DEC26FUT",conflict?"777":"124","FUTSTK","29DEC2026");
        Row("BEL25JAN27FUT","125","FUTSTK","25JAN2027");
        Row("BEL20NOV26FUT","126","FUTSTK","20NOV2026");
        int token=200;
        for(int k=375;k<=445;k+=5)
            foreach(var side in new[]{"CE","PE"})
                Row($"BEL29DEC26{k}{side}",(++token).ToString(),"OPTSTK","29DEC2026",k*(scale?1:100));
        return JsonSerializer.SerializeToElement(rows);
    }
    private static BelDerivativeInstrumentResolver Resolver6(DerivativeOptions o)
    {
        var r=new BelDerivativeInstrumentResolver(o,new());
        r.Load(DMaster(),T.AddMinutes(-5));return r;
    }
    private static DerivativeQuote Q6(BelDerivativeInstrument i,DateTimeOffset t,decimal price=410,long? oi=100000)=>
        new(i,t,t,t,t,price,oi,1000,price-.05m,price+.05m,50,40,t.ToUnixTimeMilliseconds(),"synthetic");

    [Fact]
    public void DerivativeResolution()
    {
        var r=Resolver6(new());
        var m=r.Resolve(T)!;
        Assert.Equal(2,m.Futures.Length);
        Assert.Equal(new DateOnly(2026,12,29),m.Futures[0].ExpiryDate);
        Assert.Equal(375m,m.Options.First().StrikePrice);
        Assert.Equal(.05m,m.Cash.TickSize);
        Assert.Equal(30,m.Options.Length);
        Assert.Null(r.Resolve(T.AddHours(1)));
        Assert.Throws<InvalidDataException>(()=>r.Load(DMaster(true),T));
        Assert.Throws<InvalidDataException>(()=>r.Load(DMaster(scale:true),T));
        Assert.Throws<InvalidDataException>(()=>r.Load(JsonSerializer.SerializeToElement(Array.Empty<object>()),T));
        Assert.Null(r.Resolve(T));
    }
    [Fact]
    public void DerivativeRollAndHoliday()
    {
        var r=new BelDerivativeInstrumentResolver(new(),new([new(2026,12,29)]));
        r.Load(DMaster(),T);
        Assert.Empty(r.Resolve(T)!.Options);
        var t=T.AddDays(9);
        r.Load(DMaster(),t);
        Assert.Equal(2027,Assert.Single(r.Resolve(t)!.Futures).ExpiryDate!.Value.Year);
    }
    [Theory]
    [InlineData(414,410,100000,120000,"SHORT_BUILDUP_CANDIDATE")]
    [InlineData(410,415,120000,100000,"SHORT_COVERING_CANDIDATE")]
    [InlineData(410,412,100000,120000,"LONG_BUILDUP_CANDIDATE")]
    [InlineData(412,410,120000,100000,"LONG_UNWINDING_CANDIDATE")]
    public void DerivativeBasisAndPosition(int prev,int px,long y,long z,string expected)
    {
        DerivativeOptions o=new();var m=Resolver6(o).Resolve(T)!;var tape=new DerivativeTape(o,new());
        var i=m.Futures[0];
        tape.Add(Q6(m.Cash,T));
        tape.Add(Q6(i,T.AddMinutes(-2),prev,y));
        tape.Add(Q6(i,T.AddMinutes(-1),prev,y));
        tape.Add(Q6(i,T,px,z));
        var f=new BelFuturesService(o).Calculate(m,tape,T);
        Assert.Equal(expected,f.Current!.Positioning.Classification);
        Assert.Equal(z-y,f.Current.OIAcceleration);
        Assert.Equal(z-y,f.Current.Positioning.OI.Change);
        if(y==100000) Assert.Equal(20m,f.Current.Positioning.OI.ChangePercent);
        if(px==412) {Assert.Equal(2m,f.Basis);Assert.Equal(.487805m,Math.Round(f.BasisPercent!.Value,6));}
        Assert.Null(tape.Interest(Q6(i,T),T,Q6(m.Futures[1],T.AddMinutes(-1))).Change);
        Assert.Null(tape.Interest(Q6(i,T),T,Q6(i,T.AddMinutes(-1),410,0)).ChangePercent);
    }
    [Fact]
    public void DerivativeTimeAndQuality()
    {
        DerivativeOptions o=new();var m=Resolver6(o).Resolve(T)!;var tape=new DerivativeTape(o,new());
        var q=Q6(m.Futures[0],T) with {LastTradeTimestampUtc=T.AddMinutes(-1)};
        Assert.Null(tape.Add(q));
        Assert.Equal("DUPLICATE",tape.Add(q));
        Assert.Equal("OUT_OF_ORDER",tape.Add(Q6(q.Instrument,T.AddSeconds(-1))));
        Assert.True(tape.Quality(q,T).FreshQuote);
        Assert.False(tape.Quality(q,T).FreshTrade);
        Assert.Null(tape.Fresh(q.Instrument,T.AddSeconds(6)));
        Assert.Null(tape.Add(Q6(q.Instrument,T.AddSeconds(1),420) with {AvailableAtUtc=T.AddSeconds(3)}));
        Assert.Equal(q,tape.At(q.Instrument,T.AddSeconds(2)));
        Assert.Null(tape.At(q.Instrument,T.AddTicks(-1)));
        Assert.Equal("STALE",tape.Add(Q6(m.Cash,T) with {AvailableAtUtc=T.AddSeconds(9)}));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DerivativeChainAndPcr(bool calls)
    {
        DerivativeOptions o=new(){EnableGreeks=true};
        var m=Resolver6(o).Resolve(T)!;var tape=new DerivativeTape(o,new());
        var svc=new BelOptionsChainService(o);
        var prev=T.AddMinutes(-1);
        tape.Add(Q6(m.Cash,prev,400));tape.Add(Q6(m.Cash,T));
        var old=svc.Assembler.Select(m,400);
        foreach(var i in old) tape.Add(Q6(i,prev,5,i.OptionType=="CE"?100000:150000));
        foreach(var i in svc.Assembler.Select(m,410))
        {
            var g=new ProviderField(i.OptionType=="CE"?20:22,T,T,"fixture");
            tape.Add(Q6(i,T,5,i.OptionType=="CE"?calls?100000:null:150000) with {Greeks=new(g,null,null,null,null)});
        }
        var x=Assert.Single(svc.Calculate(m,tape,T));
        Assert.Equal(410,x.Chain.Atm);
        Assert.Equal("PARTIAL_CHAIN_PCR",x.Positioning.Scope);
        Assert.Equal(22,x.Chain.Contracts.Length);
        Assert.Equal(21,x.Volatility.AtmIV);
        Assert.Equal(2,x.Volatility.PutMinusCall);
        Assert.Null(x.Volatility.NextIV);
        if(calls)
        {
            Assert.Equal(1.5m,x.Positioning.PcrOI);
            Assert.Equal(0,x.Positioning.Calls.Change);
            Assert.Equal(0,x.Positioning.Changes[0].OIChange);
            Assert.Equal(18,x.Positioning.Changes[0].MatchedTokens.Length);
        }
        else Assert.Null(x.Positioning.PcrOI);
        Assert.Empty(svc.Calculate(m,tape,T.AddSeconds(10)));
        o.EnableGreeks=false;
        Assert.Equal("UNAVAILABLE",svc.Calculate(m,tape,T)[0].Volatility.Status);
    }
    [Fact]
    public void DerivativeBudgetAndHysteresis()
    {
        DerivativeOptions o=new(){Enabled=true};
        var m=Resolver6(o).Resolve(T)!;
        var plan=new DerivativeSubscriptions(o);
        Assert.Single(plan.Changes(m,410,6));
        Assert.Equal(30,plan.Usage);
        Assert.Empty(plan.Changes(m,415,6));
        Assert.Equal(2,plan.Changes(m,420,6).Length);
        Assert.Single(plan.Changes(null,null,6));
        o.TokenBudget=29;
        Assert.Throws<ArgumentException>(o.Validate);
        Assert.Throws<InvalidOperationException>(()=>plan.Changes(m,410,6));
    }
    [Fact]
    public void DerivativeProviderAndPriorClose()
    {
        DerivativeOptions o=new(){Enabled=true,EnableGreeks=true};
        var m=Resolver6(o).Resolve(T)!;
        var cache=new BelProviderGreeks(o);
        var data=JsonSerializer.SerializeToElement(new {status=true,data=new[]{
            new {name="BEL",expiry="29DEC2026",strikePrice="375",optionType="CE",impliedVolatility="18.25",delta="0.7"}}});
        Assert.Equal(0,cache.Accept(data,m,T.AddSeconds(1),T));
        Assert.Equal(1,cache.Accept(data,m,T,T));
        Assert.Null(cache.At(m.Options[0],T.AddTicks(-1)));
        Assert.Null(cache.At(m.Options[0],T.AddMinutes(2)));
        Assert.Equal(18.25m,cache.At(m.Options[0],T)!.ImpliedVolatility!.Value);
        var tape=new DerivativeTape(o,new());
        var i=m.Futures[0];
        var friday=NseCalendar.Open(new(2026,12,18)).AddMinutes(375).AddSeconds(-1);
        tape.Add(Q6(i,friday));tape.Restart(T);tape.Add(Q6(i,T,415,120000));
        var f=new BelFuturesFeatureCalculator(o).Snapshot(tape,i,T)!;
        Assert.Equal(20000,f.References["previousSession"].Change);
        Assert.Null(f.References["1m"].Change);
    }

    [Fact]
    public void DerivativeDisabled()
    {
        using var h=new Harness();DerivativeOptions o=new();
        using var svc=new BelDerivativesService(o,Resolver6(o),new(),new Clock(),new BelFuturesService(o),
            new BelOptionsChainService(o),h.Archive);
        Assert.False(svc.Submit(Packet(),null,T));
        var api=new BelDerivativesController(svc);
        foreach(var r in new[]{api.Overview(),api.Contracts(),api.StatusView(),api.Futures(),api.Positioning(),
            api.Chain(),api.Interest(),api.PCR(),api.IV(),api.Coverage(),api.Divergence()})
        {
            Assert.Equal("DISABLED",r.Status);Assert.True(r.ResearchOnly);Assert.Null(r.Measurement);
        }
    }

    [Fact]
    public async Task DerivativeBenchmarkArchiveAndNotifications()
    {
        using var h=new Harness();
        var clock=new Clock();
        DerivativeOptions o=new(){Enabled=true,EnableArchive=true,EnableSignalR=true};
        var master=Resolver6(o);var m=master.Resolve(T)!;
        var contracts=m.Futures.Concat(new BelOptionChainAssembler(o).Select(m,410)).ToArray();
        using var depth=LiquidityPipeline(clock,Liquid);
        using var svc=new BelDerivativesService(o,master,new(),clock,new BelFuturesService(o),
            new BelOptionsChainService(o),h.Archive,depth);
        await h.Worker.StartAsync(default);await depth.StartAsync(default);depth.Connected("123");
        await svc.StartAsync(default);
        const int rounds=40;
        var sw=Stopwatch.StartNew();
        for(int j=1;j<=rounds;j++)
        {
            var t=T.AddMilliseconds(j);
            clock.Now=t;
            depth.TrySubmit(Packet(j,t),t);
            svc.Submit(null,new("BEL",t,410,null,"fixture",j),t);
            foreach(var i in contracts)
            {
                var p=Packet(j,t);p[1]=2;
                Encoding.ASCII.GetBytes(i.InstrumentToken).CopyTo(p,2);
                Set(p,123,t.ToUnixTimeMilliseconds());Set(p,131,i.OptionType=="PE"?150000:100000);
                svc.Submit(p,null,t);
            }
        }
        await svc.StopAsync(default);
        sw.Stop();
        var stats=svc.Stats;
        Assert.Equal(1000,stats.Accepted);
        Assert.Equal(0,stats.Dropped+stats.ArchiveDrops+stats.Rejected);
        await WaitFor(()=>depth.Read(false).Status.Accepted==rounds);
        Assert.Equal(rounds,depth.ReadFlow().Latest!.SequenceNumber);
        Assert.Equal(rounds,depth.ReadLiquidity().Latest!.Snapshot.SequenceNumber);
        Assert.Equal(1.5m,svc.Latest!.Options[0].Positioning.PcrOI);
        var hub=new HubCapture();
        using var pub=new BelDerivativesPublisher(svc,o,hub,clock,NullLogger<BelDerivativesPublisher>.Instance);
        await pub.PublishDueAsync(default);await pub.PublishDueAsync(default);
        Assert.Single(hub.Events,"BelPCRUpdated");
        Assert.Single(hub.Events,"BelFuturesUpdated");
        await h.Worker.StopAsync(default);
        var sources=h.Store.Scan().ToArray();
        Assert.Equal(5,sources.Length);
        foreach(var (dir,manifest) in sources)
        {
            Assert.Equal("COMPLETED",manifest.CompletionStatus);
            foreach(var file in manifest.Files)
                Assert.All(await h.Files.ReadAsync(dir,manifest,file,default),x=>Assert.IsType<DerivativeRow>(x));
        }
        _output.WriteLine($"D6-BENCH root={h.Options.RootPath} rate={1000/sw.Elapsed.TotalSeconds:F1} meanUs={sw.Elapsed.TotalMilliseconds:F2} queue={stats.PeakQueue} rssMiB={Environment.WorkingSet/1048576d:F1} archive={string.Join(",",sources.Select(x=>x.Manifest.Dataset+"="+x.Manifest.Files.Sum(y=>y.FileSize)))}");
        svc.Disconnect();Assert.Null(svc.Latest);
        await depth.StopAsync(default);
    }
}
