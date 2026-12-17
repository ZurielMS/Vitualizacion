using System.Text.Json;
using InfrastructureControlCenter.Application.DTOs.Agents;
using InfrastructureControlCenter.Application.DTOs.Monitoring;
using InfrastructureControlCenter.Application.Interfaces;
using InfrastructureControlCenter.Domain.Entities;
using InfrastructureControlCenter.Domain.Enums;
using InfrastructureControlCenter.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;

namespace InfrastructureControlCenter.Modules.Monitoring;

public sealed record EngineCredentialsPayload(string? Username, string? SecretOrToken);

public sealed class MonitoringService(
    AppDbContext db,
    IPrometheusClient prometheus,
    IZabbixClient zabbix,
    ISecretProtector secretProtector,
    INotificationDispatcher notificationDispatcher,
    IRealtimeBroadcaster broadcaster,
    IConfiguration configuration,
    HttpClient httpClient,
    IMemoryCache cache) : IMonitoringService
{
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromMilliseconds(1500);
    private static readonly TimeSpan ConnectedCacheTtl = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan DisconnectedCacheTtl = TimeSpan.FromSeconds(30);
    public async Task<DashboardSummaryDto> GetDashboardSummaryAsync(
        Guid organizationId,
        Guid? projectId,
        Guid? environmentId,
        string? provider,
        string? group,
        CancellationToken ct = default)
    {
        var hostsQuery = db.Hosts
            .AsNoTracking()
            .Include(h => h.OperatingSystem)
            .Include(h => h.Connection)
                .ThenInclude(c => c!.Provider)
            .Where(h => h.OrganizationId == organizationId);

        if (projectId.HasValue)
            hostsQuery = hostsQuery.Where(h => h.ProjectId == projectId.Value);
        if (environmentId.HasValue)
            hostsQuery = hostsQuery.Where(h => h.EnvironmentId == environmentId.Value);
        if (!string.IsNullOrWhiteSpace(group))
            hostsQuery = hostsQuery.Where(h => h.GroupName != null && h.GroupName.ToLower() == group.Trim().ToLower());
        if (!string.IsNullOrWhiteSpace(provider))
            hostsQuery = hostsQuery.Where(h => h.Connection != null && h.Connection.Provider.Code == provider.Trim().ToLower());

        var hosts = await hostsQuery
            .Select(h => new
            {
                h.Id,
                h.HostType,
                h.Status,
                OsFamily = h.OperatingSystem != null ? h.OperatingSystem.Family : null
            })
            .ToListAsync(ct);

        var hostIds = hosts.Select(h => h.Id).ToList();

        var vmPowerStates = await db.VirtualMachines
            .AsNoTracking()
            .Where(v => hostIds.Contains(v.HostId))
            .Select(v => v.PowerState)
            .ToListAsync(ct);

        var diskStats = await db.Disks
            .AsNoTracking()
            .Where(d => d.HostId.HasValue && hostIds.Contains(d.HostId.Value))
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Sum(d => d.CapacityBytes),
                Used = g.Sum(d => d.UsedBytes)
            })
            .FirstOrDefaultAsync(ct);

        var dockerCount = await db.DockerContainers
            .AsNoTracking()
            .CountAsync(c => hostIds.Contains(c.HostId), ct);

        var iisCount = await db.IISSites
            .AsNoTracking()
            .CountAsync(s => hostIds.Contains(s.HostId), ct);

        var activeAlerts = await db.Alerts
            .AsNoTracking()
            .CountAsync(a => a.OrganizationId == organizationId && a.Status != AlertStatus.Resolved, ct);

        var criticalIncidents = await db.Incidents
            .AsNoTracking()
            .CountAsync(i => i.OrganizationId == organizationId && i.Status != "Resolved" && i.Severity == AlertSeverity.Critical, ct);

        var promCfg = await ResolveEngineConfigAsync(organizationId, "prometheus", ct);
        var zbxCfg = await ResolveEngineConfigAsync(organizationId, "zabbix", ct);

        var promTask = GetOrProbeEngineStatusAsync(organizationId, "prometheus", promCfg, false, ct);
        var zbxTask = GetOrProbeEngineStatusAsync(organizationId, "zabbix", zbxCfg, false, ct);
        await Task.WhenAll(promTask, zbxTask);

        var promStatus = await promTask;
        var zbxStatus = await zbxTask;

        double? cpuPercent = null;
        double? ramPercent = null;
        double? networkMbps = null;
        double availability = hosts.Count > 0
            ? Math.Round(hosts.Count(h => h.Status != HostStatus.Offline && h.Status != HostStatus.Critical) * 100.0 / hosts.Count, 2)
            : 100.0;

        if (promStatus.Connected)
        {
            using var queryCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            queryCts.CancelAfter(TimeSpan.FromSeconds(3));
            var qToken = queryCts.Token;

            var cpuTask = SafeScalarAsync(promCfg.Endpoint, "100 - (avg(rate(node_cpu_seconds_total{mode=\"idle\"}[5m])) * 100)", qToken);
            var ramTask = SafeScalarAsync(promCfg.Endpoint, "(1 - (sum(node_memory_MemAvailable_bytes) / sum(node_memory_MemTotal_bytes))) * 100", qToken);
            var netTask = SafeScalarAsync(promCfg.Endpoint, "sum(rate(node_network_receive_bytes_total[5m]) + rate(node_network_transmit_bytes_total[5m]))", qToken);
            var availTask = SafeScalarAsync(promCfg.Endpoint, "avg(up) * 100", qToken);

            await Task.WhenAll(cpuTask, ramTask, netTask, availTask);

            cpuPercent = await cpuTask;
            ramPercent = await ramTask;
            var netBytesPerSec = await netTask;
            if (netBytesPerSec.HasValue)
                networkMbps = Math.Round(netBytesPerSec.Value * 8 / 1_000_000.0, 2);

            var promAvail = await availTask;
            if (promAvail.HasValue && hosts.Count == 0)
                availability = promAvail.Value;
        }

        // Enrich with real live telemetry sent by native InfraControl agents when Prometheus is unavailable
        if (!cpuPercent.HasValue || !ramPercent.HasValue)
        {
            var cpuVals = new List<double>();
            var ramVals = new List<double>();
            foreach (var hid in hostIds)
            {
                if (cache.TryGetValue<HostLiveMetricsSnapshot>($"host_live_metrics:{hid}", out var snap) && snap is not null)
                {
                    if (snap.CpuPercent.HasValue) cpuVals.Add(snap.CpuPercent.Value);
                    if (snap.RamPercent.HasValue) ramVals.Add(snap.RamPercent.Value);
                }
            }
            if (!cpuPercent.HasValue && cpuVals.Count > 0)
                cpuPercent = Math.Round(cpuVals.Average(), 1);
            if (!ramPercent.HasValue && ramVals.Count > 0)
                ramPercent = Math.Round(ramVals.Average(), 1);
        }

        string? note = null;
        if (!promStatus.Connected && !zbxStatus.Connected)
        {
            note = cpuPercent.HasValue || ramPercent.HasValue
                ? "Mostrando telemetría en tiempo real recolectada directamente por los agentes InfraControl. Conecta Zabbix/Prometheus en Monitoreo 24/7 para retención histórica extendida."
                : "Zabbix y Prometheus aún no están conectados o accesibles. Configura los motores en Monitoreo 24/7 o levanta el perfil Docker '--profile monitoring'.";
        }
        else if (hosts.Count == 0)
        {
            note = "Motores de monitoreo conectados. Registra servidores o despliega agentes en la Fase 3 para poblar el inventario de hosts.";
        }

        var windowsCount = hosts.Count(h => h.OsFamily != null && h.OsFamily.Equals("Windows", StringComparison.OrdinalIgnoreCase));
        var linuxCount = hosts.Count(h => h.OsFamily != null && h.OsFamily.Equals("Linux", StringComparison.OrdinalIgnoreCase));

        return new DashboardSummaryDto(
            TotalServers: hosts.Count,
            TotalVirtualMachines: vmPowerStates.Count,
            VirtualizationHosts: hosts.Count(h => h.HostType.Equals("Hypervisor", StringComparison.OrdinalIgnoreCase)),
            RunningMachines: vmPowerStates.Count(ps => ps == VmPowerState.Running),
            StoppedMachines: vmPowerStates.Count(ps => ps is VmPowerState.Stopped or VmPowerState.Deallocated),
            DisconnectedServers: hosts.Count(h => h.Status == HostStatus.Offline),
            CriticalServers: hosts.Count(h => h.Status == HostStatus.Critical),
            WindowsServers: windowsCount,
            LinuxServers: linuxCount,
            DockerContainers: dockerCount,
            IisSites: iisCount,
            GlobalCpuPercent: cpuPercent,
            GlobalRamPercent: ramPercent,
            TotalStorageBytes: diskStats?.Total ?? 0,
            UsedStorageBytes: diskStats?.Used ?? 0,
            NetworkTrafficMbps: networkMbps,
            AvailabilityPercent: availability,
            ActiveAlerts: activeAlerts,
            CriticalIncidents: criticalIncidents,
            PrometheusConnected: promStatus.Connected,
            ZabbixConnected: zbxStatus.Connected,
            MonitoringNote: note,
            GeneratedAtUtc: DateTime.UtcNow);
    }

    public async Task<DashboardChartsDto> GetDashboardChartsAsync(
        Guid organizationId,
        int hours,
        CancellationToken ct = default)
    {
        hours = Math.Clamp(hours, 1, 168);
        var window = TimeSpan.FromHours(hours);
        var step = hours <= 6 ? "1m" : hours <= 24 ? "5m" : "30m";

        var promCfg = await ResolveEngineConfigAsync(organizationId, "prometheus", ct);
        var promStatus = await GetOrProbeEngineStatusAsync(organizationId, "prometheus", promCfg, false, ct);

        IReadOnlyList<TimeSeriesPointDto> cpuHistory = [];
        IReadOnlyList<TimeSeriesPointDto> ramHistory = [];
        IReadOnlyList<TimeSeriesPointDto> diskHistory = [];
        IReadOnlyList<TimeSeriesPointDto> netHistory = [];
        IReadOnlyList<TimeSeriesPointDto> availHistory = [];

        if (promStatus.Connected)
        {
            using var rangeCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            rangeCts.CancelAfter(TimeSpan.FromSeconds(4));
            var rToken = rangeCts.Token;

            var cpuTask = SafeRangeWithFallbackAsync(
                promCfg.Endpoint,
                "100 - (avg(rate(node_cpu_seconds_total{mode=\"idle\"}[5m])) * 100)",
                "rate(process_cpu_seconds_total{job=\"icc-backend\"}[2m]) * 100",
                window, step, rToken);

            var ramTask = SafeRangeWithFallbackAsync(
                promCfg.Endpoint,
                "(1 - (sum(node_memory_MemAvailable_bytes) / sum(node_memory_MemTotal_bytes))) * 100",
                "process_working_set_bytes{job=\"icc-backend\"} / 1048576",
                window, step, rToken);

            var diskTask = SafeRangeAsync(
                promCfg.Endpoint,
                "(1 - (sum(node_filesystem_avail_bytes{fstype!=\"tmpfs\"}) / sum(node_filesystem_size_bytes{fstype!=\"tmpfs\"}))) * 100",
                window, step, rToken);

            var netTask = SafeRangeAsync(
                promCfg.Endpoint,
                "sum(rate(node_network_receive_bytes_total[5m]) + rate(node_network_transmit_bytes_total[5m])) * 8 / 1000000",
                window, step, rToken);

            var availTask = SafeRangeAsync(promCfg.Endpoint, "avg(up) * 100", window, step, rToken);

            await Task.WhenAll(cpuTask, ramTask, diskTask, netTask, availTask);
            cpuHistory = await cpuTask;
            ramHistory = await ramTask;
            diskHistory = await diskTask;
            netHistory = await netTask;
            availHistory = await availTask;
        }

        var sourceLabel = promStatus.Connected ? "Prometheus" : "Sin conexión a Prometheus";
        if (cpuHistory.Count == 0 && ramHistory.Count == 0 &&
            cache.TryGetValue<List<(DateTime Ts, double? Cpu, double? Ram, double? Disk)>>($"org_agent_series:{organizationId}", out var agentPts) &&
            agentPts is not null)
        {
            List<(DateTime Ts, double? Cpu, double? Ram, double? Disk)> snapshot;
            lock (agentPts)
            {
                var cutoff = DateTime.UtcNow - window;
                snapshot = agentPts.Where(p => p.Ts >= cutoff).ToList();
            }
            if (snapshot.Count > 0)
            {
                sourceLabel = "Agentes InfraControl (en vivo)";
                cpuHistory = snapshot.Where(p => p.Cpu.HasValue).Select(p => new TimeSeriesPointDto(p.Ts.ToString("O"), p.Cpu!.Value)).ToList();
                ramHistory = snapshot.Where(p => p.Ram.HasValue).Select(p => new TimeSeriesPointDto(p.Ts.ToString("O"), p.Ram!.Value)).ToList();
                diskHistory = snapshot.Where(p => p.Disk.HasValue).Select(p => new TimeSeriesPointDto(p.Ts.ToString("O"), p.Disk!.Value)).ToList();
            }
        }

        var incidents = await db.Incidents
            .AsNoTracking()
            .Where(i => i.OrganizationId == organizationId)
            .GroupBy(i => i.Severity)
            .Select(g => new { Severity = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var severityList = Enum.GetValues<AlertSeverity>()
            .Select(sev => new SeverityCountDto(sev.ToString(), incidents.FirstOrDefault(x => x.Severity == sev)?.Count ?? 0))
            .ToList();

        var hasLive = cpuHistory.Count > 0 || ramHistory.Count > 0 || availHistory.Count > 0;
        return new DashboardChartsDto(
            hasLive,
            sourceLabel,
            cpuHistory,
            ramHistory,
            diskHistory,
            netHistory,
            availHistory,
            severityList);
    }

    public async Task<IReadOnlyList<MonitoringEngineStatusDto>> GetEnginesStatusAsync(Guid organizationId, CancellationToken ct = default)
    {
        var promCfg = await ResolveEngineConfigAsync(organizationId, "prometheus", ct);
        var zbxCfg = await ResolveEngineConfigAsync(organizationId, "zabbix", ct);
        var grafCfg = await ResolveEngineConfigAsync(organizationId, "grafana", ct);

        var promTask = GetOrProbeEngineStatusAsync(organizationId, "prometheus", promCfg, false, ct);
        var zbxTask = GetOrProbeEngineStatusAsync(organizationId, "zabbix", zbxCfg, false, ct);
        var grafTask = GetOrProbeEngineStatusAsync(organizationId, "grafana", grafCfg, false, ct);

        await Task.WhenAll(promTask, zbxTask, grafTask);

        return [await zbxTask, await promTask, await grafTask];
    }

    public async Task<MonitoringEngineStatusDto> SaveEngineConnectionAsync(
        Guid organizationId,
        SaveMonitoringConfigRequest request,
        CancellationToken ct = default)
    {
        var engineCode = request.Engine.Trim().ToLowerInvariant();
        if (engineCode is not ("zabbix" or "prometheus" or "grafana"))
            throw new ArgumentException("Motor inválido. Valores permitidos: zabbix, prometheus, grafana.");

        var provider = await db.Providers.FirstOrDefaultAsync(p => p.Code == engineCode, ct);
        if (provider is null)
        {
            provider = new Provider
            {
                Code = engineCode,
                Name = engineCode switch
                {
                    "zabbix" => "Zabbix Server",
                    "prometheus" => "Prometheus",
                    _ => "Grafana OSS"
                },
                Category = "Monitoring",
                IsSupported = true
            };
            db.Providers.Add(provider);
            await db.SaveChangesAsync(ct);
        }

        var conn = await db.Connections
            .FirstOrDefaultAsync(c => c.OrganizationId == organizationId && c.ProviderId == provider.Id, ct);

        var payloadJson = JsonSerializer.Serialize(new EngineCredentialsPayload(request.Username, request.SecretOrToken));
        var encrypted = secretProtector.Protect(payloadJson);

        if (conn is null)
        {
            conn = new Connection
            {
                OrganizationId = organizationId,
                ProviderId = provider.Id,
                Name = $"Motor {provider.Name}",
                Endpoint = request.Endpoint.Trim(),
                EncryptedCredentialsJson = encrypted,
                IsEnabled = true
            };
            db.Connections.Add(conn);
        }
        else
        {
            conn.Endpoint = request.Endpoint.Trim();
            if (!string.IsNullOrWhiteSpace(request.SecretOrToken) || !string.IsNullOrWhiteSpace(request.Username))
                conn.EncryptedCredentialsJson = encrypted;
            conn.IsEnabled = true;
        }

        await db.SaveChangesAsync(ct);

        cache.Remove($"icc:engine_health:{organizationId}:{engineCode}:{conn.Endpoint}");
        return await GetOrProbeEngineStatusAsync(
            organizationId,
            engineCode,
            (conn.Endpoint, request.Username, request.SecretOrToken),
            forceRefresh: true,
            ct);
    }

    public async Task<IReadOnlyList<PrometheusTargetDto>> GetPrometheusTargetsAsync(Guid organizationId, CancellationToken ct = default)
    {
        var cfg = await ResolveEngineConfigAsync(organizationId, "prometheus", ct);
        if (string.IsNullOrWhiteSpace(cfg.Endpoint)) return [];
        var status = await GetOrProbeEngineStatusAsync(organizationId, "prometheus", cfg, false, ct);
        if (!status.Connected) return [];
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(ProbeTimeout);
            return await prometheus.GetTargetsAsync(cfg.Endpoint, cts.Token);
        }
        catch
        {
            return [];
        }
    }

    public async Task<IReadOnlyList<ZabbixHostSummaryDto>> GetZabbixHostsAsync(Guid organizationId, CancellationToken ct = default)
    {
        var cfg = await ResolveEngineConfigAsync(organizationId, "zabbix", ct);
        if (string.IsNullOrWhiteSpace(cfg.Endpoint)) return [];
        var status = await GetOrProbeEngineStatusAsync(organizationId, "zabbix", cfg, false, ct);
        if (!status.Connected) return [];
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(ProbeTimeout);
            return await zabbix.GetHostsAsync(cfg.Endpoint, cfg.Username, cfg.Secret, cts.Token);
        }
        catch
        {
            return [];
        }
    }

    public async Task EvaluateCycleAsync(CancellationToken ct = default)
    {
        var orgs = await db.Organizations.AsNoTracking().Where(o => o.IsActive).ToListAsync(ct);
        foreach (var org in orgs)
        {
            await EvaluateOfflineHostsAsync(org.Id, ct);
            await SyncZabbixAlertsAsync(org.Id, ct);

            var summary = await GetDashboardSummaryAsync(org.Id, null, null, null, null, ct);
            await broadcaster.BroadcastDashboardUpdatedAsync(org.Id, summary, ct);
        }
    }

    private async Task EvaluateOfflineHostsAsync(Guid orgId, CancellationToken ct)
    {
        var offlineRule = await db.MonitoringRules
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.OrganizationId == orgId && r.MetricKey == "heartbeat_offline_minutes" && r.IsEnabled, ct);

        var thresholdMinutes = offlineRule?.ThresholdValue ?? 3;
        var cutoff = DateTime.UtcNow.AddMinutes(-thresholdMinutes);

        var staleHosts = await db.Hosts
            .Where(h => h.OrganizationId == orgId &&
                        h.LastCommunicationAtUtc.HasValue &&
                        h.LastCommunicationAtUtc < cutoff &&
                        h.Status != HostStatus.Maintenance)
            .ToListAsync(ct);

        foreach (var host in staleHosts)
        {
            host.Status = HostStatus.Offline;
            var existingAlert = await db.Alerts.FirstOrDefaultAsync(a =>
                a.OrganizationId == orgId &&
                a.HostId == host.Id &&
                a.RuleName == "Servidor desconectado" &&
                a.Status != AlertStatus.Resolved, ct);

            if (existingAlert is null)
            {
                var alert = new Alert
                {
                    OrganizationId = orgId,
                    HostId = host.Id,
                    Source = "Watchdog",
                    RuleName = "Servidor desconectado",
                    Message = $"El servidor {host.Hostname} lleva más de {thresholdMinutes} minutos sin comunicación.",
                    Severity = offlineRule?.Severity ?? AlertSeverity.Critical,
                    Status = AlertStatus.Active
                };
                db.Alerts.Add(alert);
                await db.SaveChangesAsync(ct);

                await EscalateCriticalAlertAsync(orgId, alert, ct);
                await notificationDispatcher.DispatchAlertAsync(orgId, alert, ct);
                await broadcaster.BroadcastAlertTriggeredAsync(orgId, new AlertDto(
                    alert.Id, alert.HostId, host.Hostname, alert.Source, alert.RuleName,
                    alert.Message, alert.Severity, alert.Status, alert.CreatedAtUtc, null, null), ct);
            }
        }

        if (staleHosts.Count > 0)
            await db.SaveChangesAsync(ct);
    }

    private async Task SyncZabbixAlertsAsync(Guid orgId, CancellationToken ct)
    {
        var zbxCfg = await ResolveEngineConfigAsync(orgId, "zabbix", ct);
        if (string.IsNullOrWhiteSpace(zbxCfg.Endpoint) || string.IsNullOrWhiteSpace(zbxCfg.Secret))
            return;

        IReadOnlyList<AlertDto> triggers;
        try
        {
            triggers = await zabbix.GetActiveTriggersAsync(zbxCfg.Endpoint, zbxCfg.Username, zbxCfg.Secret, ct);
        }
        catch
        {
            return;
        }

        foreach (var tr in triggers)
        {
            var exists = await db.Alerts.AnyAsync(a =>
                a.OrganizationId == orgId &&
                a.Source == "Zabbix" &&
                a.ExternalEventId == tr.RuleName &&
                a.Status != AlertStatus.Resolved, ct);

            if (!exists)
            {
                var alert = new Alert
                {
                    OrganizationId = orgId,
                    Source = "Zabbix",
                    ExternalEventId = tr.RuleName,
                    RuleName = tr.RuleName,
                    Message = string.IsNullOrEmpty(tr.Hostname) ? tr.Message : $"[{tr.Hostname}] {tr.Message}",
                    Severity = tr.Severity,
                    Status = AlertStatus.Active
                };
                db.Alerts.Add(alert);
                await db.SaveChangesAsync(ct);

                if (alert.Severity >= AlertSeverity.High)
                    await EscalateCriticalAlertAsync(orgId, alert, ct);

                await notificationDispatcher.DispatchAlertAsync(orgId, alert, ct);
                await broadcaster.BroadcastAlertTriggeredAsync(orgId, new AlertDto(
                    alert.Id, null, tr.Hostname, alert.Source, alert.RuleName,
                    alert.Message, alert.Severity, alert.Status, alert.CreatedAtUtc, null, null), ct);
            }
        }
    }

    private async Task EscalateCriticalAlertAsync(Guid orgId, Alert alert, CancellationToken ct)
    {
        if (alert.Severity < AlertSeverity.Critical) return;

        var incident = new Incident
        {
            OrganizationId = orgId,
            AlertId = alert.Id,
            Title = alert.RuleName,
            Description = alert.Message,
            Severity = alert.Severity,
            Status = "Open"
        };
        db.Incidents.Add(incident);
        await db.SaveChangesAsync(ct);

        await broadcaster.BroadcastIncidentUpdatedAsync(orgId, new IncidentDto(
            incident.Id, incident.AlertId, incident.Title, incident.Description,
            incident.Severity, incident.Status, null, null, null, incident.CreatedAtUtc, null), ct);
    }

    private async Task<MonitoringEngineStatusDto> GetOrProbeEngineStatusAsync(
        Guid orgId,
        string engineCode,
        (string Endpoint, string? Username, string? Secret) cfg,
        bool forceRefresh,
        CancellationToken ct)
    {
        var cacheKey = $"icc:engine_health:{orgId}:{engineCode}:{cfg.Endpoint}";
        if (!forceRefresh && cache.TryGetValue<MonitoringEngineStatusDto>(cacheKey, out var cached) && cached is not null)
            return cached;

        MonitoringEngineStatusDto status;
        using var probeCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        probeCts.CancelAfter(ProbeTimeout);
        var probeToken = probeCts.Token;

        try
        {
            status = engineCode switch
            {
                "prometheus" => await prometheus.CheckHealthAsync(cfg.Endpoint, probeToken),
                "zabbix" => await zabbix.CheckConnectionAsync(cfg.Endpoint, cfg.Username, cfg.Secret, probeToken),
                _ => await CheckGrafanaHealthAsync(cfg.Endpoint, probeToken)
            };
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            var title = engineCode switch { "prometheus" => "Prometheus", "zabbix" => "Zabbix", _ => "Grafana" };
            status = new MonitoringEngineStatusDto(title, !string.IsNullOrWhiteSpace(cfg.Endpoint), false, cfg.Endpoint, "Tiempo de espera agotado (sin respuesta)", 0, DateTime.UtcNow);
        }

        cache.Set(cacheKey, status, status.Connected ? ConnectedCacheTtl : DisconnectedCacheTtl);
        return status;
    }

    private async Task<double?> SafeScalarAsync(string endpoint, string promQl, CancellationToken ct)
    {
        try { return await prometheus.QueryScalarAsync(endpoint, promQl, ct); }
        catch { return null; }
    }

    private async Task<IReadOnlyList<TimeSeriesPointDto>> SafeRangeAsync(string endpoint, string promQl, TimeSpan window, string step, CancellationToken ct)
    {
        try { return await prometheus.QueryRangeAsync(endpoint, promQl, window, step, ct); }
        catch { return []; }
    }

    private async Task<IReadOnlyList<TimeSeriesPointDto>> SafeRangeWithFallbackAsync(
        string endpoint, string primaryPromQl, string fallbackPromQl, TimeSpan window, string step, CancellationToken ct)
    {
        var primary = await SafeRangeAsync(endpoint, primaryPromQl, window, step, ct);
        return primary.Count > 0 ? primary : await SafeRangeAsync(endpoint, fallbackPromQl, window, step, ct);
    }

    private async Task<MonitoringEngineStatusDto> CheckGrafanaHealthAsync(string endpoint, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(endpoint))
            return new MonitoringEngineStatusDto("Grafana", false, false, "", "Endpoint no configurado", 0, DateTime.UtcNow);

        var url = $"{endpoint.TrimEnd('/')}/api/health";
        try
        {
            using var res = await httpClient.GetAsync(url, ct);
            return res.IsSuccessStatusCode
                ? new MonitoringEngineStatusDto("Grafana", true, true, endpoint.TrimEnd('/'), "Grafana OSS operativo", 1, DateTime.UtcNow)
                : new MonitoringEngineStatusDto("Grafana", true, false, endpoint.TrimEnd('/'), $"HTTP {(int)res.StatusCode}", 0, DateTime.UtcNow);
        }
        catch (Exception ex)
        {
            return new MonitoringEngineStatusDto("Grafana", true, false, endpoint.TrimEnd('/'), $"Error: {ex.Message}", 0, DateTime.UtcNow);
        }
    }

    private async Task<(string Endpoint, string? Username, string? Secret)> ResolveEngineConfigAsync(
        Guid orgId,
        string engineCode,
        CancellationToken ct)
    {
        var conn = await db.Connections
            .AsNoTracking()
            .Include(c => c.Provider)
            .FirstOrDefaultAsync(c => c.OrganizationId == orgId && c.Provider.Code == engineCode && c.IsEnabled, ct);

        if (conn is not null && !string.IsNullOrWhiteSpace(conn.Endpoint))
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(conn.EncryptedCredentialsJson))
                {
                    var json = secretProtector.Unprotect(conn.EncryptedCredentialsJson);
                    var creds = JsonSerializer.Deserialize<EngineCredentialsPayload>(json);
                    return (conn.Endpoint, creds?.Username, creds?.SecretOrToken);
                }
            }
            catch
            {
                // Fall back to endpoint without decrypted credentials
            }
            return (conn.Endpoint, null, null);
        }

        return engineCode switch
        {
            "prometheus" => (configuration["Monitoring:PrometheusUrl"] ?? "", null, null),
            "zabbix" => (
                configuration["Monitoring:ZabbixUrl"] ?? "",
                configuration["Monitoring:ZabbixUsername"],
                configuration["Monitoring:ZabbixSecret"]),
            "grafana" => (configuration["Monitoring:GrafanaUrl"] ?? "", null, null),
            _ => ("", null, null)
        };
    }
}
