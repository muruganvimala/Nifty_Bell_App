using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NiftyPrediction.Application;

namespace NiftyPrediction.Infrastructure;

public sealed class AutomaticPredictionService(PredictionSchedule schedule, IServiceScopeFactory scopes,
    ILogger<AutomaticPredictionService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var start in schedule.ReadAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var service = scope.ServiceProvider.GetRequiredService<IMarketPredictionService>();
                await service.PredictLatestAsync("NIFTY", stoppingToken, expectedStart: start);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogWarning("Automatic prediction skipped or failed for {StartUtc} ({Type})",
                    start, ex.GetType().Name);
            }
        }
    }
}
