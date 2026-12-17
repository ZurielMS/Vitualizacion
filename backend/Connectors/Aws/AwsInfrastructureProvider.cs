using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using InfrastructureControlCenter.Application.Interfaces;
using InfrastructureControlCenter.Domain.Connectors;

namespace InfrastructureControlCenter.Connectors.Aws;

public sealed record AwsCredentials(
    string AccessKeyId,
    string SecretAccessKey,
    string Region = "us-east-1",
    string? CustomEndpoint = null,
    string? SessionToken = null);

/// <summary>
/// Conector oficial para Amazon Web Services (EC2 Query API con firma AWS Signature V4).
/// </summary>
public sealed class AwsInfrastructureProvider(
    ISecretProtector secretProtector,
    HttpMessageHandler? customHandler = null)
    : IVirtualNetworkProvider, IVirtualStorageProvider
{
    private const string Ec2Version = "2016-11-15";

    public string ProviderCode => "aws";
    public string DisplayName => "Amazon Web Services (EC2)";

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
            var doc = await CallEc2Async(creds, "DescribeRegions", [], ct);
            var ns = doc.Root?.Name.Namespace ?? XNamespace.None;
            var regions = doc.Descendants(ns + "regionInfo").Descendants(ns + "item").Count();
            return new ConnectionTestResult(true, $"Conectado a AWS EC2 ({creds.Region}, {regions} regiones visibles).", DateTime.UtcNow);
        }
        catch (Exception ex)
        {
            return new ConnectionTestResult(false, $"Error AWS EC2: {ex.Message}", DateTime.UtcNow);
        }
    }

    public async Task<IReadOnlyList<HostInfo>> GetHostsAsync(ProviderConnectionContext ctx, CancellationToken ct = default)
    {
        var creds = DecryptCredentials(ctx);
        var doc = await CallEc2Async(creds, "DescribeAvailabilityZones", [], ct);
        var ns = doc.Root?.Name.Namespace ?? XNamespace.None;
        var azCount = doc.Descendants(ns + "availabilityZoneInfo").Descendants(ns + "item").Count();

        return
        [
            new HostInfo(
                ExternalId: $"aws-ec2-{creds.Region}",
                Hostname: $"aws-{creds.Region}",
                IpAddress: null,
                OperatingSystem: $"AWS EC2 ({azCount} AZs)",
                CpuCores: null,
                TotalMemoryMb: null,
                Status: "Online")
        ];
    }

    public async Task<IReadOnlyList<VirtualMachineInfo>> GetVirtualMachinesAsync(ProviderConnectionContext ctx, CancellationToken ct = default)
    {
        var creds = DecryptCredentials(ctx);
        var doc = await CallEc2Async(creds, "DescribeInstances", [], ct);
        var ns = doc.Root?.Name.Namespace ?? XNamespace.None;

        var list = new List<VirtualMachineInfo>();
        foreach (var inst in doc.Descendants(ns + "instancesSet").Elements(ns + "item"))
        {
            var instanceId = inst.Element(ns + "instanceId")?.Value;
            if (string.IsNullOrWhiteSpace(instanceId)) continue;

            var nameTag = inst.Element(ns + "tagSet")?
                .Elements(ns + "item")
                .FirstOrDefault(t => string.Equals(t.Element(ns + "key")?.Value, "Name", StringComparison.OrdinalIgnoreCase))
                ?.Element(ns + "value")?.Value;

            var rawState = inst.Element(ns + "instanceState")?.Element(ns + "name")?.Value ?? "unknown";
            var instanceType = inst.Element(ns + "instanceType")?.Value ?? "t3.micro";
            var (cpu, memMb) = EstimateInstanceResources(instanceType);

            var ip = inst.Element(ns + "publicIpAddress")?.Value
                  ?? inst.Element(ns + "privateIpAddress")?.Value;
            var az = inst.Element(ns + "placement")?.Element(ns + "availabilityZone")?.Value ?? creds.Region;
            var platform = inst.Element(ns + "platformDetails")?.Value
                        ?? inst.Element(ns + "platform")?.Value
                        ?? "Linux/UNIX";

            list.Add(new VirtualMachineInfo(
                ExternalId: instanceId,
                Name: string.IsNullOrWhiteSpace(nameTag) ? instanceId : nameTag,
                PowerState: MapState(rawState),
                CpuCores: cpu,
                MemoryMb: memMb,
                OsName: $"{platform} ({instanceType})",
                IpAddress: ip,
                ResourceGroup: az,
                HostExternalId: $"aws-ec2-{creds.Region}"));
        }

        return list;
    }

    public async Task<VirtualMachineInfo?> GetVirtualMachineAsync(ProviderConnectionContext ctx, string id, CancellationToken ct = default)
    {
        var all = await GetVirtualMachinesAsync(ctx, ct);
        return all.FirstOrDefault(v => string.Equals(v.ExternalId, id, StringComparison.OrdinalIgnoreCase));
    }

    public async Task StartVirtualMachineAsync(ProviderConnectionContext ctx, string id, CancellationToken ct = default)
        => await CallEc2Async(DecryptCredentials(ctx), "StartInstances", [new("InstanceId.1", id)], ct);

    public async Task StopVirtualMachineAsync(ProviderConnectionContext ctx, string id, CancellationToken ct = default)
        => await CallEc2Async(DecryptCredentials(ctx), "StopInstances", [new("InstanceId.1", id)], ct);

    public async Task RestartVirtualMachineAsync(ProviderConnectionContext ctx, string id, CancellationToken ct = default)
        => await CallEc2Async(DecryptCredentials(ctx), "RebootInstances", [new("InstanceId.1", id)], ct);

    public async Task<IReadOnlyList<VirtualDiskInfo>> ListVirtualDisksAsync(ProviderConnectionContext ctx, CancellationToken ct = default)
    {
        var creds = DecryptCredentials(ctx);
        var doc = await CallEc2Async(creds, "DescribeVolumes", [], ct);
        var ns = doc.Root?.Name.Namespace ?? XNamespace.None;

        var disks = new List<VirtualDiskInfo>();
        foreach (var vol in doc.Descendants(ns + "volumeSet").Elements(ns + "item"))
        {
            var volId = vol.Element(ns + "volumeId")?.Value;
            if (string.IsNullOrWhiteSpace(volId)) continue;

            var sizeGb = long.TryParse(vol.Element(ns + "size")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var gb) ? gb : 0;
            var volType = vol.Element(ns + "volumeType")?.Value ?? "gp3";
            var az = vol.Element(ns + "availabilityZone")?.Value ?? creds.Region;
            var attachedVm = vol.Element(ns + "attachmentSet")?.Elements(ns + "item").FirstOrDefault()?.Element(ns + "instanceId")?.Value;

            disks.Add(new VirtualDiskInfo(
                ExternalId: volId,
                Name: volId,
                Format: $"EBS {volType}",
                SizeBytes: sizeGb * 1073741824L,
                AttachedToVmExternalId: attachedVm,
                Location: az));
        }

        return disks;
    }

    public async Task<IReadOnlyList<VirtualNetworkInfo>> ListVirtualNetworksAsync(ProviderConnectionContext ctx, CancellationToken ct = default)
    {
        var creds = DecryptCredentials(ctx);
        var doc = await CallEc2Async(creds, "DescribeVpcs", [], ct);
        var ns = doc.Root?.Name.Namespace ?? XNamespace.None;

        var nets = new List<VirtualNetworkInfo>();
        foreach (var vpc in doc.Descendants(ns + "vpcSet").Elements(ns + "item"))
        {
            var vpcId = vpc.Element(ns + "vpcId")?.Value;
            if (string.IsNullOrWhiteSpace(vpcId)) continue;

            var cidr = vpc.Element(ns + "cidrBlock")?.Value;
            var isDefault = string.Equals(vpc.Element(ns + "isDefault")?.Value, "true", StringComparison.OrdinalIgnoreCase);
            var nameTag = vpc.Element(ns + "tagSet")?
                .Elements(ns + "item")
                .FirstOrDefault(t => string.Equals(t.Element(ns + "key")?.Value, "Name", StringComparison.OrdinalIgnoreCase))
                ?.Element(ns + "value")?.Value;

            nets.Add(new VirtualNetworkInfo(
                ExternalId: vpcId,
                Name: string.IsNullOrWhiteSpace(nameTag) ? vpcId : $"{nameTag} ({vpcId})",
                NetworkType: "AWS VPC",
                AddressSpaceOrSubnet: cidr,
                SwitchMode: isDefault ? "Default" : "Custom"));
        }

        return nets;
    }

    private async Task<XDocument> CallEc2Async(
        AwsCredentials creds,
        string action,
        List<KeyValuePair<string, string>> parameters,
        CancellationToken ct)
    {
        var region = string.IsNullOrWhiteSpace(creds.Region) ? "us-east-1" : creds.Region.Trim();
        var baseUrl = string.IsNullOrWhiteSpace(creds.CustomEndpoint)
            ? $"https://ec2.{region}.amazonaws.com"
            : creds.CustomEndpoint.TrimEnd('/');
        var uri = new Uri(baseUrl);

        var queryPairs = new List<KeyValuePair<string, string>>
        {
            new("Action", action),
            new("Version", Ec2Version)
        };
        queryPairs.AddRange(parameters);

        var canonicalQuery = string.Join("&", queryPairs
            .OrderBy(p => p.Key, StringComparer.Ordinal)
            .ThenBy(p => p.Value, StringComparer.Ordinal)
            .Select(p => $"{AwsUrlEncode(p.Key)}={AwsUrlEncode(p.Value)}"));

        var utcNow = DateTime.UtcNow;
        var amzDate = utcNow.ToString("yyyyMMddTHHmmssZ", CultureInfo.InvariantCulture);
        var dateStamp = utcNow.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var hostHeader = uri.IsDefaultPort ? uri.Host : $"{uri.Host}:{uri.Port}";
        var emptyHash = SHA256Hex(string.Empty);

        var headers = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["host"] = hostHeader,
            ["x-amz-date"] = amzDate
        };
        if (!string.IsNullOrWhiteSpace(creds.SessionToken))
            headers["x-amz-security-token"] = creds.SessionToken.Trim();

        var canonicalHeaders = string.Concat(headers.Select(h => $"{h.Key}:{h.Value}\n"));
        var signedHeaders = string.Join(";", headers.Keys);
        var canonicalPath = string.IsNullOrEmpty(uri.AbsolutePath) ? "/" : uri.AbsolutePath;

        var canonicalRequest = $"GET\n{canonicalPath}\n{canonicalQuery}\n{canonicalHeaders}\n{signedHeaders}\n{emptyHash}";
        var credentialScope = $"{dateStamp}/{region}/ec2/aws4_request";
        var stringToSign = $"AWS4-HMAC-SHA256\n{amzDate}\n{credentialScope}\n{SHA256Hex(canonicalRequest)}";

        var signingKey = GetSignatureKey(creds.SecretAccessKey.Trim(), dateStamp, region, "ec2");
        var signature = Convert.ToHexStringLower(HmacSha256(signingKey, stringToSign));
        var authHeader = $"AWS4-HMAC-SHA256 Credential={creds.AccessKeyId.Trim()}/{credentialScope}, SignedHeaders={signedHeaders}, Signature={signature}";

        var requestUri = $"{baseUrl.TrimEnd('/')}/?{canonicalQuery}";
        using var req = new HttpRequestMessage(HttpMethod.Get, requestUri);
        req.Headers.TryAddWithoutValidation("Authorization", authHeader);
        req.Headers.TryAddWithoutValidation("x-amz-date", amzDate);
        if (!string.IsNullOrWhiteSpace(creds.SessionToken))
            req.Headers.TryAddWithoutValidation("x-amz-security-token", creds.SessionToken.Trim());

        using var http = customHandler is null
            ? new HttpClient { Timeout = TimeSpan.FromSeconds(25) }
            : new HttpClient(customHandler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(25) };

        using var res = await http.SendAsync(req, ct);
        var body = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode)
            throw new InvalidOperationException($"AWS HTTP {(int)res.StatusCode}: {body}");

        return XDocument.Parse(body);
    }

    private AwsCredentials DecryptCredentials(ProviderConnectionContext ctx)
    {
        var json = secretProtector.Unprotect(ctx.EncryptedCredentialsJson);
        return JsonSerializer.Deserialize<AwsCredentials>(json)
            ?? throw new InvalidOperationException("Credenciales AWS inválidas.");
    }

    private static string MapState(string state) => state.ToLowerInvariant() switch
    {
        "running" => "Running",
        "stopped" => "Stopped",
        "stopping" or "shutting-down" => "Stopped",
        "pending" => "Running",
        _ => "Unknown"
    };

    private static (int Cpu, long MemMb) EstimateInstanceResources(string instanceType)
    {
        var size = instanceType.Split('.').LastOrDefault()?.ToLowerInvariant() ?? "";
        return size switch
        {
            "nano" => (2, 512),
            "micro" => (2, 1024),
            "small" => (2, 2048),
            "medium" => (2, 4096),
            "large" => (2, 8192),
            "xlarge" => (4, 16384),
            "2xlarge" => (8, 32768),
            "4xlarge" => (16, 65536),
            "8xlarge" => (32, 131072),
            _ => (2, 2048)
        };
    }

    private static byte[] GetSignatureKey(string secretKey, string dateStamp, string regionName, string serviceName)
    {
        var kDate = HmacSha256(Encoding.UTF8.GetBytes("AWS4" + secretKey), dateStamp);
        var kRegion = HmacSha256(kDate, regionName);
        var kService = HmacSha256(kRegion, serviceName);
        return HmacSha256(kService, "aws4_request");
    }

    private static byte[] HmacSha256(byte[] key, string data)
        => HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(data));

    private static string SHA256Hex(string data)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(data)));

    private static string AwsUrlEncode(string value)
    {
        var sb = new StringBuilder(value.Length);
        foreach (var b in Encoding.UTF8.GetBytes(value))
        {
            if ((b >= 'a' && b <= 'z') || (b >= 'A' && b <= 'Z') || (b >= '0' && b <= '9') ||
                b == '-' || b == '_' || b == '.' || b == '~')
            {
                sb.Append((char)b);
            }
            else
            {
                sb.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
            }
        }
        return sb.ToString();
    }
}
