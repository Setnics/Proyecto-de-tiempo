namespace WorkTracker.Contracts;

public sealed record ProjectDto(Guid Id, string Name, string Status);

public sealed record CreateProjectRequest(string Name);

public sealed record ProjectMemberDto(Guid UserId, string Email, string DisplayName, DateTimeOffset AssignedAt);

public sealed record AddProjectMemberRequest(string Email);

public sealed record UserSummaryDto(Guid Id, string Email, string DisplayName);
