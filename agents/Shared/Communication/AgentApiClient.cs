using System.Net.Http.Json;
using System.Security.Cryptography;
using InfrastructureControlCenter.Agent.Shared.Authentication;
using InfrastructureControlCenter.Agent.Shared.Inventory;

namespace InfrastructureControlCenter.Agent.Shared.Communication;

public sealed class AgentApiClient(HttpClient http)
{
    public const string AgentVersion = "1.0.0";

    public static string NormalizeServerUrl(string serverUrl)
    {
        var trimmed = serverUrl.Trim().TrimEnd('/');
        if (!trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = $"http://{trimmed}";
        }
        return trimmed;
    }

    public async Task<AgentEnrollResponse> EnrollAsync(
        string serverUrl,
        AgentEnrollRequest request,
        CancellationToken ct = default)
    {
        var url = $"{NormalizeServerUrl(serverUrl)}/api/v1/agents/enroll";
        using var res = await http.PostAsJsonAsync(url, request, ct);
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<AgentEnrollResponse>(ct))
               ?? throw new InvalidOperationException("Respuesta de enrollment vacía.");
    }

    public async Task<AgentHeartbeatResponse?> SendHeartbeatWithRetryAsync(
        AgentConfigState config,
        AgentHeartbeatRequest request,
        CancellationToken ct = default)
    {
        return await ExecuteWithBackoffAsync(async token =>
        {
            var url = $"{NormalizeServerUrl(config.ServerUrl)}/api/v1/agents/heartbeat";
            using var msg = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = JsonContent.Create(request)
            };
            msg.Headers.Add("X-Agent-Id", config.AgentIdentifier);
            msg.Headers.Add("X-Agent-Secret", config.AgentSecret);

            using var res = await http.SendAsync(msg, token);
            res.EnsureSuccessStatusCode();
            return await res.Content.ReadFromJsonAsync<AgentHeartbeatResponse>(token);
        }, ct);
    }

    public async Task<bool> SendInventoryWithRetryAsync(
        AgentConfigState config,
        AgentInventoryPayload payload,
        CancellationToken ct = default)
    {
        var ok = await ExecuteWithBackoffAsync(async token =>
        {
            var url = $"{NormalizeServerUrl(config.ServerUrl)}/api/v1/agents/inventory";
            using var msg = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = JsonContent.Create(payload)
            };
            msg.Headers.Add("X-Agent-Id", config.AgentIdentifier);
            msg.Headers.Add("X-Agent-Secret", config.AgentSecret);

            using var res = await http.SendAsync(msg, token);
            res.EnsureSuccessStatusCode();
            return true;
        }, ct);

        return ok;
    }

    public static bool VerifyFileSha256(string filePath, string expectedHex)
    {
        using var stream = File.OpenRead(filePath);
        var actual = Convert.ToHexStringLower(SHA256.HashData(stream));
        return string.Equals(actual, expectedHex.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<T?> ExecuteWithBackoffAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken ct)
    {
        var delays = new[] { 1, 3, 7 };
        for (var attempt = 0; attempt <= delays.Length; attempt++)
        {
            try
            {
                return await action(ct);
            }
            catch (Exception) when (attempt < delays.Length && !ct.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(delays[attempt]), ct);
            }
        }
        return default;
    }
}
