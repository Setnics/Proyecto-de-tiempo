namespace WorkTracker.Domain;

public sealed class ProductiveTimeCalculator
{
    public int SumProductiveSeconds(IEnumerable<ActivitySample> samples)
    {
        return samples.Where(sample => sample.IsProductive).Sum(sample => sample.DurationSeconds);
    }

    public int SumObservedSeconds(IEnumerable<ActivitySample> samples)
    {
        return samples.Sum(sample => sample.DurationSeconds);
    }
}
