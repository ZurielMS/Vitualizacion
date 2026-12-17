using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using InfrastructureControlCenter.Domain.Connectors;

namespace InfrastructureControlCenter.Connectors.Docker;

public sealed record DockerContainerSummary(
    string Id,
    string Name,
    string Image,
    string State,
    string Status,
    string Ports,
    DateTime CreatedAtUtc);

public sealed record DockerImageSummary(
    string Id,
    string RepoTag,
    long SizeBytes,
    DateTime CreatedAtUtc);

public sealed record DockerNetworkSummary(string Id, string Name, string Driver, string Scope);
public sealed record DockerVolumeSummary(string Name, string Driver, string Mountpoint);

public sealed class DockerEngineClient
{
    public async Task<ConnectionTestResult> TestConnectionAsync(string endpoint, CancellationToken ct = default)
    {
        try
        {
            using var client = CreateHttpClient(endpoint, out var baseUrl);
            using var res = await client.GetAsync($"{baseUrl}/version", ct);
            if (!res.IsSuccessStatusCode)
                return new ConnectionTestResult(false, $"Docker API {(int)res.StatusCode}", DateTime.UtcNow);

            using var doc = JsonDocument.Parse(await res.Content.ReadAsStreamAsync(ct));
            var ver = doc.RootElement.TryGetProperty("Version", out var v) ? v.GetString() : "desconocida";
            return new ConnectionTestResult(true, $"Docker Engine v{ver} conectado.", DateTime.UtcNow);
        }
        catch (Exception ex)
        {
            return new ConnectionTestResult(false, $"Error conectando a Docker Engine: {ex.Message}", DateTime.UtcNow);
        }
    }

    public async Task<IReadOnlyList<DockerContainerSummary>> ListContainersAsync(string endpoint, CancellationToken ct = default)
    {
        using var client = CreateHttpClient(endpoint, out var baseUrl);
        using var res = await client.GetAsync($"{baseUrl}/containers/json?all=true", ct);
        res.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await res.Content.ReadAsStreamAsync(ct));
        var list = new List<DockerContainerSummary>();
        foreach (var el in doc.RootElement.EnumerateArray())
        {
            var id = el.GetProperty("Id").GetString() ?? "";
            var names = el.TryGetProperty("Names", out var nArr) && nArr.GetArrayLength() > 0
                ? nArr[0].GetString()?.TrimStart('/') ?? id[..Math.Min(12, id.Length)]
                : id[..Math.Min(12, id.Length)];
            var image = el.GetProperty("Image").GetString() ?? "";
            var state = el.GetProperty("State").GetString() ?? "";
            var status = el.GetProperty("Status").GetString() ?? "";
            var createdUnix = el.TryGetProperty("Created", out var cr) ? cr.GetInt64() : 0;

            var ports = new List<string>();
            if (el.TryGetProperty("Ports", out var pArr))
            {
                foreach (var p in pArr.EnumerateArray())
                {
                    var priv = p.TryGetProperty("PrivatePort", out var pr) ? pr.GetInt32() : 0;
                    var pub = p.TryGetProperty("PublicPort", out var pu) ? pu.GetInt32() : 0;
                    var type = p.TryGetProperty("Type", out var tp) ? tp.GetString() : "tcp";
                    ports.Add(pub > 0 ? $"{pub}->{priv}/{type}" : $"{priv}/{type}");
                }
            }

            list.Add(new DockerContainerSummary(
                id, names, image, state, status, string.Join(", ", ports),
                DateTimeOffset.FromUnixTimeSeconds(createdUnix).UtcDateTime));
        }

