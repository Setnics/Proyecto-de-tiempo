using WorkTracker.Domain;

namespace WorkTracker.Tests;

public sealed class ProductivityClassifierTests
{
    [Fact]
    public void IsProductive_ReturnsTrue_WhenProcessMatchesConfiguredApplication()
    {
        var classifier = new ProductivityClassifier();
        var window = new ActiveWindowSnapshot("code", null, "Program.cs", DateTimeOffset.UtcNow);
        var applications = new[]
        {
            new ProductiveApplication
            {
                DisplayName = "Visual Studio Code",
                ProcessName = "Code.exe",
                IsActive = true
            }
        };

        var result = classifier.IsProductive(window, applications);

        Assert.True(result);
    }

    [Fact]
    public void IsProductive_ReturnsFalse_WhenApplicationIsInactive()
    {
        var classifier = new ProductivityClassifier();
        var window = new ActiveWindowSnapshot("chrome.exe", null, "Docs", DateTimeOffset.UtcNow);
        var applications = new[]
        {
            new ProductiveApplication
            {
                DisplayName = "Chrome",
                ProcessName = "chrome.exe",
                IsActive = false
            }
        };

        var result = classifier.IsProductive(window, applications);

        Assert.False(result);
    }

    [Fact]
    public void IsProductive_RequiresPathMatch_WhenExecutablePathIsConfigured()
    {
        var classifier = new ProductivityClassifier();
        var window = new ActiveWindowSnapshot("chrome.exe", @"C:\Tools\Chrome\chrome.exe", "Docs", DateTimeOffset.UtcNow);
        var applications = new[]
        {
            new ProductiveApplication
            {
                DisplayName = "Chrome locked path",
                ProcessName = "chrome.exe",
                ExecutablePath = @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                IsActive = true
            }
        };

        var result = classifier.IsProductive(window, applications);

        Assert.False(result);
    }
}
