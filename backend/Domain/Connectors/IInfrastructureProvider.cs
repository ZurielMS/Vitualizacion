namespace InfrastructureControlCenter.Domain.Connectors;

[Flags]
public enum ProviderCapabilities : long
{
    None = 0,
    HostInventory = 1L << 0,
    MetricsQuery = 1L << 1,
    VirtualMachinesRead = 1L << 2,
    VirtualMachinesLifecycle = 1L << 3,
    VirtualMachinesCrud = 1L << 4,
    Snapshots = 1L << 5,
    VirtualNetworks = 1L << 6,
    VirtualStorage = 1L << 7,
    ServiceControl = 1L << 8,
    DockerManagement = 1L << 9,
    IisManagement = 1L << 10,
    FileExplorer = 1L << 11
}

public sealed record ProviderConnectionContext(
    Guid ConnectionId,
    string Endpoint,
    string EncryptedCredentialsJson,
    IReadOnlyDictionary<string, string> Metadata);

public sealed record ConnectionTestResult(bool Success, string Message, DateTime CheckedAtUtc);

public sealed record HostInfo(
    string ExternalId,
    string Hostname,
    string? IpAddress,
    string OperatingSystem,
    int? CpuCores,
    long? TotalMemoryMb,
    string Status);

public sealed record VirtualMachineInfo(
    string ExternalId,
    string Name,
    string PowerState,
    int CpuCores,
    long MemoryMb,
    string? OsName,
    string? IpAddress,
    string? ResourceGroup = null,
    string? HostExternalId = null);

public sealed record VirtualDiskInfo(
    string ExternalId,
    string Name,
    string Format,
    long SizeBytes,
    string? AttachedToVmExternalId,
    string? Location);

public sealed record VirtualNetworkInfo(
    string ExternalId,
    string Name,
    string NetworkType,
    string? AddressSpaceOrSubnet,
    string? SwitchMode);

public sealed record SnapshotInfo(
    string SnapshotId,
    string Name,
    DateTime CreatedAtUtc,
    string? ParentSnapshotId);

public sealed record CreateVmRequest(
    string Name,
    int CpuCores,
    long MemoryMb,
    long DiskSizeGb,
    string? VirtualNetworkName,
    string? ResourceGroupOrLocation,
    string? ImageOrTemplate);

public sealed record ResizeVmRequest(int CpuCores, long MemoryMb, string? TargetSku = null);

public interface IInfrastructureProvider
{
    string ProviderCode { get; }
    string DisplayName { get; }
    ProviderCapabilities Capabilities { get; }

    Task<ConnectionTestResult> TestConnectionAsync(ProviderConnectionContext ctx, CancellationToken ct = default);
    Task<IReadOnlyList<HostInfo>> GetHostsAsync(ProviderConnectionContext ctx, CancellationToken ct = default);
    Task<IReadOnlyList<VirtualMachineInfo>> GetVirtualMachinesAsync(ProviderConnectionContext ctx, CancellationToken ct = default);
    Task<VirtualMachineInfo?> GetVirtualMachineAsync(ProviderConnectionContext ctx, string id, CancellationToken ct = default);
    Task StartVirtualMachineAsync(ProviderConnectionContext ctx, string id, CancellationToken ct = default);
    Task StopVirtualMachineAsync(ProviderConnectionContext ctx, string id, CancellationToken ct = default);
    Task RestartVirtualMachineAsync(ProviderConnectionContext ctx, string id, CancellationToken ct = default);
}

public interface IVirtualMachineLifecycleCrudProvider : IInfrastructureProvider
{
    Task<string> CreateVirtualMachineAsync(ProviderConnectionContext ctx, CreateVmRequest request, CancellationToken ct = default);
    Task ResizeVirtualMachineAsync(ProviderConnectionContext ctx, string id, ResizeVmRequest request, CancellationToken ct = default);
    Task DeleteVirtualMachineAsync(ProviderConnectionContext ctx, string id, bool deleteDisks, CancellationToken ct = default);
}

public interface ISnapshotProvider : IInfrastructureProvider
{
    Task<IReadOnlyList<SnapshotInfo>> ListSnapshotsAsync(ProviderConnectionContext ctx, string vmId, CancellationToken ct = default);
    Task<string> CreateSnapshotAsync(ProviderConnectionContext ctx, string vmId, string snapshotName, CancellationToken ct = default);
    Task RestoreSnapshotAsync(ProviderConnectionContext ctx, string vmId, string snapshotId, CancellationToken ct = default);
    Task DeleteSnapshotAsync(ProviderConnectionContext ctx, string vmId, string snapshotId, CancellationToken ct = default);
}

public interface IVirtualNetworkProvider : IInfrastructureProvider
{
    Task<IReadOnlyList<VirtualNetworkInfo>> ListVirtualNetworksAsync(ProviderConnectionContext ctx, CancellationToken ct = default);
}

public interface IVirtualStorageProvider : IInfrastructureProvider
{
    Task<IReadOnlyList<VirtualDiskInfo>> ListVirtualDisksAsync(ProviderConnectionContext ctx, CancellationToken ct = default);
}
