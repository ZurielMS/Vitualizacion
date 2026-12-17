using InfrastructureControlCenter.API.Extensions;
using InfrastructureControlCenter.Application.Common;
using InfrastructureControlCenter.Application.DTOs.Agents;
using InfrastructureControlCenter.Application.Interfaces;
using InfrastructureControlCenter.Domain.Enums;
using InfrastructureControlCenter.Domain.Security;
using InfrastructureControlCenter.Infrastructure.Persistence;
using InfrastructureControlCenter.Security.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace InfrastructureControlCenter.API.Controllers;

[ApiController]
[Route("api/v1/hosts")]
public sealed class HostsController(AppDbContext db, IAuditService auditService, IMemoryCache cache) : ControllerBase
{
    [HttpGet]
    [HasPermission(PermissionCatalog.InfrastructureView)]
    public async Task<ActionResult<PagedResult<HostListItemDto>>> GetHosts(
        [FromQuery] string? search,
        [FromQuery] string? osFamily,
        [FromQuery] HostStatus? status,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var orgId = User.GetOrganizationId();

        var query = db.Hosts
            .AsNoTracking()
            .Include(h => h.Project)
            .Include(h => h.Environment)
            .Include(h => h.OperatingSystem)
            .Include(h => h.AgentInstallation)
            .Where(h => h.OrganizationId == orgId);

        if (!string.IsNullOrWhiteSpace(osFamily))
            query = query.Where(h => h.OperatingSystem != null && h.OperatingSystem.Family.ToLower() == osFamily.Trim().ToLower());

        if (status.HasValue)
            query = query.Where(h => h.Status == status.Value);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(h =>
                h.Hostname.ToLower().Contains(term) ||
                h.DisplayName.ToLower().Contains(term) ||
                (h.IpAddress != null && h.IpAddress.Contains(term)) ||
                (h.GroupName != null && h.GroupName.ToLower().Contains(term)));
        }

        var total = await query.CountAsync(ct);
        var rawItems = await query
            .OrderBy(h => h.Hostname)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(h => new HostListItemDto(
                h.Id,
                h.Hostname,
                h.DisplayName,
                h.HostType,
                h.IpAddress,
                h.GroupName,
                h.Project != null ? h.Project.Name : null,
                h.Environment != null ? h.Environment.Name : null,
                h.OperatingSystem != null ? h.OperatingSystem.Family : null,
                h.OperatingSystem != null ? h.OperatingSystem.DistributionOrEdition : null,
                h.CpuModel,
                h.CpuCores,
                h.TotalMemoryMb,
                h.Status,
                h.AgentInstallation != null ? h.AgentInstallation.Status : null,
                h.AgentInstallation != null ? h.AgentInstallation.InstalledVersion : null,
                h.LastCommunicationAtUtc,
                null,
                null,
                null,
                null))
            .ToListAsync(ct);

        var pageHostIds = rawItems.Select(x => x.Id).ToList();
        var diskPercents = await db.Disks
            .AsNoTracking()
            .Where(d => d.HostId.HasValue && pageHostIds.Contains(d.HostId.Value) && d.CapacityBytes > 0)
            .GroupBy(d => d.HostId!.Value)
            .Select(g => new
            {
                HostId = g.Key,
                Used = g.Sum(x => x.UsedBytes),
                Total = g.Sum(x => x.CapacityBytes)
            })
            .ToDictionaryAsync(x => x.HostId, x => x.Total > 0 ? Math.Round(x.Used * 100.0 / x.Total, 1) : (double?)null, ct);

        var items = rawItems.Select(item =>
        {
            cache.TryGetValue<HostLiveMetricsSnapshot>($"host_live_metrics:{item.Id}", out var snap);
            diskPercents.TryGetValue(item.Id, out var dbDiskPct);
            return item with
            {
                CpuUsagePercent = snap?.CpuPercent,
                RamUsagePercent = snap?.RamPercent,
                DiskUsagePercent = snap?.DiskPercent ?? dbDiskPct,
                UptimeSeconds = snap?.UptimeSeconds
            };
        }).ToList();

