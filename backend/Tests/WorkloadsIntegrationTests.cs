using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using InfrastructureControlCenter.Application.DTOs.Agents;
using InfrastructureControlCenter.Application.DTOs.Auth;
using InfrastructureControlCenter.Application.DTOs.Workloads;
using InfrastructureControlCenter.Modules.Workloads;
using Xunit;

namespace InfrastructureControlCenter.Tests;

public sealed class WorkloadsIntegrationTests
{
    [Theory]
    [InlineData("/var/log/nginx/access.log", true)]
    [InlineData(@"C:\inetpub\logs\LogFiles", true)]
    [InlineData("/etc/shadow", false)]
    [InlineData("/var/log/../etc/passwd", false)]
    [InlineData("/opt/app/server.pem", false)]
    [InlineData("/opt/app/appsettings.json", false)]
    [InlineData("/etc/infracontrol/credentials.json", false)]
    [InlineData("/home/user/.ssh/id_rsa", false)]
    public void FilePathSecurityPolicy_ShouldAllowSafeRootsAndBlockSecrets(string path, bool expectedAllowed)
    {
        var (allowed, _) = FilePathSecurityPolicy.ValidatePath(path);
        Assert.Equal(expectedAllowed, allowed);
    }

    [Fact]
    public async Task WindowsLinuxIisStorageAndControlledFileExplorer_ShouldWorkEndToEnd()
    {
        using var factory = new TestWebAppFactory();
        using var adminClient = factory.CreateClient();

        var loginRes = await adminClient.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("superadmin", "Admin#ChangeMe2026!"));
        loginRes.EnsureSuccessStatusCode();
        var auth = (await loginRes.Content.ReadFromJsonAsync<AuthResponse>())!;
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        // Enroll Windows Server with IIS & Storage
        var tokRes = await adminClient.PostAsJsonAsync("/api/v1/agents/tokens",
            new CreateAgentTokenRequest(null, null, "WEB-PROD", "windows", 30));
        var tok = (await tokRes.Content.ReadFromJsonAsync<AgentTokenCreatedDto>())!;

        using var agentClient = factory.CreateClient();
        var enrollRes = await agentClient.PostAsJsonAsync("/api/v1/agents/enroll",
            new AgentEnrollRequest(tok.RawToken, "WIN-IIS-01", "windows", "x64", "1.0.0", "10.0.5.20", "WEB-PROD", 60));
        var enrolled = (await enrollRes.Content.ReadFromJsonAsync<AgentEnrollResponse>())!;

        agentClient.DefaultRequestHeaders.Add("X-Agent-Id", enrolled.AgentIdentifier);
        agentClient.DefaultRequestHeaders.Add("X-Agent-Secret", enrolled.AgentSecret);

        var invRes = await agentClient.PostAsJsonAsync("/api/v1/agents/inventory",
            new AgentInventoryPayload(
                enrolled.AgentIdentifier,
                "WIN-IIS-01",
                "10.0.5.20",
                "Intel Xeon Gold",
                8,
                16,
                32768,
                new AgentOsPayload("Windows", "Windows Server 2022 Datacenter", "10.0.20348", "20348", "x64", "CORP"),
                [new AgentDiskPayload("C:\\", "C:\\", "NTFS", "Partition", 100_000_000_000, 50_000_000_000)],
                [new AgentNicPayload("Ethernet0", "10.0.5.20", "255.255.255.0", "10.0.5.1", "00:11:22:33:44:55", 1000, true)],
                [new AgentServicePayload("W3SVC", "World Wide Web Publishing Service", "Running", "Automatic")],
                [new AgentPackagePayload("ASP.NET Core Hosting Bundle", "9.0.4", "Microsoft")],
                [new AgentApplicationPayload("IIS", "10.0", "WebServer", "Running")],
                [],
                [new AgentIisSitePayload("PortalCorp", "Started", "C:\\inetpub\\wwwroot\\portal", "[]", "PortalPool", DateTime.UtcNow.AddDays(60))],
                [new AgentIisPoolPayload("PortalPool", "Started", "v4.0")]));
        invRes.EnsureSuccessStatusCode();

        // Check Windows fleet & Storage
        var winServers = await adminClient.GetFromJsonAsync<List<OsServerSummaryDto>>("/api/v1/windows");
        Assert.Single(winServers!);
        Assert.Equal("WIN-IIS-01", winServers![0].Hostname);

        var storage = await adminClient.GetFromJsonAsync<List<StorageSummaryItemDto>>("/api/v1/storage");
        Assert.Single(storage!);
        Assert.Equal(50.0, storage![0].UsedPercent);

        // Check IIS & recycle Pool -> Agent polls command & completes it
        var pools = await adminClient.GetFromJsonAsync<List<IisPoolItemDto>>("/api/v1/iis/pools");
        Assert.Single(pools!);

        var recycleRes = await adminClient.PostAsync($"/api/v1/iis/pools/{pools![0].Id}/recycle", null);
        Assert.Equal(HttpStatusCode.Accepted, recycleRes.StatusCode);

        var pollRes = await agentClient.PostAsync("/api/v1/agents/commands/poll", null);
        var cmds = await pollRes.Content.ReadFromJsonAsync<List<AgentCommandDto>>();
        Assert.Single(cmds!);
        Assert.Equal("agent.iis.pool.recycle", cmds![0].CommandType);

        var reportRes = await agentClient.PostAsJsonAsync($"/api/v1/agents/commands/{cmds[0].OperationId}/result",
            new AgentCommandResultRequest(true, "Application Pool reciclado."));
        reportRes.EnsureSuccessStatusCode();

        // Controlled File Explorer: allowed path -> 202, secret path -> 400
        var allowedFile = await adminClient.PostAsJsonAsync($"/api/v1/hosts/{enrolled.HostId}/files/list",
            new Dictionary<string, string> { ["path"] = @"C:\inetpub\logs" });
        Assert.Equal(HttpStatusCode.Accepted, allowedFile.StatusCode);

        var blockedFile = await adminClient.PostAsJsonAsync($"/api/v1/hosts/{enrolled.HostId}/files/list",
            new Dictionary<string, string> { ["path"] = "/etc/shadow" });
        Assert.Equal(HttpStatusCode.BadRequest, blockedFile.StatusCode);
    }
}
