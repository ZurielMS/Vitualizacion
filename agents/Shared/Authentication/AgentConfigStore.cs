using System.Text.Json;

namespace InfrastructureControlCenter.Agent.Shared.Authentication;

public sealed class AgentConfigState
{
    public string ServerUrl { get; set; } = string.Empty;
    public string AgentIdentifier { get; set; } = string.Empty;
    public string AgentSecret { get; set; } = string.Empty;
    public string Hostname { get; set; } = Environment.MachineName;
    public string? GroupName { get; set; }
    public int HeartbeatIntervalSeconds { get; set; } = 30;
    public int MetricsIntervalSeconds { get; set; } = 60;
}

public static class AgentConfigStore
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public static AgentConfigState? Load(string path)
    {
        if (!File.Exists(path)) return null;
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<AgentConfigState>(json, JsonOpts);
    }

    public static void Save(string path, AgentConfigState state)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        File.WriteAllText(path, JsonSerializer.Serialize(state, JsonOpts));
    }
}
