namespace InfrastructureControlCenter.Application.DTOs.Workloads;

public sealed record OsServerSummaryDto(
    Guid HostId,
    string Hostname,
    string? IpAddress,
    string? GroupName,
    string DistributionOrEdition,
    string Version,
    string? BuildOrKernel,
    string Architecture,
    string? DomainOrWorkgroup,
    int? CpuCores,
    long? TotalMemoryMb,
    int ServicesCount,
    int PackagesCount,
    DateTime? LastCommunicationAtUtc);

public sealed record IisSiteItemDto(
    Guid Id,
    Guid HostId,
    string Hostname,
    string SiteName,
    string State,
    string PhysicalPath,
    string BindingsJson,
    string? AppPoolName,
    DateTime? SslExpiresAtUtc);

public sealed record IisPoolItemDto(
    Guid Id,
    Guid HostId,
    string Hostname,
    string PoolName,
    string State,
    string? ManagedRuntimeVersion,
    string? PipelineMode);

public sealed record DockerConnectionDto(
    Guid Id,
    string Name,
    string Endpoint,
    bool IsEnabled,
    DateTime? LastSyncAtUtc,
    string? LastError);

public sealed record CreateDockerConnectionRequest(string Name, string Endpoint);

public sealed record StorageSummaryItemDto(
    Guid Id,
    Guid? HostId,
    string? Hostname,
    string Name,
    string? MountPoint,
    string? FileSystem,
    string DiskType,
    long CapacityBytes,
    long UsedBytes,
    double UsedPercent);

public sealed record FileExplorerCommandResponse(
    Guid OperationId,
    string Status,
    string? ResultJsonOrBase64,
    string? Message);

public sealed record AgentCommandDto(
    Guid OperationId,
    string CommandType,
    string PayloadJson);

public sealed record AgentCommandResultRequest(
    bool Succeeded,
    string? Message,
    string? OutputJson = null);
