using System.Text.Json;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NseMcpApi.Hubs;

namespace NiftyPrediction.Tests;

public sealed partial class BelDepthTests
{
    private static MovementRow Sample11(int count=90)=>Minute9(0) with
        {Features=Inputs8(Series7(1,count),60)[^1]!,Source="SQL_CLOSE_PROXY"};
    private static BelFeatureRow Vector11(MovementRow m)=>BelV2FeatureService.Build(m,null,null,T,5);

    [Fact]
    public void OrderedProfilesAndProxyParity()
    {
        var profiles=BelFeatureSchema.Profiles;
        Assert.Equal(new[]{48,55,72,88,100,107},profiles.Values.Select(p=>p.Length));
        Assert.Equal(107,profiles["F"].Distinct().Count());
        foreach(var p in profiles.Values) Assert.Equal(p,profiles["F"].Take(p.Length));
        var m=Sample11();
        var a=Vector11(m);
        Assert.Equal("VALID",a.Quality);
        Assert.True(a.Missing.ContainsKey("obi5"));
        Assert.Equal(JsonSerializer.Serialize(a),JsonSerializer.Serialize(Vector11(Sample11(60))));
        var b=BelV2FeatureService.Build(m with {Source="LIVE_OBSERVATION"},null,null,T.AddSeconds(1),5);
        Assert.Equal(JsonSerializer.Serialize(a.Values),JsonSerializer.Serialize(b.Values));
        Assert.NotEqual(a.CalculationUtc,b.CalculationUtc);
        Assert.False(new FeatureOptions().Live);
    }

    [Fact]
    public void RejectMissingFutureStaleAndMisaligned()
    {
        var m=Sample11();
        Assert.Empty(Vector11(m with {Features=null}).Values);
        Assert.Empty(Vector11(m with {AvailableAtUtc=T.AddSeconds(1)}).Values);
        Assert.Empty(BelV2FeatureService.Build(m with {Source="LIVE_OBSERVATION"},null,null,T.AddSeconds(6),5).Values);
        var f=m.Features!;
        Assert.Empty(Vector11(m with {Features=f with {Block=f.Block! with {End=T.AddMinutes(5)}}}).Values);
        Assert.True(Vector11(m).Missing.ContainsKey("recoveryState"));
        Assert.Null(Inputs8(Series7(1).Where((_,i)=>i!=55).ToArray(),60)[^1]);
    }

    [Fact]
    public async Task FeatureArchiveRoundTrip()
    {
        using var h=new Harness();
        await h.Worker.StartAsync(default);
        var row=Vector11(Sample11() with {Source="synthetic"});
        Assert.Equal("VALID",row.Quality);
        Assert.True(h.Archive.TryAppend(BelFeaturePublisher.Packet(row,"fixture11")));
        await h.Worker.StopAsync(default);
        var (dir,m)=Assert.Single(h.Store.Scan());
        Assert.Equal(BelFeatureRow.Version,m.FeatureVersion);
        Assert.True(Assert.Single(await h.Files.ReadAsync(dir,m,m.Files[0],default)).IsSynthetic);
        _output.WriteLine("FEATURE-ROOT "+h.Options.RootPath);
    }
}
