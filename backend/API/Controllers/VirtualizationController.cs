using System.Text.Json;
using InfrastructureControlCenter.API.Extensions;
using InfrastructureControlCenter.Application.Common;
using InfrastructureControlCenter.Application.DTOs.Virtualization;
using InfrastructureControlCenter.Application.Interfaces;
using InfrastructureControlCenter.Domain.Entities;
using InfrastructureControlCenter.Domain.Enums;
using InfrastructureControlCenter.Domain.Security;
using InfrastructureControlCenter.Infrastructure.Persistence;
using InfrastructureControlCenter.Modules.Virtualization;
using InfrastructureControlCenter.Security.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace InfrastructureControlCenter.API.Controllers;

[ApiController]
[Route("api/v1/virtualization")]
public sealed class VirtualizationController(
    AppDbContext db,
    VirtualizationService virtService,
    IAuditService auditService) : ControllerBase
{
    [HttpGet("connections")]
    [HasPermission(PermissionCatalog.VirtualMachinesView)]
    public async Task<ActionResult<IReadOnlyList<ProviderConnectionDto>>> GetConnections(CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var list = await db.Connections
            .AsNoTracking()
            .Include(c => c.Provider)
            .Where(c => c.OrganizationId == orgId && (c.Provider.Category == "Cloud" || c.Provider.Category == "Hypervisor"))
            .OrderBy(c => c.Name)
            .Select(c => new ProviderConnectionDto(
                c.Id,
                c.Provider.Code,
                c.Provider.Name,
                c.Name,
                c.Endpoint,
                c.RegionOrDatacenter,
                c.IsEnabled,
                c.LastSyncAtUtc,
                c.LastError,
                c.Hosts.Count,
                c.Hosts.SelectMany(h => h.VirtualMachines).Count()))
            .ToListAsync(ct);

        return Ok(list);
    }

    [HttpPost("connections/azure")]
    [HasPermission(PermissionCatalog.InfrastructureCreate)]
    public async Task<ActionResult<ProviderConnectionDto>> CreateAzureConnection(
        [FromBody] CreateAzureConnectionRequest request,
        CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var dto = await virtService.CreateAzureConnectionAsync(orgId, request, ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "virtualization.azure.created", nameof(Connection), dto.Id.ToString(), true,
            new { dto.Name, request.SubscriptionId }, ct: ct);

        return Ok(dto);
    }

    [HttpPost("connections/aws")]
    [HasPermission(PermissionCatalog.InfrastructureCreate)]
    public async Task<ActionResult<ProviderConnectionDto>> CreateAwsConnection(
        [FromBody] CreateAwsConnectionRequest request,
        CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var dto = await virtService.CreateAwsConnectionAsync(orgId, request, ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "virtualization.aws.created", nameof(Connection), dto.Id.ToString(), true,
            new { dto.Name, request.Region }, ct: ct);

        return Ok(dto);
    }

    [HttpPost("connections/vmware")]
    [HasPermission(PermissionCatalog.InfrastructureCreate)]
    public async Task<ActionResult<ProviderConnectionDto>> CreateVMwareConnection(
        [FromBody] CreateVMwareConnectionRequest request,
        CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var dto = await virtService.CreateVMwareConnectionAsync(orgId, request, ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "virtualization.vmware.created", nameof(Connection), dto.Id.ToString(), true,
            new { dto.Name, request.Endpoint }, ct: ct);

        return Ok(dto);
    }

    [HttpPost("connections/proxmox")]
    [HasPermission(PermissionCatalog.InfrastructureCreate)]
    public async Task<ActionResult<ProviderConnectionDto>> CreateProxmoxConnection(
        [FromBody] CreateProxmoxConnectionRequest request,
        CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var dto = await virtService.CreateProxmoxConnectionAsync(orgId, request, ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "virtualization.proxmox.created", nameof(Connection), dto.Id.ToString(), true,
            new { dto.Name, request.Endpoint }, ct: ct);

        return Ok(dto);
    }

    [HttpPost("connections/kvm")]
    [HasPermission(PermissionCatalog.InfrastructureCreate)]
    public async Task<ActionResult<HyperVConnectionCreatedDto>> CreateKvmConnection(
        [FromBody] CreateKvmConnectionRequest request,
        CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var created = await virtService.CreateKvmConnectionAsync(orgId, $"{Request.Scheme}://{Request.Host}", request, ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "virtualization.kvm.created", nameof(Connection), created.Connection.Id.ToString(), true,
            new { created.Connection.Name, created.GatewayIdentifier }, ct: ct);

        return Ok(created);
    }

    [HttpPost("connections/hyperv")]
    [HasPermission(PermissionCatalog.InfrastructureCreate)]
    public async Task<ActionResult<HyperVConnectionCreatedDto>> CreateHyperVConnection(
        [FromBody] CreateHyperVConnectionRequest request,
        CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var created = await virtService.CreateHyperVConnectionAsync(orgId, $"{Request.Scheme}://{Request.Host}", request, ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "virtualization.hyperv.created", nameof(Connection), created.Connection.Id.ToString(), true,
            new { created.Connection.Name, created.GatewayIdentifier }, ct: ct);

        return Ok(created);
    }

    [HttpPost("connections/{id:guid}/test")]
    [HasPermission(PermissionCatalog.VirtualMachinesView)]
    public async Task<IActionResult> TestConnection(Guid id, CancellationToken ct)
    {
        try
        {
            return Ok(await virtService.TestConnectionAsync(User.GetOrganizationId(), id, ct));
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
    }

    [HttpPost("connections/{id:guid}/sync")]
    [HasPermission(PermissionCatalog.InfrastructureUpdate)]
    public async Task<IActionResult> SyncConnection(Guid id, CancellationToken ct)
    {
        try
        {
            var (hosts, vms) = await virtService.SyncConnectionAsync(User.GetOrganizationId(), id, ct);
            return Ok(new { hosts, vms, syncedAtUtc = DateTime.UtcNow });
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (Exception ex)
        {
            return BadRequest(new ApiErrorResponse("SYNC_FAILED", ex.Message));
        }
    }

    [HttpDelete("connections/{id:guid}")]
    [HasPermission(PermissionCatalog.InfrastructureDelete)]
    public async Task<IActionResult> DeleteConnection(Guid id, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var conn = await db.Connections.FirstOrDefaultAsync(c => c.Id == id && c.OrganizationId == orgId, ct);
        if (conn is null) return NotFound();

        conn.IsDeleted = true;
        conn.DeletedAtUtc = DateTime.UtcNow;
        conn.DeletedByUserId = User.GetUserId();
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("vms")]
    [HasPermission(PermissionCatalog.VirtualMachinesView)]
    public async Task<ActionResult<IReadOnlyList<VirtualMachineListItemDto>>> GetVirtualMachines(
        [FromQuery] string? provider,
        [FromQuery] string? search,
        CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var query = db.VirtualMachines
            .AsNoTracking()
            .Include(v => v.Host)
            .Where(v => v.Host.OrganizationId == orgId);

        if (!string.IsNullOrWhiteSpace(provider))
            query = query.Where(v => v.ProviderCode == provider.Trim().ToLower());

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(v => v.Name.ToLower().Contains(term) || v.Host.Hostname.ToLower().Contains(term));
        }

        var items = await query
            .OrderBy(v => v.Name)
            .Select(v => new VirtualMachineListItemDto(
                v.Id, v.HostId, v.Host.Hostname, v.Host.ConnectionId, v.ExternalId,
                v.Name, v.ProviderCode, v.PowerState, v.CpuCores, v.MemoryMb,
                v.OsName, v.IpAddress, v.ResourceGroup))
            .ToListAsync(ct);

        return Ok(items);
    }

    [HttpPost("vms")]
    [HasPermission(PermissionCatalog.VirtualMachinesCreate)]
    public async Task<ActionResult<VirtualizationOperationDto>> CreateHyperVVm(
        [FromBody] CreateHyperVVmRequest request,
        CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var conn = await db.Connections.Include(c => c.Provider)
            .FirstOrDefaultAsync(c => c.Id == request.ConnectionId && c.OrganizationId == orgId && c.Provider.Code == "hyperv", ct);

        if (conn is null)
            return NotFound(new ApiErrorResponse("HYPERV_CONN_NOT_FOUND", "Conexión Hyper-V no encontrada."));

        var op = new Operation
        {
            OrganizationId = orgId,
            RequestedByUserId = User.GetUserId(),
            OperationType = "vm.create",
            TargetResourceType = nameof(Connection),
            TargetResourceId = conn.Id,
            PayloadJson = JsonSerializer.Serialize(new { connId = conn.Id, externalId = Guid.Empty.ToString(), action = "CreateVm", payload = request }),
            IdempotencyKey = $"vm:create:{Guid.NewGuid():N}",
            Status = OperationStatus.Queued,
            ResultMessage = "Creación de VM encolada para Hyper-V Windows Gateway."
        };
        db.Operations.Add(op);
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "virtualmachines.create.queued", nameof(Operation), op.Id.ToString(), true,
            new { request.Name, request.CpuCores, request.MemoryMb }, ct: ct);

        return Accepted(new VirtualizationOperationDto(op.Id, op.OperationType, op.TargetResourceType,
            op.TargetResourceId, op.Status, op.ResultMessage, op.CreatedAtUtc, op.CompletedAtUtc));
    }

    [HttpPost("vms/{id:guid}/start")]
    [HasPermission(PermissionCatalog.VirtualMachinesStart)]
    public Task<ActionResult<VirtualizationOperationDto>> StartVm(Guid id, CancellationToken ct)
        => ExecuteVmActionAsync(id, "Start", null, ct);

    [HttpPost("vms/{id:guid}/stop")]
    [HasPermission(PermissionCatalog.VirtualMachinesStop)]
    public Task<ActionResult<VirtualizationOperationDto>> StopVm(Guid id, CancellationToken ct)
        => ExecuteVmActionAsync(id, "Stop", null, ct);

    [HttpPost("vms/{id:guid}/restart")]
    [HasPermission(PermissionCatalog.VirtualMachinesRestart)]
    public Task<ActionResult<VirtualizationOperationDto>> RestartVm(Guid id, CancellationToken ct)
        => ExecuteVmActionAsync(id, "Restart", null, ct);

    [HttpPost("vms/{id:guid}/resize")]
    [HasPermission(PermissionCatalog.VirtualMachinesResize)]
    public Task<ActionResult<VirtualizationOperationDto>> ResizeVm(Guid id, [FromBody] ResizeVmActionRequest req, CancellationToken ct)
        => ExecuteVmActionAsync(id, "Resize", req, ct);

    [HttpDelete("vms/{id:guid}")]
    [HasPermission(PermissionCatalog.VirtualMachinesDelete)]
    public Task<ActionResult<VirtualizationOperationDto>> DeleteVm(Guid id, CancellationToken ct)
        => ExecuteVmActionAsync(id, "Delete", null, ct);

    [HttpPost("vms/{id:guid}/snapshots")]
    [HasPermission(PermissionCatalog.VirtualMachinesSnapshot)]
    public Task<ActionResult<VirtualizationOperationDto>> CreateSnapshot(Guid id, [FromBody] CreateSnapshotActionRequest req, CancellationToken ct)
        => ExecuteVmActionAsync(id, "CreateCheckpoint", req, ct);

    [HttpPost("vms/{id:guid}/snapshots/restore")]
    [HasPermission(PermissionCatalog.VirtualMachinesSnapshot)]
    public Task<ActionResult<VirtualizationOperationDto>> RestoreSnapshot(Guid id, [FromBody] SnapshotActionRequest req, CancellationToken ct)
        => ExecuteVmActionAsync(id, "RestoreCheckpoint", req, ct);

    [HttpGet("networks")]
    [HasPermission(PermissionCatalog.InfrastructureView)]
    public async Task<ActionResult<IReadOnlyList<VirtualNetworkItemDto>>> GetVirtualNetworks(CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var nets = await db.NetworkInterfaces
            .AsNoTracking()
            .Include(n => n.Host)
            .Where(n => n.Host.OrganizationId == orgId)
            .OrderBy(n => n.Host.Hostname)
            .ThenBy(n => n.Name)
            .Select(n => new VirtualNetworkItemDto(
                n.Id, n.HostId, n.Host.Hostname, n.Name, n.IpAddress, n.SubnetMask,
                n.Gateway, n.MacAddress, n.VirtualNetworkName, n.VlanId, n.IsUp))
            .ToListAsync(ct);

        return Ok(nets);
    }

    [HttpGet("storage")]
    [HasPermission(PermissionCatalog.StorageView)]
    public async Task<ActionResult<IReadOnlyList<VirtualStorageItemDto>>> GetVirtualStorage(CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var disks = await db.Disks
            .AsNoTracking()
            .Include(d => d.Host)
            .Include(d => d.VirtualMachine)
            .Where(d => d.Host != null && d.Host.OrganizationId == orgId)
            .OrderBy(d => d.Name)
            .Select(d => new VirtualStorageItemDto(
                d.Id, d.HostId, d.Host != null ? d.Host.Hostname : null,
                d.VirtualMachineId, d.VirtualMachine != null ? d.VirtualMachine.Name : null,
                d.Name, d.MountPoint, d.FileSystem, d.DiskType, d.CapacityBytes, d.UsedBytes))
            .ToListAsync(ct);

        return Ok(disks);
    }

    [HttpGet("history")]
    [HasPermission(PermissionCatalog.VirtualMachinesView)]
    public async Task<ActionResult<IReadOnlyList<VirtualizationOperationDto>>> GetHistory(CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var ops = await db.Operations
            .AsNoTracking()
            .Where(o => o.OrganizationId == orgId && o.OperationType.StartsWith("vm."))
            .OrderByDescending(o => o.CreatedAtUtc)
            .Take(50)
            .Select(o => new VirtualizationOperationDto(
                o.Id, o.OperationType, o.TargetResourceType, o.TargetResourceId,
                o.Status, o.ResultMessage, o.CreatedAtUtc, o.CompletedAtUtc))
            .ToListAsync(ct);

        return Ok(ops);
    }

    private async Task<ActionResult<VirtualizationOperationDto>> ExecuteVmActionAsync(
        Guid vmId,
        string action,
        object? payload,
        CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var vm = await db.VirtualMachines
            .Include(v => v.Host)
                .ThenInclude(h => h.Connection)
            .FirstOrDefaultAsync(v => v.Id == vmId && v.Host.OrganizationId == orgId, ct);

        if (vm is null) return NotFound();

        var op = await virtService.ExecuteOrQueueVmOperationAsync(orgId, User.GetUserId(), vm, action, payload, ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            $"virtualmachines.{action.ToLowerInvariant()}", nameof(VirtualMachine), vm.Id.ToString(),
            op.Status != OperationStatus.Failed,
            new { vm.Name, vm.ProviderCode, op.Status, op.ResultMessage }, ct: ct);

        return Ok(new VirtualizationOperationDto(
            op.Id, op.OperationType, op.TargetResourceType, op.TargetResourceId,
            op.Status, op.ResultMessage, op.CreatedAtUtc, op.CompletedAtUtc));
    }
}
