using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using InfrastructureControlCenter.Application.Interfaces;
using InfrastructureControlCenter.Domain.Connectors;

namespace InfrastructureControlCenter.Connectors.VMware;

public sealed record VMwareCredentials(
    string Endpoint,
    string Username,
    string Password,
    bool IgnoreTlsErrors = false);

/// <summary>
/// Conector oficial para VMware vSphere / vCenter REST API (/api/session, /api/vcenter/*).
/// </summary>
public sealed class VMwareInfrastructureProvider(
    ISecretProtector secretProtector,
    HttpMessageHandler? customHandler = null)
    : IVirtualNetworkProvider, IVirtualStorageProvider
{
    public string ProviderCode => "vmware";
    public string DisplayName => "VMware ESXi / vSphere";

    public ProviderCapabilities Capabilities =>
        ProviderCapabilities.HostInventory |
        ProviderCapabilities.VirtualMachinesRead |
        ProviderCapabilities.VirtualMachinesLifecycle |
        ProviderCapabilities.VirtualNetworks |
        ProviderCapabilities.VirtualStorage;

    public async Task<ConnectionTestResult> TestConnectionAsync(ProviderConnectionContext ctx, CancellationToken ct = default)
    {
        try
        {
            var creds = DecryptCredentials(ctx);
            using var client = CreateClient(creds);
            var sessionId = await CreateSessionAsync(client, creds, ct);

            using var req = new HttpRequestMessage(HttpMethod.Get, $"{creds.Endpoint.TrimEnd('/')}/api/vcenter/host");
            req.Headers.Add("vmware-api-session-id", sessionId);
            using var res = await client.SendAsync(req, ct);
            res.EnsureSuccessStatusCode();

            using var doc = JsonDocument.Parse(await res.Content.ReadAsStreamAsync(ct));
            var count = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.GetArrayLength() : 0;
            return new ConnectionTestResult(true, $"Conectado a vSphere ({count} hosts ESXi).", DateTime.UtcNow);
        }
        catch (Exception ex)
        {
            return new ConnectionTestResult(false, $"Error VMware vSphere: {ex.Message}", DateTime.UtcNow);
        }
    }

    public async Task<IReadOnlyList<HostInfo>> GetHostsAsync(ProviderConnectionContext ctx, CancellationToken ct = default)
    {
        var creds = DecryptCredentials(ctx);
        using var client = CreateClient(creds);
        var sessionId = await CreateSessionAsync(client, creds, ct);

        using var doc = await GetJsonAsync(client, $"{creds.Endpoint.TrimEnd('/')}/api/vcenter/host", sessionId, ct);
        var hosts = new List<HostInfo>();
        foreach (var el in doc.RootElement.EnumerateArray())
        {
            var id = el.GetProperty("host").GetString() ?? "";
            var name = el.GetProperty("name").GetString() ?? id;
            var state = el.TryGetProperty("power_state", out var ps) ? ps.GetString() ?? "POWERED_ON" : "POWERED_ON";
            hosts.Add(new HostInfo(id, name, null, "VMware ESXi", null, null, state == "POWERED_ON" ? "Online" : "Offline"));
        }
        return hosts;
    }

    public async Task<IReadOnlyList<VirtualMachineInfo>> GetVirtualMachinesAsync(ProviderConnectionContext ctx, CancellationToken ct = default)
    {
        var creds = DecryptCredentials(ctx);
        using var client = CreateClient(creds);
        var sessionId = await CreateSessionAsync(client, creds, ct);

        using var doc = await GetJsonAsync(client, $"{creds.Endpoint.TrimEnd('/')}/api/vcenter/vm", sessionId, ct);
        var list = new List<VirtualMachineInfo>();
        foreach (var el in doc.RootElement.EnumerateArray())
        {
            var id = el.GetProperty("vm").GetString() ?? "";
            var name = el.GetProperty("name").GetString() ?? id;
            var power = el.TryGetProperty("power_state", out var ps) ? ps.GetString() ?? "POWERED_OFF" : "POWERED_OFF";
            var cpu = el.TryGetProperty("cpu_count", out var c) ? c.GetInt32() : 1;
            var mem = el.TryGetProperty("memory_size_MiB", out var m) ? m.GetInt64() : 1024;

            list.Add(new VirtualMachineInfo(
                id,
                name,
                power == "POWERED_ON" ? "Running" : power == "SUSPENDED" ? "Suspended" : "Stopped",
                cpu,
                mem,
                "VMware Guest",
                null));
        }
        return list;
    }

    public async Task<VirtualMachineInfo?> GetVirtualMachineAsync(ProviderConnectionContext ctx, string id, CancellationToken ct = default)
    {
        var all = await GetVirtualMachinesAsync(ctx, ct);
        return all.FirstOrDefault(v => string.Equals(v.ExternalId, id, StringComparison.OrdinalIgnoreCase));
    }

    public Task StartVirtualMachineAsync(ProviderConnectionContext ctx, string id, CancellationToken ct = default)
        => PostPowerActionAsync(ctx, id, "start", ct);

    public Task StopVirtualMachineAsync(ProviderConnectionContext ctx, string id, CancellationToken ct = default)
        => PostPowerActionAsync(ctx, id, "stop", ct);

    public Task RestartVirtualMachineAsync(ProviderConnectionContext ctx, string id, CancellationToken ct = default)
        => PostPowerActionAsync(ctx, id, "reset", ct);

    public async Task<IReadOnlyList<VirtualNetworkInfo>> ListVirtualNetworksAsync(ProviderConnectionContext ctx, CancellationToken ct = default)
    {
        var creds = DecryptCredentials(ctx);
        using var client = CreateClient(creds);
        var sessionId = await CreateSessionAsync(client, creds, ct);

        using var doc = await GetJsonAsync(client, $"{creds.Endpoint.TrimEnd('/')}/api/vcenter/network", sessionId, ct);
        return doc.RootElement.EnumerateArray()
            .Select(el => new VirtualNetworkInfo(
                el.GetProperty("network").GetString() ?? "",
                el.GetProperty("name").GetString() ?? "",
                "vSphere PortGroup",
                null,
                el.TryGetProperty("type", out var t) ? t.GetString() : null))
            .ToList();
    }

    public async Task<IReadOnlyList<VirtualDiskInfo>> ListVirtualDisksAsync(ProviderConnectionContext ctx, CancellationToken ct = default)
    {
        var creds = DecryptCredentials(ctx);
        using var client = CreateClient(creds);
        var sessionId = await CreateSessionAsync(client, creds, ct);

        using var doc = await GetJsonAsync(client, $"{creds.Endpoint.TrimEnd('/')}/api/vcenter/datastore", sessionId, ct);
        return doc.RootElement.EnumerateArray()
            .Select(el => new VirtualDiskInfo(
                el.GetProperty("datastore").GetString() ?? "",
                el.GetProperty("name").GetString() ?? "",
                el.TryGetProperty("type", out var t) ? t.GetString() ?? "VMFS" : "VMFS",
                el.TryGetProperty("capacity", out var cap) ? cap.GetInt64() : 0,
                null,
                "vSphere Datastore"))
            .ToList();
    }

    private async Task PostPowerActionAsync(ProviderConnectionContext ctx, string vmId, string action, CancellationToken ct)
    {
        var creds = DecryptCredentials(ctx);
        using var client = CreateClient(creds);
        var sessionId = await CreateSessionAsync(client, creds, ct);

        using var req = new HttpRequestMessage(HttpMethod.Post, $"{creds.Endpoint.TrimEnd('/')}/api/vcenter/vm/{Uri.EscapeDataString(vmId)}/power/{action}");
        req.Headers.Add("vmware-api-session-id", sessionId);
        using var res = await client.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode)
        {
            var err = await res.Content.ReadAsStringAsync(ct);
            throw new InvalidOperationException($"vSphere power {action} falló ({(int)res.StatusCode}): {err}");
        }
    }

    private static async Task<string> CreateSessionAsync(HttpClient client, VMwareCredentials creds, CancellationToken ct)
    {
        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{creds.Username}:{creds.Password}"));
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{creds.Endpoint.TrimEnd('/')}/api/session");
        req.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);

        using var res = await client.SendAsync(req, ct);
        res.EnsureSuccessStatusCode();
        var raw = (await res.Content.ReadAsStringAsync(ct)).Trim().Trim('"');
        return raw;
    }

    private static async Task<JsonDocument> GetJsonAsync(HttpClient client, string url, string sessionId, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Add("vmware-api-session-id", sessionId);
        using var res = await client.SendAsync(req, ct);
        res.EnsureSuccessStatusCode();
        return await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
    }

    private HttpClient CreateClient(VMwareCredentials creds)
    {
        if (customHandler is not null)
            return new HttpClient(customHandler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(20) };

        var handler = new HttpClientHandler();
        if (creds.IgnoreTlsErrors)
            handler.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
        return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };
    }

    private VMwareCredentials DecryptCredentials(ProviderConnectionContext ctx)
    {
        var json = secretProtector.Unprotect(ctx.EncryptedCredentialsJson);
        return JsonSerializer.Deserialize<VMwareCredentials>(json)
               ?? throw new InvalidOperationException("Credenciales VMware inválidas.");
    }
}
