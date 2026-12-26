using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;
using NseMcpApi.Controllers;
using NseMcpApi.Hubs;

namespace NiftyPrediction.Tests;

public class BelPaperTests
{
    static readonly DateTimeOffset T=NseCalendar.Open(new DateOnly(2026,12,24)).AddMinutes(180);
    static BelEarlyWarning Warning(DateTimeOffset t)=>new("BEL",t.AddMinutes(-1),t,100,
        0,0,0,2,0,101,0,0,"DOWN",100,101,"DOWN",40,0,1,2,99,110,t.AddMinutes(-5),
        new Dictionary<string,string>{{"NIFTY","Bearish"},{"BANKNIFTY","Flat"},{"PSE","Bearish"}},
        8,"STRONG_FALL_WARNING",[],1,"NORMAL",[],.8,7,"SUDDEN_FALL_RISK","Valid");

    static BelMinuteResult Model(string target,DateTimeOffset t)=>new("BEL",BelPaperRules.Version,target,true,
        "SUDDEN_FALL_RISK",.8,target=="A"?3:5,t.AddMinutes(-1),"Valid",new string('a',64),8,.6,new(2026,11,18));

    static BelPaperSignal New()=>BelPaperRules.Capture(Warning(T),Model("A",T),Model("B",T),1,T,new())!;
    static MarketCandle Bar(int i,bool final=true,int sign=-1)=>new("BEL",CandleInterval.OneMinute,T.AddMinutes(i),
        100,102+Math.Max(0,sign*(i+1)),99+Math.Min(0,sign*(i+1)),100+sign*(i+1),100,final,CandleDataQuality.Complete);
    static MarketCandle[] Bars()=>Enumerable.Range(0,10).Select(i=>Bar(i)).ToArray();

    [Fact]
    public void UsesOnlyClosedFutureBarsAndMarksOnce()
    {
        var s=New();
        Assert.Equal("OPEN",s.Status);
        var bars=Bars().Append(Bar(-1)).Append(Bar(10)).ToArray();
        Assert.True(BelPaperRules.Evaluate(s,bars,T.AddMinutes(3)));
        Assert.Equal(.03m,s.After3!.Return);
        Assert.Equal(97,s.After3.Price);
        Assert.Null(s.After5);
        Assert.Equal(.04m,s.MaxFavorable);
        Assert.False(BelPaperRules.Evaluate(s,bars,T.AddMinutes(3)));
        Assert.True(BelPaperRules.Evaluate(s,bars,T.AddMinutes(5)));
        Assert.Equal(.05m,s.After5!.Return);
        Assert.Equal("OPEN",s.Status);
        Assert.True(BelPaperRules.Evaluate(s,bars,T.AddMinutes(10)));
        Assert.Equal(.1m,s.After10!.Return);
        Assert.Equal(T.AddMinutes(10),s.After10.TimestampUtc);
        Assert.Equal(.02m,s.MaxAdverse);
        Assert.Equal(.11m,s.MaxFavorable);
        Assert.Equal("WON",s.Status);
        Assert.False(BelPaperRules.Evaluate(s,bars,T.AddHours(1)));
    }

    [Fact]
    public void RejectsOutsideSessionAndLateOrIncompleteDecisions()
    {
        var open=NseCalendar.Open(NseCalendar.Date(T));
        foreach(var t in new[]{open,open.AddMinutes(376),T.AddDays(2),T.AddSeconds(1)})
            Assert.Null(BelPaperRules.Capture(Warning(t),null,null,null,t,new()));
        Assert.Null(BelPaperRules.Capture(Warning(T),null,null,null,T.AddSeconds(-1),new()));
        var late=open.AddMinutes(370);
        Assert.Null(BelPaperRules.Capture(Warning(late),Model("A",late),Model("B",late),1,late,new())!.EntryUtc);
        foreach(var w in new[]{Warning(T) with{DataQuality="PartialContext"}, Warning(T) with{CombinedSignal="NO_TRADE"},
            Warning(T) with{CombinedSignal="UNAVAILABLE"},Warning(T) with{FiveMinuteSellingPressure=null}})
            Assert.Null(BelPaperRules.Capture(w,Model("A",T),Model("B",T),1,T,new())!.EntryPrice);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("duplicate")]
    [InlineData("incomplete")]
    public void ExpiresWithoutBridgingBadMinutes(string fault)
    {
        var s=New();
        var bars=Bars().ToList();
        if(fault=="missing") bars.RemoveAt(3);
        if(fault=="duplicate") bars.Add(Bar(3));
        if(fault=="incomplete") bars[3]=Bar(3,false);
        BelPaperRules.Evaluate(s,bars,T.AddMinutes(11));
        Assert.Equal("EXPIRED",s.Status);
        Assert.NotNull(s.After3);
        Assert.Null(s.After5);
        Assert.Null(s.After10);
    }

    [Fact]
    public void AbstentionIsNotATradeButCountsForRecall()
    {
        var abstain=BelPaperRules.Capture(Warning(T),Model("A",T),Model("B",T) with
            {SelectedThreshold=null,Prediction="NO_TRADE"},1,T,new())!;
        var loss=New();
        var win=New();
        BelPaperRules.Evaluate(abstain,Bars(),T.AddMinutes(10));
        BelPaperRules.Evaluate(win,Bars(),T.AddMinutes(10));
        BelPaperRules.Evaluate(loss,Enumerable.Range(0,10).Select(i=>Bar(i,true,1)),T.AddMinutes(10));
        Assert.Equal("LOST",loss.Status);
        Assert.Equal("NO_TRADE",abstain.Status);
        Assert.Null(abstain.EntryUtc);
        var m=BelPaperMetrics.Summary([win,loss,abstain],10);
        Assert.Equal(.5,m.Precision);
        Assert.Equal(.5,m.Recall);
        Assert.Equal(1d,m.FalseAlarmsPerSession);
        Assert.Equal(0m,m.MedianReturn);
    }

