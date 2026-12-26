using Microsoft.Extensions.Logging;
using NiftyPrediction.Application;
using NiftyPrediction.Domain;

namespace NiftyPrediction.Infrastructure;

public static class ReconnectBackoffPolicy
{
    public static int NextDelaySeconds(int currentDelaySeconds, int maximumDelaySeconds)
    {
        var maximum = Math.Clamp(maximumDelaySeconds, 1, 300);
        return Math.Min(Math.Max(1, currentDelaySeconds) * 2, maximum);
    }
}

public sealed class LiveCandlePersistence(IRetryDelay retryDelay, ILogger<LiveCandlePersistence> logger)
{
    public async Task PersistWithRetryAsync(
        IReadOnlyCollection<MarketCandle> batch,
        Func<IReadOnlyCollection<MarketCandle>, CancellationToken, Task> upsert,
        CancellationToken cancellationToken)
    {
        var attempt = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await upsert(batch, cancellationToken);
                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception exception)
            {
                attempt++;
                logger.LogError("Could not persist finalized candle batch ({ExceptionType}); retaining batch and retrying",
                    exception.GetType().Name);
                await retryDelay.WaitAsync(Math.Min(attempt, 5), cancellationToken);
            }
        }
    }
}
