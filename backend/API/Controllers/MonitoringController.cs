using System.Diagnostics;
using System.Globalization;
using System.Text;
using InfrastructureControlCenter.API.Extensions;
using InfrastructureControlCenter.Application.Common;
using InfrastructureControlCenter.Application.DTOs.Monitoring;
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
[Route("api/v1/monitoring")]
public sealed class MonitoringController(
    AppDbContext db,
    IMonitoringService monitoringService,
    IAuditService auditService) : ControllerBase
{
    [HttpGet("dashboard/summary")]
    [HasPermission(PermissionCatalog.InfrastructureView)]
    public async Task<ActionResult<DashboardSummaryDto>> GetDashboardSummary(
        [FromQuery] Guid? projectId,
        [FromQuery] Guid? environmentId,
        [FromQuery] string? provider,
        [FromQuery] string? group,
        CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var summary = await monitoringService.GetDashboardSummaryAsync(orgId, projectId, environmentId, provider, group, ct);
        return Ok(summary);
    }

    [HttpGet("dashboard/charts")]
    [HasPermission(PermissionCatalog.InfrastructureView)]
    public async Task<ActionResult<DashboardChartsDto>> GetDashboardCharts([FromQuery] int hours = 24, CancellationToken ct = default)
    {
        var orgId = User.GetOrganizationId();
        return Ok(await monitoringService.GetDashboardChartsAsync(orgId, hours, ct));
    }

    [HttpGet("engines")]
    [HasPermission(PermissionCatalog.InfrastructureView)]
    public async Task<ActionResult<IReadOnlyList<MonitoringEngineStatusDto>>> GetEngines(CancellationToken ct)
    {
        return Ok(await monitoringService.GetEnginesStatusAsync(User.GetOrganizationId(), ct));
    }

    [HttpPost("engines")]
    [HasPermission(PermissionCatalog.SettingsManage)]
    public async Task<ActionResult<MonitoringEngineStatusDto>> SaveEngine(
        [FromBody] SaveMonitoringConfigRequest request,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Endpoint))
            return BadRequest(new ApiErrorResponse("MONITORING_INVALID_ENDPOINT", "El endpoint del motor es obligatorio."));

        var orgId = User.GetOrganizationId();
        var status = await monitoringService.SaveEngineConnectionAsync(orgId, request, ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "monitoring.engine.configured", nameof(Connection), request.Engine, true,
            new { request.Engine, request.Endpoint, status.Connected }, ct: ct);

        return Ok(status);
    }

    [HttpGet("prometheus/targets")]
    [HasPermission(PermissionCatalog.InfrastructureView)]
    public async Task<ActionResult<IReadOnlyList<PrometheusTargetDto>>> GetPrometheusTargets(CancellationToken ct)
        => Ok(await monitoringService.GetPrometheusTargetsAsync(User.GetOrganizationId(), ct));

    [HttpGet("zabbix/hosts")]
    [HasPermission(PermissionCatalog.InfrastructureView)]
    public async Task<ActionResult<IReadOnlyList<ZabbixHostSummaryDto>>> GetZabbixHosts(CancellationToken ct)
        => Ok(await monitoringService.GetZabbixHostsAsync(User.GetOrganizationId(), ct));

    [HttpPost("evaluate-now")]
    [HasPermission(PermissionCatalog.SettingsManage)]
    public async Task<IActionResult> EvaluateNow(CancellationToken ct)
    {
        await monitoringService.EvaluateCycleAsync(ct);
        return Ok(new { evaluatedAtUtc = DateTime.UtcNow });
    }

    [HttpGet("rules")]
    [HasPermission(PermissionCatalog.AlertsView)]
    public async Task<ActionResult<IReadOnlyList<MonitoringRuleDto>>> GetRules(CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var rules = await db.MonitoringRules
            .AsNoTracking()
            .Where(r => r.OrganizationId == orgId)
            .OrderBy(r => r.Name)
            .Select(r => new MonitoringRuleDto(
                r.Id, r.ProjectId, r.EnvironmentId, r.HostId, r.GroupName,
                r.Name, r.MetricKey, r.Operator, r.ThresholdValue, r.Severity, r.IsEnabled))
            .ToListAsync(ct);

        return Ok(rules);
    }

    [HttpPost("rules")]
    [HasPermission(PermissionCatalog.SettingsManage)]
    public async Task<ActionResult<MonitoringRuleDto>> CreateRule([FromBody] SaveMonitoringRuleRequest request, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var rule = new MonitoringRule
        {
            OrganizationId = orgId,
            ProjectId = request.ProjectId,
            EnvironmentId = request.EnvironmentId,
            HostId = request.HostId,
            GroupName = request.GroupName?.Trim(),
            Name = request.Name.Trim(),
            MetricKey = request.MetricKey.Trim(),
            Operator = request.Operator,
            ThresholdValue = request.ThresholdValue,
            Severity = request.Severity,
            IsEnabled = request.IsEnabled
        };

        db.MonitoringRules.Add(rule);
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "monitoring.rule.created", nameof(MonitoringRule), rule.Id.ToString(), true,
            new { rule.Name, rule.MetricKey, rule.ThresholdValue }, ct: ct);

        return Ok(new MonitoringRuleDto(
            rule.Id, rule.ProjectId, rule.EnvironmentId, rule.HostId, rule.GroupName,
            rule.Name, rule.MetricKey, rule.Operator, rule.ThresholdValue, rule.Severity, rule.IsEnabled));
    }

    [HttpPut("rules/{id:guid}")]
    [HasPermission(PermissionCatalog.SettingsManage)]
    public async Task<ActionResult<MonitoringRuleDto>> UpdateRule(Guid id, [FromBody] SaveMonitoringRuleRequest request, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var rule = await db.MonitoringRules.FirstOrDefaultAsync(r => r.Id == id && r.OrganizationId == orgId, ct);
        if (rule is null) return NotFound();

        rule.ProjectId = request.ProjectId;
        rule.EnvironmentId = request.EnvironmentId;
        rule.HostId = request.HostId;
        rule.GroupName = request.GroupName?.Trim();
        rule.Name = request.Name.Trim();
        rule.MetricKey = request.MetricKey.Trim();
        rule.Operator = request.Operator;
        rule.ThresholdValue = request.ThresholdValue;
        rule.Severity = request.Severity;
        rule.IsEnabled = request.IsEnabled;

        await db.SaveChangesAsync(ct);
        return Ok(new MonitoringRuleDto(
            rule.Id, rule.ProjectId, rule.EnvironmentId, rule.HostId, rule.GroupName,
            rule.Name, rule.MetricKey, rule.Operator, rule.ThresholdValue, rule.Severity, rule.IsEnabled));
    }

    [HttpDelete("rules/{id:guid}")]
    [HasPermission(PermissionCatalog.SettingsManage)]
    public async Task<IActionResult> DeleteRule(Guid id, CancellationToken ct)
    {
        var orgId = User.GetOrganizationId();
        var rule = await db.MonitoringRules.FirstOrDefaultAsync(r => r.Id == id && r.OrganizationId == orgId, ct);
        if (rule is null) return NotFound();

        rule.IsDeleted = true;
        rule.DeletedAtUtc = DateTime.UtcNow;
        rule.DeletedByUserId = User.GetUserId();
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("/metrics")]
    [AllowAnonymous]
    public async Task<IActionResult> PrometheusMetrics(CancellationToken ct)
    {
        var proc = Process.GetCurrentProcess();
        var users = await db.Users.CountAsync(ct);
        var hosts = await db.Hosts.CountAsync(ct);
        var activeAlerts = await db.Alerts.CountAsync(a => a.Status != AlertStatus.Resolved, ct);
        var openIncidents = await db.Incidents.CountAsync(i => i.Status != "Resolved", ct);

        var sb = new StringBuilder();
        sb.AppendLine("# HELP icc_users_total Total usuarios registrados en Infrastructure Control Center");
        sb.AppendLine("# TYPE icc_users_total gauge");
        sb.AppendLine($"icc_users_total {users}");

        sb.AppendLine("# HELP icc_hosts_total Total hosts registrados");
        sb.AppendLine("# TYPE icc_hosts_total gauge");
        sb.AppendLine($"icc_hosts_total {hosts}");

        sb.AppendLine("# HELP icc_alerts_active Alertas activas o reconocidas");
        sb.AppendLine("# TYPE icc_alerts_active gauge");
        sb.AppendLine($"icc_alerts_active {activeAlerts}");

        sb.AppendLine("# HELP icc_incidents_open Incidentes abiertos");
        sb.AppendLine("# TYPE icc_incidents_open gauge");
        sb.AppendLine($"icc_incidents_open {openIncidents}");

        sb.AppendLine("# HELP process_working_set_bytes Memoria working set del proceso backend");
        sb.AppendLine("# TYPE process_working_set_bytes gauge");
        sb.AppendLine($"process_working_set_bytes {proc.WorkingSet64}");

        sb.AppendLine("# HELP process_cpu_seconds_total Tiempo total de CPU del proceso backend");
        sb.AppendLine("# TYPE process_cpu_seconds_total counter");
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "process_cpu_seconds_total {0:F4}", proc.TotalProcessorTime.TotalSeconds));

        return Content(sb.ToString(), "text/plain; version=0.0.4; charset=utf-8");
    }
}
