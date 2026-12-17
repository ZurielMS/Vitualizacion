using System.Text.Json;
using InfrastructureControlCenter.Application.Common;
using InfrastructureControlCenter.Application.Interfaces;
using InfrastructureControlCenter.Connectors.HyperV;
using InfrastructureControlCenter.Connectors.Kvm;
using InfrastructureControlCenter.Domain.Entities;
using InfrastructureControlCenter.Domain.Enums;
using InfrastructureControlCenter.Infrastructure.Persistence;
using InfrastructureControlCenter.Modules.Virtualization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace InfrastructureControlCenter.API.Controllers;

[ApiController]
[Route("api/v1/gateways/hyperv")]
public sealed class HyperVGatewayController(
    AppDbContext db,
    VirtualizationService virtService,
    IAuditService auditService) : ControllerBase
{
    [HttpPost("/api/v1/gateways/kvm/sync")]
    [AllowAnonymous]
    public async Task<IActionResult> SyncKvm(
        [FromHeader(Name = "X-Gateway-Id")] string gatewayId,
        [FromHeader(Name = "X-Gateway-Token")] string gatewayToken,
        [FromBody] KvmSyncPayload payload,
        CancellationToken ct)
    {
        var conn = await virtService.AuthenticateGatewayAsync("kvm", gatewayId, gatewayToken, ct);
        if (conn is null)
            return Unauthorized(new ApiErrorResponse("GATEWAY_UNAUTHORIZED", "Credenciales de Gateway KVM inválidas."));

        await virtService.ProcessKvmSyncAsync(conn, payload, ct);
        return Ok(new { synced = true, syncedAtUtc = DateTime.UtcNow });
    }

    [HttpPost("sync")]
    [AllowAnonymous]
    public async Task<IActionResult> Sync(
        [FromHeader(Name = "X-Gateway-Id")] string gatewayId,
        [FromHeader(Name = "X-Gateway-Token")] string gatewayToken,
        [FromBody] HyperVSyncPayload payload,
        CancellationToken ct)
    {
        var conn = await virtService.AuthenticateGatewayAsync("hyperv", gatewayId, gatewayToken, ct);
        if (conn is null)
            return Unauthorized(new ApiErrorResponse("GATEWAY_UNAUTHORIZED", "Credenciales de Gateway Hyper-V inválidas."));

        await virtService.ProcessHyperVSyncAsync(conn, payload, ct);
        return Ok(new { synced = true, syncedAtUtc = DateTime.UtcNow });
    }

    [HttpPost("commands/poll")]
    [AllowAnonymous]
    public async Task<ActionResult<IReadOnlyList<HyperVGatewayCommandDto>>> PollCommands(
        [FromHeader(Name = "X-Gateway-Id")] string gatewayId,
        [FromHeader(Name = "X-Gateway-Token")] string gatewayToken,
        CancellationToken ct)
    {
        var conn = await virtService.AuthenticateGatewayAsync("hyperv", gatewayId, gatewayToken, ct);
        if (conn is null)
            return Unauthorized(new ApiErrorResponse("GATEWAY_UNAUTHORIZED", "Credenciales de Gateway Hyper-V inválidas."));

        var queued = await db.Operations
            .Where(o => o.OrganizationId == conn.OrganizationId &&
                        o.Status == OperationStatus.Queued &&
                        o.OperationType.StartsWith("vm."))
            .OrderBy(o => o.CreatedAtUtc)
            .Take(10)
            .ToListAsync(ct);

        var result = new List<HyperVGatewayCommandDto>();
        var connIdToken = conn.Id.ToString();

        foreach (var op in queued)
        {
            if (!op.PayloadJson.Contains(connIdToken, StringComparison.OrdinalIgnoreCase))
                continue;

            using var doc = JsonDocument.Parse(op.PayloadJson);
            var action = doc.RootElement.TryGetProperty("action", out var a) ? a.GetString() ?? "" : "";
            var extId = doc.RootElement.TryGetProperty("ExternalId", out var e1)
                ? e1.GetString() ?? ""
                : doc.RootElement.TryGetProperty("externalId", out var e2) ? e2.GetString() ?? "" : "";
            var innerPayload = doc.RootElement.TryGetProperty("payload", out var p) ? p.GetRawText() : "{}";

            op.Status = OperationStatus.Running;
            op.StartedAtUtc = DateTime.UtcNow;

            result.Add(new HyperVGatewayCommandDto(op.Id, action, extId, innerPayload));
        }

        if (result.Count > 0)
            await db.SaveChangesAsync(ct);

        return Ok(result);
    }

    [HttpPost("commands/{operationId:guid}/result")]
    [AllowAnonymous]
    public async Task<IActionResult> ReportResult(
        Guid operationId,
        [FromHeader(Name = "X-Gateway-Id")] string gatewayId,
        [FromHeader(Name = "X-Gateway-Token")] string gatewayToken,
        [FromBody] HyperVGatewayCommandResultRequest request,
        CancellationToken ct)
    {
        var conn = await virtService.AuthenticateGatewayAsync("hyperv", gatewayId, gatewayToken, ct);
        if (conn is null)
            return Unauthorized(new ApiErrorResponse("GATEWAY_UNAUTHORIZED", "Credenciales de Gateway Hyper-V inválidas."));

        var op = await db.Operations.FirstOrDefaultAsync(o => o.Id == operationId && o.OrganizationId == conn.OrganizationId, ct);
        if (op is null) return NotFound();

        op.Status = request.Succeeded ? OperationStatus.Succeeded : OperationStatus.Failed;
        op.ResultMessage = request.Message;
        op.CompletedAtUtc = DateTime.UtcNow;

        if (request.Succeeded && op.TargetResourceId.HasValue && op.TargetResourceType == nameof(VirtualMachine))
        {
            var vm = await db.VirtualMachines.FirstOrDefaultAsync(v => v.Id == op.TargetResourceId.Value, ct);
            if (vm is not null)
            {
                if (op.OperationType == "vm.start" || op.OperationType == "vm.restart")
                    vm.PowerState = VmPowerState.Running;
                else if (op.OperationType == "vm.stop")
                    vm.PowerState = VmPowerState.Stopped;
                else if (op.OperationType == "vm.delete")
                {
                    vm.IsDeleted = true;
                    vm.DeletedAtUtc = DateTime.UtcNow;
                }
            }
        }

        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(conn.OrganizationId, null, gatewayId,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "virtualization.hyperv.command_completed", nameof(Operation), op.Id.ToString(),
            request.Succeeded, new { op.OperationType, request.Message }, ct: ct);

        return Ok(new { recorded = true });
    }
}
