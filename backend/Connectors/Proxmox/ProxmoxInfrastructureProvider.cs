using System.Net.Http.Headers;
using System.Text.Json;
using InfrastructureControlCenter.Application.Interfaces;
using InfrastructureControlCenter.Domain.Connectors;

namespace InfrastructureControlCenter.Connectors.Proxmox;

public sealed record ProxmoxCredentials(
    string Endpoint,
    string? ApiTokenId,      // e.g. root@pam!icc
    string? ApiTokenSecret,
    string? Username = null,
    string? Password = null,
    bool IgnoreTlsErrors = false);

/// <summary>
/// Conector oficial para Proxmox VE REST API (/api2/json/*).
/// </summary>
public sealed class ProxmoxInfrastructureProvider(
    ISecretProtector secretProtector,
    HttpMessageHandler? customHandler = null)
    : ISnapshotProvider, IVirtualNetworkProvider, IVirtualStorageProvider
{
    public string ProviderCode => "proxmox";
    public string DisplayName => "Proxmox VE";

    public ProviderCapabilities Capabilities =>
        ProviderCapabilities.HostInventory |
        ProviderCapabilities.VirtualMachinesRead |
        ProviderCapabilities.VirtualMachinesLifecycle |
        ProviderCapabilities.Snapshots |
        ProviderCapabilities.VirtualNetworks |
        ProviderCapabilities.VirtualStorage;

    public async Task<ConnectionTestResult> TestConnectionAsync(ProviderConnectionContext ctx, CancellationToken ct = default)
    {
        try
        {
            var creds = DecryptCredentials(ctx);
            using var client = await CreateAuthenticatedClientAsync(creds, ct);
            using var doc = await GetDataAsync(client, $"{creds.Endpoint.TrimEnd('/')}/api2/json/nodes", ct);
            var nodes = doc.RootElement.GetProperty("data").GetArrayLength();
            return new ConnectionTestResult(true, $"Conectado a Proxmox VE ({nodes} nodos).", DateTime.UtcNow);
        }
        catch (Exception ex)
        {
            return new ConnectionTestResult(false, $"Error Proxmox VE: {ex.Message}", DateTime.UtcNow);
        }
    }

    public async Task<IReadOnlyList<HostInfo>> GetHostsAsync(ProviderConnectionContext ctx, CancellationToken ct = default)
    {
        var creds = DecryptCredentials(ctx);
        using var client = await CreateAuthenticatedClientAsync(creds, ct);
        using var doc = await GetDataAsync(client, $"{creds.Endpoint.TrimEnd('/')}/api2/json/nodes", ct);

        var hosts = new List<HostInfo>();
        foreach (var node in doc.RootElement.GetProperty("data").EnumerateArray())
        {
            var name = node.GetProperty("node").GetString() ?? "";
            var status = node.TryGetProperty("status", out var st) ? st.GetString() ?? "online" : "online";
            var maxCpu = node.TryGetProperty("maxcpu", out var mc) ? mc.GetInt32() : (int?)null;
            var maxMemBytes = node.TryGetProperty("maxmem", out var mm) ? mm.GetInt64() : 0;

            hosts.Add(new HostInfo(
                name, name, null, "Proxmox VE", maxCpu, maxMemBytes > 0 ? maxMemBytes / (1024 * 1024) : null,
                status == "online" ? "Online" : "Offline"));
        }
        return hosts;
    }

    public async Task<IReadOnlyList<VirtualMachineInfo>> GetVirtualMachinesAsync(ProviderConnectionContext ctx, CancellationToken ct = default)
    {
        var creds = DecryptCredentials(ctx);
        using var client = await CreateAuthenticatedClientAsync(creds, ct);
        var hosts = await GetHostsAsync(ctx, ct);
        var vms = new List<VirtualMachineInfo>();

        foreach (var h in hosts)
        {
            using var doc = await GetDataAsync(client, $"{creds.Endpoint.TrimEnd('/')}/api2/json/nodes/{Uri.EscapeDataString(h.ExternalId)}/qemu", ct);
            foreach (var vm in doc.RootElement.GetProperty("data").EnumerateArray())
            {
                var vmid = vm.GetProperty("vmid").GetInt32();
                var name = vm.TryGetProperty("name", out var n) ? n.GetString() ?? $"vm-{vmid}" : $"vm-{vmid}";
                var status = vm.TryGetProperty("status", out var st) ? st.GetString() ?? "stopped" : "stopped";
                var cpus = vm.TryGetProperty("cpus", out var c) ? c.GetInt32() : 1;
                var maxMem = vm.TryGetProperty("maxmem", out var m) ? m.GetInt64() / (1024 * 1024) : 1024;

                vms.Add(new VirtualMachineInfo(
                    $"{h.ExternalId}:{vmid}",
                    name,
                    status == "running" ? "Running" : "Stopped",
                    cpus,
                    maxMem,
                    "Proxmox QEMU",
                    null,
                    h.ExternalId,
                    h.ExternalId));
            }
        }
        return vms;
    }

    public async Task<VirtualMachineInfo?> GetVirtualMachineAsync(ProviderConnectionContext ctx, string id, CancellationToken ct = default)
    {
        var all = await GetVirtualMachinesAsync(ctx, ct);
        return all.FirstOrDefault(v => string.Equals(v.ExternalId, id, StringComparison.OrdinalIgnoreCase));
    }

    public Task StartVirtualMachineAsync(ProviderConnectionContext ctx, string id, CancellationToken ct = default)
        => PostStatusActionAsync(ctx, id, "start", ct);

    public Task StopVirtualMachineAsync(ProviderConnectionContext ctx, string id, CancellationToken ct = default)
        => PostStatusActionAsync(ctx, id, "shutdown", ct);

    public Task RestartVirtualMachineAsync(ProviderConnectionContext ctx, string id, CancellationToken ct = default)
        => PostStatusActionAsync(ctx, id, "reboot", ct);

    public async Task<IReadOnlyList<SnapshotInfo>> ListSnapshotsAsync(ProviderConnectionContext ctx, string vmId, CancellationToken ct = default)
    {
        var (node, vmid) = ParseVmId(vmId);
        var creds = DecryptCredentials(ctx);
        using var client = await CreateAuthenticatedClientAsync(creds, ct);
        using var doc = await GetDataAsync(client, $"{creds.Endpoint.TrimEnd('/')}/api2/json/nodes/{node}/qemu/{vmid}/snapshot", ct);

        return doc.RootElement.GetProperty("data").EnumerateArray()
            .Where(s => s.GetProperty("name").GetString() != "current")
            .Select(s => new SnapshotInfo(
                s.GetProperty("name").GetString() ?? "",
                s.GetProperty("name").GetString() ?? "",
                s.TryGetProperty("snaptime", out var st) ? DateTimeOffset.FromUnixTimeSeconds(st.GetInt64()).UtcDateTime : DateTime.UtcNow,
                s.TryGetProperty("parent", out var p) ? p.GetString() : null))
            .ToList();
    }

    public async Task<string> CreateSnapshotAsync(ProviderConnectionContext ctx, string vmId, string snapshotName, CancellationToken ct = default)
    {
        var (node, vmid) = ParseVmId(vmId);
        var creds = DecryptCredentials(ctx);
        using var client = await CreateAuthenticatedClientAsync(creds, ct);
        using var body = new FormUrlEncodedContent(new Dictionary<string, string> { ["snapname"] = snapshotName });
        using var res = await client.PostAsync($"{creds.Endpoint.TrimEnd('/')}/api2/json/nodes/{node}/qemu/{vmid}/snapshot", body, ct);
        res.EnsureSuccessStatusCode();
        return snapshotName;
    }

    public async Task RestoreSnapshotAsync(ProviderConnectionContext ctx, string vmId, string snapshotId, CancellationToken ct = default)
    {
        var (node, vmid) = ParseVmId(vmId);
        var creds = DecryptCredentials(ctx);
        using var client = await CreateAuthenticatedClientAsync(creds, ct);
        using var res = await client.PostAsync($"{creds.Endpoint.TrimEnd('/')}/api2/json/nodes/{node}/qemu/{vmid}/snapshot/{Uri.EscapeDataString(snapshotId)}/rollback", null, ct);
        res.EnsureSuccessStatusCode();
    }

    public async Task DeleteSnapshotAsync(ProviderConnectionContext ctx, string vmId, string snapshotId, CancellationToken ct = default)
    {
        var (node, vmid) = ParseVmId(vmId);
        var creds = DecryptCredentials(ctx);
        using var client = await CreateAuthenticatedClientAsync(creds, ct);
        using var res = await client.DeleteAsync($"{creds.Endpoint.TrimEnd('/')}/api2/json/nodes/{node}/qemu/{vmid}/snapshot/{Uri.EscapeDataString(snapshotId)}", ct);
        res.EnsureSuccessStatusCode();
    }

    public async Task<IReadOnlyList<VirtualNetworkInfo>> ListVirtualNetworksAsync(ProviderConnectionContext ctx, CancellationToken ct = default)
    {
        var creds = DecryptCredentials(ctx);
        using var client = await CreateAuthenticatedClientAsync(creds, ct);
        var hosts = await GetHostsAsync(ctx, ct);
        var nets = new List<VirtualNetworkInfo>();

        foreach (var h in hosts)
        {
            using var doc = await GetDataAsync(client, $"{creds.Endpoint.TrimEnd('/')}/api2/json/nodes/{h.ExternalId}/network", ct);
            foreach (var net in doc.RootElement.GetProperty("data").EnumerateArray())
            {
                var iface = net.GetProperty("iface").GetString() ?? "";
                var type = net.TryGetProperty("type", out var t) ? t.GetString() ?? "bridge" : "bridge";
                var cidr = net.TryGetProperty("cidr", out var c) ? c.GetString() : null;
                nets.Add(new VirtualNetworkInfo($"{h.ExternalId}:{iface}", iface, $"Proxmox {type}", cidr, h.ExternalId));
            }
        }
        return nets;
    }

    public async Task<IReadOnlyList<VirtualDiskInfo>> ListVirtualDisksAsync(ProviderConnectionContext ctx, CancellationToken ct = default)
    {
        var creds = DecryptCredentials(ctx);
        using var client = await CreateAuthenticatedClientAsync(creds, ct);
        var hosts = await GetHostsAsync(ctx, ct);
        var disks = new List<VirtualDiskInfo>();

        foreach (var h in hosts)
        {
            using var doc = await GetDataAsync(client, $"{creds.Endpoint.TrimEnd('/')}/api2/json/nodes/{h.ExternalId}/storage", ct);
            foreach (var st in doc.RootElement.GetProperty("data").EnumerateArray())
            {
                var name = st.GetProperty("storage").GetString() ?? "";
                var type = st.TryGetProperty("type", out var t) ? t.GetString() ?? "lvm" : "lvm";
                var total = st.TryGetProperty("total", out var tot) ? tot.GetInt64() : 0;
                disks.Add(new VirtualDiskInfo($"{h.ExternalId}:{name}", name, type, total, null, h.ExternalId));
            }
        }
        return disks;
    }

    private async Task PostStatusActionAsync(ProviderConnectionContext ctx, string id, string action, CancellationToken ct)
    {
        var (node, vmid) = ParseVmId(id);
        var creds = DecryptCredentials(ctx);
        using var client = await CreateAuthenticatedClientAsync(creds, ct);
        using var res = await client.PostAsync($"{creds.Endpoint.TrimEnd('/')}/api2/json/nodes/{node}/qemu/{vmid}/status/{action}", null, ct);
        res.EnsureSuccessStatusCode();
    }

    private async Task<HttpClient> CreateAuthenticatedClientAsync(ProxmoxCredentials creds, CancellationToken ct)
    {
        HttpClient client;
        if (customHandler is not null)
        {
            client = new HttpClient(customHandler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(20) };
        }
        else
        {
            var handler = new HttpClientHandler();
            if (creds.IgnoreTlsErrors)
                handler.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
            client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };
        }

        if (!string.IsNullOrWhiteSpace(creds.ApiTokenId) && !string.IsNullOrWhiteSpace(creds.ApiTokenSecret))
        {
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("PVEAPIToken", $"{creds.ApiTokenId}={creds.ApiTokenSecret}");
            return client;
        }

        if (!string.IsNullOrWhiteSpace(creds.Username) && !string.IsNullOrWhiteSpace(creds.Password))
        {
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["username"] = creds.Username,
                ["password"] = creds.Password
            });
            using var res = await client.PostAsync($"{creds.Endpoint.TrimEnd('/')}/api2/json/access/ticket", form, ct);
            res.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStreamAsync(ct));
            var data = doc.RootElement.GetProperty("data");
            var ticket = data.GetProperty("ticket").GetString();
            var csrf = data.GetProperty("CSRFPreventionToken").GetString();
            client.DefaultRequestHeaders.Add("Cookie", $"PVEAuthCookie={ticket}");
            if (!string.IsNullOrEmpty(csrf))
                client.DefaultRequestHeaders.Add("CSRFPreventionToken", csrf);
            return client;
        }

        throw new InvalidOperationException("Credenciales Proxmox incompletas.");
    }

    private static async Task<JsonDocument> GetDataAsync(HttpClient client, string url, CancellationToken ct)
    {
        using var res = await client.GetAsync(url, ct);
        res.EnsureSuccessStatusCode();
        return await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
    }

    private static (string Node, string VmId) ParseVmId(string id)
    {
        var parts = id.Split(':', 2);
        return parts.Length == 2 ? (parts[0], parts[1]) : throw new ArgumentException("ID Proxmox inválido (esperado node:vmid).");
    }

    private ProxmoxCredentials DecryptCredentials(ProviderConnectionContext ctx)
    {
        var json = secretProtector.Unprotect(ctx.EncryptedCredentialsJson);
        return JsonSerializer.Deserialize<ProxmoxCredentials>(json)
               ?? throw new InvalidOperationException("Credenciales Proxmox inválidas.");
    }
}
