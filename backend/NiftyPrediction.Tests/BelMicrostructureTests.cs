using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Tests;

public sealed partial class BelDepthTests
{
    private static MarketDepthSnapshot MicroBook(int sequence,double seconds,long bid=50,long ask=50)=>Quote(sequence,bid,ask) with {
        ExchangeTimestampUtc=T.AddSeconds(seconds),ReceivedTimestampUtc=T.AddSeconds(seconds),SequenceNumber=sequence*1000+1};
    private static BelMicrostructureSnapshot? MicroAdd(BelMicrostructureFeatureService service,MarketDepthSnapshot b,string provenance="PROSPECTIVE_OBSERVATION")=>
        service.Add(b,Calc.Calculate(b),null,null,b.ReceivedTimestampUtc,b.ReceivedTimestampUtc,b.ReceivedTimestampUtc,provenance);

    [Fact]
    public void MicrostructureElapsedTimeDerivativesAndDiscontinuity()
    {
        var e=new BelMicrostructureFeatureService(new(){WindowsSeconds=[5]});
        var a=MicroAdd(e,MicroBook(0,0))!;var b=MicroAdd(e,MicroBook(1,1,75,25))!;
        var c=MicroAdd(e,MicroBook(2,3,90,10))!;
        Assert.Null(a.Values["obiL1Velocity"]);Assert.Null(b.Values["obiL1Acceleration"]);
        Assert.Equal(.5,b.Values["obiL1Velocity"]!.Value,10);
        Assert.Equal(.15,c.Values["obiL1Velocity"]!.Value,10);
        Assert.Equal(-.233333333333,c.Values["obiL1Acceleration"]!.Value,10);
        foreach(var level in new[]{"L1","L3","L5","Weighted"})Assert.NotNull(c.Values["obi"+level+"Acceleration"]);
        Assert.Null(MicroAdd(e,MicroBook(2,3,90,10)));
        var gap=MicroAdd(e,MicroBook(3,10))!;
        Assert.NotEqual(c.SegmentId,gap.SegmentId);Assert.Null(gap.Values["obiL1Velocity"]);
        Assert.Null(gap.Values["ofi"]);Assert.Equal("UNAVAILABLE",gap.States["buyAbsorption"]);
    }

    [Fact]
    public void MicrostructureSlopesCoverageAndReplayParity()
    {
        var live=new BelMicrostructureFeatureService(new(){WindowsSeconds=[5]});
        var replay=new BelMicrostructureFeatureService(new(){WindowsSeconds=[5]});
        BelMicrostructureSnapshot? last=null;
        for(int i=0;i<7;i++)
        {
            var book=MicroBook(i,i,100+2*i,100);
            last=MicroAdd(live,book)!;var retrospective=MicroAdd(replay,book,"RETROSPECTIVE_RECONSTRUCTION")!;
            Assert.Equal(last.Values,retrospective.Values);Assert.Equal(last.Missing,retrospective.Missing);
            Assert.True(last.Prospective);Assert.False(retrospective.Prospective);
        }
        Assert.Equal(2,last!.Values["bidLiquiditySlopeL5_5s"]!.Value,9);
        Assert.Equal(0,last.Values["askLiquiditySlopeL5_5s"]!.Value,9);
        Assert.Equal(1,last.WindowCoverage[5]);Assert.NotNull(last.Values["bidConcentrationHhi"]);
        Assert.Equal(last.Values["obiWeighted"],last.Values["liquidityAsymmetryWeighted"]);
    }

    [Fact]
    public void MicrostructureRejectsStaleFutureAndPartialObservations()
    {
        var e=new BelMicrostructureFeatureService(new());var book=MicroBook(1,1);
        Assert.Null(e.Add(book,Calc.Calculate(book),null,null,T,T,T,"PROSPECTIVE_OBSERVATION"));
        Assert.Null(e.Add(book,Calc.Calculate(book),null,null,T.AddSeconds(5),T.AddSeconds(5),T.AddSeconds(5),"PROSPECTIVE_OBSERVATION"));
        var result=e.Add(book,Calc.Calculate(book),null,null,book.ReceivedTimestampUtc,book.ReceivedTimestampUtc,
            book.ReceivedTimestampUtc,"PROSPECTIVE_OBSERVATION",new Dictionary<string,TimedMicroValue>{
                ["basis"]=new(1,T.AddSeconds(10),T.AddSeconds(10),"VALID","provider")})!;
        Assert.Null(result.Values["basis"]);Assert.Null(result.Values["atmIv"]);
        Assert.Equal("STALE_OR_PARTIAL_OBSERVATION",result.Missing["basis"]);
        Assert.Null(MicroAdd(e,book with {DataQuality=MarketDepthQuality.PARTIAL}));
    }
}
