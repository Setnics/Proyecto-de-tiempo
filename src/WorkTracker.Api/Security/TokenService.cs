using System.Security.Cryptography;
using WorkTracker.Contracts;
using WorkTracker.Domain;

namespace WorkTracker.Api.Security;

public sealed class TokenService
{
    private readonly object _sync = new();
    private readonly Dictionary<string, TokenRecord> _accessTokens = [];
    private readonly Dictionary<string, TokenRecord> _refreshTokens = [];
    private readonly TimeSpan _accessTokenLifetime = TimeSpan.FromMinutes(30);
    private readonly TimeSpan _refreshTokenLifetime = TimeSpan.FromDays(14);

    public TokenResponse IssueTokens(AppUser user)
    {
        var accessToken = CreateToken();
        var refreshToken = CreateToken();
        var now = DateTimeOffset.UtcNow;
        var accessExpiresAt = now.Add(_accessTokenLifetime);

        lock (_sync)
        {
            _accessTokens[accessToken] = new TokenRecord(user.Id, accessExpiresAt);
            _refreshTokens[refreshToken] = new TokenRecord(user.Id, now.Add(_refreshTokenLifetime));
        }

        return new TokenResponse(
            accessToken,
            refreshToken,
            accessExpiresAt,
            new UserProfileDto(user.Id, user.Email, user.DisplayName));
    }

    public Guid? ValidateAccessToken(string? authorizationHeader)
    {
        if (string.IsNullOrWhiteSpace(authorizationHeader))
        {
            return null;
        }

        const string bearerPrefix = "Bearer ";
        if (!authorizationHeader.StartsWith(bearerPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var token = authorizationHeader[bearerPrefix.Length..].Trim();

        lock (_sync)
        {
            if (!_accessTokens.TryGetValue(token, out var record))
            {
                return null;
            }

            if (record.ExpiresAt <= DateTimeOffset.UtcNow)
            {
                _accessTokens.Remove(token);
                return null;
            }

            return record.UserId;
        }
    }

    public Guid? ValidateRefreshToken(string refreshToken)
    {
        lock (_sync)
        {
            if (!_refreshTokens.TryGetValue(refreshToken, out var record))
            {
                return null;
            }

            if (record.ExpiresAt <= DateTimeOffset.UtcNow)
            {
                _refreshTokens.Remove(refreshToken);
                return null;
            }

            _refreshTokens.Remove(refreshToken);
            return record.UserId;
        }
    }

    public void RevokeRefreshToken(string refreshToken)
    {
        lock (_sync)
        {
            _refreshTokens.Remove(refreshToken);
        }
    }

    private static string CreateToken()
    {
        return Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
    }

    private sealed record TokenRecord(Guid UserId, DateTimeOffset ExpiresAt);
}
