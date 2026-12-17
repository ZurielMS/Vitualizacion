using InfrastructureControlCenter.API.Extensions;
using InfrastructureControlCenter.Application.Common;
using InfrastructureControlCenter.Application.DTOs.Operations;
using InfrastructureControlCenter.Application.Interfaces;
using InfrastructureControlCenter.Domain.Security;
using InfrastructureControlCenter.Infrastructure.Persistence;
using InfrastructureControlCenter.Infrastructure.Reports;
using InfrastructureControlCenter.Security.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace InfrastructureControlCenter.API.Controllers;

[ApiController]
[Route("api/v1/reports")]
public sealed class ReportsController(AppDbContext db, IAuditService auditService) : ControllerBase
{
    [HttpGet("preview")]
    [HasPermission(PermissionCatalog.ReportsView)]
    public async Task<ActionResult<ReportPreviewResponse>> Preview(
        [FromQuery] string type = "inventory",
        [FromQuery] DateTime? dateFrom = null,
        [FromQuery] DateTime? dateTo = null,
        [FromQuery] Guid? projectId = null,
        CancellationToken ct = default)
    {
        var (title, columns, rows) = await BuildReportDataAsync(User.GetOrganizationId(), type, dateFrom, dateTo, projectId, ct);
        return Ok(new ReportPreviewResponse(title, DateTime.UtcNow, columns, rows));
    }

    [HttpGet("export")]
    [HasPermission(PermissionCatalog.ReportsExport)]
    public async Task<IActionResult> Export(
        [FromQuery] string type = "inventory",
        [FromQuery] string format = "csv",
        [FromQuery] DateTime? dateFrom = null,
        [FromQuery] DateTime? dateTo = null,
        [FromQuery] Guid? projectId = null,
        CancellationToken ct = default)
    {
        var orgId = User.GetOrganizationId();
        var (title, columns, rows) = await BuildReportDataAsync(orgId, type, dateFrom, dateTo, projectId, ct);
        var fmt = format.Trim().ToLowerInvariant();
        var stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmm");

        byte[] fileBytes;
        string contentType;
        string ext;

        switch (fmt)
        {
            case "csv":
                fileBytes = ReportFileExporter.ExportCsv(columns, rows);
                contentType = "text/csv; charset=utf-8";
                ext = "csv";
                break;
            case "xlsx" or "excel":
                fileBytes = ReportFileExporter.ExportExcel(type, columns, rows);
                contentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
                ext = "xlsx";
                break;
            case "pdf":
                fileBytes = ReportFileExporter.ExportPdf(title, columns, rows);
                contentType = "application/pdf";
                ext = "pdf";
                break;
            default:
                return BadRequest(new ApiErrorResponse("REPORT_FORMAT_INVALID", "Formato inválido (csv | xlsx | pdf)."));
        }

        await auditService.RecordAsync(orgId, User.GetUserId(), User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "reports.exported", "Report", type, true, new { format = ext, rowCount = rows.Count }, projectId, ct: ct);

        return File(fileBytes, contentType, $"icc-{type}-{stamp}.{ext}");
    }

