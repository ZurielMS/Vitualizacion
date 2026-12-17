using InfrastructureControlCenter.Application.DTOs.Auth;
using InfrastructureControlCenter.Domain.Enums;

namespace InfrastructureControlCenter.Application.Interfaces;

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string storedHash);
}

public interface ISecretProtector
{
    string Protect(string plaintext);
    string Unprotect(string ciphertext);
}

public interface IJwtTokenService
{
    (string Token, DateTime ExpiresAtUtc) GenerateAccessToken(
        Guid userId,
        Guid organizationId,
        string username,
        IReadOnlyList<string> roles,
        IReadOnlyList<string> permissions);

    string GenerateTwoFactorChallengeToken(Guid userId);
    Guid? ValidateTwoFactorChallengeToken(string token);
    string GenerateOpaqueToken(int bytes = 48);
    string HashToken(string rawToken);
}

public interface ITwoFactorService
{
    string GenerateSecret();
    string BuildOtpAuthUri(string issuer, string accountEmail, string secret);
    bool VerifyCode(string secret, string code);
}

public interface IAuditService
{
    Task RecordAsync(
        Guid? organizationId,
        Guid? actorUserId,
        string? actorUsername,
        string? sourceIp,
        string action,
        string entityType,
        string? entityId,
        bool succeeded,
        object? details = null,
        Guid? projectId = null,
        Guid? correlationOperationId = null,
        CancellationToken ct = default);
}

public interface IResourceAuthorizationService
{
    Task<bool> HasPermissionAsync(
        Guid userId,
        string permissionCode,
        ResourceScopeType? scopeType = null,
        Guid? scopeResourceId = null,
        string? scopeKey = null,
        CancellationToken ct = default);

    Task<UserProfileDto?> GetUserProfileAsync(Guid userId, CancellationToken ct = default);
}
