using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using InfrastructureControlCenter.Application.Interfaces;
using InfrastructureControlCenter.Domain.Connectors;

namespace InfrastructureControlCenter.Connectors.Azure;

public sealed record AzureCredentials(
    string TenantId,
    string ClientId,
    string ClientSecret,
    string SubscriptionId,
    string? DefaultResourceGroup = null,
    string? AuthorityHost = null,
    string? ArmBaseUrl = null);

public sealed class AzureInfrastructureProvider(
    HttpClient httpClient,
    ISecretProtector secretProtector)
    : IVirtualizationProviderBridge
{
    public string ProviderCode => "azure";
    public string DisplayName => "Microsoft Azure (ARM + Entra ID)";

    public ProviderCapabilities Capabilities =>
        ProviderCapabilities.HostInventory |
        ProviderCapabilities.MetricsQuery |
        ProviderCapabilities.VirtualMachinesRead |
        ProviderCapabilities.VirtualMachinesLifecycle |
        ProviderCapabilities.VirtualMachinesCrud |
        ProviderCapabilities.VirtualNetworks |
        ProviderCapabilities.VirtualStorage;

    public async Task<ConnectionTestResult> TestConnectionAsync(ProviderConnectionContext ctx, CancellationToken ct = default)
    {
        try
        {
            var creds = DecryptCredentials(ctx);
            var token = await AcquireEntraTokenAsync(creds, ct);
            var armUrl = GetArmBaseUrl(creds);

            using var req = new HttpRequestMessage(HttpMethod.Get, $"{armUrl}/subscriptions/{creds.SubscriptionId}?api-version=2022-12-01");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var res = await httpClient.SendAsync(req, ct);

            if (!res.IsSuccessStatusCode)
            {
                var err = await res.Content.ReadAsStringAsync(ct);
                return new ConnectionTestResult(false, $"Azure ARM {(int)res.StatusCode}: {err}", DateTime.UtcNow);
            }

            using var doc = JsonDocument.Parse(await res.Content.ReadAsStreamAsync(ct));
            var subName = doc.RootElement.TryGetProperty("displayName", out var dn) ? dn.GetString() : creds.SubscriptionId;
            return new ConnectionTestResult(true, $"Conectado a suscripción Azure '{subName}'.", DateTime.UtcNow);
        }
        catch (Exception ex)
        {
            return new ConnectionTestResult(false, $"Error Azure Entra ID / ARM: {ex.Message}", DateTime.UtcNow);
        }
    }

    public async Task<IReadOnlyList<HostInfo>> GetHostsAsync(ProviderConnectionContext ctx, CancellationToken ct = default)
    {
        var creds = DecryptCredentials(ctx);
        var token = await AcquireEntraTokenAsync(creds, ct);
        var armUrl = GetArmBaseUrl(creds);

        using var doc = await SendArmGetAsync(token, $"{armUrl}/subscriptions/{creds.SubscriptionId}/resourcegroups?api-version=2022-09-01", ct);
        var hosts = new List<HostInfo>();

        if (doc.RootElement.TryGetProperty("value", out var groups))
        {
            foreach (var rg in groups.EnumerateArray())
            {
                var name = rg.GetProperty("name").GetString() ?? "";
                var location = rg.TryGetProperty("location", out var loc) ? loc.GetString() ?? "azure" : "azure";
                hosts.Add(new HostInfo(
                    $"azure-rg:{creds.SubscriptionId}:{name}",
                    $"Azure RG: {name} ({location})",
                    null,
                    "Azure Resource Manager",
                    null,
                    null,
                    "Online"));
            }
        }

        if (hosts.Count == 0)
        {
            hosts.Add(new HostInfo($"azure-sub:{creds.SubscriptionId}", $"Azure Subscription {creds.SubscriptionId}", null, "Azure ARM", null, null, "Online"));
        }

        return hosts;
    }

    public async Task<IReadOnlyList<VirtualMachineInfo>> GetVirtualMachinesAsync(ProviderConnectionContext ctx, CancellationToken ct = default)
    {
        var creds = DecryptCredentials(ctx);
        var token = await AcquireEntraTokenAsync(creds, ct);
        var armUrl = GetArmBaseUrl(creds);

        using var doc = await SendArmGetAsync(token, $"{armUrl}/subscriptions/{creds.SubscriptionId}/providers/Microsoft.Compute/virtualMachines?api-version=2024-07-01&statusOnly=false", ct);
        var vms = new List<VirtualMachineInfo>();

        if (!doc.RootElement.TryGetProperty("value", out var arr))
            return vms;

        foreach (var vm in arr.EnumerateArray())
        {
            var id = vm.GetProperty("id").GetString() ?? "";
            var name = vm.GetProperty("name").GetString() ?? "";
            var rg = ExtractResourceGroup(id);
            var props = vm.GetProperty("properties");

            var vmSize = props.TryGetProperty("hardwareProfile", out var hw) && hw.TryGetProperty("vmSize", out var sz)
                ? sz.GetString() ?? "Standard_B2s"
                : "Standard_B2s";

            var (cpus, memMb) = MapAzureVmSize(vmSize);

            var osType = props.TryGetProperty("storageProfile", out var sp) &&
                         sp.TryGetProperty("osDisk", out var od) &&
                         od.TryGetProperty("osType", out var ot)
                ? ot.GetString()
                : "Unknown";

            var powerState = await FetchInstancePowerStateAsync(token, armUrl, id, ct);

            vms.Add(new VirtualMachineInfo(
                id,
                name,
                powerState,
                cpus,
                memMb,
                $"{osType} ({vmSize})",
                null,
                rg,
                $"azure-rg:{creds.SubscriptionId}:{rg}"));
        }

        return vms;
    }

    public async Task<VirtualMachineInfo?> GetVirtualMachineAsync(ProviderConnectionContext ctx, string id, CancellationToken ct = default)
    {
        var all = await GetVirtualMachinesAsync(ctx, ct);
        return all.FirstOrDefault(v => string.Equals(v.ExternalId, id, StringComparison.OrdinalIgnoreCase));
    }

    public async Task StartVirtualMachineAsync(ProviderConnectionContext ctx, string id, CancellationToken ct = default)
        => await PostVmActionAsync(ctx, id, "start", ct);

    public async Task StopVirtualMachineAsync(ProviderConnectionContext ctx, string id, CancellationToken ct = default)
        => await PostVmActionAsync(ctx, id, "deallocate", ct);

    public async Task RestartVirtualMachineAsync(ProviderConnectionContext ctx, string id, CancellationToken ct = default)
        => await PostVmActionAsync(ctx, id, "restart", ct);

    public Task<string> CreateVirtualMachineAsync(ProviderConnectionContext ctx, CreateVmRequest request, CancellationToken ct = default)
    {
        return Task.FromException<string>(new NotSupportedException("La creación de VMs en Azure requiere plantilla completa de NIC/Subred/Imagen; utiliza una plantilla ARM o el módulo de aprovisionamiento."));
    }

    public async Task ResizeVirtualMachineAsync(ProviderConnectionContext ctx, string id, ResizeVmRequest request, CancellationToken ct = default)
    {
        var creds = DecryptCredentials(ctx);
        var token = await AcquireEntraTokenAsync(creds, ct);
        var armUrl = GetArmBaseUrl(creds);

        var targetSku = string.IsNullOrWhiteSpace(request.TargetSku)
            ? SelectSkuByResources(request.CpuCores, request.MemoryMb)
            : request.TargetSku;

        var body = JsonSerializer.Serialize(new
        {
            properties = new { hardwareProfile = new { vmSize = targetSku } }
        });

        using var req = new HttpRequestMessage(HttpMethod.Patch, $"{armUrl}{id}?api-version=2024-07-01")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var res = await httpClient.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode)
        {
            var err = await res.Content.ReadAsStringAsync(ct);
            throw new InvalidOperationException($"Azure resize falló ({(int)res.StatusCode}): {err}");
        }
    }

    public async Task DeleteVirtualMachineAsync(ProviderConnectionContext ctx, string id, bool deleteDisks, CancellationToken ct = default)
    {
        var creds = DecryptCredentials(ctx);
        var token = await AcquireEntraTokenAsync(creds, ct);
        var armUrl = GetArmBaseUrl(creds);

        using var req = new HttpRequestMessage(HttpMethod.Delete, $"{armUrl}{id}?api-version=2024-07-01");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var res = await httpClient.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode)
        {
            var err = await res.Content.ReadAsStringAsync(ct);
            throw new InvalidOperationException($"Azure delete falló ({(int)res.StatusCode}): {err}");
        }
    }

    public async Task<IReadOnlyList<VirtualDiskInfo>> ListVirtualDisksAsync(ProviderConnectionContext ctx, CancellationToken ct = default)
    {
        var creds = DecryptCredentials(ctx);
        var token = await AcquireEntraTokenAsync(creds, ct);
        var armUrl = GetArmBaseUrl(creds);

        using var doc = await SendArmGetAsync(token, $"{armUrl}/subscriptions/{creds.SubscriptionId}/providers/Microsoft.Compute/disks?api-version=2023-10-02", ct);
        var list = new List<VirtualDiskInfo>();

        if (!doc.RootElement.TryGetProperty("value", out var arr)) return list;
        foreach (var disk in arr.EnumerateArray())
        {
            var id = disk.GetProperty("id").GetString() ?? "";
            var name = disk.GetProperty("name").GetString() ?? "";
            var location = disk.TryGetProperty("location", out var l) ? l.GetString() : null;
            var props = disk.GetProperty("properties");
            var sizeGb = props.TryGetProperty("diskSizeGB", out var sg) ? sg.GetInt64() : 0;
            var managedBy = disk.TryGetProperty("managedBy", out var mb) ? mb.GetString() : null;
            var sku = disk.TryGetProperty("sku", out var sk) && sk.TryGetProperty("name", out var skn) ? skn.GetString() ?? "ManagedDisk" : "ManagedDisk";

            list.Add(new VirtualDiskInfo(id, name, sku, sizeGb * 1024L * 1024L * 1024L, managedBy, location));
        }

        return list;
    }

    public async Task<IReadOnlyList<VirtualNetworkInfo>> ListVirtualNetworksAsync(ProviderConnectionContext ctx, CancellationToken ct = default)
    {
        var creds = DecryptCredentials(ctx);
        var token = await AcquireEntraTokenAsync(creds, ct);
        var armUrl = GetArmBaseUrl(creds);

        using var doc = await SendArmGetAsync(token, $"{armUrl}/subscriptions/{creds.SubscriptionId}/providers/Microsoft.Network/virtualNetworks?api-version=2024-01-01", ct);
        var list = new List<VirtualNetworkInfo>();

        if (!doc.RootElement.TryGetProperty("value", out var arr)) return list;
        foreach (var vnet in arr.EnumerateArray())
        {
            var id = vnet.GetProperty("id").GetString() ?? "";
            var name = vnet.GetProperty("name").GetString() ?? "";
            var location = vnet.TryGetProperty("location", out var l) ? l.GetString() : null;
            var prefixes = new List<string>();
            if (vnet.GetProperty("properties").TryGetProperty("addressSpace", out var space) &&
                space.TryGetProperty("addressPrefixes", out var prefArr))
            {
                foreach (var p in prefArr.EnumerateArray())
                    if (p.GetString() is { } s) prefixes.Add(s);
            }

            list.Add(new VirtualNetworkInfo(id, name, "Azure VNet", string.Join(", ", prefixes), location));
        }

        return list;
    }

    private async Task PostVmActionAsync(ProviderConnectionContext ctx, string id, string action, CancellationToken ct)
    {
        var creds = DecryptCredentials(ctx);
        var token = await AcquireEntraTokenAsync(creds, ct);
        var armUrl = GetArmBaseUrl(creds);

        using var req = new HttpRequestMessage(HttpMethod.Post, $"{armUrl}{id}/{action}?api-version=2024-07-01");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var res = await httpClient.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode)
        {
            var err = await res.Content.ReadAsStringAsync(ct);
            throw new InvalidOperationException($"Azure {action} falló ({(int)res.StatusCode}): {err}");
        }
    }

    private async Task<string> FetchInstancePowerStateAsync(string token, string armUrl, string vmId, CancellationToken ct)
    {
        try
        {
            using var doc = await SendArmGetAsync(token, $"{armUrl}{vmId}/instanceView?api-version=2024-07-01", ct);
            if (doc.RootElement.TryGetProperty("statuses", out var statuses))
            {
                foreach (var st in statuses.EnumerateArray())
                {
                    var code = st.TryGetProperty("code", out var c) ? c.GetString() : null;
                    if (code is not null && code.StartsWith("PowerState/", StringComparison.OrdinalIgnoreCase))
                        return code["PowerState/".Length..];
                }
            }
        }
        catch { }
        return "Unknown";
    }

    private async Task<string> AcquireEntraTokenAsync(AzureCredentials creds, CancellationToken ct)
    {
        var authority = string.IsNullOrWhiteSpace(creds.AuthorityHost)
            ? "https://login.microsoftonline.com"
            : creds.AuthorityHost.TrimEnd('/');

        var tokenUrl = $"{authority}/{creds.TenantId}/oauth2/v2.0/token";
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = creds.ClientId,
            ["client_secret"] = creds.ClientSecret,
            ["scope"] = "https://management.azure.com/.default",
            ["grant_type"] = "client_credentials"
        });

        using var res = await httpClient.PostAsync(tokenUrl, content, ct);
        var raw = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode)
            throw new UnauthorizedAccessException($"Entra ID token error ({(int)res.StatusCode}): {raw}");

        using var doc = JsonDocument.Parse(raw);
        return doc.RootElement.GetProperty("access_token").GetString()
               ?? throw new UnauthorizedAccessException("Token de Entra ID vacío.");
    }

    private async Task<JsonDocument> SendArmGetAsync(string token, string url, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var res = await httpClient.SendAsync(req, ct);
        res.EnsureSuccessStatusCode();
        return await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
    }

    private AzureCredentials DecryptCredentials(ProviderConnectionContext ctx)
    {
        var json = secretProtector.Unprotect(ctx.EncryptedCredentialsJson);
        return JsonSerializer.Deserialize<AzureCredentials>(json)
               ?? throw new InvalidOperationException("Credenciales de Azure inválidas.");
    }

    private static string GetArmBaseUrl(AzureCredentials creds) =>
        string.IsNullOrWhiteSpace(creds.ArmBaseUrl) ? "https://management.azure.com" : creds.ArmBaseUrl.TrimEnd('/');

    private static string ExtractResourceGroup(string armId)
    {
        var parts = armId.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var idx = Array.FindIndex(parts, p => p.Equals("resourceGroups", StringComparison.OrdinalIgnoreCase));
        return idx >= 0 && idx + 1 < parts.Length ? parts[idx + 1] : "default";
    }

    private static (int Cpu, long MemMb) MapAzureVmSize(string sku) => sku switch
    {
        "Standard_B1s" => (1, 1024),
        "Standard_B2s" => (2, 4096),
        "Standard_B2ms" => (2, 8192),
        "Standard_D2s_v5" or "Standard_D2s_v3" => (2, 8192),
        "Standard_D4s_v5" or "Standard_D4s_v3" => (4, 16384),
        "Standard_D8s_v5" or "Standard_D8s_v3" => (8, 32768),
        _ => (2, 4096)
    };

    private static string SelectSkuByResources(int cpus, long memMb) => (cpus, memMb) switch
    {
        (<= 1, <= 2048) => "Standard_B1s",
        (<= 2, <= 4096) => "Standard_B2s",
        (<= 2, _) => "Standard_D2s_v5",
        (<= 4, _) => "Standard_D4s_v5",
        _ => "Standard_D8s_v5"
    };
}

public interface IVirtualizationProviderBridge
    : IVirtualMachineLifecycleCrudProvider, IVirtualNetworkProvider, IVirtualStorageProvider;
