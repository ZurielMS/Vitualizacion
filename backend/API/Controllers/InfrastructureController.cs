using InfrastructureControlCenter.API.Extensions;
using InfrastructureControlCenter.Application.Common;
using InfrastructureControlCenter.Application.DTOs.Admin;
using InfrastructureControlCenter.Application.Interfaces;
using InfrastructureControlCenter.Domain.Entities;
using InfrastructureControlCenter.Domain.Enums;
using InfrastructureControlCenter.Domain.Security;
using InfrastructureControlCenter.Infrastructure.Persistence;
using InfrastructureControlCenter.Security.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace InfrastructureControlCenter.API.Controllers;

[ApiController]
[Route("api/v1/infrastructure")]
public sealed class InfrastructureController(
    AppDbContext db,
    IResourceAuthorizationService authService,
    IAuditService auditService) : ControllerBase
{
    [HttpGet("organizations")]
    [HasPermission(PermissionCatalog.InfrastructureView)]
    public async Task<ActionResult<IReadOnlyList<OrganizationDto>>> GetOrganizations(CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var items = await db.Organizations
            .AsNoTracking()
            .Where(o => o.Id == orgId)
            .Select(o => new OrganizationDto(o.Id, o.Name, o.Slug, o.Description, o.IsActive))
            .ToListAsync(ct);

        return Ok(items);
    }

    [HttpGet("projects")]
    [HasPermission(PermissionCatalog.InfrastructureView)]
    public async Task<ActionResult<IReadOnlyList<ProjectDto>>> GetProjects(CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var userId = User.GetUserId();
        var projects = await db.Projects
            .AsNoTracking()
            .Where(p => p.OrganizationId == orgId)
            .OrderBy(p => p.Name)
            .ToListAsync(ct);

        var visible = new List<ProjectDto>();
        foreach (var p in projects)
        {
            if (await authService.HasPermissionAsync(userId, PermissionCatalog.InfrastructureView, ResourceScopeType.Project, p.Id, p.Code, ct))
            {
                visible.Add(new ProjectDto(p.Id, p.OrganizationId, p.Name, p.Code, p.Department, p.Description, p.IsActive));
            }
        }

        return Ok(visible);
    }

    [HttpPost("projects")]
    [HasPermission(PermissionCatalog.InfrastructureCreate)]
    public async Task<ActionResult<ProjectDto>> CreateProject([FromBody] CreateProjectRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Code))
            return BadRequest(new ApiErrorResponse("PROJECT_INVALID", "Nombre y código del proyecto son obligatorios."));

        var orgId = User.GetOrganizationId();
        var code = request.Code.Trim().ToUpperInvariant();

        if (await db.Projects.AnyAsync(p => p.OrganizationId == orgId && p.Code == code, ct))
            return Conflict(new ApiErrorResponse("PROJECT_EXISTS", "Ya existe un proyecto con ese código."));

        var project = new Project
        {
            OrganizationId = orgId,
            Name = request.Name.Trim(),
            Code = code,
            Department = request.Department?.Trim(),
            Description = request.Description?.Trim(),
            IsActive = true
        };

        db.Projects.Add(project);
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "infrastructure.project.created", nameof(Project), project.Id.ToString(), true,
            new { project.Name, project.Code }, project.Id, ct: ct);

        return CreatedAtAction(nameof(GetProjects), new { id = project.Id },
            new ProjectDto(project.Id, project.OrganizationId, project.Name, project.Code, project.Department, project.Description, project.IsActive));
    }

    [HttpGet("environments")]
    [HasPermission(PermissionCatalog.InfrastructureView)]
    public async Task<ActionResult<IReadOnlyList<EnvironmentDto>>> GetEnvironments([FromQuery] Guid? projectId, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var query = db.Environments
            .AsNoTracking()
            .Include(e => e.Project)
            .Where(e => e.Project.OrganizationId == orgId);

        if (projectId.HasValue)
            query = query.Where(e => e.ProjectId == projectId.Value);

        var items = await query
            .OrderBy(e => e.Project.Name)
            .ThenBy(e => e.Name)
            .Select(e => new EnvironmentDto(e.Id, e.ProjectId, e.Project.Name, e.Name, e.Code, e.IsProduction))
            .ToListAsync(ct);

        return Ok(items);
    }

    [HttpPost("environments")]
    [HasPermission(PermissionCatalog.InfrastructureCreate)]
    public async Task<ActionResult<EnvironmentDto>> CreateEnvironment([FromBody] CreateEnvironmentRequest request, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var project = await db.Projects.FirstOrDefaultAsync(p => p.Id == request.ProjectId && p.OrganizationId == orgId, ct);
        if (project is null)
            return NotFound(new ApiErrorResponse("PROJECT_NOT_FOUND", "Proyecto no encontrado."));

        var code = request.Code.Trim().ToUpperInvariant();
        if (await db.Environments.AnyAsync(e => e.ProjectId == project.Id && e.Code == code, ct))
            return Conflict(new ApiErrorResponse("ENV_EXISTS", "Ya existe un entorno con ese código en el proyecto."));

        var env = new EnvironmentEntity
        {
            ProjectId = project.Id,
            Name = request.Name.Trim(),
            Code = code,
            IsProduction = request.IsProduction
        };
        db.Environments.Add(env);
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "infrastructure.environment.created", nameof(EnvironmentEntity), env.Id.ToString(), true,
            new { env.Name, env.Code, env.IsProduction }, project.Id, ct: ct);

        return CreatedAtAction(nameof(GetEnvironments), new { projectId = project.Id },
            new EnvironmentDto(env.Id, project.Id, project.Name, env.Name, env.Code, env.IsProduction));
    }

    [HttpDelete("projects/{id:guid}")]
    [HasPermission(PermissionCatalog.InfrastructureDelete)]
    public async Task<IActionResult> DeleteProject(Guid id, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var userId = User.GetUserId();
        var project = await db.Projects
            .Include(p => p.Environments)
            .FirstOrDefaultAsync(p => p.Id == id && p.OrganizationId == orgId, ct);

        if (project is null) return NotFound();

        project.IsDeleted = true;
        project.DeletedAtUtc = DateTime.UtcNow;
        project.DeletedByUserId = userId;

        foreach (var env in project.Environments)
        {
            env.IsDeleted = true;
            env.DeletedAtUtc = DateTime.UtcNow;
            env.DeletedByUserId = userId;
        }

        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, userId, User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "infrastructure.project.deleted", nameof(Project), id.ToString(), true,
            new { project.Name, project.Code }, project.Id, ct: ct);

        return NoContent();
    }

    [HttpDelete("environments/{id:guid}")]
    [HasPermission(PermissionCatalog.InfrastructureDelete)]
    public async Task<IActionResult> DeleteEnvironment(Guid id, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var userId = User.GetUserId();
        var env = await db.Environments
            .Include(e => e.Project)
            .FirstOrDefaultAsync(e => e.Id == id && e.Project.OrganizationId == orgId, ct);

        if (env is null) return NotFound();

        env.IsDeleted = true;
        env.DeletedAtUtc = DateTime.UtcNow;
        env.DeletedByUserId = userId;

        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, userId, User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "infrastructure.environment.deleted", nameof(EnvironmentEntity), id.ToString(), true,
            new { env.Name, env.Code }, env.ProjectId, ct: ct);

        return NoContent();
    }
}
