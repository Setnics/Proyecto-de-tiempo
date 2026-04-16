using System.Globalization;
using System.Text;
using WorkTracker.Api.Data;
using WorkTracker.Api.Security;
using WorkTracker.Contracts;
using WorkTracker.Domain;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.UseUrls(builder.Configuration["HttpUrl"] ?? "http://localhost:5000");

builder.Services.AddOpenApi();
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy => policy.AllowAnyHeader().AllowAnyMethod().AllowAnyOrigin());
});

builder.Services.AddSingleton<PasswordHasher>();
builder.Services.AddSingleton<TokenService>();

var dataStore = builder.Configuration["DataStore"] ?? "LocalJson";
if (string.Equals(dataStore, "Supabase", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddSingleton<IWorkTrackerStore, SupabaseWorkTrackerStore>();
}
else
{
    builder.Services.AddSingleton<IWorkTrackerStore, InMemoryWorkTrackerStore>();
}

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseCors();

// ── Health ────────────────────────────────────────────────────────────────────

app.MapGet("/", () => Results.Ok(new
{
    name = "WorkTracker API",
    status = "ready",
    defaultUser = "admin@example.com",
    defaultPassword = "Password123!"
}));

// ── Auth ──────────────────────────────────────────────────────────────────────

app.MapPost("/auth/login", (
    LoginRequest request,
    IWorkTrackerStore store,
    PasswordHasher passwordHasher,
    TokenService tokens) =>
{
    var user = store.FindUserByEmail(request.Email);
    if (user is null || !passwordHasher.Verify(request.Password, user.PasswordHash))
    {
        return Results.Unauthorized();
    }

    return Results.Ok(tokens.IssueTokens(user));
});

app.MapPost("/auth/refresh", (
    RefreshTokenRequest request,
    IWorkTrackerStore store,
    TokenService tokens) =>
{
    var userId = tokens.ValidateRefreshToken(request.RefreshToken);
    if (userId is null)
    {
        return Results.Unauthorized();
    }

    var user = store.FindUserById(userId.Value);
    return user is null ? Results.Unauthorized() : Results.Ok(tokens.IssueTokens(user));
});

app.MapPost("/auth/logout", (
    RefreshTokenRequest request,
    TokenService tokens) =>
{
    tokens.RevokeRefreshToken(request.RefreshToken);
    return Results.NoContent();
});

// ── Usuarios ──────────────────────────────────────────────────────────────────

app.MapGet("/users", (
    HttpContext context,
    IWorkTrackerStore store,
    TokenService tokens) =>
{
    var user = GetCurrentUser(context, store, tokens);
    return user is null ? Results.Unauthorized() : Results.Ok(store.GetAllUsers());
});

// ── Proyectos ─────────────────────────────────────────────────────────────────

app.MapGet("/projects", (
    HttpContext context,
    IWorkTrackerStore store,
    TokenService tokens) =>
{
    var user = GetCurrentUser(context, store, tokens);
    return user is null ? Results.Unauthorized() : Results.Ok(store.GetProjects(user.Id));
});

app.MapPost("/projects", (
    HttpContext context,
    CreateProjectRequest request,
    IWorkTrackerStore store,
    TokenService tokens) =>
{
    var user = GetCurrentUser(context, store, tokens);
    if (user is null) return Results.Unauthorized();

    try
    {
        return Results.Ok(store.CreateProject(user.Id, request));
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapDelete("/projects/{projectId:guid}", (
    Guid projectId,
    HttpContext context,
    IWorkTrackerStore store,
    TokenService tokens) =>
{
    var user = GetCurrentUser(context, store, tokens);
    if (user is null) return Results.Unauthorized();

    try
    {
        store.DeleteProject(user.Id, projectId);
        return Results.NoContent();
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

// ── Membresía de proyectos ────────────────────────────────────────────────────

app.MapGet("/projects/{projectId:guid}/members", (
    Guid projectId,
    HttpContext context,
    IWorkTrackerStore store,
    TokenService tokens) =>
{
    var user = GetCurrentUser(context, store, tokens);
    return user is null ? Results.Unauthorized() : Results.Ok(store.GetProjectMembers(user.Id, projectId));
});

app.MapPost("/projects/{projectId:guid}/members", (
    Guid projectId,
    HttpContext context,
    AddProjectMemberRequest request,
    IWorkTrackerStore store,
    TokenService tokens) =>
{
    var user = GetCurrentUser(context, store, tokens);
    if (user is null) return Results.Unauthorized();

    try
    {
        return Results.Ok(store.AddProjectMember(user.Id, projectId, request));
    }
    catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapDelete("/projects/{projectId:guid}/members/{memberId:guid}", (
    Guid projectId,
    Guid memberId,
    HttpContext context,
    IWorkTrackerStore store,
    TokenService tokens) =>
{
    var user = GetCurrentUser(context, store, tokens);
    if (user is null) return Results.Unauthorized();

    store.RemoveProjectMember(user.Id, projectId, memberId);
    return Results.NoContent();
});

// ── Apps productivas ──────────────────────────────────────────────────────────

app.MapGet("/productive-applications", (
    HttpContext context,
    IWorkTrackerStore store,
    TokenService tokens) =>
{
    var user = GetCurrentUser(context, store, tokens);
    return user is null ? Results.Unauthorized() : Results.Ok(store.GetProductiveApplications(user.Id));
});

app.MapPost("/productive-applications", (
    HttpContext context,
    SaveProductiveApplicationRequest request,
    IWorkTrackerStore store,
    TokenService tokens) =>
{
    var user = GetCurrentUser(context, store, tokens);
    if (user is null) return Results.Unauthorized();

    try
    {
        return Results.Ok(store.SaveProductiveApplication(user.Id, null, request));
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapPut("/productive-applications/{applicationId:guid}", (
    Guid applicationId,
    HttpContext context,
    SaveProductiveApplicationRequest request,
    IWorkTrackerStore store,
    TokenService tokens) =>
{
    var user = GetCurrentUser(context, store, tokens);
    if (user is null) return Results.Unauthorized();

    try
    {
        return Results.Ok(store.SaveProductiveApplication(user.Id, applicationId, request));
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapDelete("/productive-applications/{applicationId:guid}", (
    Guid applicationId,
    HttpContext context,
    IWorkTrackerStore store,
    TokenService tokens) =>
{
    var user = GetCurrentUser(context, store, tokens);
    if (user is null) return Results.Unauthorized();

    try
    {
        store.DeleteProductiveApplication(user.Id, applicationId);
        return Results.NoContent();
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

// ── Tracking ──────────────────────────────────────────────────────────────────

app.MapPost("/tracking/sessions/start", (
    HttpContext context,
    StartSessionRequest request,
    IWorkTrackerStore store,
    TokenService tokens) =>
{
    var user = GetCurrentUser(context, store, tokens);
    if (user is null) return Results.Unauthorized();

    try
    {
        return Results.Ok(store.StartSession(user.Id, request));
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapPost("/tracking/sessions/{sessionId:guid}/samples", (
    Guid sessionId,
    HttpContext context,
    SubmitActivitySampleRequest request,
    IWorkTrackerStore store,
    TokenService tokens) =>
{
    var user = GetCurrentUser(context, store, tokens);
    if (user is null) return Results.Unauthorized();

    try
    {
        return Results.Ok(store.AddActivitySample(user.Id, sessionId, request));
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapPost("/tracking/sessions/{sessionId:guid}/stop", (
    Guid sessionId,
    HttpContext context,
    StopSessionRequest request,
    IWorkTrackerStore store,
    TokenService tokens) =>
{
    var user = GetCurrentUser(context, store, tokens);
    if (user is null) return Results.Unauthorized();

    try
    {
        return Results.Ok(store.StopSession(user.Id, sessionId, request));
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

// ── Reportes ──────────────────────────────────────────────────────────────────

app.MapGet("/reports/time", (
    DateOnly? from,
    DateOnly? to,
    HttpContext context,
    IWorkTrackerStore store,
    TokenService tokens) =>
{
    var user = GetCurrentUser(context, store, tokens);
    if (user is null) return Results.Unauthorized();

    var today = DateOnly.FromDateTime(DateTime.Today);
    return Results.Ok(store.GetTimeReport(user.Id, from ?? today.AddDays(-7), to ?? today));
});

app.MapGet("/reports/time.csv", (
    DateOnly? from,
    DateOnly? to,
    HttpContext context,
    IWorkTrackerStore store,
    TokenService tokens) =>
{
    var user = GetCurrentUser(context, store, tokens);
    if (user is null) return Results.Unauthorized();

    var today = DateOnly.FromDateTime(DateTime.Today);
    var report = store.GetTimeReport(user.Id, from ?? today.AddDays(-7), to ?? today);
    return Results.Text(BuildTimeReportCsv(report), "text/csv", Encoding.UTF8);
});

app.Run();

// ── Helpers ───────────────────────────────────────────────────────────────────

static AppUser? GetCurrentUser(HttpContext context, IWorkTrackerStore store, TokenService tokens)
{
    var userId = tokens.ValidateAccessToken(context.Request.Headers.Authorization.ToString());
    return userId is null ? null : store.FindUserById(userId.Value);
}

static string BuildTimeReportCsv(IEnumerable<TimeReportRowDto> rows)
{
    var sb = new StringBuilder();
    sb.AppendLine("date,projectId,projectName,productiveSeconds,observedSeconds");
    foreach (var row in rows)
    {
        sb.Append(CultureInfo.InvariantCulture, $"{row.Date:yyyy-MM-dd},");
        sb.Append(CultureInfo.InvariantCulture, $"{row.ProjectId},\"");
        sb.Append(row.ProjectName.Replace("\"", "\"\"", StringComparison.Ordinal));
        sb.Append(CultureInfo.InvariantCulture, $"\",{row.ProductiveDurationSeconds},{row.ObservedDurationSeconds}");
        sb.AppendLine();
    }

    return sb.ToString();
}
