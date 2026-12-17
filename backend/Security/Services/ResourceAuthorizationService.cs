using InfrastructureControlCenter.Application.DTOs.Auth;
using InfrastructureControlCenter.Application.Interfaces;
using InfrastructureControlCenter.Domain.Enums;
using InfrastructureControlCenter.Domain.Security;
using InfrastructureControlCenter.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InfrastructureControlCenter.Security.Services;

public sealed class ResourceAuthorizationService(AppDbContext db) : IResourceAuthorizationService
{
    public async Task<bool> HasPermissionAsync(
        Guid userId,
        string permissionCode,
        ResourceScopeType? scopeType = null,
        Guid? scopeResourceId = null,
        string? scopeKey = null,
        CancellationToken ct = default)
    {
        var user = await db.Users
            .AsNoTracking()
            .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
                    .ThenInclude(r => r.RolePermissions)
                        .ThenInclude(rp => rp.Permission)
            .Include(u => u.ResourceScopes)
            .FirstOrDefaultAsync(u => u.Id == userId, ct);

        if (user is null || !user.IsActive)
            return false;

        if (user.LockoutEndUtc.HasValue && user.LockoutEndUtc.Value > DateTime.UtcNow)
            return false;

        var activeRoles = user.UserRoles
            .Select(ur => ur.Role)
            .Where(r => !r.IsDeleted)
            .ToList();

        if (activeRoles.Any(r => r.Code == SystemRoleCodes.SuperAdmin))
            return true;

        var rolePermissions = activeRoles
            .SelectMany(r => r.RolePermissions)
            .Select(rp => rp.Permission.Code)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var roleIds = activeRoles.Select(r => r.Id).ToList();
        var roleScopes = await db.ResourceScopes
            .AsNoTracking()
            .Where(s => s.RoleId.HasValue && roleIds.Contains(s.RoleId.Value))
            .ToListAsync(ct);

        var allScopes = user.ResourceScopes.Concat(roleScopes).ToList();

        // Explicit Deny always wins
        var hasDeny = allScopes.Any(s =>
            s.Effect == ScopeAccessEffect.Deny &&
            (s.PermissionCode is null || s.PermissionCode.Equals(permissionCode, StringComparison.OrdinalIgnoreCase)) &&
            MatchesScope(s, scopeType, scopeResourceId, scopeKey));

        if (hasDeny)
            return false;

        var hasPermViaRole = rolePermissions.Contains(permissionCode);
        var hasPermViaAllowScope = allScopes.Any(s =>
            s.Effect == ScopeAccessEffect.Allow &&
            permissionCode.Equals(s.PermissionCode, StringComparison.OrdinalIgnoreCase));

        if (!hasPermViaRole && !hasPermViaAllowScope)
            return false;

        // If no specific scope was requested or the user has no scoped restrictions, allow
        if (scopeType is null || allScopes.Count == 0)
            return true;

        // Otherwise require a Global allow or a matching scope allow
        return allScopes.Any(s =>
            s.Effect == ScopeAccessEffect.Allow &&
            (s.PermissionCode is null || s.PermissionCode.Equals(permissionCode, StringComparison.OrdinalIgnoreCase)) &&
            (s.ScopeType == ResourceScopeType.Global || MatchesScope(s, scopeType, scopeResourceId, scopeKey)));
    }

    public async Task<UserProfileDto?> GetUserProfileAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await db.Users
            .AsNoTracking()
            .Include(u => u.Organization)
            .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
                    .ThenInclude(r => r.RolePermissions)
                        .ThenInclude(rp => rp.Permission)
            .Include(u => u.ResourceScopes)
            .FirstOrDefaultAsync(u => u.Id == userId && u.IsActive, ct);

        if (user is null)
            return null;

        var roles = user.UserRoles
            .Select(ur => ur.Role)
            .Where(r => !r.IsDeleted)
            .Select(r => r.Name)
            .Distinct()
            .OrderBy(n => n)
            .ToList();

        var permissions = user.UserRoles
            .Select(ur => ur.Role)
            .Where(r => !r.IsDeleted)
            .SelectMany(r => r.RolePermissions)
            .Select(rp => rp.Permission.Code)
            .Distinct()
            .OrderBy(c => c)
            .ToList();

        var scopes = user.ResourceScopes
            .Select(s => new ResourceScopeDto(
                s.Id,
                s.ScopeType,
                s.ScopeResourceId,
                s.ScopeKey,
                s.PermissionCode,
                s.Effect))
            .ToList();

        return new UserProfileDto(
            user.Id,
            user.OrganizationId,
            user.Organization.Name,
            user.Username,
            user.Email,
            user.FullName,
            user.Department,
            user.TwoFactorEnabled,
            roles,
            permissions,
            scopes);
    }

    private static bool MatchesScope(
        Domain.Entities.ResourceScope scope,
        ResourceScopeType? targetType,
        Guid? targetResourceId,
        string? targetKey)
    {
        if (scope.ScopeType == ResourceScopeType.Global)
            return true;

        if (targetType is null || scope.ScopeType != targetType)
            return false;

        if (targetResourceId.HasValue && scope.ScopeResourceId.HasValue)
            return scope.ScopeResourceId == targetResourceId;

        if (!string.IsNullOrWhiteSpace(targetKey) && !string.IsNullOrWhiteSpace(scope.ScopeKey))
            return string.Equals(scope.ScopeKey, targetKey, StringComparison.OrdinalIgnoreCase);

        return scope.ScopeResourceId is null && scope.ScopeKey is null;
    }
}
