namespace InfrastructureControlCenter.Agent.Shared.Inventory;

public sealed record AgentEnrollRequest(
    string Token,
    string Hostname,
    string Platform,
    string Architecture,
    string Version,
    string? IpAddress,
    string? GroupName,
    int? IntervalSeconds);

public sealed record AgentEnrollResponse(
    Guid HostId,
    Guid AgentInstallationId,
    string AgentIdentifier,
    string AgentSecret,
    int HeartbeatIntervalSeconds,
    int MetricsIntervalSeconds);

public sealed record AgentHeartbeatRequest(
    string AgentIdentifier,
    string Version,
    string? IpAddress,
    double? CpuUsagePercent,
    double? RamUsagePercent,
    double? DiskUsagePercent,
    long? UptimeSeconds,
    string? ErrorMessage);

public sealed record AgentHeartbeatResponse(
    bool Accepted,
    string Status,
    int HeartbeatIntervalSeconds,
    int MetricsIntervalSeconds,
    bool UpdateAvailable,
    string? TargetVersion);

public sealed record AgentInventoryPayload(
    string AgentIdentifier,
    string Hostname,
    string? IpAddress,
    string? CpuModel,
    int? CpuCores,
    int? CpuThreads,
    long? TotalMemoryMb,
    AgentOsPayload OperatingSystem,
    IReadOnlyList<AgentDiskPayload> Disks,
    IReadOnlyList<AgentNicPayload> NetworkInterfaces,
    IReadOnlyList<AgentServicePayload> Services,
    IReadOnlyList<AgentPackagePayload> Packages,
    IReadOnlyList<AgentApplicationPayload> Applications,
    IReadOnlyList<AgentDockerPayload>? DockerContainers = null,
    IReadOnlyList<AgentIisSitePayload>? IisSites = null,
    IReadOnlyList<AgentIisPoolPayload>? IisPools = null,
    string? SystemctlStatusOutput = null);

public sealed record AgentOsPayload(
    string Family,
    string DistributionOrEdition,
    string Version,
    string? BuildOrKernel,
    string Architecture,
    string? DomainOrWorkgroup);

public sealed record AgentDiskPayload(
    string Name,
    string? MountPoint,
    string? FileSystem,
    string DiskType,
    long CapacityBytes,
    long UsedBytes);

public sealed record AgentNicPayload(
    string Name,
    string? IpAddress,
    string? SubnetMask,
    string? Gateway,
    string? MacAddress,
    long? SpeedMbps,
    bool IsUp);

public sealed record AgentServicePayload(
    string ServiceName,
    string DisplayName,
    string Status,
    string StartupType);

public sealed record AgentPackagePayload(
    string Name,
    string Version,
    string? PublisherOrManager);

public sealed record AgentApplicationPayload(
    string Name,
    string? Version,
    string Category,
    string? Status);

public sealed record AgentDockerPayload(
    string ContainerId,
    string Name,
    string Image,
    string State,
    int RestartCount);

public sealed record AgentIisSitePayload(
    string SiteName,
    string State,
    string PhysicalPath,
    string BindingsJson,
    string? AppPoolName,
    DateTime? SslExpiresAtUtc);

public sealed record AgentIisPoolPayload(
    string PoolName,
    string State,
    string? ManagedRuntimeVersion);
