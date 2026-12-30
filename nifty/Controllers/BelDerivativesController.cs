using Microsoft.AspNetCore.Mvc;
using NiftyPrediction.Infrastructure;
using NiftyPrediction.Domain;

namespace NseMcpApi.Controllers;

public sealed record DerivativeResponse(string Status,string DataQuality,DateTimeOffset? ObservationUtc,
    object? Measurement,string? MissingDataReason,BelDerivativesDiagnostics Diagnostics,
    DateOnly? Expiry=null,string? Coverage=null,bool ResearchOnly=true,string Symbol="BEL",
    string Source="SmartAPI",string FeatureVersion=DerivativeQuote.Version);

[ApiController,Route("api/bel/v2/derivatives")]
public sealed class BelDerivativesController(BelDerivativesService service):ControllerBase
{
    private DerivativeResponse Read(string part,DateOnly? expiry=null)
    {
        var v=service.Latest;
        var x=v?.Options.FirstOrDefault(c=>expiry==null || c.Chain.Expiry==expiry);
        var f=v?.Futures;
        var future=expiry==null || f?.Current?.Quote.Instrument.ExpiryDate==expiry?f?.Current:
            f?.Next?.Quote.Instrument.ExpiryDate==expiry?f?.Next:null;
        object? value=part switch {
            "contracts"=>service.Contracts,
            "status"=>v==null?null:service.Stats,
            "futures"=>expiry==null?f?.Current==null?null:f:future,
            "positioning"=>future?.Positioning,
            "chain"=>x?.Chain,
            "oi"=>x==null && future==null?null:new {future?.References,x?.Positioning,Strikes=x?.Chain.Contracts},
            "pcr"=>x?.Positioning,
            "iv"=>x?.Volatility.Status=="AVAILABLE"?x.Volatility:null,
            "divergence"=>v==null?null:new {v.Divergence,v.Futures,v.Options},
            "coverage"=>x==null?null:new {x.Chain.ExpectedLegs,x.Chain.FreshLegs,x.Chain.FreshQuoteLegs,x.Chain.StaleOrMissingLegs,x.Chain.SpotFresh,x.Chain.Strikes,Subscribed=x.Chain.Contracts.Length},
            _=>v
        };
        var status=!service.Enabled?"DISABLED":value==null?"UNAVAILABLE":"AVAILABLE";
        var quality=value==null?"UNAVAILABLE":part=="contracts"?"RESOLVED":
            part is "futures" or "positioning"?future?.Quality.DataQuality:
            x?.Chain.Coverage=="PARTIAL_CHAIN_PCR" || f?.Current?.Quality.DataQuality!="VALID"?"PARTIAL":"VALID";
        return new(status,quality??"UNAVAILABLE",part=="contracts"?service.Contracts?.MasterAvailableAtUtc:v?.DecisionUtc,value,
            value==null?(!service.Enabled?"COLLECTOR_DISABLED":service.Stats.LastReason??"NO_ELIGIBLE_OBSERVATION"):null,
            service.Stats,expiry??(part is "futures" or "positioning"?future?.Quote.Instrument.ExpiryDate:x?.Chain.Expiry),x?.Chain.Coverage);
    }
    [HttpGet] public DerivativeResponse Overview()=>Read("all");
    [HttpGet("status")] public DerivativeResponse StatusView()=>Read("status");
    [HttpGet("contracts")] public DerivativeResponse Contracts()=>Read("contracts");
    [HttpGet("futures")] public DerivativeResponse Futures(DateOnly? expiry=null)=>Read("futures",expiry);
    [HttpGet("futures/positioning")] public DerivativeResponse Positioning(DateOnly? expiry=null)=>Read("positioning",expiry);
    [HttpGet("options-chain")] public DerivativeResponse Chain(DateOnly? expiry=null)=>Read("chain",expiry);
    [HttpGet("open-interest")] public DerivativeResponse Interest(DateOnly? expiry=null)=>Read("oi",expiry);
    [HttpGet("pcr")] public DerivativeResponse PCR(DateOnly? expiry=null)=>Read("pcr",expiry);
    [HttpGet("volatility")] public DerivativeResponse IV(DateOnly? expiry=null)=>Read("iv",expiry);
    [HttpGet("divergence")] public DerivativeResponse Divergence()=>Read("divergence");
    [HttpGet("coverage")] public DerivativeResponse Coverage(DateOnly? expiry=null)=>Read("coverage",expiry);
}
