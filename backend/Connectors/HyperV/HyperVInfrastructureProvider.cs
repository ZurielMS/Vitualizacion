using InfrastructureControlCenter.Domain.Connectors;

namespace InfrastructureControlCenter.Connectors.HyperV;

/// <summary>
/// Conector Hyper-V basado en Gateway Windows saliente (sin exponer WinRM a Internet).
/// </summary>
public sealed class HyperVInfrastructureProvider :
    IVirtualMachineLifecycleCrudProvider,
    ISnapshotProvider,
    IVirtualNetworkProvider,
    IVirtualStorageProvider
{
    public string ProviderCode => "hyperv";
    public string DisplayName => "Microsoft Hyper-V (Windows Gateway)";

    public ProviderCapabilities Capabilities =>
        ProviderCapabilities.HostInventory |
        ProviderCapabilities.VirtualMachinesRead |
        ProviderCapabilities.VirtualMachinesLifecycle |
        ProviderCapabilities.VirtualMachinesCrud |
        ProviderCapabilities.Snapshots |
        ProviderCapabilities.VirtualNetworks |
        ProviderCapabilities.VirtualStorage;

    public Task<ConnectionTestResult> TestConnectionAsync(ProviderConnectionContext ctx, CancellationToken ct = default)
    {
        var lastSync = ctx.Metadata.TryGetValue("lastSyncUtc", out var ts) ? ts : null;
        if (string.IsNullOrWhiteSpace(lastSync))
        {
            return Task.FromResult(new ConnectionTestResult(
                false,
                "Gateway Hyper-V registrado, esperando primera conexión saliente desde el host Windows.",
                DateTime.UtcNow));
        }

        return Task.FromResult(new ConnectionTestResult(
            true,
            $"Gateway Hyper-V conectado. Última sincronización UTC: {lastSync}.",
            DateTime.UtcNow));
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

    public Task<string> CreateVirtualMachineAsync(ProviderConnectionContext ctx, CreateVmRequest request, CancellationToken ct = default)
        => Task.FromResult(Guid.NewGuid().ToString());

    public Task ResizeVirtualMachineAsync(ProviderConnectionContext ctx, string id, ResizeVmRequest request, CancellationToken ct = default)
        => Task.CompletedTask;

    public Task DeleteVirtualMachineAsync(ProviderConnectionContext ctx, string id, bool deleteDisks, CancellationToken ct = default)
        => Task.CompletedTask;

    public Task<IReadOnlyList<SnapshotInfo>> ListSnapshotsAsync(ProviderConnectionContext ctx, string vmId, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<SnapshotInfo>>([]);

    public Task<string> CreateSnapshotAsync(ProviderConnectionContext ctx, string vmId, string snapshotName, CancellationToken ct = default)
        => Task.FromResult(Guid.NewGuid().ToString());

    public Task RestoreSnapshotAsync(ProviderConnectionContext ctx, string vmId, string snapshotId, CancellationToken ct = default)
        => Task.CompletedTask;

    public Task DeleteSnapshotAsync(ProviderConnectionContext ctx, string vmId, string snapshotId, CancellationToken ct = default)
        => Task.CompletedTask;

    public Task<IReadOnlyList<VirtualNetworkInfo>> ListVirtualNetworksAsync(ProviderConnectionContext ctx, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<VirtualNetworkInfo>>([]);

    public Task<IReadOnlyList<VirtualDiskInfo>> ListVirtualDisksAsync(ProviderConnectionContext ctx, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<VirtualDiskInfo>>([]);
}
