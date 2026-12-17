using System.Text.Json;
using InfrastructureControlCenter.Domain.Connectors;

namespace InfrastructureControlCenter.Connectors.Kvm;

public sealed record KvmGatewayCredentials(string GatewayIdentifier, string TokenHash);

public sealed record KvmSyncPayload(
    string GatewayIdentifier,
    HostInfo Host,
    IReadOnlyList<VirtualMachineInfo> VirtualMachines,
    IReadOnlyList<VirtualDiskInfo> StoragePools,
    IReadOnlyList<VirtualNetworkInfo> VirtualNetworks);

public sealed record KvmGatewayCommandDto(
    Guid OperationId,
    string Action, // Start, Stop, Restart, CreateSnapshot
    string TargetVmName,
    string PayloadJson);

/// <summary>
/// Conector KVM/QEMU compatible con libvirt mediante gateway/agente saliente (sin exponer SSH a Internet).
/// </summary>
public sealed class KvmInfrastructureProvider :
    IInfrastructureProvider,
    ISnapshotProvider,
    IVirtualNetworkProvider,
    IVirtualStorageProvider
{
    public string ProviderCode => "kvm";
    public string DisplayName => "KVM / QEMU (libvirt Gateway)";

    public ProviderCapabilities Capabilities =>
        ProviderCapabilities.HostInventory |
        ProviderCapabilities.VirtualMachinesRead |
        ProviderCapabilities.VirtualMachinesLifecycle |
        ProviderCapabilities.Snapshots |
        ProviderCapabilities.VirtualNetworks |
        ProviderCapabilities.VirtualStorage;

    public Task<ConnectionTestResult> TestConnectionAsync(ProviderConnectionContext ctx, CancellationToken ct = default)
    {
        var lastSync = ctx.Metadata.TryGetValue("lastSyncUtc", out var ts) ? ts : null;
        return Task.FromResult(string.IsNullOrWhiteSpace(lastSync)
            ? new ConnectionTestResult(false, "Gateway KVM/libvirt registrado; esperando conexión saliente del nodo Linux.", DateTime.UtcNow)
            : new ConnectionTestResult(true, $"Gateway KVM/libvirt conectado. Última sincronización UTC: {lastSync}.", DateTime.UtcNow));
    }

    public Task<IReadOnlyList<HostInfo>> GetHostsAsync(ProviderConnectionContext ctx, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<HostInfo>>([]);

    public Task<IReadOnlyList<VirtualMachineInfo>> GetVirtualMachinesAsync(ProviderConnectionContext ctx, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<VirtualMachineInfo>>([]);

    public Task<VirtualMachineInfo?> GetVirtualMachineAsync(ProviderConnectionContext ctx, string id, CancellationToken ct = default)
        => Task.FromResult<VirtualMachineInfo?>(null);

    public Task StartVirtualMachineAsync(ProviderConnectionContext ctx, string id, CancellationToken ct = default)
        => Task.CompletedTask;

    public Task StopVirtualMachineAsync(ProviderConnectionContext ctx, string id, CancellationToken ct = default)
        => Task.CompletedTask;

    public Task RestartVirtualMachineAsync(ProviderConnectionContext ctx, string id, CancellationToken ct = default)
        => Task.CompletedTask;

    public Task<IReadOnlyList<SnapshotInfo>> ListSnapshotsAsync(ProviderConnectionContext ctx, string vmId, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<SnapshotInfo>>([]);

    public Task<string> CreateSnapshotAsync(ProviderConnectionContext ctx, string vmId, string snapshotName, CancellationToken ct = default)
        => Task.FromResult(snapshotName);

    public Task RestoreSnapshotAsync(ProviderConnectionContext ctx, string vmId, string snapshotId, CancellationToken ct = default)
        => Task.CompletedTask;

    public Task DeleteSnapshotAsync(ProviderConnectionContext ctx, string vmId, string snapshotId, CancellationToken ct = default)
        => Task.CompletedTask;

    public Task<IReadOnlyList<VirtualNetworkInfo>> ListVirtualNetworksAsync(ProviderConnectionContext ctx, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<VirtualNetworkInfo>>([]);

    public Task<IReadOnlyList<VirtualDiskInfo>> ListVirtualDisksAsync(ProviderConnectionContext ctx, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<VirtualDiskInfo>>([]);
}
