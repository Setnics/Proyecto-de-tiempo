namespace WorkTracker.Domain;

public enum ProjectStatus
{
    Active = 0,
    Archived = 1
}

public enum SessionStatus
{
    Tracking = 0,
    Paused = 1,
    Completed = 2,
    Offline = 3
}

public sealed class AppUser
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Email { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}

public sealed class Project
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerUserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public ProjectStatus Status { get; set; } = ProjectStatus.Active;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class ProductiveApplication
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerUserId { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public string ProcessName { get; set; } = string.Empty;
    public string? ExecutablePath { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class WorkSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid ProjectId { get; set; }
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? EndedAt { get; set; }
    public SessionStatus Status { get; set; } = SessionStatus.Tracking;
    public int ProductiveDurationSeconds { get; set; }
    public int ObservedDurationSeconds { get; set; }
}

public sealed class ActivitySample
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WorkSessionId { get; set; }
    public DateTimeOffset CapturedAt { get; set; } = DateTimeOffset.UtcNow;
    public string ProcessName { get; set; } = string.Empty;
    public string? ExecutablePath { get; set; }
    public string? WindowTitle { get; set; }
    public bool IsProductive { get; set; }
    public int DurationSeconds { get; set; }
}

public sealed record ActiveWindowSnapshot(
    string ProcessName,
    string? ExecutablePath,
    string? WindowTitle,
    DateTimeOffset CapturedAt);
