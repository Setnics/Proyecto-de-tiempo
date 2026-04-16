using WorkTracker.Contracts;
using WorkTracker.Domain;

namespace WorkTracker.Api.Data;

/// <summary>
/// Contrato del almacén de datos de WorkTracker.
/// Toda la lógica de negocio de la API depende de esta abstracción,
/// permitiendo intercambiar la implementación (in-memory, Supabase, etc.)
/// sin tocar los endpoints.
/// </summary>
public interface IWorkTrackerStore
{
    // ── Usuarios ──────────────────────────────────────────────────────────
    AppUser? FindUserByEmail(string email);
    AppUser? FindUserById(Guid userId);
    IReadOnlyList<UserSummaryDto> GetAllUsers();

    // ── Proyectos ─────────────────────────────────────────────────────────
    IReadOnlyList<ProjectDto> GetProjects(Guid userId);
    ProjectDto CreateProject(Guid userId, CreateProjectRequest request);
    void DeleteProject(Guid userId, Guid projectId);

    // ── Membresía de proyectos ────────────────────────────────────────────
    IReadOnlyList<ProjectMemberDto> GetProjectMembers(Guid requestingUserId, Guid projectId);
    ProjectMemberDto AddProjectMember(Guid ownerUserId, Guid projectId, AddProjectMemberRequest request);
    void RemoveProjectMember(Guid ownerUserId, Guid projectId, Guid memberUserId);

    // ── Apps productivas ──────────────────────────────────────────────────
    IReadOnlyList<ProductiveApplicationDto> GetProductiveApplications(Guid userId);
    ProductiveApplicationDto SaveProductiveApplication(Guid userId, Guid? applicationId, SaveProductiveApplicationRequest request);
    void DeleteProductiveApplication(Guid userId, Guid applicationId);

    // ── Tracking ──────────────────────────────────────────────────────────
    WorkSessionDto StartSession(Guid userId, StartSessionRequest request);
    ActivitySampleDto AddActivitySample(Guid userId, Guid sessionId, SubmitActivitySampleRequest request);
    WorkSessionDto StopSession(Guid userId, Guid sessionId, StopSessionRequest request);

    // ── Reportes ──────────────────────────────────────────────────────────
    IReadOnlyList<TimeReportRowDto> GetTimeReport(Guid userId, DateOnly from, DateOnly to);
}
