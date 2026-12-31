using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;
using NiftyPrediction.Infrastructure;

namespace NiftyPrediction.Tests;

public sealed class SmartApiTests
{
    [Fact]
    public async Task ExplicitSyncStopsOnThrottled403WithoutRetrying()
    {
        var handler=new QueueHandler(Json(HttpStatusCode.Forbidden,"{\"status\":false,\"message\":\"Too many requests\",\"errorcode\":\"AB1004\"}"));
        var client=new SmartApiHistoricalCandleClient(new HttpClient(handler),new TestSessionProvider(),new NoWaitRateLimiter(),new NoWaitRetryDelay(),Options.Create(ValidOptions()),NullLogger<SmartApiHistoricalCandleClient>.Instance,stopOnForbidden:true);
        await Assert.ThrowsAsync<SmartApiException>(()=>client.GetAsync(new("NIFTY","NSE","123"),CandleInterval.FiveMinutes,DateTimeOffset.Parse("2026-12-24T03:45:00Z"),DateTimeOffset.Parse("2026-12-24T03:50:00Z"),default));
        Assert.Single(handler.Requests);
    }
    [Theory]
    [InlineData("203.0.113.4","203.0.113.4",true)]
    [InlineData("203.0.113.4","203.0.113.5",false)]
    [InlineData(null,"203.0.113.4",false)]
    [InlineData("::1","::1",false)]
    public void HistoricalNetworkPreflightRequiresMatchingActualIpv4(string? configured,string? observed,bool expected)=>
        Assert.Equal(expected,SmartApiOptionsConfiguration.PublicIpv4MatchesObserved(configured,observed));

    [Fact]
    public void TotpGeneratorMatchesSixDigitRfc6238Sha1Vector()
    {
        const string secret = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";

        var code = TotpCodeGenerator.Generate(secret, DateTimeOffset.FromUnixTimeSeconds(59));

        Assert.Equal("287082", code);
    }

    [Fact]
    public async Task AuthenticationGeneratesLoginTotpFromConfiguredSecret()
    {
        var clock = new MutableTimeProvider(DateTimeOffset.FromUnixTimeSeconds(59));
        var handler = new QueueHandler(Json(HttpStatusCode.OK,
            AuthResponse(clock.GetUtcNow().AddHours(1), "jwt", "refresh", "feed")));
        var options = ValidOptions();
        options.Totp = string.Empty;
        options.TotpSecret = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";
        var service = new SmartApiAuthenticationService(new HttpClient(handler), Options.Create(options), clock,
            NullLogger<SmartApiAuthenticationService>.Instance);

        await service.GetValidSessionAsync(CancellationToken.None);

        using var body = System.Text.Json.JsonDocument.Parse(handler.Requests.Single().Body!);
        Assert.Equal("287082", body.RootElement.GetProperty("totp").GetString());
        Assert.DoesNotContain(options.TotpSecret, handler.Requests.Single().Body, StringComparison.Ordinal);
    }

    [Fact]
    public void SmartApiOptionsUseMarketDataAngelOneSectionAndKeepLegacyFallbackName()
    {
        Assert.Equal("MarketData:AngelOne", SmartApiOptions.SectionName);
        Assert.Equal("SmartApi", SmartApiOptions.LegacySectionName);
        Assert.Equal("MarketData", MarketDataProviderOptions.SectionName);
    }

    [Fact]
    public void CanonicalClientIpConfigurationTakesPrecedenceOverAliasesAndLegacyOptions()
    {
        var options = new SmartApiOptions
        {
            ClientLocalIp = "legacy-local",
            ClientPublicIp = "legacy-public"
        };
        var values = new Dictionary<string, string?>
        {
            [$"{SmartApiOptions.SectionName}:ClientLocalIp"] = "canonical-local",
            [$"{SmartApiOptions.SectionName}:ClientPublicIp"] = "canonical-public",
            [$"{SmartApiOptions.SectionName}:LocalIp"] = "alias-local",
            [$"{SmartApiOptions.SectionName}:PublicIp"] = "alias-public"
        };

        SmartApiOptionsConfiguration.ApplyNetworkAddressCompatibility(options, key => values.GetValueOrDefault(key));

        Assert.Equal("canonical-local", options.ClientLocalIp);
        Assert.Equal("canonical-public", options.ClientPublicIp);
    }

