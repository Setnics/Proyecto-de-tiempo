using System.Collections.Concurrent;
using WorkTracker.Contracts;

namespace WorkTracker.Client.Tracking;

public sealed class PendingSampleQueue
{
    private readonly ConcurrentQueue<PendingSample> _samples = new();

    public int Count => _samples.Count;

    public void Enqueue(Guid sessionId, SubmitActivitySampleRequest request)
    {
        _samples.Enqueue(new PendingSample(sessionId, request));
    }

    public bool TryDequeue(out PendingSample sample)
    {
        return _samples.TryDequeue(out sample!);
    }

    public void Requeue(PendingSample sample)
    {
        _samples.Enqueue(sample);
    }
}

public sealed record PendingSample(Guid SessionId, SubmitActivitySampleRequest Request);
