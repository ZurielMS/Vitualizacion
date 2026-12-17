using InfrastructureControlCenter.Infrastructure.Persistence;
using InfrastructureControlCenter.Modules.SystemStatus;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace InfrastructureControlCenter.API.Controllers;

[ApiController]
public sealed class SystemController(AppDbContext db) : ControllerBase
{
    [HttpGet("/health")]
    [AllowAnonymous]
    public async Task<IActionResult> Health(CancellationToken ct)
    {
        var canConnect = await db.Database.CanConnectAsync(ct);
        var payload = new
        {
            status = canConnect ? "Healthy" : "Degraded",
            database = canConnect ? "Connected" : "Unreachable",
            utcTimestamp = DateTime.UtcNow,
            phase = 8
        };

        return canConnect ? Ok(payload) : StatusCode(StatusCodes.Status503ServiceUnavailable, payload);
    }

    [HttpGet("/api/v1/system/modules-status")]
    [Authorize]
    public async Task<ActionResult<object>> GetModulesStatus(CancellationToken ct)
    {
        var counts = new
        {
            organizations = await db.Organizations.CountAsync(ct),
            projects = await db.Projects.CountAsync(ct),
            environments = await db.Environments.CountAsync(ct),
            users = await db.Users.CountAsync(ct),
            roles = await db.Roles.CountAsync(ct),
            permissions = await db.Permissions.CountAsync(ct),
            auditLogs = await db.AuditLogs.CountAsync(ct),
            providers = await db.Providers.CountAsync(ct),
            hosts = await db.Hosts.CountAsync(ct),
            virtualMachines = await db.VirtualMachines.CountAsync(ct)
        };

        return Ok(new
        {
            currentPhase = 8,
            phaseName = "Fase 8 — Producción, Autovigilancia y Operación 24/7",
            summary = counts,
            modules = PlatformModuleCatalog.GetModulesStatus()
        });
    }
}
