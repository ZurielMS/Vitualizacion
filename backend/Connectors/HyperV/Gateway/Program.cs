using System.Net.Http.Json;
using System.Runtime.Versioning;
using InfrastructureControlCenter.Connectors.HyperV;
using InfrastructureControlCenter.Connectors.HyperV.Gateway;

[assembly: SupportedOSPlatform("windows")]

var serverUrl = GetArg(args, "--server") ?? Environment.GetEnvironmentVariable("ICC_SERVER_URL")
    ?? throw new ArgumentException("--server es obligatorio");
var gatewayId = GetArg(args, "--gateway-id") ?? Environment.GetEnvironmentVariable("ICC_HYPERV_GATEWAY_ID")
    ?? throw new ArgumentException("--gateway-id es obligatorio");
var token = GetArg(args, "--token") ?? Environment.GetEnvironmentVariable("ICC_HYPERV_GATEWAY_TOKEN")
    ?? throw new ArgumentException("--token es obligatorio");

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(o => o.ServiceName = "InfrastructureControlHyperVGateway");
builder.Services.AddSingleton(new HttpClient { Timeout = TimeSpan.FromSeconds(20) });
builder.Services.AddHostedService(sp => new HyperVGatewayWorker(
    sp.GetRequiredService<HttpClient>(),
    sp.GetRequiredService<ILogger<HyperVGatewayWorker>>(),
    serverUrl.TrimEnd('/'),
    gatewayId,
    token));

await builder.Build().RunAsync();

static string? GetArg(string[] args, string flag)
{
    var idx = Array.IndexOf(args, flag);
    return idx >= 0 && idx + 1 < args.Length ? args[idx + 1] : null;
}

public sealed class HyperVGatewayWorker(
    HttpClient http,
    ILogger<HyperVGatewayWorker> logger,
    string serverUrl,
    string gatewayId,
    string token) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var lastSync = DateTime.MinValue;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if ((DateTime.UtcNow - lastSync).TotalSeconds >= 30)
                {
                    var snapshot = HyperVLocalExecutor.CollectSnapshot(gatewayId);
                    using var syncReq = new HttpRequestMessage(HttpMethod.Post, $"{serverUrl}/api/v1/gateways/hyperv/sync")
                    {
                        Content = JsonContent.Create(snapshot)
                    };
                    syncReq.Headers.Add("X-Gateway-Id", gatewayId);
                    syncReq.Headers.Add("X-Gateway-Token", token);

                    using var syncRes = await http.SendAsync(syncReq, stoppingToken);
                    if (syncRes.IsSuccessStatusCode)
                        lastSync = DateTime.UtcNow;
                }

                using var pollReq = new HttpRequestMessage(HttpMethod.Post, $"{serverUrl}/api/v1/gateways/hyperv/commands/poll");
                pollReq.Headers.Add("X-Gateway-Id", gatewayId);
                pollReq.Headers.Add("X-Gateway-Token", token);

                using var pollRes = await http.SendAsync(pollReq, stoppingToken);
                if (pollRes.IsSuccessStatusCode)
                {
                    var commands = await pollRes.Content.ReadFromJsonAsync<List<HyperVGatewayCommandDto>>(stoppingToken) ?? [];
                    foreach (var cmd in commands)
                    {
                        var result = HyperVLocalExecutor.ExecuteCommand(cmd);
                        using var resReq = new HttpRequestMessage(HttpMethod.Post, $"{serverUrl}/api/v1/gateways/hyperv/commands/{cmd.OperationId}/result")
                        {
                            Content = JsonContent.Create(result)
                        };
                        resReq.Headers.Add("X-Gateway-Id", gatewayId);
                        resReq.Headers.Add("X-Gateway-Token", token);
                        await http.SendAsync(resReq, stoppingToken);
                    }
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Error en ciclo del Gateway Hyper-V.");
            }

            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        }
    }
}
