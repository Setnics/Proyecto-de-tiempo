using WorkTracker.Client.Api;
using WorkTracker.Client.Infrastructure;
using WorkTracker.Contracts;

namespace WorkTracker.Client.Tracking;

public sealed class TrackingCoordinator : IAsyncDisposable
{
    private static readonly TimeSpan SampleInterval = TimeSpan.FromSeconds(5);

    private readonly WorkTrackerApiClient _apiClient;
    private readonly IActiveWindowProvider _activeWindowProvider;
    private readonly PendingSampleQueue _pendingSampleQueue;
    private CancellationTokenSource? _loopCancellation;
    private Task? _loopTask;
    private WorkSessionDto? _currentSession;

    public TrackingCoordinator(
        WorkTrackerApiClient apiClient,
        IActiveWindowProvider activeWindowProvider,
        PendingSampleQueue pendingSampleQueue)
    {
        _apiClient = apiClient;
        _activeWindowProvider = activeWindowProvider;
        _pendingSampleQueue = pendingSampleQueue;
    }

    public event EventHandler<TrackingStatusChangedEventArgs>? StatusChanged;

    public bool IsTracking => _loopCancellation is not null && _currentSession is not null;

    public async Task StartAsync(Guid projectId, CancellationToken cancellationToken)
    {
        await StopAsync(cancellationToken);

        _currentSession = await _apiClient.StartSessionAsync(projectId, cancellationToken);
        _loopCancellation = new CancellationTokenSource();
        _loopTask = RunLoopAsync(_loopCancellation.Token);

        Publish("Tracking", "Tracking started.", null, null);
    }

    public async Task PauseAsync()
    {
        if (_loopCancellation is null)
        {
            return;
        }

        await CancelLoopAsync();
        Publish("Paused", "Tracking paused.", null, null);
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_currentSession is null)
        {
            return;
        }

        await CancelLoopAsync();
        await FlushPendingSamplesAsync(cancellationToken);
        await _apiClient.StopSessionAsync(_currentSession.Id, cancellationToken);
        _currentSession = null;

        Publish("Stopped", "Tracking stopped.", null, null);
    }

    public async ValueTask DisposeAsync()
    {
        await CancelLoopAsync();
    }

    private async Task RunLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var timer = new PeriodicTimer(SampleInterval);
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                await CaptureAndSendSampleAsync(cancellationToken);
                await FlushPendingSamplesAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task CaptureAndSendSampleAsync(CancellationToken cancellationToken)
    {
        if (_currentSession is null)
        {
            return;
        }

        var activeWindow = _activeWindowProvider.GetActiveWindow();
        var request = new SubmitActivitySampleRequest(
            activeWindow.CapturedAt,
            activeWindow.ProcessName,
            activeWindow.ExecutablePath,
            activeWindow.WindowTitle,
            (int)SampleInterval.TotalSeconds);

        try
        {
            var sample = await _apiClient.SubmitSampleAsync(_currentSession.Id, request, cancellationToken);
            Publish(
                "Tracking",
                sample.IsProductive ? "Productive time counted." : "Active app is not marked productive.",
                activeWindow.ProcessName,
                sample.IsProductive);
        }
        catch when (!cancellationToken.IsCancellationRequested)
        {
            _pendingSampleQueue.Enqueue(_currentSession.Id, request);
            Publish("Offline", $"Connection issue. Pending samples: {_pendingSampleQueue.Count}.", activeWindow.ProcessName, null);
        }
    }

    private async Task FlushPendingSamplesAsync(CancellationToken cancellationToken)
    {
        while (_pendingSampleQueue.TryDequeue(out var sample))
        {
            try
            {
                await _apiClient.SubmitSampleAsync(sample.SessionId, sample.Request, cancellationToken);
            }
            catch when (!cancellationToken.IsCancellationRequested)
            {
                _pendingSampleQueue.Requeue(sample);
                return;
            }
        }
    }

    private async Task CancelLoopAsync()
    {
        if (_loopCancellation is null)
        {
            return;
        }

        await _loopCancellation.CancelAsync();
        if (_loopTask is not null)
        {
            await _loopTask;
        }

        _loopCancellation.Dispose();
        _loopCancellation = null;
        _loopTask = null;
    }

    private void Publish(string state, string message, string? activeProcessName, bool? isProductive)
    {
        StatusChanged?.Invoke(
            this,
            new TrackingStatusChangedEventArgs(
                state,
                message,
                activeProcessName,
                isProductive,
                _pendingSampleQueue.Count));
    }
}

public sealed record TrackingStatusChangedEventArgs(
    string State,
    string Message,
    string? ActiveProcessName,
    bool? IsProductive,
    int PendingSamples);