    [Fact]
    public void LegacyLocalIpAndPublicIpAliasesRemainSupported()
    {
        var options = new SmartApiOptions();
        var values = new Dictionary<string, string?>
        {
            [$"{SmartApiOptions.SectionName}:LocalIp"] = "alias-local",
            [$"{SmartApiOptions.SectionName}:PublicIp"] = "alias-public"
        };

        SmartApiOptionsConfiguration.ApplyNetworkAddressCompatibility(options, key => values.GetValueOrDefault(key));

        Assert.Equal("alias-local", options.ClientLocalIp);
        Assert.Equal("alias-public", options.ClientPublicIp);
    }

    [Theory]
    [InlineData("ApiKey")]
    [InlineData("ClientCode")]
    [InlineData("Pin")]
    [InlineData("Totp")]
    [InlineData("ClientLocalIp")]
    [InlineData("ClientPublicIp")]
    [InlineData("MacAddress")]
    public async Task AuthenticationRejectsMissingRequiredOptionBeforeSendingRequest(string missingOption)
    {
        var options = ValidOptions();
        switch (missingOption)
        {
            case "ApiKey": options.ApiKey = string.Empty; break;
            case "ClientCode": options.ClientCode = string.Empty; break;
            case "Pin": options.Pin = string.Empty; break;
            case "Totp": options.Totp = string.Empty; options.TotpSecret = string.Empty; break;
            case "ClientLocalIp": options.ClientLocalIp = string.Empty; break;
            case "ClientPublicIp": options.ClientPublicIp = string.Empty; break;
            case "MacAddress": options.MacAddress = string.Empty; break;
        }
        var handler = new QueueHandler();
        var service = new SmartApiAuthenticationService(new HttpClient(handler), Options.Create(options),
            TimeProvider.System, NullLogger<SmartApiAuthenticationService>.Instance);

        var exception = await Assert.ThrowsAsync<SmartApiException>(() => service.GetValidSessionAsync(CancellationToken.None));

        Assert.Equal("CONFIGURATION", exception.Code);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public void ChunkingHonorsOfficialIntervalWindowLimits()
    {
        var oneMinute = HistoricalCandleBackfillService.CreateChunks(new DateOnly(2024, 1, 1), new DateOnly(2024, 3, 15), CandleInterval.OneMinute);
        var fiveMinute = HistoricalCandleBackfillService.CreateChunks(new DateOnly(2024, 1, 1), new DateOnly(2024, 4, 20), CandleInterval.FiveMinutes);

        Assert.Equal(3, oneMinute.Count);
        Assert.All(oneMinute, chunk => Assert.InRange(chunk.To.DayNumber - chunk.From.DayNumber, 0, 29));
        Assert.Equal(2, fiveMinute.Count);
        Assert.All(fiveMinute, chunk => Assert.InRange(chunk.To.DayNumber - chunk.From.DayNumber, 0, 99));
    }

    [Fact]
    public void HistoricalRequestSerializesDocumentedFieldsAndLocalMarketTimes()
    {
        var request = SmartApiHistoricalCandleClient.BuildRequest(new ResolvedInstrument("NIFTY", "NSE", "123456789"),
            CandleInterval.FiveMinutes, new DateTimeOffset(2026, 12, 18, 9, 15, 0, TimeSpan.FromHours(5.5)),
            new DateTimeOffset(2026, 12, 24, 15, 30, 0, TimeSpan.FromHours(5.5)));
        var json = JsonDocument.Parse(JsonSerializer.Serialize(request));
        var body = json.RootElement;

        Assert.Equal("NSE", body.GetProperty("exchange").GetString());
        Assert.Equal("123456789", body.GetProperty("symboltoken").GetString());
        Assert.Equal("FIVE_MINUTE", body.GetProperty("interval").GetString());
        Assert.Equal("2026-12-18 09:15", body.GetProperty("fromdate").GetString());
        Assert.Equal("2026-12-24 15:30", body.GetProperty("todate").GetString());
        Assert.Equal(5, body.EnumerateObject().Count());
    }

    [Fact]
    public void HistoricalRequestRejectsUnsupportedIntervalAndOversizedChunk()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SmartApiHistoricalCandleClient.BuildRequest(
            new ResolvedInstrument("NIFTY", "NSE", "99926000"), (CandleInterval)3,
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() => SmartApiHistoricalCandleClient.BuildRequest(
            new ResolvedInstrument("NIFTY", "NSE", "99926000"), CandleInterval.OneMinute,
            new DateTimeOffset(2026, 1, 1, 9, 15, 0, TimeSpan.FromHours(5.5)),
            new DateTimeOffset(2026, 1, 31, 15, 30, 0, TimeSpan.FromHours(5.5))));
        Assert.Throws<ArgumentException>(() => SmartApiHistoricalCandleClient.BuildRequest(
            new ResolvedInstrument("NIFTY", "NFO", "99926000"), CandleInterval.FiveMinutes,
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() => SmartApiHistoricalCandleClient.BuildRequest(
            new ResolvedInstrument("NIFTY", "NSE", " "), CandleInterval.FiveMinutes,
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() => SmartApiHistoricalCandleClient.BuildRequest(
            new ResolvedInstrument("UNKNOWN", "NSE", "26009"), CandleInterval.FiveMinutes,
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
    }

    [Fact]
    public async Task AuthenticationReadsTokensAndRefreshesNearExpiration()
    {
        var clock = new MutableTimeProvider(new DateTimeOffset(2026, 12, 25, 4, 0, 0, TimeSpan.Zero));
        var handler = new QueueHandler(
            Json(HttpStatusCode.OK, AuthResponse(clock.GetUtcNow().AddMinutes(10), "jwt-one", "refresh-one", "feed-one")),
            Json(HttpStatusCode.OK, AuthResponse(clock.GetUtcNow().AddHours(1), "jwt-two", "refresh-two", "feed-two")));
        var client = new HttpClient(handler);
        var service = new SmartApiAuthenticationService(client, Options.Create(ValidOptions()), clock,
            NullLogger<SmartApiAuthenticationService>.Instance);

        var first = await service.GetValidSessionAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromMinutes(9));
        var renewed = await service.GetValidSessionAsync(CancellationToken.None);

        Assert.StartsWith("header.", first.JwtToken);
        Assert.StartsWith("header.", renewed.JwtToken);
        Assert.NotEqual(first.JwtToken, renewed.JwtToken);
        Assert.Equal("feed-two", renewed.FeedToken);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Contains("generateTokens", handler.Requests[1].Uri!.AbsolutePath);
        Assert.Equal($"Bearer {first.JwtToken}", handler.Requests[1].Authorization);
        Assert.DoesNotContain("refresh-one", service.ToString());
    }

    [Fact]
    public async Task AuthenticationFailureUsesStructuredCodeWithoutResponseSecret()
    {
        var handler = new QueueHandler(Json(HttpStatusCode.OK,
            """{"status":false,"errorcode":"AB1010","message":"expired"}"""));
        var service = new SmartApiAuthenticationService(new HttpClient(handler), Options.Create(ValidOptions()),
            TimeProvider.System, NullLogger<SmartApiAuthenticationService>.Instance);

        var exception = await Assert.ThrowsAsync<SmartApiException>(() => service.GetValidSessionAsync(CancellationToken.None));

        Assert.Equal("AB1010", exception.Code);
        Assert.DoesNotContain("expired", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void HistoricalParserAcceptsOpenAndLastCandleStartsForBothIntervals()
    {
        var oneMinute = ParseCandles(CandleInterval.OneMinute,
            CandleRow("2026-12-18T09:15:00+05:30"), CandleRow("2026-12-18T15:29:00+05:30"));
        var fiveMinute = ParseCandles(CandleInterval.FiveMinutes,
            CandleRow("2026-12-18T09:15:00+05:30"), CandleRow("2026-12-18T15:25:00+05:30"));

        Assert.Equal(2, oneMinute.Candles.Count);
        Assert.Equal(2, fiveMinute.Candles.Count);
        Assert.Equal(2, oneMinute.Diagnostics.AcceptedCandles);
        Assert.Equal(2, fiveMinute.Diagnostics.AcceptedCandles);
    }

    [Theory]
    [InlineData(CandleInterval.OneMinute, "2026-12-18T15:30:00+05:30")]
    [InlineData(CandleInterval.OneMinute, "2026-12-18T15:35:00+05:30")]
    [InlineData(CandleInterval.OneMinute, "2026-12-18T09:14:00+05:30")]
    [InlineData(CandleInterval.FiveMinutes, "2026-12-18T15:30:00+05:30")]
    [InlineData(CandleInterval.FiveMinutes, "2026-12-18T15:35:00+05:30")]
    [InlineData(CandleInterval.FiveMinutes, "2026-12-18T09:14:00+05:30")]
    public void HistoricalParserRejectsRowsOutsideRegularSession(CandleInterval interval, string timestamp)
    {
        var result = ParseCandles(interval, CandleRow(timestamp));

        Assert.Empty(result.Candles);
        Assert.Equal(1, result.Diagnostics.OutOfSession);
    }

    [Fact]
    public void HistoricalParserRejectsFiveMinuteMisalignmentButAcceptsOneMinuteAlignment()
    {
        var fiveMinute = ParseCandles(CandleInterval.FiveMinutes, CandleRow("2026-12-18T09:16:00+05:30"));
        var oneMinute = ParseCandles(CandleInterval.OneMinute, CandleRow("2026-12-18T09:16:00+05:30"));

        Assert.Empty(fiveMinute.Candles);
        Assert.Equal(1, fiveMinute.Diagnostics.InvalidIntervalAlignment);
        Assert.Single(oneMinute.Candles);
    }

    [Fact]
    public void HistoricalParserConvertsExplicitAndOffsetlessIndiaTimestampsToUtc()
    {
        var explicitOffset = ParseCandles(CandleInterval.FiveMinutes, CandleRow("2026-12-18T09:15:00+05:30"));
        var offsetless = ParseCandles(CandleInterval.FiveMinutes, CandleRow("2026-12-18 09:15"));

        Assert.Equal(new DateTimeOffset(2026, 12, 18, 3, 45, 0, TimeSpan.Zero), Assert.Single(explicitOffset.Candles).StartUtc);
        Assert.Equal(new DateTimeOffset(2026, 12, 18, 3, 45, 0, TimeSpan.Zero), Assert.Single(offsetless.Candles).StartUtc);
    }

    [Fact]
    public void HistoricalParserClassifiesRequestedDateRangeInvalidRowsAndOhlc()
    {
        var result = ParseCandles(CandleInterval.OneMinute,
            CandleRow("2026-12-17T09:15:00+05:30"),
            CandleRow("2026-12-25T09:15:00+05:30"),
            "[]",
            "[\"not-a-timestamp\",100,102,99,101,0]",
            "[\"2026-12-18T09:16:00+05:30\",100,90,99,101,0]");

        Assert.Empty(result.Candles);
        Assert.Equal(2, result.Diagnostics.OutsideRequestedDateRange);
        Assert.Equal(1, result.Diagnostics.InvalidRowShape);
        Assert.Equal(1, result.Diagnostics.InvalidTimestamps);
        Assert.Equal(1, result.Diagnostics.InvalidOhlc);
    }

    [Fact]
    public void HistoricalParserDeduplicatesValidRowsAndKeepsCandleValues()
    {
        var result = ParseCandles(CandleInterval.OneMinute,
            "[\"2026-12-18T09:16:00+05:30\",100,102,99,101,12]",
            "[\"2026-12-18T09:15:00+05:30\",98,101,97,100,5]",
            "[\"2026-12-18T09:16:00+05:30\",101,103,100,102,13]");

        var accepted = Assert.Single(result.Candles);
        Assert.Equal(2, result.Diagnostics.DuplicateCandles);
        Assert.Equal(98, accepted.Open);
        Assert.Equal(100, accepted.Close);
        Assert.Equal(5, accepted.Volume);
        Assert.True(accepted.IsFinal);
        Assert.Equal(0, accepted.ObservedTickCount);
        Assert.Equal(CandleDataQuality.HistoricalValidated, accepted.DataQuality);
    }

    [Fact]
    public void HistoricalQualityRequiresPositivePricesAndCompletedInterval()
    {
        using var json = JsonDocument.Parse("""{"data":[["2026-12-18T03:45:00Z",0,1,0,1,0],["2026-12-18T03:50:00Z",1,1,1,1,0]]}""");
        var start = DateTimeOffset.Parse("2026-12-18T03:45:00Z");
        var result = SmartApiHistoricalCandleClient.ParseCandles(json.RootElement, "NIFTY",
            CandleInterval.FiveMinutes, start, start.AddHours(1), start.AddMinutes(9));
        Assert.Empty(result.Candles);
        Assert.Equal(1, result.Diagnostics.InvalidOhlc);
        Assert.Equal(1, result.Diagnostics.UnfinishedCandles);
    }

    [Fact]
    public async Task InstrumentResolverRequiresVerifiedNseIndexRow()
    {
        const string master = """[{"token":"99926000","symbol":"Nifty 50","name":"NIFTY","instrumenttype":"AMXIDX","exch_seg":"NSE"}]""";
        var resolver = new SmartApiInstrumentResolver(new HttpClient(new QueueHandler(Json(HttpStatusCode.OK, master))),
            Options.Create(ValidOptions()), NullLogger<SmartApiInstrumentResolver>.Instance);

        var instrument = await resolver.ResolveAsync("NIFTY", CancellationToken.None);

        Assert.Equal("99926000", instrument.Token);
        Assert.Equal("NSE", instrument.Exchange);
    }

    [Fact]
    public async Task InstrumentResolverRejectsMissingOrInvalidNiftyIndexToken()
    {
        const string master = """[{"token":"not-numeric","symbol":"Nifty 50","name":"NIFTY","instrumenttype":"AMXIDX","exch_seg":"NSE"}]""";
        var resolver = new SmartApiInstrumentResolver(new HttpClient(new QueueHandler(Json(HttpStatusCode.OK, master))),
            Options.Create(ValidOptions()), NullLogger<SmartApiInstrumentResolver>.Instance);

        var exception = await Assert.ThrowsAsync<SmartApiException>(() => resolver.ResolveAsync("NIFTY", CancellationToken.None));

        Assert.Equal("INSTRUMENT_MASTER_INVALID", exception.Code);
    }

    [Theory]
    [InlineData("BEL", "383")]
    [InlineData("BANKNIFTY", "99926009")]
    [InlineData("PSE", "99926024")]
    public async Task DurableResolverUsesVerifiedBelUniverse(string symbol, string expectedToken)
    {
        const string master = """[{"token":"383","symbol":"BEL-EQ","name":"BEL","instrumenttype":"","exch_seg":"NSE"},{"token":"99926009","symbol":"Nifty Bank","name":"BANKNIFTY","instrumenttype":"AMXIDX","exch_seg":"NSE"},{"token":"99926024","symbol":"Nifty PSE","name":"NIFTY PSE","instrumenttype":"AMXIDX","exch_seg":"NSE"}]""";
        var resolver = new SmartApiInstrumentResolver(new HttpClient(new QueueHandler(Json(HttpStatusCode.OK, master))),
            Options.Create(ValidOptions()), NullLogger<SmartApiInstrumentResolver>.Instance);
        var result = await resolver.ResolveAsync(symbol, CancellationToken.None);
        Assert.Equal(symbol, result.Symbol);
        Assert.Equal(expectedToken, result.Token);
        Assert.Equal("NSE", result.Exchange);
    }

    [Fact]
    public async Task HistoricalClientRetriesTransientResponseWithoutLiveApi()
    {
        var clock = new MutableTimeProvider(DateTimeOffset.UtcNow);
        var handler = new QueueHandler(
            new HttpResponseMessage(HttpStatusCode.ServiceUnavailable),
            Json(HttpStatusCode.OK, """{"status":true,"data":[["2026-12-24T09:15:00+05:30",100,102,99,101,0]]}"""));
        var client = new SmartApiHistoricalCandleClient(new HttpClient(handler), new TestSessionProvider(),
            new NoWaitRateLimiter(), new NoWaitRetryDelay(), Options.Create(ValidOptions()),
            NullLogger<SmartApiHistoricalCandleClient>.Instance);

        var result = await client.GetAsync(new ResolvedInstrument("NIFTY", "NSE", "123456789"),
            CandleInterval.OneMinute,
            new DateTimeOffset(2026, 12, 24, 9, 15, 0, TimeSpan.FromHours(5.5)),
            new DateTimeOffset(2026, 12, 24, 15, 30, 0, TimeSpan.FromHours(5.5)), CancellationToken.None);

        Assert.Single(result);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Contains("getCandleData", handler.Requests[0].Uri!.AbsolutePath);
    }

    [Theory]
    [InlineData("Access denied because of exceeding rate limit",true,3)]
    [InlineData("Access denied",false,1)]
    [InlineData("IP not whitelisted",false,1)]
    public async Task HistoricalForbiddenRetriesOnlyExplicitThrottle(string message,bool transient,int attempts)
    {
        var body=System.Text.Json.JsonSerializer.Serialize(new {status=false,message,errorcode="ACCESS_DENIED"});
        var handler=new QueueHandler(Enumerable.Range(0,attempts).Select(_=>Json(HttpStatusCode.Forbidden,body)).ToArray());
        var client=new SmartApiHistoricalCandleClient(new HttpClient(handler),new TestSessionProvider(),new NoWaitRateLimiter(),new NoWaitRetryDelay(),Options.Create(ValidOptions()),NullLogger<SmartApiHistoricalCandleClient>.Instance);
        var start=new DateTimeOffset(2026,12,24,9,15,0,TimeSpan.FromHours(5.5));
        var error=await Assert.ThrowsAsync<SmartApiException>(()=>client.GetAsync(new ResolvedInstrument("NIFTY","NSE","123"),CandleInterval.FiveMinutes,start,start.AddMinutes(5),CancellationToken.None));
        Assert.Equal(transient,error.IsTransient);
        Assert.Equal(attempts,handler.Requests.Count);
    }

    [Fact]
    public async Task HistoricalClientCapturesSanitizedProvider400AndRequestDiagnostics()
    {
        const string fakeApiKey = "test-api-key";
        const string fakeJwt = "test-jwt";
        var handler = new QueueHandler(Json(HttpStatusCode.BadRequest,
            """{"status":false,"errorcode":"AB1004","message":"Invalid interval; credential test-api-key and test-jwt"}"""));
        var client = new SmartApiHistoricalCandleClient(new HttpClient(handler),
            new FixedSessionProvider(new SmartApiSession(fakeJwt, "test-refresh", "test-feed", DateTimeOffset.UtcNow.AddHours(1))),
            new NoWaitRateLimiter(), new NoWaitRetryDelay(), Options.Create(ValidOptions()),
            NullLogger<SmartApiHistoricalCandleClient>.Instance);

        var exception = await Assert.ThrowsAsync<SmartApiException>(() => client.GetAsync(
            new ResolvedInstrument("NIFTY", "NSE", "123456789"), CandleInterval.FiveMinutes,
            new DateTimeOffset(2026, 12, 18, 9, 15, 0, TimeSpan.FromHours(5.5)),
            new DateTimeOffset(2026, 12, 24, 15, 30, 0, TimeSpan.FromHours(5.5)), CancellationToken.None));

        Assert.Equal(400, exception.HttpStatusCode);
        Assert.Equal("AB1004", exception.ProviderErrorCode);
        Assert.Contains("Invalid interval", exception.Message);
        Assert.DoesNotContain(fakeApiKey, exception.Message);
        Assert.DoesNotContain(fakeJwt, exception.Message);
        Assert.Equal("/rest/secure/angelbroking/historical/v1/getCandleData", exception.RequestPath);
        Assert.Equal("{\"exchange\":\"NSE\",\"symboltoken\":\"123456789\",\"interval\":\"FIVE_MINUTE\",\"fromdate\":\"2026-12-18 09:15\",\"todate\":\"2026-12-24 15:30\"}", exception.SanitizedRequestBody);

        var captured = Assert.Single(handler.Requests);
        Assert.EndsWith("/rest/secure/angelbroking/historical/v1/getCandleData", captured.Uri!.AbsolutePath);
        Assert.Equal("application/json", captured.ContentType);
        Assert.Equal("test-api-key", captured.Headers["X-PrivateKey"]);
        Assert.Equal("test-jwt", captured.Authorization!["Bearer ".Length..]);
        Assert.Equal("127.0.0.1", captured.Headers["X-ClientLocalIP"]);
        Assert.Equal("192.0.2.1", captured.Headers["X-ClientPublicIP"]);
        Assert.Equal("00:11:22:33:44:55", captured.Headers["X-MACAddress"]);
        Assert.Equal("USER", captured.Headers["X-UserType"]);
        Assert.Equal("WEB", captured.Headers["X-SourceID"]);
        Assert.Equal("{\"exchange\":\"NSE\",\"symboltoken\":\"123456789\",\"interval\":\"FIVE_MINUTE\",\"fromdate\":\"2026-12-18 09:15\",\"todate\":\"2026-12-24 15:30\"}", captured.Body);
        Assert.DoesNotContain("test-api-key", exception.SanitizedRequestBody, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Access denied because of exceeding access rate",true,"TEXT")]
    [InlineData("<html>Access denied because of exceeding access rate secret-reflected-jwt</html>",true,"HTML")]
    [InlineData("<html>Forbidden secret-reflected-jwt</html>",false,"HTML")]
    public async Task HistoricalSingleAttempt403RetainsSafeNonJsonDiagnostics(string body,bool throttle,string kind)
    {
        var handler=new QueueHandler(new HttpResponseMessage(HttpStatusCode.Forbidden){Content=new StringContent(body)});
        var client=new SmartApiHistoricalCandleClient(new HttpClient(handler),new TestSessionProvider(),new NoWaitRateLimiter(),
            new NoWaitRetryDelay(),Options.Create(ValidOptions()),NullLogger<SmartApiHistoricalCandleClient>.Instance,maximumAttempts:1);
        var t=new DateTimeOffset(2026,12,31,9,15,0,TimeSpan.FromHours(5.5));
        var error=await Assert.ThrowsAsync<SmartApiException>(()=>client.GetAsync(new("BEL","NSE","383"),CandleInterval.OneMinute,t,t.AddMinutes(29),default));
        Assert.Single(handler.Requests);
        Assert.Equal(throttle,error.IsTransient);
        Assert.Equal(throttle,error.HistoricalDiagnostics!.ExplicitThrottle);
        Assert.Equal(kind,error.HistoricalDiagnostics.ResponseKind);
        Assert.Equal(64,error.HistoricalDiagnostics.BodySha256.Length);
        Assert.DoesNotContain("secret-reflected-jwt",error.Message);
    }

    [Fact]
    public async Task RateLimiterStopsAtDocumentedTwoRequestsPerSecondLimit()
    {
        var limiter = new HistoricalRequestRateLimiter(TimeProvider.System);
        await limiter.WaitAsync(CancellationToken.None);
        await limiter.WaitAsync(CancellationToken.None);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => limiter.WaitAsync(cancellation.Token));
    }

    [Fact]
    public async Task EfRepositoryUpsertInsertsOnceAndCountsDuplicateCandles()
    {
        var options = new DbContextOptionsBuilder<MarketDataDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(x => x.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        await using var db = new MarketDataDbContext(options);
        var repository = new EfMarketCandleRepository(db);
        var candle = new MarketCandle("NIFTY", CandleInterval.OneMinute,
            new DateTimeOffset(2026, 12, 24, 3, 45, 0, TimeSpan.Zero), 100, 102, 99, 101, 0);

        var first = await repository.UpsertAsync(new[] { candle }, CancellationToken.None);
        var second = await repository.UpsertAsync(new[] { candle }, CancellationToken.None);

        Assert.Equal(new CandleUpsertResult(1, 0), first);
        Assert.Equal(new CandleUpsertResult(0, 1), second);
        Assert.Single(db.Candles);
    }

    [Fact]
    public async Task BackfillResumesAfterLastPersistedChunk()
    {
        var statuses = new MemoryStatusStore();
        var source = new FlakyHistoricalSource();
        var repository = new MemoryCandleRepository();
        var service = new HistoricalCandleBackfillService(new TestInstrumentResolver(), source, repository, statuses);
        var request = new BackfillRequest("NIFTY", CandleInterval.OneMinute,
            new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 1));

        await Assert.ThrowsAsync<SmartApiException>(() => service.RunAsync(request, CancellationToken.None));
        var plan = HistoricalCollectionPlanner.Create(new HistoricalCollectionPlanRequest(request.FromDate, request.ToDate, [request.Symbol], [request.Interval]));
        Assert.Equal(plan.Chunks.First(x => x.ExpectedSlots > 0).ToDate, (await statuses.GetAsync(CancellationToken.None))!.ProcessedToDate);
        var completed = await service.RunAsync(request, CancellationToken.None);

        Assert.Equal("Completed", completed.Status);
        Assert.Equal(plan.Chunks.Count(x => x.ExpectedSlots > 0) + 1, source.Calls);
    }

    private static SmartApiOptions ValidOptions() => new()
    {
        BaseUrl = "https://api.test",
        ApiKey = "test-api-key",
        ClientCode = "test-client",
        Pin = "test-pin",
        Totp = "123456",
        ClientLocalIp = "127.0.0.1",
        ClientPublicIp = "192.0.2.1",
        MacAddress = "00:11:22:33:44:55"
    };

    private static string CandleRow(string timestamp) =>
        $"[\"{timestamp}\",100,102,99,101,0]";

    private static HistoricalCandleParseResult ParseCandles(CandleInterval interval, params string[] rows)
    {
        using var json = JsonDocument.Parse("{\"data\":[" + string.Join(',', rows) + "]}");
        return SmartApiHistoricalCandleClient.ParseCandles(json.RootElement, "NIFTY", interval,
            new DateTimeOffset(2026, 12, 18, 9, 15, 0, TimeSpan.FromHours(5.5)),
            new DateTimeOffset(2026, 12, 24, 15, 30, 0, TimeSpan.FromHours(5.5)), DateTimeOffset.Parse("2026-12-25T00:00:00Z"));
    }

    private static HttpResponseMessage Json(HttpStatusCode code, string content) => new(code)
    {
        Content = new StringContent(content, Encoding.UTF8, "application/json")
    };

    private static string AuthResponse(DateTimeOffset expires, string jwt, string refresh, string feed) =>
        System.Text.Json.JsonSerializer.Serialize(new
        {
            status = true,
            data = new { jwtToken = MakeJwt(expires, jwt), refreshToken = refresh, feedToken = feed }
        });

    private static string MakeJwt(DateTimeOffset expires, string marker)
    {
        var payload = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{{\"exp\":{expires.ToUnixTimeSeconds()},\"sub\":\"{marker}\"}}"))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return $"header.{payload}.signature";
    }

    private sealed class MutableTimeProvider(DateTimeOffset initial) : TimeProvider
    {
        private DateTimeOffset _now = initial;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan by) => _now += by;
    }

    private sealed class QueueHandler(params HttpResponseMessage[] responses) : HttpMessageHandler
    {
        private readonly Queue<HttpResponseMessage> _responses = new(responses);
        public List<RequestInfo> Requests { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            var headers = request.Headers.ToDictionary(x => x.Key, x => string.Join(",", x.Value), StringComparer.OrdinalIgnoreCase);
            Requests.Add(new RequestInfo(request.RequestUri, request.Headers.Authorization?.ToString(), body,
                request.Content?.Headers.ContentType?.MediaType, headers));
            return _responses.Dequeue();
        }
    }

    private sealed record RequestInfo(Uri? Uri, string? Authorization, string? Body, string? ContentType,
        Dictionary<string, string> Headers);
    private sealed class TestSessionProvider : ISmartApiSessionProvider
    {
        public Task<SmartApiSession> GetValidSessionAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new SmartApiSession("test-jwt", "test-refresh", "test-feed", DateTimeOffset.UtcNow.AddHours(1)));
        public void Invalidate(SmartApiSession session) { }
    }
    private sealed class FixedSessionProvider(SmartApiSession session) : ISmartApiSessionProvider
    {
        public Task<SmartApiSession> GetValidSessionAsync(CancellationToken cancellationToken) => Task.FromResult(session);
        public void Invalidate(SmartApiSession value) { }
    }
    private sealed class NoWaitRateLimiter : IHistoricalRequestRateLimiter
    {
        public Task WaitAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
    private sealed class NoWaitRetryDelay : IRetryDelay
    {
        public Task WaitAsync(int attempt, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class MemoryStatusStore : IMarketCollectionStatusStore
    {
        private BackfillStatusDto? _value;
        public Task<BackfillStatusDto?> GetAsync(CancellationToken cancellationToken) => Task.FromResult(_value);
        public Task SetAsync(BackfillStatusDto status, CancellationToken cancellationToken) { _value = status; return Task.CompletedTask; }
    }
    private sealed class TestInstrumentResolver : IInstrumentResolver
    {
        public Task<ResolvedInstrument> ResolveAsync(string symbol, CancellationToken cancellationToken) =>
            Task.FromResult(new ResolvedInstrument("NIFTY", "NSE", "verified"));
    }
    private sealed class FlakyHistoricalSource : IHistoricalCandleSource
    {
        public int Calls { get; private set; }
        public Task<IReadOnlyList<MarketCandle>> GetAsync(ResolvedInstrument instrument, CandleInterval interval,
            DateTimeOffset fromLocal, DateTimeOffset toLocal, CancellationToken cancellationToken)
        {
            Calls++;
            if (Calls == 2) throw new SmartApiException("TEMP", "temporary failure", true);
            var from = NseCalendar.Date(fromLocal);
            var to = NseCalendar.Date(toLocal);
            IReadOnlyList<MarketCandle> bars = HistoricalCandleBackfillService.ExpectedStarts(instrument.Symbol, interval, from, to)
                .Select(x => new MarketCandle(instrument.Symbol, interval, x, 100, 101, 99, 100, 10,
                    true, CandleDataQuality.HistoricalValidated)).ToArray();
            return Task.FromResult(bars);
        }
    }
    private sealed class MemoryCandleRepository : IMarketCandleRepository
    {
        private readonly Dictionary<(string Symbol, CandleInterval Interval, DateTimeOffset Start), MarketCandle> _data = [];
        public Task<IReadOnlyList<MarketCandle>> GetAsync(string symbol, CandleInterval interval, DateTimeOffset fromUtc,
            DateTimeOffset toUtc, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<MarketCandle>>(_data.Values
                .Where(x => x.Symbol == symbol && x.Interval == interval && x.StartUtc >= fromUtc && x.StartUtc <= toUtc).ToArray());
        public Task<MarketCandle?> GetLatestAsync(string symbol, CandleInterval interval, CancellationToken cancellationToken) => Task.FromResult<MarketCandle?>(null);
        public Task<CandleUpsertResult> UpsertAsync(IReadOnlyCollection<MarketCandle> candles, CancellationToken cancellationToken)
        {
            var inserted = 0; var duplicates = 0;
            foreach (var candle in candles)
                if (_data.TryAdd((candle.Symbol, candle.Interval, candle.StartUtc), candle)) inserted++; else duplicates++;
            return Task.FromResult(new CandleUpsertResult(inserted, duplicates));
        }
    }
}
