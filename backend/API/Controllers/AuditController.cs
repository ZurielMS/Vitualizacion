using InfrastructureControlCenter.API.Extensions;
using InfrastructureControlCenter.Application.Common;
using InfrastructureControlCenter.Application.DTOs.Admin;
using InfrastructureControlCenter.Domain.Security;
using InfrastructureControlCenter.Infrastructure.Persistence;
using InfrastructureControlCenter.Security.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace InfrastructureControlCenter.API.Controllers;

[ApiController]
[Route("api/v1/audit")]
public sealed class AuditController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    [HasPermission(PermissionCatalog.AuditView)]
    public async Task<ActionResult<PagedResult<AuditLogDto>>> GetAuditLogs(
        [FromQuery] string? search,
        [FromQuery] string? action,
        [FromQuery] bool? succeeded,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var orgId = User.GetOrganizationId();

        var query = db.AuditLogs
            .AsNoTracking()
            .Where(a => a.OrganizationId == null || a.OrganizationId == orgId);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(a =>
                (a.ActorUsername != null && a.ActorUsername.ToLower().Contains(term)) ||
                a.Action.ToLower().Contains(term) ||
                a.EntityType.ToLower().Contains(term) ||
                (a.SourceIpAddress != null && a.SourceIpAddress.Contains(term)));
        }

        if (!string.IsNullOrWhiteSpace(action))
        {
            var actionTerm = action.Trim().ToLowerInvariant();
            query = query.Where(a => a.Action.ToLower().Contains(actionTerm));
        }

        if (succeeded.HasValue)
            query = query.Where(a => a.Succeeded == succeeded.Value);

        var total = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(a => a.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new AuditLogDto(
                a.Id,
                a.ActorUserId,
                a.ActorUsername,
                a.SourceIpAddress,
                a.Action,
                a.EntityType,
                a.EntityId,
                a.ProjectId,
                a.Succeeded,
                a.DetailsJson,
                a.CreatedAtUtc))
            .ToListAsync(ct);

        return Ok(new PagedResult<AuditLogDto>(items, total, page, pageSize));
    }
}
