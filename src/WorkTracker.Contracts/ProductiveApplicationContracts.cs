namespace WorkTracker.Contracts;

public sealed record ProductiveApplicationDto(
    Guid Id,
    string DisplayName,
    string ProcessName,
    string? ExecutablePath,
    bool IsActive);

public sealed record SaveProductiveApplicationRequest(
    string DisplayName,
    string ProcessName,
    string? ExecutablePath,
    bool IsActive);
