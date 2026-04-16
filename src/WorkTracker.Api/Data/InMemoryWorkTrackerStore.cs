using System.Text.Json;
using Microsoft.Extensions.Hosting;
using WorkTracker.Api.Security;
using WorkTracker.Contracts;
using WorkTracker.Domain;

namespace WorkTracker.Api.Data;

public sealed class InMemoryWorkTrackerStore : IWorkTrackerStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private readonly object _sync = new();
    private readonly ProductivityClassifier _classifier = new();
    private readonly string _dataPath;
    private readonly List<AppUser> _users = [];
    private readonly List<Project> _projects = [];
    private readonly List<ProjectMember> _projectMembers = [];
    private readonly List<ProductiveApplication> _productiveApplications = [];
    private readonly List<WorkSession> _workSessions = [];
    private readonly List<ActivitySample> _activitySamples = [];

    public InMemoryWorkTrackerStore(PasswordHasher passwordHasher, IHostEnvironment environment)
        : this(passwordHasher, environment.ContentRootPath)
    {
    }

    public InMemoryWorkTrackerStore(PasswordHasher passwordHasher, string contentRootPath)
    {
        _dataPath = Path.Combine(contentRootPath, "App_Data", "worktracker-dev.json");
        LoadOrSeed(passwordHasher);
    }

    public AppUser? FindUserByEmail(string email)
    {
        lock (_sync)
        {
            return _users.SingleOrDefault(user =>
                user.IsActive && string.Equals(user.Email, email.Trim(), StringComparison.OrdinalIgnoreCase));
        }
    }

    public AppUser? FindUserById(Guid userId)
    {
        lock (_sync)
        {
            return _users.SingleOrDefault(user => user.Id == userId && user.IsActive);
        }
    }

    public IReadOnlyList<UserSummaryDto> GetAllUsers()
    {
        lock (_sync)
        {
            return _users
                .Where(user => user.IsActive)
                .OrderBy(user => user.DisplayName)
                .Select(user => new UserSummaryDto(user.Id, user.Email, user.DisplayName))
                .ToArray();
        }
    }

    public IReadOnlyList<ProjectDto> GetProjects(Guid userId)
    {
        lock (_sync)
        {
            var memberProjectIds = _projectMembers
                .Where(member => member.UserId == userId)
                .Select(member => member.ProjectId)
                .ToHashSet();

            return _projects
                .Where(project => project.OwnerUserId == userId || memberProjectIds.Contains(project.Id))
                .OrderBy(project => project.Name)
                .Select(ToDto)
                .ToArray();
        }
    }

    public ProjectDto CreateProject(Guid userId, CreateProjectRequest request)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Name);

        var project = new Project
        {
            OwnerUserId = userId,
            Name = request.Name.Trim()
        };

        lock (_sync)
        {
            _projects.Add(project);
            SaveUnsafe();
            return ToDto(project);
        }
    }

    public void DeleteProject(Guid userId, Guid projectId)
    {
        lock (_sync)
        {
            var project = _projects.SingleOrDefault(item => item.Id == projectId && item.OwnerUserId == userId);
            if (project is null)
            {
                throw new InvalidOperationException("Project not found or access denied.");
            }

            var hasActiveSessions = _workSessions.Any(session =>
                session.ProjectId == projectId &&
                session.Status is SessionStatus.Tracking or SessionStatus.Paused);
            if (hasActiveSessions)
            {
                throw new InvalidOperationException("Cannot delete a project with active sessions.");
            }

            var sessionIds = _workSessions
                .Where(session => session.ProjectId == projectId)
                .Select(session => session.Id)
                .ToHashSet();

            _projects.Remove(project);
            _projectMembers.RemoveAll(member => member.ProjectId == projectId);
            _workSessions.RemoveAll(session => session.ProjectId == projectId);
            _activitySamples.RemoveAll(sample => sessionIds.Contains(sample.WorkSessionId));

            SaveUnsafe();
        }
    }

    public IReadOnlyList<ProjectMemberDto> GetProjectMembers(Guid requestingUserId, Guid projectId)
    {
        lock (_sync)
        {
            EnsureProjectAccessUnsafe(requestingUserId, projectId);

            var activeUsers = _users
                .Where(user => user.IsActive)
                .ToDictionary(user => user.Id);

            return _projectMembers
                .Where(member => member.ProjectId == projectId)
                .Where(member => activeUsers.ContainsKey(member.UserId))
                .OrderBy(member => activeUsers[member.UserId].DisplayName)
                .Select(member => ToDto(member, activeUsers[member.UserId]))
                .ToArray();
        }
    }

    public ProjectMemberDto AddProjectMember(Guid ownerUserId, Guid projectId, AddProjectMemberRequest request)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Email);

        lock (_sync)
        {
            EnsureProjectOwnerUnsafe(ownerUserId, projectId);

            var user = _users.SingleOrDefault(candidate =>
                candidate.IsActive &&
                string.Equals(candidate.Email, request.Email.Trim(), StringComparison.OrdinalIgnoreCase));
            if (user is null)
            {
                throw new ArgumentException($"No active user exists with email '{request.Email}'.");
            }

            var member = _projectMembers.SingleOrDefault(item =>
                item.ProjectId == projectId && item.UserId == user.Id);
            if (member is null)
            {
                member = new ProjectMember
                {
                    ProjectId = projectId,
                    UserId = user.Id,
                    AssignedBy = ownerUserId
                };

                _projectMembers.Add(member);
                SaveUnsafe();
            }

            return ToDto(member, user);
        }
    }

    public void RemoveProjectMember(Guid ownerUserId, Guid projectId, Guid memberUserId)
    {
        lock (_sync)
        {
            EnsureProjectOwnerUnsafe(ownerUserId, projectId);
            _projectMembers.RemoveAll(member => member.ProjectId == projectId && member.UserId == memberUserId);
            SaveUnsafe();
        }
    }

    public IReadOnlyList<ProductiveApplicationDto> GetProductiveApplications(Guid userId)
    {
        lock (_sync)
        {
            return _productiveApplications
                .Where(application => application.OwnerUserId == userId)
                .OrderBy(application => application.DisplayName)
                .Select(ToDto)
                .ToArray();
        }
    }

    public ProductiveApplicationDto SaveProductiveApplication(
        Guid userId,
        Guid? applicationId,
        SaveProductiveApplicationRequest request)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.DisplayName);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ProcessName);

        lock (_sync)
        {
            var application = applicationId.HasValue
                ? _productiveApplications.SingleOrDefault(item => item.Id == applicationId.Value && item.OwnerUserId == userId)
                : null;

            if (application is null)
            {
                application = new ProductiveApplication
                {
                    OwnerUserId = userId
                };
                _productiveApplications.Add(application);
            }

            application.DisplayName = request.DisplayName.Trim();
            application.ProcessName = ProductivityClassifier.NormalizeProcessName(request.ProcessName);
            application.ExecutablePath = string.IsNullOrWhiteSpace(request.ExecutablePath)
                ? null
                : request.ExecutablePath.Trim();
            application.IsActive = request.IsActive;

            SaveUnsafe();
            return ToDto(application);
        }
    }

    public void DeleteProductiveApplication(Guid userId, Guid applicationId)
    {
        lock (_sync)
        {
            var removed = _productiveApplications.RemoveAll(application =>
                application.Id == applicationId && application.OwnerUserId == userId);

            if (removed == 0)
            {
                throw new InvalidOperationException("Application not found or access denied.");
            }

            SaveUnsafe();
        }
    }

    public WorkSessionDto StartSession(Guid userId, StartSessionRequest request)
    {
        lock (_sync)
        {
            var projectExists = _projects.Any(project =>
                project.Id == request.ProjectId &&
                project.Status == ProjectStatus.Active &&
                (project.OwnerUserId == userId ||
                 _projectMembers.Any(member => member.ProjectId == project.Id && member.UserId == userId)));

            if (!projectExists)
            {
                throw new InvalidOperationException("Project is not active or does not exist.");
            }

            foreach (var openSession in _workSessions.Where(session =>
                         session.UserId == userId && session.Status is SessionStatus.Tracking or SessionStatus.Paused))
            {
                openSession.EndedAt = request.StartedAt ?? DateTimeOffset.UtcNow;
                openSession.Status = SessionStatus.Completed;
            }

            var session = new WorkSession
            {
                UserId = userId,
                ProjectId = request.ProjectId,
                StartedAt = request.StartedAt ?? DateTimeOffset.UtcNow,
                Status = SessionStatus.Tracking
            };

            _workSessions.Add(session);
            SaveUnsafe();

            return ToDto(session);
        }
    }

    public ActivitySampleDto AddActivitySample(Guid userId, Guid sessionId, SubmitActivitySampleRequest request)
    {
        if (request.DurationSeconds <= 0 || request.DurationSeconds > 300)
        {
            throw new InvalidOperationException("Duration must be between 1 and 300 seconds.");
        }

        lock (_sync)
        {
            var session = _workSessions.SingleOrDefault(item => item.Id == sessionId && item.UserId == userId);
            if (session is null || session.Status != SessionStatus.Tracking)
            {
                throw new InvalidOperationException("Session is not tracking.");
            }

            var productiveApps = _productiveApplications.Where(application => application.OwnerUserId == userId).ToArray();
            var snapshot = new ActiveWindowSnapshot(
                request.ProcessName,
                request.ExecutablePath,
                request.WindowTitle,
                request.CapturedAt);

            var sample = new ActivitySample
            {
                WorkSessionId = sessionId,
                CapturedAt = request.CapturedAt,
                ProcessName = ProductivityClassifier.NormalizeProcessName(request.ProcessName),
                ExecutablePath = request.ExecutablePath,
                WindowTitle = request.WindowTitle,
                DurationSeconds = request.DurationSeconds,
                IsProductive = _classifier.IsProductive(snapshot, productiveApps)
            };

            _activitySamples.Add(sample);
            session.ObservedDurationSeconds += sample.DurationSeconds;
            if (sample.IsProductive)
            {
                session.ProductiveDurationSeconds += sample.DurationSeconds;
            }

            SaveUnsafe();
            return ToDto(sample);
        }
    }

    public WorkSessionDto StopSession(Guid userId, Guid sessionId, StopSessionRequest request)
    {
        lock (_sync)
        {
            var session = _workSessions.SingleOrDefault(item => item.Id == sessionId && item.UserId == userId);
            if (session is null)
            {
                throw new InvalidOperationException("Session does not exist.");
            }

            session.EndedAt = request.EndedAt ?? DateTimeOffset.UtcNow;
            session.Status = SessionStatus.Completed;

            SaveUnsafe();
            return ToDto(session);
        }
    }

    public IReadOnlyList<TimeReportRowDto> GetTimeReport(Guid userId, DateOnly from, DateOnly to)
    {
        lock (_sync)
        {
            var projectNames = _projects
                .ToDictionary(project => project.Id, project => project.Name);

            return _workSessions
                .Where(session => session.UserId == userId)
                .Where(session =>
                {
                    var sessionDate = DateOnly.FromDateTime(session.StartedAt.LocalDateTime);
                    return sessionDate >= from && sessionDate <= to;
                })
                .GroupBy(session => new
                {
                    Date = DateOnly.FromDateTime(session.StartedAt.LocalDateTime),
                    session.ProjectId
                })
                .Select(group => new TimeReportRowDto(
                    group.Key.Date,
                    group.Key.ProjectId,
                    projectNames.GetValueOrDefault(group.Key.ProjectId, "Unknown project"),
                    group.Sum(session => session.ProductiveDurationSeconds),
                    group.Sum(session => session.ObservedDurationSeconds)))
                .OrderBy(row => row.Date)
                .ThenBy(row => row.ProjectName)
                .ToArray();
        }
    }

    private void LoadOrSeed(PasswordHasher passwordHasher)
    {
        if (File.Exists(_dataPath))
        {
            var json = File.ReadAllText(_dataPath);
            var snapshot = JsonSerializer.Deserialize<WorkTrackerDataSnapshot>(json, JsonOptions);
            if (snapshot is not null && snapshot.Users.Count > 0)
            {
                _users.AddRange(snapshot.Users);
                _projects.AddRange(snapshot.Projects);
                _projectMembers.AddRange(snapshot.ProjectMembers);
                _productiveApplications.AddRange(snapshot.ProductiveApplications);
                _workSessions.AddRange(snapshot.WorkSessions);
                _activitySamples.AddRange(snapshot.ActivitySamples);
                return;
            }
        }

        Seed(passwordHasher);
        SaveUnsafe();
    }

    private void Seed(PasswordHasher passwordHasher)
    {
        var user = new AppUser
        {
            Email = "admin@example.com",
            DisplayName = "Admin",
            PasswordHash = passwordHasher.Hash("Password123!")
        };

        _users.Add(user);

        _projects.AddRange(
        [
            new Project { OwnerUserId = user.Id, Name = "Proyecto Demo" },
            new Project { OwnerUserId = user.Id, Name = "Soporte" }
        ]);

        _productiveApplications.AddRange(
        [
            new ProductiveApplication { OwnerUserId = user.Id, DisplayName = "Visual Studio Code", ProcessName = "Code.exe" },
            new ProductiveApplication { OwnerUserId = user.Id, DisplayName = "Visual Studio", ProcessName = "devenv.exe" },
            new ProductiveApplication { OwnerUserId = user.Id, DisplayName = "Microsoft Excel", ProcessName = "EXCEL.exe" },
            new ProductiveApplication { OwnerUserId = user.Id, DisplayName = "Microsoft Word", ProcessName = "WINWORD.exe" },
            new ProductiveApplication { OwnerUserId = user.Id, DisplayName = "Google Chrome", ProcessName = "chrome.exe" }
        ]);
    }

    private void SaveUnsafe()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_dataPath)!);
        var snapshot = new WorkTrackerDataSnapshot
        {
            Users = _users,
            Projects = _projects,
            ProjectMembers = _projectMembers,
            ProductiveApplications = _productiveApplications,
            WorkSessions = _workSessions,
            ActivitySamples = _activitySamples
        };

        var json = JsonSerializer.Serialize(snapshot, JsonOptions);
        File.WriteAllText(_dataPath, json);
    }

    private static ProjectDto ToDto(Project project)
    {
        return new ProjectDto(project.Id, project.Name, project.Status.ToString());
    }

    private static ProductiveApplicationDto ToDto(ProductiveApplication application)
    {
        return new ProductiveApplicationDto(
            application.Id,
            application.DisplayName,
            application.ProcessName,
            application.ExecutablePath,
            application.IsActive);
    }

    private static WorkSessionDto ToDto(WorkSession session)
    {
        return new WorkSessionDto(
            session.Id,
            session.ProjectId,
            session.StartedAt,
            session.EndedAt,
            session.Status.ToString(),
            session.ProductiveDurationSeconds,
            session.ObservedDurationSeconds);
    }

    private static ActivitySampleDto ToDto(ActivitySample sample)
    {
        return new ActivitySampleDto(
            sample.Id,
            sample.WorkSessionId,
            sample.CapturedAt,
            sample.ProcessName,
            sample.WindowTitle,
            sample.IsProductive,
            sample.DurationSeconds);
    }

    private static ProjectMemberDto ToDto(ProjectMember member, AppUser user)
    {
        return new ProjectMemberDto(user.Id, user.Email, user.DisplayName, member.AssignedAt);
    }

    private void EnsureProjectAccessUnsafe(Guid userId, Guid projectId)
    {
        var hasAccess = _projects.Any(project =>
            project.Id == projectId &&
            (project.OwnerUserId == userId ||
             _projectMembers.Any(member => member.ProjectId == projectId && member.UserId == userId)));

        if (!hasAccess)
        {
            throw new InvalidOperationException("Project not found or access denied.");
        }
    }

    private void EnsureProjectOwnerUnsafe(Guid ownerUserId, Guid projectId)
    {
        var isOwner = _projects.Any(project => project.Id == projectId && project.OwnerUserId == ownerUserId);
        if (!isOwner)
        {
            throw new InvalidOperationException("Only the project owner can manage members.");
        }
    }

    private sealed class WorkTrackerDataSnapshot
    {
        public List<AppUser> Users { get; set; } = [];
        public List<Project> Projects { get; set; } = [];
        public List<ProjectMember> ProjectMembers { get; set; } = [];
        public List<ProductiveApplication> ProductiveApplications { get; set; } = [];
        public List<WorkSession> WorkSessions { get; set; } = [];
        public List<ActivitySample> ActivitySamples { get; set; } = [];
    }

    private sealed class ProjectMember
    {
        public Guid ProjectId { get; set; }
        public Guid UserId { get; set; }
        public Guid AssignedBy { get; set; }
        public DateTimeOffset AssignedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}
