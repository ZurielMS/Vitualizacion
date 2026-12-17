using System.Text.Json;
using InfrastructureControlCenter.API.Extensions;
using InfrastructureControlCenter.Application.Common;
using InfrastructureControlCenter.Application.DTOs.Workloads;
using InfrastructureControlCenter.Application.Interfaces;
using InfrastructureControlCenter.Connectors.Docker;
using InfrastructureControlCenter.Domain.Entities;
using InfrastructureControlCenter.Domain.Enums;
using InfrastructureControlCenter.Domain.Security;
using InfrastructureControlCenter.Infrastructure.Persistence;
using InfrastructureControlCenter.Modules.Workloads;
using InfrastructureControlCenter.Security.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using HostEntity = InfrastructureControlCenter.Domain.Entities.Host;

namespace InfrastructureControlCenter.API.Controllers;

[ApiController]
[Route("api/v1")]
public sealed class WorkloadsController(
    AppDbContext db,
    DockerEngineClient dockerClient,
    IAuditService auditService) : ControllerBase
{
    // ==================== WINDOWS & LINUX FLEET ====================

    [HttpGet("windows")]
    [HasPermission(PermissionCatalog.InfrastructureView)]
    public Task<ActionResult<IReadOnlyList<OsServerSummaryDto>>> GetWindowsServers(CancellationToken ct)
        => GetServersByOsFamilyAsync("Windows", ct);

    [HttpGet("linux")]
    [HasPermission(PermissionCatalog.InfrastructureView)]
    public Task<ActionResult<IReadOnlyList<OsServerSummaryDto>>> GetLinuxServers(CancellationToken ct)
        => GetServersByOsFamilyAsync("Linux", ct);

    [HttpPost("services/{hostId:guid}/{serviceName}/restart")]
    [HasPermission(PermissionCatalog.ServicesRestart)]
    public async Task<IActionResult> RestartService(Guid hostId, string serviceName, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var host = await db.Hosts.FirstOrDefaultAsync(h => h.Id == hostId && h.OrganizationId == orgId, ct);
        if (host is null) return NotFound();

        var op = QueueAgentCommand(orgId, host.Id, "agent.service.restart", new { serviceName });
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "services.restart.queued", nameof(ServiceEntity), $"{host.Hostname}:{serviceName}", true,
            new { op.Id, serviceName }, ct: ct);

        return Accepted(new { operationId = op.Id, status = op.Status.ToString(), message = $"Reinicio de '{serviceName}' encolado para el agente." });
    }

    // ==================== IIS MANAGER ====================

    [HttpGet("iis/sites")]
    [HasPermission(PermissionCatalog.IisView)]
    public async Task<ActionResult<IReadOnlyList<IisSiteItemDto>>> GetIisSites(CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var sites = await db.IISSites
            .AsNoTracking()
            .Include(s => s.Host)
            .Where(s => s.Host.OrganizationId == orgId)
            .OrderBy(s => s.Host.Hostname)
            .ThenBy(s => s.SiteName)
            .Select(s => new IisSiteItemDto(
                s.Id, s.HostId, s.Host.Hostname, s.SiteName, s.State,
                s.PhysicalPath, s.BindingsJson, s.AppPoolName, s.SslExpiresAtUtc))
            .ToListAsync(ct);

        return Ok(sites);
    }

    [HttpGet("iis/pools")]
    [HasPermission(PermissionCatalog.IisView)]
    public async Task<ActionResult<IReadOnlyList<IisPoolItemDto>>> GetIisPools(CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var pools = await db.IISApplicationPools
            .AsNoTracking()
            .Include(p => p.Host)
            .Where(p => p.Host.OrganizationId == orgId)
            .OrderBy(p => p.Host.Hostname)
            .ThenBy(p => p.PoolName)
            .Select(p => new IisPoolItemDto(
                p.Id, p.HostId, p.Host.Hostname, p.PoolName, p.State,
                p.ManagedRuntimeVersion, p.PipelineMode))
            .ToListAsync(ct);

        return Ok(pools);
    }

    [HttpPost("iis/sites/{id:guid}/{operation}")]
    [HasPermission(PermissionCatalog.IisManage)]
    public async Task<IActionResult> ControlIisSite(Guid id, string operation, CancellationToken ct)
    {
        var act = operation.ToLowerInvariant();
        if (act is not ("start" or "stop" or "restart"))
            return BadRequest(new ApiErrorResponse("IIS_INVALID_ACTION", "Acción inválida (start | stop | restart)."));

        var orgId = User.GetOrganizationId();
        var site = await db.IISSites.Include(s => s.Host).FirstOrDefaultAsync(s => s.Id == id && s.Host.OrganizationId == orgId, ct);
        if (site is null) return NotFound();

        var op = QueueAgentCommand(orgId, site.HostId, $"agent.iis.site.{act}", new { site.SiteName });
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            $"iis.site.{act}", nameof(IISSite), site.SiteName, true, new { op.Id }, ct: ct);

        return Accepted(new { operationId = op.Id, message = $"Acción '{act}' en sitio IIS '{site.SiteName}' encolada." });
    }

    [HttpPost("iis/pools/{id:guid}/{operation}")]
    [HasPermission(PermissionCatalog.IisManage)]
    public async Task<IActionResult> ControlIisPool(Guid id, string operation, CancellationToken ct)
    {
        var act = operation.ToLowerInvariant();
        if (act is not ("start" or "stop" or "recycle"))
            return BadRequest(new ApiErrorResponse("IIS_INVALID_ACTION", "Acción inválida (start | stop | recycle)."));

        var orgId = User.GetOrganizationId();
        var pool = await db.IISApplicationPools.Include(p => p.Host).FirstOrDefaultAsync(p => p.Id == id && p.Host.OrganizationId == orgId, ct);
        if (pool is null) return NotFound();

        var op = QueueAgentCommand(orgId, pool.HostId, $"agent.iis.pool.{act}", new { pool.PoolName });
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            $"iis.pool.{act}", nameof(IISApplicationPool), pool.PoolName, true, new { op.Id }, ct: ct);

        return Accepted(new { operationId = op.Id, message = $"Acción '{act}' en Application Pool '{pool.PoolName}' encolada." });
    }

    // ==================== DOCKER MANAGER ====================

    [HttpGet("docker/connections")]
    [HasPermission(PermissionCatalog.DockerView)]
    public async Task<ActionResult<IReadOnlyList<DockerConnectionDto>>> GetDockerConnections(CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var conns = await db.Connections
            .AsNoTracking()
            .Include(c => c.Provider)
            .Where(c => c.OrganizationId == orgId && c.Provider.Code == "docker")
            .OrderBy(c => c.Name)
            .Select(c => new DockerConnectionDto(c.Id, c.Name, c.Endpoint, c.IsEnabled, c.LastSyncAtUtc, c.LastError))
            .ToListAsync(ct);

        return Ok(conns);
    }

    [HttpPost("docker/connections")]
    [HasPermission(PermissionCatalog.InfrastructureCreate)]
    public async Task<ActionResult<DockerConnectionDto>> CreateDockerConnection([FromBody] CreateDockerConnectionRequest request, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var provider = await db.Providers.FirstAsync(p => p.Code == "docker", ct);

        var conn = new Connection
        {
            OrganizationId = orgId,
            ProviderId = provider.Id,
            Name = request.Name.Trim(),
            Endpoint = request.Endpoint.Trim(),
            EncryptedCredentialsJson = "",
            IsEnabled = true
        };

        db.Connections.Add(conn);
        await db.SaveChangesAsync(ct);

        var test = await dockerClient.TestConnectionAsync(conn.Endpoint, ct);
        conn.LastError = test.Success ? null : test.Message;
        conn.LastSyncAtUtc = test.Success ? DateTime.UtcNow : null;
        await db.SaveChangesAsync(ct);

        return Ok(new DockerConnectionDto(conn.Id, conn.Name, conn.Endpoint, conn.IsEnabled, conn.LastSyncAtUtc, conn.LastError));
    }

    [HttpDelete("docker/connections/{id:guid}")]
    [HasPermission(PermissionCatalog.DockerManage)]
    public async Task<IActionResult> DeleteDockerConnection(Guid id, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var userId = User.GetUserId();
        var conn = await db.Connections
            .Include(c => c.Provider)
            .FirstOrDefaultAsync(c => c.Id == id && c.OrganizationId == orgId && c.Provider.Code == "docker", ct);

        if (conn is null) return NotFound();

        conn.IsDeleted = true;
        conn.DeletedAtUtc = DateTime.UtcNow;
        conn.DeletedByUserId = userId;
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, userId, User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "docker.connection.deleted", nameof(Connection), id.ToString(), true,
            new { conn.Name, conn.Endpoint }, ct: ct);

        return NoContent();
    }

    [HttpGet("docker/connections/{id:guid}/containers")]
    [HasPermission(PermissionCatalog.DockerView)]
    public async Task<IActionResult> GetDockerContainers(Guid id, CancellationToken ct)
    {
        var conn = await FindDockerConnectionAsync(id, ct);
        if (conn is null) return NotFound();
        try
        {
            return Ok(await dockerClient.ListContainersAsync(conn.Endpoint, ct));
        }
        catch (Exception ex)
        {
            return BadRequest(new ApiErrorResponse("DOCKER_ERROR", ex.Message));
        }
    }

    [HttpGet("docker/connections/{id:guid}/images")]
    [HasPermission(PermissionCatalog.DockerView)]
    public async Task<IActionResult> GetDockerImages(Guid id, CancellationToken ct)
    {
        var conn = await FindDockerConnectionAsync(id, ct);
        if (conn is null) return NotFound();
        try { return Ok(await dockerClient.ListImagesAsync(conn.Endpoint, ct)); }
        catch (Exception ex) { return BadRequest(new ApiErrorResponse("DOCKER_ERROR", ex.Message)); }
    }

    [HttpGet("docker/connections/{id:guid}/networks")]
    [HasPermission(PermissionCatalog.DockerView)]
    public async Task<IActionResult> GetDockerNetworks(Guid id, CancellationToken ct)
    {
        var conn = await FindDockerConnectionAsync(id, ct);
        if (conn is null) return NotFound();
        try { return Ok(await dockerClient.ListNetworksAsync(conn.Endpoint, ct)); }
        catch (Exception ex) { return BadRequest(new ApiErrorResponse("DOCKER_ERROR", ex.Message)); }
    }

    [HttpGet("docker/connections/{id:guid}/volumes")]
    [HasPermission(PermissionCatalog.DockerView)]
    public async Task<IActionResult> GetDockerVolumes(Guid id, CancellationToken ct)
    {
        var conn = await FindDockerConnectionAsync(id, ct);
        if (conn is null) return NotFound();
        try { return Ok(await dockerClient.ListVolumesAsync(conn.Endpoint, ct)); }
        catch (Exception ex) { return BadRequest(new ApiErrorResponse("DOCKER_ERROR", ex.Message)); }
    }

    [HttpGet("docker/connections/{id:guid}/containers/{containerId}/logs")]
    [HasPermission(PermissionCatalog.DockerView)]
    public async Task<IActionResult> GetDockerLogs(Guid id, string containerId, [FromQuery] int tail = 100, CancellationToken ct = default)
    {
        var conn = await FindDockerConnectionAsync(id, ct);
        if (conn is null) return NotFound();
        try
        {
            var logs = await dockerClient.GetContainerLogsAsync(conn.Endpoint, containerId, tail, ct);
            return Ok(new { logs });
        }
        catch (Exception ex)
        {
            return BadRequest(new ApiErrorResponse("DOCKER_LOGS_ERROR", ex.Message));
        }
    }

    [HttpPost("docker/connections/{id:guid}/containers/{containerId}/{operation}")]
    [HasPermission(PermissionCatalog.DockerManage)]
    public async Task<IActionResult> ControlDockerContainer(Guid id, string containerId, string operation, CancellationToken ct)
    {
        var conn = await FindDockerConnectionAsync(id, ct);
        if (conn is null) return NotFound();

        try
        {
            await dockerClient.PerformContainerActionAsync(conn.Endpoint, containerId, operation, ct);
            await auditService.RecordAsync(User.GetOrganizationId(), User.GetUserId(), User.GetUsername(),
                HttpContext.Connection.RemoteIpAddress?.ToString(),
                $"docker.container.{operation.ToLowerInvariant()}", nameof(DockerContainer), containerId, true,
                new { conn.Name }, ct: ct);

            return Ok(new { succeeded = true, message = $"Acción '{operation}' ejecutada en contenedor {containerId[..Math.Min(12, containerId.Length)]}." });
        }
        catch (Exception ex)
        {
            return BadRequest(new ApiErrorResponse("DOCKER_ACTION_ERROR", ex.Message));
        }
    }

    // ==================== STORAGE ====================

    [HttpGet("storage")]
    [HasPermission(PermissionCatalog.StorageView)]
    public async Task<ActionResult<IReadOnlyList<StorageSummaryItemDto>>> GetStorage(CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var disks = await db.Disks
            .AsNoTracking()
            .Include(d => d.Host)
            .Where(d => d.Host != null && d.Host.OrganizationId == orgId)
            .OrderBy(d => d.Host!.Hostname)
            .ThenBy(d => d.Name)
            .ToListAsync(ct);

        var items = disks.Select(d =>
        {
            var pct = d.CapacityBytes > 0 ? Math.Round((double)d.UsedBytes * 100.0 / d.CapacityBytes, 2) : 0;
            return new StorageSummaryItemDto(d.Id, d.HostId, d.Host?.Hostname, d.Name, d.MountPoint, d.FileSystem, d.DiskType, d.CapacityBytes, d.UsedBytes, pct);
        }).ToList();

        return Ok(items);
    }

    // ==================== CONTROLLED FILE EXPLORER ====================

    [HttpGet("hosts/{hostId:guid}/files/allowed-roots")]
    [HasPermission(PermissionCatalog.InfrastructureView)]
    public IActionResult GetAllowedFileRoots(Guid hostId)
        => Ok(FilePathSecurityPolicy.GetAllowedRoots());

    [HttpPost("hosts/{hostId:guid}/files/list")]
    [HasPermission(PermissionCatalog.InfrastructureView)]
    public async Task<ActionResult<FileExplorerCommandResponse>> RequestDirectoryListing(
        Guid hostId,
        [FromBody] Dictionary<string, string> body,
        CancellationToken ct)
    {
        var path = body.TryGetValue("path", out var p) ? p : "";
        var (allowed, reason) = FilePathSecurityPolicy.ValidatePath(path);
        var orgId = User.GetOrganizationId();

        if (!allowed)
        {
            await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
                HttpContext.Connection.RemoteIpAddress?.ToString(),
                "files.list.blocked", nameof(HostEntity), hostId.ToString(), false, new { path, reason }, ct: ct);
            return BadRequest(new ApiErrorResponse("FILE_POLICY_BLOCKED", reason));
        }

        var hostExists = await db.Hosts.AnyAsync(h => h.Id == hostId && h.OrganizationId == orgId, ct);
        if (!hostExists) return NotFound();

        var op = QueueAgentCommand(orgId, hostId, "agent.files.list", new { path });
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "files.list.requested", nameof(HostEntity), hostId.ToString(), true, new { path, op.Id }, ct: ct);

        return Accepted(new FileExplorerCommandResponse(op.Id, op.Status.ToString(), null, "Solicitud de listado enviada al agente."));
    }

    [HttpPost("hosts/{hostId:guid}/files/download")]
    [HasPermission(PermissionCatalog.ReportsExport)]
    public async Task<ActionResult<FileExplorerCommandResponse>> RequestFileDownload(
        Guid hostId,
        [FromBody] Dictionary<string, string> body,
        CancellationToken ct)
    {
        var path = body.TryGetValue("path", out var p) ? p : "";
        var (allowed, reason) = FilePathSecurityPolicy.ValidatePath(path);
        var orgId = User.GetOrganizationId();

        if (!allowed)
        {
            await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
                HttpContext.Connection.RemoteIpAddress?.ToString(),
                "files.download.blocked", nameof(HostEntity), hostId.ToString(), false, new { path, reason }, ct: ct);
            return BadRequest(new ApiErrorResponse("FILE_POLICY_BLOCKED", reason));
        }

        var hostExists = await db.Hosts.AnyAsync(h => h.Id == hostId && h.OrganizationId == orgId, ct);
        if (!hostExists) return NotFound();

        var op = QueueAgentCommand(orgId, hostId, "agent.files.read", new { path });
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "files.download.requested", nameof(HostEntity), hostId.ToString(), true, new { path, op.Id }, ct: ct);

        return Accepted(new FileExplorerCommandResponse(op.Id, op.Status.ToString(), null, "Descarga controlada solicitada al agente."));
    }

    [HttpGet("hosts/files/commands/{operationId:guid}")]
    [HasPermission(PermissionCatalog.InfrastructureView)]
    public async Task<ActionResult<FileExplorerCommandResponse>> GetFileCommandStatus(Guid operationId, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var op = await db.Operations.AsNoTracking().FirstOrDefaultAsync(o => o.Id == operationId && o.OrganizationId == orgId, ct);
        if (op is null) return NotFound();

        return Ok(new FileExplorerCommandResponse(op.Id, op.Status.ToString(), op.ResultMessage, op.Status.ToString()));
    }

    private async Task<ActionResult<IReadOnlyList<OsServerSummaryDto>>> GetServersByOsFamilyAsync(string family, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var hosts = await db.Hosts
            .AsNoTracking()
            .Include(h => h.OperatingSystem)
            .Include(h => h.Services)
            .Include(h => h.InstalledPackages)
            .Where(h => h.OrganizationId == orgId &&
                        h.OperatingSystem != null &&
                        h.OperatingSystem.Family.ToLower() == family.ToLower())
            .OrderBy(h => h.Hostname)
            .Select(h => new OsServerSummaryDto(
                h.Id,
                h.Hostname,
                h.IpAddress,
                h.GroupName,
                h.OperatingSystem!.DistributionOrEdition,
                h.OperatingSystem.Version,
                h.OperatingSystem.BuildOrKernel,
                h.OperatingSystem.Architecture,
                h.OperatingSystem.DomainOrWorkgroup,
                h.CpuCores,
                h.TotalMemoryMb,
                h.Services.Count,
                h.InstalledPackages.Count,
                h.LastCommunicationAtUtc))
            .ToListAsync(ct);

        return Ok(hosts);
    }

    private async Task<Connection?> FindDockerConnectionAsync(Guid id, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        return await db.Connections
            .Include(c => c.Provider)
            .FirstOrDefaultAsync(c => c.Id == id && c.OrganizationId == orgId && c.Provider.Code == "docker", ct);
    }

    private Operation QueueAgentCommand(Guid orgId, Guid hostId, string commandType, object payload)
    {
        var op = new Operation
        {
            OrganizationId = orgId,
            RequestedByUserId = User.GetUserId(),
            OperationType = commandType,
            TargetResourceType = nameof(HostEntity),
            TargetResourceId = hostId,
            PayloadJson = JsonSerializer.Serialize(payload),
            IdempotencyKey = $"{commandType}:{hostId}:{Guid.NewGuid():N}",
            Status = OperationStatus.Queued
        };
        db.Operations.Add(op);
        return op;
    }
}
