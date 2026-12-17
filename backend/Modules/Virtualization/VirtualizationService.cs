using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using InfrastructureControlCenter.Application.DTOs.Virtualization;
using InfrastructureControlCenter.Application.Interfaces;
using InfrastructureControlCenter.Connectors.Aws;
using InfrastructureControlCenter.Connectors.Azure;
using InfrastructureControlCenter.Connectors.HyperV;
using InfrastructureControlCenter.Connectors.Kvm;
using InfrastructureControlCenter.Connectors.Proxmox;
using InfrastructureControlCenter.Connectors.VMware;
using InfrastructureControlCenter.Domain.Connectors;
using InfrastructureControlCenter.Domain.Entities;
using InfrastructureControlCenter.Domain.Enums;
using InfrastructureControlCenter.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InfrastructureControlCenter.Modules.Virtualization;

public sealed class VirtualizationService(
    AppDbContext db,
    IEnumerable<IInfrastructureProvider> providers,
    ISecretProtector secretProtector,
    IJwtTokenService tokenService)
{
    private readonly Dictionary<string, IInfrastructureProvider> _providers =
        providers.ToDictionary(p => p.ProviderCode, StringComparer.OrdinalIgnoreCase);

    public Task<ProviderConnectionDto> CreateAzureConnectionAsync(
        Guid organizationId,
        CreateAzureConnectionRequest request,
        CancellationToken ct = default)
    {
        var creds = new AzureCredentials(
            request.TenantId.Trim(), request.ClientId.Trim(), request.ClientSecret.Trim(),
            request.SubscriptionId.Trim(), request.DefaultResourceGroup?.Trim(),
            request.AuthorityHost?.Trim(), request.ArmBaseUrl?.Trim());

        var endpoint = string.IsNullOrWhiteSpace(request.ArmBaseUrl)
            ? $"https://management.azure.com/subscriptions/{creds.SubscriptionId}"
            : request.ArmBaseUrl.TrimEnd('/');

        return CreateApiConnectionAsync(organizationId, "azure", request.Name, endpoint, creds, request.RegionOrLabel, ct);
    }

    public Task<ProviderConnectionDto> CreateAwsConnectionAsync(
        Guid organizationId,
        CreateAwsConnectionRequest request,
        CancellationToken ct = default)
    {
        var region = string.IsNullOrWhiteSpace(request.Region) ? "us-east-1" : request.Region.Trim();
        var creds = new AwsCredentials(
            request.AccessKeyId.Trim(),
            request.SecretAccessKey.Trim(),
            region,
            request.CustomEndpoint?.Trim());

        var endpoint = string.IsNullOrWhiteSpace(request.CustomEndpoint)
            ? $"https://ec2.{region}.amazonaws.com"
            : request.CustomEndpoint.TrimEnd('/');

        return CreateApiConnectionAsync(organizationId, "aws", request.Name, endpoint, creds, region, ct);
    }

    public Task<ProviderConnectionDto> CreateVMwareConnectionAsync(
        Guid organizationId,
        CreateVMwareConnectionRequest request,
        CancellationToken ct = default)
    {
        var creds = new VMwareCredentials(request.Endpoint.Trim(), request.Username.Trim(), request.Password, request.IgnoreTlsErrors);
        return CreateApiConnectionAsync(organizationId, "vmware", request.Name, request.Endpoint.Trim(), creds, request.DatacenterOrLabel, ct);
    }

    public Task<ProviderConnectionDto> CreateProxmoxConnectionAsync(
        Guid organizationId,
        CreateProxmoxConnectionRequest request,
        CancellationToken ct = default)
    {
        var creds = new ProxmoxCredentials(
            request.Endpoint.Trim(), request.ApiTokenId?.Trim(), request.ApiTokenSecret?.Trim(),
            request.Username?.Trim(), request.Password, request.IgnoreTlsErrors);
        return CreateApiConnectionAsync(organizationId, "proxmox", request.Name, request.Endpoint.Trim(), creds, request.DatacenterOrLabel, ct);
    }

    public Task<HyperVConnectionCreatedDto> CreateHyperVConnectionAsync(
        Guid organizationId,
        string serverBaseUrl,
        CreateHyperVConnectionRequest request,
        CancellationToken ct = default)
        => CreateGatewayConnectionAsync(organizationId, serverBaseUrl, "hyperv", request.Name, request.DatacenterOrLocation, ct);

    public Task<HyperVConnectionCreatedDto> CreateKvmConnectionAsync(
        Guid organizationId,
        string serverBaseUrl,
        CreateKvmConnectionRequest request,
        CancellationToken ct = default)
        => CreateGatewayConnectionAsync(organizationId, serverBaseUrl, "kvm", request.Name, request.DatacenterOrLocation, ct);

    public async Task<ConnectionTestResult> TestConnectionAsync(Guid organizationId, Guid connectionId, CancellationToken ct = default)
    {
        var conn = await db.Connections
            .Include(c => c.Provider)
            .FirstOrDefaultAsync(c => c.Id == connectionId && c.OrganizationId == organizationId, ct)
            ?? throw new KeyNotFoundException("Conexión no encontrada.");

        if (!_providers.TryGetValue(conn.Provider.Code, out var provider))
            return new ConnectionTestResult(false, $"Proveedor '{conn.Provider.Code}' no registrado.", DateTime.UtcNow);

        var ctx = BuildContext(conn);
        var result = await provider.TestConnectionAsync(ctx, ct);
        conn.LastError = result.Success ? null : result.Message;
        await db.SaveChangesAsync(ct);
        return result;
    }

    public async Task<(int Hosts, int Vms)> SyncConnectionAsync(Guid organizationId, Guid connectionId, CancellationToken ct = default)
    {
        var conn = await db.Connections
            .Include(c => c.Provider)
            .FirstOrDefaultAsync(c => c.Id == connectionId && c.OrganizationId == organizationId, ct)
            ?? throw new KeyNotFoundException("Conexión no encontrada.");

        if (conn.Provider.Code is "hyperv" or "kvm")
        {
            var gwHosts = await db.Hosts.CountAsync(h => h.ConnectionId == conn.Id, ct);
            var gwVms = await db.VirtualMachines.CountAsync(v => v.Host.ConnectionId == conn.Id, ct);
            return (gwHosts, gwVms);
        }

        if (!_providers.TryGetValue(conn.Provider.Code, out var provider))
            throw new NotSupportedException($"Proveedor '{conn.Provider.Code}' no soportado.");

        var ctx = BuildContext(conn);
        var hostsInfo = await provider.GetHostsAsync(ctx, ct);
        var vmsInfo = await provider.GetVirtualMachinesAsync(ctx, ct);
        var disksInfo = provider is IVirtualStorageProvider st ? await st.ListVirtualDisksAsync(ctx, ct) : [];
        var netsInfo = provider is IVirtualNetworkProvider vn ? await vn.ListVirtualNetworksAsync(ctx, ct) : [];

        return await PersistSyncedResourcesAsync(conn, hostsInfo, vmsInfo, disksInfo, netsInfo, ct);
    }

    public async Task<Connection?> AuthenticateGatewayAsync(string providerCode, string gatewayId, string rawToken, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(gatewayId) || string.IsNullOrWhiteSpace(rawToken))
            return null;

        var conn = await db.Connections
            .Include(c => c.Provider)
            .FirstOrDefaultAsync(c => c.Provider.Code == providerCode && c.Endpoint == gatewayId.Trim() && c.IsEnabled, ct);

        if (conn is null) return null;

        var creds = JsonSerializer.Deserialize<HyperVGatewayCredentials>(secretProtector.Unprotect(conn.EncryptedCredentialsJson));
        if (creds is null) return null;

        var incomingHash = tokenService.HashToken(rawToken.Trim());
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(creds.TokenHash),
            Encoding.UTF8.GetBytes(incomingHash))
            ? conn
            : null;
    }

    public Task ProcessHyperVSyncAsync(Connection conn, HyperVSyncPayload payload, CancellationToken ct = default)
        => PersistSyncedResourcesAsync(conn, [payload.Host], payload.VirtualMachines, payload.VirtualDisks, payload.VirtualSwitches, ct)
            .ContinueWith(_ => { }, ct);

    public Task ProcessKvmSyncAsync(Connection conn, KvmSyncPayload payload, CancellationToken ct = default)
        => PersistSyncedResourcesAsync(conn, [payload.Host], payload.VirtualMachines, payload.StoragePools, payload.VirtualNetworks, ct)
            .ContinueWith(_ => { }, ct);

    public async Task<Operation> ExecuteOrQueueVmOperationAsync(
        Guid organizationId,
        Guid userId,
        VirtualMachine vm,
        string action,
        object? payload = null,
        CancellationToken ct = default)
    {
        var payloadJson = payload is null ? "{}" : JsonSerializer.Serialize(payload);
        var op = new Operation
        {
            OrganizationId = organizationId,
            RequestedByUserId = userId,
            OperationType = $"vm.{action.ToLowerInvariant()}",
            TargetResourceType = nameof(VirtualMachine),
            TargetResourceId = vm.Id,
            PayloadJson = JsonSerializer.Serialize(new { vm.ExternalId, connId = vm.Host.ConnectionId, action, payload }),
            IdempotencyKey = $"vm:{vm.Id}:{action}:{Guid.NewGuid():N}",
            Status = OperationStatus.Queued
        };

        if (vm.ProviderCode is "hyperv" or "kvm")
        {
            op.Status = OperationStatus.Queued;
            op.ResultMessage = $"Encolada para ejecución segura mediante Gateway {vm.ProviderCode.ToUpperInvariant()}.";
            db.Operations.Add(op);
            await db.SaveChangesAsync(ct);
            return op;
        }

        if (vm.Host.Connection is not null && _providers.TryGetValue(vm.ProviderCode, out var provider))
        {
            op.StartedAtUtc = DateTime.UtcNow;
            var ctx = BuildContext(vm.Host.Connection);
            try
            {
                switch (action)
                {
                    case "Start":
                        await provider.StartVirtualMachineAsync(ctx, vm.ExternalId, ct);
                        vm.PowerState = VmPowerState.Running;
                        break;
                    case "Stop":
                        await provider.StopVirtualMachineAsync(ctx, vm.ExternalId, ct);
                        vm.PowerState = vm.ProviderCode == "azure" ? VmPowerState.Deallocated : VmPowerState.Stopped;
                        break;
                    case "Restart":
                        await provider.RestartVirtualMachineAsync(ctx, vm.ExternalId, ct);
                        vm.PowerState = VmPowerState.Running;
                        break;
                    case "Delete" when provider is IVirtualMachineLifecycleCrudProvider crud:
                        await crud.DeleteVirtualMachineAsync(ctx, vm.ExternalId, false, ct);
                        vm.IsDeleted = true;
                        vm.DeletedAtUtc = DateTime.UtcNow;
                        break;
                    case "Resize" when provider is IVirtualMachineLifecycleCrudProvider crud:
                        var req = JsonSerializer.Deserialize<ResizeVmActionRequest>(payloadJson)!;
                        await crud.ResizeVirtualMachineAsync(ctx, vm.ExternalId, new ResizeVmRequest(req.CpuCores, req.MemoryMb, req.TargetSku), ct);
                        vm.CpuCores = req.CpuCores;
                        vm.MemoryMb = req.MemoryMb;
                        break;
                    case "CreateCheckpoint" when provider is ISnapshotProvider snap:
                        var snapReq = JsonSerializer.Deserialize<CreateSnapshotActionRequest>(payloadJson)!;
                        await snap.CreateSnapshotAsync(ctx, vm.ExternalId, snapReq.Name, ct);
                        break;
                    case "RestoreCheckpoint" when provider is ISnapshotProvider snap:
                        var restReq = JsonSerializer.Deserialize<SnapshotActionRequest>(payloadJson)!;
                        await snap.RestoreSnapshotAsync(ctx, vm.ExternalId, restReq.SnapshotName, ct);
                        break;
                    default:
                        throw new NotSupportedException($"Operación '{action}' no soportada en conector '{vm.ProviderCode}'.");
                }

                op.Status = OperationStatus.Succeeded;
                op.ResultMessage = $"Operación '{action}' completada en {provider.DisplayName}.";
                op.CompletedAtUtc = DateTime.UtcNow;
            }
            catch (Exception ex)
            {
                op.Status = OperationStatus.Failed;
                op.ResultMessage = ex.Message;
                op.CompletedAtUtc = DateTime.UtcNow;
            }
        }
        else
        {
            op.Status = OperationStatus.Failed;
            op.ResultMessage = $"Conector '{vm.ProviderCode}' no disponible.";
            op.CompletedAtUtc = DateTime.UtcNow;
        }

        db.Operations.Add(op);
        await db.SaveChangesAsync(ct);
        return op;
    }

    private async Task<ProviderConnectionDto> CreateApiConnectionAsync<TCreds>(
        Guid organizationId,
        string providerCode,
        string name,
        string endpoint,
        TCreds creds,
        string? regionOrLabel,
        CancellationToken ct)
    {
        var provider = await db.Providers.FirstAsync(p => p.Code == providerCode, ct);
        var conn = new Connection
        {
            OrganizationId = organizationId,
            ProviderId = provider.Id,
            Name = name.Trim(),
            Endpoint = endpoint,
            EncryptedCredentialsJson = secretProtector.Protect(JsonSerializer.Serialize(creds)),
            RegionOrDatacenter = regionOrLabel?.Trim(),
            IsEnabled = true
        };
        db.Connections.Add(conn);
        await db.SaveChangesAsync(ct);

        return new ProviderConnectionDto(conn.Id, providerCode, provider.Name, conn.Name, conn.Endpoint,
            conn.RegionOrDatacenter, conn.IsEnabled, conn.LastSyncAtUtc, conn.LastError, 0, 0);
    }

    private async Task<HyperVConnectionCreatedDto> CreateGatewayConnectionAsync(
        Guid organizationId,
        string serverBaseUrl,
        string providerCode,
        string name,
        string? location,
        CancellationToken ct)
    {
        var provider = await db.Providers.FirstAsync(p => p.Code == providerCode, ct);
        var prefix = providerCode == "hyperv" ? "hv" : "kvm";
        var gatewayId = $"{prefix}_{Guid.NewGuid():N}";
        var rawToken = $"{prefix}tok_{tokenService.GenerateOpaqueToken(32)}";
        var creds = new HyperVGatewayCredentials(gatewayId, tokenService.HashToken(rawToken));

        var conn = new Connection
        {
            OrganizationId = organizationId,
            ProviderId = provider.Id,
            Name = name.Trim(),
            Endpoint = gatewayId,
            EncryptedCredentialsJson = secretProtector.Protect(JsonSerializer.Serialize(creds)),
            RegionOrDatacenter = location?.Trim(),
            IsEnabled = true
        };
        db.Connections.Add(conn);
        await db.SaveChangesAsync(ct);

        var dto = new ProviderConnectionDto(conn.Id, providerCode, provider.Name, conn.Name, conn.Endpoint,
            conn.RegionOrDatacenter, conn.IsEnabled, conn.LastSyncAtUtc, conn.LastError, 0, 0);

        var launchCmd = providerCode == "hyperv"
            ? $".\\InfrastructureControlHyperVGateway.exe --server \"{serverBaseUrl.TrimEnd('/')}\" --gateway-id \"{gatewayId}\" --token \"{rawToken}\""
            : $"curl -fsSL -X POST {serverBaseUrl.TrimEnd('/')}/api/v1/gateways/kvm/sync -H \"X-Gateway-Id: {gatewayId}\" -H \"X-Gateway-Token: {rawToken}\"";

        return new HyperVConnectionCreatedDto(dto, gatewayId, rawToken, launchCmd);
    }

    private async Task<(int Hosts, int Vms)> PersistSyncedResourcesAsync(
        Connection conn,
        IReadOnlyList<HostInfo> hostsInfo,
        IReadOnlyList<VirtualMachineInfo> vmsInfo,
        IReadOnlyList<VirtualDiskInfo> disksInfo,
        IReadOnlyList<VirtualNetworkInfo> netsInfo,
        CancellationToken ct)
    {
        var hostMap = new Dictionary<string, Host>(StringComparer.OrdinalIgnoreCase);

        foreach (var hi in hostsInfo)
        {
            var host = await db.Hosts.FirstOrDefaultAsync(h => h.ConnectionId == conn.Id && h.Hostname == hi.Hostname, ct);
            if (host is null)
            {
                host = new Host
                {
                    OrganizationId = conn.OrganizationId,
                    ConnectionId = conn.Id,
                    Hostname = hi.Hostname,
                    DisplayName = hi.Hostname,
                    HostType = "Hypervisor",
                    IpAddress = hi.IpAddress,
                    CpuCores = hi.CpuCores,
                    TotalMemoryMb = hi.TotalMemoryMb,
                    Location = conn.RegionOrDatacenter ?? conn.Provider.Name,
                    Status = hi.Status.Equals("Online", StringComparison.OrdinalIgnoreCase) ? HostStatus.Online : HostStatus.Offline,
                    LastCommunicationAtUtc = DateTime.UtcNow
                };
                db.Hosts.Add(host);
            }
            else
            {
                host.CpuCores = hi.CpuCores ?? host.CpuCores;
                host.TotalMemoryMb = hi.TotalMemoryMb ?? host.TotalMemoryMb;
                host.Status = hi.Status.Equals("Online", StringComparison.OrdinalIgnoreCase) ? HostStatus.Online : HostStatus.Offline;
                host.LastCommunicationAtUtc = DateTime.UtcNow;
            }
            hostMap[hi.ExternalId] = host;
        }

        await db.SaveChangesAsync(ct);

        var fallbackHost = hostMap.Values.FirstOrDefault();
        if (fallbackHost is not null)
        {
            foreach (var vi in vmsInfo)
            {
                var targetHost = (vi.HostExternalId is not null && hostMap.TryGetValue(vi.HostExternalId, out var matched))
                    ? matched
                    : fallbackHost;

                var existing = await db.VirtualMachines
                    .FirstOrDefaultAsync(v => v.HostId == targetHost.Id && v.ExternalId == vi.ExternalId, ct);

                var power = ParsePowerState(vi.PowerState);
                if (existing is null)
                {
                    db.VirtualMachines.Add(new VirtualMachine
                    {
                        HostId = targetHost.Id,
                        ExternalId = vi.ExternalId,
                        Name = vi.Name,
                        ProviderCode = conn.Provider.Code,
                        PowerState = power,
                        CpuCores = vi.CpuCores,
                        MemoryMb = vi.MemoryMb,
                        OsName = vi.OsName,
                        IpAddress = vi.IpAddress,
                        ResourceGroup = vi.ResourceGroup
                    });
                }
                else
                {
                    existing.Name = vi.Name;
                    existing.PowerState = power;
                    existing.CpuCores = vi.CpuCores;
                    existing.MemoryMb = vi.MemoryMb;
                    existing.OsName = vi.OsName;
                    existing.IpAddress = vi.IpAddress;
                    existing.ResourceGroup = vi.ResourceGroup;
                }
            }

            var existingNets = await db.NetworkInterfaces.Where(n => n.HostId == fallbackHost.Id).ToListAsync(ct);
            db.NetworkInterfaces.RemoveRange(existingNets);
            foreach (var net in netsInfo)
            {
                db.NetworkInterfaces.Add(new NetworkInterface
                {
                    HostId = fallbackHost.Id,
                    Name = net.Name,
                    VirtualNetworkName = net.NetworkType,
                    SubnetMask = net.AddressSpaceOrSubnet,
                    IsUp = true
                });
            }

            var existingDisks = await db.Disks.Where(d => d.HostId == fallbackHost.Id).ToListAsync(ct);
            db.Disks.RemoveRange(existingDisks);
            foreach (var d in disksInfo)
            {
                db.Disks.Add(new Disk
                {
                    HostId = fallbackHost.Id,
                    Name = d.Name,
                    MountPoint = d.Location,
                    FileSystem = d.Format,
                    DiskType = conn.Provider.Code.ToUpperInvariant(),
                    CapacityBytes = d.SizeBytes,
                    UsedBytes = 0
                });
            }
        }

        conn.LastSyncAtUtc = DateTime.UtcNow;
        conn.LastError = null;
        await db.SaveChangesAsync(ct);
        return (hostMap.Count, vmsInfo.Count);
    }

    private static ProviderConnectionContext BuildContext(Connection conn) =>
        new(conn.Id, conn.Endpoint, conn.EncryptedCredentialsJson,
            new Dictionary<string, string> { ["lastSyncUtc"] = conn.LastSyncAtUtc?.ToString("O") ?? "" });

    private static VmPowerState ParsePowerState(string? raw)
    {
        var lower = (raw ?? "").Trim().ToLowerInvariant();
        if (lower.Contains("run")) return VmPowerState.Running;
        if (lower.Contains("dealloc")) return VmPowerState.Deallocated;
        if (lower.Contains("stop") || lower.Contains("off")) return VmPowerState.Stopped;
        if (lower.Contains("pause")) return VmPowerState.Paused;
        if (lower.Contains("suspend") || lower.Contains("saved")) return VmPowerState.Suspended;
        return VmPowerState.Unknown;
    }
}
