using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public interface IPredictionHistoryStore
{
    Task<bool> TryInsertAsync(PredictionHistory prediction, CancellationToken token);
    Task<IReadOnlyList<PredictionHistory>> ReadAsync(int limit, DateTimeOffset? beforeUtc, CancellationToken token);
}

public interface IPredictionPublisher
{
    Task PublishAsync(PredictionHistory prediction, CancellationToken token);
}