        return Ok(new PagedResult<HostListItemDto>(items, total, page, pageSize));
    }

    [HttpGet("{id:guid}")]
    [HasPermission(PermissionCatalog.InfrastructureView)]
    public async Task<ActionResult<HostDetailDto>> GetHostDetail(Guid id, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var host = await db.Hosts
            .AsNoTracking()
            .Include(h => h.Project)
            .Include(h => h.Environment)
            .Include(h => h.OperatingSystem)
            .Include(h => h.AgentInstallation)
            .FirstOrDefaultAsync(h => h.Id == id && h.OrganizationId == orgId, ct);

        if (host is null) return NotFound();

        var disks = await db.Disks
            .AsNoTracking()
            .Where(d => d.HostId == host.Id)
            .Select(d => new AgentDiskPayload(d.Name, d.MountPoint, d.FileSystem, d.DiskType, d.CapacityBytes, d.UsedBytes))
            .ToListAsync(ct);

        var nics = await db.NetworkInterfaces
            .AsNoTracking()
            .Where(n => n.HostId == host.Id)
            .Select(n => new AgentNicPayload(n.Name, n.IpAddress, n.SubnetMask, n.Gateway, n.MacAddress, n.SpeedMbps, n.IsUp))
            .ToListAsync(ct);

        var services = await db.Services
            .AsNoTracking()
            .Where(s => s.HostId == host.Id)
            .OrderBy(s => s.ServiceName)
            .Select(s => new AgentServicePayload(s.ServiceName, s.DisplayName, s.Status, s.StartupType))
            .ToListAsync(ct);

        var packages = await db.InstalledPackages
            .AsNoTracking()
            .Where(p => p.HostId == host.Id)
            .OrderBy(p => p.Name)
            .Select(p => new AgentPackagePayload(p.Name, p.Version, p.PublisherOrManager))
            .ToListAsync(ct);

        var applications = await db.Applications
            .AsNoTracking()
            .Where(a => a.HostId == host.Id)
            .Select(a => new AgentApplicationPayload(a.Name, a.Version, a.Category, a.Status))
            .ToListAsync(ct);

        var dockerContainers = await db.DockerContainers
            .AsNoTracking()
            .Where(c => c.HostId == host.Id)
            .Select(c => new AgentDockerPayload(c.ContainerId, c.Name, c.Image, c.State, c.RestartCount))
            .ToListAsync(ct);

        var iisSites = await db.IISSites
            .AsNoTracking()
            .Where(s => s.HostId == host.Id)
            .Select(s => new AgentIisSitePayload(s.SiteName, s.State, s.PhysicalPath, s.BindingsJson, s.AppPoolName, s.SslExpiresAtUtc))
            .ToListAsync(ct);

        var iisPools = await db.IISApplicationPools
            .AsNoTracking()
            .Where(p => p.HostId == host.Id)
            .Select(p => new AgentIisPoolPayload(p.PoolName, p.State, p.ManagedRuntimeVersion))
            .ToListAsync(ct);

        var orderedSnapshots = await db.InventorySnapshots
            .AsNoTracking()
            .Where(s => s.HostId == host.Id)
            .OrderByDescending(s => s.CapturedAtUtc)
            .Take(10)
            .Select(s => new InventorySnapshotSummaryDto(s.Id, s.CapturedAtUtc, s.ChecksumSha256))
            .ToListAsync(ct);

        string? systemctlStatusOutput = null;
        var latestSnapshotJson = await db.InventorySnapshots
            .AsNoTracking()
            .Where(s => s.HostId == host.Id)
            .OrderByDescending(s => s.CapturedAtUtc)
            .Select(s => s.SnapshotJson)
            .FirstOrDefaultAsync(ct);

        if (!string.IsNullOrWhiteSpace(latestSnapshotJson))
        {
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(latestSnapshotJson);
                if (doc.RootElement.TryGetProperty("SystemctlStatusOutput", out var prop) ||
                    doc.RootElement.TryGetProperty("systemctlStatusOutput", out prop))
                {
                    if (prop.ValueKind == System.Text.Json.JsonValueKind.String)
                        systemctlStatusOutput = prop.GetString();
                }
            }
            catch
            {
                // Ignore malformed historical snapshot JSON
            }
        }

        return Ok(new HostDetailDto(
            host.Id,
            host.Hostname,
            host.DisplayName,
            host.HostType,
            host.IpAddress,
            host.GroupName,
            host.Location,
            host.Project?.Name,
            host.Environment?.Name,
            host.CpuModel,
            host.CpuCores,
            host.CpuThreads,
            host.TotalMemoryMb,
            host.Status,
            host.LastCommunicationAtUtc,
            host.OperatingSystem is null ? null : new AgentOsPayload(
                host.OperatingSystem.Family,
                host.OperatingSystem.DistributionOrEdition,
                host.OperatingSystem.Version,
                host.OperatingSystem.BuildOrKernel,
                host.OperatingSystem.Architecture,
                host.OperatingSystem.DomainOrWorkgroup),
            host.AgentInstallation is null ? null : new AgentInstallationDto(
                host.AgentInstallation.Id, host.Id, host.Hostname, host.IpAddress, host.GroupName,
                host.AgentInstallation.AgentIdentifier, host.AgentInstallation.Platform,
                host.AgentInstallation.Architecture, host.AgentInstallation.InstalledVersion,
                host.AgentInstallation.Status, host.AgentInstallation.HeartbeatIntervalSeconds,
                host.AgentInstallation.MetricsIntervalSeconds, host.AgentInstallation.LastHeartbeatAtUtc,
                host.AgentInstallation.LastErrorMessage, host.AgentInstallation.CreatedAtUtc),
            disks,
            nics,
            services,
            packages,
            applications,
            dockerContainers,
            iisSites,
            iisPools,
            orderedSnapshots,
            systemctlStatusOutput));
    }

    [HttpPatch("{id:guid}/status")]
    [HasPermission(PermissionCatalog.InfrastructureUpdate)]
    public async Task<IActionResult> SetHostEnabled(Guid id, [FromBody] SetHostEnabledRequest request, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var userId = User.GetUserId();
        var host = await db.Hosts
            .Include(h => h.AgentInstallation)
            .FirstOrDefaultAsync(h => h.Id == id && h.OrganizationId == orgId, ct);

        if (host is null) return NotFound();

        if (!request.Enabled)
        {
            host.Status = HostStatus.Maintenance;
            var openAlerts = await db.Alerts
                .Where(a => a.OrganizationId == orgId && a.HostId == host.Id && a.Status != AlertStatus.Resolved)
                .ToListAsync(ct);
            foreach (var alert in openAlerts)
            {
                alert.Status = AlertStatus.Resolved;
                alert.ResolvedAtUtc = DateTime.UtcNow;
            }
        }
        else
        {
            var recentlySeen = host.LastCommunicationAtUtc.HasValue &&
                               host.LastCommunicationAtUtc.Value >= DateTime.UtcNow.AddMinutes(-5);
            host.Status = recentlySeen ? HostStatus.Online : HostStatus.Offline;
        }

        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, userId, User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            request.Enabled ? "hosts.enabled" : "hosts.disabled",
            nameof(Domain.Entities.Host), id.ToString(), true,
            new { host.Hostname, Enabled = request.Enabled, Status = host.Status.ToString() }, host.ProjectId, ct: ct);

        return Ok(new { id = host.Id, status = host.Status, enabled = host.Status != HostStatus.Maintenance });
    }

    [HttpDelete("{id:guid}")]
    [HasPermission(PermissionCatalog.InfrastructureDelete)]
    public async Task<IActionResult> DeleteHost(Guid id, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var userId = User.GetUserId();
        var host = await db.Hosts
            .Include(h => h.AgentInstallation)
            .FirstOrDefaultAsync(h => h.Id == id && h.OrganizationId == orgId, ct);

        if (host is null) return NotFound();

        host.IsDeleted = true;
        host.DeletedAtUtc = DateTime.UtcNow;
        host.DeletedByUserId = userId;

        if (host.AgentInstallation is not null)
        {
            host.AgentInstallation.Status = AgentStatus.Revoked;
        }

        var openAlerts = await db.Alerts
            .Where(a => a.OrganizationId == orgId && a.HostId == host.Id && a.Status != AlertStatus.Resolved)
            .ToListAsync(ct);

        foreach (var alert in openAlerts)
        {
            alert.Status = AlertStatus.Resolved;
            alert.ResolvedAtUtc = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, userId, User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "hosts.deleted", nameof(Domain.Entities.Host), id.ToString(), true,
            new { host.Hostname, host.IpAddress }, host.ProjectId, ct: ct);

        return NoContent();
    }
}

public sealed record SetHostEnabledRequest(bool Enabled);
