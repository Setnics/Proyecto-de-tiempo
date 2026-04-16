using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using WorkTracker.Contracts;

namespace WorkTracker.Client.Api;

public sealed class WorkTrackerApiClient
{
    private readonly HttpClient _httpClient = new();
    private readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    public string BaseUrl { get; private set; } = "http://localhost:5000";
    public string? RefreshToken { get; private set; }
    public UserProfileDto? CurrentUser { get; private set; }

    // ── Auth ──────────────────────────────────────────────────────────────

    public async Task<TokenResponse> LoginAsync(string baseUrl, string email, string password, CancellationToken cancellationToken)
    {
        BaseUrl = NormalizeBaseUrl(baseUrl);
        _httpClient.BaseAddress = new Uri(BaseUrl);

        var response = await _httpClient.PostAsJsonAsync(
            "auth/login",
            new LoginRequest(email, password),
            _jsonOptions,
            cancellationToken);

        var tokenResponse = await ReadRequiredAsync<TokenResponse>(response, cancellationToken);
        ApplyTokenResponse(tokenResponse);
        return tokenResponse;
    }

    // ── Usuarios ──────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<UserSummaryDto>> GetUsersAsync(CancellationToken cancellationToken)
    {
        return await GetRequiredAsync<IReadOnlyList<UserSummaryDto>>("users", cancellationToken);
    }

    // ── Proyectos ─────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<ProjectDto>> GetProjectsAsync(CancellationToken cancellationToken)
    {
        return await GetRequiredAsync<IReadOnlyList<ProjectDto>>("projects", cancellationToken);
    }

    public async Task<ProjectDto> CreateProjectAsync(string name, CancellationToken cancellationToken)
    {
        var response = await _httpClient.PostAsJsonAsync("projects", new CreateProjectRequest(name), _jsonOptions, cancellationToken);
        return await ReadRequiredAsync<ProjectDto>(response, cancellationToken);
    }

    public async Task DeleteProjectAsync(Guid projectId, CancellationToken cancellationToken)
    {
        var response = await _httpClient.DeleteAsync($"projects/{projectId}", cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(body)
                ? $"Error HTTP {(int)response.StatusCode}."
                : body);
        }
    }

    // ── Membresía ─────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<ProjectMemberDto>> GetProjectMembersAsync(Guid projectId, CancellationToken cancellationToken)
    {
        return await GetRequiredAsync<IReadOnlyList<ProjectMemberDto>>($"projects/{projectId}/members", cancellationToken);
    }

    public async Task<ProjectMemberDto> AddProjectMemberAsync(Guid projectId, string email, CancellationToken cancellationToken)
    {
        var response = await _httpClient.PostAsJsonAsync(
            $"projects/{projectId}/members",
            new AddProjectMemberRequest(email),
            _jsonOptions,
            cancellationToken);
        return await ReadRequiredAsync<ProjectMemberDto>(response, cancellationToken);
    }

    public async Task RemoveProjectMemberAsync(Guid projectId, Guid memberId, CancellationToken cancellationToken)
    {
        var response = await _httpClient.DeleteAsync($"projects/{projectId}/members/{memberId}", cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(body)
                ? $"Error HTTP {(int)response.StatusCode}."
                : body);
        }
    }

    // ── Apps productivas ──────────────────────────────────────────────────

    public async Task<IReadOnlyList<ProductiveApplicationDto>> GetProductiveApplicationsAsync(CancellationToken cancellationToken)
    {
        return await GetRequiredAsync<IReadOnlyList<ProductiveApplicationDto>>("productive-applications", cancellationToken);
    }

    public async Task<ProductiveApplicationDto> SaveProductiveApplicationAsync(
        Guid? id,
        SaveProductiveApplicationRequest request,
        CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        if (id is null || id == Guid.Empty)
        {
            response = await _httpClient.PostAsJsonAsync("productive-applications", request, _jsonOptions, cancellationToken);
        }
        else
        {
            response = await _httpClient.PutAsJsonAsync($"productive-applications/{id}", request, _jsonOptions, cancellationToken);
        }

        return await ReadRequiredAsync<ProductiveApplicationDto>(response, cancellationToken);
    }

    public async Task DeleteProductiveApplicationAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var response = await _httpClient.DeleteAsync($"productive-applications/{applicationId}", cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(body)
                ? $"Error HTTP {(int)response.StatusCode}."
                : body);
        }
    }

    // ── Tracking ──────────────────────────────────────────────────────────

    public async Task<WorkSessionDto> StartSessionAsync(Guid projectId, CancellationToken cancellationToken)
    {
        var response = await _httpClient.PostAsJsonAsync(
            "tracking/sessions/start",
            new StartSessionRequest(projectId, DateTimeOffset.UtcNow),
            _jsonOptions,
            cancellationToken);
        return await ReadRequiredAsync<WorkSessionDto>(response, cancellationToken);
    }

    public async Task<ActivitySampleDto> SubmitSampleAsync(
        Guid sessionId,
        SubmitActivitySampleRequest request,
        CancellationToken cancellationToken)
    {
        var response = await _httpClient.PostAsJsonAsync(
            $"tracking/sessions/{sessionId}/samples",
            request,
            _jsonOptions,
            cancellationToken);
        return await ReadRequiredAsync<ActivitySampleDto>(response, cancellationToken);
    }

    public async Task<WorkSessionDto> StopSessionAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var response = await _httpClient.PostAsJsonAsync(
            $"tracking/sessions/{sessionId}/stop",
            new StopSessionRequest(DateTimeOffset.UtcNow),
            _jsonOptions,
            cancellationToken);
        return await ReadRequiredAsync<WorkSessionDto>(response, cancellationToken);
    }

    // ── Reportes ──────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<TimeReportRowDto>> GetTimeReportAsync(CancellationToken cancellationToken)
    {
        return await GetRequiredAsync<IReadOnlyList<TimeReportRowDto>>("reports/time", cancellationToken);
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    private async Task<T> GetRequiredAsync<T>(string path, CancellationToken cancellationToken)
    {
        var response = await _httpClient.GetAsync(path, cancellationToken);
        return await ReadRequiredAsync<T>(response, cancellationToken);
    }

    private async Task<T> ReadRequiredAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(body)
                ? $"Request failed with HTTP {(int)response.StatusCode}."
                : body);
        }

        var result = await response.Content.ReadFromJsonAsync<T>(_jsonOptions, cancellationToken);
        return result ?? throw new InvalidOperationException("Server returned an empty response.");
    }

    private void ApplyTokenResponse(TokenResponse response)
    {
        CurrentUser = response.User;
        RefreshToken = response.RefreshToken;
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", response.AccessToken);
    }

    private static string NormalizeBaseUrl(string baseUrl)
    {
        var normalized = string.IsNullOrWhiteSpace(baseUrl) ? "http://localhost:5000" : baseUrl.Trim();
        return normalized.EndsWith("/", StringComparison.Ordinal) ? normalized : $"{normalized}/";
    }
}
