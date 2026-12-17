using InfrastructureControlCenter.Domain.Enums;

namespace InfrastructureControlCenter.Application.DTOs.Auth;

public sealed record LoginRequest(string Identifier, string Password);
public sealed record VerifyTwoFactorRequest(string TwoFactorToken, string Code);
public sealed record RefreshTokenRequest(string RefreshToken);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record ForgotPasswordRequest(string Email);
public sealed record ResetPasswordRequest(string Token, string NewPassword);
public sealed record TwoFactorCodeRequest(string Code);

public sealed record AuthResponse(
    bool RequiresTwoFactor,
    string? TwoFactorToken,
    string? AccessToken,
    string? RefreshToken,
    DateTime? ExpiresAtUtc,
    UserProfileDto? User);

public sealed record UserProfileDto(
    Guid Id,
    Guid OrganizationId,
    string OrganizationName,
    string Username,
    string Email,
    string FullName,
    string? Department,
    bool TwoFactorEnabled,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions,
    IReadOnlyList<ResourceScopeDto> Scopes);

public sealed record ResourceScopeDto(
    Guid Id,
    ResourceScopeType ScopeType,
    Guid? ScopeResourceId,
    string? ScopeKey,
    string? PermissionCode,
    ScopeAccessEffect Effect);

public sealed record SessionDto(
    Guid Id,
    string? IpAddress,
    string? UserAgent,
    DateTime CreatedAtUtc,
    DateTime ExpiresAtUtc,
    bool IsCurrent);

public sealed record TwoFactorSetupDto(string SecretKey, string OtpAuthUri);

public sealed record ForgotPasswordResponse(string Message, string? DevelopmentResetToken = null);
