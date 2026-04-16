namespace WorkTracker.Domain;

public sealed class ProductivityClassifier
{
    public bool IsProductive(ActiveWindowSnapshot window, IEnumerable<ProductiveApplication> productiveApplications)
    {
        if (string.IsNullOrWhiteSpace(window.ProcessName))
        {
            return false;
        }

        foreach (var application in productiveApplications)
        {
            if (!application.IsActive)
            {
                continue;
            }

            if (!ProcessMatches(window.ProcessName, application.ProcessName))
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(application.ExecutablePath))
            {
                return true;
            }

            if (PathMatches(window.ExecutablePath, application.ExecutablePath))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ProcessMatches(string activeProcessName, string configuredProcessName)
    {
        var active = NormalizeProcessName(activeProcessName);
        var configured = NormalizeProcessName(configuredProcessName);

        return string.Equals(active, configured, StringComparison.OrdinalIgnoreCase);
    }

    private static bool PathMatches(string? activePath, string configuredPath)
    {
        if (string.IsNullOrWhiteSpace(activePath))
        {
            return false;
        }

        return string.Equals(activePath.Trim(), configuredPath.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    public static string NormalizeProcessName(string processName)
    {
        var trimmed = processName.Trim();

        return trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? trimmed
            : $"{trimmed}.exe";
    }
}
