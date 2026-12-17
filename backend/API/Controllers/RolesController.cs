using InfrastructureControlCenter.API.Extensions;
using InfrastructureControlCenter.Application.Common;
using InfrastructureControlCenter.Application.DTOs.Admin;
using InfrastructureControlCenter.Application.Interfaces;
using InfrastructureControlCenter.Domain.Entities;
using InfrastructureControlCenter.Domain.Security;
using InfrastructureControlCenter.Infrastructure.Persistence;
using InfrastructureControlCenter.Security.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace InfrastructureControlCenter.API.Controllers;

[ApiController]
[Route("api/v1")]
public sealed class RolesController(AppDbContext db, IAuditService auditService) : ControllerBase
{
    [HttpGet("permissions")]
    [HasPermission(PermissionCatalog.RolesManage)]
    public async Task<ActionResult<IReadOnlyList<PermissionDto>>> GetPermissions(CancellationToken ct)
    {
        var items = await db.Permissions
            .AsNoTracking()
            .OrderBy(p => p.Module)
            .ThenBy(p => p.Code)
            .Select(p => new PermissionDto(p.Id, p.Code, p.Module, p.Description))
            .ToListAsync(ct);

        return Ok(items);
    }

    [HttpGet("roles")]
    [HasPermission(PermissionCatalog.RolesManage)]
    public async Task<ActionResult<IReadOnlyList<RoleDetailDto>>> GetRoles(CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var roles = await db.Roles
            .AsNoTracking()
            .Where(r => r.OrganizationId == orgId)
            .OrderByDescending(r => r.IsSystemRole)
            .ThenBy(r => r.Name)
            .Select(r => new RoleDetailDto(
                r.Id,
                r.Name,
                r.Code,
                r.Description,
                r.IsSystemRole,
                r.RolePermissions.Select(rp => rp.Permission.Code).OrderBy(c => c).ToList(),
                r.UserRoles.Count))
            .ToListAsync(ct);

        return Ok(roles);
    }

    [HttpPost("roles")]
    [HasPermission(PermissionCatalog.RolesManage)]
    public async Task<ActionResult<RoleDetailDto>> CreateRole([FromBody] CreateRoleRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest(new ApiErrorResponse("ROLE_NAME_REQUIRED", "El nombre del rol es obligatorio."));

        var orgId = User.GetOrganizationId();
        var code = request.Name.Trim().ToLowerInvariant().Replace(" ", "_");

        if (await db.Roles.AnyAsync(r => r.OrganizationId == orgId && r.Code == code, ct))
            return Conflict(new ApiErrorResponse("ROLE_EXISTS", "Ya existe un rol con ese código."));

        var perms = await db.Permissions
            .Where(p => request.PermissionCodes.Contains(p.Code))
            .ToListAsync(ct);

        var role = new Role
        {
            OrganizationId = orgId,
            Name = request.Name.Trim(),
            Code = code,
            Description = request.Description?.Trim(),
            IsSystemRole = false
        };

        foreach (var perm in perms)
            role.RolePermissions.Add(new RolePermission { Role = role, Permission = perm });

        db.Roles.Add(role);
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "roles.created", nameof(Role), role.Id.ToString(), true,
            new { role.Name, role.Code, permissions = perms.Select(p => p.Code) }, ct: ct);

        return CreatedAtAction(nameof(GetRoles), new { id = role.Id }, new RoleDetailDto(
            role.Id, role.Name, role.Code, role.Description, role.IsSystemRole,
            perms.Select(p => p.Code).OrderBy(c => c).ToList(), 0));
    }

    [HttpPut("roles/{id:guid}")]
    [HasPermission(PermissionCatalog.RolesManage)]
    public async Task<ActionResult<RoleDetailDto>> UpdateRole(Guid id, [FromBody] UpdateRoleRequest request, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var role = await db.Roles
            .Include(r => r.RolePermissions)
            .Include(r => r.UserRoles)
            .FirstOrDefaultAsync(r => r.Id == id && r.OrganizationId == orgId, ct);

        if (role is null) return NotFound();

        if (role.Code == SystemRoleCodes.SuperAdmin)
            return BadRequest(new ApiErrorResponse("ROLE_PROTECTED", "El rol Superadministrador no puede modificarse."));

        role.Name = request.Name.Trim();
        role.Description = request.Description?.Trim();

        var perms = await db.Permissions
            .Where(p => request.PermissionCodes.Contains(p.Code))
            .ToListAsync(ct);

        role.RolePermissions.Clear();
        foreach (var perm in perms)
            role.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = perm.Id });

        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "roles.updated", nameof(Role), role.Id.ToString(), true,
            new { role.Name, permissions = perms.Select(p => p.Code) }, ct: ct);

        return Ok(new RoleDetailDto(
            role.Id, role.Name, role.Code, role.Description, role.IsSystemRole,
            perms.Select(p => p.Code).OrderBy(c => c).ToList(), role.UserRoles.Count));
    }

    [HttpDelete("roles/{id:guid}")]
    [HasPermission(PermissionCatalog.RolesManage)]
    public async Task<IActionResult> DeleteRole(Guid id, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var role = await db.Roles.FirstOrDefaultAsync(r => r.Id == id && r.OrganizationId == orgId, ct);
        if (role is null) return NotFound();

        if (role.IsSystemRole)
            return BadRequest(new ApiErrorResponse("ROLE_SYSTEM_PROTECTED", "No se pueden eliminar roles del sistema."));

        role.IsDeleted = true;
        role.DeletedAtUtc = DateTime.UtcNow;
        role.DeletedByUserId = User.GetUserId();
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "roles.deleted", nameof(Role), role.Id.ToString(), true, new { role.Name }, ct: ct);

        return NoContent();
    }
}
