using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using InfrastructureControlCenter.Application.DTOs.Agents;
using InfrastructureControlCenter.Application.DTOs.Monitoring;
using InfrastructureControlCenter.Application.Interfaces;
using InfrastructureControlCenter.Domain.Entities;
using InfrastructureControlCenter.Domain.Enums;
using InfrastructureControlCenter.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace InfrastructureControlCenter.Modules.Agents;

public sealed class AgentManagementService(
    AppDbContext db,
    IJwtTokenService tokenService,
    INotificationDispatcher notificationDispatcher,
    IRealtimeBroadcaster broadcaster,
    IMemoryCache? cache = null)
{
    public async Task<AgentTokenCreatedDto> CreateEnrollmentTokenAsync(
        Guid organizationId,
        Guid userId,
        string serverBaseUrl,
        CreateAgentTokenRequest request,
        CancellationToken ct = default)
    {
        var platform = request.TargetPlatform.Trim().ToLowerInvariant();
        if (platform is not ("linux" or "windows"))
            throw new ArgumentException("TargetPlatform debe ser 'linux' o 'windows'.");

        var rawToken = $"icc_{tokenService.GenerateOpaqueToken(24)}";
        var tokenHash = tokenService.HashToken(rawToken);
        var expiresAt = DateTime.UtcNow.AddMinutes(Math.Clamp(request.ExpiresInMinutes, 5, 10080));

        var entity = new AgentToken
        {
            OrganizationId = organizationId,
            ProjectId = request.ProjectId,
            EnvironmentId = request.EnvironmentId,
            GroupName = request.GroupName?.Trim(),
            TargetPlatform = platform,
            TokenHash = tokenHash,
            CreatedByUserId = userId,
            ExpiresAtUtc = expiresAt,
            IsSingleUse = true,
            IsRevoked = false
        };

        db.AgentTokens.Add(entity);
        await db.SaveChangesAsync(ct);

        var baseUrl = serverBaseUrl.TrimEnd('/');
        var groupArg = string.IsNullOrWhiteSpace(entity.GroupName) ? "DEFAULT" : entity.GroupName;

        var linuxCmd =
            $"wget -qO linux.sh {baseUrl}/install/linux.sh && sudo bash linux.sh --server {baseUrl} --token {rawToken} --name $(hostname) --group {groupArg} --interval 60";

        var winPsCmd =
            $"Invoke-WebRequest -Uri \"{baseUrl}/install/windows.ps1\" -OutFile \"windows.ps1\"; powershell.exe -ExecutionPolicy Bypass -File .\\windows.ps1 -Server \"{baseUrl}\" -Token \"{rawToken}\" -Name $env:COMPUTERNAME";

        var winMsiCmd =
            $"msiexec.exe /i InfrastructureControlAgent.msi SERVER=\"{baseUrl}\" TOKEN=\"{rawToken}\" /qn /norestart";

        return new AgentTokenCreatedDto(
            entity.Id,
            rawToken,
            platform,
            entity.GroupName,
            expiresAt,
            linuxCmd,
            winPsCmd,
            winMsiCmd);
    }

    public async Task<AgentEnrollResponse> EnrollAsync(AgentEnrollRequest request, CancellationToken ct = default)
    {
        var hash = tokenService.HashToken(request.Token.Trim());
        var token = await db.AgentTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct)
            ?? throw new UnauthorizedAccessException("Token de registro inválido.");

        if (token.IsRevoked)
            throw new UnauthorizedAccessException("El token de registro fue revocado.");
        if (token.ExpiresAtUtc <= DateTime.UtcNow)
            throw new UnauthorizedAccessException("El token de registro expiró.");
        if (token.IsSingleUse && token.UsedAtUtc.HasValue)
            throw new UnauthorizedAccessException("El token de un solo uso ya fue utilizado.");

        var platform = request.Platform.Trim().ToLowerInvariant();
        var arch = request.Architecture.Trim().ToLowerInvariant();
        var hostname = request.Hostname.Trim();

        // Mark single-use token consumed
        token.UsedAtUtc = DateTime.UtcNow;

        var host = await db.Hosts
            .Include(h => h.AgentInstallation)
            .FirstOrDefaultAsync(h => h.OrganizationId == token.OrganizationId && h.Hostname.ToLower() == hostname.ToLower(), ct);

        if (host is null)
        {
            host = new Host
            {
                OrganizationId = token.OrganizationId,
                ProjectId = token.ProjectId,
                EnvironmentId = token.EnvironmentId,
                Hostname = hostname,
                DisplayName = hostname,
                HostType = "Server",
                IpAddress = request.IpAddress?.Trim(),
                GroupName = string.IsNullOrWhiteSpace(request.GroupName) ? token.GroupName : request.GroupName.Trim(),
                Status = HostStatus.Online,
                LastCommunicationAtUtc = DateTime.UtcNow
            };
            db.Hosts.Add(host);
        }
        else
        {
            host.IpAddress = request.IpAddress?.Trim() ?? host.IpAddress;
            host.GroupName ??= string.IsNullOrWhiteSpace(request.GroupName) ? token.GroupName : request.GroupName.Trim();
            host.Status = HostStatus.Online;
            host.LastCommunicationAtUtc = DateTime.UtcNow;
        }

        var agentIdentifier = $"agt_{Guid.NewGuid():N}";
        var rawSecret = tokenService.GenerateOpaqueToken(40);
        var secretHash = tokenService.HashToken(rawSecret);

        var metricsInterval = Math.Clamp(request.IntervalSeconds ?? 60, 15, 3600);
        var heartbeatInterval = Math.Min(30, metricsInterval);

        AgentInstallation installation;
        if (host.AgentInstallation is null)
        {
            installation = new AgentInstallation
            {
                Host = host,
                AgentTokenId = token.Id,
                AgentIdentifier = agentIdentifier,
                CredentialHash = secretHash,
                Platform = platform,
                Architecture = arch,
                InstalledVersion = request.Version.Trim(),
                Status = AgentStatus.Active,
                HeartbeatIntervalSeconds = heartbeatInterval,
                MetricsIntervalSeconds = metricsInterval,
                LastHeartbeatAtUtc = DateTime.UtcNow
            };
            db.AgentInstallations.Add(installation);
        }
        else
        {
            installation = host.AgentInstallation;
            installation.AgentTokenId = token.Id;
            installation.AgentIdentifier = agentIdentifier;
            installation.CredentialHash = secretHash;
            installation.Platform = platform;
            installation.Architecture = arch;
            installation.InstalledVersion = request.Version.Trim();
            installation.Status = AgentStatus.Active;
            installation.HeartbeatIntervalSeconds = heartbeatInterval;
            installation.MetricsIntervalSeconds = metricsInterval;
            installation.LastHeartbeatAtUtc = DateTime.UtcNow;
            installation.LastErrorMessage = null;
        }

        await db.SaveChangesAsync(ct);
        await broadcaster.BroadcastAgentStatusChangedAsync(host.OrganizationId, installation.Id, host.Hostname, installation.Status.ToString(), ct);

        return new AgentEnrollResponse(
            host.Id,
            installation.Id,
            agentIdentifier,
            rawSecret,
            heartbeatInterval,
            metricsInterval);
    }

    public async Task<AgentInstallation?> AuthenticateAgentAsync(string agentIdentifier, string rawSecret, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(agentIdentifier) || string.IsNullOrWhiteSpace(rawSecret))
            return null;

        var hash = tokenService.HashToken(rawSecret.Trim());
        var agent = await db.AgentInstallations
            .Include(a => a.Host)
            .FirstOrDefaultAsync(a => a.AgentIdentifier == agentIdentifier.Trim(), ct);

        if (agent is null || agent.Status == AgentStatus.Revoked)
            return null;

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(agent.CredentialHash),
            Encoding.UTF8.GetBytes(hash))
            ? agent
            : null;
    }

    public async Task<AgentHeartbeatResponse> ProcessHeartbeatAsync(
        AgentInstallation agent,
        AgentHeartbeatRequest request,
        CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        agent.LastHeartbeatAtUtc = now;
        agent.InstalledVersion = request.Version.Trim();
        agent.LastErrorMessage = request.ErrorMessage;
        if (agent.Status != AgentStatus.Updating)
            agent.Status = string.IsNullOrWhiteSpace(request.ErrorMessage) ? AgentStatus.Active : AgentStatus.Error;

        agent.Host.LastCommunicationAtUtc = now;
        if (!string.IsNullOrWhiteSpace(request.IpAddress))
            agent.Host.IpAddress = request.IpAddress.Trim();

        // Store latest real agent metrics in memory cache for live Dashboard & Site24x7-style Host monitor views
        if (cache is not null &&
            (request.CpuUsagePercent.HasValue || request.RamUsagePercent.HasValue || request.DiskUsagePercent.HasValue))
        {
            var snap = new HostLiveMetricsSnapshot(
                request.CpuUsagePercent.HasValue ? Math.Round(request.CpuUsagePercent.Value, 1) : null,
                request.RamUsagePercent.HasValue ? Math.Round(request.RamUsagePercent.Value, 1) : null,
                request.DiskUsagePercent.HasValue ? Math.Round(request.DiskUsagePercent.Value, 1) : null,
                request.UptimeSeconds,
                now);
            cache.Set($"host_live_metrics:{agent.HostId}", snap, TimeSpan.FromMinutes(15));

            if (agent.Host.Status != HostStatus.Maintenance)
            {
                var seriesKey = $"org_agent_series:{agent.Host.OrganizationId}";
                var list = cache.GetOrCreate(seriesKey, entry =>
                {
                    entry.SlidingExpiration = TimeSpan.FromHours(6);
                    return new List<(DateTime Ts, double? Cpu, double? Ram, double? Disk)>();
                });
                if (list is not null)
                {
                    lock (list)
                    {
                        list.Add((now, snap.CpuPercent, snap.RamPercent, snap.DiskPercent));
                        if (list.Count > 180)
                            list.RemoveRange(0, list.Count - 180);
                    }
                }
            }
        }

        // When a host is manually disabled / placed in maintenance, keep its disabled status and suppress new alerts
        if (agent.Host.Status == HostStatus.Maintenance)
        {
            await db.SaveChangesAsync(ct);

            var maintVer = await db.AgentVersions
                .AsNoTracking()
                .FirstOrDefaultAsync(v => v.Platform == agent.Platform && v.Architecture == agent.Architecture && v.IsCurrent, ct);

            return new AgentHeartbeatResponse(
                true,
                agent.Status.ToString(),
                agent.HeartbeatIntervalSeconds,
                agent.MetricsIntervalSeconds,
                maintVer is not null && !string.Equals(maintVer.Version, agent.InstalledVersion, StringComparison.OrdinalIgnoreCase),
                maintVer?.Version);
        }

        var hostStatus = HostStatus.Online;

        // Evaluate CPU / RAM / Disk rules in real time
        var rules = await db.MonitoringRules
            .AsNoTracking()
            .Where(r => r.OrganizationId == agent.Host.OrganizationId && r.IsEnabled)
            .ToListAsync(ct);

        var checks = new List<(string MetricKey, double? Value, string Label)>
        {
            ("cpu_usage", request.CpuUsagePercent, "CPU"),
            ("ram_usage", request.RamUsagePercent, "RAM"),
            ("disk_usage", request.DiskUsagePercent, "Disco")
        };

        foreach (var (metricKey, value, label) in checks)
        {
            if (!value.HasValue) continue;
            var matchingRule = rules.FirstOrDefault(r => r.MetricKey == metricKey);
            if (matchingRule is null) continue;

            var breached = matchingRule.Operator switch
            {
                ">" => value.Value > matchingRule.ThresholdValue,
                ">=" => value.Value >= matchingRule.ThresholdValue,
                "<" => value.Value < matchingRule.ThresholdValue,
                _ => false
            };

            if (breached)
            {
                if (matchingRule.Severity == AlertSeverity.Critical)
                    hostStatus = HostStatus.Critical;
                else if (hostStatus != HostStatus.Critical)
                    hostStatus = HostStatus.Warning;

                var activeAlert = await db.Alerts.AnyAsync(a =>
                    a.OrganizationId == agent.Host.OrganizationId &&
                    a.HostId == agent.HostId &&
                    a.RuleName == matchingRule.Name &&
                    a.Status != AlertStatus.Resolved, ct);

                if (!activeAlert)
                {
                    var alert = new Alert
                    {
                        OrganizationId = agent.Host.OrganizationId,
                        HostId = agent.HostId,
                        Source = "Agent",
                        RuleName = matchingRule.Name,
                        Message = $"[{agent.Host.Hostname}] {label} en {value.Value:F1}% (umbral {matchingRule.Operator} {matchingRule.ThresholdValue}%).",
                        Severity = matchingRule.Severity,
                        Status = AlertStatus.Active
                    };
                    db.Alerts.Add(alert);
                    await db.SaveChangesAsync(ct);

                    if (alert.Severity >= AlertSeverity.Critical)
                    {
                        db.Incidents.Add(new Incident
                        {
                            OrganizationId = agent.Host.OrganizationId,
                            AlertId = alert.Id,
                            Title = alert.RuleName,
                            Description = alert.Message,
                            Severity = alert.Severity,
                            Status = "Open"
                        });
                        await db.SaveChangesAsync(ct);
                    }

                    await notificationDispatcher.DispatchAlertAsync(agent.Host.OrganizationId, alert, ct);
                    await broadcaster.BroadcastAlertTriggeredAsync(agent.Host.OrganizationId, new AlertDto(
                        alert.Id, alert.HostId, agent.Host.Hostname, alert.Source, alert.RuleName,
                        alert.Message, alert.Severity, alert.Status, alert.CreatedAtUtc, null, null), ct);
                }
            }
        }

        agent.Host.Status = hostStatus;
        await db.SaveChangesAsync(ct);

        var currentVer = await db.AgentVersions
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.Platform == agent.Platform && v.Architecture == agent.Architecture && v.IsCurrent, ct);

        var updateAvail = currentVer is not null && !string.Equals(currentVer.Version, agent.InstalledVersion, StringComparison.OrdinalIgnoreCase);

        await broadcaster.BroadcastAgentStatusChangedAsync(agent.Host.OrganizationId, agent.Id, agent.Host.Hostname, agent.Status.ToString(), ct);

        return new AgentHeartbeatResponse(
            true,
            agent.Status.ToString(),
            agent.HeartbeatIntervalSeconds,
            agent.MetricsIntervalSeconds,
            updateAvail,
            currentVer?.Version);
    }

    public async Task IngestInventoryAsync(AgentInstallation agent, AgentInventoryPayload payload, CancellationToken ct = default)
    {
        var host = await db.Hosts
            .AsSplitQuery()
            .Include(h => h.OperatingSystem)
            .Include(h => h.Disks)
            .Include(h => h.NetworkInterfaces)
            .Include(h => h.Services)
            .Include(h => h.InstalledPackages)
            .Include(h => h.Applications)
            .Include(h => h.DockerContainers)
            .Include(h => h.IISSites)
            .Include(h => h.IISApplicationPools)
            .FirstAsync(h => h.Id == agent.HostId, ct);

        host.Hostname = payload.Hostname.Trim();
        if (!string.IsNullOrWhiteSpace(payload.IpAddress)) host.IpAddress = payload.IpAddress.Trim();
        host.CpuModel = payload.CpuModel;
        host.CpuCores = payload.CpuCores;
        host.CpuThreads = payload.CpuThreads;
        host.TotalMemoryMb = payload.TotalMemoryMb;
        host.LastCommunicationAtUtc = DateTime.UtcNow;
        if (host.Status == HostStatus.Unknown || host.Status == HostStatus.Offline)
            host.Status = HostStatus.Online;

        if (host.OperatingSystem is null)
        {
            host.OperatingSystem = new OperatingSystemInfo { HostId = host.Id };
            db.OperatingSystems.Add(host.OperatingSystem);
        }
        host.OperatingSystem.Family = payload.OperatingSystem.Family;
        host.OperatingSystem.DistributionOrEdition = payload.OperatingSystem.DistributionOrEdition;
        host.OperatingSystem.Version = payload.OperatingSystem.Version;
        host.OperatingSystem.BuildOrKernel = payload.OperatingSystem.BuildOrKernel;
        host.OperatingSystem.Architecture = payload.OperatingSystem.Architecture;
        host.OperatingSystem.DomainOrWorkgroup = payload.OperatingSystem.DomainOrWorkgroup;

        db.Disks.RemoveRange(host.Disks);
        foreach (var d in payload.Disks)
        {
            db.Disks.Add(new Disk
            {
                HostId = host.Id,
                Name = d.Name,
                MountPoint = d.MountPoint,
                FileSystem = d.FileSystem,
                DiskType = d.DiskType,
                CapacityBytes = d.CapacityBytes,
                UsedBytes = d.UsedBytes
            });
        }

        db.NetworkInterfaces.RemoveRange(host.NetworkInterfaces);
        foreach (var nic in payload.NetworkInterfaces)
        {
            db.NetworkInterfaces.Add(new NetworkInterface
            {
                HostId = host.Id,
                Name = nic.Name,
                IpAddress = nic.IpAddress,
                SubnetMask = nic.SubnetMask,
                Gateway = nic.Gateway,
                MacAddress = nic.MacAddress,
                SpeedMbps = nic.SpeedMbps,
                IsUp = nic.IsUp
            });
        }

        db.Services.RemoveRange(host.Services);
        foreach (var svc in payload.Services.Take(500))
        {
            db.Services.Add(new ServiceEntity
            {
                HostId = host.Id,
                ServiceName = svc.ServiceName,
                DisplayName = svc.DisplayName,
                Status = svc.Status,
                StartupType = svc.StartupType
            });
        }

        db.InstalledPackages.RemoveRange(host.InstalledPackages);
        foreach (var pkg in payload.Packages.Take(1000))
        {
            db.InstalledPackages.Add(new InstalledPackage
            {
                HostId = host.Id,
                Name = pkg.Name,
                Version = pkg.Version,
                PublisherOrManager = pkg.PublisherOrManager
            });
        }

        db.Applications.RemoveRange(host.Applications);
        foreach (var app in payload.Applications)
        {
            db.Applications.Add(new Domain.Entities.Application
            {
                HostId = host.Id,
                Name = app.Name,
                Version = app.Version,
                Category = app.Category,
                Status = app.Status
            });
        }

        if (payload.DockerContainers is not null)
        {
            db.DockerContainers.RemoveRange(host.DockerContainers);
            foreach (var c in payload.DockerContainers)
            {
                db.DockerContainers.Add(new DockerContainer
                {
                    HostId = host.Id,
                    ContainerId = c.ContainerId,
                    Name = c.Name,
                    Image = c.Image,
                    State = c.State,
                    RestartCount = c.RestartCount
                });
            }
        }

        if (payload.IisSites is not null)
        {
            db.IISSites.RemoveRange(host.IISSites);
            foreach (var s in payload.IisSites)
            {
                db.IISSites.Add(new IISSite
                {
                    HostId = host.Id,
                    SiteName = s.SiteName,
                    State = s.State,
                    PhysicalPath = s.PhysicalPath,
                    BindingsJson = s.BindingsJson,
                    AppPoolName = s.AppPoolName,
                    SslExpiresAtUtc = s.SslExpiresAtUtc
                });
            }
        }

        if (payload.IisPools is not null)
        {
            db.IISApplicationPools.RemoveRange(host.IISApplicationPools);
            foreach (var p in payload.IisPools)
            {
                db.IISApplicationPools.Add(new IISApplicationPool
                {
                    HostId = host.Id,
                    PoolName = p.PoolName,
                    State = p.State,
                    ManagedRuntimeVersion = p.ManagedRuntimeVersion
                });
            }
        }

        var snapshotJson = JsonSerializer.Serialize(payload);
        var checksum = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(snapshotJson)));
        db.InventorySnapshots.Add(new InventorySnapshot
        {
            HostId = host.Id,
            CapturedAtUtc = DateTime.UtcNow,
            SnapshotJson = snapshotJson,
            ChecksumSha256 = checksum
        });

        await db.SaveChangesAsync(ct);
    }
}
