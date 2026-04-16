using Npgsql;
using WorkTracker.Api.Security;
using WorkTracker.Contracts;
using WorkTracker.Domain;

namespace WorkTracker.Api.Data;

/// <summary>
/// Implementación del store respaldada por Supabase (PostgreSQL vía Npgsql).
/// Cada mutación es atómica a nivel de transacción de base de datos.
/// </summary>
public sealed class SupabaseWorkTrackerStore : IWorkTrackerStore, IAsyncDisposable
{
    private readonly NpgsqlDataSource _db;
    private readonly ProductivityClassifier _classifier = new();

    public SupabaseWorkTrackerStore(IConfiguration configuration, PasswordHasher passwordHasher)
    {
        var connectionString = configuration.GetConnectionString("Supabase")
            ?? throw new InvalidOperationException("Falta ConnectionStrings:Supabase en appsettings.json");

        _db = NpgsqlDataSource.Create(connectionString);
        SeedAdminUser(passwordHasher);
    }

    // ── Seed ─────────────────────────────────────────────────────────────────

    private void SeedAdminUser(PasswordHasher hasher)
    {
        const string sql = """
            INSERT INTO wt_users (email, display_name, password_hash)
            VALUES (@email, @name, @hash)
            ON CONFLICT (email) DO NOTHING
            """;

        using var cmd = _db.CreateCommand(sql);
        cmd.Parameters.AddWithValue("email", "admin@example.com");
        cmd.Parameters.AddWithValue("name", "Admin");
        cmd.Parameters.AddWithValue("hash", hasher.Hash("Password123!"));
        cmd.ExecuteNonQuery();
    }

    // ── Usuarios ──────────────────────────────────────────────────────────────

    public AppUser? FindUserByEmail(string email)
    {
        const string sql = """
            SELECT id, email, display_name, password_hash, is_active
            FROM wt_users
            WHERE is_active = TRUE AND LOWER(TRIM(email)) = LOWER(TRIM(@email))
            LIMIT 1
            """;

        using var cmd = _db.CreateCommand(sql);
        cmd.Parameters.AddWithValue("email", email);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? MapUser(reader) : null;
    }

    public AppUser? FindUserById(Guid userId)
    {
        const string sql = """
            SELECT id, email, display_name, password_hash, is_active
            FROM wt_users
            WHERE id = @id AND is_active = TRUE
            LIMIT 1
            """;

        using var cmd = _db.CreateCommand(sql);
        cmd.Parameters.AddWithValue("id", userId);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? MapUser(reader) : null;
    }

    public IReadOnlyList<UserSummaryDto> GetAllUsers()
    {
        const string sql = """
            SELECT id, email, display_name
            FROM wt_users
            WHERE is_active = TRUE
            ORDER BY display_name
            """;

        using var cmd = _db.CreateCommand(sql);
        using var reader = cmd.ExecuteReader();
        var results = new List<UserSummaryDto>();
        while (reader.Read())
        {
            results.Add(new UserSummaryDto(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetString(2)));
        }

        return results;
    }

    // ── Proyectos ─────────────────────────────────────────────────────────────

    public IReadOnlyList<ProjectDto> GetProjects(Guid userId)
    {
        // El usuario ve sus proyectos propios + los que tiene como miembro
        const string sql = """
            SELECT DISTINCT p.id, p.name, p.status
            FROM wt_projects p
            LEFT JOIN wt_project_members m ON m.project_id = p.id AND m.user_id = @uid
            WHERE p.owner_user_id = @uid OR m.user_id = @uid
            ORDER BY p.name
            """;

        using var cmd = _db.CreateCommand(sql);
        cmd.Parameters.AddWithValue("uid", userId);
        using var reader = cmd.ExecuteReader();
        var results = new List<ProjectDto>();
        while (reader.Read())
        {
            results.Add(new ProjectDto(reader.GetGuid(0), reader.GetString(1), reader.GetString(2)));
        }

        return results;
    }

