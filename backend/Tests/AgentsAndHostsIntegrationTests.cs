using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using InfrastructureControlCenter.Application.Common;
using InfrastructureControlCenter.Application.DTOs.Agents;
using InfrastructureControlCenter.Application.DTOs.Auth;
using InfrastructureControlCenter.Application.DTOs.Monitoring;
using Xunit;

namespace InfrastructureControlCenter.Tests;

public sealed class AgentsAndHostsIntegrationTests
{
    [Fact]
    public async Task AgentEnrollmentHeartbeatInventoryAndRevoke_ShouldWorkEndToEnd()
    {
        using var factory = new TestWebAppFactory();
        using var adminClient = factory.CreateClient();

        // 1. Login as superadmin
        var loginRes = await adminClient.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("superadmin", "Admin#ChangeMe2026!"));
        loginRes.EnsureSuccessStatusCode();
        var auth = (await loginRes.Content.ReadFromJsonAsync<AuthResponse>())!;
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        // 2. Verify installer script endpoints
        using var anonClient = factory.CreateClient();
        var linuxScript = await anonClient.GetStringAsync("/install/linux.sh");
        Assert.Contains("infracontrol-agent", linuxScript);

        var winScript = await anonClient.GetStringAsync("/install/windows.ps1");
        Assert.Contains("InfrastructureControlAgent", winScript);

        // 3. Create single-use enrollment token
        var tokenRes = await adminClient.PostAsJsonAsync("/api/v1/agents/tokens",
            new CreateAgentTokenRequest(null, null, "PRODUCCION", "linux", 30));
        tokenRes.EnsureSuccessStatusCode();
        var createdToken = (await tokenRes.Content.ReadFromJsonAsync<AgentTokenCreatedDto>())!;
        Assert.Contains(createdToken.RawToken, createdToken.LinuxCommand);

        // 4. Enroll agent
        var enrollRes = await anonClient.PostAsJsonAsync("/api/v1/agents/enroll",
            new AgentEnrollRequest(createdToken.RawToken, "LNX-PROD-01", "linux", "x64", "1.0.0", "10.0.10.25", "PRODUCCION", 60));
        enrollRes.EnsureSuccessStatusCode();
        var enrolled = (await enrollRes.Content.ReadFromJsonAsync<AgentEnrollResponse>())!;
        Assert.StartsWith("agt_", enrolled.AgentIdentifier);

        // 5. Replay of same single-use token MUST fail
        var replayRes = await anonClient.PostAsJsonAsync("/api/v1/agents/enroll",
            new AgentEnrollRequest(createdToken.RawToken, "LNX-ROGUE", "linux", "x64", "1.0.0", null, null, 60));
        Assert.Equal(HttpStatusCode.Unauthorized, replayRes.StatusCode);

        // 6. Heartbeat with high CPU (> 85%) triggers alert
        using var agentClient = factory.CreateClient();
        agentClient.DefaultRequestHeaders.Add("X-Agent-Id", enrolled.AgentIdentifier);
        agentClient.DefaultRequestHeaders.Add("X-Agent-Secret", enrolled.AgentSecret);

        var hbRes = await agentClient.PostAsJsonAsync("/api/v1/agents/heartbeat",
            new AgentHeartbeatRequest(enrolled.AgentIdentifier, "1.0.0", "10.0.10.25", 92.4, 65.0, 45.0, 3600, null));
        hbRes.EnsureSuccessStatusCode();
        var hb = (await hbRes.Content.ReadFromJsonAsync<AgentHeartbeatResponse>())!;
        Assert.True(hb.Accepted);

        var alerts = await adminClient.GetFromJsonAsync<PagedResult<AlertDto>>("/api/v1/alerts");
        Assert.Contains(alerts!.Items, a => a.Source == "Agent" && a.Message.Contains("92.4"));