    private async Task<(string Title, IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyDictionary<string, string>> Rows)>
        BuildReportDataAsync(Guid orgId, string type, DateTime? dateFrom, DateTime? dateTo, Guid? projectId, CancellationToken ct)
    {
        var key = type.Trim().ToLowerInvariant();
        switch (key)
        {
            case "inventory" or "availability":
            {
                var q = db.Hosts.AsNoTracking().Include(h => h.OperatingSystem).Where(h => h.OrganizationId == orgId);
                if (projectId.HasValue) q = q.Where(h => h.ProjectId == projectId.Value);
                var data = await q.OrderBy(h => h.Hostname).ToListAsync(ct);

                string[] cols = ["Hostname", "IP", "Estado", "SO", "CPU Cores", "RAM MB", "Ultima Comunicacion UTC"];
                var rows = data.Select(h => (IReadOnlyDictionary<string, string>)new Dictionary<string, string>
                {
                    ["Hostname"] = h.Hostname,
                    ["IP"] = h.IpAddress ?? "-",
                    ["Estado"] = h.Status.ToString(),
                    ["SO"] = h.OperatingSystem?.DistributionOrEdition ?? "-",
                    ["CPU Cores"] = h.CpuCores?.ToString() ?? "-",
                    ["RAM MB"] = h.TotalMemoryMb?.ToString() ?? "-",
                    ["Ultima Comunicacion UTC"] = h.LastCommunicationAtUtc?.ToString("yyyy-MM-dd HH:mm") ?? "-"
                }).ToList();

                return (key == "availability" ? "Disponibilidad de Servidores" : "Inventario de Servidores", cols, rows);
            }

            case "virtual-machines":
            {
                var data = await db.VirtualMachines.AsNoTracking().Include(v => v.Host)
                    .Where(v => v.Host.OrganizationId == orgId).OrderBy(v => v.Name).ToListAsync(ct);
                string[] cols = ["Nombre VM", "Proveedor", "Host", "Estado", "vCPU", "RAM MB"];
                var rows = data.Select(v => (IReadOnlyDictionary<string, string>)new Dictionary<string, string>
                {
                    ["Nombre VM"] = v.Name,
                    ["Proveedor"] = v.ProviderCode.ToUpperInvariant(),
                    ["Host"] = v.Host.Hostname,
                    ["Estado"] = v.PowerState.ToString(),
                    ["vCPU"] = v.CpuCores.ToString(),
                    ["RAM MB"] = v.MemoryMb.ToString()
                }).ToList();
                return ("Máquinas Virtuales", cols, rows);
            }

            case "alerts":
            {
                var q = db.Alerts.AsNoTracking().Where(a => a.OrganizationId == orgId);
                if (dateFrom.HasValue) q = q.Where(a => a.CreatedAtUtc >= dateFrom.Value);
                if (dateTo.HasValue) q = q.Where(a => a.CreatedAtUtc <= dateTo.Value);
                var data = await q.OrderByDescending(a => a.CreatedAtUtc).Take(500).ToListAsync(ct);

                string[] cols = ["Fecha UTC", "Severidad", "Estado", "Origen", "Regla", "Mensaje"];
                var rows = data.Select(a => (IReadOnlyDictionary<string, string>)new Dictionary<string, string>
                {
                    ["Fecha UTC"] = a.CreatedAtUtc.ToString("yyyy-MM-dd HH:mm"),
                    ["Severidad"] = a.Severity.ToString(),
                    ["Estado"] = a.Status.ToString(),
                    ["Origen"] = a.Source,
                    ["Regla"] = a.RuleName,
                    ["Mensaje"] = a.Message
                }).ToList();
                return ("Reporte de Alertas", cols, rows);
            }

            case "incidents":
            {
                var data = await db.Incidents.AsNoTracking().Where(i => i.OrganizationId == orgId)
                    .OrderByDescending(i => i.CreatedAtUtc).Take(500).ToListAsync(ct);
                string[] cols = ["Fecha UTC", "Severidad", "Estado", "Titulo", "Descripcion"];
                var rows = data.Select(i => (IReadOnlyDictionary<string, string>)new Dictionary<string, string>
                {
                    ["Fecha UTC"] = i.CreatedAtUtc.ToString("yyyy-MM-dd HH:mm"),
                    ["Severidad"] = i.Severity.ToString(),
                    ["Estado"] = i.Status,
                    ["Titulo"] = i.Title,
                    ["Descripcion"] = i.Description
                }).ToList();
                return ("Reporte de Incidentes", cols, rows);
            }

            case "agents":
            {
                var data = await db.AgentInstallations.AsNoTracking().Include(a => a.Host)
                    .Where(a => a.Host.OrganizationId == orgId).OrderBy(a => a.Host.Hostname).ToListAsync(ct);
                string[] cols = ["Hostname", "Plataforma", "Arch", "Version", "Estado", "Heartbeat UTC"];
                var rows = data.Select(a => (IReadOnlyDictionary<string, string>)new Dictionary<string, string>
                {
                    ["Hostname"] = a.Host.Hostname,
                    ["Plataforma"] = a.Platform,
                    ["Arch"] = a.Architecture,
                    ["Version"] = a.InstalledVersion,
                    ["Estado"] = a.Status.ToString(),
                    ["Heartbeat UTC"] = a.LastHeartbeatAtUtc?.ToString("yyyy-MM-dd HH:mm") ?? "-"
                }).ToList();
                return ("Reporte de Agentes", cols, rows);
            }

            case "operations":
            {
                var data = await db.Operations.AsNoTracking().Where(o => o.OrganizationId == orgId)
                    .OrderByDescending(o => o.CreatedAtUtc).Take(500).ToListAsync(ct);
                string[] cols = ["Fecha UTC", "Operacion", "Recurso", "Estado", "Reintentos", "Resultado"];
                var rows = data.Select(o => (IReadOnlyDictionary<string, string>)new Dictionary<string, string>
                {
                    ["Fecha UTC"] = o.CreatedAtUtc.ToString("yyyy-MM-dd HH:mm"),
                    ["Operacion"] = o.OperationType,
                    ["Recurso"] = o.TargetResourceType,
                    ["Estado"] = o.Status.ToString(),
                    ["Reintentos"] = o.RetryCount.ToString(),
                    ["Resultado"] = o.ResultMessage ?? "-"
                }).ToList();
                return ("Operaciones Remotas", cols, rows);
            }

            default:
            {
                var q = db.AuditLogs.AsNoTracking().Where(a => a.OrganizationId == null || a.OrganizationId == orgId);
                if (dateFrom.HasValue) q = q.Where(a => a.CreatedAtUtc >= dateFrom.Value);
                if (dateTo.HasValue) q = q.Where(a => a.CreatedAtUtc <= dateTo.Value);
                var data = await q.OrderByDescending(a => a.CreatedAtUtc).Take(500).ToListAsync(ct);

                string[] cols = ["Fecha UTC", "Usuario", "Accion", "Entidad", "IP", "Resultado"];
                var rows = data.Select(a => (IReadOnlyDictionary<string, string>)new Dictionary<string, string>
                {
                    ["Fecha UTC"] = a.CreatedAtUtc.ToString("yyyy-MM-dd HH:mm"),
                    ["Usuario"] = a.ActorUsername ?? "sistema",
                    ["Accion"] = a.Action,
                    ["Entidad"] = a.EntityType,
                    ["IP"] = a.SourceIpAddress ?? "-",
                    ["Resultado"] = a.Succeeded ? "Exitoso" : "Fallido"
                }).ToList();
                return ("Auditoría del Sistema", cols, rows);
            }
        }
    }
}