    public ProjectDto CreateProject(Guid userId, CreateProjectRequest request)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Name);

        const string sql = """
            INSERT INTO wt_projects (owner_user_id, name, status)
            VALUES (@uid, @name, 'Active')
            RETURNING id, name, status
            """;

        using var cmd = _db.CreateCommand(sql);
        cmd.Parameters.AddWithValue("uid", userId);
        cmd.Parameters.AddWithValue("name", request.Name.Trim());
        using var reader = cmd.ExecuteReader();
        reader.Read();
        return new ProjectDto(reader.GetGuid(0), reader.GetString(1), reader.GetString(2));
    }

    public void DeleteProject(Guid userId, Guid projectId)
    {
        // Sólo el dueño puede eliminar; no puede eliminar si hay sesiones activas
        const string checkSql = """
            SELECT COUNT(*) FROM wt_work_sessions
            WHERE project_id = @pid AND status IN ('Tracking', 'Paused')
            """;

        using var checkCmd = _db.CreateCommand(checkSql);
        checkCmd.Parameters.AddWithValue("pid", projectId);
        var activeSessions = (long)(checkCmd.ExecuteScalar() ?? 0L);
        if (activeSessions > 0)
        {
            throw new InvalidOperationException("No se puede eliminar un proyecto con sesiones activas.");
        }

        const string sql = """
            DELETE FROM wt_projects
            WHERE id = @pid AND owner_user_id = @uid
            """;

        using var cmd = _db.CreateCommand(sql);
        cmd.Parameters.AddWithValue("pid", projectId);
        cmd.Parameters.AddWithValue("uid", userId);
        var rows = cmd.ExecuteNonQuery();
        if (rows == 0)
        {
            throw new InvalidOperationException("Proyecto no encontrado o sin permisos.");
        }
    }

    // ── Membresía ─────────────────────────────────────────────────────────────

    public IReadOnlyList<ProjectMemberDto> GetProjectMembers(Guid requestingUserId, Guid projectId)
    {
        const string sql = """
            SELECT u.id, u.email, u.display_name, m.assigned_at
            FROM wt_project_members m
            JOIN wt_users u ON u.id = m.user_id
            WHERE m.project_id = @pid
            ORDER BY u.display_name
            """;

        using var cmd = _db.CreateCommand(sql);
        cmd.Parameters.AddWithValue("pid", projectId);
        using var reader = cmd.ExecuteReader();
        var results = new List<ProjectMemberDto>();
        while (reader.Read())
        {
            results.Add(new ProjectMemberDto(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetFieldValue<DateTimeOffset>(3)));
        }

        return results;
    }

    public ProjectMemberDto AddProjectMember(Guid ownerUserId, Guid projectId, AddProjectMemberRequest request)
    {
        // Verificar que el proyecto pertenece al solicitante
        const string checkOwner = """
            SELECT COUNT(*) FROM wt_projects WHERE id = @pid AND owner_user_id = @uid
            """;
        using var ownCmd = _db.CreateCommand(checkOwner);
        ownCmd.Parameters.AddWithValue("pid", projectId);
        ownCmd.Parameters.AddWithValue("uid", ownerUserId);
        if ((long)(ownCmd.ExecuteScalar() ?? 0L) == 0)
        {
            throw new InvalidOperationException("Solo el dueño del proyecto puede asignar miembros.");
        }

        const string findUser = """
            SELECT id, email, display_name FROM wt_users
            WHERE LOWER(TRIM(email)) = LOWER(TRIM(@email)) AND is_active = TRUE
            LIMIT 1
            """;
        using var findCmd = _db.CreateCommand(findUser);
        findCmd.Parameters.AddWithValue("email", request.Email);
        using var findReader = findCmd.ExecuteReader();
        if (!findReader.Read())
        {
            throw new ArgumentException($"No existe un usuario activo con el correo '{request.Email}'.");
        }

        var memberId = findReader.GetGuid(0);
        var memberEmail = findReader.GetString(1);
        var memberName = findReader.GetString(2);
        findReader.Close();

        const string insertSql = """
            INSERT INTO wt_project_members (project_id, user_id, assigned_by)
            VALUES (@pid, @uid, @by)
            ON CONFLICT DO NOTHING
            RETURNING assigned_at
            """;
        using var insCmd = _db.CreateCommand(insertSql);
        insCmd.Parameters.AddWithValue("pid", projectId);
        insCmd.Parameters.AddWithValue("uid", memberId);
        insCmd.Parameters.AddWithValue("by", ownerUserId);
        using var insReader = insCmd.ExecuteReader();
        var assignedAt = insReader.Read()
            ? insReader.GetFieldValue<DateTimeOffset>(0)
            : DateTimeOffset.UtcNow;

        return new ProjectMemberDto(memberId, memberEmail, memberName, assignedAt);
    }

    public void RemoveProjectMember(Guid ownerUserId, Guid projectId, Guid memberUserId)
    {
        const string sql = """
            DELETE FROM wt_project_members
            WHERE project_id = @pid AND user_id = @uid
              AND @pid IN (SELECT id FROM wt_projects WHERE id = @pid AND owner_user_id = @owner)
            """;

        using var cmd = _db.CreateCommand(sql);
        cmd.Parameters.AddWithValue("pid", projectId);
        cmd.Parameters.AddWithValue("uid", memberUserId);
        cmd.Parameters.AddWithValue("owner", ownerUserId);
        cmd.ExecuteNonQuery();
    }

    // ── Apps productivas ──────────────────────────────────────────────────────

    public IReadOnlyList<ProductiveApplicationDto> GetProductiveApplications(Guid userId)
    {
        const string sql = """
            SELECT id, display_name, process_name, executable_path, is_active
            FROM wt_productive_applications
            WHERE owner_user_id = @uid
            ORDER BY display_name
            """;

        using var cmd = _db.CreateCommand(sql);
        cmd.Parameters.AddWithValue("uid", userId);
        using var reader = cmd.ExecuteReader();
        var results = new List<ProductiveApplicationDto>();
        while (reader.Read())
        {
            results.Add(new ProductiveApplicationDto(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.GetBoolean(4)));
        }

        return results;
    }

    public ProductiveApplicationDto SaveProductiveApplication(Guid userId, Guid? applicationId, SaveProductiveApplicationRequest request)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.DisplayName);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ProcessName);

        var normalizedProcess = ProductivityClassifier.NormalizeProcessName(request.ProcessName);
        var execPath = string.IsNullOrWhiteSpace(request.ExecutablePath) ? (object)DBNull.Value : request.ExecutablePath.Trim();

        if (applicationId is null || applicationId == Guid.Empty)
        {
            const string insertSql = """
                INSERT INTO wt_productive_applications (owner_user_id, display_name, process_name, executable_path, is_active)
                VALUES (@uid, @name, @proc, @path, @active)
                RETURNING id, display_name, process_name, executable_path, is_active
                """;

            using var cmd = _db.CreateCommand(insertSql);
            cmd.Parameters.AddWithValue("uid", userId);
            cmd.Parameters.AddWithValue("name", request.DisplayName.Trim());
            cmd.Parameters.AddWithValue("proc", normalizedProcess);
            cmd.Parameters.AddWithValue("path", execPath);
            cmd.Parameters.AddWithValue("active", request.IsActive);
            using var r = cmd.ExecuteReader();
            r.Read();
            return MapApp(r);
        }
        else
        {
            const string updateSql = """
                UPDATE wt_productive_applications
                SET display_name = @name, process_name = @proc, executable_path = @path, is_active = @active
                WHERE id = @id AND owner_user_id = @uid
                RETURNING id, display_name, process_name, executable_path, is_active
                """;

            using var cmd = _db.CreateCommand(updateSql);
            cmd.Parameters.AddWithValue("uid", userId);
            cmd.Parameters.AddWithValue("id", applicationId.Value);
            cmd.Parameters.AddWithValue("name", request.DisplayName.Trim());
            cmd.Parameters.AddWithValue("proc", normalizedProcess);
            cmd.Parameters.AddWithValue("path", execPath);
            cmd.Parameters.AddWithValue("active", request.IsActive);
            using var r = cmd.ExecuteReader();
            if (!r.Read())
            {
                throw new ArgumentException("Aplicación no encontrada o sin permisos.");
            }

            return MapApp(r);
        }
    }

    public void DeleteProductiveApplication(Guid userId, Guid applicationId)
    {
        const string sql = """
            DELETE FROM wt_productive_applications
            WHERE id = @id AND owner_user_id = @uid
            """;

        using var cmd = _db.CreateCommand(sql);
        cmd.Parameters.AddWithValue("id", applicationId);
        cmd.Parameters.AddWithValue("uid", userId);
        var rows = cmd.ExecuteNonQuery();
        if (rows == 0)
        {
            throw new InvalidOperationException("Aplicación no encontrada o sin permisos.");
        }
    }

    // ── Tracking ──────────────────────────────────────────────────────────────

    public WorkSessionDto StartSession(Guid userId, StartSessionRequest request)
    {
        // Verificar que el usuario sea dueño o miembro del proyecto
        const string checkMembership = """
            SELECT COUNT(*) FROM wt_projects p
            WHERE p.id = @pid AND p.status = 'Active'
              AND (p.owner_user_id = @uid OR EXISTS (
                   SELECT 1 FROM wt_project_members m
                   WHERE m.project_id = p.id AND m.user_id = @uid))
            """;

        using var checkCmd = _db.CreateCommand(checkMembership);
        checkCmd.Parameters.AddWithValue("pid", request.ProjectId);
        checkCmd.Parameters.AddWithValue("uid", userId);
        if ((long)(checkCmd.ExecuteScalar() ?? 0L) == 0)
        {
            throw new InvalidOperationException("Proyecto no activo, no existe, o no tienes acceso.");
        }

        // Cerrar sesiones abiertas del usuario
        const string closeSql = """
            UPDATE wt_work_sessions
            SET ended_at = @now, status = 'Completed'
            WHERE user_id = @uid AND status IN ('Tracking', 'Paused')
            """;

        var startedAt = request.StartedAt ?? DateTimeOffset.UtcNow;
        using var closeCmd = _db.CreateCommand(closeSql);
        closeCmd.Parameters.AddWithValue("uid", userId);
        closeCmd.Parameters.AddWithValue("now", startedAt);
        closeCmd.ExecuteNonQuery();

        // Crear nueva sesión
        const string insertSql = """
            INSERT INTO wt_work_sessions (user_id, project_id, started_at, status)
            VALUES (@uid, @pid, @start, 'Tracking')
            RETURNING id, project_id, started_at, ended_at, status,
                      productive_duration_seconds, observed_duration_seconds
            """;

        using var cmd = _db.CreateCommand(insertSql);
        cmd.Parameters.AddWithValue("uid", userId);
        cmd.Parameters.AddWithValue("pid", request.ProjectId);
        cmd.Parameters.AddWithValue("start", startedAt);
        using var r = cmd.ExecuteReader();
        r.Read();
        return MapSession(r);
    }

    public ActivitySampleDto AddActivitySample(Guid userId, Guid sessionId, SubmitActivitySampleRequest request)
    {
        if (request.DurationSeconds <= 0 || request.DurationSeconds > 300)
        {
            throw new InvalidOperationException("DurationSeconds debe estar entre 1 y 300.");
        }

        // Verificar sesión activa del usuario
        const string checkSql = """
            SELECT id FROM wt_work_sessions
            WHERE id = @sid AND user_id = @uid AND status = 'Tracking'
            LIMIT 1
            """;

        using var checkCmd = _db.CreateCommand(checkSql);
        checkCmd.Parameters.AddWithValue("sid", sessionId);
        checkCmd.Parameters.AddWithValue("uid", userId);
        if (checkCmd.ExecuteScalar() is null)
        {
            throw new InvalidOperationException("Sesión no encontrada o no está en estado Tracking.");
        }

        // Obtener apps productivas del usuario para clasificar
        var productiveApps = GetProductiveApplicationObjects(userId);
        var snapshot = new ActiveWindowSnapshot(
            request.ProcessName,
            request.ExecutablePath,
            request.WindowTitle,
            request.CapturedAt);
        var isProductive = _classifier.IsProductive(snapshot, productiveApps);
        var normalizedProcess = ProductivityClassifier.NormalizeProcessName(request.ProcessName);
        var execPath = string.IsNullOrWhiteSpace(request.ExecutablePath) ? (object)DBNull.Value : request.ExecutablePath;

        // Insertar muestra
        const string insertSql = """
            INSERT INTO wt_activity_samples
                (work_session_id, captured_at, process_name, executable_path, window_title, is_productive, duration_seconds)
            VALUES (@sid, @cap, @proc, @path, @title, @prod, @dur)
            RETURNING id, work_session_id, captured_at, process_name, window_title, is_productive, duration_seconds
            """;

        using var insertCmd = _db.CreateCommand(insertSql);
        insertCmd.Parameters.AddWithValue("sid", sessionId);
        insertCmd.Parameters.AddWithValue("cap", request.CapturedAt);
        insertCmd.Parameters.AddWithValue("proc", normalizedProcess);
        insertCmd.Parameters.AddWithValue("path", execPath);
        insertCmd.Parameters.AddWithValue("title", string.IsNullOrWhiteSpace(request.WindowTitle) ? (object)DBNull.Value : request.WindowTitle);
        insertCmd.Parameters.AddWithValue("prod", isProductive);
        insertCmd.Parameters.AddWithValue("dur", request.DurationSeconds);
        using var sampleReader = insertCmd.ExecuteReader();
        sampleReader.Read();
        var sample = MapSample(sampleReader);
        sampleReader.Close();

        // Actualizar contadores de la sesión
        const string updateSql = """
            UPDATE wt_work_sessions
            SET observed_duration_seconds   = observed_duration_seconds + @dur,
                productive_duration_seconds = productive_duration_seconds + @pdur
            WHERE id = @sid
            """;

        using var updateCmd = _db.CreateCommand(updateSql);
        updateCmd.Parameters.AddWithValue("dur", request.DurationSeconds);
        updateCmd.Parameters.AddWithValue("pdur", isProductive ? request.DurationSeconds : 0);
        updateCmd.Parameters.AddWithValue("sid", sessionId);
        updateCmd.ExecuteNonQuery();

        return sample;
    }

    public WorkSessionDto StopSession(Guid userId, Guid sessionId, StopSessionRequest request)
    {
        const string sql = """
            UPDATE wt_work_sessions
            SET ended_at = @end, status = 'Completed'
            WHERE id = @sid AND user_id = @uid
            RETURNING id, project_id, started_at, ended_at, status,
                      productive_duration_seconds, observed_duration_seconds
            """;

        using var cmd = _db.CreateCommand(sql);
        cmd.Parameters.AddWithValue("end", request.EndedAt ?? DateTimeOffset.UtcNow);
        cmd.Parameters.AddWithValue("sid", sessionId);
        cmd.Parameters.AddWithValue("uid", userId);
        using var r = cmd.ExecuteReader();
        if (!r.Read())
        {
            throw new InvalidOperationException("Sesión no encontrada.");
        }

        return MapSession(r);
    }

    // ── Reportes ──────────────────────────────────────────────────────────────

    public IReadOnlyList<TimeReportRowDto> GetTimeReport(Guid userId, DateOnly from, DateOnly to)
    {
        const string sql = """
            SELECT (ws.started_at AT TIME ZONE 'UTC')::date AS day,
                   ws.project_id,
                   p.name,
                   SUM(ws.productive_duration_seconds),
                   SUM(ws.observed_duration_seconds)
            FROM wt_work_sessions ws
            JOIN wt_projects p ON p.id = ws.project_id
            WHERE ws.user_id = @uid
              AND (ws.started_at AT TIME ZONE 'UTC')::date BETWEEN @from AND @to
            GROUP BY day, ws.project_id, p.name
            ORDER BY day, p.name
            """;

        using var cmd = _db.CreateCommand(sql);
        cmd.Parameters.AddWithValue("uid", userId);
        cmd.Parameters.AddWithValue("from", from);
        cmd.Parameters.AddWithValue("to", to);
        using var reader = cmd.ExecuteReader();
        var results = new List<TimeReportRowDto>();
        while (reader.Read())
        {
            results.Add(new TimeReportRowDto(
                DateOnly.FromDateTime(reader.GetDateTime(0)),
                reader.GetGuid(1),
                reader.GetString(2),
                (int)reader.GetInt64(3),
                (int)reader.GetInt64(4)));
        }

        return results;
    }

    // ── Helpers privados ──────────────────────────────────────────────────────

    private List<ProductiveApplication> GetProductiveApplicationObjects(Guid userId)
    {
        const string sql = """
            SELECT id, owner_user_id, display_name, process_name, executable_path, is_active
            FROM wt_productive_applications
            WHERE owner_user_id = @uid
            """;

        using var cmd = _db.CreateCommand(sql);
        cmd.Parameters.AddWithValue("uid", userId);
        using var r = cmd.ExecuteReader();
        var list = new List<ProductiveApplication>();
        while (r.Read())
        {
            list.Add(new ProductiveApplication
            {
                Id = r.GetGuid(0),
                OwnerUserId = r.GetGuid(1),
                DisplayName = r.GetString(2),
                ProcessName = r.GetString(3),
                ExecutablePath = r.IsDBNull(4) ? null : r.GetString(4),
                IsActive = r.GetBoolean(5)
            });
        }

        return list;
    }

    private static AppUser MapUser(NpgsqlDataReader r) => new()
    {
        Id = r.GetGuid(0),
        Email = r.GetString(1),
        DisplayName = r.GetString(2),
        PasswordHash = r.GetString(3),
        IsActive = r.GetBoolean(4)
    };

    private static ProductiveApplicationDto MapApp(NpgsqlDataReader r) =>
        new(r.GetGuid(0), r.GetString(1), r.GetString(2),
            r.IsDBNull(3) ? null : r.GetString(3),
            r.GetBoolean(4));

    private static WorkSessionDto MapSession(NpgsqlDataReader r) =>
        new(r.GetGuid(0), r.GetGuid(1),
            r.GetFieldValue<DateTimeOffset>(2),
            r.IsDBNull(3) ? null : r.GetFieldValue<DateTimeOffset>(3),
            r.GetString(4), r.GetInt32(5), r.GetInt32(6));

    private static ActivitySampleDto MapSample(NpgsqlDataReader r) =>
        new(r.GetGuid(0), r.GetGuid(1),
            r.GetFieldValue<DateTimeOffset>(2),
            r.GetString(3),
            r.IsDBNull(4) ? null : r.GetString(4),
            r.GetBoolean(5), r.GetInt32(6));

    public async ValueTask DisposeAsync() => await _db.DisposeAsync();
}
