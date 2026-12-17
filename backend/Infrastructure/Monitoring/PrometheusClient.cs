using System.Globalization;
using System.Text.Json;
using InfrastructureControlCenter.Application.DTOs.Monitoring;
using InfrastructureControlCenter.Application.Interfaces;

namespace InfrastructureControlCenter.Infrastructure.Monitoring;

public sealed class PrometheusClient(HttpClient httpClient) : IPrometheusClient
{
    public async Task<MonitoringEngineStatusDto> CheckHealthAsync(string endpoint, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(endpoint))
            return new MonitoringEngineStatusDto("Prometheus", false, false, "", "Endpoint no configurado", 0, DateTime.UtcNow);

        var baseUri = endpoint.TrimEnd('/');
        try
        {
            var targets = await GetTargetsAsync(baseUri, ct);
            var upCount = targets.Count(t => string.Equals(t.Health, "up", StringComparison.OrdinalIgnoreCase));
            return new MonitoringEngineStatusDto(
                "Prometheus",
                true,
                true,
                baseUri,
                $"Conectado ({upCount}/{targets.Count} targets activos)",
                targets.Count,
                DateTime.UtcNow);
        }
        catch (Exception ex)
        {
            return new MonitoringEngineStatusDto("Prometheus", true, false, baseUri, $"Error de conexión: {ex.Message}", 0, DateTime.UtcNow);
        }
    }

    public async Task<double?> QueryScalarAsync(string endpoint, string promQl, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(endpoint)) return null;
        var url = $"{endpoint.TrimEnd('/')}/api/v1/query?query={Uri.EscapeDataString(promQl)}";
        using var res = await httpClient.GetAsync(url, ct);
        if (!res.IsSuccessStatusCode) return null;

        using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        if (!doc.RootElement.TryGetProperty("data", out var data) ||
            !data.TryGetProperty("result", out var result) ||
            result.GetArrayLength() == 0)
            return null;

        var first = result[0];
        if (!first.TryGetProperty("value", out var valueArr) || valueArr.GetArrayLength() < 2)
            return null;

        var raw = valueArr[1].GetString();
        return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
            ? Math.Round(parsed, 2)
            : null;
    }

    public async Task<IReadOnlyList<TimeSeriesPointDto>> QueryRangeAsync(
        string endpoint,
        string promQl,
        TimeSpan window,
        string step = "5m",
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(endpoint)) return [];

        var end = DateTimeOffset.UtcNow;
        var start = end.Subtract(window);
        var url = $"{endpoint.TrimEnd('/')}/api/v1/query_range?query={Uri.EscapeDataString(promQl)}&start={start.ToUnixTimeSeconds()}&end={end.ToUnixTimeSeconds()}&step={Uri.EscapeDataString(step)}";

        using var res = await httpClient.GetAsync(url, ct);
        if (!res.IsSuccessStatusCode) return [];

        using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        if (!doc.RootElement.TryGetProperty("data", out var data) ||
            !data.TryGetProperty("result", out var result) ||
            result.GetArrayLength() == 0)
            return [];

        var values = result[0].GetProperty("values");
        var points = new List<TimeSeriesPointDto>(values.GetArrayLength());
        foreach (var pair in values.EnumerateArray())
        {
            if (pair.GetArrayLength() < 2) continue;
            var ts = pair[0].GetDouble();
            var rawVal = pair[1].GetString();
            if (double.TryParse(rawVal, NumberStyles.Float, CultureInfo.InvariantCulture, out var val) && !double.IsNaN(val))
            {
                var iso = DateTimeOffset.FromUnixTimeSeconds((long)ts).UtcDateTime.ToString("HH:mm");
                points.Add(new TimeSeriesPointDto(iso, Math.Round(val, 2)));
            }
        }
        return points;
    }

    public async Task<IReadOnlyList<PrometheusTargetDto>> GetTargetsAsync(string endpoint, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(endpoint)) return [];
        var url = $"{endpoint.TrimEnd('/')}/api/v1/targets";
        using var res = await httpClient.GetAsync(url, ct);
        res.EnsureSuccessStatusCode();

        using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        var targets = new List<PrometheusTargetDto>();

        if (!doc.RootElement.TryGetProperty("data", out var data) ||
            !data.TryGetProperty("activeTargets", out var active))
            return targets;

        foreach (var item in active.EnumerateArray())
        {
            var labels = item.TryGetProperty("labels", out var lbl) ? lbl : default;
            var job = labels.ValueKind == JsonValueKind.Object && labels.TryGetProperty("job", out var j) ? j.GetString() ?? "unknown" : "unknown";
            var instance = labels.ValueKind == JsonValueKind.Object && labels.TryGetProperty("instance", out var inst) ? inst.GetString() ?? "" : "";
            var health = item.TryGetProperty("health", out var h) ? h.GetString() ?? "unknown" : "unknown";
            var lastError = item.TryGetProperty("lastError", out var le) ? le.GetString() : null;
            targets.Add(new PrometheusTargetDto(job, instance, health, string.IsNullOrWhiteSpace(lastError) ? null : lastError));
        }

        return targets;
    }
}
