using InfrastructureControlCenter.Domain.Enums;

namespace InfrastructureControlCenter.Application.DTOs.Agents;

public sealed record CreateAgentTokenRequest(
    Guid? ProjectId,
    Guid? EnvironmentId,
    string? GroupName,
    string TargetPlatform, // linux | windows
    int ExpiresInMinutes = 60);

public sealed record AgentTokenCreatedDto(
    Guid Id,
    string RawToken,
    string TargetPlatform,
    string? GroupName,
    DateTime ExpiresAtUtc,
    string LinuxCommand,
    string WindowsPowerShellCommand,
    string WindowsMsiCommand);

public sealed record AgentTokenDto(
    Guid Id,
    Guid? ProjectId,
    Guid? EnvironmentId,
    string? GroupName,
    string TargetPlatform,
    DateTime ExpiresAtUtc,
    bool IsSingleUse,
    bool IsRevoked,
    DateTime? UsedAtUtc,
    DateTime CreatedAtUtc);

public sealed record AgentEnrollRequest(
    string Token,
    string Hostname,
    string Platform, // linux | windows
    string Architecture, // x64 | arm64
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

public sealed record AgentInstallationDto(
    Guid Id,
    Guid HostId,
    string Hostname,
    string? IpAddress,
    string? GroupName,
    string AgentIdentifier,
    string Platform,
    string Architecture,
    string InstalledVersion,
    AgentStatus Status,
    int HeartbeatIntervalSeconds,
    int MetricsIntervalSeconds,
    DateTime? LastHeartbeatAtUtc,
    string? LastErrorMessage,
    DateTime CreatedAtUtc);

public sealed record AgentUpdateManifestDto(
    string Version,
    string Platform,
    string Architecture,
    string DownloadUrl,
    string ChecksumSha256,
    string Signature);

public sealed record HostLiveMetricsSnapshot(
    double? CpuPercent,
    double? RamPercent,
    double? DiskPercent,
    long? UptimeSeconds,
    DateTime CapturedAtUtc);

public sealed record HostListItemDto(
    Guid Id,
    string Hostname,
    string DisplayName,
    string HostType,
    string? IpAddress,
    string? GroupName,
    string? ProjectName,
    string? EnvironmentName,
    string? OsFamily,
    string? OsName,
    string? CpuModel,
    int? CpuCores,
    long? TotalMemoryMb,
    HostStatus Status,
    AgentStatus? AgentStatus,
    string? AgentVersion,
    DateTime? LastCommunicationAtUtc,
    double? CpuUsagePercent = null,
    double? RamUsagePercent = null,
    double? DiskUsagePercent = null,
    long? UptimeSeconds = null);

public sealed record HostDetailDto(
    Guid Id,
    string Hostname,
    string DisplayName,
    string HostType,
    string? IpAddress,
    string? GroupName,
    string? Location,
    string? ProjectName,
    string? EnvironmentName,
    string? CpuModel,
    int? CpuCores,
    int? CpuThreads,
    long? TotalMemoryMb,
    HostStatus Status,
    DateTime? LastCommunicationAtUtc,
    AgentOsPayload? OperatingSystem,
    AgentInstallationDto? Agent,
    IReadOnlyList<AgentDiskPayload> Disks,
    IReadOnlyList<AgentNicPayload> NetworkInterfaces,
    IReadOnlyList<AgentServicePayload> Services,
    IReadOnlyList<AgentPackagePayload> Packages,
    IReadOnlyList<AgentApplicationPayload> Applications,
    IReadOnlyList<AgentDockerPayload> DockerContainers,
    IReadOnlyList<AgentIisSitePayload> IisSites,
    IReadOnlyList<AgentIisPoolPayload> IisPools,
    IReadOnlyList<InventorySnapshotSummaryDto> Snapshots,
    string? SystemctlStatusOutput = null);

public sealed record InventorySnapshotSummaryDto(Guid Id, DateTime CapturedAtUtc, string ChecksumSha256);
