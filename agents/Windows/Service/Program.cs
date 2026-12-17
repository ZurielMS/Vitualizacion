using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using InfrastructureControlCenter.Agent.Shared.Authentication;
using InfrastructureControlCenter.Agent.Shared.Communication;
using InfrastructureControlCenter.Agent.Shared.Inventory;
using InfrastructureControlCenter.Agent.Windows.Collector;

[assembly: SupportedOSPlatform("windows")]

var defaultConfigPath = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
    "InfrastructureControlAgent",
    "credentials.json");

if (args.Contains("--version"))
{
    Console.WriteLine($"InfrastructureControlAgent {AgentApiClient.AgentVersion}");
    return;
}

if (args.Length > 0 && args[0] == "enroll")
{
    var server = GetArg(args, "--server") ?? throw new ArgumentException("--server obligatorio");
    var token = GetArg(args, "--token") ?? throw new ArgumentException("--token obligatorio");
    var name = GetArg(args, "--name") ?? Environment.MachineName;
    var group = GetArg(args, "--group");
    var interval = int.TryParse(GetArg(args, "--interval"), out var i) ? i : 60;
    var configPath = GetArg(args, "--config") ?? defaultConfigPath;

    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
    var client = new AgentApiClient(http);
    var arch = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64";

    var enrolled = await client.EnrollAsync(server, new AgentEnrollRequest(
        token, name, "windows", arch, AgentApiClient.AgentVersion, null, group, interval));

    var state = new AgentConfigState
    {
        ServerUrl = server,
        AgentIdentifier = enrolled.AgentIdentifier,
        AgentSecret = enrolled.AgentSecret,
        Hostname = name,
        GroupName = group,
        HeartbeatIntervalSeconds = enrolled.HeartbeatIntervalSeconds,
        MetricsIntervalSeconds = enrolled.MetricsIntervalSeconds
    };

    AgentConfigStore.Save(configPath, state);
    var inv = WindowsSystemCollector.CollectFullInventory(state.AgentIdentifier, state.Hostname);
    await client.SendInventoryWithRetryAsync(state, inv);
    Console.WriteLine($"Agente Windows registrado correctamente ({enrolled.AgentIdentifier}).");
    return;
}

var cfgFile = GetArg(args, "--config") ?? defaultConfigPath;
var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(o => o.ServiceName = "InfrastructureControlAgent");
builder.Services.AddSingleton(new HttpClient { Timeout = TimeSpan.FromSeconds(15) });
builder.Services.AddSingleton<AgentApiClient>();
builder.Services.AddHostedService(sp => new WindowsAgentWorker(
    sp.GetRequiredService<AgentApiClient>(),
    sp.GetRequiredService<ILogger<WindowsAgentWorker>>(),
    cfgFile));

await builder.Build().RunAsync();

static string? GetArg(string[] args, string flag)
{
    var idx = Array.IndexOf(args, flag);
    return idx >= 0 && idx + 1 < args.Length ? args[idx + 1] : null;
}

public sealed class WindowsAgentWorker(
    AgentApiClient client,
    ILogger<WindowsAgentWorker> logger,
    string configPath) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var config = AgentConfigStore.Load(configPath);
        if (config is null)
        {
            logger.LogError("Archivo de credenciales no encontrado en {Path}. Ejecuta 'InfrastructureControlAgent.exe enroll' primero.", configPath);
            return;
        }

        var lastInventoryAt = DateTime.MinValue;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var (cpu, ram, disk, uptime) = WindowsSystemCollector.CollectQuickMetrics();
                var hb = await client.SendHeartbeatWithRetryAsync(config, new AgentHeartbeatRequest(
                    config.AgentIdentifier, AgentApiClient.AgentVersion, null, cpu, ram, disk, uptime, null), stoppingToken);

                if (hb is not null)
                {
                    config.HeartbeatIntervalSeconds = hb.HeartbeatIntervalSeconds;
                    config.MetricsIntervalSeconds = hb.MetricsIntervalSeconds;
                }

                if ((DateTime.UtcNow - lastInventoryAt).TotalMinutes >= 15)
                {
                    var inv = WindowsSystemCollector.CollectFullInventory(config.AgentIdentifier, config.Hostname);
                    if (await client.SendInventoryWithRetryAsync(config, inv, stoppingToken))
                        lastInventoryAt = DateTime.UtcNow;
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Error en ciclo de monitoreo del agente Windows.");
            }

            await Task.Delay(TimeSpan.FromSeconds(Math.Max(15, config.HeartbeatIntervalSeconds)), stoppingToken);
        }
    }
}