        // 7. Ingest full inventory & verify Host detail
        var invRes = await agentClient.PostAsJsonAsync("/api/v1/agents/inventory",
            new AgentInventoryPayload(
                enrolled.AgentIdentifier,
                "LNX-PROD-01",
                "10.0.10.25",
                "AMD EPYC 7763",
                8,
                16,
                32768,
                new AgentOsPayload("Linux", "Ubuntu 24.04 LTS", "24.04", "6.8.0-generic", "x64", null),
                [new AgentDiskPayload("/dev/sda1", "/", "ext4", "Partition", 107374182400, 42949672960)],
                [new AgentNicPayload("eth0", "10.0.10.25", "255.255.255.0", "10.0.10.1", "AA:BB:CC:DD:EE:FF", 1000, true)],
                [new AgentServicePayload("nginx.service", "nginx.service", "running", "enabled")],
                [new AgentPackagePayload("nginx", "1.24.0", "dpkg")],
                [new AgentApplicationPayload("Nginx", "1.24.0", "WebServer", "Running")],
                null,
                null,
                null,
                "● LNX-PROD-01\n    State: running\n     Jobs: 0 queued\n   Failed: 0 units"));
        invRes.EnsureSuccessStatusCode();

        var hostDetail = await adminClient.GetFromJsonAsync<HostDetailDto>($"/api/v1/hosts/{enrolled.HostId}");
        Assert.NotNull(hostDetail);
        Assert.Equal("Ubuntu 24.04 LTS", hostDetail!.OperatingSystem!.DistributionOrEdition);
        Assert.Single(hostDetail.Disks);
        Assert.Single(hostDetail.Services);
        Assert.Single(hostDetail.Snapshots);
        Assert.Contains("State: running", hostDetail.SystemctlStatusOutput);

        // 8. Revoke agent and confirm subsequent heartbeat is rejected
        var revokeRes = await adminClient.PostAsync($"/api/v1/agents/{enrolled.AgentInstallationId}/revoke", null);
        Assert.Equal(HttpStatusCode.NoContent, revokeRes.StatusCode);

        var blockedHb = await agentClient.PostAsJsonAsync("/api/v1/agents/heartbeat",
            new AgentHeartbeatRequest(enrolled.AgentIdentifier, "1.0.0", "10.0.10.25", 10.0, 20.0, 30.0, 3700, null));
        Assert.Equal(HttpStatusCode.Unauthorized, blockedHb.StatusCode);
    }

    [Fact]
    public async Task EnrollmentToken_ShouldRenewAndPurgeCleanly()
    {
        using var factory = new TestWebAppFactory();
        using var client = factory.CreateClient();
        var loginRes = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("superadmin", "Admin#ChangeMe2026!"));
        loginRes.EnsureSuccessStatusCode();
        var admin = (await loginRes.Content.ReadFromJsonAsync<AuthResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin.AccessToken);

        var createRes = await client.PostAsJsonAsync("/api/v1/agents/tokens",
            new CreateAgentTokenRequest(null, null, "QA-RENEW", "linux", 30));
        createRes.EnsureSuccessStatusCode();
        var original = await createRes.Content.ReadFromJsonAsync<AgentTokenCreatedDto>();
        Assert.NotNull(original);

        var renewRes = await client.PostAsync($"/api/v1/agents/tokens/{original!.Id}/renew", null);
        renewRes.EnsureSuccessStatusCode();
        var renewed = await renewRes.Content.ReadFromJsonAsync<AgentTokenCreatedDto>();
        Assert.NotNull(renewed);
        Assert.NotEqual(original.Id, renewed!.Id);
        Assert.Equal("QA-RENEW", renewed.GroupName);

        var tokens = await client.GetFromJsonAsync<List<AgentTokenDto>>("/api/v1/agents/tokens");
        Assert.NotNull(tokens);
        Assert.Contains(tokens!, t => t.Id == original.Id && t.IsRevoked);
        Assert.Contains(tokens!, t => t.Id == renewed.Id && !t.IsRevoked);

        var purgeRes = await client.DeleteAsync($"/api/v1/agents/tokens/{original.Id}/purge");
        Assert.Equal(HttpStatusCode.NoContent, purgeRes.StatusCode);
    }
}
