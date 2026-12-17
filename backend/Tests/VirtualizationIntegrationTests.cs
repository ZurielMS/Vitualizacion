using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using InfrastructureControlCenter.Application.DTOs.Auth;
using InfrastructureControlCenter.Application.DTOs.Virtualization;
using InfrastructureControlCenter.Connectors.Azure;
using InfrastructureControlCenter.Connectors.HyperV;
using InfrastructureControlCenter.Domain.Connectors;
using InfrastructureControlCenter.Domain.Enums;
using InfrastructureControlCenter.Infrastructure.Security;
using Xunit;

namespace InfrastructureControlCenter.Tests;

public sealed class VirtualizationIntegrationTests
{
    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }

    [Fact]
    public async Task AzureProvider_ShouldAuthenticateDiscoverAndControlVms()
    {
        var actionsCalled = new List<string>();
        var handler = new StubHttpHandler(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            actionsCalled.Add($"{req.Method} {path}");

            if (path.EndsWith("/oauth2/v2.0/token"))
                return JsonResponse("""{"access_token":"entra-jwt-token","expires_in":3600}""");

            if (path.EndsWith("/subscriptions/sub-1"))
                return JsonResponse("""{"subscriptionId":"sub-1","displayName":"Producción Azure"}""");

            if (path.EndsWith("/resourcegroups"))
                return JsonResponse("""{"value":[{"name":"rg-core","location":"eastus"}]}""");

            if (path.EndsWith("/virtualMachines"))
                return JsonResponse("""{"value":[{"id":"/subscriptions/sub-1/resourceGroups/rg-core/providers/Microsoft.Compute/virtualMachines/vm-api-01","name":"vm-api-01","properties":{"hardwareProfile":{"vmSize":"Standard_D2s_v5"},"storageProfile":{"osDisk":{"osType":"Linux"}}}}]}""");

            if (path.EndsWith("/instanceView"))
                return JsonResponse("""{"statuses":[{"code":"PowerState/running"}]}""");

            if (path.EndsWith("/disks"))
                return JsonResponse("""{"value":[{"id":"/subscriptions/sub-1/disks/d1","name":"osdisk-01","location":"eastus","sku":{"name":"Premium_LRS"},"properties":{"diskSizeGB":128}}]}""");

            if (path.EndsWith("/virtualNetworks"))
                return JsonResponse("""{"value":[{"id":"/subscriptions/sub-1/vnets/v1","name":"vnet-prod","location":"eastus","properties":{"addressSpace":{"addressPrefixes":["10.10.0.0/16"]}}}]}""");

            return new HttpResponseMessage(HttpStatusCode.Accepted);
        });

        var protector = new AesGcmSecretProtector(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        var provider = new AzureInfrastructureProvider(new HttpClient(handler), protector);
        var credsJson = protector.Protect(JsonSerializer.Serialize(new AzureCredentials(
            "tenant-1", "client-1", "secret-1", "sub-1", "rg-core", "https://login.stub", "https://arm.stub")));

        var ctx = new ProviderConnectionContext(Guid.NewGuid(), "https://arm.stub", credsJson, new Dictionary<string, string>());

        var testRes = await provider.TestConnectionAsync(ctx);
        Assert.True(testRes.Success);
        Assert.Contains("Producción Azure", testRes.Message);

        var vms = await provider.GetVirtualMachinesAsync(ctx);
        Assert.Single(vms);
        Assert.Equal("running", vms[0].PowerState);
        Assert.Equal(2, vms[0].CpuCores);
        Assert.Equal(8192, vms[0].MemoryMb);

        var disks = await provider.ListVirtualDisksAsync(ctx);
        Assert.Single(disks);

        var vnets = await provider.ListVirtualNetworksAsync(ctx);
        Assert.Single(vnets);

        await provider.StartVirtualMachineAsync(ctx, vms[0].ExternalId);
        Assert.Contains(actionsCalled, a => a.EndsWith("/vm-api-01/start"));
    }

    [Fact]
    public async Task HyperVGateway_ShouldSyncInventoryAndExecuteQueuedVmRestart()
    {
        using var factory = new TestWebAppFactory();
        using var adminClient = factory.CreateClient();

        var loginRes = await adminClient.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("superadmin", "Admin#ChangeMe2026!"));
        loginRes.EnsureSuccessStatusCode();
        var auth = (await loginRes.Content.ReadFromJsonAsync<AuthResponse>())!;
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        // 1. Register Hyper-V Gateway connection
        var hvRes = await adminClient.PostAsJsonAsync("/api/v1/virtualization/connections/hyperv",
            new CreateHyperVConnectionRequest("HYPERV-CLUSTER-01", "Datacenter Principal"));
        hvRes.EnsureSuccessStatusCode();
        var hvCreated = (await hvRes.Content.ReadFromJsonAsync<HyperVConnectionCreatedDto>())!;

        // 2. Outbound Gateway pushes Hyper-V sync
        using var gwClient = factory.CreateClient();
        gwClient.DefaultRequestHeaders.Add("X-Gateway-Id", hvCreated.GatewayIdentifier);
        gwClient.DefaultRequestHeaders.Add("X-Gateway-Token", hvCreated.RawToken);

        var vmExtId = Guid.NewGuid().ToString();
        var syncPayload = new HyperVSyncPayload(
            hvCreated.GatewayIdentifier,
            new HostInfo(hvCreated.GatewayIdentifier, "HV-HOST-01", "10.0.20.10", "Windows Server 2022 Datacenter", 32, 131072, "Online"),
            [new VirtualMachineInfo(vmExtId, "SQL-PROD-01", "Running", 8, 16384, "Windows Server 2022", "10.0.20.51")],
            [new VirtualDiskInfo("D:\\VMs\\SQL-PROD-01.vhdx", "SQL-PROD-01.vhdx", "VHDX", 214748364800, vmExtId, "D:\\VMs\\SQL-PROD-01.vhdx")],
            [new VirtualNetworkInfo("sw-1", "vSwitch-Prod", "Hyper-V Virtual Switch", null, "External")],
            new Dictionary<string, IReadOnlyList<SnapshotInfo>>());

        var syncRes = await gwClient.PostAsJsonAsync("/api/v1/gateways/hyperv/sync", syncPayload);
        syncRes.EnsureSuccessStatusCode();

        // 3. Verify VMs, Networks and Storage appear via API
        var vms = await adminClient.GetFromJsonAsync<List<VirtualMachineListItemDto>>("/api/v1/virtualization/vms?provider=hyperv");
        Assert.Single(vms!);
        Assert.Equal("SQL-PROD-01", vms![0].Name);

        var nets = await adminClient.GetFromJsonAsync<List<VirtualNetworkItemDto>>("/api/v1/virtualization/networks");
        Assert.Contains(nets!, n => n.Name == "vSwitch-Prod");

        // 4. Queue VM Restart from portal
        var restartRes = await adminClient.PostAsync($"/api/v1/virtualization/vms/{vms[0].Id}/restart", null);
        restartRes.EnsureSuccessStatusCode();
        var op = (await restartRes.Content.ReadFromJsonAsync<VirtualizationOperationDto>())!;
        Assert.Equal(OperationStatus.Queued, op.Status);

        // 5. Gateway polls command and reports completion
        var pollRes = await gwClient.PostAsync("/api/v1/gateways/hyperv/commands/poll", null);
        pollRes.EnsureSuccessStatusCode();
        var cmds = await pollRes.Content.ReadFromJsonAsync<List<HyperVGatewayCommandDto>>();
        Assert.Single(cmds!);
        Assert.Equal("Restart", cmds![0].Action);

        var resultRes = await gwClient.PostAsJsonAsync($"/api/v1/gateways/hyperv/commands/{cmds[0].OperationId}/result",
            new HyperVGatewayCommandResultRequest(true, "VM reiniciada en Hyper-V."));
        resultRes.EnsureSuccessStatusCode();

        var history = await adminClient.GetFromJsonAsync<List<VirtualizationOperationDto>>("/api/v1/virtualization/history");
        Assert.Contains(history!, h => h.Id == op.Id && h.Status == OperationStatus.Succeeded);
    }

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}
