using InfrastructureControlCenter.API.Extensions;
using InfrastructureControlCenter.Application.Common;
using InfrastructureControlCenter.Application.DTOs.Operations;
using InfrastructureControlCenter.Application.Interfaces;
using InfrastructureControlCenter.Domain.Entities;
using InfrastructureControlCenter.Domain.Enums;
using InfrastructureControlCenter.Domain.Security;
using InfrastructureControlCenter.Infrastructure.Persistence;
using InfrastructureControlCenter.Security.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace InfrastructureControlCenter.API.Controllers;

[ApiController]
[Route("api/v1/operations")]
public sealed class OperationsController(
    AppDbContext db,
    IOperationQueuePublisher queuePublisher,
    IAuditService auditService) : ControllerBase
{
    private static readonly HashSet<string> AllowedOperationTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "monitoring.evaluate",
        "system.healthcheck",
        "vm.start",
        "vm.stop",
        "vm.restart",
        "vm.delete",
        "agent.service.restart",
        "agent.iis.site.restart",
        "agent.iis.pool.recycle"
    };

    private static readonly HashSet<string> CriticalOperationTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "vm.delete",
        "vm.stop",
        "agent.revoke"
    };

    [HttpGet]
    [Authorize]
    public async Task<ActionResult<PagedResult<OperationItemDto>>> GetOperations(
        [FromQuery] OperationStatus? status,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var orgId = User.GetOrganizationId();

        var query = db.Operations
            .AsNoTracking()
            .Include(o => o.Approvals)
            .Where(o => o.OrganizationId == orgId);

        if (status.HasValue)
            query = query.Where(o => o.Status == status.Value);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(o =>
                o.OperationType.ToLower().Contains(term) ||
                o.TargetResourceType.ToLower().Contains(term) ||
                (o.ResultMessage != null && o.ResultMessage.ToLower().Contains(term)));
        }

        var total = await query.CountAsync(ct);
        var usersLookup = await db.Users.AsNoTracking().Where(u => u.OrganizationId == orgId)
            .ToDictionaryAsync(u => u.Id, u => u.Username, ct);

        var rawItems = await query
            .OrderByDescending(o => o.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var items = rawItems.Select(o =>
        {
            var latestApproval = o.Approvals.OrderByDescending(a => a.CreatedAtUtc).FirstOrDefault();
            return new OperationItemDto(
                o.Id,
                o.OperationType,
                o.TargetResourceType,
                o.TargetResourceId,
                o.IdempotencyKey,
                o.Status.ToString(),
                o.RequiresApproval,
                o.RetryCount,
                o.TimeoutSeconds,
                o.ResultMessage,
                usersLookup.TryGetValue(o.RequestedByUserId, out var reqName) ? reqName : "sistema",
                latestApproval?.Status.ToString(),
                latestApproval?.ApproverUserId.HasValue == true && usersLookup.TryGetValue(latestApproval.ApproverUserId.Value, out var appName) ? appName : null,
                o.CreatedAtUtc,
                o.StartedAtUtc,
                o.CompletedAtUtc);
        }).ToList();

        return Ok(new PagedResult<OperationItemDto>(items, total, page, pageSize));
    }

    [HttpPost]
    [HasPermission(PermissionCatalog.ServicesRestart)]
    public async Task<ActionResult<OperationItemDto>> EnqueueOperation([FromBody] CreateOperationRequest request, CancellationToken ct)
    {
        if (!AllowedOperationTypes.Contains(request.OperationType))
            return BadRequest(new ApiErrorResponse("OP_NOT_ALLOWED",
                "Solo se permiten acciones tipadas predefinidas; la ejecución arbitraria de shell está bloqueada."));

        var orgId = User.GetOrganizationId();
        var userId = User.GetUserId();
        var idemKey = string.IsNullOrWhiteSpace(request.IdempotencyKey)
            ? $"{request.OperationType}:{Guid.NewGuid():N}"
            : request.IdempotencyKey.Trim();

        // Prevent duplicate queued/succeeded operations with same IdempotencyKey
        var duplicate = await db.Operations.AsNoTracking()
            .FirstOrDefaultAsync(o => o.IdempotencyKey == idemKey, ct);
        if (duplicate is not null)
        {
            return Conflict(new ApiErrorResponse("OP_DUPLICATE_IDEMPOTENCY",
                $"Ya existe una operación registrada con IdempotencyKey '{idemKey}' (ID: {duplicate.Id})."));
        }

        var requiresApproval = request.RequiresApproval || CriticalOperationTypes.Contains(request.OperationType);

        var op = new Operation
        {
            OrganizationId = orgId,
            RequestedByUserId = userId,
            OperationType = request.OperationType.Trim(),
            TargetResourceType = request.TargetResourceType.Trim(),
            TargetResourceId = request.TargetResourceId,
            PayloadJson = string.IsNullOrWhiteSpace(request.PayloadJson) ? "{}" : request.PayloadJson,
            IdempotencyKey = idemKey,
            RequiresApproval = requiresApproval,
            TimeoutSeconds = Math.Clamp(request.TimeoutSeconds, 10, 600),
            Status = requiresApproval ? OperationStatus.PendingApproval : OperationStatus.Queued,
            ResultMessage = requiresApproval
                ? "Operación crítica en espera de aprobación de segundo operador/administrador."
                : "Encolada en RabbitMQ para ejecución por Worker."
        };

        db.Operations.Add(op);
        if (requiresApproval)
        {
            db.Approvals.Add(new Approval
            {
                Operation = op,
                Status = ApprovalStatus.Pending
            });
        }

        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, userId, User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            requiresApproval ? "operations.pending_approval" : "operations.queued",
            nameof(Operation), op.Id.ToString(), true,
            new { op.OperationType, op.IdempotencyKey, op.RequiresApproval }, correlationOperationId: op.Id, ct: ct);

        if (!requiresApproval)
            await queuePublisher.PublishOperationAsync(op.Id, ct);

        return Accepted(new OperationItemDto(
            op.Id, op.OperationType, op.TargetResourceType, op.TargetResourceId, op.IdempotencyKey,
            op.Status.ToString(), op.RequiresApproval, op.RetryCount, op.TimeoutSeconds,
            op.ResultMessage, User.GetUsername(), requiresApproval ? "Pending" : null, null,
            op.CreatedAtUtc, null, null));
    }

    [HttpPost("{id:guid}/approve")]
    [HasPermission(PermissionCatalog.SettingsManage)]
    public async Task<IActionResult> Approve(Guid id, [FromBody] ApprovalDecisionRequest? request, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var approverId = User.GetUserId();
        var op = await db.Operations.Include(o => o.Approvals)
            .FirstOrDefaultAsync(o => o.Id == id && o.OrganizationId == orgId, ct);

        if (op is null) return NotFound();
        if (op.Status != OperationStatus.PendingApproval)
            return BadRequest(new ApiErrorResponse("OP_NOT_PENDING_APPROVAL", "La operación no está pendiente de aprobación."));

        // Enforce dual approval unless explicitly testing single superadmin only when no other user exists?
        // Always enforce distinct second approver to guarantee dual control!
        if (op.RequestedByUserId == approverId)
            return BadRequest(new ApiErrorResponse("OP_DUAL_APPROVAL_REQUIRED",
                "Control dual obligatorio: un segundo usuario autorizado debe aprobar esta operación crítica."));

        var approval = op.Approvals.FirstOrDefault(a => a.Status == ApprovalStatus.Pending)
                       ?? new Approval { OperationId = op.Id };

        approval.ApproverUserId = approverId;
        approval.Status = ApprovalStatus.Approved;
        approval.Comments = request?.Comments;
        approval.DecidedAtUtc = DateTime.UtcNow;
        if (approval.Id == Guid.Empty) db.Approvals.Add(approval);

        op.Status = OperationStatus.Queued;
        op.ResultMessage = "Aprobada y encolada en RabbitMQ para ejecución.";
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, approverId, User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "operations.approved", nameof(Operation), op.Id.ToString(), true,
            new { op.OperationType, request?.Comments }, correlationOperationId: op.Id, ct: ct);

        await queuePublisher.PublishOperationAsync(op.Id, ct);
        return Ok(new { status = op.Status.ToString() });
    }

    [HttpPost("{id:guid}/reject")]
    [HasPermission(PermissionCatalog.SettingsManage)]
    public async Task<IActionResult> Reject(Guid id, [FromBody] ApprovalDecisionRequest? request, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var approverId = User.GetUserId();
        var op = await db.Operations.Include(o => o.Approvals)
            .FirstOrDefaultAsync(o => o.Id == id && o.OrganizationId == orgId, ct);

        if (op is null) return NotFound();
        if (op.Status != OperationStatus.PendingApproval)
            return BadRequest(new ApiErrorResponse("OP_NOT_PENDING_APPROVAL", "La operación no está pendiente de aprobación."));

        var approval = op.Approvals.FirstOrDefault(a => a.Status == ApprovalStatus.Pending);
        if (approval is not null)
        {
            approval.ApproverUserId = approverId;
            approval.Status = ApprovalStatus.Rejected;
            approval.Comments = request?.Comments;
            approval.DecidedAtUtc = DateTime.UtcNow;
        }

        op.Status = OperationStatus.Rejected;
        op.ResultMessage = string.IsNullOrWhiteSpace(request?.Comments) ? "Operación rechazada." : $"Rechazada: {request.Comments}";
        op.CompletedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, approverId, User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "operations.rejected", nameof(Operation), op.Id.ToString(), true,
            new { op.OperationType, request?.Comments }, correlationOperationId: op.Id, ct: ct);

        return Ok(new { status = op.Status.ToString() });
    }

    [HttpPost("{id:guid}/retry")]
    [HasPermission(PermissionCatalog.ServicesRestart)]
    public async Task<IActionResult> Retry(Guid id, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var op = await db.Operations.FirstOrDefaultAsync(o => o.Id == id && o.OrganizationId == orgId, ct);
        if (op is null) return NotFound();

        if (op.Status is not (OperationStatus.Failed or OperationStatus.TimedOut))
            return BadRequest(new ApiErrorResponse("OP_RETRY_INVALID_STATE", "Solo se pueden reintentar operaciones fallidas o con timeout."));

        op.Status = OperationStatus.Queued;
        op.RetryCount = 0;
        op.ResultMessage = "Reencolada manualmente.";
        op.CompletedAtUtc = null;
        await db.SaveChangesAsync(ct);

        await queuePublisher.PublishOperationAsync(op.Id, ct);
        return Ok(new { status = op.Status.ToString() });
    }

    [HttpPost("{id:guid}/cancel")]
    [HasPermission(PermissionCatalog.ServicesRestart)]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var op = await db.Operations.FirstOrDefaultAsync(o => o.Id == id && o.OrganizationId == orgId, ct);
        if (op is null) return NotFound();

        if (op.Status is not (OperationStatus.Queued or OperationStatus.PendingApproval))
            return BadRequest(new ApiErrorResponse("OP_CANCEL_INVALID_STATE", "No se puede cancelar una operación ya iniciada o finalizada."));

        op.Status = OperationStatus.Cancelled;
        op.ResultMessage = "Cancelada por el operador.";
        op.CompletedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return Ok(new { status = op.Status.ToString() });
    }

    [HttpDelete("{id:guid}")]
    [HasPermission(PermissionCatalog.InfrastructureDelete)]
    public async Task<IActionResult> DeleteOperation(Guid id, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var op = await db.Operations.FirstOrDefaultAsync(o => o.Id == id && o.OrganizationId == orgId, ct);
        if (op is null) return NotFound();

        if (op.Status is OperationStatus.Running)
            return BadRequest(new ApiErrorResponse("OP_DELETE_RUNNING", "No se puede eliminar una operación en ejecución."));

        db.Operations.Remove(op);
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "operations.deleted", nameof(Operation), id.ToString(), true,
            new { op.OperationType, op.Status }, ct: ct);

        return NoContent();
    }
}
