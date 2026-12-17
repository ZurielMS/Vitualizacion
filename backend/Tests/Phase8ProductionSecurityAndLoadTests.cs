using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using InfrastructureControlCenter.Application.DTOs.Agents;
using InfrastructureControlCenter.Application.DTOs.Auth;
using InfrastructureControlCenter.Domain.Enums;
using Xunit;

namespace InfrastructureControlCenter.Tests;

public sealed class Phase8ProductionSecurityAndLoadTests
{
    [Fact]
    public async Task HealthMetricsAndSecurityHeaders_ShouldRespondWithExpectedHardening()
    {
        using var factory = new TestWebAppFactory();
        using var client = factory.CreateClient();

        var healthRes = await client.GetAsync("/health");
        healthRes.EnsureSuccessStatusCode();
        Assert.Equal("nosniff", healthRes.Headers.GetValues("X-Content-Type-Options").First());
        Assert.Equal("DENY", healthRes.Headers.GetValues("X-Frame-Options").First());

        var metricsRes = await client.GetAsync("/metrics");
        metricsRes.EnsureSuccessStatusCode();
        var metricsText = await metricsRes.Content.ReadAsStringAsync();
        Assert.Contains("icc_hosts_total", metricsText);
        Assert.Contains("icc_alerts_active", metricsText);
        Assert.Contains("process_working_set_bytes", metricsText);

        // Unauthorized / tampered JWT must be rejected
        using var unauthReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/system/modules-status");
        unauthReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "invalid.jwt.token");
        var unauthRes = await client.SendAsync(unauthReq);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthRes.StatusCode);

        var loginRes = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("superadmin", "Admin#ChangeMe2026!"));
        var auth = (await loginRes.Content.ReadFromJsonAsync<AuthResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        var modJson = await client.GetStringAsync("/api/v1/system/modules-status");
        Assert.Contains("\"currentPhase\":8", modJson);
    }

    [Fact]
    public async Task HostEnableDisableDeleteAndConcurrentLoad_ShouldWorkReliably()
    {
        using var factory = new TestWebAppFactory();
        using var admin = factory.CreateClient();

        var loginRes = await admin.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("superadmin", "Admin#ChangeMe2026!"));
        var auth = (await loginRes.Content.ReadFromJsonAsync<AuthResponse>())!;
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        // Enroll test host via agent token
        var tokRes = await admin.PostAsJsonAsync("/api/v1/agents/tokens",
            new CreateAgentTokenRequest(null, null, "PROD", "linux", 60));
        var tok = (await tokRes.Content.ReadFromJsonAsync<AgentTokenCreatedDto>())!;

        using var agentClient = factory.CreateClient();
        var enrollRes = await agentClient.PostAsJsonAsync("/api/v1/agents/enroll",
            new AgentEnrollRequest(tok.RawToken, "prod-load-01", "linux", "x64", "1.0.0", "10.10.1.50", "PROD", 60));
        var enrolled = (await enrollRes.Content.ReadFromJsonAsync<AgentEnrollResponse>())!;

        // Send live heartbeat & verify live CPU/RAM metrics surface in GET /api/v1/hosts
        using var hbReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/agents/heartbeat")
        {
            Content = JsonContent.Create(new AgentHeartbeatRequest(
                enrolled.AgentIdentifier, "1.0.0", "10.10.1.50", 42.5, 61.2, 48.0, 3600, null))
        };
        hbReq.Headers.Add("X-Agent-Id", enrolled.AgentIdentifier);
        hbReq.Headers.Add("X-Agent-Secret", enrolled.AgentSecret);
        var hbRes = await agentClient.SendAsync(hbReq);
        hbRes.EnsureSuccessStatusCode();

        // Disable host -> Maintenance mode
        var disableRes = await admin.PatchAsJsonAsync($"/api/v1/hosts/{enrolled.HostId}/status", new { enabled = false });
        disableRes.EnsureSuccessStatusCode();

        var hostsRes = await admin.GetStringAsync("/api/v1/hosts?search=prod-load-01");
        Assert.Contains("\"cpuUsagePercent\":42.5", hostsRes);
        Assert.Contains($"\"status\":{(int)HostStatus.Maintenance}", hostsRes);

        // Sustained burst reads (avoid parallel EF calls on shared SQLite test connection; true concurrency tested via scripts/load-test.ps1 against PostgreSQL)
        for (var i = 0; i < 15; i++)
        {
            var r = await admin.GetAsync(i % 2 == 0 ? "/api/v1/monitoring/dashboard/summary" : "/api/v1/hosts");
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        }

        // Re-enable then delete host cleanly
        var enableRes = await admin.PatchAsJsonAsync($"/api/v1/hosts/{enrolled.HostId}/status", new { enabled = true });
        enableRes.EnsureSuccessStatusCode();

        var deleteRes = await admin.DeleteAsync($"/api/v1/hosts/{enrolled.HostId}");
        Assert.Equal(HttpStatusCode.NoContent, deleteRes.StatusCode);
    }
}
