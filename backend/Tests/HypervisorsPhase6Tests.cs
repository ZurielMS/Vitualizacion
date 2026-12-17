using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using InfrastructureControlCenter.Application.DTOs.Auth;
using InfrastructureControlCenter.Application.DTOs.Virtualization;
using InfrastructureControlCenter.Connectors.Aws;
using InfrastructureControlCenter.Connectors.Kvm;
using InfrastructureControlCenter.Connectors.Proxmox;
using InfrastructureControlCenter.Connectors.VMware;
using InfrastructureControlCenter.Domain.Connectors;
using InfrastructureControlCenter.Infrastructure.Security;
using Xunit;

namespace InfrastructureControlCenter.Tests;

public sealed class HypervisorsPhase6Tests
{
    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }

    [Fact]
    public async Task VMwareProvider_ShouldDiscoverAndControlVsphereVms()
    {
        var calls = new List<string>();
        var handler = new StubHttpHandler(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            calls.Add($"{req.Method} {path}");
            return path switch
            {
                "/api/session" => JsonResponse("\"vsphere-session-123\""),
                "/api/vcenter/host" => JsonResponse("""[{"host":"host-1","name":"esxi-01.corp","power_state":"POWERED_ON"}]"""),
                "/api/vcenter/vm" => JsonResponse("""[{"vm":"vm-10","name":"erp-app-01","power_state":"POWERED_ON","cpu_count":4,"memory_size_MiB":8192}]"""),
                "/api/vcenter/network" => JsonResponse("""[{"network":"net-1","name":"VM Network","type":"STANDARD_PORTGROUP"}]"""),
                "/api/vcenter/datastore" => JsonResponse("""[{"datastore":"ds-1","name":"NVMe-Pool","type":"VMFS","capacity":2199023255552}]"""),
                _ => new HttpResponseMessage(HttpStatusCode.NoContent)
            };
        });

        var protector = new AesGcmSecretProtector(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        var provider = new VMwareInfrastructureProvider(protector, handler);
        var creds = protector.Protect(JsonSerializer.Serialize(new VMwareCredentials("https://vcenter.stub", "admin", "pass")));
        var ctx = new ProviderConnectionContext(Guid.NewGuid(), "https://vcenter.stub", creds, new Dictionary<string, string>());

        var test = await provider.TestConnectionAsync(ctx);
        Assert.True(test.Success);

        var vms = await provider.GetVirtualMachinesAsync(ctx);
        Assert.Single(vms);
        Assert.Equal("erp-app-01", vms[0].Name);

        await provider.RestartVirtualMachineAsync(ctx, "vm-10");
        Assert.Contains(calls, c => c.EndsWith("/api/vcenter/vm/vm-10/power/reset"));
    }

    [Fact]
    public async Task ProxmoxProvider_ShouldDiscoverNodesVmsAndManageSnapshots()
    {
        var calls = new List<string>();
        var handler = new StubHttpHandler(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            calls.Add($"{req.Method} {path}");
            return path switch
            {
                "/api2/json/nodes" => JsonResponse("""{"data":[{"node":"pve-01","status":"online","maxcpu":16,"maxmem":68719476736}]}"""),
                "/api2/json/nodes/pve-01/qemu" => JsonResponse("""{"data":[{"vmid":100,"name":"db-replica","status":"running","cpus":4,"maxmem":8589934592}]}"""),
                "/api2/json/nodes/pve-01/qemu/100/snapshot" when req.Method == HttpMethod.Get =>
                    JsonResponse("""{"data":[{"name":"pre-upgrade","snaptime":1734300000},{"name":"current"}]}"""),
                "/api2/json/nodes/pve-01/network" => JsonResponse("""{"data":[{"iface":"vmbr0","type":"bridge","cidr":"10.0.10.0/24"}]}"""),
                "/api2/json/nodes/pve-01/storage" => JsonResponse("""{"data":[{"storage":"local-lvm","type":"lvmthin","total":1099511627776}]}"""),
                _ => JsonResponse("""{"data":"UPID:pve-01:task"}""")
            };
        });

        var protector = new AesGcmSecretProtector(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        var provider = new ProxmoxInfrastructureProvider(protector, handler);
        var creds = protector.Protect(JsonSerializer.Serialize(new ProxmoxCredentials("https://pve.stub:8006", "root@pam!icc", "tok-secret")));
        var ctx = new ProviderConnectionContext(Guid.NewGuid(), "https://pve.stub:8006", creds, new Dictionary<string, string>());

        var test = await provider.TestConnectionAsync(ctx);
        Assert.True(test.Success);

        var vms = await provider.GetVirtualMachinesAsync(ctx);
        Assert.Single(vms);
        Assert.Equal("pve-01:100", vms[0].ExternalId);

        var snaps = await provider.ListSnapshotsAsync(ctx, "pve-01:100");
        Assert.Single(snaps);
        Assert.Equal("pre-upgrade", snaps[0].Name);

        await provider.CreateSnapshotAsync(ctx, "pve-01:100", "snap-02");
        Assert.Contains(calls, c => c == "POST /api2/json/nodes/pve-01/qemu/100/snapshot");
    }

    [Fact]
    public async Task KvmGateway_ShouldRegisterAndSyncQemuVms()
    {
        using var factory = new TestWebAppFactory();
        using var adminClient = factory.CreateClient();

        var loginRes = await adminClient.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("superadmin", "Admin#ChangeMe2026!"));
        var auth = (await loginRes.Content.ReadFromJsonAsync<AuthResponse>())!;
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        var kvmRes = await adminClient.PostAsJsonAsync("/api/v1/virtualization/connections/kvm",
            new CreateKvmConnectionRequest("KVM-NODE-01", "Rack B2"));
        kvmRes.EnsureSuccessStatusCode();
        var created = (await kvmRes.Content.ReadFromJsonAsync<HyperVConnectionCreatedDto>())!;

        using var gwClient = factory.CreateClient();
        gwClient.DefaultRequestHeaders.Add("X-Gateway-Id", created.GatewayIdentifier);
        gwClient.DefaultRequestHeaders.Add("X-Gateway-Token", created.RawToken);

        var syncRes = await gwClient.PostAsJsonAsync("/api/v1/gateways/kvm/sync",
            new KvmSyncPayload(
                created.GatewayIdentifier,
                new HostInfo(created.GatewayIdentifier, "kvm-host-01", "10.0.30.10", "Ubuntu 24.04 + QEMU/KVM", 32, 65536, "Online"),
                [new VirtualMachineInfo("dom-1", "k8s-worker-01", "Running", 4, 8192, "Linux", "10.0.30.101")],
                [new VirtualDiskInfo("pool-default", "default-nvme", "dir", 500_000_000_000, null, "/var/lib/libvirt/images")],
                [new VirtualNetworkInfo("virbr0", "virbr0", "NAT Bridge", "192.168.122.0/24", "libvirt")]));
        syncRes.EnsureSuccessStatusCode();

        var vms = await adminClient.GetFromJsonAsync<List<VirtualMachineListItemDto>>("/api/v1/virtualization/vms?provider=kvm");
        Assert.Single(vms!);
        Assert.Equal("k8s-worker-01", vms![0].Name);
    }

    [Fact]
    public async Task AwsProvider_ShouldSignSigV4AndDiscoverAndControlInstances()
    {
        var calls = new List<string>();
        var handler = new StubHttpHandler(req =>
        {
            var authHeader = req.Headers.TryGetValues("Authorization", out var vals) ? vals.FirstOrDefault() : null;
            Assert.NotNull(authHeader);
            Assert.StartsWith("AWS4-HMAC-SHA256 Credential=", authHeader);
            var query = req.RequestUri!.Query;
            calls.Add(query);

            if (query.Contains("Action=DescribeRegions"))
                return XmlResponse("<DescribeRegionsResponse xmlns=\"http://ec2.amazonaws.com/doc/2016-11-15/\"><regionInfo><item><regionName>us-east-1</regionName></item></regionInfo></DescribeRegionsResponse>");
            if (query.Contains("Action=DescribeAvailabilityZones"))
                return XmlResponse("<DescribeAvailabilityZonesResponse xmlns=\"http://ec2.amazonaws.com/doc/2016-11-15/\"><availabilityZoneInfo><item><zoneName>us-east-1a</zoneName></item></availabilityZoneInfo></DescribeAvailabilityZonesResponse>");
            if (query.Contains("Action=DescribeInstances"))
                return XmlResponse("<DescribeInstancesResponse xmlns=\"http://ec2.amazonaws.com/doc/2016-11-15/\"><reservationSet><item><instancesSet><item><instanceId>i-0abc123456</instanceId><instanceType>t3.large</instanceType><instanceState><name>running</name></instanceState><publicIpAddress>54.120.10.22</publicIpAddress><placement><availabilityZone>us-east-1a</availabilityZone></placement><tagSet><item><key>Name</key><value>aws-api-prod</value></item></tagSet></item></instancesSet></item></reservationSet></DescribeInstancesResponse>");
            if (query.Contains("Action=DescribeVolumes"))
                return XmlResponse("<DescribeVolumesResponse xmlns=\"http://ec2.amazonaws.com/doc/2016-11-15/\"><volumeSet><item><volumeId>vol-099</volumeId><size>100</size><volumeType>gp3</volumeType><availabilityZone>us-east-1a</availabilityZone><attachmentSet><item><instanceId>i-0abc123456</instanceId></item></attachmentSet></item></volumeSet></DescribeVolumesResponse>");
            if (query.Contains("Action=DescribeVpcs"))
                return XmlResponse("<DescribeVpcsResponse xmlns=\"http://ec2.amazonaws.com/doc/2016-11-15/\"><vpcSet><item><vpcId>vpc-01</vpcId><cidrBlock>10.10.0.0/16</cidrBlock><isDefault>true</isDefault></item></vpcSet></DescribeVpcsResponse>");

            return XmlResponse("<StartInstancesResponse xmlns=\"http://ec2.amazonaws.com/doc/2016-11-15/\"/>");
        });

        var protector = new AesGcmSecretProtector(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        var provider = new AwsInfrastructureProvider(protector, handler);
        var creds = protector.Protect(JsonSerializer.Serialize(new AwsCredentials("AKIAIOSFODNN7EXAMPLE", "wJalrXUtnFEMI/K7MDENG/bPxRfiCYEXAMPLEKEY", "us-east-1", "https://ec2.stub")));
        var ctx = new ProviderConnectionContext(Guid.NewGuid(), "https://ec2.stub", creds, new Dictionary<string, string>());

        var test = await provider.TestConnectionAsync(ctx);
        Assert.True(test.Success);

        var hosts = await provider.GetHostsAsync(ctx);
        Assert.Single(hosts);

        var vms = await provider.GetVirtualMachinesAsync(ctx);
        Assert.Single(vms);
        Assert.Equal("aws-api-prod", vms[0].Name);
        Assert.Equal(2, vms[0].CpuCores);
        Assert.Equal(8192, vms[0].MemoryMb);

        var disks = await provider.ListVirtualDisksAsync(ctx);
        Assert.Single(disks);
        var nets = await provider.ListVirtualNetworksAsync(ctx);
        Assert.Single(nets);

        await provider.StartVirtualMachineAsync(ctx, "i-0abc123456");
        Assert.Contains(calls, c => c.Contains("Action=StartInstances") && c.Contains("InstanceId.1=i-0abc123456"));
    }

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage XmlResponse(string xml) =>
        new(HttpStatusCode.OK) { Content = new StringContent(xml, Encoding.UTF8, "application/xml") };
}
