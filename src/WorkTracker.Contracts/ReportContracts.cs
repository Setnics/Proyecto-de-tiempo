namespace WorkTracker.Contracts;

public sealed record TimeReportRowDto(
    DateOnly Date,
    Guid ProjectId,
    string ProjectName,
    int ProductiveDurationSeconds,
    int ObservedDurationSeconds);
