using WorkTracker.Domain;

namespace WorkTracker.Tests;

public sealed class ProductiveTimeCalculatorTests
{
    [Fact]
    public void SumProductiveSeconds_CountsOnlyProductiveSamples()
    {
        var calculator = new ProductiveTimeCalculator();
        var samples = new[]
        {
            new ActivitySample { IsProductive = true, DurationSeconds = 5 },
            new ActivitySample { IsProductive = false, DurationSeconds = 5 },
            new ActivitySample { IsProductive = true, DurationSeconds = 10 }
        };

        var productiveSeconds = calculator.SumProductiveSeconds(samples);

        Assert.Equal(15, productiveSeconds);
    }

    [Fact]
    public void SumObservedSeconds_CountsEverySample()
    {
        var calculator = new ProductiveTimeCalculator();
        var samples = new[]
        {
            new ActivitySample { IsProductive = true, DurationSeconds = 5 },
            new ActivitySample { IsProductive = false, DurationSeconds = 5 },
            new ActivitySample { IsProductive = true, DurationSeconds = 10 }
        };

        var observedSeconds = calculator.SumObservedSeconds(samples);

        Assert.Equal(20, observedSeconds);
    }
}
