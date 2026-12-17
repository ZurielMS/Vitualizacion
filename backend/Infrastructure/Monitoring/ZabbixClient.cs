using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using InfrastructureControlCenter.Application.DTOs.Monitoring;
using InfrastructureControlCenter.Application.Interfaces;
using InfrastructureControlCenter.Domain.Enums;

namespace InfrastructureControlCenter.Infrastructure.Monitoring;

public sealed class ZabbixClient(HttpClient httpClient) : IZabbixClient
{
    public async Task<MonitoringEngineStatusDto> CheckConnectionAsync(
        string endpoint,
        string? username,
        string? secretOrToken,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(endpoint))
            return new MonitoringEngineStatusDto("Zabbix", false, false, "", "Endpoint no configurado", 0, DateTime.UtcNow);

        var url = NormalizeApiUrl(endpoint);
        try
        {
            var versionRes = await CallRpcAsync(url, "apiinfo.version", new { }, null, ct);
            var version = versionRes.GetString() ?? "desconocida";

            if (string.IsNullOrWhiteSpace(secretOrToken))
            {
                return new MonitoringEngineStatusDto(
                    "Zabbix", true, true, url,
                    $"API Zabbix {version} accesible (sin credenciales para consultar hosts)", 0, DateTime.UtcNow);
            }

            var hosts = await GetHostsAsync(endpoint, username, secretOrToken, ct);
            return new MonitoringEngineStatusDto(
                "Zabbix", true, true, url,
                $"Conectado a Zabbix {version} ({hosts.Count} hosts)", hosts.Count, DateTime.UtcNow);
        }
        catch (Exception ex)
        {
            return new MonitoringEngineStatusDto("Zabbix", true, false, url, $"Error de conexión: {ex.Message}", 0, DateTime.UtcNow);
        }
    }

    public async Task<IReadOnlyList<ZabbixHostSummaryDto>> GetHostsAsync(
        string endpoint,
        string? username,
        string? secretOrToken,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(endpoint) || string.IsNullOrWhiteSpace(secretOrToken))
            return [];

        var url = NormalizeApiUrl(endpoint);
        var authToken = await ResolveAuthTokenAsync(url, username, secretOrToken, ct);
        if (string.IsNullOrEmpty(authToken)) return [];

        var result = await CallRpcAsync(url, "host.get", new
        {
            output = new[] { "hostid", "host", "name", "status", "available" }
        }, authToken, ct);

        var list = new List<ZabbixHostSummaryDto>();
        foreach (var item in result.EnumerateArray())
        {
            list.Add(new ZabbixHostSummaryDto(
                item.GetProperty("hostid").GetString() ?? "",
                item.GetProperty("host").GetString() ?? "",
                item.GetProperty("name").GetString() ?? "",
                item.TryGetProperty("status", out var st) && st.GetString() == "0" ? "Monitored" : "Disabled",
                item.TryGetProperty("available", out var av) ? av.GetString() ?? "0" : "0"));
        }
        return list;
    }

    public async Task<IReadOnlyList<AlertDto>> GetActiveTriggersAsync(
        string endpoint,
        string? username,
        string? secretOrToken,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(endpoint) || string.IsNullOrWhiteSpace(secretOrToken))
            return [];

        var url = NormalizeApiUrl(endpoint);
        var authToken = await ResolveAuthTokenAsync(url, username, secretOrToken, ct);
        if (string.IsNullOrEmpty(authToken)) return [];

        var result = await CallRpcAsync(url, "trigger.get", new
        {
            only_true = true,
            active = true,
            output = new[] { "triggerid", "description", "priority", "lastchange" },
            selectHosts = new[] { "hostid", "name" }
        }, authToken, ct);

        var alerts = new List<AlertDto>();
        foreach (var item in result.EnumerateArray())
        {
            var triggerId = item.GetProperty("triggerid").GetString() ?? "";
            var desc = item.GetProperty("description").GetString() ?? "Trigger Zabbix";
            var priorityStr = item.TryGetProperty("priority", out var pr) ? pr.GetString() : "2";
            var hostName = item.TryGetProperty("hosts", out var hosts) && hosts.GetArrayLength() > 0
                ? hosts[0].GetProperty("name").GetString()
                : null;

            alerts.Add(new AlertDto(
                Guid.Empty,
                null,
                hostName,
                "Zabbix",
                $"ZBX-{triggerId}",
                desc,
                MapZabbixPriority(priorityStr),
                AlertStatus.Active,
                DateTime.UtcNow,
                null,
                null));
        }

        return alerts;
    }

    private async Task<string?> ResolveAuthTokenAsync(string url, string? username, string secretOrToken, CancellationToken ct)
    {
        // If username is empty, treat secretOrToken as a Zabbix API Token directly
        if (string.IsNullOrWhiteSpace(username))
            return secretOrToken;

        var res = await CallRpcAsync(url, "user.login", new { username, password = secretOrToken }, null, ct);
        return res.GetString();
    }

    private async Task<JsonElement> CallRpcAsync(string url, string method, object @params, string? authToken, CancellationToken ct)
    {
        var payload = new Dictionary<string, object?>
        {
            ["jsonrpc"] = "2.0",
            ["method"] = method,
            ["params"] = @params,
            ["id"] = 1
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };

        if (!string.IsNullOrEmpty(authToken))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authToken);

        using var res = await httpClient.SendAsync(req, ct);
        res.EnsureSuccessStatusCode();

        using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        if (doc.RootElement.TryGetProperty("error", out var error))
            throw new InvalidOperationException(error.GetProperty("data").GetString() ?? error.GetProperty("message").GetString() ?? "Zabbix RPC error");

        return doc.RootElement.GetProperty("result").Clone();
    }

    private static string NormalizeApiUrl(string endpoint)
    {
        var trimmed = endpoint.Trim().TrimEnd('/');
        return trimmed.EndsWith("api_jsonrpc.php", StringComparison.OrdinalIgnoreCase)
            ? trimmed
            : $"{trimmed}/api_jsonrpc.php";
    }

    private static AlertSeverity MapZabbixPriority(string? priority) => priority switch
    {
        "5" => AlertSeverity.Critical,
        "4" => AlertSeverity.High,
        "3" => AlertSeverity.Medium,
        "2" => AlertSeverity.Low,
        _ => AlertSeverity.Info
    };
}
