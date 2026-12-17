using InfrastructureControlCenter.Domain.Enums;

namespace InfrastructureControlCenter.Application.DTOs.Admin;

public sealed record UserListItemDto(
    Guid Id,
    string Username,
    string Email,
    string FullName,
    string? Department,
    bool IsActive,
    bool TwoFactorEnabled,
    DateTime? LastLoginAtUtc,
    DateTime CreatedAtUtc,
    IReadOnlyList<RoleSummaryDto> Roles,
    int ScopesCount);

public sealed record RoleSummaryDto(Guid Id, string Name, string Code, bool IsSystemRole);

public sealed record CreateUserRequest(
    string Username,
    string Email,
    string FullName,
    string? Department,
    string Password,
    bool IsActive,
    IReadOnlyList<Guid> RoleIds);

public sealed record UpdateUserRequest(
    string Email,
    string FullName,
    string? Department,
    bool IsActive,
    IReadOnlyList<Guid> RoleIds);

public sealed record AssignResourceScopeRequest(
    ResourceScopeType ScopeType,
    Guid? ScopeResourceId,
    string? ScopeKey,
    string? PermissionCode,
    ScopeAccessEffect Effect);

public sealed record RoleDetailDto(
    Guid Id,
    string Name,
    string Code,
    string? Description,
    bool IsSystemRole,
    IReadOnlyList<string> PermissionCodes,
    int AssignedUsersCount);

public sealed record CreateRoleRequest(
    string Name,
    string? Description,
    IReadOnlyList<string> PermissionCodes);

public sealed record UpdateRoleRequest(
    string Name,
    string? Description,
    IReadOnlyList<string> PermissionCodes);

public sealed record PermissionDto(Guid Id, string Code, string Module, string Description);

public sealed record AuditLogDto(
    Guid Id,
    Guid? ActorUserId,
    string? ActorUsername,
    string? SourceIpAddress,
    string Action,
    string EntityType,
    string? EntityId,
    Guid? ProjectId,
    bool Succeeded,
    string? DetailsJson,
    DateTime CreatedAtUtc);

public sealed record OrganizationDto(Guid Id, string Name, string Slug, string? Description, bool IsActive);
public sealed record ProjectDto(Guid Id, Guid OrganizationId, string Name, string Code, string? Department, string? Description, bool IsActive);
public sealed record CreateProjectRequest(string Name, string Code, string? Department, string? Description);
public sealed record EnvironmentDto(Guid Id, Guid ProjectId, string ProjectName, string Name, string Code, bool IsProduction);
public sealed record CreateEnvironmentRequest(Guid ProjectId, string Name, string Code, bool IsProduction);

public sealed record ModuleStatusDto(
    string Key,
    string Name,
    int Phase,
    string Status, // Active | Pending
    string RequiredPermission,
    string Description,
    IReadOnlyList<string> Dependencies);
