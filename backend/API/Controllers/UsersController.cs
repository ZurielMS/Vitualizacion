using InfrastructureControlCenter.API.Extensions;
using InfrastructureControlCenter.Application.Common;
using InfrastructureControlCenter.Application.DTOs.Admin;
using InfrastructureControlCenter.Application.DTOs.Auth;
using InfrastructureControlCenter.Application.Interfaces;
using InfrastructureControlCenter.Domain.Entities;
using InfrastructureControlCenter.Domain.Security;
using InfrastructureControlCenter.Infrastructure.Persistence;
using InfrastructureControlCenter.Security.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace InfrastructureControlCenter.API.Controllers;

[ApiController]
[Route("api/v1/users")]
public sealed class UsersController(
    AppDbContext db,
    IPasswordHasher passwordHasher,
    IAuditService auditService) : ControllerBase
{
    [HttpGet]
    [HasPermission(PermissionCatalog.UsersManage)]
    public async Task<ActionResult<PagedResult<UserListItemDto>>> GetUsers(
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var orgId = User.GetOrganizationId();

        var query = db.Users
            .AsNoTracking()
            .Where(u => u.OrganizationId == orgId);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(u =>
                u.Username.ToLower().Contains(term) ||
                u.Email.ToLower().Contains(term) ||
                u.FullName.ToLower().Contains(term));
        }

        var total = await query.CountAsync(ct);

        var items = await query
            .OrderBy(u => u.Username)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(u => new UserListItemDto(
                u.Id,
                u.Username,
                u.Email,
                u.FullName,
                u.Department,
                u.IsActive,
                u.TwoFactorEnabled,
                u.LastLoginAtUtc,
                u.CreatedAtUtc,
                u.UserRoles
                    .Where(ur => !ur.Role.IsDeleted)
                    .Select(ur => new RoleSummaryDto(ur.RoleId, ur.Role.Name, ur.Role.Code, ur.Role.IsSystemRole))
                    .ToList(),
                u.ResourceScopes.Count))
            .ToListAsync(ct);

        return Ok(new PagedResult<UserListItemDto>(items, total, page, pageSize));
    }

    [HttpPost]
    [HasPermission(PermissionCatalog.UsersManage)]
    public async Task<ActionResult<UserListItemDto>> CreateUser([FromBody] CreateUserRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Username) ||
            string.IsNullOrWhiteSpace(request.Email) ||
            request.Password.Length < 10)
        {
            return BadRequest(new ApiErrorResponse("USER_INVALID_INPUT",
                "Usuario, correo y contraseña (mínimo 10 caracteres) son obligatorios."));
        }

        var orgId = User.GetOrganizationId();
        var username = request.Username.Trim().ToLowerInvariant();
        var email = request.Email.Trim().ToLowerInvariant();

        var exists = await db.Users.AnyAsync(u => u.Username.ToLower() == username || u.Email.ToLower() == email, ct);
        if (exists)
            return Conflict(new ApiErrorResponse("USER_ALREADY_EXISTS", "Ya existe un usuario con ese nombre o correo."));

        var validRoles = await db.Roles
            .Where(r => r.OrganizationId == orgId && request.RoleIds.Contains(r.Id))
            .ToListAsync(ct);

        var user = new User
        {
            OrganizationId = orgId,
            Username = username,
            Email = email,
            FullName = request.FullName.Trim(),
            Department = request.Department?.Trim(),
            PasswordHash = passwordHasher.Hash(request.Password),
            IsActive = request.IsActive
        };

        foreach (var role in validRoles)
            user.UserRoles.Add(new UserRole { User = user, Role = role });

        db.Users.Add(user);
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "users.created", nameof(User), user.Id.ToString(), true,
            new { user.Username, user.Email, roles = validRoles.Select(r => r.Code) }, ct: ct);

        return CreatedAtAction(nameof(GetUsers), new { id = user.Id }, new UserListItemDto(
            user.Id, user.Username, user.Email, user.FullName, user.Department,
            user.IsActive, user.TwoFactorEnabled, user.LastLoginAtUtc, user.CreatedAtUtc,
            validRoles.Select(r => new RoleSummaryDto(r.Id, r.Name, r.Code, r.IsSystemRole)).ToList(),
            0));
    }

    [HttpPut("{id:guid}")]
    [HasPermission(PermissionCatalog.UsersManage)]
    public async Task<ActionResult<UserListItemDto>> UpdateUser(Guid id, [FromBody] UpdateUserRequest request, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var user = await db.Users
            .Include(u => u.UserRoles)
            .Include(u => u.ResourceScopes)
            .FirstOrDefaultAsync(u => u.Id == id && u.OrganizationId == orgId, ct);

        if (user is null)
            return NotFound();

        var email = request.Email.Trim().ToLowerInvariant();
        var duplicateEmail = await db.Users.AnyAsync(u => u.Id != id && u.Email.ToLower() == email, ct);
        if (duplicateEmail)
            return Conflict(new ApiErrorResponse("USER_EMAIL_IN_USE", "El correo electrónico ya está en uso."));

        user.Email = email;
        user.FullName = request.FullName.Trim();
        user.Department = request.Department?.Trim();
        user.IsActive = request.IsActive;

        var validRoles = await db.Roles
            .Where(r => r.OrganizationId == orgId && request.RoleIds.Contains(r.Id))
            .ToListAsync(ct);

        user.UserRoles.Clear();
        foreach (var role in validRoles)
            user.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = role.Id });

        if (!user.IsActive)
        {
            var activeSessions = await db.UserSessions
                .Where(s => s.UserId == user.Id && s.RevokedAtUtc == null)
                .ToListAsync(ct);
            foreach (var session in activeSessions)
                session.RevokedAtUtc = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "users.updated", nameof(User), user.Id.ToString(), true,
            new { user.Email, user.IsActive, roles = validRoles.Select(r => r.Code) }, ct: ct);

        return Ok(new UserListItemDto(
            user.Id, user.Username, user.Email, user.FullName, user.Department,
            user.IsActive, user.TwoFactorEnabled, user.LastLoginAtUtc, user.CreatedAtUtc,
            validRoles.Select(r => new RoleSummaryDto(r.Id, r.Name, r.Code, r.IsSystemRole)).ToList(),
            user.ResourceScopes.Count));
    }

    [HttpDelete("{id:guid}")]
    [HasPermission(PermissionCatalog.UsersManage)]
    public async Task<IActionResult> DeleteUser(Guid id, CancellationToken ct)
    {
        var currentUserId = User.GetUserId();
        if (id == currentUserId)
            return BadRequest(new ApiErrorResponse("USER_SELF_DELETE", "No puedes eliminar tu propio usuario."));

        var orgId = User.GetOrganizationId();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id && u.OrganizationId == orgId, ct);
        if (user is null)
            return NotFound();

        user.IsDeleted = true;
        user.DeletedAtUtc = DateTime.UtcNow;
        user.DeletedByUserId = currentUserId;
        user.IsActive = false;

        var sessions = await db.UserSessions.Where(s => s.UserId == id && s.RevokedAtUtc == null).ToListAsync(ct);
        foreach (var s in sessions) s.RevokedAtUtc = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, currentUserId, User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "users.deleted", nameof(User), user.Id.ToString(), true, new { user.Username }, ct: ct);

        return NoContent();
    }

    [HttpGet("{id:guid}/scopes")]
    [HasPermission(PermissionCatalog.UsersManage)]
    public async Task<ActionResult<IReadOnlyList<ResourceScopeDto>>> GetUserScopes(Guid id, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var userExists = await db.Users.AnyAsync(u => u.Id == id && u.OrganizationId == orgId, ct);
        if (!userExists) return NotFound();

        var scopes = await db.ResourceScopes
            .AsNoTracking()
            .Where(s => s.UserId == id)
            .OrderBy(s => s.ScopeType)
            .Select(s => new ResourceScopeDto(s.Id, s.ScopeType, s.ScopeResourceId, s.ScopeKey, s.PermissionCode, s.Effect))
            .ToListAsync(ct);

        return Ok(scopes);
    }

    [HttpPost("{id:guid}/scopes")]
    [HasPermission(PermissionCatalog.UsersManage)]
    public async Task<ActionResult<ResourceScopeDto>> AddUserScope(
        Guid id,
        [FromBody] AssignResourceScopeRequest request,
        CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id && u.OrganizationId == orgId, ct);
        if (user is null) return NotFound();

        var scope = new ResourceScope
        {
            UserId = id,
            ScopeType = request.ScopeType,
            ScopeResourceId = request.ScopeResourceId,
            ScopeKey = request.ScopeKey?.Trim(),
            PermissionCode = string.IsNullOrWhiteSpace(request.PermissionCode) ? null : request.PermissionCode.Trim(),
            Effect = request.Effect
        };

        db.ResourceScopes.Add(scope);
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "users.scope.assigned", nameof(ResourceScope), scope.Id.ToString(), true,
            new { targetUserId = id, request.ScopeType, request.ScopeResourceId, request.ScopeKey, request.Effect }, ct: ct);

        return Ok(new ResourceScopeDto(scope.Id, scope.ScopeType, scope.ScopeResourceId, scope.ScopeKey, scope.PermissionCode, scope.Effect));
    }

    [HttpDelete("{id:guid}/scopes/{scopeId:guid}")]
    [HasPermission(PermissionCatalog.UsersManage)]
    public async Task<IActionResult> RemoveUserScope(Guid id, Guid scopeId, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var scope = await db.ResourceScopes
            .Include(s => s.User)
            .FirstOrDefaultAsync(s => s.Id == scopeId && s.UserId == id && s.User!.OrganizationId == orgId, ct);

        if (scope is null) return NotFound();

        db.ResourceScopes.Remove(scope);
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "users.scope.removed", nameof(ResourceScope), scopeId.ToString(), true,
            new { targetUserId = id }, ct: ct);

        return NoContent();
    }
}
