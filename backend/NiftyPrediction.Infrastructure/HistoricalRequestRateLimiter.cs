namespace NiftyPrediction.Infrastructure;

public interface IHistoricalRequestRateLimiter
{
    Task WaitAsync(CancellationToken cancellationToken);
}

public interface IRetryDelay
{
    Task WaitAsync(int attempt, CancellationToken cancellationToken);
}

public sealed class ExponentialBackoffDelay(TimeProvider timeProvider) : IRetryDelay
{
    public Task WaitAsync(int attempt, CancellationToken cancellationToken)
    {
        var ceiling = Math.Min(30, Math.Pow(2, Math.Clamp(attempt, 1, 10)));
        var seconds = ceiling * (0.75 + Random.Shared.NextDouble() * 0.5);
        return Task.Delay(TimeSpan.FromSeconds(seconds), timeProvider, cancellationToken);
    }
}

public sealed class HistoricalRequestRateLimiter(TimeProvider timeProvider) : IHistoricalRequestRateLimiter
{
    public const int RequestsPerSecond = 2;
    public const int RequestsPerMinute = 40;
    public const int RequestsPerHour = 2000;
    private readonly Queue<DateTimeOffset> _requests = new();
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task WaitAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            while (true)
            {
                var now = timeProvider.GetUtcNow();
                while (_requests.TryPeek(out var oldest) && now - oldest >= TimeSpan.FromHours(1))
                    _requests.Dequeue();

                var recentSecond = _requests.Count(x => now - x < TimeSpan.FromSeconds(1));
                var recentMinute = _requests.Count(x => now - x < TimeSpan.FromMinutes(1));
                var recentHour = _requests.Count;
                if (recentSecond < RequestsPerSecond && recentMinute < RequestsPerMinute && recentHour < RequestsPerHour)
                {
                    _requests.Enqueue(now);
                    return;
                }

                var delay = TimeSpan.Zero;
                if (recentSecond >= RequestsPerSecond)
                    delay = Max(delay, _requests.Where(x => now - x < TimeSpan.FromSeconds(1)).Min().AddSeconds(1) - now);
                if (recentMinute >= RequestsPerMinute)
                    delay = Max(delay, _requests.Where(x => now - x < TimeSpan.FromMinutes(1)).Min().AddMinutes(1) - now);
                if (recentHour >= RequestsPerHour)
                    delay = Max(delay, _requests.Peek().AddHours(1) - now);
                await Task.Delay(delay, timeProvider, cancellationToken);
            }
        }
        finally { _gate.Release(); }
    }

    private static TimeSpan Max(TimeSpan left, TimeSpan right) => left > right ? left : right;
}
