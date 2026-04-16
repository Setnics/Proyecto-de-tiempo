using WorkTracker.Domain;

namespace WorkTracker.Client.Infrastructure;

public interface IActiveWindowProvider
{
    ActiveWindowSnapshot GetActiveWindow();
}
