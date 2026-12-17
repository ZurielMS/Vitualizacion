using System.Text.Json;
using InfrastructureControlCenter.API.Extensions;
using InfrastructureControlCenter.Application.Common;
using InfrastructureControlCenter.Application.DTOs.Monitoring;
using InfrastructureControlCenter.Application.Interfaces;
using InfrastructureControlCenter.Domain.Entities;
using InfrastructureControlCenter.Domain.Enums;
using InfrastructureControlCenter.Domain.Security;
using InfrastructureControlCenter.Infrastructure.Monitoring;
using InfrastructureControlCenter.Infrastructure.Persistence;
using InfrastructureControlCenter.Security.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace InfrastructureControlCenter.API.Controllers;

[ApiController]
[Route("api/v1")]
public sealed class AlertsController(
    AppDbContext db,
    ISecretProtector secretProtector,
    INotificationDispatcher notificationDispatcher,
    IRealtimeBroadcaster broadcaster,
    IAuditService auditService) : ControllerBase
{
    [HttpGet("alerts")]
    [HasPermission(PermissionCatalog.AlertsView)]
    public async Task<ActionResult<PagedResult<AlertDto>>> GetAlerts(
        [FromQuery] string? search,
        [FromQuery] AlertSeverity? severity,
        [FromQuery] AlertStatus? status,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var orgId = User.GetOrganizationId();

        var query = db.Alerts
            .AsNoTracking()
            .Include(a => a.Host)
            .Where(a => a.OrganizationId == orgId);

        if (severity.HasValue)
            query = query.Where(a => a.Severity == severity.Value);
        if (status.HasValue)
            query = query.Where(a => a.Status == status.Value);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(a =>
                a.RuleName.ToLower().Contains(term) ||
                a.Message.ToLower().Contains(term) ||
                a.Source.ToLower().Contains(term));
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(a => a.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new AlertDto(
                a.Id, a.HostId, a.Host != null ? a.Host.Hostname : null,
                a.Source, a.RuleName, a.Message, a.Severity, a.Status,
                a.CreatedAtUtc, a.AcknowledgedAtUtc, a.ResolvedAtUtc))
            .ToListAsync(ct);

        return Ok(new PagedResult<AlertDto>(items, total, page, pageSize));
    }

    [HttpPost("alerts/{id:guid}/acknowledge")]
    [HasPermission(PermissionCatalog.AlertsAcknowledge)]
    public async Task<ActionResult<AlertDto>> AcknowledgeAlert(Guid id, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var alert = await db.Alerts.Include(a => a.Host).FirstOrDefaultAsync(a => a.Id == id && a.OrganizationId == orgId, ct);
        if (alert is null) return NotFound();

        alert.Status = AlertStatus.Acknowledged;
        alert.AcknowledgedByUserId = User.GetUserId();
        alert.AcknowledgedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "alerts.acknowledged", nameof(Alert), alert.Id.ToString(), true, new { alert.RuleName }, ct: ct);

        return Ok(new AlertDto(alert.Id, alert.HostId, alert.Host?.Hostname, alert.Source, alert.RuleName,
            alert.Message, alert.Severity, alert.Status, alert.CreatedAtUtc, alert.AcknowledgedAtUtc, alert.ResolvedAtUtc));
    }

    [HttpPost("alerts/{id:guid}/resolve")]
    [HasPermission(PermissionCatalog.AlertsAcknowledge)]
    public async Task<ActionResult<AlertDto>> ResolveAlert(Guid id, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var alert = await db.Alerts.Include(a => a.Host).FirstOrDefaultAsync(a => a.Id == id && a.OrganizationId == orgId, ct);
        if (alert is null) return NotFound();

        alert.Status = AlertStatus.Resolved;
        alert.ResolvedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "alerts.resolved", nameof(Alert), alert.Id.ToString(), true, new { alert.RuleName }, ct: ct);

        return Ok(new AlertDto(alert.Id, alert.HostId, alert.Host?.Hostname, alert.Source, alert.RuleName,
            alert.Message, alert.Severity, alert.Status, alert.CreatedAtUtc, alert.AcknowledgedAtUtc, alert.ResolvedAtUtc));
    }

    [HttpDelete("alerts/{id:guid}")]
    [HasPermission(PermissionCatalog.AlertsAcknowledge)]
    public async Task<IActionResult> DeleteAlert(Guid id, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var alert = await db.Alerts.FirstOrDefaultAsync(a => a.Id == id && a.OrganizationId == orgId, ct);
        if (alert is null) return NotFound();

        db.Alerts.Remove(alert);
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "alerts.deleted", nameof(Alert), id.ToString(), true, new { alert.RuleName }, ct: ct);

        return NoContent();
    }

    [HttpDelete("alerts/resolved")]
    [HasPermission(PermissionCatalog.AlertsAcknowledge)]
    public async Task<IActionResult> ClearResolvedAlerts(CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var resolved = await db.Alerts
            .Where(a => a.OrganizationId == orgId && a.Status == AlertStatus.Resolved)
            .ToListAsync(ct);

        if (resolved.Count > 0)
        {
            db.Alerts.RemoveRange(resolved);
            await db.SaveChangesAsync(ct);
        }

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "alerts.resolved.cleared", nameof(Alert), null, true, new { count = resolved.Count }, ct: ct);

        return Ok(new { deletedCount = resolved.Count });
    }

    [HttpGet("incidents")]
    [HasPermission(PermissionCatalog.AlertsView)]
    public async Task<ActionResult<PagedResult<IncidentDto>>> GetIncidents(
        [FromQuery] string? status,
        [FromQuery] AlertSeverity? severity,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var orgId = User.GetOrganizationId();

        var query = db.Incidents.AsNoTracking().Where(i => i.OrganizationId == orgId);
        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(i => i.Status == status);
        if (severity.HasValue)
            query = query.Where(i => i.Severity == severity.Value);

        var total = await query.CountAsync(ct);
        var usersLookup = await db.Users.AsNoTracking().Where(u => u.OrganizationId == orgId)
            .ToDictionaryAsync(u => u.Id, u => u.Username, ct);

        var rawItems = await query
            .OrderByDescending(i => i.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var items = rawItems.Select(i => new IncidentDto(
            i.Id, i.AlertId, i.Title, i.Description, i.Severity, i.Status,
            i.AssignedToUserId,
            i.AssignedToUserId.HasValue && usersLookup.TryGetValue(i.AssignedToUserId.Value, out var uname) ? uname : null,
            i.ResolutionNotes, i.CreatedAtUtc, i.ResolvedAtUtc)).ToList();

        return Ok(new PagedResult<IncidentDto>(items, total, page, pageSize));
    }

    [HttpPut("incidents/{id:guid}")]
    [HasPermission(PermissionCatalog.AlertsAcknowledge)]
    public async Task<ActionResult<IncidentDto>> UpdateIncident(Guid id, [FromBody] UpdateIncidentRequest request, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var inc = await db.Incidents.FirstOrDefaultAsync(i => i.Id == id && i.OrganizationId == orgId, ct);
        if (inc is null) return NotFound();

        inc.Status = request.Status;
        inc.AssignedToUserId = request.AssignedToUserId;
        inc.ResolutionNotes = request.ResolutionNotes;
        if (string.Equals(request.Status, "Resolved", StringComparison.OrdinalIgnoreCase))
            inc.ResolvedAtUtc ??= DateTime.UtcNow;

        await db.SaveChangesAsync(ct);

        string? assignedName = null;
        if (inc.AssignedToUserId.HasValue)
            assignedName = await db.Users.Where(u => u.Id == inc.AssignedToUserId.Value).Select(u => u.Username).FirstOrDefaultAsync(ct);

        var dto = new IncidentDto(inc.Id, inc.AlertId, inc.Title, inc.Description, inc.Severity, inc.Status,
            inc.AssignedToUserId, assignedName, inc.ResolutionNotes, inc.CreatedAtUtc, inc.ResolvedAtUtc);

        await broadcaster.BroadcastIncidentUpdatedAsync(orgId, dto, ct);
        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "incidents.updated", nameof(Incident), inc.Id.ToString(), true,
            new { inc.Status, inc.AssignedToUserId }, ct: ct);

        return Ok(dto);
    }

    [HttpDelete("incidents/{id:guid}")]
    [HasPermission(PermissionCatalog.AlertsAcknowledge)]
    public async Task<IActionResult> DeleteIncident(Guid id, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var inc = await db.Incidents.FirstOrDefaultAsync(i => i.Id == id && i.OrganizationId == orgId, ct);
        if (inc is null) return NotFound();

        db.Incidents.Remove(inc);
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "incidents.deleted", nameof(Incident), id.ToString(), true, new { inc.Title }, ct: ct);

        return NoContent();
    }

    [HttpDelete("incidents/resolved")]
    [HasPermission(PermissionCatalog.AlertsAcknowledge)]
    public async Task<IActionResult> ClearResolvedIncidents(CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var resolved = await db.Incidents
            .Where(i => i.OrganizationId == orgId && i.Status == "Resolved")
            .ToListAsync(ct);

        if (resolved.Count > 0)
        {
            db.Incidents.RemoveRange(resolved);
            await db.SaveChangesAsync(ct);
        }

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "incidents.resolved.cleared", nameof(Incident), null, true, new { count = resolved.Count }, ct: ct);

        return Ok(new { deletedCount = resolved.Count });
    }

    [HttpGet("notifications/channels")]
    [HasPermission(PermissionCatalog.SettingsManage)]
    public async Task<ActionResult<IReadOnlyList<NotificationChannelDto>>> GetChannels(CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var channels = await db.NotificationChannels
            .AsNoTracking()
            .Where(c => c.OrganizationId == orgId)
            .OrderBy(c => c.Name)
            .ToListAsync(ct);

        var list = channels.Select(c => new NotificationChannelDto(
            c.Id, c.Name, c.ChannelType, c.IsEnabled,
            c.ChannelType.Equals("Email", StringComparison.OrdinalIgnoreCase) ? "SMTP cifrado (AES-256-GCM)" : "Bot Telegram cifrado (AES-256-GCM)",
            c.CreatedAtUtc)).ToList();

        return Ok(list);
    }

    [HttpPost("notifications/channels")]
    [HasPermission(PermissionCatalog.SettingsManage)]
    public async Task<ActionResult<NotificationChannelDto>> CreateChannel([FromBody] SaveNotificationChannelRequest request, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        string configJson;

        if (request.ChannelType.Equals("Email", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(request.SmtpHost) || string.IsNullOrWhiteSpace(request.FromEmail) || string.IsNullOrWhiteSpace(request.ToEmail))
                return BadRequest(new ApiErrorResponse("CHANNEL_INVALID_SMTP", "Host SMTP, correo remitente y destinatario son obligatorios."));

            configJson = JsonSerializer.Serialize(new SmtpChannelConfig(
                request.SmtpHost.Trim(),
                request.SmtpPort ?? 587,
                request.SmtpUseSsl ?? true,
                request.SmtpUsername?.Trim(),
                request.SmtpPassword,
                request.FromEmail.Trim(),
                request.ToEmail.Trim()));
        }
        else if (request.ChannelType.Equals("Telegram", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(request.TelegramBotToken) || string.IsNullOrWhiteSpace(request.TelegramChatId))
                return BadRequest(new ApiErrorResponse("CHANNEL_INVALID_TELEGRAM", "Bot Token y Chat ID de Telegram son obligatorios."));

            configJson = JsonSerializer.Serialize(new TelegramChannelConfig(
                request.TelegramBotToken.Trim(),
                request.TelegramChatId.Trim()));
        }
        else
        {
            return BadRequest(new ApiErrorResponse("CHANNEL_TYPE_UNSUPPORTED", "Tipo de canal no soportado (Email o Telegram)."));
        }

        var channel = new NotificationChannel
        {
            OrganizationId = orgId,
            Name = request.Name.Trim(),
            ChannelType = request.ChannelType.Equals("Email", StringComparison.OrdinalIgnoreCase) ? "Email" : "Telegram",
            EncryptedConfigurationJson = secretProtector.Protect(configJson),
            IsEnabled = request.IsEnabled
        };

        db.NotificationChannels.Add(channel);
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "notifications.channel.created", nameof(NotificationChannel), channel.Id.ToString(), true,
            new { channel.Name, channel.ChannelType }, ct: ct);

        return Ok(new NotificationChannelDto(channel.Id, channel.Name, channel.ChannelType, channel.IsEnabled, "Configuración cifrada", channel.CreatedAtUtc));
    }

    [HttpPost("notifications/channels/{id:guid}/test")]
    [HasPermission(PermissionCatalog.SettingsManage)]
    public async Task<IActionResult> TestChannel(Guid id, [FromBody] Dictionary<string, string>? body, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var channel = await db.NotificationChannels.FirstOrDefaultAsync(c => c.Id == id && c.OrganizationId == orgId, ct);
        if (channel is null) return NotFound();

        var recipient = body is not null && body.TryGetValue("recipient", out var r) ? r : "";
        var (ok, message) = await notificationDispatcher.SendTestAsync(channel, recipient, ct);
        return ok ? Ok(new { succeeded = true, message }) : BadRequest(new ApiErrorResponse("NOTIFICATION_TEST_FAILED", message));
    }

    [HttpDelete("notifications/channels/{id:guid}")]
    [HasPermission(PermissionCatalog.SettingsManage)]
    public async Task<IActionResult> DeleteChannel(Guid id, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var channel = await db.NotificationChannels.FirstOrDefaultAsync(c => c.Id == id && c.OrganizationId == orgId, ct);
        if (channel is null) return NotFound();

        channel.IsDeleted = true;
        channel.DeletedAtUtc = DateTime.UtcNow;
        channel.DeletedByUserId = User.GetUserId();
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("notifications/history")]
    [HasPermission(PermissionCatalog.AlertsView)]
    public async Task<ActionResult<IReadOnlyList<NotificationHistoryDto>>> GetNotificationHistory(CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var items = await db.NotificationHistory
            .AsNoTracking()
            .Include(h => h.NotificationChannel)
            .Where(h => h.NotificationChannel.OrganizationId == orgId)
            .OrderByDescending(h => h.SentAtUtc)
            .Take(50)
            .Select(h => new NotificationHistoryDto(
                h.Id, h.NotificationChannelId, h.NotificationChannel.Name, h.AlertId,
                h.Recipient, h.Subject, h.Succeeded, h.ErrorMessage, h.SentAtUtc))
            .ToListAsync(ct);

        return Ok(items);
    }
}