        return list;
    }

    public async Task<IReadOnlyList<DockerImageSummary>> ListImagesAsync(string endpoint, CancellationToken ct = default)
    {
        using var client = CreateHttpClient(endpoint, out var baseUrl);
        using var res = await client.GetAsync($"{baseUrl}/images/json", ct);
        res.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await res.Content.ReadAsStreamAsync(ct));
        var list = new List<DockerImageSummary>();
        foreach (var el in doc.RootElement.EnumerateArray())
        {
            var id = el.GetProperty("Id").GetString() ?? "";
            var tag = el.TryGetProperty("RepoTags", out var tags) && tags.GetArrayLength() > 0
                ? tags[0].GetString() ?? "<none>"
                : "<none>";
            var size = el.TryGetProperty("Size", out var s) ? s.GetInt64() : 0;
            var created = el.TryGetProperty("Created", out var c) ? c.GetInt64() : 0;
            list.Add(new DockerImageSummary(id, tag, size, DateTimeOffset.FromUnixTimeSeconds(created).UtcDateTime));
        }
        return list;
    }

    public async Task<IReadOnlyList<DockerNetworkSummary>> ListNetworksAsync(string endpoint, CancellationToken ct = default)
    {
        using var client = CreateHttpClient(endpoint, out var baseUrl);
        using var res = await client.GetAsync($"{baseUrl}/networks", ct);
        res.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await res.Content.ReadAsStreamAsync(ct));
        return doc.RootElement.EnumerateArray()
            .Select(el => new DockerNetworkSummary(
                el.GetProperty("Id").GetString() ?? "",
                el.GetProperty("Name").GetString() ?? "",
                el.GetProperty("Driver").GetString() ?? "",
                el.GetProperty("Scope").GetString() ?? ""))
            .ToList();
    }

    public async Task<IReadOnlyList<DockerVolumeSummary>> ListVolumesAsync(string endpoint, CancellationToken ct = default)
    {
        using var client = CreateHttpClient(endpoint, out var baseUrl);
        using var res = await client.GetAsync($"{baseUrl}/volumes", ct);
        res.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await res.Content.ReadAsStreamAsync(ct));
        if (!doc.RootElement.TryGetProperty("Volumes", out var vols) || vols.ValueKind != JsonValueKind.Array)
            return [];

        return vols.EnumerateArray()
            .Select(el => new DockerVolumeSummary(
                el.GetProperty("Name").GetString() ?? "",
                el.GetProperty("Driver").GetString() ?? "",
                el.GetProperty("Mountpoint").GetString() ?? ""))
            .ToList();
    }

    public async Task PerformContainerActionAsync(string endpoint, string containerId, string action, CancellationToken ct = default)
    {
        var act = action.ToLowerInvariant();
        if (act is not ("start" or "stop" or "restart"))
            throw new ArgumentException("Acción Docker inválida (start | stop | restart).");

        using var client = CreateHttpClient(endpoint, out var baseUrl);
        using var res = await client.PostAsync($"{baseUrl}/containers/{Uri.EscapeDataString(containerId)}/{act}", null, ct);
        if (!res.IsSuccessStatusCode)
        {
            var err = await res.Content.ReadAsStringAsync(ct);
            throw new InvalidOperationException($"Docker {act} falló ({(int)res.StatusCode}): {err}");
        }
    }

    public async Task<string> GetContainerLogsAsync(string endpoint, string containerId, int tail = 100, CancellationToken ct = default)
    {
        using var client = CreateHttpClient(endpoint, out var baseUrl);
        using var res = await client.GetAsync(
            $"{baseUrl}/containers/{Uri.EscapeDataString(containerId)}/logs?stdout=true&stderr=true&tail={Math.Clamp(tail, 10, 500)}",
            ct);
        res.EnsureSuccessStatusCode();
        var bytes = await res.Content.ReadAsByteArrayAsync(ct);
        return DecodeDockerLogStream(bytes);
    }

    private static string DecodeDockerLogStream(byte[] raw)
    {
        // Strip 8-byte Docker multiplexed frame headers when present
        var sb = new StringBuilder();
        var idx = 0;
        while (idx + 8 <= raw.Length && (raw[idx] is 1 or 2) && raw[idx + 1] == 0 && raw[idx + 2] == 0 && raw[idx + 3] == 0)
        {
            var len = (raw[idx + 4] << 24) | (raw[idx + 5] << 16) | (raw[idx + 6] << 8) | raw[idx + 7];
            idx += 8;
            if (len < 0 || idx + len > raw.Length) break;
            sb.Append(Encoding.UTF8.GetString(raw, idx, len));
            idx += len;
        }
        return sb.Length > 0 ? sb.ToString() : Encoding.UTF8.GetString(raw);
    }

    private static HttpClient CreateHttpClient(string endpoint, out string baseUrl)
    {
        var trimmed = endpoint.Trim();
        if (trimmed.StartsWith("unix://", StringComparison.OrdinalIgnoreCase))
        {
            var socketPath = trimmed["unix://".Length..];
            var handler = new SocketsHttpHandler
            {
                ConnectCallback = async (_, ct) =>
                {
                    var sock = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                    await sock.ConnectAsync(new UnixDomainSocketEndPoint(socketPath), ct);
                    return new NetworkStream(sock, ownsSocket: true);
                }
            };
            baseUrl = "http://localhost";
            return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };
        }

        baseUrl = trimmed.TrimEnd('/');
        return new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
    }
}
