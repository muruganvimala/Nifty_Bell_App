using NiftyPrediction.Domain;

namespace NiftyPrediction.Application;

public sealed record HorizonScore(int Minutes, int Evaluated, int Correct, int Excluded, double? Accuracy);

public sealed class PredictionEvaluation(NseCalendar calendar)
{
    // V1 TargetGenerator default. The two longer horizons are diagnostic comparisons.
    public const decimal SidewaysThreshold = 0.0002m;

    public IReadOnlyList<HorizonScore> Score(IReadOnlyList<PredictionHistory> predictions,
        IEnumerable<MarketCandle> candles, DateTimeOffset now)
    {
        var bars = candles.GroupBy(c => c.StartUtc)
            .Where(g => g.Count() == 1 && calendar.ValidBar(g.First(), now))
            .ToDictionary(g => g.Key, g => g.First().Close);
        return new[] { 5, 15, 30 }.Select(minutes =>
        {
            int evaluated = 0, correct = 0;
            foreach (var prediction in predictions)
            {
                var start = prediction.InputCandleTimeUtc;
                var finish = start.AddMinutes(minutes);
                if (NseCalendar.Date(start) != NseCalendar.Date(finish) ||
                    !Enumerable.Range(0, minutes / 5 + 1).All(i => bars.ContainsKey(start.AddMinutes(i * 5))))
                    continue;
                var change = bars[finish] / bars[start] - 1m;
                var actual = change > SidewaysThreshold ? "UP" : change < -SidewaysThreshold ? "DOWN" : "SIDEWAYS";
                evaluated++;
                if (prediction.PredictionClass == actual) correct++;
            }
            return new HorizonScore(minutes, evaluated, correct, predictions.Count - evaluated,
                evaluated == 0 ? null : (double)correct / evaluated);
        }).ToArray();
    }
}
