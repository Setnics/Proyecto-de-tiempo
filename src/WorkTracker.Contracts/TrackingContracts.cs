namespace WorkTracker.Contracts;

public sealed record StartSessionRequest(Guid ProjectId, DateTimeOffset? StartedAt);

public sealed record WorkSessionDto(
    Guid Id,
    Guid ProjectId,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    string Status,
    int ProductiveDurationSeconds,
    int ObservedDurationSeconds);

public sealed record SubmitActivitySampleRequest(
    DateTimeOffset CapturedAt,
    string ProcessName,
    string? ExecutablePath,
    string? WindowTitle,
    int DurationSeconds);

public sealed record ActivitySampleDto(
    Guid Id,
    Guid WorkSessionId,
    DateTimeOffset CapturedAt,
    string ProcessName,
    string? WindowTitle,
    bool IsProductive,
    int DurationSeconds);

public sealed record StopSessionRequest(DateTimeOffset? EndedAt);
