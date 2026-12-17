using InfrastructureControlCenter.Domain.Enums;

namespace InfrastructureControlCenter.Application.DTOs.Virtualization;

public sealed record ProviderConnectionDto(
    Guid Id,
    string ProviderCode,
    string ProviderName,
    string Name,
    string Endpoint,
    string? RegionOrDatacenter,
    bool IsEnabled,
    DateTime? LastSyncAtUtc,
    string? LastError,
    int DiscoveredHostsCount,
    int DiscoveredVmsCount);

public sealed record CreateAzureConnectionRequest(
    string Name,
    string TenantId,
    string ClientId,
    string ClientSecret,
    string SubscriptionId,
    string? RegionOrLabel,
    string? DefaultResourceGroup = null,
    string? AuthorityHost = null,
    string? ArmBaseUrl = null);

public sealed record CreateAwsConnectionRequest(
    string Name,
    string AccessKeyId,
    string SecretAccessKey,
    string Region = "us-east-1",
    string? CustomEndpoint = null);

public sealed record CreateHyperVConnectionRequest(
    string Name,
    string? DatacenterOrLocation);

public sealed record HyperVConnectionCreatedDto(
    ProviderConnectionDto Connection,
    string GatewayIdentifier,
    string RawToken,
    string LaunchCommand);

public sealed record CreateVMwareConnectionRequest(
    string Name,
    string Endpoint,
    string Username,
    string Password,
    bool IgnoreTlsErrors = false,
    string? DatacenterOrLabel = null);

public sealed record CreateProxmoxConnectionRequest(
    string Name,
    string Endpoint,
    string? ApiTokenId,
    string? ApiTokenSecret,
    string? Username = null,
    string? Password = null,
    bool IgnoreTlsErrors = false,
    string? DatacenterOrLabel = null);

public sealed record CreateKvmConnectionRequest(
    string Name,
    string? DatacenterOrLocation);

public sealed record VirtualMachineListItemDto(
    Guid Id,
    Guid HostId,
    string Hostname,
    Guid? ConnectionId,
    string ExternalId,
    string Name,
    string ProviderCode,
    VmPowerState PowerState,
    int CpuCores,
    long MemoryMb,
    string? OsName,
    string? IpAddress,
    string? ResourceGroup);

public sealed record CreateHyperVVmRequest(
    Guid ConnectionId,
    string Name,
    int CpuCores,
    long MemoryMb,
    long DiskSizeGb,
    string? VirtualNetworkName);

public sealed record ResizeVmActionRequest(
    int CpuCores,
    long MemoryMb,
    string? TargetSku = null);

public sealed record CreateSnapshotActionRequest(string Name);
public sealed record SnapshotActionRequest(string SnapshotName);

public sealed record VirtualNetworkItemDto(
    Guid Id,
    Guid HostId,
    string Hostname,
    string Name,
    string? IpAddress,
    string? SubnetMask,
    string? Gateway,
    string? MacAddress,
    string? VirtualNetworkName,
    int? VlanId,
    bool IsUp);

public sealed record VirtualStorageItemDto(
    Guid Id,
    Guid? HostId,
    string? Hostname,
    Guid? VirtualMachineId,
    string? VirtualMachineName,
    string Name,
    string? MountPoint,
    string? FileSystem,
    string DiskType,
    long CapacityBytes,
    long UsedBytes);

public sealed record VirtualizationOperationDto(
    Guid Id,
    string OperationType,
    string TargetResourceType,
    Guid? TargetResourceId,
    OperationStatus Status,
    string? ResultMessage,
    DateTime CreatedAtUtc,
    DateTime? CompletedAtUtc);