    [Fact]
    public async Task PersistsDeduplicatesPublishesAndServesReadOnlyEndpoints()
    {
        var hub=new FakeHub();
        using var db=new MarketDataDbContext(new DbContextOptionsBuilder<MarketDataDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var journal=new BelPaperJournal(db,new SignalRMarketRealtimePublisher(hub),NullLogger<BelPaperJournal>.Instance);
        using var services=new ServiceCollection().AddSingleton(journal).BuildServiceProvider();
        var api=new BelPaperController{ControllerContext=new ControllerContext{
            HttpContext=new DefaultHttpContext{RequestServices=services}}};
        Assert.IsType<NoContentResult>(await api.Latest(default));
        Assert.IsType<BadRequestObjectResult>(await api.Signals(default,0));
        Assert.True(await journal.InsertAsync(New(),default));
        Assert.False(await journal.InsertAsync(New(),default));
        Assert.Contains(db.Model.FindEntityType(typeof(BelPaperSignal))!.GetIndexes(),x=>x.IsUnique && x.Properties.Count==4);
        db.AddRange(Bars());
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        await journal.EvaluateAsync(T.AddMinutes(10),default);
        await journal.EvaluateAsync(T.AddMinutes(11),default);
        db.ChangeTracker.Clear();
        var row=await db.BelPaperSignals.SingleAsync();
        Assert.Equal("WON",row.Status);
        Assert.Equal(.10m,row.After10!.Return);
        Assert.Equal(.8,row.Inputs.TargetAProbability);
        Assert.Equal(new[]{"BelPaperSignalCreated","BelPaperSignalEvaluated"},hub.Events);
        Assert.IsType<OkObjectResult>(await api.Signals(default));
        Assert.IsType<OkObjectResult>(await api.Latest(default));
        Assert.IsType<OkObjectResult>(await api.Performance(default));
        Assert.IsType<OkObjectResult>(await api.Coverage(default));
    }

    sealed class PartialModel : IBelMinuteModel
    {
        public Task<BelMinuteResult> PredictAsync(BelMinuteRequest request,CancellationToken ct) =>
            request.Target=="A" ? throw new HttpRequestException() : Task.FromResult(Model("B",request.AsOfUtc));
    }

    sealed class TestClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()=>T.AddSeconds(2);
    }

    [Fact]
    public async Task WorkerPersistsAbstentionWhenOneModelUnavailable()
    {
        var queue=new BelPaperQueue();
        var hub=new FakeHub();
        var name=Guid.NewGuid().ToString();
        using var services=new ServiceCollection()
            .AddLogging().AddDbContext<MarketDataDbContext>(x=>x.UseInMemoryDatabase(name))
            .AddScoped<BelPaperJournal>().AddSingleton<IBelMinuteModel>(new PartialModel())
            .AddSingleton<IBelPaperPublisher>(new SignalRMarketRealtimePublisher(hub)).BuildServiceProvider();
        using var worker=new BelPaperWorker(queue,services.GetRequiredService<IServiceScopeFactory>(),
            new(),new TestClock(),NullLogger<BelPaperWorker>.Instance);
        await worker.StartAsync(default);
        queue.Submit(Warning(T) with { FiveMinuteBuyingPressure=2 });
        await hub.Created.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await worker.StopAsync(default);
        using var scope=services.CreateScope();
        var row=await scope.ServiceProvider.GetRequiredService<MarketDataDbContext>().BelPaperSignals.SingleAsync();
        Assert.Null(row.Inputs.TargetAProbability);
        Assert.Equal(.8,row.Inputs.TargetBProbability);
        Assert.Equal("NO_TRADE",row.Status);
        Assert.Null(row.EntryUtc);
    }

    sealed class FakeHub:IHubContext<MarketHub>,IHubClients,IClientProxy
    {
        public List<string> Events {get;}=[];
        public TaskCompletionSource Created {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public IHubClients Clients=>this;
        public IGroupManager Groups=>throw new NotSupportedException();
        public IClientProxy Group(string name){Assert.Equal(MarketHub.BelGroup,name);return this;}
        public Task SendCoreAsync(string method,object?[] args,CancellationToken token=default)
        {
            Assert.IsType<BelPaperSignal>(Assert.Single(args));
            Events.Add(method);
            if(method=="BelPaperSignalCreated") Created.TrySetResult();
            return Task.CompletedTask;
        }
        public IClientProxy All=>throw new NotSupportedException();
        IClientProxy IHubClients<IClientProxy>.Clients(IReadOnlyList<string> ids)=>throw new NotSupportedException();
        IClientProxy IHubClients<IClientProxy>.Groups(IReadOnlyList<string> names)=>throw new NotSupportedException();
        public IClientProxy AllExcept(IReadOnlyList<string> ids)=>throw new NotSupportedException();
        public IClientProxy Client(string id)=>throw new NotSupportedException();
        public IClientProxy GroupExcept(string name,IReadOnlyList<string> ids)=>throw new NotSupportedException();
        public IClientProxy User(string id)=>throw new NotSupportedException();
        public IClientProxy Users(IReadOnlyList<string> ids)=>throw new NotSupportedException();
    }
}
