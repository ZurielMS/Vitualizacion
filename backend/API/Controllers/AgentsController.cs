using InfrastructureControlCenter.API.Extensions;
using InfrastructureControlCenter.Application.Common;
using InfrastructureControlCenter.Application.DTOs.Agents;
using InfrastructureControlCenter.Application.DTOs.Workloads;
using InfrastructureControlCenter.Application.Interfaces;
using InfrastructureControlCenter.Domain.Entities;
using InfrastructureControlCenter.Domain.Enums;
using InfrastructureControlCenter.Domain.Security;
using InfrastructureControlCenter.Infrastructure.Persistence;
using InfrastructureControlCenter.Modules.Agents;
using InfrastructureControlCenter.Security.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace InfrastructureControlCenter.API.Controllers;

[ApiController]
[Route("api/v1/agents")]
public sealed class AgentsController(
    AppDbContext db,
    AgentManagementService agentService,
    IJwtTokenService tokenService,
    IAuditService auditService) : ControllerBase
{
    [HttpGet]
    [HasPermission(PermissionCatalog.AgentsView)]
    public async Task<ActionResult<PagedResult<AgentInstallationDto>>> GetAgents(
        [FromQuery] string? search,
        [FromQuery] AgentStatus? status,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var orgId = User.GetOrganizationId();

        var query = db.AgentInstallations
            .AsNoTracking()
            .Include(a => a.Host)
            .Where(a => a.Host.OrganizationId == orgId);

        if (status.HasValue)
            query = query.Where(a => a.Status == status.Value);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(a =>
                a.Host.Hostname.ToLower().Contains(term) ||
                a.AgentIdentifier.ToLower().Contains(term) ||
                (a.Host.IpAddress != null && a.Host.IpAddress.Contains(term)));
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(a => a.LastHeartbeatAtUtc ?? a.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new AgentInstallationDto(
                a.Id, a.HostId, a.Host.Hostname, a.Host.IpAddress, a.Host.GroupName,
                a.AgentIdentifier, a.Platform, a.Architecture, a.InstalledVersion,
                a.Status, a.HeartbeatIntervalSeconds, a.MetricsIntervalSeconds,
                a.LastHeartbeatAtUtc, a.LastErrorMessage, a.CreatedAtUtc))
            .ToListAsync(ct);

        return Ok(new PagedResult<AgentInstallationDto>(items, total, page, pageSize));
    }

    [HttpGet("tokens")]
    [HasPermission(PermissionCatalog.AgentsInstall)]
    public async Task<ActionResult<IReadOnlyList<AgentTokenDto>>> GetTokens(CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var tokens = await db.AgentTokens
            .AsNoTracking()
            .Where(t => t.OrganizationId == orgId)
            .OrderByDescending(t => t.CreatedAtUtc)
            .Take(50)
            .Select(t => new AgentTokenDto(
                t.Id, t.ProjectId, t.EnvironmentId, t.GroupName, t.TargetPlatform,
                t.ExpiresAtUtc, t.IsSingleUse, t.IsRevoked, t.UsedAtUtc, t.CreatedAtUtc))
            .ToListAsync(ct);

        return Ok(tokens);
    }

    [HttpPost("tokens")]
    [HasPermission(PermissionCatalog.AgentsInstall)]
    public async Task<ActionResult<AgentTokenCreatedDto>> CreateToken([FromBody] CreateAgentTokenRequest request, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var userId = User.GetUserId();
        var serverBaseUrl = $"{Request.Scheme}://{Request.Host}";

        var created = await agentService.CreateEnrollmentTokenAsync(orgId, userId, serverBaseUrl, request, ct);

        await auditService.RecordAsync(orgId, userId, User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "agents.token.created", nameof(AgentToken), created.Id.ToString(), true,
            new { created.TargetPlatform, created.GroupName, created.ExpiresAtUtc }, request.ProjectId, ct: ct);

        return Ok(created);
    }

    [HttpDelete("tokens/{id:guid}")]
    [HasPermission(PermissionCatalog.AgentsRevoke)]
    public async Task<IActionResult> RevokeToken(Guid id, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var token = await db.AgentTokens.FirstOrDefaultAsync(t => t.Id == id && t.OrganizationId == orgId, ct);
        if (token is null) return NotFound();

        token.IsRevoked = true;
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "agents.token.revoked", nameof(AgentToken), id.ToString(), true, ct: ct);

        return NoContent();
    }

    [HttpPost("tokens/{id:guid}/renew")]
    [HasPermission(PermissionCatalog.AgentsInstall)]
    public async Task<ActionResult<AgentTokenCreatedDto>> RenewToken(Guid id, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var userId = User.GetUserId();
        var existing = await db.AgentTokens.FirstOrDefaultAsync(t => t.Id == id && t.OrganizationId == orgId, ct);
        if (existing is null) return NotFound();

        if (!existing.IsRevoked && !existing.UsedAtUtc.HasValue)
        {
            existing.IsRevoked = true;
            await db.SaveChangesAsync(ct);
        }

        var serverBaseUrl = $"{Request.Scheme}://{Request.Host}";
        var created = await agentService.CreateEnrollmentTokenAsync(
            orgId,
            userId,
            serverBaseUrl,
            new CreateAgentTokenRequest(
                existing.ProjectId,
                existing.EnvironmentId,
                existing.GroupName,
                existing.TargetPlatform,
                60),
            ct);

        await auditService.RecordAsync(orgId, userId, User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "agents.token.renewed", nameof(AgentToken), created.Id.ToString(), true,
            new { previousTokenId = id, created.TargetPlatform, created.GroupName, created.ExpiresAtUtc },
            existing.ProjectId,
            ct: ct);

        return Ok(created);
    }

    [HttpDelete("tokens/{id:guid}/purge")]
    [HasPermission(PermissionCatalog.AgentsRevoke)]
    public async Task<IActionResult> DeleteToken(Guid id, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var token = await db.AgentTokens.FirstOrDefaultAsync(t => t.Id == id && t.OrganizationId == orgId, ct);
        if (token is null) return NotFound();

        db.AgentTokens.Remove(token);
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "agents.token.deleted", nameof(AgentToken), id.ToString(), true, ct: ct);

        return NoContent();
    }

    [HttpPost("{id:guid}/revoke")]
    [HasPermission(PermissionCatalog.AgentsRevoke)]
    public async Task<IActionResult> RevokeAgent(Guid id, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var agent = await db.AgentInstallations.Include(a => a.Host)
            .FirstOrDefaultAsync(a => a.Id == id && a.Host.OrganizationId == orgId, ct);
        if (agent is null) return NotFound();

        agent.Status = AgentStatus.Revoked;
        agent.Host.Status = HostStatus.Offline;
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "agents.revoked", nameof(AgentInstallation), id.ToString(), true,
            new { agent.Host.Hostname, agent.AgentIdentifier }, ct: ct);

        return NoContent();
    }

    [HttpPost("{id:guid}/update")]
    [HasPermission(PermissionCatalog.AgentsUpdate)]
    public async Task<IActionResult> RequestUpdate(Guid id, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var agent = await db.AgentInstallations.Include(a => a.Host)
            .FirstOrDefaultAsync(a => a.Id == id && a.Host.OrganizationId == orgId, ct);
        if (agent is null) return NotFound();

        agent.Status = AgentStatus.Updating;
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "agents.update.requested", nameof(AgentInstallation), id.ToString(), true,
            new { agent.Host.Hostname, agent.InstalledVersion }, ct: ct);

        return Ok(new { status = agent.Status.ToString() });
    }

    [HttpDelete("{id:guid}")]
    [HasPermission(PermissionCatalog.AgentsRevoke)]
    public async Task<IActionResult> DeleteAgent(Guid id, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var agent = await db.AgentInstallations.Include(a => a.Host)
            .FirstOrDefaultAsync(a => a.Id == id && a.Host.OrganizationId == orgId, ct);
        if (agent is null) return NotFound();

        agent.Status = AgentStatus.Revoked;
        agent.IsDeleted = true;
        agent.DeletedAtUtc = DateTime.UtcNow;
        agent.DeletedByUserId = User.GetUserId();
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "agents.uninstalled", nameof(AgentInstallation), id.ToString(), true,
            new { agent.Host.Hostname }, ct: ct);

        return NoContent();
    }

    // ==================== AGENT PROTOCOL v1 (OUTBOUND FROM AGENTS) ====================

    [HttpPost("enroll")]
    [AllowAnonymous]
    public async Task<ActionResult<AgentEnrollResponse>> Enroll([FromBody] AgentEnrollRequest request, CancellationToken ct)
    {
        try
        {
            var res = await agentService.EnrollAsync(request, ct);
            await auditService.RecordAsync(null, null, request.Hostname,
                HttpContext.Connection.RemoteIpAddress?.ToString(),
                "agents.enrolled", nameof(AgentInstallation), res.AgentInstallationId.ToString(), true,
                new { request.Platform, request.Architecture, request.Version }, ct: ct);
            return Ok(res);
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new ApiErrorResponse("AGENT_ENROLL_DENIED", ex.Message));
        }
    }

    [HttpPost("heartbeat")]
    [AllowAnonymous]
    public async Task<ActionResult<AgentHeartbeatResponse>> Heartbeat(
        [FromHeader(Name = "X-Agent-Id")] string agentId,
        [FromHeader(Name = "X-Agent-Secret")] string agentSecret,
        [FromBody] AgentHeartbeatRequest request,
        CancellationToken ct)
    {
        var agent = await agentService.AuthenticateAgentAsync(agentId, agentSecret, ct);
        if (agent is null)
            return Unauthorized(new ApiErrorResponse("AGENT_UNAUTHORIZED", "Credenciales de agente inválidas o revocadas."));

        return Ok(await agentService.ProcessHeartbeatAsync(agent, request, ct));
    }

    [HttpPost("inventory")]
    [AllowAnonymous]
    public async Task<IActionResult> IngestInventory(
        [FromHeader(Name = "X-Agent-Id")] string agentId,
        [FromHeader(Name = "X-Agent-Secret")] string agentSecret,
        [FromBody] AgentInventoryPayload payload,
        CancellationToken ct)
    {
        var agent = await agentService.AuthenticateAgentAsync(agentId, agentSecret, ct);
        if (agent is null)
            return Unauthorized(new ApiErrorResponse("AGENT_UNAUTHORIZED", "Credenciales de agente inválidas o revocadas."));

        await agentService.IngestInventoryAsync(agent, payload, ct);
        return Ok(new { accepted = true, receivedAtUtc = DateTime.UtcNow });
    }

    [HttpPost("rotate-credential")]
    [AllowAnonymous]
    public async Task<IActionResult> RotateCredential(
        [FromHeader(Name = "X-Agent-Id")] string agentId,
        [FromHeader(Name = "X-Agent-Secret")] string agentSecret,
        CancellationToken ct)
    {
        var agent = await agentService.AuthenticateAgentAsync(agentId, agentSecret, ct);
        if (agent is null)
            return Unauthorized(new ApiErrorResponse("AGENT_UNAUTHORIZED", "Credenciales inválidas."));

        var nextSecret = tokenService.GenerateOpaqueToken(40);
        agent.CredentialHash = tokenService.HashToken(nextSecret);
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(agent.Host.OrganizationId, null, agent.Host.Hostname,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "agents.credential.rotated", nameof(AgentInstallation), agent.Id.ToString(), true, ct: ct);

        return Ok(new { agentIdentifier = agent.AgentIdentifier, agentSecret = nextSecret });
    }

    [HttpGet("updates/manifest")]
    [AllowAnonymous]
    public async Task<ActionResult<AgentUpdateManifestDto>> GetUpdateManifest(
        [FromQuery] string platform,
        [FromQuery] string arch,
        CancellationToken ct)
    {
        var ver = await db.AgentVersions
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.Platform == platform.ToLower() && v.Architecture == arch.ToLower() && v.IsCurrent, ct);

        if (ver is null)
            return NotFound(new ApiErrorResponse("AGENT_VERSION_NOT_FOUND", "No hay versión publicada para esa plataforma/arquitectura."));

        return Ok(new AgentUpdateManifestDto(ver.Version, ver.Platform, ver.Architecture, ver.DownloadUrl, ver.ChecksumSha256, ver.Signature));
    }

    [HttpPost("commands/poll")]
    [AllowAnonymous]
    public async Task<ActionResult<IReadOnlyList<AgentCommandDto>>> PollCommands(
        [FromHeader(Name = "X-Agent-Id")] string agentId,
        [FromHeader(Name = "X-Agent-Secret")] string agentSecret,
        CancellationToken ct)
    {
        var agent = await agentService.AuthenticateAgentAsync(agentId, agentSecret, ct);
        if (agent is null)
            return Unauthorized(new ApiErrorResponse("AGENT_UNAUTHORIZED", "Credenciales de agente inválidas."));

        var queued = await db.Operations
            .Where(o => o.OrganizationId == agent.Host.OrganizationId &&
                        o.Status == OperationStatus.Queued &&
                        o.TargetResourceId == agent.HostId &&
                        o.OperationType.StartsWith("agent."))
            .OrderBy(o => o.CreatedAtUtc)
            .Take(10)
            .ToListAsync(ct);

        var commands = new List<AgentCommandDto>();
        foreach (var op in queued)
        {
            op.Status = OperationStatus.Running;
            op.StartedAtUtc = DateTime.UtcNow;
            commands.Add(new AgentCommandDto(op.Id, op.OperationType, op.PayloadJson));
        }

        if (commands.Count > 0)
            await db.SaveChangesAsync(ct);

        return Ok(commands);
    }

    [HttpPost("commands/{operationId:guid}/result")]
    [AllowAnonymous]
    public async Task<IActionResult> ReportCommandResult(
        Guid operationId,
        [FromHeader(Name = "X-Agent-Id")] string agentId,
        [FromHeader(Name = "X-Agent-Secret")] string agentSecret,
        [FromBody] AgentCommandResultRequest request,
        CancellationToken ct)
    {
        var agent = await agentService.AuthenticateAgentAsync(agentId, agentSecret, ct);
        if (agent is null)
            return Unauthorized(new ApiErrorResponse("AGENT_UNAUTHORIZED", "Credenciales de agente inválidas."));

        var op = await db.Operations.FirstOrDefaultAsync(
            o => o.Id == operationId && o.OrganizationId == agent.Host.OrganizationId, ct);
        if (op is null) return NotFound();

        op.Status = request.Succeeded ? OperationStatus.Succeeded : OperationStatus.Failed;
        op.ResultMessage = request.OutputJson ?? request.Message;
        op.CompletedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(agent.Host.OrganizationId, null, agent.Host.Hostname,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "agents.command.completed", nameof(Operation), op.Id.ToString(), request.Succeeded,
            new { op.OperationType, request.Message }, ct: ct);

        return Ok(new { recorded = true });
    }
}
